using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using ThriveScriptsShared;

public enum ProcessModifierCategory
{
    Capacity,
    Efficiency,
    EnvironmentalResponse,
    EnvironmentalStress,
    Maintenance,
    Substrate,
    Storage,
}

public enum ProcessModifierSource
{
    Expression,
    Development,
    ProteinQuality,
    ProteinBias,
    ProteinLocal,
    TemperatureScore,
    PressureScore,
    OxygenScore,
    OxygenResistance,
    UVScore,
    UVResistance,
    Pigment,
    Ambient,
    Heat,
    Sunlight,
    DissolvedIron,
    DissolvedHydrogen,
    OxygenInhibition,
    PumpActivity,
    BiomeInput,
    SelfSupply,
    Inventory,
    FreeSpace,
}

public enum ProcessModifierTarget
{
    SystemOutput,
    ProcessSpeed,
    Health,
    Osmoregulation,
    ResistanceUpkeep,
    PatchProduction,
    OrganicUptake,
}

public enum ProcessModifierOperation
{
    Multiply,
    Add,
}

public enum ProcessModifierFunction
{
    NormalizedSaturation,
    StageCurve,
    SaturatingBonus,
    SubstrateTradeoff,
    EnvironmentalOptimum,
    ScoreWithBonus,
    ScoreFloor,
    InverseScore,
    CappedCost,
    SpectralYield,
    InputRatio,
    ThermalOptimum,
    SaturatingFraction,
    Inhibition,
    Availability,
}

public enum ProcessModifierFormat
{
    Percentage,
    Multiplier,
}

/// <summary>
///   Description of one biological effect. Only the translated text changes after loading.
///   The registry resolves the parameters once, before any simulation threads start.
/// </summary>
[JsonObject(ItemRequired = Required.Always)]
public sealed class ProcessModifierDefinition : IRegistryType
{
#pragma warning disable 169,649 // Populated by TranslationHelper
    private string? untranslatedName;
    private string? untranslatedDescription;
#pragma warning restore 169,649

    [JsonIgnore]
    public string InternalName { get; private set; } = null!;

    [JsonProperty]
    [TranslateFrom(nameof(untranslatedName))]
    public string Name { get; private set; } = null!;

    [JsonProperty]
    [TranslateFrom(nameof(untranslatedDescription))]
    public string Description { get; private set; } = null!;

    public ProcessModifierCategory Category { get; init; }
    public ProcessModifierTarget Target { get; init; }
    public ProcessModifierOperation Operation { get; init; }
    public ProcessModifierSource Source { get; init; }
    public ProcessModifierFunction Function { get; init; }
    public IReadOnlyDictionary<string, float> Parameters { get; init; } = null!;
    public ProcessModifierDisplay Display { get; init; } = null!;

    string IRegistryType.InternalName
    {
        get => InternalName;
        set => InternalName = value;
    }

    public void Check(string name)
    {
        InternalName = name;
        if (!IsTranslationKey(Name) || !IsTranslationKey(Description))
            throw new InvalidRegistryDataException(name, nameof(ProcessModifierDefinition), "Invalid translation key");

        foreach (var (key, value) in Parameters)
        {
            if (!float.IsFinite(value) || value <= 0)
            {
                throw new InvalidRegistryDataException(name, nameof(ProcessModifierDefinition),
                    $"Expected a positive finite value for {key}");
            }
        }

        TranslationHelper.CopyTranslateTemplatesToTranslateSource(this);
    }

    public void ApplyTranslations()
    {
        TranslationHelper.ApplyTranslations(this);
    }

    private static bool IsTranslationKey(string key)
    {
        return !string.IsNullOrEmpty(key) && char.IsAsciiLetterUpper(key[0]) &&
            !key.AsSpan().ContainsAnyExcept("ABCDEFGHIJKLMNOPQRSTUVWXYZ_0123456789");
    }
}

[JsonObject(ItemRequired = Required.Always)]
public sealed class ProcessModifierDisplay
{
    public ProcessModifierFormat Format { get; init; }
    public bool ShowWhenNeutral { get; init; }
}
