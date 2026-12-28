namespace AutoEvo;

using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
///   Daily E9P local balances in pmol per microlitre. Matrix rows describe the receiving habitat.
///   No patch volumes or planet-wide resource totals are required.
/// </summary>
internal sealed class HabitatWater
{
    public const double VentDelivery = 0.001;
    private const double ExportFraction = 0.1;

    private readonly double[][] iron;
    private readonly double[][] sulfide;
    private readonly double[][] hydrogen;
    private readonly double[][] phosphate;
    private readonly double[][] ammonia;
    private readonly bool cladeFlux;
    private readonly double[][] work;
    private readonly bool[] saturated;

    public HabitatWater(GameWorld world, Patch[] patches, bool cladeFlux = false)
    {
        int count = patches.Length;
        iron = Matrix(count);
        sulfide = Matrix(count);
        hydrogen = Matrix(count);
        phosphate = Matrix(count);
        ammonia = Matrix(count);
        work = Matrix(count);
        saturated = new bool[count];
        var indices = new Dictionary<int, int>();
        for (int i = 0; i < count; ++i)
            indices.Add(patches[i].ID, i);

        for (int i = 0; i < count; ++i)
        {
            var patch = patches[i];
            var stock = MarineChemistry.Read(patch) * MarineChemistry.MicromolarPerUnit;
            var budget = MarineChemistry.Describe(world, patch, stock);
            iron[i][count] = budget.Source.Input.Iron;
            sulfide[i][count] = budget.Source.Input.Sulfide;
            ammonia[i][count] = budget.Source.Input.Ammonia;
            phosphate[i][count] = budget.Source.Input.Phosphate;
            iron[i][i] = budget.IronLoss;
            sulfide[i][i] = budget.SulfideLoss;
            ammonia[i][i] = budget.Loss.Ammonia;
            hydrogen[i][count] = patch.CurrentSnapshot.HydrogenInput;
            hydrogen[i][i] = HydrogenCycle.Loss(patch);
            phosphate[i][i] = budget.Loss.Phosphate;

            foreach (var neighbour in patch.Adjacent.OrderBy(p => p.ID))
            {
                int j = indices[neighbour.ID];
                double rate = Exchange(patch, neighbour);
                iron[i][j] = sulfide[i][j] = phosphate[i][j] = ammonia[i][j] = -rate;
                ammonia[i][i] += rate;
                iron[i][i] += rate;
                sulfide[i][i] += rate;
                hydrogen[i][j] = -HydrogenCycle.Exchange(patch, neighbour);
                hydrogen[i][i] -= hydrogen[i][j];
                phosphate[i][i] += rate;
            }

            // At stationarity 90% of structural P returns locally. The other 10% settles,
            // with 1% burial. Retain one response column per source for repeated density changes.
            var beds = patches.Where(p => p.Region == patch.Region && p.BiomeType == BiomeType.Seafloor).ToArray();
            if (beds.Length == 0)
                beds = [patch];

            int column = count + 1 + i;
            phosphate[i][column] = -1;
            foreach (var bed in beds)
            {
                phosphate[indices[bed.ID]][column] += 0.99 * Delivery(patch.BiomeType, bed.BiomeType) / beds.Length;
            }
        }

        this.cladeFlux = cladeFlux;
        if (!cladeFlux)
            Eliminate(phosphate, 2 * count + 1);
    }

    /// <summary>
    ///   Start uninhabited water at the connected equilibrium. Solve Fe and S together to
    ///   convergence before evaluating phosphate capture. No population or recycling terms.
    /// </summary>
    public static void Initialize(GameWorld world)
    {
        var patches = world.Map.Patches.Values.OrderBy(p => p.ID).ToArray();
        int count = patches.Length;
        var water = new HabitatWater(world, patches, true);
        var stocks = new MarineChemistry.Water[count];
        var iron = new double[count];
        var sulfur = new double[count];

        // Retain the exchange part of each diagonal and replace only the local reaction rates.
        var exchange = new double[count];
        for (int i = 0; i < count; ++i)
        {
            for (int j = 0; j < count; ++j)
            {
                if (i != j)
                    exchange[i] -= water.iron[i][j];
            }
        }

        for (int pass = 0; pass < 100; ++pass)
        {
            for (int i = 0; i < count; ++i)
            {
                var rates = MarineChemistry.Describe(world, patches[i], stocks[i]);
                water.iron[i][i] = exchange[i] + rates.IronLoss;
                water.sulfide[i][i] = exchange[i] + rates.SulfideLoss;
                water.phosphate[i][i] = exchange[i] + rates.Loss.Phosphate;
            }

            SolveOpening(water.iron, iron);
            SolveOpening(water.sulfide, sulfur);
            double change = 0;
            for (int i = 0; i < count; ++i)
            {
                change = Math.Max(change, Math.Abs(iron[i] - stocks[i].Iron));
                change = Math.Max(change, Math.Abs(sulfur[i] - stocks[i].Sulfide));
                stocks[i] = new MarineChemistry.Water(iron[i], sulfur[i]);
            }

            if (change < 1e-10)
                break;

            if (pass == 99)
                throw new InvalidOperationException("Initial dissolved iron and sulfide did not converge");
        }

        var hydrogen = new double[count];
        var ammonia = new double[count];
        var phosphate = new double[count];
        SolveOpening(water.hydrogen, hydrogen);
        SolveOpening(water.ammonia, ammonia);
        SolveOpening(water.phosphate, phosphate);
        for (int i = 0; i < count; ++i)
        {
            const double scale = 1 / MarineChemistry.MicromolarPerUnit;
            var patch = patches[i];
            HydrogenCycle.SetStock(patch, hydrogen[i]);
            MarineChemistry.SetStock(patch, Compound.Iron, iron[i] * scale);
            MarineChemistry.SetStock(patch, Compound.Hydrogensulfide, sulfur[i] * scale);
            MarineChemistry.SetStock(patch, Compound.Ammonia, ammonia[i] * scale);
            MarineChemistry.SetStock(patch, Compound.Phosphates, phosphate[i] * scale);
        }

        void SolveOpening(double[][] matrix, double[] result)
        {
            for (int i = 0; i < count; ++i)
                Array.Copy(matrix[i], water.work[i], count + 1);

            Eliminate(water.work, count + 1);
            for (int i = 0; i < count; ++i)
                result[i] = Math.Max(0, water.work[i][count]);
        }
    }

    public static double Delivery(BiomeType from, BiomeType to)
    {
        if (from == to)
            return 1;
        if (from == BiomeType.Vents)
            return VentDelivery;
        if (from is BiomeType.Cave or BiomeType.Tidepool or BiomeType.Estuary)
            return 0.1;

        return (from is BiomeType.Coastal or BiomeType.Seafloor) && Ocean(to) ? 0.1 : 1;
    }

    /// <summary>
    ///   Simultaneous daily budgets in pmol/µL. Solve at full exposure so competing patches cannot
    ///   each claim the same inflow. Gross nutrient turnover uses one dissolved inventory per day.
    /// </summary>
    public double[] DailyFlux(Compound compound, Patch[] patches, bool[] occupied)
    {
        if (!cladeFlux)
            throw new InvalidOperationException("Expected unsolved water rows");

        int count = patches.Length;
        var source = compound switch
        {
            Compound.Hydrogen => hydrogen,
            Compound.Iron => iron,
            Compound.Hydrogensulfide => sulfide,
            Compound.Ammonia => ammonia,
            Compound.Phosphates => phosphate,
            _ => throw new ArgumentOutOfRangeException(nameof(compound)),
        };

        var result = new double[count];
        bool nutrient = compound is Compound.Phosphates or Compound.Ammonia;
        double exposure = nutrient ? 1 : ResourceSupply.MobileFraction;
        for (int i = 0; i < count; ++i)
        {
            Array.Copy(source[i], work[i], count + 1);
            if (compound == Compound.Ammonia)
            {
                // The non-recycled fraction must be supplied by the connected water budget.
                if (occupied[i])
                    work[i][i] += ExportFraction;
            }
            else if (nutrient)
            {
                // The extra columns contain the local debit and delivered sediment return.
                for (int j = 0; j < count; ++j)
                {
                    if (occupied[j])
                        work[i][j] -= ExportFraction * source[i][count + 1 + j];
                }
            }
            else if (occupied[i])
            {
                work[i][i] += exposure;
            }
        }

        Eliminate(work, count + 1);
        for (int i = 0; i < count; ++i)
        {
            if (!occupied[i])
                continue;

            double stock = HabitatResources.Concentration(patches[i], compound);
            result[i] = Math.Max(0, Math.Min(stock, work[i][count]) * exposure);
        }

        return result;
    }

    /// <summary>
    ///   A few energy-limited immigrants cannot consume the whole phosphate inflow to an adjacent
    ///   patch. Hold their actual demand fixed while solving for the remaining proportional shares.
    ///   Each column contains both export from a patch and its return to sediment.
    /// </summary>
    public bool RefinePhosphate(CladeCommunity[] communities, bool damp)
    {
        int count = communities.Length;
        for (int i = 0; i < count; ++i)
            Array.Copy(phosphate[i], work[i], count + 1);

        for (int j = 0; j < count; ++j)
        {
            var site = communities[j];
            double fixedDemand = 0;
            double fraction = 0;
            foreach (var (habitat, local) in site.Habitats)
            {
                var pool = habitat.Water[Compound.Phosphates];
                double weight = local.Cells.Where(c => c.Uses(Compound.Phosphates)).Sum(c => c.Fitness);
                foreach (var cell in local.Cells)
                {
                    if (!cell.Uses(Compound.Phosphates))
                        continue;

                    double share = cell.Fitness / weight;
                    double energy = cell.Primary + cell.Food;
                    double maximum = Math.Min(share * pool.Concentration, cell.DietaryPhosphorus.WaterDemand(
                        cell.Phosphorus, Math.Min(cell.NitrogenLimit, energy), energy));
                    if (maximum <= share * local.Supply[Compound.Phosphates])
                    {
                        fixedDemand += habitat.Area * maximum;
                    }
                    else
                    {
                        // The unknown is a patch concentration. Its coefficient includes both
                        // the local enrichment and the fraction of patch water occupied.
                        fraction += habitat.Area * pool.Enrichment * share;
                    }
                }
            }

            for (int i = 0; i < count; ++i)
            {
                double transport = ExportFraction * phosphate[i][count + 1 + j];
                work[i][j] -= transport * fraction;
                work[i][count] += transport * fixedDemand;
            }
        }

        Eliminate(work, count + 1);
        bool changed = false;
        for (int i = 0; i < count; ++i)
        {
            var site = communities[i];
            if (site.Cells.Count == 0)
                continue;

            double stock = MarineChemistry.Stock(site.Patch, Compound.Phosphates) * MarineChemistry.MicromolarPerUnit;
            double next = Math.Clamp(work[i][count], 0, stock);

            // Catches enter the calculation as single-precision awards. Avoid chasing their
            // rounding noise and damp feedback between prey exposure and nutrient demand.
            double previous = site.Supply[Compound.Phosphates];
            if (Math.Abs(previous - next) <= 1e-12 + 1e-7 * next)
                continue;

            site.Supply[Compound.Phosphates] = damp ? (previous + next) * 0.5 : next;
            site.Allocate();
            changed = true;
        }

        return changed;
    }

    public void SolveMinerals(HabitatBalance.Diet[] diets, double[] returned, double[] ferrous, double[] sulfur)
    {
        Solve(iron, diets, returned, ferrous, static d => d.Iron);
        Solve(sulfide, diets, null, sulfur, static d => d.Sulfide);
    }

    public void SolveHydrogen(HabitatBalance.Diet[] diets, double[] result)
    {
        // Skip the extra matrix solve when no one is using this source.
        foreach (var diet in diets)
        {
            if (diet.Hydrogen <= 0)
                continue;

            Solve(hydrogen, diets, null, result, static d => d.Hydrogen);
            return;
        }
    }

    public double PhosphateLimit(int index, HabitatBalance.Diet[] diets)
    {
        var row = phosphate[index];
        int count = diets.Length;
        double available = row[count];
        for (int j = 0; j < count; ++j)
        {
            if (j != index)
                available += row[count + 1 + j] * diets[j].Density * diets[j].Quota * 0.01;
        }

        double mortality = diets[index].Quota * 0.1;
        if (mortality >= HabitatBalance.PhosphateUptake || available <= 0)
            return 0;

        double critical = 0.04 * mortality / (HabitatBalance.PhosphateUptake - mortality);
        double depletion = -row[count + 1 + index] * mortality * 0.1;
        return Math.Max(0, Math.Min((available - critical) / depletion, available / (mortality + depletion)));
    }

    internal static double Exchange(Patch patch, Patch neighbour, Compound compound = Compound.Invalid)
    {
        if (compound == Compound.Hydrogen)
            return HydrogenCycle.Exchange(patch, neighbour);

        var from = neighbour.BiomeType;
        var to = patch.BiomeType;
        double rate = 0.001;
        if (Ocean(from) || Ocean(to))
        {
            if (patch.Region == neighbour.Region && patch.Depth[0] != neighbour.Depth[0])
            {
                bool upwelling = patch.ActivePatchEvents.ContainsKey(PatchEventTypes.Upwelling) ||
                    neighbour.ActivePatchEvents.ContainsKey(PatchEventTypes.Upwelling);
                rate = upwelling ? 0.0004375 : 0.0001;
            }
        }
        else if (from is BiomeType.Estuary or BiomeType.Tidepool || to is BiomeType.Estuary or BiomeType.Tidepool)
        {
            rate = 0.01;
        }

        return rate / Math.Max(patch.Adjacent.Count, neighbour.Adjacent.Count);
    }

    private static double[][] Matrix(int size)
    {
        var rows = new double[size][];
        for (int i = 0; i < size; ++i)
            rows[i] = new double[2 * size + 1];

        return rows;
    }

    private static bool Ocean(BiomeType biome)
    {
        return biome is BiomeType.Epipelagic or BiomeType.IceShelf or BiomeType.Mesopelagic or
            BiomeType.Bathypelagic or BiomeType.Abyssopelagic;
    }

    // Positive background losses make the exchange matrix strictly diagonally dominant.
    private static void Eliminate(double[][] rows, int width)
    {
        for (int i = 0; i < rows.Length; ++i)
        {
            var pivot = rows[i];
            double inverse = 1 / pivot[i];
            for (int k = i; k < width; ++k)
                pivot[k] *= inverse;

            for (int j = 0; j < rows.Length; ++j)
            {
                var row = rows[j];
                if (j == i || row[i] == 0)
                    continue;

                double scale = row[i];
                for (int k = i; k < width; ++k)
                    row[k] -= scale * pivot[k];
            }
        }
    }

    // Start with exposure-limited harvest. Capping a saturated consumer can only raise
    // concentrations elsewhere. Each repeat permanently fixes at least one additional row.
    private void Solve(double[][] source, HabitatBalance.Diet[] diets, double[]? returned, double[] result,
        Func<HabitatBalance.Diet, double> demand)
    {
        int count = diets.Length;
        Array.Clear(saturated);
        bool repeat;
        do
        {
            repeat = false;
            for (int i = 0; i < count; ++i)
            {
                var row = work[i];
                Array.Copy(source[i], row, count + 1);
                row[count] += returned?[i] ?? 0;
                var cell = diets[i];
                double request = demand(cell);
                if (saturated[i])
                {
                    row[count] -= request * cell.Use;
                }
                else if (request > 0)
                {
                    row[i] += ResourceSupply.MobileFraction * cell.Use;
                }
            }

            Eliminate(work, count + 1);
            for (int i = 0; i < count; ++i)
            {
                result[i] = Math.Max(0, work[i][count]);
                double draw = demand(diets[i]);
                if (!saturated[i] && draw > 0 && result[i] * ResourceSupply.MobileFraction > draw)
                {
                    saturated[i] = true;
                    repeat = true;
                }
            }
        }
        while (repeat);
    }
}
