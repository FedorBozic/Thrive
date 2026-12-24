using System;
using Arch.Core;
using Arch.Core.Extensions;
using Components;
using GdUnit4;
using Godot;
using Systems;
using Test.Utils;
using static GdUnit4.Assertions;

[TestSuite]
[RequireGodotRuntime]
public class EncrustationTests
{
    [TestCase]
    public void OnlyGroundedHabitatsAndExposedVentShelvesAllowAttachment()
    {
        foreach (var biome in Enum.GetValues<BiomeType>())
        {
            if (biome == BiomeType.Vents)
                continue;

            bool grounded = biome is BiomeType.Tidepool or BiomeType.Coastal or BiomeType.Estuary or
                BiomeType.Cave or BiomeType.Seafloor;
            AssertThat(PilusAttachment.TryGetBedDepth(biome, Vector3.Zero, out _)).IsEqual(grounded);
        }

        AssertThat(PilusAttachment.TryGetBedDepth(BiomeType.Vents, Vector3.Zero, out var depth)).IsTrue();
        AssertThat(depth).IsGreater(0.0f);
        AssertThat(PilusAttachment.TryGetBedDepth(BiomeType.Vents, new Vector3(-120, 0, -5), out _)).IsFalse();
        AssertThat(PilusAttachment.TryGetBedDepth(BiomeType.Vents, Fissure(), out _)).IsFalse();
    }

    [TestCase]
    public void GroundAttachmentKeepsALiveTargetAndDiscountsDamageAndMaintenanceOnlyOnceSettled()
    {
        using var session = new Session();
        var player = session.Player;
        var attachment = session.Simulation.Encrustation;
        var graphics = player.Get<SpatialInstance>().GraphicalInstance!;
        float swimmingCost = session.MeasureMaintenance();
        AssertThat(swimmingCost).IsGreater(0.0f);
        attachment.Toggle(player);
        session.Step(10);
        AssertThat(attachment.Progress).IsGreater(0.0f).IsLess(1.0f);
        AssertThat(player.Get<Health>().IsEncrusted).IsFalse();
        AssertThat(session.MeasureMaintenance()).IsEqualApprox(swimmingCost, 0.00001f);
        AssertThat(graphics.Position.Y).IsLess(0.0f);

        // Release during setup, then start again. No partial credit or graphics offset carries over.
        attachment.Toggle(player);
        session.Step();
        AssertThat(attachment.Active).IsFalse();
        AssertThat(graphics.Position.Y).IsEqualApprox(0.0f, 0.001f);
        AssertThat(session.VisibleGhost == null).IsTrue();
        attachment.Toggle(player);
        session.Step(45);
        AssertThat(attachment.Progress).IsEqual(1.0f);
        AssertThat(player.Get<Health>().IsEncrusted).IsTrue();
        AssertThat(session.MeasureMaintenance()).IsEqualApprox(swimmingCost * 0.5f, 0.00001f);
        AssertThat(graphics.Position.Y).IsEqualApprox(-attachment.BedDepth, 0.001f);
        AssertThat(player.Get<WorldPosition>().Position.Y).IsEqualApprox(0.0f, 0.001f);
        AssertThat(player.Get<Physics>().IsBodyEffectivelyEnabled()).IsTrue();
        var ghost = session.VisibleGhost;
        AssertThat(ghost != null).IsTrue();
        AssertThat(ghost!.Mesh == player.Get<CellProperties>().CreatedMembrane!.Mesh).IsTrue();
        AssertThat(ghost.Position.Y).IsEqualApprox(0.0f, 0.001f);

        var before = player.Get<Health>().CurrentHealth;
        player.Get<Health>().DealDamage(player, 10, "toxin", -1, false);
        AssertThat(player.Get<Health>().CurrentHealth).IsEqualApprox(before - 1, 0.0001f);
        var position = player.Get<WorldPosition>().Position;
        player.Get<MicrobeControl>().MovementDirection = Vector3.Forward;
        session.Simulation.PhysicalWorld.SetOnlyBodyVelocity(player.Get<Physics>().Body!, Vector3.Right * 8);
        session.Step(2);
        AssertThat(player.Get<WorldPosition>().Position.DistanceTo(position)).IsLess(0.01f);

        attachment.Toggle(player);
        session.Step();
        AssertThat(player.Get<Health>().IsEncrusted).IsFalse();
        AssertThat(graphics.Position.Y).IsEqualApprox(0.0f, 0.001f);
        AssertThat(session.VisibleGhost == null).IsTrue();
        AssertThat(session.MeasureMaintenance()).IsEqualApprox(swimmingCost, 0.00001f);
        before = player.Get<Health>().CurrentHealth;
        player.Get<Health>().DealDamage(player, 10, "toxin", -1, false);
        AssertThat(player.Get<Health>().CurrentHealth).IsEqualApprox(before - 10, 0.0001f);
    }

    [TestCase]
    public void PlayerWithoutPiliCannotEncrust()
    {
        using var session = new Session(false);
        var attachment = session.Simulation.Encrustation;
        attachment.Toggle(session.Player);
        session.Step();
        AssertThat(attachment.Active).IsFalse();
    }

    [TestCase]
    public void CannotEncrustOverFissuresOrOpenWaterAndReleasesOnPatchChange()
    {
        using var session = new Session();
        var attachment = session.Simulation.Encrustation;
        var player = session.Player;
        session.SetPatch("aavolcanic_vent", BiomeType.Vents);
        session.MovePlayer(Fissure());
        attachment.Toggle(player);
        session.Step();
        AssertThat(attachment.Active).IsFalse();
        session.MovePlayer(Vector3.Zero);
        attachment.Toggle(player);
        session.Step(45);
        AssertThat(player.Get<Health>().IsEncrusted).IsTrue();
        session.SetPatch("default", BiomeType.Epipelagic);
        session.Step();
        AssertThat(player.Get<Health>().IsEncrusted).IsFalse();
        attachment.Toggle(player);
        session.Step();
        AssertThat(attachment.Active).IsFalse();
    }

    [TestCase]
    public void WallAndMovingChunkTakePriorityOverTheBed()
    {
        using var session = new Session();
        var simulation = session.Simulation;
        var player = session.Player;
        var attachment = simulation.Encrustation;
        session.SetPatch("aavolcanic_vent", BiomeType.Vents);
        session.Step();
        var walls = simulation.MicrobeTerrainSystem.Walls;
        AssertThat(walls.TryFindSurface(Vector3.Zero, 125, out var point, out var normal)).IsTrue();
        session.MovePlayer(point + normal * (player.Get<CellProperties>().GetContactRadius() + 0.15f));
        attachment.Toggle(player);
        session.Step(45);
        AssertThat(player.Get<Health>().IsEncrusted).IsTrue();
        AssertThat(attachment.BedDepth).IsEqual(0.0f);
        AssertThat(session.VisibleGhost == null).IsTrue();

        attachment.Toggle(player);
        session.Step();
        session.SetPatch("seafloor", BiomeType.Seafloor);
        session.MovePlayer(Vector3.Zero);

        // A spherical collider keeps the gap independent of the randomly chosen mesh and orientation.
        var chunk = SimulationParameters.Instance.GetBiome("aavolcanic_vent").Conditions.Chunks["ironSmallChunk"];
        chunk.Meshes = [new ChunkConfiguration.ChunkScene(chunk.Meshes[0].ScenePath)];
        var separation = player.Get<CellProperties>().GetContactRadius() + chunk.Radius + 0.3f;
        SpawnHelpers.SpawnChunk(simulation, chunk, Vector3.Right * separation, new Random(1), false);
        simulation.ProcessDelaySpawnedEntitiesImmediately();
        session.Step(3);
        var particle = simulation.FindFirstEntityWithComponent<EntityRadiusInfo>();
        var body = particle.Get<Physics>().Body!;
        session.MovePlayer(Vector3.Zero);
        simulation.PhysicalWorld.SetBodyPosition(body, Vector3.Right * separation);
        attachment.Toggle(player);
        session.Step(45);
        AssertThat(attachment.Support == particle).IsTrue();
        AssertThat(attachment.BedDepth).IsEqual(0.0f);
        AssertThat(session.VisibleGhost == null).IsTrue();
        AssertThat(player.Get<Health>().IsEncrusted).IsTrue();

        var start = player.Get<WorldPosition>().Position;
        var center = simulation.PhysicalWorld.ReadBodyPosition(body).Position;
        simulation.PhysicalWorld.SetBodyPosition(body, center + Vector3.Forward * 3);
        session.Step();
        AssertThat(player.Get<WorldPosition>().Position.DistanceTo(start + Vector3.Forward * 3)).IsLess(0.1f);
        simulation.DestroyEntity(particle);
        session.Step();
        AssertThat(attachment.Active).IsFalse();
        AssertThat(player.Get<Health>().IsEncrusted).IsFalse();
    }

    private static Vector3 Fissure()
    {
        for (int x = 0; x < 150; ++x)
        {
            if (VentGeology.Sample(x, 0) < 10)
                return Vector3.Right * (x * VentGeology.Spacing);
        }

        throw new InvalidOperationException("Missing vent fissure");
    }

    private sealed class Session : IDisposable
    {
#pragma warning disable CA2213 // The root and its children are freed in Dispose.
        private readonly Node3D root = new();
#pragma warning restore CA2213

        private readonly GameProperties game;

        public Session(bool hasPili = true)
        {
            ((SceneTree)Engine.GetMainLoop()).Root.AddChild(root);
            var clouds = new CompoundCloudSystem();
            root.AddChild(clouds);
            var environment = new DummyMicrobeSpawnEnvironment("seafloor");
            environment.WorldSettings.Seed = 101;
            game = GameProperties.StartNewMicrobeGame(environment.WorldSettings);
            Simulation.Init(root, clouds, environment);
            Simulation.InitForCurrentGame(game);
            Simulation.SetSimulationBiome(environment.CurrentBiome);
            Simulation.MicrobeTerrainSystem.SetDensityModifier(0);
            SetPatch("seafloor", BiomeType.Seafloor);

            var species = hasPili ?
                SimulationCacheTestFixtures.CreateMicrobe(2, "carrier", "single", "cytoplasm", "pilus") :
                SimulationCacheTestFixtures.CreateMicrobe(2, "bare", "single", "cytoplasm");
            SpawnHelpers.SpawnMicrobe(Simulation, environment, species, Vector3.Zero, false, GameteType.All);
            Simulation.ProcessDelaySpawnedEntitiesImmediately();
            Player = Simulation.FindFirstEntityWithComponent<PlayerMarker>();
            Step(5);
        }

        public MicrobeWorldSimulation Simulation { get; } = new() { RunAI = false };
        public Entity Player { get; }

        public MeshInstance3D? VisibleGhost
        {
            get
            {
                foreach (var child in root.GetChildren())
                {
                    if (child is MeshInstance3D { Visible: true } mesh && !mesh.IsQueuedForDeletion())
                        return mesh;
                }

                return null;
            }
        }

        public void Dispose()
        {
            Simulation.FreeNodeResources();
            root.Free();
            Simulation.Dispose();
        }

        public void Step(int count = 1)
        {
            for (int i = 0; i < count; ++i)
                Simulation.ProcessAll(0.05f);

            Simulation.PhysicalWorld.WaitUntilPhysicsRunEnds();
        }

        public void MovePlayer(Vector3 position)
        {
            var body = Player.Get<Physics>().Body!;
            Simulation.PhysicalWorld.SetBodyPositionAndRotation(body, position, Quaternion.Identity);
            Simulation.PhysicalWorld.SetBodyVelocity(body, Vector3.Zero, Vector3.Zero);
        }

        public void SetPatch(string name, BiomeType type)
        {
            var biome = SimulationParameters.Instance.GetBiome(name);
            Simulation.MicrobeTerrainSystem.SetPatch(new Patch(new LocalizedString("Test"), 1, biome, type,
                new PatchSnapshot((BiomeConditions)biome.Conditions.Clone(), biome.Background), 1));
        }

        public float MeasureMaintenance()
        {
            using var system = new OsmoregulationAndHealingSystem(Simulation.EntitySystem);
            system.SetWorld(game.GameWorld);
            var bag = Player.Get<CompoundStorage>().Compounds;
            bag.Compounds[Compound.ATP] = 5;
            Player.Get<Health>().HealthRegenCooldown = 1;
            system.Update(0.25f);
            return 5 - bag.GetCompoundAmount(Compound.ATP);
        }
    }
}
