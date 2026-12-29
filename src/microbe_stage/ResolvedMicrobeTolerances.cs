/// <summary>
///   Resolved values of how the environment affects a specific microbe species in a patch
/// </summary>
public struct ResolvedMicrobeTolerances
{
    public float ProcessSpeedModifier;
    public float OsmoregulationModifier;
    public float SliderOsmoregulationAdditionalModifier;
    public float HealthModifier;
    public float? PreferredPh;
    public MembraneTemperature? BacterialTemperature;
    public float ExcessPermeability;

    public readonly float MaintenanceMultiplier => OsmoregulationModifier + SliderOsmoregulationAdditionalModifier;
}

/// <summary>
///   Water temperature and the effective bacterial tolerance band in °C. Outside the band, model
///   membrane disruption with a larger effect on the hot side. This changes passive leakage only.
/// </summary>
public readonly record struct MembraneTemperature(float Water, float Minimum, float Maximum)
{
    public float DegreesOutsideTolerance => Water - System.Math.Clamp(Water, Minimum, Maximum);
}
