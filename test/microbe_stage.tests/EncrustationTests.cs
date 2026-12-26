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
    public void SettlingAndCrawlingFollowTheTidePoolSlopeWithoutTiltingTheTarget()
    {
        using var session = new Session(locomotion: 2);
        var player = session.Player;
        var attachment = session.Simulation.Encrustation;
        session.SetPatch("tidepool", BiomeType.Tidepool);
        var start = new Vector3(11, 0, 6);
        session.MovePlayer(start);
        var graphics = player.Get<SpatialInstance>().GraphicalInstance!;
        var scale = graphics.Scale;
        attachment.Toggle(player);
        session.Step(20);

        var pool = session.Simulation.MicrobeTerrainSystem.Walls.Pool!.Value;
        var normal = NormalAt(start);
        AssertThat(normal.Y).IsLess(0.8f);
        float angle = Vector3.Up.AngleTo(normal);
        AssertThat(Vector3.Up.AngleTo(graphics.Basis.Y)).IsEqualApprox(angle * 0.5f, 0.001f);
        AssertThat(graphics.Position.Y).IsEqualApprox(-attachment.BedDepth * 0.5f, 0.001f);
        session.Step(25);
        AssertThat(graphics.Basis.Y.Normalized().DistanceTo(normal)).IsLess(0.001f);
        AssertThat(graphics.Scale.DistanceTo(scale)).IsLess(0.001f);

        player.Get<CompoundStorage>().Compounds.Compounds[Compound.ATP] = 5;
        player.Get<MicrobeControl>().MovementDirection = Vector3.Forward;
        session.Step(20);
        ref var world = ref player.Get<WorldPosition>();
        var moved = NormalAt(world.Position);
        AssertThat(moved.DistanceTo(normal)).IsGreater(0.1f);
        AssertThat(graphics.Basis.Y.Normalized().DistanceTo(moved)).IsLess(0.001f);
        AssertThat(graphics.Position.Y).IsEqualApprox(Elevation(world.Position), 0.001f);
        AssertThat(world.Position.Y).IsEqualApprox(0.0f, 0.001f);
        AssertThat((world.Rotation * Vector3.Up).DistanceTo(Vector3.Up)).IsLess(0.001f);
        var ghost = session.VisibleGhost!;
        AssertThat(ghost.Position.DistanceTo(world.Position)).IsLess(0.001f);
        AssertThat(ghost.Basis.Y.Normalized().DistanceTo(Vector3.Up)).IsLess(0.001f);

        attachment.Toggle(player);
        session.Step();
        AssertThat(graphics.Basis.Y.Normalized().DistanceTo(Vector3.Up)).IsLess(0.001f);
        AssertThat(session.VisibleGhost == null).IsTrue();

        Vector3 NormalAt(Vector3 p)
        {
            // Same neighbouring rock elevations as the smooth normals in TidePoolRocks.AddVertex.
            return new Vector3(Elevation(p + Vector3.Left) - Elevation(p + Vector3.Right), 2,
                Elevation(p + Vector3.Forward) - Elevation(p + Vector3.Back)).Normalized();
        }

        float Elevation(Vector3 p)
        {
            return pool.RockElevation(p.X, p.Z, (pool.HeightAt(p) - TidePoolGeology.SwimmingLevel) / 8);
        }
    }

    [TestCase]
    public void VentReliefFollowsTheVisibleBedWithoutMovingTheAnchorOnZoom()
    {
        using var session = new Session();
        session.SetPatch("aavolcanic_vent", BiomeType.Vents);
        var simulation = session.Simulation;
        var camera = GD.Load<PackedScene>("res://src/microbe_stage/MicrobeCamera.tscn").Instantiate<MicrobeCamera>();
        try
        {
            ((SceneTree)Engine.GetMainLoop()).Root.AddChild(camera);
            simulation.CameraFollowSystem.Camera = camera;
            camera.SetPatchBackground(simulation.MicrobeTerrainSystem.CurrentPatch!, false);
            var bed = camera.VentSurface!;
            var point = new Vector3(-12, 0, -13);
            session.MovePlayer(point);
            bed.UpdateDistance(17);
            AssertThat(bed.HeightOffset(point)).IsEqualApprox(bed.HeightOffset(point + Vector3.Right * 256), 0.001f);
            simulation.Encrustation.Toggle(session.Player);
            session.Step(45);
            var graphics = session.Player.Get<SpatialInstance>().GraphicalInstance!;
            var near = graphics.Transform;
            float depth = simulation.Encrustation.BedDepth;
            AssertThat(Math.Abs(near.Origin.Y + depth)).IsGreater(0.1f);

            bed.UpdateDistance(60);
            session.Step();
            AssertThat(Math.Abs(near.Origin.Y - graphics.Position.Y)).IsGreater(0.1f);
            AssertThat(near.Basis.Y.AngleTo(graphics.Basis.Y)).IsGreater(0.001f);
            AssertThat(simulation.Encrustation.BedDepth).IsEqual(depth);
            AssertThat(session.Player.Get<WorldPosition>().Position.DistanceTo(point)).IsLess(0.001f);
        }
        finally
        {
            simulation.CameraFollowSystem.Camera = null;
            camera.Free();
        }
    }

    [TestCase]
    public void ColonyTiltsTogetherAroundTheLeaderOnAVentSlope()
    {
        using var session = new Session();
        var leader = session.Player;
        leader.Get<MicrobeSpeciesMember>().Species.ColonySize = 3;
        leader.Add(new DelayedMicrobeColony(2, false));
        session.Step(8);
        var members = leader.Get<MicrobeColony>().ColonyMembers;
        AssertThat(members.Length).IsEqual(3);

        session.SetPatch("aavolcanic_vent", BiomeType.Vents);
        session.MovePlayer(new Vector3(-12, 0, -13));
        session.Simulation.Encrustation.Toggle(leader);
        session.Step(45);
        var centre = leader.Get<SpatialInstance>().GraphicalInstance!;
        var normal = centre.Basis.Y.Normalized();
        AssertThat(normal.Y).IsLess(0.9f);
        foreach (var member in members)
        {
            var graphics = member.Get<SpatialInstance>().GraphicalInstance!;
            var offset = graphics.Position - centre.Position;
            var flat = member.Get<WorldPosition>().Position - leader.Get<WorldPosition>().Position;
            AssertThat(offset.Length()).IsEqualApprox(flat.Length(), 0.001f);
            AssertThat(offset.Dot(normal)).IsEqualApprox(0.0f, 0.001f);
            AssertThat(graphics.Basis.Y.Normalized().DistanceTo(normal)).IsLess(0.001f);
        }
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
    public void CrawlingIsSlowerThanFlagellaButFasterThanPassiveMovement()
    {
        float passive = Travel(false, false);
        float slow = Travel(true, true, 1);
        float idlePili = Travel(true, false);
        float swimming = Travel(false, true);
        float crawling = Travel(true, true, 2);
        float fastest = Travel(true, true, 5);
        AssertThat(passive).IsLess(crawling);
        AssertThat(idlePili).IsLess(crawling);
        AssertThat(slow).IsGreater(0.0f).IsLess(crawling);
        AssertThat(fastest).IsGreater(crawling).IsLess(swimming);

        static float Travel(bool pili, bool flagellum, int locomotion = 2)
        {
            using var session = new Session(pili, locomotion: locomotion, flagellum: flagellum);
            var player = session.Player;
            var bag = player.Get<CompoundStorage>().Compounds;
            session.MovePlayer(Vector3.Zero);
            if (pili && flagellum)
            {
                session.Simulation.Encrustation.Toggle(player);
                session.Step(45);
            }

            player.Get<MicrobeControl>().LookAtPoint = Vector3.Forward * 100;
            player.Get<MicrobeControl>().MovementDirection = Vector3.Forward;
            for (int i = 0; i < 20; ++i)
            {
                bag.Compounds[Compound.ATP] = 5;
                session.Step();
            }

            return -player.Get<WorldPosition>().Position.Z;
        }
    }

    [TestCase]
    public void LocomotionAloneCannotAttach()
    {
        using var session = new Session(adhesion: 0, locomotion: 5);
        session.Simulation.Encrustation.Toggle(session.Player);
        session.Step(45);
        AssertThat(session.Simulation.Encrustation.Active).IsFalse();
        AssertThat(session.Player.Get<Health>().IsEncrusted).IsFalse();
    }

    [TestCase]
    public void BasicAdhesionAndMotorsProtectAndMoveOnlyAfterSetup()
    {
        using var session = new Session(adhesion: 1, locomotion: 2);
        var player = session.Player;
        var attachment = session.Simulation.Encrustation;
        var maintenance = session.MeasureMaintenance();
        session.MovePlayer(Vector3.Zero);
        attachment.Toggle(player);
        player.Get<MicrobeControl>().MovementDirection = Vector3.Right;
        session.Step(10);
        AssertThat(player.Get<WorldPosition>().Position.Length()).IsLess(0.01f);
        session.Step(35);
        AssertThat(player.Get<Health>().EncrustationLevel).IsEqual(1);
        AssertThat(session.MeasureMaintenance()).IsEqualApprox(maintenance * 0.9f, 0.00001f);
        float before = player.Get<Health>().CurrentHealth;
        player.Get<Health>().DealDamage(player, 10, "toxin", -1, false);
        AssertThat(player.Get<Health>().CurrentHealth).IsEqualApprox(before - 5, 0.0001f);

        var body = player.Get<Physics>().Body!;
        var world = session.Simulation.PhysicalWorld;
        var bag = player.Get<CompoundStorage>().Compounds;
        bag.Compounds[Compound.ATP] = 0;
        player.Get<MicrobeControl>().MovementDirection = Vector3.Right;
        attachment.Update(session.Simulation, 0.25f);
        AssertThat(world.ReadBodyPosition(body).Position.Length()).IsLess(0.01f);

        bag.Compounds[Compound.ATP] = 5;
        attachment.Update(session.Simulation, 0.25f);
        var position = world.ReadBodyPosition(body).Position;
        AssertThat(position.X).IsEqualApprox(0.6f, 0.001f);
        float cost = 5 - bag.GetCompoundAmount(Compound.ATP);
        float swimming = player.Get<OrganelleContainer>().SwimmingCost() * Constants.BASE_MOVEMENT_ATP_COST;
        AssertThat(cost).IsGreater(0.0f).IsLess(swimming * 0.25f);
        AssertThat(player.Get<Health>().IsEncrusted).IsTrue();
    }

    [TestCase]
    public void CrawlingStopsAtAFissureAndCanReverseWithoutDetaching()
    {
        using var session = new Session(adhesion: 2, locomotion: 5);
        var player = session.Player;
        var attachment = session.Simulation.Encrustation;
        session.SetPatch("aavolcanic_vent", BiomeType.Vents);
        var edge = ShelfEdge();

        session.MovePlayer(edge - Vector3.Right * 0.5f);
        attachment.Toggle(player);
        session.Step(45);
        player.Get<CompoundStorage>().Compounds.Compounds[Compound.ATP] = 5;
        player.Get<MicrobeControl>().MovementDirection = Vector3.Right;
        session.Step(10);
        var stopped = player.Get<WorldPosition>().Position;
        AssertThat(stopped.X).IsBetween(edge.X - 0.21f, edge.X + 0.05f);
        AssertThat(PilusAttachment.TryGetBedDepth(BiomeType.Vents, stopped, out _)).IsTrue();
        AssertThat(player.Get<Health>().IsEncrusted).IsTrue();

        // The missing ground to the right must not pull the cell down into the fissure.
        AssertThat(PilusAttachment.TryGetBedDepth(BiomeType.Vents, stopped + Vector3.Right, out _)).IsFalse();
        AssertThat(PilusAttachment.TryGetBedDepth(BiomeType.Vents, stopped + Vector3.Left, out float left)).IsTrue();
        var normal = player.Get<SpatialInstance>().GraphicalInstance!.Basis.Y;
        AssertThat(normal.X / normal.Y).IsEqualApprox(attachment.BedDepth - left, 0.001f);

        player.Get<MicrobeControl>().MovementDirection = Vector3.Left;
        session.Step(4);
        AssertThat(player.Get<WorldPosition>().Position.X).IsLess(stopped.X - 0.3f);
        AssertThat(player.Get<Health>().IsEncrusted).IsTrue();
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
        using var session = new Session(locomotion: 2);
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

        // Crawl along the wall without entering the rock or sinking through the bed.
        var parallel = normal.Cross(Vector3.Up);
        var position = player.Get<WorldPosition>().Position;
        player.Get<CompoundStorage>().Compounds.Compounds[Compound.ATP] = 5;
        player.Get<MicrobeControl>().MovementDirection = parallel;
        session.Step(2);
        AssertThat((player.Get<WorldPosition>().Position - position).Dot(parallel)).IsGreater(0.05f);
        AssertThat(attachment.BedDepth).IsEqual(0.0f);
        player.Get<MicrobeControl>().MovementDirection = Vector3.Zero;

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

        var atRest = player.Get<WorldPosition>().Position;
        player.Get<CompoundStorage>().Compounds.Compounds[Compound.ATP] = 5;
        player.Get<MicrobeControl>().MovementDirection = Vector3.Forward;
        session.Step(3);
        var start = player.Get<WorldPosition>().Position;
        AssertThat(start.DistanceTo(atRest)).IsGreater(0.1f);
        AssertThat(attachment.LastCrawlDistance).IsGreater(0.0f);
        player.Get<MicrobeControl>().MovementDirection = Vector3.Zero;
        var center = simulation.PhysicalWorld.ReadBodyPosition(body).Position;
        simulation.PhysicalWorld.SetBodyPosition(body, center + Vector3.Forward * 3);
        session.Step();
        AssertThat(player.Get<WorldPosition>().Position.DistanceTo(start + Vector3.Forward * 3)).IsLess(0.1f);
        AssertThat(attachment.LastCrawlDistance).IsEqual(0.0f);
        simulation.DestroyEntity(particle);
        session.Step();
        AssertThat(attachment.Active).IsFalse();
        AssertThat(player.Get<Health>().IsEncrusted).IsFalse();
    }

    [TestCase]
    public void AutonomousCellSettlesCrawlsAndReleasesIndependentlyOfThePlayer()
    {
        using var session = new Session(adhesion: 3, locomotion: 2);
        var simulation = session.Simulation;
        var cell = session.SpawnAI(Vector3.Right * 15);
        session.Step(12);
        AssertThat(simulation.AIAttachments.Count).IsEqual(1);
        var anchor = simulation.AIAttachments.Active[0];
        AssertThat(anchor.Owner == cell).IsTrue();
        AssertThat(anchor.LastCrawlDistance).IsEqual(0.0f);
        AssertThat(cell.Get<Health>().IsEncrusted).IsFalse();
        AssertThat(simulation.Encrustation.Active).IsFalse();
        AssertThat(session.Player.Get<Health>().HasPilusAnchor).IsFalse();
        session.Step(38);
        AssertThat(cell.Get<Health>().EncrustationLevel).IsEqual(3);
        AssertThat(session.VisibleGhost != null).IsTrue();

        // Give the forager enough ATP to keep moving through several decisions.
        var previous = cell.Get<WorldPosition>().Position;
        float travelled = 0;
        for (int i = 0; i < 24; ++i)
        {
            cell.Get<CompoundStorage>().Compounds.Compounds[Compound.ATP] = 5;
            session.Step();
            var current = cell.Get<WorldPosition>().Position;
            travelled += current.DistanceTo(previous);
            previous = current;
        }

        AssertThat(travelled).IsGreater(0.5f);
        AssertThat(cell.Get<Health>().IsEncrusted).IsTrue();

        // Hold one AI decision steady to verify steering along the bed, independent of body rotation.
        var position = cell.Get<WorldPosition>().Position;
        cell.Get<MicrobeAI>().TimeUntilNextThink = 1;
        cell.Get<MicrobeControl>().LookAtPoint = position + Vector3.Right * 10;
        cell.Get<MicrobeControl>().SetMoveSpeed(1);
        cell.Get<CompoundStorage>().Compounds.Compounds[Compound.ATP] = 5;
        session.Step(6);
        var moved = cell.Get<WorldPosition>().Position - position;
        AssertThat(moved.X).IsGreater(0.4f);
        AssertThat(anchor.LastCrawlDistance).IsGreater(0.0f);
        AssertThat(Math.Abs(moved.Z)).IsLess(0.05f);

        simulation.Encrustation.Toggle(session.Player);
        session.Step(45);
        AssertThat(cell.Get<Health>().IsEncrusted).IsTrue();
        AssertThat(session.Player.Get<Health>().IsEncrusted).IsTrue();
        simulation.DestroyEntity(cell);
        session.Step(2);
        AssertThat(simulation.AIAttachments.Count).IsEqual(0);
        AssertThat(simulation.Encrustation.Active).IsTrue();
    }

    [TestCase]
    public void AutonomousAttachmentRequiresAdhesionAndAUsableBed()
    {
        using (var bare = new Session(adhesion: 0, locomotion: 5))
        {
            var cell = bare.SpawnAI(Vector3.Right * 15);
            bare.Step(50);
            AssertThat(cell.Get<Health>().HasPilusAnchor).IsFalse();
        }

        using var session = new Session(adhesion: 1, locomotion: 2);
        var crawler = session.SpawnAI(Vector3.Right * 15);
        session.Step(50);
        AssertThat(crawler.Get<Health>().IsEncrusted).IsTrue();
        session.SetPatch("default", BiomeType.Epipelagic);
        session.Step(50);
        AssertThat(crawler.Get<Health>().HasPilusAnchor).IsFalse();
        AssertThat(session.VisibleGhost == null).IsTrue();
    }

    [TestCase]
    public void AutonomousCrawlerReleasesBeforeSwimmingPastAFissure()
    {
        using var session = new Session(adhesion: 1, locomotion: 2);
        session.SetPatch("aavolcanic_vent", BiomeType.Vents);
        var edge = ShelfEdge();
        session.Simulation.ReportPlayerPosition(edge);
        var cell = session.SpawnAI(edge - Vector3.Right * 2);

        // The first AI decision can precede physics shape creation. Wait for the first settlement.
        for (int i = 0; i < 60 && !cell.Get<Health>().IsEncrusted; ++i)
            session.Step();

        AssertThat(cell.Get<Health>().IsEncrusted).IsTrue();
        cell.Get<MicrobeAI>().TimeUntilNextThink = 4;
        cell.Get<MicrobeControl>().LookAtPoint = edge + Vector3.Right * 10;
        cell.Get<MicrobeControl>().SetMoveSpeed(1);
        for (int i = 0; i < 50 && cell.Get<Health>().IsEncrusted; ++i)
        {
            var here = cell.Get<WorldPosition>().Position;
            AssertThat(PilusAttachment.TryGetBedDepth(BiomeType.Vents, here, out _)).IsTrue();
            cell.Get<CompoundStorage>().Compounds.Compounds[Compound.ATP] = 5;
            session.Step();
        }

        AssertThat(cell.Get<Health>().HasPilusAnchor).IsFalse();
        AssertThat(cell.Get<MicrobeAI>().SwimTime).IsGreater(0.0f);
        AssertThat(session.Simulation.AIAttachments.Count).IsEqual(0);
    }

    private static Vector3 ShelfEdge()
    {
        var edge = Fissure();
        while (edge.X > 0 && !PilusAttachment.TryGetBedDepth(BiomeType.Vents, edge, out _))
            edge.X -= 0.05f;

        AssertThat(PilusAttachment.TryGetBedDepth(BiomeType.Vents, edge, out _)).IsTrue();
        return edge;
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
        private readonly DummyMicrobeSpawnEnvironment environment = new("seafloor");

        public Session(bool hasPili = true, int adhesion = 5, int locomotion = 0, bool flagellum = false)
        {
            ((SceneTree)Engine.GetMainLoop()).Root.AddChild(root);
            var clouds = new CompoundCloudSystem();
            root.AddChild(clouds);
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
            if (flagellum)
            {
                var motor = SimulationParameters.Instance.GetOrganelleType("flagellum");
                species.Organelles.Add(new OrganelleTemplate(motor, new Hex(0, 4), 0));
                species.OnEdited();
            }

            if (hasPili)
            {
                var pili = species.Organelles[1];
                var settings = pili.ModifiableUpgrades = new OrganelleUpgrades();
                settings.SetSlider(pili.Definition.Sliders[PilusStrength.AdhesionId], adhesion);
                settings.SetSlider(pili.Definition.Sliders[PilusStrength.LocomotionId], locomotion);
                species.OnEdited();
            }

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

        public Entity SpawnAI(Vector3 position)
        {
            var species = Player.Get<SpeciesMember>().Species;
            SpawnHelpers.SpawnMicrobe(Simulation, environment, species, position, true, GameteType.All);
            Simulation.ProcessDelaySpawnedEntitiesImmediately();
            Simulation.OverrideMicrobeAIRandomSeed(101);
            Simulation.RunAI = true;
            return Simulation.FindFirstEntityWithComponent<MicrobeAI>();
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
