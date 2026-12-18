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
    public void ControlledCompetitionsConserveSupplyAndReproduceFeedingWindows()
    {
        var trials = EvolutionCalibration.Run(101, 2);
        foreach (var trial in trials)
        {
            AssertThat(trial.Test.Energy + trial.Control.Energy).IsLessEqual(trial.Available + 0.01f);
            AssertThat((double)trial.Test.Energy).IsLessEqual(trial.Test.Limit + 0.01);
            AssertThat((double)trial.Control.Energy).IsLessEqual(trial.Control.Limit + 0.01);
            if (trial.Axis != "Supply")
                continue;

            AssertThat(trial.Test == trial.Control).IsTrue();
            AssertThat(trial.Final).IsEqual(trial.ControlFinal);
        }

        var crowded = trials.Where(t => t.Axis == "Chain" && t.Grazer == 5 && t.Opening == 1000 && t.Glucose == 6);
        AssertThat(crowded.Single(t => t.Variant == "3").Test.Refuge).IsFalse();
        AssertThat(crowded.Single(t => t.Variant == "4").Test.Refuge).IsTrue();
        AssertThat(crowded.Single(t => t.Variant == "5").Test.Capacity).IsGreater(0L);

        var affinity = trials.Single(t => t.Axis == "Protein" && t.Variant == "Affinity" &&
            t.Glucose == 0.25f && t.Opening == 100);
        AssertThat(affinity.Test.Limit).IsGreater(affinity.Control.Limit);
        AssertThat(affinity.Control.Limit).IsGreater(0.0);
    }

    [TestCase]
    public void PopulationLabelsDistinguishDensityFromCombinedSamples()
    {
        var cell = new MicrobeSpecies(1, "Test", "density") { ColonySize = 5 };
        AssertThat(Species.ScalePopulationByType(cell, 100)).IsEqual(100.0);
        AssertThat(MicrobePopulation.Density(100).TranslationKey).IsEqual("MICROBE_CELL_DENSITY");
        AssertThat(MicrobePopulation.SampleTotal(100).TranslationKey).IsEqual("MICROBE_SAMPLED_CELLS");
        AssertThat(MicrobePopulation.Global(cell, 100)).IsEqual(MicrobePopulation.SampleTotal(100).ToString());
    }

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
