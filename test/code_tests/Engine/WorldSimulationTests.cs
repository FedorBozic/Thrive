namespace ThriveTest.Engine.Tests;

using System;
using System.Reflection;
using Arch.Core;
using Components;
using SharedBase.Archive;
using Xunit;

public class WorldSimulationTests
{
    [Fact]
    public void FixedUpdate_WaitsBeforePlayingCommandsAndDestroyingEntities()
    {
        using var world = new TrackedWorld();
        var entity = world.CreateEmptyEntity([typeof(WorldPosition)]);
        world.ProcessAll(0.02f);

        world.QueueSpawn();
        world.QueueSpawn();
        world.DestroyEntity(entity);

        // A render-only frame must leave both the physics step and the structural changes pending.
        Assert.False(world.ProcessAll(0.001f));
        Assert.True(world.PhysicsRunning);
        Assert.Equal(1, world.EntitySystem.Size);

        Assert.True(world.ProcessAll(0.02f));
        Assert.Equal(1, world.EntityCountAtWait);
        Assert.False(world.DestroyedDuringPhysics);
        Assert.Equal(2, world.EntitySystem.Size);
        Assert.True(world.PhysicsRunning);
    }

    [Fact]
    public void FailedUpdate_DoesNotAllowImmediatePlaybackOfPartialChanges()
    {
        using var world = new TrackedWorld();
        world.CreateEmptyEntity([typeof(WorldPosition)]);
        world.QueueSpawn();

        // Enter the state after the workers have joined without invoking the debug build's Godot quit handler.
        typeof(WorldSimulation).GetField("fixedUpdateFailed", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(world, true);

        Assert.False(world.ProcessAll(0.02f));
        Assert.False(world.PhysicsRunning);
        Assert.Throws<InvalidOperationException>(() => world.ProcessDelaySpawnedEntitiesImmediately());
        Assert.Throws<InvalidOperationException>(() => world.DestroyAllEntities());
        Assert.Throws<InvalidOperationException>(() => world.CreateEmptyEntity([typeof(WorldPosition)]));
        Assert.Equal(1, world.EntitySystem.Size);
    }

    [Fact]
    public void DestroyAllEntities_WaitsBeforeFlushingAndRemovingBodies()
    {
        using var world = new TrackedWorld();
        world.CreateEmptyEntity([typeof(WorldPosition)]);
        world.ProcessAll(0.02f);
        world.QueueSpawn();

        world.DestroyAllEntities();

        Assert.Equal(1, world.EntityCountAtWait);
        Assert.False(world.DestroyedDuringPhysics);
        Assert.False(world.PhysicsRunning);
        Assert.Equal(0, world.EntitySystem.Size);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ImmediateSpawn_WaitsBeforeCreatingEntity(bool deferred)
    {
        using var world = new TrackedWorld();
        world.ProcessAll(0.02f);

        if (deferred)
        {
            world.QueueSpawn();
            world.ProcessDelaySpawnedEntitiesImmediately();
        }
        else
        {
            world.CreateEmptyEntity([typeof(WorldPosition)]);
        }

        Assert.Equal(0, world.EntityCountAtWait);
        Assert.False(world.PhysicsRunning);
        Assert.Equal(1, world.EntitySystem.Size);
    }

    // Keep a step outstanding until the simulation explicitly waits, independent of native thread timing.
    private sealed class TrackedWorld : WorldSimulation
    {
        public TrackedWorld()
        {
            disableComponentChecking = true;
            ResolveNodeReferences();
            OnInitialized();
        }

        public override ushort CurrentArchiveVersion => 1;
        public override ArchiveObjectType ArchiveObjectType => default;

        public bool PhysicsRunning { get; private set; }
        public bool DestroyedDuringPhysics { get; private set; }
        public int EntityCountAtWait { get; private set; } = -1;

        public void QueueSpawn()
        {
            var recorder = StartRecordingEntityCommands();
            CreateEntityDeferred(recorder, [typeof(WorldPosition)]);
            FinishRecordingEntityCommands(recorder);
        }

        public override bool HasSystemsWithPendingOperations() => false;

        public override void WriteToArchive(ISArchiveWriter writer)
        {
            throw new NotSupportedException();
        }

        protected override void InitSystemsEarly()
        {
        }

        protected override void OnStartPhysicsRunIfTime(float delta)
        {
            PhysicsRunning = true;
        }

        protected override void WaitForStartedPhysicsRun()
        {
            if (PhysicsRunning)
                EntityCountAtWait = EntitySystem.Size;

            PhysicsRunning = false;
        }

        protected override void OnEntityDestroyed(in Entity entity)
        {
            DestroyedDuringPhysics |= PhysicsRunning;
            base.OnEntityDestroyed(entity);
        }

        protected override void OnProcessFixedLogic(float delta)
        {
        }

        protected override void OnProcessFrameLogic(float delta)
        {
        }
    }
}
