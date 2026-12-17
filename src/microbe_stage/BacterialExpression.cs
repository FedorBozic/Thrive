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

    public static float Output(float level)
    {
        return 2 * level / (1 + level);
    }

    public static float Output(IReadOnlyOrganelleUpgrades? upgrades)
    {
        return Output(upgrades?.Expression ?? 1);
    }

    public static double Cost(float previous, float next)
    {
        return Math.Round(15.0 * Math.Abs(previous - next), 2);
    }

    // Half of the construction budget is fixed scaffolding, the rest scales with protein synthesis.
    public static float Construction(IReadOnlyPositionedOrganelle system)
    {
        return 0.5f * (1 + (system.Upgrades?.Expression ?? 1));
    }

    public static void AddComposition(IReadOnlyPositionedOrganelle system, Dictionary<Compound, float> result)
    {
        float factor = Construction(system);
        foreach (var (compound, amount) in system.Definition.InitialComposition)
            result[compound] = result.GetValueOrDefault(compound) + amount * factor;
    }
}
