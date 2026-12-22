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
                    if (species.Morphology.IsConcave)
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
            AssertThat(water).IsGreater(0);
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
