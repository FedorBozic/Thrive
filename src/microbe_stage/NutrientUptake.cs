using System;

/// <summary>
///   Transport across one cell's membrane. Specialisation trades the slope at trace concentrations
///   for the maximum rate in a plume. The same machinery handles background and cloud material.
/// </summary>
public readonly struct NutrientUptake
{
    public const int MaximumBias = 3;

    private readonly BacterialGeometry? geometry;
    private readonly double capacity;

    public NutrientUptake(float efficiency, BacterialGeometry? geometry)
    {
        this.geometry = geometry;
        capacity = efficiency * (geometry?.Area ?? 1);
    }

    public static double Turnover(int bias)
    {
        return Math.Pow(2, Math.Clamp(bias, -MaximumBias, MaximumBias) / (double)MaximumBias);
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
        double turnover = definition.ID switch
        {
            Compound.Ammonia => geometry?.AmmoniaTurnover ?? 1,
            Compound.Phosphates => geometry?.PhosphateTurnover ?? 1,
            _ => geometry?.OtherNutrientTurnover ?? 1,
        };

        return new Kinetics(capacity * turnover * curve.MaximumRate,
            curve.HalfSaturation * turnover * turnover * turnover);
    }

    public readonly record struct Kinetics(double MaximumRate, double HalfSaturation)
    {
        public double Rate(double micromolar)
        {
            return micromolar > 0 ? MaximumRate * micromolar / (micromolar + HalfSaturation) : 0;
        }
    }
}
