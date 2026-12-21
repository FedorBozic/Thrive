using System;
using System.Collections.Generic;
using Arch.Core;
using Godot;

/// <summary>
///   Streams solid sections of the vent bed around the simulated cells. These are derived from world
///   coordinates and rebuilt after loading. The simulation owns the bodies, as for other static terrain.
/// </summary>
public sealed class VentWalls
{
    private const int Step = VentGeology.Spacing;
    private const int Size = 128;
    private const int Range = (Constants.MICROBE_SPAWN_RADIUS + Constants.DESPAWN_RADIUS_OFFSET + Size - 1) / Size;
    private const int Count = Size / Step;

    private readonly Dictionary<Vector2I, Section> sections = new();
    private readonly List<(PhysicsShape Shape, Vector3 Position, Quaternion Rotation)> parts = new();
    private readonly byte[] samples = new byte[(Count + 1) * (Count + 1)];

    private Vector2I? center;

    /// <summary>
    ///   Finds a point on the exposed contour and its horizontal normal pointing out into the water.
    ///   Only loaded sections have surfaces. Call between updates or while simulation systems are running.
    /// </summary>
    public bool TryFindSurface(Vector3 position, float radius, out Vector3 point, out Vector3 normal)
    {
        var p = new Vector2(position.X, position.Z);
        var min = SectionAt(p - Vector2.One * radius);
        var max = SectionAt(p + Vector2.One * radius);
        point = default;
        normal = default;
        float best = radius * radius;
        for (int z = min.Y; z <= max.Y; ++z)
        {
            for (int x = min.X; x <= max.X; ++x)
            {
                if (!sections.TryGetValue(new Vector2I(x, z), out var section))
                    continue;

                foreach (var edge in section.Edges)
                {
                    var line = edge.End - edge.Start;
                    float t = Math.Clamp((p - edge.Start).Dot(line) / line.LengthSquared(), 0, 1);
                    var closest = edge.Start + t * line;
                    float distance = p.DistanceSquaredTo(closest);
                    if (distance > best)
                        continue;

                    best = distance;
                    point = new Vector3(closest.X, 0, closest.Y);
                    normal = new Vector3(edge.Normal.X, 0, edge.Normal.Y);
                }
            }
        }

        return normal != Vector3.Zero;
    }

    public bool Overlaps(Vector3 position, float radius)
    {
        return VentGeology.IsSolid(position) || TryFindSurface(position, radius, out _, out _);
    }

    // Local discharge can be cut off by a narrow ridge even if both ends are in water.
    // Use the exposed edges, including those along a section seam, without a physics query.
    internal bool CrossesSurface(Vector2 from, Vector2 to)
    {
        var min = SectionAt(from.Min(to));
        var max = SectionAt(from.Max(to));
        var path = to - from;
        for (int z = min.Y; z <= max.Y; ++z)
        {
            for (int x = min.X; x <= max.X; ++x)
            {
                if (!sections.TryGetValue(new Vector2I(x, z), out var section))
                    continue;

                foreach (var edge in section.Edges)
                {
                    var a = edge.Start - from;
                    var b = edge.End - from;
                    if (a.Cross(path) * b.Cross(path) > 0)
                        continue;

                    // Only the crossing from water into rock can block the jet.
                    if (a.Dot(edge.Normal) < 0 && (to - edge.Start).Dot(edge.Normal) <= 0)
                        return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    ///   Only mutate the body list between the physics wait and the threaded system run.
    /// </summary>
    internal void Update(IWorldSimulationWithPhysics world, Vector3 player, bool enabled)
    {
        Vector2I? next = enabled ? SectionAt(new Vector2(player.X, player.Z)) : null;
        if (center == next)
            return;

        // Give the player room to cross back and forth over a section seam without rebuilding a row.
        if (center.HasValue && enabled)
        {
            var offset = new Vector2(player.X, player.Z) - ((Vector2)center.Value + Vector2.One * 0.5f) * Size;
            if (Math.Max(Math.Abs(offset.X), Math.Abs(offset.Y)) < Size * 0.75f)
                return;
        }

        center = next;
        foreach (var (key, section) in sections)
        {
            if (next.HasValue && Math.Abs(key.X - next.Value.X) <= Range && Math.Abs(key.Y - next.Value.Y) <= Range)
                continue;

            if (section.Body != null)
                world.DestroyBody(section.Body);

            sections.Remove(key);
        }

        if (next == null)
            return;

        for (int z = -Range; z <= Range; ++z)
        {
            for (int x = -Range; x <= Range; ++x)
            {
                var key = next.Value + new Vector2I(x, z);
                if (!sections.ContainsKey(key))
                    sections.Add(key, BuildSection(world, key));
            }
        }
    }

    private static Vector2I SectionAt(Vector2 position)
    {
        return (Vector2I)(position / Size).Floor();
    }

    private static void AddPair(Span<JVecF3> prism, ref int count, Vector2 point)
    {
        prism[count++] = new JVecF3(new Vector3(point.X, -2, point.Y));
        prism[count++] = new JVecF3(new Vector3(point.X, 2, point.Y));
    }

    private Section BuildSection(IWorldSimulationWithPhysics world, Vector2I key)
    {
        var section = new Section();
        var origin = (Vector2)(key * Size);
        for (int z = 0; z <= Count; ++z)
        {
            for (int x = 0; x <= Count; ++x)
                samples[z * (Count + 1) + x] = VentGeology.Sample(key.X * Count + x, key.Y * Count + z);
        }

        try
        {
            for (int z = 0; z < Count; ++z)
            {
                int run = 0;
                for (int x = 0; x <= Count; ++x)
                {
                    int i = z * (Count + 1) + x;
                    float a = samples[i] - VentGeology.SwimmingLevel;
                    float b = samples[i + 1] - VentGeology.SwimmingLevel;
                    float c = samples[i + Count + 1] - VentGeology.SwimmingLevel;
                    float d = x < Count ? samples[i + Count + 2] - VentGeology.SwimmingLevel : -1;

                    // Merge runs of fully solid squares. Only the perimeter needs individual prisms.
                    if (a > 0 && b > 0 && c > 0 && d > 0)
                    {
                        ++run;
                        continue;
                    }

                    if (run > 0)
                    {
                        float half = run * Step * 0.5f;
                        parts.Add((PhysicsShape.CreateBox(new Vector3(half, 2, Step * 0.5f)),
                            new Vector3(x * Step - half, 0, (z + 0.5f) * Step), Quaternion.Identity));
                        run = 0;
                    }

                    if (x == Count || (a < 0 && b < 0 && c < 0 && d < 0))
                        continue;

                    var start = new Vector2(x * Step, z * Step);
                    var end = start + Vector2.One * Step;
                    Clip(section, origin, start, start + Vector2.Right * Step, end, a, b, d);
                    Clip(section, origin, end, start + Vector2.Down * Step, start, d, c, a);
                }
            }

            if (parts.Count > 0)
            {
                using var shape = PhysicsShape.CreateCombinedShapeStatic(parts);
                section.Body = world.CreateStaticBody(shape, new Vector3(origin.X, 0, origin.Y), Quaternion.Identity);
                section.Body.SetEntityReference(Entity.Null);
            }
        }
        finally
        {
            foreach (var part in parts)
                part.Shape.Dispose();

            parts.Clear();
        }

        return section;
    }

    // Clip a consistently wound triangle to the half-space above the swimming plane. The two
    // intersections form an exposed edge. Internal diagonals and section borders never become surfaces.
    private void Clip(Section section, Vector2 origin, Vector2 a, Vector2 b, Vector2 c, float ha, float hb, float hc)
    {
        if (ha < 0 && hb < 0 && hc < 0)
            return;

        Span<Vector2> vertices = stackalloc Vector2[] { a, b, c, a };
        Span<float> heights = stackalloc float[] { ha, hb, hc, ha };
        Span<JVecF3> prism = stackalloc JVecF3[8];
        int count = 0;
        Vector2 exit = default;
        Vector2 enter = default;
        for (int i = 0; i < 3; ++i)
        {
            float h = heights[i];
            float next = heights[i + 1];
            if (h > 0)
                AddPair(prism, ref count, vertices[i]);

            if ((h > 0) == (next > 0))
                continue;

            var point = vertices[i].Lerp(vertices[i + 1], h / (h - next));
            AddPair(prism, ref count, point);
            if (h > 0)
            {
                exit = point;
            }
            else
            {
                enter = point;
            }
        }

        if (exit != enter)
        {
            var edge = enter - exit;
            section.Edges.Add((origin + exit, origin + enter, new Vector2(edge.Y, -edge.X).Normalized()));
        }

        parts.Add((PhysicsShape.CreateConvexHull(prism[..count], 1000, 0.005f), Vector3.Zero, Quaternion.Identity));
    }

    private sealed class Section
    {
        public readonly List<(Vector2 Start, Vector2 End, Vector2 Normal)> Edges = new();
        public NativePhysicsBody? Body;
    }
}
