using System;
using System.Threading.Tasks;
using GdUnit4;
using Godot;
using static GdUnit4.Assertions;

[TestSuite]
[RequireGodotRuntime]
public class WaterOpticsTests
{
    [TestCase]
    public void OpenWaterRespondsToNeighbouringIronAndLocalOxygen()
    {
        var ocean = CreatePatch("default", BiomeType.Epipelagic, 1);
        var deep = CreatePatch("mesopelagic", BiomeType.Mesopelagic, 2);
        float isolated = Background.CalculateWaterHaze(ocean).Minerals;
        ocean.Adjacent.Add(deep);
        float early = Background.CalculateWaterHaze(ocean).Minerals;
        AssertThat(early).IsGreater(isolated);
        AssertThat(early).IsLessEqual(1.0f);

        SetOxygen(ocean, 0.08f);
        float partial = Background.CalculateWaterHaze(ocean).Minerals;
        AssertThat(partial).IsLess(early);
        AssertThat(partial).IsGreater(0.0f);

        SetOxygen(ocean, 0.21f);
        AssertThat(Background.CalculateWaterHaze(ocean).Minerals).IsEqual(0.0f);
        SetOxygen(ocean, 0);
        AssertThat(Background.CalculateWaterHaze(ocean).Minerals).IsEqual(early);
    }

    [TestCase]
    public void PrecipitationNeedsIronAndSettlesEvenWhenOxygenStaysHigh()
    {
        var ocean = CreatePatch("default", BiomeType.Epipelagic, 1);
        ocean.RecordSnapshot(false);
        SetOxygen(ocean, 0.21f);
        AssertThat(Background.CalculateWaterHaze(ocean).Rust).IsEqual(0.0f);

        ocean.Adjacent.Add(CreatePatch("mesopelagic", BiomeType.Mesopelagic, 2));
        float peak = Background.CalculateWaterHaze(ocean).Rust;
        AssertThat(peak).IsGreater(0.9f);
        ocean.RecordSnapshot(false);
        AssertThat(Background.CalculateWaterHaze(ocean).Rust).IsEqual(peak);

        float previous = peak;
        for (int i = 0; i < Constants.PATCH_HISTORY_RANGE; ++i)
        {
            ocean.RecordSnapshot(false);
            float current = Background.CalculateWaterHaze(ocean).Rust;
            AssertThat(current).IsLessEqual(previous);
            if (i == 2)
            {
                AssertThat(current).IsGreater(0.0f);
                AssertThat(current).IsLess(peak);
            }

            previous = current;
        }

        AssertThat(previous).IsEqual(0.0f);
        SetOxygen(ocean, 0);
        AssertThat(Background.CalculateWaterHaze(ocean).Rust).IsEqual(0.0f);
    }

    [TestCase]
    public void SmallOxygenIncreasesAccumulateInIronBearingWater()
    {
        var deep = CreatePatch("mesopelagic", BiomeType.Mesopelagic, 1);
        SetOxygen(deep, 0.04f);
        AssertThat(Background.CalculateWaterHaze(deep).Rust).IsEqual(0.0f);
        deep.RecordSnapshot(false);
        SetOxygen(deep, 0.05f);
        float first = Background.CalculateWaterHaze(deep).Rust;
        AssertThat(first).IsGreater(0.0f);
        deep.RecordSnapshot(false);
        SetOxygen(deep, 0.06f);
        AssertThat(Background.CalculateWaterHaze(deep).Rust).IsGreater(first);
    }

    [TestCase]
    public void BloomsConcentrateInTidePoolsAndClearAfterPopulationLoss()
    {
        var pool = CreatePatch("tidepool", BiomeType.Tidepool, 1);
        var ocean = CreatePatch("default", BiomeType.Epipelagic, 2);
        var algae = SimulationCacheTestFixtures.CreateMicrobe(1, "Algae", "single", "chromatophore");
        pool.AddSpecies(SimulationCacheTestFixtures.CreateMicrobe(2, "Grazer", "single", "cytoplasm"), 10000);
        AssertThat(Background.CalculateWaterHaze(pool).Bloom.W).IsEqual(0.0f);

        pool.AddSpecies(algae, 400);
        ocean.AddSpecies(algae, 400);
        var sparse = Background.CalculateWaterHaze(pool).Bloom;
        AssertThat(sparse.W).IsGreater(Background.CalculateWaterHaze(ocean).Bloom.W);
        AssertThat(sparse.Y).IsGreater(sparse.X);
        pool.UpdateSpeciesSimulationPopulation(algae, 4000);
        var dense = Background.CalculateWaterHaze(pool).Bloom;
        AssertThat(dense.W).IsGreater(sparse.W);
        AssertThat(dense.W).IsLess(1.0f);

        pool.Biome.CurrentCompoundAmounts[Compound.Sunlight] = default(BiomeCompoundProperties);
        AssertThat(Background.CalculateWaterHaze(pool).Bloom.W).IsEqual(dense.W);
        pool.UpdateSpeciesSimulationPopulation(algae, 0);
        AssertThat(Background.CalculateWaterHaze(pool).Bloom.W).IsEqual(0.0f);
    }

    [TestCase]
    public void MixedBloomsWeightPigmentByLocalPopulationAndOrganelleArea()
    {
        var pool = CreatePatch("tidepool", BiomeType.Tidepool, 1);
        var red = SimulationCacheTestFixtures.CreateMicrobe(1, "Red", "single", "chromatophore");
        red.Organelles.Organelles[0].ModifiableUpgrades = new OrganelleUpgrades
        {
            ModifiableUnlockedFeatures = ["pigmentRed"],
        };

        var cell = SimulationCacheTestFixtures.CreateCellType("Purple", "single",
            SimulationCacheTestFixtures.CreateOrganelle("chloroplast", new Hex(0, 0), "pigmentPurple"));
        var colony = SimulationCacheTestFixtures.CreateMulticellular(2, "Colony",
            (cell, new Hex(0, 0)), (cell, new Hex(2, 0)));

        // Two three-hex chloroplasts per colony balance six single-hex thylakoids.
        pool.AddSpecies(red, 600);
        var redOnly = Background.CalculateWaterHaze(pool).Bloom;
        pool.AddSpecies(colony, 100);
        var blend = Background.CalculateWaterHaze(pool).Bloom;
        pool.UpdateSpeciesSimulationPopulation(red, 0);
        var purpleOnly = Background.CalculateWaterHaze(pool).Bloom;
        AssertThat(redOnly.X).IsGreater(redOnly.Z);
        AssertThat(purpleOnly.Z).IsGreater(purpleOnly.X);
        AssertThat(purpleOnly.W).IsEqual(redOnly.W);
        AssertThat(blend.W).IsGreater(redOnly.W);
        AssertThat(MathF.Abs(blend.Z - (purpleOnly.Z + redOnly.Z) * 0.5f)).IsLess(0.0001f);

        pool.CurrentSnapshot.Background = "iceshelf";
        AssertThat(Background.CalculateWaterHaze(pool).Bloom.W).IsEqual(0.0f);
    }

    [TestCase]
    public void VentsAndFrozenOceansKeepTheirOwnPalette()
    {
        var vent = CreatePatch("aavolcanic_vent", BiomeType.Vents, 1);
        AssertThat(Background.CalculateWaterHaze(vent).Minerals).IsEqual(0.0f);

        var ocean = CreatePatch("default", BiomeType.Epipelagic, 2);
        ocean.CurrentSnapshot.Background = "iceshelf";
        AssertThat(Background.CalculateWaterHaze(ocean).Minerals).IsEqual(0.0f);
    }

    [TestCase]
    public async Task IceShelfFocusResetsWhenOpenWaterReturns()
    {
        using var scene = GD.Load<PackedScene>("res://src/microbe_stage/BackgroundPlane.tscn");
        var tree = (SceneTree)Engine.GetMainLoop();
        var plane = scene.Instantiate<BackgroundPlane>();
        try
        {
            tree.Root.AddChild(plane);
            var parameters = SimulationParameters.Instance;
            var ocean = parameters.GetBackground("ocean");
            var result = (ShaderMaterial)plane.GetNode<MeshInstance3D>("BlurResultPlane").MaterialOverride;
            var debris = (ShaderMaterial)plane.GetNode<GpuParticles3D>("SuspendedDebris").MaterialOverride;

            plane.SetBackground(ocean);
            float normalBlur = result.GetShaderParameter("blurAmount").AsSingle();
            plane.SetBackground(parameters.GetBackground("iceshelf"));
            AssertThat(debris.GetShaderParameter("visualBiome").AsInt32()).IsEqual((int)BiomeType.IceShelf);
            float iceBlur = result.GetShaderParameter("blurAmount").AsSingle();
            if (normalBlur > 0)
            {
                AssertThat(iceBlur).IsLess(normalBlur);
            }
            else
            {
                AssertThat(iceBlur).IsEqual(0.0f);
            }

            plane.SetBackground(ocean);
            AssertThat(result.GetShaderParameter("blurAmount").AsSingle()).IsEqual(normalBlur);
            AssertThat(debris.GetShaderParameter("visualBiome").AsInt32()).IsEqual((int)BiomeType.Epipelagic);
        }
        finally
        {
            plane.Free();
        }

        // Background changes queue the old particle emitters for deletion at the end of the frame.
        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    [TestCase]
    public async Task VentGeometryFollowsTheBackgroundAndIsRemovedInOpenWater()
    {
        using var scene = GD.Load<PackedScene>("res://src/microbe_stage/BackgroundPlane.tscn");
        var tree = (SceneTree)Engine.GetMainLoop();
        var plane = scene.Instantiate<BackgroundPlane>();
        try
        {
            tree.Root.AddChild(plane);
            var parameters = SimulationParameters.Instance;
            var vents = parameters.GetBackground("vent");
            plane.SetBackground(vents);
            var bed = (Node3D)plane.FindChild("VentGeology", true, false);
            var section = bed.GetChild(0).GetChild<GeometryInstance3D>(0);
            var material = (ShaderMaterial)section.MaterialOverride;
            AssertThat(material.GetShaderParameter("visualBiome").AsInt32()).IsEqual((int)BiomeType.Vents);
            plane.UpdateLightLevel(0.35f);
            AssertThat(material.GetShaderParameter("lightLevel").AsSingle()).IsEqual(0.35f);
            AssertThat(bed.GetChildCount()).IsEqual(9);

            // Include both sides of the height range for bed panels and instanced mineral clusters.
            foreach (GeometryInstance3D part in bed.GetChild(0).GetChildren())
            {
                AssertThat(part.CustomAabb.Position.Y).IsLess(part.GetAabb().Position.Y);
                AssertThat(part.CustomAabb.End.Y).IsGreater(part.GetAabb().End.Y);
            }

            plane.Position = new Vector3(260, 0, -263);
            plane._Process(0);
            AssertThat(bed.Position.X).IsEqual(-4.0f);
            AssertThat(bed.Position.Z).IsEqual(7.0f);
            plane.SetBackground(vents);
            AssertThat(plane.FindChild("VentGeology", true, false)).IsSame(bed);

            plane.SetBackground(parameters.GetBackground("ocean"));
            AssertThat(plane.FindChild("VentGeology", true, false)).IsNull();
        }
        finally
        {
            plane.Free();
        }

        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    [TestCase]
    public async Task VentRockOverridesFollowThePatchAndPreserveOriginalMaterials()
    {
        using var scene = GD.Load<PackedScene>("res://src/microbe_stage/BackgroundPlane.tscn");
        var tree = (SceneTree)Engine.GetMainLoop();
        var plane = scene.Instantiate<BackgroundPlane>();
        var terrain = new Node();
        var parameters = SimulationParameters.Instance;
        var path = parameters.GetVisualResource(VisualResourceIdentifier.PyriteTerrain1).NormalQualityPath;
        using var rock = GD.Load<PackedScene>(path);
        try
        {
            tree.Root.AddChild(terrain);
            tree.Root.AddChild(plane);
            var existing = rock.Instantiate<Node3D>();
            terrain.AddChild(existing);
            var mesh = existing.GetChild<MeshInstance3D>(0);
            var original = mesh.GetActiveMaterial(0);
            plane.SetTerrainRoot(terrain);
            plane.SetBackground(parameters.GetBackground("vent"));
            var material = (ShaderMaterial)mesh.MaterialOverride;
            AssertThat(material.Shader.ResourcePath).IsEqual("res://shaders/VentRock.gdshader");

            var spawned = rock.Instantiate<Node3D>();
            terrain.AddChild(spawned);
            var otherMesh = spawned.GetChild<MeshInstance3D>(0);
            AssertThat(otherMesh.MaterialOverride).IsSame(material);
            AssertThat(otherMesh.HasNode("VentRockShade")).IsTrue();
            AssertThat(mesh.GetSurfaceOverrideMaterial(0)).IsSame(original);

            plane.SetBackground(parameters.GetBackground("ocean"));
            AssertThat(mesh.MaterialOverride).IsNull();
            AssertThat(otherMesh.GetActiveMaterial(0)).IsSame(original);
            AssertThat(otherMesh.HasNode("VentRockShade")).IsFalse();

            var later = rock.Instantiate<Node3D>();
            terrain.AddChild(later);
            AssertThat(later.GetChild<MeshInstance3D>(0).MaterialOverride).IsNull();
        }
        finally
        {
            plane.Free();
            terrain.Free();
        }

        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    private static Patch CreatePatch(string name, BiomeType type, int id)
    {
        var biome = SimulationParameters.Instance.GetBiome(name);
        return new Patch(new LocalizedString("Water test"), id, biome, type,
            new PatchSnapshot((BiomeConditions)biome.Conditions.Clone(), biome.Background), 1);
    }

    private static void SetOxygen(Patch patch, float amount)
    {
        var compounds = patch.Biome.ChangeableCompounds;
        var oxygen = compounds[Compound.Oxygen];
        oxygen.Ambient = amount;
        compounds[Compound.Oxygen] = oxygen;
    }
}
