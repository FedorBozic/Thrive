using System;
using Newtonsoft.Json;
using ThriveScriptsShared;

/// <summary>
///   One inherited, discrete control on a reaction. The default level always selects the base recipe.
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
    public string Process { get; init; } = null!;
    public Kind Effect { get; init; }
    public double PerLevel { get; init; }

    [JsonProperty(Required = Required.DisallowNull)]
    public Compound Output { get; init; }

    public void Check(string name)
    {
        InternalName = name;
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(Name) ||
            string.IsNullOrWhiteSpace(Description) || string.IsNullOrWhiteSpace(Process) ||
            Min >= Max || Default < Min || Default > Max || (long)Max - Min > 1000 ||
            !double.IsFinite(IncreaseCost) || IncreaseCost < 0 || !double.IsFinite(DecreaseCost) ||
            DecreaseCost < 0 || !double.IsFinite(PerLevel) || PerLevel == 0 || !Enum.IsDefined(Effect) ||
            (Effect == Kind.Yield) != (Output != Compound.Invalid))
        {
            throw new InvalidRegistryDataException(name, nameof(OrganelleSlider), "Invalid slider settings");
        }

        if (Effect != Kind.Yield && (!float.IsFinite(Factor(Min)) || !float.IsFinite(Factor(Max)) ||
                Factor(Min) <= 0 || Factor(Max) <= 0))
        {
            throw new InvalidRegistryDataException(name, nameof(OrganelleSlider), "Invalid rate range");
        }

        if (Effect == Kind.Expression && (PerLevel <= 0 || Factor(Min) < BacterialExpression.Minimum ||
                Factor(Max) > BacterialExpression.Maximum))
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
        if (process.Stoichiometry?.Outputs.ContainsKey(Output) != true ||
            !process.Outputs.ContainsKey(parameters.GetCompoundDefinition(Output)))
        {
            throw new InvalidRegistryDataException(InternalName, nameof(OrganelleSlider),
                "Yield requires a stored molecular output");
        }

        recipes = new BioProcess[Max - Min + 1];
        for (int i = 0; i < recipes.Length; ++i)
            recipes[i] = process.CreateYieldVariant(parameters, Output, (Min + i - Default) * PerLevel);
    }

    public int Level(IReadOnlyOrganelleUpgrades? upgrades)
    {
        if (Effect == Kind.Expression)
            return ExpressionLevel(upgrades?.Expression ?? 1);

        return upgrades?.SliderLevels?.TryGetValue(InternalName, out int level) == true ?
            Math.Clamp(level, Min, Max) : Default;
    }

    public double Cost(int previous, int next)
    {
        return next >= previous ? (next - previous) * IncreaseCost : (previous - next) * DecreaseCost;
    }

    public double YieldAt(int level)
    {
        return recipes![level - Min].Stoichiometry!.Outputs[Output];
    }

    public float Factor(int level)
    {
        return (float)(1 + (level - Default) * PerLevel);
    }

    // Round down at the inherited ceiling so snapping never grants an extra step.
    public int ExpressionLevel(float investment)
    {
        double nearest = Math.Round((investment - 1) / PerLevel) + Default;
        int level = (int)Math.Clamp(nearest, Min, Max);
        return level > Min && Factor(level) > investment ? level - 1 : level;
    }

    internal TweakedProcess Apply(TweakedProcess process, int level)
    {
        if (process.Process.InternalName != Process)
            return process;

        if (Effect == Kind.Yield)
            return new TweakedProcess(recipes![level - Min], process.Rate);

        process.Rate *= Factor(level);
        return process;
    }
}
