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
            patch.CurrentSnapshot.OrganicMatter = new OrganicReservoir.Stock(120, particles);
            sample.Start(patch, particles + 2);
            double initial = sample.Units();
            sample.Advance(40);
            double released = sample.Units();
            AssertThat(initial).IsLess(released);

            // Seven samples per axis, half the opening concentration in the actual tile volume.
            double volume = 42 * 42 * MicrobeSpawner.MicrolitresPerArea;
            AssertThat(Math.Abs(released - 49 * 60 * volume)).IsLess(0.00001);
            AssertThat(clouds.AmountAvailable(Compound.Glucose, Vector3.Zero, 1)).IsEqual(100.0f);
            AssertThat(patch.CurrentSnapshot.OrganicMatter.Dissolved).IsEqual(120.0);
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
        var particles = ParticulateOrganics.For(patch);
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
        Open(sample, 1);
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
        Open(loaded, 2);
        AssertThat(chunks.Count).IsEqual(expected.Count);
        AssertThat(patch.CurrentSnapshot.OrganicMatter == opening).IsTrue();

        void Open(Sample water, int generation)
        {
            water.Clouds.Organics.SetPatch(patch, generation);
            water.Clouds.Organics.Update(water.Clouds, Vector3.Zero, new VentWalls(), 0, spawns);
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
        double expected = totals[Compound.Glucose] + MicrobeSpecies.StructuralGlucose(totals[DOM]);
        AssertThat((double)bag.GetCompoundAmount(Compound.Glucose)).IsEqualApprox(expected, 1e-6);
        AssertThat(bag.GetCompoundAmount(Compound.ATP)).IsEqualApprox(9.995f, 1e-5f);

        bag.AddCompound(Compound.Glucose, 10);
        double before = sample.Units();
        sample.Tick();
        AssertThat(sample.Units()).IsEqual(before);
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
        var position = sample.Clouds.FindCompoundNearPoint(Vector3.Zero, DOM, 100, 20)!.Value;
        var bag = new CompoundBag(1);
        bag.SetUseful(Compound.Glucose);
        AssertThat(sample.Clouds.Organics.Import(position, 15, 1, bag, 1)).IsGreater(0.0f);
        double before = sample.Units();
        using var loaded = new Sample(sample.Clouds);
        loaded.Start(patch, 3);
        AssertThat(loaded.Units()).IsEqual(before);
        sample.Advance(40);
        loaded.Advance(40);
        AssertThat(loaded.Units()).IsGreater(before);
        AssertThat(loaded.Units()).IsEqual(sample.Units());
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

    private static Patch CreatePatch(double dissolved, double particles)
    {
        var template = SimulationParameters.Instance.GetBiome("mesopelagic");
        var patch = new Patch(new LocalizedString("Sample"), 1, template, BiomeType.Mesopelagic,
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

        public void Tick()
        {
            Clouds.Organics.Digestion.Feed(world, Clouds, 0.1f);
            absorption.Update(0.1f);
            processes.BeforeUpdate(0.1f);
            processes.Update(0.1f);
            processes.AfterUpdate(0.1f);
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
