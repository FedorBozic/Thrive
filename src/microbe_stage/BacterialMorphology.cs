using System;
using System.Collections.Generic;
using Godot;

/// <summary>
///   Builds a convex envelope around the occupied hexes so rendering and the single-body collision hull agree.
/// </summary>
public static class BacterialMorphology
{
    // A multiple of six keeps the sampling directions aligned with every rotation of the hex grid.
    private const int Samples = 48;

    /// <summary>
    ///   Base radius for environmental interactions before applying directional shape effects.
    /// </summary>
    public static float EnvironmentalRadius(ReadOnlySpan<Vector2> hexes)
    {
        float radiusSquared = 0;
        foreach (var hex in hexes)
            radiusSquared = Math.Max(radiusSquared, hex.LengthSquared());

        return MathF.Sqrt(radiusSquared) + Constants.MEMBRANE_ROOM_FOR_ORGANELLES;
    }

    /// <summary>
    ///   Wild colonies grow outwards from a central leader. Round cells form a ring around it or a gently
    ///   curved chain. Rods stack broadside to form a filament with the individual cells as its segments.
    /// </summary>
    public static Vector3 ColonyOffset(MembranePointData membrane, int index, int memberCount, bool compact)
    {
        bool round = membrane.Hydrodynamics == null;
        bool cluster = round && compact;
        var longAxis = membrane.Hydrodynamics?.Axis ?? Vector3.Right;
        var direction = new Vector2(-longAxis.Z, longAxis.X);
        if (cluster)
            direction = Vector2.FromAngle((index - 1) * MathF.Tau / (memberCount - 1));

        // Use the actual projected thickness, including edits to elongation and taper. A little overlap
        // keeps neighbouring membranes in contact during their independent surface motion.
        float low = float.MaxValue;
        float high = float.MinValue;
        foreach (var vertex in membrane.Vertices2D.AsSpan(0, membrane.VertexCount))
        {
            float distance = vertex.Dot(direction);
            low = Math.Min(low, distance);
            high = Math.Max(high, distance);
        }

        float spacing = (high - low) * Constants.BACTERIA_CELL_SCALE * (round ? 0.965f : 0.90f);
        var step = new Vector3(direction.X, 0, direction.Y) * spacing;
        if (cluster)
            return step;

        int rank = (index + 1) / 2;

        // Keep long chains within the joint solver's alignment and spacing limits.
        float bow = round ? Math.Min(0.055f, 0.20f / Math.Max(1, memberCount / 2)) : 0.017f;
        float along = 0;
        for (int i = 1; i <= rank; ++i)
        {
            float rise = bow * (2 * i - 1);
            along += MathF.Sqrt(1 - rise * rise);
        }

        return step * (index % 2 == 0 ? -along : along) + longAxis * (spacing * bow * rank * rank);
    }

    // Longer chains waste thrust turning and coordinating the outer cells. Maintaining adhesive
    // material and repairing links becomes increasingly expensive per cell as the span increases.
    public static float MotilityFactor(int count)
    {
        return 1 / (1 + 0.10f * (count - 1) + 0.005f * (count - 1) * (count - 1));
    }

    public static float MaintenanceFactor(int count)
    {
        return 1 + 0.02f * (count - 1) + 0.006f * (count - 1) * (count - 1);
    }

    public static void Generate(ReadOnlySpan<Vector2> hexes, List<Vector2> outline,
        MorphologySettings morphology = default)
    {
        if (hexes.IsEmpty)
            throw new ArgumentException("A bacterial outline needs at least one hex", nameof(hexes));

        outline.Clear();
        var center = Vector2.Zero;
        foreach (var hex in hexes)
            center += hex;

        center /= hexes.Length;

        // Major axis of the 2D covariance matrix. Compact layouts have no preferred direction.
        float difference = 0;
        float product = 0;
        float trace = 0;
        foreach (var hex in hexes)
        {
            var p = hex - center;
            difference += p.X * p.X - p.Y * p.Y;
            product += 2 * p.X * p.Y;
            trace += p.LengthSquared();
        }

        var axis = Vector2.FromAngle(0.5f * MathF.Atan2(product, difference));
        float elongation = new Vector2(difference, product).Length() / Math.Max(trace, 0.001f);
        float halfLength = 0;
        float halfWidth = 0;
        foreach (var hex in hexes)
        {
            halfLength = Math.Max(halfLength, Math.Abs(axis.Dot(hex - center)));
            halfWidth = Math.Max(halfWidth, Math.Abs(axis.Cross(hex - center)));
        }

        // Rows keep parallel flanks. Broader middles allow a gradual taper towards the poles.
        float taper = 0.95f * elongation * Math.Min(1, halfWidth) / Math.Max(1, halfLength * halfLength);
        Span<Vector2> normals = stackalloc Vector2[Samples];
        Span<float> support = stackalloc float[Samples];
        Span<float> baseline = stackalloc float[Samples];

        for (int i = 0; i < Samples; ++i)
        {
            var normal = Vector2.FromAngle(-MathF.Tau * i / Samples);
            normals[i] = normal;
            float extent = float.NegativeInfinity;
            float original = float.NegativeInfinity;

            foreach (var hex in hexes)
            {
                var p = hex - center;
                float along = p.Dot(axis);
                float distance = p.Dot(normal) + Constants.MEMBRANE_ROOM_FOR_ORGANELLES;
                original = Math.Max(original, distance);
                extent = Math.Max(extent, distance - taper * along * along);
            }

            // Two adjacent hexes form an oval before longer rows develop straight sides.
            if (hexes.Length == 2)
            {
                const float radius = Constants.MEMBRANE_ROOM_FOR_ORGANELLES;
                float alignment = normal.Dot(axis);
                extent = MathF.Sqrt(radius * radius + alignment * alignment * halfLength * (2 * radius + halfLength));
            }

            support[i] = extent;
            baseline[i] = original;
        }

        // Soften the shoulders of broad layouts by blending neighbouring support directions.
        // This preserves convexity. Limit the blend on large layouts to keep end hexes enclosed.
        if (halfWidth > 0.1f)
        {
            float weight = Math.Min(0.16f, 0.7f / halfLength);
            Span<float> originalSupport = stackalloc float[Samples];
            support.CopyTo(originalSupport);
            for (int i = 0; i < Samples; ++i)
            {
                for (int j = 1; j <= 2; ++j)
                {
                    support[i] += weight * (originalSupport[(i + j) % Samples] +
                        originalSupport[(i + Samples - j) % Samples] - 2 * originalSupport[i]);
                }
            }
        }

        // Intersect successive supporting lines to build a clockwise polygon.
        Span<Vector2> corners = stackalloc Vector2[Samples];
        float area = 0;
        float originalArea = 0;
        var previous = Corner(normals, support, Samples - 1);
        var reference = Corner(normals, baseline, Samples - 1);
        for (int i = 0; i < Samples; ++i)
        {
            var point = Corner(normals, support, i);
            var original = Corner(normals, baseline, i);
            area += point.Cross(previous);
            originalArea += original.Cross(reference);
            corners[i] = point;
            previous = point;
            reference = original;
        }

        // Restore the untapered area, then trade width for length without changing mass. Bound the
        // displacement on both axes to preserve clearance for the hexes.
        float scale = MathF.Sqrt(originalArea / area);
        float extentSum = halfLength + Constants.MEMBRANE_ROOM_FOR_ORGANELLES + halfWidth;
        float extension = float.Lerp(1.35f, 0.64f, Math.Min(1, halfWidth));
        float stretch = 1 + elongation * Math.Min(0.26f, extension / extentSum);
        for (int i = 0; i < Samples; ++i)
        {
            var p = corners[i] * scale;
            var axial = axis * p.Dot(axis);
            corners[i] = center + axial * stretch + (p - axial) / stretch;
        }

        if (morphology != default)
        {
            // A round cell has no principal direction. Use the editor's forward axis in that case.
            if (elongation < 0.05f)
            {
                axis = Vector2.Down;
            }
            else if (axis.Y < -0.001f || (Math.Abs(axis.Y) <= 0.001f && axis.X < 0))
            {
                axis = -axis;
            }

            ApplyMorphology(corners, center, axis, normals, baseline, originalArea, morphology);
        }

        // Straight flanks also need attachment points for external organelles and vertices for shader motion.
        for (int i = 0; i < Samples; ++i)
        {
            var a = corners[i];
            var b = corners[(i + 1) % Samples];
            int divisions = Math.Max(1, (int)MathF.Ceiling(a.DistanceTo(b) / 0.55f));
            for (int j = 0; j < divisions; ++j)
                outline.Add(a.Lerp(b, j / (float)divisions));
        }
    }

    private static void ApplyMorphology(Span<Vector2> corners, Vector2 center, Vector2 axis,
        ReadOnlySpan<Vector2> normals, ReadOnlySpan<float> baseline, float originalArea, MorphologySettings settings)
    {
        var side = axis.Orthogonal();
        float length = 0;
        float width = 0;
        foreach (var point in corners)
        {
            length = Math.Max(length, Math.Abs((point - center).Dot(axis)));
            width = Math.Max(width, Math.Abs((point - center).Dot(side)));
        }

        // Stretch trades width for length. Taper narrows both poles and curvature bows them to the same side.
        // Negative values shorten a rod or broaden a cell that already starts round.
        float stretch = settings.Elongation < 0 ?
            float.Lerp(1, Math.Clamp(MathF.Sqrt(width / length), 0.55f, 0.75f), -settings.Elongation * 0.01f) :
            1 + settings.Elongation * 0.008f;

        for (int i = 0; i < Samples; ++i)
        {
            var p = corners[i] - center;
            float along = p.Dot(axis);
            float fraction = along / length;
            float pole = fraction * fraction;
            float across = p.Dot(side) * (1 - settings.Taper * 0.006f * pole);
            across += width * settings.Curvature * 0.0065f * (pole - 0.35f);
            corners[i] = axis * (along * stretch) + side * (across / stretch);
        }

        // Rebuild a convex support envelope after bending. The small offset rounds sharp tips and keeps
        // neighbouring intersections distinct when several directions touch the same vertex.
        Span<float> support = stackalloc float[Samples];
        for (int i = 0; i < Samples; ++i)
        {
            float extent = float.NegativeInfinity;
            foreach (var point in corners)
                extent = Math.Max(extent, normals[i].Dot(point));

            support[i] = extent + 0.14f;
        }

        float area = 0;
        var previous = Corner(normals, support, Samples - 1);
        for (int i = 0; i < Samples; ++i)
        {
            var point = Corner(normals, support, i);
            area += point.Cross(previous);
            previous = point;
        }

        // Prefer constant area, but always leave room for the actual organelles. The maximum of the
        // two supports is the convex hull of the requested shape and the protected hexes.
        float scale = MathF.Sqrt(originalArea / area);
        for (int i = 0; i < Samples; ++i)
        {
            float minimum = baseline[i] - Constants.MEMBRANE_ROOM_FOR_ORGANELLES + 1.05f;
            support[i] = Math.Max(minimum, support[i] * scale);
        }

        for (int i = 0; i < Samples; ++i)
            corners[i] = center + Corner(normals, support, i);
    }

    private static Vector2 Corner(ReadOnlySpan<Vector2> normals, ReadOnlySpan<float> distances, int index)
    {
        int next = (index + 1) % Samples;
        var a = normals[index];
        var b = normals[next];
        return (b * distances[index] - a * distances[next]).Orthogonal() / a.Cross(b);
    }
}
