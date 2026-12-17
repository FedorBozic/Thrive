using System;
using System.Collections.Generic;

/// <summary>
///   Expression costs are balance units per system, independent of placement. A reference sphere supplies
///   one unit of each space. Overbooking a compartment dilutes effective expression proportionally, so
///   existing designs remain viable and stacking copies eventually stops increasing throughput.
/// </summary>
public readonly record struct BacterialPhysiology(float CytoplasmLoad, float MembraneLoad, float ProteinLoad,
    float StorageFactor, float MetabolismFactor, float UptakeFactor)
{
    public static readonly BacterialPhysiology Unrestricted = new(0, 0, 0, 1, 1, 1);

    public static BacterialPhysiology Calculate(IReadOnlyList<IReadOnlyPositionedOrganelle> systems,
        MorphologySettings shape)
    {
        float cytoplasm = 0;
        float membrane = 0;
        float proteins = 0;

        for (int i = 0; i < systems.Count; ++i)
        {
            var definition = systems[i].Definition;
            (float Interior, float Surface, float Enzymes) demand = definition.InternalName switch
            {
                "cytoplasm" => (0.20f, 0.04f, 0.10f),
                "chromatophore" or "rusticyanin" or "chemoSynthesizingProteins" or "thermosynthase" =>
                    (0.16f, 0.35f, 0.25f),
                _ when definition.PositionedExternally => (0.08f, 0.30f, 0.05f),
                _ => (0.30f, 0.06f, 0.25f),
            };

            cytoplasm += demand.Interior;
            membrane += demand.Surface;
            proteins += demand.Enzymes;
        }

        // Transporters also occupy membrane. Enzyme supply scales with expressed protein mass.
        float volume = shape.RelativeVolume;
        float area = shape.SurfaceArea / default(MorphologySettings).SurfaceArea;
        float metabolism = shape.MetabolismShare / 55.0f;
        float transport = shape.TransportShare / 20.0f;
        float interiorLoad = cytoplasm / volume;
        float surfaceLoad = (membrane + 0.1f * transport * volume) / area;
        float proteinLoad = proteins / (volume * metabolism);
        float storage = 1 / Math.Max(1, interiorLoad);
        float coverage = 1 / Math.Max(1, surfaceLoad);
        float expression = Math.Min(Math.Min(storage, coverage), 1 / Math.Max(1, proteinLoad));

        return new BacterialPhysiology(interiorLoad, surfaceLoad, proteinLoad, storage,
            expression * MathF.Sqrt(metabolism), coverage * MathF.Sqrt(transport));
    }
}
