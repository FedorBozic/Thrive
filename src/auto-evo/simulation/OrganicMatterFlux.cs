namespace AutoEvo;

using System;

/// <summary>
///   Estimated production in one accepted local cohort, before migration and player adjustments.
///   Counts are cells. Material is in units of newborn ancestral biomass, never ATP or cloud stock.
///   This observation does not add food to the world.
/// </summary>
public readonly record struct OrganicMatterFlux(double UnitMass, long Recruits, long ShortfallDeaths,
    long BelowThreshold, double Replacements, double Ingested, double GrazingResidue, double Leakage,
    double Dissolved, double Particulate, double Production)
{
    // Scenario assumptions per population step. These are not measured biological constants.
    public static Rates Reference => new(0.10, 0.02, 0.70, 0.35);

    /// <summary>
    ///   Separate overlapping births and deaths from changes visible between censuses. The
    ///   supported survivors can turn over even at equilibrium. Never replace a killed cell
    ///   twice or assume that cells removed by the numerical viability floor became corpses.
    /// </summary>
    public static OrganicMatterFlux Estimate(long opening, long capacity, long killed, double unitMass, Rates rates)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(opening);
        ArgumentOutOfRangeException.ThrowIfNegative(capacity);
        ArgumentOutOfRangeException.ThrowIfNegative(killed);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(killed, opening);
        if (!double.IsFinite(unitMass) || unitMass <= 0)
            throw new ArgumentOutOfRangeException(nameof(unitMass));

        if (!Fraction(rates.Turnover) || !Fraction(rates.Leakage) ||
            !Fraction(rates.Ingestion) || !Fraction(rates.Soluble))
        {
            throw new ArgumentOutOfRangeException(nameof(rates));
        }

        long remaining = PopulationDynamics.BeforeViability(opening, capacity, killed);
        long belowThreshold = remaining < Constants.AUTO_EVO_MINIMUM_VIABLE_POPULATION ? remaining : 0;
        long recruits = Math.Max(0, remaining - (opening - killed));
        long deaths = Math.Max(0, opening - killed - remaining);
        long supported = Math.Min(capacity, Math.Min(opening - killed, remaining - belowThreshold));

        // Equal replacement births and deaths cancel in the census. Live release requires
        // additional synthesis. It is reported separately so it can be excluded from projections.
        double replacements = supported * rates.Turnover;
        double leakage = supported * unitMass * rates.Leakage;
        double captured = killed * unitMass;
        double ingested = captured * rates.Ingestion;
        double residue = captured - ingested;
        double debris = (deaths + replacements) * unitMass + residue;
        double soluble = debris * rates.Soluble;
        double production = (recruits + replacements) * unitMass + leakage;

        return new OrganicMatterFlux(unitMass, recruits, deaths, belowThreshold, replacements,
            ingested, residue, leakage, soluble + leakage, debris - soluble, production);
    }

    private static bool Fraction(double value)
    {
        return value is >= 0 and <= 1;
    }

    public readonly record struct Rates(double Turnover, double Leakage, double Ingestion, double Soluble);
}
