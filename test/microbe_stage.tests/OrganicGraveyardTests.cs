using System.Collections.Generic;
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
    [TestCase("Cytoplasm", MarineSnow.Form.Detritus)]
    [TestCase("Chloroplast", MarineSnow.Form.Algae)]
    [TestCase("Flagellum", MarineSnow.Form.Fibres)]
    public void SnowSharesGeometryButDissolvesEachChunkIndependently(string donor, MarineSnow.Form expected)
    {
        var template = SimulationParameters.Instance.GetBiome("mesopelagic").Conditions.Chunks["marineSnow"];
        var source = template.Meshes.Single(m => m.ScenePath.GetFile() == donor + ".tscn");
        var scene = GD.Load<PackedScene>(MarineSnow.FromSource(source.ScenePath).ScenePath);
        var first = scene.Instantiate<MarineSnow>();
        var second = scene.Instantiate<MarineSnow>();
        try
        {
            var root = ((SceneTree)Engine.GetMainLoop()).Root;
            root.AddChild(first);
            root.AddChild(second);
            AssertThat(first.Source).IsEqual(expected);
            AssertThat(first.Multimesh.InstanceCount).IsGreater(0);
            AssertThat(first.Multimesh == second.Multimesh).IsTrue();

            var materials = new List<ShaderMaterial>();
            AssertThat(first.GetMaterial(materials)).IsTrue();
            AssertThat(second.GetMaterial(materials)).IsTrue();
            AssertThat(materials.Count).IsEqual(2);
            materials[0].SetShaderParameter("dissolveValue", 0.65f);
            AssertThat(materials[0].GetShaderParameter("dissolveValue").AsSingle()).IsEqual(0.65f);
            AssertThat(materials[1].GetShaderParameter("dissolveValue").AsSingle()).IsEqual(0.0f);
        }
        finally
        {
            first.Free();
            second.Free();
        }
    }

    [TestCase(129)]
    [TestCase(371)]
    public void AggregateRemainsStayInTheirContactLobesAcrossPresets(int seed)
    {
        var site = new ParticulateOrganics.Deposit(seed, Vector3.Zero, Vector3.Zero, 1, false);
        var lobes = new ParticulateOrganics.Lobe[ParticulateOrganics.MaxLobes];
        int count = ParticulateOrganics.Lobes(site, lobes, out _);
        var floc = new OrganicFloc();
        using var full = floc.Build(site, false, false);
        using var low = floc.Build(site, true, true);
        AssertThat(low.InstanceCount).IsLess(full.InstanceCount);

        // Reconstruct the shader's part index after depth sorting. Every edible lobe must
        // have both gel and cellular remains, even with no local species to draw from.
        var remains = new HashSet<(int Part, OrganicFloc.Kind Kind, Vector3 Position)>();
        foreach (var mesh in new[] { full, low })
        {
            var gel = new int[count];
            var cells = new int[count];

            // The headless renderer returns defaults for individual instance colours. Read
            // the packed transform, colour and custom data from the upload instead.
            var buffer = mesh.Buffer;
            AssertThat(buffer.Length).IsEqual(mesh.InstanceCount * 20);
            for (int i = 0; i < buffer.Length; i += 20)
            {
                int part = (int)System.MathF.Round(buffer[i + 15] * 16);
                var kind = (OrganicFloc.Kind)buffer[i + 16];
                if (kind == OrganicFloc.Kind.Matrix)
                {
                    ++gel[part];
                }
                else if (kind is OrganicFloc.Kind.Husk or OrganicFloc.Kind.Shred or OrganicFloc.Kind.Organelle)
                {
                    ++cells[part];
                    var piece = (part, kind, new Vector3(buffer[i + 3], buffer[i + 7], buffer[i + 11]));
                    if (mesh == full)
                    {
                        remains.Add(piece);
                    }
                    else
                    {
                        AssertThat(remains.Remove(piece)).IsTrue();
                    }
                }
            }

            AssertThat(gel.Min()).IsGreater(1);
            AssertThat(cells.Min()).IsGreater(0);
        }

        AssertThat(remains.Count).IsEqual(0);
    }

    [TestCase]
    public void LooseFragmentsRespectAllocatedCountAndDepthSettings()
    {
        var floc = new OrganicFloc();
        int sparse = 0;
        int full = 0;
        int flat = 0;
        for (long seed = 101; seed <= 116; ++seed)
        {
            using var empty = floc.BuildFragments(seed, Vector3.Zero, 0, false, true, false);
            AssertThat(empty == null).IsTrue();
            using var few = floc.BuildFragments(seed, Vector3.Zero, 1, false, true, false);
            using var many = floc.BuildFragments(seed, Vector3.Zero, 10, false, true, false);
            using var focused = floc.BuildFragments(seed, Vector3.Zero, 10, false, false, false);
            using var zoomed = floc.BuildFragments(seed, Vector3.Zero, 10, false, true, true);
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
        var poor = new ParticulateOrganics(101, 15);
        var abundant = new ParticulateOrganics(101, 400);
        var different = new ParticulateOrganics(202, 400);
        int sparse = 0;
        int rich = 0;
        for (int z = -30; z < 30; ++z)
        {
            for (int x = -30; x < 30; ++x)
            {
                var tile = new Vector2I(x, z);
                var small = poor.Sample(tile, null).Site;
                var large = abundant.Sample(tile, null).Site;
                if (large is { } deposit)
                {
                    ++rich;
                    AssertThat(deposit.Biomass).IsGreater(0.0).IsLessEqual(1.0);
                    AssertThat(different.Sample(tile, null).Site?.Key != deposit.Key).IsTrue();
                }

                if (small is not { } original)
                    continue;

                ++sparse;
                AssertThat(large?.Key == original.Key).IsTrue();
                AssertThat(large?.Position == original.Position).IsTrue();
                AssertThat(large?.Biomass > original.Biomass).IsTrue();
            }
        }

        AssertThat(sparse).IsGreater(0);
        AssertThat(rich).IsGreater(sparse);
    }

    [TestCase(0.0)]
    [TestCase(0.001)]
    [TestCase(3.9)]
    [TestCase(310.0)]
    [TestCase(100000.0)]
    public void WaterBudgetIncludesSnowLooseFragmentsAndUnresolvedMatter(double concentration)
    {
        var snow = SimulationParameters.Instance.GetBiome("mesopelagic").Conditions.Chunks["marineSnow"];
        var deep = new ParticulateOrganics(101, concentration, snow);
        var shallow = deep with { Snow = null };
        const int side = ParticulateOrganics.BlockSide;
        double area = System.Math.Pow(side * ParticulateOrganics.Spacing, 2);
        double expected = concentration * 0.01 * area / MicrobeSpawner.ReferenceArea;
        int chunks = 0;
        int deposits = 0;
        for (int block = -10; block <= 10; ++block)
        {
            double mass = 0;
            for (int z = 0; z < side; ++z)
            {
                for (int x = 0; x < side; ++x)
                {
                    var tile = new Vector2I(block * side + x, -block * side + z);
                    var sample = deep.Sample(tile, null);
                    var other = shallow.Sample(tile, null);
                    AssertThat(sample.Fragments).IsGreaterEqual(0).IsLessEqual(10);
                    AssertThat(sample.FragmentBiomass).IsEqual(other.FragmentBiomass);
                    AssertThat(sample.Site?.Biomass == other.Site?.Biomass).IsTrue();
                    mass += sample.FragmentBiomass + sample.Dispersed;
                    if (sample.Site is not { } site)
                        continue;

                    AssertThat(other.Site?.IsSnow == false).IsTrue();
                    if (site.IsSnow)
                    {
                        ++chunks;
                        var chunk = deep.CreateSnow(site.Biomass);
                        float glucose = chunk.Compounds![Compound.Glucose].Amount;
                        mass += glucose / MicrobeSpecies.StructuralGlucose(1);
                        AssertThat(chunk.Compounds[Compound.Ammonia].Amount).IsEqualApprox(glucose / 2, 1e-6f);
                        AssertThat(chunk.Compounds[Compound.Phosphates].Amount).IsEqualApprox(glucose / 2, 1e-6f);
                        AssertThat(chunk.VentAmount).IsEqualApprox(glucose / 120, 1e-6f);
                    }
                    else
                    {
                        ++deposits;
                        mass += site.Biomass;
                    }
                }
            }

            AssertThat(System.Math.Abs(mass - expected)).IsLess(System.Math.Max(1e-12, expected * 1e-7));
        }

        AssertThat(snow.Compounds![Compound.Glucose].Amount).IsEqual(120.0f);
        if (concentration >= 310)
        {
            AssertThat(chunks).IsGreater(0);
            AssertThat(deposits).IsGreater(0);
        }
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
        terrain.PrepareWalls(simulation, Vector3.Zero);
        int anchored = 0;
        for (int x = -8; x < 8; ++x)
        {
            for (int z = -8; z < 8; ++z)
            {
                var tile = new Vector2I(x, z);
                var water = new ParticulateOrganics(101, 400);
                var sample = water.Sample(tile, terrain.Walls);
                var open = water.Sample(tile, null);
                AssertThat((sample.Site?.Biomass ?? 0) + sample.Dispersed)
                    .IsEqualApprox((open.Site?.Biomass ?? 0) + open.Dispersed, 1e-12);
                var site = sample.Site;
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
