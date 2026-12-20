using System.Linq;
using System.Threading.Tasks;
using AutoEvo;
using GdUnit4;
using Godot;
using Systems;
using static GdUnit4.Assertions;

[TestSuite]
[RequireGodotRuntime]
public class OrganicGraveyardTests
{
    [TestCase]
    public void LooseFragmentsFollowParticleStockAndRespectDepthSettings()
    {
        var floc = new OrganicFloc();
        int sparse = 0;
        int full = 0;
        int flat = 0;
        for (long seed = 101; seed <= 116; ++seed)
        {
            using var empty = floc.BuildFragments(seed, Vector3.Zero, 42, 0, false, true, false);
            AssertThat(empty == null).IsTrue();
            using var few = floc.BuildFragments(seed, Vector3.Zero, 42, 12, false, true, false);
            using var many = floc.BuildFragments(seed, Vector3.Zero, 42, 400, false, true, false);
            using var focused = floc.BuildFragments(seed, Vector3.Zero, 42, 400, false, false, false);
            using var zoomed = floc.BuildFragments(seed, Vector3.Zero, 42, 400, false, true, true);
            AssertThat(many!.InstanceCount).IsEqual(zoomed!.InstanceCount);
            sparse += few?.InstanceCount ?? 0;
            full += many.InstanceCount;
            flat += focused?.InstanceCount ?? 0;
        }

        AssertThat(sparse).IsGreater(0);
        AssertThat(full).IsGreater(sparse);
        AssertThat(flat).IsGreater(0);
        AssertThat(flat).IsLess(full);
    }

    [TestCase]
    public void StageFiltersLegacyMineralsWithoutSuppressingBiologicalMaterial()
    {
        var parameters = SimulationParameters.Instance;
        var vents = parameters.GetBiome("aavolcanic_vent").Conditions.Chunks;
        foreach (var name in new[]
        {
            "ironSmallChunk", "ironBigChunk", "sulfurSmallChunk", "sulfurMediumChunk", "sulfurLargeChunk",
            "phosphateSmallChunk", "phosphateBigChunk", "radioactiveChunk",
        })
        {
            AssertThat(PatchManager.IsFloatingMineral(vents[name].Name)).IsTrue();
        }

        var events = parameters.GetBiome("patchEventTemplateBiome").Conditions.Chunks;
        AssertThat(PatchManager.IsFloatingMineral(events["meteorRadioactiveChunk"].Name)).IsTrue();
        var deep = parameters.GetBiome("mesopelagic").Conditions.Chunks;
        AssertThat(PatchManager.IsFloatingMineral(deep["marineSnow"].Name)).IsFalse();
        AssertThat(PatchManager.IsFloatingMineral(vents["floatingToxin"].Name)).IsFalse();
    }

    [TestCase]
    public void RicherSamplesRetainExistingSitesWithoutCreatingExtraMass()
    {
        int sparse = 0;
        int rich = 0;
        for (int z = -10; z < 10; ++z)
        {
            for (int x = -10; x < 10; ++x)
            {
                var tile = new Vector2I(x, z);
                var small = OrganicGraveyards.Sample(101, tile, 15, null);
                var large = OrganicGraveyards.Sample(101, tile, 400, null);
                if (large is { } deposit)
                {
                    ++rich;
                    AssertThat(deposit.Particles).IsGreater(0.0);
                    AssertThat(deposit.Particles).IsLessEqual(400.0);
                    AssertThat(OrganicGraveyards.Sample(202, tile, 400, null)?.Key != deposit.Key).IsTrue();
                }

                if (small is not { } original)
                    continue;

                ++sparse;
                AssertThat(large?.Key == original.Key).IsTrue();
                AssertThat(large?.Position == original.Position).IsTrue();
                AssertThat(large?.Particles > original.Particles).IsTrue();
            }
        }

        AssertThat(sparse).IsGreater(0);
        AssertThat(rich).IsGreater(sparse);
    }

    [TestCase]
    public void VentDepositsUseExposedWallFacesAndAvoidSolidRock()
    {
        using var simulation = new MicrobeWorldSimulation();
        simulation.ResolveNodeReferences();
        var terrain = simulation.MicrobeTerrainSystem;
        var biome = SimulationParameters.Instance.GetBiome("aavolcanic_vent");
        terrain.SetPatch(new Patch(new LocalizedString("Test"), 1, biome, BiomeType.Vents,
            new PatchSnapshot((BiomeConditions)biome.Conditions.Clone(), biome.Background), 101));
        terrain.PrepareVentWalls(simulation, Vector3.Zero);
        int anchored = 0;
        for (int x = -5; x < 5; ++x)
        {
            for (int z = -5; z < 5; ++z)
            {
                var site = OrganicGraveyards.Sample(101, new Vector2I(x, z), 400, terrain.Walls);
                if (site is not { } deposit)
                    continue;

                AssertThat(VentGeology.IsSolid(deposit.Position)).IsFalse();
                if (deposit.Normal == Vector3.Zero)
                    continue;

                ++anchored;
                AssertThat(terrain.Walls.TryFindSurface(deposit.Position, 1.26f, out _, out _)).IsTrue();
            }
        }

        AssertThat(anchored).IsGreater(0);
    }

    [TestCase]
    public async Task StreamingRecreatesTheSameSitesAndLeavesTheSnapshotAlone()
    {
        var biome = SimulationParameters.Instance.GetBiome("default");
        var patch = new Patch(new LocalizedString("Test"), 1, biome, BiomeType.Epipelagic,
            new PatchSnapshot((BiomeConditions)biome.Conditions.Clone(), biome.Background), 101);
        var residents = new OrganicGraveyards();
        using var world = ThriveWorld.Create();
        using var currents = new FluidCurrentsSystem(world, 0);
        var walls = new VentWalls();
        var camera = Vector3.Up * 12;
        var tree = (SceneTree)Engine.GetMainLoop();
        try
        {
            tree.Root.AddChild(residents);
            residents.SetPatch(patch);
            residents.Update(camera, currents, walls, false, 1);
            AssertThat(residents.GetChildCount()).IsEqual(0);

            var stock = new OrganicReservoir.Stock(250, 400);
            patch.CurrentSnapshot.OrganicMatter = stock;
            patch.AddSpecies(SimulationCacheTestFixtures.CreateMicrobe(2, "Algae", "single", "chromatophore"), 80);
            residents.SetPatch(patch);
            residents.Update(camera, currents, walls, false, 1);
            var start = residents.GetChildren().Cast<MultiMeshInstance3D>()
                .ToDictionary(n => n.Position, n => n.Multimesh.InstanceCount);
            AssertThat(start.Count).IsGreater(0);

            residents.Update(camera * 3, currents, walls, false, 1);
            foreach (var node in residents.GetChildren().Cast<MultiMeshInstance3D>())
            {
                if (start.TryGetValue(node.Position, out int count))
                    AssertThat(node.Multimesh.InstanceCount).IsEqual(count);
            }

            residents.Update(camera + Vector3.Left * 680, currents, walls, false, 1);
            residents.Update(camera, currents, walls, true, 1);
            AssertThat(residents.GetChildCount()).IsEqual(start.Count);
            foreach (var node in residents.GetChildren().Cast<MultiMeshInstance3D>())
                AssertThat(node.Multimesh.InstanceCount).IsEqual(start[node.Position]);

            AssertThat(residents.Material.GetShaderParameter("chemicalView").AsBool()).IsTrue();
            AssertThat(patch.CurrentSnapshot.OrganicMatter == stock).IsTrue();

            patch.CurrentSnapshot.OrganicMatter = new OrganicReservoir.Stock(400, 0);
            residents.SetPatch(patch);
            residents.Update(camera, currents, walls, true, 1);
            AssertThat(residents.GetChildCount()).IsEqual(0);
        }
        finally
        {
            residents.Free();
        }

        // Streamed sites detach immediately but leave Godot's deletion queue at the end of the frame.
        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }
}
