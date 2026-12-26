using System;
using System.Collections.Generic;
using Godot;

/// <summary>
///   Eroded banks and overhead shelves. Keep the fine mesh local to the camera, with one shared
///   sample along tile borders. The swimming cut uses the same diagonal and heights as VentWalls.
/// </summary>
internal sealed partial class TidePoolRocks : Node3D
{
    private const int Size = 64;
    private const int Stride = Size + 1;
    private const int Step = VentGeology.Spacing;
    private const int Samples = Size / Step + 3;
    private const int Padded = Stride + 2 * Step;

    private readonly Dictionary<Vector2I, MeshInstance3D> tiles = new();
    private readonly Vector2[] lattice = new Vector2[Samples * Samples];
    private readonly Vector2[] elevations = new Vector2[Padded * Padded];
    private readonly List<Vector3> vertices = new();
    private readonly List<Vector3> normals = new();
    private readonly List<Vector2> shade = new();
    private readonly Vector2[] distances = new Vector2[2 * Stride * Stride];
    private readonly List<int> indices = new();
    private readonly int[] roof = new int[Stride * Stride];
    private Rect2I window;
    private TidePoolGeology geology;

    public ShaderMaterial Material { get; } = new()
    {
        Shader = GD.Load<Shader>("res://shaders/TidePoolRock.gdshader"),
        RenderPriority = -95,
    };

    public void SetSeed(long seed)
    {
        if (seed == geology.Seed)
            return;

        foreach (var tile in tiles.Values)
            tile.DetachAndQueueFree();

        tiles.Clear();
        window = default;
        geology = new TidePoolGeology(seed);
    }

    public void UpdateView(Vector2 camera, float height, float offset)
    {
        Material.SetShaderParameter("cameraXZ", camera);
        Material.SetShaderParameter("cameraHeight", height);
        Position = new Vector3(-camera.X, offset + 15, -camera.Y);

        // The camera has a 90 degree vertical field of view. Allow for the submerged foot and
        // keep a margin for reversals, especially at the origin where four tiles meet.
        var viewport = GetViewport().GetVisibleRect().Size;
        var extent = new Vector2(viewport.X / Math.Max(1, viewport.Y), 1) * (height + 10);
        var min = (Vector2I)((camera - extent) / Size).Floor();
        var max = (Vector2I)((camera + extent) / Size).Floor();
        var visible = new Rect2I(min, max - min + Vector2I.One);
        if (window.Encloses(visible) && window.Size.X <= visible.Size.X + 2 && window.Size.Y <= visible.Size.Y + 2)
            return;

        min = (Vector2I)((camera - extent - Vector2.One * 24) / Size).Floor();
        max = (Vector2I)((camera + extent + Vector2.One * 24) / Size).Floor();
        window = new Rect2I(min, max - min + Vector2I.One);
        foreach (var (key, tile) in tiles)
        {
            if (window.HasPoint(key))
                continue;

            tile.DetachAndQueueFree();
            tiles.Remove(key);
        }

        for (int z = min.Y; z <= max.Y; ++z)
        {
            for (int x = min.X; x <= max.X; ++x)
            {
                var key = new Vector2I(x, z);
                if (tiles.ContainsKey(key))
                    continue;

                var tile = new MeshInstance3D
                {
                    Position = new Vector3(key.X * Size, 0, key.Y * Size),
                    Mesh = Build(key * Size),
                    MaterialOverride = Material,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    ExtraCullMargin = 12,
                };
                AddChild(tile);
                tiles.Add(key, tile);
            }
        }
    }

    private ArrayMesh Build(Vector2I origin)
    {
        vertices.Clear();
        normals.Clear();
        shade.Clear();
        indices.Clear();
        for (int z = 0; z < Samples; ++z)
        {
            for (int x = 0; x < Samples; ++x)
            {
                float height = geology.Sample(origin.X / Step + x - 1, origin.Y / Step + z - 1, out byte cover);
                lattice[z * Samples + x] =
                    (new Vector2(height, cover) - Vector2.One * TidePoolGeology.SwimmingLevel) / 8;
            }
        }

        // Extend the bed by one lattice cell around the tile. Lighting on shared vertices must
        // see the same neighbouring slopes and occluders, independent of which tiles are loaded.
        var rows = new ReliefRows(geology, origin, lattice, elevations, distances);
        TaskExecutor.Instance.ParallelFor(0, Padded, rows, 8);

        for (int z = 0; z <= Size; ++z)
        {
            for (int x = 0; x <= Size; ++x)
                AddVertex(x, z, 0);
        }

        for (int i = 0; i < Stride * Stride; ++i)
        {
            if (i % Stride != Size && i / Stride != Size)
                Quad(i, i + 1, i + Stride, i + Stride + 1);
        }

        // A second, arched surface spans selected throats. Its springing points sink into the banks.
        // Offset the second texture coordinate to distinguish the overhead faces in the same draw.
        for (int i = 0; i < roof.Length; ++i)
        {
            var d = distances[i];
            if (d.Y < -3)
            {
                roof[i] = -1;
                continue;
            }

            roof[i] = vertices.Count;
            distances[vertices.Count] = d + Vector2.Down * 64;
            AddVertex(i % Stride, i / Stride, 1);
        }

        for (int i = 0; i < Size * Stride; ++i)
        {
            if (i % Stride != Size && roof[i] >= 0 && roof[i + 1] >= 0 &&
                roof[i + Stride] >= 0 && roof[i + Stride + 1] >= 0)
            {
                Quad(roof[i], roof[i + 1], roof[i + Stride], roof[i + Stride + 1]);
            }
        }

        using var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = normals.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = distances.AsSpan(0, vertices.Count).ToArray();
        arrays[(int)Mesh.ArrayType.TexUV2] = shade.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = indices.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    private void AddVertex(int x, int z, int layer)
    {
        int i = (z + Step) * Padded + x + Step;
        float y = elevations[i][layer];
        vertices.Add(new Vector3(x, y, z));
        float left = elevations[i - 1][layer];
        float right = elevations[i + 1][layer];
        float top = elevations[i - Padded][layer];
        float bottom = elevations[i + Padded][layer];
        normals.Add(new Vector3(left - right, 2, top - bottom).Normalized());

        // A sunlit rim shades the bed to its southeast. Also darken the base of a close wall.
        float near = elevations[i - 2 * Padded - 2][layer] - y - 1.8f;
        float far = elevations[i - 3 * Padded - 4][layer] - y - 3.6f;
        float shelter = Math.Max(near, far);
        float hollow = (left + right + top + bottom) * 0.25f - y;
        shade.Add(new Vector2(shelter, hollow));
    }

    private void Quad(int a, int b, int c, int d)
    {
        indices.Add(a);
        indices.Add(b);
        indices.Add(d);
        indices.Add(d);
        indices.Add(c);
        indices.Add(a);
    }

    private readonly struct ReliefRows(TidePoolGeology geology, Vector2I origin, Vector2[] lattice,
        Vector2[] elevations, Vector2[] distances) : IParallelForBody
    {
        public void Execute(int fromInclusive, int toExclusive)
        {
            for (int z = fromInclusive; z < toExclusive; ++z)
            {
                for (int x = 0; x < Padded; ++x)
                {
                    int col = Math.Min(x / Step, Samples - 2);
                    int row = Math.Min(z / Step, Samples - 2);
                    int i = row * Samples + col;
                    float u = (float)x / Step - col;
                    float v = (float)z / Step - row;
                    var d = lattice[i] * (1 - Math.Max(u, v)) + lattice[i + Samples + 1] * Math.Min(u, v) +
                        lattice[i + (u > v ? 1 : Samples)] * Math.Abs(u - v);
                    float height = geology.RockElevation(origin.X + x - Step, origin.Y + z - Step, d.X);
                    float rise = 2.6f + 2.2f * MathUtils.SmoothStep(d.Y / 4) - 2 * MathUtils.SmoothStep(d.X / 5);
                    elevations[z * Padded + x] = new Vector2(height, rise);
                    if (x >= Step && x <= Size + Step && z >= Step && z <= Size + Step)
                        distances[(z - Step) * Stride + x - Step] = d;
                }
            }
        }
    }
}
