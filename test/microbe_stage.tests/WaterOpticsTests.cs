using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arch.Core.Extensions;
using Components;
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
                var view = horizontal.GetShaderParameter("ventView").AsVector4();
                AssertThat(view.Z).IsEqual(30.0f / VentGeology.Spacing);
                AssertThat(view.W).IsGreater(0.0f);
                AssertThat(vertical.GetShaderParameter("ventView").AsVector4()).IsEqual(view);
                AssertThat(vertical.GetShaderParameter("ventCamera").AsVector3()).IsEqual(new Vector3(260, -263, 45));
            }

            plane.SetBackground(vents);
            AssertThat(plane.FindChild("VentGeology", true, false)).IsSame(bed);

            plane.SetBackground(parameters.GetBackground("ocean"));
            AssertThat(plane.FindChild("VentGeology", true, false)).IsNull();
            AssertThat(horizontal.GetShaderParameter("ventView").AsVector4()).IsEqual(Vector4.Zero);
            AssertThat(vertical.GetShaderParameter("ventView").AsVector4()).IsEqual(Vector4.Zero);
            AssertThat(vertical.GetShaderParameter("ventCamera").AsVector3()).IsEqual(Vector3.Zero);
            AssertThat(vertical.GetShaderParameter("detailNoise").As<Texture2D>()).IsNull();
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

        terrain.PrepareVentWalls(simulation, Vector3.Zero);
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

        terrain.PrepareVentWalls(simulation, Vector3.Right * 1400);
        AssertThat(physics.CastRayGetAllHits(Vector3.Zero, direction, hits)).IsEqual(0);
        terrain.PrepareVentWalls(simulation, Vector3.Zero);
        AssertThat(physics.CastRayGetAllHits(Vector3.Zero, direction, hits)).IsGreater(0);
        terrain.SetPatch(CreatePatch("default", BiomeType.Epipelagic, 2));
        terrain.PrepareVentWalls(simulation, Vector3.Zero);
        AssertThat(physics.CastRayGetAllHits(Vector3.Zero, direction, hits)).IsEqual(0);
        AssertThat(terrain.IsPositionBlocked(highGround, 1)).IsFalse();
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
        var round = SimulationCacheTestFixtures.CreateMicrobe(3, "Round", "single", "cytoplasm");
        var rod = SimulationCacheTestFixtures.CreateMicrobe(7, "Rod", "single", "cytoplasm");
        var swimmer = SimulationCacheTestFixtures.CreateMicrobe(1, "Swimmer", "single", "cytoplasm");
        round.ModifiableBehaviour.Activity = 0;
        rod.ModifiableBehaviour.Activity = Constants.SESSILE_ACTIVITY_THRESHOLD - 1;
        swimmer.ModifiableBehaviour.Activity = Constants.SESSILE_ACTIVITY_THRESHOLD;
        round.Colour = new Color(0.43f, 0.84f, 0.52f);
        rod.Colour = new Color(0.96f, 0.49f, 0.24f);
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
        var resident = SimulationCacheTestFixtures.CreateMicrobe(2, "Resident", "single", "cytoplasm");
        resident.ModifiableBehaviour.Activity = 0;
        resident.Morphology = new MorphologySettings(54, 18, -26);
        resident.Colour = new Color(0.91f, 0.24f, 0.13f);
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
        var settler = SimulationCacheTestFixtures.CreateMicrobe(2, "Settler", "single", "cytoplasm");
        var swimmer = SimulationCacheTestFixtures.CreateMicrobe(3, "Swimmer", "single", "cytoplasm");
        settler.ModifiableBehaviour.Activity = 0;
        swimmer.ModifiableBehaviour.Activity = Constants.SESSILE_ACTIVITY_THRESHOLD;
        settler.Colour = new Color(0.16f, 0.9f, 0.52f);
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
