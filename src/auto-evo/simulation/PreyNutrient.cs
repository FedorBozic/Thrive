namespace AutoEvo;

using System;

/// <summary>
///   One element in the diet of a local cohort, in pmol/µL per representative day.
///   Interception of a lethal injection is fixed before limiting carbon use. Ordinary prey
///   are only killed in proportion to the fraction of food the hunter actually consumes.
/// </summary>
internal struct PreyNutrient
{
    private double ordinary;
    private double intercepted;

    [Flags]
    public enum Recovery
    {
        Energy = 0,
        Nitrogen = 1,
        Phosphorus = 2,
        Combined = Nitrogen | Phosphorus,
    }

    public void Offer(double amount, bool injected)
    {
        if (injected)
        {
            intercepted += amount;
        }
        else
        {
            ordinary += amount;
        }
    }

    // For C supported cells out of E energy-funded cells the material constraint is
    // C * quota <= water + intercepted + ordinary * C / E. Solve directly so that
    // conventional kills, water and nutrient credits agree even when both elements bind.
    public readonly double Limit(double waterLimit, double quota, double energy)
    {
        if (quota <= 0 || energy <= 0 || (ordinary <= 0 && intercepted <= 0))
            return waterLimit;

        double residual = quota - ordinary / energy;
        return residual > 0 ? (waterLimit * quota + intercepted) / residual : double.PositiveInfinity;
    }

    public readonly double Used(double quota, double capacity, double fraction)
    {
        return Math.Min(quota * capacity, intercepted + ordinary * fraction);
    }

    public readonly double WaterDemand(double quota, double capacity, double energy)
    {
        return Math.Max(0, quota * capacity - intercepted - (energy > 0 ? ordinary * (capacity / energy) : 0));
    }
}
