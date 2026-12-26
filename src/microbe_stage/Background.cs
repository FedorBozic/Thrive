using System;
using System.Collections.Generic;
using Godot;
using Newtonsoft.Json;
using ThriveScriptsShared;

/// <summary>
///   Background in the microbe stage, needs to have 4 layers (textures)
/// </summary>
public class Background : IRegistryType
{
    [JsonRequired]
    public List<string> Textures = null!;

    public string? ParticleEffect;

    /// <summary>
    ///   Selects the scenery and suspended material. This follows background replacements
    ///   such as glaciation. Custom backgrounds can leave it unset for plain water.
    /// </summary>
    public BiomeType? VisualBiome;

    /// <summary>
    ///   Colour of light scattered in the water, used by the backdrop and suspended debris
    /// </summary>
    public Color WaterColour = Colors.White;

    public float LightShaftStrength = 0.55f;

    /// <summary>
    ///   Baseline scattering before the contributions from minerals, rust and blooms.
    /// </summary>
    public float Turbidity = 0.12f;

    public float CausticStrength;

    [JsonIgnore]
    public PackedScene? ParticleEffectScene;

    public string InternalName { get; set; } = null!;

    public void Check(string name)
    {
        if (VisualBiome is { } biome && !Enum.IsDefined(biome))
            throw new InvalidRegistryDataException(name, GetType().Name, "Unknown visual biome");

        if (LightShaftStrength is < 0 or > 1)
            throw new InvalidRegistryDataException(name, GetType().Name, "Light shaft strength must be in [0, 1]");

        if (Turbidity is < 0 or > 1 || CausticStrength is < 0 or > 1)
            throw new InvalidRegistryDataException(name, GetType().Name, "Water optics strengths must be in [0, 1]");

        if (Textures == null || Textures.Count != 4)
        {
            throw new InvalidRegistryDataException(name, GetType().Name,
                "Background needs 4 layers");
        }
    }

    /// <summary>
    ///   Checks that resource paths are valid. This doesn't preload the images as they are big and there are a lot of
    ///   them.
    /// </summary>
    public void Resolve(SimulationParameters parameters)
    {
        _ = parameters;

#if DEBUG
        foreach (var resource in Textures)
        {
            if (!ResourceLoader.Exists(resource))
            {
                throw new InvalidRegistryDataException(InternalName, GetType().Name,
                    "Background contains non-existent image: " + resource);
            }
        }
#endif
        if (ParticleEffect != null)
            ParticleEffectScene = GD.Load<PackedScene>(ParticleEffect);
    }

    /// <summary>
    ///   Suspended minerals and plankton, evaluated when entering a patch or returning from the editor.
    ///   The surface ocean has no iron spawns of its own, so sample connected waters as well.
    /// </summary>
    internal static WaterHaze CalculateWaterHaze(Patch patch)
    {
        // Events such as global glaciation replace the water with a different environment.
        if (patch.Background != patch.BiomeTemplate.Background)
            return default;

        var bloom = Photosynthesis.CalculateBloom(patch);
        float influence = patch.BiomeType switch
        {
            // The same suspended minerals colour a much shorter column in a pool.
            BiomeType.Tidepool => 0.28f,
            BiomeType.Epipelagic => 1.0f,
            BiomeType.Mesopelagic => 0.65f,
            BiomeType.Bathypelagic => 0.3f,
            BiomeType.Abyssopelagic => 0.15f,
            _ => 0,
        };

        if (influence == 0 || !patch.Biome.TryGetCompound(Compound.Oxygen, CompoundAmountType.Biome, out var oxygen))
            return new WaterHaze(0, 0, bloom);

        float iron = patch.Biome.IronDensity();
        float nearby = 0;
        foreach (var neighbour in patch.Adjacent)
            nearby += neighbour.Biome.IronDensity();

        if (patch.Adjacent.Count > 0)
            iron += nearby / patch.Adjacent.Count;

        // Use spawn frequency so a rare large rock doesn't dominate. One typical iron-bearing patch
        // supplies about 0.00008. Leave some haze in isolated anoxic water and let oxygen clear it
        // well before modern levels, even if the neighbouring water is still rich in iron.
        float supply = iron / (iron + 0.000025f);
        float minerals = 0.45f + 0.55f * supply;
        const float start = Constants.MIN_OXYGEN_BEFORE_OXIDATION;
        float oxidation = MathUtils.SmoothStep((oxygen.Ambient - start) / (0.15f - start));
        float rust = RecentPrecipitation(patch, oxygen.Ambient) * Math.Min(1, supply * 1.4f);

        // The fresh ferric pulse is already a measured local flux. It does not need oxygen
        // or a second weighting by the iron left in solution.
        double deposited = patch.CurrentSnapshot.FerricPrecipitate;
        rust = Math.Min(1, rust + 0.35f * (float)(deposited / (deposited + 1)));
        return new WaterHaze(influence * minerals * (1 - oxidation), influence * rust, bloom);
    }

    private static float RecentPrecipitation(Patch patch, float oxygen)
    {
        // Use only increases through the iron oxidation window. Stable oxygen, even at high
        // concentrations, doesn't continually produce new sediment. History is newest first.
        const int settlingGenerations = 6;
        float suspended = 0;
        float newer = OxidizedFraction(oxygen);
        for (int i = 0; i < Math.Min(patch.History.Count, settlingGenerations); ++i)
        {
            if (!patch.History[i].Biome.TryGetCompound(Compound.Oxygen, CompoundAmountType.Biome, out var previous))
                break;

            float older = OxidizedFraction(previous.Ambient);

            // Editor entry applies chemistry just before auto-evo records the current snapshot.
            // Give both newest intervals full weight to avoid dimming a fresh pulse on return.
            float age = (i - 1.0f) / (settlingGenerations - 1);
            suspended += Math.Max(0, newer - older) * (1 - MathUtils.SmoothStep(age));
            newer = older;
        }

        return Math.Min(1, suspended * 1.65f);

        static float OxidizedFraction(float amount)
        {
            const float threshold = Constants.MIN_OXYGEN_BEFORE_OXIDATION;
            return MathUtils.SmoothStep((amount - threshold) / (0.10f - threshold));
        }
    }

    internal readonly record struct WaterHaze(float Minerals, float Rust, Vector4 Bloom);
}
