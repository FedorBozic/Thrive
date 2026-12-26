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
    private const int BedSize = 512;

    private readonly List<(MicrobeSpecies Species, double Population)> candidates = new();
    private readonly double total;
    private readonly long seed;

    public VentMicrobialMats(Patch patch)
    {
        seed = patch.DynamicDataSeed ^ ((long)patch.ID << 32);

        // TODO: Replace the shared sessile/population proxy with separate attachment, EPS and
        // streamer suitability rules when those traits evolve. Mats, streamers and hanging gardens
        // must still use living patch residents. Reserve interactive walls for real encrusters.
        foreach (var species in patch.SpeciesInPatch.Keys)
        {
            if (species is not MicrobeSpecies microbe || species.Obsolete ||
                species.Behaviour.Activity >= Constants.SESSILE_ACTIVITY_THRESHOLD)
            {
                continue;
            }

            double population = patch.GetSpeciesGameplayPopulation(species);
            if (population <= 0)
                continue;

            HasBacteria |= microbe.IsBacteria;
            candidates.Add((microbe, population));
            total += population;
        }

        // Dictionary order can differ after loading the same patch.
        candidates.Sort(static (a, b) => a.Species.ID.CompareTo(b.Species.ID));
    }

    internal bool HasBacteria { get; }

    internal static bool UseModels(Settings settings)
    {
        return GraphicsPresets.GetPreset(settings) is GraphicsPresets.Preset.High or GraphicsPresets.Preset.VeryHigh;
    }

    internal static MultiMesh CreateModels(List<Cell> cells, bool streamers = false)
    {
        // Each batch shares its geometry, including the tubes used by hanging gardens.
        // Translucent instances within a MultiMesh are drawn in buffer order, from bed to crown.
        cells.Sort(static (a, b) => a.SurfaceHeight.CompareTo(b.SurfaceHeight));
        var models = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = streamers ?
                new CylinderMesh
                {
                    TopRadius = 1,
                    BottomRadius = 1,
                    Height = 2,
                    RadialSegments = 6,
                    Rings = 27,
                    CapTop = false,
                    CapBottom = false,
                }
                : new SphereMesh { Radius = 1, Height = 2, RadialSegments = 14, Rings = 7 },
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

    internal static ImageTexture CreateBedMap(Node3D tile, out BedSurface surface)
    {
        // VentBed.res contains a half-unit grid split into panels, plus separate instanced
        // outcrops. Sample only the grid. Outcrops occlude the cells through the depth buffer.
        var samples = new float[BedSize * BedSize * 2];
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
                int x = ((int)MathF.Round(vertex.X * 2) + BedSize) % BedSize;
                int z = ((int)MathF.Round(vertex.Z * 2) + BedSize) % BedSize;
                int offset = (z * BedSize + x) * 2;
                samples[offset] = vertex.Y;
                samples[offset + 1] = normals[i].Y;
            }
        }

        surface = new BedSurface(samples);
        var bytes = new byte[samples.Length * sizeof(float)];
        Buffer.BlockCopy(samples, 0, bytes, 0, bytes.Length);
        using var image = Image.CreateFromData(BedSize, BedSize, false, Image.Format.Rgf, bytes);
        return ImageTexture.CreateFromImage(image);
    }

    internal static Color Pigment(MicrobeSpecies species)
    {
        return species.Colour;
    }

    internal Random GardenRandom(long site)
    {
        return new XoShiRo128starstar(seed ^ site);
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

    internal Image? Bake(List<Cell>? models = null, List<Cell>? streamers = null)
    {
        if (candidates.Count == 0)
            return null;

        var pixels = new byte[Size * Size * 4];

        // Keep placement independent of how many cells we draw for each species.
        var random = new XoShiRo128starstar(seed);
        var details = new XoShiRo128starstar(~seed);
        var growth = models == null ? null : new XoShiRo128starstar(seed ^ 0x706F6C79);
        for (int z = 0; z < Grid; ++z)
        {
            for (int x = 0; x < Grid; ++x)
            {
                if (random.NextSingle() > 0.53f)
                    continue;

                var center = new Vector2(x + random.NextSingle(), z + random.NextSingle()) * (Size / Grid);
                if (Pick(random.NextDouble()) is { } species)
                {
                    // Keep the host species of each lobe. A eukaryotic mat cannot seed bacterial filaments.
                    DrawMat(pixels, details, center, species, models, growth, species.IsBacteria ? streamers : null);
                }
            }
        }

        var image = Image.CreateFromData(Size, Size, false, Image.Format.Rgba8, pixels);
        image.GenerateMipmaps();
        return image;
    }

    private static void DrawMat(byte[] pixels, Random random, Vector2 center, MicrobeSpecies species,
        List<Cell>? models, Random? growth, List<Cell>? streamers)
    {
        var tint = Pigment(species);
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
            int first = models?.Count ?? 0;
            DrawLobe(pixels, random, centres[i], axis, radius * scale, aspect, shape, tint, species.IsBacteria,
                models);

            if (models != null && growth != null && (i == 0 || growth.NextSingle() < 0.46f))
                BuildTower(models, models[first], growth, -heading, streamers);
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

    private static void BuildTower(List<Cell> models, Cell founder, Random random, Vector2 branch,
        List<Cell>? streamers)
    {
        // Use the cell at the centre of this lobe as the template for every layer, including its
        // pigment, curvature and taper. Leave channels between towers and vary the width of the crown.
        var axes = founder.Transform.Basis;
        float radius = axes.Y.Length();
        float aspect = axes.X.Length() / radius;
        float width = radius * MathF.Sqrt(aspect);
        float spread = width * (1.82f + random.NextSingle() * 1.12f);
        float height = Math.Min(8.2f, radius * (2.8f + 10.8f * random.NextSingle()));
        float phase = random.NextSingle() * MathF.Tau;
        var lean = Vector2.FromAngle(phase) * (0.29f * height);
        float cap = Math.Min(height * 0.44f, radius * 2.04f);
        float stalk = height - cap;
        float top = height + cap + radius;

        // A stable visual maturity for the whole lobe, independent of generation or population.
        // Extend an asymmetric shoulder back along the existing branch towards its parent.
        float maturity = founder.Shape.B;
        var tint = new Color(founder.Tint, maturity);
        var shoulder = branch * (spread * (0.52f + 0.86f * maturity));

        // Overlapping volumes of extracellular polymeric substances (EPS) form the narrower
        // stalk and the lobed cap. A negative fourth component selects the matrix shader.
        models.Add(Layer(Vector2.Zero, stalk * 0.49f, spread * 0.87f, 1.0f, phase,
            new Color(stalk * 0.73f, 0.07f, random.NextSingle(), -1)));
        models.Add(Layer(Vector2.Zero, height - cap * 0.38f, spread * 1.23f, 1.15f, phase,
            new Color(cap * 1.52f, 0.29f, random.NextSingle(), -1)));
        models.Add(Layer(shoulder, stalk * 0.74f, spread * 0.72f, 1.5f, branch.Angle(),
            new Color(cap * 1.27f, 0.12f, maturity, -1)));

        // Stagger the cells around the column, then curl out over the cap. Scatter both the
        // angle and height to break up regular rings without losing the spaces between cells.
        int sides = (int)MathF.Ceiling(stalk / radius * 2.4f);
        int crown = (int)MathF.Ceiling(2.4f * MathUtils.Square(spread / width));

        // Crown cells carry short tufts or longer streamers. Reuse their variation so enabling
        // or omitting the second batch never changes the species, placement or geometry of a mat.
        bool turf = maturity < 0.36f;
        int tuft = turf ? crown : Math.Min(crown, 3 + (int)(maturity * 6));
        float angle = phase;
        for (int i = 0; i < sides + crown; ++i)
        {
            angle += 2.4f + (random.NextSingle() - 0.5f) * 0.45f;
            float t = (i + random.NextSingle()) / sides;
            float fraction = i < sides ? 0.48f : MathF.Sqrt((i - sides + 0.5f) / crown);
            float elevation = i < sides ? stalk * t : height + cap * (0.65f - fraction * fraction);
            float reach = spread * fraction * (0.80f + 0.32f * random.NextSingle());
            var offset = Vector2.FromAngle(angle) * reach;
            float towardsBranch = Math.Max(0, offset.Dot(branch) / spread);
            offset += shoulder * towardsBranch * 0.69f;
            elevation *= 1 - 0.31f * towardsBranch;
            var traits = founder.Shape;
            traits.B = random.NextSingle();
            float size = radius * (0.75f + 0.25f * random.NextSingle());
            models.Add(Layer(offset, elevation, size, aspect, angle + 1.1f + random.NextSingle(), traits));

            if (streamers != null && i >= sides && i < sides + tuft)
            {
                float length = (4.0f + 14.0f * traits.B) * (0.6f + 0.64f * maturity);
                float thickness = Math.Clamp(size * (0.23f + 0.13f * MathF.Cos(angle)), 0.046f, 0.21f);
                if (turf)
                {
                    length = 0.9f + 2.6f * traits.B;
                    thickness *= 0.56f;
                }
                else if (maturity > 0.87f)
                {
                    length *= 1.44f;
                }

                // The tube starts at this exact crown cell. Its first axis carries the length,
                // and the fourth custom channel distinguishes it from cells and matrix.
                var data = new Color(aspect, MathF.Sin(angle), traits.B, 2);
                streamers.Add(Layer(offset, elevation, thickness, length / thickness, angle, data));

                // Fine companions initially follow the same bend, then separate downstream.
                if (turf || (thickness > 0.085f && traits.B > 0.4f))
                {
                    data.G += turf ? 0.63f : 0.19f;
                    data.B += 0.075f;
                    float fine = thickness * 0.54f;
                    streamers.Add(Layer(offset, elevation, fine, 0.88f * length / fine, angle, data));
                }
            }
        }

        Cell Layer(Vector2 offset, float elevation, float size, float elongation, float rotation, Color shape)
        {
            // Keep a single bed anchor so the whole tower wraps and fades together. The shader
            // reads the lateral offset from the up axis and the clearance needed from the third axis.
            offset += lean * (elevation / height);
            var axis = new Vector3(MathF.Cos(rotation), 0, MathF.Sin(rotation));
            var basis = new Basis(axis * (size * elongation), new Vector3(offset.X, size, offset.Y),
                axis.Cross(Vector3.Up) * (size + top));
            var transform = new Transform3D(basis, founder.Transform.Origin + Vector3.Up * elevation);
            return new Cell(transform, tint, shape);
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

    internal readonly record struct Cell(Transform3D Transform, Color Tint, Color Shape)
    {
        // Order the outside of the translucent matrix after the cells it encloses.
        public float SurfaceHeight => Transform.Origin.Y + (Shape.A < 0 ? Shape.R : 0);
    }

    /// <summary>
    ///   Keep the bed map's height channel available to live cell graphics without a GPU readback.
    /// </summary>
    internal sealed class BedSurface(float[] samples)
    {
        public float ReliefScale { get; private set; }

        public void UpdateDistance(float bedDistance)
        {
            // Match the zoom-dependent displacement in VentRelief.bedLevel.
            ReliefScale = MathUtils.InterpolateSmoothStep(0.47f, 0.69f, (bedDistance - 17) / 43);
        }

        public float HeightOffset(Vector3 position)
        {
            // Same repeating, bilinear lookup as VentMatCell, relative to PLUME_BASE.
            var point = new Vector2(position.X, position.Z) * 2;
            var cell = (Vector2I)point.Floor();
            var f = point - cell;
            int left = cell.X.PositiveModulo(BedSize);
            int right = (left + 1) % BedSize;
            int top = cell.Y.PositiveModulo(BedSize) * BedSize;
            int bottom = (top + BedSize) % (BedSize * BedSize);
            float a = float.Lerp(samples[2 * (top + left)], samples[2 * (top + right)], f.X);
            float b = float.Lerp(samples[2 * (bottom + left)], samples[2 * (bottom + right)], f.X);
            return (float.Lerp(a, b, f.Y) - 5) * ReliefScale;
        }
    }
}
