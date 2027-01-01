using Newtonsoft.Json;
using ThriveScriptsShared;

/// <summary>
///   Capacity costs of inherited cell settings that have no organelle template.
///   The two exoenzyme dials already specify percentages of protein capacity.
/// </summary>
[JsonObject(ItemRequired = Required.Always, MissingMemberHandling = MissingMemberHandling.Error)]
public sealed class BacterialOccupancy
{
    public float MembraneAtFullNutrientCapture { get; init; }
    public float MembraneAtTenPercentOrganicUptake { get; init; }
    public float ProteinAtFullUndulation { get; init; }

    public void Check()
    {
        if (MembraneAtFullNutrientCapture is not (>= 0 and <= 1) ||
            MembraneAtTenPercentOrganicUptake is not (>= 0 and <= 1) ||
            ProteinAtFullUndulation is not (>= 0 and <= 1))
        {
            throw new InvalidRegistryDataException("bacterial_occupancy", nameof(BacterialOccupancy),
                "Cell occupancy fractions must be between zero and one");
        }
    }

    public float NutrientMembraneFraction(int level)
    {
        return MembraneAtFullNutrientCapture * level / NutrientUptake.MaximumCapture;
    }

    public float OrganicTransportArea(MorphologySettings shape)
    {
        return MembraneAtTenPercentOrganicUptake * (shape.OrganicShare / 10.0f) * shape.RelativeVolume;
    }

    public float StrokeProteins(MorphologySettings shape)
    {
        return ProteinAtFullUndulation * shape.StrokeStrength * shape.RelativeVolume;
    }

    internal float CalculateMembraneLoad(MorphologySettings shape, float systemArea, out float transportArea)
    {
        float area = shape.SurfaceArea / default(MorphologySettings).SurfaceArea;

        // Organic processing scales with volume. Extra capture sites cover a fraction of this cell's surface.
        transportArea = OrganicTransportArea(shape) +
            area * NutrientMembraneFraction(shape.AmmoniaCapture + shape.PhosphateCapture);
        return (systemArea + transportArea) / area;
    }
}

/// <summary>
///   One copy at default expression in units of the ancestral sphere's capacities.
///   An external wall is paid for during growth and occupies none of the three budgets.
/// </summary>
[JsonObject(MissingMemberHandling = MissingMemberHandling.Error)]
public sealed class OrganelleOccupancy
{
    [JsonRequired]
    public float Cytoplasm { get; init; }

    [JsonRequired]
    public float Membrane { get; init; }

    [JsonRequired]
    public float Protein { get; init; }

    public bool ScaleCytoplasmAndProteinWithVolume { get; init; }

    // Each collar and loaded sheath adds an absolute cost. Both upgrades scale the layout's total protein.
    public float MembranePerInjectorSite { get; init; }
    public float ProteinPerInjectorSite { get; init; }
    public float ProteinFractionPerPenetrationLevel { get; init; }
    public float ProteinFractionPerPayloadLevel { get; init; }

    // Each fibre takes space. Adhesion and locomotion add absolute costs once per system.
    public float MembranePerPilus { get; init; }
    public float ProteinPerPilus { get; init; }
    public float PilusPrimaryPerLevel { get; init; }
    public float PilusSecondaryPerLevel { get; init; }

    // Relative investment for construction and expression is independent of fibre count.
    public float PilusAdhesionInvestmentPerLevel { get; init; }
    public float PilusLocomotionInvestmentPerLevel { get; init; }

    // For flagella the base costs cover the shared machinery. These absolute demands apply
    // to every motor, including the first, and its filament at the displayed length.
    public float MembranePerMotor { get; init; }
    public float ProteinPerMotor { get; init; }
    public float ProteinPerStandardFilament { get; init; }

    public float InjectorProteinFactor(int penetration, int payload)
    {
        return 1 + penetration * ProteinFractionPerPenetrationLevel + payload * ProteinFractionPerPayloadLevel;
    }

    public (float Interior, float Surface, float Enzymes) InjectorDemand(InjectorUpgrades layout,
        float proteinInvestment)
    {
        // Reserve every loaded site, including the first, even though only one can fire per cycle.
        float surface = Membrane + layout.Abundance * MembranePerInjectorSite;
        float protein = Protein + layout.Abundance * ProteinPerInjectorSite;
        return (Cytoplasm, surface, protein * proteinInvestment);
    }

    public (float Interior, float Surface, float Enzymes) PilusDemand(PilusUpgrades layout, PilusStrength strength)
    {
        // Adhesion primarily costs protein and locomotion primarily costs membrane.
        float surface = Membrane + layout.Abundance * MembranePerPilus +
            strength.Locomotion * PilusPrimaryPerLevel + strength.Adhesion * PilusSecondaryPerLevel;
        float protein = Protein + layout.Abundance * ProteinPerPilus +
            strength.Adhesion * PilusPrimaryPerLevel + strength.Locomotion * PilusSecondaryPerLevel;
        return (Cytoplasm, surface, protein);
    }

    public (float Interior, float Surface, float Enzymes) FlagellarDemand(FlagellarDistribution distribution,
        float lengthFraction)
    {
        int count = distribution.Abundance;
        float filament = ProteinPerStandardFilament * FlagellumUpgrades.RelativeLength(lengthFraction);
        return (Cytoplasm, Membrane + count * MembranePerMotor, Protein + count * (ProteinPerMotor + filament));
    }

    public void Check(string name, OrganelleDefinition definition)
    {
        if (Cytoplasm is not (>= 0 and <= 1) || Membrane is not (>= 0 and <= 1) || Protein is not (>= 0 and <= 1))
        {
            throw new InvalidRegistryDataException(name, nameof(OrganelleOccupancy),
                "Base occupancy fractions must be between zero and one");
        }

        bool wall = definition.WallThicknessSlider != null;
        if (wall != (Cytoplasm == 0 && Membrane == 0 && Protein == 0))
        {
            throw new InvalidRegistryDataException(name, nameof(OrganelleOccupancy),
                "An external wall must have zero occupancy and other systems must occupy at least one budget");
        }

        bool pilus = definition.HasFeatureTag(OrganelleFeatureTag.Pilus);
        if (!ValidIncrement(MembranePerPilus, pilus) || !ValidIncrement(ProteinPerPilus, pilus) ||
            !ValidIncrement(PilusPrimaryPerLevel, pilus) || !ValidIncrement(PilusSecondaryPerLevel, pilus) ||
            !ValidIncrement(PilusAdhesionInvestmentPerLevel, pilus) ||
            !ValidIncrement(PilusLocomotionInvestmentPerLevel, pilus) ||
            (pilus && (Protein == 0 || Membrane == 0 || ScaleCytoplasmAndProteinWithVolume)))
        {
            throw new InvalidRegistryDataException(name, nameof(OrganelleOccupancy), "Invalid pilus costs");
        }

        bool injector = definition.PenetrationSlider != null;
        if (!ValidIncrement(MembranePerInjectorSite, injector) || !ValidIncrement(ProteinPerInjectorSite, injector) ||
            !ValidIncrement(ProteinFractionPerPenetrationLevel, injector) ||
            !ValidIncrement(ProteinFractionPerPayloadLevel, injector) ||
            (injector && ScaleCytoplasmAndProteinWithVolume))
        {
            throw new InvalidRegistryDataException(name, nameof(OrganelleOccupancy), "Invalid injector costs");
        }

        bool flagellum = definition.Components.Movement != null;
        if (!ValidIncrement(MembranePerMotor, flagellum) || !ValidIncrement(ProteinPerMotor, flagellum) ||
            !ValidIncrement(ProteinPerStandardFilament, flagellum) || (flagellum && ScaleCytoplasmAndProteinWithVolume))
        {
            throw new InvalidRegistryDataException(name, nameof(OrganelleOccupancy), "Invalid flagellar costs");
        }
    }

    private static bool ValidIncrement(float fraction, bool applies)
    {
        return applies ? fraction is > 0 and <= 1 : fraction == 0;
    }
}
