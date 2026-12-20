using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using AutoEvo;

/// <summary>
///   Optional post-selection observations. The main history and restart checkpoints stay unchanged.
///   Keep the reaction rates separate from the factors used to allocate patch production and uptake.
/// </summary>
internal static class EvolutionModifierTelemetry
{
    public static void Write(string snapshot, GameWorld world, int generation)
    {
        string folder = Path.Combine(Path.GetDirectoryName(snapshot)!, "modifiers");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, Path.GetFileName(snapshot));
        var data = new
        {
            world.WorldSettings.Seed,
            Generation = generation,
            Definitions = SimulationParameters.Instance.ProcessModifiers.Definitions.ToDictionary(d => d.Key, d => new
            {
                d.Value.Name,
                d.Value.Description,
                Target = d.Value.Target.ToString(),
                Operation = d.Value.Operation.ToString(),
                Format = d.Value.Display.Format.ToString(),
            }),
            Residents = Residents(world),
        };

        using (var output = new GZipStream(File.Create(path + ".tmp"), CompressionLevel.Fastest))
            JsonSerializer.Serialize(output, data);

        File.Move(path + ".tmp", path, true);
    }

    private static IEnumerable<object> Residents(GameWorld world)
    {
        var cache = new SimulationCache(world.WorldSettings);
        foreach (var patch in world.Map.Patches.Values.OrderBy(p => p.ID))
        {
            foreach (var species in patch.SpeciesInPatch.Keys.OfType<MicrobeSpecies>().OrderBy(s => s.ID))
            {
                if (patch.GetSpeciesSimulationPopulation(species) <= 0)
                    continue;

                var processes = ProcessInspection.InPatch(species, patch.Biome, cache);
                if (processes.Count == 0)
                    continue;

                var cell = processes[0];
                yield return new
                {
                    Patch = patch.ID,
                    Biome = patch.BiomeType.ToString(),
                    Species = species.ID,
                    species.FormattedName,
                    cell.CellSpeed,
                    cell.Specialisation,
                    cell.Tolerances.HealthModifier,
                    cell.Tolerances.OsmoregulationModifier,
                    cell.Tolerances.SliderOsmoregulationAdditionalModifier,
                    CellEffects = Effects(cell.CellEffects),
                    Reactions = processes.Select(p => new
                    {
                        p.Process.Process.InternalName,
                        p.Process.Process.Name,
                        p.Process.Rate,
                        p.Speed,
                        Products = p.Process.Process.Outputs.ToDictionary(o => o.Key.InternalName,
                            o => p.Speed * o.Value),
                        Sources = p.Sources.Select(s => new
                        {
                            s.Definition.InternalName,
                            s.Definition.Name,
                            s.BaseRate,
                            s.Rate,
                            Effects = Effects(s.Effects),
                        }),
                        Effects = Effects(p.Effects),
                    }),
                };
            }
        }
    }

    private static IEnumerable<object> Effects(List<ProcessModifierEffect> effects)
    {
        return effects.Select(e => new
        {
            ID = e.Definition.InternalName,
            e.Input,
            e.Requirement,
            Compound = e.Compound == Compound.Invalid ? null : e.Compound.ToString(),
            e.Value,
            e.Visible,
        });
    }
}
