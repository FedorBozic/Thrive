using System;
using System.Collections.Generic;
using Godot;
using Xoshiro.PRNG32;

/// <summary>
///   Build a porous aggregate as overlapping lobes joined by strands of extracellular polymer.
///   All sizes are in swimming-plane units. A single depth-ordered batch holds a site's remains.
/// </summary>
internal sealed class OrganicFloc
{
    private static readonly Color Straw = new(0.85f, 0.69f, 0.43f);
    private static readonly Color Chaff = new(0.55f, 0.39f, 0.24f);
    private static readonly Color Lipid = new(1.0f, 0.74f, 0.29f);

    private static readonly SphereMesh Sphere = new() { Radius = 1, Height = 2, RadialSegments = 16, Rings = 16 };
    private static readonly SphereMesh Simple = new() { Radius = 1, Height = 2, RadialSegments = 8, Rings = 7 };

    private readonly List<Piece> pieces = new();
    private readonly List<Source> sources = new();

    private double total;
    private int part;

    // Keep in sync with OrganicFloc.gdshader.
    private enum Kind
    {
        Matrix,
        Husk,
        Shred,
        Droplet,
        Strand,
        Crumb,
        Organelle,
        Mucus,
        Swarm,
    }

    public static Mesh Geometry(bool distant)
    {
        return distant ? Simple : Sphere;
    }

    public void SetSources(Patch patch)
    {
        // Current residents are a proxy. The reservoir doesn't record which cells died or sank here.
        sources.Clear();
        total = 0;
        foreach (var (species, population) in patch.SpeciesInPatch)
        {
            if (population <= 0 || species is not MicrobeSpecies microbe || species.Obsolete)
                continue;

            var shape = microbe.IsBacteria ? microbe.Morphology : default;
            sources.Add(new Source(species.ID, population, VentMicrobialMats.Pigment(microbe),
                shape, !microbe.IsBacteria));
            total += population;
        }

        sources.Sort(static (a, b) => a.Id.CompareTo(b.Id));
    }

    public MultiMesh Build(ParticulateOrganics.Deposit site, bool coarse, bool distant)
    {
        pieces.Clear();

        Span<ParticulateOrganics.Lobe> lobes = stackalloc ParticulateOrganics.Lobe[ParticulateOrganics.MaxLobes];
        int count = ParticulateOrganics.Lobes(site, lobes, out float decay);
        var random = new XoShiRo128starstar(site.Key);
        for (int i = 0; i < count; ++i)
        {
            part = i;
            var lobe = lobes[i];
            var point = lobe.Offset;
            if (i > 0)
            {
                var previous = lobes[lobe.Parent].Offset;
                float span = point.DistanceTo(previous);
                float bearing = MathF.Atan2(point.Z - previous.Z, point.X - previous.X);
                for (int j = 0; j < 3; ++j)
                {
                    Add(random, Kind.Strand, (previous + point) * 0.5f, bearing, span * 0.63f,
                        0.009f + 0.021f * random.NextSingle(), Straw, decay, 0);
                }
            }

            AddLobe(random, point, lobe.Radius, lobe.Angle, decay, coarse);
        }

        // Independent detail stream keeps changes in debris count from moving the main lobes.
        var dust = new XoShiRo128starstar(~site.Key);
        int flecks = count * (coarse ? 8 : 29);
        for (int i = 0; i < flecks; ++i)
        {
            part = dust.Next(count);
            var origin = lobes[part].Offset;
            float distance = dust.NextSingle();
            var point = origin + Axis(dust.NextSingle() * MathF.Tau) * (0.35f + distance * distance * 3.4f);
            point.Y += 2 * dust.NextSingle() - 1;
            float size = 0.024f + 0.082f * MathF.Pow(dust.NextSingle(), 4);
            Add(dust, Kind.Crumb, point, dust.NextSingle() * MathF.Tau, size * (1 + dust.NextSingle()), size,
                Chaff.Lerp(Straw, dust.NextSingle()), decay, distance * distance);
        }

        return CreateBatch(distant, site.Normal != Vector3.Zero);
    }

    /// <summary>
    ///   Scattered material between the main deposits. The same patch sample controls the expected
    ///   count and placement. The host stays at swimming depth even when depth effects are off.
    /// </summary>
    public MultiMesh? BuildFragments(long key, Vector3 origin, int count, bool vents,
        bool depthLayers, bool distant, bool wireframeModeLocked = false, TidePoolGeology? pool = null)
    {
        if (count <= 0)
            return null;

        pieces.Clear();
        var random = new XoShiRo128starstar(key);
        for (int i = 0; i < count; ++i)
        {
            part = i;
            var fragment = ParticulateOrganics.NextFragment(random);
            var position = fragment.Offset;

            // Every group consumes the same placement draws, regardless of graphics settings.
            if ((vents && VentGeology.IsSolid(origin + position)) ||
                pool?.HeightAt(origin + position) >= TidePoolGeology.SwimmingLevel)
            {
                continue;
            }

            position.Y = -0.3f - fragment.Depth * 0.9f;
            AddFragment(new XoShiRo128starstar(key ^ (i + 1)), position, fragment, depthLayers);
        }

        return pieces.Count == 0 ? null : CreateBatch(distant, false, (wireframeModeLocked || vents) && depthLayers);
    }

    private static Vector3 Axis(float angle)
    {
        return new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));
    }

    private MultiMesh CreateBatch(bool distant, bool anchored, bool allowSwarms = false)
    {
        pieces.Sort(static (a, b) => a.Position.Y.CompareTo(b.Position.Y));
        if (allowSwarms)
        {
            // Append a transparent envelope for occasional loose husks at swimming depth.
            // Keep the host's motion and random sequence intact across view and LOD changes.
            const float chance = 0.35f;
            int count = pieces.Count;
            for (int i = 0; i < count; ++i)
            {
                var host = pieces[i];
                if (host.Kind == Kind.Husk && host.Position.Y is < 0 and > -2 && host.Phase < chance)
                    pieces.Add(host with { Kind = Kind.Swarm, Decay = host.Phase / chance });
            }
        }

        var mesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = Geometry(distant),
            InstanceCount = pieces.Count,
        };

        // One upload per aggregate. The three transform rows precede colour and custom data.
        var buffer = new float[pieces.Count * 20];
        for (int i = 0; i < pieces.Count; ++i)
        {
            var piece = pieces[i];
            var along = Axis(piece.Angle);
            var across = along.Cross(Vector3.Up);
            int start = i * 20;
            buffer[start] = across.X * piece.Width;
            buffer[start + 1] = along.X * piece.Length;
            buffer[start + 3] = piece.Position.X;
            buffer[start + 6] = piece.Width;
            buffer[start + 7] = piece.Position.Y - (piece.Drift < 0 ? 0 : 2.1f);
            buffer[start + 8] = across.Z * piece.Width;
            buffer[start + 9] = along.Z * piece.Length;
            buffer[start + 11] = piece.Position.Z;
            buffer[start + 12] = piece.Tint.R;
            buffer[start + 13] = piece.Tint.G;
            buffer[start + 14] = piece.Tint.B;

            // Four per-instance vec4 uniforms hold the remaining fractions. Sorting preserves this index.
            buffer[start + 15] = piece.Part / 16.0f;
            buffer[start + 16] = (float)piece.Kind;
            buffer[start + 17] = piece.Phase;
            buffer[start + 18] = piece.Decay;
            buffer[start + 19] = piece.Drift + (anchored ? 2 : 0);
        }

        mesh.Buffer = buffer;
        return mesh;
    }

    private void AddFragment(Random random, Vector3 position, ParticulateOrganics.Fragment fragment, bool depthLayers)
    {
        var source = Pick(random.NextDouble());
        float direction = MathF.Tau * random.NextSingle();
        float size = fragment.Radius;
        float age = 0.34f + 0.59f * random.NextSingle();
        var tint = source.Pigment.Lerp(Straw, age * 0.55f);

        // A negative drift stores a common animation phase so a torn membrane and its
        // inclusions sway together.
        float drift = -1 - random.NextSingle();
        if (random.NextSingle() < 0.36f)
        {
            var axis = Axis(direction);
            var gel = tint.Lerp(new Color(0.53f, 0.82f, 0.74f), 0.68f);
            for (int i = -1; i <= 1; ++i)
            {
                var center = position + axis * (size * i * 1.15f);
                Add(random, Kind.Mucus, center, direction + 0.36f * i, size * 1.85f,
                    size * (0.5f + random.NextSingle() * 0.65f), gel, age, drift);
                Add(random, Kind.Strand, center, direction, size * 1.86f, 0.024f, gel, age, drift);
            }
        }
        else
        {
            Add(random, Kind.Husk, position, direction, size, size * 0.59f, tint, age, drift);
            int shards = random.Next(1, 4);
            for (int i = 0; i < shards; ++i)
            {
                var offset = Axis(MathF.Tau * random.NextSingle()) * size * (0.46f + random.NextSingle());
                Add(random, Kind.Shred, position + offset, direction + random.NextSingle() * 2,
                    size * (0.23f + random.NextSingle() * 0.55f), size * 0.19f, tint, age, drift);
            }
        }

        // Only decorative droplets can go out of focus. A graphics preset cannot hide a meal.
        if (fragment.Layer < 0.4f)
        {
            if (!depthLayers)
                return;

            position.Y = fragment.Layer < 0.16f ? 4 + fragment.Depth * 5 : -6 - fragment.Depth * 5;
        }

        for (int i = 0; i < 5; ++i)
        {
            var offset = Axis(random.NextSingle() * MathF.Tau) * (size * random.NextSingle() * 1.4f);
            float r = size * (0.03f + 0.09f * random.NextSingle());
            Add(random, Kind.Droplet, position + offset, direction, r, r, Lipid, age, drift);
        }
    }

    private void AddLobe(Random random, Vector3 center, float radius, float angle, float decay, bool coarse)
    {
        var donor = Pick(random.NextDouble());
        var stain = donor.Pigment.Lerp(Straw, 0.14f + decay * 0.52f);
        Add(random, Kind.Matrix, center + Vector3.Down * 0.46f, angle, radius * 1.64f, radius, stain, decay, 0);

        int count = 4 + (int)(radius * 4);
        for (int i = 0; i < count; ++i)
        {
            var point = center + Axis(random.NextSingle() * MathF.Tau) * radius * random.NextSingle();
            float orientation = angle + (random.NextSingle() - 0.5f) * 3.4f;
            point.Y += random.NextSingle() * 1.17f - 0.52f;
            float size = (0.25f + random.NextSingle() * 0.44f) * Math.Min(1, radius) * (1.35f - decay * 0.8f);
            float age = 0.82f * decay + 0.18f * random.NextSingle();
            float choice = random.NextSingle();
            if (choice < 0.59f - age * 0.47f)
            {
                float aspect = Math.Min(4, donor.Shape.AspectRatio);
                float width = size * donor.Shape.Scale / MathF.Cbrt(aspect);
                Add(random, Kind.Husk, point, orientation, width * aspect * 1.3f, width, stain, age, 0);
            }
            else if (choice < 0.67f)
            {
                Add(random, Kind.Shred, point, orientation, size * 2.25f, size * 0.57f, stain, age, 0.08f);
            }
            else if (donor.Eukaryote && choice < 0.81f)
            {
                Add(random, Kind.Organelle, point, orientation, size, size * 0.48f, donor.Pigment, age, 0);
            }
            else
            {
                float bead = size * (0.15f + random.NextSingle() * 0.31f);
                Add(random, Kind.Droplet, point, orientation, bead, bead, Lipid, age, 0.14f);
            }
        }

        if (coarse)
            return;

        var fibers = new XoShiRo128starstar(BitConverter.SingleToInt32Bits(angle + radius));
        for (int i = 0; i < 5; ++i)
        {
            var point = center + Axis(fibers.NextSingle() * MathF.Tau) * radius * 0.67f;
            Add(fibers, Kind.Strand, point, angle + fibers.NextSingle(), radius * 1.26f,
                0.009f + fibers.NextSingle() * 0.018f, stain, decay, 0.08f);
        }
    }

    private Source Pick(double fraction)
    {
        double weight = total * fraction;
        foreach (var source in sources)
        {
            weight -= source.Population;
            if (weight < 0)
                return source;
        }

        // Imported or old material in a patch without residents.
        return new Source(0, 0, Chaff, default, false);
    }

    private void Add(Random random, Kind kind, Vector3 point, float angle, float length, float width,
        Color tint, float decay, float drift)
    {
        pieces.Add(new Piece(kind, point, angle, length, width, tint, decay, random.NextSingle(), drift, part));
    }

    private readonly record struct Source(uint Id, double Population, Color Pigment, MorphologySettings Shape,
        bool Eukaryote);

    private readonly record struct Piece(Kind Kind, Vector3 Position, float Angle, float Length, float Width,
        Color Tint, float Decay, float Phase, float Drift, int Part);
}
