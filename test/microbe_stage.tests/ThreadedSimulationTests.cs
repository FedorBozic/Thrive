using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using Components;
using GdUnit4;
using Godot;
using static GdUnit4.Assertions;

[TestSuite]
[RequireGodotRuntime]
public class ThreadedSimulationTests
{
    [TestCase]
    public void DisposedWorld_IsNotRetainedByDebugCameraUpdates()
    {
        var reference = CreateDisposedWorld();
        GC.Collect();
        AssertThat(reference.TryGetTarget(out _)).IsFalse();
    }

    [TestCase]
    public void GeneratedRun_ReportsShapeCreationFailureAndStopsTheGroup()
    {
        var root = new Node3D();
        ((SceneTree)Engine.GetMainLoop()).Root.AddChild(root);
        var clouds = new CompoundCloudSystem();
        root.AddChild(clouds);
        var environment = new DummyMicrobeSpawnEnvironment();
        using var simulation = new MicrobeWorldSimulation { RunAI = false };
        simulation.Init(root, clouds, environment);
        try
        {
            simulation.InitForCurrentGame(GameProperties.StartNewMicrobeGame(environment.WorldSettings));
            simulation.SetSimulationBiome(environment.CurrentBiome);

            // Invoke the generated group directly, independent of the configured thread count and before the
            // debug build's fatal error handler. The shape creator rejects zero size before calling Jolt.
            var run = typeof(MicrobeWorldSimulation).GetMethod("OnProcessFixedWithThreads",
                BindingFlags.Instance | BindingFlags.NonPublic)!.CreateDelegate<Action<float>>(simulation);
            simulation.EntitySystem.Create(new SimpleShapeCreator(SimpleShapeType.Sphere, 0),
                default(PhysicsShapeHolder));

            InvalidOperationException? failure = null;
            try
            {
                run(0.02f);
            }
            catch (InvalidOperationException e)
            {
                failure = e;
            }

            AssertThat(failure?.Message).IsEqual("Size must be greater than 0");
            AssertThrown(() => run(0.02f)).IsInstanceOf<OperationCanceledException>();
        }
        finally
        {
            simulation.FreeNodeResources();
            root.Free();
        }
    }

    // Keep the strong local reference out of the method that checks the world's lifetime.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference<PhysicalWorld> CreateDisposedWorld()
    {
        using var world = PhysicalWorld.Create();
        return new WeakReference<PhysicalWorld>(world);
    }
}
