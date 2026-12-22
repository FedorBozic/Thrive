using System;
using Godot;

/// <summary>
///   Planar response of a bacterial membrane, shared by all cells with the same cached outline.
///   The response coefficients are gameplay tuning, relative to a disk of equal area.
/// </summary>
public sealed class BacterialHydrodynamics
{
    private readonly float anisotropy;
    private readonly float stretch;
    private readonly float uptake;

    public BacterialHydrodynamics(ReadOnlySpan<Vector2> outline, bool allowFilamentBending = true,
        bool articulated = false, bool ring = false)
    {
        Axis = Vector3.Forward;
        TurnTimeMultiplier = 1;
        stretch = 1;
        uptake = 1;
        if (outline.Length < 3)
            return;

        // Integrate the first and second moments of signed triangles. Sampling the vertices directly
        // would give densely tessellated tips more influence than the middle of a long cell.
        double twiceArea = 0;
        double x = 0;
        double z = 0;
        double xx = 0;
        double zz = 0;
        double xz = 0;

        // Both contours are closed. The two coincident cuts cancel in signed moments, but
        // their length would be counted twice in the uptake perimeter.
        float perimeter = ring ? -2 * outline[^1].DistanceTo(outline[0]) : 0;
        var a = outline[^1];
        foreach (var b in outline)
        {
            double cross = a.Cross(b);
            twiceArea += cross;
            x += (a.X + b.X) * cross;
            z += (a.Y + b.Y) * cross;
            xx += (a.X * a.X + a.X * b.X + b.X * b.X) * cross;
            zz += (a.Y * a.Y + a.Y * b.Y + b.Y * b.Y) * cross;
            xz += (2 * a.X * a.Y + a.X * b.Y + b.X * a.Y + 2 * b.X * b.Y) * cross;
            perimeter += a.DistanceTo(b);
            a = b;
        }

        double area = Math.Abs(twiceArea) * 0.5;
        if (area < 0.00001)
            return;

        x /= 3 * twiceArea;
        z /= 3 * twiceArea;
        xx = xx / (6 * twiceArea) - x * x;
        zz = zz / (6 * twiceArea) - z * z;
        xz = xz / (12 * twiceArea) - x * z;

        double trace = xx + zz;
        double difference = Math.Sqrt((xx - zz) * (xx - zz) + 4 * xz * xz);
        if (trace <= difference)
            return;

        // A symmetric star has no preferred swimming axis, but still has a long
        // perimeter and a large moment of inertia about its centre.
        float inertia = (float)(2 * Math.PI * trace / area);
        if (difference <= trace * 0.01)
        {
            if (inertia < 1.001f)
                return;

            difference = 0;
        }

        var axis = Vector2.FromAngle((float)(0.5 * Math.Atan2(2 * xz, xx - zz)));
        Axis = new Vector3(axis.X, 0, axis.Y);
        float aspect = (float)Math.Sqrt((trace + difference) / (trace - difference));
        anisotropy = (aspect - 1) / (aspect + 1);

        if (allowFilamentBending && aspect > 2)
        {
            float low = float.MaxValue;
            float high = float.MinValue;
            foreach (var point in outline)
            {
                float along = axis.Dot(point);
                low = Math.Min(low, along);
                high = Math.Max(high, along);
            }

            // Ramp in with both length and slenderness. Keep the visible tips close to the rigid hull.
            float halfLength = (high - low) * 0.5f;
            float slenderness = Math.Clamp((aspect - 2) / 2, 0, 1);

            // A dedicated filament has moving colliders even at the smallest selectable volume.
            BendLimit = articulated ? halfLength * 0.21f :
                slenderness * Math.Clamp((halfLength - 2.5f) * 0.22f, 0, 1.1f);
            if (BendLimit > 0)
                FilamentFrame = new Vector4(axis.X, axis.Y, (low + high) * 0.5f, 1 / halfLength);
        }

        // Normalize polar inertia and perimeter against a disk. Bound the penalties for very long
        // filaments to keep them steerable as their moment of inertia increases.
        TurnTimeMultiplier = 1 + Math.Clamp((inertia - 1) * 0.7f, 0, 1.1f);
        stretch = Math.Min(1.7f, MathF.Sqrt(aspect));
        float relativePerimeter = perimeter / (float)(2 * Math.Sqrt(Math.PI * area));
        uptake = 1 + Math.Clamp((relativePerimeter - 1) * 0.6f, 0, 0.18f);
    }

    public Vector3 Axis { get; }
    public float TurnTimeMultiplier { get; }
    public bool IsDirectional => anisotropy > 0;

    // Local XZ axis, projected midpoint and inverse half-length, shared with Filament.gdshaderinc.
    public Vector4 FilamentFrame { get; }
    public float BendLimit { get; }

    public Vector3 Swim(Vector3 impulse, Vector3 worldAxis)
    {
        var parallel = worldAxis * impulse.Dot(worldAxis);
        return impulse + (parallel * 0.35f - (impulse - parallel) * 0.65f) * anisotropy;
    }

    public Vector3 Drift(Vector3 impulse, Vector3 worldAxis)
    {
        var parallel = worldAxis * impulse.Dot(worldAxis);
        return impulse + ((impulse - parallel) * 0.8f - parallel * 0.6f) * anisotropy;
    }

    public AbsorptionFootprint GetFootprint(float gridRadius, Quaternion rotation)
    {
        var direction = rotation * Axis;
        return new AbsorptionFootprint(new Vector2(direction.X, direction.Z).Normalized(), gridRadius, stretch,
            uptake);
    }

    /// <summary>
    ///   Equal-area elliptical uptake halo in cloud grid units. Smooth its edge and normalize the
    ///   discrete weights so rotating on a coarse grid doesn't create or lose feeding capacity.
    /// </summary>
    public readonly struct AbsorptionFootprint
    {
        private readonly Vector2 major;
        private readonly Vector2 minor;
        private readonly float scale;
        private readonly float blend;
        private readonly float radiusSquared;

        public AbsorptionFootprint(Vector2 axis, float radius, float stretch, float uptake)
        {
            major = axis / (radius * stretch);
            minor = axis.Orthogonal() * (stretch / radius);
            radiusSquared = radius * radius;
            blend = Math.Min(1, (stretch - 1) * 3);
            Extent = (int)(radius * stretch * MathF.Sqrt(1.9f));

            // Opposite offsets have equal weights. Count the center once and each pair twice.
            int diskCount = 1;
            float total = 1;
            for (int x = 0; x <= Extent; ++x)
            {
                for (int y = x == 0 ? 1 : -Extent; y <= Extent; ++y)
                {
                    if (x * x + y * y <= radiusSquared)
                        diskCount += 2;

                    total += 2 * Coverage(new Vector2(x, y));
                }
            }

            scale = uptake * diskCount / total;
        }

        public int Extent { get; }

        public float Weight(int x, int y)
        {
            return Coverage(new Vector2(x, y)) * scale;
        }

        private float Coverage(Vector2 offset)
        {
            float along = offset.Dot(major);
            float across = offset.Dot(minor);
            float ellipse = Math.Clamp(1.9f - along * along - across * across, 0, 1);
            return float.Lerp(offset.LengthSquared() <= radiusSquared ? 1 : 0, ellipse, blend);
        }
    }
}
