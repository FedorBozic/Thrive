using System;
using Godot;

/// <summary>
///   A three-band light budget in red, green, blue order. Sunlight already tracks intensity,
///   so the spectrum describes only the relative number of photons available in each band.
/// </summary>
public static class Photosynthesis
{
    // Approximate photon shares for a Sun-like parent star. The reference yield keeps the
    // existing green processes at their original rates in unfiltered sunlight.
    private static readonly Vector3 SolarSpectrum = new(0.36f, 0.35f, 0.29f);
    private static readonly float ReferenceYield = SolarSpectrum.Dot(Absorption(Pigment.Green));

    public enum Pigment
    {
        None,
        Green,
        Red,
        Purple,
    }

    public static Vector3 Spectrum(IBiomeConditions biome)
    {
        // Editor resource filters restrict metabolism, but should not change the water itself.
        if (biome is BiomeResourceLimiterAdapter adapter)
            biome = adapter.UnfilteredConditions;

        // Use the biome's daylight level as a proxy for filtering by the water column.
        // Current light varies at night and must only scale intensity.
        if (!biome.TryGetCompound(Compound.Sunlight, CompoundAmountType.Biome, out var sunlight))
            return SolarSpectrum;

        float depth = 1 - MathUtils.SmoothStep((sunlight.Ambient - 0.2f) / 0.8f);
        var transmission = Vector3.One.Lerp(new Vector3(0.06f, 0.48f, 1), depth);

        // Dense suspensions in low-oxygen shallows leave a green transmission window.
        // These are gameplay coefficients, using local iron spawns as a mineral proxy.
        biome.TryGetCompound(Compound.Oxygen, CompoundAmountType.Biome, out var oxygen);
        float minerals = MathUtils.SmoothStep((biome.IronDensity() - 0.00010f) / 0.00004f);
        minerals *= (1 - depth) * (1 - MathUtils.SmoothStep(oxygen.Ambient / 0.10f));
        transmission *= Vector3.One.Lerp(new Vector3(0.28f, 1, 0.22f), minerals);

        var photons = SolarSpectrum * transmission;
        return photons / (photons.X + photons.Y + photons.Z);
    }

    public static float Efficiency(Pigment pigment, IBiomeConditions biome)
    {
        return pigment == Pigment.None ? 1 : Efficiency(pigment, Spectrum(biome));
    }

    public static float Efficiency(Pigment pigment, Vector3 spectrum)
    {
        return pigment == Pigment.None ? 1 : spectrum.Dot(Absorption(pigment)) / ReferenceYield;
    }

    public static void ApplyPigment(ShaderMaterial material, OrganelleDefinition definition,
        IReadOnlyOrganelleUpgrades? upgrades)
    {
        if (!definition.AvailableUpgrades.ContainsKey("pigmentRed"))
            return;

        var processes = upgrades == null ? null : definition.GetUpgradeProcesses(upgrades);
        foreach (var process in processes ?? definition.RunnableProcesses)
        {
            var pigment = process.Process.Pigment;
            if (pigment == Pigment.None)
                continue;

            // Zero restores the original green artwork when a preview model is reused.
            var colour = pigment == Pigment.Green ? Vector3.Zero : Vector3.One - Absorption(pigment);

            // Emphasise the dominant reflected bands to preserve hue under ambient lighting.
            material.SetShaderParameter("pigmentReflection", colour * colour);
            return;
        }
    }

    private static Vector3 Absorption(Pigment pigment)
    {
        return pigment switch
        {
            Pigment.Green => new Vector3(0.95f, 0.25f, 0.91f),
            Pigment.Red => new Vector3(0.07f, 0.78f, 0.96f),
            Pigment.Purple => new Vector3(0.42f, 0.99f, 0.31f),
            _ => throw new ArgumentOutOfRangeException(nameof(pigment)),
        };
    }
}
