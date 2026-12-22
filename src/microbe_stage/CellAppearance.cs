using System;
using System.Collections.Generic;
using Godot;

/// <summary>
///   Resting colour and cloud cover of the inherited cell. These visual weights have no effect on
///   metabolism. Cytoplasm itself is a weakly tinted solvent, even at a large cell volume.
/// </summary>
internal readonly record struct CellAppearance(Color Colour, float Packing)
{
    private static readonly Color ClearCytoplasm = new(0.68f, 0.86f, 1.0f);

    public static CellAppearance Calculate(IReadOnlyList<IReadOnlyPositionedOrganelle> organelles,
        MorphologySettings? morphology, OrganelleTemplate? preview = null, float previewLevel = 1)
    {
        float volume = morphology?.RelativeVolume ?? 1;

        // Accumulate before rounding to a display colour so inventory order doesn't affect the visual hash.
        double solvent = 0;
        double contents = 0;
        double red = 0;
        double green = 0;
        double blue = 0;
        for (int i = 0; i < organelles.Count; ++i)
        {
            var organelle = organelles[i];
            if (organelle is PlacedOrganelle { IsDuplicate: true })
                continue;

            // Use the same demand as the editor rings. Nucleated cells have placed structures
            // instead of a bacterial volume budget, so weight those by their expressed area.
            float amount = morphology.HasValue ?
                BacterialPhysiology.SystemDemand(organelle, volume, preview, previewLevel).Interior :
                organelle.Definition.HexCount *
                BacterialExpression.Investment(organelle.Definition, organelle.Upgrades);

            if (organelle.Definition.InternalName == "cytoplasm")
            {
                solvent += amount;
                continue;
            }

            var colour = Photosynthesis.SystemColour(organelle);
            red += colour.R * amount;
            green += colour.G * amount;
            blue += colour.B * amount;
            contents += amount;
        }

        if (contents <= 0)
            return new CellAppearance(ClearCytoplasm, 0);

        // Treat the basal cytoplasm as clear. Saturate at the capacity limit, even if overbooked.
        double available = morphology.HasValue ? volume - solvent : contents + solvent;
        float packing = available > 0 ? (float)Math.Min(1, contents / available) : 1;
        var mixture = new Color((float)(red / contents), (float)(green / contents), (float)(blue / contents));
        float tint = (float)(contents / (contents + 0.25 * solvent));
        return new CellAppearance(ClearCytoplasm.Lerp(mixture, tint), packing);
    }
}
