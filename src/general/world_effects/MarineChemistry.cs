using System;
using System.Collections.Generic;
using System.Linq;
using AutoEvo;
using ThriveScriptsShared;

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

    // Compile the two possible sets of local sources once, before the first world is made.
    // Neither the number of simulated outlets nor the area of a plume changes gross input.
    public static Source Profile(Biome biome, bool spring)
    {
        var sources = biome.Microbiomes.Where(s => s.Value.WhenSpring == null || s.Value.WhenSpring == spring)
            .ToArray();
        double renewal = sources.Sum(s => s.Value.RenewalPerDay);
        var habitats = sources.Where(s => !s.Value.AbstractOnly).ToArray();
        if (renewal > 1 || habitats.Sum(s => s.Value.SourcesPerScreen) > 100)
        {
            throw new InvalidRegistryDataException(biome.InternalName, nameof(Microbiome),
                "Total renewal or evolutionary habitat coverage exceeds 100%");
        }

        var inputs = new Water(Total(Compound.Iron), Total(Compound.Hydrogensulfide),
            Total(Compound.Ammonia), Total(Compound.Phosphates));
        var sites = PlayAreaSites(biome, habitats);
        double area = sites.Sum(s => s.Value.Coverage(biome.MixingPerDay));
        double cap = SimulationParameters.Instance.MarineChemistry.MaximumPlumeCoverage;
        double focus = renewal > 0 ? sites.Sum(s => s.Value.Focus * s.Value.RenewalPerDay) / renewal : 0;
        return new Source(inputs, renewal, biome.MixingPerDay, focus, Total(Compound.Hydrogen), habitats, sites,
            area > cap ? cap / area : 1);

        double Total(Compound compound)
        {
            return sources.Sum(s => s.Value.Input(compound));
        }
    }

    public static Source Sources(Patch patch)
    {
        return patch.BiomeType == BiomeType.Tidepool && patch.CurrentSnapshot.HasSpring ?
            patch.BiomeTemplate.SpringSources : patch.BiomeTemplate.WaterSources;
    }

    public static Budget Describe(GameWorld world, Patch patch, Water concentrations)
    {
        var settings = world.WorldSettings;

        var profile = Sources(patch);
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
        var chemistry = SimulationParameters.Instance.MarineChemistry;
        double f = source.Renewal;
        double escape = Exposed(biome) ?
            chemistry.SurfaceAmmoniaEscapePerDay / (1 + Math.Pow(10, chemistry.AmmoniaPKa - ph)) : 0;
        double power = Math.Pow(Math.Clamp(oxygen, 0, 1), chemistry.OxidationExponent);
        double half = Math.Pow(chemistry.OxygenHalfSaturation, chemistry.OxidationExponent);
        double oxidation = chemistry.MaximumOxidationPerDay * power / (power + half);

        // Only fresh ferric material captures phosphorus. Bound daily removal at strong outlets.
        double ferric = oxidation * stock.Iron;
        double capture = chemistry.MaximumPhosphateCapturePerDay * ferric / (chemistry.FerricHalfSaturation + ferric);

        // Vent renewal now carries phosphate too. Flush the displaced water at the same rate
        // or even a small fresh input accumulates throughout the connected ocean.
        var loss = new Water(f + chemistry.IronLossPerDay + oxidation, f + chemistry.SulfideLossPerDay + oxidation,
            f + chemistry.AmmoniaLossPerDay + escape, f + chemistry.PhosphateLossPerDay + capture);

        // Unmixed discharge leaves some sulfide available even in iron-rich water.
        double contact = biome is BiomeType.Vents or BiomeType.Cave ?
            chemistry.ShelteredIronSulfideContactPerDay : chemistry.IronSulfideContactPerDay;
        double precipitated = contact * Math.Min(stock.Iron, stock.Sulfide) * stock.Iron /
            (stock.Iron + chemistry.IronHalfSaturation);
        return new Budget(source, loss, precipitated, stock);
    }

    public static bool Exposed(BiomeType biome)
    {
        return biome is BiomeType.Tidepool or BiomeType.Epipelagic or BiomeType.Coastal or BiomeType.Estuary;
    }

    /// <summary>
    ///   Partition the current inventory once. Imports and diffuse inputs join the background.
    ///   Express concentrations in µM and focused inputs in µM per representative day.
    /// </summary>
    public static Distribution Distribute(GameWorld world, Patch patch, bool evolution = false)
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

        var source = Sources(patch);
        var input = rates.Source.Input;
        return new Distribution(source.Mixing, source.Focused,
            Split(Compound.Hydrogen, HydrogenCycle.Stock(patch), patch.CurrentSnapshot.HydrogenInput,
                hydrogenExport + HydrogenCycle.Loss(patch)),
            Split(Compound.Iron, stock.Iron, input.Iron, export + rates.IronLoss),
            Split(Compound.Hydrogensulfide, stock.Sulfide, input.Sulfide, export + rates.SulfideLoss),
            Split(Compound.Ammonia, stock.Ammonia, input.Ammonia, export + rates.Loss.Ammonia),
            Split(Compound.Phosphates, stock.Phosphate, input.Phosphate, export + rates.Loss.Phosphate));

        Plume Split(Compound compound, double mean, double load, double removal)
        {
            return source.Split(compound, mean, load, removal, evolution);
        }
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

    // Keep the existing chimney grid, save key and footprint. Combining renewal before computing
    // coverage avoids increasing the plume area whenever a new vent habitat is distinguished.
    private static KeyValuePair<string, Microbiome>[] PlayAreaSites(Biome biome,
        KeyValuePair<string, Microbiome>[] habitats)
    {
        var chimneys = habitats.Where(h => h.Value.AtChimneys).Select(h => h.Value).ToArray();
        var variants = new HashSet<string>();
        foreach (var source in chimneys)
        {
            if (source.OutletVariants != null && source.OutletVariants.Any(variant => !variants.Add(variant)))
            {
                throw new InvalidRegistryDataException(biome.InternalName, nameof(Microbiome),
                    "An outlet variant cannot belong to multiple habitats");
            }
        }

        if (chimneys.Length < 2 && habitats.All(h => h.Value.PlayAreaBackground == null))
            return habitats;

        var sites = new Dictionary<string, Microbiome>();
        foreach (var (name, habitat) in habitats)
        {
            if (habitat.AtChimneys && chimneys.Length > 1)
                continue;

            sites.Add(name, habitat.PlayAreaBackground == null ? habitat : Combine([habitat]));
        }

        if (chimneys.Length > 1 && !sites.TryAdd("hydrothermalVent", Combine(chimneys)))
        {
            throw new InvalidRegistryDataException(biome.InternalName, nameof(Microbiome),
                "The shared chimney field already uses the name hydrothermalVent");
        }

        return sites.ToArray();

        Microbiome Combine(Microbiome[] group)
        {
            var first = group[0];
            var inputs = new Dictionary<Compound, double>();
            foreach (var source in group)
            {
                if (source.Focus != first.Focus || source.FixedInPlace != first.FixedInPlace)
                {
                    throw new InvalidRegistryDataException(biome.InternalName, nameof(Microbiome),
                        "Shared chimney outlets require the same focus and movement");
                }

                foreach (var (compound, input) in source.InputsPerDay)
                {
                    if (source.PlayAreaBackground?.Contains(compound) != true)
                        inputs[compound] = inputs.GetValueOrDefault(compound) + input;
                }
            }

            return new Microbiome
            {
                AtChimneys = first.AtChimneys,
                FixedInPlace = first.FixedInPlace,
                FocusedFraction = first.Focus,
                SourcesPerScreen = group.Sum(s => s.SourcesPerScreen),
                RenewalPerDay = group.Sum(s => s.RenewalPerDay),
                InputsPerDay = inputs,
            };
        }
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
        Plume Sulfide, Plume Ammonia, Plume Phosphate)
    {
        public Plume For(Compound compound)
        {
            return compound switch
            {
                Compound.Hydrogen => Hydrogen,
                Compound.Iron => Iron,
                Compound.Hydrogensulfide => Sulfide,
                Compound.Ammonia => Ammonia,
                Compound.Phosphates => Phosphate,
                _ => throw new ArgumentOutOfRangeException(nameof(compound)),
            };
        }
    }

    internal readonly record struct Plume(double Background, double Excess, double Coverage, double FocusedInput,
        double Input)
    {
        public double Inside => Coverage > 0 ? Background + Excess / Coverage : Background;
    }

    internal readonly record struct Source(Water Input, double Renewal, double Mixing, double Focused,
        double Hydrogen, KeyValuePair<string, Microbiome>[] Habitats, KeyValuePair<string, Microbiome>[] Sites,
        double AreaScale)
    {
        public double Coverage(Microbiome source)
        {
            return source.Coverage(Mixing) * AreaScale;
        }

        public double FocusedLoad(Compound compound, bool evolution = false)
        {
            double load = 0;
            foreach (var (_, source) in evolution ? Habitats : Sites)
                load += source.Focus * source.Input(compound);

            return load;
        }

        public Plume Split(Compound compound, double mean, double input, double removal, bool evolution)
        {
            // Apply world and event multipliers to both parts in the same proportion. Sources
            // sharing a compound split the remaining excess in proportion to focused load.
            double area = 0;
            foreach (var (_, source) in evolution ? Habitats : Sites)
            {
                if (source.Input(compound) > 0)
                    area += evolution ? source.EvolutionArea : Coverage(source);
            }

            double focused = FocusedLoad(compound, evolution);
            if (focused <= 0 || input <= 0)
                return new Plume(mean, 0, 0, 0, input);

            double total = compound == Compound.Hydrogen ? Hydrogen : Input.Amount(compound);
            focused = input * Math.Min(1, focused / total);
            double excess = Math.Min(mean, focused / (removal + Mixing));
            return new Plume(mean - excess, excess, excess > 0 ? area : 0, focused, input);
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

        public double Amount(Compound compound)
        {
            return compound switch
            {
                Compound.Iron => Iron,
                Compound.Hydrogensulfide => Sulfide,
                Compound.Ammonia => Ammonia,
                Compound.Phosphates => Phosphate,
                _ => throw new ArgumentOutOfRangeException(nameof(compound)),
            };
        }
    }
}
