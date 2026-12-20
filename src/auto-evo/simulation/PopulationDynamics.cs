namespace AutoEvo;

using System;

/// <summary>
///   One demographic step in a patch. Capacity measures the abundance supported by the current
///   energy allocation. Existing cells can survive a shortfall, but only surplus supports recruitment.
/// </summary>
public static class PopulationDynamics
{
    // Game generations span many cell divisions. These are net rates per Auto-Evo step.
    private const double MaximumRecruitmentPerCell = 2;

    public static long Capacity(float energy, float cost)
    {
        if (!float.IsFinite(energy) || !float.IsFinite(cost) || energy <= 0 || cost <= 0)
            return 0;

        var supported = energy / cost;
        return supported >= long.MaxValue ? long.MaxValue : (long)supported;
    }

    public static long Advance(long initial, long capacity, long killed = 0)
    {
        long population = BeforeViability(initial, capacity, killed);
        return population >= Constants.AUTO_EVO_MINIMUM_VIABLE_POPULATION ? population : 0;
    }

    /// <summary>
    ///   Keep a minimum representative sample if its actual concentration is affordable. This may
    ///   retain a dilute resident but cannot increase its physical yield or admit a new founder.
    ///   Without renewable support, recycling alone must not sustain its own minimum sample.
    /// </summary>
    public static long ResidentCapacity(float energy, float cost, double scale, double renewableSupport)
    {
        long capacity = Capacity(energy, cost);
        const int minimum = Constants.AUTO_EVO_MINIMUM_VIABLE_POPULATION;
        if (renewableSupport > 0 && capacity < minimum && scale is > 0 and < 1 && float.IsFinite(energy) &&
            cost > 0 && energy / (double)cost >= minimum * scale)
        {
            return minimum;
        }

        return capacity;
    }

    /// <summary>
    ///   Advance living cells per microlitre after splitting and predation. Recruitment needs surviving
    ///   cells and vacant capacity. One quarter of an unsupported excess carries into the next interval.
    ///   Finite mineral food can extend that reprieve to one half without creating permanent support.
    /// </summary>
    public static double AdvanceDensity(double surviving, double target, double depositShare)
    {
        if (surviving <= 0)
            return 0;

        if (target <= surviving)
            return target + (surviving - target) * (0.25 + 0.25 * Math.Clamp(depositShare, 0, 1));

        double potential = MaximumRecruitmentPerCell * surviving;
        double vacancies = target - surviving;
        return surviving + potential * vacancies / (potential + vacancies);
    }

    // Test a rare innovation at up to one cell/µL. A smaller parent still keeps three quarters.
    internal static double MinorityDensity(double density)
    {
        return Math.Min(1, density / 4);
    }

    /// <summary>
    ///   Choose a representative sample after dividing concentrations. Rounding here must never
    ///   give a daughter more standing biomass, uptake or reproductive support.
    /// </summary>
    internal static long RepresentativeSample(double density)
    {
        if (!double.IsFinite(density) || density <= 0)
            return 0;

        return density >= long.MaxValue ? long.MaxValue :
            Math.Max(Constants.AUTO_EVO_MINIMUM_VIABLE_POPULATION, (long)Math.Ceiling(density));
    }

    internal static double Support(float energy, float cost)
    {
        return float.IsFinite(energy) && energy > 0 && float.IsFinite(cost) && cost > 0 ?
            energy / (double)cost : 0;
    }

    // Keep the census threshold separate from observed mortality in the laboratory.
    internal static long BeforeViability(long initial, long capacity, long killed)
    {
        if (initial <= 0)
            return 0;

        ArgumentOutOfRangeException.ThrowIfNegative(capacity);

        long population;
        if (capacity > initial)
        {
            // Smoothly limit recruitment by both reproductive potential and vacant capacity.
            // Round towards capacity so small integer populations can still reach equilibrium.
            long vacancies = capacity - initial;
            double potential = MaximumRecruitmentPerCell * initial;
            long recruits = (long)Math.Ceiling(potential * vacancies / (potential + vacancies));
            population = initial + Math.Min(recruits, vacancies);
        }
        else
        {
            // Half the unsupported cells survive this step. Repeated shortages eventually clear a patch.
            population = capacity + (initial - capacity) / 2;
        }

        // Recruitment and hunting both use opening cohorts. Charge the catch once, before
        // applying the local viability threshold, so births cannot hide predation deaths.
        ArgumentOutOfRangeException.ThrowIfNegative(killed);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(killed, population);
        return population - killed;
    }
}
