using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

/// <summary>
///   Manages the microbe background plane, optionally applies blur.
/// </summary>
public partial class BackgroundPlane : Node3D
{
    private const int BACKGROUND_LAYER_COUNT = 4;

    // Width and length of the seamless relief in VentBed.res, in world units.
    private const float VENT_TILE_SIZE = 256;

    // The shelf repeats over a larger area to leave room for open water and long channels.
    private const float ICE_TILE_SIZE = 512;

    // Cover the entire bed visible at maximum zoom with room for camera motion between uploads.
    private const int HEIGHT_SAMPLES = 225;

    private readonly Dictionary<string, VentMineral> ventMinerals = new(StringComparer.Ordinal);
    private readonly HashSet<string> wireframeRockPaths = new(StringComparer.Ordinal);

    private readonly StringName bedDistanceParameter = new("bedDistance");
    private readonly StringName iceViewParameter = new("iceView");
    private readonly StringName matViewParameter = new("matView");
    private readonly StringName ventCameraParameter = new("ventCamera");
    private readonly StringName ventBlurParameter = new("ventBlurParameters");
    private readonly StringName blurAmountParameter = new("blurAmount");
    private readonly StringName textureAlbedoParameter = new("textureAlbedo");
    private readonly StringName worldPositionParameter = new("worldPos");
    private readonly StringName lightLevelParameter = new("lightLevel");
    private readonly StringName distortionStrengthParameter = new("distortionFactor");

#pragma warning disable CA2213

    /// <summary>
    ///   Background plane that is moved farther away from the camera when zooming out
    /// </summary>
    [Export]
    private MeshInstance3D backgroundPlane = null!;

    [Export]
    private MeshInstance3D blurResultPlane = null!;

    [Export]
    private ColorRect blurColorRect = null!;

    private GpuParticles3D? backgroundParticles;
    private Node3D? iceShelf;
    private ShaderMaterial? iceMaterial;
    private TidePoolRocks? poolRocks;
    private MeshInstance3D? poolBreaker;
    private ShaderMaterial? breakerMaterial;
    private Node3D? ventBed;
    private ShaderMaterial? ventMaterial;
    private ShaderMaterial? detritusMaterial;
    private Patch? displayedPatch;
    private ShaderMaterial? wireframeRockMaterial;
    private VentMicrobialMats? ventMats;
    private MultiMeshInstance3D? matModels;
    private ShaderMaterial? matMaterial;
    private ShaderMaterial? gardenMaterial;
    private VentGardens? gardens;
    private ImageTexture? ventHeights;
    private Vector2I ventCenter;
    private byte[]? ventSamples;
    private ShaderMaterial? ventRockMaterial;
    private ShaderMaterial? ventContactMaterial;
    private ArrayMesh? ventRockShade;
    private Node? terrainRoot;

    [Export]
    private GpuParticles3D suspendedDebris = null!;

    [Export]
    private GpuParticles3D foregroundDebris = null!;

    [Export]
    private SubViewport backgroundSubViewport = null!;

    [Export]
    private SubViewport partialBlurSubViewport = null!;

    private ShaderMaterial currentBackgroundMaterial = null!;

    // Terrain variants can appear after the mat models, and remain when those models are disabled.
    private List<ShaderMaterial> waterMaterials = null!;

    private ShaderMaterial spatialBlurMaterial = null!;

    private ShaderMaterial canvasBlurMaterial = null!;
#pragma warning restore CA2213

    private bool blurEnabledLastTime;
    private bool chemicalView;
    private bool wireframeModeLocked;
    private float virusDensity = -1;

    private Background? appliedBackground;
    private Background? pendingBackground;
    private Background.WaterHaze pendingHaze;
    private Patch? pendingPatch;
    private Task<Texture2D?>[]? pendingBackgroundTextures;

    private double elapsed;

    private Vector2 previousWindowSize = new(1280, 720);

    public float PlaneOffset
    {
        get => backgroundPlane.Position.Z;
        set
        {
            backgroundPlane.Position = new Vector3(0, 0, value);

            // Move the result plane too to avoid it occluding something
            blurResultPlane.Position = new Vector3(0, 0, value);
        }
    }

    internal bool WireframeMode => wireframeModeLocked || (chemicalView && ventBed != null);

    internal bool ShowVentContours => WireframeMode && ventBed != null;

    internal VentMicrobialMats.BedSurface? VentSurface { get; private set; }

    // The blur viewport has a separate camera set back from the origin. Use the same offset
    // for the terrain and its attached colonies so both retain their height when switching views.
    private float BackgroundCameraOffset => blurEnabledLastTime ? backgroundSubViewport.GetCamera3D().Position.Z : 0;

    public override void _Ready()
    {
        var material = backgroundPlane.MaterialOverride;
        var planeBlurMaterial = blurResultPlane.MaterialOverride;
        var colorRectBlurMaterial = blurColorRect.Material;

        if (material == null || planeBlurMaterial == null || colorRectBlurMaterial == null)
        {
            GD.PrintErr("BackgroundPlane didn't find material to update");
            return;
        }

        currentBackgroundMaterial = (ShaderMaterial)material;
        waterMaterials =
        [
            currentBackgroundMaterial,
            (ShaderMaterial)suspendedDebris.MaterialOverride,
            (ShaderMaterial)foregroundDebris.MaterialOverride,
        ];

        spatialBlurMaterial = (ShaderMaterial)planeBlurMaterial;
        canvasBlurMaterial = (ShaderMaterial)colorRectBlurMaterial;

        OnDisplayBackgroundParticlesChanged(Settings.Instance.DisplayBackgroundParticles);
        UpdateSubViewportResolution();
        ApplyDistortionEffect();
        ApplyBlurEffect();
    }

    public override void _EnterTree()
    {
        base._EnterTree();

        Settings.Instance.DisplayBackgroundParticles.OnChanged += OnDisplayBackgroundParticlesChanged;
        Settings.Instance.MicrobeDistortionStrength.OnChanged += OnBackgroundDistortionChanged;

        Settings.Instance.MicrobeBackgroundBlurStrength.OnChanged += OnBackgroundBlurStrengthChanged;
        Settings.Instance.MicrobeBackgroundBlurLowQuality.OnChanged += UpdateBlurQuality;
    }

    public override void _ExitTree()
    {
        base._ExitTree();

        pendingBackground = null;
        pendingPatch = null;
        pendingBackgroundTextures = null;

        Settings.Instance.DisplayBackgroundParticles.OnChanged -= OnDisplayBackgroundParticlesChanged;
        Settings.Instance.MicrobeDistortionStrength.OnChanged -= OnBackgroundDistortionChanged;

        Settings.Instance.MicrobeBackgroundBlurStrength.OnChanged -= OnBackgroundBlurStrengthChanged;
        Settings.Instance.MicrobeBackgroundBlurLowQuality.OnChanged -= UpdateBlurQuality;
    }

    public override void _Process(double delta)
    {
        base._Process(delta);

        ApplyLoadedBackground();
        SetWorldPosition(new Vector2(GlobalPosition.X, GlobalPosition.Z));

        elapsed += delta;

        if (elapsed > 1.0f)
        {
            UpdateSubViewportResolution();
            UpdateVirusDensity();

            // Presets are inferred from multiple options. Check once they have all been applied.
            if (poolRocks != null)
                UpdatePoolBreaker();

            if (ventMats != null && VentMicrobialMats.UseModels(Settings.Instance) != (matModels != null))
                RefreshVentMats();

            elapsed = 0.0f;
        }
    }

    /// <summary>
    ///   Set the used background images and particles
    /// </summary>
    public void SetBackground(Background background, float mineralHaze = 0, float rust = 0,
        Vector4 bloom = default, Patch? patch = null)
    {
        pendingBackground = null;
        pendingPatch = null;
        pendingBackgroundTextures = null;

        var textures = new Texture2D[BACKGROUND_LAYER_COUNT];
        for (int i = 0; i < textures.Length; ++i)
        {
            textures[i] = GD.Load<Texture2D>(background.Textures[i]);
        }

        ApplyBackground(background, textures, new Background.WaterHaze(mineralHaze, rust, bloom), patch);
    }

    public void SetVisibility(bool visible)
    {
        Visible = visible;

        if (backgroundParticles != null)
            OnDisplayBackgroundParticlesChanged(Settings.Instance.DisplayBackgroundParticles);
    }

    public void UpdateLightLevel(float lightLevel)
    {
        foreach (var material in waterMaterials)
            material.SetShaderParameter(lightLevelParameter, lightLevel);
    }

    internal void UpdateWireframeMode(bool chemicalView, bool lockWireframeMode = false)
    {
        this.chemicalView = chemicalView;
        wireframeModeLocked = lockWireframeMode;
        foreach (var material in waterMaterials)
            material.SetShaderParameter("wireframeModeLocked", wireframeModeLocked);

        if (ventBed != null)
        {
            ApplyTerrainWireframeMode();
        }
        else
        {
            SetWireframeRocks(wireframeModeLocked ? displayedPatch?.BiomeTemplate.Terrain : null);
        }

        OnDisplayBackgroundParticlesChanged(Settings.Instance.DisplayBackgroundParticles.Value);
        ApplyBlurEffect();
    }

    internal void BindVentFlow(ShaderMaterial material)
    {
        material.SetShaderParameter("detailNoise", currentBackgroundMaterial.GetShaderParameter("detailNoise"));
        material.SetShaderParameter("layerAnimateSpeed",
            currentBackgroundMaterial.GetShaderParameter("layerAnimateSpeed"));
    }

    internal void RegisterDetritus(ShaderMaterial material)
    {
        RegisterWaterMaterial(material, true);
        detritusMaterial = material;
        material.SetShaderParameter("virusDensity", virusDensity);
    }

    // A new game can apply its first patch before the cloud planes exist. Start with the
    // current debris lighting, then follow the same patch, ice and day/night updates.
    internal void RegisterWaterMaterial(ShaderMaterial material, bool useDetailNoise = false)
    {
        var source = (ShaderMaterial)suspendedDebris.MaterialOverride;
        foreach (var parameter in new[]
        {
            "noiseTex1", "noiseTex2", "layerAnimateSpeed", "lightLevel", "visualBiome", "waterColour",
            "waterLightStrength", "turbidity", "causticStrength", "mineralHaze", "ironPrecipitate",
            "plankton", "iceRays", "wireframeModeLocked",
        })
        {
            material.SetShaderParameter(parameter, source.GetShaderParameter(parameter));
        }

        if (useDetailNoise)
            material.SetShaderParameter("detailNoise", currentBackgroundMaterial.GetShaderParameter("detailNoise"));

        waterMaterials.Add(material);
    }

    /// <summary>
    ///   Load the selected background's textures on worker threads and apply them together when ready.
    /// </summary>
    internal void QueueBackground(Background background, Background.WaterHaze haze, Patch patch)
    {
        if (currentBackgroundMaterial == null)
            throw new SceneTreeAttachRequired();

        // Neighbouring patches can share textures while having different chemistry.
        pendingHaze = haze;
        pendingPatch = patch;
        if (pendingBackground == background)
            return;

        if (appliedBackground == background)
        {
            ApplyWaterHaze(haze);
            ApplyResidents(patch);
            pendingBackground = null;
            pendingPatch = null;
            pendingBackgroundTextures = null;
            return;
        }

        pendingBackground = background;
        var textures = pendingBackgroundTextures ??= new Task<Texture2D?>[BACKGROUND_LAYER_COUNT];
        for (int i = 0; i < textures.Length; ++i)
        {
            textures[i] = ResourceManager.Instance.LoadTextureInBackground(background.Textures[i]);
        }

        ApplyLoadedBackground();
    }

    /// <summary>
    ///   Only the stage has interactive terrain. Leave the gallery and editor scenes alone.
    /// </summary>
    internal void SetTerrainRoot(Node? root)
    {
        if (terrainRoot == root)
            return;

        SetWireframeRocks(null);
        if (terrainRoot != null && ventRockMaterial != null)
            SetRockOverrides(false);

        terrainRoot = root;
        if (root != null && ventRockMaterial != null)
            SetRockOverrides(true);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ventHeights?.Dispose();
            bedDistanceParameter.Dispose();
            textureAlbedoParameter.Dispose();
            iceViewParameter.Dispose();
            matViewParameter.Dispose();
            ventCameraParameter.Dispose();
            ventBlurParameter.Dispose();
            blurAmountParameter.Dispose();
            lightLevelParameter.Dispose();
            distortionStrengthParameter.Dispose();
            worldPositionParameter.Dispose();
        }

        base.Dispose(disposing);
    }

    private static void SetPoolBanks(ShaderMaterial material, TidePoolRocks? rocks)
    {
        material.SetShaderParameter("poolBanks", rocks?.Banks is { } banks ? banks : default(Variant));
        material.SetShaderParameter("poolOrigin", rocks?.BankOrigin ?? Vector3.Zero);
    }

    private void UpdatePoolBreaker()
    {
        bool enabled = poolRocks != null && GraphicsPresets.GetPreset(Settings.Instance) is
            GraphicsPresets.Preset.High or GraphicsPresets.Preset.VeryHigh;
        if (enabled == (poolBreaker != null))
            return;

        poolRocks?.Material.SetShaderParameter("raisedBreaker", enabled);
        if (!enabled)
        {
            waterMaterials.Remove(breakerMaterial!);
            poolBreaker!.DetachAndQueueFree();
            poolBreaker = null;
            breakerMaterial = null;
            return;
        }

        breakerMaterial = new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://shaders/TidePoolBreaker.gdshader"),
            RenderPriority = -94,
        };
        RegisterWaterMaterial(breakerMaterial, true);

        // Quality can change while the camera is stationary, without streaming another tile.
        if (poolRocks!.Banks != null)
        {
            SetPoolBanks(breakerMaterial, poolRocks);
            breakerMaterial.SetShaderParameter("cameraXZ", poolRocks.Material.GetShaderParameter("cameraXZ"));
            breakerMaterial.SetShaderParameter("cameraHeight", poolRocks.Material.GetShaderParameter("cameraHeight"));
        }

        // One strip across the view. The shader places the rows around the moving crest, including
        // the underside of the curl. Keep the undeformed mesh centred on the background camera.
        poolBreaker = new MeshInstance3D
        {
            Name = "TidePoolBreaker",
            Mesh = new PlaneMesh { SubdivideWidth = 767, SubdivideDepth = 31 },
            MaterialOverride = breakerMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        backgroundPlane.AddChild(poolBreaker);
    }

    private void ApplyLoadedBackground()
    {
        if (pendingBackground == null || pendingBackgroundTextures == null)
            return;

        foreach (var textureLoad in pendingBackgroundTextures)
        {
            if (!textureLoad.IsCompleted)
                return;
        }

        var background = pendingBackground;
        var textureLoads = pendingBackgroundTextures;
        var patch = pendingPatch;
        pendingBackground = null;
        pendingPatch = null;
        pendingBackgroundTextures = null;

        var textures = new Texture2D[textureLoads.Length];
        for (int i = 0; i < textureLoads.Length; ++i)
        {
            var texture = textureLoads[i].Result;
            if (texture == null)
            {
                GD.PrintErr("Queued background texture failed to load");
                return;
            }

            textures[i] = texture;
        }

        ApplyBackground(background, textures, pendingHaze, patch);
    }

    private void ApplyWaterHaze(Background.WaterHaze haze)
    {
        foreach (var material in waterMaterials)
        {
            material.SetShaderParameter("mineralHaze", haze.Minerals);
            material.SetShaderParameter("ironPrecipitate", haze.Rust);
            material.SetShaderParameter("plankton", haze.Bloom);
        }
    }

    private void ApplyResidents(Patch? patch)
    {
        displayedPatch = patch;
        poolRocks?.SetSeed(patch?.DynamicDataSeed ?? 0);
        UpdateVirusDensity();
        if (ventMaterial == null)
            return;

        ventMats = patch?.BiomeType == BiomeType.Vents ? new VentMicrobialMats(patch) : null;
        RefreshVentMats();
    }

    private void UpdateVirusDensity()
    {
        // Negative selects ordinary debris. Zero is an empty patch in Wireframe Mode.
        float density = -1;
        if (WireframeMode && Settings.Instance.DisplayBackgroundParticles.Value)
        {
            double cells = 0;
            if (displayedPatch != null)
            {
                foreach (var species in displayedPatch.SpeciesInPatch.Keys)
                {
                    if (species.Obsolete)
                        continue;

                    // Match the HUD census. Bacterial colonies already count their individual cells.
                    double count = displayedPatch.GetSpeciesGameplayPopulation(species);
                    cells += species is MulticellularSpecies multi ? count * multi.GameplayCells.Count : count;
                }
            }

            // A square root leaves sparse communities visible. This is a visual proxy only.
            density = (float)Math.Sqrt(Math.Min(1, cells / 10000));
        }

        if (virusDensity == density)
            return;

        virusDensity = density;
        ((ShaderMaterial)suspendedDebris.MaterialOverride).SetShaderParameter("virusDensity", density);
        ((ShaderMaterial)foregroundDebris.MaterialOverride).SetShaderParameter("virusDensity", density);
        detritusMaterial?.SetShaderParameter("virusDensity", density);
    }

    private void RefreshVentMats()
    {
        if (ventMaterial == null || ventBed == null)
            return;

        var cells = ventMats != null && VentMicrobialMats.UseModels(Settings.Instance) ?
            new List<VentMicrobialMats.Cell>() : null;
        var streamers = cells == null ? null : new List<VentMicrobialMats.Cell>();
        using var image = ventMats?.Bake(cells, streamers);
        if (image == null)
            ventMats = null;

        if (cells is { Count: > 0 })
        {
            if (matModels == null)
                matModels = CreateVentModels(ventMaterial);

            gardens?.RemoveWalls();
            gardens = ventMats is { HasBacteria: true } ? new VentGardens(ventMats, matModels, gardenMaterial!) :
                null;
            RefreshRockGardens();
            matModels.Multimesh = VentMicrobialMats.CreateModels(cells);
            var forest = matModels.GetNodeOrNull<MultiMeshInstance3D>("VentStreamers");
            if (streamers is { Count: > 0 })
            {
                if (forest == null)
                {
                    // Inherit wrapping, visibility, camera compensation and lifetime from the mats.
                    forest = new MultiMeshInstance3D
                    {
                        Name = "VentStreamers",
                        MaterialOverride = matMaterial,
                        CustomAabb = matModels.CustomAabb,
                        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    };

                    matModels.AddChild(forest);
                }

                forest.Multimesh = VentMicrobialMats.CreateModels(streamers, true);
            }
            else
            {
                forest?.DetachAndQueueFree();
            }
        }
        else
        {
            RemoveVentModels();
        }

        ventMaterial.SetShaderParameter("raisedMats", matModels != null);
        ventMaterial.SetShaderParameter("hasMats", image != null);
        if (image == null)
        {
            ventMaterial.SetShaderParameter("microbialMats", default);
            return;
        }

        using var texture = ImageTexture.CreateFromImage(image);
        ventMaterial.SetShaderParameter("microbialMats", texture);
        if (matModels != null)
        {
            canvasBlurMaterial.SetShaderParameter("matMask", texture);
            spatialBlurMaterial.SetShaderParameter("matMask", texture);
        }
    }

    private MultiMeshInstance3D CreateVentModels(ShaderMaterial rock)
    {
        matMaterial = new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://shaders/VentMatCell.gdshader"),
            RenderPriority = -98,
        };

        gardenMaterial = new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://shaders/VentGarden.gdshader"),
            RenderPriority = -97,
        };
        matMaterial.SetShaderParameter("wireframeMode", WireframeMode);
        gardenMaterial.SetShaderParameter("wireframeMode", WireframeMode);

        foreach (var parameter in new[]
        {
            "worldPos", "bedDistance", "faultMap", "faultOrigin", "faultSpacing", "faultLevel", "detailNoise",
            "noiseTex1", "noiseTex2", "lightLevel", "mineralHaze", "ironPrecipitate", "plankton",
            "layerAnimateSpeed", "waterColour", "turbidity", "waterLightStrength", "visualBiome",
        })
        {
            var value = rock.GetShaderParameter(parameter);
            matMaterial.SetShaderParameter(parameter, value);
            gardenMaterial.SetShaderParameter(parameter, value);
        }

        var bedMap = ventContactMaterial!.GetShaderParameter("bedMap");
        gardenMaterial.SetShaderParameter("bedMap", bedMap);
        matMaterial.SetShaderParameter("bedMap", bedMap);
        waterMaterials.Add(gardenMaterial);
        matMaterial.SetShaderParameter("dissolveTexture",
            GD.Load<Texture2D>("res://assets/textures/dissolve_noise.tres"));
        waterMaterials.Add(matMaterial);
        var models = new MultiMeshInstance3D
        {
            Name = "VentMatCells",
            Position = Vector3.Up * BackgroundCameraOffset,
            MaterialOverride = matMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,

            // The shader wraps a rotated 128-unit square around the camera.
            CustomAabb = new Aabb(-96, -32, -96, 192, 64, 192),
        };

        backgroundPlane.AddChild(models);
        return models;
    }

    private void RemoveVentModels()
    {
        if (matModels == null)
            return;

        canvasBlurMaterial.SetShaderParameter(matViewParameter, Vector3.Zero);
        spatialBlurMaterial.SetShaderParameter(matViewParameter, Vector3.Zero);
        canvasBlurMaterial.SetShaderParameter("matMask", default);
        spatialBlurMaterial.SetShaderParameter("matMask", default);
        gardens = null;
        RefreshRockGardens();
        waterMaterials.Remove(gardenMaterial!);
        gardenMaterial = null;
        matModels.DetachAndQueueFree();
        matModels = null;
        waterMaterials.Remove(matMaterial!);
        matMaterial = null;
    }

    private void ApplyBackground(Background background, Texture2D[] textures, Background.WaterHaze haze, Patch? patch)
    {
        SetWireframeRocks(null);
        if (appliedBackground?.VisualBiome != background.VisualBiome)
        {
            // Remove the previous biome's materials before appending the new ones.
            if (appliedBackground?.VisualBiome == BiomeType.Vents)
            {
                SetVentBed(false);
            }
            else if (appliedBackground?.VisualBiome == BiomeType.IceShelf)
            {
                SetIceShelf(false);
            }
            else if (poolRocks != null)
            {
                SetPoolBanks((ShaderMaterial)suspendedDebris.MaterialOverride, null);
                SetPoolBanks((ShaderMaterial)foregroundDebris.MaterialOverride, null);
                waterMaterials.Remove(poolRocks.Material);
                waterMaterials.Remove(poolRocks.SprayMaterial);
                poolRocks.DetachAndQueueFree();
                poolRocks = null;
            }

            if (background.VisualBiome == BiomeType.Vents)
            {
                SetVentBed(true);
            }
            else if (background.VisualBiome == BiomeType.IceShelf)
            {
                SetIceShelf(true);
            }
            else if (background.VisualBiome == BiomeType.Tidepool)
            {
                poolRocks = new TidePoolRocks { Name = "TidePoolRocks" };
                backgroundPlane.AddChild(poolRocks);
                RegisterWaterMaterial(poolRocks.Material, true);
                RegisterWaterMaterial(poolRocks.SprayMaterial, true);
            }
        }

        UpdatePoolBreaker();
        appliedBackground = background;
        ApplyBlurEffect();
        ApplyWaterHaze(haze);
        ApplyResidents(patch);
        foreach (var material in waterMaterials)
        {
            material.SetShaderParameter("visualBiome", (int?)background.VisualBiome ?? -1);
            material.SetShaderParameter("waterColour", background.WaterColour);
            material.SetShaderParameter("waterLightStrength", background.LightShaftStrength);
            material.SetShaderParameter("turbidity", background.Turbidity);

            // Project the ripple pattern onto the actual pool bed. A second projection on the flat
            // backdrop would shift relative to the floor as the camera moves.
            bool behindPool = poolRocks != null && material == currentBackgroundMaterial;
            material.SetShaderParameter("causticStrength", behindPool ? 0.0f : background.CausticStrength);
        }

        for (int i = 0; i < textures.Length; ++i)
        {
            // TODO: switch this loop away to reuse StringName instances if this causes significant allocations
            currentBackgroundMaterial.SetShaderParameter($"layer{i:n0}", textures[i]);
        }

        // Skip the particle recreation if they are already set correctly
        if (backgroundParticles != null && background.ParticleEffect != null &&
            backgroundParticles.SceneFilePath == background.ParticleEffect)
        {
            GD.Print("Particles are already correct, no need to recreate");
            return;
        }

        // Free previous particles, if any, to not just load up on more and more different patch type particles
        backgroundParticles?.DetachAndQueueFree();
        backgroundParticles = null;

        if (background.ParticleEffectScene == null)
        {
            return;
        }

        backgroundParticles = background.ParticleEffectScene.Instantiate<GpuParticles3D>();
        backgroundParticles.Rotation = Rotation;
        backgroundParticles.LocalCoords = false;

        AddChild(backgroundParticles);

        OnDisplayBackgroundParticlesChanged(Settings.Instance.DisplayBackgroundParticles);
    }

    private void UpdateSubViewportResolution()
    {
        Vector2I newSize;

        var settings = Settings.Instance;

        float renderScale = settings.RenderScale.Value;

        var rawSize = GetWindow().Size;

        var scaledSize = new Vector2I((int)Math.Round(rawSize.X * renderScale),
            (int)Math.Round(rawSize.Y * renderScale));

        if (settings.MicrobeBackgroundBlurLowQuality.Value)
        {
            newSize = new Vector2I(1280, 720);

            // If low quality is higher than the scaled value, go down to that resolution
            if (scaledSize.X < newSize.X || scaledSize.Y < newSize.Y)
            {
                newSize = scaledSize;
            }
        }
        else
        {
            newSize = scaledSize;
        }

        if (previousWindowSize != newSize)
        {
            previousWindowSize = newSize;
            backgroundSubViewport.Size = newSize;
            partialBlurSubViewport.Size = newSize;
        }
    }

    private void UpdateBlurQuality(bool isLowQuality)
    {
        UpdateSubViewportResolution();
    }

    private void ApplyTerrainWireframeMode()
    {
        ventMaterial!.SetShaderParameter("wireframeMode", WireframeMode);

        // New mineral variants duplicate this material when they first enter the scene.
        ventRockMaterial!.SetShaderParameter("wireframeMode", WireframeMode);
        foreach (var variant in ventMinerals.Values)
            variant.Material?.SetShaderParameter("wireframeMode", WireframeMode);

        ventContactMaterial!.SetShaderParameter("wireframeMode", WireframeMode);
        matMaterial?.SetShaderParameter("wireframeMode", WireframeMode);
        gardenMaterial?.SetShaderParameter("wireframeMode", WireframeMode);
    }

    private void SetVentBed(bool enabled)
    {
        if (!enabled)
        {
            RemoveVentModels();
            ventMats = null;
            ventBed?.DetachAndQueueFree();
            ventBed = null;
            VentSurface = null;
            if (ventMaterial != null)
            {
                SetRockOverrides(false);
                foreach (var variant in ventMinerals.Values)
                {
                    if (variant.Material != null)
                        waterMaterials.Remove(variant.Material);
                }

                ventMinerals.Clear();
                waterMaterials.Remove(ventMaterial);
                waterMaterials.Remove(ventRockMaterial!);
                waterMaterials.Remove(ventContactMaterial!);
                ventContactMaterial = null;
                ventRockShade = null;
                ventRockMaterial = null;
                ventMaterial = null;
                canvasBlurMaterial.SetShaderParameter(ventBlurParameter, Vector4.Zero);
                spatialBlurMaterial.SetShaderParameter(ventBlurParameter, Vector4.Zero);
                spatialBlurMaterial.SetShaderParameter(ventCameraParameter, Vector3.Zero);
                spatialBlurMaterial.SetShaderParameter("detailNoise", default);
                canvasBlurMaterial.SetShaderParameter("ventHeights", default);
                spatialBlurMaterial.SetShaderParameter("ventHeights", default);
                ventHeights?.Dispose();
                ventHeights = null;
            }

            return;
        }

        // Only the vents need this geometry. Share the mesh buffers across repeated tiles and
        // use this camera's material so patch chemistry, distortion and light stay in sync.
        var scene = GD.Load<PackedScene>("res://assets/models/microbe_terrain/vent_details/VentBed.res");
        ventMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/VentBed.gdshader") };
        ventRockMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/VentRock.gdshader") };
        ventContactMaterial = new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://shaders/VentRockShade.gdshader"),
            RenderPriority = -95,
        };

        foreach (var parameter in new[] { "noiseTex1", "noiseTex2", "detailNoise", "layerAnimateSpeed", "lightLevel" })
        {
            var value = currentBackgroundMaterial.GetShaderParameter(parameter);
            ventMaterial.SetShaderParameter(parameter, value);
            ventRockMaterial.SetShaderParameter(parameter, value);
            ventContactMaterial.SetShaderParameter(parameter, value);
            if (parameter is "detailNoise" or "layerAnimateSpeed")
                spatialBlurMaterial.SetShaderParameter(parameter, value);
        }

        // Draped sediment and microbial mats both read the same uncompressed seafloor.
        ventBed = CreateTiles(scene, ventMaterial, "VentGeology", VENT_TILE_SIZE, true);
        using var bedMap = VentMicrobialMats.CreateBedMap(ventBed.GetChild<Node3D>(0), out var surface);
        VentSurface = surface;
        ventContactMaterial.SetShaderParameter("bedMap", bedMap);
        ventContactMaterial.SetShaderParameter("contactMap",
            GD.Load<Texture3D>("res://assets/models/microbe_terrain/vent_details/VentContacts.res"));
        ventRockShade = GD.Load<ArrayMesh>("res://assets/models/microbe_terrain/vent_details/VentSediment.mesh");

        waterMaterials.Add(ventMaterial);
        waterMaterials.Add(ventRockMaterial);
        waterMaterials.Add(ventContactMaterial);
        ApplyTerrainWireframeMode();
        SetRockOverrides(true);
        ApplyDistortionEffect();
        SetWorldPosition(new Vector2(GlobalPosition.X, GlobalPosition.Z));
    }

    private void SetIceShelf(bool enabled)
    {
        if (!enabled)
        {
            iceShelf?.DetachAndQueueFree();
            iceShelf = null;
            if (iceMaterial != null)
            {
                waterMaterials.Remove(iceMaterial);
                currentBackgroundMaterial.SetShaderParameter("iceMap", default);
                canvasBlurMaterial.SetShaderParameter(iceViewParameter, Vector3.Zero);
                spatialBlurMaterial.SetShaderParameter(iceViewParameter, Vector3.Zero);
                canvasBlurMaterial.SetShaderParameter("iceMap", default);
                spatialBlurMaterial.SetShaderParameter("iceMap", default);
                foreach (var material in waterMaterials)
                    material.SetShaderParameter("iceRays", default);
                iceMaterial = null;
            }

            return;
        }

        var scene = GD.Load<PackedScene>("res://assets/models/microbe_terrain/ice_details/IceShelf.res");
        iceMaterial = new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://shaders/IceRelief.gdshader"),

            // Blend the thin crystals over the water plane (-100), behind suspended material.
            RenderPriority = -99,
        };
        foreach (var parameter in new[] { "noiseTex1", "noiseTex2", "detailNoise", "layerAnimateSpeed", "lightLevel" })
        {
            iceMaterial.SetShaderParameter(parameter, currentBackgroundMaterial.GetShaderParameter(parameter));
        }

        // One periodic map for the crystal interiors, cast shadows and open water.
        var map = GD.Load<Texture2D>("res://assets/models/microbe_terrain/ice_details/IceTransmission.res");
        iceMaterial.SetShaderParameter("iceMap", map);
        currentBackgroundMaterial.SetShaderParameter("iceMap", map);
        canvasBlurMaterial.SetShaderParameter("iceMap", map);
        spatialBlurMaterial.SetShaderParameter("iceMap", map);
        iceMaterial.SetShaderParameter("inclusions",
            GD.Load<Texture2D>("res://assets/models/microbe_terrain/ice_details/IceInclusions.res"));

        // Light through the shelf openings must line up on the ice, water and both particle layers.
        var rays = GD.Load<Texture2D>("res://assets/models/microbe_terrain/ice_details/IceRays.res");
        waterMaterials.Add(iceMaterial);
        foreach (var material in waterMaterials)
            material.SetShaderParameter("iceRays", rays);

        iceShelf = CreateTiles(scene, iceMaterial, "IceShelf", ICE_TILE_SIZE, false);
        SetWorldPosition(new Vector2(GlobalPosition.X, GlobalPosition.Z));
    }

    private Node3D CreateTiles(PackedScene scene, ShaderMaterial material, string name, float size, bool displace)
    {
        var terrain = new Node3D { Name = name };
        backgroundPlane.AddChild(terrain);

        for (int z = -1; z <= 1; ++z)
        {
            for (int x = -1; x <= 1; ++x)
            {
                var tile = scene.Instantiate<Node3D>();
                tile.Position = new Vector3(x * size, 0, z * size);
                foreach (GeometryInstance3D section in tile.GetChildren())
                {
                    var bounds = section.GetAabb();
                    if (displace)
                    {
                        // VentBed displaces the grid and mineral clusters vertically in the vertex shader.
                        // Extend just the Y interval so a steep wall stays visible across tile boundaries.
                        section.CustomAabb = new Aabb(bounds.Position - Vector3.Up * 24,
                            bounds.Size + Vector3.Up * 54);
                    }
                    else
                    {
                        // Account for vertical displacement and compressed perspective in IceRelief.
                        section.CustomAabb = bounds.Expand(new Vector3(bounds.Position.X, -55, bounds.Position.Z))
                            .Expand(new Vector3(bounds.Position.X, 12, bounds.Position.Z));
                    }

                    section.MaterialOverride = material;
                }

                terrain.AddChild(tile);
            }
        }

        return terrain;
    }

    // Outside vents, keep the patch's own terrain meshes and use only the wireframe pass.
    // No chimney relief, sediment contacts or garden attachments are needed here.
    private void SetWireframeRocks(TerrainConfiguration? terrain)
    {
        if (terrainRoot == null)
            return;

        if (wireframeRockPaths.Count > 0)
        {
            terrainRoot.ChildEnteredTree -= ApplyWireframeRock;
            foreach (var child in terrainRoot.GetChildren())
            {
                if (wireframeRockPaths.Contains(child.SceneFilePath) && child.GetChildCount() > 0 &&
                    child.GetChild(0) is MeshInstance3D mesh && mesh.MaterialOverride == wireframeRockMaterial)
                {
                    mesh.MaterialOverride = null;
                }
            }

            wireframeRockPaths.Clear();
        }

        if (terrain == null)
            return;

        foreach (var cluster in terrain.PotentialClusters)
        {
            foreach (var group in cluster.TerrainGroups)
            {
                foreach (var chunk in group.Chunks)
                {
                    var resource = SimulationParameters.Instance.GetVisualResource(chunk.Visuals);
                    wireframeRockPaths.Add(resource.NormalQualityPath);
                }
            }
        }

        if (wireframeRockPaths.Count == 0)
            return;

        wireframeRockMaterial ??= new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/VentRock.gdshader") };
        wireframeRockMaterial.SetShaderParameter("wireframeMode", true);
        terrainRoot.ChildEnteredTree += ApplyWireframeRock;
        foreach (var child in terrainRoot.GetChildren())
            ApplyWireframeRock(child);
    }

    private void ApplyWireframeRock(Node child)
    {
        if (wireframeRockPaths.Contains(child.SceneFilePath) && child.GetChildCount() > 0 &&
            child.GetChild(0) is MeshInstance3D mesh && mesh.MaterialOverride == null)
        {
            mesh.MaterialOverride = wireframeRockMaterial;
        }
    }

    private void SetRockOverrides(bool enable)
    {
        if (terrainRoot == null)
            return;

        if (enable)
        {
            if (ventMinerals.Count == 0)
            {
                // Matches the six mineral finishes in VentRock.gdshader.
                RegisterMineral(0, VisualResourceIdentifier.PyriteTerrain1, VisualResourceIdentifier.PyriteTerrain2);
                RegisterMineral(1, VisualResourceIdentifier.ChalcopyriteTerrain1,
                    VisualResourceIdentifier.ChalcopyriteTerrain2);
                RegisterMineral(2, VisualResourceIdentifier.SerpentiniteTerrain1,
                    VisualResourceIdentifier.SerpentiniteTerrain2);
                RegisterMineral(3, VisualResourceIdentifier.BariteTerrainChunk1,
                    VisualResourceIdentifier.BariteTerrainChunk2);
                RegisterMineral(4, VisualResourceIdentifier.CalciteTerrainChunk1,
                    VisualResourceIdentifier.CalciteTerrainChunk2);
                RegisterMineral(5, VisualResourceIdentifier.QuartzTerrain1, VisualResourceIdentifier.QuartzTerrain2,
                    VisualResourceIdentifier.QuartzTerrain3);
            }

            terrainRoot.ChildEnteredTree += ApplyRockMaterial;
        }
        else
        {
            terrainRoot.ChildEnteredTree -= ApplyRockMaterial;
        }

        // Restored games can already have terrain when the patch is applied.
        foreach (var child in terrainRoot.GetChildren())
        {
            if (enable)
            {
                ApplyRockMaterial(child);
            }
            else if (ventMinerals.TryGetValue(child.SceneFilePath, out var variant) && variant.Material != null &&
                child.GetChildCount() > 0 && child.GetChild(0) is MeshInstance3D mesh &&
                mesh.MaterialOverride == variant.Material)
            {
                mesh.MaterialOverride = null;
                if (mesh.Mesh == variant.RefinedMesh)
                    mesh.Mesh = variant.OriginalMesh;

                mesh.GetNodeOrNull<MeshInstance3D>("VentRockShade")?.DetachAndQueueFree();
                mesh.GetNodeOrNull<MultiMeshInstance3D>("VentGarden")?.DetachAndQueueFree();
            }
        }
    }

    private void RegisterMineral(int mineral, params VisualResourceIdentifier[] variants)
    {
        foreach (var variant in variants)
        {
            var path = SimulationParameters.Instance.GetVisualResource(variant).NormalQualityPath;
            ventMinerals[path] = new VentMineral(mineral);
        }
    }

    private void ApplyRockMaterial(Node child)
    {
        var path = child.SceneFilePath;
        if (!ventMinerals.TryGetValue(path, out var variant) || child.GetChildCount() < 1 ||
            child.GetChild(0) is not MeshInstance3D mesh || mesh.MaterialOverride != null)
        {
            return;
        }

        // Each mesh has its own baked crevice shadows. Share the texture and shader across all
        // instances of that variant, leaving the original surface material intact for other patches.
        if (variant.Material == null)
        {
            variant.Material = (ShaderMaterial)ventRockMaterial!.Duplicate();
            if (mesh.GetActiveMaterial(0) is BaseMaterial3D original && original.AOTexture != null)
                variant.Material.SetShaderParameter("rockOcclusion", original.AOTexture);

            // The vent sculpt keeps the original UVs and local scale. Other biomes and the gallery
            // share the imported mesh, so swap only this instance's visual geometry.
            variant.OriginalMesh = mesh.Mesh;
            var name = path.GetFile().GetBaseName();
            variant.RefinedMesh = GD.Load<ArrayMesh>($"res://assets/models/microbe_terrain/vent_details/{name}.mesh");

            // The texture records the block for each mesh by name, independent of spawn order.
            var volume = ventContactMaterial!.GetShaderParameter("contactMap").As<Texture3D>();
            variant.ContactIndex = volume.GetMeta(name).AsInt32();
            waterMaterials.Add(variant.Material);
        }

        mesh.Mesh = variant.RefinedMesh;
        mesh.MaterialOverride = variant.Material;
        mesh.SetInstanceShaderParameter("mineral", variant.Kind);

        // Keep the shadow with the visual instance so despawning terrain also removes it.
        var bounds = mesh.GetAabb();
        var shade = new MeshInstance3D
        {
            Name = "VentRockShade",
            Mesh = ventRockShade,
            MaterialOverride = ventContactMaterial,
            Position = bounds.GetCenter(),
            Scale = Vector3.One * bounds.Size[(int)bounds.Size.MaxAxisIndex()],
            ExtraCullMargin = bounds.Size.Length(),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };

        shade.SetInstanceShaderParameter("contactIndex", variant.ContactIndex);
        mesh.AddChild(shade);
        gardens?.AttachRock(mesh, variant.ContactIndex);
    }

    private void RefreshRockGardens()
    {
        if (terrainRoot == null)
            return;

        foreach (var child in terrainRoot.GetChildren())
        {
            if (!ventMinerals.TryGetValue(child.SceneFilePath, out var variant) || child.GetChildCount() < 1 ||
                child.GetChild(0) is not MeshInstance3D mesh || mesh.Mesh != variant.RefinedMesh)
            {
                continue;
            }

            mesh.GetNodeOrNull<MultiMeshInstance3D>("VentGarden")?.DetachAndQueueFree();
            gardens?.AttachRock(mesh, variant.ContactIndex);
        }
    }

    private void SetWorldPosition(Vector2 position)
    {
        currentBackgroundMaterial.SetShaderParameter(worldPositionParameter, position);
        if (poolRocks?.UpdateView(position, Math.Max(1, -PlaneOffset - 15), BackgroundCameraOffset,
                breakerMaterial) == true)
        {
            // Reflections, surf and the two debris layers share the same streamed swimming cut.
            SetPoolBanks(poolRocks.Material, poolRocks);
            SetPoolBanks(poolRocks.SprayMaterial, poolRocks);
            if (breakerMaterial != null)
                SetPoolBanks(breakerMaterial, poolRocks);

            SetPoolBanks((ShaderMaterial)suspendedDebris.MaterialOverride, poolRocks);
            SetPoolBanks((ShaderMaterial)foregroundDebris.MaterialOverride, poolRocks);
        }

        if (iceShelf != null && iceMaterial != null)
        {
            iceMaterial.SetShaderParameter(worldPositionParameter, position);
            iceMaterial.SetShaderParameter(bedDistanceParameter, -PlaneOffset);
            iceShelf.Position = TileOffset(position, ICE_TILE_SIZE);

            if (blurEnabledLastTime)
            {
                var view = new Vector3(position.X, position.Y, -PlaneOffset);
                canvasBlurMaterial.SetShaderParameter(iceViewParameter, view);
                spatialBlurMaterial.SetShaderParameter(iceViewParameter, view);
            }
        }

        if (ventBed == null || ventMaterial == null)
            return;

        var cell = (Vector2I)(position / VentGeology.Spacing).Floor();
        if (ventHeights == null || ((Vector2)cell - ventCenter).LengthSquared() >= 32 * 32)
            UpdateVentHeights(cell, ventMaterial);

        ventMaterial.SetShaderParameter(worldPositionParameter, position);
        VentSurface!.UpdateDistance(-PlaneOffset);
        ventMaterial.SetShaderParameter(bedDistanceParameter, -PlaneOffset);
        ventContactMaterial!.SetShaderParameter(bedDistanceParameter, -PlaneOffset);
        if (matModels != null && matMaterial != null)
        {
            // Beyond the final fade in ventMatDetail only the painted mat is visible.
            matModels.Visible = -PlaneOffset < 75;
            matMaterial.SetShaderParameter(worldPositionParameter, position);
            matMaterial.SetShaderParameter(bedDistanceParameter, -PlaneOffset);
            gardenMaterial!.SetShaderParameter(worldPositionParameter, position);
            gardenMaterial.SetShaderParameter(bedDistanceParameter, -PlaneOffset);
            if (matModels.Visible)
            {
                var origin = ventCenter - Vector2I.One * (HEIGHT_SAMPLES / 2);
                gardens?.UpdateWalls(cell, ventSamples!, HEIGHT_SAMPLES, origin);
            }
        }

        if (blurEnabledLastTime)
        {
            // With the stage's 90 degree vertical field of view, half the visible swimming plane
            // is one camera height. Centre the sample on the same texel as the vent mesh.
            var center = position / VentGeology.Spacing - ventCenter + Vector2.One * (HEIGHT_SAMPLES * 0.5f);
            float halfHeight = (-PlaneOffset - 15) / VentGeology.Spacing;
            var view = new Vector4(center.X, center.Y, halfHeight, VentGeology.SwimmingLevel / 255);
            canvasBlurMaterial.SetShaderParameter(ventBlurParameter, view);
            spatialBlurMaterial.SetShaderParameter(ventBlurParameter, view);

            // Refract the combined scenery once, after rendering both the bed and any attached cells.
            var camera = new Vector3(position.X, position.Y, -PlaneOffset);
            spatialBlurMaterial.SetShaderParameter(ventCameraParameter, camera);
            if (matModels != null)
            {
                canvasBlurMaterial.SetShaderParameter(matViewParameter, camera);
                spatialBlurMaterial.SetShaderParameter(matViewParameter, camera);
            }
        }

        ventBed.Position = TileOffset(position, VENT_TILE_SIZE);
    }

    private Vector3 TileOffset(Vector2 position, float size)
    {
        // The water plane follows the camera. Cancel that motion in its local XZ plane,
        // wrapping only by whole tiles.
        return new Vector3(-MathF.IEEERemainder(position.X, size), BackgroundCameraOffset,
            -MathF.IEEERemainder(position.Y, size));
    }

    private void UpdateVentHeights(Vector2I center, ShaderMaterial material)
    {
        var offset = center - ventCenter;
        ventCenter = center;
        var origin = center - Vector2I.One * (HEIGHT_SAMPLES / 2);
        var data = ventSamples ??= new byte[HEIGHT_SAMPLES * HEIGHT_SAMPLES];

        VentGeology.FillHeightMap(data, HEIGHT_SAMPLES, origin,
            ventHeights == null ? new Vector2I(HEIGHT_SAMPLES, 0) : offset);

        using var image = Image.CreateFromData(HEIGHT_SAMPLES, HEIGHT_SAMPLES, false, Image.Format.R8, data);
        if (ventHeights == null)
        {
            ventHeights = ImageTexture.CreateFromImage(image);
            canvasBlurMaterial.SetShaderParameter("ventHeights", ventHeights);
            spatialBlurMaterial.SetShaderParameter("ventHeights", ventHeights);
            foreach (var target in new[] { material, ventContactMaterial! })
            {
                target.SetShaderParameter("faultMap", ventHeights);
                target.SetShaderParameter("faultSpacing", VentGeology.Spacing);
                target.SetShaderParameter("faultLevel", (VentGeology.SwimmingLevel - 127) / 127);
            }
        }
        else
        {
            ventHeights.Update(image);
        }

        material.SetShaderParameter("faultOrigin", (Vector2)origin);
        ventContactMaterial!.SetShaderParameter("faultOrigin", (Vector2)origin);
        matMaterial?.SetShaderParameter("faultOrigin", (Vector2)origin);
        gardenMaterial?.SetShaderParameter("faultOrigin", (Vector2)origin);
    }

    private void OnDisplayBackgroundParticlesChanged(bool displayed)
    {
        suspendedDebris.Emitting = displayed;
        suspendedDebris.Visible = displayed;
        foregroundDebris.Emitting = displayed;
        foregroundDebris.Visible = displayed;
        UpdateVirusDensity();

        // Some backgrounds have no additional biome-specific particles.
        if (backgroundParticles == null)
            return;

        displayed &= !WireframeMode;
        backgroundParticles.Emitting = displayed;

        if (displayed)
        {
            backgroundParticles.Show();
        }
        else
        {
            backgroundParticles.Hide();
        }
    }

    private void OnBackgroundDistortionChanged(float value)
    {
        ApplyDistortionEffect();
    }

    private void ApplyDistortionEffect()
    {
        float strength = Settings.Instance.MicrobeDistortionStrength.Value;
        currentBackgroundMaterial.SetShaderParameter(distortionStrengthParameter, strength);
        ventMaterial?.SetShaderParameter(distortionStrengthParameter, strength);
        spatialBlurMaterial.SetShaderParameter(distortionStrengthParameter, strength);
    }

    private void OnBackgroundBlurStrengthChanged(float value)
    {
        ApplyBlurEffect();
    }

    private void ApplyBlurEffect()
    {
        float blurStrength = Settings.Instance.MicrobeBackgroundBlurStrength;

        // Render fine terrain lines directly, without the two defocus passes or thermal refraction.
        bool enabled = blurStrength > 0 && !WireframeMode;

        SetBlurStrength(blurStrength);

        if (blurEnabledLastTime == enabled)
            return;

        blurEnabledLastTime = enabled;
        currentBackgroundMaterial.SetShaderParameter("backgroundCameraOffset", BackgroundCameraOffset);

        if (matModels != null)
            matModels.Position = Vector3.Up * BackgroundCameraOffset;

        if (enabled)
        {
            blurResultPlane.Visible = true;

            RemoveChild(backgroundPlane);
            backgroundSubViewport.AddChild(backgroundPlane);

            backgroundSubViewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
            partialBlurSubViewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
        }
        else
        {
            backgroundSubViewport.RemoveChild(backgroundPlane);
            AddChild(backgroundPlane);

            backgroundSubViewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
            partialBlurSubViewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;

            blurResultPlane.Visible = false;
        }
    }

    private void SetBlurStrength(float value)
    {
        if (appliedBackground?.VisualBiome == BiomeType.IceShelf)
        {
            // Set the base blur for fine frost branches. Both passes increase blur in deeper ice.
            value *= 0.27f;
        }
        else if (appliedBackground?.VisualBiome == BiomeType.Tidepool)
        {
            // Keep the broken edges of the sunlit slabs in focus with the narrow swimming cut.
            value *= 0.13f;
        }

        canvasBlurMaterial.SetShaderParameter(blurAmountParameter, value);
        spatialBlurMaterial.SetShaderParameter(blurAmountParameter, value);
    }

    private sealed class VentMineral(int kind)
    {
        public int Kind { get; } = kind;
        public int ContactIndex { get; set; }
        public ShaderMaterial? Material { get; set; }
        public Mesh? OriginalMesh { get; set; }
        public ArrayMesh? RefinedMesh { get; set; }
    }
}
