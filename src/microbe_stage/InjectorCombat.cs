using System;
using Arch.Core;
using Arch.Core.Extensions;
using Components;
using Godot;
using Systems;

/// <summary>
///   Resolve the short stroke against stationary Jolt bodies between the physics wait and the threaded update.
///   Each cell pays for and rebuilds its own injector. Colony members share the leader's toggle.
/// </summary>
internal sealed class InjectorCombat
{
    private const float StrokeLength = 0.588f;

    private static readonly QueryDescription Query = new QueryDescription().WithAll<MicrobeControl, OrganelleContainer,
        Health, CellProperties, SpeciesMember, Engulfable, CompoundStorage>();

    private readonly PhysicsRayWithUserData[] hits = new PhysicsRayWithUserData[32];

    public float EnergyCostMultiplier { get; set; } = 1;

    /// <summary>
    ///   The shared button shows the first injector that will be ready, even if the leader lacks one.
    /// </summary>
    public static bool TryGetCooldown(Entity leader, out float remainingFraction)
    {
        var next = leader.Get<OrganelleContainer>().Injector;
        float remaining = next != null ? leader.Get<MicrobeControl>().InjectorCooldown : float.PositiveInfinity;
        if (leader.Has<MicrobeColony>() && remaining > 0)
        {
            foreach (var member in leader.Get<MicrobeColony>().ColonyMembers)
            {
                if (member == leader || !member.IsAliveAndHas<OrganelleContainer>() ||
                    member.Get<OrganelleContainer>().Injector is not { } injector)
                {
                    continue;
                }

                float cooldown = member.Get<MicrobeControl>().InjectorCooldown;
                if (cooldown >= remaining)
                    continue;

                remaining = cooldown;
                next = injector;
                if (remaining <= 0)
                    break;
            }
        }

        // Compare seconds before normalizing for the HUD. Members can have different rebuild speeds.
        remainingFraction = next != null && remaining > 0 ? remaining / Cycle.From(next).Duration : 0;
        return next != null;
    }

    public static float Damage(IReadOnlyPositionedOrganelle injector, int armor)
    {
        int penetration = injector.Definition.PenetrationSlider!.Level(injector.Upgrades);
        var strength = injector.Definition.PayloadStrengthSlider!;
        float damage = strength.PayloadDamage(strength.Level(injector.Upgrades));

        // Each remaining AP stops one fifth of the payload. A stronger payload cannot pierce a full block.
        int remainingArmor = Math.Clamp(armor - penetration, 0, 5);
        return damage * (5 - remainingArmor) / 5;
    }

    public void Update(MicrobeWorldSimulation simulation, float delta)
    {
        var tick = new Tick(this, simulation, delta);
        simulation.EntitySystem.InlineEntityQuery<Tick, MicrobeControl, OrganelleContainer>(Query, ref tick);
    }

    internal float AdvanceCycle(float remaining, float delta, CompoundBag compounds, Cycle cycle)
    {
        // Contraction and discarding the spent sheath finish even if the cell has no energy.
        float passive = Math.Min(delta, Math.Max(0, remaining - cycle.ReassemblyDuration));
        remaining -= passive;
        float assembly = Math.Min(remaining, delta - passive);
        if (assembly <= 0)
            return remaining;

        float cost = cycle.ReassemblyATP * EnergyCostMultiplier * assembly / cycle.ReassemblyDuration;
        if (cost > 0)
            assembly *= compounds.TakeCompound(Compound.ATP, cost, "CONTRACTILE_INJECTOR", true) / cost;

        return remaining - assembly < MathUtils.EPSILON ? 0 : remaining - assembly;
    }

    private static (Vector3 Position, Quaternion Rotation) BodyFrame(MicrobeWorldSimulation simulation, Entity cell)
    {
        if (!cell.Has<MicrobeColonyMember>())
            return simulation.PhysicalWorld.ReadBodyPosition(cell.Get<Physics>().Body!);

        var leader = cell.Get<MicrobeColonyMember>().ColonyLeader;
        var (position, rotation) = simulation.PhysicalWorld.ReadBodyPosition(leader.Get<Physics>().Body!);
        ref var attachment = ref cell.Get<AttachedToEntity>();
        return (position + rotation * attachment.RelativePosition, rotation * attachment.RelativeRotation);
    }

    private void UpdateCell(MicrobeWorldSimulation simulation, Entity cell, ref MicrobeControl control,
        ref OrganelleContainer organelles, float delta)
    {
        if (organelles.Injector is not { } injector)
        {
            if (control.InjectorArmed && !TryGetCooldown(cell, out _))
                control.InjectorArmed = false;

            if (control.InjectorCooldown > 0)
            {
                control.InjectorCooldown = 0;
                control.InjectorBlockFraction = 0;
                control.InjectorFiringSite = 0;
            }

            return;
        }

        if (cell.Get<Health>().Dead || cell.Get<Engulfable>().PhagocytosisStep != PhagocytosisPhase.None)
            return;

        var model = injector.OrganelleGraphics as ContractileInjector;
        if (control.InjectorCooldown > 0)
        {
            var cycle = Cycle.From(injector);
            control.InjectorCooldown = AdvanceCycle(control.InjectorCooldown, delta,
                cell.Get<CompoundStorage>().Compounds, cycle);
            if (control.InjectorCooldown <= 0)
                control.InjectorBlockFraction = 0;

            model?.ShowCycle(injector.OrganelleAnimation!, cycle.AnimationTime(control.InjectorCooldown),
                control.InjectorBlockFraction, control.InjectorFiringSite);
            if (control.InjectorCooldown > 0)
                return;
        }

        var leader = cell.Has<MicrobeColonyMember>() ? cell.Get<MicrobeColonyMember>().ColonyLeader : cell;
        if (!leader.IsAliveAndHas<Physics>() || !leader.Get<MicrobeControl>().InjectorArmed ||
            !leader.Get<Physics>().IsBodyEffectivelyEnabled() || model == null || model.Attachments.Count == 0)
        {
            return;
        }

        bool ai = leader.Has<MicrobeAI>();
        if (ai && (!simulation.RunAI || CheatManager.NoAI))
            return;

        var (position, rotation) = BodyFrame(simulation, cell);

        // Stable site order breaks ties. A block also consumes this cell's entire cycle.
        var scale = cell.Get<CellProperties>().GetVisualScale();
        for (int i = 0; i < model.Attachments.Count; ++i)
        {
            // Use the same port and bent frame as the visible tube, including individual size variation.
            var port = model.Attachments[i].Transform;
            var start = position + rotation * (scale * port.Origin);
            var reach = rotation * (scale * port.Basis.Z * -StrokeLength);
            var target = FirstBody(simulation, cell, start, reach, out float fraction);
            if (!target.IsAliveAndHas<OrganelleContainer>() || target == leader ||
                (target.Has<MicrobeColonyMember>() && target.Get<MicrobeColonyMember>().ColonyLeader == leader) ||
                target.Get<SpeciesMember>().ID == cell.Get<SpeciesMember>().ID || target.Get<Health>().Dead ||
                target.Get<Engulfable>().PhagocytosisStep != PhagocytosisPhase.None)
            {
                continue;
            }

            float damage = Damage(injector, target.Get<OrganelleContainer>().ArmorPoints);
            if (ai && damage <= 0)
                continue;

            if (damage > 0)
            {
                ref var health = ref target.Get<Health>();
                float before = health.CurrentHealth;
                health.DealMicrobeDamage(ref target.Get<CellProperties>(), target, damage,
                    "contractileInjector", HealthHelpers.GetInstantKillProtectionThreshold(target));

                // Death processing runs later. A second injector can hit the same body before
                // Health.Dead is set. Only the actual lethal transition owns the tear.
                if (before > 0 && health.CurrentHealth <= 0)
                {
                    var victim = BodyFrame(simulation, target);
                    var impact = victim.Rotation.Inverse() * (start + reach * fraction - victim.Position);
                    target.Get<OrganelleContainer>().Wound = new InjectorWound(cell, scale * port.Origin,
                        impact, reach.Length());

                    if (ai)
                    {
                        // End the charge on contact, even when the next decision is several ticks away.
                        ref var steering = ref leader.Get<MicrobeControl>();
                        steering.Sprinting = false;
                        steering.SetMoveSpeed(0);
                        leader.Get<MicrobeAI>().RuptureWait = OrganelleReleaseHelpers.FirstRelease /
                            Constants.MEMBRANE_DISSOLVE_SPEED + Constants.MICROBE_AI_THINK_INTERVAL;
                    }
                }
            }

            control.InjectorFiringSite = i;
            control.InjectorCooldown = Cycle.From(injector).Duration;
            control.InjectorBlockFraction = damage > 0 ? 0 : Math.Max(0.001f, fraction);
            model.ShowCycle(injector.OrganelleAnimation!, 0, control.InjectorBlockFraction, i);
            return;
        }
    }

    private Entity FirstBody(MicrobeWorldSimulation simulation, Entity cell, Vector3 start, Vector3 reach,
        out float fraction)
    {
        var closest = Entity.Null;
        fraction = float.MaxValue;
        int count = simulation.PhysicalWorld.CastRayGetAllHits(start, reach, hits);
        for (int i = 0; i < count; ++i)
        {
            ref readonly var hit = ref hits[i];
            var body = hit.BodyEntity;
            if (hit.HitFraction >= fraction || body == default || !body.IsAliveAndNotNull() ||
                body.Has<ToxinDamageSource>())
            {
                continue;
            }

            // Ray hits carry the raw sub-shape ID. A pilus is not a cell wall, and the colony
            // leader's wall may be different from the wall under the tip.
            if (body.Has<MicrobePhysicsExtraData>())
            {
                ref var extra = ref body.Get<MicrobePhysicsExtraData>();
                if (extra.TotalShapeCount > 1)
                {
                    if (body.Get<PhysicsShapeHolder>().Shape is not { } shape)
                        continue;

                    uint index = shape.GetSubShapeIndexFromData(hit.SubShapeData);
                    if (extra.IsSubShapePilus(index))
                        continue;

                    if (body.Has<MicrobeColony>())
                    {
                        if (!body.Get<MicrobeColony>().GetMicrobeFromSubShape(ref extra, index, out var member))
                            continue;

                        body = member;
                    }
                }
            }

            // A friendly cell or a solid obstacle occludes anything behind it.
            if (body == cell)
                continue;

            closest = body;
            fraction = hit.HitFraction;
        }

        return closest;
    }

    /// <summary>
    ///   The stroke and shedding follow ContractileInjector.tscn at normal speed. Each speed upgrade
    ///   raises both the rate of reassembly and the total ATP needed for one complete sheath.
    /// </summary>
    internal readonly record struct Cycle(float Rate)
    {
        public const float BaseDuration = 2.5f;
        private const float SpentDuration = 1.16f;

        public float ReassemblyDuration => (BaseDuration - SpentDuration) / Rate;
        public float Duration => SpentDuration + ReassemblyDuration;
        public float ReassemblyATP => 0.25f * Rate;

        public static Cycle From(IReadOnlyPositionedOrganelle injector)
        {
            var speed = injector.Definition.ReassemblySpeedSlider!;
            return new Cycle(speed.Factor(speed.Level(injector.Upgrades)));
        }

        public float AnimationTime(float remaining)
        {
            return remaining > ReassemblyDuration ? Duration - remaining : BaseDuration - remaining * Rate;
        }
    }

    private readonly struct Tick(InjectorCombat combat, MicrobeWorldSimulation simulation, float delta)
        : IForEachWithEntity<MicrobeControl, OrganelleContainer>
    {
        public void Update(Entity entity, ref MicrobeControl control, ref OrganelleContainer organelles)
        {
            combat.UpdateCell(simulation, entity, ref control, ref organelles, delta);
        }
    }
}
