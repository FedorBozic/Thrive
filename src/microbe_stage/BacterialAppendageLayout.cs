using System;
using Godot;

/// <summary>
///   Computes attachment poses once per resting membrane and pattern. Work in cell-local 3D, before
///   individual scaling and filament motion. A concave cell's origin may be in open water.
/// </summary>
internal sealed class BacterialAppendageLayout : IDisposable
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

    public BacterialAppendageLayout(MembranePointData membrane)
    {
        shape = membrane.Morphology;
        surface = membrane.GeneratedMesh.GenerateTriangleMesh();
        diameter = membrane.GeneratedMesh.GetAabb().Size.Length() + 1;
        using var arrays = membrane.GeneratedMesh.SurfaceGetArrays(membrane.SurfaceIndex);
        vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
        indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
        axis = FlagellarDistribution.PoleAxis(shape);
    }

    public void Dispose()
    {
        surface.Dispose();
    }

    /// <summary>
    ///   Choose the requested part of the swimming silhouette, then seat the collar in the
    ///   tangent plane there. The membrane normal sets both the sheath and firing direction.
    /// </summary>
    public Transform3D[] InjectorSites(InjectorUpgrades settings, ReadOnlySpan<Transform3D> motors,
        ReadOnlySpan<Transform3D> pili)
    {
        var sites = new Transform3D[settings.Abundance];

        // Opposing sheaths need space in the centre, especially across a narrow rod.
        float length = sites.Length == 1 ? Math.Min(shape.Radius * 0.7f, shape.HalfWidth * 1.3f) :
            Math.Min(shape.Radius, shape.HalfWidth) * (0.70f - 0.02f * sites.Length);
        for (int i = 0; i < sites.Length; ++i)
        {
            var (root, aim) = InjectorPort(settings, i);
            sites[i] = FitInjector(root, aim, length, sites.AsSpan(0, i), motors, pili);
        }

        return sites;
    }

    public Transform3D[] Create(FlagellarDistribution distribution, bool frontPole, bool staggerMotors,
        ReadOnlySpan<Transform3D> motors)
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
                AddBelt(poses, arrangement == FlagellarArrangement.Peritrichous, !staggerMotors);
                break;
            default:
            {
                int poles = arrangement is FlagellarArrangement.Amphitrichous or
                    FlagellarArrangement.Amphilophotrichous ? 2 : 1;
                int size = poses.Length / poles;
                for (int i = 0; i < poles; ++i)
                    AddPole(poses.AsSpan(i * size, size), i == 0 && !frontPole);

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

            if (!motors.IsEmpty)
                poses[i] = MovePastMotors(poses[i], occupied, motors);

            // Stagger rotating motors. A pilus keeps its inherited bend in the local tangent plane.
            var basis = poses[i].Basis;
            if (staggerMotors)
                basis = basis.Rotated(-basis.Z, i * 2.4f);

            poses[i].Basis = basis.Scaled(Vector3.One * Constants.DEFAULT_HEX_SIZE);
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

    // Reserve the rotating coil's entire sweep, independent of its instantaneous phase or
    // clade. A hook is narrower close to the root. Leave room for the pilus collar and bend.
    private static float MotorPenalty(Transform3D pose, ReadOnlySpan<Transform3D> motors)
    {
        float penalty = 0;
        var step = -pose.Basis.Z * (BacterialPilus.EditorReach / 6);
        foreach (ref readonly var motor in motors)
        {
            var axis = -motor.Basis.Z / Constants.DEFAULT_HEX_SIZE;
            var flat = new Vector2(axis.X, axis.Z);
            float inverse = 1 / Math.Max(0.0001f, flat.LengthSquared());
            var point = pose.Origin - motor.Origin;
            for (int i = 0; i <= 6; ++i, point += step)
            {
                float along = Math.Clamp(point.Dot(axis), 0, BacterialFlagellum.MaximumReach);
                float clearance = 0.38f + 0.38f * Math.Clamp((along - 0.42f) / 0.5f, 0, 1);
                if (point.DistanceSquaredTo(axis * along) < clearance * clearance)
                    return float.PositiveInfinity;

                // In the overhead camera, a fibre directly above a motor can look like part
                // of its shaft. Prefer a visible gap when the shape has room for one.
                if (i % 3 != 0)
                    continue;

                var offset = new Vector2(point.X, point.Z);
                var length = Math.Clamp(offset.Dot(flat) * inverse, 0, BacterialFlagellum.MaximumReach);
                float gap = offset.DistanceSquaredTo(flat * length);
                penalty = Math.Max(penalty, 2 * (0.18f + 0.04f * i - gap));
            }
        }

        return penalty;
    }

    private static float InjectorPenalty(Vector3 point, Vector3 aim, float length, ReadOnlySpan<Transform3D> occupied,
        ReadOnlySpan<Transform3D> motors, ReadOnlySpan<Transform3D> pili)
    {
        float penalty = 0;

        // Reserve the visible stroke as well as the collar. A projected gap helps the player
        // distinguish the spike from a pilus or a rotating coil in the overhead camera.
        for (int i = 0; i <= 3; ++i)
        {
            var sample = point + aim * (i * length * 0.2f);
            foreach (ref readonly var motor in motors)
            {
                var direction = -motor.Basis.Z / Constants.DEFAULT_HEX_SIZE;
                float along = Math.Clamp((sample - motor.Origin).Dot(direction), 0, BacterialFlagellum.MaximumReach);
                float sweep = 0.38f + 0.38f * Math.Clamp((along - 0.42f) / 0.5f, 0, 1);
                penalty += GapPenalty(sample - motor.Origin - direction * along, sweep);
            }

            foreach (ref readonly var fibre in pili)
            {
                var direction = -fibre.Basis.Z / Constants.DEFAULT_HEX_SIZE;
                float along = Math.Clamp((sample - fibre.Origin).Dot(direction), 0, BacterialPilus.EditorReach);
                penalty += GapPenalty(sample - fibre.Origin - direction * along, 0.32f);
            }
        }

        foreach (ref readonly var other in occupied)
        {
            // Two collars can be far apart but point their sheaths through each other.
            var shaft = other.Basis.Z;
            float inverse = 1 / shaft.LengthSquared();
            for (int i = 0; i <= 5; ++i)
            {
                var offset = point - other.Origin - aim * (length * i / 5);
                float along = Math.Clamp(offset.Dot(shaft) * inverse, 0, 1);
                penalty += GapPenalty(offset - shaft * along, length * 0.22f);
            }
        }

        // From above, a motor or pilus on the upper surface can hide a sheath underneath it.
        // Prefer a clear view of the loaded ribs when the surrounding membrane has room.
        var flat = new Vector2(aim.X, aim.Z);
        float inverseLength = 1 / Math.Max(0.0001f, flat.LengthSquared());
        foreach (ref readonly var motor in motors)
            penalty += CollarOverlap(point - motor.Origin);

        foreach (ref readonly var fibre in pili)
            penalty += CollarOverlap(point - fibre.Origin);

        return penalty;

        float CollarOverlap(Vector3 offset)
        {
            var delta = new Vector2(offset.X, offset.Z);
            float along = Math.Clamp(delta.Dot(flat) * inverseLength, 0, length);
            return 8 * Math.Max(0, 0.33f * 0.33f - delta.DistanceSquaredTo(flat * along));
        }

        static float GapPenalty(Vector3 offset, float gap)
        {
            float horizontal = offset.X * offset.X + offset.Z * offset.Z;
            return 100 * Math.Max(0, gap * gap - offset.LengthSquared()) +
                4 * Math.Max(0, gap * gap * 1.4f - horizontal);
        }
    }

    private (Site Root, Vector3 Aim) InjectorPort(InjectorUpgrades settings, int index)
    {
        var pattern = settings.Arrangement;
        int count = settings.Abundance;
        float width = settings.Spread * 0.01f;
        var forward = Vector3.Forward.Rotated(Vector3.Up, float.DegreesToRadians(settings.Rotation));
        if (pattern == InjectorArrangement.Lateral)
        {
            int pairs = count / 2;
            float row = pairs == 1 ? 0 : 1 - 2.0f * (index / 2) / (pairs - 1);
            var across = Side(forward) * (index % 2 == 0 ? 1 : -1);
            float extent = Extreme(forward * (row < 0 ? -1 : 1)).Point.Dot(forward);
            var centre = forward * (Math.Abs(row) * (0.22f + 0.56f * width) * extent);
            return (Intersect(centre, across, true) ?? Extreme(across), across);
        }

        if (pattern is InjectorArrangement.Equatorial or InjectorArrangement.Peritrichous)
        {
            bool stagger = pattern == InjectorArrangement.Peritrichous;
            float angle = MathF.Tau * (index + (stagger ? 0.35f : 0)) / count;
            if (!stagger)
                angle -= (1 - width) * 0.8f * MathF.Sin(angle);

            var direction = forward.Rotated(Vector3.Up, angle);
            var centre = Vector3.Zero;
            if (shape.IsRod)
                centre = axis * (direction.Dot(axis) * (shape.HalfLength - shape.HalfWidth));

            if (stagger)
                centre.Y = (index % 2 == 0 ? 1 : -1) * shape.HalfHeight * (0.08f + 0.42f * width);

            return (Intersect(centre, direction, true) ?? Extreme(direction), direction);
        }

        // Start at the centre of a fan, then alternate sides. Give the forward fan first
        // choice when several ports could fire on the same tick.
        int fan = pattern == InjectorArrangement.Bipolar ? count / 2 : count;
        var pole = pattern == InjectorArrangement.RearPolar || index >= fan ? -forward : forward;
        int slot = index % fan;
        int step = slot % 2 == 0 ? slot + 1 - fan % 2 : -(slot + fan % 2);
        float offset = step * (0.32f + 0.95f * width) / Math.Max(1, fan - 1);
        var aim = pole.Rotated(Vector3.Up, offset);
        var tip = Extreme(aim);

        // A rounded pole can fall between vertices. Interpolate the centre of the cap
        // unless the ray passes into a notch or misses the leading branch altogether.
        if (Intersect(Vector3.Zero, aim, true) is { } centreHit &&
            (tip.Point - centreHit.Point).Dot(aim) < shape.HalfWidth * 0.01f)
        {
            return (centreHit, aim);
        }

        return (tip, aim);
    }

    private Transform3D FitInjector(Site preferred, Vector3 aim, float length, ReadOnlySpan<Transform3D> occupied,
        ReadOnlySpan<Transform3D> motors, ReadOnlySpan<Transform3D> pili)
    {
        // Test the requested site first. On crowded caps search actual vertices, keeping
        // the outside stroke clear and the whole sheath inside this branch of the cell.
        float best = float.PositiveInfinity;
        var chosen = preferred;
        float size = length;
        for (int i = -1; i < vertices.Length && best > 0; ++i)
        {
            var point = i < 0 ? preferred.Point : vertices[i];
            float score = point.DistanceSquaredTo(preferred.Point);
            if (score >= best)
                continue;

            var outward = (i < 0 ? preferred.Normal : normals[i]).Normalized();
            float alignment = outward.Dot(aim);
            if (alignment < 0.3f || Crowded(point, occupied) || Crowded(point, motors) || Crowded(point, pili))
            {
                continue;
            }

            // Prefer a port that can actually hit another cell in the swimming plane.
            score += length * length * (1 - alignment + 4 * Math.Max(0, Math.Abs(outward.Y) - 0.35f));
            if (score >= best)
                continue;

            score += InjectorPenalty(point, outward, length, occupied, motors, pili);
            if (score >= best)
                continue;

            // Use the first exit through the tissue, including the inner wall of a ring.
            var exit = Intersect(point - outward * 0.004f, -outward, false);
            if (exit == null)
                continue;

            float scale = Math.Min(length, point.DistanceTo(exit.Value.Point) * 0.65f);
            if (scale < 0.05f || Intersect(point + outward * 0.004f, outward, false, scale * 0.6f) != null)
                continue;

            score += 2 * (length - scale) * (length - scale);
            if (score >= best)
                continue;

            best = score;
            chosen = new Site(point, outward);
            size = scale;
        }

        return new Transform3D(Basis.LookingAt(chosen.Normal).Scaled(Vector3.One * size), chosen.Point);
    }

    private Transform3D MovePastMotors(Transform3D original, ReadOnlySpan<Transform3D> occupied,
        ReadOnlySpan<Transform3D> motors)
    {
        // Preserve the motor positions used for propulsion. Pick the nearest clear patch
        // of actual membrane, favouring normals on the same cap or flank as the requested site.
        var chosen = original;
        float best = MotorPenalty(original, motors);
        if (best == 0)
            return original;

        for (int i = 0; i < vertices.Length; ++i)
        {
            float score = vertices[i].DistanceSquaredTo(original.Origin) +
                0.5f * (1 + original.Basis.Z.Dot(normals[i]));
            if (score >= best || Crowded(vertices[i], occupied))
                continue;

            // Avoid stacking several displaced collars along the same edge.
            foreach (ref readonly var other in occupied)
            {
                var offset = other.Origin - vertices[i];
                score += 2 * Math.Max(0, 0.14f - offset.LengthSquared());
                score += Math.Max(0, 0.12f - offset.X * offset.X - offset.Z * offset.Z);
            }

            if (score >= best)
                continue;

            var candidate = Pose(new Site(vertices[i], normals[i]), normals[i]);
            score += MotorPenalty(candidate, motors);
            if (score >= best)
                continue;

            best = score;
            chosen = candidate;
        }

        return chosen;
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

    private void AddBelt(Transform3D[] poses, bool dispersed, bool pili)
    {
        for (int i = 0; i < poses.Length; ++i)
        {
            float angle = (i + (dispersed ? 0.28f : 0)) * MathF.Tau / poses.Length;

            // Full spread is an evenly spaced belt. Narrowing it gathers the motors towards the rear.
            if (!dispersed)
                angle -= (1 - spread) * 0.85f * MathF.Sin(angle);

            var horizontal = axis.Rotated(Vector3.Up, angle);
            float latitude = dispersed ? (i % 2 == 0 ? 0.68f : -0.48f) * (0.25f + 1.5f * spread) : 0;

            // Stagger the two rows on a loop relative to the tube, never across the central aperture.
            var centre = shape.IsRing ?
                horizontal * (BacterialShell.For(shape).RingRadius * shape.HalfWidth) : Vector3.Zero;

            // Rays from the centre of a long rod all leave near its waist. Sample dispersed
            // pili along the whole capsule, following the centreline on curved bodies.
            bool localSection = pili && dispersed && shape.IsTube;
            if (localSection)
            {
                var section = BacterialTube.For(shape).FlagellarSection(0.5f + 0.48f * MathF.Cos(angle),
                    shape.HalfWidth);
                centre = section.Centre;
                var tangent = Vector3.Up.Cross(section.Side);
                horizontal = tangent.Rotated(Vector3.Up, angle);
            }
            else if (pili && dispersed && shape.IsRod)
            {
                centre = axis * (MathF.Cos(angle) * (shape.HalfLength - shape.HalfWidth));
            }

            var direction = (horizontal + Vector3.Up * latitude).Normalized();
            var site = Intersect(centre, direction, !localSection) ?? Extreme(direction);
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
