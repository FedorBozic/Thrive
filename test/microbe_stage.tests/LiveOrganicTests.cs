using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Arch.Core.Extensions;
using AutoEvo;
using Components;
using GdUnit4;
using Godot;
using Saving.Serializers;
using SharedBase.Archive;
using Systems;
using Test.Utils;
using static GdUnit4.Assertions;

[TestSuite]
[RequireGodotRuntime]
public class LiveOrganicTests
{
    private const Compound DOM = Compound.DissolvedOrganicMatter;
    private const Compound POM = Compound.ParticulateOrganicMatter;

    [TestCase]
    public void ChemicalViewAndReceptorsSampleTheSameWaterWithoutPassiveImport()
    {
        using var sample = new Sample();
        var clouds = sample.Clouds;
        var position = Vector3.Right * clouds.Resolution;
        clouds.AddCloud(DOM, 400, position);
        var result = new Dictionary<Compound, float>();
        clouds.GetAllAvailableAt(position, result);
        AssertThat(result.ContainsKey(DOM)).IsFalse();
        clouds.ToggleChemicalView();
        clouds.GetAllAvailableAt(position, result, false);
        AssertThat(result[DOM]).IsEqual(400.0f);
        AssertThat(clouds.FindCompoundNearPoint(Vector3.Zero, DOM, 40).HasValue).IsTrue();
        var bag = new CompoundBag(10);
        bag.SetUseful(DOM);
        clouds.AbsorbCompounds(position, 3, bag, null, 1, 1);
        AssertThat(bag.GetCompoundAmount(DOM)).IsEqual(0.0f);
        AssertThat(clouds.AmountAvailable(DOM, position, 1)).IsEqual(400.0f);
    }

    [TestCase]
    public void CorpseCloudStaysLocalThroughSaveAndIsOnlyCollectedOnce()
    {
        using var sample = new Sample();
        const Compound food = Compound.Glucose;
        var here = new Vector3(-3, 0, 3);
        var away = here + Vector3.Right * 40;
        sample.Clouds.AddCorpseCloud(food, 1, here);
        sample.Clouds.AddCloud(food, 1 / Constants.ABSORPTION_RATIO, away);
        using var loaded = new Sample(sample.Clouds);
        var clouds = loaded.Clouds;
        var bag = new CompoundBag(1);
        bag.SetUseful(food);

        for (int i = 0; i < 10; ++i)
            clouds._Process(0.2);

        float LocalAmount(Vector3 point) => clouds.AmountAvailable(food, point, 1) * Constants.ABSORPTION_RATIO;

        AssertThat(LocalAmount(here)).IsEqualApprox(1, 0.0001f);
        AssertThat(LocalAmount(away)).IsLess(0.9f);
        AssertThat(clouds.FindCorpseCloud(here, bag, 6).HasValue).IsTrue();
        AssertThat(clouds.FindCorpseCloud(away, bag, 6).HasValue).IsFalse();
        bag.AddCompound(food, 0.75f);
        clouds.AbsorbCompounds(here, 3, bag, null, 1000, 1);
        AssertThat(bag.GetCompoundAmount(food)).IsEqualApprox(1, 0.0001f);
        AssertThat(clouds.FindCorpseCloud(here, bag, 6).HasValue).IsFalse();
        clouds._Process(0.5);
        AssertThat(LocalAmount(here)).IsEqualApprox(0.75f, 0.0001f);

        var rival = new CompoundBag(1);
        rival.SetUseful(food);
        clouds.AbsorbCompounds(here, 3, rival, null, 1000, 1);
        clouds._Process(0.5);
        AssertThat(rival.GetCompoundAmount(food)).IsEqualApprox(0.75f, 0.0001f);
        AssertThat(LocalAmount(here)).IsEqualApprox(0, 0.0001f);
        AssertThat(clouds.FindCorpseCloud(here, rival, 6).HasValue).IsFalse();
    }

    [TestCase]
    public void SpillOnlyHoldsItsOwnShareUntilItDisperses()
    {
        using var sample = new Sample();
        var clouds = sample.Clouds;
        const Compound food = Compound.Glucose;
        var here = Vector3.Zero;
        var bag = new CompoundBag(1);
        bag.SetUseful(food);
        clouds.AddCloud(food, 1 / Constants.ABSORPTION_RATIO, here);
        clouds.AddCorpseCloud(food, 1, here);
        clouds._Process(0.5);
        float heldAndFree = clouds.AmountAvailable(food, here, 1) * Constants.ABSORPTION_RATIO;
        AssertThat(heldAndFree).IsGreaterEqual(1.0f);
        AssertThat(heldAndFree).IsLess(2.0f);

        // Advance only the spill clock to avoid a 90-second fluid simulation in the suite.
        foreach (var plane in clouds.GetChildren().Cast<CompoundCloudPlane>())
        {
            plane.HoldCorpseClouds(90);
            plane.RestoreCorpseClouds();
        }

        AssertThat(clouds.FindCorpseCloud(here, bag, 6).HasValue).IsFalse();
        AssertThat(clouds.AmountAvailable(food, here, 1) * Constants.ABSORPTION_RATIO).IsEqual(heldAndFree);
        clouds._Process(0.5);
        AssertThat(clouds.AmountAvailable(food, here, 1) * Constants.ABSORPTION_RATIO).IsLess(heldAndFree);
    }

    [TestCase]
    public void PatchInventoryIsFiniteAndIndependentOfParticles()
    {
        using var sample = new Sample();
        var clouds = sample.Clouds;
        var patch = CreatePatch(0, 400);
        sample.Start(patch, 1);
        AssertThat(sample.Units()).IsEqual(0.0);
        clouds.AddCloud(Compound.Glucose, 100, Vector3.Zero);

        foreach (int particles in new[] { 0, 400 })
        {
            // Above the site cap every tile has an equal share, even at the streaming boundary.
            patch.CurrentSnapshot.OrganicMatter = new OrganicReservoir.Stock(1200, particles);
            sample.Start(patch, particles + 2);
            double initial = sample.Units();
            sample.Advance(120);
            double released = sample.Units();
            AssertThat(initial).IsLess(released);

            // Seven samples per axis, half the opening concentration in the actual tile volume.
            double volume = 42 * 42 * MicrobeSpawner.MicrolitresPerArea;
            double background = clouds.Organics.BackgroundAt(Vector3.Zero, DOM);
            AssertThat(background).IsGreater(0.0).IsLess(600.0);
            AssertThat(initial).IsEqualApprox(released * 0.6, 1e-5);
            AssertThat(released + 49 * background * volume).IsEqualApprox(49 * 600 * volume, 1e-5);
            AssertThat(clouds.AmountAvailable(Compound.Glucose, Vector3.Zero, 1)).IsEqual(100.0f);
            AssertThat(patch.CurrentSnapshot.OrganicMatter.Dissolved).IsEqual(1200.0);
            sample.Advance(100);
            AssertThat(sample.Units()).IsEqual(released);
        }

        clouds.EmptyAllClouds();
        sample.Advance(1, Vector3.Right * 45);
        double fresh = sample.Units();
        sample.Advance(1);
        AssertThat(sample.Units()).IsEqual(fresh);
    }

    [TestCase]
    public void BiomassAndMixingControlSiteCountsWithoutChangingTheBlockInventory()
    {
        const int side = ParticulateOrganics.BlockSide;
        double volume = side * side * DissolvedOrganics.SampleVolume;
        var calm = DissolvedOrganics.FocusedStock(60, 400, 0.15);
        var mixed = DissolvedOrganics.FocusedStock(60, 400, 3);
        AssertThat(mixed.Dissolved).IsLess(calm.Dissolved / 3);
        AssertThat(mixed.Particulate / calm.Particulate).IsGreater(0.95).IsLess(1.0);
        AssertThat(CountSites(calm.Dissolved)).IsGreater(CountSites(mixed.Dissolved));
        AssertThat(CountSites(mixed.Dissolved)).IsGreater(CountSites(0.001));
        AssertThat(CountSites(0)).IsEqual(0);

        int CountSites(double concentration)
        {
            int count = 0;
            double total = 0;
            for (int z = -side; z < 0; ++z)
            {
                for (int x = 0; x < side; ++x)
                {
                    double dose = ParticulateOrganics.DissolvedExcess(101, new Vector2I(x, z), concentration,
                        out var diffuse);
                    if (dose > 0)
                        ++count;

                    total += (dose + diffuse) * DissolvedOrganics.SampleVolume;
                }
            }

            AssertThat(total).IsEqualApprox(concentration * volume, 1e-10);
            return count;
        }
    }

    [TestCase]
    public void MixingDelaysDissolvedPulsesButBarelyAffectsParticles()
    {
        using var calm = new Sample();
        using var mixed = new Sample();
        var cave = CreatePatch(1200, 400, "underwater_cave", BiomeType.Cave);
        var surface = CreatePatch(1200, 400, "default", BiomeType.Epipelagic);
        cave.Biome.Chunks.Clear();
        surface.Biome.Chunks.Clear();
        calm.Start(cave, 1);
        mixed.Start(surface, 1);
        double calmDom = calm.Units();
        double mixedDom = mixed.Units();
        double calmPom = calm.Units(POM);
        double mixedPom = mixed.Units(POM);
        AssertThat(mixed.Clouds.Organics.Background.Dissolved).IsGreater(calm.Clouds.Organics.Background.Dissolved);
        AssertThat(mixedDom).IsLess(calmDom / 3);
        AssertThat(mixedPom / calmPom).IsGreater(0.95).IsLess(1.0);

        // At 60 seconds per day the first cave pulse arrives within 26 seconds.
        // Even the earliest surface pulse needs 30 seconds.
        calm.Advance(28);
        mixed.Advance(28);
        AssertThat(calm.Units()).IsGreater(calmDom);
        AssertThat(mixed.Units()).IsEqual(mixedDom);

        // Both sets of POM outlets have delivered the full inventory by 80 seconds.
        calm.Advance(52);
        mixed.Advance(52);
        AssertThat(calm.Units(POM) * 0.6).IsEqualApprox(calmPom, 1e-5);
        AssertThat(mixed.Units(POM) * 0.6).IsEqualApprox(mixedPom, 1e-5);
        mixed.Advance(100);
        AssertThat(mixed.Units() * 0.6).IsEqualApprox(mixedDom, 1e-5);
        AssertThat(mixed.Units(POM) * 0.6).IsEqualApprox(mixedPom, 1e-5);
    }

    [TestCase]
    public void BackgroundAndCloudShareTransportAndDepletionAcrossReload()
    {
        using var sample = new Sample();
        var patch = CreatePatch(120, 0);
        sample.Start(patch, 1);
        var clouds = sample.Clouds;
        var water = clouds.Organics;
        clouds.EmptyAllClouds();
        var point = Vector3.One;
        double background = water.BackgroundAt(point, DOM);
        AssertThat(background).IsGreater(0.0);
        AssertThat(Chemoreception.LocalFraction(clouds, point, DOM, out double baseline)).IsEqualApprox(1, 1e-6);
        AssertThat(baseline).IsGreater(0.0);
        clouds.AddCloud(DOM, (float)(background / DissolvedOrganics.ConcentrationPerDensity), point);
        AssertThat(Chemoreception.LocalFraction(clouds, point, DOM, out _)).IsEqualApprox(2, 1e-6);

        var bag = new CompoundBag(1);
        bag.SetUseful(Compound.Glucose);
        double opening = sample.Units();
        double taken = water.Import(point, 5, 1, bag, 0.001f);
        double rate = DissolvedOrganics.MaximumRate(5, 1) * DissolvedOrganics.Saturation(2 * background);
        AssertThat(taken).IsEqualApprox(rate * 0.001, 1e-9);
        AssertThat(opening - sample.Units()).IsEqualApprox(taken / 2, 1e-9);
        double left = water.BackgroundAt(point, DOM);
        AssertThat((background - left) * DissolvedOrganics.SampleVolume).IsEqualApprox(taken / 2, 1e-9);

        using var loaded = new Sample(clouds);
        loaded.Start(patch, 1);
        var saved = loaded.Clouds.Organics;
        AssertThat(saved.BackgroundAt(point, DOM)).IsEqual(left);
        loaded.Clouds.EmptyAllClouds();
        var bags = Enumerable.Range(0, 32).Select(_ => new CompoundBag(1)).ToArray();
        foreach (var storage in bags)
            storage.SetUseful(Compound.Glucose);

        Parallel.ForEach(bags, storage => saved.Import(point, 5, 1, storage, 1000));
        double total = bags.Sum(b => (double)b.GetCompoundAmount(Compound.Glucose));
        AssertThat(total / DissolvedOrganics.GlucosePerUnit).IsEqualApprox(left * DissolvedOrganics.SampleVolume, 1e-8);
        AssertThat(saved.BackgroundAt(point, DOM)).IsEqual(0.0);
        AssertThat(saved.BackgroundAt(point + Vector3.Left * 42, DOM)).IsGreater(0.0);
        loaded.Advance(120);
        AssertThat(saved.BackgroundAt(point, DOM)).IsEqual(0.0);
    }

    [TestCase]
    public void DiffuseParticlesNeedEnzymesAndFundTheSamePrivateAndSharedProducts()
    {
        using var sample = new Sample();
        var patch = CreatePatch(0, 400);
        sample.Start(patch, 1);
        sample.Clouds.EmptyAllClouds();
        var organics = sample.Clouds.Organics;
        double opening = organics.BackgroundAt(Vector3.Zero, POM) * DissolvedOrganics.SampleVolume;
        AssertThat(opening).IsGreater(0.0);
        var cell = sample.AddCell(5);
        var storage = cell.Get<CompoundStorage>().Compounds;
        sample.Feed(10);
        AssertThat(storage.GetCompoundAmount(Compound.Glucose)).IsEqual(0.0f);
        var species = cell.Get<MicrobeSpeciesMember>().Species;
        species.Morphology = species.Morphology with { HydrolaseShare = 5 };
        sample.Feed(0.1f);
        double left = organics.BackgroundAt(Vector3.Zero, POM) * DissolvedOrganics.SampleVolume;
        AssertThat(left).IsGreater(0.0).IsLess(opening);
        AssertThat(cell.Get<CompoundAbsorber>().ParticleContact.HasValue).IsFalse();
        using var loaded = new Sample(sample.Clouds);
        loaded.Start(patch, 1);
        AssertThat(loaded.Clouds.Organics.BackgroundAt(Vector3.Zero, POM) * DissolvedOrganics.SampleVolume)
            .IsEqual(left);
        sample.Feed(1000);
        sample.Feed(1000);
        AssertThat(organics.BackgroundAt(Vector3.Zero, POM)).IsEqual(0.0);
        AssertThat(storage.GetCompoundAmount(Compound.Glucose) / DissolvedOrganics.GlucosePerUnit)
            .IsEqualApprox(opening * 0.65, 1e-8);
        AssertThat(sample.Units()).IsEqualApprox(opening * 0.35, 1e-8);
    }

    [TestCase]
    public void LegacySnowDensityCannotSpawnExtraChunksOrPayForAnEmptyPatch()
    {
        var game = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 });
        var world = game.GameWorld;
        var patch = world.Map.Patches.Values.First(p => p.Biome.Chunks.ContainsKey("marineSnow"));
        var chunk = patch.Biome.Chunks["marineSnow"];
        chunk.Density = 1.0f / Constants.CLOUD_SPAWN_DENSITY_SCALE_FACTOR;
        patch.Biome.Chunks.Clear();
        patch.Biome.Chunks.Add("marineSnow", chunk);
        patch.CurrentSnapshot.OrganicMatter = default;
        var environment = new DummyMicrobeSpawnEnvironment
        {
            CurrentBiome = patch.Biome,
            WorldSettings = world.WorldSettings,
        };

        var root = new Node3D();
        ((SceneTree)Engine.GetMainLoop()).Root.AddChild(root);
        var clouds = new CompoundCloudSystem();
        root.AddChild(clouds);
        var light = new DirectionalLight3D();
        root.AddChild(light);
        using var simulation = new MicrobeWorldSimulation();
        simulation.Init(root, clouds, environment);
        try
        {
            simulation.InitForCurrentGame(game);
            var manager = new PatchManager(simulation.SpawnSystem, simulation.MicrobeTerrainSystem,
                simulation.ProcessSystem, clouds, simulation.TimedLifeSystem, light) { CurrentGame = game };
            manager.UpdateSpawners(patch, environment);
            clouds.Organics.SetPatch(patch, 1);
            clouds.Organics.Update(clouds, Vector3.Zero, new VentWalls(), 0, simulation.SpawnSystem);
            simulation.SpawnSystem.Update(1);
            simulation.ProcessDelaySpawnedEntitiesImmediately();
            AssertThat(simulation.FindFirstEntityWithComponent<CompoundVenter>() == Arch.Core.Entity.Null).IsTrue();

            // Even abundant source cells cannot augment the organic reservoir.
            patch.AddSpecies(world.PlayerSpecies, 20000);
            new MarineSnowDensityEffect(world).OnTimePassed(1, 1);
            AssertThat(patch.Biome.Chunks["marineSnow"].Density).IsEqual(0.0f);
            AssertThat(ParticulateOrganics.For(patch).Concentration).IsEqual(0.0);
        }
        finally
        {
            simulation.FreeNodeResources();
            root.Free();
        }
    }

    [TestCase(0.0)]
    [TestCase(120.0)]
    public void SnowUsesItsOwnParcelOnceEvenWithoutDissolvedFood(double dissolved)
    {
        using var world = new TestWorldSimulation();
        using var spawns = new SpawnSystem(world, world.EntitySystem, (point, _) => point.X < 0);
        using var sample = new Sample();
        var patch = CreatePatch(dissolved, 1800);
        var opening = patch.CurrentSnapshot.OrganicMatter;
        sample.Clouds.Organics.SetPatch(patch, 1);
        double background = sample.Clouds.Organics.Background.Particulate;
        var particles = ParticulateOrganics.For(patch) with { Concentration = opening.Particulate - background };
        var expected = new Dictionary<Vector3, double>();
        double suspended = 0;
        for (int z = -3; z <= 3; ++z)
        {
            for (int x = -3; x <= 3; ++x)
            {
                var portion = particles.Sample(new Vector2I(x, z), null);
                var site = portion.Site;
                suspended += portion.FragmentBiomass;
                if (site is { IsSnow: false } floc)
                    suspended += floc.Biomass;

                if (site is { IsSnow: true } snow && spawns.IsSpawnAreaClear(snow.Position, 1))
                    expected.Add(snow.Position, MicrobeSpecies.StructuralGlucose(snow.Biomass));
            }
        }

        AssertThat(expected.Count).IsGreater(0);
        var query = new Arch.Core.QueryDescription().WithAll<Spawned, CompoundStorage>();
        var chunks = new List<Arch.Core.Entity>();
        Open(sample, 1, true);
        AssertThat(chunks.Count).IsEqual(expected.Count);
        foreach (var chunk in chunks)
        {
            var position = chunk.Get<WorldPosition>().Position;
            AssertThat(chunk.Has<Engulfable>() && chunk.Has<CompoundVenter>()).IsTrue();
            AssertThat(chunk.Get<CompoundVenter>().IsMarineSnow).IsTrue();
            var path = chunk.Get<PathLoadedSceneVisuals>().ScenePath!;
            AssertThat(path.StartsWith("res://src/microbe_stage/MarineSnow", StringComparison.Ordinal)).IsTrue();
            AssertThat(chunk.Get<SimpleShapeCreator>().ShapeType).IsEqual(SimpleShapeType.Sphere);
            AssertThat(chunk.Get<SimpleShapeCreator>().Size).IsEqual(patch.Biome.Chunks["marineSnow"].Radius);
            AssertThat(chunk.Has<CollisionShapeLoader>() || chunk.Has<AnimationControl>()).IsFalse();
            AssertThat(chunk.Has<MicrobeShaderParameters>()).IsTrue();
            AssertThat((double)chunk.Get<CompoundStorage>().Compounds.GetCompoundAmount(Compound.Glucose))
                .IsEqualApprox(expected[position], 1e-6);
        }

        // Destroy every physical chunk. Revisiting and loading the same water cannot replace it.
        spawns.DespawnAll();
        world.ProcessAll(0.1f);
        Open(sample, 1);
        AssertThat(chunks).IsEmpty();
        using var loaded = new Sample(sample.Clouds);
        Open(loaded, 1);
        AssertThat(chunks).IsEmpty();
        Open(loaded, 2, true);
        AssertThat(chunks.Count).IsEqual(expected.Count);
        AssertThat(patch.CurrentSnapshot.OrganicMatter == opening).IsTrue();

        void Open(Sample water, int generation, bool fresh = false)
        {
            water.Clouds.Organics.SetPatch(patch, generation);
            water.Clouds.Organics.Update(water.Clouds, Vector3.Zero, new VentWalls(), 0, spawns);
            if (fresh)
                AssertThat(water.Units(POM)).IsEqualApprox(suspended * 0.6, 1e-5);
            water.Advance(120);
            AssertThat(water.Units(POM)).IsEqualApprox(suspended, 1e-5);
            for (int i = 0; i < 55; ++i)
            {
                spawns.Update(0.05f);
                world.ProcessAll(0.05f);
            }

            chunks.Clear();
            world.EntitySystem.Query(query, chunks.Add);
        }
    }

    [TestCase]
    public void GhostDonorsFollowLocalCellCountsRegardlessOfColonySizeAndInsertionOrder()
    {
        var first = CreatePatch(0, 200);
        var second = CreatePatch(0, 200);
        var colony = CreateDonor(1);
        colony.ColonySize = 4;
        var solitary = CreateDonor(2);
        var obsolete = CreateDonor(3);
        obsolete.Obsolete = true;
        first.AddSpecies(colony, 100);
        first.AddSpecies(solitary, 300);
        first.AddSpecies(obsolete, 1000);
        second.AddSpecies(solitary, 300);
        second.AddSpecies(colony, 100);
        var a = new DissolvedOrganics();
        var b = new DissolvedOrganics();
        a.SetPatch(first, 1);
        b.SetPatch(second, 1);

        int colonial = 0;
        for (int i = 0; i < 512; ++i)
        {
            long key = WorldSeed.Derive(101, WorldSeed.Domain.OrganicGraveyards, i);
            var donor = a.SelectDonor(key);
            AssertThat(ReferenceEquals(donor, b.SelectDonor(key))).IsTrue();
            if (donor == colony)
            {
                ++colonial;
            }
            else
            {
                AssertThat(donor == solitary).IsTrue();
            }
        }

        AssertThat(colonial).IsBetween(90, 166);
        first.UpdateSpeciesGameplayPopulation(solitary, 0);
        AssertThat(a.SelectDonor(8) == colony).IsTrue();
        first.RemoveSpecies(colony);
        AssertThat(a.SelectDonor(8)).IsNull();
    }

    [TestCase(true)]
    [TestCase(false)]
    public void DetachedMembranesKeepTheirOriginalOutlineAndPigmentsAfterLoading(bool bacteria)
    {
        var donor = CreateDonor(7);
        donor.IsBacteria = bacteria;
        if (bacteria)
        {
            donor.Morphology = new MorphologySettings(0, 0, 0, 140).ChangeForm(BacterialForm.Horseshoe);
        }
        else
        {
            donor.Morphology = default;
            var cytoplasm = SimulationParameters.Instance.GetOrganelleType("cytoplasm");
            donor.Organelles.Add(new OrganelleTemplate(cytoplasm, default, 0));
            donor.Organelles.Add(new OrganelleTemplate(cytoplasm, new Hex(1, 0), 0));
        }

        var source = GhostMembraneSource.From(donor);
        donor.Morphology = default;
        donor.Organelles.Clear();
        var manager = new ThriveArchiveManager();
        using var data = new MemoryStream();
        using var writer = new SArchiveMemoryWriter(data, manager, false);
        manager.OnStartNewWrite(writer);
        source.WriteToArchive(writer);
        manager.OnFinishWrite(writer);
        data.Position = 0;
        using var world = ThriveWorld.Create();
        var entity = world.Create();
        using var reader = new SArchiveMemoryReader(data, manager);
        manager.OnStartNewRead(reader);
        AssertThat(ComponentDeserializers.ReadComponentToEntity(reader, entity, source.ArchiveObjectType,
            source.CurrentArchiveVersion)).IsTrue();
        manager.OnFinishRead(reader);
        var restored = entity.Get<GhostMembraneSource>();
        AssertThat(restored.Shape.GeneratedMesh == source.Shape.GeneratedMesh).IsTrue();
        AssertThat(restored.Tint == source.Tint && restored.Surface == source.Surface).IsTrue();
    }

    [TestCase]
    public void GhostDonorsCountEachPlacedCellOfAMulticellularOrganism()
    {
        var patch = CreatePatch(0, 200);
        var parameters = SimulationParameters.Instance;
        var type = new CellType(parameters.GetMembrane("single"));
        type.ModifiableOrganelles.Add(new OrganelleTemplate(parameters.GetOrganelleType("cytoplasm"), default, 0));
        var organism = new MulticellularSpecies(2, "Sample", "pair");
        organism.ModifiableCellTypes.Add(type);
        var left = new CellTemplate(type, default, 0);
        var right = new CellTemplate(type, new Hex(1, 0), 0);
        organism.ModifiableGameplayCells.Add(left);
        organism.ModifiableGameplayCells.Add(right);
        patch.AddSpecies(organism, 100);
        patch.AddSpecies(CreateDonor(1), 200);
        var organics = new DissolvedOrganics();
        organics.SetPatch(patch, 1);
        int first = 0;
        int second = 0;
        for (int i = 0; i < 512; ++i)
        {
            var donor = organics.SelectDonor(WorldSeed.Derive(101, WorldSeed.Domain.OrganicGraveyards, i));
            if (ReferenceEquals(donor, left))
            {
                ++first;
            }
            else if (ReferenceEquals(donor, right))
            {
                ++second;
            }
        }

        AssertThat(first).IsBetween(90, 166);
        AssertThat(second).IsBetween(90, 166);
        AssertThat(GhostMembraneSource.From(left).Shape.IsBacteria).IsFalse();
    }

    [TestCase(false)]
    [TestCase(true)]
    public void GhostMembranesOnlyAccompanyNewAggregatesAndLeaveTheFoodIntact(bool useDonor)
    {
        using var world = new TestWorldSimulation();
        using var spawns = new SpawnSystem(world, world.EntitySystem, (point, _) => point.X < 0);
        using var sample = new Sample();
        using var control = new Sample();
        var patch = CreatePatch(120, 4000);
        patch.Biome.Chunks.Clear();
        var donor = CreateDonor(7);
        if (useDonor)
            patch.AddSpecies(donor, 100);

        var outline = GhostMembraneSource.From(donor).Shape;
        float radius = outline.Radius * Constants.BACTERIA_CELL_SCALE;
        var walls = new VentWalls();
        var organic = sample.Clouds.Organics;
        organic.SetPatch(patch, 1);
        organic.Update(sample.Clouds, Vector3.Zero, walls, 0, spawns);
        control.Start(patch, 1);
        AssertThat(sample.Units(POM)).IsEqual(control.Units(POM));
        AssertThat(sample.Units()).IsEqual(control.Units());

        var field = ParticulateOrganics.For(patch) with
        {
            Concentration = patch.CurrentSnapshot.OrganicMatter.Particulate - organic.Background.Particulate,
        };
        var expected = new HashSet<Vector3>();
        for (int z = -3; z <= 3; ++z)
        {
            for (int x = -3; x <= 3; ++x)
            {
                if (field.Sample(new Vector2I(x, z), null).Site is { } site &&
                    GhostMembrane.For(site) is { } chunk &&
                    spawns.IsSpawnAreaClear(site.Position, useDonor ? radius : chunk.Radius))
                {
                    expected.Add(site.Position);
                }
            }
        }

        var query = new Arch.Core.QueryDescription().WithAll<Spawned, PathLoadedSceneVisuals>();
        var shells = new List<Arch.Core.Entity>();
        Collect();
        using var loader = new PathBasedSceneLoader(world.EntitySystem);
        loader.Update(0);
        var paths = new HashSet<string>();
        foreach (var shell in shells)
        {
            AssertThat(expected.Remove(shell.Get<WorldPosition>().Position)).IsTrue();
            paths.Add(shell.Get<PathLoadedSceneVisuals>().ScenePath!);
            AssertThat(shell.Has<CompoundStorage>() || shell.Has<CompoundVenter>() || shell.Has<DamageOnTouch>() ||
                shell.Has<Engulfable>() || shell.Has<Health>()).IsFalse();
            AssertThat(shell.Has<TimedLife>() && shell.Has<CurrentAffected>() && shell.Has<CollisionManagement>())
                .IsTrue();
            AssertThat(shell.Get<PhysicsShapeHolder>().BodyIsStatic).IsFalse();
            AssertThat(shell.Get<Physics>().AxisLock == Physics.AxisLockType.YAxis).IsTrue();
            AssertThat(shell.Has<SpeciesMember>() || shell.Has<OrganelleContainer>()).IsFalse();
            AssertThat(shell.Has<GhostMembraneSource>()).IsEqual(useDonor);
            AssertThat(shell.Has<SimpleShapeCreator>()).IsEqual(!useDonor);
            ref var spatial = ref shell.Get<SpatialInstance>();
            var membrane = spatial.GraphicalInstance!.GetChild<GhostMembrane>(0);
            if (useDonor)
            {
                AssertThat(membrane.Mesh == outline.GeneratedMesh).IsTrue();
                AssertThat(spatial.VisualScale.X).IsEqual(Constants.BACTERIA_CELL_SCALE);
            }
            else
            {
                AssertThat(shell.Get<SimpleShapeCreator>().Size).IsEqual(spatial.VisualScale.X);
            }

            spatial.GraphicalInstance.Free();
            spatial.GraphicalInstance = null;
        }

        AssertThat(expected).IsEmpty();
        AssertThat(paths.SetEquals([GhostMembrane.IntactPath, GhostMembrane.LysedPath])).IsTrue();
        using var shapes = new SimpleShapeCreatorSystem(world.EntitySystem);
        shapes.Update(0);
        using var donorShapes = new MicrobePhysicsCreationAndSizeSystem(world.EntitySystem);
        donorShapes.Update(0);
        foreach (var path in paths)
        {
            var shell = shells.First(e => e.Get<PathLoadedSceneVisuals>().ScenePath == path);
            Push(shell);
        }

        // Resuming with outstanding pulses must not pay for another set of shells.
        spawns.DespawnAll();
        world.ProcessAll(0.1f);
        using var loaded = new Sample(sample.Clouds);
        loaded.Clouds.Organics.SetPatch(patch, 1);
        loaded.Clouds.Organics.Update(loaded.Clouds, Vector3.Zero, walls, 120, spawns);
        control.Advance(120);
        Collect();
        AssertThat(shells).IsEmpty();
        AssertThat(loaded.Units(POM)).IsEqual(control.Units(POM));

        void Collect()
        {
            for (int i = 0; i < 55; ++i)
            {
                spawns.Update(0.05f);
                world.ProcessAll(0.05f);
            }

            shells.Clear();
            world.EntitySystem.Query(query, shells.Add);
        }

        void Push(Arch.Core.Entity shell)
        {
            using var physics = PhysicalWorld.Create();
            using var cell = PhysicsShape.CreateCylinder(0.5f, 0.65f);
            var shape = shell.Get<PhysicsShapeHolder>().Shape!;
            var target = physics.CreateMovingBodyWithAxisLock(shape, Vector3.Zero, Quaternion.Identity,
                Vector3.Up, false);
            var pusher = physics.CreateMovingBodyWithAxisLock(cell, Vector3.Left * 2, Quaternion.Identity,
                Vector3.Up, true);
            try
            {
                target.SetEntityReference(shell);
                pusher.SetEntityReference(world.EntitySystem.Create());
                physics.SetDamping(target, shell.Get<Physics>().LinearDamping!.Value);

                // Once drag balances the current, both variants should travel at about
                // 2.625 world units per second in a steady 0.25 current at default cloud resolution.
                var impulse = Vector3.Right * (0.25f * Constants.MAX_FORCE_APPLIED_BY_CURRENTS / 60) *
                    shell.Get<CurrentAffected>().EffectStrength;
                for (int i = 0; i < 480; ++i)
                {
                    physics.GiveImpulse(target, impulse);
                    physics.ProcessPhysics(1.0f / 60);
                }

                AssertThat(physics.ReadBodyVelocity(target).Velocity.X).IsEqualApprox(2.625f, 0.12f);
                physics.SetBodyPosition(target, Vector3.Zero);
                physics.SetOnlyBodyVelocity(target, Vector3.Zero);
                for (int i = 0; i < 35; ++i)
                {
                    physics.SetOnlyBodyVelocity(pusher, Vector3.Right * 3);
                    physics.ProcessPhysics(1.0f / 60);
                }

                AssertThat(physics.ReadBodyPosition(target).Position.X).IsGreater(0.5f);
            }
            finally
            {
                physics.DestroyBody(pusher);
                physics.DestroyBody(target);
            }
        }
    }

    [TestCase]
    public void SuspendedOrganicsMoveAndPersistWithoutStationaryDuplicates()
    {
        using var sample = new Sample();
        var patch = CreatePatch(0, 4000);
        patch.Biome.Chunks.Clear();
        sample.Start(patch, 1);
        var clouds = sample.Clouds;
        var residents = new OrganicGraveyards();
        try
        {
            ((SceneTree)Engine.GetMainLoop()).Root.AddChild(residents);
            residents.SetPatch(patch, false, clouds.Organics.Digestion);
            sample.Draw(residents, Vector3.Up * 12);
            AssertThat(residents.GetChildCount()).IsEqual(0);
        }
        finally
        {
            residents.Free();
        }

        double opening = sample.Units(POM);
        AssertThat(opening).IsGreater(0.0);
        clouds.EmptyAllClouds();
        var point = Vector3.Right * (clouds.Resolution * 10);
        clouds.AddCloud(POM, 10000, point);
        clouds.AddCloud(DOM, 10000, point);
        double before = sample.Units(POM);
        clouds._Process(0.2);
        var adjacent = point + Vector3.Right * clouds.Resolution;
        AssertThat(clouds.AmountAvailable(POM, adjacent, 1)).IsGreater(0.0f)
            .IsLess(clouds.AmountAvailable(DOM, adjacent, 1));
        AssertThat(sample.Units(POM)).IsEqualApprox(before, 1e-7);
        using var loaded = new Sample(clouds);
        loaded.Start(patch, 1);
        AssertThat(loaded.Units(POM)).IsEqual(sample.Units(POM));
        loaded.Advance(1, Vector3.Left * ParticulateOrganics.Spacing);
        loaded.Clouds.EmptyAllClouds();
        loaded.Advance(1);
        AssertThat(loaded.Units(POM)).IsEqual(0.0);
        loaded.Start(patch, 2);
        AssertThat(loaded.Units(POM)).IsEqual(opening);
    }

    [TestCase]
    public void CurrentsMoveBothOrganicCloudsWhileParticlesStayConcentrated()
    {
        using var sample = new Sample();
        var clouds = sample.Clouds;
        var game = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 });
        sample.Currents.SetWorld(game.GameWorld);
        var point = new Vector3(12, 0, 12);
        const float dose = 100000;
        clouds.AddCloud(POM, dose, point);
        clouds.AddCloud(DOM, dose, point);
        double opening = sample.Units(POM);
        for (int i = 0; i < 120; ++i)
        {
            sample.Currents.BeforeUpdate(0.1f);
            clouds._Process(0.1);
        }

        var plane = clouds.GetChildren().Cast<CompoundCloudPlane>().Single(p => p.HandlesCompound(POM));
        int particles = Array.IndexOf(plane.Compounds, POM);
        int dissolved = Array.IndexOf(plane.Compounds, DOM);
        float peak = plane.Density.Max(d => d[particles]);
        AssertThat(peak).IsGreater(plane.Density.Max(d => d[dissolved]) * 1.5f);
        AssertThat(clouds.AmountAvailable(POM, point, 1)).IsLess(peak);
        AssertThat(sample.Units(POM)).IsEqualApprox(opening, opening * 0.001);
    }

    [TestCase]
    public void OnlyHydrolasesCanWithdrawSuspendedParticlesAndShareTheActualDebit()
    {
        using var sample = new Sample();
        var clouds = sample.Clouds;
        var point = new Vector3(0.5f, 0, 0.5f) * clouds.Resolution;
        clouds.AddCloud(POM, 4000, point);
        var cell = sample.AddCell(5);
        cell.Get<WorldPosition>().Position = point;
        var bag = cell.Get<CompoundStorage>().Compounds;
        bag.SetUseful(POM);
        clouds.AbsorbCompounds(point, 3, bag, null, 1, 1);
        sample.Feed(1);
        AssertThat(clouds.AmountAvailable(POM, point, 1)).IsEqual(4000.0f);
        AssertThat(bag.GetCompoundAmount(POM)).IsEqual(0.0f);
        AssertThat(bag.GetCompoundAmount(Compound.Glucose)).IsEqual(0.0f);

        var species = cell.Get<MicrobeSpeciesMember>().Species;
        species.Morphology = species.Morphology with { HydrolaseShare = 5 };
        cell.Get<WorldPosition>().Position += Vector3.Right * 12;
        sample.Feed(1);
        AssertThat(clouds.AmountAvailable(POM, point, 1)).IsEqual(4000.0f);
        cell.Get<WorldPosition>().Position = point;
        double opening = sample.Units(POM);
        sample.Feed(0.05f);
        double debit = opening - sample.Units(POM);
        AssertThat(debit).IsGreater(0.0).IsLess(opening);
        AssertThat(bag.GetCompoundAmount(Compound.Glucose) / DissolvedOrganics.GlucosePerUnit)
            .IsEqualApprox(debit * 0.65, 1e-8);
        AssertThat(sample.Units()).IsEqualApprox(debit * 0.35, 1e-8);
        sample.Feed(100);
        AssertThat(sample.Units(POM)).IsEqual(0.0);
        AssertThat(sample.Units()).IsEqualApprox(opening * 0.35, 1e-8);
    }

    [TestCase]
    public void LegacyContactDigestsOnlyTheTouchedLobeAndPersistsAcrossStreamingAndReload()
    {
        using var sample = new Sample();
        var patch = CreatePatch(0, 4000);
        patch.Biome.Chunks.Clear();
        var stock = patch.CurrentSnapshot.OrganicMatter;
        sample.Clouds.Organics.SetPatch(patch, 1);
        sample.Clouds.Organics.Digestion.Cloud = null;
        sample.Advance(0);
        var tile = Vector2I.Zero;
        var site = ParticulateOrganics.For(patch).Sample(tile, null).Site!.Value;
        var digestion = sample.Clouds.Organics.Digestion;
        var cell = sample.AddCell(5);
        var bag = cell.Get<CompoundStorage>().Compounds;
        cell.Get<BioProcesses>().ATPProductionSpeedModifier = -1;
        cell.Get<WorldPosition>().Position = site.Position;
        sample.Tick();
        AssertThat(digestion.Fraction(tile, 0)).IsEqual(1.0);

        var species = cell.Get<MicrobeSpeciesMember>().Species;
        species.Morphology = species.Morphology with { HydrolaseShare = 5 };
        cell.Get<Health>().Dead = true;
        sample.Tick();
        cell.Get<Health>().Dead = false;
        bag.AddCompound(Compound.Glucose, 10);
        sample.Tick();
        bag.TakeCompound(Compound.Glucose, 10);
        AssertThat(digestion.Fraction(tile, 0)).IsEqual(1.0);
        AssertThat(sample.Units()).IsEqual(0.0);

        sample.Tick();
        double captured = bag.GetCompoundAmount(Compound.Glucose) / DissolvedOrganics.GlucosePerUnit;
        AssertThat(captured).IsEqualApprox(DissolvedOrganics.MaximumRate(5, 1) * 0.5 * 0.1, 1e-8);
        AssertThat(sample.Units()).IsEqualApprox(captured * 0.35 / 0.65, 1e-8);
        AssertThat(bag.GetCompoundAmount(Compound.ATP)).IsEqual(0.0f);
        AssertThat(sample.Clouds.AmountAvailable(DOM, site.Position, 1)).IsGreater(0.0f);
        AssertThat(digestion.Fraction(tile, 1)).IsEqual(1.0);
        double fraction = digestion.Fraction(tile, 0);
        AssertThat(fraction).IsGreater(0.0).IsLess(1.0);

        var residents = new OrganicGraveyards();
        try
        {
            ((SceneTree)Engine.GetMainLoop()).Root.AddChild(residents);
            residents.SetPatch(patch, false, digestion);
            var camera = Vector3.Up * 12;
            sample.Draw(residents, camera);
            sample.Draw(residents, camera + Vector3.Left * 680);
            sample.Draw(residents, camera);
            var node = residents.GetChildren().Cast<MultiMeshInstance3D>().Single(n => n.Position == site.Position);
            var visible = node.GetInstanceShaderParameter("parts0").AsVector4();
            AssertThat(visible.X).IsEqualApprox((float)fraction, 1e-6f);
            AssertThat(visible.Y).IsEqual(1.0f);
        }
        finally
        {
            residents.Free();
        }

        sample.Advance(1, Vector3.Left * 680);
        sample.Advance(1);
        AssertThat(digestion.Fraction(tile, 0)).IsEqual(fraction);
        using var loaded = new Sample(sample.Clouds);
        loaded.Start(patch, 1);
        AssertThat(loaded.Clouds.Organics.Digestion.Fraction(tile, 0)).IsEqual(fraction);
        loaded.Start(patch, 2);
        AssertThat(loaded.Clouds.Organics.Digestion.Fraction(tile, 0)).IsEqual(1.0);
        AssertThat(loaded.Units(POM)).IsGreater(0.0);
        AssertThat(patch.CurrentSnapshot.OrganicMatter == stock).IsTrue();
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ColonyMembersShareOneLooseFragmentWithoutDuplicatingTheLeader(bool suspended)
    {
        using var sample = new Sample();
        var digestion = sample.Clouds.Organics.Digestion;
        if (!suspended)
            digestion.Cloud = null;

        var field = new ParticulateOrganics(101, 400);
        const double mass = 0.01;
        var tile = Vector2I.Zero;
        digestion.AddTile(field, tile, new ParticulateOrganics.Portion(null, 1, mass, 0), null);
        var random = new Xoshiro.PRNG32.XoShiRo128starstar(field.FragmentKey(tile));
        var position = new Vector3(21, 0, 21) + ParticulateOrganics.NextFragment(random).Offset;
        var leader = sample.AddCell(5, 5);
        var member = sample.AddCell(5, 5);
        leader.Add(new MicrobeColony(leader, MicrobeState.Normal, leader, member));
        member.Add(new MicrobeColonyMember(leader));
        leader.Get<WorldPosition>().Position = position + Vector3.Right * 20;
        member.Get<WorldPosition>().Position = position;
        var first = leader.Get<CompoundStorage>().Compounds;
        var second = member.Get<CompoundStorage>().Compounds;
        double conversion = DissolvedOrganics.GlucosePerUnit;
        sample.Feed(0.1f);
        double taken = second.GetCompoundAmount(Compound.Glucose) / conversion;
        AssertThat(taken).IsGreater(0.0);
        AssertThat(member.Get<CompoundAbsorber>().ParticleContact.HasValue).IsTrue();
        AssertThat(leader.Get<CompoundAbsorber>().ParticleContact.HasValue).IsFalse();
        AssertThat(first.GetCompoundAmount(Compound.Glucose)).IsEqual(0.0f);

        leader.Get<WorldPosition>().Position = position;
        sample.Feed(0.1f);
        AssertThat(first.GetCompoundAmount(Compound.Glucose) / conversion).IsEqualApprox(taken, 1e-8);
        AssertThat(second.GetCompoundAmount(Compound.Glucose) / conversion).IsEqualApprox(2 * taken, 1e-8);

        sample.Feed(10);
        sample.Feed(10);
        double total = (first.GetCompoundAmount(Compound.Glucose) + second.GetCompoundAmount(Compound.Glucose)) /
            conversion;
        AssertThat(total).IsEqualApprox(0.65 * mass, 1e-8);
        AssertThat(sample.Units()).IsEqualApprox(0.35 * mass, 1e-8);
        if (suspended)
        {
            AssertThat(sample.Units(POM)).IsEqual(0.0);
        }
        else
        {
            AssertThat(digestion.Fraction(tile, ParticulateOrganics.MaxLobes)).IsEqual(0.0);
        }
    }

    [TestCase]
    public void ElongatedCellMustTouchWithItsMembraneAndStopsWhenFull()
    {
        using var sample = new Sample();
        var field = new ParticulateOrganics(101, 400);
        var tile = new Vector2I(-1, 0);
        var digestion = sample.Clouds.Organics.Digestion;
        digestion.Cloud = null;
        digestion.AddTile(field, tile, new ParticulateOrganics.Portion(null, 1, 0.1, 0), null);
        var random = new Xoshiro.PRNG32.XoShiRo128starstar(field.FragmentKey(tile));
        var fragment = ParticulateOrganics.NextFragment(random);
        var position = new Vector3(-21, 0, 21) + fragment.Offset;
        var cell = sample.AddCell(5, 5);
        var bag = cell.Get<CompoundStorage>().Compounds;
        bag.AddCompound(Compound.Glucose, 9.9995f);
        double space = bag.GetFreeSpaceForCompound(Compound.Glucose);
        var type = SimulationParameters.Instance.GetMembrane("single");
        using var data = new MembranePointData(ArrayPool<Vector2>.Shared.Rent(1), 0, type,
            [new Vector2(-1, -5), new Vector2(-1, 5), new Vector2(1, 5), new Vector2(1, -5)], isBacteria: true);
        var membrane = new Membrane { MembraneData = data };
        try
        {
            cell.Add(new CellProperties { CreatedMembrane = membrane, IsBacteria = true });
            ref var pose = ref cell.Get<WorldPosition>();
            pose.Position = position + Vector3.Right * (fragment.Radius + 3 * Constants.BACTERIA_CELL_SCALE);
            sample.Feed(1);
            AssertThat(sample.Units()).IsEqual(0.0);
            pose.Rotation = new Quaternion(Vector3.Up, MathF.PI * 0.5f);
            sample.Feed(1);
            var contact = cell.Get<CompoundAbsorber>().ParticleContact;
            AssertThat(contact.HasValue).IsTrue();
            AssertThat(contact!.Value.X).IsEqualApprox(0.0f, 0.0001f);
            AssertThat(contact.Value.Y).IsEqualApprox(-3 - fragment.Radius / Constants.BACTERIA_CELL_SCALE, 0.0001f);
            sample.Feed(1);
            AssertThat(cell.Get<CompoundAbsorber>().ParticleContact.HasValue).IsFalse();
            AssertThat(bag.GetCompoundAmount(Compound.Glucose)).IsEqual(10.0f);
            double gross = space / (DissolvedOrganics.GlucosePerUnit * 0.65);
            AssertThat(sample.Units()).IsEqualApprox(gross * 0.35, 1e-8);
            AssertThat(digestion.Fraction(tile, ParticulateOrganics.MaxLobes)).IsEqualApprox(1 - gross / 0.1, 1e-8);
        }
        finally
        {
            membrane.Free();
        }
    }

    [TestCase]
    public void RealSnowContactDebitsOnlyTheRemainingRecipeAndSharesTransportWithDom()
    {
        using var sample = new Sample();
        using var world = PhysicalWorld.Create();
        using var shape = PhysicsShape.CreateCylinder(0.5f, 0.65f);
        var cell = sample.AddCell(5, 5);
        var bag = cell.Get<CompoundStorage>().Compounds;
        cell.Get<BioProcesses>().ATPProductionSpeedModifier = -1;
        var food = new CompoundBag(1);
        food.AddCompound(Compound.Glucose, 0.1f, true);
        food.AddCompound(Compound.Ammonia, 0.04f, true);
        var position = Vector3.Right * 1.2f;
        var snow = sample.Entities.Create(new WorldPosition(position), new CompoundStorage { Compounds = food },
            default(CompoundVenter), default(MicrobeShaderParameters), default(Engulfable));
        var body = world.CreateMovingBodyWithAxisLock(shape, Vector3.Zero, Quaternion.Identity, Vector3.Up, true);
        var chunk = world.CreateStaticBody(shape, position, Quaternion.Identity);
        try
        {
            body.SetEntityReference(cell);
            chunk.SetEntityReference(snow);
            var contacts = new CollisionManagement { RecordingBody = body };
            contacts.ActiveCollisions = world.BodyStartCollisionRecording(body, 8,
                out contacts.ActiveCollisionCountPtr);
            cell.Add(contacts);
            cell.Add(new MicrobePhysicsExtraData { MicrobeShapesCount = 1 });
            world.ProcessPhysics(1.0f / 60);
            AssertThat(contacts.GetActiveCollisions(out _)).IsGreater(0);
            sample.Feed(1);
            snow.Get<CompoundVenter>().IsMarineSnow = true;
            snow.Get<CompoundVenter>().VentingPrevented = true;
            sample.Feed(1);
            AssertThat(food.GetCompoundAmount(Compound.Glucose)).IsEqual(0.1f);

            snow.Get<CompoundVenter>().VentingPrevented = false;
            sample.Clouds.AddCloud(DOM, 1000000, Vector3.Zero);
            sample.Tick();
            double limit = DissolvedOrganics.MaximumRate(5, 1) * 0.1;
            double remaining = food.GetCompoundAmount(Compound.Glucose) / 0.1;
            AssertThat(remaining).IsLess(1.0);
            AssertThat((double)food.GetCompoundAmount(Compound.Ammonia)).IsEqualApprox(0.04 * remaining, 1e-7);
            AssertThat((double)snow.Get<MicrobeShaderParameters>().DissolveValue).IsEqualApprox(1 - remaining, 1e-7);
            AssertThat(bag.GetCompoundAmount(Compound.Glucose) / DissolvedOrganics.GlucosePerUnit)
                .IsEqualApprox(limit, 1e-8);
            AssertThat(cell.Get<CompoundAbsorber>().ParticleImport).IsEqualApprox(limit * 0.5, 1e-8);
            AssertThat(cell.Get<CompoundAbsorber>().ParticleContact.HasValue).IsTrue();
            AssertThat(cell.Get<CompoundAbsorber>().DissolvedUptakeRate)
                .IsEqualApprox((float)(limit * 0.5 / 0.1), 1e-7f);

            sample.Clouds.EmptyAllClouds();
            bag.ClearCompounds();
            sample.Feed(100);
            AssertThat(food.GetCompoundAmount(Compound.Glucose)).IsEqual(0.0f);
            AssertThat(food.GetCompoundAmount(Compound.Ammonia)).IsEqual(0.0f);
            AssertThat(snow.Get<MicrobeShaderParameters>().DissolveValue).IsEqual(1.0f);
            AssertThat((double)bag.GetCompoundAmount(Compound.Glucose)).IsEqualApprox(0.065 * remaining, 1e-7);
            AssertThat(sample.Units() * DissolvedOrganics.GlucosePerUnit).IsEqualApprox(0.035 * remaining, 1e-7);
        }
        finally
        {
            world.DestroyBody(chunk);
            world.DestroyBody(body);
        }
    }

    [TestCase]
    public void AccessibleConcentrationSetsTheImportRateInCarbonUnits()
    {
        double maximum = DissolvedOrganics.MaximumRate(5, 1);
        double units = maximum * DissolvedOrganics.Saturation(60) * DissolvedOrganics.GlucosePerUnit;
        var glucose = SimulationParameters.GetCompound(Compound.Glucose).Physical;
        AssertThat(glucose.ToAttomoles(units)).IsEqualApprox(1.2, 1e-8);
        AssertThat(DissolvedOrganics.Saturation(0)).IsEqual(0.0);
        AssertThat(DissolvedOrganics.MaximumRate(10, 1)).IsGreater(maximum).IsLess(2 * maximum);
        AssertThat(DissolvedOrganics.MaximumRate(5, 0.5)).IsEqualApprox(maximum / 2, 1e-10);
    }

    [TestCase]
    public void CompetitorsCannotOverdrawOrFeedBeyondGlucoseSpace()
    {
        using var sample = new Sample();
        var position = Vector3.Zero;
        sample.Clouds.AddCloud(DOM, 400, position);
        var water = sample.Clouds.Organics;
        double opening = sample.Units();
        float capacity = (float)(opening / 8);
        var bags = Enumerable.Range(0, 64).Select(_ => new CompoundBag(capacity)).ToArray();
        foreach (var bag in bags)
            bag.SetUseful(Compound.Glucose);

        AssertThat(water.Import(position, 0, 1, bags[0], 1)).IsEqual(0.0f);
        AssertThat(water.Import(position, 5, 0, bags[0], 1)).IsEqual(0.0f);
        var withdrawals = new float[bags.Length];
        Parallel.For(0, bags.Length, i => withdrawals[i] = water.Import(position, 5, 1, bags[i], 300));
        AssertThat(bags.Max(b => b.GetCompoundAmount(Compound.Glucose))).IsEqual(capacity);
        AssertThat(Math.Abs(withdrawals.Sum() / opening - 1)).IsLess(0.00001);
        double total = bags.Sum(b => b.GetCompoundAmount(Compound.Glucose));
        AssertThat(Math.Abs(total / opening - MicrobeSpecies.StructuralGlucose(1))).IsLess(0.00001);
        AssertThat(sample.Units()).IsEqual(0.0);
    }

    [TestCase]
    public void DissolvedUptakeRateTracksActualImportWithoutAbsorptionStatistics()
    {
        using var sample = new Sample();
        sample.Start(CreatePatch(120, 0), 1);
        sample.Clouds.EmptyAllClouds();
        var cell = sample.AddCell(5);
        cell.Get<BioProcesses>().ATPProductionSpeedModifier = -1;
        ref var absorber = ref cell.Get<CompoundAbsorber>();
        absorber.TotalAbsorbedCompounds = null;
        var bag = cell.Get<CompoundStorage>().Compounds;

        sample.Tick(0.025f);
        float background = absorber.DissolvedUptakeRate;
        AssertThat(background).IsGreater(0.0f);
        double stored = bag.GetCompoundAmount(Compound.Glucose);
        AssertThat(stored / DissolvedOrganics.GlucosePerUnit).IsEqualApprox(background * 0.025, 1e-8);

        sample.Clouds.AddCloud(DOM, 100000, Vector3.Zero);
        sample.Tick();
        AssertThat(absorber.DissolvedUptakeRate).IsGreater(background);
        double gain = bag.GetCompoundAmount(Compound.Glucose) - stored;
        AssertThat(gain / DissolvedOrganics.GlucosePerUnit).IsEqualApprox(absorber.DissolvedUptakeRate * 0.1, 1e-8);

        cell.Get<Health>().Dead = true;
        sample.Tick();
        AssertThat(absorber.DissolvedUptakeRate).IsEqual(0.0f);
    }

    [TestCase]
    public void OnlyLiveCarriersStoreDomAndOrdinaryGlycolysisPaysOutLater()
    {
        using var sample = new Sample();
        var cell = sample.AddCell(0);
        var bag = cell.Get<CompoundStorage>().Compounds;
        var species = cell.Get<MicrobeSpeciesMember>().Species;
        var clouds = sample.Clouds;
        clouds.AddCloud(DOM, 100000, Vector3.Zero);
        sample.Tick();
        AssertThat(bag.GetCompoundAmount(Compound.ATP)).IsEqual(0.0f);
        species.Morphology = species.Morphology with { OrganicShare = 10 };
        species.IsBacteria = false;
        sample.Tick();
        species.IsBacteria = true;
        cell.Get<Health>().Dead = true;
        sample.Tick();
        cell.Get<Health>().Dead = false;
        AssertThat(clouds.AmountAvailable(DOM, Vector3.Zero, 1)).IsEqual(100000.0f);
        cell.Get<BioProcesses>().ATPProductionSpeedModifier = -1;
        double before = sample.Units();
        sample.Tick();
        float stored = bag.GetCompoundAmount(Compound.Glucose);
        AssertThat(stored).IsGreater(0.0f);
        AssertThat(bag.GetCompoundAmount(Compound.ATP)).IsEqual(0.0f);
        AssertThat(bag.GetCompoundAmount(DOM)).IsEqual(0.0f);
        double taken = before - sample.Units();
        AssertThat(cell.Get<CompoundAbsorber>().TotalAbsorbedCompounds![DOM]).IsEqualApprox((float)taken, 1e-7f);
        AssertThat((double)stored).IsEqualApprox(MicrobeSpecies.StructuralGlucose(taken), 1e-7);

        clouds.EmptyAllClouds();
        cell.Get<BioProcesses>().ATPProductionSpeedModifier = 0;
        sample.Tick();
        AssertThat(cell.Get<CompoundAbsorber>().DissolvedUptakeRate).IsEqual(0.0f);
        double burned = stored - bag.GetCompoundAmount(Compound.Glucose);
        AssertThat(burned).IsGreater(0.0);
        double expected = 2 * SimulationParameters.GetCompound(Compound.Glucose).Physical.ToAttomoles(burned);
        AssertThat((double)bag.GetCompoundAmount(Compound.ATP)).IsEqualApprox(expected, 1e-5);
    }

    [TestCase]
    public void BothCloudsFillTheSameReserveWithoutBypassingCatabolism()
    {
        using var sample = new Sample();
        var cell = sample.AddCell(5);
        var bag = cell.Get<CompoundStorage>().Compounds;
        cell.Get<BioProcesses>().ATPProductionSpeedModifier = -1;
        bag.AddCompound(Compound.ATP, 10);
        sample.Clouds.AddCloud(Compound.Glucose, 10000, Vector3.Zero);
        sample.Clouds.AddCloud(DOM, 10000, Vector3.Zero);
        sample.Tick();
        var totals = cell.Get<CompoundAbsorber>().TotalAbsorbedCompounds!;
        AssertThat(totals[Compound.Glucose]).IsGreater(0.0f);
        AssertThat(totals[DOM]).IsGreater(0.0f);
        AssertThat(cell.Get<CompoundAbsorber>().DissolvedUptakeRate).IsEqualApprox(totals[DOM] / 0.1f, 1e-7f);
        double expected = totals[Compound.Glucose] + MicrobeSpecies.StructuralGlucose(totals[DOM]);
        AssertThat((double)bag.GetCompoundAmount(Compound.Glucose)).IsEqualApprox(expected, 1e-6);
        AssertThat(bag.GetCompoundAmount(Compound.ATP)).IsEqualApprox(9.995f, 1e-5f);

        bag.AddCompound(Compound.Glucose, 10);
        double before = sample.Units();
        sample.Tick();
        AssertThat(sample.Units()).IsEqual(before);
        AssertThat(cell.Get<CompoundAbsorber>().DissolvedUptakeRate).IsEqual(0.0f);
        cell.Get<BioProcesses>().ATPProductionSpeedModifier = 0;
        bag.TakeCompound(Compound.ATP, 10);
        sample.Tick();
        AssertThat(bag.GetCompoundAmount(Compound.ATP)).IsEqualApprox(0.24f, 1e-5f);
    }

    [TestCase]
    public void ReloadRestoresDepletionAndPendingReleasesWithoutReseeding()
    {
        using var sample = new Sample();
        var patch = CreatePatch(120, 200);
        sample.Start(patch, 3);
        sample.Advance(5);
        var position = sample.Clouds.FindCompoundNearPoint(Vector3.Zero, DOM, 150, 20)!.Value;
        var bag = new CompoundBag(1);
        bag.SetUseful(Compound.Glucose);
        AssertThat(sample.Clouds.Organics.Import(position, 15, 1, bag, 1)).IsGreater(0.0f);
        double before = sample.Units();
        using var loaded = new Sample(sample.Clouds);
        loaded.Start(patch, 3);
        AssertThat(loaded.Units()).IsEqual(before);
        sample.Advance(120);
        loaded.Advance(120);
        AssertThat(loaded.Units()).IsGreater(before);
        AssertThat(loaded.Units()).IsEqual(sample.Units());
        AssertThat(loaded.Units(POM)).IsEqual(sample.Units(POM));
    }

    [TestCase]
    public void VersionSevenKeepsPaidTilesAndPendingDoseUntilTheNextGeneration()
    {
        using var sample = new Sample();
        var patch = CreatePatch(120, 400);
        var organics = sample.Clouds.Organics;
        var manager = new ThriveArchiveManager();
        using var data = new MemoryStream();
        using var writer = new SArchiveMemoryWriter(data, manager, false);
        manager.OnStartNewWrite(writer);
        var archive = (ISArchiveWriter)writer;
        archive.Write(WorldSeed.Derive(ParticulateOrganics.For(patch).Seed, WorldSeed.Domain.DissolvedOrganics, 1));
        archive.Write(49);
        for (int z = -3; z <= 3; ++z)
        {
            for (int x = -3; x <= 3; ++x)
                archive.Write(new Vector2I(x, z));
        }

        archive.Write(1);
        archive.Write(Vector3.Zero);
        archive.Write(10.0f);
        archive.Write(0.0f);
        archive.Write(2.0f);
        organics.Digestion.Write(archive);
        archive.Write(true);
        manager.OnFinishWrite(writer);
        data.Position = 0;
        using var reader = new SArchiveMemoryReader(data, manager);
        manager.OnStartNewRead(reader);
        organics.Read(reader, 7);
        manager.OnFinishRead(reader);
        sample.Start(patch, 1);
        AssertThat(organics.BackgroundAt(Vector3.Zero, DOM)).IsEqual(0.0);
        AssertThat(sample.Units()).IsEqual(0.0);
        AssertThat(sample.Units(POM)).IsEqual(0.0);

        using var loaded = new Sample(sample.Clouds);
        loaded.Start(patch, 1);
        loaded.Advance(3);
        AssertThat(loaded.Units()).IsEqualApprox(10 * DissolvedOrganics.SampleVolume, 1e-7);
        loaded.Advance(200);
        AssertThat(loaded.Units()).IsEqualApprox(10 * DissolvedOrganics.SampleVolume, 1e-7);
        AssertThat(loaded.Clouds.Organics.BackgroundAt(Vector3.Zero, POM)).IsEqual(0.0);
        loaded.Start(patch, 2);
        AssertThat(loaded.Clouds.Organics.BackgroundAt(Vector3.Zero, POM)).IsGreater(0.0);
    }

    [TestCase]
    public void LegacyCloudChannelsRetainTheirContents()
    {
        using var sample = new Sample();
        sample.Clouds.AddCloud(Compound.Glucose, 110, Vector3.Zero);
        sample.Clouds.AddCloud(Compound.Iron, 270, Vector3.Zero);
        foreach (var plane in sample.Clouds.GetChildren().Cast<CompoundCloudPlane>())
        {
            for (int i = 0; i < plane.Compounds.Length; ++i)
            {
                if (plane.Compounds[i] is DOM or POM)
                    plane.Compounds[i] = Compound.Invalid;
            }
        }

        using var loaded = new Sample(sample.Clouds, true);
        AssertThat(loaded.Clouds.AmountAvailable(Compound.Glucose, Vector3.Zero, 1)).IsEqual(110.0f);
        AssertThat(loaded.Clouds.AmountAvailable(Compound.Iron, Vector3.Zero, 1)).IsEqual(270.0f);
        AssertThat(loaded.Clouds.AddCloud(DOM, 100, Vector3.Zero)).IsTrue();
        AssertThat(loaded.Clouds.AddCloud(POM, 80, Vector3.Zero)).IsTrue();
        AssertThat(loaded.Clouds.AmountAvailable(POM, Vector3.Zero, 1)).IsEqual(80.0f);
        AssertThat(loaded.Clouds.AmountAvailable(DOM, Vector3.Zero, 1)).IsEqual(100.0f);
    }

    private static MicrobeSpecies CreateDonor(uint id)
    {
        return new MicrobeSpecies(id, "Sample", "rod")
        {
            IsBacteria = true,
            MembraneType = SimulationParameters.Instance.GetMembrane("single"),
            Morphology = new MorphologySettings(52, 12, 0, 50),
        };
    }

    private static Patch CreatePatch(double dissolved, double particles, string biome = "mesopelagic",
        BiomeType type = BiomeType.Mesopelagic)
    {
        var template = SimulationParameters.Instance.GetBiome(biome);
        var patch = new Patch(new LocalizedString("Sample"), 1, template, type,
            new PatchSnapshot((BiomeConditions)template.Conditions.Clone(), template.Background), 101);
        patch.CurrentSnapshot.OrganicMatter = new OrganicReservoir.Stock(dissolved, particles);
        return patch;
    }

    private sealed class Sample : IDisposable
    {
        private readonly Arch.Core.World world = ThriveWorld.Create();
        private readonly FluidCurrentsSystem currents;
        private readonly CompoundAbsorptionSystem absorption;
        private readonly ProcessSystem processes;
        private readonly VentWalls walls = new();

        public Sample(CompoundCloudSystem? source = null, bool legacy = false)
        {
            currents = new FluidCurrentsSystem(world, 0);
            Clouds._Ready();
            if (source != null)
                Load(source, legacy);
            Clouds.Init(currents);
            foreach (var plane in Clouds.GetChildren().Cast<CompoundCloudPlane>())
                plane._Ready();
            absorption = new CompoundAbsorptionSystem(Clouds, world);
            processes = new ProcessSystem(world, Clouds);
            processes.SetBiome(SimulationParameters.Instance.GetBiome("mesopelagic").Conditions);
        }

        public CompoundCloudSystem Clouds { get; } = new();

        public FluidCurrentsSystem Currents => currents;

        public Arch.Core.World Entities => world;

        public Arch.Core.Entity AddCell(int share, int hydrolases = 0)
        {
            var bag = new CompoundBag(10);
            bag.SetUseful(Compound.ATP);
            bag.SetUseful(Compound.Glucose);
            var species = new MicrobeSpecies(1, "Test", "carrier")
            {
                IsBacteria = true,
                Morphology = new MorphologySettings(0, 0, 0, OrganicShare: share, HydrolaseShare: hydrolases),
            };
            var process = SimulationParameters.Instance.GetBioProcess("glycolysis_cytoplasm");
            return world.Create(new CompoundStorage { Compounds = bag }, new WorldPosition(Vector3.Zero),
                new BioProcesses { ActiveProcesses = [new TweakedProcess(process)] },
                new Health { CurrentHealth = 1 }, new MicrobeSpeciesMember { Species = species },
                new CompoundAbsorber
                {
                    AbsorbRadius = 1,
                    AbsorptionRate = 1,
                    OnlyAbsorbUseful = true,
                    TotalAbsorbedCompounds = new Dictionary<Compound, float>(),
                });
        }

        public void Start(Patch patch, int generation)
        {
            Clouds.Organics.SetPatch(patch, generation);
            Advance(0);
        }

        public void Advance(float delta, Vector3 position = default)
        {
            Clouds.Organics.Update(Clouds, position, walls, delta, null);
        }

        public double Units(Compound compound = DOM)
        {
            var plane = Clouds.GetChildren().Cast<CompoundCloudPlane>().Single(c => c.HandlesCompound(compound));
            int channel = Array.IndexOf(plane.Compounds, compound);
            return plane.Density.Sum(d => (double)d[channel]) * Clouds.Resolution * Clouds.Resolution *
                DissolvedOrganics.SampleVolume / 1600;
        }

        public void Draw(OrganicGraveyards residents, Vector3 camera)
        {
            residents.Update(camera, currents, walls, false, 1);
        }

        public void Feed(float delta)
        {
            Clouds.Organics.Digestion.Feed(world, Clouds, delta);
            Clouds.Organics.Digestion.Release(Clouds);
        }

        public void Tick(float delta = 0.1f)
        {
            Clouds.Organics.Digestion.Feed(world, Clouds, delta);
            absorption.Update(delta);
            processes.BeforeUpdate(delta);
            processes.Update(delta);
            processes.AfterUpdate(delta);
            Clouds.Organics.Digestion.Release(Clouds);
        }

        public void Dispose()
        {
            processes.Dispose();
            absorption.Dispose();
            currents.Dispose();
            Clouds.Free();
            world.Dispose();
        }

        private void Load(CompoundCloudSystem source, bool legacy)
        {
            var manager = new ThriveArchiveManager();
            using var data = new MemoryStream();
            using var writer = new SArchiveMemoryWriter(data, manager, false);
            manager.OnStartNewWrite(writer);
            if (legacy)
            {
                var planes = source.GetChildren().Cast<CompoundCloudPlane>().ToList();
                writer.Write(planes.Count);
                ((ISArchiveWriter)writer).Write(Vector3.Zero);
                writer.Write(0.0);
                ((ISArchiveWriter)writer).WriteObject(planes);
            }
            else
            {
                source.WritePropertiesToArchive(writer);
            }

            manager.OnFinishWrite(writer);
            data.Position = 0;
            using var reader = new SArchiveMemoryReader(data, manager);
            manager.OnStartNewRead(reader);
            Clouds.ReadPropertiesFromArchive(reader, legacy ? (ushort)1 : source.CurrentArchiveVersion);
            manager.OnFinishRead(reader);
        }
    }
}
