namespace AutoEvo;

/// <summary>
///   Recurring support for the last accepted community. Density is in cells per microlitre.
///   The other values are fractions of the awarded diet that local flows can sustain.
/// </summary>
internal readonly record struct HabitatSupport(bool Assessed, double Density, double Iron, double Sulfide,
    double Dissolved, double Particulate, double Phosphate, double Hydrogen = 1)
{
    // One selection interval can draw down finite stocks. Give current conditions and recurring
    // supply equal weight until the rate of adjustment between censuses is better constrained.
    public double Throughput(ResourceSupply source, ref double ironFraction)
    {
        if (!Assessed || source.IsPrey || source.Chunk != null || source.Compound == Compound.Glucose)
            return 1;

        double fraction = 1;
        if (source.Organic is DissolvedOrganicPressure)
        {
            fraction = Dissolved;
        }
        else if (source.Organic is ParticulateOrganicPressure)
        {
            fraction = Particulate;
        }
        else if (source.Compound == Compound.Hydrogen)
        {
            fraction = Hydrogen;
        }
        else if (source.Compound == Compound.Hydrogensulfide)
        {
            fraction = Sulfide;
        }
        else if (source.Compound == Compound.Iron)
        {
            fraction = Iron;
        }
        else if (source.Compound == Compound.Sunlight && ironFraction > 0)
        {
            // Preserve the iron-independent component of a mixed photosystem.
            double retained = ironFraction * (1 + Iron * Phosphate);
            double total = retained + (1 - ironFraction) * (1 + Phosphate);
            ironFraction = retained / total;
            return total * 0.5;
        }

        return (1 + fraction * Phosphate) * 0.5;
    }
}
