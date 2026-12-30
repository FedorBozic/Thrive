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

    public PreyNutrient DietaryNitrogen;
    public PreyNutrient DietaryPhosphorus;

    private readonly Barrier missingSource = Barrier.NoSource;
    private readonly double division;
    private readonly double nitrogen;
    private readonly double phosphorus;
    private readonly double ammonia;
    private readonly double phosphate;
    private readonly double secondsPerDay;
    private readonly double dissolvedLimit;
    private readonly double particleLimit;
    private CladeBudget? trial;

    public CladeBudget(Species identity, Species design, Patch patch, SimulationCache cache, CladeRules rules,
        PatchResources resources, List<CladeBudget>? opponents = null, bool disableInjector = false)
    {
        Identity = identity;
        Design = design;
        var biome = patch.Biome;
        var balance = cache.GetEnergyBalanceForSpecies(design, biome);
        Maintenance = balance.Maintenance;
        var costs = cache.GetTotalReproductionCost(design);
        nitrogen = costs[Compound.Ammonia];
        phosphorus = costs[Compound.Phosphates];
        BodyNitrogen = DailyCost(Compound.Ammonia, nitrogen);
        BodyPhosphorus = DailyCost(Compound.Phosphates, phosphorus);
        division = (nitrogen + phosphorus) * rules.ReproductionATPPerUnit;
        secondsPerDay = rules.SecondsPerDay;
        Fixation = ReproductionCompoundPressure.FeasibleAmmonia(design, patch, cache, resources.OrganicUptake,
            resources.Hydrolysis);
        var transport = design is MicrobeSpecies bacterium ?
            new NutrientUptake(bacterium.MembraneType.ResourceAbsorptionFactor *
                cache.GetPhysiology(bacterium).UptakeFactor, bacterium.Organelles.BacterialGeometry) :
            new NutrientUptake(1, null);
        var foraging = ForagingEstimate.For(design, rules.Foraging, resources, transport,
            Math.Max(0, nitrogen - Fixation * rules.SecondsPerDay), phosphorus);
        float stationary = balance.TotalConsumptionStationary;
        float requested = balance.TotalMovement * foraging.Movement;
        var maintenance = stationary + requested;
        Movement = new PredationMovement(balance.TotalProduction - stationary, requested);
        Cost = PopulationDynamics.CalculateIndividualCost(design, maintenance, Maintenance.OrganicTransport);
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
        bool canHunt = resources.CanHuntPrey(design, cache);
        var available = resources.Available;

        var glucose = SimulationParameters.GetCompound(Compound.Glucose);
        var atp = SimulationParameters.GetCompound(Compound.ATP);
        double catabolism = cache.GetCatabolicCapacity(design, biome, out float pumping, out double burned);

        var rates = resources.OrganicUptake ?
            DissolvedOrganicPressure.ImportRates(design, patch, cache, pumping, resources.Hydrolysis) : default;
        bool canFeed = canHunt || (burned > 0 && rates.Dissolved + rates.Particles > 0);

        // Imported food can fuel the same catabolic machinery when no glucose cloud exists.
        double fed = catabolism;
        if (pumping > 0 && (canFeed || design is MicrobeSpecies { IsBacteria: true }))
        {
            fed += cache.GetCompoundGeneratedFrom(SimulationParameters.GetCompound(Compound.Sunlight),
                atp, design, biome);
        }

        if (canHunt)
        {
            production = Math.Max(production, fed);
        }
        else if (canFeed)
        {
            double glucoseRate = (rates.Dissolved + rates.Particles) * DissolvedOrganics.GlucosePerUnit;
            production = Math.Max(production, fed - catabolism + catabolism * Math.Min(1, glucoseRate / burned));
        }

        // A silent weapon still has its full construction and protein costs in a lab replay.
        Injector = disableInjector ? null : InjectorHunt.Plan(design, patch, cache, rules, opponents,
            new PredationMovement(Math.Max(production, fed) - stationary, requested), resources, catabolism,
            burned, stationary);
        if (Injector != null)
        {
            if (Injector.CanFeed)
            {
                canFeed = true;
                production = Math.Max(production, fed);
            }
            else if (fed > production && Injector.ShotsPerSecond > 0)
            {
                // A defensive kill supplies no substrate. Price its reassembly against
                // the available production alone, even when glycolytic capacity is high.
                Injector = InjectorHunt.Plan(design, patch, cache, rules, opponents,
                    new PredationMovement(production - stationary, requested), resources, catabolism, burned,
                    stationary)!;
            }

            maintenance += Injector.ATPPerSecond;
        }

        Movement = new PredationMovement(production - stationary, requested);

        // Preserve the unmet demand for ATP repair mutations. Reducing motor power to
        // break even cannot create a surplus for division, even through float rounding.
        NetATP = production - maintenance;
        float reassembly = Injector?.ATPPerSecond ?? 0;
        if (Movement.Available <= requested + (double)reassembly)
        {
            NetATP = Math.Min(NetATP, 0);
            maintenance = stationary + (float)Movement.Paid(reassembly) + reassembly;

            // An opening cell can fire without dividing. Never finance these shots from
            // the prospective catch or from the catabolic capacity of an unfed cell.
            CanFireAtMaintenance = reassembly > 0 && production <= balance.TotalProduction;
        }

        Cost = PopulationDynamics.CalculateIndividualCost(design, maintenance, Maintenance.OrganicTransport);

        // The shared daily flux still caps support separately, including the cost after fixation.
        ammonia = foraging.Ammonia + Fixation;
        phosphate = foraging.Phosphate;
        double turnover = OrganicMatterFlux.Reference.Turnover;
        double initialN = ammonia;
        double initialP = phosphate;

        // A predator with no ambient route needs a chance to bid for food. Price only the
        // missing route at replacement demand. It receives no water for that element and
        // must actually catch enough prey to divide or support a single cell.
        if ((ammonia <= 0 || phosphate <= 0) && resources.PreyRecovery != PreyNutrient.Recovery.Energy &&
            (Injector?.CanCollectNutrients == true || canHunt))
        {
            if (ammonia <= 0 && (resources.PreyRecovery & PreyNutrient.Recovery.Nitrogen) != 0)
                initialN = nitrogen * turnover / secondsPerDay;
            if (phosphate <= 0 && (resources.PreyRecovery & PreyNutrient.Recovery.Phosphorus) != 0)
                initialP = phosphorus * turnover / secondsPerDay;
        }

        Fitness = PopulationDynamics.ReproductiveRate(division, NetATP, nitrogen, initialN, phosphorus, initialP);
        if (Fitness <= 0)
        {
            Failure = NetATP <= 0 ? Barrier.Maintenance : ammonia <= 0 ? Barrier.Ammonia :
                phosphate <= 0 ? Barrier.Phosphate : Barrier.Reproduction;
            return;
        }

        Nitrogen = DailyCost(Compound.Ammonia, Math.Max(0, nitrogen * turnover - Fixation * rules.SecondsPerDay));
        Phosphorus = DailyCost(Compound.Phosphates, phosphorus * turnover);
        if (design is MicrobeSpecies { IsBacteria: true } consumer && burned > 0)
        {
            var food = LocalMetabolism.Food(burned, catabolism, maintenance, division, Mass, secondsPerDay);
            if (food.GlucosePerDay > 0)
            {
                // Glucose can turn over throughout the day. Only the unprocessed portion
                // needs to fit in the common reserve, including any glycogen granules.
                double capacity = cache.GetStorageCapacity(consumer, Compound.Glucose);
                GlucosePerDay = food.GlucosePerDay;
                CloudThroughput = ResourceSupply.EnergyPerCatabolicCapacity * catabolism / Cost;
                CarbonThroughput = Math.Min(food.Throughput, (capacity + burned * secondsPerDay) / GlucosePerDay);
                dissolvedLimit = rates.Dissolved * secondsPerDay;
                particleLimit = rates.Particles * secondsPerDay / ParticulateOrganicPressure.PrivateFraction;
            }
        }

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
            double capacity = cache.GetStorageCapacity(carrier, Compound.Glucose, out float glycogen);
            double basal = capacity - glycogen;
            double initial = carrier.Morphology.RelativeVolume <= Constants.FULL_INITIAL_GLUCOSE_SMALL_SIZE_LIMIT ?
                basal : Math.Min(basal, burned * Constants.INITIAL_COMPOUND_TIME);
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
    public CellularMaintenance Maintenance { get; }
    public double Fitness { get; }
    public double NetATP { get; }
    public PredationMovement Movement { get; }
    public float MotorPower => Movement.Power(Injector?.ATPPerSecond ?? 0);
    public bool CanFireAtMaintenance { get; }
    public LocalMetabolism.Result? Exposure { get; }
    public double Fixation { get; }
    public double BodyNitrogen { get; }
    public double BodyPhosphorus { get; }
    public double NitrogenUnits => nitrogen;
    public double PhosphorusUnits => phosphorus;
    public double Nitrogen { get; }
    public double Phosphorus { get; }
    public double WaterNitrogenLimit { get; private set; }
    public double WaterPhosphorusLimit { get; private set; }
    public double PreyNitrogen => DietaryNitrogen.Used(Nitrogen, Capacity, UsedFraction);
    public double PreyPhosphorus => DietaryPhosphorus.Used(Phosphorus, Capacity, UsedFraction);
    public double Opening { get; set; }
    public double Primary { get; set; }
    public double Food { get; set; }
    public double GlucosePerDay { get; }
    public double CarbonThroughput { get; }
    public double CloudThroughput { get; }
    public double ImportedLoad { get; set; }
    public InjectorHunt? Injector { get; }
    public double Meals { get; set; }
    public double PreySupport { get; set; }
    public double InjectorKills { get; set; }
    public double Unrecovered { get; set; }
    public double Killed { get; set; }
    public double ExposedPopulation { get; set; }
    public double NitrogenLimit { get; private set; }
    public double PhosphorusLimit { get; private set; }
    public double NutrientLimit => Math.Min(NitrogenLimit, PhosphorusLimit);
    public double Capacity => Math.Min(NutrientLimit, Primary + Food);
    public double UsedFraction => Primary + Food > 0 ? Capacity / (Primary + Food) : 0;
    public double Survivors => Math.Max(0, Capacity - Killed);

    // The water competition weight stays fixed. Only realised dietary inputs can shorten
    // the final division waits. Share these across at least the opening hunter population.
    public double FedFitness
    {
        get
        {
            if (Fitness <= 0 || (PreyNitrogen <= 0 && PreyPhosphorus <= 0))
                return ammonia > 0 && phosphate > 0 ? Fitness : 0;

            double interval = secondsPerDay * Math.Max(Opening, Capacity);
            double intakeN = PreyNitrogen / BodyNitrogen * nitrogen / interval;
            double intakeP = PreyPhosphorus / BodyPhosphorus * phosphorus / interval;
            return PopulationDynamics.ReproductiveRate(division, NetATP, nitrogen, ammonia + intakeN,
                phosphorus, phosphate + intakeP) * (Exposure?.Powered ?? 1);
        }
    }

    // The share of a cohort supported by hunting and the fraction surviving attacks
    // affect design selection only. Never apply either again to the resource weights.
    public double SelectionRate => Capacity > 0 ?
        FedFitness * (Survivors / Capacity) * (1 + PreySupport * UsedFraction / Math.Max(Opening, Capacity)) :
        FedFitness;

    // These checks depend on design and patch alone. Trials can change the clade's density,
    // exposure and opponents, so attack strength and handling must still be evaluated each time.
    public bool? CanForage { get; set; }
    public bool? CanHunt { get; set; }

    public double OrganicNeed(ResourceSupply supply)
    {
        double captured = supply.Organic is ParticulateOrganicPressure ? ParticulateOrganicPressure.PrivateFraction : 1;
        return GlucosePerDay / (captured * DissolvedOrganics.GlucosePerUnit);
    }

    public double OrganicLimit(ResourceSupply supply)
    {
        double transport = supply.Organic is ParticulateOrganicPressure ? particleLimit : dissolvedLimit;
        return Math.Min(transport, CarbonThroughput * OrganicNeed(supply));
    }

    public void BeginDiet(double nitrogenLimit, double phosphorusLimit)
    {
        DietaryNitrogen = default;
        DietaryPhosphorus = default;
        NitrogenLimit = WaterNitrogenLimit = nitrogenLimit;
        PhosphorusLimit = WaterPhosphorusLimit = phosphorusLimit;
    }

    public void ApplyDiet()
    {
        NitrogenLimit = DietaryNitrogen.Limit(WaterNitrogenLimit, Nitrogen, Primary + Food);
        PhosphorusLimit = DietaryPhosphorus.Limit(WaterPhosphorusLimit, Phosphorus, Primary + Food);
    }

    // Only the candidate's membership and diet collections are written during previews.
    // Give each resident private scalar totals while sharing its immutable design budget.
    public CladeBudget TrialCopy()
    {
        trial ??= (CladeBudget)MemberwiseClone();
        trial.Opening = Opening;
        return trial;
    }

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
            Compound.Ammonia => Nitrogen > 0 && ammonia > 0,
            Compound.Phosphates => Phosphorus > 0 && phosphate > 0,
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
        double Killed, double Fitness, Barrier Failure, bool EnergyLimited, bool AmmoniaLimited, bool PhosphateLimited,
        CellularMaintenance Maintenance);
}
