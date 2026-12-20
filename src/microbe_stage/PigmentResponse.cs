using System;
using System.Collections.Generic;
using Godot;
using ThriveScriptsShared;

/// <summary>
///   Three-band light budget in red, green, blue order. Sunlight already tracks intensity,
///   so the spectrum describes only the relative number of photons available in each band.
///   Pigment reflection and metabolic yield use the same absorption coefficients.
/// </summary>
public sealed class PigmentResponse
{
    private readonly ProcessModifierDefinition definition;
    private readonly Vector3 solar;
    private readonly Vector3 deep;
    private readonly Vector3 mineral;
    private readonly Vector3 green;
    private readonly Vector3 red;
    private readonly Vector3 purple;
    private readonly float referenceYield;
    private readonly float daylightStart;
    private readonly float daylightWidth;
    private readonly float ironStart;
    private readonly float ironWidth;
    private readonly float oxygenWidth;

    internal PigmentResponse(ProcessModifierDefinition definition, Func<string, float> read)
    {
        this.definition = definition;
        solar = Bands("Solar");
        deep = Bands("Deep");
        mineral = Bands("Mineral");
        green = Bands("GreenAbsorption");
        red = Bands("RedAbsorption");
        purple = Bands("PurpleAbsorption");
        daylightStart = read("DaylightStart");
        daylightWidth = read("DaylightWidth");
        ironStart = read("IronStart");
        ironWidth = read("IronWidth");
        oxygenWidth = read("OxygenWidth");

        // The reference yield keeps green processes at their original rates in unfiltered sunlight.
        referenceYield = solar.Dot(green);
        if (Math.Abs(solar.X + solar.Y + solar.Z - 1) > MathUtils.EPSILON || referenceYield <= MathUtils.EPSILON)
        {
            throw new InvalidRegistryDataException(definition.InternalName, nameof(PigmentResponse),
                "Expected a normalised spectrum and positive reference yield");
        }

        Vector3 Bands(string prefix)
        {
            var value = new Vector3(read(prefix + "Red"), read(prefix + "Green"), read(prefix + "Blue"));
            if (value.X > 1 || value.Y > 1 || value.Z > 1)
            {
                throw new InvalidRegistryDataException(definition.InternalName, nameof(PigmentResponse),
                    prefix + " fractions must be at most one");
            }

            return value;
        }
    }

    public Vector3 Spectrum(IBiomeConditions biome)
    {
        // Editor resource filters restrict metabolism, but should not change the water itself.
        if (biome is BiomeResourceLimiterAdapter adapter)
            biome = adapter.UnfilteredConditions;

        // Use the biome's daylight level as a proxy for filtering by the water column.
        // Current light varies at night and must only scale intensity.
        if (!biome.TryGetCompound(Compound.Sunlight, CompoundAmountType.Biome, out var sunlight))
            return solar;

        float depth = 1 - MathUtils.SmoothStep((sunlight.Ambient - daylightStart) / daylightWidth);
        var transmission = Vector3.One.Lerp(deep, depth);

        // Dense suspensions in low-oxygen shallows leave a green transmission window.
        // These are gameplay coefficients, using local iron spawns as a mineral proxy.
        biome.TryGetCompound(Compound.Oxygen, CompoundAmountType.Biome, out var oxygen);
        float minerals = MathUtils.SmoothStep((biome.IronDensity() - ironStart) / ironWidth);
        minerals *= (1 - depth) * (1 - MathUtils.SmoothStep(oxygen.Ambient / oxygenWidth));
        transmission *= Vector3.One.Lerp(mineral, minerals);

        var photons = solar * transmission;
        return photons / (photons.X + photons.Y + photons.Z);
    }

    public float Efficiency(Photosynthesis.Pigment pigment, IBiomeConditions biome,
        List<ProcessModifierEffect>? effects = null)
    {
        return pigment == Photosynthesis.Pigment.None ? 1 : Efficiency(pigment, Spectrum(biome), effects);
    }

    public float Efficiency(Photosynthesis.Pigment pigment, Vector3 spectrum,
        List<ProcessModifierEffect>? effects = null)
    {
        if (pigment == Photosynthesis.Pigment.None)
            return 1;

        float absorbed = spectrum.Dot(Absorption(pigment));
        float factor = absorbed / referenceYield;
        effects?.Add(new ProcessModifierEffect(definition, absorbed, factor, Compound.Sunlight, referenceYield));
        return factor;
    }

    internal Vector3 Absorption(Photosynthesis.Pigment pigment)
    {
        return pigment switch
        {
            Photosynthesis.Pigment.Green => green,
            Photosynthesis.Pigment.Red => red,
            Photosynthesis.Pigment.Purple => purple,
            _ => throw new ArgumentOutOfRangeException(nameof(pigment)),
        };
    }
}
