namespace Systems;

using System;
using System.Runtime.CompilerServices;
using Arch.Core;
using Arch.Core.Extensions;
using Arch.System;
using Components;
using Godot;
using World = Arch.Core.World;

/// <summary>
///   Handles microbes emitting toxins and siderophores
/// </summary>
[ReadsComponent(typeof(CellProperties))]
[ReadsComponent(typeof(WorldPosition))]
[ReadsComponent(typeof(Engulfable))]
[ReadsComponent(typeof(AttachedToEntity))]
[ReadsComponent(typeof(MulticellularSpeciesMember))]
[ReadsComponent(typeof(PlayerMarker))]
[ReadsComponent(typeof(Health))]
[ReadsComponent(typeof(OrganelleContainer))]
[RunsBefore(typeof(MicrobeMovementSystem))]
[RunsAfter(typeof(ProcessSystem))]
[RuntimeCost(1)]
public partial class MicrobeEmissionSystem : BaseSystem<World, float>
{
    private readonly IWorldSimulation worldSimulation;

    private int playerToxinsEmitted;

    public MicrobeEmissionSystem(IWorldSimulation worldSimulation, World world) : base(world)
    {
        this.worldSimulation = worldSimulation;
    }

    public static float ToxinAmountMultiplierFromToxicity(float toxicity, ToxinType type)
    {
        // Scale toxin damage from a low-damage high-firerate, to low-firerate high damage

        float strengthModifier = Constants.TOXIN_TOXICITY_DAMAGE_MODIFIER_STRENGTH;

        // Some toxin types are way too strong with the default modifier, so decrease their effects further
        if (type == ToxinType.ChannelInhibitor)
        {
            strengthModifier *= 0.8f;
        }
        else if (type == ToxinType.Macrolide)
        {
            strengthModifier *= 0.25f;
        }

        if (toxicity < 0)
        {
            // Low-damage
            return 0.89f * (1 - Math.Abs(toxicity) * strengthModifier) + 0.1f;
        }

        if (toxicity > 0)
        {
            // High-damage
            return 0.99f * (toxicity * strengthModifier) + 1.0f;
        }

        // No modification from default
        return 1;
    }

    public override void BeforeUpdate(in float delta)
    {
        playerToxinsEmitted = 0;
    }

    public override void AfterUpdate(in float delta)
    {
        if (playerToxinsEmitted > 0)
            AchievementEvents.ReportMulticellularToxinsPerUpdate(playerToxinsEmitted);
    }

    /// <summary>
    ///   Handles colony logic to determine the actual facing vector of this microbe
    /// </summary>
    /// <returns>A Vector3 of this microbe's real facing</returns>
    private static Vector3 FacingDirection(in Entity entity, ref WorldPosition position)
    {
        if (entity.Has<AttachedToEntity>())
        {
            var attachedTo = entity.Get<AttachedToEntity>().AttachedTo;

            if (attachedTo.IsAliveAndHas<WorldPosition>())
            {
                // Use parent rotation rather than our own to get the whole cell colony facing direction rather
                // than our facing direction in world space
                return attachedTo.Get<WorldPosition>().Rotation * Vector3.Forward;
            }
        }

        return position.Rotation * Vector3.Forward;
    }

    [Query]
    [All<SpeciesMember>]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Update([Data] in float delta, ref MicrobeControl control, ref OrganelleContainer organelles,
        ref CellProperties cellProperties, ref WorldPosition position, ref SoundEffectPlayer soundEffectPlayer,
        ref CompoundStorage compoundStorage, ref Engulfable engulfable, ref SpecializationFactor specializationFactor,
        ref Health health, in Entity entity)
    {
        DecreaseTimeCountdownValue(ref control.AgentEmissionCooldown, delta);

        var compounds = compoundStorage.Compounds;

        bool engulfed = engulfable.PhagocytosisStep != PhagocytosisPhase.None;

        // Fire queued agents
        if (!health.Dead)
        {
            if (control.QueuedToxinToEmit != Compound.Invalid)
            {
                EmitProjectile(entity, ref control, ref organelles, ref cellProperties, ref soundEffectPlayer,
                    ref position, control.QueuedToxinToEmit, compounds, engulfed, false,
                    specializationFactor.TotalSpecializationBonus);
                control.QueuedToxinToEmit = Compound.Invalid;
            }

            if (control.QueuedSiderophoreToEmit)
            {
                EmitProjectile(entity, ref control, ref organelles, ref cellProperties, ref soundEffectPlayer,
                    ref position, Compound.Invalid, null, engulfed, true,
                    specializationFactor.TotalSpecializationBonus);
                control.QueuedSiderophoreToEmit = false;
            }
        }
    }

    /// <summary>
    ///   Tries to fire a toxin/siderophore if possible
    /// </summary>
    private void EmitProjectile(in Entity entity, ref MicrobeControl control, ref OrganelleContainer organelles,
        ref CellProperties cellProperties, ref SoundEffectPlayer soundEffectPlayer, ref WorldPosition position,
        Compound agentType, CompoundBag? compounds, bool engulfed, bool siderophore, float specializationBonus)
    {
        if (engulfed)
            return;

        if (control.AgentEmissionCooldown > 0)
            return;

        // Can't shoot if membrane is not ready
        if (!cellProperties.IsMembraneReady())
            return;

        float ejectionDistance = cellProperties.CreatedMembrane!.EncompassingCircleRadius +
            Constants.AGENT_EMISSION_DISTANCE_OFFSET;

        if (cellProperties.IsBacteria)
            ejectionDistance *= Constants.BACTERIA_CELL_SCALE;

        // Find the direction the microbe is facing
        // (actual rotation, not LookAtPoint, also takes colony membership into account and uses the
        // parent rotation)
        var direction = FacingDirection(entity, ref position);

        var emissionPosition = position.Position + (direction * ejectionDistance);

        if (siderophore)
        {
            // Only shoot if you have any iron organelles
            if (organelles.IronBreakdownEfficiency < 1)
                return;

            // The cooldown time is inversely proportional to the power of iron agents in total
            control.AgentEmissionCooldown = Constants.AGENT_EMISSION_COOLDOWN * 5 / organelles.IronBreakdownEfficiency;

            SpawnHelpers.SpawnIronProjectile(worldSimulation, organelles.IronBreakdownEfficiency,
                Constants.EMITTED_AGENT_LIFETIME, emissionPosition, direction, organelles.IronBreakdownEfficiency,
                entity);

            // TODO: a separate siderophore sound effect?
            soundEffectPlayer.PlaySoundEffect("res://assets/sounds/soundeffects/microbe-release-toxin.ogg");
        }
        else
        {
            // Only shoot if you have an agent vacuole.
            if (organelles.AgentVacuoleCount < 1)
                return;

            if (compounds == null || agentType == Compound.Invalid)
                return;

            float amountAvailable = compounds.GetCompoundAmount(agentType);

            var selectedToxinType = ToxinType.Cytotoxin;

            // Pick the next toxin type to fire, but only if the data is present (for example loading an earlier save
            // wouldn't have this data set). This uses a round-robin algorithm to pick the next toxin type.
            if (organelles.AvailableToxinTypes != null)
            {
                var totalToxins = organelles.AvailableToxinTypes.Count;

                // TODO: should there be a shortcut path for cases where there is just one toxin type?

                if (totalToxins != 0)
                {
                    var selectedRange = control.FiredToxinCount % totalToxins;

                    int typeCounter = 0;

                    foreach (var toxinType in organelles.AvailableToxinTypes)
                    {
                        if (typeCounter > selectedRange)
                            break;

                        selectedToxinType = toxinType.Key;
                        ++typeCounter;
                    }
                }
                else
                {
                    GD.PrintErr("Cell has total count of toxin types 0 with agent vacuoles above 0");
                }

                // TODO: this needs changing if fire/toxicity is customizable per agent type (and separate compounds
                // aren't used per agent type)

                // Emit as much as you have, but don't start if there's way too little toxin
                float amountEmitted = Math.Min(amountAvailable,
                    EmissionAmountWithToxicity(organelles.AverageToxinToxicity));

                if (amountEmitted < Constants.MINIMUM_AGENT_EMISSION_AMOUNT)
                    return;

                compounds.TakeCompound(agentType, amountEmitted);

                // Adjust the amount based on toxicity to make the shot more or less effective
                var damagingToxinAmount = amountEmitted *
                    ToxinAmountMultiplierFromToxicity(organelles.AverageToxinToxicity, selectedToxinType);

                var recorder = SpawnHelpers.SpawnAgentProjectileWithoutFinalizing(worldSimulation,
                    new AgentProperties(entity.Get<SpeciesMember>().Species, agentType, selectedToxinType),
                    damagingToxinAmount, Constants.EMITTED_AGENT_LIFETIME, emissionPosition, direction, amountEmitted,
                    entity, out var agent);

                ModLoader.ModInterface.TriggerOnToxinEmitted(agent, recorder);

                SpawnHelpers.FinalizeEntitySpawn(recorder, worldSimulation);

                ++control.FiredToxinCount;

                if (entity.Has<MulticellularSpeciesMember>())
                {
                    var leader = entity;
                    if (entity.Has<AttachedToEntity>())
                        leader = entity.Get<AttachedToEntity>().AttachedTo;

                    if (leader.IsAliveAndHas<PlayerMarker>())
                        ++playerToxinsEmitted;
                }

                if (amountEmitted < Constants.MAXIMUM_AGENT_EMISSION_AMOUNT / 2)
                {
                    soundEffectPlayer
                        .PlaySoundEffect("res://assets/sounds/soundeffects/microbe-release-toxin-low.ogg");
                }
                else
                {
                    soundEffectPlayer.PlaySoundEffect("res://assets/sounds/soundeffects/microbe-release-toxin.ogg");
                }
            }

            // TODO: some of the checks above part are already implemented as extension for PlayerMicrobeInput
            // (so could share a bit of code for checking if ready to shoot yet)

            // Cooldown time is inversely proportional to the amount of agent vacuoles (with specialization multiplier).
            control.AgentEmissionCooldown =
                ToxinCooldownWithToxicity(organelles.AgentVacuoleCount, organelles.AverageToxinToxicity,
                    specializationBonus);
        }
    }

    private float ToxinCooldownWithToxicity(int vacuoleCount, float toxicity, float specializationBonus)
    {
        if (toxicity < 0)
        {
            // High-firerate
            return Constants.AGENT_EMISSION_COOLDOWN / (vacuoleCount * specializationBonus) *
                (1.0f - 0.5f * Math.Abs(toxicity));
        }

        if (toxicity > 0)
        {
            // Low-firerate
            return Constants.AGENT_EMISSION_COOLDOWN / (vacuoleCount * specializationBonus) * (1 + toxicity);
        }

        // No modification from default
        return Constants.AGENT_EMISSION_COOLDOWN / (vacuoleCount * specializationBonus);
    }

    private float EmissionAmountWithToxicity(float toxicity)
    {
        if (toxicity < 0)
        {
            // High-firerate, low emission amount
            return Constants.MAXIMUM_AGENT_EMISSION_AMOUNT * (1.0f + toxicity * 0.5f);
        }

        if (toxicity > 0)
        {
            // Low-firerate, high emission amount
            return Constants.MAXIMUM_AGENT_EMISSION_AMOUNT * (1.0f + toxicity);
        }

        return Constants.MAXIMUM_AGENT_EMISSION_AMOUNT;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void DecreaseTimeCountdownValue(ref float countdownValue, float delta)
    {
        // Reduce agent emission cooldown
        // TODO: is it faster to check than to just blindly always subtract delta here?
        countdownValue -= delta;
        if (countdownValue < 0)
            countdownValue = 0;
    }
}
