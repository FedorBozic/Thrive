using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using AutoEvo;
using Godot;
using SharedBase.Archive;
using Systems;
using Xoshiro.PRNG32;

/// <summary>
///   Maps the dissolved inventory into background water and co-located plumes. Solid sulfur
///   runoff remains a separate, exhaustible deposit. Live uptake never spends the patch ledger.
/// </summary>
internal sealed class SulfideSources
{
    // Keep the background sampling grid independent of discharge point density.
    internal const int Pitch = 95;
    internal const double Volume = Pitch * Pitch * MicrobeSpawner.MicrolitresPerArea;

    // Unzoomed field volume is anchored in world space. A small sample is shared by all
    // absorbers in it, including stationary cells. Never grant it again on a camera move.
    private const Compound Sulfide = Compound.Hydrogensulfide;
    private const float Interval = 0.5f;
    private const float WeatheringTime = 60;
    private const float InitialRunoff = 0.15f;

    private readonly Dictionary<Vector2I, Sample> samples = new();
    private readonly Channel[] channels = new Channel[4];
    private readonly List<OutletGroup> groups = new();
    private readonly Dictionary<string, Dictionary<Vector2I, OutletState>> history = new();
    private readonly List<Site> nearby = new();
    private Dictionary<Vector2I, OutletState>? chimneyHistory;
    private OutletGroup? mineralsOnly;

    private long sampleSeed;
    private double occupiedFraction;
    private bool vents;
    private float runoff;
    private double clock;
    private MarineChemistry.Plume hydrogen;
    private Vector2I? center;
    private float elapsed;

    public IReadOnlyList<Site> Nearby => nearby;

    internal ReadOnlySpan<Channel> Channels => channels;

    internal IReadOnlyList<OutletGroup> Groups => groups;

    internal int DriftRevision { get; private set; }

    public static float MineralRunoff(Patch patch, float difficulty)
    {
        if (patch.BiomeType != BiomeType.Vents)
            return 0;

        // Only the accessible runoff fraction of the exposed sulfur deposits leaks into porewater.
        // Weight by expected mineral mass per sector. These are chunk units, not dissolved micromoles.
        double mass = 0;
        foreach (var chunk in patch.Biome.Chunks.Values)
        {
            if (chunk.Density > 0 && chunk.VentAmount > 0 && PatchManager.IsFloatingMineral(chunk.Name) &&
                chunk.Compounds != null && chunk.Compounds.TryGetValue(Sulfide, out var content))
            {
                mass += (double)chunk.Density * content.Amount;
            }
        }

        double runoff = mass * Constants.CLOUD_SPAWN_DENSITY_SCALE_FACTOR * difficulty *
            ResourceSupply.MineralWithdrawal * Constants.AUTO_EVO_CHUNK_LEAK_MULTIPLIER *
            Constants.CHUNK_VENT_COMPOUND_MULTIPLIER * VentGeology.ChimneySpacing * VentGeology.ChimneySpacing *
            MicrobeSpawner.MicrolitresPerArea / MicrobeSpawner.SectorVolume;
        return (float)runoff;
    }

    public void SetPatch(CompoundCloudSystem clouds, Patch patch, GameWorld world)
    {
        var settings = world.WorldSettings;
        vents = patch.BiomeType == BiomeType.Vents;
        runoff = settings.HydrogenSulfideLevel == WorldGenerationSettings.CompoundLevel.None ?
            0 : MineralRunoff(patch, settings.CompoundDensity);
        var water = MarineChemistry.Distribute(world, patch);
        hydrogen = water.Hydrogen;
        double seconds = CladeRules.For(world)?.SecondsPerDay ?? 60;
        var fields = NutrientField.Read(patch, water);

        // A temporary gameplay loss cannot change earlier visits when reloading the stage.
        var pressure = NutrientField.ApplyResidents(fields, patch.Biome, patch.SpeciesInPatch,
            new SimulationCache(settings), seconds);
        occupiedFraction = pressure.OccupiedFraction;
        channels[0] = Prepare(Compound.Iron, water.Iron);
        channels[1] = Prepare(Sulfide, water.Sulfide);
        channels[2] = Prepare(Compound.Ammonia, water.Ammonia);
        channels[3] = Prepare(Compound.Phosphates, water.Phosphate);

        long siteSeed = WorldSeed.Derive(patch.DynamicDataSeed, WorldSeed.Domain.SulfideSources, patch.ID);
        long next = WorldSeed.Derive(siteSeed, WorldSeed.Domain.SulfideSources, world.PlayerSpecies.Generation);
        if (next != sampleSeed)
        {
            sampleSeed = next;
            elapsed = 0;
            history.Clear();
            samples.Clear();
            clock = 0;
            foreach (var channel in channels)
                clouds.ScaleCompound(channel.Compound, 0);
        }

        center = null;
        nearby.Clear();
        groups.Clear();
        chimneyHistory = null;
        mineralsOnly = null;
        var profile = MarineChemistry.Sources(patch);
        foreach (var (name, source) in profile.Sites)
            AddGroup(name, source);

        // Finite deposits stay on the bed even if all dissolved inputs are abstract.
        if (vents && chimneyHistory == null && runoff > 0)
            AddGroup(string.Empty, null);

        void AddGroup(string name, Microbiome? source)
        {
            bool chimneys = source == null || source.AtChimneys;
            float spacing = source?.Spacing ?? VentGeology.ChimneySpacing;
            double coverage = source != null ? profile.Coverage(source) : 0;
            double area = (double)spacing * spacing / (Pitch * Pitch);
            if (!history.TryGetValue(name, out var seen))
            {
                // Version four stored a single anonymous set of sites.
                if (!history.Remove(string.Empty, out seen))
                    seen = new Dictionary<Vector2I, OutletState>();

                history.Add(name, seen);
            }

            if (chimneys)
                chimneyHistory = seen;

            // Preserve the original single-source pattern. Multiple mixtures use their names
            // so that reordering the JSON leaves the discharge points where they were.
            long seed = chimneys || profile.Sites.Length == 1 ? siteSeed :
                WorldSeed.Derive(siteSeed, WorldSeed.Domain.SulfideSources,
                    unchecked((long)PersistentStringHash.GetHash(name)));
            var group = new OutletGroup(name, seen, seed, spacing, (float)(spacing * Math.Sqrt(coverage / Math.PI)),
                source?.FixedInPlace ?? true, chimneys);
            if (source == null)
            {
                mineralsOnly = group;
                return;
            }

            groups.Add(group);
            if (coverage > 0)
                group.Hydrogen = (float)(hydrogen.Excess * Share(Compound.Hydrogen) / coverage);

            // The number of sites redistributes the same patch load. The background is
            // sampled separately, once per volume, even where two microbiomes overlap.
            for (int i = 0; i < channels.Length; ++i)
            {
                var channel = channels[i];
                double scale = area * Share(channel.Compound);
                group.Doses[i] = new Dose(channel.Compound, (float)(channel.Excess * scale),
                    (float)(channel.Discharge * scale));
            }

            double Share(Compound compound)
            {
                double total = profile.FocusedLoad(compound);
                return total > 0 ? source.Focus * source.Input(compound) / total : 0;
            }
        }

        Channel Prepare(Compound compound, MarineChemistry.Plume plume)
        {
            // Convert the molecular inventory to bag units once. Cloud absorption applies
            // ABSORPTION_RATIO on withdrawal, so undo it for the grid portion only.
            double perPmol = SimulationParameters.GetCompound(compound).Physical.FromAttomoles(1e6);
            double scale = settings.CompoundDensity * settings.CompoundDensity * perPmol;
            double background = scale * Volume * plume.Background;
            double grid = scale * Volume / Constants.ABSORPTION_RATIO;
            var field = fields[compound];
            return new Channel(compound, (float)background, (float)(scale * Volume * field.Diffuse / seconds),
                (float)(grid * plume.Excess), (float)(grid * plume.FocusedInput / seconds),
                (float)(scale * Volume * Math.Max(0, plume.Background - field.Prior.Used)));
        }
    }

    public float? HydrogenAt(Vector3 position)
    {
        if (sampleSeed == 0)
            return null;

        float concentration = (float)hydrogen.Background;
        foreach (var group in groups)
        {
            if (group.Hydrogen <= 0)
                continue;

            foreach (var site in group.Active)
            {
                var offset = position - site.Outlet;
                if (offset.X * offset.X + offset.Z * offset.Z <= group.Radius * group.Radius)
                    concentration += group.Hydrogen;
            }
        }

        return concentration;
    }

    /// <summary>
    ///   Split a single transport request in proportion to the two local concentrations. Charge
    ///   only the background the bag accepted. Cloud withdrawals may supply less than requested.
    /// </summary>
    public float TakeBackground(Vector3 position, CompoundDefinition definition, NutrientUptake uptake,
        double cloudMicromolar, float delta, float space, CompoundBag storage, out float cloudRequest)
    {
        int index = ChannelIndex(definition.ID);
        if (index < 0 || channels[index].Background <= 0)
        {
            cloudRequest = Math.Min(space, (float)(uptake.For(definition).Rate(cloudMicromolar) * delta));
            return 0;
        }

        var key = (Vector2I)(new Vector2(position.X, position.Z) / Pitch).Floor();

        // Parallel ECS readers may share water. Refresh all four stocks once per simulation step.
        lock (samples)
        {
            bool existing = samples.TryGetValue(key, out var sample);
            double elapsedSeconds = clock - sample.Time;
            if (!existing || elapsedSeconds > 0)
            {
                bool occupied = !existing && PreviouslyOccupied(key);
                for (int i = 0; i < channels.Length; ++i)
                {
                    ref readonly var channel = ref channels[i];
                    sample.Remaining[i] = existing ?
                        Math.Min(channel.Background, sample.Remaining[i] + channel.Renewal * elapsedSeconds) :
                        occupied ? channel.AfterUse : channel.Background;
                }

                sample.Time = clock;
            }

            double available = sample.Remaining[index];
            double background = definition.Physical.ToAttomoles(available) / (1e6 * Volume);
            double total = background + cloudMicromolar;
            double demand = Math.Min(space, uptake.For(definition).Rate(total) * delta);
            float request = total > 0 ? (float)Math.Min(available, demand * background / total) : 0;
            float taken = storage.AddCompound(definition.ID, request, false, "FLOW_ABSORPTION");
            cloudRequest = total > 0 ? Math.Min(space - taken, (float)(demand * cloudMicromolar / total)) : 0;
            sample.Remaining[index] = Math.Max(0, available - taken);
            samples[key] = sample;
            return taken;
        }
    }

    public float Remaining(Site site)
    {
        return runoff > 0 ? 1 - chimneyHistory![site.Tile].Age / WeatheringTime : 0;
    }

    public void Update(CompoundCloudSystem clouds, Vector3 player, VentWalls walls, FluidCurrentsSystem currents,
        float delta)
    {
        clock += delta;
        if (groups.Count == 0 && mineralsOnly == null)
            return;

        var next = (Vector2I)(new Vector2(player.X, player.Z) / 12).Round();
        if (center != next)
        {
            center = next;
            nearby.Clear();
            var origin = new Vector3(next.X, 0, next.Y) * 12;
            foreach (var group in groups)
                Stream(group, clouds, origin, walls, currents);

            if (mineralsOnly != null)
                Stream(mineralsOnly, clouds, origin, walls, currents);
        }

        elapsed += delta;
        if (elapsed < Interval)
            return;

        float step = elapsed;
        elapsed = 0;
        if (runoff > 0)
        {
            // Weathering stays on the bed even if the water source drifts away.
            foreach (var site in nearby)
            {
                var deposit = chimneyHistory![site.Tile];
                if (deposit.Age >= WeatheringTime)
                    continue;

                float end = Math.Min(WeatheringTime, deposit.Age + step);
                float dose = runoff * (1 - InitialRunoff) * (end - deposit.Age) / WeatheringTime;
                Spread(clouds, currents, site, site.Seep, dose, 4);
                deposit.Age = end;
            }
        }

        foreach (var group in groups)
        {
            for (int i = 0; i < group.Active.Count; ++i)
            {
                var site = group.Active[i];
                if (!group.FixedInPlace)
                {
                    // Only the release point drifts. Previously discharged material stays
                    // in the fluid grid and the finite mineral deposit stays on the bed.
                    var flow = currents.VelocityAt(new Vector2(site.Outlet.X, site.Outlet.Z));
                    var point = site.Outlet + new Vector3(flow.X, 0, flow.Y) * step;
                    if (point != site.Outlet && ((!vents && !walls.Pool.HasValue) || !walls.IsSolid(point)))
                    {
                        site = site with { Outlet = point };
                        group.Active[i] = site;
                        group.Seen[site.Tile].Position = point;
                        ++DriftRevision;
                    }
                }

                if (!clouds.ContainsPoint(site.Outlet))
                {
                    center = null;
                    continue;
                }

                foreach (var dose in group.Doses)
                {
                    if (dose.Excess <= 0)
                        continue;

                    float headroom = dose.Excess * 0.06f - clouds.AmountAvailable(dose.Compound, site.Outlet, 1);
                    if (headroom > 0)
                        clouds.AddCloud(dose.Compound, Math.Min(headroom, dose.Discharge * step), site.Outlet);
                }
            }
        }
    }

    public void Write(ISArchiveWriter writer)
    {
        writer.Write(sampleSeed);
        writer.Write(elapsed);
        writer.Write(history.Count);
        foreach (var (name, sites) in history)
        {
            writer.Write(name);
            writer.Write(sites.Count);
            foreach (var (tile, state) in sites)
            {
                writer.Write(tile);
                writer.Write(state.Age);
                writer.Write(state.Position.HasValue);
                if (state.Position.HasValue)
                    writer.Write(state.Position.Value);
            }
        }

        writer.Write(clock);
        writer.Write(samples.Count);
        foreach (var (key, sample) in samples)
        {
            writer.Write(key);
            writer.Write(sample.Time);
            for (int i = 0; i < channels.Length; ++i)
                writer.Write((float)sample.Remaining[i]);
        }
    }

    public void Read(ISArchiveReader reader, ushort version)
    {
        sampleSeed = reader.ReadInt64();
        elapsed = reader.ReadFloat();
        center = null;
        nearby.Clear();
        history.Clear();
        groups.Clear();
        chimneyHistory = null;
        mineralsOnly = null;
        samples.Clear();
        int layers = version >= 5 ? reader.ReadInt32() : 1;
        for (int layer = 0; layer < layers; ++layer)
        {
            var name = version >= 5 ? reader.ReadString() ?? throw new InvalidOperationException(
                "Missing saved microbiome name") : string.Empty;
            var sites = new Dictionary<Vector2I, OutletState>();
            history.Add(name, sites);
            int size = reader.ReadInt32();
            for (int i = 0; i < size; ++i)
            {
                var tile = reader.ReadVector2I();
                var state = new OutletState { Age = reader.ReadFloat() };
                if (version >= 5 && reader.ReadBool())
                    state.Position = reader.ReadVector3();

                sites.Add(tile, state);
            }
        }

        if (version < 4)
        {
            sampleSeed = 0;
            return;
        }

        clock = reader.ReadDouble();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; ++i)
        {
            var key = reader.ReadVector2I();
            var sample = new Sample { Time = reader.ReadDouble() };
            for (int j = 0; j < channels.Length; ++j)
                sample.Remaining[j] = reader.ReadFloat();

            samples.Add(key, sample);
        }
    }

    internal int ChannelIndex(Compound compound)
    {
        if (sampleSeed != 0)
        {
            for (int i = 0; i < channels.Length; ++i)
            {
                if (channels[i].Compound == compound)
                    return i;
            }
        }

        return -1;
    }

    /// <summary>
    ///   Remaining bag units in the shared volume, including pending renewal. Sensing must
    ///   neither create new samples nor advance their common withdrawal clock.
    /// </summary>
    internal double BackgroundAt(Vector3 position, int index)
    {
        var key = (Vector2I)(new Vector2(position.X, position.Z) / Pitch).Floor();
        ref readonly var channel = ref channels[index];
        lock (samples)
        {
            return samples.TryGetValue(key, out var sample) ?
                Math.Min(channel.Background, sample.Remaining[index] + channel.Renewal * (clock - sample.Time)) :
                PreviouslyOccupied(key) ? channel.AfterUse : channel.Background;
        }
    }

    private static void Spread(CompoundCloudSystem clouds, FluidCurrentsSystem currents, in Site site, Vector3 source,
        float dose, float reach)
    {
        var current = currents.VelocityAt(new Vector2(source.X, source.Z));
        var axis = (site.Direction + new Vector3(current.X, 0, current.Y)).Normalized();
        var side = axis.Cross(Vector3.Up);
        int samples = reach > 7 ? 224 : 24;
        for (int i = 0; i < samples; ++i)
        {
            // Quadratic distance concentrates the head. The plume widens as it entrains water.
            float t = (float)i / samples;
            var (sin, cos) = MathF.SinCos(i * 2.3999632f);
            var point = source + reach * t * (axis * (0.7f * t + 0.3f * cos) + side * (0.44f * sin));
            if (!clouds.ContainsPoint(point) || (site.NearWall && VentGeology.IsSolid(point)))
                point = source;

            clouds.AddCloud(Sulfide, dose / samples, point);
        }
    }

    // One stable draw for all compounds, including tiles first seen by a receptor. No
    // allocation, saved RNG stream or dependency on which ECS worker visits a tile first.
    private bool PreviouslyOccupied(Vector2I key)
    {
        long seed = WorldSeed.Derive(sampleSeed, WorldSeed.Domain.SulfideSources, ((long)key.X << 32) | (uint)key.Y);
        return (unchecked((ulong)seed) >> 11) * (1.0 / (1L << 53)) < occupiedFraction;
    }

    private void Stream(OutletGroup group, CompoundCloudSystem clouds, Vector3 player, VentWalls walls,
        FluidCurrentsSystem currents)
    {
        group.Active.Clear();
        if (!group.FixedInPlace)
        {
            // Look up drifting sites at their current positions, even if they have crossed
            // a lattice boundary. Returning to an old tile must never reseed the plume.
            foreach (var (tile, state) in group.Seen)
            {
                if (state.Position is not { } position || !InRange(position) || !clouds.ContainsPoint(position))
                    continue;

                group.Active.Add(new Site(tile, position, position, Vector3.Right, false));
            }
        }

        float pitch = group.Spacing;
        var grid = group.Chimneys ? VentGeology.ChimneyGrid(player) : new Vector2(player.X, player.Z) / pitch;
        var origin = (Vector2I)grid.Round();
        int range = (int)Math.Ceiling(158 * (group.Chimneys ? 1.4 : 1) / pitch) + 2;
        for (int y = -range; y <= range; ++y)
        {
            for (int x = -range; x <= range; ++x)
            {
                var tile = origin + new Vector2I(x, y);
                var point = group.InitialPosition(tile, out var direction, out var random);

                // The inner 400 units remain mapped across a grid shift. Leave room for the entire plume.
                if (!InRange(point))
                    continue;

                var seep = point;
                bool nearWall = false;
                if (walls.Pool.HasValue)
                {
                    // Keep the spring on the water side of the nearest bank without adding a vent or runoff.
                    if (walls.IsSolid(point))
                    {
                        if (!walls.TryFindSurface(point, 64, out var bank, out var outward))
                            continue;

                        point = bank + outward * 2;
                        if (walls.IsSolid(point))
                            continue;

                        seep = point;
                    }
                }
                else if (vents)
                {
                    // Beyond this radius even the most distant satellite (18) and its plume (7)
                    // stay in open water. Skip expensive bed samples for every subsequent pulse.
                    if (walls.TryFindSurface(point, 25, out var edge, out var normal))
                    {
                        nearWall = true;
                        seep = edge + normal * 3;
                        direction = normal;
                        if (VentGeology.IsSolid(point))
                            point = seep;
                    }
                    else
                    {
                        seep = point + direction * (6 + 12 * random.NextSingle());
                    }

                    if (VentGeology.IsSolid(point))
                        continue;
                    if (VentGeology.IsSolid(seep))
                        seep = point;
                }

                if (!clouds.ContainsPoint(point) || !clouds.ContainsPoint(seep))
                {
                    center = null;
                    continue;
                }

                var site = new Site(tile, point, seep, direction, nearWall);
                if (group.Chimneys)
                    nearby.Add(site);

                bool fresh = !group.Seen.TryGetValue(tile, out var state);
                if (fresh)
                {
                    state = new OutletState();
                    group.Seen.Add(tile, state);
                }

                if (fresh && group.Chimneys && runoff > 0)
                    Spread(clouds, currents, site, seep, runoff * InitialRunoff, 7);

                if (group == mineralsOnly)
                    continue;

                if (!group.FixedInPlace)
                {
                    if (state!.Position.HasValue)
                        continue;

                    state.Position = point;
                }

                group.Active.Add(site);
                if (!fresh)
                    continue;

                // Seed one footprint per outlet, shared by all solutes from that source.
                // Keep wall-clipped material at the accessible mouth instead of losing it.
                float radius = group.Radius;
                int count = Math.Max(1, (int)Math.Ceiling(Math.PI * radius * radius));
                for (int i = 0; i < count; ++i)
                {
                    var (sin, cos) = MathF.SinCos(i * 2.3999632f);
                    var sample = point + new Vector3(cos, 0, sin) * (radius * MathF.Sqrt((float)i / count));
                    if (!clouds.ContainsPoint(sample) || ((vents || walls.Pool.HasValue) && walls.IsSolid(sample)))
                        sample = point;

                    foreach (var dose in group.Doses)
                    {
                        if (dose.Excess > 0)
                            clouds.AddCloud(dose.Compound, dose.Excess / count, sample);
                    }
                }
            }
        }

        bool InRange(Vector3 position)
        {
            return Math.Abs(position.X - player.X) <= 158 && Math.Abs(position.Z - player.Z) <= 158;
        }
    }

    internal readonly record struct Channel(Compound Compound, float Background, float Renewal, float Excess,
        float Discharge, float AfterUse);

    internal readonly record struct Dose(Compound Compound, float Excess, float Discharge);

    internal readonly record struct Site(Vector2I Tile, Vector3 Outlet, Vector3 Seep, Vector3 Direction, bool NearWall);

    private struct Sample
    {
        public double Time;
        public Stocks Remaining;
    }

    // Small withdrawals and diffuse inputs can both be below the precision of a large float stock.
    [InlineArray(4)]
    private struct Stocks
    {
        private double first;
    }

    internal sealed class OutletGroup(string name, Dictionary<Vector2I, OutletState> seen, long seed, float spacing,
        float radius, bool fixedInPlace, bool chimneys)
    {
        public readonly string Name = name;
        public readonly Dictionary<Vector2I, OutletState> Seen = seen;
        public readonly List<Site> Active = new();
        public readonly Dose[] Doses = new Dose[4];
        public readonly long Seed = seed;
        public readonly float Spacing = spacing;
        public readonly float Radius = radius;
        public readonly bool FixedInPlace = fixedInPlace;
        public readonly bool Chimneys = chimneys;
        public float Hydrogen;

        public void CollectPositions(Vector2 player, float extent, List<(Vector2I Tile, Vector2 Point)> positions)
        {
            // A drifting source may have left its original lattice tile.
            if (!FixedInPlace)
            {
                foreach (var (tile, state) in Seen)
                {
                    if (state.Position is { } moved && Math.Abs(moved.X - player.X) <= extent + Radius &&
                        Math.Abs(moved.Z - player.Y) <= extent + Radius)
                    {
                        positions.Add((tile, new Vector2(moved.X, moved.Z)));
                    }
                }
            }

            var centre = (Vector2I)(player / Spacing).Round();
            int range = (int)Math.Ceiling((extent + Radius) / Spacing) + 2;
            for (int z = -range; z <= range; ++z)
            {
                for (int x = -range; x <= range; ++x)
                {
                    var tile = centre + new Vector2I(x, z);
                    if (!FixedInPlace && Seen.TryGetValue(tile, out var state) && state.Position != null)
                        continue;

                    var point = InitialPosition(tile, out _, out _);
                    positions.Add((tile, new Vector2(point.X, point.Z)));
                }
            }
        }

        // The spawn radius extends beyond the cloud grid. Locate a site without activating
        // it, seeding its cloud or advancing its drift history.
        public Vector3 InitialPosition(Vector2I tile, out Vector3 direction, out XoShiRo128starstar random)
        {
            random = new XoShiRo128starstar(WorldSeed.Derive(Seed, WorldSeed.Domain.SulfideSources,
                ((long)tile.X << 32) | (uint)tile.Y));
            direction = Vector3.Right.Rotated(Vector3.Up, random.NextSingle() * MathF.Tau);
            if (Chimneys)
                return VentGeology.Chimney(tile);

            var jitter = new Vector3(random.NextSingle() - 0.5f, 0, random.NextSingle() - 0.5f);
            return new Vector3(tile.X, 0, tile.Y) * Spacing + jitter * (Spacing * 0.86f);
        }
    }

    internal sealed class OutletState
    {
        public float Age;
        public Vector3? Position;
    }
}
