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
    ///   Colour of light scattered in the water, applied only to the background
    /// </summary>
    public Color WaterColour = Colors.White;

    public float LightShaftStrength = 0.55f;

    [JsonIgnore]
    public PackedScene? ParticleEffectScene;

    public string InternalName { get; set; } = null!;

    public void Check(string name)
    {
        if (LightShaftStrength is < 0 or > 1)
            throw new InvalidRegistryDataException(name, GetType().Name, "Light shaft strength must be in [0, 1]");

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
    ///   Visual proxy for suspended minerals, evaluated when entering a patch or returning from the editor.
    ///   The surface ocean has no iron spawns of its own, so sample connected waters as well.
    /// </summary>
    internal static float CalculateMineralHaze(Patch patch)
    {
        // Events such as global glaciation replace the water with a different environment.
        if (patch.Background != patch.BiomeTemplate.Background)
            return 0;

        float influence = patch.BiomeType switch
        {
            BiomeType.Epipelagic => 1.0f,
            BiomeType.Mesopelagic => 0.65f,
            BiomeType.Bathypelagic => 0.3f,
            BiomeType.Abyssopelagic => 0.15f,
            _ => 0,
        };

        if (influence == 0 || !patch.Biome.TryGetCompound(Compound.Oxygen, CompoundAmountType.Biome, out var oxygen))
            return 0;

        float iron = IronDensity(patch);
        float nearby = 0;
        foreach (var neighbour in patch.Adjacent)
            nearby += IronDensity(neighbour);

        if (patch.Adjacent.Count > 0)
            iron += nearby / patch.Adjacent.Count;

        // Use spawn frequency so a rare large rock doesn't dominate. One typical iron-bearing patch
        // supplies about 0.00008. Leave some haze in isolated anoxic water and let oxygen clear it
        // well before modern levels, even if the neighbouring water is still rich in iron.
        float minerals = 0.45f + 0.55f * iron / (iron + 0.000025f);
        const float start = Constants.MIN_OXYGEN_BEFORE_OXIDATION;
        float oxidation = MathUtils.SmoothStep((oxygen.Ambient - start) / (0.15f - start));
        return influence * minerals * (1 - oxidation);
    }

    private static float IronDensity(Patch patch)
    {
        float density = 0;
        foreach (var chunk in patch.Biome.Chunks.Values)
        {
            if (chunk.Density > 0 && chunk.Compounds != null &&
                chunk.Compounds.TryGetValue(Compound.Iron, out var iron) && iron.Amount > 0)
            {
                density += chunk.Density;
            }
        }

        return density;
    }
}
