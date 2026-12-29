namespace Systems;

using System;
using System.Runtime.CompilerServices;
using Arch.Core;
using Arch.Core.Extensions;
using Arch.System;
using Components;
using Godot;

/// <summary>
///   Handles taking energy from microbes for osmoregulation (staying alive) cost and dealing damage if there's not
///   enough energy. If a microbe has non-zero ATP, then passive health regeneration happens.
/// </summary>
/// <remarks>
///   <para>
///     This is marked as just reading <see cref="MicrobeStatus"/> as this has a reserved variable in it just for
///     this systems use so writing to it doesn't conflict with other systems.
///   </para>
/// </remarks>
[ReadsComponent(typeof(OrganelleContainer))]
[ReadsComponent(typeof(CellProperties))]
[ReadsComponent(typeof(MicrobeStatus))]
[ReadsComponent(typeof(Engulfable))]
[ReadsComponent(typeof(MicrobeColony))]
[ReadsComponent(typeof(MicrobeColonyMember))]
[ReadsComponent(typeof(MicrobeEnvironmentalEffects))]
[ReadsComponent(typeof(MicrobeEventCallbacks))]
[RunsAfter(typeof(DamageOnTouchSystem))]
[RunsAfter(typeof(ToxinCollisionSystem))]
[RunsAfter(typeof(MicrobeHeatAccumulationSystem))]
[RuntimeCost(4)]
public partial class OsmoregulationAndHealingSystem : BaseSystem<World, float>
{
    private readonly ToleranceModifiers tolerances = SimulationParameters.Instance.ProcessModifiers.Tolerances;
    private GameWorld? gameWorld;

    private bool hydrogenSulfideDamageTrigger;
    private float elapsedSinceTrigger;

    public OsmoregulationAndHealingSystem(World world) : base(world)
    {
    }

    public void SetWorld(GameWorld world)
    {
        gameWorld = world;
    }

    public override void BeforeUpdate(in float delta)
    {
        if (gameWorld == null)
            throw new InvalidOperationException("GameWorld not set");

        elapsedSinceTrigger += delta;

        if (elapsedSinceTrigger >= Constants.HYDROGEN_SULFIDE_DAMAGE_INTERVAL)
        {
            hydrogenSulfideDamageTrigger = true;
            elapsedSinceTrigger = 0.0f;
        }
        else
        {
            hydrogenSulfideDamageTrigger = false;
        }
    }

    [Query]
    [All<Engulfable>]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Update([Data] in float delta, ref MicrobeStatus status, ref Health health,
        ref CellProperties cellProperties, ref CompoundStorage compoundStorage,
        ref OrganelleContainer organelleContainer, ref SpeciesMember speciesMember,
        ref MicrobeEnvironmentalEffects microbeEnvironmentalEffects, in Entity entity)
    {
        // Dead cells may not regenerate health
        if (health.Dead || health.CurrentHealth <= 0)
            return;

        var compounds = compoundStorage.Compounds;

        HandleHitpointsRegeneration(ref health, compounds, delta);

        TakeOsmoregulationEnergyCost(entity, ref cellProperties, ref organelleContainer,
            ref microbeEnvironmentalEffects, compounds,
            speciesMember.Species.PlayerSpecies, health.EncrustationLevel, delta);

        HandleOsmoregulationDamage(entity, ref status, ref health, ref cellProperties, compounds, delta);

        if (hydrogenSulfideDamageTrigger
            && compounds.GetCompoundAmount(Compound.Hydrogensulfide) > Constants.HYDROGEN_SULFIDE_DAMAGE_THESHOLD
            && !organelleContainer.HydrogenSulfideProtection)
        {
            compounds.TakeCompound(Compound.Hydrogensulfide, Constants.HYDROGEN_SULFIDE_DAMAGE_COMPOUND_DRAIN);

            health.DealMicrobeDamage(ref cellProperties, entity, Constants.HYDROGEN_SULFIDE_DAMAGE, "hydrogenSulfide",
                HealthHelpers.GetInstantKillProtectionThreshold(entity));

            entity.SendNoticeIfPossible(() =>
                new SimpleHUDMessage(Localization.Translate("NOTICE_HYDROGEN_SULFIDE_DAMAGE"), DisplayDuration.Short));
        }

        // There used to be the engulfing mode ATP handling here, but it is now in EngulfingSystem as it makes more
        // sense to be in there
    }

    private void HandleOsmoregulationDamage(in Entity entity, ref MicrobeStatus status, ref Health health,
        ref CellProperties cellProperties, CompoundBag compounds, float delta)
    {
        status.LastCheckedATPDamage += delta;

        // TODO: should this loop be made into a single if to ensure that ATP damage can't stack a lot if the game
        // lags?
        while (status.LastCheckedATPDamage >= Constants.ATP_DAMAGE_CHECK_INTERVAL)
        {
            status.LastCheckedATPDamage -= Constants.ATP_DAMAGE_CHECK_INTERVAL;

            // When engulfed osmoregulation cost is not taken
            if (entity.Get<Engulfable>().PhagocytosisStep != PhagocytosisPhase.None)
                return;

            ApplyATPDamage(compounds, ref health, ref cellProperties, entity);
        }
    }

    private void TakeOsmoregulationEnergyCost(in Entity entity, ref CellProperties cellProperties,
        ref OrganelleContainer organelles, ref MicrobeEnvironmentalEffects environmentalEffects, CompoundBag compounds,
        bool playerSpecies, int encrustationLevel, float delta)
    {
        int colonySize = 0;
        if (entity.Has<MicrobeColony>())
        {
            colonySize = entity.Get<MicrobeColony>().ColonyMembers.Length;
        }
        else if (entity.Has<MicrobeColonyMember>())
        {
            if (entity.Get<MicrobeColonyMember>().GetColonyFromMember(out var colonyEntity))
            {
                colonySize = colonyEntity.Get<MicrobeColony>().ColonyMembers.Length;
            }
        }

        var environmentalMultiplier = environmentalEffects.OsmoregulationMultiplier;

        // TODO: remove this safety check once it is no longer possible for this problem to happen
        // https://github.com/Revolutionary-Games/Thrive/issues/5928
        if (float.IsNaN(environmentalMultiplier) || environmentalMultiplier < 0)
        {
            GD.PrintErr("Microbe has invalid osmoregulation multiplier: ", environmentalMultiplier);

            // Reset the data to not spam the error
            environmentalEffects.OsmoregulationMultiplier = 1.0f;

            environmentalMultiplier = 1.0f;
        }

        // Organic transport was already paid before catabolism in ProcessSystem.
        var geometry = organelles.Organelles?.BacterialGeometry;
        float localPh = cellProperties.WaterPh ?? EnvironmentalTolerances.DefaultPh;
        float preferredPh = environmentalEffects.PreferredPh ?? EnvironmentalTolerances.DefaultPh;
        var temperature = environmentalEffects.BacterialTemperature;
        if (temperature is { } band && cellProperties.WaterTemperature is { } water)
            temperature = band with { Water = water };

        if (compounds.FlowAccount is { } account)
        {
            account.LastPh = geometry != null ? (localPh, preferredPh) : null;
            account.LastTemperature = temperature;
        }

        var maintenance = CellularMaintenance.Calculate(organelles.Maintenance, cellProperties.MembraneType,
            environmentalMultiplier, playerSpecies ? gameWorld!.WorldSettings.EnergyCostMultiplier : 1,
            geometry, localPh, preferredPh, tolerances.ExcessPermeability(temperature));
        maintenance.WithActivity(cellProperties.IsBacteria, colonySize, encrustationLevel,
            encrustationLevel > 0 ? 1 : 0).Pay(compounds, delta);
    }

    /// <summary>
    ///   Damage the microbe if it's too low on ATP.
    /// </summary>
    private void ApplyATPDamage(CompoundBag compounds, ref Health health, ref CellProperties cellProperties,
        in Entity entity)
    {
        if (compounds.GetCompoundAmount(Compound.ATP) > Constants.ATP_DAMAGE_THRESHOLD)
            return;

        health.DealMicrobeDamage(ref cellProperties, entity, health.MaxHealth * Constants.NO_ATP_DAMAGE_FRACTION,
            "atpDamage", HealthHelpers.GetInstantKillProtectionThreshold(entity));
    }

    /// <summary>
    ///   Regenerate hitpoints while the cell has atp
    /// </summary>
    private void HandleHitpointsRegeneration(ref Health health, CompoundBag compounds, float delta)
    {
        if (health.HealthRegenCooldown > 0)
        {
            health.HealthRegenCooldown -= delta;
        }
        else
        {
            if (health.CurrentHealth >= health.MaxHealth)
                return;

            var atpAmount = compounds.GetCompoundAmount(Compound.ATP);
            if (atpAmount < Constants.HEALTH_REGENERATION_ATP_THRESHOLD)
            {
                // Allow small cells to heal if they are almost full on ATP
                if (atpAmount / compounds.GetCapacityForCompound(Compound.ATP) <
                    Constants.HEALTH_REGENERATION_ALTERNATIVE_ATP_FRACTION)
                {
                    return;
                }
            }

            health.CurrentHealth += Constants.HEALTH_REGENERATION_RATE * delta;
            if (health.CurrentHealth > health.MaxHealth)
            {
                health.CurrentHealth = health.MaxHealth;
            }
        }
    }
}
