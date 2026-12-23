using System;
using Newtonsoft.Json;
using ThriveScriptsShared;

/// <summary>
///   Global coefficients of the dissolved-water balance. Concentrations are µM, oxygen is
///   a fraction and ferric supply is µM/day. Individual loads and mixing belong to the biome.
/// </summary>
internal sealed class MarineChemistryParameters
{
    [JsonRequired]
    public double IronLossPerDay { get; init; }

    [JsonRequired]
    public double SulfideLossPerDay { get; init; }

    [JsonRequired]
    public double AmmoniaLossPerDay { get; init; }

    [JsonRequired]
    public double PhosphateLossPerDay { get; init; }

    [JsonRequired]
    public double SurfaceAmmoniaEscapePerDay { get; init; }

    [JsonRequired]
    public double AmmoniaPKa { get; init; }

    [JsonRequired]
    public double HydrogenEscapePerDay { get; init; }

    [JsonRequired]
    public double SurfaceHydrogenEscapePerDay { get; init; }

    [JsonRequired]
    public double HydrogenOxidationPerDay { get; init; }

    [JsonRequired]
    public double MaximumOxidationPerDay { get; init; }

    [JsonRequired]
    public double OxygenHalfSaturation { get; init; }

    [JsonRequired]
    public double OxidationExponent { get; init; }

    [JsonRequired]
    public double MaximumPhosphateCapturePerDay { get; init; }

    [JsonRequired]
    public double FerricHalfSaturation { get; init; }

    [JsonRequired]
    public double IronHalfSaturation { get; init; }

    [JsonRequired]
    public double IronSulfideContactPerDay { get; init; }

    [JsonRequired]
    public double ShelteredIronSulfideContactPerDay { get; init; }

    [JsonRequired]
    public double MaximumPlumeCoverage { get; init; }

    [JsonRequired]
    public double ReferenceMixingPerDay { get; init; }

    public void Check()
    {
        // Positive background loss keeps the connected equilibrium defined in an isolated
        // basin, even when no consumer is present. Conditional losses can be disabled.
        Require(IronLossPerDay, nameof(IronLossPerDay));
        Require(SulfideLossPerDay, nameof(SulfideLossPerDay));
        Require(AmmoniaLossPerDay, nameof(AmmoniaLossPerDay));
        Require(PhosphateLossPerDay, nameof(PhosphateLossPerDay));
        Require(HydrogenEscapePerDay, nameof(HydrogenEscapePerDay));
        Require(SurfaceHydrogenEscapePerDay, nameof(SurfaceHydrogenEscapePerDay));
        Require(AmmoniaPKa, nameof(AmmoniaPKa), 14);
        Require(OxygenHalfSaturation, nameof(OxygenHalfSaturation));
        Require(OxidationExponent, nameof(OxidationExponent), double.MaxValue);
        if (Math.Pow(OxygenHalfSaturation, OxidationExponent) == 0)
        {
            throw new InvalidRegistryDataException("marine_chemistry", nameof(MarineChemistryParameters),
                "The oxidation curve is undefined at zero oxygen");
        }

        Require(FerricHalfSaturation, nameof(FerricHalfSaturation), double.MaxValue);
        Require(IronHalfSaturation, nameof(IronHalfSaturation), double.MaxValue);
        Require(MaximumPlumeCoverage, nameof(MaximumPlumeCoverage));
        Require(ReferenceMixingPerDay, nameof(ReferenceMixingPerDay), double.MaxValue);

        Require(MaximumOxidationPerDay, nameof(MaximumOxidationPerDay), allowZero: true);
        Require(MaximumPhosphateCapturePerDay, nameof(MaximumPhosphateCapturePerDay), allowZero: true);
        Require(IronSulfideContactPerDay, nameof(IronSulfideContactPerDay), allowZero: true);
        Require(ShelteredIronSulfideContactPerDay, nameof(ShelteredIronSulfideContactPerDay), allowZero: true);
        Require(SurfaceAmmoniaEscapePerDay, nameof(SurfaceAmmoniaEscapePerDay), allowZero: true);

        // H2 also has a mobile biological fraction and up to 1% export in a day.
        Require(HydrogenOxidationPerDay, nameof(HydrogenOxidationPerDay),
            0.99 - AutoEvo.ResourceSupply.MobileFraction - Math.Max(HydrogenEscapePerDay, SurfaceHydrogenEscapePerDay),
            true);
    }

    private static void Require(double value, string field, double maximum = 1, bool allowZero = false)
    {
        if (!double.IsFinite(value) || value < 0 || (!allowZero && value == 0) || value > maximum)
        {
            throw new InvalidRegistryDataException("marine_chemistry", nameof(MarineChemistryParameters),
                $"Invalid {field} ({value})");
        }
    }
}
