using System;
using Newtonsoft.Json;
using ThriveScriptsShared;

/// <summary>
///   What one game unit measures. Only dissolved material can be divided by cell water to infer a free concentration.
/// </summary>
public enum CompoundQuantity
{
    Uncalibrated,
    Dissolved,
    Reserve,
    GrowthQuota,
    Substrate,
    Polymer,
    OrganicCarbon,
    Charge,
    GasFraction,
    Micromolar,
    LightIntensity,
    HeatCredit,
    RadiationExposure,
}

/// <summary>
///   Conversions for storage limits and lab estimates. The scale stays fixed when a cell changes size.
///   Environmental requirements, charges and heat credits have no molecular conversion.
/// </summary>
public sealed class CompoundCalibration
{
    [JsonProperty(Required = Required.Always)]
    public CompoundQuantity Quantity { get; init; }

    [JsonProperty(Required = Required.Always)]
    public string Basis { get; init; } = string.Empty;

    public double? AttomolesPerUnit { get; init; }

    public void Check(string name, bool environmental)
    {
        bool molecular = Quantity is CompoundQuantity.Dissolved or CompoundQuantity.Reserve or
            CompoundQuantity.GrowthQuota or CompoundQuantity.Substrate or CompoundQuantity.Polymer or
            CompoundQuantity.OrganicCarbon;
        bool condition = Quantity is CompoundQuantity.GasFraction or CompoundQuantity.Micromolar or
            CompoundQuantity.LightIntensity;

        if (!Enum.IsDefined(Quantity) || Quantity == CompoundQuantity.Uncalibrated ||
            string.IsNullOrWhiteSpace(Basis) || environmental != condition)
        {
            throw new InvalidRegistryDataException(name, nameof(CompoundCalibration),
                "Invalid physical quantity, basis or environmental classification");
        }

        if (molecular != AttomolesPerUnit.HasValue ||
            (AttomolesPerUnit is { } scale && (!double.IsFinite(scale) || scale <= 0)))
        {
            throw new InvalidRegistryDataException(name, nameof(CompoundCalibration),
                "Only molecular equivalents require a finite positive attomole conversion");
        }
    }

    /// <summary>
    ///   For substrates this measures processed material, and for growth quotas the element incorporated.
    /// </summary>
    public double ToAttomoles(double amount)
    {
        return amount * (AttomolesPerUnit ?? throw new InvalidOperationException("No molar scale for " + Quantity));
    }

    public double FromAttomoles(double attomoles)
    {
        return attomoles / (AttomolesPerUnit ?? throw new InvalidOperationException("No molar scale for " + Quantity));
    }

    /// <summary>
    ///   Returns no rate for a condition or a non-molecular process entry. Speed is in gameplay seconds.
    /// </summary>
    public double? AttomolesPerSecond(double coefficient, double speed)
    {
        return AttomolesPerUnit * coefficient * speed;
    }

    public double DissolvedMillimolar(double amount, BacterialGeometry geometry)
    {
        if (Quantity != CompoundQuantity.Dissolved)
            throw new InvalidOperationException("Cannot infer free concentration for " + Quantity);

        // One attomole per femtoliter is one millimolar.
        return ToAttomoles(amount) / geometry.WaterFemtoliters;
    }
}
