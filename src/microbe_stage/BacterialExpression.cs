using System.Collections.Generic;

/// <summary>
///   A level of one reproduces the ancestral rate. Protein demand grows linearly, but finite substrate
///   availability limits useful output. The coefficients are gameplay balance parameters.
/// </summary>
public static class BacterialExpression
{
    public static float Investment(OrganelleDefinition definition, IReadOnlyOrganelleUpgrades? upgrades)
    {
        if (definition.HasPilusComponent)
            return PilusStrength.From(definition, upgrades).ProteinFactor;

        var slider = definition.ExpressionSlider;
        return slider?.Factor(slider.Level(upgrades)) ?? 1;
    }

    public static OrganelleTemplate? InheritedSystem(MicrobeSpecies parent, OrganelleTemplate system)
    {
        // Bacterial appendages and internal systems retain their upgrades after removal and
        // reacquisition at a different inventory address.
        OrganelleTemplate? fallback = null;
        for (int i = 0; i < parent.Organelles.Count; ++i)
        {
            var original = parent.Organelles[i];
            if (original.Definition != system.Definition)
                continue;

            if (original.Position == system.Position || (parent.IsBacteria &&
                    (!system.Definition.PositionedExternally || system.Definition.HasMovementComponent ||
                    system.Definition.HasPilusComponent)))
            {
                return original;
            }

            fallback ??= original;
        }

        return fallback;
    }

    public static double SliderCost(OrganelleDefinition definition, IReadOnlyOrganelleUpgrades? before,
        IReadOnlyOrganelleUpgrades? after)
    {
        double cost = 0;
        foreach (var slider in definition.Sliders.Values)
            cost += slider.Cost(slider.Level(before), slider.Level(after));

        return cost;
    }

    // In bare cytoplasm, envelope maintenance accounts for 0.90 units and enzyme upkeep
    // for 0.10. Additional proteins use the same linear investment as the existing capacity budget.
    // These are balance weights. The live and predicted maintenance bills use the same modifier.
    public static float Maintenance(IReadOnlyPositionedOrganelle system)
    {
        return system.BacterialGeometry is { } geometry ?
            BacterialMaintenance(system.Definition, geometry, system.Upgrades) : system.Definition.HexCount;
    }

    public static float BacterialMaintenance(OrganelleDefinition definition, BacterialGeometry geometry,
        IReadOnlyOrganelleUpgrades? upgrades)
    {
        // Passive fibres consume protein capacity and construction material. Their motors spend
        // ATP only while crawling, so they add no idle osmoregulation cost.
        if (definition.HasPilusComponent)
            return 0;

        float envelope = definition.InternalName == "cytoplasm" ? 0.90f * geometry.Area : 0;
        return envelope + BacterialPhysiology.Demand(definition, geometry.Volume).Enzymes *
            Investment(definition, upgrades);
    }

    // Half of the construction budget is fixed scaffolding, the rest scales with protein synthesis.
    public static float Construction(IReadOnlyPositionedOrganelle system)
    {
        // The wall surrounds the whole cell. Each thickness level adds one layer over the same surface.
        if (system.Definition.WallThicknessSlider is { } wall)
            return (system.BacterialGeometry?.Area ?? 1) * wall.Level(system.Upgrades);

        float scale = system.Definition.InternalName == "cytoplasm" ? system.BacterialGeometry?.Volume ?? 1 : 1;
        return scale * 0.5f * (1 + Investment(system.Definition, system.Upgrades));
    }

    public static void AddComposition(IReadOnlyPositionedOrganelle system, Dictionary<Compound, float> result)
    {
        float factor = Construction(system);
        foreach (var (compound, amount) in system.Definition.InitialComposition)
            result[compound] = result.GetValueOrDefault(compound) + amount * factor;
    }
}
