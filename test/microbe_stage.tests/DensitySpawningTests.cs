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
        patch.UpdateSpeciesGameplayPopulation(player, 100);
        patch.CurrentSnapshot.DensityScale[player] = 5;
        double sectors = 160.0 * 160 * 16 / 9 / Math.Pow(Constants.SPAWN_SECTOR_SIZE, 2);
        AssertThat(Math.Abs(MicrobeSpawner.ExpectedGroups(patch, player) * sectors - 5)).IsLess(0.00001);

        var wild = game.NewMicrobeSpecies("Test", "chain");
        GameWorld.SetInitialSpeciesProperties(wild, new(), new());
        wild.ColonySize = 17;
        patch.AddSpecies(wild, 3);
        patch.CurrentSnapshot.DensityScale[wild] = 0.02;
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
    public void EmptyWaterStaysSampledAcrossSavingAndLoading()
    {
        using var world = new MicrobeWorldSimulation();
        world.ResolveNodeReferences();
        var species = new MicrobeSpecies(2, "Test", "sparse");
        GameWorld.SetInitialSpeciesProperties(species, new(), new());
        var environment = new DummyMicrobeSpawnEnvironment();
        world.SpawnSystem.AddSpawnType(new MicrobeSpawner(species, environment), 0, Constants.MICROBE_SPAWN_RADIUS);
        world.SpawnSystem.Update(1);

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

        loaded.SpawnSystem.AddSpawnType(new MicrobeSpawner(species, environment), 5, Constants.MICROBE_SPAWN_RADIUS);
        loaded.SpawnSystem.Update(1);
        loaded.ProcessDelaySpawnedEntitiesImmediately();
        var cells = new List<Entity>();
        loaded.EntitySystem.Query(new QueryDescription().WithAll<Spawned>(), cells.Add);
        AssertThat(cells).IsEmpty();
    }
}
