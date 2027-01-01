using System.Collections.Generic;
using System.IO;
using GdUnit4;
using Saving.Serializers;
using SharedBase.Archive;
using static GdUnit4.Assertions;
using static SimulationCacheTestFixtures;

[TestSuite]
[RequireGodotRuntime]
public class MicrobeSpeciesTests
{
    private readonly MicrobeSpecies testSpecies1;
    private readonly MicrobeSpecies testSpecies2;

    private readonly ThriveArchiveManager archiveManager;

    public MicrobeSpeciesTests()
    {
        archiveManager = new ThriveArchiveManager();

        testSpecies1 = new MicrobeSpecies(1, "Cyiyes", "Thrive")
        {
            IsBacteria = true,
            MembraneType = SimulationParameters.Instance.GetMembrane("double"),
            MembraneRigidity = 0.125f,
            Population = 120,
            Generation = 2,
        };

        testSpecies1.BecomePlayerSpecies();
        testSpecies1.Organelles.Add(new OrganelleTemplate(SimulationParameters.Instance.GetOrganelleType("cytoplasm"),
            new Hex(0, 0), 0));
        testSpecies1.Organelles.Add(new OrganelleTemplate(SimulationParameters.Instance.GetOrganelleType("rusticyanin"),
            new Hex(1, 0), 0));
        testSpecies1.Organelles.Add(new OrganelleTemplate(
            SimulationParameters.Instance.GetOrganelleType("chromatophore"),
            new Hex(1, 1), 0));
        testSpecies1.Organelles.Add(new OrganelleTemplate(SimulationParameters.Instance.GetOrganelleType("nitrogenase"),
            new Hex(0, 1), 0));
        testSpecies1.Organelles.Add(
            new OrganelleTemplate(SimulationParameters.Instance.GetOrganelleType("flagellum"), new Hex(2, 1), 3)
            {
                ModifiableUpgrades = new OrganelleUpgrades
                {
                    CustomUpgradeData = new FlagellumUpgrades(0.5f),
                },
            });
        testSpecies1.OnEdited();

        testSpecies2 = new MicrobeSpecies(2, "Test", "Thrive")
        {
            IsBacteria = true,
            MembraneType = SimulationParameters.Instance.GetMembrane("single"),
            MembraneRigidity = 0,
            Population = 1044,
        };

        testSpecies2.BecomePlayerSpecies();
        testSpecies2.Organelles.Add(new OrganelleTemplate(SimulationParameters.Instance.GetOrganelleType("cytoplasm"),
            new Hex(0, 0), 0));
        testSpecies2.OnEdited();
    }

    [TestCase]
    public void OnlyMicrobialDisplayNamesIncludeTheCladeLabel()
    {
        var label = Localization.Translate("MICROBE_CLADE_NAME");
        var founder = new MicrobeSpecies(1, "Primum", "thrivium");
        founder.BecomePlayerSpecies();
        AssertThat(founder.GetDisplayName()).IsEqual(label.FormatSafe("Primum"));
        AssertThat(founder.GetDisplayName(useBbCode: true))
            .IsEqual($"[b][url=species:1]{label.FormatSafe("Primum")}[/url][/b]");
        AssertThat(founder.FormattedNameBbCode).IsEqual("[b][i][url=species:1]Primum thrivium[/url][/i][/b]");
        AssertThat(founder.FormattedNameBbCodeUnstyled).IsEqual("[url=species:1]Primum[/url]");

        var multicellular = new MulticellularSpecies(3, "Cyiyes", "Thrive");
        AssertThat(multicellular.GetDisplayName()).IsEqual("Cyiyes Thrive");
        AssertThat(multicellular.GetDisplayName(useBbCode: true)).IsEqual("[i][url=species:3]Cyiyes Thrive[/url][/i]");
    }

    [TestCase]
    public void CladeNamesDistinguishRelatedMicrobesAndSurviveEditing()
    {
        var resident = new MicrobeSpecies(3, "Primum", "clandata");
        AssertThat(resident.GetNameForEditing()).IsEqual("Priclandia");
        AssertThat(NameGenerator.CladeNameFromBinomial("Primum etola")).IsEqual("Pretolata");
        resident.UpdateNameIfValid(resident.GetNameForEditing());
        AssertThat(resident.FormattedName).IsEqual("Primum clandata");

        AssertThat(NameGenerator.IsValidCladeName("Two words")).IsFalse();
        AssertThat(NameGenerator.IsValidCladeName(string.Empty)).IsFalse();
        AssertThat(NameGenerator.IsValidCladeName("[url]")).IsFalse();
        resident.UpdateNameIfValid("Novata");
        AssertThat(resident.GetNameForEditing()).IsEqual("Novata");
        AssertThat(NameGenerator.CladeNameFromBinomial(resident.FormattedName)).IsEqual("Novata");
    }

    [TestCase("single")]
    [TestCase("double")]
    public void WallThicknessAddsArmorAndCostsMaterialByArea(string membrane)
    {
        var cell = CreateMicrobe(70, "Wall", membrane, "cytoplasm", "peptidoglycan");
        var wall = cell.Organelles[1];
        var slider = wall.Definition.Sliders["thickness"];
        var thinHash = cell.GetVisualHashCode();
        var thin = CellAppearance.Calculate(cell.Organelles.Organelles, cell.Morphology);
        var preview = CellAppearance.Calculate(cell.Organelles.Organelles, cell.Morphology, wall, 5, slider);
        AssertThat(thin.WallThickness).IsEqual(0.2f);
        AssertThat(preview.WallThickness).IsEqual(1.0f);
        AssertThat(thin.Colour).IsEqual(preview.Colour);
        AssertThat(cell.ArmorPoints).IsEqual(1);
        AssertThat(MicrobeInternalCalculations.CalculateBaseHealth(cell)).IsEqual(cell.MembraneType.Hitpoints);
        AssertBits(cell.TotalReproductionCost[Compound.Ammonia], 17.25f);
        AssertThat(BacterialSystemLayout.FindSpace(cell.Organelles, wall.Clone())).IsFalse();

        var settings = wall.ModifiableUpgrades = new OrganelleUpgrades();
        for (int level = 2; level <= 5; ++level)
        {
            settings.SetSlider(slider, level);
            cell.OnEdited();
            AssertThat(cell.ArmorPoints).IsEqual(level);
            AssertThat(MicrobeInternalCalculations.CalculateBaseHealth(cell)).IsEqual(cell.MembraneType.Hitpoints);
        }

        AssertThat(cell.GetVisualHashCode()).IsNotEqual(thinHash);
        AssertThat(CellAppearance.Calculate(cell.Organelles.Organelles, cell.Morphology) == preview).IsTrue();
        AssertBits(cell.TotalReproductionCost[Compound.Ammonia], 18.25f);
        AssertBits(cell.TotalReproductionCost[Compound.Phosphates], 17);
        AssertThat(cell.Morphology.RelativeVolume).IsEqual(1.0f);

        // Doubling the radius quadruples the surface and the living wall's material cost.
        cell.Morphology = new MorphologySettings(0, 0, 0, 700);
        cell.OnEdited();
        var placed = new PlacedOrganelle(wall.Definition, wall.Position, 0, settings, wall.BacterialGeometry);
        AssertThat(placed.CalculateCompoundsLeft()).IsEqualApprox(5.0f, 0.001f);
        float cost = cell.TotalReproductionCost[Compound.Ammonia];
        AssertThat(BacterialSystemLayout.CanRemove(cell.Organelles, wall)).IsTrue();
        cell.Organelles.Remove(wall);
        cell.OnEdited();
        AssertThat(cell.ArmorPoints).IsEqual(0);
        AssertThat(cost - cell.TotalReproductionCost[Compound.Ammonia]).IsEqualApprox(5.0f, 0.001f);
        AssertThat(MicrobeInternalCalculations.CalculateBaseHealth(cell)).IsEqual(cell.MembraneType.Hitpoints);
        AssertThat(CellAppearance.Calculate(cell.Organelles.Organelles, cell.Morphology).WallThickness).IsEqual(0.0f);
    }

    [TestCase]
    public void CellConstructionScalesWithVolumeAndSurface()
    {
        var cell = CreateMicrobe(71, "Biomass", "single", "cytoplasm");
        AssertBits(cell.BiomassPerCell, 1);
        AssertBits(cell.BaseReproductionCost[Compound.Ammonia], 16);
        AssertBits(cell.TotalReproductionCost[Compound.Phosphates], 17);

        cell.Morphology = new MorphologySettings(100, 0, 0);
        cell.OnEdited();
        AssertThat(cell.BiomassPerCell).IsGreater(1.0f);

        cell.Morphology = new MorphologySettings(0, 0, 0, 700);
        cell.OnEdited();

        // Double radius gives eight times the volume and four times the area.
        AssertThat(cell.BaseReproductionCost[Compound.Ammonia]).IsEqualApprox(112.0f, 0.001f);
        AssertThat(cell.TotalReproductionCost[Compound.Phosphates]).IsEqualApprox(120.0f, 0.001f);
        AssertThat(cell.BiomassPerCell).IsEqualApprox(120.0f / 17, 0.0001f);

        cell.Morphology = new MorphologySettings(0, 0, 0, -65);
        cell.OnEdited();
        AssertThat(cell.BiomassPerCell).IsLess(1.0f);
        AssertThat(cell.BiomassPerCell).IsGreater(0.35f);
    }

    [TestCase]
    public void ApplyingMutationRefreshesStructuralAndMachineryCosts()
    {
        var cell = CreateMicrobe(72, "Ancestor", "single", "cytoplasm");
        var mutant = cell.Clone(true);
        AssertBits(cell.BiomassPerCell, 1);
        AssertBits(cell.BaseReproductionCost[Compound.Ammonia], 16);
        mutant.Morphology = new MorphologySettings(50, 0, 0, 100);
        mutant.OnEdited();
        cell.ApplyMutation(mutant);
        AssertThat(cell.BaseReproductionCost[Compound.Ammonia]).IsGreater(16.0f);
        AssertBits(cell.TotalReproductionCost[Compound.Ammonia], cell.BaseReproductionCost[Compound.Ammonia] + 2);
        AssertBits(cell.BiomassPerCell, mutant.BiomassPerCell);
    }

    [TestCase]
    public void EukaryoticConstructionIgnoresBacterialMorphology()
    {
        var cell = CreateMicrobe(73, "Nucleated", "single", "cytoplasm", "nucleus");
        cell.Morphology = new MorphologySettings(90, 0, 0, 700);
        cell.OnEdited();
        AssertThat(cell.IsBacteria).IsFalse();
        AssertBits(cell.BaseReproductionCost[Compound.Phosphates], 16);
        AssertBits(cell.GetPredationTargetSizeFactor(), 2);
        AssertThat(cell.GetGroupEquivalents(100)).IsEqual(100.0);
    }

    [TestCase]
    public void FounderOccupancyCountsEachSystemOnce()
    {
        var world = new GameWorld(new WorldGenerationSettings { Seed = 101 });
        var founder = (MicrobeSpecies)world.PlayerSpecies;
        var budget = founder.Physiology;

        // Cytoplasm, acetogenesis, adhesion 1 and locomotion 2. The external wall takes no space.
        AssertThat(budget.CytoplasmLoad).IsEqualApprox(0.58f, 0.000001f);
        AssertThat(budget.MembraneLoad).IsEqualApprox(0.242f, 0.000001f);
        AssertThat(budget.ProteinLoad).IsEqualApprox(0.464f, 0.000001f);
        AssertThat(budget.MetabolismFactor).IsEqual(1.0f);
    }

    [TestCase(-65)]
    [TestCase(0)]
    [TestCase(700)]
    public void EveryBacterialSystemUsesItsConfiguredOccupancyAcrossExpressionLevels(int volumeChange)
    {
        var shape = new MorphologySettings { VolumeChange = volumeChange };
        var geometry = new BacterialGeometry(shape);
        foreach (var definition in SimulationParameters.Instance.GetAllOrganelles())
        {
            if (definition.Unimplemented || definition.DisabledForGameplay)
                continue;

            var system = new OrganelleTemplate(definition, default, 0);
            var occupancy = definition.Occupancy;
            float capacity = occupancy.ScaleCytoplasmAndProteinWithVolume ? 1 : geometry.Volume;

            // New appendage systems have one injector site, one pilus or one motor with a standard filament.
            float membrane = occupancy.Membrane + occupancy.MembranePerInjectorSite +
                occupancy.MembranePerMotor + occupancy.MembranePerPilus;
            float protein = occupancy.Protein + occupancy.ProteinPerInjectorSite + occupancy.ProteinPerPilus +
                occupancy.ProteinPerMotor + occupancy.ProteinPerStandardFilament;
            var slider = definition.ExpressionSlider;
            int maximum = slider?.Max ?? 1;
            for (int level = slider?.Min ?? 1; level <= maximum; ++level)
            {
                float factor = slider?.Factor(level) ?? 1;
                var preview = BacterialPhysiology.Calculate([system], shape, system, factor, slider);
                if (slider != null)
                {
                    system.ModifiableUpgrades ??= new OrganelleUpgrades();
                    system.ModifiableUpgrades.SetSlider(slider, level);
                }

                var actual = BacterialPhysiology.Calculate([system], shape);
                AssertThat(actual == preview).AppendFailureMessage(definition.InternalName).IsTrue();
                AssertThat(actual.CytoplasmLoad).IsEqualApprox(occupancy.Cytoplasm * factor / capacity, 0.000001f);
                AssertThat(actual.MembraneLoad).IsEqualApprox(membrane * factor / geometry.Area, 0.000001f);
                AssertThat(actual.ProteinLoad).IsEqualApprox(protein * factor / capacity, 0.000001f);
            }
        }
    }

    [TestCase]
    public void MembraneCrowdingRespondsToShapeAtFixedVolume()
    {
        var cell = testSpecies2.Clone(true);
        for (int i = 1; i <= 3; ++i)
            cell.Organelles.Add(CreateOrganelle("rusticyanin", new Hex(i, 0)));

        var sphere = cell.Physiology;
        cell.Morphology = new MorphologySettings(100, 0, 0);
        var rod = cell.Physiology;
        AssertThat(sphere.MembraneLoad).IsGreater(1.0f);
        AssertThat(rod.MembraneLoad).IsLess(1.0f);
        AssertThat(rod.CytoplasmLoad).IsEqual(sphere.CytoplasmLoad);
        AssertThat(rod.MetabolismFactor).IsGreater(sphere.MetabolismFactor);
        AssertThat(rod.UptakeFactor).IsGreater(sphere.UptakeFactor);
        cell.IsBacteria = false;
        AssertThat(cell.Physiology == BacterialPhysiology.Unrestricted).IsTrue();
    }

    [TestCase]
    public void ExoenzymesAffectAutoEvoThroughputOnlyWhenCrowded()
    {
        var cell = testSpecies2.Clone(true);
        cell.Morphology = new MorphologySettings(0, 0, 0, OrganicShare: 10);
        var cache = CreateCache();
        var biome = SimulationParameters.Instance.GetBiome("aavolcanic_vent").Conditions;
        var normal = cache.GetEnvironmentalTolerances(testSpecies2, biome);
        var altered = cache.GetEnvironmentalTolerances(cell, biome);
        AssertThat(cell.Physiology.ProteinLoad).IsEqualApprox(testSpecies2.Physiology.ProteinLoad + 0.10f, 0.00001f);
        AssertThat(cell.Physiology.UptakeFactor).IsEqual(testSpecies2.Physiology.UptakeFactor);
        AssertThat(cell.Physiology.MetabolismFactor).IsEqual(1.0f);
        AssertThat(altered.ProcessSpeedModifier).IsEqual(normal.ProcessSpeedModifier);

        // A small cell with rusticyanin has just enough room for importers, but not all the hydrolases.
        var crowded = cell.Clone(true);
        crowded.Organelles.Add(CreateOrganelle("rusticyanin", new Hex(1, 0)));
        crowded.Morphology = cell.Morphology with { VolumeChange = -65 };
        AssertThat(crowded.Physiology.MetabolismFactor).IsEqual(1.0f);
        crowded.Morphology = crowded.Morphology with { HydrolaseShare = 10 };
        var budget = crowded.Physiology;
        AssertThat(budget.ProteinLoad).IsGreater(1.0f);
        AssertThat(budget.MembraneLoad).IsLess(1.0f);
        AssertThat(budget.CytoplasmLoad).IsLess(1.0f);
        AssertThat(budget.MetabolismFactor).IsEqualApprox(1 / budget.ProteinLoad, 0.00001f);
        AssertThat(cache.GetEnvironmentalTolerances(crowded, biome).ProcessSpeedModifier)
            .IsEqualApprox(normal.ProcessSpeedModifier / budget.ProteinLoad, 0.0001f);
    }

    /// <summary>
    ///   Checks that Auto-Evo predicts the physical slowdown when a bacterium with five adjacent
    ///   cytoplasms gains a nucleus, so the change in cell scale cannot give it an artificial speed advantage.
    /// </summary>
    [TestCase]
    public void AutoEvoSpeedDecreasesWhenSmallBacteriumGainsNucleus()
    {
        var bacterium = CreateMicrobe(38, "BeforeNucleus", "single", "cytoplasm");
        var eukaryote = CreateMicrobe(39, "AfterNucleus", "single", "cytoplasm");
        for (int i = 1; i < 5; ++i)
        {
            bacterium.Organelles.Add(CreateOrganelle("cytoplasm", new Hex(i, 0)));
            eukaryote.Organelles.Add(CreateOrganelle("cytoplasm", new Hex(i, 0)));
        }

        eukaryote.IsBacteria = false;
        eukaryote.Organelles.Add(CreateOrganelle("nucleus", new Hex(-2, 0)));
        bacterium.OnEdited();
        eukaryote.OnEdited();

        var cache = CreateCache();
        AssertThat(eukaryote.BaseSpeed).IsLess(bacterium.BaseSpeed);
        AssertThat(cache.GetSpeedForSpecies(eukaryote)).IsLess(cache.GetSpeedForSpecies(bacterium));
    }

    /// <summary>
    ///   Moving cytoplasm must not change bacterial speed. Enlarging the envelope should slow the cell.
    ///   The two layouts have the same organelles and the same extents along all three hex axes.
    /// </summary>
    [TestCase]
    public void BacterialSpeedDependsOnInheritedSizeInsteadOfHexPlacement()
    {
        var compact = CreateMicrobe(38, "Compact", "single", "cytoplasm");
        var wider = CreateMicrobe(39, "Wider", "single", "cytoplasm");
        Hex[] shared = [new(0, 1), new(-1, 0), new(-1, -1), new(-2, -1), new(1, 1), new(1, 2), new(1, -1)];
        foreach (var position in shared)
        {
            compact.Organelles.Add(CreateOrganelle("cytoplasm", position));
            wider.Organelles.Add(CreateOrganelle("cytoplasm", position));
        }

        compact.Organelles.Add(CreateOrganelle("cytoplasm", new Hex(0, -1)));
        wider.Organelles.Add(CreateOrganelle("cytoplasm", new Hex(-1, 1)));
        compact.OnEdited();
        wider.OnEdited();

        var cache = CreateCache();
        AssertThat(wider.BaseSpeed).IsEqual(compact.BaseSpeed);
        AssertThat(cache.GetSpeedForSpecies(wider)).IsEqual(cache.GetSpeedForSpecies(compact));

        wider.Morphology = new MorphologySettings(0, 0, 0, 200);
        wider.OnEdited();
        cache = CreateCache();
        AssertThat(wider.BaseSpeed).IsLess(compact.BaseSpeed);
        AssertThat(cache.GetSpeedForSpecies(wider)).IsLess(cache.GetSpeedForSpecies(compact));
    }

    [TestCase]
    public void BacteriaShareTheSameHullAcrossDifferentLayouts()
    {
        var first = testSpecies2.Clone(true);
        var other = testSpecies1.Clone(true);
        other.MembraneType = first.MembraneType;
        first.Morphology = other.Morphology = new MorphologySettings(45, 10, -60, 75);
        var hull = MembraneComputationHelpers.GetOrComputeMembraneShape(first.Organelles.Organelles,
            first.MembraneType, true, first.Morphology);
        var otherHull = MembraneComputationHelpers.GetOrComputeMembraneShape(other.Organelles.Organelles,
            other.MembraneType, true, other.Morphology);
        AssertThat(ReferenceEquals(hull, otherHull)).IsTrue();
        AssertThat(first.BaseHexSize).IsEqual(other.BaseHexSize);
        var larger = MembraneComputationHelpers.GetOrComputeMembraneShape(first.Organelles.Organelles,
            first.MembraneType, true, first.Morphology with { VolumeChange = 300 });
        AssertThat(larger.Radius).IsGreater(hull.Radius);
    }

    [TestCase]
    public void OnEditedAllowsNucleusOnlySpeciesWithNoInitialCompounds()
    {
        var parameters = SimulationParameters.Instance;
        var species = new MicrobeSpecies(37, "Nucleus", "only")
        {
            IsBacteria = false,
            MembraneType = parameters.GetMembrane("single"),
        };
        species.Organelles.Add(new OrganelleTemplate(parameters.GetOrganelleType("nucleus"), new Hex(0, 0), 0));
        species.InitialCompounds.Add(Compound.Glucose, 100);

        species.OnEdited();

        AssertThat(species.InitialCompounds.Count).IsEqual(1);
        AssertThat(species.InitialCompounds.SumValues()).IsEqual(0);
        AssertThat(species.IsBacteria).IsFalse();
    }

    [TestCase]
    public void DeserializedHashIsConsistent()
    {
        const ulong desiredHash = 7275722774112646372;
        const ulong wantedHexesHash = 3498936827662873198;

        AssertThat(desiredHash).IsNotEqual(wantedHexesHash);

        var memoryStream = new MemoryStream();
        var writer = new SArchiveMemoryWriter(memoryStream, archiveManager);
        var reader = new SArchiveMemoryReader(memoryStream, archiveManager);

        archiveManager.OnStartNewWrite(writer);
        writer.WriteObject(testSpecies1);
        archiveManager.OnFinishWrite(writer);

        archiveManager.OnStartNewRead(reader);
        memoryStream.Seek(0, SeekOrigin.Begin);

        var species = reader.ReadObjectOrNull<MicrobeSpecies>();
        archiveManager.OnFinishRead(reader);

        AssertThat(species).IsNotNull();

        AssertThat(species!.GetVisualHashCode()).IsEqual(desiredHash);

        var hexesHash = CellHexesPhotoBuilder.GetVisualHash(species);

        AssertThat(hexesHash).IsNotEqual(desiredHash).IsNotEqual(species.GetVisualHashCode())
            .IsEqual(wantedHexesHash);

        // Check that the result has not changed
        AssertThat(species.GetVisualHashCode()).IsEqual(desiredHash);
    }

    [TestCase]
    public void FlagellarArrangementSurvivesSerializationAndChargesOnlyTheExtraMotors()
    {
        var parent = testSpecies1.Clone(true);
        var original = parent.GetVisualHashCode();
        var physiology = parent.Physiology;
        var setting = new FlagellumUpgrades(0.5f, new FlagellarDistribution(FlagellarArrangement.Lateral, 8, 70, -25));
        parent.Organelles[4].ModifiableUpgrades!.CustomUpgradeData = setting;
        AssertThat(parent.GetVisualHashCode()).IsNotEqual(original);

        // Seven additional motors with 1.25× filaments, sharing the same basal machinery.
        AssertThat(parent.Physiology.CytoplasmLoad).IsEqual(physiology.CytoplasmLoad);
        AssertThat(parent.Physiology.MembraneLoad).IsEqualApprox(physiology.MembraneLoad + 0.14f, 0.000001f);
        AssertThat(parent.Physiology.ProteinLoad).IsEqualApprox(physiology.ProteinLoad + 0.245f, 0.000001f);

        using var stream = new MemoryStream();
        var writer = new SArchiveMemoryWriter(stream, archiveManager);
        var reader = new SArchiveMemoryReader(stream, archiveManager);
        archiveManager.OnStartNewWrite(writer);
        writer.WriteObject(parent);
        archiveManager.OnFinishWrite(writer);
        archiveManager.OnStartNewRead(reader);
        stream.Seek(0, SeekOrigin.Begin);
        var restored = reader.ReadObjectOrNull<MicrobeSpecies>();
        archiveManager.OnFinishRead(reader);

        AssertThat(restored!.GetVisualHashCode()).IsEqual(parent.GetVisualHashCode());
        AssertThat(restored.Physiology == parent.Physiology).IsTrue();
        AssertThat(setting.Equals(restored.Organelles[4].Upgrades!.CustomUpgradeData)).IsTrue();
        AssertThat(setting.Equals(testSpecies1.Organelles[4].Upgrades!.CustomUpgradeData)).IsFalse();
    }

    [TestCase]
    public void NucleatedCellsKeepIndividualFlagella()
    {
        var cell = CreateMicrobe(1, "swimmer", "single", "cytoplasm", "nucleus", "flagellum", "flagellum");
        AssertThat(cell.IsBacteria).IsFalse();
        AssertThat(cell.Organelles.Count).IsEqual(4);
    }

    [TestCase]
    public void SpecificSpeciesHashIsConsistent()
    {
        const ulong desiredHash1 = 7275722774112646372;
        const ulong desiredHash2 = 5106041698596445485;

        var memoryStream = new MemoryStream();
        var writer = new SArchiveMemoryWriter(memoryStream, archiveManager);
        var reader = new SArchiveMemoryReader(memoryStream, archiveManager);

        archiveManager.OnStartNewWrite(writer);
        writer.WriteObject(testSpecies1);
        writer.WriteObject(testSpecies2);
        archiveManager.OnFinishWrite(writer);

        archiveManager.OnStartNewRead(reader);
        memoryStream.Seek(0, SeekOrigin.Begin);

        var species1 = reader.ReadObjectOrNull<MicrobeSpecies>();
        var species2 = reader.ReadObjectOrNull<MicrobeSpecies>();
        archiveManager.OnFinishRead(reader);

        AssertThat(species1).IsNotNull();
        AssertThat(species2).IsNotNull();

        // Check that the result has not changed
        AssertThat(species1!.GetVisualHashCode()).IsEqual(desiredHash1);
        AssertThat(species2!.GetVisualHashCode()).IsEqual(desiredHash2);
    }

    /// <summary>
    ///   Adding and specialising a vacuole changes the capacity available for each compound.
    ///   Once the last cytoplasm is removed, a glucose-specific vacuole provides no general storage.
    /// </summary>
    [TestCase]
    public void VacuoleSpecializationUpdatesCompoundCapacities()
    {
        var species = CreateMicrobe(37, "StorageSpecialization", "single", "cytoplasm");
        species.IsBacteria = false;
        var cytoplasm = species.Organelles.Organelles[0];
        species.CellTypeSpecializationBonus = 1;

        // Derive expected capacities from balance data without using the capacity calculation helpers.
        var parameters = SimulationParameters.Instance;
        var cytoplasmCapacity = parameters.GetOrganelleType("cytoplasm").Components.Storage!.Capacity;
        var vacuoleCapacity = parameters.GetOrganelleType("vacuole").Components.Storage!.Capacity;
        var ordinaryCapacity = cytoplasmCapacity + vacuoleCapacity;
        var specializedCapacity = vacuoleCapacity * Constants.VACUOLE_SPECIALIZED_MULTIPLIER;
        var specializedTotalCapacity = cytoplasmCapacity + specializedCapacity;

        var capacity = species.StorageCapacities;
        AssertBits(species.NominalStorageCapacity, cytoplasmCapacity);
        AssertBits(capacity.Nominal, cytoplasmCapacity);
        AssertThat(capacity.Specific).IsEmpty();
        AssertBits(capacity.Nominal + capacity.Specific.GetValueOrDefault(Compound.Ammonia), cytoplasmCapacity);
        AssertBits(capacity.Nominal + capacity.Specific.GetValueOrDefault(Compound.Glucose), cytoplasmCapacity);

        var vacuole = CreateOrganelle("vacuole", new Hex(1, 0));
        species.Organelles.Add(vacuole);
        capacity = species.StorageCapacities;
        AssertBits(species.NominalStorageCapacity, ordinaryCapacity);
        AssertBits(capacity.Nominal, ordinaryCapacity);
        AssertThat(capacity.Specific).IsEmpty();
        AssertBits(capacity.Nominal + capacity.Specific.GetValueOrDefault(Compound.Ammonia), ordinaryCapacity);
        AssertBits(capacity.Nominal + capacity.Specific.GetValueOrDefault(Compound.Glucose), ordinaryCapacity);

        Specialize(vacuole, Compound.Ammonia);
        capacity = species.StorageCapacities;
        AssertBits(species.NominalStorageCapacity, cytoplasmCapacity);
        AssertBits(capacity.Nominal, cytoplasmCapacity);
        AssertCompounds(capacity.Specific,
            new Dictionary<Compound, float> { { Compound.Ammonia, specializedCapacity } });
        AssertBits(capacity.Nominal + capacity.Specific.GetValueOrDefault(Compound.Ammonia), specializedTotalCapacity);
        AssertBits(capacity.Nominal + capacity.Specific.GetValueOrDefault(Compound.Glucose), cytoplasmCapacity);

        var upgrades = (StorageComponentUpgrades)vacuole.ModifiableUpgrades!.CustomUpgradeData!;
        upgrades.SpecializedFor = Compound.Glucose;
        capacity = species.StorageCapacities;
        AssertBits(species.NominalStorageCapacity, cytoplasmCapacity);
        AssertBits(capacity.Nominal, cytoplasmCapacity);
        AssertCompounds(capacity.Specific,
            new Dictionary<Compound, float> { { Compound.Glucose, specializedCapacity } });
        AssertBits(capacity.Nominal + capacity.Specific.GetValueOrDefault(Compound.Ammonia), cytoplasmCapacity);
        AssertBits(capacity.Nominal + capacity.Specific.GetValueOrDefault(Compound.Glucose), specializedTotalCapacity);

        species.Organelles.Remove(cytoplasm);
        AssertBits(species.NominalStorageCapacity, 0);
    }

    /// <summary>
    ///   Verifies that direct organelle, upgrade, and bonus changes are visible without edit notifications.
    /// </summary>
    [TestCase]
    public void NominalCapacityImmediatelyObservesDirectChanges()
    {
        var species = CreateMicrobe(33, "ChangingStorage", "single", "cytoplasm", "vacuole");
        species.IsBacteria = false;
        var vacuole = species.Organelles.Organelles[1];
        var original = species.NominalStorageCapacity;
        Specialize(vacuole, Compound.Glucose);
        AssertThat(species.NominalStorageCapacity).IsLess(original);
        AssertCurrentCapacity(species);

        var upgrades = (StorageComponentUpgrades)vacuole.ModifiableUpgrades!.CustomUpgradeData!;
        upgrades.SpecializedFor = Compound.Ammonia;
        AssertCurrentCapacity(species);
        AssertThat(species.StorageCapacities.Specific.ContainsKey(Compound.Ammonia)).IsTrue();
        upgrades.SpecializedFor = Compound.Invalid;
        AssertBits(species.NominalStorageCapacity, original);

        species.CellTypeSpecializationBonus = 1.375f;
        AssertCurrentCapacity(species);
        var beforeAddition = species.NominalStorageCapacity;
        var added = CreateOrganelle("vacuole", new Hex(12, 0));
        species.Organelles.Add(added);
        AssertThat(species.NominalStorageCapacity).IsGreater(beforeAddition);
        AssertCurrentCapacity(species);
        species.Organelles.Remove(added);
        AssertBits(species.NominalStorageCapacity, beforeAddition);
        AssertCurrentCapacity(species);

        Specialize(vacuole, Compound.Glucose);
        vacuole.ModifiableUpgrades = null;
        AssertCurrentCapacity(species);
        AssertBits(species.NominalStorageCapacity, beforeAddition);
    }

    /// <summary>
    ///   Clearing one returned storage dictionary leaves the earlier and subsequent reads intact.
    ///   Both specialised capacities and the initial compounds survive an archive round trip and reinitialisation.
    /// </summary>
    [TestCase]
    public void SpecializedStorageAndInitialCompoundsSurviveSerialization()
    {
        var species = CreateMicrobe(36, "SavedStorage", "single", "cytoplasm", "vacuole", "vacuole", "nucleus");
        Specialize(species.Organelles.Organelles[1], Compound.Glucose);
        Specialize(species.Organelles.Organelles[2], Compound.Ammonia);
        species.OnEdited();
        var capacity = species.StorageCapacities;
        var expectedSpecific = new Dictionary<Compound, float>
        {
            { Compound.Glucose, capacity.Specific[Compound.Glucose] },
            { Compound.Ammonia, capacity.Specific[Compound.Ammonia] },
        };
        species.StorageCapacities.Specific.Clear();
        AssertCompounds(capacity.Specific, expectedSpecific);
        AssertCompounds(species.StorageCapacities.Specific, expectedSpecific);

        var initial = new Dictionary<Compound, float>(species.InitialCompounds);
        var memoryStream = new MemoryStream();
        var writer = new SArchiveMemoryWriter(memoryStream, archiveManager);
        var reader = new SArchiveMemoryReader(memoryStream, archiveManager);
        archiveManager.OnStartNewWrite(writer);
        writer.WriteObject(species);
        archiveManager.OnFinishWrite(writer);

        archiveManager.OnStartNewRead(reader);
        memoryStream.Position = 0;
        var loaded = reader.ReadObjectOrNull<MicrobeSpecies>()!;
        archiveManager.OnFinishRead(reader);
        AssertThat(loaded).IsNotNull();
        AssertBits(loaded.NominalStorageCapacity, capacity.Nominal);
        AssertCompounds(loaded.StorageCapacities.Specific, capacity.Specific);
        AssertCompounds(loaded.InitialCompounds, initial);
        AssertCurrentCapacity(loaded);
        loaded.UpdateInitialCompounds();
        AssertCompounds(loaded.InitialCompounds, initial);
    }

    /// <summary>
    ///   Replaces the organelle upgrades with storage specialization for the requested compound.
    /// </summary>
    private static void Specialize(OrganelleTemplate organelle, Compound compound)
    {
        organelle.ModifiableUpgrades = new OrganelleUpgrades
        {
            CustomUpgradeData = new StorageComponentUpgrades(compound),
        };
    }

    /// <summary>
    ///   Checks bitwise agreement between the nominal-only and complete capacity getters.
    /// </summary>
    private static void AssertCurrentCapacity(MicrobeSpecies species)
    {
        AssertBits(species.NominalStorageCapacity, species.StorageCapacities.Nominal);
    }

    /// <summary>
    ///   Checks the complete compound key set and bitwise equality of every expected value.
    /// </summary>
    private static void AssertCompounds(Dictionary<Compound, float> actual, Dictionary<Compound, float> expected)
    {
        AssertThat(actual.Count).IsEqual(expected.Count);
        foreach (var (compound, value) in expected)
        {
            AssertThat(actual.ContainsKey(compound)).IsTrue();
            AssertBits(actual[compound], value);
        }
    }
}
