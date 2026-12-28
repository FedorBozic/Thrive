using System;
using Newtonsoft.Json;
using ThriveScriptsShared;

/// <summary>
///   One inherited, discrete control on a pathway or physical cell system.
/// </summary>
[JsonObject(ItemRequired = Required.Always)]
public sealed class OrganelleSlider : IRegistryType
{
#pragma warning disable 169,649 // Populated by TranslationHelper
    private string? untranslatedName;
    private string? untranslatedDescription;
#pragma warning restore 169,649

    private BioProcess[]? recipes;

    public enum Kind
    {
        Expression,
        Rate,
        Yield,
        Adhesion,
        Locomotion,
        WallThickness,
        Penetration,
        PayloadStrength,
        ReassemblySpeed,
    }

    [JsonIgnore]
    public string InternalName { get; set; } = null!;

    [JsonProperty]
    [TranslateFrom(nameof(untranslatedName))]
    public string Name { get; private set; } = null!;

    [JsonProperty]
    [TranslateFrom(nameof(untranslatedDescription))]
    public string Description { get; private set; } = null!;

    public int Min { get; init; }
    public int Max { get; init; }
    public int Default { get; init; }
    public double IncreaseCost { get; init; }
    public double DecreaseCost { get; init; }

    [JsonProperty(Required = Required.DisallowNull)]
    public string Process { get; init; } = string.Empty;

    public Kind Effect { get; init; }

    [JsonProperty(Required = Required.DisallowNull)]
    public double PerLevel { get; init; }

    [JsonIgnore]
    public bool IsPilusSetting => Effect is Kind.Adhesion or Kind.Locomotion;

    [JsonIgnore]
    public bool IsInjectorProteinSetting => Effect is Kind.Penetration or Kind.PayloadStrength;

    // Pigment and toxin upgrades can replace the expressed process while keeping its machinery.
    [JsonProperty(Required = Required.DisallowNull)]
    public string[] AlternateProcesses { get; init; } = [];

    [JsonProperty(Required = Required.DisallowNull)]
    public Compound Output { get; init; }

    public void Check(string name)
    {
        InternalName = name;
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(Name) ||
            string.IsNullOrWhiteSpace(Description) ||
            Min >= Max || Default < Min || Default > Max || (long)Max - Min > 1000 ||
            !double.IsFinite(IncreaseCost) || IncreaseCost < 0 || !double.IsFinite(DecreaseCost) ||
            DecreaseCost < 0 || !double.IsFinite(PerLevel) || !Enum.IsDefined(Effect) ||
            (Effect == Kind.Yield) != (Output != Compound.Invalid))
        {
            throw new InvalidRegistryDataException(name, nameof(OrganelleSlider), "Invalid slider settings");
        }

        if (IsPilusSetting)
        {
            if (Min != 0 || Default != 0 || Max != PilusStrength.Maximum || Process.Length > 0 || PerLevel != 0)
                throw new InvalidRegistryDataException(name, nameof(OrganelleSlider), "Invalid pilus setting");
        }
        else if (IsInjectorProteinSetting || Effect == Kind.ReassemblySpeed)
        {
            if (Min != 0 || Default != 0 || Max != 3 || Process.Length > 0 || PerLevel <= 0)
                throw new InvalidRegistryDataException(name, nameof(OrganelleSlider), "Invalid injector setting");
        }
        else if (Effect == Kind.WallThickness)
        {
            if (Min != 1 || Default != Min || Process.Length > 0 || PerLevel <= 0 ||
                PerLevel != Math.Truncate(PerLevel) || Max * PerLevel > int.MaxValue)
            {
                throw new InvalidRegistryDataException(name, nameof(OrganelleSlider), "Invalid wall thickness");
            }
        }
        else if (string.IsNullOrWhiteSpace(Process) || PerLevel == 0)
        {
            throw new InvalidRegistryDataException(name, nameof(OrganelleSlider), "Missing process or level change");
        }

        if (Effect is Kind.Expression or Kind.Rate or Kind.ReassemblySpeed && (!float.IsFinite(Factor(Min)) ||
                !float.IsFinite(Factor(Max)) ||
                Factor(Min) <= 0 || Factor(Max) <= 0))
        {
            throw new InvalidRegistryDataException(name, nameof(OrganelleSlider), "Invalid rate range");
        }

        if (Effect != Kind.Expression && AlternateProcesses.Length > 0)
        {
            throw new InvalidRegistryDataException(name, nameof(OrganelleSlider),
                "Only expression can follow alternate processes");
        }

        if (Effect == Kind.Expression && PerLevel <= 0)
        {
            throw new InvalidRegistryDataException(name, nameof(OrganelleSlider), "Invalid investment range");
        }

        TranslationHelper.CopyTranslateTemplatesToTranslateSource(this);
    }

    public void ApplyTranslations()
    {
        TranslationHelper.ApplyTranslations(this);
    }

    public void Resolve(SimulationParameters parameters)
    {
        if (Effect != Kind.Yield)
            return;

        var process = parameters.GetBioProcess(Process);
        var product = parameters.GetCompoundDefinition(Output);
        if (product.IsEnvironmental || !process.Outputs.ContainsKey(product) ||
            process.Stoichiometry?.Outputs.ContainsKey(Output) == false)
        {
            throw new InvalidRegistryDataException(InternalName, nameof(OrganelleSlider),
                "Yield requires a stored output");
        }

        recipes = new BioProcess[Max - Min + 1];
        for (int i = 0; i < recipes.Length; ++i)
            recipes[i] = process.CreateYieldVariant(parameters, Output, (Min + i - Default) * PerLevel);
    }

    public int Level(IReadOnlyOrganelleUpgrades? upgrades)
    {
        return upgrades?.SliderLevels?.TryGetValue(InternalName, out int level) == true ?
            Math.Clamp(level, Min, Max) : Default;
    }

    public double Cost(int previous, int next)
    {
        return next >= previous ? (next - previous) * IncreaseCost : (previous - next) * DecreaseCost;
    }

    public double YieldAt(int level)
    {
        var recipe = recipes![level - Min];
        return recipe.Stoichiometry?.Outputs[Output] ?? recipe.Outputs[SimulationParameters.GetCompound(Output)];
    }

    public int WallArmorPoints(int level)
    {
        return level * (int)PerLevel;
    }

    public float PayloadDamage(int level)
    {
        return (float)(25 + level * PerLevel);
    }

    public float Factor(int level)
    {
        return (float)(1 + (level - Default) * PerLevel);
    }

    internal bool Matches(BioProcess process)
    {
        return process.InternalName == Process || Array.IndexOf(AlternateProcesses, process.InternalName) >= 0;
    }

    internal TweakedProcess Apply(TweakedProcess process, int level)
    {
        if (!Matches(process.Process))
            return process;

        if (Effect == Kind.Yield)
            return new TweakedProcess(recipes![level - Min], process.Rate);

        process.Rate *= Factor(level);
        return process;
    }
}
