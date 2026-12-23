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
        work = Matrix(count);
        saturated = new bool[count];
        var indices = new Dictionary<int, int>();
        for (int i = 0; i < count; ++i)
            indices.Add(patches[i].ID, i);

        for (int i = 0; i < count; ++i)
        {
            var patch = patches[i];
            patch.Biome.TryGetCompound(Compound.Oxygen, CompoundAmountType.Biome, out var oxygen);
            var source = Source(patch.BiomeType, oxygen.Ambient);
            var settings = world.WorldSettings;
            iron[i][count] = Supply(Compound.Iron, settings.IronLevel, source.Iron);
            sulfide[i][count] = Supply(Compound.Hydrogensulfide, settings.HydrogenSulfideLevel, source.Sulfide);
            phosphate[i][count] = Supply(Compound.Phosphates, settings.PhosphatesLevel, source.Phosphate);
            iron[i][i] = source.Flush + 0.00001 + 0.01 * oxygen.Ambient;
            sulfide[i][i] = source.Flush + 0.03;
            hydrogen[i][count] = patch.CurrentSnapshot.HydrogenInput;
            hydrogen[i][i] = HydrogenCycle.Loss(patch);
            phosphate[i][i] = 0.000001 + (patch.BiomeType == BiomeType.Vents ? 0 : source.Flush);

            foreach (var neighbour in patch.Adjacent.OrderBy(p => p.ID))
            {
                int j = indices[neighbour.ID];
                double rate = Exchange(patch, neighbour);
                iron[i][j] = sulfide[i][j] = phosphate[i][j] = -rate;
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

        double Supply(Compound compound, WorldGenerationSettings.CompoundLevel level, double value)
        {
            return level == WorldGenerationSettings.CompoundLevel.None ?
                0 : value * world.GetEventCompoundProductionCoefficient(compound);
        }
    }

    public static (double Iron, double Sulfide, double Phosphate, double Flush) Source(BiomeType biome, double oxygen)
    {
        double renewal = biome switch
        {
            BiomeType.Vents => 0.01,
            BiomeType.Seafloor => 0.00001,
            BiomeType.Cave => 0.000005,
            BiomeType.Coastal => 0.00005,
            BiomeType.Tidepool => 0.00025,
            BiomeType.Estuary => 0.001,
            _ => 0,
        };

        double ironLevel = biome switch
        {
            BiomeType.Vents => 400,
            BiomeType.Seafloor or BiomeType.Cave => 100,
            _ => 0.2,
        };

        double phosphorus = biome switch
        {
            BiomeType.Vents => 0,
            BiomeType.Seafloor or BiomeType.Cave => 0.1,
            _ => 0.2,
        };

        if (oxygen > Constants.MIN_OXYGEN_BEFORE_OXIDATION)
            ironLevel = 0;

        return (ironLevel * renewal, biome == BiomeType.Vents ? 21 * renewal : 0, phosphorus * renewal, renewal);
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
            Compound.Ammonia or Compound.Phosphates => phosphate,
            _ => throw new ArgumentOutOfRangeException(nameof(compound)),
        };

        var result = new double[count];
        if (compound == Compound.Ammonia)
        {
            // Provisional N budget from observed neighbouring NHx at the same exchange rates.
            for (int i = 0; i < count; ++i)
            {
                if (!occupied[i])
                    continue;

                double inflow = 0;
                double exchange = 0;
                for (int j = 0; j < count; ++j)
                {
                    if (i == j || source[i][j] == 0)
                        continue;

                    exchange -= source[i][j];
                    inflow -= source[i][j] * MarineChemistry.Stock(patches[j], compound) *
                        MarineChemistry.MicromolarPerUnit;
                }

                result[i] = inflow / (ExportFraction + exchange);
            }

            return result;
        }

        bool nutrient = compound == Compound.Phosphates;
        double exposure = nutrient ? 1 : ResourceSupply.MobileFraction;
        for (int i = 0; i < count; ++i)
        {
            Array.Copy(source[i], work[i], count + 1);
            if (nutrient)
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

            double stock = compound == Compound.Hydrogen ? HydrogenCycle.Stock(patches[i]) :
                MarineChemistry.Stock(patches[i], compound) * MarineChemistry.MicromolarPerUnit;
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
            double weight = site.Cells.Sum(c => c.Fitness);
            double stock = MarineChemistry.Stock(site.Patch, Compound.Phosphates) * MarineChemistry.MicromolarPerUnit;
            foreach (var cell in site.Cells)
            {
                if (cell.Fitness <= 0)
                    continue;

                double share = cell.Fitness / weight;
                double maximum = Math.Min(share * stock,
                    cell.Phosphorus * Math.Min(cell.NitrogenLimit, cell.Primary + cell.Food));
                if (maximum <= share * site.Supply[Compound.Phosphates])
                {
                    fixedDemand += maximum;
                }
                else
                {
                    fraction += share;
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

    private static double Exchange(Patch patch, Patch neighbour)
    {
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
        else if (from is BiomeType.Vents or BiomeType.Estuary or BiomeType.Tidepool or BiomeType.Coastal ||
            to is BiomeType.Vents or BiomeType.Estuary or BiomeType.Tidepool or BiomeType.Coastal)
        {
            rate = 0.01;
        }

        return rate * Delivery(from, to) / Math.Max(patch.Adjacent.Count, neighbour.Adjacent.Count);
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
