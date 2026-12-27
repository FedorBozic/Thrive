namespace AutoEvo;

using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
///   A single phenotype at local conditions. Molecular costs are pmol per cell per representative
///   day. Game energy units remain the common reporting currency for light, prey and organic matter.
/// </summary>
internal sealed class CladeBudget
{
    public const double AttomolesPerPicomole = 1e6;

    public readonly List<Route> Routes = new();
    public readonly HashSet<string> Niches = new();
    public readonly Dictionary<EcologicalNiche.Source, double> Energy = new();

    private readonly Barrier missingSource = Barrier.NoSource;

    public CladeBudget(Species identity, Species design, Patch patch, SimulationCache cache, CladeRules rules,
        PatchResources resources)
    {
        Identity = identity;
        Design = design;
        var biome = patch.Biome;
        var balance = cache.GetEnergyBalanceForSpecies(design, biome);
        var costs = cache.GetTotalReproductionCost(design);
        double nitrogen = costs[Compound.Ammonia];
        double phosphorus = costs[Compound.Phosphates];
        double division = (nitrogen + phosphorus) * rules.ReproductionATPPerUnit;
        Fixation = ReproductionCompoundPressure.FeasibleAmmonia(design, patch, cache);
        var transport = design is MicrobeSpecies bacterium ?
            new NutrientUptake(bacterium.MembraneType.ResourceAbsorptionFactor *
                cache.GetPhysiology(bacterium).UptakeFactor, bacterium.Organelles.BacterialGeometry) :
            new NutrientUptake(1, null);
        var foraging = ForagingEstimate.For(design, rules.Foraging, resources, transport,
            Math.Max(0, nitrogen - Fixation * rules.SecondsPerDay), phosphorus);
        var maintenance = balance.TotalConsumptionStationary + balance.TotalMovement * foraging.Movement;
        Cost = PopulationDynamics.CalculateIndividualCost(design, maintenance);
        Mass = design is MicrobeSpecies cell ? cell.BiomassPerCell : design.GetPredationTargetSizeFactor();
        double tolerance = design is MicrobeSpecies microbe ?
            MicrobeEnvironmentalToleranceCalculations.CalculateTotalToleranceScore(microbe, biome) :
            MicrobeEnvironmentalToleranceCalculations.CalculateTotalToleranceScore((MulticellularSpecies)design,
                biome, cache.WorldSettings);
        if (tolerance < rules.MinimumTolerance || !(Cost > 0) || !float.IsFinite(Cost))
        {
            Failure = tolerance < rules.MinimumTolerance ? Barrier.Tolerance : Barrier.Maintenance;
            return;
        }

        double production = balance.TotalProduction;
        bool canFeed = resources.CanFeed(design, cache);
        var available = resources.Available;

        var glucose = SimulationParameters.GetCompound(Compound.Glucose);
        var atp = SimulationParameters.GetCompound(Compound.ATP);
        double catabolism = cache.GetCatabolicCapacity(design, biome, out float pumping, out double burned);

        // Imported food can fuel the same catabolic machinery when no glucose cloud exists.
        if (canFeed)
        {
            double fed = catabolism;
            if (pumping > 0)
            {
                fed += cache.GetCompoundGeneratedFrom(SimulationParameters.GetCompound(Compound.Sunlight),
                    atp, design, biome);
            }

            production = Math.Max(production, fed);
        }

        NetATP = production - maintenance;

        // The shared daily flux still caps support separately, including the cost after fixation.
        double uptake = foraging.Ammonia;
        double phosphate = foraging.Phosphate;
        Fitness = PopulationDynamics.ReproductiveRate(division, NetATP, nitrogen, uptake + Fixation, phosphorus,
            phosphate);
        if (Fitness <= 0)
        {
            Failure = NetATP <= 0 ? Barrier.Maintenance : uptake + Fixation <= 0 ? Barrier.Ammonia :
                phosphate <= 0 ? Barrier.Phosphate : Barrier.Reproduction;
            return;
        }

        double turnover = OrganicMatterFlux.Reference.Turnover;
        Nitrogen = DailyCost(Compound.Ammonia, Math.Max(0, nitrogen * turnover - Fixation * rules.SecondsPerDay));
        Phosphorus = DailyCost(Compound.Phosphates, phosphorus * turnover);
        double dailyATP = DailyCost(Compound.ATP, maintenance * rules.SecondsPerDay + division * turnover);
        double structuralCarbon = Mass * HabitatBalance.CarbonPerBiomass * turnover;
        double dailySugar = catabolism > 0 ?
            (dailyATP * glucose.Physical.ToAttomoles(burned) / atp.Physical.ToAttomoles(catabolism) +
                structuralCarbon / 6) / (1 - ResourceSupply.ExudationFraction) : 0;
        double lightATP = 0;
        foreach (var process in cache.GetActiveProcessList(design))
        {
            var route = Route.Read(process, design, biome, cache);
            if (route.Rate <= 0 || !available.Contains(route.Source) || (!route.Direct && catabolism <= 0))
                continue;

            // A working pump contributes to NetATP, but supplies no carbon for new biomass.
            if (route.Direct && route.Source == Compound.Sunlight && route.Donor == Compound.Invalid)
            {
                lightATP += route.Rate;
                continue;
            }

            Routes.Add(route with { Need = route.Need * (route.Direct ? dailyATP : dailySugar) });
        }

        // Follow the same productive routes that compete for the daily flux. Imported food,
        // prey and finite deposits are still awarded separately by the community.
        if (Routes.Count > 0 && design is MicrobeSpecies { IsBacteria: true } carrier)
        {
            double capacity = cache.GetStorageCapacity(carrier, Compound.Glucose);
            double initial = carrier.Morphology.RelativeVolume <= Constants.FULL_INITIAL_GLUCOSE_SMALL_SIZE_LIMIT ?
                capacity : burned * Constants.INITIAL_COMPOUND_TIME;
            double crossings = foraging.Movement > 0 && ForagingRules.CanSwim(carrier) ?
                cache.GetSpeedForSpecies(carrier, biome) * foraging.Movement * rules.Foraging.Thrust /
                    SulfideSources.Pitch : 0;
            var cellBudget = new LocalMetabolism.Cell(burned, burned > 0 ? catabolism / burned : 0, lightATP,
                maintenance, initial, capacity, cache.GetStorageCapacity(carrier, Compound.ATP), Fitness, crossings);
            var result = LocalMetabolism.Estimate(Routes, resources, transport, carrier, cache, cellBudget,
                rules.SecondsPerDay);
            Exposure = result;
            Fitness *= result.Powered;
            if (Fitness <= 0)
            {
                Failure = Barrier.Maintenance;
                return;
            }
        }

        if (lightATP > 0 && Routes.Count == 0)
            missingSource = Barrier.Carbon;

        bool canUseGlucose = available.Contains(Compound.Glucose) && catabolism > 0;

        if (Routes.Count == 0 && !canFeed && !canUseGlucose)
        {
            Fitness = 0;
            Failure = missingSource;
        }
    }

    public enum Barrier
    {
        None,
        Tolerance,
        Maintenance,
        Ammonia,
        Phosphate,
        Reproduction,
        NoSource,
        Carbon,
    }

    public Barrier Failure { get; }
    public Species Identity { get; }
    public Species Design { get; }
    public double Mass { get; }
    public float Cost { get; }
    public double Fitness { get; }
    public double NetATP { get; }
    public LocalMetabolism.Result? Exposure { get; }
    public double Fixation { get; }
    public double Nitrogen { get; }
    public double Phosphorus { get; }
    public double Opening { get; set; }
    public double Primary { get; set; }
    public double Food { get; set; }
    public double Killed { get; set; }
    public double ExposedPopulation { get; set; }
    public double NitrogenLimit { get; set; }
    public double PhosphorusLimit { get; set; }
    public double NutrientLimit => Math.Min(NitrogenLimit, PhosphorusLimit);
    public double Capacity => Math.Min(NutrientLimit, Primary + Food);
    public double UsedFraction => Primary + Food > 0 ? Capacity / (Primary + Food) : 0;

    // These checks depend on design and patch alone. Trials can change the clade's density,
    // exposure and opponents, so attack strength and handling must still be evaluated each time.
    public bool? CanForage { get; set; }
    public bool? CanHunt { get; set; }

    public Barrier GetSupportBarrier()
    {
        if (Failure != Barrier.None)
            return Failure;

        // An opening food source may still yield no share in the final allocation.
        if (Primary + Food <= 0)
            return missingSource;

        if (NitrogenLimit <= 0)
            return Barrier.Ammonia;

        return PhosphorusLimit <= 0 ? Barrier.Phosphate : Barrier.None;
    }

    public bool Uses(Compound compound)
    {
        return Fitness > 0 && compound switch
        {
            Compound.Ammonia => Nitrogen > 0,
            Compound.Phosphates => Phosphorus > 0,
            _ => Routes.Any(r => r.Source == compound || r.Donor == compound),
        };
    }

    // Multiple processes using one input divide one clade's share in proportion to their local activity.
    public double Fraction(Route route, Compound compound)
    {
        double total = 0;
        foreach (var other in Routes)
        {
            if (other.Source == compound || other.Donor == compound)
                total += other.Rate;
        }

        return total > 0 ? route.Rate / total : 0;
    }

    private static double DailyCost(Compound compound, double amount)
    {
        return SimulationParameters.GetCompound(compound).Physical.ToAttomoles(amount) / AttomolesPerPicomole;
    }

    // A primary route produces glucose or ATP. The clade ledger measures one molecular donor
    // per route. InputRate is potential demand in bag units/s for stores or amol/s for ambient inputs.
    internal readonly record struct Route(Compound Source, Compound Donor, double Need, double Rate,
        double InputRate = 0, bool Direct = false)
    {
        public static Route Read(TweakedProcess process, Species design, BiomeConditions biome, SimulationCache cache)
        {
            var data = process.Process;
            var glucose = SimulationParameters.GetCompound(Compound.Glucose);
            var product = data.Outputs.ContainsKey(glucose) ? glucose : SimulationParameters.GetCompound(Compound.ATP);
            if (!data.Outputs.TryGetValue(product, out float output) || data.Inputs.ContainsKey(glucose))
                return default;

            float modifier = cache.GetEnvironmentalTolerances(design, biome).ProcessSpeedModifier;
            double speed = cache.GetProcessMaximumSpeed(process, modifier, biome,
                cache.GetSelfSupplyLimits(design, biome)).CurrentSpeed;
            speed *= SimulationParameters.Instance.ProcessModifiers.Environment.PatchProductionFactor(data, biome);
            if (speed <= 0)
                return default;

            Compound donor = Compound.Invalid;
            double ratio = 0;
            double inputRate = 0;
            if (data.Stoichiometry is { } reaction)
            {
                foreach (var (input, coefficient) in reaction.Inputs)
                {
                    if (!HabitatResources.Compounds.Contains(input))
                        continue;

                    if (donor != Compound.Invalid)
                        throw new InvalidOperationException("Multiple water donors in " + data.InternalName);

                    donor = input;
                    ratio = coefficient / reaction.Outputs[product.ID];
                    double scale = SimulationParameters.GetCompound(input).Physical.AttomolesPerUnit ?? 1;
                    inputRate = speed * reaction.TurnoverAttomolesPerSecond * coefficient / scale;
                }
            }

            var source = donor;
            foreach (var input in data.Inputs.Keys)
            {
                if (input.Physical.Quantity is CompoundQuantity.LightIntensity or CompoundQuantity.HeatCredit
                    or CompoundQuantity.RadiationExposure)
                {
                    source = input.ID;
                    break;
                }
            }

            return new Route(source, donor, ratio, speed * output, inputRate, product.ID == Compound.ATP);
        }
    }

    /// <summary>
    ///   Editor-only snapshot of the final allocation. Each limit is in cells/µL before losses and player
    ///   adjustments. Funded energy alone cannot recover the energy limit when a nutrient bound first.
    /// </summary>
    internal sealed record Forecast(double Energy, double Ammonia, double Phosphate, double Capacity,
        double Killed, double Fitness, Barrier Failure, bool EnergyLimited, bool AmmoniaLimited, bool PhosphateLimited);
}
