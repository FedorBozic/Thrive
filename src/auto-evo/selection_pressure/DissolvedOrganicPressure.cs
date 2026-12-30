namespace AutoEvo;

using System;
using System.Collections.Generic;
using SharedBase.Archive;
using Mutant = CommonMutationFunctions.Mutant;

/// <summary>
///   Uptake of the accessible, small organic molecules in a patch. Treat imported material
///   as a carbon substrate for existing catabolic machinery. It is never a glucose cloud.
/// </summary>
public sealed class DissolvedOrganicPressure : SelectionPressure
{
    public const ushort SERIALIZATION_VERSION = 1;

    public const double AccessibleFraction = 0.5;

    // Fixed energy prices are retained for the legacy miche comparison only.
    public const double ProcessingFraction = 0.25;
    public const double NetYield = ResourceSupply.EnergyPerBiomass * (1 - ProcessingFraction);

    public DissolvedOrganicPressure() : base(1, [new IncreaseTransport()])
    {
    }

    public override LocalizedString Name => new LocalizedString("DISSOLVED_ORGANIC_MATTER");
    public override ushort CurrentArchiveVersion => SERIALIZATION_VERSION;

    public override ArchiveObjectType ArchiveObjectType =>
        (ArchiveObjectType)ThriveArchiveObjectType.DissolvedOrganicPressure;

    public static DissolvedOrganicPressure ReadFromArchive(ISArchiveReader reader, ushort version, int referenceId)
    {
        if (version is > SERIALIZATION_VERSION or <= 0)
            throw new InvalidArchiveVersionException(version, SERIALIZATION_VERSION);

        var instance = new DissolvedOrganicPressure();
        reader.ReadFloat();
        instance.ReadBasePropertiesFromArchive(reader, 1);
        return instance;
    }

    public static double Uptake(double dissolved, int expression, double exposed, double processing)
    {
        if (dissolved <= 0 || expression <= 0 || exposed <= 0 || processing <= 0)
            return 0;

        double transport = 9 * exposed * expression / (expression + 5.0);
        double saturation = dissolved / (dissolved + 120);
        return Math.Min(transport * NetYield, processing) * saturation;
    }

    public override float GetEnergy(Patch patch)
    {
        return (float)(patch.CurrentSnapshot.OrganicMatter.Dissolved * AccessibleFraction * NetYield);
    }

    public override float Score(Species species, Patch patch, SimulationCache cache)
    {
        return ImportScore(species, patch, cache, false);
    }

    internal static float ImportScore(Species species, Patch patch, SimulationCache cache, bool particles)
    {
        if (species is not MicrobeSpecies { IsBacteria: true } cell || cell.Morphology.OrganicShare <= 0 ||
            (particles && cell.Morphology.HydrolaseShare <= 0))
        {
            return 0;
        }

        var shape = cell.Morphology;
        double exposed = Exposure(cell, cache);

        // Use glycolytic throughput only as a processing limit. No ambient glucose is required
        // or withdrawn by this path. High expression saturates both transport and catabolism.
        float catabolism = cache.GetCatabolicCapacity(cell, patch.Biome, out float pumping);

        // Light can maintain an inward gradient in dilute water. Apply it to the
        // effective substrate concentration, leaving maximum throughput unchanged.
        var stock = patch.CurrentSnapshot.OrganicMatter;
        double concentration = stock.Dissolved * Photosynthesis.PumpTransport(pumping);
        double dissolved = Uptake(concentration, shape.OrganicShare, exposed,
            ResourceSupply.EnergyPerCatabolicCapacity * catabolism);
        if (shape.HydrolaseShare <= 0)
            return (float)dissolved;

        // The same transporters and catabolic machinery handle both kinds of soluble substrate.
        // Surface digestion saturates with enzyme investment and with local particle abundance.
        double contact = stock.Particulate / (stock.Particulate + 160);
        double hydrolysis = DissolvedOrganics.ExpressionFactor(shape.HydrolaseShare, contact);
        double load = concentration / (concentration + 120) + hydrolysis;
        double capacity = Math.Min(9 * exposed * shape.OrganicShare / (shape.OrganicShare + 5.0) * NetYield,
            ResourceSupply.EnergyPerCatabolicCapacity * catabolism);
        return (float)((particles ? capacity * hydrolysis : dissolved) / Math.Max(1, load));
    }

    // Captured biomass per second. Count only private hydrolysate against the transporters.
    // The reservoir is charged for gross hydrolysis when an award is actually used.
    internal static (double Dissolved, double Particles) ImportRates(Species species, Patch patch,
        SimulationCache cache, float pumping, bool hydrolysis)
    {
        if (species is not MicrobeSpecies { IsBacteria: true, Morphology.OrganicShare: > 0 } cell)
            return default;

        var shape = cell.Morphology;
        var stock = patch.CurrentSnapshot.OrganicMatter;
        double dissolved = DissolvedOrganics.Saturation(stock.Dissolved * AccessibleFraction *
            Photosynthesis.PumpTransport(pumping));
        double particles = hydrolysis ?
            DissolvedOrganics.ExpressionFactor(shape.HydrolaseShare, stock.Particulate / (stock.Particulate + 160)) : 0;
        double rate = DissolvedOrganics.MaximumRate(shape.OrganicShare, Exposure(cell, cache)) /
            Math.Max(1, dissolved + particles);
        return (rate * dissolved, rate * particles);
    }

    private static double Exposure(MicrobeSpecies cell, SimulationCache cache)
    {
        var shape = cell.Morphology;
        var budget = cache.GetPhysiology(cell);
        float area = shape.SurfaceArea / default(MorphologySettings).SurfaceArea;
        float coverage = 1 / Math.Max(1, budget.MembraneLoad);
        double contacts = 1 - 1.0 / cell.ColonySize;
        return area * coverage * cell.MembraneType.ResourceAbsorptionFactor *
            (1 - contacts * (cell.CompactColony ? 0.22 : 0.10));
    }

    internal sealed class IncreaseTransport : IMutationStrategy<Species>
    {
        public bool Repeatable => false;

        public List<Mutant>? MutationsOf(Species baseSpecies, double mp, bool lawk, Random random,
            BiomeConditions biomeToConsider, SimulationCache cache)
        {
            if (baseSpecies is not MicrobeSpecies { IsBacteria: true, PlayerSpecies: false } cell)
                return null;

            var shape = cell.Morphology;
            if (shape.OrganicShare >= 15)
                return null;

            var next = shape with { OrganicShare = Math.Min(15, shape.OrganicShare + 5) };
            if (next.HydrolaseShare > next.HydrolaseLimit)
                return null;

            double cost = shape.MutationCostTo(next);
            if (cost > mp)
                return null;

            var mutant = cell.Clone(true);
            mutant.Morphology = next;
            return [new Mutant(mutant, mp - cost)];
        }
    }
}
