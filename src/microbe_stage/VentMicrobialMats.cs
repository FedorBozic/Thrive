using System;
using System.Collections.Generic;
using Godot;
using Xoshiro.PRNG32;

/// <summary>
///   Bakes scattered groups of sessile microbes onto the vent bed when a patch is applied.
///   No entities, per-cell meshes or simulation updates are needed for this distant layer.
/// </summary>
internal sealed class VentMicrobialMats
{
    // Six texels per world unit before background blur. The layer wraps across all four edges.
    private const int Size = 768;
    private const int Grid = 8;

    private readonly List<(MicrobeSpecies Species, long Population)> candidates = new();
    private readonly double total;
    private readonly long seed;

    public VentMicrobialMats(Patch patch)
    {
        seed = patch.DynamicDataSeed ^ ((long)patch.ID << 32);

        // TODO: When encrusting evolves as a trait, use the real attachment rules here and reserve
        // the interactive wall surfaces for living encrusters. These distant copies remain scenery.
        foreach (var species in patch.SpeciesInPatch.Keys)
        {
            if (species is not MicrobeSpecies microbe || species.Obsolete ||
                species.Behaviour.Activity >= Constants.SESSILE_ACTIVITY_THRESHOLD)
            {
                continue;
            }

            var population = patch.GetSpeciesGameplayPopulation(species);
            if (population <= 0)
                continue;

            candidates.Add((microbe, population));
            total += population;
        }

        // Dictionary order can differ after loading the same patch.
        candidates.Sort(static (a, b) => a.Species.ID.CompareTo(b.Species.ID));
    }

    internal MicrobeSpecies? Pick(double fraction)
    {
        double target = fraction * total;
        foreach (var candidate in candidates)
        {
            target -= candidate.Population;
            if (target < 0)
                return candidate.Species;
        }

        return null;
    }

    internal Image? Bake()
    {
        if (candidates.Count == 0)
            return null;

        var pixels = new byte[Size * Size * 4];

        // Keep placement independent of how many cells we draw for each species.
        var random = new XoShiRo128starstar(seed);
        var details = new XoShiRo128starstar(~seed);
        for (int z = 0; z < Grid; ++z)
        {
            for (int x = 0; x < Grid; ++x)
            {
                if (random.NextSingle() > 0.53f)
                    continue;

                var center = new Vector2(x + random.NextSingle(), z + random.NextSingle()) * (Size / Grid);
                if (Pick(random.NextDouble()) is { } species)
                    DrawMat(pixels, details, center, species);
            }
        }

        var image = Image.CreateFromData(Size, Size, false, Image.Format.Rgba8, pixels);
        image.GenerateMipmaps();
        return image;
    }

    private static void DrawMat(byte[] pixels, Random random, Vector2 center, MicrobeSpecies species)
    {
        var pigment = Photosynthesis.CellPigment(species.Organelles.Organelles);
        var tint = species.Colour.Lerp(new Color(pigment.X, pigment.Y, pigment.Z), pigment.W * 0.8f);
        var shape = species.IsBacteria ? species.Morphology : default;
        float aspect = Math.Min(4, shape.AspectRatio);
        float radius = species.IsBacteria ? Math.Clamp(shape.HalfWidth * 2.4f, 2.65f, 5.8f) :
            Math.Clamp(MathF.Sqrt(species.BaseHexSize) * 2.2f, 5, 8);

        // Grow an irregular patch from a founder. Use a stretched local coordinate system to keep
        // neighbouring rods roughly aligned, with smaller cells and gaps around the margins.
        int count = random.Next(10, 23);
        Span<Vector2> cells = stackalloc Vector2[count];
        cells[0] = Vector2.Zero;
        var axis = Vector2.FromAngle(random.NextSingle() * MathF.Tau);
        int placed = 1;
        for (int attempt = 0; attempt < count * 6 && placed < count; ++attempt)
        {
            var offset = cells[random.Next(placed)] + Vector2.FromAngle(random.NextSingle() * MathF.Tau) *
                (1.64f + 0.54f * random.NextSingle());
            if (Math.Abs(offset.X) * aspect > 9 || Math.Abs(offset.Y) > 7)
                continue;

            bool occupied = false;
            for (int i = 0; i < placed; ++i)
            {
                if (offset.DistanceSquaredTo(cells[i]) < 2.35f)
                {
                    occupied = true;
                    break;
                }
            }

            if (!occupied)
                cells[placed++] = offset;
        }

        foreach (var offset in cells[..placed])
        {
            var point = center + (axis * (aspect * offset.X) + axis.Orthogonal() * offset.Y) * radius;
            float scale = 0.78f + 0.31f * random.NextSingle() - 0.013f * offset.Length();
            float angle = (random.NextSingle() - 0.5f) * 1.32f / MathF.Sqrt(aspect) + offset.Y * 0.05f;
            var direction = axis.Rotated(angle);
            DrawCell(pixels, point, direction, radius * scale, aspect, shape, tint, random.NextSingle());
        }
    }

    private static void DrawCell(byte[] pixels, Vector2 center, Vector2 axis, float radius, float aspect,
        MorphologySettings shape, Color tint, float variation)
    {
        int reach = (int)MathF.Ceiling(radius * (aspect + 0.9f));
        var side = axis.Orthogonal();
        for (int y = (int)center.Y - reach; y <= (int)center.Y + reach; ++y)
        {
            for (int x = (int)center.X - reach; x <= (int)center.X + reach; ++x)
            {
                var delta = (new Vector2(x, y) - center) / radius;
                float along = delta.Dot(axis);
                float pole = Math.Min(1, along * along / (aspect * aspect));
                float across = delta.Dot(side) - shape.Curvature * 0.0065f * (pole - 0.35f);
                across /= 1 - shape.Taper * 0.006f * pole;
                float cap = Math.Max(0, Math.Abs(along) - aspect + 1);
                float d = across * across + cap * cap;
                if (d > 1.65f)
                    continue;

                // A shadow at the contact, a thin membrane and a darker inclusion in the interior.
                float cover = Math.Clamp((1.65f - d) * 1.35f, 0, 1);
                float body = Math.Clamp((1.08f - d) * 6, 0, 1);
                float rim = Math.Max(0, 1 - Math.Abs(d - 0.71f) * 2.9f);
                float spot = Math.Max(0, 1 - 4 * (across * across + MathUtils.Square(along - variation + 0.5f)));
                float value = (0.28f + variation * 0.32f - spot * 0.22f - across * 0.13f) * body;
                var colour = tint * value + new Color(0.45f, 0.68f, 0.74f) * (0.10f * body + rim * 0.61f);
                int index = ((y + Size) % Size * Size + (x + Size) % Size) * 4;
                if (cover * 255 < pixels[index + 3])
                    continue;

                pixels[index] = (byte)Math.Min(255, colour.R8);
                pixels[index + 1] = (byte)Math.Min(255, colour.G8);
                pixels[index + 2] = (byte)Math.Min(255, colour.B8);
                pixels[index + 3] = (byte)(cover * 255);
            }
        }
    }
}
