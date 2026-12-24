using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Godot;
using Array = Godot.Collections.Array;

/// <summary>
///   Closed 3D membranes in units of half-width. Measure the triangulated shell once, then scale the
///   entire cell to the inherited volume. The projected outline is only for planar queries and drag.
/// </summary>
internal sealed class BacterialShell
{
    public const int Sections = 48;
    private const int Sides = 16;
    private const int SectionStride = 2;

    private static readonly ConcurrentDictionary<(BacterialForm Form, int Amount, int Thickness), BacterialShell>
        Cache = new();

    private readonly Vector3[] vertices;
    private readonly Vector3[] normals;
    private readonly int[] indices;
    private readonly Vector2[] outline;
    private readonly Lazy<float> collisionVolume;

    private BacterialShell(BacterialForm form, int amount, int thickness)
    {
        if (form == BacterialForm.Cube)
        {
            CubeCore = 0.0095f * amount;
            (vertices, normals, indices) = BuildCube(CubeCore);
            outline = ProjectHull(vertices);
        }
        else
        {
            RingRadius = 1.75f + 0.025f * amount;
            Thickness = form == BacterialForm.Torus ? 1 : 0.08f + 0.0035f * thickness;
            vertices = new Vector3[Sections * Sides];
            normals = new Vector3[vertices.Length];
            indices = new int[vertices.Length * 6];
            outline = new Vector2[2 * (Sections + 1)];
            BuildRing();
        }

        double volume = 0;
        double area = 0;
        for (int i = 0; i < indices.Length; i += 3)
        {
            var a = vertices[indices[i]];
            var b = vertices[indices[i + 1]];
            var c = vertices[indices[i + 2]];
            var normal = (c - a).Cross(b - a);
            area += normal.Length() * 0.5;
            volume += a.Dot(normal) / 6.0;
        }

        WidthScale = (float)Math.Cbrt(4 * Math.PI / (3 * volume));
        SurfaceArea = (float)area;
        foreach (var point in vertices)
            Height = Math.Max(Height, Math.Abs(point.Y));

        var previous = outline[^1];
        foreach (var point in outline)
        {
            ProjectedArea += point.Cross(previous) * 0.5f;
            previous = point;
        }

        // The convex hull between two twisted sections includes a small extra wedge. Measure Jolt's
        // hulls at unit scale only when physics first needs them. Uniform density scales by the determinant.
        collisionVolume = new Lazy<float>(() =>
        {
            using var shape = CreateHulls(Vector3.One, 1);
            return shape.GetMass();
        });
    }

    // The wall shader projects the same rounded box as BuildCube, including its fixed stage tilt.
    public static Basis CubeRotation { get; } = new Basis(Vector3.Right, -0.57f) * new Basis(Vector3.Up, 0.72f);

    public float WidthScale { get; }
    public float Height { get; }
    public float SurfaceArea { get; }
    public float ProjectedArea { get; }
    public float CubeCore { get; }
    public float RingRadius { get; }
    public float Thickness { get; } = 1;

    public static BacterialShell For(in MorphologySettings shape)
    {
        int amount = shape.IsRing ? shape.RingRadius : shape.Angularity;
        int thickness = shape.Form == BacterialForm.Mobius ?
            Math.Clamp(shape.BandThickness, MorphologySettings.MinimumShaping, 100) : 0;
        return Cache.GetOrAdd((shape.Form, Math.Clamp(amount, MorphologySettings.MinimumShaping, 100), thickness),
            static key => new BacterialShell(key.Form, key.Amount, key.Thickness));
    }

    public void GenerateOutline(List<Vector2> points, float width)
    {
        foreach (var point in outline)
            points.Add(point * width);
    }

    public PhysicsShape BuildCollider(in MorphologySettings shape, Vector3 scale, float projectedDensity)
    {
        float width = shape.HalfWidth;
        float reference = width * Constants.BACTERIA_CELL_SCALE;
        float mass = projectedDensity * ProjectedArea * reference * reference;
        var size = scale * width;
        float density = mass / (collisionVolume.Value * size.X * size.Y * size.Z);
        if (shape.LeftHanded)
            size.Y = -size.Y;

        return CreateHulls(size, density);
    }

    public ArrayMesh BuildMesh(in MorphologySettings shape)
    {
        float width = shape.HalfWidth;
        bool ring = shape.IsRing;
        var sign = shape.LeftHanded ? new Vector3(1, -1, 1) : Vector3.One;
        var points = new Vector3[vertices.Length];
        var directions = new Vector3[points.Length];
        var uvs = new Vector2[points.Length];
        for (int i = 0; i < points.Length; ++i)
        {
            points[i] = vertices[i] * width * sign;
            directions[i] = normals[i] * sign;
            var point = new Vector2(vertices[i].X, vertices[i].Z);

            // The texture samples the thickness of the visible ribbon, including at its narrow edge.
            if (ring)
            {
                point = point.Normalized() * ((point.Length() - RingRadius) / SpanAt(i / Sides));
            }
            else
            {
                point /= 1.65f;
            }

            uvs[i] = new Vector2(0.5f, 0.5f) + point * 0.49f;
        }

        var triangles = indices;
        if (shape.LeftHanded)
        {
            triangles = (int[])indices.Clone();
            for (int i = 0; i < triangles.Length; i += 3)
                (triangles[i], triangles[i + 1]) = (triangles[i + 1], triangles[i]);
        }

        using var arrays = new Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = points;
        arrays[(int)Mesh.ArrayType.Normal] = directions;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.Index] = triangles;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArraysWithKeepAlive(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    /// <summary>
    ///   Match the unrolled pigment coordinates in Membrane.gdshader. The broad section is on positive X.
    /// </summary>
    public Vector2 MapDeposit(Vector2 anchor, out Vector2 rim, out Vector2 outward)
    {
        var radial = Vector2.FromAngle(anchor.X * MathF.PI);
        float span = MathF.Sqrt(0.5f * (1 + radial.X + Thickness * Thickness * (1 - radial.X)));
        outward = anchor.Y < 0 ? -radial : radial;
        rim = radial * RingRadius + outward * span;
        return radial * (RingRadius + anchor.Y * span);
    }

    private static (Vector3[] Points, Vector3[] Normals, int[] Indices) BuildCube(float core)
    {
        // Round the edges of a smaller cube with a spherical offset. The six faces share their
        // boundaries. Present three faces to the stage camera to distinguish a cube from a plate.
        const int last = 5;
        var points = new List<Vector3>();
        var directions = new List<Vector3>();
        var lookup = new Dictionary<Vector3I, int>();
        var triangles = new List<int>();
        for (int axis = 0; axis < 3; ++axis)
        {
            for (int face = 0; face <= last; face += last)
            {
                for (int row = 0; row < last; ++row)
                {
                    for (int col = 0; col < last; ++col)
                    {
                        int a = Vertex(axis, face, row, col);
                        int b = Vertex(axis, face, row + 1, col);
                        int c = Vertex(axis, face, row + 1, col + 1);
                        int d = Vertex(axis, face, row, col + 1);
                        if (face != 0)
                            (b, d) = (d, b);

                        triangles.AddRange([a, b, c, a, c, d]);
                    }
                }
            }
        }

        return (points.ToArray(), directions.ToArray(), triangles.ToArray());

        int Vertex(int axis, int face, int row, int col)
        {
            var key = Vector3I.Zero;
            key[axis] = face;
            key[(axis + 1) % 3] = row;
            key[(axis + 2) % 3] = col;
            if (lookup.TryGetValue(key, out int index))
                return index;

            var corner = ((Vector3)key - Vector3.One * (last * 0.5f)).Sign();
            var normal = ((Vector3)key - Vector3.One * (last * 0.5f) - corner * 0.5f).Normalized();
            index = points.Count;
            lookup.Add(key, index);
            points.Add(CubeRotation * (corner * core + normal * (1 - core)));
            directions.Add(CubeRotation * normal);
            return index;
        }
    }

    private static Vector2[] ProjectHull(Vector3[] points)
    {
        // Monotone chains in clockwise order. This also runs in code-only physiology calculations.
        var sorted = new Vector2[points.Length];
        for (int i = 0; i < points.Length; ++i)
            sorted[i] = new Vector2(points[i].X, points[i].Z);

        System.Array.Sort(sorted, static (a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y));
        var hull = new List<Vector2>();
        for (int pass = 0; pass < 2; ++pass)
        {
            int start = hull.Count;
            for (int i = 0; i < sorted.Length; ++i)
            {
                var point = sorted[pass == 0 ? i : sorted.Length - 1 - i];
                while (hull.Count >= start + 2 && (hull[^1] - hull[^2]).Cross(point - hull[^1]) >= 0)
                    hull.RemoveAt(hull.Count - 1);

                hull.Add(point);
            }

            hull.RemoveAt(hull.Count - 1);
        }

        return hull.ToArray();
    }

    private void BuildRing()
    {
        bool twisted = Thickness < 1;
        int written = 0;
        for (int i = 0; i < Sections; ++i)
        {
            float angle = (i - Sections / 2) * MathF.Tau / Sections;
            var direction = Vector2.FromAngle(-angle);
            var radial = new Vector3(direction.X, 0, direction.Y);
            var tangent = new Vector3(radial.Z, 0, -radial.X);
            var (rise, run) = MathF.SinCos(twisted ? angle * 0.5f : 0);
            var wide = radial * run + Vector3.Up * rise;
            var thin = Vector3.Up * run - radial * rise;
            float span = 0;
            for (int j = 0; j < Sides; ++j)
            {
                var (sin, cos) = MathF.SinCos(j * MathF.Tau / Sides);
                var offset = wide * cos + thin * (sin * Thickness);
                float distance = RingRadius + offset.Dot(radial);
                int a = i * Sides + j;
                vertices[a] = radial * RingRadius + offset;
                var along = tangent * distance;
                if (twisted)
                    along += (thin * cos - wide * (sin * Thickness)) * 0.5f;

                var around = thin * (cos * Thickness) - wide * sin;
                normals[a] = along.Cross(around).Normalized();
                span = Math.Max(span, distance - RingRadius);

                // One trip around the centreline interchanges the two sides of the band. Join
                // opposite points of the last and first ellipses, including across the narrow edge.
                int shift = twisted && i == Sections - 1 ? Sides / 2 : 0;
                int next = (i + 1) % Sections * Sides;
                int b = i * Sides + (j + 1) % Sides;
                int c = next + (j + shift) % Sides;
                int d = next + (j + shift + 1) % Sides;
                indices[written++] = a;
                indices[written++] = b;
                indices[written++] = c;
                indices[written++] = b;
                indices[written++] = d;
                indices[written++] = c;
            }

            // Opposite windings subtract the hole in signed moments and point-in-polygon tests.
            outline[i] = direction * (RingRadius + span);
            outline[outline.Length - 1 - i] = direction * (RingRadius - span);
        }

        outline[Sections] = outline[0];
        outline[Sections + 1] = outline[^1];
    }

    private float SpanAt(int section)
    {
        return outline[section].Length() - RingRadius;
    }

    private PhysicsShape CreateHulls(Vector3 size, float density)
    {
        if (RingRadius == 0)
        {
            Span<JVecF3> points = stackalloc JVecF3[vertices.Length];
            for (int i = 0; i < points.Length; ++i)
                points[i] = new JVecF3(vertices[i] * size);

            return PhysicsShape.CreateConvexHull(points, density, 0);
        }

        var pieces = new (PhysicsShape Shape, Vector3 Position, Quaternion Rotation)[Sections / SectionStride];
        Span<JVecF3> section = stackalloc JVecF3[2 * Sides];
        try
        {
            for (int i = 0; i < pieces.Length; ++i)
            {
                int first = i * SectionStride * Sides;
                int last = (first + SectionStride * Sides) % vertices.Length;
                for (int j = 0; j < Sides; ++j)
                {
                    section[j] = new JVecF3(vertices[first + j] * size);
                    section[j + Sides] = new JVecF3(vertices[last + j] * size);
                }

                pieces[i] = (PhysicsShape.CreateConvexHull(section, density, 0), Vector3.Zero, Quaternion.Identity);
            }

            return PhysicsShape.CreateCombinedShapeStatic(pieces);
        }
        finally
        {
            foreach (var piece in pieces)
                piece.Shape?.Dispose();
        }
    }
}
