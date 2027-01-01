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
        return Calculate(SimulationParameters.Instance.BacterialOccupancy, systems, shape, preview, previewLevel,
            slider);
    }

    public static BacterialPhysiology Calculate(BacterialOccupancy occupancy,
        IReadOnlyList<IReadOnlyPositionedOrganelle> systems, MorphologySettings shape,
        OrganelleTemplate? preview = null, float previewLevel = 1, OrganelleSlider? slider = null)
    {
        float volume = shape.RelativeVolume;
        float cytoplasm = 0;
        float membrane = 0;
        var (transport, digestion) = OrganicProteinDemand(shape);
        float proteins = occupancy.StrokeProteins(shape) + transport + digestion;

        for (int i = 0; i < systems.Count; ++i)
        {
            var demand = SystemDemand(systems[i], volume, preview, previewLevel, slider);
            cytoplasm += demand.Interior;
            membrane += demand.Surface;
            proteins += demand.Enzymes;
        }

        float interiorLoad = cytoplasm / volume;
        float surfaceLoad = occupancy.CalculateMembraneLoad(shape, membrane, out _);
        float proteinLoad = proteins / volume;
        float storage = 1 / Math.Max(1, interiorLoad);
        float coverage = 1 / Math.Max(1, surfaceLoad);
        float efficiency = Math.Min(Math.Min(storage, coverage), 1 / Math.Max(1, proteinLoad));

        return new BacterialPhysiology(interiorLoad, surfaceLoad, proteinLoad, storage, efficiency, coverage);
    }

    // Both dials specify percentages of the whole cell's protein capacity. Convert to the same
    // volume-scaled demand as installed systems so the capacity ring can attribute each part.
    internal static (float Transport, float Digestion) OrganicProteinDemand(MorphologySettings shape)
    {
        float perPoint = shape.RelativeVolume / 100;
        return (shape.OrganicShare * perPoint, shape.HydrolaseShare * perPoint);
    }

    internal static (float Interior, float Surface, float Enzymes) SystemDemand(
        IReadOnlyPositionedOrganelle system, float volume, OrganelleTemplate? preview, float previewLevel,
        OrganelleSlider? slider = null)
    {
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

            return system.Definition.Occupancy.PilusDemand(PilusUpgrades.From(system.Upgrades), strength);
        }

        float expression = ReferenceEquals(system, preview) ? previewLevel :
            BacterialExpression.Investment(system.Definition, system.Upgrades);

        // Both injector dials preview the combined protein investment across the installed layout.
        if (system.Definition.PenetrationSlider != null)
            return system.Definition.Occupancy.InjectorDemand(InjectorUpgrades.From(system.Upgrades), expression);

        var demand = Demand(system.Definition, volume, system.Upgrades);
        return (demand.Interior * expression, demand.Surface * expression, demand.Enzymes * expression);
    }

    internal static (float Interior, float Surface, float Enzymes) Demand(OrganelleDefinition definition, float volume,
        IReadOnlyOrganelleUpgrades? upgrades = null)
    {
        var occupancy = definition.Occupancy;
        if (definition.HasMovementComponent)
        {
            var flagellum = upgrades?.CustomUpgradeData as FlagellumUpgrades;
            return occupancy.FlagellarDemand(flagellum?.Distribution ?? default, flagellum?.LengthFraction ?? 0);
        }

        // Basal cytoplasm and granules occupy a share of the interior and require enzymes
        // in proportion to volume. Their surface reservations remain fixed.
        float scale = occupancy.ScaleCytoplasmAndProteinWithVolume ? volume : 1;
        return (occupancy.Cytoplasm * scale, occupancy.Membrane, occupancy.Protein * scale);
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
