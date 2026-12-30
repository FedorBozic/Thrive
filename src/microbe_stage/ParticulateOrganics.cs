using System;
using System.Collections.Generic;
using Godot;
using Xoshiro.PRNG32;

/// <summary>
///   Realise the patch's particulate biomass in fixed blocks of water. Aggregates, snow and dissolved
///   release points can independently reconstruct a tile without advancing any simulation random stream.
/// </summary>
internal readonly record struct ParticulateOrganics(long Seed, double Concentration, ChunkConfiguration? Snow = null)
{
    public const int Spacing = 42;
    public const double TileVolume = Spacing * Spacing * MicrobeSpawner.MicrolitresPerArea;
    public const int BlockSide = 5;
    public const int MaxLobes = 13;
    public const int MaxFragments = 10;

    private const int Tiles = BlockSide * BlockSide;
    private const double CoarseFraction = 0.75;
    private const double FragmentMass = 0.1;

    public static ParticulateOrganics For(Patch patch)
    {
        long seed = WorldSeed.Derive(patch.DynamicDataSeed, WorldSeed.Domain.OrganicGraveyards, patch.ID);
        bool snow = patch.Biome.Chunks.TryGetValue(MarineSnowDensityEffect.MarineSnowConfiguration, out var chunk) &&
            chunk.Meshes.Count > 0 && chunk.Compounds != null &&
            chunk.Compounds.TryGetValue(Compound.Glucose, out var glucose) && glucose.Amount > 0;
        return new ParticulateOrganics(seed, patch.CurrentSnapshot.OrganicMatter.Particulate, snow ? chunk : null);
    }

    // Keep contact geometry independent of mesh detail, resident species and the camera.
    public static int Lobes(Deposit site, Span<Lobe> lobes, out float decay)
    {
        var random = new XoShiRo128starstar(long.RotateLeft(site.Key, 17));
        float richness = (float)Math.Sqrt(site.Biomass / (site.Biomass + 1));
        decay = random.NextSingle();
        float spread = 0.42f + 0.96f * decay;
        float direction = random.NextSingle() * MathF.Tau;
        if (site.Normal != Vector3.Zero)
            direction = MathF.Atan2(site.Normal.Z, site.Normal.X) + MathF.PI * 0.5f;

        // Wander along a spine with lateral branches. Leave open water between the outer branches.
        int count = 2 + (int)(richness * 11);
        for (int i = 0; i < count; ++i)
        {
            float radius = (0.49f + richness * 1.53f) * (0.51f + random.NextSingle() * 0.82f);
            float angle = direction + (random.NextSingle() - 0.5f) * 2.7f;
            int parent = 0;
            var point = Vector3.Zero;
            if (i > 0)
            {
                parent = i < 3 || random.NextSingle() < 0.35f ? random.Next(i) : i - 2;
                if (i % 2 == 1)
                    angle += MathF.PI;

                var axis = new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));
                point = lobes[parent].Offset + axis * radius * (0.8f + random.NextSingle() * 1.36f) * spread;
                point.Y = (random.NextSingle() - 0.5f) * radius;
                point -= site.Normal * Math.Min(0, point.Dot(site.Normal));
            }

            lobes[i] = new Lobe(point, radius, angle, parent);
        }

        return count;
    }

    public static Fragment NextFragment(Random random)
    {
        var offset = new Vector3(random.NextSingle() - 0.5f, 0, random.NextSingle() - 0.5f) * Spacing;
        return new Fragment(offset, random.NextSingle(), random.NextSingle());
    }

    // Use the same sampling area for dissolved hotspots and particles, with independent
    // draws. Share the entire excess among the selected tiles. A zero draw stays diffuse.
    public static double DissolvedExcess(long seed, Vector2I tile, double concentration, out double diffuse)
    {
        const double targetMass = 0.05;
        int x = tile.X.PositiveModulo(BlockSide);
        int z = tile.Y.PositiveModulo(BlockSide);
        var block = tile - new Vector2I(x, z);
        var random = new XoShiRo128starstar(WorldSeed.Derive(seed, WorldSeed.Domain.OrganicAllocation,
            ((long)block.X << 32) | (uint)block.Y));
        double total = concentration * TileVolume * Tiles;
        int count = (int)Math.Min(Tiles, total / targetMass + random.NextDouble());
        diffuse = count == 0 ? concentration : 0;
        return count > 0 && ShuffleRank(z * BlockSide + x, random) < count ? concentration * Tiles / count : 0;
    }

    public Portion Sample(Vector2I tile, VentWalls? walls)
    {
        if (Concentration <= 0)
            return default;

        // Pool about one reference field. Use floor division on both sides of the world origin.
        int x = tile.X.PositiveModulo(BlockSide);
        int z = tile.Y.PositiveModulo(BlockSide);
        var block = tile - new Vector2I(x, z);
        var random = new XoShiRo128starstar(WorldSeed.Derive(Seed, WorldSeed.Domain.OrganicAllocation,
            ((long)block.X << 32) | (uint)block.Y));
        double total = Concentration * TileVolume * Tiles;
        double coarse = total * CoarseFraction;

        // A full coarse site carries one ancestral cell. The fractional last site can only take
        // the actual remainder. If it misses its draw, that material joins the loose fragments.
        // At very high concentrations grow the parcels instead of creating unbounded geometry.
        int sites = (int)Math.Min(Tiles, coarse + random.NextDouble());
        double allocated = coarse >= Tiles ? coarse : Math.Min(coarse, sites);
        double loose = total - allocated;
        int groups = (int)Math.Min(Tiles * MaxFragments, loose / FragmentMass + random.NextDouble());
        int index = z * BlockSide + x;
        int rank = ShuffleRank(index, random);
        int fragments = groups / Tiles;
        if (ShuffleRank(index, random) < groups % Tiles)
            ++fragments;

        double fragmentBiomass = groups > 0 ? loose * fragments / groups : 0;
        double dispersed = groups == 0 ? loose / Tiles : 0;
        if (rank >= sites)
            return new Portion(null, fragments, fragmentBiomass, dispersed);

        double mass = coarse >= Tiles ? coarse / Tiles : Math.Min(1, allocated - rank);
        var site = Place(tile, mass, walls);
        return new Portion(site, fragments, fragmentBiomass, dispersed + (mass - (site?.Biomass ?? 0)));
    }

    /// <summary>
    ///   Use the biome recipe's ratios and lifetime. Only the carbon in this parcel can fund the chunk.
    ///   Chunk configurations share their dictionaries with the template, so replace the whole dictionary.
    /// </summary>
    public ChunkConfiguration CreateSnow(double biomass)
    {
        var chunk = Snow ?? throw new InvalidOperationException("No marine snow in this biome");
        var recipe = chunk.Compounds!;
        double scale = MicrobeSpecies.StructuralGlucose(biomass) / recipe[Compound.Glucose].Amount;
        chunk.Compounds = new Dictionary<Compound, ChunkConfiguration.ChunkCompound>(recipe.Count);
        foreach (var (compound, value) in recipe)
        {
            chunk.Compounds.Add(compound,
                new ChunkConfiguration.ChunkCompound { Amount = (float)(value.Amount * scale) });
        }

        chunk.VentAmount *= (float)scale;
        return chunk;
    }

    public long FragmentKey(Vector2I tile)
    {
        return WorldSeed.Derive(Seed, WorldSeed.Domain.OrganicFragments, ((long)tile.X << 32) | (uint)tile.Y);
    }

    // Follow one tile through a Fisher-Yates shuffle without constructing a permutation per tile.
    private static int ShuffleRank(int index, Random random)
    {
        for (int i = Tiles - 1; i > 0; --i)
        {
            int swap = random.Next(i + 1);
            if (index == i)
            {
                index = swap;
            }
            else if (index == swap)
            {
                index = i;
            }
        }

        return index;
    }

    private Deposit? Place(Vector2I tile, double mass, VentWalls? walls)
    {
        long key = WorldSeed.Derive(Seed, WorldSeed.Domain.OrganicGraveyards, ((long)tile.X << 32) | (uint)tile.Y);
        var random = new XoShiRo128starstar(key);

        // In a snow biome each coarse parcel becomes either a physical chunk or a lobed aggregate.
        bool snow = random.NextDouble() < 0.5 && Snow.HasValue;
        var offset = new Vector2(random.NextSingle(), random.NextSingle()) * 0.84f + Vector2.One * 0.08f;
        var p = ((Vector2)tile + offset) * Spacing;
        var position = new Vector3(p.X, 0, p.Y);
        var normal = Vector3.Zero;
        if (walls != null)
        {
            // Intercept loose flocs on the water side of an actual exposed contour. Keep deep rock empty.
            if (walls.TryFindSurface(position, 10, out var surface, out var outward))
            {
                position = surface + outward * 1.25f;
                normal = outward;

                // Retain more material in recesses shielded by a second face than on exposed ridges.
                var tangent = outward.Cross(Vector3.Up) * 5;
                if (!walls.IsSolid(position + tangent) && !walls.IsSolid(position - tangent))
                    mass *= 0.64;
            }

            if (walls.IsSolid(position))
                return null;
        }

        return new Deposit(key, position, normal, mass, snow);
    }

    public readonly record struct Deposit(long Key, Vector3 Position, Vector3 Normal, double Biomass, bool IsSnow);

    public readonly record struct Lobe(Vector3 Offset, float Radius, float Angle, int Parent);

    public readonly record struct Fragment(Vector3 Offset, float Layer, float Depth)
    {
        public float Radius => 0.43f + 0.98f * Depth;
    }

    public readonly record struct Portion(Deposit? Site, int Fragments, double FragmentBiomass, double Dispersed);
}
