using System;
using System.Buffers;
using System.Collections.Generic;
using Godot;

/// <summary>
///   The same horizontal outline can have different heights, including opposite windings of a 3D form.
/// </summary>
public enum MembraneCollisionType
{
    Hull,
    ExtrudedParts,
    RightHelix,
    LeftHelix,
    Cube,
    Torus,
    RightMobius,
    LeftMobius,
}

/// <summary>
///   Final, computed point data for a membrane. This is a separate class from <see cref="Membrane"/> to support
///   caching this. The mesh is only initialized the first time it is accessed from the main thread. See
///   <see cref="MembraneComputationHelpers"/> for easily using this.
/// </summary>
public sealed class MembranePointData : IMembraneDataSource, ICacheableData
{
    private readonly Lazy<(ArrayMesh Mesh, int SurfaceIndex)> finalMesh;

    private readonly Lazy<(ArrayMesh Mesh, int SurfaceIndex)> finalEngulfMesh;

    private ExoenzymeSurface? enzymes;

    private Dictionary<(FlagellarDistribution Layout, bool Front, bool Motor, FlagellarDistribution? Neighbours),
        Transform3D[]>? appendageLayouts;

    private Dictionary<(InjectorUpgrades Layout, FlagellarDistribution? Motors, PilusUpgrades? Pili),
        Transform3D[]>? injectorLayouts;

    private float radius;

    private float height;

    private bool heightCalculated;
    private bool radiusCalculated;
    private bool disposed;

    public MembranePointData(Vector2[] hexPositions, int hexPositionCount, MembraneType type,
        IReadOnlyList<Vector2> verticesToCopy, bool isPreMulticellularStretch = false, bool isBacteria = false,
        MorphologySettings morphology = default)
    {
        HexPositions = hexPositions;
        Type = type;
        IsBacteria = isBacteria;
        HexPositionCount = isBacteria ? 0 : hexPositionCount;
        IsPreMulticellularStretch = isPreMulticellularStretch;
        Morphology = isBacteria ? morphology.Geometry : default;

        // Setup mesh to be generated (on the main thread) only when required
        finalMesh = new Lazy<(ArrayMesh Mesh, int SurfaceIndex)>(() =>
            MembraneShapeGenerator.GetThreadSpecificGenerator().GenerateMesh(this));

        finalEngulfMesh = new Lazy<(ArrayMesh Mesh, int SurfaceIndex)>(() =>
            MembraneShapeGenerator.GetThreadSpecificGenerator().GenerateEngulfMesh(this));

        // Copy the membrane data, this copied array can then be referenced by Membrane instances as long as there
        // might exist a reference to this class instance (that's why it is only released in the finalizer)
        int count = verticesToCopy.Count;
        var copyTarget = ArrayPool<Vector2>.Shared.Rent(count);

        for (int i = 0; i < count; ++i)
        {
            copyTarget[i] = verticesToCopy[i];
        }

        Vertices2D = copyTarget;
        VertexCount = count;

        if (isBacteria)
        {
            // The articulated filament solver assumes a straight spine with a single transverse interval.
            var response = new BacterialHydrodynamics(copyTarget.AsSpan(0, count), !Morphology.IsConcave,
                Morphology.Form == BacterialForm.Filament, Morphology.IsRing);
            if (response.IsDirectional || Morphology.IsBranched || Morphology.IsSpeculative)
                Hydrodynamics = response;
        }

        // Final average point that is used in intercellular matrix generation should be calculated
        // after the membrane is stretched
        if (!IsPreMulticellularStretch)
        {
            AverageVertex = GetAverageVertex(Vertices2D, VertexCount);
        }
    }

    ~MembranePointData()
    {
        Dispose();

        // Now safe to return shared pool data that could have been referenced by a Membrane instance
        ReleaseSharedData();
    }

    /// <summary>
    ///   Pooled positions for all occupied eukaryotic hexes, including every hex of multihex organelles.
    ///   Bacterial membranes have zero used entries and derive their outline from morphology alone.
    /// </summary>
    public Vector2[] HexPositions { get; }

    public int HexPositionCount { get; }

    public MembraneType Type { get; }

    public MorphologySettings Morphology { get; }

    public bool IsBacteria { get; }

    public BacterialHydrodynamics? Hydrodynamics { get; }

    // TODO: check all uses when switching this
    public Vector2[] Vertices2D { get; }

    /// <summary>
    ///   Average vertex calculated by summing up all membrane points and dividing by their number.
    ///   Serves as the "center" of the membrane.
    /// </summary>
    public Vector2 AverageVertex { get; }

    public int VertexCount { get; }

    public ArrayMesh GeneratedMesh => finalMesh.Value.Mesh;
    public int SurfaceIndex => finalMesh.Value.SurfaceIndex;

    public ArrayMesh GeneratedEngulfMesh => finalEngulfMesh.Value.Mesh;
    public int EngulfSurfaceIndex => finalEngulfMesh.Value.SurfaceIndex;

    public float Radius
    {
        get
        {
            if (!radiusCalculated)
                CalculateEncompassingCircleRadius();

            return radius;
        }
    }

    /// <summary>
    ///   Membrane's height.
    /// </summary>
    public float Height
    {
        get
        {
            if (!heightCalculated)
                CalculateHeight();

            return height;
        }
    }

    public bool Disposed => disposed;

    /// <summary>
    ///   Flag used for differentiation in caching when retrieving single cell membrane before and after stretching
    /// </summary>
    public bool IsPreMulticellularStretch { get; }

    // Main thread only. The expression levels belong to the instance material, outside the shape cache.
    internal ExoenzymeSurface Enzymes => enzymes ??= new ExoenzymeSurface(this);

    public static Vector2 GetAverageVertex(IReadOnlyList<Vector2> vertices2D, int vertexCount)
    {
        if (vertexCount == 0)
            throw new InvalidOperationException("Cannot calculate average vertex with zero vertices");

        var averageVertex = Vector2.Zero;
        for (int i = 0; i < vertexCount; ++i)
        {
            averageVertex += vertices2D[i];
        }

        averageVertex /= vertexCount;

        return averageVertex;
    }

    public bool MatchesCacheParameters(ICacheableData cacheData)
    {
        if (cacheData is IMembraneDataSource data)
            return this.MembraneDataFieldsEqual(data);

        return false;
    }

    public long ComputeCacheHash()
    {
        return this.ComputeMembraneDataHash();
    }

    public void Dispose()
    {
        if (!disposed)
        {
            disposed = true;

            ArrayPool<Vector2>.Shared.Return(HexPositions);
        }
    }

    /// <summary>
    ///   Main thread only, like GeneratedMesh. Share rest poses but keep animation and bending per cell.
    /// </summary>
    internal ReadOnlySpan<Transform3D> FlagellarLayout(FlagellarDistribution distribution)
    {
        return AppendageLayout(distribution, false, true);
    }

    internal ReadOnlyMemory<Transform3D> PilusLayout(PilusUpgrades settings, FlagellarDistribution? motors = null)
    {
        return AppendageLayout(settings.Layout, settings.Arrangement == PilusArrangement.Polar, false, motors);
    }

    internal ReadOnlySpan<Transform3D> InjectorSites(InjectorUpgrades settings,
        FlagellarDistribution? motors = null, PilusUpgrades? pili = null)
    {
        injectorLayouts ??= new();
        var key = (settings, motors, pili);
        if (!injectorLayouts.TryGetValue(key, out var sites))
        {
            // A draft can change any of the three systems without changing the membrane mesh.
            if (injectorLayouts.Count >= 32)
                injectorLayouts.Clear();

            var hooks = motors is { } installed ? FlagellarLayout(installed) : default;
            var fibres = pili == null ? default : PilusLayout(pili, motors).Span;
            using var generator = new BacterialAppendageLayout(this);
            sites = generator.InjectorSites(settings, hooks, fibres);
            injectorLayouts.Add(key, sites);
        }

        return sites;
    }

    private Transform3D[] AppendageLayout(FlagellarDistribution distribution, bool front, bool motor,
        FlagellarDistribution? neighbours = null)
    {
        appendageLayouts ??= new();
        var key = (distribution, front, motor, neighbours);
        if (!appendageLayouts.TryGetValue(key, out var layout))
        {
            // Slider previews can visit many combinations on one membrane.
            if (appendageLayouts.Count >= 32)
                appendageLayouts.Clear();

            var motors = neighbours is { } installed ? FlagellarLayout(installed) : default;
            using var generator = new BacterialAppendageLayout(this);
            layout = generator.Create(distribution, front, motor, motors);
            appendageLayouts.Add(key, layout);
        }

        return layout;
    }

    /// <summary>
    ///   Cheaper version of contains for absorbing stuff.Calculates a circle radius that contains all the points
    ///   (when it is placed at 0,0 local coordinate). Also now used for a ton of other stuff that just needs an
    ///   approximate membrane shape.
    /// </summary>
    private void CalculateEncompassingCircleRadius()
    {
        float distanceSquared = 0;

        var vertexCount = VertexCount;
        for (int i = 0; i < vertexCount; ++i)
        {
            var currentDistance = Vertices2D[i].LengthSquared();
            if (currentDistance > distanceSquared)
                distanceSquared = currentDistance;
        }

        radius = MathF.Sqrt(distanceSquared);
        radiusCalculated = true;
    }

    private void CalculateHeight()
    {
        // Note: at 10 hexes, the value should be at least 1.75, so that nucleus can't be partly outside of membrane
        float thickness = IsBacteria ?
            Morphology.HalfHeight / Constants.MEMBRANE_ROOM_FOR_ORGANELLES :
            Math.Clamp(HexPositionCount / 8.0f + 0.55f, 1.0f, 2.0f);
        height = Constants.MEMBRANE_HEIGHT_MULTIPLIER * thickness;
        heightCalculated = true;
    }

    private void ReleaseSharedData()
    {
        enzymes?.Geometry.Dispose();

        if (finalMesh.IsValueCreated)
            finalMesh.Value.Mesh.Dispose();

        if (finalEngulfMesh.IsValueCreated)
            finalEngulfMesh.Value.Mesh.Dispose();

        ArrayPool<Vector2>.Shared.Return(Vertices2D);
    }
}

/// <summary>
///   Cache entry that holds the base collision shape of a microbe (the physics shape of the membrane)
/// </summary>
public sealed class MembraneCollisionShape : ICacheableData
{
    /// <summary>
    ///   Only access this through <see cref="MembranePoints"/>
    /// </summary>
    private readonly JVecF3[] membranePoints;

    private bool disposed;

    public MembraneCollisionShape(PhysicsShape shape, JVecF3[] membranePoints, int pointCount, float density,
        bool isBacteria, MembraneCollisionType type = MembraneCollisionType.Hull)
    {
        Shape = shape;
        Type = type;
        this.membranePoints = membranePoints;
        PointCount = pointCount;
        Density = density;
        IsBacteria = isBacteria;
    }

    public PhysicsShape Shape { get; }
    public MembraneCollisionType Type { get; }

    public int PointCount { get; }
    public float Density { get; }
    public bool IsBacteria { get; }

    public bool Disposed => disposed;

    private JVecF3[] MembranePoints
    {
        get
        {
            if (disposed)
                throw new ObjectDisposedException("Cannot access membrane points after dispose");

            return membranePoints;
        }
    }

    public static long ComputeMicrobeShapeCacheHash(JVecF3[] points, int pointCount, float density, bool isBacteria)
    {
        unchecked
        {
            const long offset = -3750763034362895579;
            const long prime = 1099511628211;

            long hash = offset;

            hash ^= pointCount;
            hash *= prime;

            hash ^= BitConverter.SingleToInt32Bits(density);
            hash *= prime;

            for (int i = 0; i < pointCount; ++i)
            {
                hash ^= points[i].GetHashCode();
                hash *= prime;
            }

            hash ^= isBacteria ? 1 : 0;
            hash *= prime;

            return hash;
        }
    }

    public static long ComputeMicrobeShapeCacheHash(IReadOnlyList<Vector2> points, int pointCount, float density,
        bool isBacteria)
    {
        if (pointCount > points.Count)
            throw new ArgumentException("Point count is more than list size", nameof(pointCount));

        unchecked
        {
            const long offset = -3750763034362895579;
            const long prime = 1099511628211;

            long hash = offset;

            hash ^= pointCount;
            hash *= prime;

            hash ^= BitConverter.SingleToInt32Bits(density);
            hash *= prime;

            for (int i = 0; i < pointCount; ++i)
            {
                var point = points[i];
                hash ^= JVecF3.GetCompatibleHashCode(point.X, 0, point.Y);
                hash *= prime;
            }

            hash ^= isBacteria ? 1 : 0;
            hash *= prime;

            return hash;
        }
    }

    public bool MatchesCacheParameters(ICacheableData cacheData)
    {
        if (cacheData is not MembraneCollisionShape data)
            return false;

        var count = PointCount;
        if (data.PointCount != count || data.Type != Type)
            return false;

        if (!MatchesParameters(data.Density, data.IsBacteria))
            return false;

        var points = MembranePoints;
        var otherPoints = data.MembranePoints;

        for (int i = 0; i < count; ++i)
        {
            if (points[i] != otherPoints[i])
                return false;
        }

        return true;
    }

    public bool MatchesCacheParameters(IReadOnlyList<Vector2> otherMembranePoints, int pointCount, float density,
        bool isBacteria, MembraneCollisionType type = MembraneCollisionType.Hull)
    {
        if (type != Type || !MatchesParameters(density, isBacteria))
            return false;

        var count = PointCount;
        if (pointCount != count)
            return false;

        var points = MembranePoints;

        for (int i = 0; i < count; ++i)
        {
            var point = points[i];
            var otherPoint = otherMembranePoints[i];

            if (!point.X.Equals(otherPoint.X) || !point.Z.Equals(otherPoint.Y))
                return false;
        }

        return true;
    }

    public bool MatchesParameters(float density, bool isBacteria)
    {
        // It'd probably fine to do an exact compare on the density as the calculations to derive densities
        // probably are pretty stable, but it doesn't hurt if things that aren't exactly the same density are
        // considered equal
        if (Math.Abs(density - Density) > 0.000001f || isBacteria != IsBacteria)
            return false;

        return true;
    }

    public long ComputeCacheHash()
    {
        return ComputeMicrobeShapeCacheHash(MembranePoints, PointCount, Density, IsBacteria) ^ (long)Type;
    }

    public void Dispose()
    {
        if (!disposed)
        {
            disposed = true;

            // Access directly to not fail to read this data here, we are being disposed so going through the property
            // would fail already.
            ArrayPool<JVecF3>.Shared.Return(membranePoints);

            // Don't dispose the shape as it can still be used by other places on the C# side (the finalizer on the C#
            // class will then signal to the native side that the shape is no longer used)
        }
    }
}
