using System;
using System.Collections.Generic;
using Godot;

/// <summary>
///   Eroded banks, layered outcrops and overhead shelves. Keep the fine mesh local to the camera, with one shared
///   sample along tile borders. The swimming cut uses the same diagonal and heights as VentWalls.
/// </summary>
internal sealed partial class TidePoolRocks : Node3D
{
    private const int Size = 64;
    private const int Stride = Size + 1;
    private const int Step = VentGeology.Spacing;
    private const int Margin = 4;
    private const int CutSize = Size / Step + 1;
    private const int Samples = CutSize + 2 * Margin;
    private const int Padded = Stride + 2 * Step;

    private static readonly StringName CameraPositionParameter = new("cameraXZ");
    private static readonly StringName CameraHeightParameter = new("cameraHeight");

    private readonly Dictionary<Vector2I, (MeshInstance3D Mesh, byte[] Cut)> tiles = new();
    private readonly Vector2[] lattice = new Vector2[Samples * Samples];
    private readonly Vector2[] elevations = new Vector2[Padded * Padded];
    private readonly float[] skyline = new float[Padded * Padded];
    private readonly List<Vector3> vertices = new();
    private readonly List<Vector3> normals = new();
    private readonly List<Vector2> shade = new();
    private readonly List<Vector2> outcropData = new();
    private readonly Vector2[] distances = new Vector2[2 * Stride * Stride];
    private readonly List<int> indices = new();
    private readonly int[] roof = new int[Stride * Stride];
    private Rect2I window;
    private TidePoolGeology geology;

    public TidePoolRocks()
    {
        Material.SetShaderParameter("stoneNormal",
            GD.Load<Texture2D>("res://assets/textures/environment/Terrain_02_Normals.png"));
    }

    public ShaderMaterial Material { get; } = new()
    {
        Shader = GD.Load<Shader>("res://shaders/TidePoolRock.gdshader"),
        RenderPriority = -95,
    };

    public ShaderMaterial SprayMaterial { get; } = new()
    {
        Shader = GD.Load<Shader>("res://shaders/TidePoolSpray.gdshader"),
        RenderPriority = -93,
    };

    public ImageTexture? Banks { get; private set; }

    public Vector3 BankOrigin => new(window.Position.X * Size, window.Position.Y * Size, Step);

    public void SetSeed(long seed)
    {
        if (seed == geology.Seed)
            return;

        foreach (var tile in tiles.Values)
            tile.Mesh.DetachAndQueueFree();

        tiles.Clear();
        window = default;
        geology = new TidePoolGeology(seed);
    }

    // Return true when reflections and drifting debris need the new swimming cut.
    public bool UpdateView(Vector2 camera, float height, float offset, ShaderMaterial? breaker = null)
    {
        SetView(Material, camera, height);
        SetView(SprayMaterial, camera, height);
        if (breaker != null)
            SetView(breaker, camera, height);

        Position = new Vector3(-camera.X, offset + 15, -camera.Y);

        // The camera has a 90 degree vertical field of view. Allow for the submerged foot and
        // spray arcing in from just beyond the screen. Keep a margin for camera reversals.
        var viewport = GetViewport().GetVisibleRect().Size;
        var extent = new Vector2(viewport.X / Math.Max(1, viewport.Y), 1) * (height + 10);
        extent = extent.Max(Vector2.One * (height + 16));
        var min = (Vector2I)((camera - extent) / Size).Floor();
        var max = (Vector2I)((camera + extent) / Size).Floor();
        var visible = new Rect2I(min, max - min + Vector2I.One);
        if (window.Encloses(visible) && window.Size.X <= visible.Size.X + 2 && window.Size.Y <= visible.Size.Y + 2)
            return false;

        min = (Vector2I)((camera - extent - Vector2.One * 24) / Size).Floor();
        max = (Vector2I)((camera + extent + Vector2.One * 24) / Size).Floor();
        window = new Rect2I(min, max - min + Vector2I.One);
        foreach (var (key, tile) in tiles)
        {
            if (window.HasPoint(key))
                continue;

            tile.Mesh.DetachAndQueueFree();
            tiles.Remove(key);
        }

        for (int z = min.Y; z <= max.Y; ++z)
        {
            for (int x = min.X; x <= max.X; ++x)
            {
                var key = new Vector2I(x, z);
                if (tiles.ContainsKey(key))
                    continue;

                var cut = new byte[2 * CutSize * CutSize];
                var tile = new MeshInstance3D
                {
                    Position = new Vector3(key.X * Size, 0, key.Y * Size),
                    Mesh = Build(key * Size, cut),
                    MaterialOverride = Material,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    ExtraCullMargin = 12,
                };
                AddSpray(tile, key * Size);
                AddChild(tile);
                tiles.Add(key, (tile, cut));
            }
        }

        using var image = CreateBankMask();
        if (Banks == null)
        {
            Banks = ImageTexture.CreateFromImage(image);
        }
        else if (Banks.GetSize() == image.GetSize())
        {
            Banks.Update(image);
        }
        else
        {
            Banks.SetImage(image);
        }

        return true;
    }

    // Assemble the shared bank mask from existing coarse triangle samples only when tiles
    // change, including the far edge. Red holds the swimming cut, green the roof above it.
    // The water surface and debris use separate cameras.
    internal Image CreateBankMask()
    {
        var size = window.Size * (CutSize - 1) + Vector2I.One;
        var pixels = new byte[2 * size.X * size.Y];
        foreach (var (key, tile) in tiles)
        {
            var start = (key - window.Position) * (CutSize - 1);
            for (int row = 0; row < CutSize; ++row)
                Array.Copy(tile.Cut, 2 * row * CutSize, pixels, 2 * ((start.Y + row) * size.X + start.X), 2 * CutSize);
        }

        return Image.CreateFromData(size.X, size.Y, false, Image.Format.Rg8, pixels);
    }

    private static void SetView(ShaderMaterial material, Vector2 camera, float height)
    {
        material.SetShaderParameter(CameraPositionParameter, camera);
        material.SetShaderParameter(CameraHeightParameter, height);
    }

    private ArrayMesh Build(Vector2I origin, byte[] cut)
    {
        vertices.Clear();
        normals.Clear();
        shade.Clear();
        indices.Clear();
        var samples = new BankRows(geology, origin / Step, lattice, cut);
        TaskExecutor.Instance.ParallelFor(0, Samples, samples, 4);

        // Extend the bed by one lattice cell around the tile. Lighting on shared vertices must
        // see the same neighbouring slopes and occluders, independent of which tiles are loaded.
        var rows = new ReliefRows(geology, origin, lattice, elevations, distances);
        TaskExecutor.Instance.ParallelFor(0, Padded, rows, 8);

        // The outcrop surface can reach across a tile edge. Include neighbouring crests in
        // the sun's horizon on both sides, but emit geometry only on the tile owning a centre.
        for (int i = 0; i < elevations.Length; ++i)
            skyline[i] = elevations[i].X;
        BuildOutcrops(origin, 8);
        BuildOutcrops(origin, 4);
        using var outcrops = vertices.Count > 0 ? MakeSurface(outcropData.ToArray()) : null;

        vertices.Clear();
        normals.Clear();
        shade.Clear();
        indices.Clear();
        outcropData.Clear();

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

        var mesh = new ArrayMesh();
        using var bed = MakeSurface(distances.AsSpan(0, vertices.Count).ToArray());
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, bed);
        if (outcrops != null)
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, outcrops);

        return mesh;
    }

    private Godot.Collections.Array MakeSurface(Vector2[] uv)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices.ToArray();
        if (normals.Count > 0)
            arrays[(int)Mesh.ArrayType.Normal] = normals.ToArray();

        arrays[(int)Mesh.ArrayType.TexUV] = uv;
        arrays[(int)Mesh.ArrayType.TexUV2] = shade.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = indices.ToArray();
        return arrays;
    }

    private void BuildOutcrops(Vector2I origin, int spacing)
    {
        // The centre owns the whole model, even across a tile boundary. Both scales follow
        // the same folded bedding, with shorter splinters in the gaps between larger slabs.
        const int border = Margin * Step;
        for (int z = -border; z < Size + border; z += spacing)
        {
            for (int x = -border; x < Size + border; x += spacing)
            {
                uint key = geology.Hash(origin.X + x + spacing / 2, origin.Y + z + spacing / 2);
                if (spacing == 4 && (key & 3) == 0)
                    continue;

                // Fixed fractions keep neighbouring tiles' horizon samples identical.
                var center = new Vector2(x + (0.125f + ((key >> 2) & 63) * (3.0f / 256)) * spacing,
                    z + (0.125f + ((key >> 8) & 63) * (3.0f / 256)) * spacing);
                float edge = BankDistance(center);
                if (edge < 1.45f)
                    continue;

                var p = center + origin;
                float strike = 0.52f * MathF.Sin(p.X * 0.033f + p.Y * 0.046f) +
                    0.35f * MathF.Sin(p.Y * 0.091f - p.X * 0.027f) + ((key >> 14) & 15) * 0.037f;
                float length = Math.Min(edge * 1.16f, spacing * (0.45f + ((key >> 18) & 15) * 0.047f));
                float width = length * (0.29f + ((key >> 22) & 15) * 0.023f);
                float height = geology.RockElevation(p.X, p.Y, edge);
                float rise = (0.22f + ((key >> 26) & 15) * 0.027f) * Math.Min(length, edge);
                var axis = Vector2.FromAngle(strike);
                AddCrest(center, axis, length, width, height, rise);
                if (x >= 0 && z >= 0 && x < Size && z < Size)
                    BuildSlab(center, axis, length, width, height, rise, key);
            }
        }
    }

    // Estimate the shadow footprint from the inclined slab's inscribed ellipse. The bevel and
    // the individual flakes are deliberately softer than the edge of their geometry.
    private void AddCrest(Vector2 center, Vector2 axis, float length, float width, float bed, float rise)
    {
        int xMin = Math.Max(-Step, (int)MathF.Ceiling(center.X - length));
        int xMax = Math.Min(Size + Step, (int)MathF.Floor(center.X + length));
        int zMin = Math.Max(-Step, (int)MathF.Ceiling(center.Y - length));
        int zMax = Math.Min(Size + Step, (int)MathF.Floor(center.Y + length));
        for (int z = zMin; z <= zMax; ++z)
        {
            for (int x = xMin; x <= xMax; ++x)
            {
                float dx = x - center.X;
                float dz = z - center.Y;
                float along = (dx * axis.X + dz * axis.Y) / length;
                float across = (dz * axis.X - dx * axis.Y) / width;
                float radius = along * along + across * across;
                int index = (z + Step) * Padded + x + Step;
                if (radius >= 1 || elevations[index].X <= 0)
                    continue;

                float peak = bed + rise * (1 - radius);
                skyline[index] = Math.Max(skyline[index], peak);
            }
        }
    }

    private void BuildSlab(Vector2 center, Vector2 axis, float length, float width, float bed, float rise, uint key)
    {
        // An asymmetric broken perimeter with a steep foot, projecting shoulder and chipped bevel.
        // Tilt the entire bedding plane, letting the down-dip end disappear into the parent shelf.
        bool layered = length > 4;
        int sides = layered ? 12 : 8;
        int rings = layered ? 6 : 3;
        int start = vertices.Count;
        var across = new Vector2(-axis.Y, axis.X);
        float tilt = (key & 1) == 0 ? 0.85f : -0.75f;
        float rake = (key >> 30) * 0.23f - 0.34f;
        var normal = new Vector3(0, 1, 0) -
            new Vector3(axis.X, 0, axis.Y) * (rake * rise / length) -
            new Vector3(across.X, 0, across.Y) * (tilt * rise / width);
        normal = (normal + Vector3.Up * 0.19f).Normalized();
        float tone = ((key >> 10) & 255) / 255.0f;
        float crown = bed + 0.71f * rise;
        SlabVertex(center, crown, normal, tone, 1);
        for (int side = 0; side < sides; ++side)
        {
            key = unchecked(key * 1664525 + 1013904223);
            float angle = (side + (key >> 28) * 0.033f) * (MathF.Tau / sides);
            var (sin, cos) = MathF.SinCos(angle);
            float u = cos * (1.34f - 0.34f * cos * cos);
            float v = sin * (1.34f - 0.34f * sin * sin);
            var offset = (axis * (length * u) + across * (width * v)) * (0.75f + ((key >> 16) & 15) * 0.022f);

            // Shorten only the part of a broken slab that approaches a channel.
            while (BankDistance(center + offset) < 1.15f || BankDistance(center + offset * 0.55f) < 1.15f)
                offset *= 0.72f;

            float bevel = 0.60f + ((key >> 20) & 15) * 0.017f;
            float top = crown + rise * ((tilt * v + rake * u) * bevel + ((key >> 12) & 15) * 0.033f - 0.23f);
            top = Math.Max(0.1f + 0.9f * rise, top);
            var outward = axis * (cos * width) + across * (sin * length);
            var wall = new Vector3(outward.X, 0.12f * width, outward.Y).Normalized();

            // Water wears the shoulders smooth. Turn the lighting normal gradually over
            // the lip, keeping the broken profile and the undercut below it.
            var lip = (normal + wall * 0.51f).Normalized();
            SlabVertex(center + offset * bevel, top, lip, tone, 0.87f);
            float shoulder = top - rise * (0.15f + ((key >> 8) & 15) * 0.027f);
            if (layered)
            {
                var rounded = center + offset * float.Lerp(bevel, 0.94f, 0.68f);
                SlabVertex(rounded, float.Lerp(top, shoulder, 0.29f), (lip + wall).Normalized(), tone, 0.83f);
            }

            SlabVertex(center + offset * 0.94f, shoulder, (wall + normal * 0.25f).Normalized(), tone, 0.76f);
            if (layered)
            {
                SlabVertex(center + offset * (0.77f + ((key >> 4) & 15) * 0.016f),
                    shoulder - rise * 0.19f, wall, tone, 0.42f);
                SlabVertex(center + offset, shoulder - rise * 0.32f, wall, tone, 0.67f);
            }

            SlabVertex(center + offset * 0.94f, 0, wall, tone, 0);

            int a = start + 1 + rings * side;
            int b = start + 1 + rings * ((side + 1) % sides);
            indices.Add(start);
            indices.Add(a);
            indices.Add(b);
            for (int ring = 0; ring < rings - 1; ++ring)
                Quad(a + ring, a + ring + 1, b + ring, b + ring + 1);
        }
    }

    private void SlabVertex(Vector2 point, float height, Vector3 normal, float tone, float light)
    {
        float edge = BankDistance(point);
        height = Math.Max(0, height) * MathUtils.SmoothStep(edge / 2.6f);
        vertices.Add(new Vector3(point.X, height, point.Y));
        normals.Add(normal);
        outcropData.Add(new Vector2(edge, -64 + tone));
        shade.Add(new Vector2(light, 0));
    }

    // Build once while the tile's padded cut is available. The shader expands each point into a
    // moving drop and then a ripple, so the spray follows the tile without per-frame particle work.
    private void AddSpray(MeshInstance3D tile, Vector2I origin)
    {
        vertices.Clear();
        normals.Clear();
        shade.Clear();
        indices.Clear();
        for (int z = 0; z < Size; z += Step)
        {
            for (int x = 0; x < Size; x += Step)
            {
                int a = z * Stride + x;
                int d = a + Step * (Stride + 1);
                uint seed = geology.Hash(origin.X + x, origin.Y + z);
                AddShoreSpray(a, a + Step, d, seed);
                AddShoreSpray(a, a + Step * Stride, d, ~seed);
            }
        }

        if (vertices.Count == 0)
            return;

        var mesh = new ArrayMesh();
        using var spray = MakeSurface(outcropData.ToArray());
        outcropData.Clear();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, spray);
        tile.AddChild(new MeshInstance3D
        {
            Mesh = mesh,
            MaterialOverride = SprayMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ExtraCullMargin = 22,
        });
    }

    private void AddShoreSpray(int a, int b, int c, uint seed)
    {
        // Put the lone corner on one side of the swimming level first. Intersect both of
        // its edges using the same triangle split as the physical bank, including across tiles.
        if (distances[a].X * distances[b].X > 0)
        {
            if (distances[a].X * distances[c].X > 0)
                return;

            (a, c) = (c, a);
        }
        else if (distances[a].X * distances[c].X > 0)
        {
            (a, b) = (b, a);
        }

        var corner = new Vector2(a % Stride, a / Stride);
        var start = Crossing(b);
        var end = Crossing(c);
        var tangent = (end - start).Normalized();
        var water = tangent.Orthogonal();
        if (water.Dot(corner - start) * distances[a].X > 0)
            water = -water;

        int count = (int)(start.DistanceTo(end) * 0.48f + Next());
        for (int i = 0; i < count; ++i)
        {
            var point = start.Lerp(end, (i + 0.15f + 0.7f * Next()) / count);
            if (BankProfile(point).Y > -1.4f)
                continue;

            const int heavy = 4;
            const int fine = 13;
            const int mist = 2;
            for (int j = 0; j < heavy + fine + mist; ++j)
            {
                // Heavy drops, fine spatter and mist. Keep the entire fan inside the sampled margin.
                int kind = j < heavy ? 0 : j < heavy + fine ? 1 : 2;
                var offset = water * (2.5f + 8 * Next()) + tangent * (10 * Next() - 5);
                var landing = BankProfile(point + offset);
                var middle = BankProfile(point + 0.5f * offset);
                if (landing.X > -0.6f || landing.Y > -1.4f || middle.X > -0.25f || middle.Y > -1.4f)
                    continue;

                // Pack the kind and a stable variation into the unused height. UV carries the
                // billboard corners and UV2 carries the horizontal flight all the way to impact.
                int first = vertices.Count;
                var launch = new Vector3(point.X, kind + Next(), point.Y);
                for (int k = 0; k < 4; ++k)
                {
                    vertices.Add(launch);
                    outcropData.Add(new Vector2((k & 1) * 2 - 1, (k & 2) - 1));
                    shade.Add(offset);
                }

                Quad(first, first + 1, first + 2, first + 3);
            }
        }

        Vector2 Crossing(int index)
        {
            float t = distances[a].X / (distances[a].X - distances[index].X);
            return corner.Lerp(new Vector2(index % Stride, index / Stride), t);
        }

        float Next()
        {
            seed = unchecked(1664525 * seed + 1013904223);
            return (seed >> 16) / 65536.0f;
        }
    }

    private float BankDistance(Vector2 point)
    {
        return BankProfile(point).X;
    }

    private Vector2 BankProfile(Vector2 point)
    {
        float u = point.X / Step + Margin;
        float v = point.Y / Step + Margin;
        int x = (int)u;
        int z = (int)v;
        u -= x;
        v -= z;
        int i = z * Samples + x;
        return lattice[i] * (1 - Math.Max(u, v)) + lattice[i + Samples + 1] * Math.Min(u, v) +
            lattice[i + (u > v ? 1 : Samples)] * Math.Abs(u - v);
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
        int first = i - 2 * Padded - 2;
        int second = i - 3 * Padded - 4;
        float near = (layer == 0 ? skyline[first] : elevations[first].Y) - y - 1.8f;
        float far = (layer == 0 ? skyline[second] : elevations[second].Y) - y - 3.6f;
        float shelter = Math.Max(near, far);
        float hollow = (left + right + top + bottom) * 0.25f - y;
        if (layer == 0 && y > 0)
        {
            // Crests block the reflected sky in the joints between overlapping slabs.
            float canopy = (skyline[i - 1] + skyline[i + 1] + skyline[i - Padded] + skyline[i + Padded]) * 0.25f;
            hollow = Math.Max(hollow, canopy - y);
        }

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

    private readonly struct BankRows(TidePoolGeology geology, Vector2I origin, Vector2[] lattice, byte[] cut)
        : IParallelForBody
    {
        public void Execute(int fromInclusive, int toExclusive)
        {
            for (int z = fromInclusive; z < toExclusive; ++z)
            {
                for (int x = 0; x < Samples; ++x)
                {
                    byte height = geology.Sample(origin.X + x - Margin, origin.Y + z - Margin, out byte cover);
                    if (x >= Margin && x < Margin + CutSize && z >= Margin && z < Margin + CutSize)
                    {
                        int index = 2 * ((z - Margin) * CutSize + x - Margin);
                        cut[index] = height;
                        cut[index + 1] = cover;
                    }

                    lattice[z * Samples + x] =
                        (new Vector2(height, cover) - Vector2.One * TidePoolGeology.SwimmingLevel) / 8;
                }
            }
        }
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
                    int col = x / Step;
                    int row = z / Step;
                    int i = (row + Margin - 1) * Samples + col + Margin - 1;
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
