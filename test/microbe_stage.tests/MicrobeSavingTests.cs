using System.IO;
using AutoEvo;
using Components;
using GdUnit4;
using Saving.Serializers;
using SharedBase.Archive;
using UnlockConstraints;
using static GdUnit4.Assertions;

[TestSuite]
[RequireGodotRuntime]
public class MicrobeSavingTests
{
    [TestCase]
    public void InjectorDistributionAndFiringSiteSurviveMidCycleSave()
    {
        var layout = new InjectorUpgrades(InjectorArrangement.Lateral, 6, 70, -25);
        var settings = new OrganelleUpgrades { CustomUpgradeData = layout };
        var definition = SimulationParameters.Instance.GetOrganelleType("contractileInjector");
        var penetration = definition.PenetrationSlider!;
        var strength = definition.PayloadStrengthSlider!;
        var speed = definition.ReassemblySpeedSlider!;
        settings.SetSlider(penetration, 2);
        settings.SetSlider(strength, 3);
        settings.SetSlider(speed, 1);
        var control = new MicrobeControl(default)
        {
            InjectorArmed = true,
            InjectorFiringSite = 4,
            InjectorCooldown = 0.45f,
            InjectorBlockFraction = 0.4f,
        };
        var manager = new ThriveArchiveManager();
        using var data = new MemoryStream();
        using var writer = new SArchiveMemoryWriter(data, manager, false);
        manager.OnStartNewWrite(writer);
        writer.WriteObject(settings);
        control.WriteToArchive(writer);
        manager.OnFinishWrite(writer);

        data.Position = 0;
        using var reader = new SArchiveMemoryReader(data, manager);
        manager.OnStartNewRead(reader);
        var loaded = reader.ReadObjectOrNull<OrganelleUpgrades>();
        var restored = MicrobeControlHelpers.ReadFromArchive(reader, control.CurrentArchiveVersion);
        manager.OnFinishRead(reader);
        AssertThat(InjectorUpgrades.From(loaded) == layout).IsTrue();
        AssertThat(penetration.Level(loaded)).IsEqual(2);
        AssertThat(strength.Level(loaded)).IsEqual(3);
        AssertThat(speed.Level(loaded)).IsEqual(1);
        AssertThat(restored.InjectorArmed).IsTrue();
        AssertThat(restored.InjectorFiringSite).IsEqual(4);
        AssertThat(restored.InjectorCooldown).IsEqual(control.InjectorCooldown);
        AssertThat(restored.InjectorBlockFraction).IsEqual(control.InjectorBlockFraction);
    }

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
        var species = new MicrobeSpecies(1, "Rod", "Species")
        {
            IsBacteria = true,
            MembraneType = parameters.GetMembrane("single"),
        };
        species.Organelles.Add(new OrganelleTemplate(parameters.GetOrganelleType("cytoplasm"), new Hex(0, 0), 0));
        species.Organelles.Add(new OrganelleTemplate(parameters.GetOrganelleType("hydrogenase"), new Hex(1, 0), 0));
        species.OnEdited();
        species.Morphology = new MorphologySettings(80, 50, -65, 45, 5, -10)
        {
            AmmoniaBias = 3,
            PhosphateBias = -2,
            OtherNutrientBias = 1,
            Composition = MembraneComposition.HighlyReinforced,
        };
        species.ModifiableTolerances.PreferredPh = 9.5f;
        species.Foraging = ForagingStrategy.Hybrid;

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
        var wall = parameters.GetOrganelleType("peptidoglycan");
        var thickness = new OrganelleUpgrades();
        thickness.SetSlider(wall.Sliders["thickness"], 3);
        species.Organelles.Add(new OrganelleTemplate(wall, new Hex(-3, 0), 0) { ModifiableUpgrades = thickness });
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
        AssertThat(loaded.Tolerances.PreferredPh).IsEqual(9.5f);
        AssertThat(loaded.Organelles.BacterialGeometry!.Shape.Composition == MembraneComposition.HighlyReinforced)
            .IsTrue();
        AssertThat(loaded.Foraging == species.Foraging).IsTrue();
        AssertThat(cell.Morphology == species.Morphology).IsTrue();
        AssertThat(cell.AppearanceSample).IsEqual(properties.AppearanceSample);
        AssertThat(cell.GetVisualScale()).IsEqual(properties.GetVisualScale());
        AssertThat(cell.Colour).IsEqual(properties.Colour);
        AssertThat(loaded.ColonySize).IsEqual(9);
        AssertThat(pathway.ExpressionSlider!.Level(loaded.Organelles[3].Upgrades)).IsEqual(17);
        AssertThat(slider.Level(loaded.Organelles[3].Upgrades)).IsEqual(4);
        AssertThat(wall.Sliders["thickness"].Level(loaded.Organelles[4].Upgrades)).IsEqual(3);
        AssertThat(loaded.ArmorPoints).IsEqual(3);
        AssertThat(BacterialExpression.Construction(loaded.Organelles[4]))
            .IsEqual(BacterialExpression.Construction(species.Organelles[4]));
    }

    private sealed class UnlockData : IPlayerDataSource
    {
        public EnergyBalanceInfoSimple? EnergyBalance => null;
        public float Speed => 20;
    }
}
