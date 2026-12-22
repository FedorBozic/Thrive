using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Godot;
using Array = Godot.Collections.Array;

/// <summary>
///   A bent capsule in units of tube radius. A single open centreline defines the clockwise
///   outline, mesh rings and collision sections. Only the discrete shaping controls affect it.
/// </summary>
internal sealed class BacterialTube
{
    private const int CapSegments = 12;
    private const int RingSegments = 16;
    private const int CapRings = CapSegments / 2;
    private static readonly ConcurrentDictionary<(BacterialForm Form, int Amount, int Turns), BacterialTube> Cache =
        new();

    private readonly Section[] sections;
    private readonly float areaScale;

    private BacterialTube(BacterialForm form, int amount, int turns)
    {
        int intervals = form switch
        {
            BacterialForm.Horseshoe => (amount + 9) / 10,
            BacterialForm.Wave => 7 * turns,
            _ => 10 * turns,
        };

        sections = new Section[intervals + 1];
        var previous = Point(0);
        var direction = (Point(1) - previous).Normalized();
        float length = 0;
        for (int i = 0; i <= intervals; ++i)
        {
            var point = Point(i);
            var next = i == intervals ? direction : (Point(i + 1) - point).Normalized();
            length += previous.DistanceTo(point);

            // Intersect the two parallel offsets at each corner. The neighbouring prisms then
            // have exactly the same end face, without overlapping masses or cracks.
            var normal = -(direction + next).Normalized().Orthogonal();
            var side = normal / normal.Dot(-direction.Orthogonal());
            sections[i] = new Section(point, side, length);
            previous = point;
            direction = next;
        }

        Length = length;

        // The outline runs along one flank, around the end cap and back down the other flank.
        // Each Jolt prism shares its two end vertices with the next section.
        int opposite = 2 * intervals + CapSegments;
        ConvexParts = new int[intervals + 2][];
        for (int i = 0; i < intervals; ++i)
            ConvexParts[i] = [i, i + 1, opposite - i - 1, opposite - i];

        ConvexParts[^2] = new int[CapSegments + 1];
        ConvexParts[^1] = new int[CapSegments + 1];
        for (int i = 0; i <= CapSegments; ++i)
        {
            ConvexParts[^2][i] = intervals + i;
            ConvexParts[^1][i] = i == CapSegments ? 0 : opposite + i;
        }

        // A polygonal semicircle loses a small amount of area. Centre the entire footprint on
        // its area centroid, which can be in the water between turns.
        var points = new List<Vector2>();
        areaScale = 1;
        GenerateOutline(points, 1);
        float twiceArea = 0;
        var centroid = Vector2.Zero;
        previous = points[^1];
        foreach (var point in points)
        {
            float cross = point.Cross(previous);
            twiceArea += cross;
            centroid += (point + previous) * cross;
            previous = point;
        }

        centroid /= 3 * twiceArea;
        areaScale = MathF.Sqrt(2 * (MathF.PI + 2 * length) / twiceArea);
        for (int i = 0; i < sections.Length; ++i)
            sections[i] = sections[i] with { Center = sections[i].Center - centroid };

        Vector2 Point(int index)
        {
            float t = index / (float)intervals;
            if (form == BacterialForm.Horseshoe)
            {
                // At 300 degrees the tips are still more than a diameter apart.
                float angle = (t - 0.5f) * amount * (MathF.PI / 180);
                return 3.2f * new Vector2(MathF.Sin(angle), MathF.Cos(angle));
            }

            float cycles = t * turns / 4;
            float phase = cycles * MathF.Tau;
            if (form == BacterialForm.Wave)
            {
                // Even at full amplitude the bend radius exceeds the tube radius.
                return new Vector2((0.5f + amount * 0.018f) * MathF.Sin(phase), cycles * 12);
            }

            // Archimedean spiral. Leave water between adjacent turns and around the inner pole.
            return Vector2.FromAngle(phase) * (2 + cycles * (2.7f + amount * 0.018f));
        }
    }

    public float Length { get; }
    public int[][] ConvexParts { get; }

    public static BacterialTube For(MorphologySettings shape)
    {
        // A form constructed directly can still have zeroes for its optional shaping controls.
        // Keep the cache bounded and the centreline non-degenerate even in that case.
        var key = shape.Form switch
        {
            BacterialForm.Horseshoe => (shape.Form, Math.Clamp(shape.SweepDegrees, 150, 300), 0),
            BacterialForm.Wave => (shape.Form, Math.Clamp(shape.WaveAmplitude, MorphologySettings.MinimumShaping, 100),
                Math.Clamp(shape.QuarterTurns, 4, 9)),
            BacterialForm.Spiral => (shape.Form, Math.Clamp(shape.CoilSpacing, MorphologySettings.MinimumShaping, 100),
                Math.Clamp(shape.QuarterTurns, 4, 8)),
            _ => throw new ArgumentException("Expected a curved rod", nameof(shape)),
        };

        return Cache.GetOrAdd(key, static k => new BacterialTube(k.Form, k.Amount, k.Turns));
    }

    public void GenerateOutline(List<Vector2> outline, float width)
    {
        float scale = width * areaScale;
        foreach (var section in sections)
            outline.Add((section.Center + section.Side) * scale);

        AddCap(sections[^1], 1);
        for (int i = sections.Length - 1; i >= 0; --i)
            outline.Add((sections[i].Center - sections[i].Side) * scale);

        AddCap(sections[0], -1);

        void AddCap(Section tip, int sign)
        {
            for (int i = 1; i < CapSegments; ++i)
            {
                var (sin, cos) = MathF.SinCos(i * MathF.PI / CapSegments);
                outline.Add((tip.Center + sign * (tip.Side * cos + tip.Side.Orthogonal() * sin)) * scale);
            }
        }
    }

    /// <summary>
    ///   Convert a point in straight capsule coordinates to a local deposit and its nearest flank.
    /// </summary>
    public Vector2 MapDeposit(Vector2 anchor, out Vector2 rim, out Vector2 outward)
    {
        float along = Length * 0.5f + anchor.X * (1 + Length * 0.5f);
        int i = 1;
        while (i < sections.Length - 1 && sections[i].Distance < along)
            ++i;

        var a = sections[i - 1];
        var b = sections[i];
        float t = Math.Clamp((along - a.Distance) / (b.Distance - a.Distance), 0, 1);
        var center = a.Center.Lerp(b.Center, t);
        var side = a.Side.Lerp(b.Side, t);
        var radial = new Vector2(anchor.Y, along - Math.Clamp(along, 0, Length));
        var offset = side * radial.X + side.Orthogonal() * radial.Y;
        outward = offset == Vector2.Zero ? side.Normalized() : offset.Normalized();
        rim = (center + outward * side.Length()) * areaScale;
        return (center + offset) * areaScale;
    }

    /// <summary>
    ///   Sweep rings rather than fanning the outline into a point in the gap. UV2 stores the
    ///   unbent rest position so inherited intracellular patterns follow the same continuous tube.
    /// </summary>
    public ArrayMesh BuildMesh(float width, float height)
    {
        int rings = sections.Length + 2 * (CapRings - 1);
        int count = rings * RingSegments + 2;
        var vertices = new Vector3[count];
        var normals = new Vector3[count];
        var uvs = new Vector2[count];
        var rest = new Vector2[count];
        var indices = new int[6 * rings * RingSegments];
        int written = 0;
        float scale = width * areaScale;
        for (int ring = -1; ring <= rings; ++ring)
        {
            int index = ring - (CapRings - 1);
            int slice = Math.Clamp(index, 0, sections.Length - 1);
            var section = sections[slice];
            var (axial, radius) = MathF.SinCos((index - slice) * MathF.PI / CapSegments);
            var along = section.Side.Orthogonal().Normalized();
            bool pole = ring == -1 || ring == rings;
            int first = pole ? count - (ring < 0 ? 2 : 1) : ring * RingSegments;
            for (int j = 0; j < (pole ? 1 : RingSegments); ++j)
            {
                var (sin, cos) = MathF.SinCos(j * MathF.Tau / RingSegments);
                float across = radius * cos;
                var p = (section.Center + along * axial + section.Side * across) * scale;
                var n = along * axial + section.Side.Normalized() * across;
                int id = first + j;
                vertices[id] = new Vector3(p.X, height * radius * sin, p.Y);
                normals[id] = new Vector3(n.X, radius * sin * scale / height, n.Y).Normalized();
                uvs[id] = new Vector2(0.5f, 0.5f) + new Vector2(across, axial) * 0.49f;
                rest[id] = new Vector2(across, section.Distance - 0.5f * Length + axial) * width;
            }
        }

        for (int ring = 0; ring < rings; ++ring)
        {
            for (int j = 0; j < RingSegments; ++j)
            {
                int a = ring * RingSegments + j;
                int b = ring * RingSegments + (j + 1) % RingSegments;
                if (ring == 0)
                    Triangle(count - 2, b, a);

                if (ring == rings - 1)
                {
                    Triangle(a, b, count - 1);
                }
                else
                {
                    Triangle(a, b, a + RingSegments);
                    Triangle(b, b + RingSegments, a + RingSegments);
                }
            }
        }

        using var arrays = new Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.TexUV2] = rest;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArraysWithKeepAlive(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;

        void Triangle(int a, int b, int c)
        {
            indices[written++] = a;
            indices[written++] = b;
            indices[written++] = c;
        }
    }

    private readonly record struct Section(Vector2 Center, Vector2 Side, float Distance);
}
