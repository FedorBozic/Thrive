using System;
using Arch.Core;
using Arch.Core.Extensions;
using Components;
using Godot;

/// <summary>
///   POM uses the organic carbon scale of DOM, but only extracellular hydrolysis can withdraw it.
///   The ordinary compound solver owns transport, streaming and persistence after the initial dose.
/// </summary>
internal sealed class ParticulateCloud(CompoundCloudPlane plane)
{
    private const Compound POM = Compound.ParticulateOrganicMatter;

    private static readonly Vector3[] Offsets = CreateOffsets();

    private readonly int channel = Array.IndexOf(plane.Compounds, POM);

    private double BiomassPerDensity => DissolvedOrganics.ConcentrationPerDensity *
        plane.CloudResolution * plane.CloudResolution * MicrobeSpawner.MicrolitresPerArea;

    public void Clear()
    {
        plane.ScaleCompound(POM, 0);
    }

    public void Seed(Vector3 position, float radius, double biomass, VentWalls? walls, Vector3 fallback)
    {
        // Preserve the mass of each lobe at every grid resolution. Fold samples inside rock
        // back to their deposit's water-side origin.
        float dose = (float)(biomass / (Offsets.Length * BiomassPerDensity));
        foreach (var offset in Offsets)
        {
            var point = position + offset * radius;
            if (walls?.IsSolid(point) == true)
                point = fallback;

            if (plane.ContainsPositionWithRadius(point, 0) && plane.ContainsPosition(point, out int x, out int y))
                plane.AddCloudInterlocked(POM, x, y, dose);
        }
    }

    /// <summary>
    ///   Pick the densest touching pixel. The serial feeding pass commits its debit only
    ///   after the glucose fits, before the next member of a colony samples the same water.
    /// </summary>
    public double Contact(Entity cell, double limit, out Vector3 position, out int index, out float remaining)
    {
        ref var pose = ref cell.Get<WorldPosition>();
        float radius = cell.Has<CellProperties>() ? cell.Get<CellProperties>().GetContactRadius() :
            cell.Get<MicrobeSpeciesMember>().Species.Morphology.Radius * Constants.BACTERIA_CELL_SCALE;
        int step = plane.CloudResolution;
        var centre = new Vector2(pose.Position.X, pose.Position.Z);
        var first = ((centre - Vector2.One * radius) / step).Floor();
        var last = ((centre + Vector2.One * radius) / step).Floor();
        float best = 0;
        position = default;
        index = -1;
        remaining = 0;
        for (int z = (int)first.Y; z <= last.Y; ++z)
        {
            for (int x = (int)first.X; x <= last.X; ++x)
            {
                var point = new Vector3(x + 0.5f, 0, z + 0.5f) * step;
                if (!plane.ContainsPositionWithRadius(point, 0) ||
                    !plane.ContainsPosition(point, out int px, out int py))
                {
                    continue;
                }

                int pixel = px + py * plane.PlaneSize;
                float density = plane.Density[pixel][channel];
                if (density <= best)
                    continue;

                // Clip the broad phase to the square, then test the actual rotated membrane
                // against a disk covering that pixel. This also handles the wrapped plane seam.
                var offset = new Vector2(point.X, point.Z) - centre;
                var nearest = (offset.Abs() - Vector2.One * (0.5f * step)).Max(Vector2.Zero);
                if (nearest.LengthSquared() > radius * radius)
                    continue;

                if (cell.Has<CellProperties>() && cell.Get<CellProperties>().CreatedMembrane is { } membrane &&
                    !membrane.Touches(pose.Rotation.Inverse() * new Vector3(offset.X, 0, offset.Y),
                        cell.Get<CellProperties>().GetVisualScale(), 0.707107f * step))
                {
                    continue;
                }

                best = density;
                index = pixel;
                position = point;
            }
        }

        if (index < 0)
            return 0;

        // Only credit the representable float difference, rounding towards a smaller
        // withdrawal if necessary to respect remaining storage and transport capacity.
        double scale = BiomassPerDensity;
        remaining = (float)Math.Max(0, best - limit / scale);
        if ((best - (double)remaining) * scale > limit)
            remaining = MathF.BitIncrement(remaining);

        return (best - (double)remaining) * scale;
    }

    public void Commit(int index, float remaining)
    {
        plane.Density[index][channel] = remaining;
    }

    private static Vector3[] CreateOffsets()
    {
        var offsets = new Vector3[24];
        for (int i = 0; i < offsets.Length; ++i)
        {
            var (sin, cos) = MathF.SinCos(i * 2.3999632f);
            offsets[i] = new Vector3(cos, 0, sin) * MathF.Sqrt((float)i / offsets.Length);
        }

        return offsets;
    }
}
