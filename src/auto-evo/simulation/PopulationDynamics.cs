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
    ///   Calculates the energy cost of an individual of a species. Used to calculate populations from total gained
    ///   energy per species.
    /// </summary>
    /// <returns>Cost of individual population unit of a species</returns>
    public static float CalculateIndividualCost(Species species, BiomeConditions biomeConditions,
        SimulationCache cache)
    {
        if (species is not MicrobeSpecies and not MulticellularSpecies)
        {
            throw new ArgumentException("Unhandled species type passed");
        }

        var energyBalanceInfo = cache.GetEnergyBalanceForSpecies(species, biomeConditions);

        float cost = energyBalanceInfo.TotalConsumptionStationary + energyBalanceInfo.TotalMovement
            * species.Behaviour.Activity / Constants.MAX_SPECIES_ACTIVITY;

        return CalculateIndividualCost(species, cost, energyBalanceInfo.Maintenance.OrganicTransport);
    }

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

    /// <summary>
    ///   Fraction of a target removed in one day at the given initial fractional loss rate.
    ///   Integrate dB/dt = -C B / (K + B) from the opening pool, with C set by that rate.
    ///   A zero pool gives the dilute limit (constant risk per remaining cell).
    /// </summary>
    public static double PreyLossFraction(double pool, double rate)
    {
        if (rate <= 0)
            return 0;

        // Solve for x = -log(remaining fraction). With q = K / (K + pool), the integral is
        // q x + (1 - q) (1 - exp(-x)) = rate. Its slope is positive and decreasing, so Newton
        // from the opening rate approaches the root from below.
        const double half = ResourceSupply.HuntingHalfSaturation;
        double dilute = half / (half + pool);

        // Invert rate = loss + q (loss² / 2 + loss³ / 3 + ...) directly for rare encounters.
        // Subtracting exp(-x) from one can otherwise erase a fractional catch entirely.
        if (rate < 1e-4)
            return rate * (1 - dilute * rate * (0.5 + rate * (1.0 / 3 - dilute / 2)));

        double x = rate;
        for (int i = 0; i < 48 && x < 38; ++i)
        {
            double loss = -double.ExpM1(-x);
            double error = rate - (dilute * x + (1 - dilute) * loss);
            if (error <= rate * 1e-13 + 1e-16)
                return Math.Min(loss, rate);

            x += error / (dilute + (1 - dilute) * (1 - loss));
        }

        // At x >= 38 the remaining fraction rounds away in double precision.
        return Math.Min(rate, -double.ExpM1(-x));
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

    internal static float CalculateIndividualCost(Species species, float cost, float organicTransport)
    {
        // Pay for the mature cell and for synthesis associated with balanced turnover and
        // leakage. Only supported survivors can release that material (see OrganicMatterFlux).
        if (species is MicrobeSpecies { IsBacteria: true } cell)
        {
            // Replace the cellular import expense with its population equivalent after the biomass floor.
            cost -= organicTransport;
            cost *= 1 + 0.15f * (cell.BiomassPerCell - 1);
            if (cell.Morphology.OrganicShare > 0)
            {
                // Limit biomass supported by recycled food even for unusually cheap large cells.
                cost = Math.Max(cost, (float)ResourceSupply.EnergyPerBiomass * cell.BiomassPerCell);
                cost += CellularMaintenance.TransportCost(cell.Morphology.OrganicShare, cell.BiomassPerCell);

                // Secreted enzymes must be replaced even if no particle is found.
                cost += 0.015f * cell.Morphology.HydrolaseShare * cell.BiomassPerCell;
            }
        }

        var rates = OrganicMatterFlux.Reference;
        float mass = species is MicrobeSpecies microbe ? microbe.BiomassPerCell :
            species.GetPredationTargetSizeFactor();
        return cost + (float)((rates.Turnover + rates.Leakage) * ResourceSupply.EnergyPerBiomass * mass);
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
