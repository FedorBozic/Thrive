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
