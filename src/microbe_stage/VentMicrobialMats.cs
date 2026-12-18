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

    internal static bool UseModels(Settings settings)
    {
        return GraphicsPresets.GetPreset(settings) is GraphicsPresets.Preset.High or GraphicsPresets.Preset.VeryHigh;
    }

    internal static MultiMesh CreateModels(List<Cell> cells)
    {
        // Deform a shared sphere into the species' curved capsule in the vertex shader.
        // The whole repeating mat is one draw, including the irregular edges of each lobe.
        var models = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = new SphereMesh { Radius = 1, Height = 2, RadialSegments = 10, Rings = 5 },
            InstanceCount = cells.Count,
        };

        for (int i = 0; i < cells.Count; ++i)
        {
            var cell = cells[i];
            models.SetInstanceTransform(i, cell.Transform);
            models.SetInstanceColor(i, cell.Tint);
            models.SetInstanceCustomData(i, cell.Shape);
        }

        return models;
    }

    internal static ImageTexture CreateBedMap(Node3D tile)
    {
        // VentBed.res contains a half-unit grid split into panels, plus separate instanced
        // outcrops. Sample only the grid. Outcrops occlude the cells through the depth buffer.
        const int size = 512;
        var samples = new float[size * size * 2];
        foreach (var child in tile.GetChildren())
        {
            if (child is not MeshInstance3D panel)
                continue;

            using var arrays = panel.Mesh.SurfaceGetArrays(0);
            var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
            for (int i = 0; i < vertices.Length; ++i)
            {
                var vertex = vertices[i];
                int x = ((int)MathF.Round(vertex.X * 2) + size) % size;
                int z = ((int)MathF.Round(vertex.Z * 2) + size) % size;
                int offset = (z * size + x) * 2;
                samples[offset] = vertex.Y;
                samples[offset + 1] = normals[i].Y;
            }
        }

        var bytes = new byte[samples.Length * sizeof(float)];
        Buffer.BlockCopy(samples, 0, bytes, 0, bytes.Length);
        using var image = Image.CreateFromData(size, size, false, Image.Format.Rgf, bytes);
        return ImageTexture.CreateFromImage(image);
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

    internal Image? Bake(List<Cell>? models = null)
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
                    DrawMat(pixels, details, center, species, models);
            }
        }

        var image = Image.CreateFromData(Size, Size, false, Image.Format.Rgba8, pixels);
        image.GenerateMipmaps();
        return image;
    }

    private static void DrawMat(byte[] pixels, Random random, Vector2 center, MicrobeSpecies species,
        List<Cell>? models)
    {
        var pigment = Photosynthesis.CellPigment(species.Organelles.Organelles);
        var tint = species.Colour.Lerp(new Color(pigment.X, pigment.Y, pigment.Z), pigment.W * 0.8f);
        var shape = species.IsBacteria ? species.Morphology : default;
        float aspect = Math.Min(4, shape.AspectRatio);
        float radius = species.IsBacteria ? Math.Clamp(shape.HalfWidth * 2.4f, 2.65f, 5.8f) :
            Math.Clamp(MathF.Sqrt(species.BaseHexSize) * 2.2f, 5, 8);

        // Pack overlapping microcolonies around a branching path. Local alignment lets the rods
        // turn with each lobe, leaving open channels between branches of the same mat.
        radius *= 0.78f;
        int lobes = random.Next(4, 9);
        Span<Vector2> centres = stackalloc Vector2[lobes];
        centres[0] = center;
        var heading = Vector2.FromAngle(random.NextSingle() * MathF.Tau);
        float spacing = radius * MathF.Sqrt(aspect);
        for (int i = 0; i < lobes; ++i)
        {
            if (i > 0)
            {
                int parent = random.NextSingle() < 0.65f ? i - 1 : random.Next(i);
                heading = heading.Rotated((random.NextSingle() - 0.5f) * 3.8f);
                centres[i] = centres[parent] + heading * spacing * (4.25f + 3.35f * random.NextSingle());
            }

            var axis = heading.Rotated((random.NextSingle() - 0.5f) * 2.4f);
            float scale = i == 0 ? 1 : 0.62f + random.NextSingle() * 0.48f;
            DrawLobe(pixels, random, centres[i], axis, radius * scale, aspect, shape, tint, species.IsBacteria,
                models);
        }
    }

    private static void DrawLobe(byte[] pixels, Random random, Vector2 center, Vector2 axis, float radius,
        float aspect, MorphologySettings shape, Color tint, bool bacteria, List<Cell>? models)
    {
        int count = random.Next(8, 21);
        tint *= 0.64f + random.NextSingle() * 0.52f;
        Span<Vector2> cells = stackalloc Vector2[count];
        cells[0] = Vector2.Zero;
        int placed = 1;
        for (int attempt = 0; attempt < count * 6 && placed < count; ++attempt)
        {
            var offset = cells[random.Next(placed)] + Vector2.FromAngle(random.NextSingle() * MathF.Tau) *
                (1.49f + 0.45f * random.NextSingle());
            if (offset.LengthSquared() > 25 || Math.Abs(offset.X) * aspect > 7)
                continue;

            bool occupied = false;
            for (int i = 0; i < placed; ++i)
            {
                if (offset.DistanceSquaredTo(cells[i]) < 1.78f)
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
            float scale = 0.87f + 0.34f * random.NextSingle() - 0.042f * offset.Length();
            float angle = (random.NextSingle() - 0.5f) * 1.18f / MathF.Sqrt(aspect) + offset.Y * 0.05f;
            var direction = axis.Rotated(angle);
            float variation = random.NextSingle();
            DrawCell(pixels, point, direction, radius * scale, aspect, shape, tint, variation);
            if (models == null)
                continue;

            // Match the painted cell down to the half-texel offset. Leave the mat rotation
            // and wrapping to the shader so the bed and the models always scroll together.
            const float unitsPerPixel = 128.0f / Size;
            var origin = (point + Vector2.One * 0.5f) * unitsPerPixel;
            var along = new Vector3(direction.X, 0, direction.Y);
            var axes = new Basis(along * aspect, Vector3.Up, along.Cross(Vector3.Up))
                .Scaled(Vector3.One * (radius * scale * unitsPerPixel));
            var transform = new Transform3D(axes, new Vector3(origin.X, 0, origin.Y));
            var data = new Color(shape.Curvature * 0.0065f, shape.Taper * 0.006f, variation, bacteria ? 1 : 0);
            models.Add(new Cell(transform, new Color(tint, 1), data));
        }
    }

    private static void DrawCell(byte[] pixels, Vector2 center, Vector2 axis, float radius, float aspect,
        MorphologySettings shape, Color tint, float variation)
    {
        // Bound the rotated capsule, including its curved ends and the translucent film.
        var side = axis.Orthogonal();
        var extent = (axis.Abs() * (aspect - 1) + Vector2.One * 2.1f) * radius;
        for (int y = (int)MathF.Ceiling(center.Y - extent.Y); y <= center.Y + extent.Y; ++y)
        {
            for (int x = (int)MathF.Ceiling(center.X - extent.X); x <= center.X + extent.X; ++x)
            {
                var delta = (new Vector2(x, y) - center) / radius;
                float along = delta.Dot(axis);
                float pole = Math.Min(1, along * along / (aspect * aspect));
                float across = delta.Dot(side) - shape.Curvature * 0.0065f * (pole - 0.35f);
                across /= 1 - shape.Taper * 0.006f * pole;
                float cap = Math.Max(0, Math.Abs(along) - aspect + 1);
                float d = across * across + cap * cap;
                if (d > 2.56f)
                    continue;

                // A faint shared film connects the cells, with a thin rim and a darker inclusion on each.
                float cover = Math.Clamp((2.56f - d) * 0.22f + Math.Max(0, 1.32f - d) * 2, 0, 1);
                float body = Math.Clamp((1.08f - d) * 6, 0, 1);
                float rim = Math.Max(0, 1 - Math.Abs(d - 0.71f) * 2.9f);
                float spot = Math.Max(0, 1 - 4 * (across * across + MathUtils.Square(along - variation + 0.5f)));
                float value = (0.16f + variation * 0.49f - spot * 0.22f - across * 0.13f) * body;
                var colour = tint * (value + 0.12f) + new Color(0.45f, 0.68f, 0.74f) * (0.08f + rim * 0.49f);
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

    internal readonly record struct Cell(Transform3D Transform, Color Tint, Color Shape);
}
