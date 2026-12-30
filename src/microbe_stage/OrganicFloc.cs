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
    internal enum Kind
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
                Add(random, Kind.Strand, (previous + point) * 0.5f, bearing, span * 0.63f,
                    0.009f + 0.021f * random.NextSingle(), Straw, decay, 0);
            }

            AddLobe(random, point, lobe.Radius, lobe.Angle, decay, coarse);
        }

        // Independent detail stream keeps changes in grain count from moving the main lobes.
        var dust = new XoShiRo128starstar(~site.Key);
        int flecks = count * (coarse ? 4 : 20);
        for (int i = 0; i < flecks; ++i)
        {
            part = dust.Next(count);
            var lobe = lobes[part];
            float distance = dust.NextSingle();
            var point = lobe.Offset + Axis(dust.NextSingle() * MathF.Tau) * lobe.Radius * (0.15f + distance);
            point.Y += lobe.Radius * (0.25f + dust.NextSingle() * 0.33f);
            float size = 0.015f + 0.047f * MathF.Pow(dust.NextSingle(), 4);
            Add(dust, Kind.Crumb, point, dust.NextSingle() * MathF.Tau, size * 1.3f, size, Straw,
                dust.NextSingle(), 0.28f * MathF.Pow(distance, 5));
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

        // A dark core and branching tufts of marine snow fill one contact disk. Matrix and
        // grain pieces use the decay slot for the amount of trapped pigment, as in physical snow.
        Add(random, Kind.Matrix, center + Vector3.Down * radius * 0.34f, angle, radius * 1.09f, radius * 0.83f,
            stain, 0.83f, 0);
        for (int i = 0; i < 6; ++i)
        {
            float bearing = angle + (i + random.NextSingle()) * MathF.Tau / 6;
            var axis = Axis(bearing);
            var point = center + axis * radius * (0.28f + random.NextSingle() * 0.61f);
            point.Y += radius * (random.NextSingle() * 0.75f - 0.43f);
            float size = radius * (0.38f + 0.33f * random.NextSingle());
            float pigment = 0.33f + 0.64f * random.NextSingle();
            Add(random, Kind.Matrix, point, bearing, size, size * 0.82f, stain, pigment, 0);

            // Some wisps pass in front of the torn membranes, others show through them.
            for (int j = 0; j < 2; ++j)
            {
                var tuft = point + Axis(bearing + random.NextSingle() * 4 - 2) * size * 0.76f;
                tuft.Y += (random.NextSingle() - 0.21f) * size;
                float width = size * (0.22f + random.NextSingle() * 0.36f);

                // Draw the phase even when omitting the smallest wisps. Switching presets
                // must not reroll the embedded remains or the rest of the clump.
                var wisp = new Piece(Kind.Matrix, tuft, bearing, width * 1.2f, width, stain,
                    pigment * 0.72f, random.NextSingle(), 0, part);
                if (!coarse || width >= radius * 0.24f)
                    pieces.Add(wisp);
            }

            if (i % 3 == 0)
            {
                Add(random, Kind.Strand, point + axis * (size * 0.49f), bearing, size * 0.91f,
                    0.008f + random.NextSingle() * 0.013f, Straw, decay, 0.08f);
            }
        }

        // Keep a few recognisable remains inside the gel even in old, dispersed deposits.
        var position = center + Axis(random.NextSingle() * MathF.Tau) * radius * 0.42f;
        position.Y += radius * (0.05f + 0.33f * random.NextSingle());
        float orientation = angle + (random.NextSingle() - 0.5f) * 3.4f;
        float age = 0.24f + 0.53f * decay + 0.19f * random.NextSingle();
        float length = Math.Min(1.25f, radius) * (0.42f + 0.33f * random.NextSingle());
        float choice = part == 0 ? 0 : random.NextSingle();
        if (donor.Eukaryote && choice < 0.38f)
        {
            Add(random, Kind.Organelle, position, orientation, length, length * 0.48f, donor.Pigment, age, 0);
        }
        else if (choice < 0.81f - 0.39f * decay)
        {
            float aspect = Math.Min(4, donor.Shape.AspectRatio);
            float span = Math.Min(radius * 0.84f, length * donor.Shape.Scale * MathF.Sqrt(aspect));
            Add(random, Kind.Husk, position, orientation, span, span / (1.47f * aspect), stain, age, 0);
        }
        else
        {
            Add(random, Kind.Shred, position, orientation, length, length * 0.34f, stain, age, 0);
        }

        var torn = position + Axis(orientation) * (length * 0.79f);
        Add(random, Kind.Shred, torn, orientation + random.NextSingle() * 2, length * 0.41f, length * 0.17f,
            stain, age, 0.04f);
        float bead = length * (0.05f + 0.11f * random.NextSingle());
        Add(random, Kind.Droplet, torn + Axis(angle) * length * 0.34f, angle, bead, bead, Lipid, age, 0.06f);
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
