using System;
using Godot;

/// <summary>
///   The vent bed in world XZ. Both the renderer and the static bodies sample the same lattice, including
///   the diagonal of each square. A sample above SwimmingLevel protrudes through the swimming plane.
/// </summary>
public static class VentGeology
{
    public const int Spacing = 4;
    public const float SwimmingLevel = 211.5f;

    // Match the original vent shader's seamless detail noise, independent of the renderer or its load order.
    private static readonly byte[] Noise = CreateNoise();

    // Inverse of nearestVent in VentFlow.gdshaderinc. Keep the row stagger, hash, pitch and rotation
    // in sync so that even simulations without a renderer discharge at the visible chimneys.
    // Use the original spacing for the geology if water chemistry has no visible vent source.
    internal static float ChimneySpacing { get; private set; } = 95;

    public static bool IsSolid(Vector3 position)
    {
        return HeightAt(position) >= SwimmingLevel;
    }

    /// <summary>
    ///   Sample the same two triangles as faultHeight in VentRelief.gdshaderinc.
    /// </summary>
    public static float HeightAt(Vector3 position)
    {
        var p = new Vector2(position.X, position.Z) / Spacing;
        var cell = (Vector2I)p.Floor();
        var f = p - cell;
        var a = Sample(cell.X, cell.Y);
        var d = Sample(cell.X + 1, cell.Y + 1);
        float height;
        if (f.X > f.Y)
        {
            height = a * (1 - f.X) + Sample(cell.X + 1, cell.Y) * (f.X - f.Y) + d * f.Y;
        }
        else
        {
            height = a * (1 - f.Y) + Sample(cell.X, cell.Y + 1) * (f.Y - f.X) + d * f.X;
        }

        return height;
    }

    // The local mesh repeats, but the rift and parallel fault blocks cross many tiles. Work along
    // the fault (s) and across it (d). Changing throw along strike widens the trough and splits off splays.
    public static byte Sample(int x, int z)
    {
        float across = Spacing * (0.94f * x + 0.34f * z);
        float s = Spacing * (-0.34f * x + 0.94f * z);
        var uv = new Vector2(across * 0.00038f, s * 0.00018f);
        float bend = NoiseAt(uv + Vector2.One * 0.37f, 2);
        float ledge = (NoiseAt(uv * 4.1f, 1) + NoiseAt(uv * 4.1f, 2)) * 0.5f;
        float chip = NoiseAt(uv * 15.7f, 0);
        float warp = 61 * bend + 22 * ledge + 7 * chip;
        float d = across - 80 + 39 * MathF.Sin(0.009f * s + 0.002f * across) + warp;
        d += 8.5f * MathF.Sin(0.049f * s + 0.018f * across + 3 * bend);
        float block = d - 600 * MathF.Floor((d + 300) / 600);

        // Retreat of the downthrown side opens the channel out into a broad drop-off.
        float retreat = 108 * Smooth(0.53f, 1, MathF.Sin(0.010f * s + 0.001f * across + 0.39f * bend));
        float gap = Math.Max(-block, block - retreat);
        float basin = Smooth(-0.6f, 0.86f, MathF.Sin(s * 0.013f - across * 0.004f) - 1.4f * bend);
        float width = 8 + 53 * basin;
        float trench = 1 - Smooth(width * 0.22f, width + 26, gap);
        float branch = gap - width - 29 + 39 * MathF.Sin(0.021f * s + across * 0.009f) + 21 * ledge;
        float split = (1 - Smooth(0, 17, Math.Abs(branch))) * (0.43f + 0.57f * basin);
        float drop = Math.Max(trench, split);

        // Secondary breaks divide the high ground and run back down towards the main rift.
        float shoulder = 118 - 28 * basin + 31 * MathF.Sin(0.022f * s) + 27 * bend;
        float rise = Smooth(0, 49, -block - shoulder);
        rise *= 1 - Smooth(214 + 35 * basin, 298, -block);
        rise *= Smooth(-0.85f, 0.22f, MathF.Cos(0.012f * s + 0.005f * across) + 1.65f * bend);
        float notch = Math.Abs(MathF.Sin(0.024f * s + 0.018f * d + 0.94f * ledge));
        rise *= 0.46f + 0.54f * Smooth(0.01f, 0.26f, notch);

        // Leave a small gap either side of the contour to avoid hairline slivers in clipped Jolt hulls.
        int value = (int)MathF.Round(127 + 127 * (rise * (1 - drop) - drop));
        return (byte)(value < SwimmingLevel ? Math.Min(value, 208) : Math.Max(value, 215));
    }

    internal static void ConfigureChimneys(Biome vents)
    {
        foreach (var (_, source) in vents.WaterSources.Sites)
        {
            if (source.AtChimneys)
                ChimneySpacing = source.Spacing;
        }

        RenderingServer.GlobalShaderParameterSet("ventChimneySpacing", ChimneySpacing);
    }

    internal static Vector2 ChimneyGrid(Vector3 position)
    {
        float x = position.X - 17;
        float z = position.Z + 10;
        return new Vector2(0.8f * x + 0.6f * z, -0.6f * x + 0.8f * z) / ChimneySpacing;
    }

    internal static Vector3 Chimney(Vector2I tile)
    {
        return Chimney(tile, out _);
    }

    internal static Vector3 Chimney(Vector2I tile, out float kind)
    {
        var seed = new Vector3(tile.X * 0.1031f, tile.Y * 0.11369f, (tile.X + tile.Y) * 0.13787f);
        seed -= seed.Floor();
        seed += Vector3.One * seed.Dot(new Vector3(seed.Y, seed.Z, seed.X) + Vector3.One * 19.19f);

        // Third component of the shader hash selects the chimney and its cross-current.
        kind = (seed.Y + seed.Z) * seed.X;
        kind -= MathF.Floor(kind);
        var jitter = new Vector2((seed.X + seed.Y) * seed.Z, (seed.X + seed.Z) * seed.Y);
        float shift = tile.Y * 0.413f;
        var offset = (Vector2)tile + new Vector2(shift - MathF.Floor(shift), 0) + (jitter - jitter.Floor()) * 0.38f;
        return new Vector3(17, 0, -10) + ChimneySpacing *
            new Vector3(0.8f * offset.X - 0.6f * offset.Y, 0, 0.6f * offset.X + 0.8f * offset.Y);
    }

    /// <summary>
    ///   Refresh the square window of samples sent to the GPU. Pass the full width as the offset on first use.
    /// </summary>
    internal static void FillHeightMap(byte[] data, int width, Vector2I origin, Vector2I offset)
    {
        // Shift retained rows in place, then evaluate only the newly exposed strips.
        int start = Math.Clamp(-offset.X, 0, width);
        int end = Math.Clamp(width - offset.X, 0, width);
        for (int i = 0; i < width; ++i)
        {
            int z = offset.Y < 0 ? width - i - 1 : i;
            int row = z * width;
            bool reuse = start < end && z + offset.Y >= 0 && z + offset.Y < width;
            if (reuse)
            {
                int source = (z + offset.Y) * width + start + offset.X;
                Array.Copy(data, source, data, row + start, end - start);
            }

            for (int x = 0; x < (reuse ? start : width); ++x)
                data[row + x] = Sample(origin.X + x, origin.Y + z);

            if (reuse)
            {
                for (int x = end; x < width; ++x)
                    data[row + x] = Sample(origin.X + x, origin.Y + z);
            }
        }
    }

    private static float Smooth(float start, float end, float value)
    {
        float t = Math.Clamp((value - start) / (end - start), 0, 1);
        return t * t * (3 - 2 * t);
    }

    private static byte[] CreateNoise()
    {
        using var noise = new Godot.FastNoiseLite { Seed = 53, Frequency = 0.026f, FractalOctaves = 5 };
        using var image = noise.GetSeamlessImage(1024, 1024);
        image.Convert(Image.Format.L8);
        image.GenerateMipmaps();
        return image.GetData();
    }

    private static float NoiseAt(Vector2 uv, int mip)
    {
        int size = 1024 >> mip;
        int mask = size - 1;
        int offset = mip == 0 ? 0 : 1024 * 1024 + (mip == 2 ? 512 * 512 : 0);
        var p = uv * size - Vector2.One * 0.5f;
        var cell = (Vector2I)p.Floor();
        int left = cell.X & mask;
        int right = (cell.X + 1) & mask;
        int top = offset + (cell.Y & mask) * size;
        int bottom = offset + ((cell.Y + 1) & mask) * size;
        var f = p - cell;
        return Mathf.Lerp(Mathf.Lerp(Noise[top + left], Noise[top + right], f.X),
            Mathf.Lerp(Noise[bottom + left], Noise[bottom + right], f.X), f.Y) / 255 - 0.5f;
    }
}
