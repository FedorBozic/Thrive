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

    [TestCase(1, 1, MembraneComposition.Standard, 0.30f, 0.45f, 1.0f)]
    [TestCase(8, 4, MembraneComposition.Standard, 0.30f, 0.45f, 5.0f)]
    [TestCase(1, 1, MembraneComposition.Reinforced, 0.35f, 0.405f, 1.005f)]
    [TestCase(8, 4, MembraneComposition.HighlyReinforced, 0.405f, 0.36f, 5.06f)]
    public void LiveMaintenanceMatchesTheEditorAndKeepsImportersAtFullCostWhileAttached(int volume, int area,
        MembraneComposition composition, float envelope, float ions, float bodyCost)
    {
        var shape = new MorphologySettings
        {
            OrganicShare = 10,
            VolumeChange = (volume - 1) * 100,
            Composition = composition,
        };
        using var session = new Session(shape: shape);
        session.Step(32);
        var player = session.Player;
        var account = player.Get<CompoundStorage>().Compounds.FlowAccount!;
        var species = player.Get<MicrobeSpeciesMember>().Species;
        var environment = new DummyMicrobeSpawnEnvironment("seafloor");
        var calculator = new CellEditorStatisticsCalculator();
        var cell = calculator.PrepareCell(species.Organelles.Organelles, 1);
        var tolerance = environment.GetSpeciesTolerances(species);
        var limits = new EditorSupplyLimits();
        MicrobeInternalCalculations.CalculateCellSupplyLimits(cell.Organelles, species.MembraneType,
            cell.Specialization, tolerance, false, true, environment.CurrentBiome, environment.WorldSettings, limits);
        var estimate = new EnergyBalanceInfoFull();
        calculator.CalculateEnergyBalance(cell, species.MembraneType, environment.CurrentBiome, tolerance, false,
            environment.WorldSettings, CompoundAmountType.Current,
            new CellEditorStatisticsCalculator.CellSupplyLimits(limits, 0), estimate);
        float transport = 0.10f * volume;
        AssertThat(estimate.Maintenance.Total).IsEqualApprox(bodyCost + transport, 0.00001f);
        AssertThat(account.Maintenance.Total).IsEqualApprox(estimate.Maintenance.Total, 0.00001f);
        AssertThat(account.Maintenance.Base.Envelope).IsEqualApprox(envelope * area, 0.00001f);
        AssertThat(account.Maintenance.Base.IonHomeostasis).IsEqualApprox(ions * area, 0.00001f);
        AssertThat(account.Maintenance.Base.BasalCytoplasm).IsEqualApprox(0.15f * volume, 0.00001f);
        AssertThat(account.Maintenance.Base.ProteinTurnover).IsEqualApprox(0.10f * volume, 0.00001f);
        AssertThat(account.Maintenance.OrganicTransport).IsEqualApprox(transport, 0.00001f);

        session.Simulation.Encrustation.Toggle(player);
        session.Step(75);
        AssertThat(player.Get<Health>().IsEncrusted).IsTrue();
        AssertThat(account.Maintenance.Attachment).IsEqualApprox(-0.5f * bodyCost, 0.00001f);
        AssertThat(account.Maintenance.OrganicTransport).IsEqualApprox(transport, 0.00001f);
        AssertThat(account.Maintenance.Total).IsEqualApprox(0.5f * bodyCost + transport, 0.00001f);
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
        AssertThat(Underside(player).Y).IsEqualApprox(-attachment.BedDepth, 0.001f);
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
        var halfway = graphics.Position.Lerp(Underside(player), 0.5f);
        AssertThat(halfway.Y).IsEqualApprox(-attachment.BedDepth * 0.5f, 0.001f);
        session.Step(25);
        AssertThat(graphics.Basis.Y.Normalized().DistanceTo(normal)).IsLess(0.001f);
        AssertThat(graphics.Scale.DistanceTo(scale)).IsLess(0.001f);
        var pad = Grip(Fibre(player));
        AssertThat(pad.W).IsEqual(1.0f);
        AssertThat(pad.Y).IsEqualApprox(Elevation(new Vector3(pad.X, 0, pad.Z)), 0.001f);

        player.Get<CompoundStorage>().Compounds.Compounds[Compound.ATP] = 5;
        player.Get<MicrobeControl>().MovementDirection = Vector3.Forward;
        session.Step(20);
        ref var world = ref player.Get<WorldPosition>();
        var moved = NormalAt(world.Position);
        AssertThat(moved.DistanceTo(normal)).IsGreater(0.1f);
        AssertThat(graphics.Basis.Y.Normalized().DistanceTo(moved)).IsLess(0.001f);
        AssertThat(Underside(player).Y).IsEqualApprox(Elevation(world.Position), 0.001f);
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
    public void IndividualPiliPlantPullAndReachAgainWithoutSlidingAtRest()
    {
        using var session = new Session(locomotion: 2, layout: new PilusUpgrades(PilusArrangement.Peritrichous, 6));
        var player = session.Player;
        var attachment = session.Simulation.Encrustation;
        session.MovePlayer(Vector3.Zero);
        var first = Fibre(player);
        var second = Fibre(player, 1);
        var bounds = first.CustomAabb;
        attachment.Toggle(player);
        session.Step(33);
        AssertThat(Grip(first).W).IsGreater(0.0f).IsLess(1.0f);
        AssertThat(Grip(second).W).IsLess(Grip(first).W);
        attachment.Toggle(player);
        session.Step();
        AssertThat(Grip(first)).IsEqual(Vector4.Zero);
        AssertThat(first.CustomAabb).IsEqual(bounds);

        attachment.Toggle(player);
        session.Step(45);
        var start = Grip(first);
        var neighbour = Grip(second);
        AssertThat(start.W).IsEqual(1.0f);
        AssertThat(start.Y).IsEqual(-attachment.BedDepth);
        AssertThat(neighbour.Y).IsEqual(start.Y);
        var tip = new Vector3(start.X, start.Y, start.Z);
        var span = tip - first.GlobalPosition;
        player.Get<CompoundStorage>().Compounds.Compounds[Compound.ATP] = 5;
        player.Get<MicrobeControl>().MovementDirection = span.Slide(Vector3.Up).Normalized();
        session.Step();
        AssertThat(Grip(first)).IsEqual(start);
        AssertThat(first.GlobalPosition.DistanceTo(tip)).IsLess(span.Length());

        // One fibre lifts while another still holds its original point.
        session.Step(4);
        AssertThat(Grip(first).Y).IsGreater(start.Y);
        AssertThat(Grip(second)).IsEqual(neighbour);
        session.Step(3);
        var next = Grip(first);
        AssertThat(next.Y).IsEqual(start.Y);
        AssertThat(next).IsNotEqual(start);
        AssertThat((new Vector3(next.X, next.Y, next.Z) - tip).Dot(span)).IsGreater(0.0f);
        player.Get<MicrobeControl>().MovementDirection = Vector3.Zero;
        session.Step(25);
        AssertThat(Grip(first)).IsEqual(next);

        // Movement input alone cannot make a stalled crawler step in place.
        player.Get<MicrobeControl>().MovementDirection = Vector3.Forward;
        for (int i = 0; i < 10; ++i)
        {
            player.Get<CompoundStorage>().Compounds.Compounds[Compound.ATP] = 0;
            session.Step();
            AssertThat(attachment.LastCrawlDistance).IsEqual(0.0f);
            AssertThat(Grip(first)).IsEqual(next);
        }

        attachment.Toggle(player);
        session.Step();
        AssertThat(Grip(first)).IsEqual(Vector4.Zero);
        AssertThat(Grip(second)).IsEqual(Vector4.Zero);
    }

    [TestCase]
    public void LonePilusMustPlantAheadAndShortenBeforeTheBodyCanMove()
    {
        using var session = new Session(locomotion: 2);
        var player = session.Player;
        var attachment = session.Simulation.Encrustation;
        var body = player.Get<Physics>().Body!;
        var world = session.Simulation.PhysicalWorld;
        session.MovePlayer(Vector3.Zero);
        attachment.Toggle(player);
        session.Step(45);
        var first = Fibre(player);
        var original = Grip(first);
        var start = player.Get<WorldPosition>().Position;
        var bag = player.Get<CompoundStorage>().Compounds;

        // Ask the cell to back up. The single front grip cannot push it backwards.
        player.Get<MicrobeControl>().MovementDirection = Vector3.Back;
        for (int i = 0; i < 4; ++i)
        {
            bag.Compounds[Compound.ATP] = 5;
            session.Step();
            AssertThat(attachment.LastCrawlDistance).IsEqual(0.0f);
            AssertThat(player.Get<WorldPosition>().Position).IsEqual(start);
            AssertThat(world.ReadBodyPosition(body).Position.DistanceTo(start)).IsLess(0.01f);
        }

        var planted = Grip(first);
        AssertThat(planted.Y).IsEqual(-attachment.BedDepth);
        AssertThat(planted.Z).IsGreater(original.Z);
        var contact = new Vector3(planted.X, planted.Y, planted.Z);
        float span = first.GlobalPosition.DistanceTo(contact);
        float firstStep = 0;
        for (int i = 0; i < 4; ++i)
        {
            session.Step();
            AssertThat(Grip(first)).IsEqual(planted);
            float next = first.GlobalPosition.DistanceTo(contact);
            AssertThat(next).IsLess(span);
            span = next;
            if (i == 0)
            {
                firstStep = attachment.LastCrawlDistance;
            }
            else if (i == 1)
            {
                AssertThat(attachment.LastCrawlDistance).IsGreater(firstStep);
            }
        }

        var after = player.Get<WorldPosition>().Position;
        AssertThat(after.Z - start.Z).IsEqualApprox(0.96f, 0.001f);
        AssertThat(world.ReadBodyPosition(body).Position.DistanceTo(after)).IsLess(0.01f);
        session.Step(4);
        AssertThat(player.Get<WorldPosition>().Position).IsEqual(after);
        AssertThat(Grip(first).Z).IsGreater(planted.Z);
        player.Get<MicrobeControl>().MovementDirection = Vector3.Forward;
        session.Step();
        AssertThat(player.Get<WorldPosition>().Position).IsEqual(after);
        AssertThat(Grip(first).Y).IsGreater(planted.Y);
        session.Step(5);
        AssertThat(world.ReadBodyPosition(body).Position.Z).IsLess(after.Z);
    }

    [TestCase]
    public void FastCrawlKeepsSomeTipsPlantedWhileOthersReturn()
    {
        using var session = new Session(locomotion: 5, layout: new PilusUpgrades(PilusArrangement.Peritrichous, 6));
        var player = session.Player;
        session.MovePlayer(Vector3.Zero);
        session.Simulation.Encrustation.Toggle(player);
        session.Step(45);
        var previous = new Vector4[6];
        for (int i = 0; i < previous.Length; ++i)
            previous[i] = Grip(Fibre(player, i));

        player.Get<MicrobeControl>().MovementDirection = Vector3.Right;

        // Allow the first, possibly short, pull to use the tips planted on descent.
        float afterFirstPull = 0;
        int pauses = 0;
        for (int step = 0; step < 24; ++step)
        {
            player.Get<CompoundStorage>().Compounds.Compounds[Compound.ATP] = 5;
            session.Step();
            int planted = 0;
            for (int i = 0; i < previous.Length; ++i)
            {
                var current = Grip(Fibre(player, i));
                if (previous[i] == current && current.Y == -session.Simulation.Encrustation.BedDepth)
                    ++planted;

                previous[i] = current;
            }

            AssertThat(planted).IsGreater(0);
            if (step == 3)
                afterFirstPull = player.Get<WorldPosition>().Position.X;
            if (session.Simulation.Encrustation.LastCrawlDistance == 0)
                ++pauses;
        }

        AssertThat(pauses).IsEqual(12);
        AssertThat(player.Get<WorldPosition>().Position.X - afterFirstPull).IsEqualApprox(6.0f, 0.001f);
    }

    [TestCase]
    public void FullStrokesAreIndependentOfTimeStepFibreCountAndColonySize()
    {
        AssertThat(Travel(0.05f, 40, false)).IsEqualApprox(4.8f, 0.001f);
        AssertThat(Travel(0.08f, 25, true)).IsEqualApprox(4.8f, 0.001f);

        static float Travel(float delta, int steps, bool colonial)
        {
            using var session = new Session(locomotion: 2,
                layout: colonial ? new PilusUpgrades(PilusArrangement.Peritrichous, 6) : null);
            var player = session.Player;
            if (colonial)
            {
                player.Get<MicrobeSpeciesMember>().Species.ColonySize = 3;
                player.Add(new DelayedMicrobeColony(2, false));
                session.Step(8);
                AssertThat(player.Get<MicrobeColony>().ColonyMembers.Length).IsEqual(3);
            }

            var attachment = session.Simulation.Encrustation;
            session.MovePlayer(Vector3.Zero);
            attachment.Toggle(player);
            session.Step(45);
            player.Get<MicrobeControl>().MovementDirection = Vector3.Forward;
            player.Get<CompoundStorage>().Compounds.Compounds[Compound.ATP] = 5;

            // Take up the initial grip, then run the motor without any display updates.
            // The 80 ms case crosses a phase boundary in the middle of a single tick.
            attachment.Update(session.Simulation, 0.2f);
            attachment.Update(session.Simulation, 0.2f);
            var body = player.Get<Physics>().Body!;
            var world = session.Simulation.PhysicalWorld;
            var before = world.ReadBodyPosition(body).Position;
            for (int i = 0; i < steps; ++i)
                attachment.Update(session.Simulation, delta);

            return before.Z - world.ReadBodyPosition(body).Position.Z;
        }
    }

    [TestCase]
    public void IndividuallyPlacedPilusOnANucleatedCellAlsoGripsTheBed()
    {
        using var session = new Session(nucleus: true);
        var player = session.Player;
        var mesh = (MeshInstance3D)player.Get<OrganelleContainer>().Organelles![1].OrganelleGraphics!;
        session.Simulation.Encrustation.Toggle(player);
        session.Step(45);
        AssertThat(Grip(mesh).W).IsEqual(1.0f);
        AssertThat(Grip(mesh).Y).IsEqual(-session.Simulation.Encrustation.BedDepth);
        AssertThat(mesh.GetInstanceShaderParameter("pilusLength").AsSingle()).IsEqual(mesh.Mesh.GetAabb().End.Y);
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
            var fibre = Fibre(session.Player);
            var pad = Grip(fibre);
            float depth = simulation.Encrustation.BedDepth;
            AssertThat(Math.Abs(near.Origin.Y + depth)).IsGreater(0.1f);

            bed.UpdateDistance(60);
            session.Step();
            AssertThat(Math.Abs(near.Origin.Y - graphics.Position.Y)).IsGreater(0.1f);
            AssertThat(near.Basis.Y.AngleTo(graphics.Basis.Y)).IsGreater(0.001f);
            var zoomed = Grip(fibre);
            AssertThat(zoomed.X).IsEqual(pad.X);
            AssertThat(zoomed.Z).IsEqual(pad.Z);
            var contact = new Vector3(pad.X, 0, pad.Z);
            AssertThat(PilusAttachment.TryGetVentDepth(contact, bed.HeightOffset(contact), out float floor)).IsTrue();
            AssertThat(zoomed.Y).IsEqualApprox(-floor, 0.001f);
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
            AssertThat(Grip(Fibre(member)).W).IsEqual(1.0f);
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
        player.Get<MicrobeControl>().MovementDirection = Vector3.Back;
        attachment.Update(session.Simulation, 0.25f);
        AssertThat(world.ReadBodyPosition(body).Position.Length()).IsLess(0.01f);

        bag.Compounds[Compound.ATP] = 5;
        attachment.Update(session.Simulation, 0.2f);
        AssertThat(attachment.LastCrawlDistance).IsEqual(0.0f);
        AssertThat(bag.GetCompoundAmount(Compound.ATP)).IsEqual(5.0f);
        attachment.Update(session.Simulation, 0.2f);
        var position = world.ReadBodyPosition(body).Position;
        AssertThat(position.Z).IsEqualApprox(0.96f, 0.001f);
        float cost = 5 - bag.GetCompoundAmount(Compound.ATP);
        float swimming = player.Get<OrganelleContainer>().SwimmingCost() * Constants.BASE_MOVEMENT_ATP_COST;
        AssertThat(cost).IsEqualApprox(swimming * PilusStrength.CrawlCostFraction(2) * 0.4f, 0.00001f);
        AssertThat(cost).IsGreater(0.0f);

        // A partial ATP budget cuts the contraction short and cannot carry over as free motion.
        attachment.Update(session.Simulation, 0.2f);
        bag.Compounds[Compound.ATP] = swimming * PilusStrength.CrawlCostFraction(2) * 0.1f;
        attachment.Update(session.Simulation, 0.2f);
        AssertThat(attachment.LastCrawlDistance).IsEqualApprox(0.24f, 0.001f);
        AssertThat(bag.GetCompoundAmount(Compound.ATP)).IsEqualApprox(0.0f, 0.00001f);
        attachment.Update(session.Simulation, 0.2f);
        AssertThat(attachment.LastCrawlDistance).IsEqualApprox(0.0f, 0.00001f);
        AssertThat(player.Get<Health>().IsEncrusted).IsTrue();
    }

    [TestCase]
    public void CrawlingStopsAtAFissureAndCanReverseWithoutDetaching()
    {
        using var session = new Session(adhesion: 2, locomotion: 5,
            layout: new PilusUpgrades(PilusArrangement.Peritrichous, 6));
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
        int planted = 0;
        for (int i = 0; i < 6; ++i)
        {
            var pad = Grip(Fibre(player, i));
            if (pad.W == 0)
                continue;

            var point = new Vector3(pad.X, 0, pad.Z);
            AssertThat(PilusAttachment.TryGetBedDepth(BiomeType.Vents, point, out float depth)).IsTrue();
            AssertThat(pad.Y).IsEqualApprox(-depth, 0.001f);
            ++planted;
        }

        AssertThat(planted).IsGreater(0);

        player.Get<MicrobeControl>().MovementDirection = Vector3.Left;
        session.Step(6);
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
        AssertThat(Grip(Fibre(cell)).W).IsEqual(1.0f);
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

    private static Vector3 Underside(Entity cell)
    {
        var graphics = cell.Get<SpatialInstance>().GraphicalInstance!;
        var bottom = cell.Get<CellProperties>().CreatedMembrane!.Mesh.GetAabb().Position.Y;
        return graphics.Position + graphics.Basis.Y * bottom;
    }

    private static MeshInstance3D Fibre(Entity cell, int index = 0)
    {
        var pili = (BacterialPilus)cell.Get<OrganelleContainer>().Organelles![1].OrganelleGraphics!;
        return pili.Attachments[index];
    }

    private static Vector4 Grip(MeshInstance3D fibre)
    {
        return fibre.GetInstanceShaderParameter("pilusGrip").AsVector4();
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

        public Session(bool hasPili = true, int adhesion = 5, int locomotion = 0, bool flagellum = false,
            PilusUpgrades? layout = null, bool nucleus = false, MorphologySettings? shape = null)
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
            if (shape.HasValue)
            {
                species.Morphology = shape.Value;
                species.OnEdited();
            }

            if (flagellum)
            {
                var motor = SimulationParameters.Instance.GetOrganelleType("flagellum");
                species.Organelles.Add(new OrganelleTemplate(motor, new Hex(0, 4), 0));
                species.OnEdited();
            }

            if (hasPili)
            {
                if (nucleus)
                {
                    var definition = SimulationParameters.Instance.GetOrganelleType("nucleus");
                    species.Organelles.Add(new OrganelleTemplate(definition, new Hex(0, 5), 0));
                }

                var pili = species.Organelles[1];
                var settings = pili.ModifiableUpgrades = new OrganelleUpgrades();
                settings.CustomUpgradeData = layout;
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
