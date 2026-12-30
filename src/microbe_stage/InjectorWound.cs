using System;
using Arch.Core;
using Arch.Core.Extensions;
using AutoEvo;
using Components;
using Godot;

/// <summary>
///   A single lethal injection. The two points are relative to the actual cells, even when
///   a colony provides the physics body. Once contact breaks, the opportunity is gone.
/// </summary>
internal sealed class InjectorWound(Entity attacker, Vector3 port, Vector3 impact, float reach)
{
    public readonly Vector3 Port = port;
    public readonly Vector3 Impact = impact;
    public readonly float Reach = reach;

    public Entity Attacker { get; private set; } = attacker;

    // The soluble part is already accessible. Surface digestion exposes some of the rest.
    // Auto-Evo uses this share for the first jet before estimating public scavenging.
    public static double OrganicFraction(int transport, int hydrolases)
    {
        double soluble = OrganicMatterFlux.Reference.Soluble;
        double digestion = DissolvedOrganics.ExpressionFactor(hydrolases);
        return DissolvedOrganics.ExpressionFactor(transport) * (soluble + (1 - soluble) * digestion);
    }

    public void Feed(in Entity victim, OrganelleRelease release, float previous)
    {
        if (!Attacker.IsAliveAndHas<CompoundStorage>() || !InContact(victim))
        {
            Attacker = Entity.Null;
            return;
        }

        // Check contact even before the jet opens. Clip both ends of a long simulation tick.
        const float start = CytoplasmSpill.Start;
        const float end = OrganelleReleaseHelpers.FirstRelease;
        float from = Math.Max(previous, start);
        float duration = Math.Min(release.Progress, end) - from;
        if (duration <= 0)
            return;

        ref var organelles = ref Attacker.Get<OrganelleContainer>();
        var geometry = organelles.Organelles?.BacterialGeometry;
        var shape = geometry?.Shape ?? default;
        double share = OrganicFraction(shape.OrganicShare, shape.HydrolaseShare);

        // Size, the wall, digestive enzymes and occupied engulfing space still apply.
        // Even a hunter that can handle a whole fragment must take the jet into its bag.
        ref var prey = ref victim.Get<Engulfable>();
        ref var engulfer = ref Attacker.Get<Engulfer>();
        float size = prey.AdjustedEngulfSize;
        if (engulfer.CanEngulf && engulfer.EngulfingSize >= size * Constants.ENGULF_SIZE_RATIO_REQ &&
            engulfer.UsedEngulfingCapacity + size < engulfer.EngulfStorageSize &&
            organelles.CanDigestObject(ref prey) == DigestCheckResult.Ok)
        {
            share = 1;
        }

        if (share <= 0)
            return;

        // Spread the accessible share over the jet. Express this tick's portion relative
        // to what is left so small meals give the same total at different tick rates.
        double exposed = share * (from - start) / (end - start);
        double portion = share * duration / (end - start) / (1 - exposed);
        double seconds = duration / Constants.MEMBRANE_DISSOLVE_SPEED;
        var bag = Attacker.Get<CompoundStorage>().Compounds;
        var uptake = new NutrientUptake(Attacker.Get<CompoundAbsorber>().AbsorptionRate, geometry);
        Transfer(Compound.Glucose);
        Transfer(Compound.Ammonia);
        Transfer(Compound.Phosphates);

        void Transfer(Compound compound)
        {
            if (!release.Compounds.TryGetValue(compound, out float remaining) || remaining <= 0)
                return;

            // The concentrated jet saturates uptake. Rejected material stays in the corpse.
            double rate = uptake.For(SimulationParameters.GetCompound(compound)).MaximumRate;
            float offer = (float)Math.Min(remaining * portion, rate * seconds * share);
            float taken = bag.AddCompound(compound, Math.Min(remaining, offer), false, "CONTRACTILE_INJECTOR");
            release.Compounds[compound] = Math.Max(0, remaining - taken);
        }
    }

    private bool InContact(in Entity victim)
    {
        if (Attacker.Get<Health>() is { Dead: true } or { CurrentHealth: <= 0 } ||
            Attacker.Get<Engulfable>().PhagocytosisStep != PhagocytosisPhase.None ||
            Attacker.Get<OrganelleContainer>().Injector == null || !Attacker.Has<CompoundAbsorber>())
        {
            return false;
        }

        ref var hunter = ref Attacker.Get<WorldPosition>();
        ref var target = ref victim.Get<WorldPosition>();
        var mouth = target.Position + target.Rotation * Impact;
        var collar = hunter.Position + hunter.Rotation * Port;
        return collar.DistanceSquaredTo(mouth) <= Reach * Reach;
    }
}
