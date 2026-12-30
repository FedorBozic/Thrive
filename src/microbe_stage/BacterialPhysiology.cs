using System;
using System.Collections.Generic;

/// <summary>
///   Expression costs are balance units per system, independent of placement. A reference sphere supplies
///   one unit of each space. Overbooking a compartment dilutes effective expression proportionally, so
///   existing designs remain viable and increasing expression eventually stops increasing throughput.
/// </summary>
public readonly record struct BacterialPhysiology(float CytoplasmLoad, float MembraneLoad, float ProteinLoad,
    float StorageFactor, float MetabolismFactor, float UptakeFactor)
{
    public static readonly BacterialPhysiology Unrestricted = new(0, 0, 0, 1, 1, 1);

    public static BacterialPhysiology Calculate(IReadOnlyList<IReadOnlyPositionedOrganelle> systems,
        MorphologySettings shape, OrganelleTemplate? preview = null, float previewLevel = 1,
        OrganelleSlider? slider = null)
    {
        float volume = shape.RelativeVolume;
        float cytoplasm = 0;
        float membrane = 0;
        var (transport, digestion) = OrganicProteinDemand(shape);
        float proteins = shape.StrokeProteins + transport + digestion;

        for (int i = 0; i < systems.Count; ++i)
        {
            var demand = SystemDemand(systems[i], volume, preview, previewLevel, slider);
            cytoplasm += demand.Interior;
            membrane += demand.Surface;
            proteins += demand.Enzymes;
        }

        float interiorLoad = cytoplasm / volume;
        float surfaceLoad = CalculateMembraneLoad(shape, membrane, out _);
        float proteinLoad = proteins / volume;
        float storage = 1 / Math.Max(1, interiorLoad);
        float coverage = 1 / Math.Max(1, surfaceLoad);
        float efficiency = Math.Min(Math.Min(storage, coverage), 1 / Math.Max(1, proteinLoad));

        return new BacterialPhysiology(interiorLoad, surfaceLoad, proteinLoad, storage, efficiency, coverage);
    }

    internal static float CalculateMembraneLoad(MorphologySettings shape, float systemArea, out float transportArea)
    {
        float area = shape.SurfaceArea / default(MorphologySettings).SurfaceArea;

        // Organic processing scales with volume. Extra capture sites cover a fraction of this cell's surface.
        transportArea = OrganicTransportArea(shape) +
            area * NutrientUptake.MembraneFraction(shape.AmmoniaCapture + shape.PhosphateCapture);
        return (systemArea + transportArea) / area;
    }

    // Both dials specify percentages of the whole cell's protein capacity. Convert to the same
    // volume-scaled demand as installed systems so the capacity ring can attribute each part.
    internal static (float Transport, float Digestion) OrganicProteinDemand(MorphologySettings shape)
    {
        float perPoint = shape.RelativeVolume / 100;
        return (shape.OrganicShare * perPoint, shape.HydrolaseShare * perPoint);
    }

    internal static float OrganicTransportArea(MorphologySettings shape)
    {
        return 0.22f * (shape.OrganicShare / 10.0f) * shape.RelativeVolume;
    }

    internal static (float Interior, float Surface, float Enzymes) SystemDemand(
        IReadOnlyPositionedOrganelle system, float volume, OrganelleTemplate? preview, float previewLevel,
        OrganelleSlider? slider = null)
    {
        var demand = Demand(system.Definition, volume);
        if (system.Definition.HasPilusComponent)
        {
            var strength = PilusStrength.From(system.Definition, system.Upgrades);
            if (ReferenceEquals(system, preview))
            {
                if (slider?.Effect == OrganelleSlider.Kind.Adhesion)
                {
                    strength = strength with { Adhesion = (int)previewLevel };
                }
                else if (slider?.Effect == OrganelleSlider.Kind.Locomotion)
                {
                    strength = strength with { Locomotion = (int)previewLevel };
                }
            }

            return (demand.Interior, demand.Surface * strength.MembraneFactor,
                demand.Enzymes * strength.ProteinFactor);
        }

        float expression = ReferenceEquals(system, preview) ? previewLevel :
            BacterialExpression.Investment(system.Definition, system.Upgrades);

        // Reserve every loaded sheath even though only one can fire. Both injector dials
        // preview their combined protein investment across the entire installed layout.
        if (system.Definition.PenetrationSlider != null)
        {
            var layout = InjectorUpgrades.From(system.Upgrades);
            return (demand.Interior, demand.Surface, demand.Enzymes * expression * layout.ProteinFactor);
        }

        return (demand.Interior * expression, demand.Surface * expression, demand.Enzymes * expression);
    }

    internal static (float Interior, float Surface, float Enzymes) Demand(OrganelleDefinition definition, float volume)
    {
        // The external wall is paid for during growth. It occupies no intracellular or membrane capacity.
        if (definition.WallThicknessSlider != null)
            return default;

        // Granules occupy cytoplasm and require enzymes for storage and mobilisation.
        if (definition.GlycogenCapacity > 0)
            return (0.12f * volume, 0, 0.04f * volume);

        if (definition.Innovation != PhototrophicPathway.None)
            return (0.12f, 0.28f, 0.20f);

        return definition.InternalName switch
        {
            "cytoplasm" => (0.20f * volume, 0.04f, 0.10f * volume),
            "pilus" or "contractileInjector" => (0.08f, 0.05f, 0.05f),
            "chemoreceptor" => (0.02f, 0.08f, 0.04f),
            "chromatophore" or "rusticyanin" or "chemoSynthesizingProteins" or "thermosynthase" =>
                (0.16f, 0.35f, 0.25f),
            _ when definition.PositionedExternally => (0.08f, 0.30f, 0.05f),
            _ => (0.30f, 0.06f, 0.25f),
        };
    }
}

/// <summary>
///   Immutable dimensions shared by a bacterium's systems. A null geometry means physical, placed
///   organelles. Derive these values once per shape change, including in editor and mutation previews.
/// </summary>
public sealed class BacterialGeometry
{
    // Calibrate the ancestral sphere once. Stage coordinates and relative gameplay dimensions stay independent.
    public const double AncestralDiameterMicrometers = 1;
    public const double WaterFraction = 0.70;
    public const double AncestralVolumeFemtoliters = Math.PI / 6 * AncestralDiameterMicrometers *
        AncestralDiameterMicrometers * AncestralDiameterMicrometers;

    public BacterialGeometry(MorphologySettings shape)
    {
        Shape = shape;
        Volume = shape.RelativeVolume;
        Area = shape.SurfaceArea / default(MorphologySettings).SurfaceArea;
        IonLeakage = 0.30 * shape.MembraneProperties.IonPermeability;
        AmmoniaCaptureBonus = NutrientUptake.CaptureBonus(shape.AmmoniaCapture);
        PhosphateCaptureBonus = NutrientUptake.CaptureBonus(shape.PhosphateCapture);

        // Projected area approximates the work of propelling the body. The movement system still
        // accounts for actual thrust, direction, sprinting and individual propulsive structures.
        Swimming = shape.ProjectedArea / default(MorphologySettings).ProjectedArea;
    }

    public MorphologySettings Shape { get; }
    public float Volume { get; }
    public float Area { get; }
    public double IonLeakage { get; }
    public float Swimming { get; }
    public double AmmoniaCaptureBonus { get; }
    public double PhosphateCaptureBonus { get; }
    public double VolumeFemtoliters => Volume * AncestralVolumeFemtoliters;
    public double SurfaceAreaSquareMicrometers => Area * (Math.PI * AncestralDiameterMicrometers *
        AncestralDiameterMicrometers);
    public double WaterFemtoliters => WaterFraction * VolumeFemtoliters;

    // Split the ancestral budget between bulk cytoplasm and envelope. The same weights
    // apply to growth, digestion and rupture. Expressed machinery is paid for separately.
    public static float BodyCostFactor(MorphologySettings shape)
    {
        const float envelopeShare = 0.25f;
        float area = shape.SurfaceArea / default(MorphologySettings).SurfaceArea;
        return (1 - envelopeShare) * shape.RelativeVolume + envelopeShare * area;
    }
}
