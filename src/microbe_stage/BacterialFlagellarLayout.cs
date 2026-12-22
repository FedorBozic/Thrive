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

    public static int MotorCount(FlagellarArrangement arrangement)
    {
        return arrangement switch
        {
            FlagellarArrangement.Monotrichous => 1,
            FlagellarArrangement.Lophotrichous => 3,
            FlagellarArrangement.Amphitrichous => 2,
            FlagellarArrangement.Lateral => 4,
            FlagellarArrangement.Amphilophotrichous or FlagellarArrangement.Peritrichous or
                FlagellarArrangement.Equatorial => 6,
            _ => throw new ArgumentOutOfRangeException(nameof(arrangement)),
        };
    }

    public void Dispose()
    {
        surface.Dispose();
    }

    public Transform3D[] Create(FlagellarArrangement arrangement)
    {
        var poses = new Transform3D[MotorCount(arrangement)];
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

        poses[0] = Pose(pole, pole.Normal);
        if (poses.Length == 1)
            return;

        var side = Side(pole.Normal);
        for (int i = 1; i < poses.Length; ++i)
        {
            var offset = i == 1 ? side : -side;
            float spacing = Math.Min(0.4f, shape.HalfWidth * 0.55f);

            // Stay on this cap even if another arm lies across the gap. Narrow tips need closer roots.
            Site? neighbour = null;
            for (int attempt = 0; attempt < 6 && neighbour == null; ++attempt)
            {
                var start = pole.Point + offset * spacing + pole.Normal * 0.01f;
                neighbour = Intersect(start, -pole.Normal, false, Math.Min(0.55f, spacing * 1.5f));
                spacing *= 0.6f;
            }

            var site = neighbour is { } hit ? new Site(hit.Point, -hit.Normal) :
                Extreme((pole.Normal + offset * 0.4f).Normalized());
            poses[i] = Pose(site, (pole.Normal + offset * 0.44f).Normalized());
        }
    }

    private void AddFlanks(Transform3D[] poses)
    {
        for (int row = 0; row < 2; ++row)
        {
            float sign = row == 0 ? -1 : 1;
            var centre = axis * (Extreme(axis * sign).Point.Dot(axis) * 0.38f);
            var side = Side(axis);
            if (shape.IsTube)
            {
                (centre, side) = BacterialTube.For(shape).FlagellarSection(0.5f + sign * 0.18f, shape.HalfWidth);
            }

            for (int i = 0; i < 2; ++i)
            {
                var direction = i == 0 ? side : -side;
                var site = Intersect(centre, direction, !shape.IsTube) ??
                    Extreme((direction + axis * (sign * 0.5f)).Normalized());
                poses[2 * row + i] = Pose(site, direction);
            }
        }
    }

    private void AddBelt(Transform3D[] poses, bool dispersed)
    {
        for (int i = 0; i < poses.Length; ++i)
        {
            float angle = (i + (dispersed ? 0.28f : 0)) * MathF.Tau / poses.Length;
            var horizontal = axis.Rotated(Vector3.Up, angle);
            float latitude = dispersed ? (i % 2 == 0 ? 0.68f : -0.48f) : 0;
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
        if (shape.IsConcave)
        {
            // A helix or an inner spiral cap can point straight at the next turn. Try the
            // nearest clear inclination above or below the body without relocating the motor.
            var lift = direction.Cross(Side(direction));
            for (int i = 0; i <= 8; ++i)
            {
                float angle = ((i + 1) / 2) * 0.34f * (i % 2 == 0 ? 1 : -1);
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
