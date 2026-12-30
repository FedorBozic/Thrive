using System;
using System.Collections.Generic;
using Arch.Core;
using Arch.Core.Extensions;
using AutoEvo;
using Components;
using Godot;
using SharedBase.Archive;
using Systems;
using Xoshiro.PRNG32;

/// <summary>
///   Projects the accessible DOM and POM inventories into representative water samples.
///   The live stage and Auto-Evo describe the same food at different scales. Local uptake draws
///   from the cloud grid and sampled particles. The patch ledger belongs exclusively to Auto-Evo.
/// </summary>
internal sealed class DissolvedOrganics
{
    // The grid and saved pulses encode concentration, not the mass of a whole microlitre.
    // Preserve their visual intensity. Integrating over the actual pixel volume gives the
    // inventory available for uptake, independent of cloud resolution.
    internal const double SampleVolume = ParticulateOrganics.TileVolume;
    internal const double ConcentrationPerDensity = SampleVolume /
        (DensityAreaPerConcentration * MicrobeSpawner.MicrolitresPerArea);

    private const float DensityAreaPerConcentration = 1600;
    private const int Spacing = ParticulateOrganics.Spacing;

    // Five points of expression at half saturation supply the reference glycolytic rate
    // of 1.2 amol hexose/s. Half saturation is measured in accessible units per microlitre.
    private const double MaximumCarbon = 4 * 6 * 1.2;
    private const double HalfSaturation = 60;

    private readonly HashSet<Vector2I> released = new();
    private readonly List<Pulse> pending = new();

    private CompoundCloudPlane? plane;
    private ParticulateCloud? particulate;
    private bool legacyParticles;
    private int channel;
    private ParticulateOrganics particles;
    private long sampleSeed;
    private OrganicReservoir.Stock stock;
    private bool vents;
    private Vector2I? center;

    // Six imported carbon equivalents enter the same hexose reserve used by fixation.
    public static double GlucosePerUnit => SimulationParameters.GetCompound(Compound.Glucose).Physical
        .FromAttomoles(CarbonPerUnit / 6);

    public ParticleDigestion Digestion { get; } = new();

    private static double CarbonPerUnit => SimulationParameters.GetCompound(Compound.DissolvedOrganicMatter)
        .Physical.ToAttomoles(1);

    /// <summary>
    ///   Both soluble uptake and extracellular digestion reach half their respective rates
    ///   at five protein points. Apply surface exposure or particle contact only once.
    /// </summary>
    public static double ExpressionFactor(int share, double exposure = 1)
    {
        return exposure * share / (share + 5.0);
    }

    public static double MaximumRate(int expression, double exposure)
    {
        return ExpressionFactor(expression, exposure) * MaximumCarbon / CarbonPerUnit;
    }

    public static double Exposure(in Entity entity, MicrobeSpecies species, float absorptionRate)
    {
        int size = 1;
        if (entity.Has<MicrobeColony>())
        {
            size = entity.Get<MicrobeColony>().ColonyMembers.Length;
        }
        else if (entity.Has<MicrobeColonyMember>() &&
            entity.Get<MicrobeColonyMember>().GetColonyFromMember(out var leader))
        {
            size = leader.Get<MicrobeColony>().ColonyMembers.Length;
        }

        // The absorber already includes membrane permeability and crowding. Colony contacts
        // reduce the exposed area available for organic import.
        return species.Morphology.SurfaceArea / default(MorphologySettings).SurfaceArea *
            absorptionRate * (1 - (1 - 1.0 / size) * (species.CompactColony ? 0.22 : 0.10));
    }

    public static double Saturation(double concentration)
    {
        return concentration / (concentration + HalfSaturation);
    }

    public void Bind(List<CompoundCloudPlane> clouds)
    {
        plane = clouds.Find(c => c.HandlesCompound(Compound.DissolvedOrganicMatter));
        if (plane != null)
            channel = Array.IndexOf(plane.Compounds, Compound.DissolvedOrganicMatter);

        var pom = clouds.Find(c => c.HandlesCompound(Compound.ParticulateOrganicMatter));
        particulate = pom == null ? null : new ParticulateCloud(pom);
        Digestion.Cloud = legacyParticles ? null : particulate;
    }

    public void SetPatch(Patch patch, int generation)
    {
        particles = ParticulateOrganics.For(patch);
        stock = patch.CurrentSnapshot.OrganicMatter;
        vents = patch.BiomeType == BiomeType.Vents;
        var next = WorldSeed.Derive(particles.Seed, WorldSeed.Domain.DissolvedOrganics, generation);
        if (next == sampleSeed)
            return;

        sampleSeed = next;
        center = null;
        legacyParticles = false;
        Digestion.Cloud = particulate;
        Digestion.Clear();
        released.Clear();
        pending.Clear();

        // A new generation in the same patch retains ordinary clouds. Replacing the organic
        // sample must not stack the old generation's leftovers on top of its new inventory.
        plane?.ScaleCompound(Compound.DissolvedOrganicMatter, 0);
        particulate?.Clear();
    }

    public void CancelPulses()
    {
        pending.Clear();
    }

    public void Update(CompoundCloudSystem clouds, Vector3 player, VentWalls walls, float delta, SpawnSystem? spawns)
    {
        bool soluble = stock.Dissolved > 0 && plane != null;
        if (!soluble && particles.Concentration <= 0)
            return;

        for (int i = pending.Count - 1; i >= 0; --i)
        {
            var pulse = pending[i];
            pulse.Delay -= delta;
            if (pulse.Delay > 0)
            {
                pending[i] = pulse;
                continue;
            }

            pending.RemoveAt(i);

            // Cloud coordinates wrap internally. Don't release an abandoned pulse across the map.
            var offset = pulse.Position - player;
            if (Math.Abs(offset.X) < 190 && Math.Abs(offset.Z) < 190)
                Spread(clouds, pulse.Position, pulse.Concentration, 4, pulse.Angle, walls);
        }

        var next = (Vector2I)(new Vector2(player.X, player.Z) / Spacing).Floor();
        if (next == center)
            return;

        center = next;
        Digestion.BeginSample();
        var terrain = vents || walls.Pool.HasValue ? walls : null;
        for (int z = -3; z <= 3; ++z)
        {
            for (int x = -3; x <= 3; ++x)
            {
                var tile = next + new Vector2I(x, z);
                var portion = particles.Sample(tile, terrain);

                // Rebuild the contact index only for older, stationary deposits. The moving
                // POM inventory lives in the saved density grid and is released exactly once.
                bool fresh = released.Add(tile);
                if (fresh || Digestion.Cloud == null)
                    Digestion.AddTile(particles, tile, portion, terrain);

                if (!fresh)
                    continue;

                var site = portion.Site;
                if (site is { IsSnow: true } parcel && spawns != null)
                    spawns.QueueMarineSnow(particles.CreateSnow(parcel.Biomass), parcel.Position, parcel.Key);

                if (soluble)
                    Release(clouds, tile, walls, site);
            }
        }
    }

    /// <summary>
    ///   Concurrent feeders share one finite local supply. Recalculate saturation on contention.
    ///   Return the absorbed DOM in biomass units for sensing. The cell stores only glucose equivalents.
    /// </summary>
    public float Import(Vector3 position, int expression, double exposure, CompoundBag bag, float delta,
        double affinity = 1, double particleImport = 0)
    {
        var cloud = plane;
        if (cloud == null || delta <= 0 || exposure <= 0 || expression <= 0 ||
            !cloud.ContainsPosition(position, out int x, out int y))
        {
            return 0;
        }

        float space = bag.GetFreeSpaceForCompound(Compound.Glucose);
        if (space <= 0)
            return 0;

        double conversion = GlucosePerUnit;
        double volume = cloud.CloudResolution * cloud.CloudResolution * MicrobeSpawner.MicrolitresPerArea;
        double maximum = MaximumRate(expression, exposure);
        double remaining = maximum * delta - particleImport;
        if (remaining <= 0)
            return 0;

        while (true)
        {
            float density = cloud.Density[x + y * cloud.PlaneSize][channel];
            if (density <= 0)
                return 0;

            double concentration = density * ConcentrationPerDensity;
            double available = concentration * volume;
            double demand = Math.Min(remaining, maximum * Saturation(concentration * affinity) * delta);
            float fraction = (float)Math.Min(1, Math.Min(space / conversion, demand) / available);
            float glucose = (float)(available * fraction * conversion);
            float stored = bag.GetCompoundAmount(Compound.Glucose);
            if (stored + glucose == stored || density - density * fraction == density)
                return 0;

            if (cloud.TakeCompoundInterlocked(channel, x, y, fraction, density, out float taken))
            {
                double imported = taken * ConcentrationPerDensity * volume;
                bag.AddCompound(Compound.Glucose, (float)(imported * conversion), false, "DISSOLVED_ORGANIC_MATTER");
                return (float)imported;
            }
        }
    }

    public void Write(ISArchiveWriter writer)
    {
        writer.Write(sampleSeed);
        writer.Write(released.Count);
        foreach (var tile in released)
            writer.Write(tile);

        writer.Write(pending.Count);
        foreach (var pulse in pending)
        {
            writer.Write(pulse.Position);
            writer.Write(pulse.Concentration);
            writer.Write(pulse.Angle);
            writer.Write(pulse.Delay);
        }

        Digestion.Write(writer);
        writer.Write(Digestion.Cloud != null);
    }

    public void Read(ISArchiveReader reader, ushort version)
    {
        sampleSeed = reader.ReadInt64();
        center = null;
        released.Clear();
        pending.Clear();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; ++i)
            released.Add(reader.ReadVector2I());

        count = reader.ReadInt32();
        for (int i = 0; i < count; ++i)
            pending.Add(new Pulse(reader.ReadVector3(), reader.ReadFloat(), reader.ReadFloat(), reader.ReadFloat()));

        Digestion.Clear();
        if (version >= 6)
            Digestion.Read(reader);

        // Keep a partially eaten particle sample intact until the next patch or generation.
        legacyParticles = version < 7 || !reader.ReadBool();
    }

    private void Release(CompoundCloudSystem clouds, Vector2I tile, VentWalls walls, ParticulateOrganics.Deposit? site)
    {
        var random = new XoShiRo128starstar(WorldSeed.Derive(sampleSeed, WorldSeed.Domain.DissolvedOrganics,
            ((long)tile.X << 32) | (uint)tile.Y));
        float concentration = (float)(stock.Dissolved * DissolvedOrganicPressure.AccessibleFraction);

        // Concentrate a share of existing solutes around a deposit. POM supplies no carbon here.
        // Open water still has irregular pockets of dissolved substrate without any visible particles.
        var origin = new Vector3(tile.X, 0, tile.Y) * Spacing;
        var focus = site?.Position ?? origin + new Vector3(random.NextSingle(), 0, random.NextSingle()) * Spacing;
        float angle = random.NextSingle() * MathF.Tau;
        float localized = site.HasValue ? 0.68f : 0.32f;
        Spread(clouds, focus, concentration * localized * 0.65f, site.HasValue ? 4 : 7, angle, walls);
        pending.Add(new Pulse(focus, concentration * localized * 0.35f, angle + 1, 9 + random.NextSingle() * 25));

        for (int i = 0; i < 3; ++i)
        {
            var offset = new Vector3(random.NextSingle(), 0, random.NextSingle()) * Spacing;
            Spread(clouds, origin + offset, concentration * (1 - localized) / 3, 12,
                random.NextSingle() * MathF.Tau, walls);
        }
    }

    private void Spread(CompoundCloudSystem clouds, Vector3 position, float concentration, float radius, float angle,
        VentWalls walls)
    {
        // A pulse falling on a ridge enters at the nearest bank. Keep the full dose in accessible water.
        bool pool = walls.Pool.HasValue;
        if (pool && walls.IsSolid(position) && walls.TryFindSurface(position, 64, out var edge, out var normal))
            position = edge + normal;

        // Equal-mass spiral sampling gives a dense centre and feathered, anisotropic margins.
        // The ordinary cloud solver handles all subsequent diffusion and transport.
        const int samples = 96;
        float density = concentration * DensityAreaPerConcentration / (samples * clouds.Resolution * clouds.Resolution);
        var axis = new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));
        var lateral = axis.Cross(Vector3.Up);
        for (int i = 0; i < samples; ++i)
        {
            float distance = radius * i / samples;
            var (sin, cos) = MathF.SinCos(i * 2.3999632f);
            var point = position + (axis * cos + lateral * (0.58f * sin)) * distance;
            if ((!vents && !pool) || !walls.IsSolid(point))
            {
                clouds.AddCloud(Compound.DissolvedOrganicMatter, density, point);
            }
            else if (pool)
            {
                clouds.AddCloud(Compound.DissolvedOrganicMatter, density, position);
            }
        }
    }

    private record struct Pulse(Vector3 Position, float Concentration, float Angle, float Delay);
}
