using System;
using Godot;

/// <summary>
///   A continuous network of scoured basins in world XZ. The first sample is the rock at swimming
///   depth. The second describes a separate roof above an open passage, never a collision.
/// </summary>
internal readonly struct TidePoolGeology(long seed)
{
    public const float SwimmingLevel = 127.5f;

    // Leave a ridge between adjacent bends even when both carry large swimmers.
    private const int Pitch = 100;
    private const int Group = 3;
    private const int LagoonWidth = 9 * Pitch;
    private const int LagoonHeight = 6 * Pitch;

    public long Seed { get; } = seed;

    public Vector2 BasinCenter(int i, int j)
    {
        var center = new Vector2(i, j) * Pitch + Offset(i, j, Hash(i, j));
        return new Vector2(0.8f * center.X - 0.6f * center.Y, 0.6f * center.X + 0.8f * center.Y);
    }

    public byte Sample(int x, int z, out byte roof)
    {
        float u = x * VentGeology.Spacing;
        float v = z * VentGeology.Spacing;

        // Warp the banks and both ends of the passages together. Work in the rotated drainage grid.
        float along = 0.8f * u + 0.6f * v + 3.6f * MathF.Sin(0.105f * v + 0.048f * u);
        float across = 0.8f * v - 0.6f * u + 3.5f * MathF.Sin(0.111f * u - 0.065f * v);
        int column = (int)MathF.Round(along / Pitch);
        int row = (int)MathF.Round(across / Pitch);
        float basin = Lagoon(u, v);
        if (basin < -18)
        {
            roof = 0;
            return 0;
        }

        float channel = 16;
        float arch = -16;

        // A large bay can spill across a grid boundary. Union the nearby basins and evaluate
        // each shared pass only from its western or northern end, independent of the tile loading it.
        for (int j = row - 1; j <= row + 1; ++j)
        {
            float zOffset = across - j * Pitch;
            for (int i = column - 1; i <= column + 1; ++i)
            {
                float xOffset = along - i * Pitch;

                // Include the flared mouth behind an offset basin centre and the roof above each bend.
                bool east = xOffset >= -Pitch / 2 && Math.Abs(zOffset) < 62;
                bool south = zOffset >= -Pitch / 2 && Math.Abs(xOffset) < 62;
                if (!east && !south && xOffset * xOffset + zOffset * zOffset > 90 * 90)
                    continue;

                uint key = Hash(i, j);
                var start = Offset(i, j, key);
                float dx = xOffset - start.X;
                float dz = zOffset - start.Y;
                basin = Math.Min(basin, Basin(dx, dz, key, i == 0 && j == 0));
                if (east)
                    channel = Math.Min(channel, Pass(dx, dz, start, key, i, j, true, ref arch));
                if (south)
                    channel = Math.Min(channel, Pass(dx, dz, start, key, i, j, false, ref arch));
            }
        }

        float chips = 0.95f * MathF.Sin(u * 0.32f - v * 0.19f) + ((Hash(x, z) >> 16) & 15) * 0.13f - 0.975f;

        // The roof ends where a tunnel opens into a basin, even if another cove cuts into its side.
        roof = Encode(Math.Min(arch, basin + 2) + chips * 0.5f);
        return Encode(Math.Min(basin, channel) + chips);
    }

    /// <summary>
    ///   Vertical position of the rock relative to the swimming plane. Keep the sign and zero of
    ///   the collision field, even in the narrowest cracks. Beyond the banks the bed keeps its own
    ///   relief when the distance field saturates. Bed attachments use the same profile as the mesh.
    /// </summary>
    public float RockElevation(float x, float z, float edge)
    {
        float shelf = ReliefNoise(x * 0.034f + z * 0.021f, z * 0.055f - x * 0.031f);
        float ridge = ReliefNoise(z * 0.146f + x * 0.055f, x * 0.095f - z * 0.045f);
        float chips = ReliefNoise(x * 0.33f - z * 0.16f, z * 0.39f + x * 0.21f);
        float relief = MathUtils.SmoothStep(0.63f * shelf + 0.29f * ridge + 0.20f * chips - 0.06f);
        if (edge < 0)
        {
            float depth = 3.2f + 6.8f * relief;
            return -depth * MathUtils.SmoothStep(-edge / (4 + 0.78f * depth));
        }

        float lip = 2.6f * MathUtils.SmoothStep(edge / 2.8f);
        return lip + (1.2f + 4.1f * relief) * MathUtils.SmoothStep((edge - 1.3f) / 6);
    }

    public float HeightAt(Vector3 position, byte[]? samples = null, int stride = 0)
    {
        var p = new Vector2(position.X, position.Z) / VentGeology.Spacing;
        var cell = (Vector2I)p.Floor();
        var f = p - cell;
        float a;
        float b;
        float d;
        if (samples != null)
        {
            // Use the world cell even for small negative coordinates which round onto the far
            // border if the section origin is subtracted first.
            int index = cell.Y.PositiveModulo(stride - 1) * stride + cell.X.PositiveModulo(stride - 1);
            a = samples[index];
            b = samples[index + (f.X > f.Y ? 1 : stride)];
            d = samples[index + stride + 1];
        }
        else
        {
            a = Sample(cell.X, cell.Y, out _);
            b = f.X > f.Y ? Sample(cell.X + 1, cell.Y, out _) : Sample(cell.X, cell.Y + 1, out _);
            d = Sample(cell.X + 1, cell.Y + 1, out _);
        }

        return a * (1 - Math.Max(f.X, f.Y)) + b * Math.Abs(f.X - f.Y) + d * Math.Min(f.X, f.Y);
    }

    internal uint Hash(int x, int z)
    {
        unchecked
        {
            uint h = (uint)(Seed ^ (Seed >> 32)) ^ ((uint)x * 0x9E3779B9 + (uint)z * 0x85EBCA6B);
            h = (h ^ (h >> 16)) * 0x7FEB352D;
            h = (h ^ (h >> 15)) * 0x846CA68B;
            return h ^ (h >> 16);
        }
    }

    private static byte Encode(float value)
    {
        // Quantize before either meshing or clipping. A bounded set of profiles lets thousands of
        // bank triangles share Jolt shapes and keeps the cut away from degenerate grid vertices.
        int magnitude = Math.Min(127, 4 + 10 * (int)(Math.Abs(value) * 0.8f));
        return (byte)(value < 0 ? 127 - magnitude : 128 + magnitude);
    }

    private static Vector2 Offset(int i, int j, uint key)
    {
        if (i == 0 && j == 0)
            return Vector2.Zero;

        return new Vector2((((key >> 8) & 31) - 15.5f) * 0.9f, (((key >> 21) & 31) - 15.5f) * 0.9f);
    }

    private static float Basin(float x, float z, uint key, bool origin)
    {
        float radius = (key >> 28) switch
        {
            1 or 2 or 3 or 9 => 7 + (key & 3),
            0 or 4 or 5 or 14 or 15 => 29 + (key & 7),
            _ => 13 + (key & 15) * 0.74f,
        };

        // Leave the origin clear for a new player, including on seeds with a tiny first pool.
        if (origin)
            radius = Math.Clamp(radius, 18, 23);

        float reach = 1.5f * radius + 16;
        if (x * x + z * z > reach * reach)
            return 16;

        var (sin, cos) = MathF.SinCos(((key >> 4) & 15) * MathF.Tau / 16);
        float s = x * cos + z * sin;
        float t = z * cos - x * sin;
        float aspect = 1 + ((key >> 13) & 7) * 0.091f;

        // Scour an asymmetric lobe along the bedding, sometimes with a second offset hollow.
        float bowl = MathF.Sqrt(s * s + t * t * aspect * aspect) - radius;
        float lobe = Length(s - 0.82f * radius, t + 0.32f * radius) - radius * 0.61f;
        float distance = Math.Min(bowl, lobe);
        if ((key & 0x100000) != 0)
        {
            float hollow = Length(s + 0.69f * radius, t - 0.51f * radius);
            distance = Math.Min(distance, hollow - radius * 0.58f);
        }

        return distance;
    }

    private static float Length(float x, float z)
    {
        return MathF.Sqrt(x * x + z * z);
    }

    private float ReliefNoise(float x, float z)
    {
        int i = (int)MathF.Floor(x);
        int j = (int)MathF.Floor(z);
        float u = MathUtils.SmoothStep(x - i);
        float v = MathUtils.SmoothStep(z - j);
        float top = float.Lerp(Hash(i, j), Hash(i + 1, j), u);
        float bottom = float.Lerp(Hash(i, j + 1), Hash(i + 1, j + 1), u);
        return float.Lerp(top, bottom, v) / uint.MaxValue;
    }

    // Every non-root basin drains to one neighbour strictly closer to its group's root.
    // One crossing per shared group boundary then connects these trees in both directions.
    private bool DrainsAlong(int i, int j, bool horizontal, int direction)
    {
        int x = (int)MathF.Floor((float)i / Group);
        int z = (int)MathF.Floor((float)j / Group);
        uint root = Hash(x, z);
        int dx = x * Group + (int)(root % Group) - i;
        int dz = z * Group + (int)((root >> 8) % Group) - j;
        bool alongX = dz == 0 || (dx != 0 && (Hash(i, j) & 0x8000) != 0);
        return alongX == horizontal && (horizontal ? dx : dz) * direction > 0;
    }

    private bool Connected(int i, int j, bool horizontal)
    {
        int along = horizontal ? i : j;
        if (along.PositiveModulo(Group) != Group - 1)
        {
            return DrainsAlong(i, j, horizontal, 1) ||
                DrainsAlong(horizontal ? i + 1 : i, horizontal ? j : j + 1, horizontal, -1);
        }

        int across = horizontal ? j : i;
        int row = (int)MathF.Floor((float)across / Group);
        uint crossing = Hash(along, row) >> (horizontal ? 4 : 12);
        return across.PositiveModulo(Group) == crossing % Group;
    }

    private float Lagoon(float x, float z)
    {
        // One large opening per region. Expand an existing node so the surrounding passes always
        // connect to it. Even the widest scalloped shore fits inside its region with room to spare.
        int column = (int)MathF.Floor(x / LagoonWidth);
        int row = (int)MathF.Floor(z / LagoonHeight);
        uint key = Hash(column, row);
        float u = (column + 0.5f) * LagoonWidth + (((key >> 8) & 31) - 15.5f) * 1.45f;
        float v = (row + 0.5f) * LagoonHeight;
        var center = BasinCenter((int)MathF.Round((0.8f * u + 0.6f * v) / Pitch),
            (int)MathF.Round((0.8f * v - 0.6f * u) / Pitch));

        // At the upper end the axes span 1.5 full 16:9 fields at maximum microbe zoom. These
        // are fixed world distances, independent of display settings and the current camera.
        float scale = (key & 7) / 7.0f;
        float radius = Constants.MICROBE_CAMERA_MAX_HEIGHT * (0.65f + 0.85f * scale);
        float span = radius * float.Lerp(1.1f, 16.0f / 9, scale);
        float dx = x - center.X;
        float dz = z - center.Y;
        if (Math.Abs(dx) > span + 22 || Math.Abs(dz) > radius + 22)
            return 16;

        // Offset successive cross sections, preserving the extremes of the two axes.
        float s = dx / span;
        float t = dz / radius;
        float phase = ((key >> 16) & 31) * MathF.Tau / 32;
        float a = s + (1 - s * s) * 0.13f * MathF.Sin(5 * t + phase);
        float b = t + (1 - t * t) * 0.18f * MathF.Sin(7 * s - phase);
        return (Length(a, b) - 1) * radius + MathF.Sin(dx * 0.09f + dz * 0.13f) * 3;
    }

    private float Pass(float x, float z, Vector2 start, uint key, int i, int j, bool horizontal, ref float arch)
    {
        key ^= horizontal ? 0xB5297A4Du : 0x68E31DA4u;
        int nextI = horizontal ? i + 1 : i;
        int nextJ = horizontal ? j : j + 1;
        var end = Offset(nextI, nextJ, Hash(nextI, nextJ));
        float dx = end.X - start.X + (horizontal ? Pitch : 0);
        float dz = end.Y - start.Y + (horizontal ? 0 : Pitch);
        float length = Length(dx, dz);

        // In the frame of the line between centres, bends are transverse displacements in world units.
        float along = (x * dx + z * dz) / length;
        float across = (z * dx - x * dz) / length;
        if (along < -26 || along > length + 26 || Math.Abs(across) > 46)
            return 16;

        bool open = Connected(i, j, horizontal);
        bool blind = !open && ((key >> 18) & 7) != 0;
        if (blind)
        {
            if ((key & 0x80000000) != 0)
            {
                along = length - along;
                across = -across;
            }

            length *= 0.44f + ((key >> 21) & 15) * 0.017f;
        }

        // Measure to the nearest segment so bends retain their width on the inside corner.
        float bend = (8 + (key & 15) * 0.72f) * ((key & 16) == 0 ? -1 : 1);
        float turn = bend * ((key & 96) == 0 ? 0.43f : -0.84f);
        float nearest = float.MaxValue;
        float progress = 0;
        Segment(0, 0, 0.30f * length, bend, 0);
        Segment(0.30f * length, bend, 0.68f * length, turn, 1);
        Segment(0.68f * length, turn, length, 0, 2);
        float distance = MathF.Sqrt(nearest);

        // Blind fissures admit larger swimmers at the mouth but still taper towards the tip.
        // Some end in a scoured pocket. None is required to reach the next basin.
        if (blind)
        {
            float crack = distance - (9.0f - 5.0f * progress);
            if ((key & 0x30000) == 0)
                crack = Math.Min(crack, Length(along - length, across) - (7 + (key & 3)));

            return crack;
        }

        float neck = Math.Abs(progress - 0.5f);
        float flare = 8 * neck * neck;
        if (!open)
            return distance - (10.0f + (key & 3) * 0.75f + flare);

        // This is a half-width before warping and erosion. Leave turning space for
        // a radius-eight cell even where the warp compresses a bend in the main route.
        float width = 14.5f + ((key >> 16) & 7) * 0.5f + flare;
        if (((key >> 12) & 3) == 0)
        {
            float cover = 0.22f + ((key >> 9) & 7) * 0.017f;
            arch = Math.Max(arch, Math.Min((cover - neck) * length, width + 6 - distance));
        }

        return distance - width;

        void Segment(float from, float offset, float to, float shift, int index)
        {
            float run = to - from;
            float rise = shift - offset;
            float u = along - from;
            float v = across - offset;
            float t = Math.Clamp((u * run + v * rise) / (run * run + rise * rise), 0, 1);
            u -= t * run;
            v -= t * rise;
            float squared = u * u + v * v;
            if (squared >= nearest)
                return;

            nearest = squared;
            progress = (index + t) / 3;
        }
    }
}
