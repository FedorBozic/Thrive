using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading.Tasks;
using Godot;
using SharedBase.Archive;
using Systems;

/// <summary>
///   Manages the spawning of and processing compound clouds
/// </summary>
[RuntimeCost(17.5f)]
public partial class CompoundCloudSystem : Node, IReadonlyCompoundClouds, ISaveLoadedTracked, IArchiveUpdatable
{
    public const ushort SERIALIZATION_VERSION = 8;

    private int neededCloudsAtOnePosition;

    private List<CompoundCloudPlane> clouds = new();

#pragma warning disable CA2213
    private PackedScene cloudScene = null!;
#pragma warning restore CA2213

    /// <summary>
    ///   This is the point in the center of the middle cloud. This is
    ///   used for calculating which clouds to move when the player
    ///   moves.
    /// </summary>
    private Vector3 cloudGridCenter;

    private double elapsed;

    private float currentBrightness = 1.0f;
    private bool requestedChemicalView;

    /// <summary>
    ///   The cloud resolution of the first cloud
    /// </summary>
    public int Resolution => clouds[0].CloudResolution;

    // Keep the player's preference in lit water across trips through permanently dark patches.
    public bool ChemicalView => WireframeModeLocked || requestedChemicalView;

    public bool IsLoadedFromSave { get; set; }

    public ushort CurrentArchiveVersion => SERIALIZATION_VERSION;
    public ArchiveObjectType ArchiveObjectType => (ArchiveObjectType)ThriveArchiveObjectType.CompoundCloudSystem;

    internal bool WireframeModeLocked { get; private set; }

    internal DissolvedOrganics Organics { get; } = new();
    internal SulfideSources Sulfide { get; } = new();

    public override void _Ready()
    {
        cloudScene = GD.Load<PackedScene>("res://src/microbe_stage/CompoundCloudPlane.tscn");
    }

    /// <summary>
    ///   Resets the cloud contents and positions as well as the compound types they store
    /// </summary>
    public void Init(FluidCurrentsSystem fluidSystem)
    {
        var allCloudCompounds = SimulationParameters.Instance.GetCloudCompounds();

        if (!IsLoadedFromSave)
        {
            clouds.Clear();
        }

        // Count the number of clouds needed at one position from the loaded compound types
        neededCloudsAtOnePosition = (int)Math.Ceiling(allCloudCompounds.Count /
            (float)Constants.CLOUDS_IN_ONE);

        // We need to dynamically spawn more / delete some if this doesn't match
        while (clouds.Count < neededCloudsAtOnePosition)
        {
            var createdCloud = cloudScene.Instantiate<CompoundCloudPlane>();
            clouds.Add(createdCloud);
            AddChild(createdCloud);
        }

        // TODO: this should be changed to detect which clouds are safe to delete
        while (clouds.Count > neededCloudsAtOnePosition)
        {
            var cloud = clouds[clouds.Count - 1];
            RemoveChild(cloud);
            cloud.Free();
            clouds.Remove(cloud);
        }

        // CompoundCloudPlanes have a negative render priority, so they are drawn beneath organelles
        int renderPriority = -1;

        if (IsLoadedFromSave)
        {
            bool loadSucceeded = true;

            // Legacy saves have one or two unused channels on the last plane. Keep every occupied
            // channel in place as the density vectors in the archive depend on this order.
            foreach (var organic in new[] { Compound.DissolvedOrganicMatter, Compound.ParticulateOrganicMatter })
            {
                if (clouds.Exists(c => c.Compounds != null && c.HandlesCompound(organic)))
                    continue;

                foreach (var plane in clouds)
                {
                    if (plane.Compounds == null)
                        continue;

                    int slot = Array.IndexOf(plane.Compounds, Compound.Invalid);
                    if (slot < 0)
                        continue;

                    plane.Compounds[slot] = organic;
                    break;
                }
            }

            foreach (var cloud in clouds)
            {
                // Check if save has something terrible going on
                if (cloud.Compounds == null! || !loadSucceeded)
                {
                    if (loadSucceeded)
                    {
                        GD.PrintErr("CompoundCloudSystem is in invalid state in save! " +
                            "Will try to recover by resetting all clouds.");
                    }

                    loadSucceeded = false;
                    renderPriority = -1;

                    // Re-add the clouds as our children
                    AddChild(cloud);

                    // Continue to add all the planes as children properly
                    continue;
                }

                // Re-init with potentially changed compounds
                // TODO: special handling is needed if the compounds actually changed
                cloud.Init(fluidSystem, renderPriority, cloud.Compounds[0], cloud.Compounds[1], cloud.Compounds[2],
                    cloud.Compounds[3]);

                --renderPriority;

                // Re-add the clouds as our children
                AddChild(cloud);
            }

            if (loadSucceeded)
            {
                Organics.Bind(clouds);
                ApplyChemicalView();
                return;
            }

            // If the load didn't succeed, we fall back to the normal initialisation logic
        }

        for (int i = 0; i < clouds.Count; ++i)
        {
            int startOffset = (i % neededCloudsAtOnePosition) * Constants.CLOUDS_IN_ONE;

            var cloud1 = allCloudCompounds[startOffset + 0].ID;
            var cloud2 = Compound.Invalid;
            var cloud3 = Compound.Invalid;
            var cloud4 = Compound.Invalid;

            if (startOffset + 1 < allCloudCompounds.Count)
                cloud2 = allCloudCompounds[startOffset + 1].ID;

            if (startOffset + 2 < allCloudCompounds.Count)
                cloud3 = allCloudCompounds[startOffset + 2].ID;

            if (startOffset + 3 < allCloudCompounds.Count)
                cloud4 = allCloudCompounds[startOffset + 3].ID;

            clouds[i].Init(fluidSystem, renderPriority, cloud1, cloud2, cloud3, cloud4);
            --renderPriority;
            clouds[i].Position = new Vector3(0, 0, 0);
        }

        Organics.Bind(clouds);
        ApplyChemicalView();
    }

    public override void _Process(double delta)
    {
        elapsed += delta;

        // Limit the rate at which the clouds are processed as they
        // are a major performance sink
        if (elapsed >= Settings.Instance.CloudUpdateInterval)
        {
            UpdateCloudContents((float)elapsed);
            elapsed = 0;
        }
    }

    /// <summary>
    ///   Places specified amount of compound at position using interlocked operations for thread safety
    /// </summary>
    /// <returns>True when placing succeeded, false if out of range</returns>
    public bool AddCloud(Compound compound, float density, Vector3 worldPosition)
    {
        // Find the target cloud //
        foreach (var cloud in clouds)
        {
            if (cloud.ContainsPosition(worldPosition, out int x, out int y))
            {
                // Within cloud

                // Add if cloud handles this type
                if (cloud.AddCloudInterlockedIfHandlesType(compound, x, y, density))
                    return true;
            }
        }

        return false;
    }

    /// <summary>
    ///   Takes compound at world position. This doesn't use locks or interlocked read so this is not thread safe
    ///   unlike <see cref="AbsorbCompounds"/>, which is basically what should be used instead.
    /// </summary>
    /// <param name="compound">The compound type to take</param>
    /// <param name="worldPosition">World position to take from</param>
    /// <param name="fraction">The fraction of compound to take. Should be &lt;= 1</param>
    public float TakeCompound(Compound compound, Vector3 worldPosition, float fraction)
    {
        if (fraction < 0.0f)
            throw new ArgumentException("Fraction to take can't be negative");

        foreach (var cloud in clouds)
        {
            if (cloud.ContainsPosition(worldPosition, out var x, out var y))
            {
                // Within cloud

                // Skip wrong types
                if (!cloud.HandlesCompound(compound))
                    continue;

                return cloud.TakeCompound(compound, x, y, fraction);
            }
        }

        return 0;
    }

    public float AmountAvailable(Compound compound, Vector3 worldPosition, float fraction)
    {
        foreach (var cloud in clouds)
        {
            if (cloud.ContainsPosition(worldPosition, out var x, out var y))
            {
                // Within cloud

                // Skip wrong types
                if (!cloud.HandlesCompound(compound))
                    continue;

                return cloud.AmountAvailable(compound, x, y, fraction);
            }
        }

        return 0;
    }

    public void GetAllAvailableAt(Vector3 worldPosition, Dictionary<Compound, float> result, bool onlyAbsorbable = true)
    {
        foreach (var cloud in clouds)
        {
            if (cloud.ContainsPosition(worldPosition, out var x, out var y))
            {
                cloud.GetCompoundsAt(x, y, result, onlyAbsorbable);
            }
        }
    }

    /// <summary>
    ///   Collect dissolved nutrients across the membrane footprint. Rate already includes the
    ///   membrane type and crowding. Geometry supplies area and specialisation.
    /// </summary>
    /// <returns>Whether the membrane overlaps a fresh corpse spill.</returns>
    public bool AbsorbCompounds(Vector3 position, float radius, CompoundBag storage,
        Dictionary<Compound, float>? totals, float delta, float rate, BacterialHydrodynamics? response = null,
        Quaternion rotation = default, BacterialGeometry? geometry = null)
    {
        if (radius < 1.0f)
        {
            GD.PrintErr("Grab radius < 1 is not allowed");
            return false;
        }

        if (delta <= 0 || rate <= 0)
            return false;

        var uptake = new NutrientUptake(rate, geometry);
        float gridRadius = radius / Resolution;
        var footprint = response?.GetFootprint(gridRadius, rotation) ??
            new BacterialHydrodynamics.AbsorptionFootprint(Vector2.Right, gridRadius, 1, 1);

        bool inSpill = false;
        foreach (var cloud in clouds)
        {
            if (cloud.ContainsPositionWithRadius(position, footprint.Extent * Resolution))
                inSpill |= cloud.AbsorbCompounds(position, footprint, storage, totals, delta, uptake, Sulfide);
        }

        return inSpill;
    }

    public Vector3? FindCompoundNearPoint(Vector3 position, Compound compound, float searchRadius = 200,
        float minConcentration = 120)
    {
        if (searchRadius < 1)
            throw new ArgumentException("searchRadius must be >= 1");

        int resolution = Resolution;

        // This version is used when working with cloud local coordinates
        float localRadius = searchRadius / resolution;

        float nearestDistanceSquared = float.MaxValue;

        Vector3? closestPoint = null;

        foreach (var cloud in clouds)
        {
            // Skip clouds that don't handle the target compound
            if (!cloud.HandlesCompound(compound))
                continue;

            // Skip clouds that are out of range
            if (!cloud.ContainsPositionWithRadius(position, searchRadius))
                continue;

            cloud.ConvertToCloudLocal(position, out var cloudRelativeX, out var cloudRelativeY);

            // Search each angle for nearby compounds
            for (int radius = 1; radius < localRadius; radius += 1)
            {
                for (double theta = 0; theta <= MathUtils.FULL_CIRCLE; theta += Constants.CLOUD_SEARCH_ARC_SIZE)
                {
                    int x = cloudRelativeX + (int)Math.Round(Math.Cos(theta) * radius);
                    int y = cloudRelativeY + (int)Math.Round(Math.Sin(theta) * radius);

                    // Negative coordinates are always outside the cloud area
                    if (x < 0 || y < 0)
                        continue;

                    // Then just need to check that it is within the cloud simulation array
                    if (x < cloud.PlaneSize && y < cloud.PlaneSize)
                    {
                        if (cloud.AmountAvailable(compound, x, y) >= minConcentration)
                        {
                            // Potential target point
                            var currentWorldPos = cloud.ConvertToWorld(x, y);
                            var distance = (position - currentWorldPos).LengthSquared();

                            if (distance < nearestDistanceSquared)
                            {
                                closestPoint = currentWorldPos;
                                nearestDistanceSquared = distance;
                            }
                        }
                    }
                }
            }
        }

        return closestPoint;
    }

    /// <summary>
    ///   Scale just the requested solute when the stage retains the same water across an editor visit.
    /// </summary>
    public void ScaleCompound(Compound compound, float fraction)
    {
        foreach (var cloud in clouds)
            cloud.ScaleCompound(compound, fraction);
    }

    /// <summary>
    ///   Clears the contents of all clouds
    /// </summary>
    public void EmptyAllClouds()
    {
        Organics.CancelPulses();
        foreach (var cloud in clouds)
            cloud.ClearContents();
    }

    /// <summary>
    ///   Used from the stage to update the player position to reposition the clouds
    /// </summary>
    public void ReportPlayerPosition(Vector3 playerPosition)
    {
        // Calculate what our center should be
        var targetCenter = CalculateGridCenterForPlayerPos(playerPosition);

        // TODO: because we no longer check if the player has moved at least a bit
        // it is possible that this gets triggered very often if the player spins
        // around a cloud edge.

        if (!cloudGridCenter.Equals(targetCenter))
        {
            cloudGridCenter = targetCenter;
            PositionClouds();
        }
    }

    public void ToggleChemicalView()
    {
        if (WireframeModeLocked)
            return;

        requestedChemicalView = !requestedChemicalView;
        ApplyChemicalView();
    }

    public void SetBrightnessModifier(float brightness)
    {
        if (Math.Abs(brightness - currentBrightness) < 0.001f)
            return;

        currentBrightness = brightness;

        foreach (var cloud in clouds)
        {
            cloud.SetBrightness(currentBrightness);
        }
    }

    public void WritePropertiesToArchive(ISArchiveWriter writer)
    {
        writer.Write(neededCloudsAtOnePosition);
        writer.Write(cloudGridCenter);
        writer.Write(elapsed);
        writer.WriteObject(clouds);
        Organics.Write(writer);
        Sulfide.Write(writer);
    }

    public void ReadPropertiesFromArchive(ISArchiveReader reader, ushort version)
    {
        if (version is > SERIALIZATION_VERSION or <= 0)
            throw new InvalidArchiveVersionException(version, SERIALIZATION_VERSION);

        IsLoadedFromSave = true;

        neededCloudsAtOnePosition = reader.ReadInt32();
        cloudGridCenter = reader.ReadVector3();
        elapsed = reader.ReadDouble();
        clouds = reader.ReadObject<List<CompoundCloudPlane>>();
        if (version >= 2)
            Organics.Read(reader, version);
        if (version >= 3)
            Sulfide.Read(reader, version);
    }

    /// <summary>
    ///   A corpse already paid the release loss. Convert its actual bag debit back to grid units.
    ///   The single chunk venting pass writes these deposits separately from absorption and AI.
    /// </summary>
    internal void AddCorpseCloud(Compound compound, float amount, Vector3 position)
    {
        foreach (var cloud in clouds)
        {
            if (cloud.HandlesCompound(compound) && cloud.ContainsPositionWithRadius(position, 0) &&
                cloud.ContainsPosition(position, out var x, out var y))
            {
                cloud.AddCorpseCloud(compound, amount / Constants.ABSORPTION_RATIO, position, x, y);
                return;
            }
        }
    }

    internal Vector3? FindCorpseCloud(Vector3 position, CompoundBag storage, float radius)
    {
        Vector3? target = null;
        float distanceSquared = radius * radius;
        foreach (var cloud in clouds)
            cloud.FindCorpseCloud(position, storage, ref distanceSquared, ref target);

        return target;
    }

    internal void SetPatchLight(float maximumSunlight)
    {
        // A surface patch at night still has daylight in its biome conditions.
        WireframeModeLocked = maximumSunlight <= 0;
        ApplyChemicalView();
    }

    internal bool ContainsPoint(Vector3 position)
    {
        return clouds.Count > 0 && clouds[0].ContainsPositionWithRadius(position, 0);
    }

    [SuppressMessage("ReSharper", "PossibleLossOfFraction",
        Justification = "I'm not sure how I should fix this code I didn't write (hhyyrylainen)")]
    private static Vector3 CalculateGridCenterForPlayerPos(Vector3 pos)
    {
        // The gaps between the positions is used for calculations here. Otherwise
        // all clouds get moved when the player moves
        return new Vector3((int)Math.Round(pos.X / (Constants.CLOUD_EXTENT / 3)),
            0,
            (int)Math.Round(pos.Z / (Constants.CLOUD_EXTENT / 3)));
    }

    private void ApplyChemicalView()
    {
        foreach (var cloud in clouds)
            cloud.SetChemicalView(ChemicalView);
    }

    /// <summary>
    ///   Repositions all clouds according to the center of the cloud grid
    /// </summary>
    private void PositionClouds()
    {
        foreach (var cloud in clouds)
        {
            // TODO: make sure the cloud knows where we moved.
            cloud.Position = cloudGridCenter * Constants.CLOUD_EXTENT / 3;
            cloud.UpdatePosition(new Vector2I((int)cloudGridCenter.X, (int)cloudGridCenter.Z));
        }
    }

    private void UpdateCloudContents(float delta)
    {
        // Do moving compounds on the edges of the clouds serially
        foreach (var cloud in clouds)
        {
            cloud.HoldCorpseClouds(delta);
            cloud.DiffuseEdges(delta);
        }

        var executor = TaskExecutor.Instance;
        var tasks = new List<Task>(9 * neededCloudsAtOnePosition);

        foreach (var cloud in clouds)
        {
            cloud.QueueDiffuseCloud(delta, tasks);
        }

        executor.RunTasks(tasks, false, true);
        tasks.Clear();

        foreach (var cloud in clouds)
        {
            cloud.ClearDensity();
        }

        foreach (var cloud in clouds)
        {
            cloud.QueueAdvectCloud(delta, tasks);
        }

        executor.RunTasks(tasks, false, true);

        foreach (var cloud in clouds)
        {
            cloud.RestoreCorpseClouds();
            cloud.UpdateTexture();
        }
    }
}
