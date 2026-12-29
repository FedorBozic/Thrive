using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Arch.Core;
using Arch.Core.Extensions;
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
public class MicrobeDeathSystemTests
{
    [TestCase]
    public void GameteAtZeroHealthDissolvesBeforeDespawning()
    {
        using var world = new TestWorldSimulation();
        var spawnSystem = new DummySpawnSystem();
        using var deathSystem = new MicrobeDeathSystem(world, spawnSystem, world.EntitySystem);
        using var shaderSystem = new MicrobeShaderSystem(world.EntitySystem);
        using var timedLifeSystem = new TimedLifeSystem(world, world.EntitySystem);
        var gameWorld = new GameWorld(new WorldGenerationSettings());
        deathSystem.SetWorld(gameWorld);

        var parameters = SimulationParameters.Instance;
        var cellType = new CellType(parameters.GetMembrane("single"));
        cellType.ModifiableOrganelles.Add(new OrganelleTemplate(parameters.GetOrganelleType("cytoplasm"),
            new Hex(0, 0), 0));
        var species = new MulticellularSpecies(2, "Test", "gamete")
        {
            ModifiableGameteTypeA = cellType,
            ReproductionMethod = MulticellularReproductionMethod.SexualIsogamy,
        };
        species.ModifiableCellTypes.Add(cellType);
        var workMemory1 = new List<Hex>();
        var workMemory2 = new List<Hex>();
        species.ModifiableGameplayCells.AddFast(new CellTemplate(cellType, new Hex(0, 0), 0), workMemory1, workMemory2);
        species.ModifiableGameplayCells.AddFast(new CellTemplate(cellType, new Hex(1, 0), 0), workMemory1, workMemory2);
        species.OnEdited();

        const float step = 0.1f;
        SpawnHelpers.SpawnGamete(world, new DummyMicrobeSpawnEnvironment(), spawnSystem, species, Vector3.Zero,
            Vector3.Forward, GameteType.A, true, Entity.Null);
        world.ProcessAll(step);
        var gamete = new FirstEntityGrabber(new QueryDescription().WithAll<GameteCell>(), world.EntitySystem).Found;

        gamete.Get<Health>().CurrentHealth = 0;
        deathSystem.BeforeUpdate(step);
        deathSystem.Update(step);
        world.ProcessAll(step);

        AssertThat(gamete.Get<Health>().Dead).IsTrue();
        AssertThat(gamete.Get<Health>().DeathProcessed).IsTrue();
        AssertThat(gamete.Get<MicrobeShaderParameters>().PlayAnimations).IsTrue();
        AssertThat(gamete.Get<MicrobeShaderParameters>().RuptureLocation).IsGreater(0.0f);
        AssertThat(gamete.Has<TimedLife>()).IsTrue();

        var animationTime = 1.1f / Constants.MEMBRANE_DISSOLVE_SPEED;
        shaderSystem.Update(animationTime);
        timedLifeSystem.Update(animationTime);
        world.ProcessAll(step);

        AssertThat(gamete.IsAlive()).IsTrue();
        AssertThat(gamete.Get<MicrobeShaderParameters>().DissolveValue).IsEqual(1.0f);

        timedLifeSystem.Update(gamete.Get<TimedLife>().TimeToLiveRemaining);
        world.ProcessAll(step);
        AssertThat(gamete.IsAlive()).IsFalse();
    }

    [TestCase]
    public void ReleasedCytoplasmLosesMomentumAndFollowsWater()
    {
        var parcel = new CytoplasmSpill.Parcel { Impulse = Vector2.Right * 6, Current = Vector2.Up };
        var singleStep = parcel;
        singleStep.Move(1);
        for (int i = 0; i < 60; ++i)
            parcel.Move(1.0f / 60);

        AssertThat(parcel.Position.DistanceTo(singleStep.Position)).IsLess(0.0001f);
        AssertThat(parcel.Position.X).IsGreater(1.0f);
        AssertThat(Math.Abs(parcel.Position.Y + 1)).IsLess(0.0001f);
        AssertThat(parcel.Impulse.Length()).IsLess(0.5f);

        parcel.Current = Vector2.Down * 2;
        parcel.Move(1);
        AssertThat(Math.Abs(parcel.Position.Y - 1)).IsLess(0.0001f);
    }

    [TestCase]
    public void RuptureDetachesAndDissolvesTheOriginalMitochondrion()
    {
        using var world = ThriveWorld.Create();
        using var system = new MicrobeShaderSystem(world);
        using var scene = GD.Load<PackedScene>("res://src/microbe_stage/Membrane.tscn");
        var cell = new Node3D();
        try
        {
            var membrane = scene.Instantiate<Membrane>();
            var hexes = ArrayPool<Vector2>.Shared.Rent(1);
            hexes[0] = Vector2.Zero;
            membrane.MembraneData = MembraneShapeGenerator.GetThreadSpecificGenerator().GenerateMicrobeShape(hexes, 1,
                SimulationParameters.Instance.GetMembrane("single"), isBacteria: false);
            cell.AddChild(membrane);

            var definition = SimulationParameters.Instance.GetOrganelleType("mitochondrion");
            var organelle = new PlacedOrganelle(definition, new Hex(0, 0), 0, null);
            AssertThat(definition.TryGetGraphicsScene(null, out var info)).IsTrue();
            var model = info.LoadedScene.Instantiate<MeshInstance3D>();
            var rest = model.Transform;
            organelle.ReportCreatedGraphics(model, info);
            var wrapper = new Node3D { Transform = organelle.CalculateVisualsTransform() };
            wrapper.AddChild(model);
            cell.AddChild(wrapper);
            ((SceneTree)Engine.GetMainLoop()).Root.AddChild(cell);

            var material = (ShaderMaterial)model.MaterialOverride;
            var entity = world.Create(new CellProperties { CreatedMembrane = membrane },
                new OrganelleContainer
                {
                    CreatedOrganelleVisuals = new Dictionary<PlacedOrganelle, Node3D> { { organelle, wrapper } },
                },
                new EntityMaterial { Materials = [membrane.MembraneShaderMaterial!, material] },
                new MicrobeShaderParameters
                {
                    PlayAnimations = true,
                    DissolveAnimationSpeed = Constants.MEMBRANE_DISSOLVE_SPEED,
                    RuptureLocation = 0.25f,
                });

            system.Update(0.1f / Constants.MEMBRANE_DISSOLVE_SPEED);
            AssertThat(model.TopLevel).IsFalse();
            system.Update(0.11f / Constants.MEMBRANE_DISSOLVE_SPEED);
            AssertThat(model.TopLevel).IsTrue();
            var released = model.GlobalTransform;
            cell.Position += Vector3.Right * 50;
            system.Update(0.07f / Constants.MEMBRANE_DISSOLVE_SPEED);
            AssertThat(model.GlobalPosition.DistanceTo(released.Origin)).IsLess(10.0f);
            AssertThat(model.GlobalBasis.Y.Normalized().Dot(released.Basis.Y.Normalized())).IsLess(0.99f);
            AssertThat(material.GetShaderParameter("dissolveValue").AsSingle()).IsEqual(0.0f);

            system.Update(0.22f / Constants.MEMBRANE_DISSOLVE_SPEED);
            float decay = material.GetShaderParameter("dissolveValue").AsSingle();
            AssertThat(decay).IsGreater(0.0f);
            AssertThat(decay).IsLess(1.0f);

            entity.Get<MicrobeShaderParameters>() = default;
            system.Update(0.01f);
            AssertThat(model.TopLevel).IsFalse();
            AssertThat(model.Transform.IsEqualApprox(rest)).IsTrue();
        }
        finally
        {
            cell.Free();
        }
    }

    [TestCase]
    public void RuptureLeavesTheShellVisibleAfterTheInteriorClears()
    {
        using var world = ThriveWorld.Create();
        using var system = new MicrobeShaderSystem(world);
        using var scene = GD.Load<PackedScene>("res://src/microbe_stage/Membrane.tscn");
        var membrane = scene.Instantiate<Membrane>();
        try
        {
            var hexes = ArrayPool<Vector2>.Shared.Rent(1);
            hexes[0] = Vector2.Zero;
            membrane.MembraneData = MembraneShapeGenerator.GetThreadSpecificGenerator().GenerateMicrobeShape(hexes, 1,
                SimulationParameters.Instance.GetMembrane("single"), isBacteria: true);

            var shell = membrane.MembraneShaderMaterial!;
            using var interior = new ShaderMaterial();
            interior.Shader = shell.Shader;
            var entity = world.Create(new CellProperties { CreatedMembrane = membrane },
                new EntityMaterial { Materials = [shell, interior] },
                new MicrobeShaderParameters
                {
                    PlayAnimations = true,
                    DissolveAnimationSpeed = Constants.MEMBRANE_DISSOLVE_SPEED,
                    RuptureLocation = 0.25f,
                });

            system.Update(0.08f / Constants.MEMBRANE_DISSOLVE_SPEED);
            var site = shell.GetShaderParameter("ruptureSite").AsVector4();
            AssertThat(site.X * site.Z + site.Y * site.W).IsGreater(0.0f);
            AssertThat(interior.GetShaderParameter("dissolveValue").AsSingle()).IsEqual(0.0f);

            system.Update(0.52f / Constants.MEMBRANE_DISSOLVE_SPEED);
            AssertThat(shell.GetShaderParameter("ruptureSite").AsVector4() == site).IsTrue();
            AssertThat(interior.GetShaderParameter("dissolveValue").AsSingle()).IsEqual(1.0f);
            AssertThat(shell.GetShaderParameter("dissolveValue").AsSingle()).IsLess(1.0f);

            entity.Get<MicrobeShaderParameters>() = default;
            system.Update(0.01f);
            AssertThat(shell.GetShaderParameter("ruptureSite").AsVector4() == Vector4.Zero).IsTrue();
        }
        finally
        {
            membrane.Free();
        }
    }

    [TestCase]
    public void CorpseChunkCountScalesWithCellSize()
    {
        AssertThat(MicrobeDeathSystem.CalculateCorpseChunkCount(1))
            .IsEqual(Constants.CORPSE_CHUNK_MINIMUM);
        AssertThat(MicrobeDeathSystem.CalculateCorpseChunkCount(10)).IsEqual(2);
        AssertThat(MicrobeDeathSystem.CalculateCorpseChunkCount(15)).IsEqual(3);
        AssertThat(MicrobeDeathSystem.CalculateCorpseChunkCount(25))
            .IsEqual(Constants.CORPSE_CHUNK_AMOUNT_CAP);
        AssertThat(MicrobeDeathSystem.CalculateCorpseChunkCount(100))
            .IsEqual(Constants.CORPSE_CHUNK_AMOUNT_CAP);
    }

    [TestCase]
    public void DispersedProteinsShareDebrisAndKeepMarineSnowSources()
    {
        var parameters = SimulationParameters.Instance;
        var snow = parameters.GetBiome("mesopelagic").Conditions.Chunks["marineSnow"];
        var cytoplasm = parameters.GetOrganelleType("cytoplasm");
        AssertThat(cytoplasm.TryGetCorpseChunkGraphics(null, out var fragment)).IsTrue();

        var debris = snow.Meshes.Single(mesh => mesh.ScenePath == fragment.LoadedScene.ResourcePath);
        AssertThat(cytoplasm.MatchesMarineSnow(debris)).IsFalse();
        foreach (var definition in parameters.GetAllOrganelles())
        {
            if (definition.EditorButtonGroup != OrganelleDefinition.OrganelleGroup.Protein)
                continue;

            AssertThat(definition.TryGetGraphicsScene(null, out _)).IsFalse();
            AssertThat(definition.TryGetCorpseChunkGraphics(null, out var chunk)).IsTrue();
            AssertThat(chunk.LoadedScene.ResourcePath).IsEqual(debris.ScenePath);
            AssertThat(definition.MatchesMarineSnow(debris)).IsEqual(definition.InternalName != "thermosynthase");
        }

        AssertThat(parameters.GetOrganelleType("flagellum").TryGetGraphicsScene(null, out _)).IsTrue();
        AssertThat(parameters.GetOrganelleType("chloroplast").TryGetGraphicsScene(null, out _)).IsTrue();
    }

    [TestCase]
    public void PreviouslyQueuedProteinReleasesOnlyItsRemainingFoodShare()
    {
        using var world = new TestWorldSimulation();
        using var death = new MicrobeDeathSystem(world, new DummySpawnSystem(), world.EntitySystem);
        death.SetWorld(new GameWorld(new WorldGenerationSettings()));
        var species = SimulationCacheTestFixtures.CreateMicrobe(2, "Test", "single", "cytoplasm", "hydrogenase",
            "chromatophore");
        SpawnHelpers.SpawnMicrobe(world, new DummyMicrobeSpawnEnvironment(), species, Vector3.Zero, false,
            GameteType.All);
        world.ProcessAll(0.1f);

        // Reproduce the saved state after one of two legacy models has already left the cell.
        var cell = new FirstEntityGrabber(new QueryDescription().WithAll<MicrobeSpeciesMember>(),
            world.EntitySystem).Found;
        cell.Get<Health>().DeathProcessed = true;
        ref var container = ref cell.Get<OrganelleContainer>();
        var release = new OrganelleRelease
        {
            Compounds = new Dictionary<Compound, float> { [Compound.Glucose] = 10 },
            Site = Vector2.Right,
            Normal = Vector2.Right,
            Spawned = 1,
            Progress = 0.5f,
        };
        release.Models.Add(container.Organelles![1]);
        release.Models.Add(container.Organelles[2]);
        container.Release = release;

        for (int i = 0; i < 2; ++i)
        {
            death.Update(0.5f);
            world.ProcessAll(0.5f);
        }

        var chunks = new List<Entity>();
        world.EntitySystem.Query(new QueryDescription().WithAll<CompoundVenter, CompoundStorage>(), chunks.Add);
        AssertThat(chunks.Count).IsEqual(1);
        AssertThat(chunks[0].Get<PathLoadedSceneVisuals>().ScenePath)
            .IsEqual("res://assets/models/organelles/Cytoplasm.tscn");
        AssertThat(chunks[0].Get<CompoundStorage>().Compounds.GetCompoundAmount(Compound.Glucose)).IsEqual(5.0f);
    }

    [TestCase]
    public void SpilledOrganelleHullsAreCachedAtTheCorrectScale()
    {
        foreach (var definition in SimulationParameters.Instance.GetAllOrganelles())
        {
            if (definition.PositionedExternally || !definition.TryGetGraphicsScene(null, out var scene))
                continue;

            string path = scene.LoadedScene.ResourcePath;
            const float scale = Constants.DEFAULT_HEX_SIZE * 0.86f;
            var large = OrganelleCollision.GetOrCreate(path, scale, 1200, 1);
            var small = OrganelleCollision.GetOrCreate(path, scale * Constants.BACTERIA_CELL_SCALE, 1200, 1);
            AssertThat(ReferenceEquals(large, OrganelleCollision.GetOrCreate(path, scale, 1200, 1))).IsTrue();
            AssertThat(large.GetMass()).IsGreater(0.0f);
            AssertThat(small.GetMass() / large.GetMass()).IsEqualApprox(0.125f, 0.01f);
        }
    }

    [TestCase]
    public void MitochondrionEndContactDependsOnOrientationAndImpartsSpin()
    {
        using var entities = ThriveWorld.Create();
        using var world = PhysicalWorld.Create();
        var shape = OrganelleCollision.GetOrCreate("res://assets/models/organelles/Mitochondrion.tscn",
            Constants.DEFAULT_HEX_SIZE * 0.86f, 1200, 1);
        using var obstacle = PhysicsShape.CreateSphere(0.18f);
        var target = world.CreateStaticBody(obstacle, Vector3.Back * 0.88f, Quaternion.Identity);
        target.SetEntityReference(entities.Create());
        var body = world.CreateMovingBodyWithAxisLock(shape, Vector3.Left * 1.5f, Quaternion.Identity,
            Vector3.Up, false);
        body.SetEntityReference(entities.Create());
        try
        {
            world.SetOnlyBodyVelocity(body, Vector3.Right * 3);
            for (int i = 0; i < 36; ++i)
                world.ProcessPhysics(1.0f / 60);

            AssertThat(world.ReadBodyVelocity(body).AngularVelocity.Length()).IsGreater(0.2f);

            world.DestroyBody(body);
            body = world.CreateMovingBodyWithAxisLock(shape, Vector3.Left * 1.5f,
                new Quaternion(Vector3.Up, MathF.PI / 2), Vector3.Up, false);
            body.SetEntityReference(entities.Create());
            world.SetOnlyBodyVelocity(body, Vector3.Right * 3);
            for (int i = 0; i < 36; ++i)
                world.ProcessPhysics(1.0f / 60);

            AssertThat(world.ReadBodyVelocity(body).AngularVelocity.Length()).IsLess(0.01f);
            AssertThat(world.ReadBodyPosition(body).Position.X).IsGreater(0.1f);
        }
        finally
        {
            world.DestroyBody(body);
            world.DestroyBody(target);
        }
    }

    [TestCase]
    public void PendingInjectorMealRetainsItsAttackerAndRemainingMaterial()
    {
        using var world = new TestWorldSimulation();
        var hunter = world.EntitySystem.Create(new WorldPosition(Vector3.Zero));
        var victim = new OrganelleContainer
        {
            Wound = new InjectorWound(hunter, Vector3.Forward, Vector3.Back, 0.3f),
            Release = new OrganelleRelease
            {
                Progress = 0.15f,
                Compounds = new Dictionary<Compound, float> { [Compound.Phosphates] = 0.25f },
            },
        };

        var manager = new ThriveArchiveManager();
        using var data = new MemoryStream();
        using var writer = new SArchiveMemoryWriter(data, manager, false);
        manager.OnStartNewWrite(writer);
        victim.WriteToArchive(writer);
        manager.OnFinishWrite(writer);
        data.Position = 0;
        using var reader = new SArchiveMemoryReader(data, manager);
        manager.OnStartNewRead(reader);
        manager.ProcessedEntityWorld = world.EntitySystem;
        var remapped = world.EntitySystem.Create(new WorldPosition(Vector3.Zero));
        manager.OldToNewEntityMapping.Add(hunter, remapped);
        var loaded = OrganelleContainerHelpers.ReadFromArchive(reader, OrganelleContainer.SERIALIZATION_VERSION);
        manager.ProcessedEntityWorld = null;
        manager.OnFinishRead(reader);
        AssertThat(loaded.Wound!.Attacker).IsEqual(remapped);
        AssertThat(loaded.Wound.Port).IsEqual(Vector3.Forward);
        AssertThat(loaded.Wound.Impact).IsEqual(Vector3.Back);
        AssertThat(loaded.Wound.Reach).IsEqual(0.3f);
        AssertThat(loaded.Release!.Progress).IsEqual(0.15f);
        AssertThat(loaded.Release.Compounds[Compound.Phosphates]).IsEqual(0.25f);
    }

    [TestCase]
    public void RuptureReleasesEdibleBodiesOnceAcrossSaveAndLoad()
    {
        using var world = new TestWorldSimulation();
        using var death = new MicrobeDeathSystem(world, new DummySpawnSystem(), world.EntitySystem);
        var game = new GameWorld(new WorldGenerationSettings());
        death.SetWorld(game);
        var parameters = SimulationParameters.Instance;
        var species = new MicrobeSpecies(2, "Test", "scavenging")
        {
            IsBacteria = false,
            MembraneType = parameters.GetMembrane("single"),
        };
        species.Organelles.Add(new OrganelleTemplate(parameters.GetOrganelleType("mitochondrion"),
            new Hex(0, 0), 0));
        species.Organelles.Add(new OrganelleTemplate(parameters.GetOrganelleType("vacuole"), new Hex(1, 0), 0));
        species.OnEdited();
        SpawnHelpers.SpawnMicrobe(world, new DummyMicrobeSpawnEnvironment(), species, Vector3.Zero, false,
            GameteType.All);
        world.ProcessAll(0.1f);
        var cell = new FirstEntityGrabber(new QueryDescription().WithAll<MicrobeSpeciesMember>(),
            world.EntitySystem).Found;
        using var scene = GD.Load<PackedScene>("res://src/microbe_stage/Membrane.tscn");
        var membrane = scene.Instantiate<Membrane>();
        try
        {
            var hexes = ArrayPool<Vector2>.Shared.Rent(1);
            hexes[0] = Vector2.Zero;
            membrane.MembraneData = MembraneShapeGenerator.GetThreadSpecificGenerator().GenerateMicrobeShape(hexes, 1,
                species.MembraneType, isBacteria: false);
            cell.Get<CellProperties>().CreatedMembrane = membrane;
            cell.Get<CompoundStorage>().Compounds.Compounds[Compound.Glucose] = 30;
            cell.Get<Health>().CurrentHealth = 0;
            death.BeforeUpdate(0.1f);
            death.Update(0.1f);
            world.ProcessAll(0.1f);

            var chunks = new List<Entity>();
            var query = new QueryDescription().WithAll<CompoundVenter, CompoundStorage>();
            world.EntitySystem.Query(query, chunks.Add);
            AssertThat(chunks.Count).IsEqual(0);
            death.Update(0.9f);
            world.ProcessAll(0.9f);
            world.EntitySystem.Query(query, chunks.Add);
            AssertThat(chunks.Count).IsEqual(1);

            var manager = new ThriveArchiveManager();
            using var data = new MemoryStream();
            using var writer = new SArchiveMemoryWriter(data, manager, false);
            manager.OnStartNewWrite(writer);
            cell.Get<OrganelleContainer>().WriteToArchive(writer);
            manager.OnFinishWrite(writer);
            data.Position = 0;
            using var reader = new SArchiveMemoryReader(data, manager);
            manager.OnStartNewRead(reader);
            var loaded = OrganelleContainerHelpers.ReadFromArchive(reader, OrganelleContainer.SERIALIZATION_VERSION);
            manager.OnFinishRead(reader);
            AssertThat(loaded.Release!.Spawned).IsEqual(1);
            var pending = loaded.Release.Models[1];
            var layout = loaded.Organelles!.Organelles;
            AssertThat(ReferenceEquals(layout[0], pending) || ReferenceEquals(layout[1], pending)).IsTrue();
            cell.Get<OrganelleContainer>() = loaded;
            death.Update(0.6f);
            world.ProcessAll(0.6f);
            death.Update(1);
            world.ProcessAll(1);
            chunks.Clear();
            world.EntitySystem.Query(query, chunks.Add);
            AssertThat(chunks.Count).IsEqual(2);
            AssertThat(chunks[0].Get<PathLoadedSceneVisuals>().ScenePath ==
                chunks[1].Get<PathLoadedSceneVisuals>().ScenePath).IsFalse();

            var scavenger = new Engulfer { EngulfingSize = 10, EngulfStorageSize = 10 };
            var small = new Engulfer { EngulfingSize = 0.25f, EngulfStorageSize = 10 };
            float glucose = 0;
            foreach (var chunk in chunks)
            {
                AssertThat(scavenger.CanEngulfObject(1, chunk) == EngulfCheckResult.Ok).IsTrue();
                AssertThat(small.CanEngulfObject(1, chunk) == EngulfCheckResult.TargetTooBig).IsTrue();
                AssertThat(chunk.Get<Physics>().AngularVelocity.Length()).IsGreater(0.0f);
                AssertThat(chunk.Get<WorldPosition>().Position.Y).IsEqual(0.0f);
                AssertThat(chunk.Get<Physics>().Velocity.Y).IsEqual(0.0f);
                AssertThat(chunk.Get<CompoundVenter>().DestroyOnEmpty).IsTrue();
                AssertThat(chunk.Get<CompoundVenter>().CorpseOrigin.HasValue).IsTrue();
                glucose += chunk.Get<CompoundStorage>().Compounds.GetCompoundAmount(Compound.Glucose);
            }

            AssertThat(glucose).IsEqualApprox(loaded.Release.Compounds[Compound.Glucose], 0.0001f);
            var eater = world.EntitySystem.Create(new CellProperties
                {
                    MembraneType = species.MembraneType,
                    CreatedMembrane = membrane,
                    ShapeCreated = true,
                },
                scavenger, new SpeciesMember(species), new WorldPosition(Vector3.Zero),
                default(RenderPriorityOverride), default(MicrobeEventCallbacks));
            CheckOrganellePhysics(world, game, chunks[0], eater);

            using var engulfing = new EngulfingSystem(world, new DummySpawnSystem(), world.EntitySystem);
            AssertThat(engulfing.CheckStartEngulfingOnCandidate(ref eater.Get<CellProperties>(),
                ref eater.Get<Engulfer>(), ref eater.Get<SpeciesMember>(), eater, chunks[0])).IsTrue();
            world.ProcessAll(0.1f);
            AssertThat(chunks[0].Get<AttachedToEntity>().AttachedTo).IsEqual(eater);
            AssertThat(chunks[0].Get<Engulfable>().PhagocytosisStep).IsEqual(PhagocytosisPhase.Ingestion);
        }
        finally
        {
            membrane.Free();
        }
    }

    [TestCase(true, false)]
    [TestCase(true, true)]
    [TestCase(false, false)]
    public void CorpseChunksContainExpectedAmountOfCompounds(bool bacterial, bool digested)
    {
        using var world = new TestWorldSimulation();
        var spawnEnvironment = new DummyMicrobeSpawnEnvironment();
        var simulationParameters = SimulationParameters.Instance;
        var species = new MicrobeSpecies(1, "Test", "corpse")
        {
            IsBacteria = true,
            MembraneType = simulationParameters.GetMembrane("single"),
        };
        species.Organelles.Add(new OrganelleTemplate(simulationParameters.GetOrganelleType("cytoplasm"),
            new Hex(0, 0), 0));
        if (bacterial)
        {
            species.Organelles.Add(new OrganelleTemplate(simulationParameters.GetOrganelleType("acetogenesis"),
                new Hex(1, 0), 0));
            species.Organelles.Add(new OrganelleTemplate(simulationParameters.GetOrganelleType("nitrogenase"),
                new Hex(0, 1), 0));
        }

        species.OnEdited();

        SpawnHelpers.SpawnMicrobe(world, spawnEnvironment, species, Vector3.Zero, false, GameteType.All);
        world.ProcessAll(0.1f);

        var microbe = new FirstEntityGrabber(new QueryDescription().WithAll<MicrobeSpeciesMember>(),
            world.EntitySystem).Found;
        ref var storage = ref microbe.Get<CompoundStorage>();

        // Use all cloud compounds so the test covers both storage contents and organelle composition.
        const float storedAmountPerCompound = 100.0f;
        foreach (var compound in simulationParameters.GetCloudCompounds())
            storage.Compounds.Compounds[compound.ID] = storedAmountPerCompound;

        // A large apparent layout should only produce extra chunks for a nucleated cell.
        ref var organelles = ref microbe.Get<OrganelleContainer>();
        if (!bacterial)
            organelles.Organelles!.SetBacterialShape(null);

        var structure = new Dictionary<Compound, float>();
        EngulfableHelpers.CalculateDigestibleCompoundsFromOrganelles(organelles.Organelles!, structure);
        if (bacterial)
        {
            foreach (var element in new[] { Compound.Ammonia, Compound.Phosphates })
                AssertThat(structure[element]).IsEqualApprox(species.TotalReproductionCost[element], 0.0001f);

            double carbon = SimulationParameters.GetCompound(Compound.Glucose).Physical
                .ToAttomoles(structure[Compound.Glucose]) * 6;
            AssertThat(carbon).IsEqualApprox(species.BiomassPerCell * 12.4 / 12000 * 1e6, 0.001);
        }

        if (digested)
        {
            structure[Compound.Ammonia] = 0;
            structure[Compound.Phosphates] *= 0.5f;
            structure[Compound.Glucose] = 0.25f;
        }

        organelles.HexCount = 30;

        var spawnSystem = new DummySpawnSystem();

        world.EntitySystem.Query(new QueryDescription().WithAll<CompoundVenter, CompoundStorage>(), _ =>
            throw new Exception("Chunks shouldn't exist yet)"));

        var recorder = world.StartRecordingEntityCommands();
        MicrobeDeathSystem.SpawnCorpseChunks(ref organelles, storage.Compounds, spawnSystem, world, recorder,
            Vector3.Zero, new Random(1), null, bacterial, remainingStructure: digested ? structure : null);
        world.FinishRecordingEntityCommands(recorder);
        world.ProcessAll(0.1f);

        // Chunks only exists now, so grab them
        var spawnedChunks = new List<Entity>();
        world.EntitySystem.Query(new QueryDescription().WithAll<CompoundVenter, CompoundStorage>(),
            spawnedChunks.Add);

        if (spawnedChunks.Count == 0)
            throw new InvalidOperationException("No chunks spawned / found");

        // Calculate how much stuff will be released.
        var expectedChunkCount = MicrobeDeathSystem.CalculateCorpseChunkCount(bacterial ? 1 : organelles.HexCount);
        var expectedAmounts = new Dictionary<Compound, float>();
        foreach (var compound in simulationParameters.GetCloudCompounds())
        {
            var released = storedAmountPerCompound * Constants.COMPOUND_RELEASE_FRACTION;
            if (digested)
            {
                released += structure.GetValueOrDefault(compound.ID) * Constants.COMPOUND_MAKEUP_RELEASE_FRACTION;
                expectedAmounts[compound.ID] = released / expectedChunkCount;
                continue;
            }

            if (bacterial)
            {
                float body = compound.ID switch
                {
                    Compound.Ammonia => Constants.MICROBE_REPRODUCTION_COST_BASE_AMMONIA,
                    Compound.Phosphates => Constants.MICROBE_REPRODUCTION_COST_BASE_PHOSPHATES,
                    Compound.Glucose => (float)MicrobeSpecies.StructuralGlucose(species.BiomassPerCell),
                    _ => 0,
                };
                released += Constants.COMPOUND_MAKEUP_RELEASE_FRACTION * body;
            }

            foreach (var organelle in organelles.Organelles!)
            {
                foreach (var composition in organelle.Definition.InitialComposition)
                {
                    if (composition.Key == compound.ID)
                        released += composition.Value * Constants.COMPOUND_MAKEUP_RELEASE_FRACTION;

                    if (!bacterial && compound.ID == Compound.Glucose)
                    {
                        released += composition.Value * Constants.COMPOUND_MAKEUP_RELEASE_FRACTION *
                            Constants.ADDITIONAL_DIGESTIBLE_GLUCOSE_AMOUNT_MULTIPLIER;
                    }
                }
            }

            expectedAmounts[compound.ID] = released / expectedChunkCount;
        }

        // And verify that the chunks have the expected amounts.
        AssertThat(spawnedChunks.Count).IsEqual(expectedChunkCount);
        foreach (var chunk in spawnedChunks)
        {
            if (!chunk.IsAliveAndHas<CompoundStorage>())
                throw new InvalidOperationException("Expected entity doesn't have compound storage");

            var chunkCompounds = chunk.Get<CompoundStorage>().Compounds;
            foreach (var expected in expectedAmounts)
            {
                AssertThat(chunkCompounds.GetCompoundAmount(expected.Key))
                    .IsEqualApprox(expected.Value, 0.0001f);
            }
        }
    }

    [TestCase]
    public void CorpseChunksSpawnedFromCavityCellsHaveYPositionZero()
    {
        using var world = new TestWorldSimulation();
        var spawnEnvironment = new DummyMicrobeSpawnEnvironment();
        var simulationParameters = SimulationParameters.Instance;
        var species = new MicrobeSpecies(1, "Test", "corpse")
        {
            IsBacteria = true,
            MembraneType = simulationParameters.GetMembrane("single"),
        };
        species.Organelles.Add(new OrganelleTemplate(simulationParameters.GetOrganelleType("cytoplasm"),
            new Hex(0, 0), 0));
        species.OnEdited();

        var cavityCellSpawnPosition = new Vector3(10.0f, Constants.CAVITY_CELL_Y_OFFSET, 20.0f);
        SpawnHelpers.SpawnMicrobe(world, spawnEnvironment, species, cavityCellSpawnPosition, false, GameteType.All);
        world.ProcessAll(0.1f);

        var microbe = new FirstEntityGrabber(new QueryDescription().WithAll<MicrobeSpeciesMember>(),
            world.EntitySystem).Found;
        ref var storage = ref microbe.Get<CompoundStorage>();

        const float storedAmountPerCompound = 100.0f;
        foreach (var compound in simulationParameters.GetCloudCompounds())
            storage.Compounds.Compounds[compound.ID] = storedAmountPerCompound;

        ref var organelles = ref microbe.Get<OrganelleContainer>();
        organelles.HexCount = 5;

        var spawnSystem = new DummySpawnSystem();

        var recorder = world.StartRecordingEntityCommands();
        MicrobeDeathSystem.SpawnCorpseChunks(ref organelles, storage.Compounds, spawnSystem, world, recorder,
            cavityCellSpawnPosition, new Random(1), null, true);
        world.FinishRecordingEntityCommands(recorder);
        world.ProcessAll(0.1f);

        var spawnedChunks = new List<Entity>();
        world.EntitySystem.Query(new QueryDescription().WithAll<CompoundVenter, CompoundStorage, WorldPosition>(),
            spawnedChunks.Add);

        AssertThat(spawnedChunks.Count).IsGreater(0);
        foreach (var chunk in spawnedChunks)
        {
            var chunkPosition = chunk.Get<WorldPosition>().Position;
            AssertThat(chunkPosition.Y).IsEqualApprox(0.0f, 0.0001f);
            AssertThat(chunk.Get<CompoundVenter>().CorpseOrigin == new Vector3(10, 0, 20)).IsTrue();
        }
    }

    [TestCase]
    public void CorpseChunksExpelledFromCavityCellEngulferHaveYPositionAndVelocityZero()
    {
        using var world = new TestWorldSimulation();
        var spawnEnvironment = new DummyMicrobeSpawnEnvironment();
        var simulationParameters = SimulationParameters.Instance;
        var species = new MicrobeSpecies(1, "Test", "corpse")
        {
            IsBacteria = true,
            MembraneType = simulationParameters.GetMembrane("single"),
        };
        species.Organelles.Add(new OrganelleTemplate(simulationParameters.GetOrganelleType("cytoplasm"),
            new Hex(0, 0), 0));
        species.OnEdited();

        var engulferPosition = new Vector3(5.0f, Constants.CAVITY_CELL_Y_OFFSET, 5.0f);
        var engulfedPosition = new Vector3(10.0f, 0.0f, 10.0f);

        var engulfer = world.EntitySystem.Create(new WorldPosition(engulferPosition));

        SpawnHelpers.SpawnMicrobe(world, spawnEnvironment, species, engulfedPosition, false, GameteType.All);
        world.ProcessAll(0.1f);

        var microbe = new FirstEntityGrabber(new QueryDescription().WithAll<MicrobeSpeciesMember>(),
            world.EntitySystem).Found;
        ref var storage = ref microbe.Get<CompoundStorage>();

        const float storedAmountPerCompound = 100.0f;
        foreach (var compound in simulationParameters.GetCloudCompounds())
            storage.Compounds.Compounds[compound.ID] = storedAmountPerCompound;

        ref var organelles = ref microbe.Get<OrganelleContainer>();
        organelles.HexCount = 5;

        ref var engulfable = ref microbe.Get<Engulfable>();
        engulfable.HostileEngulfer = engulfer;
        engulfable.DigestedAmount = Constants.PARTIALLY_DIGESTED_THRESHOLD + 0.1f;
        engulfable.OriginalScale = Vector3.One;

        var spawnSystem = new DummySpawnSystem();
        engulfable.OnExpelledFromEngulfment(microbe, spawnSystem, world);
        world.ProcessAll(0.1f);

        var spawnedChunks = new List<Entity>();
        world.EntitySystem.Query(
            new QueryDescription().WithAll<CompoundVenter, CompoundStorage, WorldPosition, Physics>(),
            spawnedChunks.Add);

        AssertThat(spawnedChunks.Count).IsGreater(0);
        foreach (var chunk in spawnedChunks)
        {
            var chunkPosition = chunk.Get<WorldPosition>().Position;
            var chunkPhysics = chunk.Get<Physics>();
            AssertThat(chunkPosition.Y).IsEqualApprox(0.0f, 0.0001f);
            AssertThat(chunkPhysics.Velocity.Y).IsEqualApprox(0.0f, 0.0001f);
        }
    }

    private static void CheckOrganellePhysics(TestWorldSimulation world, GameWorld game, Entity chunk, Entity cell)
    {
        using var shapes = new CollisionShapeLoaderSystem(world.EntitySystem);
        shapes.Update(0.1f);
        using var water = new FluidCurrentsSystem(world.EntitySystem, 0);
        water.SetWorld(game);
        using var physics = PhysicalWorld.Create();
        using var controls = new PhysicsBodyControlSystem(physics, world.EntitySystem);
        ref var state = ref chunk.Get<Physics>();
        var position = chunk.Get<WorldPosition>();
        var body = physics.CreateMovingBodyWithAxisLock(chunk.Get<PhysicsShapeHolder>().Shape!, position.Position,
            position.Rotation, Vector3.Up, false);
        body.SetEntityReference(chunk);
        state.Body = body;
        using var disc = PhysicsShape.CreateCylinder(0.5f, 0.85f);
        var start = position.Position + state.Velocity.Normalized() * 2.25f;
        var neighbour = physics.CreateMovingBodyWithAxisLock(disc, start, Quaternion.Identity, Vector3.Up, true);
        neighbour.SetEntityReference(cell);
        try
        {
            water.BeforeUpdate(0.1f);
            water.Update(0.1f);
            var impulse = chunk.Get<ManualPhysicsControl>().ImpulseToGive;
            AssertThat(impulse.Length()).IsGreater(0.0f);
            controls.Update(0.1f);
            AssertThat(physics.ReadBodyVelocity(body).Velocity.DistanceTo(state.Velocity)).IsGreater(0.0001f);
            for (int i = 0; i < 60; ++i)
                physics.ProcessPhysics(1.0f / 60);

            AssertThat(physics.ReadBodyPosition(neighbour).Position.DistanceTo(start)).IsGreater(0.01f);
        }
        finally
        {
            state.Body = null;
            physics.DestroyBody(neighbour);
            physics.DestroyBody(body);
        }
    }
}
