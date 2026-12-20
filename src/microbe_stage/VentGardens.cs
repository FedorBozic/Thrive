using System;
using System.Collections.Generic;
using Godot;

/// <summary>
///   Decorative hanging growth. Wall roots follow the same triangular contour as the swimming
///   boundary. Freestanding minerals carry their roots in model space so they can turn with the mesh.
/// </summary>
internal sealed class VentGardens
{
    private const int Step = VentGeology.Spacing;

    // Rebuild beyond the 59-unit fade in ventMatDetail, even after moving another 8 lattice cells.
    private const int Radius = 24;

    private readonly VentMicrobialMats residents;
    private readonly Dictionary<Mesh, MultiMesh?> rocks = new();
    private readonly MultiMeshInstance3D walls;
    private Vector2I? lastCenter;

    public VentGardens(VentMicrobialMats residents, MultiMeshInstance3D parent, ShaderMaterial material)
    {
        this.residents = residents;
        walls = CreateNode(material);
        walls.CustomAabb = parent.CustomAabb;
        parent.AddChild(walls);
    }

    public void UpdateWalls(Vector2I center, byte[] samples, int width, Vector2I origin)
    {
        if (lastCenter.HasValue && (lastCenter.Value - center).LengthSquared() < 64)
            return;

        lastCenter = center;
        var strands = CreateWalls(residents, center, samples, width, origin);
        walls.Multimesh = strands.Count == 0 ? null : VentMicrobialMats.CreateModels(strands, true);
    }

    public void AttachRock(MeshInstance3D instance, int variant)
    {
        var mesh = instance.Mesh;
        if (!rocks.TryGetValue(mesh, out var growth))
        {
            growth = CreateRock(residents, mesh, variant);
            rocks.Add(mesh, growth);
        }

        if (growth == null)
            return;

        var garden = CreateNode(walls.MaterialOverride);
        garden.Multimesh = growth;
        garden.CustomAabb = mesh.GetAabb().Grow(16);
        instance.AddChild(garden);
    }

    public void RemoveWalls()
    {
        walls.DetachAndQueueFree();
    }

    internal static List<VentMicrobialMats.Cell> CreateWalls(VentMicrobialMats residents, Vector2I center,
        byte[] samples, int width, Vector2I origin)
    {
        var strands = new List<VentMicrobialMats.Cell>();
        for (int z = center.Y - Radius; z < center.Y + Radius; ++z)
        {
            for (int x = center.X - Radius; x < center.X + Radius; ++x)
            {
                int i = (z - origin.Y) * width + x - origin.X;
                float a = samples[i] - VentGeology.SwimmingLevel;
                float b = samples[i + 1] - VentGeology.SwimmingLevel;
                float c = samples[i + width] - VentGeology.SwimmingLevel;
                float d = samples[i + width + 1] - VentGeology.SwimmingLevel;
                var p = new Vector2(x, z) * Step;
                var q = p + Vector2.One * Step;

                // Only triangles straddling the contour can have a line of roots.
                if (a * b < 0 || b * d < 0)
                    AddEdge(strands, residents, p, p + Vector2.Right * Step, q, a, b, d, new Vector2(a - b, b - d));

                if (a * c < 0 || c * d < 0)
                    AddEdge(strands, residents, p, p + Vector2.Down * Step, q, a, c, d, new Vector2(c - d, a - c));
            }
        }

        return strands;
    }

    private static MultiMeshInstance3D CreateNode(Material material)
    {
        return new MultiMeshInstance3D
        {
            Name = "VentGarden",
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    private static void AddEdge(List<VentMicrobialMats.Cell> strands, VentMicrobialMats residents,
        Vector2 p, Vector2 q, Vector2 r, float a, float b, float c, Vector2 downhill)
    {
        // Intersect the cut with the triangle's two crossing edges. Half-integral SwimmingLevel
        // guarantees a non-zero denominator on each selected edge.
        var start = a * b < 0 ? p.Lerp(q, a / (a - b)) : p.Lerp(r, a / (a - c));
        var end = b * c < 0 ? q.Lerp(r, b / (b - c)) : p.Lerp(r, a / (a - c));
        float length = start.DistanceTo(end);
        if (length < 0.52f)
            return;

        // Seed from the fixed triangle, never from its index in the moving camera window.
        var random = residents.GardenRandom((long)q.X << 32 ^ (uint)(int)q.Y ^ (p.X == q.X ? 1 : 0));
        if (random.NextSingle() < 0.31f || residents.Pick(random.NextDouble()) is not MicrobeSpecies
            { IsBacteria: true } species)
        {
            return;
        }

        var direction = downhill.Normalized();
        var normal = new Vector3(direction.X, 0, direction.Y);
        float extent = 3.0f + random.NextSingle() * 11.0f;
        int count = (int)MathF.Ceiling(length * (4 + 4 * random.NextSingle()));
        var tint = VentMicrobialMats.Pigment(species);
        for (int i = 0; i < count; ++i)
        {
            float t = (i + random.NextSingle()) / count;
            var root = start.Lerp(end, t);
            float scallop = 0.62f + 0.38f * MathF.Sin(t * MathF.PI);
            AddStrand(strands, random, new Vector3(root.X, 0, root.Y), normal, tint, species, extent * scallop, false);
        }
    }

    private static MultiMesh? CreateRock(VentMicrobialMats residents, Mesh mesh, int variant)
    {
        var random = residents.GardenRandom(0x526F636B + variant);
        using var arrays = mesh.SurfaceGetArrays(0);
        var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
        var strands = new List<VentMicrobialMats.Cell>();

        // Favour exposed facets rather than hidden vertices between crystal blades. The group
        // keeps a common outward direction but each root lies on its own point on the sculpt.
        var center = mesh.GetAabb().GetCenter();
        Span<int> neighbours = stackalloc int[12];
        for (int i = 0; i < 32; ++i)
        {
            if (residents.Pick(random.NextDouble()) is not MicrobeSpecies { IsBacteria: true } species)
                continue;

            int index = random.Next(vertices.Length);
            for (int j = 0; j < 6; ++j)
            {
                int candidate = random.Next(vertices.Length);
                if (vertices[candidate].DistanceSquaredTo(center) > vertices[index].DistanceSquaredTo(center))
                    index = candidate;
            }

            // Reservoir sampling avoids tying the shape of the tuft to triangle storage order.
            int count = 0;
            for (int j = 0; j < vertices.Length; ++j)
            {
                if (vertices[j].DistanceSquaredTo(vertices[index]) > 5 || normals[j].Dot(normals[index]) < 0.35f)
                    continue;

                int slot = count < neighbours.Length ? count : random.Next(count + 1);
                if (slot < neighbours.Length)
                    neighbours[slot] = j;

                ++count;
            }

            var tint = VentMicrobialMats.Pigment(species);
            float extent = 2.5f + 10.5f * random.NextSingle();
            foreach (int k in neighbours[..Math.Min(count, neighbours.Length)])
            {
                var normal = normals[index].Lerp(normals[k], 0.32f).Normalized();
                AddStrand(strands, random, vertices[k], normal, tint, species, extent, true);
            }
        }

        return strands.Count == 0 ? null : VentMicrobialMats.CreateModels(strands, true);
    }

    private static void AddStrand(List<VentMicrobialMats.Cell> strands, Random random, Vector3 root, Vector3 normal,
        Color tint, MicrobeSpecies resident, float extent, bool rock)
    {
        float roll = random.NextSingle();
        float length = extent * (0.42f + random.NextSingle() * 0.76f);
        float width = 0.063f + 0.098f * random.NextSingle();
        if (roll < 0.23f)
            width *= 4.2f;

        // Broad folds of EPS and occasional pendulous colonies share the segmented tube.
        float kind = roll < 0.23f ? 2 : roll < 0.50f ? 3 : 1;
        var up = Math.Abs(normal.Y) > 0.95f ? Vector3.Forward : Vector3.Up;
        var side = normal.Cross(up).Normalized();
        var basis = new Basis(normal, side.Cross(normal), side);
        var shape = new Color(length, width, random.NextSingle(), rock ? -kind : kind);
        tint.A = Math.Min(4, resident.Morphology.AspectRatio) * 0.25f;
        strands.Add(new VentMicrobialMats.Cell(new Transform3D(basis, root), tint, shape));
    }
}
