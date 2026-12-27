using System;
using System.Collections.Generic;
using System.IO;
using Arch.Core;
using Arch.Core.Extensions;
using Components;
using GdUnit4;
using Godot;
using Saving.Serializers;
using SharedBase.Archive;
using Systems;
using Test.Utils;
using Xoshiro.PRNG64;
using static GdUnit4.Assertions;

/// <summary>
///   Checks water sampling, including the distinction between a single loose cell and an intact colony.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class DensitySpawningTests
{
    [TestCase]
    public void GameplayAbundanceIncludesPlayerSpeciesAndFractionalGroups()
    {
        var game = new GameWorld(new WorldGenerationSettings { Seed = 101 });
        var patch = game.Map.CurrentPatch!;
        var player = (MicrobeSpecies)game.PlayerSpecies;
        patch.UpdateSpeciesGameplayPopulation(player, 500);
        double sectors = MicrobeSpawner.ReferenceArea / Math.Pow(Constants.SPAWN_SECTOR_SIZE, 2);
        AssertThat(Math.Abs(MicrobeSpawner.ExpectedGroups(patch, player) * sectors - 5)).IsLess(0.00001);

        var wild = game.NewMicrobeSpecies("Test", "chain");
        GameWorld.SetInitialSpeciesProperties(wild, new(), new());
        wild.ColonySize = 17;
        patch.AddSpecies(wild, 0.06);
        double groups = MicrobeSpawner.ExpectedGroups(patch, wild) * sectors;
        AssertThat(Math.Abs(groups * 17 - 0.0006)).IsLess(0.00000001);

        patch.UpdateSpeciesGameplayPopulation(player, 0);
        AssertThat(MicrobeSpawner.ExpectedGroups(patch, player)).IsEqual(0.0f);
    }

    [TestCase(1, 1)]
    [TestCase(500, 1)]
    [TestCase(500, 5)]
    [TestCase(500, 10)]
    public void IndependentSpeciesGiveTheSameMeanAcrossWaterSamples(int density, int species)
    {
        var random = new XoShiRo256starstar(123);
        const int samples = 200000;
        int total = 0;
        double mean = density * MicrobeSpawner.SectorVolume / species;
        for (int i = 0; i < samples; ++i)
        {
            for (int j = 0; j < species; ++j)
                total += MicrobeSpawner.SampleGroups(mean, random, 100);
        }

        double expected = density * MicrobeSpawner.SectorVolume * samples;
        AssertThat(Math.Abs(total - expected)).IsLess(5 * Math.Sqrt(expected));
        AssertThat(MicrobeSpawner.SampleGroups(1e8, random, 3)).IsEqual(3);
        AssertThat(MicrobeSpawner.SampleGroups(0, random, 100)).IsEqual(0);
    }

    [TestCase(1)]
    [TestCase(5)]
    public void InitialFieldIncludesNearbyWaterAndWaitingCannotMultiplyIt(int members)
    {
        using var world = new TestWorldSimulation();
        var environment = new DummyMicrobeSpawnEnvironment();
        var species = new MicrobeSpecies(2, "Test", "residents");
        GameWorld.SetInitialSpeciesProperties(species, new(), new());
        species.ColonySize = members;
        using var system = new SpawnSystem(world, world.EntitySystem, (point, _) => point.X < 0,
            new XoShiRo256starstar(101));
        var resident = new MicrobeSpawner(species, environment);
        system.AddSpawnType(resident, 2, Constants.MICROBE_SPAWN_RADIUS);
        var query = new QueryDescription().WithAll<Spawned, WorldPosition>();
        var cells = new List<Entity>();

        void Sample()
        {
            system.Update(1);
            world.ProcessAll(1);

            // Give both the spawn queue and the per-frame despawn limit time to drain.
            for (int i = 0; i < 100; ++i)
            {
                system.Update(0.05f);
                world.ProcessAll(0.05f);
            }

            cells.Clear();
            world.EntitySystem.Query(query, cells.Add);
        }

        Sample();
        int initial = cells.Count;
        AssertThat(initial).IsGreater(0);
        bool visible = false;
        foreach (var cell in cells)
        {
            var position = cell.Get<WorldPosition>().Position;
            AssertThat(position.X >= 0).IsTrue();
            visible |= position.Length() < 80;
            if (members > 1)
                AssertThat(cell.Get<DelayedMicrobeColony>().GrowAdditionalMembers).IsEqual(members - 1);
        }

        AssertThat(visible).IsTrue();
        for (int i = 0; i < 10; ++i)
        {
            Sample();
            AssertThat(cells.Count).IsEqual(initial);
        }

        // A new generation can sample these coordinates again, but no old resident can participate.
        var previous = cells.ToArray();
        system.DespawnAll();
        Sample();
        AssertThat(cells.Count).IsGreater(0);
        foreach (var former in previous)
            AssertThat(former.IsAlive()).IsFalse();

        system.ReportPlayerPosition(new Vector3(1200, 0, 0));
        Sample();
        AssertThat(cells.Count).IsGreater(0);
        foreach (var cell in cells)
            AssertThat(cell.Get<WorldPosition>().Position.X).IsGreater(800.0f);
    }

    [TestCase]
    public void CancellingTheFirstCellDoesNotBypassTheNextClearanceCheck()
    {
        var species = new MicrobeSpecies(2, "Test", "swarm");
        GameWorld.SetInitialSpeciesProperties(species, new(), new());
        var spawner = new MicrobeSpawner(species, new DummyMicrobeSpawnEnvironment());
        using var world = new TestWorldSimulation();
        var system = new DummySpawnSystem();
        using var first = spawner.Spawn(world, Vector3.Zero, system);
        using var second = spawner.Spawn(world, Vector3.Right, system);
        using var swarm = new CombinedSpawnQueue(first, second);
        swarm.CheckIsSpawningStillPossible(Vector3.Zero);
        AssertThat(swarm.Ended).IsTrue();
    }

    [TestCase]
    public void WildCellsVaryWithoutChangingTheCladeOrEngulfSize()
    {
        using var world = new MicrobeWorldSimulation();
        world.ResolveNodeReferences();
        var environment = new DummyMicrobeSpawnEnvironment();
        environment.WorldSettings.Seed = 101;
        var species = new MicrobeSpecies(2, "Test", "resident");
        GameWorld.SetInitialSpeciesProperties(species, new(), new());
        var shape = new MorphologySettings(45, 12, 0);
        species.Morphology = shape;
        species.OnEdited();
        var colour = species.Colour;

        SpawnHelpers.SpawnMicrobe(world, environment, species, Vector3.Zero, false, GameteType.All);
        for (int i = 0; i < 64; ++i)
            SpawnHelpers.SpawnMicrobe(world, environment, species, Vector3.Right * i, true, GameteType.All);

        world.ProcessDelaySpawnedEntitiesImmediately();
        var cells = new List<Entity>();
        world.EntitySystem.Query(new QueryDescription().WithAll<CellProperties>(), cells.Add);
        AssertThat(cells.Count).IsEqual(65);
        var player = cells.Find(cell => cell.Has<PlayerMarker>());
        AssertThat(player.Get<CellProperties>().AppearanceSample).IsEqual(0u);
        int variants = 0;
        int tints = 0;
        foreach (var entity in cells)
        {
            ref var cell = ref entity.Get<CellProperties>();
            AssertThat(cell.Morphology == shape).IsTrue();
            AssertThat(entity.Get<Engulfable>().BaseEngulfSize).IsEqual(player.Get<Engulfable>().BaseEngulfSize);
            AssertThat(entity.Get<CompoundAbsorber>().AbsorptionRate)
                .IsEqual(player.Get<CompoundAbsorber>().AbsorptionRate);
            AssertThat(entity.Get<SpatialInstance>().VisualScale).IsEqual(cell.GetVisualScale());
            AssertThat(entity.Get<ColourAnimation>().DefaultColour)
                .IsEqual(Membrane.MembraneTintFromSpeciesColour(cell.Colour));
            if (cell.AppearanceSample != 0)
                ++variants;
            if (cell.Colour != colour)
                ++tints;
        }

        AssertThat(variants).IsGreater(0);
        AssertThat(variants).IsLess(64);
        AssertThat(tints).IsGreater(0);
        AssertThat(tints).IsLess(variants);
        AssertThat(species.Colour).IsEqual(colour);
        AssertThat(species.Morphology == shape).IsTrue();

        // Parent cells refresh their clade definition before division, including any change in adhesion.
        var parent = cells.Find(cell => cell.Get<CellProperties>().Colour != colour);
        var original = parent.Get<CellProperties>();
        foreach (int members in new[] { 5, 1 })
        {
            species.ColonySize = members;
            ref var properties = ref parent.Get<CellProperties>();
            properties.ReApplyCellTypeProperties(in parent.Get<MicrobeEnvironmentalEffects>(), parent, species,
                species, species.CellTypeSpecializationBonus, world, new(), new());
            AssertThat(properties.Colour).IsEqual(original.Colour);
            var expected = Vector3.One * Constants.BACTERIA_CELL_SCALE;
            expected = expected.Lerp(original.GetVisualScale(), members > 1 ? 0.055f : 1);
            AssertThat(parent.Get<SpatialInstance>().VisualScale.IsEqualApprox(expected)).IsTrue();
        }
    }

    [TestCase]
    public void AppearanceRollsAreBoundedAndFollowTheLongAxis()
    {
        var species = new MicrobeSpecies(2, "Test", "rod");
        GameWorld.SetInitialSpeciesProperties(species, new(), new());
        var cell = new CellProperties(species) { Morphology = new MorphologySettings(80, 0, 0) };
        int variants = 0;
        for (uint roll = 0; roll < 256; ++roll)
        {
            cell.ApplyAppearanceSample(species, 0x7F7F7F00 | roll);
            if (cell.AppearanceSample != 0)
                ++variants;
        }

        AssertThat(variants).IsEqual(82);
        AssertThat(cell.GetVisualScale()).IsEqual(Vector3.One * Constants.BACTERIA_CELL_SCALE);
        AssertThat(cell.Colour).IsEqual(species.Colour);
        cell.ApplyAppearanceSample(species, 0x7FFF7F00);
        var vertical = cell.GetVisualScale() / Constants.BACTERIA_CELL_SCALE;
        AssertThat(vertical.Z / vertical.X).IsEqualApprox(1.30f, 0.00001f);
        AssertThat(vertical.Z * vertical.X).IsEqualApprox(1.35f * 1.35f, 0.00001f);
        AssertThat(cell.Colour.A).IsEqual(species.Colour.A);
        AssertThat(cell.Colour.H).IsEqualApprox(species.Colour.H + 12.0f / 360, 0.0001f);
        var nearRed = Color.FromHsv(0.998f, 0.6f, 0.9f);
        AssertThat(CellPropertiesHelpers.VariedColour(nearRed, cell.AppearanceSample).H)
            .IsEqualApprox(0.998f + 12.0f / 360 - 1, 0.0001f);

        cell.Morphology = new MorphologySettings(-80, 0, 0);
        AssertThat(cell.GetVisualScale().X / Constants.BACTERIA_CELL_SCALE).IsEqual(vertical.Z);
        species.ColonySize = 5;
        cell.ApplyAppearanceSample(species, 0x7FFF7F00);
        AssertThat(cell.GetVisualScale().X / Constants.BACTERIA_CELL_SCALE).IsLess(1.03f);

        species.ColonySize = 1;
        cell.ApplyAppearanceSample(species, 0xFF00FF00);
        var smallest = cell.GetVisualScale() / Constants.BACTERIA_CELL_SCALE;
        AssertThat(smallest.IsEqualApprox(Vector3.One * 0.65f)).IsTrue();
        AssertThat(cell.Colour.H).IsEqualApprox(species.Colour.H - 12.0f / 360, 0.0001f);
        nearRed = Color.FromHsv(0.002f, 0.6f, 0.9f);
        AssertThat(CellPropertiesHelpers.VariedColour(nearRed, cell.AppearanceSample).H)
            .IsEqualApprox(1 + 0.002f - 12.0f / 360, 0.0001f);
        cell.ApplyAppearanceSample(species, 0x00008000);
        AssertThat(cell.GetVisualScale().X / Constants.BACTERIA_CELL_SCALE).IsEqualApprox(0.90f, 0.00001f);
        cell.ApplyAppearanceSample(species, 0);
        AssertThat(cell.GetVisualScale().X / Constants.BACTERIA_CELL_SCALE).IsEqualApprox(1.10f, 0.00001f);
    }

    [TestCase]
    public void PilusContactWithAnotherSpeciesDoesNotDealDamage()
    {
        var root = new Node3D();
        ((SceneTree)Engine.GetMainLoop()).Root.AddChild(root);
        var clouds = new CompoundCloudSystem();
        root.AddChild(clouds);
        var environment = new DummyMicrobeSpawnEnvironment();
        environment.WorldSettings.Seed = 101;
        using var simulation = new MicrobeWorldSimulation { RunAI = false };
        simulation.Init(root, clouds, environment);
        try
        {
            simulation.InitForCurrentGame(GameProperties.StartNewMicrobeGame(environment.WorldSettings));
            simulation.SetSimulationBiome(environment.CurrentBiome);

            var carrier = SimulationCacheTestFixtures.CreateMicrobe(2, "carrier", "single", "cytoplasm", "pilus");
            var target = SimulationCacheTestFixtures.CreateMicrobe(3, "target", "single", "cytoplasm");
            var data = MembraneComputationHelpers.GetOrComputeMembraneShape([], carrier.MembraneType, true,
                carrier.Morphology);

            // Overlap the tip with the other cell while leaving the two membranes apart.
            var pose = data.PilusLayout(PilusUpgrades.Default).Span[0];
            var distance = data.GeneratedMesh.GetAabb().Size.Z * 0.5f + BacterialPilus.EditorReach * 0.6f;
            var position = (pose.Origin - pose.Basis.Z.Normalized() * distance) * Constants.BACTERIA_CELL_SCALE;
            SpawnHelpers.SpawnMicrobe(simulation, environment, carrier, Vector3.Zero, true, GameteType.All);
            SpawnHelpers.SpawnMicrobe(simulation, environment, target, position, true, GameteType.All);
            simulation.ProcessDelaySpawnedEntitiesImmediately();

            var cells = new List<Entity>();
            simulation.EntitySystem.Query(new QueryDescription().WithAll<CellProperties>(), cells.Add);
            var first = cells.Find(cell => cell.Get<SpeciesMember>().ID == carrier.ID);
            var second = cells.Find(cell => cell.Get<SpeciesMember>().ID == target.ID);
            foreach (var cell in cells)
            {
                cell.Get<WorldPosition>().Rotation = Quaternion.Identity;
                ref var properties = ref cell.Get<CellProperties>();
                properties.AppearanceSample = 0;
                cell.Get<SpatialInstance>().VisualScale = properties.GetVisualScale();
            }

            bool touched = false;
            for (int step = 0; step < 12 && !touched; ++step)
            {
                simulation.ProcessAll(0.05f);
                simulation.PhysicalWorld.WaitUntilPhysicsRunEnds();
                var count = first.Get<CollisionManagement>().GetActiveCollisions(out var contacts);
                for (int i = 0; i < count; ++i)
                {
                    ref var contact = ref contacts![i];
                    touched |= contact.SecondEntity == second &&
                        first.Get<MicrobePhysicsExtraData>().IsSubShapePilus(contact.FirstSubShapeData);
                }
            }

            AssertThat(touched).IsTrue();
            AssertThat(second.Get<Health>().Invulnerable).IsFalse();

            // Let the gameplay systems consume the recorded collision.
            simulation.ProcessAll(0.05f);
            AssertThat(second.Get<Health>().CurrentHealth).IsEqual(second.Get<Health>().MaxHealth);
        }
        finally
        {
            simulation.FreeNodeResources();
            root.Free();
        }
    }

    [TestCase]
    public void DistributedPilusContactsFollowFibresAndConserveMass()
    {
        using var simulation = new MicrobeWorldSimulation();
        simulation.ResolveNodeReferences();
        var species = SimulationCacheTestFixtures.CreateMicrobe(2, "pili", "single", "cytoplasm", "pilus");
        SpawnHelpers.SpawnMicrobe(simulation, new DummyMicrobeSpawnEnvironment(), species,
            Vector3.Zero, true, GameteType.All);
        simulation.ProcessDelaySpawnedEntitiesImmediately();
        var world = simulation.EntitySystem;
        var cells = new List<Entity>();
        world.Query(new QueryDescription().WithAll<CellProperties>(), cells.Add);
        var entity = cells[0];
        var data = MembraneComputationHelpers.GetOrComputeMembraneShape([], species.MembraneType, true,
            species.Morphology);
        var membrane = new Membrane { MembraneData = data };
        using var components = new OrganelleComponentFetchSystem(world);
        using var shapes = new MicrobePhysicsCreationAndSizeSystem(world);
        using var physics = PhysicalWorld.Create();
        var hits = new PhysicsRayWithUserData[16];
        var definition = species.Organelles[1].Definition;
        AssertThat(definition.TryGetGraphicsScene(null, out var scene, true)).IsTrue();
        var model = scene.LoadedScene.Instantiate<BacterialPilus>();
        try
        {
            ref var cell = ref entity.Get<CellProperties>();
            cell.CreatedMembrane = membrane;
            components.Update(0.01f);
            entity.Get<OrganelleContainer>().Organelles![1].ReportCreatedGraphics(model, scene);
            float referenceMass = 0;
            foreach (var settings in new[]
                {
                    PilusUpgrades.Default,
                    new PilusUpgrades(PilusArrangement.Bipolar, 8, 90),
                    new PilusUpgrades(PilusArrangement.Peritrichous, 10, 65, 20),
                })
            {
                model.Arrange(data, settings);
                foreach (uint sample in new uint[] { 255, 0x00FFFF00 })
                {
                    cell.ApplyAppearanceSample(species, sample);
                    cell.ShapeCreated = false;
                    shapes.Update(0.01f);
                    var shape = entity.Get<PhysicsShapeHolder>().Shape!;
                    var extra = entity.Get<MicrobePhysicsExtraData>();
                    AssertThat(extra.PilusCount).IsEqual(settings.Abundance);
                    AssertThat(extra.TotalShapeCount).IsEqual(1 + settings.Abundance);
                    if (referenceMass == 0)
                        referenceMass = shape.GetMass();

                    AssertThat(shape.GetMass() / referenceMass).IsEqualApprox(1.0f, 0.005f);
                    var body = physics.CreateStaticBody(shape, Vector3.Zero, Quaternion.Identity);
                    try
                    {
                        var scale = cell.GetVisualScale();
                        for (int i = 0; i < model.Attachments.Count; ++i)
                        {
                            // Probe the tip of this shaft, even if a neighbour overlaps it.
                            var pose = model.Attachments[i].Transform;
                            var tip = (pose.Origin - pose.Basis.Z.Normalized() * BacterialPilus.EditorReach) * scale;
                            var axis = (-pose.Basis.Z * scale).Normalized();
                            int count = physics.CastRayGetAllHits(tip + axis * 0.12f, -axis * 0.24f, hits);
                            bool found = false;
                            for (int j = 0; j < count; ++j)
                                found |= shape.GetSubShapeIndexFromData(hits[j].SubShapeData) == (uint)(1 + i);

                            AssertThat(found).OverrideFailureMessage($"{settings.Arrangement} {sample} tip {i}")
                                .IsTrue();

                            // There must be no invisible extension up to the former long tip.
                            count = physics.CastRayGetAllHits(tip + axis, -axis * 0.85f, hits);
                            for (int j = 0; j < count; ++j)
                            {
                                AssertThat(shape.GetSubShapeIndexFromData(hits[j].SubShapeData))
                                    .IsNotEqual((uint)(1 + i));
                            }
                        }
                    }
                    finally
                    {
                        physics.DestroyBody(body);
                    }
                }
            }
        }
        finally
        {
            model.Free();
            membrane.Free();
        }
    }

    [TestCase(35, true, BacterialForm.Rod)]
    [TestCase(-35, true, BacterialForm.Rod)]
    [TestCase(0, false, BacterialForm.Coccus)]
    [TestCase(0, true, BacterialForm.Pear)]
    [TestCase(0, true, BacterialForm.Disc)]
    [TestCase(0, true, BacterialForm.Triangle)]
    [TestCase(0, true, BacterialForm.Square)]
    [TestCase(0, true, BacterialForm.Horseshoe)]
    [TestCase(0, true, BacterialForm.Wave)]
    [TestCase(0, true, BacterialForm.Spiral)]
    [TestCase(0, true, BacterialForm.SingleStalk)]
    [TestCase(0, true, BacterialForm.TwinStalks)]
    [TestCase(0, true, BacterialForm.YFork)]
    [TestCase(0, true, BacterialForm.TFork)]
    [TestCase(0, true, BacterialForm.Star)]
    [TestCase(0, true, BacterialForm.Dendritic)]
    [TestCase(0, true, BacterialForm.Filament)]
    [TestCase(0, true, BacterialForm.Helix)]
    [TestCase(0, true, BacterialForm.Cube)]
    [TestCase(0, true, BacterialForm.Torus)]
    [TestCase(0, true, BacterialForm.Mobius)]
    public void CollisionHullMatchesBothRenderedAxesWithoutChangingUptakeOrMass(int elongation, bool bacteria,
        BacterialForm form)
    {
        using var simulation = new MicrobeWorldSimulation();
        simulation.ResolveNodeReferences();
        var species = new MicrobeSpecies(2, "Test", "outline");
        GameWorld.SetInitialSpeciesProperties(species, new(), new());
        species.IsBacteria = bacteria;
        species.Morphology = default(MorphologySettings).ChangeForm(form) with { Elongation = elongation };
        species.OnEdited();

        SpawnHelpers.SpawnMicrobe(simulation, new DummyMicrobeSpawnEnvironment(), species,
            Vector3.Zero, true, GameteType.All);
        simulation.ProcessDelaySpawnedEntitiesImmediately();
        var world = simulation.EntitySystem;
        var cells = new List<Entity>();
        world.Query(new QueryDescription().WithAll<CellProperties>(), cells.Add);
        var entity = cells[0];
        var data = MembraneComputationHelpers.GetOrComputeMembraneShape(species.Organelles.Organelles,
            species.MembraneType, bacteria, species.Morphology);
        var membrane = new Membrane { MembraneData = data };
        using var components = new OrganelleComponentFetchSystem(world);
        using var shapes = new MicrobePhysicsCreationAndSizeSystem(world);
        using var physics = PhysicalWorld.Create();
        var hits = new PhysicsRayWithUserData[4];
        try
        {
            ref var cell = ref entity.Get<CellProperties>();
            cell.CreatedMembrane = membrane;
            components.Update(0.01f);
            float referenceMass = 0;
            float referenceUptake = 0;
            PhysicsShape? original = null;
            foreach (uint sample in new uint[] { 255, 0x00FF7F00, 0x00FFFF00, 255 })
            {
                cell.ApplyAppearanceSample(species, sample);
                cell.ShapeCreated = false;
                shapes.Update(0.01f);
                AssertThat(cell.ShapeCreated).IsTrue();
                var shape = entity.Get<PhysicsShapeHolder>().Shape!;
                ref var absorber = ref entity.Get<CompoundAbsorber>();
                if (original == null)
                {
                    original = shape;
                    referenceMass = shape.GetMass();
                    referenceUptake = absorber.AbsorbRadius;
                    if (bacteria)
                    {
                        float estimate = MicrobeInternalCalculations.EstimateShapeMass(species.Organelles.Organelles,
                            species.Organelles.Count, true, species.Morphology);
                        AssertThat(referenceMass / estimate).IsEqualApprox(1.0f, 0.005f);
                    }
                }

                AssertThat(ReferenceEquals(original, shape)).IsEqual(cell.AppearanceSample == 0);
                AssertThat(shape.GetMass() / referenceMass).IsEqualApprox(1.0f, 0.005f);
                AssertThat(absorber.AbsorbRadius).IsEqual(referenceUptake);
                AssertThat(ReferenceEquals(absorber.Hydrodynamics, data.Hydrodynamics)).IsTrue();
                var body = physics.CreateStaticBody(shape, Vector3.Zero, Quaternion.Identity);
                try
                {
                    // The equator of a tilted cube is narrower than the full silhouette.
                    if (species.Morphology.IsConcave || form == BacterialForm.Cube)
                    {
                        CheckOpenWater(physics, membrane, cell.GetVisualScale(), hits);
                        continue;
                    }

                    // A ray through the origin crosses an asymmetric outline away from its widest point.
                    // Compare Jolt's first contact to that crossing on both sides of each local axis.
                    var scale = cell.GetVisualScale();
                    foreach (var axis in new[] { Vector3.Right, Vector3.Left, Vector3.Back, Vector3.Forward })
                    {
                        var direction = new Vector2(axis.X, axis.Z);
                        var stretch = new Vector2(scale.X, scale.Z);
                        var previous = data.Vertices2D[data.VertexCount - 1] * stretch;
                        float extent = 0;
                        foreach (var vertex in data.Vertices2D.AsSpan(0, data.VertexCount))
                        {
                            var point = vertex * stretch;
                            float from = direction.Cross(previous);
                            float to = direction.Cross(point);
                            if ((from > 0) != (to > 0))
                            {
                                var crossing = previous.Lerp(point, from / (from - to));
                                extent = Math.Max(extent, crossing.Dot(direction));
                            }

                            previous = point;
                        }

                        int count = physics.CastRayGetAllHits(axis * 10, -axis * 10, hits);
                        AssertThat(count).IsEqual(1);
                        AssertThat(10 * (1 - hits[0].HitFraction)).IsEqualApprox(extent, 0.02f);
                    }
                }
                finally
                {
                    physics.DestroyBody(body);
                }
            }
        }
        finally
        {
            membrane.Free();
        }

        static void CheckOpenWater(PhysicalWorld physics, Membrane membrane, Vector3 scale,
            PhysicsRayWithUserData[] hits)
        {
            // Probe through the body and through water inside the convex hull. Skip points near
            // edges as Jolt rounds the corners of the individual convex prisms.
            var data = membrane.MembraneData;
            var points = data.Vertices2D.AsSpan(0, data.VertexCount);
            int water = 0;
            int tissue = 0;
            for (int i = 0; i < points.Length; i += 5)
            {
                for (int j = i + 3; j < points.Length; j += 7)
                {
                    var p = (points[i] + points[j]) * 0.5f;
                    float nearest = float.MaxValue;
                    var previous = points[^1];
                    foreach (var point in points)
                    {
                        var closest = Geometry2D.GetClosestPointToSegment(p, previous, point);
                        nearest = Math.Min(nearest, p.DistanceTo(closest));
                        previous = point;
                    }

                    if (nearest < 0.16f)
                        continue;

                    var origin = new Vector3(p.X * scale.X, 2, p.Y * scale.Z);
                    bool hit = physics.CastRayGetAllHits(origin, Vector3.Down * 4, hits) > 0;
                    bool inside = membrane.Contains(p.X, p.Y);
                    AssertThat(hit).IsEqual(inside);
                    if (inside)
                    {
                        ++tissue;
                    }
                    else
                    {
                        ++water;
                    }
                }
            }

            AssertThat(tissue).IsGreater(0);
            if (data.Morphology.IsConcave)
                AssertThat(water).IsGreater(0);
        }
    }

    [TestCase(BacterialForm.Cube)]
    [TestCase(BacterialForm.Torus)]
    [TestCase(BacterialForm.Mobius)]
    public void ShellCollidersKeepCladeMassAtSizeAndShapeLimits(BacterialForm form)
    {
        foreach (int size in new[] { -65, 700 })
        {
            var ancestor = new MorphologySettings(0, 0, 0, size);
            var initial = ancestor.ChangeForm(form);
            float scale = Constants.BACTERIA_CELL_SCALE;
            float reference = 1000 * ancestor.ProjectedArea * scale * scale;
            foreach (int amount in new[] { 20, 100 })
            {
                var shape = initial with
                {
                    Angularity = initial.HasCorners ? amount : 0,
                    RingRadius = initial.IsRing ? amount : 0,
                    BandThickness = form == BacterialForm.Mobius ? 120 - amount : 0,
                };
                var shell = BacterialShell.For(shape);
                float density = 1000 * shape.CollisionDensityFactor;
                using var clade = shell.BuildCollider(shape, Vector3.One * scale, density);
                using var individual = shell.BuildCollider(shape, new Vector3(0.8f, 0.8f, 1.2f) * scale, density);
                AssertThat(clade.GetMass() / reference).IsEqualApprox(1.0f, 0.005f);
                AssertThat(individual.GetMass() / reference).IsEqualApprox(1.0f, 0.005f);
            }
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void MobiusColliderFollowsTheTwistAndLeavesTheMiddleOpen(bool leftHanded)
    {
        var ribbon = new MorphologySettings(0, 0, 0, -65).ChangeForm(BacterialForm.Mobius) with
        {
            BandThickness = 20,
            RingRadius = 100,
            LeftHanded = leftHanded,
        };
        var membrane = SimulationParameters.Instance.GetMembrane("single");
        var data = MembraneComputationHelpers.GetOrComputeMembraneShape([], membrane, true, ribbon);
        var shape = PhysicsShape.GetOrCreateMicrobeShape(data.Vertices2D, data.VertexCount,
            1000 * ribbon.CollisionDensityFactor, true, ribbon);
        var mirrored = PhysicsShape.GetOrCreateMicrobeShape(data.Vertices2D, data.VertexCount,
            1000 * ribbon.CollisionDensityFactor, true, ribbon with { LeftHanded = !leftHanded });
        AssertThat(ReferenceEquals(shape, mirrored)).IsFalse();
        AssertThat(shape.GetMass() / mirrored.GetMass()).IsEqualApprox(1.0f, 0.001f);
        using var world = PhysicalWorld.Create();
        var body = world.CreateStaticBody(shape, Vector3.Zero, Quaternion.Identity);
        try
        {
            var hits = new PhysicsRayWithUserData[8];
            var start = Vector3.Up * 4;
            var ray = Vector3.Down * 8;
            AssertThat(world.CastRayGetAllHits(start, ray, hits)).IsEqual(0);
            float width = ribbon.HalfWidth * Constants.BACTERIA_CELL_SCALE;
            float radius = BacterialShell.For(ribbon).RingRadius * width;

            // At a quarter turn the two edges lie on opposite sides of the swimming plane.
            // Reflecting the band must exchange their heights without changing the projected outline.
            for (int sign = -1; sign <= 1; sign += 2)
            {
                var origin = start + Vector3.Forward * (radius + sign * 0.5f * width);
                int count = world.CastRayGetAllHits(origin, ray, hits);
                AssertThat(count).IsGreater(0);
                for (int i = 0; i < count; ++i)
                    AssertThat(hits[i].HitFraction < 0.5f).IsEqual((sign > 0) != leftHanded);
            }
        }
        finally
        {
            world.DestroyBody(body);
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void SmallCoccusCanSwimThroughTheHelixBoreButHitsTheStrandFromTheSide(bool leftHanded)
    {
        // The largest two-turn helix and the smallest coccus in the editor. An integral turn count
        // centres the helix on Z. Check the actual opening before testing the stage colliders.
        var helix = new MorphologySettings(0, 0, 0, 700).ChangeForm(BacterialForm.Helix) with
        {
            WaveAmplitude = 100,
            QuarterTurns = 8,
            LeftHanded = leftHanded,
        };
        var coccus = new MorphologySettings(0, 0, 0, -65);
        var membrane = SimulationParameters.Instance.GetMembrane("single");
        var coil = MembraneComputationHelpers.GetOrComputeMembraneShape([], membrane, true, helix);
        var sphere = MembraneComputationHelpers.GetOrComputeMembraneShape([], membrane, true, coccus);
        var opposite = MembraneComputationHelpers.GetOrComputeMembraneShape([], membrane, true,
            helix with { LeftHanded = !leftHanded });
        var collider = Collider(coil);
        AssertThat(ReferenceEquals(collider, Collider(opposite))).IsFalse();
        AssertThat(ReferenceEquals(collider, Collider(coil))).IsTrue();
        using var mesh = BacterialTube.For(helix).BuildMesh(helix.HalfWidth, helix.HalfHeight);
        using var arrays = mesh.SurfaceGetArrays(0);
        var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
        float clearance = float.MaxValue;
        for (int i = 0; i < indices.Length; i += 3)
        {
            var a = vertices[indices[i]];
            var b = vertices[indices[i + 1]];
            var c = vertices[indices[i + 2]];

            // A separating plane parallel to the axis bounds the entire triangle, including its interior.
            var radial = ((a + b + c) * new Vector3(1, 1, 0)).Normalized();
            clearance = Math.Min(clearance, Math.Min(a.Dot(radial), Math.Min(b.Dot(radial), c.Dot(radial))));
        }

        AssertThat(clearance).IsGreater(sphere.Radius);
        const float scale = Constants.BACTERIA_CELL_SCALE;
        float strand = helix.HalfWidth * scale;
        float pole = 11 * strand + sphere.Radius * scale;
        var end = new Vector3(0, 0, -pole - 4);
        var side = new Vector3(-3.36f, 0, 2.5f * strand);
        using var entities = ThriveWorld.Create();
        using var world = PhysicalWorld.Create();
        var target = world.CreateStaticBody(collider, Vector3.Zero, Quaternion.Identity);
        target.SetEntityReference(entities.Create());
        try
        {
            // At the middle of a two-turn helix the strand is entirely above or below the stage.
            var hits = new PhysicsRayWithUserData[16];
            int count = world.CastRayGetAllHits(Vector3.Up * 4, Vector3.Down * 8, hits);
            AssertThat(count).IsGreater(0);
            for (int i = 0; i < count; ++i)
                AssertThat(hits[i].HitFraction < 0.5f).IsEqual(leftHanded);

            // The unit-thickness coccus can brush the wall. Require actual passage along the axis,
            // so sliding around the outside of the coil cannot pass this test.
            var small = Collider(sphere);
            var axial = Swim(small, end, Vector3.Back);
            AssertThat(axial.End.Z).IsGreater(pole);
            AssertThat(axial.MaxDeviation).IsLess(0.1f);
            var lateral = Swim(small, side, Vector3.Right);
            AssertThat(lateral.Contacts).IsGreater(0);
            AssertThat(Math.Abs(lateral.End.X)).IsLess(0.4f * strand);

            // Shift the lateral approach to a high or low point of the helix. Small particles can
            // pass over or under the strand there, and a larger particle still makes contact.
            using var particle = PhysicsShape.CreateSphere(0.25f);
            var crossing = Swim(particle, Vector3.Left * 3.36f, Vector3.Right);
            AssertThat(crossing.Contacts).IsEqual(0);
            AssertThat(crossing.End.X).IsGreater(3.36f);
            using var large = PhysicsShape.CreateSphere(1);
            AssertThat(Swim(large, Vector3.Left * 3.36f, Vector3.Right).Contacts).IsGreater(0);

            GD.Print($"Helix bore radius at least {clearance * scale}, coccus radius {sphere.Radius * scale}, " +
                $"axial exit {axial.End}, maximum deviation {axial.MaxDeviation}, side stop {lateral.End}");
        }
        finally
        {
            world.DestroyBody(target);
        }

        (Vector3 End, float MaxDeviation, int Contacts) Swim(PhysicsShape shape, Vector3 start, Vector3 direction)
        {
            var body = world.CreateMovingBodyWithAxisLock(shape, start, Quaternion.Identity, Vector3.Up, true);
            body.SetEntityReference(entities.Create());
            world.BodyStartCollisionRecording(body, 8, out _);
            try
            {
                float maxDeviation = 0;
                int contacts = 0;
                for (int step = 0; step < 420; ++step)
                {
                    world.SetOnlyBodyVelocity(body, direction * 3);
                    world.ProcessPhysics(1 / 60.0f);
                    var point = world.ReadBodyPosition(body).Position;
                    maxDeviation = Math.Max(maxDeviation, (point - start).Cross(direction).Length());
                    contacts += FilamentPhysics.ContactCount(body);
                }

                return (world.ReadBodyPosition(body).Position, maxDeviation, contacts);
            }
            finally
            {
                world.DestroyBody(body);
            }
        }

        static PhysicsShape Collider(MembranePointData data)
        {
            return PhysicsShape.GetOrCreateMicrobeShape(data.Vertices2D, data.VertexCount,
                1000 * data.Morphology.CollisionDensityFactor, true, data.Morphology);
        }
    }

    [TestCase]
    public void VisualStretchRotatesWithTheCell()
    {
        using var world = ThriveWorld.Create();
        using var system = new SpatialPositionSystem(world);
        var node = new Node3D();
        try
        {
            var rotation = new Quaternion(Vector3.Up, MathF.PI / 4);
            var scale = new Vector3(0.96f, 1, 1.08f);
            world.Create(new WorldPosition(Vector3.Right, rotation),
                new SpatialInstance { GraphicalInstance = node, VisualScale = scale, ApplyVisualScale = true });
            system.Update(0.01f);
            var basis = node.Transform.Basis;
            AssertThat(basis.X.IsEqualApprox(rotation * Vector3.Right * scale.X)).IsTrue();
            AssertThat(basis.Z.IsEqualApprox(rotation * Vector3.Back * scale.Z)).IsTrue();
        }
        finally
        {
            node.Free();
        }
    }

    [TestCase]
    public void EmptyWaterStaysSampledAcrossSavingAndLoading()
    {
        using var world = new MicrobeWorldSimulation();
        world.ResolveNodeReferences();
        var species = new MicrobeSpecies(2, "Test", "sparse");
        GameWorld.SetInitialSpeciesProperties(species, new(), new());
        var environment = new DummyMicrobeSpawnEnvironment();
        world.SpawnSystem.AddSpawnType(new MicrobeSpawner(species, environment), 0, Constants.MICROBE_SPAWN_RADIUS);
        world.SpawnSystem.Update(1);
        world.NextAppearanceSample(101);

        var manager = new ThriveArchiveManager();
        using var data = new MemoryStream();
        using var writer = new SArchiveMemoryWriter(data, manager, false);
        manager.OnStartNewWrite(writer);
        writer.WriteObject(world);
        manager.OnFinishWrite(writer);

        data.Position = 0;
        using var reader = new SArchiveMemoryReader(data, manager);
        manager.OnStartNewRead(reader);
        using var loaded = ((ISArchiveReader)reader).ReadObject<MicrobeWorldSimulation>();
        manager.OnFinishRead(reader);

        AssertThat(loaded.NextAppearanceSample(101)).IsEqual(world.NextAppearanceSample(101));
        loaded.SpawnSystem.AddSpawnType(new MicrobeSpawner(species, environment), 5, Constants.MICROBE_SPAWN_RADIUS);
        loaded.SpawnSystem.Update(1);
        loaded.ProcessDelaySpawnedEntitiesImmediately();
        var cells = new List<Entity>();
        loaded.EntitySystem.Query(new QueryDescription().WithAll<Spawned>(), cells.Add);
        AssertThat(cells).IsEmpty();
    }
}
