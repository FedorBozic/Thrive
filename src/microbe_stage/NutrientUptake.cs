using System;

/// <summary>
///   Additional ammonia and phosphate capture sites improve uptake from dilute water.
///   Background and clouds share the same downstream processing capacity.
/// </summary>
public readonly struct NutrientUptake
{
    public const int MaximumCapture = 3;

    private readonly BacterialGeometry? geometry;
    private readonly double capacity;

    public NutrientUptake(float efficiency, BacterialGeometry? geometry)
    {
        this.geometry = geometry;
        capacity = efficiency * (geometry?.Area ?? 1);
    }

    /// <summary>
    ///   Fractional gain in the dilute limit. Start at half the diffusion ceiling and add
    ///   one basal set of capture sites per level, using the Berg-Purcell capture fraction.
    /// </summary>
    public static double CaptureBonus(int level)
    {
        return level / (level + 2.0);
    }

    public static float MembraneFraction(int level)
    {
        return 0.10f * level / MaximumCapture;
    }

    /// <summary>
    ///   Bag units per gameplay second. The provisional half-saturation concentrations are in µM
    ///   of external water. Storage and the amount of accessible water limit actual transfers.
    /// </summary>
    public double Rate(Compound compound, double micromolar)
    {
        return For(SimulationParameters.GetCompound(compound)).Rate(micromolar);
    }

    public Kinetics For(CompoundDefinition definition)
    {
        var curve = definition.Uptake ?? throw new ArgumentException("Missing uptake kinetics", nameof(definition));
        double bonus = definition.ID switch
        {
            Compound.Ammonia => geometry?.AmmoniaCaptureBonus ?? 0,
            Compound.Phosphates => geometry?.PhosphateCaptureBonus ?? 0,
            _ => 0,
        };

        return new Kinetics(capacity * curve.MaximumRate, curve.HalfSaturation) { DiluteBonus = bonus };
    }

    public readonly record struct Kinetics(double MaximumRate, double HalfSaturation)
    {
        internal double DiluteBonus { get; init; }

        public double Rate(double micromolar)
        {
            if (!(micromolar > 0))
                return 0;

            double rate = MaximumRate * micromolar / (micromolar + HalfSaturation);
            if (DiluteBonus == 0)
                return rate;

            // Divert DiluteBonus / 9 of the existing capacity to sites with tenfold affinity.
            // Combining the two saturation curves keeps the same maximum for rapid feeding.
            return rate * (1 + DiluteBonus / (1 + 10 * micromolar / HalfSaturation));
        }
    }
}
