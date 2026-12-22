using System;
using System.Collections.Generic;
using System.IO;
using AutoEvo;
using Components;
using GdUnit4;
using Godot;
using Saving.Serializers;
using SharedBase.Archive;
using UnlockConstraints;
using static GdUnit4.Assertions;

[TestSuite]
[RequireGodotRuntime]
public class MicrobeSavingTests
{
    [TestCase(1)]
    [TestCase(2)]
    public void MineralDepositsSurviveSavingAndOlderBagsKeepExistingContents(int version)
    {
        var bag = new CompoundBag(2) { ElementalSulfurAttomoles = 871.25, FerricIronAttomoles = 413.5 };
        bag.Compounds[Compound.Iron] = 0.05f;
        bag.Compounds[Compound.Hydrogensulfide] = 0.03f;
        var manager = new ThriveArchiveManager();
        using var data = new MemoryStream();
        using var writer = new SArchiveMemoryWriter(data, manager, false);
        manager.OnStartNewWrite(writer);
        writer.WriteObject(bag);

        // Version 1 ended with nominal capacity. Version 2 appended elemental sulfur.
        writer.WriteObject(bag.Compounds);
        ((ISArchiveWriter)writer).WriteNullObject();
        writer.Write(bag.NominalCapacity);
        if (version == 2)
            writer.Write(bag.ElementalSulfurAttomoles);

        manager.OnFinishWrite(writer);

        using var reader = new SArchiveMemoryReader(data, manager);
        data.Position = 0;
        manager.OnStartNewRead(reader);
        var loaded = reader.ReadObjectOrNull<CompoundBag>()!;
        var legacy = CompoundBag.ReadFromArchive(reader, (ushort)version, 0);
        manager.OnFinishRead(reader);

        AssertThat(loaded.ElementalSulfurAttomoles).IsEqual(bag.ElementalSulfurAttomoles);
        AssertThat(loaded.FerricIronAttomoles).IsEqual(bag.FerricIronAttomoles);
        AssertThat(legacy.ElementalSulfurAttomoles).IsEqual(version == 2 ? bag.ElementalSulfurAttomoles : 0.0);
        AssertThat(legacy.FerricIronAttomoles).IsEqual(0.0);
        AssertThat(legacy.GetCompoundAmount(Compound.Iron)).IsEqual(0.05f);
        AssertThat(loaded.TakeCompound(Compound.Iron, 1)).IsEqual(0.05f);
        AssertThat(loaded.FerricIronAttomoles).IsEqual(bag.FerricIronAttomoles);
        AssertThat(legacy.GetCompoundAmount(Compound.Hydrogensulfide)).IsEqual(0.03f);
        AssertThat(loaded.TakeCompound(Compound.Hydrogensulfide, 1)).IsEqual(0.03f);
        AssertThat(loaded.ElementalSulfurAttomoles).IsEqual(bag.ElementalSulfurAttomoles);
    }

    [TestCase]
    public void OnlyDevelopedPathwaysRemainUnlockedAfterSaving()
    {
        var game = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 });
        var world = game.GameWorld;
        var source = new WorldAndPlayerDataSource(world, world.Map.CurrentPatch!, new UnlockData(), Stage.MicrobeStage);
        var progress = world.UnlockProgress;
        var pump = SimulationParameters.Instance.GetOrganelleType("rhodopsin");
        var thylakoids = SimulationParameters.Instance.GetOrganelleType("chromatophore");
        source.CurrentPatch.Biome.ModifyLongTermCondition(Compound.Sunlight, default);
        AssertThat(progress.CanDevelop(pump, source, game)).IsFalse();
        AssertThat(progress.CanDevelop(thylakoids, source, game)).IsFalse();
        source.CurrentPatch.Biome.ModifyLongTermCondition(Compound.Sunlight,
            new BiomeCompoundProperties { Ambient = 0.01f });
        AssertThat(progress.CanDevelop(pump, source, game)).IsFalse();
        AssertThat(progress.UnlockOrganelle(pump, game)).IsFalse();

        // Patch events restore the baseline light level before the discovery draw.
        source.CurrentPatch.Biome.StartingSunlightValue = 0.5f;
        world.OnTimePassed(1000.0 / Constants.EDITOR_TIME_JUMP_MILLION_YEARS);
        AssertThat(progress.CanDevelop(pump, source, game)).IsTrue();
        AssertThat(progress.CanDevelop(thylakoids, source, game)).IsTrue();
        AssertThat(progress.RecentlyUnlocked(thylakoids)).IsFalse();
        AssertThat(progress.UnlockOrganelle(pump, game)).IsTrue();
        AssertThat(progress.CanDevelop(thylakoids, source, game)).IsTrue();

        var manager = new ThriveArchiveManager();
        using var data = new MemoryStream();
        using var writer = new SArchiveMemoryWriter(data, manager, false);
        manager.OnStartNewWrite(writer);
        progress.WritePropertiesToArchive(writer);
        manager.OnFinishWrite(writer);
        using var reader = new SArchiveMemoryReader(data, manager);
        data.Position = 0;
        manager.OnStartNewRead(reader);
        progress.ReadPropertiesFromArchive(reader, progress.CurrentArchiveVersion);
        manager.OnFinishRead(reader);

        AssertThat(progress.Discoveries.IsOffered(thylakoids)).IsTrue();
        AssertThat(progress.CanDevelop(thylakoids, source, game)).IsTrue();
        source.CurrentPatch.Biome.ModifyLongTermCondition(Compound.Sunlight, default);
        AssertThat(progress.CanDevelop(thylakoids, source, game)).IsFalse();
        AssertThat(progress.CanDevelop(pump, source, game)).IsTrue();
    }

    [TestCase]
    public void OrganelleCollisionRetainsItsScaleAndLegacyShapesUseTheirResource()
    {
        var loader = new CollisionShapeLoader("res://assets/models/organelles/Chloroplast.tscn", 1200)
        {
            OrganelleScale = 0.645f,
            FallbackRadius = 1.26f,
            ShapeLoaded = true,
        };
        var manager = new ThriveArchiveManager();
        using var data = new MemoryStream();
        using var writer = new SArchiveMemoryWriter(data, manager, false);
        manager.OnStartNewWrite(writer);
        writer.Write("res://example.tres");
        writer.Write(1000.0f);
        ((ISArchiveWriter)writer).Write(true);
        ((ISArchiveWriter)writer).Write(false);
        loader.WriteToArchive(writer);
        manager.OnFinishWrite(writer);

        data.Position = 0;
        using var reader = new SArchiveMemoryReader(data, manager);
        manager.OnStartNewRead(reader);
        var legacy = CollisionShapeLoaderHelpers.ReadFromArchive(reader, 1);
        var loaded = CollisionShapeLoaderHelpers.ReadFromArchive(reader, loader.CurrentArchiveVersion);
        manager.OnFinishRead(reader);
        AssertThat(legacy.OrganelleScale).IsEqual(0.0f);
        AssertThat(legacy.CollisionResourcePath).IsEqual("res://example.tres");
        AssertThat(loaded.ShapeLoaded).IsFalse();
        AssertThat(loaded.OrganelleScale).IsEqual(loader.OrganelleScale);
        AssertThat(loaded.FallbackRadius).IsEqual(loader.FallbackRadius);
        AssertThat(loaded.CollisionResourcePath).IsEqual(loader.CollisionResourcePath);
    }

    [TestCase]
    public void RuptureResumesAtTheSavedSiteAndOlderDissolvesStayIntact()
    {
        var parameters = new MicrobeShaderParameters
        {
            DissolveValue = 0.37f,
            DissolveAnimationSpeed = Constants.MEMBRANE_DISSOLVE_SPEED,
            PlayAnimations = true,
            RuptureLocation = 0.71f,
        };
        var manager = new ThriveArchiveManager();
        using var data = new MemoryStream();
        using var writer = new SArchiveMemoryWriter(data, manager, false);
        manager.OnStartNewWrite(writer);
        writer.Write(parameters.DissolveValue);
        writer.Write(parameters.DissolveAnimationSpeed);
        ((ISArchiveWriter)writer).Write(parameters.PlayAnimations);
        parameters.WriteToArchive(writer);
        manager.OnFinishWrite(writer);

        data.Position = 0;
        using var reader = new SArchiveMemoryReader(data, manager);
        manager.OnStartNewRead(reader);
        var legacy = MicrobeShaderParametersHelpers.ReadFromArchive(reader, 1);
        var loaded = MicrobeShaderParametersHelpers.ReadFromArchive(reader, parameters.CurrentArchiveVersion);
        manager.OnFinishRead(reader);
        AssertThat(legacy.RuptureLocation).IsEqual(0.0f);
        AssertThat(loaded.RuptureLocation).IsEqual(parameters.RuptureLocation);
        AssertThat(loaded.DissolveValue).IsEqual(parameters.DissolveValue);
        AssertThat(loaded.PlayAnimations).IsTrue();
    }

    [TestCase(BacterialForm.Rod)]
    [TestCase(BacterialForm.Pear)]
    [TestCase(BacterialForm.Triangle)]
    [TestCase(BacterialForm.Horseshoe)]
    [TestCase(BacterialForm.Wave)]
    [TestCase(BacterialForm.Spiral)]
    [TestCase(BacterialForm.SingleStalk)]
    [TestCase(BacterialForm.TwinStalks)]
    [TestCase(BacterialForm.YFork)]
    [TestCase(BacterialForm.TFork)]
    [TestCase(BacterialForm.Star)]
    [TestCase(BacterialForm.Dendritic)]
    [TestCase(BacterialForm.Filament)]
    [TestCase(BacterialForm.Helix)]
    [TestCase(BacterialForm.Cube)]
    [TestCase(BacterialForm.Torus)]
    [TestCase(BacterialForm.Mobius)]
    public void BacterialShapeSurvivesCloningAndSaving(BacterialForm form)
    {
        var parameters = SimulationParameters.Instance;
        var species = CreateSpecies(1, "Rod", parameters.GetMembrane("single"),
            parameters.GetOrganelleType("cytoplasm"), parameters.GetOrganelleType("chemoreceptor"));
        species.Morphology = new MorphologySettings(80, 50, -65, 45, 5, -10);
        if (form != BacterialForm.Rod)
            species.Morphology = species.Morphology.ChangeForm(form);

        if (form == BacterialForm.Spiral)
            species.Morphology = species.Morphology with { CoilSpacing = 85, QuarterTurns = 7 };

        if (form == BacterialForm.Helix)
            species.Morphology = species.Morphology with { WaveAmplitude = 45, QuarterTurns = 9, LeftHanded = true };

        if (form == BacterialForm.Cube)
            species.Morphology = species.Morphology with { Angularity = 95 };

        if (species.Morphology.IsRing)
            species.Morphology = species.Morphology with { RingRadius = 90 };

        if (form == BacterialForm.Mobius)
            species.Morphology = species.Morphology with { BandThickness = 55, LeftHanded = true };

        if (form == BacterialForm.Filament)
            species.Morphology = species.Morphology with { FilamentLength = 95, Flexibility = 35, Undulation = 0 };

        if (species.Morphology.IsBranched)
        {
            species.Morphology = species.Morphology with
            {
                ArmLength = 90,
                ArmWidth = 45,
                ArmCount = form == BacterialForm.Star ? 8 : 0,
                ForkAngle = species.Morphology.HasForkAngle ? 115 : 0,
            };
        }

        species.Organelles.Add(new OrganelleTemplate(parameters.GetOrganelleType("rhodopsin"), new Hex(-1, 0), 0));
        var pathway = parameters.GetOrganelleType("acetogenesis");
        var slider = pathway.Sliders["energyEfficiency"];
        var settings = new OrganelleUpgrades();
        settings.SetSlider(slider, 4);
        settings.SetSlider(pathway.ExpressionSlider!, 17);
        species.Organelles.Add(new OrganelleTemplate(pathway, new Hex(-2, 0), 0) { ModifiableUpgrades = settings });
        species.ColonySize = 9;
        var clone = species.Clone(true);
        var properties = new CellProperties(clone);
        properties.ApplyAppearanceSample(clone, 0x73154300);
        var manager = new ThriveArchiveManager();
        using var data = new MemoryStream();
        using var writer = new SArchiveMemoryWriter(data, manager, false);
        manager.OnStartNewWrite(writer);
        writer.WriteObject(clone);
        var recipe = Systems.ProcessSystem.GetOrganelleProcesses(clone.Organelles[3])[0];
        recipe.WriteToArchive(writer);
        properties.WriteToArchive(writer);
        manager.OnFinishWrite(writer);

        using var reader = new SArchiveMemoryReader(data, manager);
        data.Position = 0;
        manager.OnStartNewRead(reader);
        var loaded = reader.ReadObjectOrNull<MicrobeSpecies>();
        var restored = TweakedProcess.ReadFromArchive(reader, recipe.CurrentArchiveVersion, 0);
        AssertThat(restored == recipe).IsTrue();
        var cell = CellPropertiesHelpers.ReadFromArchive(reader, properties.CurrentArchiveVersion);
        manager.OnFinishRead(reader);

        AssertThat(loaded!.Morphology == species.Morphology).IsTrue();
        AssertThat(cell.Morphology == species.Morphology).IsTrue();
        AssertThat(cell.AppearanceSample).IsEqual(properties.AppearanceSample);
        AssertThat(cell.GetVisualScale()).IsEqual(properties.GetVisualScale());
        AssertThat(cell.Colour).IsEqual(properties.Colour);
        AssertThat(loaded.ColonySize).IsEqual(9);
        AssertThat(pathway.ExpressionSlider!.Level(loaded.Organelles[3].Upgrades)).IsEqual(17);
        AssertThat(slider.Level(loaded.Organelles[3].Upgrades)).IsEqual(4);
    }

    [TestCase]
    public void TestSavingMicrobeChemoreceptorSpeciesReferenceCycle()
    {
        var membraneType = SimulationParameters.Instance.GetMembrane("single");
        var cytoplasm = SimulationParameters.Instance.GetOrganelleType("cytoplasm");
        var chemoreceptor = SimulationParameters.Instance.GetOrganelleType("chemoreceptor");

        var speciesA = CreateSpecies(1, "A", membraneType, cytoplasm, chemoreceptor);
        var speciesB = CreateSpecies(2, "B", membraneType, cytoplasm, chemoreceptor);
        var speciesC = CreateSpecies(3, "C", membraneType, cytoplasm, chemoreceptor);

        // This is the important shape: while reading a species' organelle list, its upgrade data reads another
        // species, which in turn reads another organelle list. The final reference points back to the first species.
        SetChemoreceptorTarget(speciesA, speciesB);
        SetChemoreceptorTarget(speciesB, speciesC);
        SetChemoreceptorTarget(speciesC, speciesA);

        speciesA.BecomePlayerSpecies();
        var gameWorld = new GameWorld(new WorldGenerationSettings(), speciesA);
        var firstPatch = gameWorld.Map.CurrentPatch ?? throw new Exception("No patch");
        firstPatch.AddSpecies(speciesA, 10);
        firstPatch.AddSpecies(speciesB, 20);
        firstPatch.AddSpecies(speciesC, 30);
        gameWorld.RegisterAutoEvoCreatedSpecies(speciesB);
        gameWorld.RegisterAutoEvoCreatedSpecies(speciesC);

        var records = new Dictionary<uint, SpeciesRecordLite>
        {
            { speciesA.ID, new SpeciesRecordLite(speciesA.Population, (Species)speciesA.Clone()) },
            { speciesB.ID, new SpeciesRecordLite(speciesB.Population, (Species)speciesB.Clone()) },
            { speciesC.ID, new SpeciesRecordLite(speciesC.Population, (Species)speciesC.Clone()) },
        };
        gameWorld.GenerationHistory.Clear();
        gameWorld.GenerationHistory.Add(0, new GenerationRecord(0, records));

        var manager = new ThriveArchiveManager();
        using var data = new MemoryStream();
        using var writer = new SArchiveMemoryWriter(data, manager, false);

        manager.OnStartNewWrite(writer);
        writer.WriteObject(gameWorld);
        manager.OnFinishWrite(writer);

        using var reader = new SArchiveMemoryReader(data, manager);
        data.Position = 0;

        manager.OnStartNewRead(reader);
        var loadedWorld = reader.ReadObjectOrNull<GameWorld>();
        manager.OnFinishRead(reader);

        AssertThat(loadedWorld).IsNotNull();
        AssertThat(loadedWorld!.Species.Count).IsEqual(3);

        var loadedA = (MicrobeSpecies)loadedWorld.Species[speciesA.ID];
        var loadedB = (MicrobeSpecies)loadedWorld.Species[speciesB.ID];
        var loadedC = (MicrobeSpecies)loadedWorld.Species[speciesC.ID];
        AssertThat(loadedA.Organelles.Count).IsEqual(2);
        AssertThat(loadedB.Organelles.Count).IsEqual(2);
        AssertThat(loadedC.Organelles.Count).IsEqual(2);
        AssertThat(((ChemoreceptorUpgrades)loadedA.Organelles.Organelles[1].ModifiableUpgrades!.CustomUpgradeData!)
            .TargetSpecies).IsSame(loadedB);
        AssertThat(((ChemoreceptorUpgrades)loadedB.Organelles.Organelles[1].ModifiableUpgrades!.CustomUpgradeData!)
            .TargetSpecies).IsSame(loadedC);
        AssertThat(((ChemoreceptorUpgrades)loadedC.Organelles.Organelles[1].ModifiableUpgrades!.CustomUpgradeData!)
            .TargetSpecies).IsSame(loadedA);
    }

    private static MicrobeSpecies CreateSpecies(uint id, string name, MembraneType membraneType,
        OrganelleDefinition cytoplasm, OrganelleDefinition chemoreceptor)
    {
        var species = new MicrobeSpecies(id, name, "Species")
        {
            IsBacteria = true,
            MembraneType = membraneType,
        };
        species.Organelles.Add(new OrganelleTemplate(cytoplasm, new Hex(0, 0), 0));
        species.Organelles.Add(new OrganelleTemplate(chemoreceptor, new Hex(1, 0), 0));
        species.OnEdited();
        return species;
    }

    private static void SetChemoreceptorTarget(MicrobeSpecies species, MicrobeSpecies target)
    {
        species.Organelles.Organelles[1].ModifiableUpgrades = new OrganelleUpgrades
        {
            CustomUpgradeData = new ChemoreceptorUpgrades(Compound.Invalid, target, 1000, 1, Colors.White),
        };
    }

    private sealed class UnlockData : IPlayerDataSource
    {
        public EnergyBalanceInfoSimple? EnergyBalance => null;
        public float Speed => 20;
    }
}
