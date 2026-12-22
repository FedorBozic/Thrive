using System;
using System.Collections.Generic;
using Godot;

/// <summary>
///   Builds a convex envelope from inherited dimensions so rendering and the single-body collision hull agree.
/// </summary>
public static class BacterialMorphology
{
    internal const float TaperPerStep = 0.006f;
    internal const float BowPerStep = 0.0065f;

    // Sample both axes and both poles symmetrically.
    private const int Samples = 48;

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
        // A small tilt exposes a much greater projected thickness on a long rod.
        float bow = round ?
            Math.Min(0.055f, 0.20f / Math.Max(1, memberCount / 2)) :
            0.03f / (Math.Max(1, memberCount - 1) * membrane.Morphology.AspectRatio);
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
        // Keep the first few links affordable even for low-output cells. Long chains still pay
        // progressively more per member. This multiplier is shared with live osmoregulation.
        return 1 + 0.01f * (count - 1) + 0.0025f * (count - 1) * (count - 1);
    }

    /// <summary>
    ///   Sample a capsule along its spine, then intersect supporting planes to keep the membrane
    ///   convex for the physics hull. Curvature is a bow, independent of the direction of elongation.
    /// </summary>
    public static void Generate(List<Vector2> outline, MorphologySettings morphology = default)
    {
        outline.Clear();
        Span<Vector2> normals = stackalloc Vector2[Samples];
        Span<float> support = stackalloc float[Samples];
        Span<Vector2> corners = stackalloc Vector2[Samples];
        var axis = morphology.Elongation < 0 ? Vector2.Right : Vector2.Down;
        var side = axis.Orthogonal();
        float width = morphology.HalfWidth;
        float length = width * morphology.AspectRatio;

        // Include the straight flanks in the samples so a curved rod can bow at its middle.
        const int intervals = 32;
        Span<Vector2> profile = stackalloc Vector2[2 * (intervals + 1)];
        for (int i = 0; i <= intervals; ++i)
        {
            float fraction = MathF.Cos(MathF.PI * i / intervals);
            float along = length * fraction;
            float cap = Math.Max(0, Math.Abs(along) - (length - width));
            float across = MathF.Sqrt(Math.Max(0, width * width - cap * cap));
            float pole = fraction * fraction;
            across *= 1 - morphology.Taper * TaperPerStep * pole;
            var center = axis * along + side * (width * morphology.Curvature * BowPerStep * (pole - 0.35f));
            profile[2 * i] = center + side * across;
            profile[2 * i + 1] = center - side * across;
        }

        for (int i = 0; i < Samples; ++i)
        {
            var normal = Vector2.FromAngle(-MathF.Tau * i / Samples);
            normals[i] = normal;
            float extent = float.NegativeInfinity;
            foreach (var point in profile)
                extent = Math.Max(extent, normal.Dot(point));

            // Round sharp tips to keep neighbouring intersections distinct.
            support[i] = extent + width * 0.025f;
        }

        float area = 0;
        var previous = Corner(normals, support, Samples - 1);
        for (int i = 0; i < Samples; ++i)
        {
            var point = Corner(normals, support, i);
            area += point.Cross(previous) * 0.5f;
            corners[i] = point;
            previous = point;
        }

        // Restore the projected area after rounding and tapering.
        float scale = MathF.Sqrt(morphology.ProjectedArea / area);
        for (int i = 0; i < Samples; ++i)
            corners[i] *= scale;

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

    private static Vector2 Corner(ReadOnlySpan<Vector2> normals, ReadOnlySpan<float> distances, int index)
    {
        int next = (index + 1) % Samples;
        var a = normals[index];
        var b = normals[next];
        return (b * distances[index] - a * distances[next]).Orthogonal() / a.Cross(b);
    }
}
