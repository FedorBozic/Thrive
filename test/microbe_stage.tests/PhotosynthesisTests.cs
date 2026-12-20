using System;
using System.Collections.Generic;
using System.Linq;
using AutoEvo;
using GdUnit4;
using Godot;
using Systems;
using static GdUnit4.Assertions;

[TestSuite]
[RequireGodotRuntime]
public class PhotosynthesisTests
{
    [TestCase("chromatophore")]
    [TestCase("chloroplast")]
    public void PigmentsTradePlacesAcrossLightEnvironments(string organelle)
    {
        var green = GetProcess(organelle, null);
        var red = GetProcess(organelle, "pigmentRed");
        var purple = GetProcess(organelle, "pigmentPurple");

        VerifyWinner("default", green, red, purple);
        VerifyWinner("ice_shelf", red, green, purple);
        VerifyWinner("mesopelagic", red, green, purple);
        VerifyWinner("coastal", purple, green, red);

        var water = (BiomeConditions)SimulationParameters.Instance.GetBiome("default").Conditions.Clone();
        AssertThat(Photosynthesis.Efficiency(green.Process.Pigment, water)).IsEqual(1.0f);
        water.CurrentCompoundAmounts[Compound.Sunlight] = new BiomeCompoundProperties { Ambient = 0 };
        foreach (var process in new[] { green, red, purple })
        {
            var dark = ProcessSystem.CalculateProcessMaximumSpeed(process, 1, water, CompoundAmountType.Current, false);
            AssertThat(dark.CurrentSpeed).IsEqual(0.0f);
        }
    }

    [TestCase]
    public void MixedThylakoidsShareGlycolysisAndKeepDistinctPigments()
    {
        var green = SimulationCacheTestFixtures.CreateOrganelle("chromatophore", new Hex(0, 0));
        var red = SimulationCacheTestFixtures.CreateOrganelle("chromatophore", new Hex(1, 0), "pigmentRed");
        var purple = SimulationCacheTestFixtures.CreateOrganelle("chromatophore", new Hex(0, 1), "pigmentPurple");
        List<TweakedProcess>? processes = null;
        ProcessSystem.ComputeActiveProcessList([green, red, purple], ref processes);
        AssertThat(processes.Count).IsEqual(4);
        AssertThat(processes.Single(p => p.Process.InternalName == "glycolysis").Rate).IsEqual(3.0f);
        AssertThat(processes.Select(p => p.Process.Pigment).Distinct().Count()).IsEqual(4);
    }

    [TestCase]
    public void CellPigmentWeightsReflectedLightByArea()
    {
        var cytoplasm = SimulationCacheTestFixtures.CreateOrganelle("cytoplasm", new Hex(0, 0));
        var green = SimulationCacheTestFixtures.CreateOrganelle("chloroplast", new Hex(1, 0));
        var red = SimulationCacheTestFixtures.CreateOrganelle("chromatophore", new Hex(-1, 0), "pigmentRed");
        var purple = SimulationCacheTestFixtures.CreateOrganelle("chromatophore", new Hex(0, 1), "pigmentPurple");

        var duplicate = new PlacedOrganelle(green.Definition, new Hex(3, 0), 0, null) { IsDuplicate = true };
        AssertThat(Photosynthesis.CellPigment([cytoplasm])).IsEqual(Vector4.Zero);
        AssertThat(Photosynthesis.CellPigment([red, duplicate]).IsEqualApprox(new Vector4(0.93f, 0.22f, 0.04f, 1)))
            .IsTrue();

        var mixed = Photosynthesis.CellPigment([green, red, purple, cytoplasm]);
        var expected = new Vector4(0.332f, 0.496f, 0.20f, 5.0f / 6);
        AssertThat(mixed.IsEqualApprox(expected)).IsTrue();
        AssertThat(Photosynthesis.CellPigment([purple, red, green, cytoplasm]).IsEqualApprox(mixed)).IsTrue();
    }

    [TestCase]
    public void AutoEvoCanSpecializeAndReturnToGreen()
    {
        var parameters = SimulationParameters.Instance;
        var species = new MicrobeSpecies(2001, "Solar", "test")
        {
            IsBacteria = true,
            MembraneType = parameters.GetMembrane("single"),
        };
        species.Organelles.Add(SimulationCacheTestFixtures.CreateOrganelle("chromatophore", new Hex(0, 0)));
        species.OnEdited();

        var pressure = new CompoundConversionEfficiencyPressure(Compound.Sunlight, Compound.Glucose, true, 1);
        var cache = SimulationCacheTestFixtures.CreateCache();
        var template = parameters.GetBiome("coastal");
        var patch = new Patch(new LocalizedString("Coast"), 1, template, BiomeType.Coastal,
            new PatchSnapshot((BiomeConditions)template.Conditions.Clone(), template.Background), 1);
        var strategies = pressure.Mutations.OfType<UpgradeOrganelle>().ToList();
        var random = new Random(1);
        var variants = Mutate(species);
        AssertThat(variants.Count).IsEqual(2);
        var best = variants.MaxBy(s => pressure.Score(s, patch, cache))!;
        AssertThat(pressure.Score(best, patch, cache)).IsGreater(pressure.Score(species, patch, cache));
        AssertThat(PigmentOf(best)).IsEqual(Photosynthesis.Pigment.Purple);
        AssertThat(Mutate(best).Any(s => PigmentOf(s) == Photosynthesis.Pigment.Green)).IsTrue();

        List<MicrobeSpecies> Mutate(MicrobeSpecies parent)
        {
            var result = new List<MicrobeSpecies>();
            foreach (var strategy in strategies)
            {
                var mutations = strategy.MutationsOf(parent, 10, true, random, patch.Biome, cache);
                if (mutations == null)
                    continue;

                foreach (var mutation in mutations)
                {
                    var child = (MicrobeSpecies)mutation.Species;
                    child.OnEdited();
                    result.Add(child);
                }
            }

            return result;
        }

        static Photosynthesis.Pigment PigmentOf(MicrobeSpecies cell)
        {
            return ProcessSystem.GetOrganelleProcesses(cell.Organelles.Organelles[0])
                .Single(p => p.Process.Pigment != Photosynthesis.Pigment.None).Process.Pigment;
        }
    }

    private static TweakedProcess GetProcess(string name, string? upgrade)
    {
        var organelle = SimulationCacheTestFixtures.CreateOrganelle(name, new Hex(0, 0), upgrade);
        return ProcessSystem.GetOrganelleProcesses(organelle)
            .Single(p => p.Process.Pigment != Photosynthesis.Pigment.None);
    }

    private static void VerifyWinner(string name, TweakedProcess winner, TweakedProcess other, TweakedProcess third)
    {
        var biome = SimulationParameters.Instance.GetBiome(name).Conditions;
        float best = Speed(winner);
        AssertThat(best).IsGreater(Speed(other));
        AssertThat(best).IsGreater(Speed(third));

        float Speed(TweakedProcess process)
        {
            var speed = ProcessSystem.CalculateProcessMaximumSpeed(process, 1, biome, CompoundAmountType.Biome, false);
            float factor = ProcessSystem.CalculateEnvironmentalSpeedFactor(process.Process, biome,
                CompoundAmountType.Biome);
            AssertThat(speed.CurrentSpeed).IsEqual(factor);
            return speed.CurrentSpeed;
        }
    }
}
