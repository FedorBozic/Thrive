using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Godot;
using Array = Godot.Collections.Array;

/// <summary>
///   A tree of spherical junctions connected by round arms. Cut the sphere at each arm's
///   cross-section. Adjacent solids then meet on a single disc, even at a secondary fork.
///   All distances are in core radii until the final scaling to the inherited volume.
/// </summary>
internal sealed class BacterialBranches
{
    private const int TipSegments = 12;
    private const int RingSegments = 16;

    private static readonly ConcurrentDictionary<(BacterialForm Form, int Length, int Width, int Count, int Angle),
        BacterialBranches> Cache = new();

    private readonly Junction core;
    private readonly Vector2[] outline;
    private readonly Vector2 centre;

    private BacterialBranches(BacterialForm form, int length, int width, int count, int angle)
    {
        float halfAngle = angle * (MathF.PI / 360);
        float radius = form switch
        {
            BacterialForm.SingleStalk or BacterialForm.TwinStalks => 0.10f + 0.002f * width,
            BacterialForm.YFork or BacterialForm.TFork => 0.30f + 0.003f * width,
            _ => 0.14f + 0.0022f * width,
        };

        // Keep neighbouring openings disjoint, including eight broad arms and the tightest Y.
        float reach = 0.4f + 0.028f * length;
        const float down = MathF.PI / 2;
        core = new Junction(Vector2.Zero, 1);
        switch (form)
        {
            case BacterialForm.SingleStalk:
                core.Add(down, radius, reach);
                break;
            case BacterialForm.TwinStalks:
                core.Add(0, radius, reach);
                core.Add(-MathF.PI, radius, reach);
                break;
            case BacterialForm.YFork:
            case BacterialForm.TFork:
            {
                float spread = form == BacterialForm.YFork ? halfAngle : down;
                core.Add(down, radius, reach);
                core.Add(-down + spread, radius, reach);
                core.Add(-down - spread, radius, reach);
                break;
            }

            case BacterialForm.Star:
                for (int i = 0; i < count; ++i)
                    core.Add(-down - i * MathF.Tau / count, radius, reach);

                break;
            case BacterialForm.Dendritic:
            {
                for (int i = 0; i < 3; ++i)
                {
                    float direction = -down - i * MathF.Tau / 3;
                    float forkRadius = radius * 1.25f;
                    float distance = Cut(1, radius) + 0.65f * reach + Cut(forkRadius, radius);
                    var fork = new Junction(Vector2.FromAngle(direction) * distance, forkRadius);
                    core.Add(direction, radius, 0.65f * reach, fork);

                    // The incoming arm occupies the first opening. The two daughters leave in clockwise order.
                    fork.Add(direction + MathF.PI, radius, 0);
                    fork.Add(direction + halfAngle, radius * 0.6f, 0.55f * reach);
                    fork.Add(direction - halfAngle, radius * 0.6f, 0.55f * reach);
                }

                break;
            }

            default:
                throw new ArgumentException("Expected a branching form", nameof(form));
        }

        var boundary = new List<Vector2>();
        var hulls = new List<int[]>();
        float volume = 0;
        float surface = 0;
        core.MakeArcs();
        Trace(core);
        CoreScale = MathF.Cbrt(4 * MathF.PI / (3 * volume));
        SurfaceArea = surface;
        ConvexParts = hulls.ToArray();

        // Jolt extrudes the actual polygon. Use its area and centroid for the mass correction
        // and origin, especially for the single stalk and T where the core is off centre.
        float twiceArea = 0;
        var moment = Vector2.Zero;
        var previous = boundary[^1];
        foreach (var point in boundary)
        {
            TipDistance = Math.Max(TipDistance, point.Length());
            float cross = point.Cross(previous);
            twiceArea += cross;
            moment += (point + previous) * cross;
            previous = point;
        }

        ProjectedArea = twiceArea / 2;
        centre = moment / (3 * twiceArea);
        outline = boundary.ToArray();

        void Trace(Junction hub)
        {
            float size = hub.Radius;
            volume += 4 * MathF.PI / 3 * size * size * size;
            surface += 4 * MathF.PI * size * size;
            var body = new List<int>();
            foreach (var arm in hub.Arms)
            {
                // Remove the spherical cap, including at the incoming end of a secondary junction.
                var sections = arm.Sections;
                float height = size - Cut(size, sections[0].Radius);
                volume -= MathF.PI * height * height * (size - height / 3);
                surface -= 2 * MathF.PI * size * height;
                if (arm.Length > 0)
                {
                    int start = boundary.Count;
                    for (int j = 0; j < sections.Length - 1; ++j)
                    {
                        var a = sections[j];
                        var b = sections[j + 1];
                        float distance = a.Centre.DistanceTo(b.Centre);
                        float slope = a.Radius - b.Radius;
                        float sum = a.Radius + b.Radius;

                        // Integrate the frusta between the same rings that define the visible shoulder.
                        volume += MathF.PI / 3 * distance * (sum * sum - a.Radius * b.Radius);
                        surface += MathF.PI * sum * MathF.Sqrt(distance * distance + slope * slope);
                        boundary.Add(a.Centre + arm.Side * a.Radius);
                    }

                    body.Add(start);
                    if (arm.Fork != null)
                    {
                        Trace(arm.Fork);
                    }
                    else
                    {
                        float r = arm.Radius;
                        volume += 2 * MathF.PI / 3 * r * r * r;
                        surface += MathF.Tau * r * r;
                        var cap = new int[TipSegments + 1];
                        for (int j = 0; j <= TipSegments; ++j)
                        {
                            var (sin, cos) = MathF.SinCos(j * MathF.PI / TipSegments);
                            cap[j] = boundary.Count;
                            boundary.Add(arm.End + (arm.Axis * sin + arm.Side * cos) * r);
                        }

                        hulls.Add(cap);
                    }

                    for (int j = sections.Length - 2; j >= 0; --j)
                    {
                        int end = boundary.Count;
                        hulls.Add([start + j, start + j + 1, end - 1, end]);
                        var section = sections[j];
                        boundary.Add(section.Centre - arm.Side * section.Radius);
                    }

                    body.Add(boundary.Count - 1);
                }
                else
                {
                    AddBodyPoint(sections[0].Centre - arm.Side * sections[0].Radius);
                }

                foreach (var point in arm.Arc)
                    AddBodyPoint(point);
            }

            // Close the incoming opening only in the convex hull, leaving the outline to
            // continue along the other side of the parent arm.
            var first = hub.Arms[0];
            if (first.Length == 0)
                AddBodyPoint(first.Sections[0].Centre + first.Side * first.Sections[0].Radius);

            hulls.Add(body.ToArray());

            void AddBodyPoint(Vector2 point)
            {
                body.Add(boundary.Count);
                boundary.Add(point);
            }
        }
    }

    public float CoreScale { get; }
    public float SurfaceArea { get; }
    public float ProjectedArea { get; }
    public float TipDistance { get; }
    public int[][] ConvexParts { get; }

    public static BacterialBranches For(MorphologySettings shape)
    {
        var key = (shape.Form, Math.Clamp(shape.ArmLength, MorphologySettings.MinimumShaping, 100),
            Math.Clamp(shape.ArmWidth, MorphologySettings.MinimumShaping, 100),
            shape.Form == BacterialForm.Star ? Math.Clamp(shape.ArmCount, 3, 8) : 0,
            shape.HasForkAngle ? Math.Clamp(shape.ForkAngle, 80, 120) : 0);
        return Cache.GetOrAdd(key, static k => new BacterialBranches(k.Form, k.Length, k.Width, k.Count, k.Angle));
    }

    public void GenerateOutline(List<Vector2> points, float width)
    {
        foreach (var point in outline)
            points.Add((point - centre) * width);
    }

    public Vector2 MapDeposit(Vector2 anchor, out Vector2 rim, out Vector2 outward)
    {
        // The angle is inherited in the core frame. Stop at the first exit, even when a
        // daughter arm crosses the same ray further out.
        var ray = anchor == Vector2.Zero ? Vector2.Right : anchor.Normalized();
        float distance = float.PositiveInfinity;
        outward = ray;
        var previous = outline[^1];
        foreach (var point in outline)
        {
            var edge = point - previous;
            float cross = ray.Cross(edge);
            if (cross < 0)
            {
                float along = previous.Cross(edge) / cross;
                float t = previous.Cross(ray) / cross;
                if (along > 0 && along < distance && t >= -0.00001f && t <= 1.00001f)
                {
                    distance = along;
                    outward = -edge.Orthogonal().Normalized();
                }
            }

            previous = point;
        }

        rim = ray * (float.IsFinite(distance) ? distance : 1) - centre;
        return anchor - centre;
    }

    /// <summary>
    ///   Close the upper and lower halves of each junction around its openings. Each ring
    ///   is shared by the sphere and the cylinder, so there are no internal walls or seams.
    /// </summary>
    public ArrayMesh BuildMesh(float width, float height)
    {
        var vertices = new List<Vector3>();
        var normals = new List<Vector3>();
        var uvs = new List<Vector2>();
        var rest = new List<Vector2>();
        var indices = new List<int>();
        AddJunction(core, null);

        using var arrays = new Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = normals.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = uvs.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV2] = rest.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = indices.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArraysWithKeepAlive(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;

        int Vertex(Vector2 point, float elevation, Vector2 normal, float up, float edge = -1)
        {
            var local = (point - centre) * width;
            vertices.Add(new Vector3(local.X, elevation * height, local.Y));
            normals.Add(new Vector3(normal.X, up * width / height, normal.Y).Normalized());
            var pigment = edge < 0 ? normal : normal.Normalized() * edge;
            uvs.Add(new Vector2(0.5f, 0.5f) + pigment * 0.49f);
            rest.Add(point * width);
            return vertices.Count - 1;
        }

        void Triangle(int a, int b, int c)
        {
            // The two hemispheres run in opposite directions. Godot uses clockwise front faces.
            var cross = (vertices[b] - vertices[a]).Cross(vertices[c] - vertices[a]);
            if (cross.Dot(normals[a] + normals[b] + normals[c]) > 0)
                (b, c) = (c, b);

            indices.Add(a);
            indices.Add(b);
            indices.Add(c);
        }

        void Join(int[] outer, int[] inner)
        {
            for (int i = 0; i < outer.Length; ++i)
            {
                int j = (i + 1) % outer.Length;
                Triangle(outer[i], outer[j], inner[i]);
                Triangle(outer[j], inner[j], inner[i]);
            }
        }

        void Close(int[] loop, int pole)
        {
            for (int i = 0; i < loop.Length; ++i)
                Triangle(loop[i], loop[(i + 1) % loop.Length], pole);
        }

        int[] Ring(Arm arm, Section section, bool tip = false)
        {
            var (axial, radial) = MathF.SinCos(section.Angle);
            var ring = new int[RingSegments];
            for (int j = 0; j < RingSegments; ++j)
            {
                var (sin, cos) = MathF.SinCos(j * MathF.Tau / RingSegments);
                var normal = arm.Side * (cos * radial) + arm.Axis * axial;
                var point = section.Centre + arm.Side * (cos * section.Radius);

                // Follow the silhouette along the sides. Projecting the steep shoulder normal
                // directly would paint a second membrane across the base of each arm.
                ring[j] = Vertex(point, section.Radius * sin, normal, sin * radial, tip ? -1 : MathF.Abs(cos));
            }

            return ring;
        }

        void AddJunction(Junction hub, int[]? incoming)
        {
            var upper = new List<int>();
            var lower = new List<int>();
            foreach (var arm in hub.Arms)
            {
                const int half = RingSegments / 2;
                if (arm.Length == 0)
                {
                    for (int j = 0; j <= half; ++j)
                    {
                        upper.Add(incoming![half - j]);
                        lower.Add(incoming[(half + j) % RingSegments]);
                    }
                }
                else
                {
                    var ring = Ring(arm, arm.Sections[0]);
                    for (int j = 0; j <= half; ++j)
                    {
                        upper.Add(ring[j]);
                        lower.Add(ring[(RingSegments - j) % RingSegments]);
                    }

                    var end = ring;
                    for (int j = 1; j < arm.Sections.Length; ++j)
                    {
                        var next = Ring(arm, arm.Sections[j]);
                        Join(end, next);
                        end = next;
                    }

                    if (arm.Fork != null)
                    {
                        AddJunction(arm.Fork, end);
                    }
                    else
                    {
                        for (int j = 1; j < TipSegments / 2; ++j)
                        {
                            float angle = j * MathF.PI / TipSegments;
                            var (sin, cos) = MathF.SinCos(angle);
                            var centre = arm.End + arm.Axis * (arm.Radius * sin);
                            var next = Ring(arm, new Section(centre, arm.Radius * cos, angle), true);
                            Join(end, next);
                            end = next;
                        }

                        Close(end, Vertex(arm.End + arm.Axis * arm.Radius, 0, arm.Axis, 0));
                    }
                }

                foreach (var point in arm.Arc)
                {
                    int vertex = Vertex(point, 0, (point - hub.Position) / hub.Radius, 0);
                    upper.Add(vertex);
                    lower.Add(vertex);
                }
            }

            Dome(hub, upper.ToArray(), 1);
            Dome(hub, lower.ToArray(), -1);
        }

        void Dome(Junction hub, int[] rim, int sign)
        {
            const int rows = 7;
            var outer = rim;
            for (int row = 1; row < rows; ++row)
            {
                var inner = new int[rim.Length];
                for (int i = 0; i < inner.Length; ++i)
                {
                    var offset = rest[rim[i]] / width - hub.Position;
                    float polar = MathF.Atan2(offset.Length(), MathF.Abs(vertices[rim[i]].Y) / height);
                    var (sin, cos) = MathF.SinCos(polar * (rows - row) / rows);
                    var side = offset.Normalized() * sin;
                    float rimWeight = uvs[rim[i]].DistanceTo(new Vector2(0.5f, 0.5f)) / 0.49f;
                    float edge = sin * float.Lerp(rimWeight, 1, Math.Min(1, row / 4.0f));
                    inner[i] = Vertex(hub.Position + side * hub.Radius, sign * cos * hub.Radius, side,
                        sign * cos, edge);
                }

                Join(outer, inner);
                outer = inner;
            }

            Close(outer, Vertex(hub.Position, sign * hub.Radius, Vector2.Zero, sign));
        }
    }

    private static float Cut(float radius, float opening)
    {
        return MathF.Sqrt(radius * radius - opening * opening);
    }

    private readonly record struct Section(Vector2 Centre, float Radius, float Angle);

    private sealed class Junction(Vector2 position, float radius)
    {
        public readonly Vector2 Position = position;
        public readonly float Radius = radius;
        public readonly List<Arm> Arms = new();

        public void Add(float angle, float width, float length, Junction? fork = null)
        {
            var axis = Vector2.FromAngle(angle);
            Arms.Add(new Arm(angle, axis, width, length, fork));
        }

        public void MakeArcs()
        {
            // Limit the shoulder to its own angular sector, including at the crowded base
            // of an eight-armed star. Prepare each daughter before joining its incoming neck.
            for (int i = 0; i < Arms.Count; ++i)
            {
                var arm = Arms[i];
                arm.Fork?.MakeArcs();
                float before = i == 0 ? Arms[^1].Angle + MathF.Tau : Arms[i - 1].Angle;
                float after = i == Arms.Count - 1 ? Arms[0].Angle - MathF.Tau : Arms[i + 1].Angle;
                float sector = Math.Min(before - arm.Angle, arm.Angle - after) * 0.5f;
                arm.Round(this, sector);
            }

            for (int i = 0; i < Arms.Count; ++i)
            {
                var arm = Arms[i];
                var next = Arms[(i + 1) % Arms.Count];
                float from = arm.Angle - arm.Opening;
                float gap = from - (next.Angle + next.Opening);
                if (i == Arms.Count - 1)
                    gap += MathF.Tau;

                int steps = (int)MathF.Ceiling(gap * 48 / MathF.Tau);
                arm.Arc = new Vector2[steps - 1];
                for (int j = 1; j < steps; ++j)
                    arm.Arc[j - 1] = Position + Vector2.FromAngle(from - gap * j / steps) * Radius;
            }
        }
    }

    private sealed record Arm(float Angle, Vector2 Axis, float Radius, float Length, Junction? Fork)
    {
        public readonly Vector2 Side = -Axis.Orthogonal();
        public float Opening;
        public Vector2 End;
        public Section[] Sections = null!;
        public Vector2[] Arc = null!;

        public void Round(Junction hub, float sector)
        {
            // Revolve a circular arc tangent to both the sphere and the straight shaft.
            // The arc centre lies one rounding radius beyond each of those surfaces.
            float size = hub.Radius;
            float limit = MathF.Sin(Math.Min(1.25f, sector - 0.012f));
            float rounding = Math.Min(size * 0.36f, (size * limit - Radius) / (1 - limit));
            float distance = Cut(size + rounding, Radius + rounding);
            Opening = MathF.Asin((Radius + rounding) / (size + rounding));
            int steps = Math.Clamp((int)MathF.Ceiling(rounding * 12), 1, 5);
            var incoming = Fork?.Arms[0].Sections;
            int extra = Length == 0 ? 0 : incoming?.Length ?? 1;
            Sections = new Section[steps + 1 + extra];
            for (int i = 0; i <= steps; ++i)
            {
                float angle = (MathF.PI / 2 - Opening) * (steps - i) / steps;
                var (sin, cos) = MathF.SinCos(angle);
                var point = hub.Position + Axis * (distance - rounding * sin);
                Sections[i] = new Section(point, Radius + rounding * (1 - cos), angle);
            }

            if (Length == 0)
                return;

            End = hub.Position + Axis * (Cut(size, Radius) + Length);
            if (incoming == null)
            {
                Sections[^1] = new Section(End, Radius, 0);
                return;
            }

            for (int j = 0; j < incoming.Length; ++j)
                Sections[^(j + 1)] = incoming[j] with { Angle = -incoming[j].Angle };
        }
    }
}
