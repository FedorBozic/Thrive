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
    public void CellAppearanceUsesExpressedAreaAndIgnoresDaughterCopies()
    {
        var cytoplasm = SimulationCacheTestFixtures.CreateOrganelle("cytoplasm", new Hex(0, 0));
        var green = SimulationCacheTestFixtures.CreateOrganelle("chloroplast", new Hex(1, 0));
        var red = SimulationCacheTestFixtures.CreateOrganelle("chromatophore", new Hex(-1, 0), "pigmentRed");
        var purple = SimulationCacheTestFixtures.CreateOrganelle("chromatophore", new Hex(0, 1), "pigmentPurple");

        var duplicate = new PlacedOrganelle(green.Definition, new Hex(3, 0), 0, null) { IsDuplicate = true };
        var single = CellAppearance.Calculate([red], null);
        AssertThat(CellAppearance.Calculate([red, duplicate], null) == single).IsTrue();
        AssertThat(single.Colour.R).IsGreater(single.Colour.G);
        AssertThat(Photosynthesis.SystemColour(purple).B).IsGreater(Photosynthesis.SystemColour(purple).G);

        var mixed = CellAppearance.Calculate([green, red, purple, cytoplasm], null);
        AssertThat(mixed.Packing).IsEqualApprox(5.0f / 6, 0.00001f);
        AssertThat(mixed.Colour.G).IsGreater(mixed.Colour.R);
        var reordered = CellAppearance.Calculate([purple, red, green, cytoplasm], null);
        AssertThat(reordered.Colour.IsEqualApprox(mixed.Colour)).IsTrue();
    }

    [TestCase]
    public void PendingSystemsMixByInteriorDemandAndIgnoreOldColourActions()
    {
        var cell = SimulationCacheTestFixtures.CreateMicrobe(1, "Test", "single", "cytoplasm", "acetogenesis");
        var edits = new CellTypeEditsFacade(cell);
        var green = SimulationCacheTestFixtures.CreateOrganelle("chromatophore", new Hex(0, 1));
        edits.AppendAction(new OrganellePlacementActionData(green, green.Position, 0));
        edits.AppendAction(new ColourActionData(Colors.Black, cell.Colour));

        var solvent = CellAppearance.Calculate([cell.Organelles[0]], cell.Morphology).Colour;
        var amber = cell.Organelles[1].Definition.IconTint;
        var pigment = Photosynthesis.SystemColour(green);
        var expected = (solvent * 0.05f + amber * 0.30f + pigment * 0.16f) / 0.51f;
        AssertThat(edits.Colour.IsEqualApprox(expected)).IsTrue();
        edits.ClearActiveActions();
        AssertThat(edits.Colour).IsEqual(cell.Colour);
    }

    [TestCase]
    public void CytoplasmFillsWithInvestmentAndDilutesWithVolume()
    {
        var cell = new MicrobeSpecies(1, "Test", "solvent");
        GameWorld.SetInitialSpeciesProperties(cell, new(), new());
        var layout = cell.Organelles.Organelles;
        var clear = CellAppearance.Calculate(layout, cell.Morphology);
        AssertThat(clear.Packing).IsEqual(0.0f);
        AssertThat(clear.Colour.B).IsGreater(clear.Colour.G);
        AssertThat(clear.Colour.G).IsGreater(clear.Colour.R);

        var pathway = SimulationCacheTestFixtures.CreateOrganelle("acetogenesis", new Hex(1, 0));
        cell.Organelles.Add(pathway);
        var starter = CellAppearance.Calculate(layout, cell.Morphology);
        AssertThat(starter.Colour).IsEqual(cell.SpeciesColour);
        AssertThat(starter.Colour.R).IsGreater(starter.Colour.B);
        AssertThat(starter.Packing).IsEqualApprox((cell.Physiology.CytoplasmLoad - 0.2f) / 0.8f, 0.00001f);
        var preview = CellAppearance.Calculate(layout, cell.Morphology, pathway, 2);
        AssertThat(preview.Packing).IsEqualApprox(starter.Packing * 2, 0.00001f);
        AssertThat(cell.Colour).IsEqual(starter.Colour);

        pathway.ModifiableUpgrades = new OrganelleUpgrades();
        var originalHash = pathway.GetVisualHashCode();
        pathway.ModifiableUpgrades.SetSlider(pathway.Definition.ExpressionSlider!, 11);
        AssertThat(pathway.GetVisualHashCode()).IsNotEqual(originalHash);
        AssertThat(CellAppearance.Calculate(layout, cell.Morphology) == preview).IsTrue();
        AssertThat(cell.Morphology.RelativeVolume).IsEqual(1.0f);
        cell.Morphology = new MorphologySettings(0, 0, 0, 100);
        AssertThat(CellAppearance.Calculate(layout, cell.Morphology) == starter).IsTrue();
        cell.Morphology = new MorphologySettings(0, 0, 0, -65);
        AssertThat(CellAppearance.Calculate(layout, cell.Morphology).Packing).IsEqual(1.0f);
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
