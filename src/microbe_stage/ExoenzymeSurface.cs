using System;
using System.Collections.Generic;
using Godot;
using Xoshiro.PRNG32;

/// <summary>
///   One surface draw per expressing cell. Cells of the same shape share all possible sites.
///   The material reveals successive cohorts as each dial rises, without moving installed proteins.
/// </summary>
internal sealed class ExoenzymeSurface
{
    // Each full set contributes one site per percentage point on each dial.
    private const int SetsPerReferenceCell = 20;
    private const int SitesPerSet = MorphologySettings.MaximumOrganicShare + MorphologySettings.MaximumHydrolaseShare;

    private readonly Site[] sites;

    public ExoenzymeSurface(MembranePointData data)
    {
        // Keep density constant across shapes at equal expression. A thin cell limits the silhouette.
        float area = data.Morphology.SurfaceArea / default(MorphologySettings).SurfaceArea;
        int sets = Math.Max(1, (int)MathF.Round(SetsPerReferenceCell * area));
        Radius = Math.Min(0.03f, 0.04f * data.Morphology.HalfWidth);
        sites = new Site[sets * SitesPerSet];
        PlaceSites(data);
        Geometry = BuildMesh();
    }

    public ArrayMesh Geometry { get; }
    public float Radius { get; }

    /// <summary>
    ///   Project a touched particle or pixel centre onto a nearby exposed enzyme. The pulse stays
    ///   attached to that resting site even when the cell turns or bends away from the particle.
    /// </summary>
    public Vector3 ContactSite(Membrane membrane, Vector2 contact, int hydrolases)
    {
        float best = float.PositiveInfinity;
        Vector3 nearest = default;
        int active = Math.Min(hydrolases, MorphologySettings.MaximumHydrolaseShare);
        for (int start = MorphologySettings.MaximumOrganicShare; start < sites.Length; start += SitesPerSet)
        {
            for (int j = 0; j < active; ++j)
            {
                ref readonly var site = ref sites[start + j];
                var p = membrane.GetDeformedFrame(new Vector2(site.Point.X, site.Point.Z)).Origin;
                float distance = contact.DistanceSquaredTo(new Vector2(p.X, p.Z));

                // An edge-on head hides its pulse against the rim. Prefer a nearby exposed
                // head without jumping to another arm of a long or branching cell.
                float edge = Math.Max(0, 0.5f - site.Normal.Y);
                distance += edge * edge;
                if (site.Normal.Y < -0.15f)
                    distance += 4 * membrane.EncompassingCircleRadius * membrane.EncompassingCircleRadius;

                if (distance < best)
                {
                    best = distance;
                    nearest = site.Point;
                }
            }
        }

        return nearest;
    }

    // Sample the actual 3D membrane by triangle area. Rays from the centre miss the inside of a
    // horseshoe and the origin can be outside a ring altogether.
    private void PlaceSites(MembranePointData data)
    {
        using var arrays = data.GeneratedMesh.SurfaceGetArrays(data.SurfaceIndex);
        var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
        var indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
        var cumulative = new float[indices.Length / 3];
        float area = 0;
        for (int i = 0; i < cumulative.Length; ++i)
        {
            var a = vertices[indices[3 * i]];
            var b = vertices[indices[3 * i + 1]];
            var c = vertices[indices[3 * i + 2]];
            area += (b - a).Cross(c - a).Length();
            cumulative[i] = area;
        }

        // The accumulated cross products measure twice the area. Search nearby buckets only,
        // so growing a membrane doesn't require comparing every pair of proteins.
        float spacing = 0.4f * MathF.Sqrt(area / sites.Length);
        float bucketWidth = 2 * spacing;
        var buckets = new Dictionary<Vector3I, int>(sites.Length);
        var next = new int[sites.Length];
        var random = new XoShiRo128starstar(74141);
        for (int i = 0; i < sites.Length; ++i)
        {
            // A few candidates keep neighbours apart without arranging them in regular rows.
            float best = -1;
            for (int attempt = 0; attempt < 10; ++attempt)
            {
                int face = Array.BinarySearch(cumulative, area * random.NextSingle());
                int index = 3 * (face < 0 ? ~face : face);
                int a = indices[index];
                int b = indices[index + 1];
                int c = indices[index + 2];
                float u = MathF.Sqrt(random.NextSingle());
                float v = u * random.NextSingle();
                var point = vertices[a] * (1 - u) + vertices[b] * (u - v) + vertices[c] * v;
                float gap = ClearanceSquared(point);

                if (gap <= best)
                    continue;

                var normal = normals[a] * (1 - u) + normals[b] * (u - v) + normals[c] * v;
                best = gap;
                sites[i] = new Site(point, normal.Normalized());
                if (gap >= spacing * spacing)
                    break;
            }

            var bucket = (Vector3I)(sites[i].Point / bucketWidth).Floor();
            next[i] = buckets.GetValueOrDefault(bucket, -1);
            buckets[bucket] = i;
        }

        float ClearanceSquared(Vector3 point)
        {
            // The entire search box fits into two buckets on each axis.
            var first = (Vector3I)((point - Vector3.One * spacing) / bucketWidth).Floor();
            float closest = float.MaxValue;
            for (int x = 0; x < 2; ++x)
            {
                for (int y = 0; y < 2; ++y)
                {
                    for (int z = 0; z < 2; ++z)
                    {
                        if (!buckets.TryGetValue(first + new Vector3I(x, y, z), out int j))
                            continue;

                        for (; j >= 0; j = next[j])
                            closest = Math.Min(closest, point.DistanceSquaredTo(sites[j].Point));
                    }
                }
            }

            return closest;
        }
    }

    private ArrayMesh BuildMesh()
    {
        // A shallow cap for a pore, two raised lobes for a hydrolase. Keep one shared draw
        // and resolve the recessed pore in the shader instead of tessellating concentric rings.
        // XY lies in the membrane tangent plane, Z is height. All lengths are in site radii.
        ReadOnlySpan<Vector3> pore =
        [
            new(0, -1.2f, 0), new(0.85f, -0.85f, 0), new(1.2f, 0, 0), new(0.85f, 0.85f, 0),
            new(0, 1.2f, 0), new(-0.85f, 0.85f, 0), new(-1.2f, 0, 0), new(-0.85f, -0.85f, 0),
            new(0, 0, 0.32f),

            // A faint halo on the tangent plane shares the pore's motion and expression threshold.
            // Negative height distinguishes its four corners from the raised protein in the shader.
            new(-3.5f, -3.5f, -0.01f), new(3.5f, -3.5f, -0.01f), new(3.5f, 3.5f, -0.01f), new(-3.5f, 3.5f, -0.01f),
        ];
        ReadOnlySpan<int> poreFaces =
        [
            9, 11, 10, 9, 12, 11,
            0, 8, 1, 1, 8, 2, 2, 8, 3, 3, 8, 4, 4, 8, 5, 5, 8, 6, 6, 8, 7, 7, 8, 0,
        ];
        ReadOnlySpan<Vector3> enzyme =
        [
            new(0, -0.92f, 0.12f), new(0.82f, -0.70f, 0.28f), new(1.16f, 0, 0.32f), new(0.82f, 0.70f, 0.28f),
            new(0, 0.92f, 0.12f), new(-0.70f, 0.66f, 0.24f), new(-1.0f, 0, 0.30f), new(-0.70f, -0.66f, 0.24f),
            new(0.52f, 0, 1.39f), new(-0.46f, 0, 1.28f), new(0, 0, 0.72f),
        ];
        ReadOnlySpan<int> enzymeFaces =
        [
            0, 8, 1, 1, 8, 2, 2, 8, 3, 3, 8, 4, 4, 9, 5, 5, 9, 6, 6, 9, 7, 7, 9, 0,
            0, 10, 8, 8, 10, 4, 4, 10, 9, 9, 10, 0,
        ];

        int pores = sites.Length / SitesPerSet * MorphologySettings.MaximumOrganicShare;
        int enzymes = sites.Length - pores;
        var vertices = new Vector3[pores * pore.Length + enzymes * enzyme.Length];
        var normals = new Vector3[vertices.Length];
        var axes = new Color[vertices.Length];
        var uv = new Vector2[vertices.Length];
        var uv2 = new Vector2[vertices.Length];
        var indices = new int[pores * poreFaces.Length + enzymes * enzymeFaces.Length];
        int vertex = 0;
        int write = 0;

        for (int i = 0; i < sites.Length; ++i)
        {
            // Positive thresholds select DOM, negative thresholds POM. Every step adds sites
            // without relocating anything already visible on either dial.
            int slot = i % SitesPerSet;
            bool transport = slot < MorphologySettings.MaximumOrganicShare;
            int threshold = transport ? slot + 1 : MorphologySettings.MaximumOrganicShare - slot - 1;
            var profile = transport ? pore : enzyme;
            var faces = transport ? poreFaces : enzymeFaces;
            foreach (int index in faces)
                indices[write++] = vertex + index;

            var (point, axis) = sites[i];
            var tangent = axis.Cross(Math.Abs(axis.Y) < 0.9f ? Vector3.Up : Vector3.Right).Normalized();
            tangent = tangent.Rotated(axis, i * 2.4f);
            var across = axis.Cross(tangent);
            var colour = new Color(axis.X * 0.5f + 0.5f, axis.Y * 0.5f + 0.5f, axis.Z * 0.5f + 0.5f);
            foreach (var local in profile)
            {
                var radial = local.X * tangent + local.Y * across;
                vertices[vertex] = point + Radius * (radial + local.Z * axis);
                normals[vertex] = (radial + axis * (transport ? 1.2f : local.Z)).Normalized();
                axes[vertex] = colour;
                uv[vertex] = new Vector2(local.X, local.Y);
                uv2[vertex] = new Vector2(threshold, local.Z);
                ++vertex;
            }
        }

        using var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.Color] = axes;
        arrays[(int)Mesh.ArrayType.TexUV] = uv;
        arrays[(int)Mesh.ArrayType.TexUV2] = uv2;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        var result = new ArrayMesh();
        result.AddSurfaceFromArraysWithKeepAlive(Mesh.PrimitiveType.Triangles, arrays);
        return result;
    }

    private readonly record struct Site(Vector3 Point, Vector3 Normal);
}
