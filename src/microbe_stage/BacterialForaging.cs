using System;
using System.Collections.Generic;
using Arch.Core;
using Arch.Core.Extensions;
using Components;
using Godot;

/// <summary>
///   Routine nutrient seeking. All bearings come from the live receptor or the cell's
///   own displacement. No knowledge of outlet positions, competing cells or future renewal.
/// </summary>
internal static class BacterialForaging
{
    // Workers only need these during a single decision. Never share the cell's growth
    // accounting dictionaries with the UI or the reproduction system.
    [ThreadStatic]
    private static Dictionary<Compound, float>? total;

    [ThreadStatic]
    private static Dictionary<Compound, float>? gathered;

    public static void Act(in Entity entity, ref MicrobeAI ai, ref WorldPosition position, ref MicrobeControl control,
        ref OrganelleContainer organelles, in Health health, CompoundBag bag, MicrobeSpecies cell,
        CompoundCloudSystem clouds, ForagingRules rules, bool sessile)
    {
        var here = position.Position;
        var facing = position.Rotation * Vector3.Forward;
        control.SetMoveSpeed(0);
        control.LookAtPoint = here + facing * 10;
        ai.TargetPosition = here;

        // An existing cell can still have the previous phenotype until its next division.
        bool swimmer = organelles.ThrustComponents is { Count: > 0 } ||
            entity.Get<CellProperties>().Morphology.StrokeStrength > 0;
        if (sessile || cell.Foraging == ForagingStrategy.Drift || !swimmer || !entity.Has<ReproductionStatus>())
        {
            return;
        }

        var receptor = Chemoreception.Target(organelles.Organelles?.Organelles);
        var strategy = ForagingRules.WithReceptor(cell.Foraging, receptor);
        if (strategy == ForagingStrategy.Drift)
            return;

        var costs = total ??= new Dictionary<Compound, float>();
        var paid = gathered ??= new Dictionary<Compound, float>();
        organelles.CalculateTotalReproductionCompounds(entity, cell, costs);
        organelles.CalculateAlreadyAbsorbedCompounds(ref entity.Get<ReproductionStatus>(), entity, cell, paid);
        var growth = new Growth(Nutrient(Compound.Ammonia), Nutrient(Compound.Phosphates),
            bag.GetCompoundAmount(Compound.ATP), health.CurrentHealth, health.MaxHealth);

        var memory = ai.Foraging ??= new Memory(rules, here);
        var target = Decide(memory, strategy, clouds, receptor, here, facing, growth);
        var direction = target - here;
        direction.Y = 0;
        if (growth.ATP <= rules.MinimumATP || direction.LengthSquared() <= rules.StopDistance * rules.StopDistance)
            return;

        ai.TargetPosition = target;
        control.LookAtPoint = target;
        control.MovementDirection = position.Rotation.Inverse() * direction.Normalized() * rules.Thrust;
        memory.Swimming = true;

        Requirement Nutrient(Compound compound)
        {
            float cost = costs.GetValueOrDefault(compound);
            float used = paid.GetValueOrDefault(compound);
            float usable = Math.Max(0, bag.GetCompoundAmount(compound) -
                Constants.ORGANELLE_GROW_STORAGE_MUST_HAVE_AT_LEAST);
            return new Requirement(cost - used > usable + MathUtils.EPSILON, cost > 0 ? used / cost : 1);
        }
    }

    internal static Vector3 Decide(Memory memory, ForagingStrategy strategy, CompoundCloudSystem clouds,
        Compound receptor, Vector3 here, Vector3 facing, Growth growth)
    {
        var rules = memory.Rules;
        if (strategy == ForagingStrategy.Drift)
            return here;

        bool senseNitrogen = receptor == Compound.Ammonia;
        bool needed = senseNitrogen ? growth.Nitrogen.Needed :
            receptor == Compound.Phosphates && growth.Phosphate.Needed;
        if (strategy == ForagingStrategy.FollowSignal)
            return needed ? Chemoreception.Sense(clouds, here, receptor)?.Position ?? here : here;

        var drift = here - memory.Previous;
        memory.Previous = here;
        double nitrogen = Chemoreception.LocalFraction(clouds, here, Compound.Ammonia, out double normalN);
        double phosphate = Chemoreception.LocalFraction(clouds, here, Compound.Phosphates, out double normalP);
        if (!growth.Nitrogen.Needed)
            nitrogen = double.PositiveInfinity;
        if (!growth.Phosphate.Needed)
            phosphate = double.PositiveInfinity;

        double worst = Math.Min(nitrogen, phosphate);
        if (worst >= rules.SettleAt)
        {
            memory.Searching = false;
            memory.Recovering = false;
        }

        if (memory.Recovering)
            return here;

        if (!memory.Searching && worst < rules.LeaveBelow)
        {
            memory.Searching = true;
            memory.Start = memory.Clock;
            memory.NextReview = memory.Clock + rules.FirstReviewSeconds;
            memory.NextSample = memory.NextReview - 2 * rules.ReviewSeconds;
            memory.Earlier = memory.PreviousGrowth = growth;
            memory.PreviousATP = memory.ATPSum = 0;
            memory.PreviousSamples = memory.Samples = 0;
            memory.Heading = drift.LengthSquared() > MathUtils.EPSILON ? drift.Normalized() : facing;
            memory.Origin = here;
            memory.CheckMotion = memory.Clock + 2;
        }

        double local = senseNitrogen ? nitrogen : phosphate;
        double normal = senseNitrogen ? normalN : normalP;
        if (!memory.Searching)
        {
            if (strategy == ForagingStrategy.Hybrid && needed && local < rules.ApproachBelow &&
                Chemoreception.Sense(clouds, here, receptor) is { } early &&
                early.There.Total - early.Here.Total >= normal * rules.MinimumGain)
            {
                return early.Position;
            }

            return here;
        }

        var cue = needed && local < rules.SettleAt ? Chemoreception.Sense(clouds, here, receptor) : null;
        bool useful = cue is { } signal && signal.There.Total >= normal * rules.SettleAt;
        if (Abandon(memory, growth, phosphate < nitrogen, useful))
        {
            memory.Searching = false;
            memory.Recovering = true;
            return here;
        }

        if (cue.HasValue)
        {
            memory.Heading = (cue.Value.Position - here).Normalized();
            return cue.Value.Position;
        }

        if (memory.Clock >= memory.CheckMotion)
        {
            if ((here - memory.Origin).Dot(memory.Heading) < 1)
                memory.Heading = memory.Heading.Rotated(Vector3.Up, MathF.PI * 0.5f);

            memory.Origin = here;
            memory.CheckMotion = memory.Clock + 2;
        }

        return here + memory.Heading * Chemoreception.Range;
    }

    private static bool Abandon(Memory memory, Growth current, bool phosphate, bool useful)
    {
        var rules = memory.Rules;
        if (memory.Clock - memory.Start >= rules.MaximumSearchSeconds)
            return true;

        memory.ATPSum += current.ATP;
        ++memory.Samples;
        if (memory.Clock < memory.NextSample)
            return false;

        // Keep two intervals of observations. Start sampling before the first review so
        // progress made near departure cannot sustain a stalled search indefinitely.
        var earlier = memory.Earlier;
        float mean = (memory.ATPSum + memory.PreviousATP) / (memory.Samples + memory.PreviousSamples);
        memory.Earlier = memory.PreviousGrowth;
        memory.PreviousGrowth = current;
        memory.PreviousATP = memory.ATPSum;
        memory.PreviousSamples = memory.Samples;
        memory.ATPSum = 0;
        memory.Samples = 0;
        memory.NextSample += rules.ReviewSeconds;
        if (memory.Clock < memory.NextReview)
            return false;

        // Project the last two review intervals' health loss over one more interval.
        float gain = phosphate ? current.Phosphate.Fraction - earlier.Phosphate.Fraction :
            current.Nitrogen.Fraction - earlier.Nitrogen.Fraction;
        float projected = current.Health - Math.Max(0, earlier.Health - current.Health) / 2;
        memory.NextSample = memory.NextReview = memory.Clock + rules.ReviewSeconds;
        return projected < current.MaxHealth * rules.HealthReserve || mean < rules.ATPReserve ||
            (!useful && gain < rules.MinimumProgress &&
                (current.Nitrogen.Fraction + current.Phosphate.Fraction) / 2 < rules.NearDivision);
    }

    internal readonly record struct Requirement(bool Needed, float Fraction);

    internal readonly record struct Growth(Requirement Nitrogen, Requirement Phosphate, float ATP,
        float Health, float MaxHealth);

    internal sealed class Memory(ForagingRules rules, Vector3 position)
    {
        public readonly ForagingRules Rules = rules;
        public Vector3 Previous = position;
        public bool Swimming;
        public bool Searching;
        public bool Recovering;
        public Vector3 Heading;
        public Vector3 Origin;
        public float Clock;
        public float Start;
        public float CheckMotion;
        public float NextReview;
        public float NextSample;
        public Growth Earlier;
        public Growth PreviousGrowth;
        public float ATPSum;
        public float PreviousATP;
        public int Samples;
        public int PreviousSamples;
    }
}
