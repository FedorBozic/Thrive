namespace AutoEvo;

using System;
using System.Collections.Generic;
using System.Linq;
using Systems;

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
        Cost = PopulationDynamics.CalculateIndividualCost(design, biome, cache);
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

        double maintenance = balance.TotalConsumptionStationary + balance.TotalMovement *
            design.Behaviour.Activity / Constants.MAX_SPECIES_ACTIVITY;
        double production = balance.TotalProduction;
        bool canFeed = resources.CanFeed(design, cache);
        var available = resources.Available;

        // Imported food can fuel the same catabolic machinery when no glucose cloud exists.
        if (canFeed)
        {
            double fed = cache.GetCatabolicCapacity(design, biome, out float pumping);
            if (pumping > 0)
            {
                fed += cache.GetCompoundGeneratedFrom(SimulationParameters.GetCompound(Compound.Sunlight),
                    SimulationParameters.GetCompound(Compound.ATP), design, biome);
            }

            production = Math.Max(production, fed);
        }

        NetATP = production - maintenance;
        var costs = cache.GetTotalReproductionCost(design);
        double nitrogen = costs[Compound.Ammonia];
        double phosphorus = costs[Compound.Phosphates];
        double division = (nitrogen + phosphorus) * rules.ReproductionATPPerUnit;
        Fixation = ReproductionCompoundPressure.FeasibleAmmonia(design, patch, cache);

        // Fully capture the available background. No extra transporter wait on a present
        // nutrient. The shared daily flux still caps support, including the cost after fixation.
        double uptake = MarineChemistry.Stock(patch, Compound.Ammonia) > 0 ? double.PositiveInfinity : 0;
        double phosphate = MarineChemistry.Stock(patch, Compound.Phosphates) > 0 ? double.PositiveInfinity : 0;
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
        var glucose = SimulationParameters.GetCompound(Compound.Glucose);
        var atp = SimulationParameters.GetCompound(Compound.ATP);
        var processes = cache.GetActiveProcessList(design);
        double modifier = cache.GetEnvironmentalTolerances(design, biome).ProcessSpeedModifier;
        double catabolicATP = 0;
        double burned = 0;
        foreach (var process in processes)
        {
            var data = process.Process;
            if (!data.Inputs.TryGetValue(glucose, out float input) || !data.Outputs.TryGetValue(atp, out float output))
                continue;

            double speed = modifier * process.Rate *
                ProcessSystem.CalculateEnvironmentalSpeedFactor(data, biome, CompoundAmountType.Average);
            burned += glucose.Physical.ToAttomoles(input * speed);
            catabolicATP += atp.Physical.ToAttomoles(output * speed);
        }

        bool canUseGlucose = available.Contains(Compound.Glucose) && catabolicATP > 0;

        bool lightPumping = false;
        var limits = cache.GetSelfSupplyLimits(design, biome);
        foreach (var process in processes)
        {
            var data = process.Process;
            var reaction = data.Stoichiometry;
            bool fixes = data.Outputs.ContainsKey(glucose);
            bool direct = data.Outputs.ContainsKey(atp) && !data.Inputs.ContainsKey(glucose);
            if ((!fixes || catabolicATP <= 0) && !direct)
                continue;

            double speed = cache.GetProcessMaximumSpeed(process, (float)modifier, biome, limits).CurrentSpeed;
            if (data.ModifierLinks.DissolvedIron)
                speed *= SimulationParameters.Instance.ProcessModifiers.Environment.PatchProductionFactor(data, biome);

            if (speed <= 0)
                continue;

            Compound donor = Compound.Invalid;
            double need = 0;
            if (reaction != null)
            {
                foreach (var (input, coefficient) in reaction.Inputs)
                {
                    if (input is not (Compound.Hydrogen or Compound.Hydrogensulfide or Compound.Iron))
                        continue;

                    donor = input;
                    double product = fixes ?
                        (dailyATP * burned / catabolicATP + structuralCarbon / 6) /
                        (1 - ResourceSupply.ExudationFraction) : dailyATP;
                    need = product * coefficient / reaction.Outputs[fixes ? Compound.Glucose : Compound.ATP];
                }
            }

            var source = donor;
            if (data.Inputs.ContainsKey(SimulationParameters.GetCompound(Compound.Sunlight)))
            {
                // A working pump contributes to NetATP, but supplies no carbon for new biomass.
                if (!fixes)
                {
                    lightPumping = true;
                    continue;
                }

                source = Compound.Sunlight;
            }
            else if (data.Inputs.ContainsKey(SimulationParameters.GetCompound(Compound.Temperature)))
            {
                source = Compound.Temperature;
            }
            else if (data.Inputs.ContainsKey(SimulationParameters.GetCompound(Compound.Radiation)))
            {
                source = Compound.Radiation;
            }

            if (!available.Contains(source) || source == Compound.Invalid)
                continue;

            double rate = speed * data.Outputs[fixes ? glucose : atp];
            Routes.Add(new Route(source, donor, need, rate));
        }

        if (lightPumping && Routes.Count == 0)
            missingSource = Barrier.Carbon;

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

    internal readonly record struct Route(Compound Source, Compound Donor, double Need, double Rate);

    /// <summary>
    ///   Editor-only snapshot of the final allocation. Each limit is in cells/µL before losses and player
    ///   adjustments. Funded energy alone cannot recover the energy limit when a nutrient bound first.
    /// </summary>
    internal sealed record Forecast(double Energy, double Ammonia, double Phosphate, double Capacity,
        double Killed, double Fitness, Barrier Failure, bool EnergyLimited, bool AmmoniaLimited, bool PhosphateLimited);
}
