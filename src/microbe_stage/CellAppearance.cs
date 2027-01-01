using System;
using System.Collections.Generic;
using Components;
using Godot;

/// <summary>
///   Resting colours and coverage of the interior and membrane. The cytoplasmic mixture also
///   supplies the single species colour used in the UI. These visual weights have no effect on metabolism.
/// </summary>
internal readonly record struct CellAppearance(Color Colour, float Packing, Color MembraneColour,
    float MembraneCoverage, Color ThylakoidColour = default, float ThylakoidPacking = 0,
    Color RhodopsinColour = default, float RhodopsinCoverage = 0, float WallThickness = 0,
    int OrganicShare = 0, int HydrolaseShare = 0)
{
    internal static readonly Color TransportPigment = new(0.45f, 0.71f, 0.68f);
    internal static readonly Color HydrolasePigment = new(0.81f, 0.66f, 0.46f);

    private static readonly Color ClearCytoplasm = new(0.68f, 0.86f, 1.0f);

    public static CellAppearance Calculate(IReadOnlyList<IReadOnlyPositionedOrganelle> organelles,
        MorphologySettings? morphology, OrganelleTemplate? preview = null, float previewLevel = 1,
        OrganelleSlider? slider = null)
    {
        float volume = morphology?.RelativeVolume ?? 1;

        Mixture interior = default;
        Mixture surface = default;
        Mixture thylakoids = default;
        Mixture pumps = default;
        float wallThickness = 0;
        double solvent = 0;
        double basalSurface = 0;
        for (int i = 0; i < organelles.Count; ++i)
        {
            var organelle = organelles[i];
            if (organelle is PlacedOrganelle { IsDuplicate: true })
                continue;

            // The wall has its own outer band. It contributes no pigment to either underlying layer.
            if (organelle.Definition.WallThicknessSlider is { } wall)
            {
                float level = ReferenceEquals(organelle, preview) && slider == wall ?
                    previewLevel : wall.Level(organelle.Upgrades);
                wallThickness = level / wall.Max;
                continue;
            }

            // Use the same demand as the editor rings. Nucleated cells have placed structures
            // instead of a bacterial volume budget, so weight those by their expressed area.
            float amount;
            float area = 0;
            if (morphology.HasValue)
            {
                var demand = BacterialPhysiology.SystemDemand(organelle, volume, preview, previewLevel, slider);
                amount = demand.Interior;
                area = demand.Surface;
            }
            else
            {
                amount = organelle.Definition.HexCount *
                    BacterialExpression.Investment(organelle.Definition, organelle.Upgrades);
            }

            if (organelle.Definition.InternalName == "cytoplasm")
            {
                solvent += amount;
                basalSurface += area;
                continue;
            }

            // The injector takes its colour from the membrane. Count its space without mixing in its card colour.
            Color? colour = organelle.Definition.PenetrationSlider != null ?
                null : Photosynthesis.SystemColour(organelle);
            interior.Add(colour, amount);
            surface.Add(colour, area);

            // Identify pumps by pathway because thylakoids can also carry purple pigment.
            if (morphology.HasValue && organelle.Definition.InternalName == "chromatophore")
            {
                thylakoids.Add(colour, amount);
            }
            else if (organelle.Definition.Innovation == PhototrophicPathway.Pump)
            {
                pumps.Add(colour, area);
            }
        }

        // Treat the basal cytoplasm as clear. Saturate at the capacity limit, even if overbooked.
        double available = morphology.HasValue ? volume - solvent : interior.Amount + solvent;
        double capacity = Math.Max(interior.Amount, available);
        float packing = interior.Amount <= 0 ? 0 : (float)(interior.Amount / capacity);
        var body = interior.Colour(solvent);
        if (morphology is not { } shape)
            return new CellAppearance(body, packing, body, 0, WallThickness: wallThickness);

        // The transporter footprint is already in the load. Split its visual weight between pores
        // and enzyme heads without charging hydrolases a second time or changing pump coverage.
        var occupancy = SimulationParameters.Instance.BacterialOccupancy;
        float load = occupancy.CalculateMembraneLoad(shape, (float)(basalSurface + surface.Amount),
            out float transportArea);
        float sheets = thylakoids.Amount <= 0 ? 0 : (float)(thylakoids.Amount / capacity);
        double clearSurface = basalSurface + transportArea;
        float coverage = Math.Min(1, load);
        float patches = pumps.Amount <= 0 ? 0 : (float)(coverage * pumps.Amount / (surface.Amount + clearSurface));
        int hydrolases = Math.Clamp(shape.HydrolaseShare, 0, shape.HydrolaseLimit);
        if (shape.OrganicShare > 0)
        {
            float organic = occupancy.OrganicTransportArea(shape);
            clearSurface -= organic;
            float amber = organic * hydrolases / (shape.OrganicShare + hydrolases);
            surface.Add(TransportPigment, organic - amber);
            surface.Add(HydrolasePigment, amber);
        }

        return new CellAppearance(body, packing, surface.Colour(clearSurface), coverage,
            thylakoids.Colour(0), sheets, pumps.Colour(0), patches, wallThickness, shape.OrganicShare, hydrolases);
    }

    public CellAppearance WithHueVariation(uint sample)
    {
        return this with
        {
            Colour = CellPropertiesHelpers.VariedColour(Colour, sample),
            MembraneColour = CellPropertiesHelpers.VariedColour(MembraneColour, sample),
            ThylakoidColour = CellPropertiesHelpers.VariedColour(ThylakoidColour, sample),
            RhodopsinColour = CellPropertiesHelpers.VariedColour(RhodopsinColour, sample),
        };
    }

    // Accumulate before rounding so inventory order doesn't affect the visual hash.
    private struct Mixture
    {
        private double red;
        private double green;
        private double blue;
        private double pigmented;

        public double Amount { get; private set; }

        public void Add(Color? colour, float amount)
        {
            Amount += amount;
            if (colour is not { } pigment)
                return;

            red += pigment.R * amount;
            green += pigment.G * amount;
            blue += pigment.B * amount;
            pigmented += amount;
        }

        public readonly Color Colour(double clear)
        {
            if (pigmented <= 0)
                return ClearCytoplasm;

            var mixture = new Color((float)(red / pigmented), (float)(green / pigmented), (float)(blue / pigmented));
            float tint = (float)(pigmented / (pigmented + 0.25 * clear));
            return ClearCytoplasm.Lerp(mixture, tint);
        }
    }
}
