using System;
using Godot;

/// <summary>
///   Computes motor poses once per resting membrane and pattern. Work in cell-local 3D, before
///   individual scaling and filament motion. A concave cell's origin may be in open water.
/// </summary>
internal sealed class BacterialFlagellarLayout : IDisposable
{
    private readonly MorphologySettings shape;
    private readonly Vector3[] vertices;
    private readonly Vector3[] normals;
    private readonly int[] indices;
    private readonly Vector3 axis;
    private readonly TriangleMesh surface;
    private readonly float diameter;

    private float spread;
    private float inclination;

    public BacterialFlagellarLayout(MembranePointData membrane)
    {
        shape = membrane.Morphology;
        surface = membrane.GeneratedMesh.GenerateTriangleMesh();
        diameter = membrane.GeneratedMesh.GetAabb().Size.Length() + 1;
        using var arrays = membrane.GeneratedMesh.SurfaceGetArrays(membrane.SurfaceIndex);
        vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
        indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
        axis = shape.Elongation < 0 || shape.Form == BacterialForm.TwinStalks ? Vector3.Right : Vector3.Back;
    }

    public void Dispose()
    {
        surface.Dispose();
    }

    public Transform3D[] Create(FlagellarDistribution distribution)
    {
        var arrangement = distribution.Arrangement;
        spread = distribution.Spread * 0.01f;
        inclination = float.DegreesToRadians(distribution.Inclination);
        var poses = new Transform3D[distribution.Abundance];
        switch (arrangement)
        {
            case FlagellarArrangement.Lateral:
                AddFlanks(poses);
                break;
            case FlagellarArrangement.Equatorial:
            case FlagellarArrangement.Peritrichous:
                AddBelt(poses, arrangement == FlagellarArrangement.Peritrichous);
                break;
            default:
            {
                int poles = arrangement is FlagellarArrangement.Amphitrichous or
                    FlagellarArrangement.Amphilophotrichous ? 2 : 1;
                int size = poses.Length / poles;
                for (int i = 0; i < poles; ++i)
                    AddPole(poses.AsSpan(i * size, size), i == 0);

                break;
            }
        }

        for (int i = 0; i < poses.Length; ++i)
        {
            // Several rays can pass through the same opening and fall back to a common tip.
            // Slide crowded motors to the nearest free point on the same side of the mesh.
            var occupied = poses.AsSpan(0, i);
            if (Crowded(poses[i].Origin, occupied))
                poses[i] = Separate(poses[i], occupied);

            // Rotate the local cross section to stagger motor phases while sharing one material.
            poses[i].Basis = poses[i].Basis.Rotated(-poses[i].Basis.Z, i * 2.4f).Scaled(
                Vector3.One * Constants.DEFAULT_HEX_SIZE);
        }

        return poses;
    }

    private static Vector3 Side(Vector3 axis)
    {
        return (Math.Abs(axis.Y) > 0.95f ? Vector3.Right : Vector3.Up).Cross(axis).Normalized();
    }

    private static bool Crowded(Vector3 point, ReadOnlySpan<Transform3D> occupied)
    {
        foreach (ref readonly var other in occupied)
        {
            if (other.Origin.DistanceSquaredTo(point) < 0.12f * 0.12f)
                return true;
        }

        return false;
    }

    private Transform3D Separate(Transform3D pose, ReadOnlySpan<Transform3D> occupied)
    {
        float best = float.PositiveInfinity;
        var direction = -pose.Basis.Z;
        int closest = -1;
        for (int i = 0; i < vertices.Length; ++i)
        {
            float facing = direction.Dot(normals[i]);
            float score = vertices[i].DistanceSquaredTo(pose.Origin) + 0.2f * (1 - facing);
            if (facing < 0 || score >= best || Crowded(vertices[i], occupied))
                continue;

            closest = i;
            best = score;
        }

        if (closest < 0)
            return pose;

        return Pose(new Site(vertices[closest], normals[closest]), normals[closest]);
    }

    private void AddPole(Span<Transform3D> poses, bool rear)
    {
        Site pole;
        if (shape.IsTube)
        {
            // BacterialTube emits its two cap vertices last. In a spiral, one is inside the coil.
            var index = vertices.Length - (rear ? 1 : 2);
            pole = new Site(vertices[index], normals[index]);
        }
        else
        {
            pole = Extreme(rear ? axis : -axis);
        }

        // Two motors straddle the pole. Larger tufts grow on a ring with a central motor
        // for odd counts. The inherited three-motor tuft keeps its flat fan.
        var side = Side(pole.Normal);
        var up = pole.Normal.Cross(side);
        int centre = poses.Length % 2;
        if (centre == 1)
            poses[0] = Pose(pole, pole.Normal);

        for (int i = centre; i < poses.Length; ++i)
        {
            float angle = MathF.Tau * (i - centre) / (poses.Length - centre);
            var offset = side * MathF.Cos(angle) + up * MathF.Sin(angle);
            float spacing = Math.Min(0.4f, shape.HalfWidth * 0.55f) * (0.6f + spread * 0.8f);

            // Stay on this cap even if another arm lies across the gap. Narrow tips need closer roots.
            Site? neighbour = null;
            for (int attempt = 0; attempt < 9 && neighbour == null; ++attempt)
            {
                var start = pole.Point + offset * spacing + pole.Normal * 0.01f;
                neighbour = Intersect(start, -pole.Normal, false, Math.Min(0.55f, spacing * 1.5f));
                spacing *= 0.6f;
            }

            var site = neighbour is { } hit ? new Site(hit.Point, -hit.Normal) :
                Extreme((pole.Normal + offset * 0.4f).Normalized());
            poses[i] = Pose(site, (pole.Normal + offset * (0.08f + 0.72f * spread)).Normalized());
        }
    }

    private void AddFlanks(Transform3D[] poses)
    {
        int pairs = poses.Length / 2;
        float low = Extreme(-axis).Point.Dot(axis);
        float high = Extreme(axis).Point.Dot(axis);
        for (int row = 0; row < pairs; ++row)
        {
            float position = 2.0f * row / (pairs - 1) - 1;
            float fraction = 0.5f + position * (0.075f + 0.23f * spread);
            var centre = axis * float.Lerp(low, high, fraction);
            var side = Side(axis);
            if (shape.IsTube)
            {
                (centre, side) = BacterialTube.For(shape).FlagellarSection(
                    0.5f + position * (0.06f + 0.24f * spread), shape.HalfWidth);
            }

            for (int i = 0; i < 2; ++i)
            {
                var direction = i == 0 ? side : -side;
                var site = Intersect(centre, direction, !shape.IsTube) ??
                    Extreme((direction + axis * (position * 0.5f)).Normalized());
                poses[2 * row + i] = Pose(site, direction);
            }
        }
    }

    private void AddBelt(Transform3D[] poses, bool dispersed)
    {
        for (int i = 0; i < poses.Length; ++i)
        {
            float angle = (i + (dispersed ? 0.28f : 0)) * MathF.Tau / poses.Length;

            // Full spread is an evenly spaced belt. Narrowing it gathers the motors towards the rear.
            if (!dispersed)
                angle -= (1 - spread) * 0.85f * MathF.Sin(angle);

            var horizontal = axis.Rotated(Vector3.Up, angle);
            float latitude = dispersed ? (i % 2 == 0 ? 0.68f : -0.48f) * (0.25f + 1.5f * spread) : 0;
            var direction = (horizontal + Vector3.Up * latitude).Normalized();

            // Stagger the two rows on a loop relative to the tube, never across the central aperture.
            var centre = shape.IsRing ?
                horizontal * (BacterialShell.For(shape).RingRadius * shape.HalfWidth) : Vector3.Zero;
            var site = Intersect(centre, direction, true) ?? Extreme(direction);
            poses[i] = Pose(site, direction);
        }
    }

    private Transform3D Pose(Site site, Vector3 aim)
    {
        var direction = (site.Normal + aim * 1.5f).Normalized();
        if (shape.IsConcave || inclination != 0)
        {
            // Try the requested elevation first. Reduce it where the shaft would enter the cell,
            // then try the other side of the plane for a spiral or a neighbouring branch.
            var lift = direction.Cross(Side(direction));
            for (int i = inclination == 0 ? 4 : 0; i <= 12; ++i)
            {
                float angle = i < 4 ? inclination * (1 - i * 0.25f) :
                    ((i - 3) / 2) * 0.34f * (i % 2 == 0 ? 1 : -1);
                var candidate = direction * MathF.Cos(angle) + lift * MathF.Sin(angle);
                if (site.Normal.Dot(candidate) < 0.12f || Blocked(site.Point, candidate))
                    continue;

                direction = candidate;
                break;
            }
        }

        var side = Side(direction);
        return new Transform3D(new Basis(-side, direction.Cross(side), -direction), site.Point);
    }

    private bool Blocked(Vector3 root, Vector3 direction)
    {
        if (HitsSurface(root + direction * 0.02f))
            return true;

        // Check the sweep of the full-width filament beyond its narrow hook.
        var across = Side(direction) * 0.43f;
        var up = direction.Cross(across);
        var start = root + direction * 0.75f;
        return HitsSurface(start + across) || HitsSurface(start - across) ||
            HitsSurface(start + up) || HitsSurface(start - up);

        bool HitsSurface(Vector3 origin)
        {
            using var hit = surface.IntersectRay(origin, direction);
            return hit.Count > 0;
        }
    }

    private Site Extreme(Vector3 direction)
    {
        int best = 0;
        float maximum = float.NegativeInfinity;
        for (int i = 0; i < vertices.Length; ++i)
        {
            var point = vertices[i];

            // Prefer the centre of a broad face when several points have the same projection.
            float score = point.Dot(direction) - 0.01f * point.Cross(direction).Length();
            if (score <= maximum)
                continue;

            maximum = score;
            best = i;
        }

        var normal = normals[best];
        return new Site(vertices[best], normal.Dot(direction) < 0 ? -normal : normal);
    }

    // Interpolate the actual mesh normals, including the twist of the band and the pitch of a helix.
    // A ray from a tube centre needs the first exit. Cast backwards for the last exit across a gap.
    private Site? Intersect(Vector3 start, Vector3 direction, bool farthest, float limit = float.PositiveInfinity)
    {
        var end = start + direction * Math.Min(limit, diameter);
        using var hit = farthest ? surface.IntersectSegment(end, start) : surface.IntersectSegment(start, end);
        if (hit.Count == 0)
            return null;

        var point = hit["position"].AsVector3();
        int face = hit["face_index"].AsInt32() * 3;
        int a = indices[face];
        int b = indices[face + 1];
        int c = indices[face + 2];
        var weights = Geometry3D.GetTriangleBarycentricCoords(point, vertices[a], vertices[b], vertices[c]);
        var normal = (normals[a] * weights.X + normals[b] * weights.Y + normals[c] * weights.Z).Normalized();
        return new Site(point, normal.Dot(direction) < 0 ? -normal : normal);
    }

    private readonly record struct Site(Vector3 Point, Vector3 Normal);
}
