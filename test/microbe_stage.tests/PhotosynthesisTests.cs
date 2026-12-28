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
        var larger = CellAppearance.Calculate(layout, cell.Morphology);
        AssertThat(larger.Colour).IsEqual(starter.Colour);
        AssertThat(larger.Packing).IsEqual(starter.Packing);
        AssertThat(larger.MembraneCoverage).IsEqualApprox(cell.Physiology.MembraneLoad, 0.00001f);
        AssertThat(larger.MembraneCoverage).IsGreater(starter.MembraneCoverage);
        cell.Morphology = new MorphologySettings(0, 0, 0, -65);
        AssertThat(CellAppearance.Calculate(layout, cell.Morphology).Packing).IsEqual(1.0f);
    }

    [TestCase]
    public void InjectorOccupiesSpaceWithoutChangingEitherPigmentMixture()
    {
        var cell = SimulationCacheTestFixtures.CreateMicrobe(1, "Test", "single", "cytoplasm", "acetogenesis",
            "rhodopsin", "contractileInjector");
        var systems = cell.Organelles.Organelles;
        var original = CellAppearance.Calculate([systems[0], systems[1], systems[2]], cell.Morphology);
        var installed = CellAppearance.Calculate(systems, cell.Morphology);

        AssertThat(installed.Colour).IsEqual(original.Colour);
        AssertThat(installed.MembraneColour).IsEqual(original.MembraneColour);
        AssertThat(installed.Packing).IsGreater(original.Packing);
        AssertThat(installed.MembraneCoverage).IsGreater(original.MembraneCoverage);
        AssertThat(installed.RhodopsinCoverage).IsEqualApprox(original.RhodopsinCoverage, 0.00001f);
    }

    [TestCase]
    public void EachCompartmentUsesItsOwnInvestmentAndCapacity()
    {
        var cell = SimulationCacheTestFixtures.CreateMicrobe(1, "Test", "single", "cytoplasm", "acetogenesis",
            "rhodopsin");
        var layout = cell.Organelles.Organelles;
        var clear = CellAppearance.Calculate([layout[0]], cell.Morphology);
        var amber = layout[1].Definition.IconTint;
        var purple = Photosynthesis.SystemColour(layout[2]);
        var mixed = CellAppearance.Calculate(layout, cell.Morphology);

        // The anchor and uptake sites give a quarter-strength blue background.
        var body = (clear.Colour * 0.05f + amber * 0.30f + purple * 0.12f) / 0.47f;
        var film = (clear.Colour * 0.035f + amber * 0.06f + purple * 0.28f) / 0.375f;
        AssertThat(mixed.Colour.IsEqualApprox(body)).IsTrue();
        AssertThat(mixed.MembraneColour.IsEqualApprox(film)).IsTrue();
        AssertThat(mixed.MembraneCoverage).IsEqualApprox(0.48f, 0.00001f);
        AssertThat(mixed.RhodopsinCoverage).IsEqualApprox(0.28f, 0.00001f);
        AssertThat(mixed.RhodopsinColour.IsEqualApprox(purple)).IsTrue();
        AssertThat(mixed.Packing).IsEqualApprox(0.42f / 0.80f, 0.00001f);

        var rod = cell.Morphology with { Elongation = 90 };
        var stretched = CellAppearance.Calculate(layout, rod);
        AssertThat(stretched.MembraneCoverage).IsLess(mixed.MembraneCoverage);
        float pumpArea = 0.28f * cell.Morphology.SurfaceArea / rod.SurfaceArea;
        AssertThat(stretched.RhodopsinCoverage).IsEqualApprox(pumpArea, 0.00001f);
        AssertThat(stretched.MembraneColour).IsEqual(mixed.MembraneColour);
        AssertThat(stretched.Packing).IsEqual(mixed.Packing);
        var moreSites = rod with { TransportChange = 10, OrganicShare = 5 };
        var uptake = CellAppearance.Calculate(layout, moreSites);
        var budget = BacterialPhysiology.Calculate(layout, moreSites);
        AssertThat(uptake.MembraneCoverage).IsEqualApprox(budget.MembraneLoad, 0.00001f);
        AssertThat(uptake.MembraneCoverage).IsGreater(stretched.MembraneCoverage);
        AssertThat(uptake.Colour).IsEqual(mixed.Colour);
        AssertThat(uptake.RhodopsinCoverage).IsEqualApprox(pumpArea, 0.00001f);

        var extra = new PlacedOrganelle(layout[2].Definition, new Hex(0, 2), 0, null) { IsDuplicate = true };
        AssertThat(CellAppearance.Calculate([layout[2], layout[0], extra, layout[1]], cell.Morphology) == mixed)
            .IsTrue();
    }

    [TestCase]
    public void ThylakoidSheetsUseOnlyTheirOwnExpressedPigmentAndInteriorSpace()
    {
        var anchor = SimulationCacheTestFixtures.CreateOrganelle("cytoplasm", default);
        var green = SimulationCacheTestFixtures.CreateOrganelle("chromatophore", new Hex(1, 0));
        var red = SimulationCacheTestFixtures.CreateOrganelle("chromatophore", new Hex(-1, 0), "pigmentRed");
        var pump = SimulationCacheTestFixtures.CreateOrganelle("rhodopsin", new Hex(0, 1));
        var shape = default(MorphologySettings);
        AssertThat(CellAppearance.Calculate([anchor, pump], shape).ThylakoidPacking).IsEqual(0.0f);
        AssertThat(CellAppearance.Calculate([anchor, green], null).ThylakoidPacking).IsEqual(0.0f);

        var layout = new[] { anchor, green, red, pump };
        var mixed = CellAppearance.Calculate(layout, shape, red, 3);
        var pigment = Photosynthesis.SystemColour(green).Lerp(Photosynthesis.SystemColour(red), 0.75f);
        AssertThat(mixed.ThylakoidColour.IsEqualApprox(pigment)).IsTrue();
        AssertThat(mixed.ThylakoidPacking).IsEqualApprox(0.8f, 0.00001f);

        red.ModifiableUpgrades!.SetSlider(red.Definition.ExpressionSlider!, 21);
        var duplicate = new PlacedOrganelle(green.Definition, new Hex(0, 2), 0, null) { IsDuplicate = true };
        AssertThat(CellAppearance.Calculate([.. layout, duplicate], shape) == mixed).IsTrue();
        var rod = CellAppearance.Calculate(layout, shape with { Elongation = 40, VolumeChange = 100 });
        AssertThat(rod.ThylakoidPacking).IsEqualApprox(0.4f, 0.00001f);
        AssertThat(rod.ThylakoidColour.IsEqualApprox(pigment)).IsTrue();
    }

    [TestCase]
    public void RhodopsinPatchesFollowPumpDemandIndependentlyOfPurpleSheets()
    {
        var anchor = SimulationCacheTestFixtures.CreateOrganelle("cytoplasm", default);
        var pump = SimulationCacheTestFixtures.CreateOrganelle("rhodopsin", new Hex(1, 0));
        var purple = SimulationCacheTestFixtures.CreateOrganelle("chromatophore", new Hex(-1, 0), "pigmentPurple");
        var shape = new MorphologySettings(0, 0, 0, 200);
        AssertThat(CellAppearance.Calculate([anchor, purple], shape).RhodopsinCoverage).IsEqual(0.0f);
        AssertThat(CellAppearance.Calculate([anchor, pump], null).RhodopsinCoverage).IsEqual(0.0f);

        var layout = new[] { anchor, pump, purple };
        var inherited = CellAppearance.Calculate(layout, shape);
        var preview = CellAppearance.Calculate(layout, shape, pump, 4);
        AssertThat(preview.RhodopsinCoverage).IsEqualApprox(4 * inherited.RhodopsinCoverage, 0.00001f);
        AssertThat(preview.ThylakoidPacking).IsEqual(inherited.ThylakoidPacking);
        AssertThat(preview.ThylakoidColour).IsEqual(inherited.ThylakoidColour);

        pump.ModifiableUpgrades = new OrganelleUpgrades();
        pump.ModifiableUpgrades.SetSlider(pump.Definition.ExpressionSlider!, 31);
        AssertThat(CellAppearance.Calculate(layout, shape) == preview).IsTrue();
    }

    [TestCase(10, 1)]
    [TestCase(1, 10)]
    public void PigmentRatiosSurviveOverbooking(int thylakoids, int pumps)
    {
        var anchor = SimulationCacheTestFixtures.CreateOrganelle("cytoplasm", default);
        var green = SimulationCacheTestFixtures.CreateOrganelle("chromatophore", new Hex(1, 0));
        var purple = SimulationCacheTestFixtures.CreateOrganelle("rhodopsin", new Hex(0, 1));
        var shape = default(MorphologySettings);
        var clear = CellAppearance.Calculate([anchor], shape).Colour;
        var layout = new List<OrganelleTemplate> { anchor };
        layout.AddRange(Enumerable.Repeat(green, thylakoids));
        layout.AddRange(Enumerable.Repeat(purple, pumps));
        var appearance = CellAppearance.Calculate(layout, shape);
        AssertThat(appearance.MembraneCoverage).IsEqual(1.0f);
        AssertThat(appearance.Packing).IsEqual(1.0f);
        AssertThat(appearance.Colour.IsEqualApprox(Mix(0.16f, 0.12f, 0.05f))).IsTrue();
        AssertThat(appearance.MembraneColour.IsEqualApprox(Mix(0.35f, 0.28f, 0.035f))).IsTrue();

        float pumpShare = 0.28f * pumps / (0.35f * thylakoids + 0.28f * pumps + 0.14f);
        AssertThat(appearance.RhodopsinCoverage).IsEqualApprox(pumpShare, 0.00001f);
        AssertThat(appearance.RhodopsinColour.IsEqualApprox(Photosynthesis.SystemColour(purple))).IsTrue();
        float sheetShare = 0.16f * thylakoids / (0.16f * thylakoids + 0.12f * pumps);
        AssertThat(appearance.ThylakoidPacking).IsEqualApprox(sheetShare, 0.00001f);
        AssertThat(appearance.ThylakoidColour.IsEqualApprox(Photosynthesis.SystemColour(green))).IsTrue();

        Color Mix(float greenCost, float purpleCost, float background)
        {
            float a = thylakoids * greenCost;
            float b = pumps * purpleCost;
            return (Photosynthesis.SystemColour(green) * a + Photosynthesis.SystemColour(purple) * b +
                clear * background) / (a + b + background);
        }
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
