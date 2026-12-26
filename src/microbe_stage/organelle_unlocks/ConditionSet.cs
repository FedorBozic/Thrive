namespace UnlockConstraints;

using System.Collections.Generic;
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

    /// <summary>
    ///   A single successful route permits acquisition. When explaining the result, show every route
    ///   and every condition, including those already met.
    /// </summary>
    public static bool EvaluateAlternatives(IReadOnlyList<ConditionSet> sets, IUnlockStateDataSource source,
        LocalizedStringBuilder? checklist = null)
    {
        bool any = false;
        for (int i = 0; i < sets.Count; ++i)
        {
            if (i > 0 && checklist != null)
                checklist.Append("\n").Append(new LocalizedString("OR_UNLOCK_CONDITION")).Append("\n");

            any |= sets[i].Satisfied(source, checklist);
            if (any && checklist == null)
                break;
        }

        return any;
    }

    /// <summary>
    ///   Editor constraints such as a required parent or body form use the same rows as unlock conditions.
    /// </summary>
    public static LocalizedStringBuilder AppendRequirement(LocalizedStringBuilder? checklist, bool satisfied,
        string description)
    {
        if (checklist == null)
        {
            checklist = new LocalizedStringBuilder();
        }
        else
        {
            checklist.Append("\n");
        }

        BeginRequirement(checklist, satisfied);
        return checklist.Append(description).Append("[/color]");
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

    public bool Satisfied(IUnlockStateDataSource source, LocalizedStringBuilder? checklist = null)
    {
        bool all = true;
        bool first = true;
        foreach (var condition in Requirements)
        {
            var data = SourceFor(condition, source);
            bool satisfied = condition.Satisfied(data);
            all &= satisfied;
            if (checklist == null)
            {
                if (!all)
                    break;

                continue;
            }

            if (!first)
                checklist.Append(" ").Append(new LocalizedString("AND_UNLOCK_CONDITION")).Append("\n");

            BeginRequirement(checklist, satisfied);
            condition.GenerateTooltip(checklist, data);
            checklist.Append("[/color]");
            first = false;
        }

        return all;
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

    internal static void AppendCheckbox(LocalizedStringBuilder builder, bool satisfied)
    {
        // Use the theme's checkbox textures so this also works with fonts lacking ballot box glyphs.
        var icon = satisfied ? "CheckB" : "CheckA";
        builder.Append($"[img center width=16 height=16]res://assets/textures/gui/bevel/{icon}.svg[/img] ");
    }

    private static void BeginRequirement(LocalizedStringBuilder builder, bool satisfied)
    {
        AppendCheckbox(builder, satisfied);
        var colour = satisfied ? Constants.CONDITION_GREEN_COLOUR : Constants.CONDITION_RED_COLOUR;
        builder.Append($"[color={colour}]");
    }

    private static IUnlockStateDataSource SourceFor(IUnlockCondition condition, IUnlockStateDataSource source)
    {
        // Only legacy player milestones and upgrade checklists can use the player's history.
        return source is WorldAndPlayerDataSource player && condition is StatisticBasedUnlockCondition ?
            player.World.StatisticsTracker : source;
    }
}
