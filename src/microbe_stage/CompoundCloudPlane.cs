// Toggles using cached to world shift vectors or recalculating them each time

#define CACHE_WORLD_COORDINATES

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using SharedBase.Archive;
using Systems;
using Vector2 = Godot.Vector2;
using Vector3 = Godot.Vector3;
using Vector4 = System.Numerics.Vector4;

#if CACHE_WORLD_COORDINATES
using System.Collections.Frozen;
#endif

/// <summary>
///   A single compound cloud plane that handles fluid simulation for 4 compound types at a single grid square location
///   (can be repositioned as the player moves)
/// </summary>
public partial class CompoundCloudPlane : MeshInstance3D, ISaveLoadedTracked, IArchivable
{
    public const ushort SERIALIZATION_VERSION = 3;

    /// <summary>
    ///   The current densities of compounds. This uses custom writing, so this is ignored.
    /// </summary>
    /// <remarks>
    ///   <para>
    ///     Because this is such a high-priority system, this uses a bit more happily null suppressing than elsewhere
    ///   </para>
    /// </remarks>
    public Vector4[] Density = null!;

    public Vector4[] OldDensity = null!;

    public Compound[] Compounds = null!;

    // At the default resolution each pixel of advection moves a cloud two world units.
    internal const float ReferenceDrift = 2 * VISCOSITY * ADVECTION_TIME_SCALE;

    private const float ADVECTION_TIME_SCALE = 100.0f;

    // TODO: give each cloud (compound type) a viscosity value in the JSON file and use it instead.
    private const float VISCOSITY = 0.0525f;

    // Retain dilute plume edges between simulation steps, down to 1.25e-8 bag units per grid square.
    private const float MINIMUM_DENSITY = 0.001f;

    // Allow time for growth to free up storage while the cell feeds.
    private const float CORPSE_CLOUD_LIFETIME = 90;

    // Tiny residuals can still be absorbed, but shouldn't attract or shelter cells.
    private const float MINIMUM_SPILL_DENSITY = 0.01f / Constants.ABSORPTION_RATIO;

    // Only squares with a fresh spill need bookkeeping. Density remains the single edible stock.
    private readonly Dictionary<int, CorpseSpill> corpseSpills = new();

    private readonly StringName brightnessParameterName = new("BrightnessMultiplier");
    private readonly StringName uvOffsetParameterName = new("UVOffset");

#if CACHE_WORLD_COORDINATES
    /// <summary>
    ///   Precalculated cache of world shift vectors. This dictionary contains 81 values.
    ///   And is filled in _Ready once the cloud size is known.
    /// </summary>
    /// <remarks>
    ///   <para>
    ///     This could be reimplemented as a 256-element flat array, but that actually loses in most tests to the
    ///     frozen dictionary and only in very specific optimizer scenarios it wins. See:
    ///     https://forum.revolutionarygamesstudio.com/t/improving-cloud-performance-with-caching/1232/4
    ///   </para>
    /// </remarks>
    private FrozenDictionary<int, Vector2> cachedWorldShiftVectors = null!;
#endif

    private CompoundDefinition?[] compoundDefinitions = null!;

    private Image? image;
    private ImageTexture texture = null!;
    private FluidCurrentsSystem? fluidSystem;

    private Vector4 decayRates;
    private int particulateChannel = -1;

    private byte[] tempBuffer = null!;

    /// <summary>
    ///   Which square plane player is in
    /// </summary>
    private Vector2I playersPosition = new(0, 0);

    /// <summary>
    ///   To allow multithreaded operations, a cached world position is needed
    /// </summary>
    private Vector2 cachedWorldPosition;

    public int CloudResolution { get; private set; }

    public int PlaneSize { get; private set; }

    public bool IsLoadedFromSave { get; set; }

    public ushort CurrentArchiveVersion => SERIALIZATION_VERSION;
    public ArchiveObjectType ArchiveObjectType => (ArchiveObjectType)ThriveArchiveObjectType.CompoundCloudPlane;
    public bool CanBeReferencedInArchive => false;

    public static void WriteToArchive(ISArchiveWriter writer, ArchiveObjectType type, object obj)
    {
        if (type != (ArchiveObjectType)ThriveArchiveObjectType.CompoundCloudPlane)
            throw new NotSupportedException();

        writer.WriteObject((CompoundCloudPlane)obj);
    }

    public static CompoundCloudPlane ReadFromArchive(ISArchiveReader reader, ushort version, int referenceId)
    {
        if (version is > SERIALIZATION_VERSION or <= 0)
            throw new InvalidArchiveVersionException(version, SERIALIZATION_VERSION);

        var scene = GD.Load<PackedScene>("res://src/microbe_stage/CompoundCloudPlane.tscn");

        var instance = scene.Instantiate<CompoundCloudPlane>();

        instance.Compounds = reader.ReadObject<Compound[]>();
        instance.playersPosition = reader.ReadVector2I();
        if (version <= 1)
        {
            var oldPosition = reader.ReadVector3();
            instance.cachedWorldPosition = new Vector2(oldPosition.X, oldPosition.Z);
        }
        else
        {
            instance.cachedWorldPosition = reader.ReadVector2();
        }

        instance.CloudResolution = reader.ReadInt32();
        instance.PlaneSize = reader.ReadInt32();
        instance.Position = reader.ReadVector3();

        // Then the density data
        var buffer = new byte[instance.PlaneSize * 4 * 4];

        int dimensions = instance.PlaneSize;

        var target = new Vector4[dimensions * dimensions];

        for (int x = 0; x < dimensions; ++x)
        {
            // Read this line's buffer
            reader.ReadBytes(buffer.AsSpan());
            int bufferReadOffset = 0;

            for (int y = 0; y < dimensions; ++y)
            {
                // Then reconstruct each data item
                var vector4 = default(Vector4);

                var data = buffer[bufferReadOffset++] | (uint)buffer[bufferReadOffset++] << 8 |
                    (uint)buffer[bufferReadOffset++] << 16 | (uint)buffer[bufferReadOffset++] << 24;
                vector4.X = BitConverter.UInt32BitsToSingle(data);

                data = buffer[bufferReadOffset++] | (uint)buffer[bufferReadOffset++] << 8 |
                    (uint)buffer[bufferReadOffset++] << 16 | (uint)buffer[bufferReadOffset++] << 24;
                vector4.Y = BitConverter.UInt32BitsToSingle(data);

                data = buffer[bufferReadOffset++] | (uint)buffer[bufferReadOffset++] << 8 |
                    (uint)buffer[bufferReadOffset++] << 16 | (uint)buffer[bufferReadOffset++] << 24;
                vector4.Z = BitConverter.UInt32BitsToSingle(data);

                data = buffer[bufferReadOffset++] | (uint)buffer[bufferReadOffset++] << 8 |
                    (uint)buffer[bufferReadOffset++] << 16 | (uint)buffer[bufferReadOffset++] << 24;
                vector4.W = BitConverter.UInt32BitsToSingle(data);

                target[x + y * dimensions] = vector4;
            }

            if (bufferReadOffset != buffer.Length)
                throw new Exception("Buffer read offset did not reach the end of the buffer");
        }

        instance.Density = target;

        if (version >= 3)
        {
            int count = reader.ReadInt32();
            for (int i = 0; i < count; ++i)
            {
                int index = reader.ReadInt32();
                instance.corpseSpills.Add(index, new CorpseSpill(reader.ReadVector3())
                {
                    Remaining = reader.ReadFloat(),
                    Bound = new Vector4(reader.ReadFloat(), reader.ReadFloat(), reader.ReadFloat(), reader.ReadFloat()),
                });
            }
        }

        instance.IsLoadedFromSave = true;

        return instance;
    }

    public void WriteToArchive(ISArchiveWriter writer)
    {
        writer.WriteObject(Compounds);
        writer.Write(playersPosition);
        writer.Write(cachedWorldPosition);
        writer.Write(CloudResolution);
        writer.Write(PlaneSize);
        writer.Write(Position);

        var localDensity = Density;

        if (Math.Abs(Math.Sqrt(localDensity.Length) - (int)Math.Round(Math.Sqrt(localDensity.Length))) > 0.001f)
            throw new Exception("Cloud plane densities size is not a perfect square");

        int dimensions = (int)Math.Sqrt(localDensity.Length);

        if (dimensions != PlaneSize)
            throw new Exception("Cloud plane size invariants have changed");

        // To avoid blowing the stack, we need to allocate temporary buffer memory here so that we can write all the
        // density data in large chunks. We could maybe precompress the data here, but saves are stored in a compressed
        // container anyway, so for now that is skipped.

        // Each Vector4 is 4 floats, so 4 x 4 bytes
        var buffer = new byte[dimensions * 4 * 4];

        // TODO: it might be interesting to compare the performance if each individual float was written separately to
        // the archive whether that is faster than bulk preparing everything.
        for (int x = 0; x < dimensions; ++x)
        {
            int bufferOffset = 0;

            // Convert data into the buffer
            for (int y = 0; y < dimensions; ++y)
            {
                var vector4 = localDensity[x + y * dimensions];

                var data = BitConverter.SingleToUInt32Bits(vector4.X);

                buffer[bufferOffset++] = (byte)data;
                buffer[bufferOffset++] = (byte)(data >> 8);
                buffer[bufferOffset++] = (byte)(data >> 16);
                buffer[bufferOffset++] = (byte)(data >> 24);

                data = BitConverter.SingleToUInt32Bits(vector4.Y);

                buffer[bufferOffset++] = (byte)data;
                buffer[bufferOffset++] = (byte)(data >> 8);
                buffer[bufferOffset++] = (byte)(data >> 16);
                buffer[bufferOffset++] = (byte)(data >> 24);

                data = BitConverter.SingleToUInt32Bits(vector4.Z);

                buffer[bufferOffset++] = (byte)data;
                buffer[bufferOffset++] = (byte)(data >> 8);
                buffer[bufferOffset++] = (byte)(data >> 16);
                buffer[bufferOffset++] = (byte)(data >> 24);

                data = BitConverter.SingleToUInt32Bits(vector4.W);

                buffer[bufferOffset++] = (byte)data;
                buffer[bufferOffset++] = (byte)(data >> 8);
                buffer[bufferOffset++] = (byte)(data >> 16);
                buffer[bufferOffset++] = (byte)(data >> 24);
            }

            if (bufferOffset != buffer.Length)
                throw new Exception("Buffer offset did not reach the end of the buffer");

            // Then write the entire buffer
            writer.Write(buffer);
        }

        writer.Write(corpseSpills.Count);
        foreach (var (index, spill) in corpseSpills)
        {
            writer.Write(index);
            writer.Write(spill.Centre);
            writer.Write(spill.Remaining);
            for (int channel = 0; channel < Constants.CLOUDS_IN_ONE; ++channel)
                writer.Write(spill.Bound[channel]);
        }
    }

    // Called when the node enters the scene tree for the first time.
    public override void _Ready()
    {
        if (Marshal.SizeOf<float>() * 4 != Marshal.SizeOf<Vector4>())
            throw new InvalidCastException("The assumption that Vector4 is 4 floats is not valid in this context.");

        if (!IsLoadedFromSave)
        {
            PlaneSize = Settings.Instance.CloudSimulationWidth;
            CloudResolution = Settings.Instance.CloudResolution;
            CreateDensityTexture();

            Density = new Vector4[PlaneSize * PlaneSize];
            OldDensity = new Vector4[PlaneSize * PlaneSize];
            ClearContents();
        }
        else
        {
            // Recreate the texture if the size changes
            // TODO: could resample the density data here to allow changing the cloud resolution or size
            // without starting a new save
            CreateDensityTexture();

            OldDensity = new Vector4[PlaneSize * PlaneSize];
            SetMaterialUVForPosition();
        }

#if CACHE_WORLD_COORDINATES
        cachedWorldShiftVectors = PrecalculateWorldShiftVectors();
#endif
    }

    /// <summary>
    ///   Initializes this cloud. cloud2 onwards can be <see cref="Compound.Invalid"/>
    /// </summary>
    public void Init(FluidCurrentsSystem turbulenceSource, int renderPriority, Compound cloud1, Compound cloud2,
        Compound cloud3, Compound cloud4)
    {
        if (cloud1 == Compound.Invalid)
            throw new ArgumentException("First cloud type must be a valid compound");

        fluidSystem = turbulenceSource;

        // This is defined with the full syntax to ensure this size ends up always at 4
        Compounds = new Compound[Constants.CLOUDS_IN_ONE] { cloud1, cloud2, cloud3, cloud4 };

        var simulationParameters = SimulationParameters.Instance;

        CompoundDefinition cloud1Definition = simulationParameters.GetCompoundDefinition(cloud1);
        CompoundDefinition? cloud2Definition = null;
        CompoundDefinition? cloud3Definition = null;
        CompoundDefinition? cloud4Definition = null;

        if (cloud2 != Compound.Invalid)
            cloud2Definition = simulationParameters.GetCompoundDefinition(cloud2);

        if (cloud3 != Compound.Invalid)
            cloud3Definition = simulationParameters.GetCompoundDefinition(cloud3);

        if (cloud4 != Compound.Invalid)
            cloud4Definition = simulationParameters.GetCompoundDefinition(cloud4);

        compoundDefinitions = [cloud1Definition, cloud2Definition, cloud3Definition, cloud4Definition];

        decayRates = new Vector4(cloud1Definition.DecayRate, cloud2Definition?.DecayRate ?? 1.0f,
            cloud3Definition?.DecayRate ?? 1.0f, cloud4Definition?.DecayRate ?? 1.0f);

        // Setup colours
        var material = (ShaderMaterial)MaterialOverride;

        material.SetShaderParameter("colour1", cloud1Definition.Colour);
        material.SetShaderParameter("mucilageChannel", Array.IndexOf(Compounds, Compound.Mucilage));
        material.SetShaderParameter("sulfideChannel", Array.IndexOf(Compounds, Compound.Hydrogensulfide));
        material.SetShaderParameter("organicChannel", Array.IndexOf(Compounds, Compound.DissolvedOrganicMatter));
        particulateChannel = Array.IndexOf(Compounds, Compound.ParticulateOrganicMatter);
        material.SetShaderParameter("particulateChannel", particulateChannel);

        var blank = new Color(0, 0, 0, 0);

        material.SetShaderParameter("colour2", cloud2Definition?.Colour ?? blank);
        material.SetShaderParameter("colour3", cloud3Definition?.Colour ?? blank);
        material.SetShaderParameter("colour4", cloud4Definition?.Colour ?? blank);

        // CompoundCloudPlanes need different render priorities to avoid the flickering effect
        // Which result from intersecting meshes.
        material.RenderPriority = renderPriority;
    }

    public void UpdatePosition(Vector2I newPosition)
    {
        cachedWorldPosition = new Vector2(Position.X, Position.Z);

        int newX = newPosition.X.PositiveModulo(Constants.CLOUD_PLANE_SQUARES_PER_SIDE);
        int newY = newPosition.Y.PositiveModulo(Constants.CLOUD_PLANE_SQUARES_PER_SIDE);

        if (newX == (playersPosition.X + 1) % Constants.CLOUD_PLANE_SQUARES_PER_SIDE)
        {
            PartialClearDensity(playersPosition.X * PlaneSize / Constants.CLOUD_PLANE_SQUARES_PER_SIDE, 0,
                PlaneSize / Constants.CLOUD_PLANE_SQUARES_PER_SIDE, PlaneSize);
        }
        else if (newX == (playersPosition.X + Constants.CLOUD_PLANE_SQUARES_PER_SIDE - 1)
                 % Constants.CLOUD_PLANE_SQUARES_PER_SIDE)
        {
            PartialClearDensity(((playersPosition.X + Constants.CLOUD_PLANE_SQUARES_PER_SIDE - 1)
                    % Constants.CLOUD_PLANE_SQUARES_PER_SIDE) * PlaneSize / Constants.CLOUD_PLANE_SQUARES_PER_SIDE,
                0, PlaneSize / Constants.CLOUD_PLANE_SQUARES_PER_SIDE, PlaneSize);
        }

        if (newY == (playersPosition.Y + 1) % Constants.CLOUD_PLANE_SQUARES_PER_SIDE)
        {
            PartialClearDensity(0, playersPosition.Y * PlaneSize / Constants.CLOUD_PLANE_SQUARES_PER_SIDE,
                PlaneSize, PlaneSize / Constants.CLOUD_PLANE_SQUARES_PER_SIDE);
        }
        else if (newY == (playersPosition.Y + Constants.CLOUD_PLANE_SQUARES_PER_SIDE - 1) %
                 Constants.CLOUD_PLANE_SQUARES_PER_SIDE)
        {
            PartialClearDensity(0, ((playersPosition.Y + Constants.CLOUD_PLANE_SQUARES_PER_SIDE - 1)
                    % Constants.CLOUD_PLANE_SQUARES_PER_SIDE) * PlaneSize / Constants.CLOUD_PLANE_SQUARES_PER_SIDE,
                PlaneSize, PlaneSize / Constants.CLOUD_PLANE_SQUARES_PER_SIDE);
        }

        playersPosition = new Vector2I(newX, newY);

        foreach (var (index, spill) in corpseSpills)
        {
            if (!ContainsPositionWithRadius(spill.Centre, 0))
                corpseSpills.Remove(index);
        }

        // This accommodates the texture of the cloud to the new position of the plane.
        SetMaterialUVForPosition();
    }

    /// <summary>
    ///   Updates the edge concentrations of this cloud before the rest of the cloud.
    ///   This is not run in parallel.
    /// </summary>
    public void DiffuseEdges(float deltaTime)
    {
        deltaTime *= 100.0f;

        int edgeWidth = Constants.CLOUD_PLANE_EDGE_WIDTH;
        int halfEdgeWidth = edgeWidth / 2;
        int planeChunkSize = PlaneSize / Constants.CLOUD_PLANE_SQUARES_PER_SIDE;

        // Vertical edge columns
        PartialDiffuseScalar(0, 0, halfEdgeWidth, PlaneSize, deltaTime);
        PartialDiffuseScalar(1 * planeChunkSize - halfEdgeWidth, 0, edgeWidth, PlaneSize, deltaTime);
        PartialDiffuseScalar(2 * planeChunkSize - halfEdgeWidth, 0, edgeWidth, PlaneSize, deltaTime);
        PartialDiffuseScalar(3 * planeChunkSize - halfEdgeWidth, 0, halfEdgeWidth, PlaneSize, deltaTime);

        // Horizontal edge rows
        for (int square = 0; square < Constants.CLOUD_PLANE_SQUARES_PER_SIDE; ++square)
        {
            int x = square * planeChunkSize + halfEdgeWidth;
            int width = planeChunkSize - edgeWidth;

            PartialDiffuseScalar(x, 3 * planeChunkSize - halfEdgeWidth, width, halfEdgeWidth, deltaTime);
            PartialDiffuseScalar(x, 2 * planeChunkSize - halfEdgeWidth, width, edgeWidth, deltaTime);
            PartialDiffuseScalar(x, 1 * planeChunkSize - halfEdgeWidth, width, edgeWidth, deltaTime);
            PartialDiffuseScalar(x, 0, width, halfEdgeWidth, deltaTime);
        }
    }

    /// <summary>
    ///   Updates the cloud in parallel.
    /// </summary>
    public void QueueDiffuseCloud(float deltaTime, List<Task> queue)
    {
        deltaTime *= 100.0f;
        int planeChunkSize = PlaneSize / Constants.CLOUD_PLANE_SQUARES_PER_SIDE;

        for (int i = 0; i < Constants.CLOUD_PLANE_SQUARES_PER_SIDE; ++i)
        {
            int x0 = i * planeChunkSize;

            for (int j = 0; j < Constants.CLOUD_PLANE_SQUARES_PER_SIDE; ++j)
            {
                int y0 = j * planeChunkSize;
                queue.Add(new Task(() => PartialDiffuse(x0, y0, planeChunkSize, deltaTime)));
            }
        }
    }

    /// <summary>
    ///   Updates the cloud in parallel.
    /// </summary>
    public void QueueAdvectCloud(float deltaTime, List<Task> queue)
    {
        deltaTime *= ADVECTION_TIME_SCALE;

        int slices = Constants.CLOUD_PLANE_SQUARES_PER_SIDE * Constants.CLOUD_PLANE_SQUARES_PER_SIDE;

        for (int slice = 0; slice < slices; ++slice)
        {
            int atSlice = slice;

            // TODO: fix task allocations
            var task = new Task(() => PartialAdvect(atSlice, slices, deltaTime));
            queue.Add(task);
        }
    }

    public void UpdateTexture()
    {
        int width = image!.GetWidth();
        int height = image.GetHeight();
        int size = width * height * 4;

        image!.SetData(width, height, false, image.GetFormat(), tempBuffer.AsSpan(0, size));
        texture.Update(image);
    }

    public bool HandlesCompound(Compound compound)
    {
        foreach (var c in Compounds)
        {
            if (c == compound)
                return true;
        }

        return false;
    }

    /// <summary>
    ///   Interlocked add-variant that is thread safe
    /// </summary>
    public void AddCloudInterlocked(Compound compound, int x, int y, float density)
    {
        var compoundIndex = GetCompoundIndex(compound);

        float seenCurrentAmount;
        float newValue;

        // Exact comparisons used to know when the atomic operation really succeeded
        // ReSharper disable CompareOfFloatsByEqualityOperator
        switch (compoundIndex)
        {
            case 0:
            {
                do
                {
                    seenCurrentAmount = Density[x + y * PlaneSize].X;
                    newValue = seenCurrentAmount + density;
                }
                while (Interlocked.CompareExchange(ref Density[x + y * PlaneSize].X, newValue,
                           seenCurrentAmount) != seenCurrentAmount);

                break;
            }

            case 1:
            {
                do
                {
                    seenCurrentAmount = Density[x + y * PlaneSize].Y;
                    newValue = seenCurrentAmount + density;
                }
                while (Interlocked.CompareExchange(ref Density[x + y * PlaneSize].Y, newValue,
                           seenCurrentAmount) != seenCurrentAmount);

                break;
            }

            case 2:
            {
                do
                {
                    seenCurrentAmount = Density[x + y * PlaneSize].Z;
                    newValue = seenCurrentAmount + density;
                }
                while (Interlocked.CompareExchange(ref Density[x + y * PlaneSize].Z, newValue,
                           seenCurrentAmount) != seenCurrentAmount);

                break;
            }

            case 3:
            {
                do
                {
                    seenCurrentAmount = Density[x + y * PlaneSize].W;
                    newValue = seenCurrentAmount + density;
                }
                while (Interlocked.CompareExchange(ref Density[x + y * PlaneSize].W, newValue,
                           seenCurrentAmount) != seenCurrentAmount);

                break;
            }

            default:
                throw new ArgumentException("This cloud doesn't handle the given compound type");
        }

        // ReSharper restore CompareOfFloatsByEqualityOperator
    }

    /// <summary>
    ///   Add-cloud variant that ignores unhandled compound types
    /// </summary>
    /// <returns>True if added, false if this didn't handle the given type</returns>
    public bool AddCloudInterlockedIfHandlesType(Compound compound, int x, int y, float density)
    {
        var compoundIndex = GetCompoundIndex(compound);

        float seenCurrentAmount;
        float newValue;

        // Exact comparisons used to know when the atomic operation really succeeded
        // ReSharper disable CompareOfFloatsByEqualityOperator
        switch (compoundIndex)
        {
            case 0:
            {
                do
                {
                    seenCurrentAmount = Density[x + y * PlaneSize].X;
                    newValue = seenCurrentAmount + density;
                }
                while (Interlocked.CompareExchange(ref Density[x + y * PlaneSize].X, newValue,
                           seenCurrentAmount) != seenCurrentAmount);

                return true;
            }

            case 1:
            {
                do
                {
                    seenCurrentAmount = Density[x + y * PlaneSize].Y;
                    newValue = seenCurrentAmount + density;
                }
                while (Interlocked.CompareExchange(ref Density[x + y * PlaneSize].Y, newValue,
                           seenCurrentAmount) != seenCurrentAmount);

                return true;
            }

            case 2:
            {
                do
                {
                    seenCurrentAmount = Density[x + y * PlaneSize].Z;
                    newValue = seenCurrentAmount + density;
                }
                while (Interlocked.CompareExchange(ref Density[x + y * PlaneSize].Z, newValue,
                           seenCurrentAmount) != seenCurrentAmount);

                return true;
            }

            case 3:
            {
                do
                {
                    seenCurrentAmount = Density[x + y * PlaneSize].W;
                    newValue = seenCurrentAmount + density;
                }
                while (Interlocked.CompareExchange(ref Density[x + y * PlaneSize].W, newValue,
                           seenCurrentAmount) != seenCurrentAmount);

                return true;
            }

            default:
                return false;
        }

        // ReSharper restore CompareOfFloatsByEqualityOperator
    }

    /// <summary>
    ///   Takes some amount of compound, in cloud local coordinates.
    /// </summary>
    /// <returns>The amount of compound taken</returns>
    public float TakeCompound(Compound compound, int x, int y, float fraction = 1.0f)
    {
        float amountInCloud = HackyAddress(ref Density[x + y * PlaneSize], GetCompoundIndex(compound));
        var amountToGive = amountInCloud * fraction;

        if (amountInCloud - amountToGive < 0.1f)
        {
            // Taking basically everything in the cloud
            Density[x + y * PlaneSize] += CalculateCloudToAdd(compound, -amountInCloud);
        }
        else
        {
            Density[x + y * PlaneSize] += CalculateCloudToAdd(compound, -amountToGive);
        }

        return amountToGive;
    }

    /// <summary>
    ///   Multithreading safe TakeCompound variant
    /// </summary>
    /// <returns>
    ///   True if the interlocked exchange succeeded, false if the <see cref="seenCurrentAmount"/> needs to be re-read
    ///   and this re-attempted
    /// </returns>
    public bool TakeCompoundInterlocked(int compoundIndex, int x, int y, float fraction, float seenCurrentAmount,
        out float taken)
    {
        // Preserve the uncollected tail of dilute clouds. Credit only a representable withdrawal.
        float newValue = seenCurrentAmount - seenCurrentAmount * fraction;
        taken = seenCurrentAmount - newValue;

        // Exact comparisons used to know when the atomic operation really succeeded
        // ReSharper disable CompareOfFloatsByEqualityOperator
        switch (compoundIndex)
        {
            case 0:
                return Interlocked.CompareExchange(ref Density[x + y * PlaneSize].X, newValue,
                    seenCurrentAmount) == seenCurrentAmount;
            case 1:
                return Interlocked.CompareExchange(ref Density[x + y * PlaneSize].Y, newValue,
                    seenCurrentAmount) == seenCurrentAmount;
            case 2:
                return Interlocked.CompareExchange(ref Density[x + y * PlaneSize].Z, newValue,
                    seenCurrentAmount) == seenCurrentAmount;
            case 3:
                return Interlocked.CompareExchange(ref Density[x + y * PlaneSize].W, newValue,
                    seenCurrentAmount) == seenCurrentAmount;
            default:
                throw new ArgumentException("Compound index out of range");
        }

        // ReSharper restore CompareOfFloatsByEqualityOperator
    }

    /// <summary>
    ///   Calculates how much TakeCompound would take without actually taking the amount
    /// </summary>
    /// <returns>The amount available for taking</returns>
    public float AmountAvailable(Compound compound, int x, int y, float fraction = 1.0f)
    {
        float amountInCloud = HackyAddress(ref Density[x + y * PlaneSize], GetCompoundIndex(compound));
        float amountToGive = amountInCloud * fraction;
        return amountToGive;
    }

    /// <summary>
    ///   Returns all the compounds that are available at point
    /// </summary>
    public void GetCompoundsAt(int x, int y, Dictionary<Compound, float> result, bool onlyAbsorbable)
    {
        for (int i = 0; i < Constants.CLOUDS_IN_ONE; ++i)
        {
            var compound = Compounds[i];
            if (compound == Compound.Invalid)
                break;

            if (onlyAbsorbable && !compoundDefinitions[i]!.IsAbsorbable)
                continue;

            float amount = HackyAddress(ref Density[x + y * PlaneSize], i);
            if (amount > 0)
                result[compound] = amount;
        }
    }

    /// <summary>
    ///   Checks if the position is in this cloud, also returns relative coordinates
    /// </summary>
    public bool ContainsPosition(Vector3 worldPosition, out int x, out int y)
    {
        ConvertToCloudLocal(worldPosition, out x, out y);
        return x >= 0 && y >= 0 && x < PlaneSize && y < PlaneSize;
    }

    /// <summary>
    ///   Returns true if position with radius around it contains any
    ///   points that are within this cloud.
    /// </summary>
    public bool ContainsPositionWithRadius(Vector3 worldPosition,
        float radius)
    {
        if (worldPosition.X + radius < cachedWorldPosition.X - Constants.CLOUD_SIZE ||
            worldPosition.X - radius >= cachedWorldPosition.X + Constants.CLOUD_SIZE ||
            worldPosition.Z + radius < cachedWorldPosition.Y - Constants.CLOUD_SIZE ||
            worldPosition.Z - radius >= cachedWorldPosition.Y + Constants.CLOUD_SIZE)
        {
            return false;
        }

        return true;
    }

    /// <summary>
    ///   Converts world coordinate to cloud-relative (top left) coordinates
    /// </summary>
    public void ConvertToCloudLocal(Vector3 worldPosition, out int x, out int y)
    {
        var topLeftRelative = new Vector2(worldPosition.X, worldPosition.Z) - cachedWorldPosition;

        // Floor is used here because otherwise the last coordinate is wrong
        x = ((int)Math.Floor((topLeftRelative.X + Constants.CLOUD_SIZE) / CloudResolution)
            + playersPosition.X * PlaneSize / Constants.CLOUD_PLANE_SQUARES_PER_SIDE) % PlaneSize;
        y = ((int)Math.Floor((topLeftRelative.Y + Constants.CLOUD_SIZE) / CloudResolution)
            + playersPosition.Y * PlaneSize / Constants.CLOUD_PLANE_SQUARES_PER_SIDE) % PlaneSize;
    }

    /// <summary>
    ///   Converts cloud local coordinates to world coordinates
    /// </summary>
    public Vector3 ConvertToWorld(int cloudX, int cloudY)
    {
        // Integer calculations are intentional here
        // ReSharper disable PossibleLossOfFraction
        return new Vector3(cloudX * CloudResolution +
            ((4 - playersPosition.X) % 3 - 1) * CloudResolution * PlaneSize /
            Constants.CLOUD_PLANE_SQUARES_PER_SIDE -
            Constants.CLOUD_SIZE + cachedWorldPosition.X,
            0,
            cloudY * CloudResolution + ((4 - playersPosition.Y) % 3 - 1) *
            CloudResolution * PlaneSize /
            Constants.CLOUD_PLANE_SQUARES_PER_SIDE -
            Constants.CLOUD_SIZE + cachedWorldPosition.Y);

        // ReSharper restore PossibleLossOfFraction
    }

    /// <summary>
    ///   Apply a geological change to one channel, including the previous state used by the fluid solver.
    /// </summary>
    public void ScaleCompound(Compound compound, float fraction)
    {
        int index = GetCompoundIndex(compound);
        if (index < 0)
            return;

        for (int i = 0; i < Density.Length; ++i)
        {
            Density[i][index] *= fraction;
            OldDensity[i][index] *= fraction;
        }

        foreach (var spill in corpseSpills.Values)
            spill.Bound[index] *= fraction;
    }

    public void ClearContents()
    {
        corpseSpills.Clear();
        Array.Clear(Density, 0, Density.Length);
        Array.Clear(OldDensity, 0, OldDensity.Length);
    }

    public void SetChemicalView(bool enabled)
    {
        var material = (ShaderMaterial)MaterialOverride;
        material.SetShaderParameter("chemicalView", enabled);
    }

    public void SetBrightness(float brightness)
    {
        var material = (ShaderMaterial)MaterialOverride;
        material.SetShaderParameter(brightnessParameterName, brightness);
    }

    public void ClearDensity()
    {
        Array.Clear(Density, 0, Density.Length);
    }

    internal void AddCorpseCloud(Compound compound, float density, Vector3 position, int x, int y)
    {
        int index = x + y * PlaneSize;
        if (!corpseSpills.TryGetValue(index, out var spill))
        {
            // Aim for the centre of the sampled square, even across a scrolling grid seam.
            var centre = ((position / CloudResolution).Floor() + new Vector3(0.5f, 0, 0.5f)) * CloudResolution;
            centre.Y = 0;
            corpseSpills.Add(index, spill = new CorpseSpill(centre));
        }

        int channel = GetCompoundIndex(compound);
        spill.Remaining = CORPSE_CLOUD_LIFETIME;
        spill.Bound[channel] = Math.Min(spill.Bound[channel], Density[index][channel]) + density;
        AddCloudInterlocked(compound, x, y, density);
    }

    internal void FindCorpseCloud(Vector3 position, CompoundBag storage, ref float bestDistanceSquared,
        ref Vector3? target)
    {
        foreach (var (index, spill) in corpseSpills)
        {
            float distance = position.DistanceSquaredTo(spill.Centre);
            if (distance >= bestDistanceSquared)
                continue;

            var available = Vector4.Min(spill.Bound, Density[index]);
            for (int i = 0; i < Constants.CLOUDS_IN_ONE; ++i)
            {
                if (available[i] < MINIMUM_SPILL_DENSITY ||
                    compoundDefinitions[i] is not { IsAbsorbable: true } definition || !storage.IsUseful(definition) ||
                    storage.GetFreeSpaceForCompound(definition.ID) < 0.01f)
                {
                    continue;
                }

                bestDistanceSquared = distance;
                target = spill.Centre;
                break;
            }
        }
    }

    // Temporarily set aside only the remaining spill during the fluid step. Everything above
    // this cap diffuses normally, including other sources in the same channel of the same square.
    internal void HoldCorpseClouds(float delta)
    {
        foreach (var (index, spill) in corpseSpills)
        {
            spill.Remaining -= delta;
            spill.Bound = Vector4.Min(spill.Bound, Density[index]);
            if (spill.Remaining <= 0 || spill.Bound == Vector4.Zero)
            {
                corpseSpills.Remove(index);
                continue;
            }

            Density[index] -= spill.Bound;
        }
    }

    internal void RestoreCorpseClouds()
    {
        float scale = 255.0f / MathF.Sqrt(MathF.Sqrt(Constants.CLOUD_MAX_INTENSITY_SHOWN));
        foreach (var (index, spill) in corpseSpills)
        {
            Density[index] += spill.Bound;

            // PartialAdvect encoded the mobile fraction from OldDensity before moving it.
            var pixel = EncodeCloudDensity(OldDensity[index] + spill.Bound, scale);
            for (int channel = 0; channel < Constants.CLOUDS_IN_ONE; ++channel)
                tempBuffer[index * Constants.CLOUDS_IN_ONE + channel] = (byte)pixel[channel];
        }
    }

    /// <summary>
    ///   Average concentration over the footprint before applying saturation. Each solute has
    ///   one transport limit per cell, independent of the number of overlapping grid squares.
    /// </summary>
    internal bool AbsorbCompounds(Vector3 position, BacterialHydrodynamics.AbsorptionFootprint footprint,
        CompoundBag storage, Dictionary<Compound, float>? totals, float delta, NutrientUptake uptake,
        SulfideSources water)
    {
        ConvertToCloudLocal(position, out int centreX, out int centreY);
        int firstX = Math.Max(0, centreX - footprint.Extent);
        int firstY = Math.Max(0, centreY - footprint.Extent);
        int lastX = Math.Min(PlaneSize - 1, centreX + footprint.Extent);
        int lastY = Math.Min(PlaneSize - 1, centreY + footprint.Extent);
        var amounts = Vector4.Zero;
        bool inSpill = false;
        float weights = 0;
        for (int y = firstY; y <= lastY; ++y)
        {
            for (int x = firstX; x <= lastX; ++x)
            {
                float weight = footprint.Weight(x - centreX, y - centreY);
                int index = x + y * PlaneSize;
                var density = Density[index];
                amounts += density * weight;
                weights += weight;
                if (!inSpill && corpseSpills.Count > 0 && weight > 0 && corpseSpills.TryGetValue(index, out var spill))
                {
                    var held = Vector4.Min(density, spill.Bound);
                    inSpill = held.LengthSquared() >= MINIMUM_SPILL_DENSITY * MINIMUM_SPILL_DENSITY;
                }
            }
        }

        if (weights <= 0)
            return false;

        double volume = weights * CloudResolution * CloudResolution * MicrobeSpawner.MicrolitresPerArea;
        for (int i = 0; i < Constants.CLOUDS_IN_ONE; ++i)
        {
            var definition = compoundDefinitions[i];
            if (definition == null || !definition.IsAbsorbable)
                continue;

            var compound = definition.ID;
            float space = storage.GetFreeSpaceForCompound(compound);
            if (space <= 0)
                continue;

            double excess = definition.Physical.ToAttomoles(amounts[i] * Constants.ABSORPTION_RATIO) / (1e6 * volume);
            float request;
            float taken = 0;
            if (storage.IsUseful(definition))
            {
                taken = water.TakeBackground(position, definition, uptake, excess, delta, space, storage, out request);
            }
            else
            {
                // Exposure to hazardous sulfide is confined to clouds in cells that cannot use it.
                request = Math.Min(space, (float)(uptake.For(definition).Rate(excess) * delta));
            }

            if (request > 0 && amounts[i] > 0)
            {
                float collected = Collect(i, request / Constants.ABSORPTION_RATIO) * Constants.ABSORPTION_RATIO;
                taken += storage.AddCompound(compound, collected, false, "FLOW_ABSORPTION");
            }

            if (totals != null && taken > 0)
                totals[compound] = totals.GetValueOrDefault(compound) + taken;
        }

        return inSpill;

        // Split the demand across the sampled material. A competing cell can reduce the
        // available amount between passes, so retry atomic withdrawals against the current stock.
        float Collect(int channel, float requested)
        {
            float fraction = requested / amounts[channel];
            float collected = 0;
            for (int y = firstY; y <= lastY; ++y)
            {
                for (int x = firstX; x <= lastX; ++x)
                {
                    float share = Math.Min(1, fraction * footprint.Weight(x - centreX, y - centreY));
                    if (share <= 0)
                        continue;

                    while (true)
                    {
                        float available = Density[x + y * PlaneSize][channel];
                        if (available <= 0)
                            break;

                        float limit = Math.Min(share, (requested - collected) / available);
                        if (TakeCompoundInterlocked(channel, x, y, limit, available, out float removed))
                        {
                            collected += removed;
                            if (collected >= requested)
                                return collected;

                            break;
                        }
                    }
                }
            }

            return collected;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (image != null)
            {
                brightnessParameterName.Dispose();
                uvOffsetParameterName.Dispose();
                image.Dispose();
                texture.Dispose();
            }
        }

        base.Dispose(disposing);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int GetWorldShiftKey(int xSquare, int ySquare, int playerX, int playerY)
    {
        // Each value is in the 0-2 range, so two bits per value is enough to avoid collisions.
        return xSquare | ySquare << 2 | playerX << 4 | playerY << 6;
    }

    /// <summary>
    ///   Calculates the multipliers for the old density to move to new locations
    /// </summary>
    /// <remarks>
    ///   <para>
    ///     The name might not be super accurate as I just picked something to reduce code duplication
    ///   </para>
    /// </remarks>
    private static void CalculateMovementFactors(float dx, float dy, out int floorX, out int ceilX, out int floorY,
        out int ceilY, out float weightRight, out float weightLeft, out float weightBottom, out float weightTop)
    {
        floorX = (int)Math.Floor(dx);
        ceilX = floorX + 1;
        floorY = (int)Math.Floor(dy);
        ceilY = floorY + 1;

        weightRight = dx - floorX;
        weightLeft = 1.0f - weightRight;
        weightBottom = dy - floorY;
        weightTop = 1.0f - weightBottom;
    }

    // Compress only the display copy. Two square roots retain detail from dilute trails to
    // fresh deposits in one byte per channel. The simulation continues to use raw densities.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector4 EncodeCloudDensity(Vector4 density, float scale)
    {
        var positive = Vector4.Max(density, Vector4.Zero);
        return Vector4.Min(Vector4.SquareRoot(Vector4.SquareRoot(positive)) * scale, new Vector4(255));
    }

    // Integrate a linear profile over the outgoing fraction. Limiting the half-slope
    // to the smaller one-sided difference keeps both weights positive and leaves
    // extrema and uniform water alone.
    private static float ParticleWeight(float fraction, float before, float center, float after)
    {
        float incomingSlope = center - before;
        float outgoingSlope = after - center;
        if (incomingSlope * outgoingSlope <= 0)
            return fraction;

        float slope = MathF.CopySign(Math.Min(Math.Abs(incomingSlope), Math.Abs(outgoingSlope)), incomingSlope);
        return fraction + fraction * (1 - fraction) * (slope / center);
    }

    private Vector4 CalculateCloudToAdd(Compound compound, float density)
    {
        return new Vector4(Compounds[0] == compound ? density : 0.0f,
            Compounds[1] == compound ? density : 0.0f,
            Compounds[2] == compound ? density : 0.0f,
            Compounds[3] == compound ? density : 0.0f);
    }

    private Vector4 DiffusionAmount(float delta)
    {
        var amount = new Vector4(delta * Constants.CLOUD_DIFFUSION_RATE);

        // Keep suspended aggregates together longer than solutes while they travel with
        // the same current. Scale the random walk by pixel area to keep its world width.
        if (particulateChannel >= 0)
            amount[particulateChannel] *= 0.04f / (CloudResolution * CloudResolution);

        return amount;
    }

    private void PartialDiffuse(int x0, int y0, int size, float delta)
    {
        int halfEdge = Constants.CLOUD_PLANE_EDGE_WIDTH / 2;
        int startX = x0 + halfEdge;
        int endX = x0 + size - halfEdge;
        int startY = y0 + halfEdge;
        int endY = y0 + size - halfEdge;

        int planeSize = PlaneSize;
        var diffusionAmount = DiffusionAmount(delta);
        var neighborWeight = diffusionAmount * 0.25f;
        var centerWeight = Vector4.One - diffusionAmount;

        ReadOnlySpan<Vector4> sourceDensity = Density.AsSpan();
        Span<Vector4> destinationDensity = OldDensity.AsSpan();
        ReadOnlySpan<float> sourceFloats = MemoryMarshal.Cast<Vector4, float>(sourceDensity);
        Span<float> destinationFloats = MemoryMarshal.Cast<Vector4, float>(destinationDensity);

        var centerWeightVector = Vector256.Create(centerWeight.AsVector128(), centerWeight.AsVector128());
        var neighborWeightVector = Vector256.Create(neighborWeight.AsVector128(), neighborWeight.AsVector128());

        ref float sourceReference = ref MemoryMarshal.GetReference(sourceFloats);
        ref float destinationReference = ref MemoryMarshal.GetReference(destinationFloats);

        bool avx2Supported = Avx2.IsSupported;

        for (int y = startY; y < endY; ++y)
        {
            int currentColumnOffset = y * planeSize;
            int previousColumnOffset = (y == 0 ? planeSize - 1 : y - 1) * planeSize;
            int nextColumnOffset = (y == planeSize - 1 ? 0 : y + 1) * planeSize;

            int x = startX;

            if (avx2Supported)
            {
                for (; x <= endX - 2; x += 2)
                {
                    uint offset = (uint)(currentColumnOffset + x) << 2;

                    var center = Vector256.LoadUnsafe(ref sourceReference, offset);
                    var up = Vector256.LoadUnsafe(ref sourceReference, (uint)(previousColumnOffset + x) << 2);
                    var down = Vector256.LoadUnsafe(ref sourceReference, (uint)(nextColumnOffset + x) << 2);

                    var left = Vector256.LoadUnsafe(ref sourceReference, offset - 4);
                    var right = Vector256.LoadUnsafe(ref sourceReference, offset + 4);

                    var neighbors = Avx.Add(Avx.Add(up, down), Avx.Add(left, right));
                    var result = Avx.Add(Avx.Multiply(center, centerWeightVector),
                        Avx.Multiply(neighbors, neighborWeightVector));

                    result.StoreUnsafe(ref destinationReference, offset);
                }
            }

            // Tail fallback
            for (; x < endX; ++x)
            {
                int currentIndex = currentColumnOffset + x;
                destinationDensity[currentIndex] = sourceDensity[currentIndex] * centerWeight +
                    (sourceDensity[currentIndex - 1] + sourceDensity[currentIndex + 1] +
                        sourceDensity[previousColumnOffset + x] + sourceDensity[nextColumnOffset + x]) * neighborWeight;
            }
        }
    }

    /// <summary>
    ///   This is the original implementation of the PartialDiffuse algorithm, which was scalar.
    ///   It has been kept to diffuse edges.
    /// </summary>
    private void PartialDiffuseScalar(int x0, int y0, int width, int height, float deltaTime)
    {
        var diffusionAmount = DiffusionAmount(deltaTime);
        var cellMultiplier = diffusionAmount * 0.25f;
        var neighbourMultiplier = Vector4.One - diffusionAmount;
        int planeSize = PlaneSize;

        var sourceDensity = Density.AsSpan();
        var destinationDensity = OldDensity.AsSpan();

        for (int y = y0; y < y0 + height; ++y)
        {
            int currentRowOffset = y * planeSize;
            int previousRowOffset = (y == 0 ? planeSize - 1 : y - 1) * planeSize;
            int nextRowOffset = (y == planeSize - 1 ? 0 : y + 1) * planeSize;

            for (int x = x0; x < x0 + width; ++x)
            {
                int currentIndex = currentRowOffset + x;
                int prevX = x == 0 ? planeSize - 1 : x - 1;
                int nextX = x == planeSize - 1 ? 0 : x + 1;

                destinationDensity[currentIndex] = sourceDensity[currentIndex] * neighbourMultiplier +
                    (sourceDensity[currentRowOffset + prevX] + sourceDensity[currentRowOffset + nextX] +
                        sourceDensity[previousRowOffset + x] + sourceDensity[nextRowOffset + x]) * cellMultiplier;
            }
        }
    }

    private void AreaDiffuse(int horizontalStart, int horizontalEnd, int verticalStart, int verticalEnd,
        float delta)
    {
        int planeSize = PlaneSize;
        var diffusionAmount = DiffusionAmount(delta);
        var neighborWeight = diffusionAmount * 0.25f;
        var centerWeight = Vector4.One - diffusionAmount;

        var sourceDensity = Density.AsSpan();
        var destinationDensity = OldDensity.AsSpan();

        for (int horizontalIndex = horizontalStart; horizontalIndex < horizontalEnd; ++horizontalIndex)
        {
            int currentRowOffset = horizontalIndex * planeSize;
            int previousRowOffset = (horizontalIndex == 0 ? planeSize - 1 : horizontalIndex - 1) * planeSize;
            int nextRowOffset = (horizontalIndex == planeSize - 1 ? 0 : horizontalIndex + 1) * planeSize;

            int verticalIndex = verticalStart;

            if (verticalIndex == 0 && verticalIndex < verticalEnd)
            {
                int currentIndex = currentRowOffset + 0;
                destinationDensity[currentIndex] = sourceDensity[currentIndex] * centerWeight +
                    (sourceDensity[currentRowOffset + (planeSize - 1)] + sourceDensity[currentRowOffset + 1] +
                        sourceDensity[previousRowOffset] + sourceDensity[nextRowOffset]) * neighborWeight;
                ++verticalIndex;
            }

            int safeLimit = Math.Min(verticalEnd, planeSize - 1);
            for (; verticalIndex < safeLimit; ++verticalIndex)
            {
                int currentIndex = currentRowOffset + verticalIndex;
                destinationDensity[currentIndex] = sourceDensity[currentIndex] * centerWeight +
                    (sourceDensity[currentIndex - 1] + sourceDensity[currentIndex + 1] +
                        sourceDensity[previousRowOffset + verticalIndex] + sourceDensity[nextRowOffset + verticalIndex])
                    * neighborWeight;
            }

            if (verticalIndex == planeSize - 1 && verticalIndex < verticalEnd)
            {
                int currentIndex = currentRowOffset + verticalIndex;
                destinationDensity[currentIndex] = sourceDensity[currentIndex] * centerWeight +
                    (sourceDensity[currentIndex - 1] + sourceDensity[currentRowOffset] +
                        sourceDensity[previousRowOffset + verticalIndex] + sourceDensity[nextRowOffset + verticalIndex])
                    * neighborWeight;
            }
        }
    }

#if CACHE_WORLD_COORDINATES
    private FrozenDictionary<int, Vector2> PrecalculateWorldShiftVectors()
    {
        var shiftCache = new Dictionary<int, Vector2>(81);
        int planeChunkSize = PlaneSize / Constants.CLOUD_PLANE_SQUARES_PER_SIDE;
        int worldShift = planeChunkSize * CloudResolution;

        int[] planeSquares = { 0, 1, 2 };
        int[] playerPositions = { 0, 1, 2 };

        foreach (int xSquare in planeSquares)
        {
            foreach (int ySquare in planeSquares)
            {
                foreach (int playerX in playerPositions)
                {
                    foreach (int playerY in playerPositions)
                    {
                        // When not caching equivalent math is in GetWorldPositionForAdvection
                        int x0 = xSquare * planeChunkSize;
                        int y0 = ySquare * planeChunkSize;
                        int xShift = GetEdgeShift(x0, playerX);
                        int yShift = GetEdgeShift(y0, playerY);

                        var wholePlaneShift = new Vector2(worldShift * ((4 - playerX) % 3 - 1) - Constants.CLOUD_SIZE,
                            worldShift * ((4 - playerY) % 3 - 1) - Constants.CLOUD_SIZE);

                        var edgePlanesShift = new Vector2(xShift * worldShift, yShift * worldShift);

                        int key = GetWorldShiftKey(xSquare, ySquare, playerX, playerY);
                        shiftCache[key] = wholePlaneShift + edgePlanesShift;
                    }
                }
            }
        }

        if (shiftCache.Count != 81)
            throw new Exception("Logic error in PrecalculateWorldShiftVectors");

        return shiftCache.ToFrozenDictionary();
    }
#endif

    private Vector2 GetWorldPositionForAdvection(int x0, int y0)
    {
#if CACHE_WORLD_COORDINATES
        int planeChunkSize = PlaneSize / Constants.CLOUD_PLANE_SQUARES_PER_SIDE;
        var key = GetWorldShiftKey(x0 / planeChunkSize, y0 / planeChunkSize, playersPosition.X, playersPosition.Y);

        // In benchmarks the null ref or direct try get basically both get wins and losses, but the TryGet wins
        // slightly more often, so it is used
        /*ref readonly var cached = ref cachedWorldShiftVectors.GetValueRefOrNullRef(key);
        if (!Unsafe.IsNullRef(in cached))
            return cachedWorldPosition + cached;*/

        if (cachedWorldShiftVectors.TryGetValue(key, out var cached))
            return cachedWorldPosition + cached;

#if DEBUG
        throw new ArgumentException("Position is impossible for cloud world shift lookup");
#else
        return cachedWorldPosition;
#endif
#else
        // Same math as in PrecalculateWorldShiftVectors. This is used when not caching.
        int planeChunkSize = PlaneSize / Constants.CLOUD_PLANE_SQUARES_PER_SIDE;
        int worldShift = planeChunkSize * CloudResolution;
        var playerX = playersPosition.X;
        var playerY = playersPosition.Y;

        int xShift = GetEdgeShift(x0, playerX);
        int yShift = GetEdgeShift(y0, playerY);

        var wholePlaneShift = new Vector2(worldShift * ((4 - playerX) % 3 - 1) - Constants.CLOUD_SIZE,
            worldShift * ((4 - playerY) % 3 - 1) - Constants.CLOUD_SIZE);

        var edgePlanesShift = new Vector2(xShift * worldShift, yShift * worldShift);

        return cachedWorldPosition + wholePlaneShift + edgePlanesShift;
#endif
    }

    private int GetEdgeShift(int coord, int playerPos)
    {
        if (coord == 0 && playerPos == 1)
            return 3;
        if (coord == 2 * PlaneSize / Constants.CLOUD_PLANE_SQUARES_PER_SIDE && playerPos == 2)
            return -3;

        return 0;
    }

    private void PartialAdvect(int slice, int slices, float deltaTime)
    {
        int planeSize = PlaneSize;
        int rowStart = slice * planeSize / slices;
        int rowEnd = (slice + 1) * planeSize / slices;
        int rowCount = rowEnd - rowStart;

        ReadOnlySpan<Vector4> source = OldDensity.AsSpan(rowStart * planeSize, rowCount * planeSize);
        Span<Vector4> destination = Density.AsSpan();
        Span<byte> bufferSpan = tempBuffer.AsSpan(rowStart * planeSize * 4, rowCount * planeSize * 4);

        float resolution = CloudResolution;
        float intensityScale = 255.0f / MathF.Sqrt(MathF.Sqrt(Constants.CLOUD_MAX_INTENSITY_SHOWN));
        int chunkWidth = planeSize / Constants.CLOUD_PLANE_SQUARES_PER_SIDE;

        int sourceIdx = 0;
        int bufferIdx = 0;

        for (int y = 0; y < rowCount; ++y)
        {
            int absoluteY = y + rowStart;

            for (int chunkX = 0; chunkX < Constants.CLOUD_PLANE_SQUARES_PER_SIDE; ++chunkX)
            {
                Vector2 worldPositionBase = GetWorldPositionForAdvection(chunkX * planeSize /
                    Constants.CLOUD_PLANE_SQUARES_PER_SIDE, rowStart);

                int startX = chunkX * chunkWidth;
                int endX = startX + chunkWidth;

                float worldY = worldPositionBase.Y + absoluteY * resolution;

                int x = startX;

                for (; x <= endX - 4; x += 4)
                {
                    var p0 = source[sourceIdx].AsVector128();
                    var p1 = source[sourceIdx + 1].AsVector128();
                    var p2 = source[sourceIdx + 2].AsVector128();
                    var p3 = source[sourceIdx + 3].AsVector128();

                    var sums = Vector128.Create(p0[0] + p0[1] + p0[2] + p0[3],
                        p1[0] + p1[1] + p1[2] + p1[3],
                        p2[0] + p2[1] + p2[2] + p2[3],
                        p3[0] + p3[1] + p3[2] + p3[3]);

                    if (Vector128.LessThanAll(sums, Vector128.Create(MINIMUM_DENSITY)))
                    {
                        Vector128<byte>.Zero.StoreUnsafe(ref bufferSpan[bufferIdx]);

                        sourceIdx += 4;
                        bufferIdx += 16;
                        continue;
                    }

                    for (int i = 0; i < 4; ++i)
                    {
                        Vector4 currentDensity = source[sourceIdx++];

                        var vPixel = EncodeCloudDensity(currentDensity, intensityScale).AsVector128();
                        var vInt = Vector128.ConvertToInt32(vPixel);

                        // These check are JIT compile-time constants, so they are pruned during execution.
                        // This makes branching here de-facto non-existent.
                        Vector128<byte> packed8;
                        if (Sse2.IsSupported)
                        {
                            var packed16 = Sse2.PackSignedSaturate(vInt, vInt);
                            packed8 = Sse2.PackUnsignedSaturate(packed16, packed16).AsByte();
                        }
                        else if (AdvSimd.IsSupported)
                        {
                            var narrow16 = AdvSimd.ExtractNarrowingSaturateLower(vInt);
                            var narrow8 = AdvSimd.ExtractNarrowingSaturateUnsignedLower(narrow16.ToVector128());
                            packed8 = narrow8.ToVector128();
                        }
                        else
                        {
                            packed8 = Vector128.Create((byte)vInt.GetElement(0), (byte)vInt.GetElement(1),
                                (byte)vInt.GetElement(2), (byte)vInt.GetElement(3),
                                0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0).AsByte();
                        }

                        MemoryMarshal.Write(bufferSpan.Slice(bufferIdx, 4),
                            packed8.AsUInt32().ToScalar());

                        bufferIdx += 4;

                        if (currentDensity.X + currentDensity.Y + currentDensity.Z + currentDensity.W < MINIMUM_DENSITY)
                            continue;

                        float worldX = worldPositionBase.X + (x + i) * resolution;
                        ProcessPixelAdvection(currentDensity, x + i, absoluteY, worldX, worldY, deltaTime,
                            destination, planeSize);
                    }
                }

                for (; x < endX; ++x)
                {
                    Vector4 currentDensity = source[sourceIdx++];

                    var pixel = EncodeCloudDensity(currentDensity, intensityScale);
                    bufferSpan[bufferIdx] = (byte)pixel.X;
                    bufferSpan[bufferIdx + 1] = (byte)pixel.Y;
                    bufferSpan[bufferIdx + 2] = (byte)pixel.Z;
                    bufferSpan[bufferIdx + 3] = (byte)pixel.W;
                    bufferIdx += 4;

                    if (currentDensity.X + currentDensity.Y + currentDensity.Z + currentDensity.W < MINIMUM_DENSITY)
                        continue;

                    float worldX = worldPositionBase.X + x * resolution;
                    ProcessPixelAdvection(currentDensity, x, absoluteY, worldX, worldY, deltaTime,
                        destination, planeSize);
                }
            }
        }
    }

    private void ProcessPixelAdvection(Vector4 currentDensity, int absoluteX, int absoluteY, float worldX, float worldY,
        float deltaTime, Span<Vector4> destination, int planeSize)
    {
        Vector2 velocity = fluidSystem!.VelocityAt(new Vector2(worldX, worldY));

        if (MathF.Abs(velocity.X) + MathF.Abs(velocity.Y) < Constants.CURRENT_COMPOUND_CLOUD_ADVECT_THRESHOLD)
            velocity = Vector2.Zero;

        velocity *= VISCOSITY;
        float targetX = absoluteX + deltaTime * velocity.X;
        float targetY = absoluteY + deltaTime * velocity.Y;

        CalculateMovementFactors(targetX, targetY, out int floorX, out int ceilX, out int floorY, out int ceilY,
            out float weightRight, out float weightLeft, out float weightBottom, out float weightTop);

        // Normally the checks here would be fX < 0 || fX >= planeSize
        // By casting the operands to uint here, the first condition (fX < 0) is converted to fX becoming a really large
        // number. This makes the comparison always true (as planeSize is usually much smaller than the max integer)
        // thus saving us a few more instructions during the calculations.
        if ((uint)floorX >= (uint)planeSize)
            floorX = (floorX < 0) ? floorX + planeSize : floorX - planeSize;
        if ((uint)ceilX >= (uint)planeSize)
            ceilX = (ceilX < 0) ? ceilX + planeSize : ceilX - planeSize;
        if ((uint)floorY >= (uint)planeSize)
            floorY = (floorY < 0) ? floorY + planeSize : floorY - planeSize;
        if ((uint)ceilY >= (uint)planeSize)
            ceilY = (ceilY < 0) ? ceilY + planeSize : ceilY - planeSize;

        int floorYRow = floorY * planeSize;
        int ceilYRow = ceilY * planeSize;
        Vector4 decayed = currentDensity * decayRates;

        // Ordinary bilinear transport also mixes a cloud on every fractional move.
        // Reconstruct the POM gradient inside this pixel so its denser side moves
        // more mass. Keep the same current, destination pixels and solute weights.
        int channel = particulateChannel;
        if (channel >= 0 && currentDensity[channel] >= MINIMUM_DENSITY && (weightRight > 0 || weightBottom > 0))
        {
            int index = absoluteX + absoluteY * planeSize;
            int left = absoluteX == 0 ? index + planeSize - 1 : index - 1;
            int right = absoluteX == planeSize - 1 ? index - planeSize + 1 : index + 1;
            int up = absoluteY == 0 ? index + (planeSize - 1) * planeSize : index - planeSize;
            int down = absoluteY == planeSize - 1 ? absoluteX : index + planeSize;
            var horizontal = new Vector4(weightRight);
            var vertical = new Vector4(weightBottom);
            horizontal[channel] = ParticleWeight(weightRight, OldDensity[left][channel], currentDensity[channel],
                OldDensity[right][channel]);
            vertical[channel] = ParticleWeight(weightBottom, OldDensity[up][channel], currentDensity[channel],
                OldDensity[down][channel]);

            var firstColumn = Vector4.One - horizontal;
            var firstRow = Vector4.One - vertical;
            destination[floorX + floorYRow] += decayed * (firstColumn * firstRow);
            destination[floorX + ceilYRow] += decayed * (firstColumn * vertical);
            destination[ceilX + floorYRow] += decayed * (horizontal * firstRow);
            destination[ceilX + ceilYRow] += decayed * (horizontal * vertical);
            return;
        }

        destination[floorX + floorYRow] += decayed * (weightLeft * weightTop);
        destination[floorX + ceilYRow] += decayed * (weightLeft * weightBottom);
        destination[ceilX + floorYRow] += decayed * (weightRight * weightTop);
        destination[ceilX + ceilYRow] += decayed * (weightRight * weightBottom);
    }

    private void PartialClearDensity(int x0, int y0, int width, int height)
    {
        for (int x = x0; x < x0 + width; ++x)
        {
            for (int y = y0; y < y0 + height; ++y)
            {
                Density[x + y * PlaneSize] = Vector4.Zero;
            }
        }
    }

    private float HackyAddress(ref Vector4 vector, int index)
    {
        switch (index)
        {
            case 0:
                return vector.X;
            case 1:
                return vector.Y;
            case 2:
                return vector.Z;
            case 3:
                return vector.W;
        }

        return 0;
    }

    private int GetCompoundIndex(Compound compound)
    {
        for (int i = 0; i < Constants.CLOUDS_IN_ONE; ++i)
        {
            if (Compounds[i] == compound)
                return i;
        }

        return -1;
    }

    private void CreateDensityTexture()
    {
        int requestedSize = PlaneSize * PlaneSize * 4;
        if (tempBuffer == null! || requestedSize > tempBuffer.Length)
        {
            tempBuffer = new byte[requestedSize];
        }

        image = Image.CreateEmpty(PlaneSize, PlaneSize, false, Image.Format.Rgba8);
        texture = ImageTexture.CreateFromImage(image);

        var material = (ShaderMaterial)MaterialOverride;
        material.SetShaderParameter("densities", texture);
    }

    private void SetMaterialUVForPosition()
    {
        var material = (ShaderMaterial)MaterialOverride;

        // No clue how this math ends up with the right UV offsets - hhyyrylainen
        material.SetShaderParameter(uvOffsetParameterName, new Vector2(
            playersPosition.X / (float)Constants.CLOUD_PLANE_SQUARES_PER_SIDE,
            playersPosition.Y / (float)Constants.CLOUD_PLANE_SQUARES_PER_SIDE));
    }

    private sealed class CorpseSpill(Vector3 centre)
    {
        public readonly Vector3 Centre = centre;
        public Vector4 Bound;
        public float Remaining;
    }
}
