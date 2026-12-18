using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using GdUnit4;
using static GdUnit4.Assertions;

/// <summary>
///   Checks the lab archive against the live world and exercises another generation after reload.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class EvolutionLabTests
{
    [TestCase]
    public void CheckpointAndTelemetryPreserveWorld()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var world = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 32 }).GameWorld;
            var run = EvolutionLab.Advance(world, 17);
            var archive = Path.Combine(directory.FullName, "world.bin");
            var snapshot = Path.Combine(directory.FullName, "sample.gz");
            EvolutionTelemetry.Write(snapshot, world, 1, 17, run);
            EvolutionLab.SaveWorld(world, archive);

            using var data = new GZipStream(File.OpenRead(snapshot), CompressionMode.Decompress);
            using var document = JsonDocument.Parse(data);
            var root = document.RootElement;
            AssertThat(root.GetProperty("RunSeed").GetInt64()).IsEqual(17);
            AssertThat(root.GetProperty("Patches").GetArrayLength()).IsEqual(world.Map.Patches.Count);

            var accounting = root.GetProperty("Accounting");
            AssertThat(accounting.GetProperty("CompetitionVersion").GetInt32()).IsEqual(2);
            AssertThat(accounting.GetProperty("ResourceChanges").EnumerateArray()
                .Any(c => c.GetProperty("Consumed").GetDouble() > 0)).IsTrue();
            var awards = accounting.GetProperty("Budgets").EnumerateArray()
                .SelectMany(b => b.GetProperty("Awards").EnumerateArray()).ToArray();
            AssertThat(awards.Length > 0).IsTrue();
            AssertThat(awards.All(a => a.GetProperty("Energy").GetDouble() <=
                a.GetProperty("Limit").GetDouble() * 1.00001)).IsTrue();
            foreach (var award in awards)
                AssertThat(award.GetProperty("Performance").GetDouble() is > 0 and <= 1).IsTrue();

            var outcomes = accounting.GetProperty("Outcomes").EnumerateArray().ToArray();
            AssertThat(outcomes.Sum(o => o.GetProperty("Previous").GetInt64())).IsEqual(100L);
            AssertThat(outcomes.Sum(o => o.GetProperty("Opening").GetInt64())).IsEqual(100L);
            foreach (var outcome in outcomes)
            {
                long opening = outcome.GetProperty("Opening").GetInt64();
                long capacity = outcome.GetProperty("Capacity").GetInt64();
                AssertThat(outcome.GetProperty("Population").GetInt64())
                    .IsEqual(AutoEvo.PopulationDynamics.Advance(opening, capacity));
            }

            var loaded = EvolutionLab.LoadWorld(archive);
            AssertThat(loaded.WorldSettings.Seed).IsEqual(32);
            AssertThat(loaded.TotalPassedTime).IsEqual(world.TotalPassedTime);
            var species = root.GetProperty("Species").EnumerateArray().ToArray();
            AssertThat(species.Length).IsEqual(world.Species.Values.Count(s => s.Population > 0));
            foreach (var item in species)
            {
                var id = item.GetProperty("ID").GetUInt32();
                AssertThat(item.GetProperty("Population").GetInt64()).IsEqual(loaded.Species[id].Population);
            }

            EvolutionLab.Advance(loaded, 18);
            AssertThat(loaded.GenerationHistory.Keys.Max()).IsEqual(2);
            AssertThat(world.GenerationHistory.Keys.Max()).IsEqual(1);
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
