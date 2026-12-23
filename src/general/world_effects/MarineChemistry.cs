using System;
using System.Linq;
using AutoEvo;

/// <summary>
///   Dissolved Fe(II), reduced sulfur, total ammonia and phosphate in equal-volume water samples.
///   Chunks are separate deposits. One micromole per litre is one picomole per microlitre.
///   Only the committed world step mixes water and removes precipitates.
/// </summary>
internal static class MarineChemistry
{
    // Historical water stocks in patch saves use compound-specific cloud encodings.
    // Live pickup doses are calculated separately from molecular concentrations.
    public const double MicromolarPerUnit = 5;

    public static double DissolvedStock(Compound compound, BiomeCompoundProperties cloud)
    {
        return (double)cloud.Density * cloud.Amount / CloudUnitsPerStock(compound);
    }

    public static double Stock(Patch patch, Compound compound)
    {
        return patch.Biome.TryGetCompound(compound, CompoundAmountType.Biome, out var cloud) ?
            DissolvedStock(compound, cloud) : 0;
    }

    // Gross inputs in µM/day. Throughflow is independent of exchange with adjacent samples.
    public static Source Profile(BiomeType biome, bool spring = false)
    {
        return biome switch
        {
            BiomeType.Vents => new(new Water(4, 0.21, 0.5), 0.01, 0.10, 1),
            BiomeType.Seafloor => new(new Water(0.001, 0, 0.0001, 0.000001), 0.00001, 0.05, 0.25),
            BiomeType.Cave => new(new Water(0.0005, 0, 0.00025, 0.0000005), 0.000005, 0.015, 1),
            BiomeType.Tidepool => new(new Water(0.00005, 0, 0.01, 0.00005), 0.00025, 0.04, spring ? 1 : 0.5),
            BiomeType.Estuary => new(new Water(0.0002, 0, 0.03, 0.0002), 0.001, 0.18, 0.75),
            BiomeType.Coastal => new(new Water(0.00001, 0, 0.0015, 0.00001), 0.00005, 0.30, 0.25),
            BiomeType.IceShelf => new(new Water(0, 0, 0.0001), 0, 0.04, 0),
            BiomeType.Epipelagic => new(new Water(0, 0, 0.0001), 0, 0.30, 0),
            BiomeType.Mesopelagic => new(default, 0, 0.12, 0),
            BiomeType.Bathypelagic => new(default, 0, 0.05, 0),
            BiomeType.Abyssopelagic => new(default, 0, 0.02, 0),
            _ => new(default, 0, 0.30, 0),
        };
    }

    public static Budget Describe(GameWorld world, Patch patch, Water concentrations)
    {
        var settings = world.WorldSettings;

        // The spring's seeded H2 input is 0.0036–0.009 µM/day across geology settings.
        // Ordinary pools supply at most 0.00018. Test the source, never the changing stock.
        var profile = Profile(patch.BiomeType, patch.CurrentSnapshot.HydrogenInput > 0.001);
        var input = profile.Input;
        bool dormant = patch.BiomeType == BiomeType.Vents &&
            settings.GeologicalActivity == WorldGenerationSettings.GeologicalActivityEnum.Dormant;
        var supplied = new Water(Scale(Compound.Iron, settings.IronLevel, input.Iron),
            Scale(Compound.Hydrogensulfide, settings.HydrogenSulfideLevel, input.Sulfide),
            Scale(Compound.Ammonia, settings.AmmoniaLevel, input.Ammonia),
            Scale(Compound.Phosphates, settings.PhosphatesLevel, input.Phosphate));

        patch.Biome.TryGetCompound(Compound.Oxygen, CompoundAmountType.Biome, out var oxygen);
        return Calculate(profile with { Input = supplied }, patch.BiomeType, patch.Biome.Ph, oxygen.Ambient,
            concentrations);

        double Scale(Compound compound, WorldGenerationSettings.CompoundLevel level, double amount)
        {
            return dormant || level == WorldGenerationSettings.CompoundLevel.None ?
                0 : amount * world.GetEventCompoundProductionCoefficient(compound);
        }
    }

    public static Budget Calculate(Source source, BiomeType biome, double ph, double oxygen, Water stock)
    {
        double f = source.Renewal;
        bool exposed = biome is BiomeType.Tidepool or BiomeType.Epipelagic or BiomeType.Coastal or BiomeType.Estuary;
        double escape = exposed ? 0.005 / (1 + Math.Pow(10, 9.45 - ph)) : 0;
        double cube = Math.Pow(Math.Clamp(oxygen, 0, 1), 3);
        double oxidation = 0.5 * cube / (cube + 0.02 * 0.02 * 0.02);

        // Only fresh ferric material captures phosphorus. Bound daily removal at strong outlets.
        double ferric = oxidation * stock.Iron;
        double capture = 0.0001 * ferric / (0.005 + ferric);
        var loss = new Water(f + 0.00001 + oxidation, f + 0.03 + oxidation, f + 0.00001 + escape,
            (biome == BiomeType.Vents ? 0 : f) + 0.000001 + capture);

        // Unmixed discharge leaves some sulfide available even in iron-rich water.
        double contact = biome is BiomeType.Vents or BiomeType.Cave ? 0.12 : 0.9;
        double precipitated = contact * Math.Min(stock.Iron, stock.Sulfide) * stock.Iron / (stock.Iron + 20);
        return new Budget(source, loss, precipitated, stock);
    }

    /// <summary>
    ///   Partition the current inventory once. Imports and diffuse inputs join the background.
    ///   Express concentrations in µM and focused inputs in µM per representative day.
    /// </summary>
    public static Distribution Distribute(GameWorld world, Patch patch)
    {
        var stock = Read(patch) * MicromolarPerUnit;
        var rates = Describe(world, patch, stock);
        double export = 0;
        double hydrogenExport = 0;
        foreach (var neighbour in patch.Adjacent)
        {
            export += HabitatWater.Exchange(patch, neighbour);
            hydrogenExport += HydrogenCycle.Exchange(patch, neighbour);
        }

        var source = rates.Source;
        var input = source.Input;
        return new Distribution(source.Mixing, source.Focused,
            source.Split(HydrogenCycle.Stock(patch), patch.CurrentSnapshot.HydrogenInput,
                hydrogenExport + HydrogenCycle.Loss(patch)),
            source.Split(stock.Iron, input.Iron, export + rates.IronLoss),
            source.Split(stock.Sulfide, input.Sulfide, export + rates.SulfideLoss),
            source.Split(stock.Ammonia, input.Ammonia, export + rates.Loss.Ammonia),
            source.Split(stock.Phosphate, input.Phosphate, export + rates.Loss.Phosphate));
    }

    public static void AddRunoff(GameWorld world, Patch patch, Compound compound, double amount)
    {
        var level = compound switch
        {
            Compound.Iron => world.WorldSettings.IronLevel,
            Compound.Hydrogensulfide => world.WorldSettings.HydrogenSulfideLevel,
            Compound.Ammonia => world.WorldSettings.AmmoniaLevel,
            Compound.Phosphates => world.WorldSettings.PhosphatesLevel,
            _ => throw new ArgumentOutOfRangeException(nameof(compound)),
        };
        if (level == WorldGenerationSettings.CompoundLevel.None)
            return;

        var input = amount * world.GetEventCompoundProductionCoefficient(compound);
        SetStock(patch, compound, Stock(patch, compound) + input);
    }

    public static void Advance(GameWorld world)
    {
        // Simultaneous exchange prevents the same pulse crossing multiple layers in one interval.
        var snapshots = world.Map.Patches.Values.OrderBy(p => p.ID).ToArray();
        var changes = new Balance[snapshots.Length];
        for (int i = 0; i < snapshots.Length; ++i)
        {
            var patch = snapshots[i];
            var opening = Read(patch);
            var transfer = default(Water);
            foreach (var neighbour in patch.Adjacent.OrderBy(p => p.ID))
                transfer += (Read(neighbour) - opening) * HabitatWater.Exchange(patch, neighbour);

            var rates = Describe(world, patch, opening * MicromolarPerUnit);
            changes[i] = React(patch.ID, opening, transfer, rates);
        }

        for (int i = 0; i < snapshots.Length; ++i)
        {
            var patch = snapshots[i];
            var balance = changes[i];
            SetStock(patch, Compound.Iron, balance.Closing.Iron);
            SetStock(patch, Compound.Hydrogensulfide, balance.Closing.Sulfide);
            SetStock(patch, Compound.Ammonia, balance.Closing.Ammonia);
            SetStock(patch, Compound.Phosphates, balance.Closing.Phosphate);
            world.ActiveResourceUse?.MineralBalances?.Add(balance);
        }
    }

    internal static Balance React(int patch, Water opening, Water exchange, Budget rates)
    {
        var input = rates.Source.Input * (1 / MicromolarPerUnit);
        var available = opening + exchange + input;

        // FeS is equimolar. At high oxygen a transient pulse can exceed one day's combined
        // removal capacity. Never oxidise or flush material already bound into FeS.
        double precipitated = Math.Min(rates.Precipitated / MicromolarPerUnit,
            Math.Min(available.Iron, available.Sulfide));
        var remaining = available - new Water(precipitated, precipitated);
        var loss = rates.Loss;
        var lost = new Water(Math.Min(remaining.Iron, opening.Iron * loss.Iron),
            Math.Min(remaining.Sulfide, opening.Sulfide * loss.Sulfide),
            Math.Min(remaining.Ammonia, opening.Ammonia * loss.Ammonia),
            Math.Min(remaining.Phosphate, opening.Phosphate * loss.Phosphate));
        return new Balance(patch, opening, exchange, precipitated, lost, remaining - lost, input);
    }

    internal static void SetStock(Patch patch, Compound compound, double stock)
    {
        patch.Biome.ChangeableCompounds.TryGetValue(compound, out var cloud);
        if (cloud.Amount <= 0)
        {
            if (stock <= 0)
                return;

            cloud.Amount = compound switch
            {
                Compound.Iron => 500000,
                Compound.Hydrogensulfide => 62500,
                Compound.Ammonia => Constants.AMMONIA_PRODUCTION_DEFAULT_CLOUD_AMOUNT,
                Compound.Phosphates => 250000,
                _ => throw new ArgumentOutOfRangeException(nameof(compound)),
            };
        }

        cloud.Density = (float)(stock * CloudUnitsPerStock(compound) / cloud.Amount);
        patch.Biome.ModifyLongTermCondition(compound, cloud);
    }

    internal static Water Read(Patch patch)
    {
        return new Water(Stock(patch, Compound.Iron), Stock(patch, Compound.Hydrogensulfide),
            Stock(patch, Compound.Ammonia), Stock(patch, Compound.Phosphates));
    }

    private static double CloudUnitsPerStock(Compound compound)
    {
        // The open-water template represents 30 µM NHx and 0.1 µM dissolved inorganic P.
        // Preserve the saved representations when converting new concentrations.
        return compound switch
        {
            Compound.Ammonia => 2,
            Compound.Phosphates => 750,
            _ => 1,
        };
    }

    internal readonly record struct Balance(int Patch, Water Opening, Water Exchange, double Precipitated,
        Water Lost, Water Closing, Water Input);

    internal readonly record struct Distribution(double Mixing, double Focused, Plume Hydrogen, Plume Iron,
        Plume Sulfide, Plume Ammonia, Plume Phosphate);

    internal readonly record struct Plume(double Background, double Excess, double Coverage, double FocusedInput)
    {
        public double Inside => Coverage > 0 ? Background + Excess / Coverage : Background;
    }

    internal readonly record struct Source(Water Input, double Renewal, double Mixing, double Focused)
    {
        // A reference outlet renews 1% of the water per day and covers 10% at mixing 0.1/day.
        public double Coverage => Math.Min(0.25, Math.Sqrt(Focused * Renewal) * (0.5 + Mixing / (Mixing + 0.1)));

        public Plume Split(double mean, double input, double removal)
        {
            double focused = input * Focused;

            // After consumption, never assign more than the remaining stock to a plume.
            double excess = Math.Min(mean, focused / (removal + Mixing));
            return new Plume(mean - excess, excess, excess > 0 ? Coverage : 0, focused);
        }
    }

    internal readonly record struct Budget(Source Source, Water Loss, double Precipitated, Water Stock)
    {
        public double IronLoss => Loss.Iron + (Stock.Iron > 0 ? Precipitated / Stock.Iron : 0);
        public double SulfideLoss => Loss.Sulfide + (Stock.Sulfide > 0 ? Precipitated / Stock.Sulfide : 0);
    }

    internal readonly record struct Water(double Iron, double Sulfide, double Ammonia = 0, double Phosphate = 0)
    {
        public static Water operator +(Water left, Water right)
        {
            return new Water(left.Iron + right.Iron, left.Sulfide + right.Sulfide,
                left.Ammonia + right.Ammonia, left.Phosphate + right.Phosphate);
        }

        public static Water operator -(Water left, Water right)
        {
            return new Water(left.Iron - right.Iron, left.Sulfide - right.Sulfide,
                left.Ammonia - right.Ammonia, left.Phosphate - right.Phosphate);
        }

        public static Water operator *(Water water, double fraction)
        {
            return new Water(water.Iron * fraction, water.Sulfide * fraction, water.Ammonia * fraction,
                water.Phosphate * fraction);
        }
    }
}
