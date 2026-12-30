using System;
using System.Buffers;
using System.Collections.Generic;
using Arch.Core;
using Components;
using GdUnit4;
using Godot;
using static GdUnit4.Assertions;

[TestSuite]
[RequireGodotRuntime]
public class FilamentPhysicsTests
{
    [TestCase(-65, 20)]
    [TestCase(0, 60)]
    [TestCase(700, 100)]
    public void PoweredFilamentBendsItsCollidersFromRestAndSpendsOnlyAvailableATP(int volume, int length)
    {
        using var entities = ThriveWorld.Create();
        using var world = PhysicalWorld.Create();
        var shape = new MorphologySettings(0, 0, 0, volume).ChangeForm(BacterialForm.Filament) with
        {
            FilamentLength = length,
            Undulation = 100,
        };
        var data = MembraneShapeGenerator.GetThreadSpecificGenerator().GenerateMicrobeShape(
            ArrayPool<Vector2>.Shared.Rent(1), 0, SimulationParameters.Instance.GetMembrane("single"),
            isBacteria: true, morphology: shape);
        AssertThat(data.Hydrodynamics!.BendLimit).IsGreater(0.15f);
        var owner = entities.Create(new CellProperties { IsBacteria = true, Morphology = shape });
        using var initial = PhysicsShape.CreateCylinder(0.5f, 1);
        var body = world.CreateMovingBodyWithAxisLock(initial, Vector3.Zero, Quaternion.Identity, Vector3.Up, true);
        body.SetEntityReference(owner);
        try
        {
            var chain = world.Articulate(body, owner, data, 10000, 1);
            var bag = new CompoundBag(10);
            bag.AddCompound(Compound.ATP, 1.5f * shape.StrokeCost, true);
            AssertThat(chain.PowerStroke(shape, 0, 1, bag)).IsEqual(0.0f);
            AssertThat(chain.PowerStroke(shape, -1, 1, bag)).IsEqualApprox(shape.StrokeThrust, 0.0001f);
            AssertThat(chain.Stroke).IsEqual(-1.0f);
            float peak = 0;
            for (int i = 0; i < 120; ++i)
            {
                world.ProcessPhysics(1 / 60.0f);
                peak = Math.Max(peak, Math.Abs(chain.Offsets[0].X));
            }

            GD.Print($"Active filament length {length} peak offset {peak / shape.HalfWidth} radii");
            AssertThat(peak).IsGreater(0.1f * shape.HalfWidth);
            AssertThat(chain.PowerStroke(shape, 1, 1, bag)).IsEqualApprox(0.5f * shape.StrokeThrust, 0.0001f);
            AssertThat(chain.Stroke).IsEqualApprox(0.5f, 0.0001f);
            AssertThat(chain.PowerStroke(shape, 1, 1, bag)).IsEqual(0.0f);
            AssertThat(chain.Stroke).IsEqual(0.0f);
        }
        finally
        {
            world.DestroyBody(body);
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void PiliOnOppositeLinksFollowTheBendAndKeepTheirContactIndices(bool varied)
    {
        using var entities = ThriveWorld.Create();
        using var world = PhysicalWorld.Create();
        var cell = new CellProperties
        {
            IsBacteria = true,
            AppearanceSample = varied ? 0x00FF4002u : 0u,
            Morphology = new MorphologySettings(80, 0, 0, 270),
        };
        var scale = cell.GetVisualScale();
        var owner = entities.Create(cell);
        var other = entities.Create();
        var data = CreateOutline();
        using var disc = PhysicsShape.CreateCylinder(0.5f, 0.65f);
        using var pilus = PhysicsShape.CreateCylinder(1.15f, 0.25f);
        using var obstacle = PhysicsShape.CreateCylinder(0.5f, 0.45f);
        var body = world.CreateMovingBodyWithAxisLock(disc, Vector3.Zero, Quaternion.Identity, Vector3.Up, true);
        body.SetEntityReference(owner);
        var anchor = new Vector3(1.3f, 0, 5.2f);
        var orientation = new Quaternion(Vector3.Back, MathF.PI / 2);
        var center = (anchor + Vector3.Right) * scale;
        var chain = world.Articulate(body, owner, data, 10000 + 2 * pilus.GetMass(), 1,
        [
            new FilamentPhysics.Pilus(pilus, -anchor, -center, orientation),
            new FilamentPhysics.Pilus(pilus, anchor, center, orientation),
        ]);
        var contacts = new CollisionManagement { RecordingBody = body };
        contacts.ActiveCollisions = world.BodyStartCollisionRecording(body, 8, out contacts.ActiveCollisionCountPtr);
        var rock = world.CreateStaticBody(obstacle, new Vector3(2.95f, 0, center.Z), Quaternion.Identity);
        rock.SetEntityReference(other);
        var extra = new MicrobePhysicsExtraData { MicrobeShapesCount = 1, PilusCount = 2 };
        bool hit = false;
        float bend = 0;
        try
        {
            world.ApplyBodyMicrobeControl(body, Vector3.Right * 650, Quaternion.Identity, 0.3f);
            for (int step = 0; step < 45; ++step)
            {
                world.ProcessPhysics(1.0f / 60);
                int count = contacts.GetActiveCollisions(out var collisions);
                for (int i = 0; i < count; ++i)
                {
                    ref var contact = ref collisions![i];
                    AssertThat(contact.SecondEntity == other).IsTrue();
                    if (!extra.IsSubShapePilus(contact.FirstSubShapeData))
                        continue;

                    AssertThat(contact.FirstSubShapeData).IsEqual(2U);
                    hit = true;
                }

                var pose = chain.DeformPilus(new Transform3D(Basis.Identity, anchor));
                var root = world.ReadBodyPosition(body);
                float offset = anchor.Dot(data.Hydrodynamics!.Axis) * chain.LinkScale;
                int middle = chain.Bodies.Length / 2;
                int index = Math.Clamp(middle + (int)MathF.Round(offset), 0, chain.Bodies.Length - 1);
                var link = world.ReadBodyPosition(chain.Bodies[index]);
                var local = center - data.Hydrodynamics!.Axis * ((index - middle) *
                    scale.Z / chain.LinkScale);
                var visual = root.Position + root.Rotation * ((pose * Vector3.Right) * scale);
                AssertThat(visual.DistanceTo(link.Position + link.Rotation * local)).IsLess(0.002f);
                bend = Math.Max(bend, pose.Origin.DistanceTo(anchor));
            }

            AssertThat(hit).IsTrue();
            AssertThat(bend).IsGreater(0.1f);
            world.ChangeBodyShape(body, disc);
            AssertThat(chain.Removed).IsTrue();
        }
        finally
        {
            world.DestroyBody(rock);
            world.DestroyBody(body);
        }
    }

    [TestCase]
    public void BroadsideContactBendsLinksAndReleasesAfterObstacleRemoval()
    {
        using var entities = ThriveWorld.Create();
        using var world = PhysicalWorld.Create();
        var owner = entities.Create();
        var other = entities.Create();
        var data = CreateOutline();
        using var initial = PhysicsShape.CreateCylinder(0.5f, 1);
        using var obstacle = PhysicsShape.CreateCylinder(1, 0.85f);
        var body = world.CreateMovingBodyWithAxisLock(initial, Vector3.Zero, Quaternion.Identity, Vector3.Up, true);
        body.SetEntityReference(owner);
        world.SetDamping(body, Constants.MICROBE_PHYSICS_DAMPING);
        var chain = world.Articulate(body, owner, data, 10000, 1);
        var contacts = new CollisionManagement { RecordingBody = body };
        contacts.ActiveCollisions = world.BodyStartCollisionRecording(body, 8, out contacts.ActiveCollisionCountPtr);
        var rock = world.CreateStaticBody(obstacle, new Vector3(2.4f, 0, 1.65f), Quaternion.Identity);
        rock.SetEntityReference(other);
        bool tipContact = false;
        float maxBend = 0;
        float maxStretch = 0;

        try
        {
            world.ApplyBodyMicrobeControl(body, Vector3.Right * 650, Quaternion.Identity, 0.3f);
            for (int step = 0; step < 90; ++step)
            {
                world.ProcessPhysics(1.0f / 60);
                int count = contacts.GetActiveCollisions(out var collisions);
                for (int i = 0; i < count; ++i)
                {
                    AssertThat(collisions![i].SecondEntity == other).IsTrue();
                    if (chain.ExtraContacts > 0)
                        tipContact = true;
                }

                for (int i = 1; i < chain.Bodies.Length; ++i)
                {
                    var a = world.ReadBodyPosition(chain.Bodies[i - 1]).Position;
                    var b = world.ReadBodyPosition(chain.Bodies[i]).Position;
                    float ratio = a.DistanceTo(b) * chain.LinkScale / Constants.BACTERIA_CELL_SCALE;
                    maxStretch = Math.Max(maxStretch, Math.Abs(ratio - 1));
                    maxBend = Math.Max(maxBend, Math.Abs(chain.Offsets[i].X));
                }
            }

            world.DestroyBody(rock);
            world.DisableMicrobeBodyControl(body);
            world.SetOnlyBodyVelocity(body, Vector3.Zero);
            for (int step = 0; step < 180; ++step)
                world.ProcessPhysics(1.0f / 60);

            GD.Print($"Filament peak offset {maxBend}, joint error {maxStretch}, tip contact {tipContact}, " +
                $"settled offset {chain.Offsets[0].X}");
            AssertThat(tipContact).IsTrue();
            AssertThat(maxBend).IsGreater(0.3f);
            AssertThat(maxStretch).IsLess(0.15f);
            AssertThat(Math.Abs(chain.Offsets[0].X)).IsLess(0.2f);

            world.DetachBody(body);
            AssertThat(chain.Bodies[0].IsDetached).IsTrue();
            world.AddBody(body);
            world.SetBodyPosition(body, Vector3.Right * 20);
            AssertThat(world.ReadBodyPosition(chain.Bodies[0]).Position.X).IsEqual(20.0f);
            world.ChangeBodyShape(body, initial);
            AssertThat(chain.Bodies[0].IsDisposed).IsTrue();

            world.DetachBody(body);
            var rebuilt = world.Articulate(body, owner, data, 10000, 1);
            AssertThat(rebuilt.Bodies[0].IsDetached).IsTrue();
            world.AddBody(body);
            AssertThat(rebuilt.Bodies[0].IsDetached).IsFalse();
        }
        finally
        {
            if (!rock.IsDisposed)
                world.DestroyBody(rock);

            world.DestroyBody(body);
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ImmediateChangesFinishPhysicsStartedThroughThePhysicalWorld(bool stopRecording)
    {
        using var simulation = new MicrobeWorldSimulation();
        var world = simulation.PhysicalWorld;
        var owner = simulation.EntitySystem.Create();
        using var disc = PhysicsShape.CreateCylinder(0.5f, 0.65f);
        var body = simulation.CreateMovingBodyWithAxisLock(disc, Vector3.Zero, Quaternion.Identity, Vector3.Up, true);
        body.SetEntityReference(owner);
        var chain = world.Articulate(body, owner, CreateOutline(), 10000, 1);

        if (stopRecording)
            world.BodyStartCollisionRecording(body, 4, out _);

        // The first dispatch accumulates time without stepping. A repeated wait must retain that result.
        world.SetPhysicsTimestep(1.0f / 30);
        world.ProcessPhysicsOnBackgroundThread(1.0f / 60);
        simulation.ProcessDelaySpawnedEntitiesImmediately();
        AssertThat(world.WaitUntilPhysicsRunEnds()).IsFalse();

        // Only the managed joint solve populates all the offsets. This detects a missing wait even if Jolt
        // has already finished by the time we get back to the simulation.
        AssertThat(chain.Offsets[1].Z).IsEqual(0.0f);
        world.ProcessPhysicsOnBackgroundThread(1.0f / 60);
        try
        {
            if (stopRecording)
            {
                world.BodyStopCollisionRecording(body);
            }
            else
            {
                simulation.CreateEmptyEntity([typeof(WorldPosition)]);
            }

            AssertThat(chain.Offsets[1].Z).IsEqual(chain.LinkScale);
            AssertThat(world.WaitUntilPhysicsRunEnds()).IsTrue();
        }
        finally
        {
            world.WaitUntilPhysicsRunEnds();
        }
    }

    [TestCase]
    public void ShearMovesThePolesInOppositeDirectionsAndTransfersMomentum()
    {
        using var entities = ThriveWorld.Create();
        using var world = PhysicalWorld.Create();
        var owner = entities.Create();
        using var disc = PhysicsShape.CreateCylinder(0.5f, 0.65f);
        var body = world.CreateMovingBodyWithAxisLock(disc, Vector3.Zero, Quaternion.Identity, Vector3.Up, true);
        body.SetEntityReference(owner);
        var chain = world.Articulate(body, owner, CreateOutline(), 10000, 1);
        var neighbour = world.CreateMovingBodyWithAxisLock(disc, new Vector3(1.85f, 0, 2.5f),
            Quaternion.Identity, Vector3.Up, true);
        neighbour.SetEntityReference(entities.Create());
        try
        {
            for (int i = 0; i < 60; ++i)
            {
                chain.ApplyCurrents(static p => new Vector2(p.Y * 0.45f, 0), 1200);
                world.ProcessPhysicsOnBackgroundThread(1.0f / 60);
                world.WaitUntilPhysicsRunEnds();
            }

            var a = world.ReadBodyPosition(chain.Bodies[0]).Position;
            var b = world.ReadBodyPosition(chain.Bodies[^1]).Position;
            AssertThat(a.X * b.X).IsLess(0.0f);
            AssertThat(world.ReadBodyPosition(neighbour).Position.X).IsGreater(1.9f);
        }
        finally
        {
            world.DestroyBody(neighbour);
            world.DestroyBody(body);
        }
    }

    [TestCase]
    public void CompactRosetteDoesNotBecomeAChain()
    {
        using var entities = ThriveWorld.Create();
        using var disc = PhysicsShape.CreateCylinder(0.5f, 0.65f);
        var members = new Entity[7];
        var parts = new List<(PhysicsShape, Vector3, Quaternion)>();
        for (int i = 0; i < members.Length; ++i)
        {
            members[i] = entities.Create();
            var offset = i == 0 ? Vector3.Zero : new Quaternion(Vector3.Up, i * MathF.Tau / 6) * Vector3.Right;
            parts.Add((disc, offset, Quaternion.Identity));
        }

        AssertThat(new FilamentPhysics.ColonyLayout(members, Vector3.Back).Prepare(parts)).IsFalse();
    }

    [TestCase(5)]
    [TestCase(8)]
    public void ColonyJointsTrackSwimmingShearAndIndividualContacts(int count)
    {
        using var entities = ThriveWorld.Create();
        using var world = PhysicalWorld.Create();
        var members = new Entity[count];
        using var disc = PhysicsShape.CreateCylinder(0.5f, 0.65f);
        var parts = new List<(PhysicsShape, Vector3, Quaternion)>();
        for (int i = 0; i < count; ++i)
        {
            members[i] = entities.Create();
            int pair = (i + 1) / 2;
            float offset = pair * (i % 2 == 0 ? -1.25f : 1.25f);
            parts.Add((disc, Vector3.Back * offset, Quaternion.Identity));
        }

        var layout = new FilamentPhysics.ColonyLayout(members, Vector3.Back);
        AssertThat(layout.Prepare(parts)).IsTrue();
        using var initial = PhysicsShape.CreateCombinedShapeStatic(parts);
        var root = world.CreateMovingBodyWithAxisLock(initial, Vector3.Zero, Quaternion.Identity, Vector3.Up, true);
        root.SetEntityReference(members[0]);
        world.SetDamping(root, Constants.MICROBE_PHYSICS_DAMPING);
        var chain = world.ArticulateColony(root, members[0], layout);
        var contacts = new CollisionManagement { RecordingBody = root };
        contacts.ActiveCollisions = world.BodyStartCollisionRecording(root, 12, out contacts.ActiveCollisionCountPtr);
        var neighbour = world.CreateMovingBodyWithAxisLock(disc, new Vector3(25, 0, 0), Quaternion.Identity,
            Vector3.Up, true);
        var other = entities.Create();
        neighbour.SetEntityReference(other);
        var reverse = new CollisionManagement { RecordingBody = neighbour };
        reverse.ActiveCollisions = world.BodyStartCollisionRecording(neighbour, 12,
            out reverse.ActiveCollisionCountPtr);

        try
        {
            const float delta = 1.0f / 60;
            float bend = 0;
            float error = 0;
            world.ApplyBodyMicrobeControl(root, Vector3.Forward * 650, Quaternion.Identity, 0.3f);
            for (int i = 0; i < 60; ++i)
            {
                world.ProcessPhysics(delta);
                bend = Math.Max(bend, Math.Abs(layout.Poses[^1].Origin.X - layout.Poses[layout.RootIndex].Origin.X));
            }

            GD.Print($"Colony swim deflection {bend}");
            AssertThat(bend).IsGreater(0.025f);
            world.DisableMicrobeBodyControl(root);
            world.SetBodyPositionAndRotation(root, Vector3.Zero, Quaternion.Identity);
            world.SetOnlyBodyVelocity(root, Vector3.Zero);
            for (int i = 0; i < 45; ++i)
            {
                chain.ApplyCurrents(static p => new Vector2(p.Y * 0.45f, 0), 1200);
                world.ProcessPhysicsOnBackgroundThread(delta);
                world.WaitUntilPhysicsRunEnds();
            }

            AssertThat(layout.Poses[0].Origin.X * layout.Poses[^1].Origin.X).IsLess(0.0f);
            world.SetBodyPositionAndRotation(root, Vector3.Zero, Quaternion.Identity);
            world.SetOnlyBodyVelocity(root, Vector3.Zero);
            world.SetBodyPosition(neighbour, layout.Rest(count - 1) + Vector3.Right * 1.8f);
            world.SetOnlyBodyVelocity(neighbour, Vector3.Left * 5);
            bool hit = false;
            bool reverseHit = false;
            int tip = count - 1 - count % 2;
            for (int step = 0; step < 60; ++step)
            {
                world.ProcessPhysics(delta);
                int forwardCount = contacts.GetActiveCollisions(out var forward);
                for (int j = 0; j < forwardCount; ++j)
                {
                    AssertThat(forward![j].SecondEntity).IsEqual(other);
                    hit |= forward[j].FirstSubShapeData == tip;
                }

                int reverseCount = reverse.GetActiveCollisions(out var back);
                for (int j = 0; j < reverseCount; ++j)
                {
                    reverseHit |= back![j].SecondEntity == members[0] &&
                        back[j].SecondSubShapeData == tip;
                }

                for (int i = 1; i < count; ++i)
                {
                    var a = layout.Poses[i - 1].Origin;
                    var b = layout.Poses[i].Origin;
                    error = Math.Max(error, Math.Abs(a.DistanceTo(b) - 1.25f));
                    AssertThat(world.ReadBodyPosition(chain.Bodies[i]).Position.IsEqualApprox(b)).IsTrue();
                }
            }

            GD.Print($"Colony joint error {error}, contact {hit}, incoming {reverseHit}");
            AssertThat(hit && reverseHit).IsTrue();
            AssertThat(error).IsLess(0.1f);
            world.ChangeBodyShape(root, disc);
            AssertThat(chain.Bodies[0].IsDisposed).IsTrue();
        }
        finally
        {
            world.DestroyBody(neighbour);
            world.DestroyBody(root);
        }
    }

    private static MembranePointData CreateOutline()
    {
        var positions = ArrayPool<Vector2>.Shared.Rent(1);

        var generator = MembraneShapeGenerator.GetThreadSpecificGenerator();
        return generator.GenerateMicrobeShape(positions, 0, SimulationParameters.Instance.GetMembrane("single"),
            isBacteria: true, morphology: new MorphologySettings(80, 0, 0, 270));
    }
}
