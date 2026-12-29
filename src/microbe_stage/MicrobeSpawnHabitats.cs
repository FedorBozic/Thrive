using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
///   Distribute the gameplay census over the actual outlet footprints. The share of a
///   lineage living in each habitat comes from Auto-Evo. A wider plume spreads that
///   share over more water. Only newly reached sectors receive a draw.
/// </summary>
internal sealed class MicrobeSpawnHabitats
{
    public const int LookAhead = 2 * Step;

    private const int Step = VentHeatField.Spacing;
    private const int Side = (int)Constants.SPAWN_SECTOR_SIZE / Step;
    private const int Width = (2 * Systems.SpawnSystem.WaterReach + 1) * Side;
    private const float CoreSquared = (float)(MicrobeSpawner.ReferenceArea * 0.01 / Math.PI);

    private readonly SulfideSources outlets;
    private readonly VentWalls walls;
    private readonly float backgroundPh;
    private readonly KeyValuePair<string, Microbiome>[] habitats;
    private readonly Dictionary<uint, (double[] Shares, int Primary)> census = new();

    // The map holds indices into sites, with zero reserved for open water. Tile coordinates
    // identify individual outlets even as currents move them or the player changes sectors.
    private readonly List<(int Habitat, Vector2I Tile)> sites = [default];
    private readonly Dictionary<(int Habitat, Vector2I Tile), Vector3> centres = new();
    private readonly int[] map = new int[Width * Width];
    private readonly int[] areas;
    private readonly List<int>[] sector;
    private readonly List<(Vector2I Tile, Vector2 Point)> positions = new();
    private Vector2 origin;
    private Vector2I? mappedSector;
    private int? heatRevision;
    private int driftRevision;

    private MicrobeSpawnHabitats(Patch patch, SulfideSources outlets, VentWalls walls,
        KeyValuePair<string, Microbiome>[] habitats)
    {
        this.outlets = outlets;
        this.walls = walls;
        backgroundPh = patch.BackgroundPh;
        this.habitats = habitats;
        areas = new int[habitats.Length + 1];
        sector = new List<int>[areas.Length];
        for (int i = 0; i < areas.Length; ++i)
            sector[i] = new List<int>();

        foreach (var species in patch.SpeciesInPatch.Keys)
        {
            var weights = Shares(patch, species.ID, habitats);
            if (weights == null)
                continue;

            // Compare actual population shares, including open water. A tie gives no preference.
            int primary = 0;
            double largest = 0;
            for (int i = 0; i < weights.Length; ++i)
            {
                if (weights[i] > largest)
                {
                    largest = weights[i];
                    primary = i;
                }
                else if (weights[i] == largest)
                {
                    primary = 0;
                }
            }

            census.Add(species.ID, (weights, primary));
        }
    }

    public int Count => areas.Length;

    // Index zero is open water. A missing census means uniform spawning, even beside an outlet.
    public static double[]? Shares(Patch patch, uint species, KeyValuePair<string, Microbiome>[] habitats)
    {
        var densities = patch.CurrentSnapshot.HabitatDensities;
        if (densities.Count == 0)
            return null;

        var weights = new double[habitats.Length + 1];
        double area = 0;
        for (int i = 0; i < habitats.Length; ++i)
        {
            var (name, habitat) = habitats[i];
            area += habitat.EvolutionArea;
            weights[i + 1] = habitat.EvolutionArea * densities.GetValueOrDefault((species, name));
        }

        weights[0] = Math.Max(0, 1 - area) * densities.GetValueOrDefault((species, null));
        double mean = weights.Sum();
        if (mean <= 0)
            return null;

        for (int i = 0; i < weights.Length; ++i)
            weights[i] /= mean;

        return weights;
    }

    // Distribute a population share over its mapped area. Only the part of the sample
    // overlapping that area receives groups. The same weights also apply to cell density.
    public static double ExpectedInSample(double mean, double share, double mapped, double overlap)
    {
        return mapped > 0 ? mean * share / mapped * overlap : 0;
    }

    public static MicrobeSpawnHabitats? Create(Patch patch, SulfideSources outlets, VentWalls walls)
    {
        var habitats = MarineChemistry.Sources(patch).Habitats;

        // The first generation needs water chemistry before it has a census. Spawning still depends
        // on HasCensus, so the chemical map alone cannot concentrate any species around a source.
        bool needsCensus = habitats.Length > 0 && patch.CurrentSnapshot.HabitatDensities.Count > 0;
        if (!needsCensus && patch.BackgroundPh == patch.Biome.Ph && !habitats.Any(h => h.Value.Ph.HasValue))
            return null;

        return new MicrobeSpawnHabitats(patch, outlets, walls, habitats);
    }

    public bool HasCensus(uint species)
    {
        return census.ContainsKey(species);
    }

    // The current footprint also matters to residents while the player is stationary.
    // Rebuilding this map never gives a previously sampled sector another spawn roll.
    public void Prepare(Vector2I playerSector, VentHeatField? heat)
    {
        if (playerSector == mappedSector && heat?.Revision == heatRevision && outlets.DriftRevision == driftRevision)
            return;

        mappedSector = playerSector;
        heatRevision = heat?.Revision;
        driftRevision = outlets.DriftRevision;
        var player = (Vector2)playerSector * Constants.SPAWN_SECTOR_SIZE;
        origin = player - Vector2.One * (Width * Step / 2);
        Array.Clear(map);
        Array.Clear(areas);
        areas[0] = map.Length;
        sites.Clear();
        sites.Add(default);
        centres.Clear();

        if (heat != null)
        {
            for (int i = 0; i < heat.OutletCount; ++i)
            {
                var (tile, position, variant, seed) = heat.Outlet(i);
                int habitat = SharedOutlet(variant, seed);
                if (habitat > 0)
                    Mark(tile, position, VentHeatField.Reach + Step * 2, habitat, heat);
            }
        }

        for (int i = 0; i < outlets.Groups.Count; ++i)
        {
            var group = outlets.Groups[i];
            if (group.Chimneys)
                continue;

            int habitat = IndexOf(group.Name);
            if (habitat == 0)
                continue;

            positions.Clear();
            group.CollectPositions(player, Width * Step / 2, positions);
            foreach (var (tile, point) in positions)
                Mark(tile, point, group.Radius, habitat, null);
        }
    }

    public void SelectSector(Vector3 centre)
    {
        foreach (var cells in sector)
            cells.Clear();

        var start = (Vector2I)((new Vector2(centre.X, centre.Z) - origin) / Step).Round() - Vector2I.One * (Side / 2);
        for (int y = start.Y; y < start.Y + Side; ++y)
        {
            for (int x = start.X; x < start.X + Side; ++x)
            {
                int cell = y * Width + x;
                sector[sites[map[cell]].Habitat].Add(cell);
            }
        }
    }

    public double ExpectedGroups(uint species, double sectorMean, int habitat)
    {
        return ExpectedInSample(sectorMean, census[species].Shares[habitat],
            (double)areas[habitat] / map.Length, (double)sector[habitat].Count / (Side * Side));
    }

    public Vector3 Pick(int habitat, Random random)
    {
        var cells = sector[habitat];
        int cell = cells[random.Next(cells.Count)];
        return new Vector3(origin.X + (cell % Width + random.NextSingle()) * Step, 0,
            origin.Y + (cell / Width + random.NextSingle()) * Step);
    }

    public int HabitatAt(Vector3 position)
    {
        int site = SiteAt(position);
        return site < 0 ? -1 : sites[site].Habitat;
    }

    public float PhAt(Vector3 position)
    {
        int habitat = HabitatAt(position);
        return habitat > 0 ? habitats[habitat - 1].Value.Ph ?? backgroundPh : backgroundPh;
    }

    // Only acquire a home by actually entering the primary habitat. A member of the
    // same clade spawned in open water has no reason to know a distant site's location.
    public bool TryGetHome(uint species, Vector3 position, ref Vector2I? home, out int primary, out Vector3 centre)
    {
        primary = census.GetValueOrDefault(species).Primary;
        int site = primary > 0 ? SiteAt(position) : -1;
        if (site >= 0)
        {
            if (sites[site].Habitat == primary)
                home = sites[site].Tile;

            if (home.HasValue && centres.TryGetValue((primary, home.Value), out centre))
                return true;
        }

        home = null;
        centre = default;
        return false;
    }

    public bool LeadsOutside(int habitat, Vector3 position, Vector3 direction)
    {
        // Sample along the heading as well as at the end so we don't jump a narrow gap.
        var heading = direction.Normalized();
        return HabitatAt(position + heading * Step) != habitat || HabitatAt(position + heading * LookAhead) != habitat;
    }

    private int SiteAt(Vector3 position)
    {
        var grid = (Vector2I)((new Vector2(position.X, position.Z) - origin) / Step).Floor();
        return grid.X < 0 || grid.Y < 0 || grid.X >= Width || grid.Y >= Width ? -1 : map[grid.Y * Width + grid.X];
    }

    // Shared outlets can name a visible variant. Untagged definitions share any
    // remaining sites by their configured counts, using the stable site seed.
    private int SharedOutlet(string variant, float seed)
    {
        double total = 0;
        for (int i = 0; i < habitats.Length; ++i)
        {
            var source = habitats[i].Value;
            if (!source.AtChimneys)
                continue;

            if (source.OutletVariants == null)
            {
                total += source.SourcesPerScreen;
            }
            else if (source.OutletVariants.Contains(variant))
            {
                return i + 1;
            }
        }

        double remaining = seed * total;
        for (int i = 0; i < habitats.Length; ++i)
        {
            var source = habitats[i].Value;
            if (!source.AtChimneys || source.OutletVariants != null)
                continue;

            remaining -= source.SourcesPerScreen;
            if (remaining < 0)
                return i + 1;
        }

        return 0;
    }

    private int IndexOf(string name)
    {
        for (int i = 0; i < habitats.Length; ++i)
        {
            if (habitats[i].Key == name)
                return i + 1;
        }

        return 0;
    }

    private void Mark(Vector2I tile, Vector2 point, float radius, int habitat, VentHeatField? heat)
    {
        var centre = (point - origin) / Step;
        int reach = (int)Math.Ceiling(radius / Step);
        var middle = (Vector2I)centre.Floor();
        int site = sites.Count;
        float closest = float.MaxValue;
        Vector2 target = default;
        for (int y = Math.Max(0, middle.Y - reach); y <= Math.Min(Width - 1, middle.Y + reach); ++y)
        {
            for (int x = Math.Max(0, middle.X - reach); x <= Math.Min(Width - 1, middle.X + reach); ++x)
            {
                var sample = origin + new Vector2(x + 0.5f, y + 0.5f) * Step;
                float distance = sample.DistanceSquaredTo(point);

                // Even a tiny discharge has a footprint in the cell containing its outlet.
                if (distance > radius * radius && (x != middle.X || y != middle.Y))
                    continue;

                if (heat != null && heat.Sample(new Vector3(sample.X, 0, sample.Y)) <= 0 &&
                    (distance > CoreSquared || walls.CrossesSurface(point, sample)))
                {
                    continue;
                }

                // Overlapping outlets share water. Never sample the same volume twice.
                int index = y * Width + x;
                if (map[index] != 0)
                    continue;

                map[index] = site;
                --areas[0];
                ++areas[habitat];

                // Another footprint may already own the outlet itself.
                if (distance < closest)
                {
                    closest = distance;
                    target = x == middle.X && y == middle.Y ? point : sample;
                }
            }
        }

        if (closest < float.MaxValue)
        {
            sites.Add((habitat, tile));
            centres.Add((habitat, tile), new Vector3(target.X, 0, target.Y));
        }
    }
}
