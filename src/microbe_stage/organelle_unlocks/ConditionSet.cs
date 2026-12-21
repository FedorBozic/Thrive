namespace UnlockConstraints;

using Newtonsoft.Json;
using ThriveScriptsShared;

[JsonConverter(typeof(ConditionSetConverter))]
public class ConditionSet
{
    public ConditionSet(IUnlockCondition[] conditions)
    {
        Requirements = conditions;
    }

    public IUnlockCondition[] Requirements { get; }

    public bool Satisfied(WorldAndPlayerDataSource worldAndPlayerData)
    {
        foreach (var condition in Requirements)
        {
            if (!condition.Satisfied(SourceFor(condition, worldAndPlayerData)))
                return false;
        }

        return true;
    }

    public bool PatchRequirementsSatisfied(IBiomeConditions biome)
    {
        foreach (var condition in Requirements)
        {
            if (condition is PatchCompound requirement && !requirement.Satisfied(biome))
                return false;
        }

        return true;
    }

    public void GenerateTooltip(LocalizedStringBuilder builder, WorldAndPlayerDataSource source)
    {
        bool first = true;
        foreach (var condition in Requirements)
        {
            if (!first)
            {
                builder.Append(" ");
                builder.Append(new LocalizedString("AND_UNLOCK_CONDITION"));
                builder.Append("\n");
            }

            var data = SourceFor(condition, source);
            bool satisfied = condition.Satisfied(data);

            // Use the theme's checkbox textures so this also works with fonts lacking ballot box glyphs.
            var icon = satisfied ? "CheckB" : "CheckA";
            builder.Append($"[img center width=16 height=16]res://assets/textures/gui/bevel/{icon}.svg[/img] ");
            var colour = satisfied ? Constants.CONDITION_GREEN_COLOUR : Constants.CONDITION_RED_COLOUR;
            builder.Append($"[color={colour}]");
            condition.GenerateTooltip(builder, data);
            builder.Append("[/color]");
            first = false;
        }
    }

    public void Check(string name)
    {
        if (Requirements.Length == 0)
            throw new InvalidRegistryDataException(name, nameof(ConditionSet), "Empty unlock condition set");

        foreach (var requirement in Requirements)
            requirement.Check(name);
    }

    public void Resolve(SimulationParameters parameters)
    {
        foreach (var requirement in Requirements)
            requirement.Resolve(parameters);
    }

    private static IUnlockStateDataSource SourceFor(IUnlockCondition condition, WorldAndPlayerDataSource source)
    {
        return condition is WorldBasedUnlockCondition ? source : source.World.StatisticsTracker;
    }
}
