using System;
using System.Collections.Generic;
using AutoEvo;
using Godot;
using SharedBase.Archive;
using Systems;
using Xoshiro.PRNG32;

/// <summary>
///   Maps patch sulfide into the same water volume as living cells. Local depletion belongs to
///   the cloud grid and the exposed mineral surface. Neither is an extra debit on the patch ledger.
/// </summary>
internal sealed class SulfideSources
{
    internal const int Pitch = VentGeology.ChimneySpacing;
    internal const double Volume = Pitch * Pitch * MicrobeSpawner.MicrolitresPerArea;

    // The old cloud roll put five equal doses into a sector, each at 50–100% strength.
    // Absorption consumes the sum of grid values, irrespective of the size of a grid cell.
    internal const double UnitsPerPmol = 5 * 0.75 * Constants.CLOUD_SPAWN_AMOUNT_SCALE_FACTOR *
        Constants.CLOUD_SPAWN_DENSITY_SCALE_FACTOR / (MicrobeSpawner.SectorVolume * MarineChemistry.MicromolarPerUnit);

    private const Compound Sulfide = Compound.Hydrogensulfide;
    private const float Interval = 0.5f;
    private const float WeatheringTime = 60;
    private const float InitialRunoff = 0.15f;

    private readonly Dictionary<Vector2I, float> weathered = new();
    private readonly List<Site> nearby = new();

    private long siteSeed;
    private long sampleSeed;
    private bool vents;
    private Budget supply;
    private Vector2I? center;
    private float elapsed;

    public IReadOnlyList<Site> Nearby => nearby;

    public static Budget Estimate(Patch patch, float difficulty, float discharge)
    {
        double micromolar = MarineChemistry.Stock(patch, Sulfide) * MarineChemistry.MicromolarPerUnit;
        double opening = micromolar * Volume * UnitsPerPmol;
        if (patch.BiomeType != BiomeType.Vents)
        {
            // Outside vents only the dissolved stock enters the live stage. Scale the dose linearly
            // with concentration, retaining the two difficulty multipliers without a spawn roll.
            return new Budget((float)(opening * difficulty * difficulty), 0, 0);
        }

        // At vents retain the old probability cap and the separate dose multiplier exactly once.
        patch.Biome.TryGetCompound(Sulfide, CompoundAmountType.Biome, out var cloud);
        double chance = cloud.Density * Constants.CLOUD_SPAWN_DENSITY_SCALE_FACTOR;
        double factor = difficulty * (chance > 0 ? Math.Min(difficulty, 1 / chance) : 0);
        double dissolved = opening * factor;

        // A gameplay second represents one day of local vent supply. Cap delivery at a fraction
        // of the current inventory so that a depleted patch cannot feed a full-strength spring.
        double flux = HabitatWater.Source(patch.BiomeType, 0).Sulfide * discharge;
        double recharge = Math.Min(micromolar / 30, flux) * Volume * UnitsPerPmol * factor;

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
        return new Budget((float)dissolved, (float)runoff, (float)recharge);
    }

    public void SetPatch(CompoundCloudSystem clouds, Patch patch, GameWorld world)
    {
        var settings = world.WorldSettings;
        vents = patch.BiomeType == BiomeType.Vents;
        float discharge = settings.GeologicalActivity == WorldGenerationSettings.GeologicalActivityEnum.Dormant ?
            0 : world.GetEventCompoundProductionCoefficient(Sulfide);
        supply = settings.HydrogenSulfideLevel == WorldGenerationSettings.CompoundLevel.None ?
            default : Estimate(patch, settings.CompoundDensity, discharge);
        siteSeed = WorldSeed.Derive(patch.DynamicDataSeed, WorldSeed.Domain.SulfideSources, patch.ID);
        long next = WorldSeed.Derive(siteSeed, WorldSeed.Domain.SulfideSources, world.PlayerSpecies.Generation);
        if (next == sampleSeed)
            return;

        sampleSeed = next;
        center = null;
        elapsed = 0;
        nearby.Clear();
        weathered.Clear();
        clouds.ScaleCompound(Sulfide, 0);
    }

    public float Remaining(Site site)
    {
        return supply.Runoff > 0 ? 1 - weathered[site.Tile] / WeatheringTime : 0;
    }

    public void Update(CompoundCloudSystem clouds, Vector3 player, VentWalls walls, FluidCurrentsSystem currents,
        float delta)
    {
        if (supply == default)
            return;

        var next = (Vector2I)(new Vector2(player.X, player.Z) / 12).Round();
        if (center != next)
        {
            center = next;
            Stream(clouds, new Vector3(next.X, 0, next.Y) * 12, walls, currents);
        }

        if (!vents)
            return;

        elapsed += delta;
        if (elapsed < Interval)
            return;

        float step = elapsed;
        elapsed = 0;
        foreach (var site in nearby)
        {
            float age = weathered[site.Tile];
            if (supply.Runoff > 0 && age < WeatheringTime)
            {
                float end = Math.Min(WeatheringTime, age + step);
                float dose = supply.Runoff * (1 - InitialRunoff) * (end - age) / WeatheringTime;
                Spread(clouds, currents, site, site.Seep, dose, 4);
                weathered[site.Tile] = end;
            }

            if (supply.Recharge <= 0)
                continue;

            // No accumulating back payment for time out of range or when the throat is saturated.
            float headroom = supply.Dissolved * 0.06f - clouds.AmountAvailable(Sulfide, site.Outlet, 1);
            if (headroom > 0)
                Spread(clouds, currents, site, site.Outlet, Math.Min(headroom, supply.Recharge * step), 3);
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
    }

    public void Read(ISArchiveReader reader)
    {
        sampleSeed = reader.ReadInt64();
        elapsed = reader.ReadFloat();
        center = null;
        nearby.Clear();
        weathered.Clear();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; ++i)
            weathered.Add(reader.ReadVector2I(), reader.ReadFloat());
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
                if (vents)
                    nearby.Add(site);

                if (!weathered.TryAdd(tile, 0))
                    continue;

                // Away from vents, seed each water sample once and let the cloud solver carry it away.
                if (supply.Dissolved > 0)
                    Spread(clouds, currents, site, point, supply.Dissolved, vents ? 19 : 30);
                if (supply.Runoff > 0)
                    Spread(clouds, currents, site, seep, supply.Runoff * InitialRunoff, 7);
            }
        }
    }

    internal readonly record struct Budget(float Dissolved, float Runoff, float Recharge);

    internal readonly record struct Site(Vector2I Tile, Vector3 Outlet, Vector3 Seep, Vector3 Direction, bool NearWall);
}
