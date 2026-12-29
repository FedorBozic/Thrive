namespace AutoEvo;

using System;

/// <summary>
///   ATP per cell per second after stationary needs. The requested duty already includes
///   hunting effort. During a shortage the motors deliver the fraction of thrust paid for,
///   as in MovementComponent.PowerMotors. Do not charge a second movement bill for pursuit.
/// </summary>
internal readonly record struct PredationMovement(double Available, float Requested)
{
    // Pair scores outside a community have no local nutrient sample. Use the ordinary
    // activity estimate there, and the inherited foraging policy in a clade budget.
    public static PredationMovement For(Species cell, EnergyBalanceInfoSimple balance)
    {
        return new PredationMovement(balance.TotalProduction - balance.TotalConsumptionStationary,
            balance.TotalMovement * (cell.Behaviour.Activity / Constants.MAX_SPECIES_ACTIVITY));
    }

    public double Paid(double reassembly = 0)
    {
        return Math.Min(Requested, Math.Max(0, Available - reassembly));
    }

    public float Power(double reassembly = 0)
    {
        return Requested > 0 ? (float)(Paid(reassembly) / Requested) : 1;
    }
}
