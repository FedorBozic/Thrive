using System;
using System.Buffers;
using Components;
using GdUnit4;
using Godot;
using static GdUnit4.Assertions;

[TestSuite]
[RequireGodotRuntime]
public class FilamentPhysicsTests
{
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

    private static MembranePointData CreateOutline()
    {
        var positions = ArrayPool<Vector2>.Shared.Rent(7);
        for (int i = 0; i < 7; ++i)
            positions[i] = new Vector2(0, (i - 3) * 1.7f);

        var generator = MembraneShapeGenerator.GetThreadSpecificGenerator();
        return generator.GenerateMicrobeShape(positions, 7, SimulationParameters.Instance.GetMembrane("single"),
            isBacteria: true);
    }
}
