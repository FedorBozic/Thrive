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
        // Only external attachments use a physical location. An internal system inherits its
        // enzyme investment even after removal and reacquisition at a different inventory address.
        OrganelleTemplate? fallback = null;
        for (int i = 0; i < parent.Organelles.Count; ++i)
        {
            var original = parent.Organelles[i];
            if (original.Definition != system.Definition)
                continue;

            if ((parent.IsBacteria && !system.Definition.PositionedExternally) || original.Position == system.Position)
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

    // Non-reaction functions use the same stage curve as expressed processes. Never apply this
    // a second time to a process rate, or to the amount of physical pigment present.
    public static float FunctionalOutput(IReadOnlyOrganelleUpgrades? upgrades)
    {
        return upgrades?.Development is > 0 and var stage ?
            SimulationParameters.Instance.ProcessModifiers.Capacity(upgrades.Expression, stage) : Output(upgrades);
    }

    public static double Cost(float previous, float next)
    {
        return Math.Round(15.0 * Math.Abs(previous - next), 2);
    }

    // In the ancestral bacterium, envelope maintenance accounts for 0.90 units and enzyme upkeep
    // for 0.10. Additional proteins use the same linear investment as the existing capacity budget.
    // These are balance weights. The live and predicted maintenance bills use the same modifier.
    public static float Maintenance(IReadOnlyPositionedOrganelle system)
    {
        var upgrades = system.Upgrades;
        if (system.BacterialGeometry is { } geometry)
        {
            return BacterialMaintenance(system.Definition, geometry, upgrades);
        }

        if (upgrades == null)
            return system.Definition.HexCount;

        return system.Definition.HexCount *
            Math.Min(1, upgrades.Expression * OrganelleDevelopment.Investment(upgrades));
    }

    public static float BacterialMaintenance(OrganelleDefinition definition, BacterialGeometry geometry,
        IReadOnlyOrganelleUpgrades? upgrades)
    {
        float envelope = definition.InternalName == "cytoplasm" ? 0.90f * geometry.Area : 0;
        float investment = (upgrades?.Expression ?? 1) * OrganelleDevelopment.Investment(upgrades);
        return envelope + BacterialPhysiology.Demand(definition, geometry.Volume).Enzymes * investment;
    }

    // Half of the construction budget is fixed scaffolding, the rest scales with protein synthesis.
    public static float Construction(IReadOnlyPositionedOrganelle system)
    {
        float scale = system.Definition.InternalName == "cytoplasm" ? system.BacterialGeometry?.Volume ?? 1 : 1;
        return scale * 0.5f * (1 + (system.Upgrades?.Expression ?? 1)) *
            OrganelleDevelopment.Investment(system.Upgrades);
    }

    public static void AddComposition(IReadOnlyPositionedOrganelle system, Dictionary<Compound, float> result)
    {
        float factor = Construction(system);
        foreach (var (compound, amount) in system.Definition.InitialComposition)
            result[compound] = result.GetValueOrDefault(compound) + amount * factor;
    }
}
