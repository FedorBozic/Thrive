using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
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
    public void TidePoolSharesOceanLightingWithLessMineralHaze()
    {
        var parameters = SimulationParameters.Instance;
        var pool = CreatePatch("tidepool", BiomeType.Tidepool, 1);
        var ocean = CreatePatch("default", BiomeType.Epipelagic, 2);
        var shallows = parameters.GetBackground(pool.Background);
        var surface = parameters.GetBackground(ocean.Background);
        AssertThat(pool.BiomeTemplate.Terrain).IsNull();
        AssertThat(shallows.Textures.SequenceEqual(surface.Textures)).IsTrue();
        AssertThat(pool.BiomeTemplate.Sunlight.Colour).IsEqual(ocean.BiomeTemplate.Sunlight.Colour);
        AssertThat(pool.BiomeTemplate.EnvironmentColour).IsEqual(ocean.BiomeTemplate.EnvironmentColour);
        AssertThat(shallows.CausticStrength).IsGreater(surface.CausticStrength);
        AssertThat(Background.CalculateWaterHaze(pool).Minerals).IsGreater(0.0f)
            .IsLess(Background.CalculateWaterHaze(ocean).Minerals);
        SetOxygen(pool, 0.21f);
        AssertThat(Background.CalculateWaterHaze(pool).Minerals).IsEqual(0.0f);
    }

    [TestCase]
    public async Task TidePoolFocusFollowsBlurSettingsAndResetsInOpenWater()
    {
        var parameters = SimulationParameters.Instance;
        var tree = (SceneTree)Engine.GetMainLoop();
        var plane = GD.Load<PackedScene>("res://src/microbe_stage/BackgroundPlane.tscn").Instantiate<BackgroundPlane>();
        var blur = Settings.Instance.MicrobeBackgroundBlurStrength;
        float original = blur.Value;
        try
        {
            blur.Value = 2;
            tree.Root.AddChild(plane);
            var result = (ShaderMaterial)plane.GetNode<MeshInstance3D>("BlurResultPlane").MaterialOverride;
            var viewport = plane.GetNode<SubViewport>("BackgroundViewport");
            var water = (ShaderMaterial)viewport.GetNode<MeshInstance3D>("BackgroundPlane").MaterialOverride;
            plane.SetBackground(parameters.GetBackground("tidepool"));
            plane._Process(0);
            var rocks = plane.FindChild("TidePoolRocks", true, false) as TidePoolRocks;
            AssertThat(rocks!.GetChildCount()).IsGreater(0);
            var debris = (ShaderMaterial)plane.GetNode<GpuParticles3D>("SuspendedDebris").MaterialOverride;
            var foreground = (ShaderMaterial)plane.GetNode<GpuParticles3D>("ForegroundDebris").MaterialOverride;
            AssertThat(debris.GetShaderParameter("poolBanks").As<Texture2D>()).IsSame(rocks.Banks);
            AssertThat(foreground.GetShaderParameter("poolOrigin").AsVector3()).IsEqual(rocks.BankOrigin);
            AssertThat(rocks.Material.GetShaderParameter("poolBanks").As<Texture2D>()).IsSame(rocks.Banks);
            AssertThat(rocks.SprayMaterial.GetShaderParameter("poolBanks").As<Texture2D>()).IsSame(rocks.Banks);
            AssertThat(rocks.SprayMaterial.GetShaderParameter("layerAnimateSpeed").AsSingle())
                .IsEqual(rocks.Material.GetShaderParameter("layerAnimateSpeed").AsSingle());
            var origin = rocks.Material.GetShaderParameter("poolOrigin").AsVector3();
            AssertThat(origin).IsEqual(rocks.BankOrigin);
            var stoneNormal = rocks.Material.GetShaderParameter("stoneNormal").As<Texture2D>();
            AssertThat(stoneNormal).IsNotNull();
            AssertThat(stoneNormal.GetWidth()).IsGreater(0);
            AssertThat(rocks.Material.GetShaderParameter("causticStrength").AsSingle()).IsGreater(0.0f);
            AssertThat(water.GetShaderParameter("causticStrength").AsSingle()).IsEqual(0.0f);
            var bank = rocks.GetChild<MeshInstance3D>(0);
            AssertThat(bank.Mesh.GetAabb().Size.Y).IsGreater(10.0f);
            float poolBlur = result.GetShaderParameter("blurAmount").AsSingle();
            AssertThat(poolBlur).IsGreater(0.0f).IsLess(blur.Value);
            AssertThat(water.GetShaderParameter("backgroundCameraOffset").AsSingle())
                .IsEqual(viewport.GetCamera3D().Position.Z);
            blur.Value = 0;
            plane._Process(0);
            AssertThat(rocks.Position.Y).IsEqual(15.0f);
            AssertThat(rocks.GetChild<MeshInstance3D>(0)).IsSame(bank);
            AssertThat(rocks.Material.GetShaderParameter("stoneNormal").As<Texture2D>()).IsSame(stoneNormal);
            AssertThat(water.GetShaderParameter("backgroundCameraOffset").AsSingle()).IsEqual(0.0f);
            AssertThat(water.GetShaderParameter("visualBiome").AsInt32()).IsEqual((int)BiomeType.Tidepool);
            plane.Position += new Vector3(320, 0, -192);
            plane._Process(0);
            AssertThat(rocks.BankOrigin).IsNotEqual(origin);
            AssertThat(rocks.Material.GetShaderParameter("poolOrigin").AsVector3()).IsEqual(rocks.BankOrigin);
            AssertThat(rocks.SprayMaterial.GetShaderParameter("poolOrigin").AsVector3()).IsEqual(rocks.BankOrigin);
            AssertThat(rocks.SprayMaterial.GetShaderParameter("cameraXZ").AsVector2())
                .IsEqual(rocks.Material.GetShaderParameter("cameraXZ").AsVector2());
            AssertThat(rocks.Material.GetShaderParameter("poolBanks").As<Texture2D>()).IsSame(rocks.Banks);
            blur.Value = 2;
            AssertThat(result.GetShaderParameter("blurAmount").AsSingle()).IsEqual(poolBlur);
            plane.SetBackground(parameters.GetBackground("ocean"));
            AssertThat(plane.FindChild("TidePoolRocks", true, false)).IsNull();
            AssertThat(debris.GetShaderParameter("poolBanks").As<Texture2D>()).IsNull();
            AssertThat(foreground.GetShaderParameter("poolOrigin").AsVector3()).IsEqual(Vector3.Zero);
            AssertThat(water.GetShaderParameter("visualBiome").AsInt32()).IsEqual((int)BiomeType.Epipelagic);
            AssertThat(water.GetShaderParameter("causticStrength").AsSingle())
                .IsEqual(parameters.GetBackground("ocean").CausticStrength);
            AssertThat(result.GetShaderParameter("blurAmount").AsSingle()).IsEqual(blur.Value);
        }
        finally
        {
            plane.Free();
            blur.Value = original;
        }

        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    [TestCase]
    public async Task TidePoolBreakerFollowsPresetChangesAndStreamedBanks()
    {
        using var scene = GD.Load<PackedScene>("res://src/microbe_stage/BackgroundPlane.tscn");
        var tree = (SceneTree)Engine.GetMainLoop();
        var plane = scene.Instantiate<BackgroundPlane>();
        var settings = Settings.Instance;
        var original = settings.Clone();
        try
        {
            GraphicsPresets.ApplyPreset(GraphicsPresets.Preset.Medium, settings);
            tree.Root.AddChild(plane);
            var parameters = SimulationParameters.Instance;
            plane.SetBackground(parameters.GetBackground("tidepool"));
            plane.PlaneOffset = -48;
            plane._Process(0);
            var rocks = (TidePoolRocks)plane.FindChild("TidePoolRocks", true, false);
            AssertThat(plane.FindChild("TidePoolBreaker", true, false)).IsNull();

            // Enabling the crest while stationary must pick up the existing cut and clock.
            GraphicsPresets.ApplyPreset(GraphicsPresets.Preset.High, settings);
            plane._Process(1.1);
            var mesh = (MeshInstance3D)plane.FindChild("TidePoolBreaker", true, false);
            var material = (ShaderMaterial)mesh.MaterialOverride;
            AssertThat(rocks.Material.GetShaderParameter("raisedBreaker").AsBool()).IsTrue();
            AssertThat(material.GetShaderParameter("poolBanks").As<Texture2D>()).IsSame(rocks.Banks);
            AssertThat(material.GetShaderParameter("poolOrigin").AsVector3()).IsEqual(rocks.BankOrigin);
            AssertThat(material.GetShaderParameter("layerAnimateSpeed").AsSingle())
                .IsEqual(rocks.SprayMaterial.GetShaderParameter("layerAnimateSpeed").AsSingle());
            AssertThat(material.RenderPriority).IsGreater(rocks.Material.RenderPriority)
                .IsLess(rocks.SprayMaterial.RenderPriority);

            GraphicsPresets.ApplyPreset(GraphicsPresets.Preset.VeryHigh, settings);
            plane.Position += new Vector3(-320, 0, 256);
            plane.PlaneOffset = -95;
            plane._Process(1.1);
            plane.UpdateLightLevel(0.25f);
            AssertThat(plane.FindChild("TidePoolBreaker", true, false)).IsSame(mesh);
            AssertThat(material.GetShaderParameter("lightLevel").AsSingle()).IsEqual(0.25f);
            AssertThat(material.GetShaderParameter("cameraXZ").AsVector2())
                .IsEqual(rocks.Material.GetShaderParameter("cameraXZ").AsVector2());
            AssertThat(material.GetShaderParameter("cameraHeight").AsSingle()).IsEqual(80.0f);
            AssertThat(material.GetShaderParameter("poolOrigin").AsVector3()).IsEqual(rocks.BankOrigin);

            GraphicsPresets.ApplyPreset(GraphicsPresets.Preset.Low, settings);
            plane._Process(1.1);
            AssertThat(plane.FindChild("TidePoolBreaker", true, false)).IsNull();
            AssertThat(rocks.Material.GetShaderParameter("raisedBreaker").AsBool()).IsFalse();
            GraphicsPresets.ApplyPreset(GraphicsPresets.Preset.High, settings);
            plane._Process(1.1);
            AssertThat(plane.FindChild("TidePoolBreaker", true, false)).IsNotNull();
            plane.SetBackground(parameters.GetBackground("ocean"));
            AssertThat(plane.FindChild("TidePoolBreaker", true, false)).IsNull();
        }
        finally
        {
            plane.Free();
            settings.LoadFromObject(original);
        }

        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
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
            var shelf = (Node3D)plane.FindChild("IceShelf", true, false);
            AssertThat(shelf.GetChildCount()).IsEqual(9);
            var section = shelf.GetChild(0).GetChild<MeshInstance3D>(0);
            var material = (ShaderMaterial)section.MaterialOverride;
            AssertThat(material.Shader.ResourcePath).IsEqual("res://shaders/IceRelief.gdshader");
            plane.PlaneOffset = -45;
            plane.Position = new Vector3(260, 0, -263);
            plane._Process(0);
            AssertThat(shelf.Position.X).IsEqual(252.0f);
            AssertThat(shelf.Position.Z).IsEqual(-249.0f);
            AssertThat(material.GetShaderParameter("bedDistance").AsSingle()).IsEqual(45.0f);
            AssertThat(material.GetShaderParameter("visualBiome").AsInt32()).IsEqual((int)BiomeType.IceShelf);

            var water = (ShaderMaterial)shelf.GetParent<MeshInstance3D>().MaterialOverride;
            var map = material.GetShaderParameter("iceMap").As<Texture2D>();
            AssertThat(map.GetSize()).IsEqual(new Vector2(1024, 1024));
            var horizontal = (ShaderMaterial)plane.GetNode<ColorRect>("PartialBlurViewport/ColorRect").Material;
            foreach (var layer in new[] { water, horizontal, result })
                AssertThat(layer.GetShaderParameter("iceMap").As<Texture2D>()).IsSame(map);
            var inclusions = material.GetShaderParameter("inclusions").As<Texture2D>();
            AssertThat(inclusions.GetSize()).IsEqual(new Vector2(1024, 1024));
            AssertThat(inclusions).IsNotSame(map);

            var foreground = (ShaderMaterial)plane.GetNode<GpuParticles3D>("ForegroundDebris").MaterialOverride;
            var rays = material.GetShaderParameter("iceRays").As<Texture2D>();
            AssertThat(rays.GetSize()).IsEqual(new Vector2(2048, 2048));
            plane.UpdateLightLevel(0.35f);
            foreach (var layer in new[] { water, material, debris, foreground })
            {
                AssertThat(layer.GetShaderParameter("iceRays").As<Texture2D>()).IsSame(rays);
                AssertThat(layer.GetShaderParameter("lightLevel").AsSingle()).IsEqual(0.35f);
            }

            float iceBlur = result.GetShaderParameter("blurAmount").AsSingle();
            if (normalBlur > 0)
            {
                AssertThat(iceBlur).IsLess(normalBlur);
                var view = new Vector3(260, -263, 45);
                AssertThat(horizontal.GetShaderParameter("iceView").AsVector3()).IsEqual(view);
                AssertThat(result.GetShaderParameter("iceView").AsVector3()).IsEqual(view);
            }
            else
            {
                AssertThat(iceBlur).IsEqual(0.0f);
            }

            plane.SetBackground(parameters.GetBackground("vent"));
            AssertThat(plane.FindChild("IceShelf", true, false)).IsNull();
            foreach (var layer in new[] { water, horizontal, result })
                AssertThat(layer.GetShaderParameter("iceMap").As<Texture2D>()).IsNull();

            AssertThat(horizontal.GetShaderParameter("iceView").AsVector3()).IsEqual(Vector3.Zero);
            AssertThat(result.GetShaderParameter("iceView").AsVector3()).IsEqual(Vector3.Zero);
            foreach (var layer in new[] { water, debris, foreground })
                AssertThat(layer.GetShaderParameter("iceRays").As<Texture2D>()).IsNull();

            plane.SetBackground(parameters.GetBackground("iceshelf"));
            AssertThat(plane.FindChild("VentGeology", true, false)).IsNull();
            AssertThat(debris.GetShaderParameter("iceRays").As<Texture2D>()).IsSame(rays);
            plane.SetBackground(ocean);
            AssertThat(debris.GetShaderParameter("iceRays").As<Texture2D>()).IsNull();
            AssertThat(plane.FindChild("IceShelf", true, false)).IsNull();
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

            var horizontal = (ShaderMaterial)plane.GetNode<ColorRect>("PartialBlurViewport/ColorRect").Material;
            var vertical = (ShaderMaterial)plane.GetNode<MeshInstance3D>("BlurResultPlane").MaterialOverride;
            AssertThat(vertical.GetShaderParameter("detailNoise").As<Texture2D>())
                .IsSame(material.GetShaderParameter("detailNoise").As<Texture2D>());
            AssertThat(vertical.GetShaderParameter("layerAnimateSpeed").AsSingle())
                .IsEqual(material.GetShaderParameter("layerAnimateSpeed").AsSingle());

            var patch = CreatePatch("aavolcanic_vent", BiomeType.Vents, 1);
            var settler = SimulationCacheTestFixtures.CreateMicrobe(2, "Settler", "single", "cytoplasm");
            settler.ModifiableBehaviour.Activity = 0;
            patch.AddSpecies(settler, 10);
            plane.SetBackground(vents, patch: patch);
            AssertThat(material.GetShaderParameter("hasMats").AsBool()).IsTrue();
            AssertThat(material.GetShaderParameter("microbialMats").As<ImageTexture>()).IsNotNull();
            plane.QueueBackground(vents, default, CreatePatch("aavolcanic_vent", BiomeType.Vents, 2));
            AssertThat(material.GetShaderParameter("hasMats").AsBool()).IsFalse();

            var initialOrigin = material.GetShaderParameter("faultOrigin").AsVector2();
            plane.PlaneOffset = -45;
            plane.Position = new Vector3(260, 0, -263);
            plane._Process(0);
            AssertThat(bed.Position.X).IsEqual(-4.0f);
            AssertThat(bed.Position.Z).IsEqual(7.0f);
            var offset = material.GetShaderParameter("faultOrigin").AsVector2() - initialOrigin;
            AssertThat(offset).IsEqual(new Vector2(65, -66));
            if (Settings.Instance.MicrobeBackgroundBlurStrength.Value > 0)
            {
                var view = horizontal.GetShaderParameter("ventBlurParameters").AsVector4();
                AssertThat(view.Z).IsEqual(30.0f / VentGeology.Spacing);
                AssertThat(view.W).IsGreater(0.0f);
                AssertThat(vertical.GetShaderParameter("ventBlurParameters").AsVector4()).IsEqual(view);
                AssertThat(vertical.GetShaderParameter("ventCamera").AsVector3()).IsEqual(new Vector3(260, -263, 45));
            }

            plane.SetBackground(vents);
            AssertThat(plane.FindChild("VentGeology", true, false)).IsSame(bed);

            plane.SetBackground(parameters.GetBackground("ocean"));
            AssertThat(plane.FindChild("VentGeology", true, false)).IsNull();
            AssertThat(horizontal.GetShaderParameter("ventBlurParameters").AsVector4()).IsEqual(Vector4.Zero);
            AssertThat(vertical.GetShaderParameter("ventBlurParameters").AsVector4()).IsEqual(Vector4.Zero);
            AssertThat(vertical.GetShaderParameter("ventCamera").AsVector3()).IsEqual(Vector3.Zero);
            AssertThat(vertical.GetShaderParameter("detailNoise").As<Texture2D>()).IsNull();
        }
        finally
        {
            plane.Free();
        }

        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task AppendageColoursSurvivePreviewReuseWithoutRecolouringTheCell(bool nucleated)
    {
        var tree = (SceneTree)Engine.GetMainLoop();
        var root = new Node3D();
        tree.Root.AddChild(root);
        try
        {
            using var simulation = new MicrobeVisualOnlySimulation();
            simulation.Init(root);
            var founder = SimulationCacheTestFixtures.CreateMicrobe(1, "pair", "single", "cytoplasm",
                "flagellum", "pilus", nucleated ? "nucleus" : "rhodopsin");
            AssertThat(founder.IsBacteria).IsEqual(!nucleated);
            var original = simulation.CreateVisualisationMicrobe(founder);
            var preview = simulation.CreateVisualisationMicrobe(founder);
            await RefreshVisuals(simulation, tree);

            foreach (var traits in new[]
            {
                founder.VisualTraits with { FlagellumHueOffset = 125 },
                founder.VisualTraits with { PilusHueOffset = 200 },
            })
            {
                var child = founder.Clone(true);
                child.VisualTraits = traits;
                AssertThat(child.GetVisualHashCode()).IsNotEqual(founder.GetVisualHashCode());
                simulation.WireframeMode = !simulation.WireframeMode;
                simulation.ApplyNewVisualisationMicrobeSpecies(preview, child);
                await RefreshVisuals(simulation, tree);

                AssertThat(preview.Get<CellProperties>().Colour).IsEqual(original.Get<CellProperties>().Colour);
                CheckColours(original, founder.VisualTraits);
                CheckColours(preview, traits);
            }
        }
        finally
        {
            root.Free();
        }

        void CheckColours(Entity entity, ConservedVisualTraits traits)
        {
            var systems = entity.Get<OrganelleContainer>().Organelles!;
            for (int i = 1; i <= 2; ++i)
            {
                var system = systems[i];
                var materials = new List<ShaderMaterial>();
                AssertThat(system.OrganelleGraphics!.GetMaterial(materials, system.LoadedGraphicsSceneInfo.ModelPath))
                    .IsTrue();
                var expected = i == 1 ? traits.FlagellumColour : traits.PilusColour;
                AssertThat(materials[0].GetShaderParameter("tint").AsColor()).IsEqual(expected);
                if (nucleated)
                    AssertThat(materials[0].GetShaderParameter("appendage").AsBool()).IsTrue();
            }
        }
    }

    [TestCase]
    public async Task EditorCyclesTheInjectorWhilePhotographsStayLoaded()
    {
        var tree = (SceneTree)Engine.GetMainLoop();
        var root = new Node3D();
        tree.Root.AddChild(root);
        try
        {
            var cell = SimulationCacheTestFixtures.CreateMicrobe(1, "Test", "single", "cytoplasm", "pilus",
                "contractileInjector", "rhodopsin");
            var definition = cell.Organelles[2].Definition;
            var settings = cell.Organelles[2].ModifiableUpgrades = new OrganelleUpgrades();
            settings.SetSlider(definition.ReassemblySpeedSlider!, 3);
            AssertThat(definition.AutoEvoCanPlace).IsFalse();
            AssertThat(definition.HasPilusComponent).IsFalse();
            AssertThat(BacterialSystemLayout.FindSpace(cell.Organelles, new OrganelleTemplate(definition, default, 0)))
                .IsFalse();

            using var preview = new CellEditorPreview();
            preview.Initialize(root, () => cell, _ => { });
            preview.EnsureCreated(true);
            preview.UpdateLayoutIfNeeded(true);

            for (int i = 0; i < 25; ++i)
            {
                preview.ProcessIfVisible(0.05, true);
                await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            }

            var model = root.FindChildren("*", "Node3D", true, false).OfType<ContractileInjector>().Single();
            var pilus = root.FindChildren("*", "Node3D", true, false).OfType<BacterialPilus>().Single();
            var player = model.GetNode<AnimationPlayer>("AnimationPlayer");
            AssertThat(model.Attachments.Count).IsEqual(1);
            AssertThat(model.Attachments[0].Position.DistanceTo(pilus.RestPoses.Span[0].Origin)).IsGreater(0.3f);

            // Only the editor advances this player. The faster rebuild leaves the first 1.16 seconds untouched.
            AssertThat(player.CurrentAnimationPosition).IsEqualApprox(0.25, 0.001);
            var material = (ShaderMaterial)model.Attachments[0].MaterialOverride;
            AssertThat(material.GetShaderParameter("wireframeMode").AsBool()).IsTrue();
            preview.ProcessIfVisible(1.2, true);
            AssertThat(player.CurrentAnimationPosition).IsEqualApprox(1.624, 0.001);
            preview.PreviewReassemblyRate = 1;
            preview.ProcessIfVisible(0.05, true);
            AssertThat(player.CurrentAnimationPosition).IsEqualApprox(1.5, 0.001);
            preview.PreviewReassemblyRate = null;
            preview.ProcessIfVisible(0.5, true);
            AssertThat(player.CurrentAnimationPosition).IsEqualApprox(2.5, 0.001);
            preview.PreviewPenetration(3);
            AssertThat(material.GetShaderParameter("penetration").AsSingle()).IsEqual(3.0f);
            AssertThat(definition.PenetrationSlider!.Level(cell.Organelles[2].Upgrades)).IsEqual(0);
            preview.PreviewPenetration(0);
            AssertThat(material.GetShaderParameter("penetration").AsSingle()).IsEqual(0.0f);

            // A temporary investment changes the membrane and this injector together, even mid-stroke.
            var systems = cell.Organelles.Organelles;
            var membrane = (Membrane)root.FindChild("Membrane", true, false);
            var film = membrane.MembraneShaderMaterial!;
            var inherited = material.GetShaderParameter("tint").AsColor();
            AssertThat(inherited).IsEqual(new Color(film.GetShaderParameter("membranePigment").AsColor(), 1));
            preview.PreviewExpression(systems, cell.Morphology, systems[3], 2);
            var changed = material.GetShaderParameter("tint").AsColor();
            AssertThat(changed).IsNotEqual(inherited);
            AssertThat(changed).IsEqual(new Color(film.GetShaderParameter("membranePigment").AsColor(), 1));
            preview.PreviewExpression(systems, cell.Morphology, null, 1);
            AssertThat(material.GetShaderParameter("tint").AsColor()).IsEqual(inherited);

            using var simulation = new MicrobeVisualOnlySimulation();
            simulation.Init(root);
            var photo = simulation.CreateVisualisationMicrobe(cell);
            await RefreshVisuals(simulation, tree);
            var other = photo.Get<OrganelleContainer>().Organelles![2];
            var loaded = (ContractileInjector)other.OrganelleGraphics!;
            var otherMaterial = (ShaderMaterial)loaded.Attachments[0].MaterialOverride;
            var ready = new Vector3(0, 1, 1);
            AssertThat(other.OrganelleAnimation!.IsPlaying()).IsFalse();
            AssertThat(At(0.17)).IsEqual(Vector3.One);
            AssertThat(At(0.50)).IsEqual(new Vector3(1, 1, 0));
            AssertThat(At(1.10).Y).IsEqual(0.0f);
            AssertThat(otherMaterial.GetShaderParameter("stroke").AsVector3()).IsEqual(ready);
            AssertThat(At(1.90).Y).IsEqualApprox(0.52f, 0.001f);
            AssertThat(At(2.50)).IsEqual(ready);

            Vector3 At(double seconds)
            {
                player.Seek(seconds, true);
                return material.GetShaderParameter("stroke").AsVector3();
            }
        }
        finally
        {
            root.Free();
        }
    }

    [TestCase]
    public async Task BacterialPiliKeepTheirInheritedProfileAcrossDistributionsAndPreviews()
    {
        var tree = (SceneTree)Engine.GetMainLoop();
        var root = new Node3D();
        tree.Root.AddChild(root);
        try
        {
            using var simulation = new MicrobeVisualOnlySimulation();
            simulation.Init(root);
            var parent = SimulationCacheTestFixtures.CreateMicrobe(1, "attached", "single", "cytoplasm", "pilus");
            parent.VisualTraits = ConservedVisualTraits.ForFounder(101, parent.ID);
            var template = parent.Organelles[1];
            template.VisualOrigin = 0x12345678;
            var original = simulation.CreateVisualisationMicrobe(parent);
            var preview = simulation.CreateVisualisationMicrobe(parent);
            await RefreshVisuals(simulation, tree);

            var first = (BacterialPilus)original.Get<OrganelleContainer>().Organelles![1].OrganelleGraphics!;
            var inherited = Profile(first);
            var displayer = new SceneDisplayer();
            root.AddChild(displayer);
            AssertThat(template.Definition.TryGetGraphicsScene(null, out var model, true)).IsTrue();

            for (uint family = 0; family < 4; ++family)
            {
                var descendant = parent.Clone(true);
                descendant.VisualTraits = parent.VisualTraits with { PilusHueOffset = (ushort)(family * 60) };
                descendant.Morphology = new MorphologySettings(-60, 40, 35);
                var system = descendant.Organelles[1];
                system.VisualOrigin += family;
                var settings = new PilusUpgrades(PilusArrangement.Peritrichous, 6 + (int)family);
                system.ModifiableUpgrades = new OrganelleUpgrades { CustomUpgradeData = settings };
                descendant.OnEdited();

                simulation.WireframeMode = family % 2 == 0;
                simulation.ApplyNewVisualisationMicrobeSpecies(preview, descendant);
                await RefreshVisuals(simulation, tree);
                var placed = preview.Get<OrganelleContainer>().Organelles!;
                var pilus = (BacterialPilus)placed[1].OrganelleGraphics!;
                AssertThat(placed.Count).IsEqual(2);
                AssertThat(pilus.Attachments.Count).IsEqual(settings.Abundance);
                var profile = Profile(pilus);
                AssertThat(profile.X).IsEqual((float)family);
                AssertThat(Profile(first)).IsEqual(inherited);
                var fibre = pilus.Attachments[0];
                AssertThat(first.Attachments[0].Mesh == fibre.Mesh).IsTrue();
                foreach (var other in pilus.Attachments.Skip(1))
                {
                    AssertThat(other.Mesh == fibre.Mesh && other.MaterialOverride == fibre.MaterialOverride).IsTrue();
                    AssertThat(other.GlobalPosition).IsNotEqual(fibre.GlobalPosition);
                }

                AssertThat(((ShaderMaterial)fibre.MaterialOverride).GetShaderParameter("wireframeMode").AsBool())
                    .IsEqual(simulation.WireframeMode);
                if (family == 0)
                    AssertThat(profile).IsEqual(inherited);

                OrganelleModelPresentation.ApplyPlacedModel(displayer, system, model, [], descendant.MembraneType,
                    descendant.Organelles.Organelles, descendant);
                var displayed = (BacterialPilus)displayer.InstancedNode!;
                var material = (ShaderMaterial)displayed.Attachments[0].MaterialOverride;
                AssertThat(material.GetShaderParameter("tint").AsColor()).IsEqual(descendant.VisualTraits.PilusColour);
                AssertThat(Profile(displayed)).IsEqual(profile);
                AssertThat(displayed.Attachments.Count).IsEqual(settings.Abundance);
                AssertThat(displayed.RestPoses.Span.SequenceEqual(pilus.RestPoses.Span)).IsTrue();
            }
        }
        finally
        {
            root.Free();
        }

        static Vector4 Profile(BacterialPilus pilus)
        {
            var material = (ShaderMaterial)pilus.Attachments[0].MaterialOverride;
            return material.GetShaderParameter("pilusProfile").AsVector4();
        }
    }

    [TestCase]
    public async Task BacterialFlagellaShareOneInheritedCoilAndLengthAcrossEveryMotor()
    {
        var tree = (SceneTree)Engine.GetMainLoop();
        var root = new Node3D();
        tree.Root.AddChild(root);
        try
        {
            using var simulation = new MicrobeVisualOnlySimulation();
            simulation.Init(root);
            var parent = SimulationCacheTestFixtures.CreateMicrobe(1, "swimmer", "single", "cytoplasm",
                "flagellum", "flagellum");
            AssertThat(parent.Organelles.Count).IsEqual(2);
            parent.Organelles[1].ModifiableUpgrades = new OrganelleUpgrades
            {
                CustomUpgradeData = new FlagellumUpgrades(3, FlagellarArrangement.Amphilophotrichous),
            };

            var entity = simulation.CreateVisualisationMicrobe(parent);
            var profiles = new Vector4[4];
            for (int i = 0; i < profiles.Length; ++i)
            {
                parent.Organelles[1].VisualOrigin = 0x12345678U + (uint)i;
                var descendant = parent.Clone(true);
                descendant.Morphology = new MorphologySettings(-65, 40, 65);
                simulation.WireframeMode = i % 2 == 0;
                simulation.ApplyNewVisualisationMicrobeSpecies(entity, descendant);
                await RefreshVisuals(simulation, tree);

                var system = entity.Get<OrganelleContainer>().Organelles![1];
                var motors = ((BacterialFlagellum)system.OrganelleGraphics!).Motors;
                AssertThat(motors.Count).IsEqual(6);
                AssertThat(system.OrganelleAnimation!.IsPlaying()).IsTrue();
                var material = (ShaderMaterial)motors[0].MaterialOverride;
                profiles[i] = material.GetShaderParameter("coil").AsVector4();
                AssertThat(material.GetShaderParameter("filamentLength").AsSingle()).IsEqual(12.0f);
                AssertThat(material.GetShaderParameter("wireframeMode").AsBool()).IsEqual(simulation.WireframeMode);
                foreach (var motor in motors.Skip(1))
                {
                    AssertThat(motor.Mesh == motors[0].Mesh).IsTrue();
                    AssertThat(motor.MaterialOverride == material).IsTrue();
                    AssertThat(motor.Position).IsNotEqual(motors[0].Position);
                    AssertThat(motor.Basis.X).IsNotEqual(motors[0].Basis.X);
                }
            }

            AssertThat(profiles[0].X).IsEqual(profiles[0].Y);
            AssertThat(profiles[1].X).IsEqual(profiles[1].Y);
            AssertThat(profiles[0].Z).IsGreater(profiles[1].Z);
            AssertThat(profiles[2].X).IsGreater(profiles[2].Y);
            AssertThat(profiles[3].X).IsLess(profiles[3].Y);

            var longView = simulation.CalculateMicrobePhotographDistance();
            var shorter = parent.Clone(true);
            shorter.Morphology = new MorphologySettings(-65, 40, 65);
            shorter.Organelles[1].ModifiableUpgrades = null;
            simulation.ApplyNewVisualisationMicrobeSpecies(entity, shorter);
            await RefreshVisuals(simulation, tree);
            AssertThat(simulation.CalculateMicrobePhotographDistance().Y).IsLess(longView.Y);
        }
        finally
        {
            root.Free();
        }
    }

    [TestCase]
    public async Task MotorsFollowTheMembraneThroughBendingAndShapeChanges()
    {
        var tree = (SceneTree)Engine.GetMainLoop();
        var root = new Node3D();
        tree.Root.AddChild(root);
        try
        {
            using var simulation = new MicrobeVisualOnlySimulation();
            simulation.Init(root);
            var species = SimulationCacheTestFixtures.CreateMicrobe(1, "swimmer", "single", "cytoplasm", "flagellum",
                "pilus");
            const FlagellarArrangement pattern = FlagellarArrangement.Peritrichous;
            species.Organelles[1].ModifiableUpgrades = new OrganelleUpgrades
            {
                CustomUpgradeData = new FlagellumUpgrades(0, pattern),
            };

            var settings = new PilusUpgrades(PilusArrangement.Peritrichous, 6);
            species.Organelles[2].ModifiableUpgrades = new OrganelleUpgrades { CustomUpgradeData = settings };
            var cell = simulation.CreateVisualisationMicrobe(species);
            var forms = new[] { BacterialForm.Rod, BacterialForm.Filament, BacterialForm.Helix, BacterialForm.Mobius };
            foreach (var form in forms)
            {
                var next = species.Clone(true);
                next.Morphology = form == BacterialForm.Rod ? new MorphologySettings(-85, 30, 25, 260) :
                    species.Morphology.ChangeForm(form);
                simulation.ApplyNewVisualisationMicrobeSpecies(cell, next);
                await RefreshVisuals(simulation, tree);
                var membrane = cell.Get<CellProperties>().CreatedMembrane!;
                var system = cell.Get<OrganelleContainer>().Organelles![1];
                var motors = ((BacterialFlagellum)system.OrganelleGraphics!).Motors;
                var material = (ShaderMaterial)motors[0].MaterialOverride;
                var pili = (BacterialPilus)cell.Get<OrganelleContainer>().Organelles![2].OrganelleGraphics!;
                var pilus = pili.Attachments[0];
                var fibre = (ShaderMaterial)pilus.MaterialOverride;
                var distribution = new FlagellarDistribution(pattern);
                var poses = membrane.MembraneData.FlagellarLayout(distribution).ToArray();
                var expected = membrane.MembraneData.PilusLayout(settings, distribution);
                AssertThat(pili.RestPoses.Span.SequenceEqual(expected.Span)).IsTrue();
                AssertThat(pili.Attachments.Count).IsEqual(6);
                float shaft = fibre.GetShaderParameter("shaftLength").AsSingle();
                float length = material.GetShaderParameter("filamentLength").AsSingle();
                AssertThat(shaft + 0.6f).IsLess(length * 0.5f);
                AssertThat(fibre.GetShaderParameter("pilusProfile").AsVector4().Z)
                    .IsLess(material.GetShaderParameter("coil").AsVector4().W);
                membrane.PreviewStroke = (1, 1);
                membrane.WigglyNess = 1;
                membrane.MovementWigglyNess = 0.7f;
                bool bent = false;
                for (int frame = 0; frame < 12; ++frame)
                {
                    membrane._Process(0.05f);
                    var rootX = pilus.GetInstanceShaderParameter("cellX").AsVector4().W;
                    var rootY = pilus.GetInstanceShaderParameter("cellY").AsVector4().W;
                    var rootZ = pilus.GetInstanceShaderParameter("cellZ").AsVector4().W;
                    var origin = membrane.ToGlobal(new Vector3(rootX, rootY, rootZ));
                    AssertThat(pilus.GlobalPosition.IsEqualApprox(origin)).IsTrue();

                    for (int i = 0; i < motors.Count; ++i)
                    {
                        var rest = poses[i].Origin;
                        var point = membrane.GetDeformedFrame(new Vector2(rest.X, rest.Z)).Origin;
                        point.Y = rest.Y;
                        bent |= !point.IsEqualApprox(rest);
                        var motor = motors[i];
                        AssertThat(motor.GlobalPosition.IsEqualApprox(membrane.ToGlobal(point))).IsTrue();
                        var x = motor.GetInstanceShaderParameter("cellX").AsVector4();
                        var y = motor.GetInstanceShaderParameter("cellY").AsVector4();
                        var z = motor.GetInstanceShaderParameter("cellZ").AsVector4();
                        AssertThat(new Vector3(x.W, y.W, z.W).IsEqualApprox(point)).IsTrue();
                        var frameBasis = new Basis(new Vector3(x.X, x.Y, x.Z), new Vector3(y.X, y.Y, y.Z),
                            new Vector3(z.X, z.Y, z.Z));
                        AssertThat((motor.GlobalBasis * frameBasis).IsEqualApprox(membrane.GlobalBasis)).IsTrue();
                    }
                }

                if (form == BacterialForm.Filament)
                    AssertThat(bent).IsTrue();

                foreach (var name in new[] { "wigglyNess", "movementWigglyNess" })
                {
                    var value = membrane.MembraneShaderMaterial!.GetShaderParameter(name).AsSingle();
                    AssertThat(material.GetShaderParameter(name).AsSingle()).IsEqual(value).IsGreater(0.0f);
                    AssertThat(fibre.GetShaderParameter(name).AsSingle()).IsEqual(value);
                }
            }
        }
        finally
        {
            root.Free();
        }
    }

    [TestCase(1, "thylakoidPattern", "rhodopsinPattern")]
    [TestCase(2, "rhodopsinPattern", "thylakoidPattern")]
    [TestCase(3, "sulfurPattern", "ironPattern")]
    [TestCase(4, "ironPattern", "sulfurPattern")]
    public async Task InheritedPatternsStayIndependentAcrossShapesAndPreviewChanges(int index, string parameter,
        string unchangedParameter)
    {
        var tree = (SceneTree)Engine.GetMainLoop();
        var root = new Node3D();
        tree.Root.AddChild(root);
        try
        {
            using var simulation = new MicrobeVisualOnlySimulation();
            simulation.Init(root);
            var founder = SimulationCacheTestFixtures.CreateMicrobe(1, "founder", "single", "cytoplasm",
                "chromatophore", "rhodopsin", "sulfidePhototrophy", "photoferrotrophy");
            founder.VisualTraits = ConservedVisualTraits.ForFounder(101, founder.ID);
            for (int i = 1; i < founder.Organelles.Count; ++i)
            {
                var template = founder.Organelles[i];
                template.VisualOrigin = ConservedVisualTraits.SystemOrigin(101, 250000000, founder.ID,
                    template.Definition);
            }

            var system = founder.Organelles[index];
            var rod = founder.Clone(true);
            rod.Morphology = new MorphologySettings(-65, 40, 65);

            // A host with a different nucleoid can carry the same transferred system. Conversely two
            // independent discoveries in the same lineage can give one system a different pattern.
            var recipient = founder.Clone(true);
            var traits = founder.VisualTraits;
            recipient.VisualTraits = traits with { NucleoidOrigin = traits.NucleoidSeed ^ 1 };
            var independent = founder.Clone(true);
            independent.Organelles[index].VisualOrigin =
                ConservedVisualTraits.SystemOrigin(101, 300000000, founder.ID, system.Definition);

            var sphere = simulation.CreateVisualisationMicrobe(founder);
            var elongated = simulation.CreateVisualisationMicrobe(rod);
            var other = simulation.CreateVisualisationMicrobe(recipient);
            await RefreshVisuals(simulation, tree);

            var nucleoid = ReadPattern(sphere, "nucleoidPattern");
            var pattern = ReadPattern(sphere, parameter);
            var unchanged = ReadPattern(sphere, unchangedParameter);
            AssertThat(pattern).IsNotEqual(unchanged);
            AssertThat(nucleoid.X).IsEqual((float)(traits.NucleoidSeed & 3));
            AssertThat(pattern.X).IsEqual((float)(system.VisualOrigin & 3));
            AssertThat(ReadPattern(elongated, "nucleoidPattern")).IsEqual(nucleoid);
            AssertThat(ReadPattern(elongated, parameter)).IsEqual(pattern);
            AssertThat(ReadPattern(other, "nucleoidPattern")).IsNotEqual(nucleoid);
            AssertThat(ReadPattern(other, parameter)).IsEqual(pattern);

            // Both minerals appear after the material has been initialised. The stored amounts
            // determine coverage while the inherited patterns keep the growth sites fixed.
            var sulfur = ReadPattern(sphere, "sulfurPattern");
            var iron = ReadPattern(sphere, "ironPattern");
            var bag = sphere.Get<CompoundStorage>().Compounds;
            bag.ElementalSulfurAttomoles = 150;
            bag.FerricIronAttomoles = 130;
            await RefreshVisuals(simulation, tree);
            var material = sphere.Get<CellProperties>().CreatedMembrane!.MembraneShaderMaterial!;
            AssertThat(material.GetShaderParameter("sulfurDeposit").AsSingle()).IsEqual(0.5f);
            AssertThat(material.GetShaderParameter("ironDeposit").AsSingle()).IsEqual(0.5f);
            AssertThat(ReadPattern(sphere, "sulfurPattern")).IsEqual(sulfur);
            AssertThat(ReadPattern(sphere, "ironPattern")).IsEqual(iron);

            // Reusing a preview must update both patterns even with an identical mesh.
            simulation.WireframeMode = true;
            simulation.ApplyNewVisualisationMicrobeSpecies(other, independent);
            await RefreshVisuals(simulation, tree);
            AssertThat(ReadPattern(other, "nucleoidPattern")).IsEqual(nucleoid);
            AssertThat(ReadPattern(other, parameter)).IsNotEqual(pattern);
            AssertThat(ReadPattern(other, unchangedParameter)).IsEqual(unchanged);
            AssertThat(ReadPattern(sphere, "nucleoidPattern")).IsEqual(nucleoid);
            AssertThat(ReadPattern(sphere, parameter)).IsEqual(pattern);
            AssertThat(ReadPattern(elongated, "nucleoidPattern")).IsEqual(nucleoid);
            AssertThat(ReadPattern(elongated, parameter)).IsEqual(pattern);
        }
        finally
        {
            root.Free();
        }
    }

    [TestCase]
    public async Task SharedIronCrustUsesBothPathwayOriginsRegardlessOfOrderAndCopies()
    {
        var tree = (SceneTree)Engine.GetMainLoop();
        var root = new Node3D();
        tree.Root.AddChild(root);
        try
        {
            using var simulation = new MicrobeVisualOnlySimulation();
            simulation.Init(root);
            var rust = SimulationCacheTestFixtures.CreateMicrobe(1, "rust", "single", "cytoplasm", "rusticyanin");
            rust.Organelles[1].VisualOrigin = 123;
            var pair = SimulationCacheTestFixtures.CreateMicrobe(2, "pair", "single", "cytoplasm",
                "rusticyanin", "photoferrotrophy");
            pair.Organelles[1].VisualOrigin = 123;
            pair.Organelles[2].VisualOrigin = 456;
            var copies = SimulationCacheTestFixtures.CreateMicrobe(3, "copies", "single", "cytoplasm",
                "photoferrotrophy", "rusticyanin", "rusticyanin");
            copies.Organelles[1].VisualOrigin = 456;
            copies.Organelles[2].VisualOrigin = 123;
            copies.Organelles[3].VisualOrigin = 123;
            var changedRust = pair.Clone(true);
            changedRust.Organelles[1].VisualOrigin++;
            var changedPhoto = pair.Clone(true);
            changedPhoto.Organelles[2].VisualOrigin++;

            var single = simulation.CreateVisualisationMicrobe(rust);
            var both = simulation.CreateVisualisationMicrobe(pair);
            var repeated = simulation.CreateVisualisationMicrobe(copies);
            var otherRust = simulation.CreateVisualisationMicrobe(changedRust);
            var otherPhoto = simulation.CreateVisualisationMicrobe(changedPhoto);
            await RefreshVisuals(simulation, tree);

            var pattern = ReadPattern(both, "ironPattern");
            AssertThat(ReadPattern(single, "ironPattern").X).IsEqual(3.0f);
            AssertThat(ReadPattern(repeated, "ironPattern")).IsEqual(pattern);
            AssertThat(ReadPattern(otherRust, "ironPattern")).IsNotEqual(pattern);
            AssertThat(ReadPattern(otherPhoto, "ironPattern")).IsNotEqual(pattern);
        }
        finally
        {
            root.Free();
        }
    }

    [TestCase(0, 0)]
    [TestCase(-65, 65)]
    [TestCase(700, 0)]
    public void ExoenzymeDensityScalesWithEachDialAndMembraneArea(int volume, int elongation)
    {
        var type = SimulationParameters.Instance.GetMembrane("single");
        var shape = new MorphologySettings(elongation, 0, 0, volume);
        var data = MembraneComputationHelpers.GetOrComputeMembraneShape([], type, true, shape);
        using var arrays = data.Enzymes.Geometry.SurfaceGetArrays(0);
        var uv = arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
        var expression = arrays[(int)Mesh.ArrayType.TexUV2].AsVector2Array();

        // Both models have one centre vertex. Count the actual signed thresholds sent to the shader.
        var counts = new Dictionary<int, int>();
        for (int i = 0; i < uv.Length; ++i)
        {
            if (uv[i] != Vector2.Zero)
                continue;

            int threshold = (int)expression[i].X;
            counts[threshold] = counts.GetValueOrDefault(threshold) + 1;
        }

        int expected = (int)MathF.Round(20 * shape.SurfaceArea / default(MorphologySettings).SurfaceArea);
        AssertThat(counts.ContainsKey(0)).IsFalse();
        for (int level = 1; level <= MorphologySettings.MaximumOrganicShare; ++level)
            AssertThat(counts.GetValueOrDefault(level)).IsEqual(expected);

        for (int level = 1; level <= MorphologySettings.MaximumHydrolaseShare; ++level)
            AssertThat(counts.GetValueOrDefault(-level)).IsEqual(expected);
    }

    [TestCase]
    public async Task EditorExoenzymesShareGeometryAndShowTheTwoDialsAndDigestionInBothViews()
    {
        var tree = (SceneTree)Engine.GetMainLoop();
        var root = new Node3D();
        tree.Root.AddChild(root);
        try
        {
            var cell = SimulationCacheTestFixtures.CreateMicrobe(1, "Test", "single", "cytoplasm");
            using var preview = new CellEditorPreview();
            preview.Initialize(root, () => cell, _ => { });
            preview.EnsureCreated(true);
            preview.UpdateLayoutIfNeeded(true);
            Membrane? membrane = null;
            for (int i = 0; i < 60 && membrane == null; ++i)
            {
                preview.ProcessIfVisible(0.05, false);
                await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
                membrane = root.FindChild("Membrane", true, false) as Membrane;
            }

            AssertThat(membrane).IsNotNull();
            AssertThat(membrane!.EnzymeMaterial).IsNull();
            var material = membrane.MembraneShaderMaterial!;
            var original = material.GetShaderParameter("membranePigment").AsColor();
            var body = material.GetShaderParameter("restingTint").AsColor();
            var installed = cell.Morphology.InstallExoenzymes(default);
            preview.ApplyMorphology(installed);
            preview.ProcessIfVisible(0.05, false);
            var enzymes = membrane.EnzymeMaterial!;
            var models = membrane.GetNode<MeshInstance3D>("Exoenzymes");
            AssertThat(models.Mesh == membrane.MembraneData.Enzymes.Geometry).IsTrue();
            var expression = enzymes.GetShaderParameter("expression").AsVector3();
            AssertThat(expression.X).IsEqual(5.0f);
            AssertThat(expression.Y).IsEqual(0.0f);
            AssertThat(expression.Z).IsGreater(0.0f);
            AssertThat(expression.Z).IsLess(membrane.EncompassingCircleRadius * 0.02f);
            AssertThat(material.GetShaderParameter("digestionPulse").AsVector4()).IsEqual(Vector4.Zero);
            var teal = material.GetShaderParameter("membranePigment").AsColor();
            AssertThat(teal.R).IsLess(original.R);

            // A DOM-only preview shows a rise and fall without firing the amber contact pulse.
            AssertThat(enzymes.GetShaderParameter("uptakeGlow").AsSingle()).IsEqual(0.0f);
            for (int i = 0; i < 40; ++i)
                preview.ProcessIfVisible(0.05, false);

            AssertThat(enzymes.GetShaderParameter("uptakeGlow").AsSingle()).IsGreater(0.0f);
            AssertThat(material.GetShaderParameter("digestionPulse").AsVector4()).IsEqual(Vector4.Zero);
            for (int i = 0; i < 38; ++i)
                preview.ProcessIfVisible(0.05, false);

            AssertThat(enzymes.GetShaderParameter("uptakeGlow").AsSingle()).IsEqual(0.0f);
            foreach (bool wireframe in new[] { true, false })
            {
                preview.ApplyMorphology(installed with { OrganicShare = 15, HydrolaseShare = 10 });
                for (int i = 0; i < 3; ++i)
                    preview.ProcessIfVisible(0.05, wireframe);

                AssertThat(membrane.EnzymeMaterial == enzymes).IsTrue();
                AssertThat(enzymes.GetShaderParameter("wireframeMode").AsBool()).IsEqual(wireframe);
                expression = enzymes.GetShaderParameter("expression").AsVector3();
                AssertThat(expression.X).IsEqual(15.0f);
                AssertThat(expression.Y).IsEqual(10.0f);
                AssertThat(material.GetShaderParameter("restingTint").AsColor()).IsEqual(body);
                AssertThat(material.GetShaderParameter("membranePigment").AsColor().R).IsGreater(teal.R);
                var pulse = material.GetShaderParameter("digestionPulse").AsVector4();
                AssertThat(pulse.W).IsGreater(0.0f);
                AssertThat(enzymes.GetShaderParameter("digestionPulse").AsVector4()).IsEqual(pulse);
                AssertThat(enzymes.GetShaderParameter("uptakeGlow").AsSingle()).IsEqual(0.0f);

                float maximum = (float)DissolvedOrganics.MaximumRate(15, 1);
                membrane.UpdateDissolvedUptake(maximum / 4, 1);
                float dim = enzymes.GetShaderParameter("uptakeGlow").AsSingle();
                AssertThat(dim).IsGreater(0.0f);
                membrane.UpdateDissolvedUptake(maximum, 1);
                float bright = enzymes.GetShaderParameter("uptakeGlow").AsSingle();
                AssertThat(bright).IsGreater(dim).IsLessEqual(1.0f);
                AssertThat(enzymes.GetShaderParameter("digestionPulse").AsVector4()).IsEqual(pulse);
                membrane.UpdateDissolvedUptake(0, 0.05f);
                AssertThat(enzymes.GetShaderParameter("uptakeGlow").AsSingle()).IsGreater(0.0f).IsLess(bright);
                for (int i = 0; i < 12; ++i)
                    preview.ProcessIfVisible(0.05, wireframe);

                AssertThat(enzymes.GetShaderParameter("uptakeGlow").AsSingle()).IsEqual(0.0f);
                AssertThat(material.GetShaderParameter("digestionPulse").AsVector4().W).IsEqual(0.0f);
                preview.ApplyMorphology(installed);
                preview.ProcessIfVisible(0.05, wireframe);
            }

            preview.ApplyMorphology(default);
            preview.ProcessIfVisible(0.05, false);
            AssertThat(membrane.EnzymeMaterial).IsNull();
            AssertThat(material.GetShaderParameter("organicCoat").AsVector2()).IsEqual(Vector2.Zero);
            AssertThat(material.GetShaderParameter("membranePigment").AsColor()).IsEqual(original);
        }
        finally
        {
            root.Free();
        }
    }

    [TestCase("acetogenesis", 0.375f, 0.06f, 0.0f, 0.0f)]
    [TestCase("chromatophore", 0.20f, 0.35f, 0.20f, 0.0f)]
    [TestCase("rhodopsin", 0.15f, 0.28f, 0.0f, 0.28f)]
    public async Task EditorCellPreviewsExpressionInBothViewsAndRestoresTheInheritedMixture(string system,
        float packing, float surface, float sheets, float patches)
    {
        var tree = (SceneTree)Engine.GetMainLoop();
        var root = new Node3D();
        tree.Root.AddChild(root);
        try
        {
            var cell = SimulationCacheTestFixtures.CreateMicrobe(1, "Test", "single", "cytoplasm", system,
                "peptidoglycan");
            var systems = cell.Organelles.Organelles;
            systems[1].VisualOrigin = 0x1234567B;
            using var preview = new CellEditorPreview();
            preview.Initialize(root, () => cell, _ => { });
            preview.EnsureCreated(true);
            preview.UpdateLayoutIfNeeded(true);

            Membrane? membrane = null;
            for (int i = 0; i < 60 && membrane == null; ++i)
            {
                preview.ProcessIfVisible(0.05, false);
                await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
                membrane = root.FindChild("Membrane", true, false) as Membrane;
            }

            AssertThat(membrane).IsNotNull();
            var material = membrane!.MembraneShaderMaterial!;
            var resting = Membrane.MembraneTintFromSpeciesColour(cell.Colour);
            string patternName = patches > 0 ? "rhodopsinPattern" : "thylakoidPattern";
            var pattern = material.GetShaderParameter(patternName).AsVector4();
            if (sheets > 0 || patches > 0)
                AssertThat(pattern.X).IsEqual(3.0f);

            foreach (bool wireframe in new[] { false, true })
            {
                preview.ProcessIfVisible(0.05, wireframe);
                AssertThat(material.GetShaderParameter("wireframeMode").AsBool()).IsEqual(wireframe);
                AssertThat(material.GetShaderParameter("organelleMapScale").AsSingle()).IsEqual(0.0f);
                AssertThat(material.GetShaderParameter("compactCytoplasm").AsSingle()).IsEqualApprox(packing, 0.00001f);
                var inherited = material.GetShaderParameter("thylakoids").AsColor();
                AssertThat(inherited.A).IsEqualApprox(sheets, 0.00001f);
                var pumps = material.GetShaderParameter("rhodopsin").AsColor();
                AssertThat(pumps.A).IsEqualApprox(patches, 0.00001f);
                var film = material.GetShaderParameter("membranePigment").AsColor();
                AssertThat(film.A).IsEqualApprox(0.04f + surface, 0.00001f);
                AssertThat(material.GetShaderParameter("wallThickness").AsSingle()).IsEqual(0.2f);
                var wall = systems[2];
                preview.PreviewExpression(systems, cell.Morphology, wall, 5, wall.Definition.WallThicknessSlider);
                preview.ProcessIfVisible(0.05, wireframe);
                AssertThat(material.GetShaderParameter("wallThickness").AsSingle()).IsEqual(1.0f);
                AssertThat(material.GetShaderParameter("membranePigment").AsColor()).IsEqual(film);

                preview.PreviewExpression(systems, cell.Morphology, systems[1], 2);
                preview.ProcessIfVisible(0.05, wireframe);
                var compact = material.GetShaderParameter("compactCytoplasm").AsSingle();
                AssertThat(compact).IsEqualApprox(2 * packing, 0.00001f);
                var expanded = material.GetShaderParameter("thylakoids").AsColor();
                AssertThat(expanded.A).IsEqualApprox(2 * sheets, 0.00001f);
                AssertThat(material.GetShaderParameter(patternName).AsVector4()).IsEqual(pattern);
                var morePumps = material.GetShaderParameter("rhodopsin").AsColor();
                AssertThat(morePumps.A).IsEqualApprox(2 * patches, 0.00001f);
                AssertThat(material.GetShaderParameter("tint").AsColor()).IsNotEqual(resting);
                AssertThat(material.GetShaderParameter("wallThickness").AsSingle()).IsEqual(0.2f);
                var stronger = material.GetShaderParameter("membranePigment").AsColor();
                AssertThat(stronger.A).IsEqualApprox(0.04f + 2 * surface, 0.00001f);

                if (patches > 0)
                {
                    AssertThat(stronger.G).IsLess(film.G);
                }
                else
                {
                    AssertThat(stronger.B).IsLess(film.B);
                }

                preview.PreviewExpression(systems, cell.Morphology, null, 1);
                preview.ProcessIfVisible(0.05, wireframe);
                AssertThat(material.GetShaderParameter("tint").AsColor()).IsEqual(resting);
                AssertThat(material.GetShaderParameter("restingTint").AsColor()).IsEqual(resting);
                AssertThat(material.GetShaderParameter("membranePigment").AsColor()).IsEqual(film);
                AssertThat(material.GetShaderParameter("thylakoids").AsColor()).IsEqual(inherited);
                AssertThat(material.GetShaderParameter("rhodopsin").AsColor()).IsEqual(pumps);
                AssertThat(systems[1].Upgrades).IsNull();
            }

            // A morphology edit changes the frame even if expression stays fixed.
            var rod = new MorphologySettings(-40, 20, -50);
            preview.ApplyMorphology(rod);
            for (int i = 0; i < 60 && membrane.MembraneData.Morphology != rod; ++i)
            {
                preview.ProcessIfVisible(0.05, false);
                await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            }

            AssertThat(material.GetShaderParameter(patternName).AsVector4()).IsEqual(pattern);
            var frame = material.GetShaderParameter("bacterialFrame").AsVector4();
            AssertThat(frame.IsEqualApprox(new Vector4(-rod.HalfWidth, rod.AspectRatio, 0.12f, -0.325f))).IsTrue();

            BacterialForm[] forms =
            [
                BacterialForm.Pear, BacterialForm.Disc, BacterialForm.Triangle, BacterialForm.Square,
                BacterialForm.Horseshoe, BacterialForm.Wave, BacterialForm.Spiral,
                BacterialForm.SingleStalk, BacterialForm.TwinStalks, BacterialForm.YFork, BacterialForm.TFork,
                BacterialForm.Star, BacterialForm.Dendritic,
                BacterialForm.Helix, BacterialForm.Filament,
                BacterialForm.Cube, BacterialForm.Torus, BacterialForm.Mobius,
                BacterialForm.Coccus,
            ];
            foreach (var form in forms)
            {
                var shape = default(MorphologySettings).ChangeForm(form);
                if (form == BacterialForm.Mobius && patches > 0)
                    shape = shape with { LeftHanded = true };

                preview.ApplyMorphology(shape);
                for (int i = 0; i < 60 && membrane.MembraneData.Morphology != shape.Geometry; ++i)
                {
                    preview.ProcessIfVisible(0.05, true);
                    await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
                }

                AssertThat(membrane.MembraneData.Morphology == shape.Geometry).IsTrue();
                AssertThat(material.GetShaderParameter(patternName).AsVector4()).IsEqual(pattern);
                var outline = material.GetShaderParameter("bacterialOutline").AsVector4();
                AssertThat(outline.X > 0).IsEqual(shape.IsPlate || form == BacterialForm.Pear);
                AssertThat(outline.X < 0).IsEqual(shape.IsConcave);
                AssertThat(outline.X == -2).IsEqual(shape.IsBranched);
                AssertThat(outline.X == -3).IsEqual(shape.IsRing);
                bool hasRadius = form is BacterialForm.Pear or BacterialForm.Helix || shape.IsBranched || shape.IsRing;
                AssertThat(outline.Y > 0).IsEqual(hasRadius);
                AssertThat(outline.Y < 0).IsEqual(form == BacterialForm.Cube);
                if (form == BacterialForm.Cube)
                {
                    AssertThat(-outline.Y).IsEqual(BacterialShell.For(shape).CubeCore);
                    var rotation = material.GetShaderParameter("cubeRotation").AsBasis();
                    AssertThat(rotation.IsEqualApprox(BacterialShell.CubeRotation)).IsTrue();
                }

                if (!shape.IsRing)
                {
                    AssertThat(outline.Z > 0).IsEqual(form == BacterialForm.Triangle);
                    AssertThat(outline.Z < 0).IsEqual(form == BacterialForm.Square);
                }

                AssertThat(outline.W).IsEqualApprox(shape.IsPlate ? shape.HalfWidth / shape.HalfHeight : 1, 0.00001f);
                if (shape.IsRing)
                {
                    var shell = BacterialShell.For(shape);
                    AssertThat(outline.Z).IsEqual(shape.LeftHanded ? -shell.Thickness : shell.Thickness);
                    AssertThat(membrane.Contains(0, 0)).IsFalse();
                    var grain = shell.MapDeposit(new Vector2(0.25f, 0.3f), out var site, out var normal);
                    var start = grain * shape.HalfWidth;
                    var exit = (site + normal * 0.05f) * shape.HalfWidth;
                    AssertThat(membrane.Contains(start.X, start.Y)).IsTrue();
                    AssertThat(membrane.Contains(exit.X, exit.Y)).IsFalse();
                }

                if (shape.IsBranched)
                {
                    var branches = BacterialBranches.For(shape);
                    for (int j = 0; j < 24; ++j)
                    {
                        var anchor = Vector2.FromAngle(j * MathF.Tau / 24) * 0.4f;
                        var start = branches.MapDeposit(anchor, out var site, out var normal) * shape.HalfWidth;
                        var exit = (site + normal * 0.01f) * shape.HalfWidth;
                        AssertThat(membrane.Contains(start.X, start.Y)).IsTrue();
                        AssertThat(membrane.Contains(exit.X, exit.Y)).IsFalse();
                    }
                }

                if (shape.IsCurvedRod)
                {
                    // The grain and its exit must be on the same bend, even if another turn is closer to the origin.
                    var tube = BacterialTube.For(shape);
                    var grain = tube.MapDeposit(new Vector2(0.4f, -0.5f), out var rim, out var outward);
                    var inside = grain * shape.HalfWidth;
                    var outside = (rim + 0.05f * outward) * shape.HalfWidth;
                    AssertThat(membrane.Contains(inside.X, inside.Y)).IsTrue();
                    AssertThat(membrane.Contains(outside.X, outside.Y)).IsFalse();
                    AssertThat(grain.DistanceTo(rim)).IsLess(0.6f);
                }
            }
        }
        finally
        {
            root.Free();
        }
    }

    [TestCase]
    public void HelixHandednessReversesHeightWithoutChangingTheFootprint()
    {
        var shape = default(MorphologySettings).ChangeForm(BacterialForm.Helix) with
        {
            WaveAmplitude = 100,
            QuarterTurns = 9,
        };
        var opposite = shape with { LeftHanded = true };
        var points = new List<Vector2>();
        var mirrored = new List<Vector2>();
        BacterialMorphology.Generate(points, shape);
        BacterialMorphology.Generate(mirrored, opposite);
        AssertThat(points.SequenceEqual(mirrored)).IsTrue();
        AssertThat(shape.SurfaceArea).IsEqual(opposite.SurfaceArea);
        var tube = BacterialTube.For(shape);
        AssertThat(tube.ProjectedArea).IsLess(MathF.PI + 2 * tube.Length);
        using var mesh = tube.BuildMesh(shape.HalfWidth, shape.HalfHeight);
        using var other = BacterialTube.For(opposite).BuildMesh(shape.HalfWidth, shape.HalfHeight);
        var bounds = mesh.GetAabb();
        AssertThat(bounds.Size.Y).IsGreater(5 * shape.HalfWidth);
        using var arrays = mesh.SurfaceGetArrays(0);
        using var flipped = other.SurfaceGetArrays(0);
        var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var second = flipped[(int)Mesh.ArrayType.Vertex].AsVector3Array();

        // The wall uses the tube tangent stored alongside the uncoiled pigment height.
        // Mesh colours round to bytes, so allow a quantisation step after decoding.
        var frames = arrays[(int)Mesh.ArrayType.Color].AsColorArray();
        var reflected = flipped[(int)Mesh.ArrayType.Color].AsColorArray();
        var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
        var uv = arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
        AssertThat(frames.Length).IsEqual(vertices.Length);
        for (int i = 0; i < frames.Length; ++i)
        {
            var tangent = 2 * new Vector3(frames[i].G, frames[i].B, frames[i].A) - Vector3.One;
            AssertThat(tangent.Length()).IsEqualApprox(1.0f, 0.015f);
            AssertThat(frames[i].B + reflected[i].B).IsEqualApprox(1.0f, 0.01f);
            if (Math.Abs(uv[i].Y - 0.5f) < 0.001f)
                AssertThat(tangent.Dot(normals[i])).IsEqualApprox(0.0f, 0.015f);
        }

        var indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
        double volume = 0;
        for (int i = 0; i < indices.Length; i += 3)
        {
            var a = vertices[indices[i]];
            var b = vertices[indices[i + 1]];
            var c = vertices[indices[i + 2]];
            volume -= a.Dot(b.Cross(c)) / 6;
        }

        AssertThat(volume / (4 * Math.PI / 3 * Math.Pow(shape.Radius, 3))).IsEqualApprox(1.0, 0.04);
        AssertThat(vertices[^2].Y).IsEqualApprox(-second[^2].Y, 0.0001f);
        AssertThat(Math.Abs(vertices[^2].Y)).IsGreater(shape.HalfWidth);
    }

    [TestCase]
    public void SpeculativeMeshesEncloseTheInheritedVolumeWithNoOpenEdges()
    {
        foreach (var form in new[] { BacterialForm.Cube, BacterialForm.Torus, BacterialForm.Mobius })
        {
            var initial = default(MorphologySettings).ChangeForm(form);
            foreach (int amount in new[] { 20, 60, 100 })
            {
                var shape = initial with
                {
                    Angularity = initial.HasCorners ? amount : 0,
                    RingRadius = initial.IsRing ? amount : 0,
                    BandThickness = form == BacterialForm.Mobius ? 120 - amount : 0,
                    LeftHanded = form == BacterialForm.Mobius && amount == 60,
                };
                using var mesh = BacterialShell.For(shape).BuildMesh(shape);
                CheckClosedMesh(mesh, shape, 0.0001);
            }
        }
    }

    [TestCase]
    public void BranchShouldersMakeOneClosedSurfaceAtFixedVolume()
    {
        foreach (var form in Enum.GetValues<BacterialForm>())
        {
            var initial = default(MorphologySettings).ChangeForm(form);
            if (!initial.IsBranched)
                continue;

            foreach (int width in new[] { 20, 60, 100 })
            {
                var shape = initial with
                {
                    ArmWidth = width,
                    ArmLength = 120 - width,
                    ArmCount = form == BacterialForm.Star ? 8 : 0,
                    ForkAngle = initial.HasForkAngle ? 80 : 0,
                };

                // Use equal vertical and horizontal scales here, before the stage's visual height adjustment.
                using var mesh = BacterialBranches.For(shape).BuildMesh(shape.HalfWidth, shape.HalfWidth);
                CheckClosedMesh(mesh, shape, 0.04);
            }
        }
    }

    [TestCase]
    public void MineralDepositsRespondToSurfaceAreaAndVolumeWithoutAnAnimation()
    {
        using var world = ThriveWorld.Create();
        using var shaders = new MicrobeShaderSystem(world);
        using var scene = GD.Load<PackedScene>("res://src/microbe_stage/Membrane.tscn");
        var membrane = scene.Instantiate<Membrane>();
        try
        {
            var material = membrane.MembraneShaderMaterial!;
            var bag = new CompoundBag(1);
            var entity = world.Create(new CellProperties { CreatedMembrane = membrane, IsBacteria = true },
                new CompoundStorage { Compounds = bag }, new EntityMaterial { Materials = [material] },
                new MicrobeShaderParameters { ParametersApplied = true });

            void CheckDeposits(float iron, float sulfur)
            {
                shaders.Update(0.05f);
                AssertThat(material.GetShaderParameter("ironDeposit").AsSingle()).IsEqualApprox(iron, 0.00001f);
                AssertThat(material.GetShaderParameter("sulfurDeposit").AsSingle()).IsEqualApprox(sulfur, 0.00001f);
            }

            CheckDeposits(0, 0);
            bag.FerricIronAttomoles = 130;
            CheckDeposits(0.5f, 0);
            bag.ElementalSulfurAttomoles = 150;
            CheckDeposits(0.5f, 0.5f);

            var type = SimulationParameters.Instance.GetMembrane("single");
            foreach (int volumeChange in new[] { 0, 100 })
            {
                var rod = new MorphologySettings(-40, 0, 0, volumeChange);
                entity.Get<CellProperties>().Morphology = rod;
                membrane.MembraneData = MembraneComputationHelpers.GetOrComputeMembraneShape([], type, true, rod);
                var geometry = new BacterialGeometry(rod);
                CheckDeposits(0.5f / geometry.Area, 0.5f / geometry.Volume);
            }

            bag.ElementalSulfurAttomoles = 1000;
            bag.FerricIronAttomoles = 1500;
            CheckDeposits(1, 1);
            AssertThat(bag.ElementalSulfurAttomoles).IsEqual(1000.0);
            AssertThat(bag.FerricIronAttomoles).IsEqual(1500.0);
            bag.ClearCompounds();
            CheckDeposits(0, 0);
        }
        finally
        {
            membrane.Free();
        }
    }

    [TestCase]
    public void MineralBurstFrequencyFollowsStoredAmountAcrossFrameRates()
    {
        foreach (int fps in new[] { 20, 30, 60, 120 })
        {
            AssertThat(Bursts(0, fps)).IsEqual(0);
            AssertThat(Bursts(0.5, fps)).IsEqual(5);
            AssertThat(Bursts(1, fps)).IsEqual(10);
            AssertThat(Bursts(2, fps)).IsEqual(20);
            AssertThat(Bursts(3, fps)).IsEqual(25);
            AssertThat(Bursts(1000, fps)).IsLessEqual(30);
        }

        static int Bursts(double load, int fps)
        {
            var clock = default(MineralShedding.Clock);
            int bursts = 0;
            for (int frame = 0; frame < 10 * fps; ++frame)
            {
                if (clock.Tick(load, 1.0f / fps))
                    ++bursts;
            }

            return bursts;
        }
    }

    [TestCase]
    public void ShedMineralsLeaveStoresIntactAndOutliveTheSource()
    {
        var game = new GameWorld(new WorldGenerationSettings { Seed = 101 });
        game.Map.CurrentPatch = game.Map.Patches.Values.First(p => p.BiomeType == BiomeType.Vents);
        using var world = ThriveWorld.Create();
        using var currents = new FluidCurrentsSystem(world, 0);
        currents.SetWorld(game);
        currents.BeforeUpdate(0.1f);

        var root = new Node3D();
        ((SceneTree)Engine.GetMainLoop()).Root.AddChild(root);
        try
        {
            using var shaders = new MicrobeShaderSystem(world) { Minerals = new MineralShedding(root, currents) };
            using var scene = GD.Load<PackedScene>("res://src/microbe_stage/Membrane.tscn");
            var membrane = scene.Instantiate<Membrane>();
            var type = SimulationParameters.Instance.GetMembrane("single");
            var rod = new MorphologySettings(-40, 2, 3);
            membrane.MembraneData = MembraneComputationHelpers.GetOrComputeMembraneShape([], type, true, rod);
            membrane.Scale = Vector3.One * Constants.BACTERIA_CELL_SCALE;
            root.AddChild(membrane);
            var bag = new CompoundBag(1) { FerricIronAttomoles = 520, ElementalSulfurAttomoles = 150 };
            world.Create(new CellProperties { CreatedMembrane = membrane, IsBacteria = true, Morphology = rod },
                new CompoundStorage { Compounds = bag }, default(EntityMaterial),
                new MicrobeShaderParameters { ParametersApplied = true });

            void Frame(float delta)
            {
                shaders.Minerals.BeginFrame(true);
                shaders.Update(delta);
                shaders.AfterUpdate(delta);
            }

            // The main cap lies along the negative long axis of this bent, tapered rod.
            membrane.MembraneShaderMaterial!.SetShaderParameter("ironPattern", new Vector4(0, MathF.PI, 0, 0));
            var cap = shaders.Minerals.ChooseReleaseDirection(membrane, false);
            float bend = rod.Curvature * BacterialMorphology.BowPerStep * 0.65f;
            AssertThat(cap.IsEqualApprox(new Vector2(-rod.AspectRatio, -bend))).IsTrue();

            // Iron reaches its first burst in half a second. Sulfur needs two seconds, even in a mixed cell.
            Frame(0.5f);
            var flakes = root.GetChildren().OfType<MultiMeshInstance3D>().Single().Multimesh;
            AssertThat(flakes.Mesh is ArrayMesh).IsTrue();
            AssertThat(flakes.VisibleInstanceCount).IsGreater(0);
            AssertThat(bag.FerricIronAttomoles).IsEqual(520.0);
            bag.FerricIronAttomoles = 0;
            Frame(1.5f);
            var beads = root.GetChildren().OfType<MultiMeshInstance3D>().Single(n => n.Multimesh != flakes).Multimesh;
            AssertThat(beads.Mesh is SphereMesh).IsTrue();
            AssertThat(beads.VisibleInstanceCount).IsGreater(0);
            AssertThat(bag.ElementalSulfurAttomoles).IsEqual(150.0);

            bag.ClearCompounds();
            membrane.Hide();
            Frame(1.2f);
            AssertThat(flakes.VisibleInstanceCount).IsGreater(0);
            AssertThat(beads.VisibleInstanceCount).IsGreater(0);
            Frame(6);
            AssertThat(flakes.VisibleInstanceCount).IsEqual(0);
            AssertThat(beads.VisibleInstanceCount).IsEqual(0);

            membrane.Show();
            bag.ElementalSulfurAttomoles = 300;
            membrane.MembraneShaderMaterial!.SetShaderParameter("sulfurPattern", new Vector4(2, 1, 0.1f, -0.5f));

            // The first bead starts at the inherited site. The rod runs along X, so the transverse
            // offset points along negative Z and follows the taper and bow of the resting membrane.
            var direction = shaders.Minerals.ChooseReleaseDirection(membrane, true);
            const float pole = 0.1f * 0.1f;
            float side = -0.5f * (1 - rod.Taper * BacterialMorphology.TaperPerStep * pole) +
                rod.Curvature * BacterialMorphology.BowPerStep * (pole - 0.35f);
            AssertThat(direction.IsEqualApprox(new Vector2(0.1f * rod.AspectRatio, -side))).IsTrue();
            Frame(1);
            AssertThat(beads.VisibleInstanceCount).IsGreater(0);
            shaders.Minerals.BeginFrame(false);
            AssertThat(beads.VisibleInstanceCount).IsEqual(0);
        }
        finally
        {
            root.Free();
        }
    }

    [TestCase]
    public void DetachedMineralSamplesTheCurrentAtItsOwnPosition()
    {
        var game = new GameWorld(new WorldGenerationSettings { Seed = 101 });
        game.Map.CurrentPatch = game.Map.Patches.Values.First(p => p.BiomeType == BiomeType.Vents);
        using var world = ThriveWorld.Create();
        using var currents = new FluidCurrentsSystem(world, 0);
        currents.SetWorld(game);

        // Follow the particle directly, as the headless renderer doesn't retain individual mesh transforms.
        var particle = new MineralShedding.Particle { Life = 5 };
        particle.Motion.Position = new Vector2(-12, 9);
        var expected = particle.Motion.Position;
        var initial = expected;
        for (int i = 0; i < 30; ++i)
        {
            currents.BeforeUpdate(0.1f);
            expected += currents.VelocityAt(expected) * 0.1f;
            AssertThat(particle.Move(0.1f, currents, 0.26f)).IsTrue();
            AssertThat(particle.Motion.Position.DistanceTo(expected)).IsLess(0.00001f);
        }

        AssertThat(expected.DistanceTo(initial)).IsGreater(0.01f);
    }

    [TestCase]
    public void WireframeModeSwitchesCellMaterialsWithoutReplacingTextures()
    {
        using var world = ThriveWorld.Create();
        using var visuals = new MicrobeVisualsSystem(world, null);
        using var scene = GD.Load<PackedScene>("res://src/microbe_stage/Membrane.tscn");
        var membrane = scene.Instantiate<Membrane>();
        using var organelle = new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://shaders/OrganelleTransparent.gdshader"),
        };
        try
        {
            var material = membrane.MembraneShaderMaterial!;
            var texture = material.GetShaderParameter("albedoTexture").As<Texture2D>();
            AssertThat(texture).IsNotNull();
            world.Create(new CellProperties { CreatedMembrane = membrane },
                new OrganelleContainer { OrganelleVisualsCreated = true },
                new EntityMaterial { Materials = [material, organelle] },
                default(SpatialInstance), default(RenderPriorityOverride));

            foreach (bool enabled in new[] { true, false })
            {
                visuals.WireframeMode = enabled;
                visuals.BeforeUpdate(0);
                visuals.Update(0);
                visuals.AfterUpdate(0);
                AssertThat(material.GetShaderParameter("wireframeMode").AsBool()).IsEqual(enabled);
                AssertThat(organelle.GetShaderParameter("wireframeMode").AsBool()).IsEqual(enabled);
                AssertThat(material.GetShaderParameter("albedoTexture").As<Texture2D>()).IsSame(texture);
            }
        }
        finally
        {
            membrane.Free();
        }
    }

    [TestCase]
    public void VentHeatFollowsTheOutflowAcrossSectorChanges()
    {
        using var world = ThriveWorld.Create();
        using var currents = new FluidCurrentsSystem(world, 0);
        var walls = new VentWalls();
        var field = new VentHeatField();
        var mouth = VentGeology.Chimney(Vector2I.Zero);
        var downstream = new Vector3(8, 0, -6);
        field.Update(Vector3.Zero, walls, currents, 0.1f);
        float peak = field.Sample(mouth);
        float tail = field.Sample(mouth + downstream);
        AssertThat(peak).IsGreater(0.85f);
        AssertThat(peak).IsLessEqual(1.0f);
        AssertThat(tail).IsGreater(0.0f);
        AssertThat(tail).IsLess(peak);
        AssertThat(field.Sample(mouth - downstream)).IsEqual(0.0f);
        AssertThat(field.Sample(mouth + downstream * 3)).IsEqual(0.0f);
        field.Update(new Vector3(-90, 0, 64), walls, currents, 0.1f);
        AssertThat(field.Sample(mouth)).IsEqual(peak);
        AssertThat(field.Sample(mouth + downstream)).IsEqual(tail);
        AssertThat(field.Sample(new Vector3(1024, 0, 0))).IsEqual(0.0f);
    }

    [TestCase]
    public async Task VentHeatWarmsCollectorsAndLeavesDistantWaterUnchanged()
    {
        var tree = (SceneTree)Engine.GetMainLoop();
        var game = new GameWorld(new WorldGenerationSettings { Seed = 101 });
        game.Map.CurrentPatch = game.Map.Patches.Values.First(p => p.BiomeType == BiomeType.Vents);
        using var world = ThriveWorld.Create();
        using var currents = new FluidCurrentsSystem(world, 0);
        using var system = new MicrobeHeatAccumulationSystem(world);
        system.SetWorld(game);
        var mouth = VentGeology.Chimney(Vector2I.Zero);
        for (int i = 0; i < 120 && float.IsNaN(system.SampleTemperatureAt(mouth)); ++i)
        {
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            system.BeforeUpdate(0);
        }

        float ambient = system.SampleTemperatureAt(mouth);
        float distant = system.SampleTemperatureAt(Vector3.Zero);
        var field = new VentHeatField();
        field.Update(Vector3.Zero, new VentWalls(), currents, 0.1f);
        system.VentHeat = field;
        float hot = system.SampleTemperatureAt(mouth);
        AssertThat(hot).IsGreater(ambient);
        AssertThat(system.SampleTemperatureAt(Vector3.Zero)).IsEqual(distant);

        var bag = new CompoundBag(100);
        bag.SetUseful(Compound.Temperature);
        var cell = world.Create(new WorldPosition(mouth), new CompoundStorage { Compounds = bag },
            new OrganelleContainer { HeatCollection = 1, HexCount = 1 },
            new CellProperties { UnadjustedRadius = 1, Temperature = ambient, HeatInitialized = true });
        var bacterium = world.Create(new WorldPosition(mouth), new CompoundStorage { Compounds = new CompoundBag(1) },
            new OrganelleContainer { HexCount = 1 }, new CellProperties { IsBacteria = true });
        system.Update(0.1f);
        AssertThat(bacterium.Get<CellProperties>().WaterTemperature!.Value).IsEqual(hot);
        AssertThat(bacterium.Get<CellProperties>().HeatInitialized).IsFalse();
        AssertThat(cell.Get<CellProperties>().Temperature).IsGreater(ambient);
        AssertThat(bag.GetCompoundAmount(Compound.Temperature)).IsGreater(0.0f);
        system.VentHeat = null;
        AssertThat(system.SampleTemperatureAt(mouth)).IsEqual(ambient);
    }

    [TestCase]
    public async Task VentHeatOverlayTracksTheViewAndClearsOnLeavingVents()
    {
        var tree = (SceneTree)Engine.GetMainLoop();
        var plane = GD.Load<PackedScene>("res://src/microbe_stage/HeatGradientPlane.tscn")
            .Instantiate<HeatGradientPlane>();
        try
        {
            tree.Root.AddChild(plane);
            var material = (ShaderMaterial)plane.MaterialOverride;
            using var world = ThriveWorld.Create();
            using var currents = new FluidCurrentsSystem(world, 0);
            var field = new VentHeatField();
            field.Update(Vector3.Zero, new VentWalls(), currents, 0.1f);
            plane.ShowGradient = false;
            plane.UpdateVentHeat(field, false);
            AssertThat(plane.Visible).IsFalse();
            plane.UpdateVentHeat(field, true);
            AssertThat(plane.Visible).IsTrue();
            AssertThat(material.GetShaderParameter("hasVentHeat").AsBool()).IsTrue();
            AssertThat(material.GetShaderParameter("wireframeMode").AsBool()).IsTrue();
            plane.ShowGradient = true;
            plane.UpdateVentHeat(field, false);
            AssertThat(plane.Visible).IsTrue();
            AssertThat(material.GetShaderParameter("wireframeMode").AsBool()).IsFalse();
            plane.UpdateVentHeat(null, false);
            AssertThat(material.GetShaderParameter("hasVentHeat").AsBool()).IsFalse();
            AssertThat(plane.Visible).IsTrue();
            plane.ShowGradient = false;
            AssertThat(plane.Visible).IsFalse();
        }
        finally
        {
            plane.Free();
        }

        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    [TestCase]
    public async Task EditorWireframeModeFollowsPatchSunlightAndClearsVentContours()
    {
        var tree = (SceneTree)Engine.GetMainLoop();
        var world = GD.Load<PackedScene>("res://src/microbe_stage/editor/MicrobeEditorWorld.tscn").Instantiate();
        try
        {
            tree.Root.AddChild(world);
            var camera = world.GetNode<MicrobeCamera>("PrimaryCamera");
            var heat = camera.GetNode<HeatGradientPlane>("HeatGradientPlane");
            var vent = CreatePatch("aavolcanic_vent", BiomeType.Vents, 1);
            var dim = CreatePatch("mesopelagic", BiomeType.Mesopelagic, 2);
            dim.Biome.CurrentCompoundAmounts[Compound.Sunlight] = default(BiomeCompoundProperties);

            camera.SetPatchBackground(vent, true);
            for (int i = 0; i < 120 && !heat.Visible; ++i)
                await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);

            AssertThat(camera.WireframeMode).IsTrue();
            AssertThat(camera.ShowVentContours).IsTrue();
            AssertThat(heat.Visible).IsTrue();
            camera.SetPatchBackground(dim, true);
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            AssertThat(camera.WireframeMode).IsFalse();
            AssertThat(heat.Visible).IsFalse();
        }
        finally
        {
            world.Free();
        }

        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    [TestCase]
    public void DarkPatchesLockWireframeModeAndPreserveTheLastLitPreference()
    {
        var clouds = new CompoundCloudSystem();
        try
        {
            clouds.SetPatchLight(0);
            AssertThat(clouds.WireframeModeLocked).IsTrue();
            AssertThat(clouds.ChemicalView).IsTrue();
            clouds.ToggleChemicalView();
            AssertThat(clouds.ChemicalView).IsTrue();

            // Even very dim patches have a day/night cycle. Test a night with zero current light.
            var dim = CreatePatch("mesopelagic", BiomeType.Mesopelagic, 1);
            dim.Biome.CurrentCompoundAmounts[Compound.Sunlight] = default(BiomeCompoundProperties);
            float maximum = dim.Biome.GetCompound(Compound.Sunlight, CompoundAmountType.Biome).Ambient;
            clouds.SetPatchLight(maximum);
            AssertThat(clouds.WireframeModeLocked).IsFalse();
            AssertThat(clouds.ChemicalView).IsFalse();
            clouds.ToggleChemicalView();
            clouds.SetPatchLight(0);
            clouds.ToggleChemicalView();
            clouds.SetPatchLight(maximum);
            AssertThat(clouds.ChemicalView).IsTrue();
            clouds.ToggleChemicalView();
            AssertThat(clouds.ChemicalView).IsFalse();
        }
        finally
        {
            clouds.Free();
        }
    }

    [TestCase]
    public async Task WireframeModeUsesCaveRocksAndRestoresThemInLitWater()
    {
        var tree = (SceneTree)Engine.GetMainLoop();
        var plane = GD.Load<PackedScene>("res://src/microbe_stage/BackgroundPlane.tscn").Instantiate<BackgroundPlane>();
        var root = new Node();
        var parameters = SimulationParameters.Instance;
        var path = parameters.GetVisualResource(VisualResourceIdentifier.BasaltTerrainChunk1).NormalQualityPath;
        using var rock = GD.Load<PackedScene>(path);
        using var detritus = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/OrganicFloc.gdshader") };
        try
        {
            tree.Root.AddChild(root);
            tree.Root.AddChild(plane);
            plane.SetTerrainRoot(root);
            var cave = CreatePatch("underwater_cave", BiomeType.Cave, 1);
            var existing = rock.Instantiate<Node3D>();
            root.AddChild(existing);
            var mesh = existing.GetChild<MeshInstance3D>(0);
            var original = mesh.Mesh;
            plane.SetBackground(parameters.GetBackground(cave.Background), patch: cave);
            plane.UpdateWireframeMode(true, true);
            plane.RegisterDetritus(detritus);
            AssertThat(plane.WireframeMode).IsTrue();
            AssertThat(plane.ShowVentContours).IsFalse();
            AssertThat(detritus.GetShaderParameter("wireframeModeLocked").AsBool()).IsTrue();
            AssertThat(mesh.Mesh).IsSame(original);
            AssertThat(((ShaderMaterial)mesh.MaterialOverride).GetShaderParameter("wireframeMode").AsBool()).IsTrue();
            AssertThat(mesh.HasNode("VentRockShade")).IsFalse();

            var spawned = rock.Instantiate<Node3D>();
            root.AddChild(spawned);
            var other = spawned.GetChild<MeshInstance3D>(0);
            AssertThat(other.MaterialOverride).IsSame(mesh.MaterialOverride);
            plane.SetBackground(parameters.GetBackground("ocean"));
            plane.UpdateWireframeMode(true);
            AssertThat(plane.WireframeMode).IsFalse();
            AssertThat(detritus.GetShaderParameter("wireframeModeLocked").AsBool()).IsFalse();
            AssertThat(mesh.MaterialOverride).IsNull();
            AssertThat(other.MaterialOverride).IsNull();
            AssertThat(mesh.Mesh).IsSame(original);
        }
        finally
        {
            plane.Free();
            root.Free();
        }

        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    [TestCase]
    public async Task WireframeModePreservesTheVentBedAndRestoresBackgroundBlur()
    {
        var tree = (SceneTree)Engine.GetMainLoop();
        var plane = GD.Load<PackedScene>("res://src/microbe_stage/BackgroundPlane.tscn").Instantiate<BackgroundPlane>();
        var settings = Settings.Instance.MicrobeBackgroundBlurStrength;
        float original = settings.Value;
        try
        {
            settings.Value = 2;
            tree.Root.AddChild(plane);
            var blur = plane.GetNode<MeshInstance3D>("BlurResultPlane");
            var parameters = SimulationParameters.Instance;
            plane.SetBackground(parameters.GetBackground("ocean"));
            plane.UpdateWireframeMode(true);
            AssertThat(plane.ShowVentContours).IsFalse();
            AssertThat(blur.Visible).IsTrue();

            // Entering vents with Q already active should match toggling it in the patch.
            plane.SetBackground(parameters.GetBackground("vent"));
            AssertThat(plane.ShowVentContours).IsTrue();
            var bed = plane.FindChild("VentGeology", true, false);
            var section = bed.GetChild(0).GetChild<GeometryInstance3D>(0);
            var material = (ShaderMaterial)section.MaterialOverride;
            var heights = material.GetShaderParameter("faultMap").As<Texture2D>();
            AssertThat(material.GetShaderParameter("wireframeMode").AsBool()).IsTrue();
            AssertThat(blur.Visible).IsFalse();
            plane.UpdateWireframeMode(false);
            AssertThat(blur.Visible).IsTrue();
            AssertThat(material.GetShaderParameter("wireframeMode").AsBool()).IsFalse();
            AssertThat(plane.FindChild("VentGeology", true, false)).IsSame(bed);
            AssertThat(section.MaterialOverride).IsSame(material);
            AssertThat(material.GetShaderParameter("faultMap").As<Texture2D>()).IsSame(heights);

            settings.Value = 0;
            plane.UpdateWireframeMode(true);
            plane.UpdateWireframeMode(false);
            AssertThat(blur.Visible).IsFalse();
            plane.UpdateWireframeMode(true);
            settings.Value = 2;
            AssertThat(blur.Visible).IsFalse();
            plane.SetBackground(parameters.GetBackground("ocean"));
            AssertThat(plane.ShowVentContours).IsFalse();
            AssertThat(blur.Visible).IsTrue();
        }
        finally
        {
            plane.Free();
            settings.Value = original;
        }

        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    [TestCase]
    public async Task WireframeModeVirusDotsFollowLocalCellDensityAndRespectParticleSettings()
    {
        var tree = (SceneTree)Engine.GetMainLoop();
        var plane = GD.Load<PackedScene>("res://src/microbe_stage/BackgroundPlane.tscn").Instantiate<BackgroundPlane>();
        var particles = Settings.Instance.DisplayBackgroundParticles;
        bool original = particles.Value;
        using var detritus = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/OrganicFloc.gdshader") };
        try
        {
            particles.Value = true;
            tree.Root.AddChild(plane);
            var suspended = (ShaderMaterial)plane.GetNode<GpuParticles3D>("SuspendedDebris").MaterialOverride;
            var foreground = (ShaderMaterial)plane.GetNode<GpuParticles3D>("ForegroundDebris").MaterialOverride;
            var vents = SimulationParameters.Instance.GetBackground("vent");
            var patch = CreatePatch("aavolcanic_vent", BiomeType.Vents, 1);
            var swimmer = SimulationCacheTestFixtures.CreateMicrobe(1, "Swimmer", "single", "cytoplasm");
            patch.AddSpecies(swimmer, 2000);
            patch.AddSpecies(SimulationCacheTestFixtures.CreateMicrobe(2, "Grazer", "single", "cytoplasm"), 500);
            plane.SetBackground(vents, patch: patch);
            plane.UpdateWireframeMode(true);
            plane.RegisterDetritus(detritus);
            AssertDensity(0.5f);

            patch.UpdateSpeciesGameplayPopulation(swimmer, 9500);
            plane._Process(1.1);
            AssertDensity(1);
            patch.UpdateSpeciesGameplayPopulation(swimmer, 20000);
            plane._Process(1.1);
            AssertDensity(1);
            particles.Value = false;
            AssertDensity(-1);
            particles.Value = true;
            AssertDensity(1);
            plane.UpdateWireframeMode(false);
            AssertDensity(-1);
            plane.UpdateWireframeMode(true);
            AssertDensity(1);
            plane.QueueBackground(vents, default, CreatePatch("aavolcanic_vent", BiomeType.Vents, 2));
            AssertDensity(0);
            plane.SetBackground(SimulationParameters.Instance.GetBackground("ocean"));
            AssertDensity(-1);

            void AssertDensity(float expected)
            {
                AssertThat(suspended.GetShaderParameter("virusDensity").AsSingle()).IsEqual(expected);
                AssertThat(foreground.GetShaderParameter("virusDensity").AsSingle()).IsEqual(expected);
                AssertThat(detritus.GetShaderParameter("virusDensity").AsSingle()).IsEqual(expected);
            }
        }
        finally
        {
            plane.Free();
            particles.Value = original;
        }

        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    [TestCase]
    public async Task FloatingHazardKeepsItsEmitterWhenWireframeModeChanges()
    {
        var tree = (SceneTree)Engine.GetMainLoop();
        var viewport = new SubViewport();
        tree.Root.AddChild(viewport);
        try
        {
            var cameraScene = GD.Load<PackedScene>("res://src/microbe_stage/MicrobeCamera.tscn");
            var camera = cameraScene.Instantiate<MicrobeCamera>();
            viewport.AddChild(camera);
            var plane = camera.GetNode<BackgroundPlane>("BackgroundPlane");
            var parameters = SimulationParameters.Instance;
            plane.SetBackground(parameters.GetBackground("vent"));
            var scene = GD.Load<PackedScene>("res://src/microbe_stage/ToxinCloud.tscn");
            var cloud = scene.Instantiate<ToxinCloud>();
            viewport.AddChild(cloud);
            var original = cloud.DrawPass1;
            var marker = cloud.GetNode<MeshInstance3D>("Warning");
            uint layers = cloud.Layers;
            AssertThat(marker.Visible).IsFalse();

            camera.UpdateWireframeMode(true);
            cloud._Process(0);
            AssertThat(marker.Visible).IsTrue();
            AssertThat(cloud.Layers).IsEqual(0U);
            AssertThat(cloud.Emitting).IsTrue();
            var arriving = scene.Instantiate<ToxinCloud>();
            viewport.AddChild(arriving);
            var second = arriving.GetNode<MeshInstance3D>("Warning");
            AssertThat(second.Visible).IsTrue();

            // Spent hazards can still have particles left to fade out.
            arriving.Emitting = false;
            arriving._Process(0);
            AssertThat(second.Visible).IsFalse();
            AssertThat(marker.Visible).IsTrue();
            camera.UpdateWireframeMode(false);
            cloud._Process(0);
            AssertThat(marker.Visible).IsFalse();
            AssertThat(cloud.Layers).IsEqual(layers);
            AssertThat(cloud.DrawPass1).IsSame(original);
            camera.SetPatchBackground(CreatePatch("underwater_cave", BiomeType.Cave, 1), false);
            camera.UpdateWireframeMode(true, true);
            cloud._Process(0);
            AssertThat(marker.Visible).IsTrue();
            AssertThat(marker.GetInstanceShaderParameter("hazardRadius").AsSingle()).IsEqual(2.0f);
            camera.UpdateWireframeMode(true);
            cloud._Process(0);
            plane.SetBackground(parameters.GetBackground("ocean"));
            cloud._Process(0);
            AssertThat(marker.Visible).IsFalse();
            AssertThat(cloud.Layers).IsEqual(layers);
        }
        finally
        {
            viewport.Free();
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
            var original = (BaseMaterial3D)mesh.GetActiveMaterial(0);
            var originalMesh = mesh.Mesh;
            plane.SetTerrainRoot(terrain);
            plane.SetBackground(parameters.GetBackground("vent"));
            var material = (ShaderMaterial)mesh.MaterialOverride;
            AssertThat(mesh.Mesh).IsNotSame(originalMesh);
            AssertThat(mesh.Mesh.GetSurfaceCount()).IsEqual(1);
            AssertThat(material.Shader.ResourcePath).IsEqual("res://shaders/VentRock.gdshader");
            AssertThat(original.AOTexture).IsNotNull();
            AssertThat(material.GetShaderParameter("rockOcclusion").As<Texture2D>()).IsSame(original.AOTexture);

            var spawned = rock.Instantiate<Node3D>();
            terrain.AddChild(spawned);
            var otherMesh = spawned.GetChild<MeshInstance3D>(0);
            AssertThat(otherMesh.Mesh).IsSame(mesh.Mesh);
            AssertThat(otherMesh.MaterialOverride).IsSame(material);
            AssertThat(otherMesh.HasNode("VentRockShade")).IsTrue();
            AssertThat(mesh.GetSurfaceOverrideMaterial(0)).IsSame(original);

            // A different shape needs its own UV layout but the same water and lighting as existing rocks.
            plane.UpdateWireframeMode(true);
            plane.UpdateLightLevel(0.41f);
            var secondPath = parameters.GetVisualResource(VisualResourceIdentifier.PyriteTerrain2).NormalQualityPath;
            using var secondRock = GD.Load<PackedScene>(secondPath);
            var variant = secondRock.Instantiate<Node3D>();
            var variantMesh = variant.GetChild<MeshInstance3D>(0);
            var variantOriginal = (BaseMaterial3D)variantMesh.GetActiveMaterial(0);
            var secondOriginalMesh = variantMesh.Mesh;
            terrain.AddChild(variant);
            var variantMaterial = (ShaderMaterial)variantMesh.MaterialOverride;
            AssertThat(variantMesh.Mesh).IsNotSame(secondOriginalMesh);
            AssertThat(variantMesh.Mesh).IsNotSame(mesh.Mesh);
            AssertThat(variantMaterial).IsNotSame(material);
            AssertThat(variantMaterial.GetShaderParameter("rockOcclusion").As<Texture2D>())
                .IsSame(variantOriginal.AOTexture);
            AssertThat(variantMaterial.GetShaderParameter("detailNoise").As<Texture2D>())
                .IsSame(material.GetShaderParameter("detailNoise").As<Texture2D>());
            AssertThat(variantMaterial.GetShaderParameter("lightLevel").AsSingle()).IsEqual(0.41f);

            // Each rotated mesh samples its own volume, but all instances share the sediment surface.
            var shade = mesh.GetNode<MeshInstance3D>("VentRockShade");
            var secondShade = variantMesh.GetNode<MeshInstance3D>("VentRockShade");
            var contact = (ShaderMaterial)shade.MaterialOverride;
            AssertThat(material.GetShaderParameter("wireframeMode").AsBool()).IsTrue();
            AssertThat(variantMaterial.GetShaderParameter("wireframeMode").AsBool()).IsTrue();
            AssertThat(contact.GetShaderParameter("wireframeMode").AsBool()).IsTrue();
            plane.UpdateWireframeMode(false);
            AssertThat(variantMaterial.GetShaderParameter("wireframeMode").AsBool()).IsFalse();
            AssertThat(contact.GetShaderParameter("wireframeMode").AsBool()).IsFalse();
            AssertThat(material.GetShaderParameter("rockOcclusion").As<Texture2D>()).IsSame(original.AOTexture);
            AssertThat(secondShade.Mesh).IsSame(shade.Mesh);
            AssertThat(secondShade.MaterialOverride).IsSame(contact);
            var map = contact.GetShaderParameter("contactMap").As<Texture3D>();
            int first = shade.GetInstanceShaderParameter("contactIndex").AsInt32();
            int second = secondShade.GetInstanceShaderParameter("contactIndex").AsInt32();
            AssertThat(first).IsEqual(map.GetMeta(path.GetFile().GetBaseName()).AsInt32());
            AssertThat(second).IsEqual(map.GetMeta(secondPath.GetFile().GetBaseName()).AsInt32());
            AssertThat(second).IsNotEqual(first);
            AssertThat(map.GetDepth()).IsGreater(Math.Max(first, second) * map.GetWidth());

            var bed = plane.FindChild("VentGeology", true, false);
            var floor = (ShaderMaterial)bed.GetChild(0).GetChild<GeometryInstance3D>(0).MaterialOverride;
            AssertThat(contact.GetShaderParameter("faultMap").As<Texture2D>())
                .IsSame(floor.GetShaderParameter("faultMap").As<Texture2D>());
            plane.Position = new Vector3(260, 0, -263);
            plane.PlaneOffset = -45;
            plane._Process(0);
            AssertThat(contact.GetShaderParameter("faultOrigin").AsVector2())
                .IsEqual(floor.GetShaderParameter("faultOrigin").AsVector2());
            AssertThat(contact.GetShaderParameter("bedDistance").AsSingle()).IsEqual(45.0f);

            plane.UpdateLightLevel(0.72f);
            AssertThat(material.GetShaderParameter("lightLevel").AsSingle()).IsEqual(0.72f);
            AssertThat(variantMaterial.GetShaderParameter("lightLevel").AsSingle()).IsEqual(0.72f);
            AssertThat(contact.GetShaderParameter("lightLevel").AsSingle()).IsEqual(0.72f);

            plane.SetBackground(parameters.GetBackground("ocean"));
            AssertThat(mesh.Mesh).IsSame(originalMesh);
            AssertThat(otherMesh.Mesh).IsSame(originalMesh);
            AssertThat(variantMesh.Mesh).IsSame(secondOriginalMesh);
            AssertThat(variantMesh.HasNode("VentRockShade")).IsFalse();
            AssertThat(variantMesh.MaterialOverride).IsNull();
            AssertThat(variantMesh.GetActiveMaterial(0)).IsSame(variantOriginal);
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

    [TestCase]
    public void VentWallsBlockMovementAndUnloadWhenLeavingThePatch()
    {
        using var simulation = new MicrobeWorldSimulation();
        simulation.ResolveNodeReferences();
        var terrain = simulation.MicrobeTerrainSystem;
        var physics = simulation.PhysicalWorld;
        physics.RemoveGravity();
        terrain.SetPatch(CreatePatch("aavolcanic_vent", BiomeType.Vents, 1));
        var highGround = new Vector3(-120, 0, -5);
        var oldCell = simulation.EntitySystem.Create(new WorldPosition(highGround), default(CellProperties),
            PhysicsHelpers.CreatePhysicsForMicrobe());

        terrain.PrepareWalls(simulation, Vector3.Zero);
        AssertThat(terrain.IsPositionBlocked(highGround, 1)).IsTrue();
        AssertThat(terrain.IsPositionBlocked(oldCell.Get<WorldPosition>().Position, 1)).IsFalse();
        AssertThat(terrain.IsPositionBlocked(new Vector3(75, 0, 0), 1)).IsFalse();

        // Approach from open water along a section seam. The exposed edge, ray hit and body must agree.
        var hits = new PhysicsRayWithUserData[16];
        var direction = Vector3.Left * 125;
        int count = physics.CastRayGetAllHits(Vector3.Zero, direction, hits);
        AssertThat(count).IsGreater(0);
        float fraction = 1;
        for (int i = 0; i < count; ++i)
            fraction = Math.Min(fraction, hits[i].HitFraction);

        var contact = direction * fraction;
        AssertThat(terrain.Walls.TryFindSurface(contact, 0.05f, out var point, out var normal)).IsTrue();
        AssertThat(normal.X).IsGreater(0.0f);
        var edge = new Vector2(point.X, point.Z);
        AssertThat(terrain.Walls.CrossesSurface(edge + Vector2.Right, edge + Vector2.Left)).IsTrue();
        AssertThat(terrain.Walls.CrossesSurface(Vector2.Zero, edge + Vector2.Right)).IsFalse();
        AssertThat(terrain.IsPositionBlocked(point + Vector3.Right * 0.25f, 0.5f)).IsTrue();
        using var shape = PhysicsShape.CreateCylinder(0.5f, 0.65f);
        var body = simulation.CreateMovingBodyWithAxisLock(shape, contact + Vector3.Right * 3,
            Quaternion.Identity, Vector3.Up, true);
        for (int i = 0; i < 60; ++i)
        {
            physics.SetOnlyBodyVelocity(body, -normal * 10);
            physics.ProcessPhysics(1.0f / 60);
            AssertThat(VentGeology.IsSolid(physics.ReadBodyPosition(body).Position)).IsFalse();
        }

        AssertThat(terrain.Walls.TryFindSurface(physics.ReadBodyPosition(body).Position, 1, out _, out _)).IsTrue();
        simulation.DestroyBody(body);

        terrain.PrepareWalls(simulation, Vector3.Right * 1400);
        AssertThat(physics.CastRayGetAllHits(Vector3.Zero, direction, hits)).IsEqual(0);
        terrain.PrepareWalls(simulation, Vector3.Zero);
        AssertThat(physics.CastRayGetAllHits(Vector3.Zero, direction, hits)).IsGreater(0);
        terrain.SetPatch(CreatePatch("default", BiomeType.Epipelagic, 2));
        terrain.PrepareWalls(simulation, Vector3.Zero);
        AssertThat(physics.CastRayGetAllHits(Vector3.Zero, direction, hits)).IsEqual(0);
        AssertThat(terrain.IsPositionBlocked(highGround, 1)).IsFalse();
    }

    [TestCase]
    public void TidePoolBasinsConnectAcrossGroupsWithClearance()
    {
        // Four complete groups straddle the origin. Keep the search and its clearance
        // inside the streamed sections, including at negative coordinates.
        const int half = 125;
        const int width = 2 * half + 1;
        const int step = VentGeology.Spacing;
        const float radius = 8;

        // A bank nearest to the midpoint of a step is up to half a step along the
        // path from either endpoint. Reserve enough room for the entire swept disc.
        float clearance = MathF.Sqrt(radius * radius + step * step * 0.25f);
        using var simulation = new MicrobeWorldSimulation();
        simulation.ResolveNodeReferences();
        var walls = simulation.MicrobeTerrainSystem.Walls;
        foreach (long seed in new[] { 1L, 101L, 7600486686816729012L })
        {
            var pool = new TidePoolGeology(seed);
            walls.Update(simulation, Vector3.Zero, true, pool);
            var water = new bool[width * width];
            int solid = 0;
            for (int z = -half; z <= half; ++z)
            {
                for (int x = -half; x <= half; ++x)
                {
                    var point = new Vector3(step * x, 0, step * z);
                    if (walls.IsSolid(point))
                    {
                        ++solid;
                        continue;
                    }

                    water[(z + half) * width + x + half] = !walls.TryFindSurface(point, clearance, out _, out _);
                }
            }

            AssertThat(solid).IsGreater(water.Length * 4 / 10).IsLess(water.Length * 7 / 10);
            var visited = new bool[water.Length];
            var queue = new Queue<int>();
            Visit(half * width + half);
            while (queue.TryDequeue(out int point))
            {
                if (point % width != 0)
                    Visit(point - 1);
                if (point % width != width - 1)
                    Visit(point + 1);
                if (point >= width)
                    Visit(point - width);
                if (point < water.Length - width)
                    Visit(point + width);
            }

            for (int j = -3; j < 3; ++j)
            {
                for (int i = -3; i < 3; ++i)
                {
                    var center = pool.BasinCenter(i, j);
                    int x = (int)MathF.Round(center.X / step);
                    int z = (int)MathF.Round(center.Y / step);
                    AssertThat(visited[(z + half) * width + x + half]).IsTrue();
                }
            }

            void Visit(int index)
            {
                if (!water[index] || visited[index])
                    return;

                visited[index] = true;
                queue.Enqueue(index);
            }
        }
    }

    [TestCase]
    public void TidePoolPocketsAndLagoonsSpanDifferentScales()
    {
        var pool = new TidePoolGeology(7600486686816729012L);

        // This blind fissure opens into a small hollow at its western tip.
        var pocket = new Vector2(-47, -42);
        var lagoon = pool.BasinCenter(5, 0);
        AssertThat(IsWater(pocket)).IsTrue();
        AssertThat(IsWater(pocket + Vector2.Right * 14)).IsTrue();
        AssertThat(IsWater(pocket + Vector2.Left * 14)).IsFalse();
        AssertThat(IsWater(pocket + Vector2.Down * 14)).IsFalse();

        // Trace the two diameters through the actual swimming cut, including the warped shore.
        const float halfHeight = Constants.MICROBE_CAMERA_MAX_HEIGHT;
        const float halfWidth = halfHeight * 16 / 9;
        for (int i = -145; i <= 145; ++i)
        {
            AssertThat(IsWater(lagoon + Vector2.Right * (halfWidth * i / 100))).IsTrue();
            AssertThat(IsWater(lagoon + Vector2.Down * (halfHeight * i / 100))).IsTrue();
        }

        bool IsWater(Vector2 p)
        {
            return pool.HeightAt(new Vector3(p.X, 0, p.Y)) < TidePoolGeology.SwimmingLevel;
        }
    }

    [TestCase]
    public void TidePoolBedMatchesAttachmentsAndLightingAcrossTileBoundaries()
    {
        var pool = new TidePoolGeology(7600486686816729012L);
        var lagoon = pool.BasinCenter(5, 0);
        float shallowest = float.MaxValue;
        float deepest = 0;
        for (int x = -120; x <= 120; x += 4)
        {
            var p = new Vector3(lagoon.X + x, 0, lagoon.Y);
            AssertThat(PilusAttachment.TryGetBedDepth(BiomeType.Tidepool, p, out float depth, pool)).IsTrue();
            shallowest = Math.Min(shallowest, depth);
            deepest = Math.Max(deepest, depth);
        }

        AssertThat(shallowest).IsGreater(0.0f);
        AssertThat(deepest).IsLessEqual(10.0f);
        AssertThat(deepest - shallowest).IsGreater(3.0f);

        var rocks = new TidePoolRocks();
        try
        {
            ((SceneTree)Engine.GetMainLoop()).Root.AddChild(rocks);
            rocks.SetSeed(pool.Seed);
            rocks.UpdateView(Vector2.Zero, 9, 0);
            var tiles = rocks.GetChildren().OfType<MeshInstance3D>();
            var east = tiles.Single(t => t.Position == Vector3.Zero);

            // A slab can project beyond its tile, so the bounding box no longer gives the grid pitch.
            var west = tiles.Where(t => t.Position.X < 0 && t.Position.Z == 0).MaxBy(t => t.Position.X)!;
            int size = (int)-west.Position.X;
            using var left = west.Mesh.SurfaceGetArrays(0);
            using var right = east.Mesh.SurfaceGetArrays(0);
            var leftVertices = left[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var rightVertices = right[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var leftNormals = left[(int)Mesh.ArrayType.Normal].AsVector3Array();
            var rightNormals = right[(int)Mesh.ArrayType.Normal].AsVector3Array();
            var leftShade = left[(int)Mesh.ArrayType.TexUV2].AsVector2Array();
            var rightShade = right[(int)Mesh.ArrayType.TexUV2].AsVector2Array();
            for (int z = 0; z <= size; ++z)
            {
                int i = z * (size + 1);
                var point = rightVertices[i];
                AssertThat(leftVertices[i + size] + west.Position).IsEqual(point);
                AssertThat(leftNormals[i + size]).IsEqual(rightNormals[i]);
                AssertThat(leftShade[i + size]).IsEqual(rightShade[i]);
                if (PilusAttachment.TryGetBedDepth(BiomeType.Tidepool, point, out var depth, pool))
                {
                    AssertThat(point.Y).IsEqualApprox(-depth, 0.001f);
                }
                else
                {
                    AssertThat(point.Y).IsGreaterEqual(0.0f);
                }
            }
        }
        finally
        {
            rocks.Free();
        }
    }

    [TestCase]
    public async Task TidePoolOutcropsStayOnSolidBanksAndRepeatAfterStreaming()
    {
        var tree = (SceneTree)Engine.GetMainLoop();
        var pool = new TidePoolGeology(7600486686816729012L);
        var rocks = new TidePoolRocks();
        try
        {
            tree.Root.AddChild(rocks);
            rocks.SetSeed(pool.Seed);
            rocks.UpdateView(Vector2.Zero, 9, 0);
            var tile = rocks.GetChildren().OfType<MeshInstance3D>().Single(t => t.Position == Vector3.Zero);
            AssertThat(tile.Mesh.GetSurfaceCount()).IsEqual(2);
            using var surface = tile.Mesh.SurfaceGetArrays(1);
            var vertices = surface[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var indices = surface[(int)Mesh.ArrayType.Index].AsInt32Array();
            AssertThat(vertices.Min(v => v.Y)).IsEqual(0.0f);
            AssertThat(vertices.Max(v => v.Y)).IsGreater(8.0f);
            AssertThat(vertices.All(v => pool.HeightAt(v) > TidePoolGeology.SwimmingLevel)).IsTrue();
            bool steepFace = false;
            float minimum = float.MaxValue;
            for (int i = 0; i < indices.Length; i += 3)
            {
                var a = vertices[indices[i]];
                var b = vertices[indices[i + 1]];
                var c = vertices[indices[i + 2]];
                minimum = Math.Min(minimum, pool.HeightAt((a + b + c) / 3));
                var normal = (b - a).Cross(c - a);
                if (normal.LengthSquared() > 1 && Math.Abs(normal.Normalized().Y) < 0.2f)
                    steepFace = true;
            }

            AssertThat(minimum).IsGreater(TidePoolGeology.SwimmingLevel);
            AssertThat(steepFace).IsTrue();

            rocks.UpdateView(new Vector2(-256, 256), 9, 0);
            rocks.UpdateView(Vector2.Zero, 33, 0);
            var rebuilt = rocks.GetChildren().OfType<MeshInstance3D>().Single(t => t.Position == Vector3.Zero);
            using var repeated = rebuilt.Mesh.SurfaceGetArrays(1);
            AssertThat(repeated[(int)Mesh.ArrayType.Vertex].AsVector3Array().SequenceEqual(vertices)).IsTrue();

            // The debris and breaker masks must move with the mesh window, including its negative coordinates.
            using var mask = rocks.CreateBankMask();
            var origin = rocks.BankOrigin;
            for (int z = 0; z < mask.GetHeight(); z += 7)
            {
                for (int x = 0; x < mask.GetWidth(); x += 7)
                {
                    int i = x + (int)(origin.X / origin.Z);
                    int j = z + (int)(origin.Y / origin.Z);
                    var bank = pool.Sample(i, j, out var roof);
                    var pixel = mask.GetPixel(x, z);
                    AssertThat(pixel.R8).IsEqual((int)bank);
                    AssertThat(pixel.G8).IsEqual((int)roof);
                }
            }
        }
        finally
        {
            rocks.Free();
        }

        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    [TestCase]
    public async Task TidePoolSprayLeavesTheShoreAndReturnsToWaterAfterStreaming()
    {
        var tree = (SceneTree)Engine.GetMainLoop();
        var pool = new TidePoolGeology(7600486686816729012L);
        var rocks = new TidePoolRocks();
        try
        {
            tree.Root.AddChild(rocks);
            rocks.SetSeed(pool.Seed);
            rocks.UpdateView(Vector2.Zero, 9, 0);
            using var spray = OriginSpray();
            var launches = spray[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var offsets = spray[(int)Mesh.ArrayType.TexUV2].AsVector2Array();
            AssertThat(launches.Length).IsEqual(offsets.Length);
            AssertThat(launches.Any(v => v.Y < 1)).IsTrue();
            for (int i = 0; i < launches.Length; i += 4)
            {
                var launch = launches[i];
                var landing = launch + new Vector3(offsets[i].X, 0, offsets[i].Y);
                AssertThat(Math.Abs(pool.HeightAt(launch) - TidePoolGeology.SwimmingLevel)).IsLess(0.002f);
                AssertThat(pool.HeightAt(landing)).IsLess(TidePoolGeology.SwimmingLevel);
            }

            rocks.UpdateView(new Vector2(256, -256), 9, 0);
            rocks.UpdateView(Vector2.Zero, 33, 0);
            using var rebuilt = OriginSpray();
            AssertThat(rebuilt[(int)Mesh.ArrayType.Vertex].AsVector3Array().SequenceEqual(launches)).IsTrue();
            AssertThat(rebuilt[(int)Mesh.ArrayType.TexUV2].AsVector2Array().SequenceEqual(offsets)).IsTrue();
        }
        finally
        {
            rocks.Free();
        }

        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);

        Godot.Collections.Array OriginSpray()
        {
            var tile = rocks.GetChildren().OfType<MeshInstance3D>().Single(t => t.Position == Vector3.Zero);
            var spray = tile.GetChild<MeshInstance3D>(0);
            AssertThat(spray.MaterialOverride).IsSame(rocks.SprayMaterial);
            return spray.Mesh.SurfaceGetArrays(0);
        }
    }

    [TestCase]
    public void TidePoolTunnelPassesSwimmersAndBanksMatchTheJoltCut()
    {
        using var simulation = new MicrobeWorldSimulation();
        simulation.ResolveNodeReferences();
        var terrain = simulation.MicrobeTerrainSystem;
        var physics = simulation.PhysicalWorld;
        physics.RemoveGravity();
        var biome = SimulationParameters.Instance.GetBiome("tidepool");
        var patch = new Patch(new LocalizedString("Tide pool"), 8, biome, BiomeType.Tidepool,
            new PatchSnapshot((BiomeConditions)biome.Conditions.Clone(), biome.Background), 7600486686816729012L);
        terrain.SetPatch(patch);
        var rock = new Vector3(-48, 0, 0);
        var cell = simulation.EntitySystem.Create(new WorldPosition(rock), default(CellProperties),
            PhysicsHelpers.CreatePhysicsForMicrobe());
        terrain.PrepareWalls(simulation, Vector3.Zero);
        var walls = terrain.Walls;
        var pool = walls.Pool!.Value;
        AssertThat(terrain.InVents).IsFalse();
        AssertThat(terrain.IsPositionBlocked(rock, 1)).IsTrue();
        AssertThat(terrain.IsPositionBlocked(cell.Get<WorldPosition>().Position, 1)).IsFalse();
        AssertThat(PilusAttachment.TryGetBedDepth(BiomeType.Tidepool, rock, out _, pool)).IsFalse();
        foreach (var sample in new Vector2I[] { new(-7, 6), new(-7, 8), new(-6, 10), new(-9, 12) })
        {
            AssertThat(pool.Sample(sample.X, sample.Y, out var roof) < TidePoolGeology.SwimmingLevel).IsTrue();
            AssertThat(roof > TidePoolGeology.SwimmingLevel).IsTrue();
        }

        // A broad swimmer can take the covered bend, then turn into the next channel.
        Swim(10, Vector3.Zero,
        [
            new(-32, 0, 11), new(-34, 0, 35), new(-36, 0, 59), new(-67, 0, 73),
            new(-38, 0, 85), new(-31, 0, 105), new(-24, 0, 125), new(5, 0, 140),
        ]);

        // A narrower shortcut still admits a radius-eight body.
        var pinch = new Vector3(8, 0, -112);
        AssertThat(walls.Overlaps(pinch, 8)).IsFalse();
        AssertThat(walls.Overlaps(pinch, 9)).IsTrue();
        Swim(8, new Vector3(-13, 0, -141),
        [
            new(-4, 0, -114), pinch, new(22, 0, -109), new(45, 0, -105), new(59, 0, -75),
        ]);

        var hits = new PhysicsRayWithUserData[32];

        // A ray coplanar with the shared face of two Jolt hulls can skip their leading edge.
        // Check both sides, then push a finite body directly along the seam.
        foreach (var ray in new[] { rock + Vector3.Forward * 0.25f, rock + Vector3.Back * 0.25f })
        {
            int count = physics.CastRayGetAllHits(Vector3.Zero, ray, hits);
            AssertThat(count).IsGreater(0);
            float fraction = 1;
            for (int i = 0; i < count; ++i)
                fraction = Math.Min(fraction, hits[i].HitFraction);

            AssertThat(walls.TryFindSurface(ray * fraction, 0.05f, out var cut, out var normal)).IsTrue();
            AssertThat(normal.X).IsGreater(0.0f);
            AssertThat(walls.IsSolid(cut + normal * 0.15f)).IsFalse();
            AssertThat(walls.IsSolid(cut - normal * 0.15f)).IsTrue();
            AssertThat(walls.Overlaps(cut + normal * 0.5f, 1)).IsTrue();
        }

        AssertThat(walls.CrossesSurface(Vector2.Zero, new Vector2(rock.X, rock.Z))).IsTrue();
        using var shape = PhysicsShape.CreateCylinder(0.5f, 1.25f);
        var probe = simulation.CreateMovingBodyWithAxisLock(shape, new Vector3(-36, 0, 0), Quaternion.Identity,
            Vector3.Up, true);
        for (int step = 0; step < 60; ++step)
        {
            physics.SetOnlyBodyVelocity(probe, Vector3.Left * 10);
            physics.ProcessPhysics(1.0f / 60);
            AssertThat(walls.IsSolid(physics.ReadBodyPosition(probe).Position)).IsFalse();
        }

        AssertThat(walls.TryFindSurface(physics.ReadBodyPosition(probe).Position, 1.4f, out var point, out _)).IsTrue();
        simulation.DestroyBody(probe);

        terrain.PrepareWalls(simulation, Vector3.Left * 1400);
        AssertThat(physics.CastRayGetAllHits(Vector3.Zero, rock, hits)).IsEqual(0);
        terrain.PrepareWalls(simulation, Vector3.Zero);
        AssertThat(physics.CastRayGetAllHits(Vector3.Zero, rock, hits)).IsGreater(0);
        terrain.SetPatch(CreatePatch("aavolcanic_vent", BiomeType.Vents, 1));
        terrain.PrepareWalls(simulation, Vector3.Zero);
        AssertThat(walls.Pool.HasValue).IsFalse();
        AssertThat(terrain.InVents).IsTrue();
        AssertThat(terrain.IsPositionBlocked(rock, 1)).IsFalse();
        terrain.SetPatch(CreatePatch("default", BiomeType.Epipelagic, 2));
        terrain.PrepareWalls(simulation, Vector3.Zero);
        AssertThat(walls.TryFindSurface(point, 100, out _, out _)).IsFalse();

        void Swim(float radius, Vector3 start, Vector3[] course)
        {
            using var swimmer = PhysicsShape.CreateCylinder(0.5f, radius);
            var body = simulation.CreateMovingBodyWithAxisLock(swimmer, start, Quaternion.Identity, Vector3.Up, true);
            foreach (var target in course)
            {
                for (int step = 0; step < 180; ++step)
                {
                    var here = physics.ReadBodyPosition(body).Position;
                    AssertThat(walls.IsSolid(here)).IsFalse();
                    if (here.DistanceSquaredTo(target) < 0.25f)
                        break;

                    physics.SetOnlyBodyVelocity(body, (target - here).Normalized() * 16);
                    physics.ProcessPhysics(1.0f / 60);
                }

                AssertThat(physics.ReadBodyPosition(body).Position.DistanceTo(target)).IsLess(0.5f);
            }

            simulation.DestroyBody(body);
        }
    }

    [TestCase]
    public void VentMapShiftsMatchFreshSamplesOnBothSidesOfTheOrigin()
    {
        const int width = 33;
        var samples = new byte[width * width];
        var previous = new Vector2I(width, 0);
        Vector2I[] origins = [Vector2I.Zero, new(-21, 13), new(-9, -10), new(605, -403)];
        foreach (var origin in origins)
        {
            VentGeology.FillHeightMap(samples, width, origin, origin - previous);
            for (int z = 0; z < width; ++z)
            {
                for (int x = 0; x < width; ++x)
                {
                    var expected = VentGeology.Sample(origin.X + x, origin.Y + z);
                    AssertThat((int)samples[z * width + x]).IsEqual((int)expected);
                }
            }

            previous = origin;
        }
    }

    [TestCase]
    public async Task VentMatModelsFollowQualityAndUnload()
    {
        using var scene = GD.Load<PackedScene>("res://src/microbe_stage/BackgroundPlane.tscn");
        var tree = (SceneTree)Engine.GetMainLoop();
        var plane = scene.Instantiate<BackgroundPlane>();
        var settings = Settings.Instance;
        var original = settings.Clone();
        try
        {
            GraphicsPresets.ApplyPreset(GraphicsPresets.Preset.Medium, settings);
            tree.Root.AddChild(plane);
            var parameters = SimulationParameters.Instance;
            var vents = parameters.GetBackground("vent");
            var terrain = new Node();
            plane.AddChild(terrain);
            plane.SetTerrainRoot(terrain);
            var path = parameters.GetVisualResource(VisualResourceIdentifier.PyriteTerrain1).NormalQualityPath;
            using var pyrite = GD.Load<PackedScene>(path);
            var crystal = pyrite.Instantiate<Node3D>();
            terrain.AddChild(crystal);
            var face = crystal.GetChild<MeshInstance3D>(0);
            var patch = CreatePatch("aavolcanic_vent", BiomeType.Vents, 1);
            var settler = SimulationCacheTestFixtures.CreateMicrobe(2, "Settler", "single", "cytoplasm");
            settler.ModifiableBehaviour.Activity = 0;
            patch.AddSpecies(settler, 20);
            plane.SetBackground(vents, patch: patch);
            var bed = plane.FindChild("VentGeology", true, false);
            var rock = (ShaderMaterial)bed.GetChild(0).GetChild<GeometryInstance3D>(0).MaterialOverride;
            var blur = (ShaderMaterial)plane.GetNode<MeshInstance3D>("BlurResultPlane").MaterialOverride;
            AssertThat(plane.FindChild("VentMatCells", true, false)).IsNull();
            AssertThat(rock.GetShaderParameter("hasMats").AsBool()).IsTrue();

            // Even without modelled mats the final pass should follow the live distortion setting.
            AssertThat(blur.GetShaderParameter("distortionFactor").AsSingle()).IsGreater(0.0f);
            settings.MicrobeDistortionStrength.Value = 0;
            AssertThat(blur.GetShaderParameter("distortionFactor").AsSingle()).IsEqual(0.0f);

            plane.UpdateWireframeMode(true);
            GraphicsPresets.ApplyPreset(GraphicsPresets.Preset.High, settings);
            AssertThat(blur.GetShaderParameter("distortionFactor").AsSingle()).IsGreater(0.0f);
            plane._Process(1.1);
            var models = (MultiMeshInstance3D)plane.FindChild("VentMatCells", true, false);
            AssertThat(models.Multimesh.InstanceCount).IsGreater(0);
            var forest = models.GetNode<MultiMeshInstance3D>("VentStreamers");
            var wall = models.GetNode<MultiMeshInstance3D>("VentGarden");
            var fringe = face.GetNode<MultiMeshInstance3D>("VentGarden");
            AssertThat(fringe.MaterialOverride).IsSame(wall.MaterialOverride);
            AssertThat(fringe.Multimesh.InstanceCount).IsGreater(0);

            var spawned = pyrite.Instantiate<Node3D>();
            terrain.AddChild(spawned);
            AssertThat(spawned.GetChild(0).GetNode<MultiMeshInstance3D>("VentGarden").Multimesh)
                .IsSame(fringe.Multimesh);
            AssertThat(forest.Multimesh.InstanceCount).IsGreater(0);
            AssertThat(forest.MaterialOverride).IsSame(models.MaterialOverride);
            AssertThat(forest.Multimesh.Mesh).IsInstanceOf<CylinderMesh>();
            AssertThat(rock.GetShaderParameter("raisedMats").AsBool()).IsTrue();
            var material = (ShaderMaterial)models.MaterialOverride;
            var garden = (ShaderMaterial)wall.MaterialOverride;
            AssertThat(material.GetShaderParameter("wireframeMode").AsBool()).IsTrue();
            AssertThat(garden.GetShaderParameter("wireframeMode").AsBool()).IsTrue();
            AssertThat(models.Visible).IsTrue();
            plane.UpdateWireframeMode(false);
            AssertThat(material.GetShaderParameter("wireframeMode").AsBool()).IsFalse();
            AssertThat(garden.GetShaderParameter("wireframeMode").AsBool()).IsFalse();
            AssertThat(material.GetShaderParameter("bedMap").As<Texture2D>().GetSize()).IsEqual(new Vector2(512, 512));
            AssertThat(blur.GetShaderParameter("matMask").As<Texture2D>())
                .IsSame(rock.GetShaderParameter("microbialMats").As<Texture2D>());

            GraphicsPresets.ApplyPreset(GraphicsPresets.Preset.VeryHigh, settings);
            plane.Position = new Vector3(270, 0, -280);
            plane.PlaneOffset = -45;
            plane._Process(1.1);
            AssertThat(plane.FindChild("VentMatCells", true, false)).IsSame(models);
            AssertThat(material.GetShaderParameter("faultOrigin").AsVector2())
                .IsEqual(rock.GetShaderParameter("faultOrigin").AsVector2());
            AssertThat(blur.GetShaderParameter("matView").AsVector3()).IsEqual(new Vector3(270, -280, 45));

            var viewport = plane.GetNode<SubViewport>("BackgroundViewport");
            settings.MicrobeBackgroundBlurStrength.Value = 0;
            AssertThat(models.Position.Y).IsEqual(0.0f);
            settings.MicrobeBackgroundBlurStrength.Value = 1;
            AssertThat(models.Position.Y).IsEqual(viewport.GetCamera3D().Position.Z);

            plane.PlaneOffset = -83;
            plane._Process(0);
            AssertThat(models.Visible).IsFalse();
            AssertThat(forest.IsVisibleInTree()).IsFalse();
            AssertThat(wall.IsVisibleInTree()).IsFalse();
            plane.PlaneOffset = -19;
            plane._Process(0);
            AssertThat(models.Visible).IsTrue();

            GraphicsPresets.ApplyPreset(GraphicsPresets.Preset.Low, settings);
            plane._Process(1.1);
            AssertThat(plane.FindChild("VentMatCells", true, false)).IsNull();
            AssertThat(rock.GetShaderParameter("hasMats").AsBool()).IsTrue();
            AssertThat(rock.GetShaderParameter("raisedMats").AsBool()).IsFalse();
            AssertThat(plane.FindChild("VentGarden", true, false)).IsNull();
            AssertThat(blur.GetShaderParameter("matMask").As<Texture2D>()).IsNull();
            AssertThat(blur.GetShaderParameter("matView").AsVector3()).IsEqual(Vector3.Zero);

            GraphicsPresets.ApplyPreset(GraphicsPresets.Preset.High, settings);
            plane.SetBackground(vents, patch: patch);
            AssertThat(plane.FindChild("VentStreamers", true, false)).IsNotNull();

            // A neighbouring patch can keep its eukaryotic mat without retaining old bacterial streamers.
            var adjacent = CreatePatch("aavolcanic_vent", BiomeType.Vents, 3);
            var eukaryote = SimulationCacheTestFixtures.CreateMicrobe(4, "Attached", "single", "cytoplasm", "nucleus");
            eukaryote.ModifiableBehaviour.Activity = 0;
            eukaryote.IsBacteria = false;
            adjacent.AddSpecies(eukaryote, 50);
            plane.QueueBackground(vents, default, adjacent);
            AssertThat(plane.FindChild("VentMatCells", true, false)).IsNotNull();
            AssertThat(plane.FindChild("VentStreamers", true, false)).IsNull();
            AssertThat(plane.FindChild("VentGarden", true, false)).IsNull();

            plane.QueueBackground(vents, default, CreatePatch("aavolcanic_vent", BiomeType.Vents, 2));
            AssertThat(plane.FindChild("VentMatCells", true, false)).IsNull();
            plane.SetBackground(vents, patch: patch);
            plane.SetBackground(parameters.GetBackground("ocean"));
            AssertThat(plane.FindChild("VentMatCells", true, false)).IsNull();
            AssertThat(blur.GetShaderParameter("matMask").As<Texture2D>()).IsNull();
            AssertThat(patch.GetSpeciesGameplayPopulation(settler)).IsEqual(20L);
        }
        finally
        {
            plane.Free();
            settings.LoadFromObject(original);
        }

        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    [TestCase]
    public void VentMatsUseOnlySessileCellsWeightedByLocalGameplayPopulation()
    {
        var patch = CreatePatch("aavolcanic_vent", BiomeType.Vents, 1);
        var round = SimulationCacheTestFixtures.CreateMicrobe(3, "Round", "single", "cytoplasm", "chromatophore");
        var rod = SimulationCacheTestFixtures.CreateMicrobe(7, "Rod", "single", "cytoplasm", "rusticyanin");
        var swimmer = SimulationCacheTestFixtures.CreateMicrobe(1, "Swimmer", "single", "cytoplasm");
        round.ModifiableBehaviour.Activity = 0;
        rod.ModifiableBehaviour.Activity = Constants.SESSILE_ACTIVITY_THRESHOLD - 1;
        swimmer.ModifiableBehaviour.Activity = Constants.SESSILE_ACTIVITY_THRESHOLD;
        rod.Morphology = new MorphologySettings(54, 18, -26);

        patch.AddSpecies(swimmer, 100000);
        patch.AddSpecies(rod, 0);
        AssertThat(new VentMicrobialMats(patch).Bake()).IsNull();

        patch.AddSpecies(round, 100);
        patch.UpdateSpeciesGameplayPopulation(rod, 300);
        var mats = new VentMicrobialMats(patch);
        AssertThat(mats.Pick(0.249)).IsSame(round);
        AssertThat(mats.Pick(0.25)).IsSame(rod);
        AssertThat(mats.Pick(0.999)).IsSame(rod);

        using var first = mats.Bake()!;
        AssertThat(first.GetUsedRect().HasArea()).IsTrue();
        patch.RemoveSpecies(rod);
        patch.AddSpecies(rod, 300);
        using var second = new VentMicrobialMats(patch).Bake()!;
        AssertThat(first.GetData().AsSpan().SequenceEqual(second.GetData())).IsTrue();
        AssertThat(patch.GetSpeciesGameplayPopulation(round)).IsEqual(100L);
    }

    [TestCase]
    public void VentTowersUseTheResidentMorphologyAndLeaveThePaintedMatUnchanged()
    {
        var patch = CreatePatch("aavolcanic_vent", BiomeType.Vents, 1);
        var resident = SimulationCacheTestFixtures.CreateMicrobe(2, "Resident", "single", "cytoplasm", "acetogenesis");
        resident.ModifiableBehaviour.Activity = 0;
        resident.Morphology = new MorphologySettings(54, 18, -26);
        patch.AddSpecies(resident, 20);

        var mats = new VentMicrobialMats(patch);
        var models = new List<VentMicrobialMats.Cell>();
        using var paint = mats.Bake()!;
        using var raised = mats.Bake(models)!;
        AssertThat(raised.GetData().AsSpan().SequenceEqual(paint.GetData())).IsTrue();

        var first = models[0];
        AssertThat(first.Transform.Origin.Y).IsEqual(0.0f);
        AssertThat(first.Shape.R).IsEqual(resident.Morphology.Curvature * 0.0065f);
        AssertThat(first.Shape.G).IsEqual(resident.Morphology.Taper * 0.006f);
        AssertThat(first.Tint.R).IsGreater(first.Tint.G);
        AssertThat(models.Exists(m => m.Shape.A < 0 && m.Transform.Origin.Y > 0)).IsTrue();
        AssertThat(models.Exists(m => m.Shape.A > 0 && m.Transform.Origin.Y > 0)).IsTrue();
        AssertThat(models.TrueForAll(m => m.Shape.A < 0 || (m.Shape.R == first.Shape.R &&
            m.Shape.G == first.Shape.G && m.Tint.R > m.Tint.G))).IsTrue();

        var repeat = new List<VentMicrobialMats.Cell>();
        using var repeated = new VentMicrobialMats(patch).Bake(repeat);
        AssertThat(repeat.SequenceEqual(models)).IsTrue();
        resident.Obsolete = true;
        models.Clear();
        AssertThat(new VentMicrobialMats(patch).Bake(models)).IsNull();
        AssertThat(models.Count).IsEqual(0);
        AssertThat(patch.GetSpeciesGameplayPopulation(resident)).IsEqual(20L);
    }

    [TestCase]
    public void VentStreamersStayAttachedToResidentBacteria()
    {
        var patch = CreatePatch("aavolcanic_vent", BiomeType.Vents, 1);
        var settler = SimulationCacheTestFixtures.CreateMicrobe(2, "Settler", "single", "cytoplasm", "chromatophore");
        var swimmer = SimulationCacheTestFixtures.CreateMicrobe(3, "Swimmer", "single", "cytoplasm");
        settler.ModifiableBehaviour.Activity = 0;
        swimmer.ModifiableBehaviour.Activity = Constants.SESSILE_ACTIVITY_THRESHOLD;
        settler.Morphology = new MorphologySettings(45, 12, -17);
        patch.AddSpecies(settler, 30);
        patch.AddSpecies(swimmer, 100000);

        var models = new List<VentMicrobialMats.Cell>();
        var strands = new List<VentMicrobialMats.Cell>();
        using var image = new VentMicrobialMats(patch).Bake(models, strands);
        AssertThat(strands.Count).IsGreater(0);
        var hosts = models.Where(m => m.Shape.A == 1 && m.Transform.Origin.Y > 0)
            .Select(m => (m.Transform.Origin, m.Transform.Basis.Y.X, m.Transform.Basis.Y.Z, m.Tint)).ToHashSet();
        AssertThat(strands.TrueForAll(s => hosts.Contains((s.Transform.Origin, s.Transform.Basis.Y.X,
            s.Transform.Basis.Y.Z, s.Tint)) && s.Tint.G > s.Tint.R)).IsTrue();

        var repeat = new List<VentMicrobialMats.Cell>();
        using var repeated = new VentMicrobialMats(patch).Bake(repeat);
        AssertThat(repeat.SequenceEqual(models)).IsTrue();

        patch.UpdateSpeciesGameplayPopulation(settler, 0);
        strands.Clear();
        models.Clear();
        AssertThat(new VentMicrobialMats(patch).Bake(models, strands)).IsNull();
        AssertThat(strands.Count).IsEqual(0);
    }

    [TestCase]
    public void HangingGardensStayOnTheSameExposedWallWhenTheCameraMoves()
    {
        var patch = CreatePatch("aavolcanic_vent", BiomeType.Vents, 1);
        var settler = SimulationCacheTestFixtures.CreateMicrobe(2, "Settler", "single", "cytoplasm");
        settler.ModifiableBehaviour.Activity = 0;
        patch.AddSpecies(settler, 20);
        var residents = new VentMicrobialMats(patch);

        const int width = 81;
        var samples = new byte[width * width];
        var origin = new Vector2I(-40, -40);
        AssertThat(VentGardens.CreateWalls(residents, Vector2I.Zero, samples, width, origin).Count).IsEqual(0);

        // The swimming boundary lies halfway across the square, with open water to the right.
        for (int i = 0; i < samples.Length; ++i)
            samples[i] = i % width <= 40 ? (byte)233 : (byte)190;

        var garden = VentGardens.CreateWalls(residents, Vector2I.Zero, samples, width, origin);
        AssertThat(garden.Count).IsGreater(0);
        AssertThat(garden.TrueForAll(s => s.Transform.Origin.X == 0.5f * VentGeology.Spacing &&
            s.Transform.Origin.Y == 0 && s.Transform.Basis.X == Vector3.Right)).IsTrue();
        var shifted = VentGardens.CreateWalls(residents, new Vector2I(9, 0), samples, width, origin);
        AssertThat(shifted.SequenceEqual(garden)).IsTrue();

        patch.UpdateSpeciesGameplayPopulation(settler, 0);
        residents = new VentMicrobialMats(patch);
        AssertThat(VentGardens.CreateWalls(residents, Vector2I.Zero, samples, width, origin).Count).IsEqual(0);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void VentHazardContactMatchesTheWarning(bool legacy)
    {
        var patch = CreatePatch("aavolcanic_vent", BiomeType.Vents, 1);
        var hazard = patch.Biome.Chunks["floatingToxin"];
        var scene = GD.Load<PackedScene>(hazard.Meshes[0].ScenePath).Instantiate<ToxinCloud>();
        float radius = ((QuadMesh)scene.GetNode<MeshInstance3D>("Warning").Mesh).Size.X * 0.5f;
        scene.Free();
        AssertThat(hazard.Radius).IsEqual(radius);
        AssertThat(Spawners.MakeChunkSpawner(hazard).TerrainCollisionRadius).IsEqual(radius);

        if (legacy)
        {
            hazard.Radius = 2;
            patch.Biome.Chunks["floatingToxin"] = hazard;
        }

        using var world = new TestWorldSimulation();
        SpawnHelpers.SpawnChunk(world, hazard, Vector3.Zero, new Random(1), false);
        world.ProcessAll(0.1f);
        PatchManager.RefreshVentHazardRadius(patch, world.EntitySystem);
        var query = new QueryDescription().WithAll<DamageOnTouch, SimpleShapeCreator>();
        var entity = new FirstEntityGrabber(query, world.EntitySystem).Found;
        AssertThat(patch.Biome.Chunks["floatingToxin"].Radius).IsEqual(radius);
        AssertThat(entity.Get<EntityRadiusInfo>().Radius).IsEqual(radius);
        AssertThat(entity.Get<DamageOnTouch>().DamageAmount).IsEqual(hazard.Damages);

        using var shapes = new SimpleShapeCreatorSystem(world.EntitySystem);
        shapes.Update(0);
        using var physics = PhysicalWorld.Create();
        var shape = entity.Get<PhysicsShapeHolder>().Shape!;
        var body = physics.CreateStaticBody(shape, Vector3.Zero, Quaternion.Identity);
        try
        {
            var hits = new PhysicsRayWithUserData[2];
            AssertThat(physics.CastRayGetAllHits(Vector3.Right * 4, Vector3.Left * 4, hits)).IsEqual(1);
            AssertThat(4 * (1 - hits[0].HitFraction)).IsEqualApprox(radius, 0.001f);
        }
        finally
        {
            physics.DestroyBody(body);
        }
    }

    private static void CheckClosedMesh(ArrayMesh mesh, MorphologySettings shape, double tolerance)
    {
        using var arrays = mesh.SurfaceGetArrays(0);
        var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
        var edges = new HashSet<(int From, int To)>();
        double volume = 0;
        for (int i = 0; i < indices.Length; i += 3)
        {
            int a = indices[i];
            int b = indices[i + 1];
            int c = indices[i + 2];
            if (!edges.Add((a, b)) || !edges.Add((b, c)) || !edges.Add((c, a)))
                throw new InvalidOperationException($"Inconsistent winding on {shape} at triangle {i / 3}");

            volume -= vertices[a].Dot(vertices[b].Cross(vertices[c])) / 6;
        }

        AssertThat(edges.All(edge => edges.Contains((edge.To, edge.From)))).IsTrue();
        AssertThat(vertices.Length - edges.Count / 2 + indices.Length / 3).IsEqual(shape.IsRing ? 0 : 2);
        AssertThat(volume / (4 * Math.PI / 3 * Math.Pow(shape.Radius, 3))).IsEqualApprox(1.0, tolerance);
    }

    private static async Task RefreshVisuals(MicrobeVisualOnlySimulation simulation, SceneTree tree)
    {
        for (int i = 0; i < 60; ++i)
        {
            simulation.ProcessAll(0.05f);
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            if (!simulation.HasSystemsWithPendingOperations())
                return;
        }

        throw new TimeoutException("Preview membranes were not ready");
    }

    private static Vector4 ReadPattern(Entity cell, string parameter)
    {
        var membrane = cell.Get<CellProperties>().CreatedMembrane!;
        return membrane.MembraneShaderMaterial!.GetShaderParameter(parameter).AsVector4();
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
