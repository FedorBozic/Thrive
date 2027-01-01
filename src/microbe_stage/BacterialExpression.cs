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
            return PilusStrength.From(definition, upgrades).Investment(definition.Occupancy);

        if (definition.PenetrationSlider != null)
            return InjectorInvestment(definition, upgrades);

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

    // The live and predicted maintenance bills use the same demand before modifiers.
    public static float Maintenance(IReadOnlyPositionedOrganelle system)
    {
        return MaintenanceOf(system).Total;
    }

    public static MaintenanceDemand MaintenanceOf(IReadOnlyPositionedOrganelle system)
    {
        return system.BacterialGeometry is { } geometry ?
            BacterialMaintenance(system.Definition, geometry, system.Upgrades) :
            new MaintenanceDemand(Organelles: system.Definition.HexCount);
    }

    public static MaintenanceDemand BacterialMaintenance(OrganelleDefinition definition, BacterialGeometry geometry,
        IReadOnlyOrganelleUpgrades? upgrades)
    {
        // Passive fibres and the loaded injector take up space and material without idle ATP draw.
        // Pilus motors spend ATP only while crawling.
        if (definition.HasPilusComponent || definition.PenetrationSlider != null)
            return default;

        // Turnover follows invested protein, including cytoplasmic enzymes and the installed flagellar layout.
        float turnover = BacterialPhysiology.Demand(definition, geometry.Volume, upgrades).Enzymes *
            Investment(definition, upgrades);
        if (definition.InternalName != "cytoplasm")
            return new MaintenanceDemand(ProteinTurnover: turnover);

        // Charge the body once on the single cytoplasm, independently of enzyme expression. Only the
        // leakage part of ion regulation varies with permeability. Round after combining the balance weights.
        float envelope = (float)(0.30 + geometry.Shape.MembraneProperties.ExtraUpkeep);
        float ions = (float)(0.15 + geometry.IonLeakage);
        return new MaintenanceDemand(Envelope: envelope * geometry.Area, IonHomeostasis: ions * geometry.Area,
            BasalCytoplasm: 0.15f * geometry.Volume, ProteinTurnover: turnover);
    }

    // Half of the construction budget is fixed scaffolding, the rest scales with protein synthesis.
    public static float Construction(IReadOnlyPositionedOrganelle system)
    {
        // The wall surrounds the whole cell. Each thickness level adds one layer over the same surface.
        if (system.Definition.WallThicknessSlider is { } wall)
            return (system.BacterialGeometry?.Area ?? 1) * wall.Level(system.Upgrades);

        // Stored payload occupies protein capacity. Only reinforcement changes the cost of building the injector.
        float investment = system.Definition.PenetrationSlider is { } penetration ?
            penetration.Factor(penetration.Level(system.Upgrades)) : Investment(system.Definition, system.Upgrades);
        float scale = system.Definition.InternalName == "cytoplasm" ? system.BacterialGeometry?.Volume ?? 1 : 1;
        return scale * 0.5f * (1 + investment);
    }

    public static void AddComposition(IReadOnlyPositionedOrganelle system, Dictionary<Compound, float> result)
    {
        float factor = Construction(system);
        foreach (var (compound, amount) in system.Definition.InitialComposition)
            result[compound] = result.GetValueOrDefault(compound) + amount * factor;
    }

    internal static float InjectorInvestment(OrganelleDefinition definition, IReadOnlyOrganelleUpgrades? upgrades,
        OrganelleSlider? preview = null, int level = 0)
    {
        var penetration = definition.PenetrationSlider!;
        var strength = definition.PayloadStrengthSlider!;
        int reinforcement = preview == penetration ? level : penetration.Level(upgrades);
        int payload = preview == strength ? level : strength.Level(upgrades);

        // Both dials add fractions of the unmodified layout's protein. The sliders' own
        // PerLevel values control construction materials and damage independently.
        return definition.Occupancy.InjectorProteinFactor(reinforcement, payload);
    }
}
