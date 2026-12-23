namespace AutoEvo;

using System;

/// <summary>
///   One demographic step in a patch. Capacity measures the abundance supported by the current
///   energy allocation. Existing cells can survive a shortfall, but only surplus supports recruitment.
/// </summary>
public static class PopulationDynamics
{
    // Match the absolute resolution of the coupled renewal solver. This is not a minimum colony size.
    public const double Resolution = 1e-12;

    // Game generations span many cell divisions. These are net rates per Auto-Evo step.
    private const double MaximumRecruitmentPerCell = 2;

    /// <summary>
    ///   Reciprocal mean wait for ATP, ammonia and phosphate. An unavailable requirement blocks division.
    /// </summary>
    public static double ReproductiveRate(double division, double surplus, double nitrogen, double uptake,
        double phosphorus, double phosphate)
    {
        if (surplus <= 0 || uptake <= 0 || phosphate <= 0)
            return 0;

        double seconds = division / surplus + nitrogen / uptake + phosphorus / phosphate;
        return double.IsFinite(seconds) && seconds > 0 ? 3 / seconds : 0;
    }

    public static double Capacity(float energy, float cost)
    {
        return float.IsFinite(energy) && energy > 0 && float.IsFinite(cost) && cost > 0 ?
            energy / (double)cost : 0;
    }

    public static double Advance(double initial, double capacity, double killed = 0)
    {
        double density = BeforeViability(initial, capacity, killed);
        return density > Resolution ? density : 0;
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

    // Account for a single catch before growth. Dilute populations can lose a fraction of a cell/µL.
    internal static double BeforeViability(double initial, double capacity, double killed)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(capacity);
        ArgumentOutOfRangeException.ThrowIfNegative(killed);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(killed, initial);
        return AdvanceDensity(initial - killed, capacity, 0);
    }
}
