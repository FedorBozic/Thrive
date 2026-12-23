using System;
using System.Collections.Generic;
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
    internal const int Pitch = VentGeology.ChimneySpacing;
    internal const double Volume = Pitch * Pitch * MicrobeSpawner.MicrolitresPerArea;

    // Unzoomed field volume is anchored in world space. A small sample is shared by all
    // absorbers in it, including stationary cells. Never grant it again on a camera move.
    private const Compound Sulfide = Compound.Hydrogensulfide;
    private const float Interval = 0.5f;
    private const float WeatheringTime = 60;
    private const float InitialRunoff = 0.15f;

    private readonly Dictionary<Vector2I, Sample> samples = new();
    private readonly Channel[] channels = new Channel[4];
    private readonly List<Site> outlets = new();
    private readonly Dictionary<Vector2I, float> weathered = new();
    private readonly List<Site> nearby = new();

    private long siteSeed;
    private long sampleSeed;
    private bool vents;
    private float runoff;
    private float radius;
    private double clock;
    private MarineChemistry.Plume hydrogen;
    private Vector2I? center;
    private float elapsed;

    public IReadOnlyList<Site> Nearby => nearby;

    internal ReadOnlySpan<Channel> Channels => channels;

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
            Constants.CHUNK_VENT_COMPOUND_MULTIPLIER * Volume / MicrobeSpawner.SectorVolume;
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
        var rates = MarineChemistry.Describe(world, patch, MarineChemistry.Read(patch) *
            MarineChemistry.MicromolarPerUnit);

        // Send each incoming molecule to one compartment. The grid already disperses
        // fresh discharge, so its mixing term cannot also replenish the background.
        var diffuse = rates.Source.Input * (1 - rates.Source.Focused);
        foreach (var neighbour in patch.Adjacent)
        {
            diffuse += MarineChemistry.Read(neighbour) *
                (MarineChemistry.MicromolarPerUnit * HabitatWater.Exchange(patch, neighbour));
        }

        double seconds = CladeRules.For(world)?.SecondsPerDay ?? 60;
        radius = (float)(Pitch * Math.Sqrt(rates.Source.Coverage / Math.PI));
        channels[0] = Prepare(Compound.Iron, water.Iron, diffuse.Iron);
        channels[1] = Prepare(Sulfide, water.Sulfide, diffuse.Sulfide);
        channels[2] = Prepare(Compound.Ammonia, water.Ammonia, diffuse.Ammonia);
        channels[3] = Prepare(Compound.Phosphates, water.Phosphate, diffuse.Phosphate);

        siteSeed = WorldSeed.Derive(patch.DynamicDataSeed, WorldSeed.Domain.SulfideSources, patch.ID);
        long next = WorldSeed.Derive(siteSeed, WorldSeed.Domain.SulfideSources, world.PlayerSpecies.Generation);
        if (next == sampleSeed)
            return;

        sampleSeed = next;
        center = null;
        elapsed = 0;
        nearby.Clear();
        outlets.Clear();
        weathered.Clear();
        samples.Clear();
        clock = 0;
        foreach (var channel in channels)
            clouds.ScaleCompound(channel.Compound, 0);

        Channel Prepare(Compound compound, MarineChemistry.Plume plume, double inflow)
        {
            // Convert the molecular inventory to bag units once. Cloud absorption applies
            // ABSORPTION_RATIO on withdrawal, so undo it for the grid portion only.
            double perPmol = SimulationParameters.GetCompound(compound).Physical.FromAttomoles(1e6);
            double scale = settings.CompoundDensity * settings.CompoundDensity * perPmol;
            double background = scale * Volume * plume.Background;
            double grid = scale * Volume / Constants.ABSORPTION_RATIO;
            return new Channel(compound, (float)background, (float)(scale * Volume * inflow / seconds),
                (float)(grid * plume.Excess), (float)(grid * plume.FocusedInput / seconds));
        }
    }

    public float? HydrogenAt(Vector3 position)
    {
        if (sampleSeed == 0)
            return null;

        if (hydrogen.Excess > 0)
        {
            foreach (var site in outlets)
            {
                var offset = position - site.Outlet;
                if (offset.X * offset.X + offset.Z * offset.Z <= radius * radius)
                    return (float)hydrogen.Inside;
            }
        }

        return (float)hydrogen.Background;
    }

    public void AbsorbBackground(Vector3 position, CompoundBag storage, Dictionary<Compound, float>? totals)
    {
        if (sampleSeed == 0)
            return;

        var key = (Vector2I)(new Vector2(position.X, position.Z) / Pitch).Floor();

        // Parallel ECS readers may share water. Only accepted material leaves the local sample.
        lock (samples)
        {
            bool existing = samples.TryGetValue(key, out var sample);
            float elapsedSeconds = (float)(clock - sample.Time);
            for (int i = 0; i < channels.Length; ++i)
            {
                ref readonly var channel = ref channels[i];
                var compound = channel.Compound;
                float available = existing ?
                    Math.Min(channel.Background, sample.Remaining[i] + channel.Renewal * elapsedSeconds) :
                    channel.Background;
                if (available > 0 && storage.IsUseful(compound))
                {
                    float taken = storage.AddCompound(compound, available, false, "FLOW_ABSORPTION");
                    available = Math.Max(0, available - taken);
                    if (totals != null && taken > 0)
                        totals[compound] = totals.GetValueOrDefault(compound) + taken;
                }

                sample.Remaining[i] = available;
            }

            sample.Time = clock;
            samples[key] = sample;
        }
    }

    public float Remaining(Site site)
    {
        return runoff > 0 ? 1 - weathered[site.Tile] / WeatheringTime : 0;
    }

    public void Update(CompoundCloudSystem clouds, Vector3 player, VentWalls walls, FluidCurrentsSystem currents,
        float delta)
    {
        clock += delta;
        if (radius <= 0 && !vents)
            return;

        var next = (Vector2I)(new Vector2(player.X, player.Z) / 12).Round();
        if (center != next)
        {
            center = next;
            Stream(clouds, new Vector3(next.X, 0, next.Y) * 12, walls, currents);
        }

        elapsed += delta;
        if (elapsed < Interval)
            return;

        float step = elapsed;
        elapsed = 0;
        foreach (var site in outlets)
        {
            float age = weathered[site.Tile];
            if (runoff > 0 && age < WeatheringTime)
            {
                float end = Math.Min(WeatheringTime, age + step);
                float dose = runoff * (1 - InitialRunoff) * (end - age) / WeatheringTime;
                Spread(clouds, currents, site, site.Seep, dose, 4);
                weathered[site.Tile] = end;
            }

            // Fresh material enters at the throat. The live fluid grid carries it downstream.
            foreach (var channel in channels)
            {
                if (channel.Excess <= 0)
                    continue;

                float headroom = channel.Excess * 0.06f - clouds.AmountAvailable(channel.Compound, site.Outlet, 1);
                if (headroom > 0)
                    clouds.AddCloud(channel.Compound, Math.Min(headroom, channel.Discharge * step), site.Outlet);
            }
        }
    }

    public void Write(ISArchiveWriter writer)
    {
        writer.Write(sampleSeed);
        writer.Write(elapsed);
        writer.Write(weathered.Count);
        foreach (var (tile, age) in weathered)
        {
            writer.Write(tile);
            writer.Write(age);
        }

        writer.Write(clock);
        writer.Write(samples.Count);
        foreach (var (key, sample) in samples)
        {
            writer.Write(key);
            writer.Write(sample.Time);
            for (int i = 0; i < channels.Length; ++i)
                writer.Write(sample.Remaining[i]);
        }
    }

    public void Read(ISArchiveReader reader, bool hasBackground)
    {
        sampleSeed = reader.ReadInt64();
        elapsed = reader.ReadFloat();
        center = null;
        nearby.Clear();
        weathered.Clear();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; ++i)
            weathered.Add(reader.ReadVector2I(), reader.ReadFloat());

        samples.Clear();
        outlets.Clear();
        if (!hasBackground)
        {
            sampleSeed = 0;
            return;
        }

        clock = reader.ReadDouble();
        count = reader.ReadInt32();
        for (int i = 0; i < count; ++i)
        {
            var key = reader.ReadVector2I();
            var sample = new Sample { Time = reader.ReadDouble(), Remaining = Vector4.Zero };
            for (int j = 0; j < channels.Length; ++j)
                sample.Remaining[j] = reader.ReadFloat();

            samples.Add(key, sample);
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

    private void Stream(CompoundCloudSystem clouds, Vector3 player, VentWalls walls, FluidCurrentsSystem currents)
    {
        nearby.Clear();
        outlets.Clear();
        var grid = vents ? VentGeology.ChimneyGrid(player) : new Vector2(player.X, player.Z) / Pitch;
        var origin = (Vector2I)grid.Round();

        for (int y = -4; y <= 4; ++y)
        {
            for (int x = -4; x <= 4; ++x)
            {
                var tile = origin + new Vector2I(x, y);
                var point = vents ? VentGeology.Chimney(tile) : new Vector3(tile.X, 0, tile.Y) * Pitch;
                if (Math.Abs(point.X - player.X) > 205 || Math.Abs(point.Z - player.Z) > 205)
                    continue;

                var random = new XoShiRo128starstar(WorldSeed.Derive(siteSeed, WorldSeed.Domain.SulfideSources,
                    ((long)tile.X << 32) | (uint)tile.Y));
                var direction = Vector3.Right.Rotated(Vector3.Up, random.NextSingle() * MathF.Tau);
                if (!vents)
                    point += new Vector3(random.NextSingle() - 0.5f, 0, random.NextSingle() - 0.5f) * (Pitch * 0.86f);

                // The inner 400 units remain mapped across a grid shift. Leave room for the entire plume.
                if (Math.Abs(point.X - player.X) > 158 || Math.Abs(point.Z - player.Z) > 158)
                    continue;

                var seep = point;
                bool nearWall = false;
                if (vents)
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
                outlets.Add(site);
                if (vents)
                    nearby.Add(site);

                if (!weathered.TryAdd(tile, 0))
                    continue;

                // Seed one footprint per outlet, shared by all solutes from that source.
                // Keep wall-clipped material at the accessible mouth instead of losing it.
                int count = Math.Max(1, (int)Math.Ceiling(Math.PI * radius * radius));
                for (int i = 0; i < count; ++i)
                {
                    var (sin, cos) = MathF.SinCos(i * 2.3999632f);
                    var sample = point + new Vector3(cos, 0, sin) * (radius * MathF.Sqrt((float)i / count));
                    if (!clouds.ContainsPoint(sample) || (vents && VentGeology.IsSolid(sample)))
                        sample = point;

                    foreach (var channel in channels)
                    {
                        if (channel.Excess > 0)
                            clouds.AddCloud(channel.Compound, channel.Excess / count, sample);
                    }
                }

                if (runoff > 0)
                    Spread(clouds, currents, site, seep, runoff * InitialRunoff, 7);
            }
        }
    }

    internal readonly record struct Channel(Compound Compound, float Background, float Renewal, float Excess,
        float Discharge);

    private struct Sample
    {
        public double Time;
        public Vector4 Remaining;
    }

    internal readonly record struct Site(Vector2I Tile, Vector3 Outlet, Vector3 Seep, Vector3 Direction, bool NearWall);
}
