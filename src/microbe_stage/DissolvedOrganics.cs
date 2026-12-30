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
///   from the background, cloud grid and snow. The patch ledger belongs exclusively to Auto-Evo.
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
    private const double ParticleMixing = 0.01;
    private const int FollowUpCount = 2;
    private const double FollowUpFraction = 0.2;

    // Five points of expression at half saturation supply the reference glycolytic rate
    // of 1.2 amol hexose/s. Half saturation is measured in accessible units per microlitre.
    private const double MaximumCarbon = 4 * 6 * 1.2;
    private const double HalfSaturation = 60;

    // A tile's entry doubles as its one-time opening marker. Only the serial streaming
    // pass changes the dictionary. Parallel importers lock the water they actually share.
    private readonly Dictionary<Vector2I, Sample> samples = new();
    private readonly Sample empty = new(0, 0);
    private readonly List<Outlet> outlets = new();
    private readonly List<Pulse> pending = new();
    private readonly List<(uint Species, int Index, ICellDefinition Cell, double Weight)> residents = new();

    private Patch? sourcePatch;
    private CompoundCloudPlane? plane;
    private ParticulateCloud? particulate;
    private bool legacyParticles;
    private bool legacySources;
    private int channel;
    private ParticulateOrganics particles;
    private long sampleSeed;
    private OrganicReservoir.Stock stock;
    private OrganicReservoir.Stock excess;
    private float dissolvedRadiusScale;
    private float dissolvedInterval;
    private float particulateInterval;
    private bool vents;
    private Vector2I? center;

    // Six imported carbon equivalents enter the same hexose reserve used by fixation.
    public static double GlucosePerUnit => SimulationParameters.GetCompound(Compound.Glucose).Physical
        .FromAttomoles(CarbonPerUnit / 6);

    public ParticleDigestion Digestion { get; } = new();

    internal OrganicReservoir.Stock Background { get; private set; }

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

    public void SetPatch(Patch patch, int generation, double secondsPerDay = 60)
    {
        particles = ParticulateOrganics.For(patch);
        sourcePatch = patch;
        residents.Clear();
        stock = patch.CurrentSnapshot.OrganicMatter;
        vents = patch.BiomeType == BiomeType.Vents;
        var next = WorldSeed.Derive(particles.Seed, WorldSeed.Domain.DissolvedOrganics, generation);
        if (next != sampleSeed)
            legacySources = false;

        double dissolved = stock.Dissolved * DissolvedOrganicPressure.AccessibleFraction;
        double mixing = patch.BiomeTemplate.MixingPerDay /
            SimulationParameters.Instance.MarineChemistry.ReferenceMixingPerDay;
        excess = legacySources ? new OrganicReservoir.Stock(dissolved, stock.Particulate) :
            FocusedStock(dissolved, stock.Particulate, mixing);
        Background = new OrganicReservoir.Stock(dissolved - excess.Dissolved, stock.Particulate - excess.Particulate);
        dissolvedRadiusScale = (float)Math.Sqrt(Microbiome.MixingCoverage(patch.BiomeTemplate.MixingPerDay));
        dissolvedInterval = (float)(secondsPerDay * (1 + mixing) * 0.25);
        particulateInterval = (float)(secondsPerDay * (1 + ParticleMixing * mixing) * 0.5);

        if (next == sampleSeed)
            return;

        sampleSeed = next;
        center = null;
        legacyParticles = false;
        Digestion.Cloud = particulate;
        Digestion.Clear();
        samples.Clear();
        CancelPulses();

        // A new generation in the same patch retains ordinary clouds. Replacing the organic
        // sample must not stack the old generation's leftovers on top of its new inventory.
        plane?.ScaleCompound(Compound.DissolvedOrganicMatter, 0);
        particulate?.Clear();
    }

    public void CancelPulses()
    {
        pending.Clear();
        outlets.Clear();
    }

    public void Update(CompoundCloudSystem clouds, Vector3 player, VentWalls walls, float delta, SpawnSystem? spawns)
    {
        bool soluble = stock.Dissolved > 0 && plane != null;
        if (!soluble && particles.Concentration <= 0)
            return;

        var terrain = vents || walls.Pool.HasValue ? walls : null;
        bool legacy = legacySources || Digestion.Cloud == null;
        var field = legacy ? particles : particles with { Concentration = excess.Particulate };
        AdvancePulses(clouds, player, walls, delta, field, terrain);

        var next = TileAt(player);
        if (next == center)
            return;

        center = next;
        Digestion.BeginSample();
        for (int z = -3; z <= 3; ++z)
        {
            for (int x = -3; x <= 3; ++x)
            {
                var tile = next + new Vector2I(x, z);
                bool visited = samples.ContainsKey(tile);
                if (visited && Digestion.Cloud != null)
                    continue;

                var portion = field.Sample(tile, terrain);

                // Rebuild the contact index only for older, stationary deposits. Moving POM
                // already lives in the saved density grid or in outstanding releases.
                if (Digestion.Cloud == null)
                    Digestion.AddTile(field, tile, portion, terrain);

                if (visited)
                    continue;

                var site = portion.Site;
                if (site is { IsSnow: true } parcel && spawns != null)
                    spawns.QueueOrganicChunk(particles.CreateSnow(parcel.Biomass), parcel.Position, parcel.Key);

                if (legacy)
                {
                    samples.Add(tile, new Sample(0, 0));
                    if (Digestion.Cloud != null)
                        Digestion.AddTile(field, tile, portion, terrain);

                    if (soluble)
                        Release(clouds, tile, walls, site);

                    continue;
                }

                double dose = ParticulateOrganics.DissolvedExcess(sampleSeed, tile, excess.Dissolved, out var diffuse);
                samples.Add(tile, new Sample((Background.Dissolved + diffuse) * SampleVolume,
                    Background.Particulate * SampleVolume + portion.Dispersed));

                // Only the opening of a suspended aggregate can leave a shell. It contains no POM.
                if (spawns != null && site is { IsSnow: false } floc && GhostMembrane.For(floc) is { } shell)
                {
                    GhostMembraneSource? source = null;
                    if (SelectDonor(floc.Key) is { } donor)
                    {
                        source = GhostMembraneSource.From(donor);
                        shell.ChunkScale = donor.IsBacteria ? Constants.BACTERIA_CELL_SCALE : 1;
                        shell.Radius = source.Value.Shape.Radius * shell.ChunkScale;
                    }

                    spawns.QueueOrganicChunk(shell, floc.Position, floc.Key, source);
                }

                // Snow owns its entire parcel. Only the suspended excess funds timed discharges.
                const double opening = 1 - FollowUpCount * FollowUpFraction;
                if (portion.Fragments > 0 || site is { IsSnow: false })
                {
                    Digestion.AddTile(field, tile, portion, terrain, opening);
                    Schedule(tile, true, particulateInterval);
                }

                if (dose > 0)
                {
                    Discharge(clouds, tile, walls, site, dose * opening);
                    Schedule(tile, false, dissolvedInterval);
                }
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

        var sample = WaterAt(position) ?? empty;
        lock (sample)
        {
            while (true)
            {
                float density = cloud.Density[x + y * cloud.PlaneSize][channel];
                double local = density * ConcentrationPerDensity;
                double background = sample.Dissolved / SampleVolume;
                double concentration = local + background;
                if (concentration <= 0)
                    return 0;

                // Saturate once on the sum, then split demand by concentration. A pixel and
                // the background sample represent different volumes of the same water.
                double demand = Math.Min(Math.Min(remaining, space / conversion),
                    maximum * Saturation(concentration * affinity) * delta);
                double diffuse = Math.Min(sample.Dissolved, demand * background / concentration);
                float fraction = (float)Math.Min(1, demand / (concentration * volume));
                float stored = bag.GetCompoundAmount(Compound.Glucose);
                float change = density - (density - density * fraction);
                double imported = diffuse + change * ConcentrationPerDensity * volume;
                if (stored + (float)(imported * conversion) == stored)
                    return 0;

                if (change > 0 && !cloud.TakeCompoundInterlocked(channel, x, y, fraction, density, out _))
                    continue;

                sample.Dissolved -= diffuse;
                bag.AddCompound(Compound.Glucose, (float)(imported * conversion), false, "DISSOLVED_ORGANIC_MATTER");
                return (float)imported;
            }
        }
    }

    public void Write(ISArchiveWriter writer)
    {
        writer.Write(sampleSeed);
        writer.Write(samples.Count);
        foreach (var (tile, sample) in samples)
        {
            writer.Write(tile);
            writer.Write(sample.Dissolved);
            writer.Write(sample.Particulate);
        }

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
        writer.Write(legacySources || Digestion.Cloud == null);
        writer.Write(outlets.Count);
        foreach (var outlet in outlets)
        {
            writer.Write(outlet.Tile);
            writer.Write(outlet.Particulate);
            writer.Write(outlet.Delay);
            writer.Write(outlet.Remaining);
        }
    }

    public void Read(ISArchiveReader reader, ushort version)
    {
        sampleSeed = reader.ReadInt64();
        center = null;
        samples.Clear();
        CancelPulses();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; ++i)
        {
            var tile = reader.ReadVector2I();
            samples.Add(tile, version < 8 ? new Sample(0, 0) : new Sample(reader.ReadDouble(), reader.ReadDouble()));
        }

        count = reader.ReadInt32();
        for (int i = 0; i < count; ++i)
            pending.Add(new Pulse(reader.ReadVector3(), reader.ReadFloat(), reader.ReadFloat(), reader.ReadFloat()));

        Digestion.Clear();
        if (version >= 6)
            Digestion.Read(reader);

        // Keep a partially eaten particle sample intact until the next patch or generation.
        legacyParticles = version < 7 || !reader.ReadBool();
        legacySources = version < 8 || reader.ReadBool();
        if (version < 8)
            return;

        count = reader.ReadInt32();
        for (int i = 0; i < count; ++i)
            outlets.Add(new Outlet(reader.ReadVector2I(), reader.ReadBool(), reader.ReadFloat(), reader.ReadInt32()));
    }

    // Like MarineChemistry.Source.Split, E = pJ / (loss + mixing). Organics have
    // an inventory but no independent daily source. Use the reference turnover for
    // J / C and loss, and keep all subsequent discharges inside this finite excess.
    internal static OrganicReservoir.Stock FocusedStock(double dissolved, double particulate, double mixing)
    {
        const double focus = 0.9;
        return new OrganicReservoir.Stock(focus * dissolved / (1 + mixing),
            focus * particulate / (1 + ParticleMixing * mixing));
    }

    internal double BackgroundAt(Vector3 position, Compound compound)
    {
        if (!samples.TryGetValue(TileAt(position), out var sample))
            return 0;

        lock (sample)
        {
            return (compound == Compound.DissolvedOrganicMatter ? sample.Dissolved : sample.Particulate) / SampleVolume;
        }
    }

    // Microbe populations count cells, including every member of a colony. Multicellular
    // populations count organisms, so each placed cell in the body plan contributes once.
    internal ICellDefinition? SelectDonor(long key)
    {
        if (sourcePatch == null)
            return null;

        residents.Clear();
        foreach (var species in sourcePatch.SpeciesInPatch.Keys)
        {
            double population = sourcePatch.GetSpeciesGameplayPopulation(species);
            if (species.Obsolete || population <= 0)
                continue;

            if (species is MicrobeSpecies microbe)
            {
                AddCell(microbe, species.ID, 0, population);
            }
            else if (species is MulticellularSpecies multicellular)
            {
                var cells = multicellular.ModifiableGameplayCells;
                for (int i = 0; i < cells.Count; ++i)
                    AddCell(cells[i], species.ID, i, population);
            }
        }

        if (residents.Count == 0)
            return null;

        // Keep the draw independent of insertion order, shell retention, lysis and cloud geometry.
        residents.Sort(static (a, b) => (a.Species, a.Index).CompareTo((b.Species, b.Index)));
        double total = 0;
        foreach (var resident in residents)
            total += resident.Weight;

        var random = new XoShiRo128starstar(long.RotateLeft(key, 37));
        double draw = total * random.NextDouble();
        foreach (var resident in residents)
        {
            draw -= resident.Weight;
            if (draw < 0)
                return resident.Cell;
        }

        return residents[^1].Cell;

        void AddCell(ICellDefinition cell, uint id, int index, double population)
        {
            if (cell.MembraneType != null && (cell.IsBacteria || cell.ModifiableOrganelles.Count > 0))
                residents.Add((id, index, cell, population));
        }
    }

    internal Sample? WaterAt(Vector3 position)
    {
        return samples.GetValueOrDefault(TileAt(position));
    }

    private static Vector2I TileAt(Vector3 point)
    {
        return (Vector2I)(new Vector2(point.X, point.Z) / Spacing).Floor();
    }

    private static Vector3 TileCenter(Vector2I tile)
    {
        return new Vector3(tile.X + 0.5f, 0, tile.Y + 0.5f) * Spacing;
    }

    private void AdvancePulses(CompoundCloudSystem clouds, Vector3 player, VentWalls walls, float delta,
        ParticulateOrganics field, VentWalls? terrain)
    {
        for (int i = outlets.Count - 1; i >= 0; --i)
        {
            var outlet = outlets[i];
            outlet.Delay -= delta;
            while (outlet.Delay <= 0 && outlet.Remaining > 0)
            {
                // Retire out-of-range pulses rather than wrapping them onto unrelated water.
                var offset = TileCenter(outlet.Tile) - player;
                if (Math.Abs(offset.X) < 170 && Math.Abs(offset.Z) < 170)
                {
                    var portion = field.Sample(outlet.Tile, terrain);
                    if (outlet.Particulate)
                    {
                        Digestion.AddTile(field, outlet.Tile, portion, terrain, FollowUpFraction);
                    }
                    else
                    {
                        double dose = ParticulateOrganics.DissolvedExcess(sampleSeed, outlet.Tile,
                            excess.Dissolved, out _);
                        Discharge(clouds, outlet.Tile, walls, portion.Site, dose * FollowUpFraction);
                    }
                }

                --outlet.Remaining;
                outlet.Delay += outlet.Particulate ? particulateInterval : dissolvedInterval;
            }

            if (outlet.Remaining == 0)
            {
                outlets.RemoveAt(i);
            }
            else
            {
                outlets[i] = outlet;
            }
        }

        // Existing saves retain their original DOM pulse locations and doses.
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
    }

    private void Schedule(Vector2I tile, bool particulate, float interval)
    {
        long hash = WorldSeed.Derive(sampleSeed, particulate ? WorldSeed.Domain.OrganicFragments :
            WorldSeed.Domain.OrganicGraveyards, ((long)tile.X << 32) | (uint)tile.Y);
        float phase = (hash & 65535) / 65536.0f;
        outlets.Add(new Outlet(tile, particulate, (0.5f + phase) * interval, FollowUpCount));
    }

    private void Discharge(CompoundCloudSystem clouds, Vector2I tile, VentWalls walls,
        ParticulateOrganics.Deposit? site, double concentration)
    {
        var random = new XoShiRo128starstar(WorldSeed.Derive(sampleSeed, WorldSeed.Domain.DissolvedOrganics,
            ((long)tile.X << 32) | (uint)tile.Y));
        var focus = site?.Position ?? TileCenter(tile) +
            new Vector3(random.NextSingle() - 0.5f, 0, random.NextSingle() - 0.5f) * Spacing;
        if ((vents || walls.Pool.HasValue) && walls.IsSolid(focus))
        {
            if (!walls.TryFindSurface(focus, 64, out var edge, out var normal))
                return;

            focus = edge + normal * 2;
        }

        if (clouds.ContainsPoint(focus))
        {
            Spread(clouds, focus, (float)concentration, (site.HasValue ? 4 : 7) * dissolvedRadiusScale,
                random.NextSingle() * MathF.Tau, walls);
        }
    }

    // Older samples had no separate background and paid for the entire tile in grid doses.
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
            if ((legacySources || clouds.ContainsPoint(point)) && ((!vents && !pool) || !walls.IsSolid(point)))
            {
                clouds.AddCloud(Compound.DissolvedOrganicMatter, density, point);
            }
            else if (pool || !legacySources)
            {
                clouds.AddCloud(Compound.DissolvedOrganicMatter, density, position);
            }
        }
    }

    private record struct Pulse(Vector3 Position, float Concentration, float Angle, float Delay);

    private record struct Outlet(Vector2I Tile, bool Particulate, float Delay, int Remaining);

    internal sealed class Sample(double dissolved, double particulate)
    {
        public double Dissolved = dissolved;
        public double Particulate = particulate;
    }
}
