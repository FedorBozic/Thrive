namespace AutoEvo;

using System;

/// <summary>
///   Estimated production in one accepted local cohort, before migration and player adjustments.
///   Counts are cells. Material is in units of newborn ancestral biomass, never ATP or cloud stock.
///   This observation does not add food to the world.
/// </summary>
public readonly record struct OrganicMatterFlux(double UnitMass, double Recruits, double ShortfallDeaths,
    double BelowThreshold, double Replacements, double Ingested, double GrazingResidue, double Leakage,
    double Dissolved, double Particulate, double Production)
{
    // Scenario assumptions per population step. These are not measured biological constants.
    public static Rates Reference => new(0.10, 0.02, 0.70, 0.35);

    /// <summary>
    ///   Separate overlapping births and deaths from changes visible between censuses. The
    ///   supported survivors can turn over even at equilibrium. Never replace a killed cell
    ///   twice or assume that cells removed by the numerical viability floor became corpses.
    /// </summary>
    public static OrganicMatterFlux Estimate(double opening, double capacity, double killed, double unitMass,
        Rates rates, bool settled = false, double unrecovered = 0, double? injectorKills = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(opening);
        ArgumentOutOfRangeException.ThrowIfNegative(capacity);
        ArgumentOutOfRangeException.ThrowIfNegative(killed);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(killed, opening);
        ArgumentOutOfRangeException.ThrowIfNegative(unrecovered);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(unrecovered, killed);
        if (!double.IsFinite(unitMass) || unitMass <= 0)
            throw new ArgumentOutOfRangeException(nameof(unitMass));

        if (!Fraction(rates.Turnover) || !Fraction(rates.Leakage) ||
            !Fraction(rates.Ingestion) || !Fraction(rates.Soluble))
        {
            throw new ArgumentOutOfRangeException(nameof(rates));
        }

        double remaining = settled ? capacity : PopulationDynamics.BeforeViability(opening, capacity, killed);
        double belowThreshold = remaining <= PopulationDynamics.Resolution ? remaining : 0;
        double recruits = Math.Max(0, remaining - (opening - killed));
        double deaths = Math.Max(0, opening - killed - remaining);
        double supported = Math.Min(capacity, Math.Min(opening - killed, remaining - belowThreshold));

        // Equal replacement births and deaths cancel in the census. Live release requires
        // additional synthesis. It is reported separately so it can be excluded from projections.
        double replacements = supported * rates.Turnover;
        double leakage = supported * unitMass * rates.Leakage;
        double captured = killed * unitMass;

        // Metabolically priced kills already report the carbon used after all limits.
        // Ordinary catches and historical controls still use the fixed ingestion split.
        double ingested;
        if (injectorKills is { } injected)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(injected, unrecovered);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(injected, killed);
            ingested = ((killed - injected) * rates.Ingestion + (injected - unrecovered)) * unitMass;
        }
        else
        {
            ingested = (killed - unrecovered) * unitMass * rates.Ingestion;
        }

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
