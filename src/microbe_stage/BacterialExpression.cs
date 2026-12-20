using System;
using System.Collections.Generic;

/// <summary>
///   A level of one reproduces the ancestral rate. Protein demand grows linearly, but finite substrate
///   availability limits useful output. The coefficients are gameplay balance parameters.
/// </summary>
public static class BacterialExpression
{
    public const float Minimum = 0.05f;
    public const float Maximum = 4;

    public static float Clamp(float level)
    {
        return float.IsFinite(level) ? Math.Clamp(level, Minimum, Maximum) : 1;
    }

    // A generation can add half a standard complement of machinery at baseline. As investment
    // rises, smaller increments remain available. Round to the editor's hundredth-unit steps.
    public static float NextMaximum(float inherited)
    {
        float step = MathF.Floor(50 / Math.Max(1, inherited));
        return Math.Min(Maximum, (MathF.Round(inherited * 100) + step) / 100);
    }

    public static float InheritedLevel(MicrobeSpecies parent, OrganelleTemplate system)
    {
        return InheritedSystem(parent, system)?.Upgrades?.Expression ?? 1;
    }

    public static OrganelleTemplate? InheritedSystem(MicrobeSpecies parent, OrganelleTemplate system)
    {
        // Old saves may contain multiple copies. Prefer the original position, with a fallback
        // for systems relocated by automatic repacking or removed and acquired again.
        OrganelleTemplate? fallback = null;
        for (int i = 0; i < parent.Organelles.Count; ++i)
        {
            var original = parent.Organelles[i];
            if (original.Definition != system.Definition)
                continue;

            if (original.Position == system.Position)
                return original;

            fallback ??= original;
        }

        return fallback;
    }

    public static bool WithinGenerationLimit(MicrobeSpecies parent, MicrobeSpecies candidate)
    {
        for (int i = 0; i < candidate.Organelles.Count; ++i)
        {
            var system = candidate.Organelles[i];
            float level = system.Upgrades?.Expression ?? 1;
            if (level > NextMaximum(InheritedLevel(parent, system)))
                return false;
        }

        return true;
    }

    public static float Output(float level)
    {
        return level == 1 ? 1 : SimulationParameters.Instance.ProcessModifiers.ExpressionOutput(level);
    }

    public static float Output(IReadOnlyOrganelleUpgrades? upgrades)
    {
        return Output(upgrades?.Expression ?? 1);
    }

    public static double Cost(float previous, float next)
    {
        return Math.Round(15.0 * Math.Abs(previous - next), 2);
    }

    // A partially expressed system should not incur the movement and maintenance cost of a
    // whole extra hex. Full complements retain their original costs. Extra copies compete
    // for protein and membrane capacity. Keep the ancestral one-unit minimum on the total.
    public static float Maintenance(IReadOnlyPositionedOrganelle system)
    {
        var upgrades = system.Upgrades;
        if (upgrades == null)
            return system.Definition.HexCount;

        return system.Definition.HexCount * Math.Min(1, upgrades.Expression * BiochemicalHistory.Investment(upgrades));
    }

    // Half of the construction budget is fixed scaffolding, the rest scales with protein synthesis.
    public static float Construction(IReadOnlyPositionedOrganelle system)
    {
        return 0.5f * (1 + (system.Upgrades?.Expression ?? 1)) * BiochemicalHistory.Investment(system.Upgrades);
    }

    public static void AddComposition(IReadOnlyPositionedOrganelle system, Dictionary<Compound, float> result)
    {
        float factor = Construction(system);
        foreach (var (compound, amount) in system.Definition.InitialComposition)
            result[compound] = result.GetValueOrDefault(compound) + amount * factor;
    }
}
