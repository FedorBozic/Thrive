namespace AutoEvo;

using System;
using System.Collections.Generic;

/// <summary>
///   Expected movement and uptake in bag units per second. Relocation to fresh
///   water also helps with other solutes, but only the target gets plume guidance.
/// </summary>
internal readonly record struct ForagingEstimate(float Movement, double Ammonia, double Phosphate, double Relocation)
{
    public static ForagingEstimate For(Species design, ForagingRules rules, PatchResources resources,
        NutrientUptake transport, double nitrogen, double phosphorus)
    {
        float normal = design.Behaviour.Activity / Constants.MAX_SPECIES_ACTIVITY;
        var water = resources.Water;
        if (design is not MicrobeSpecies { IsBacteria: true } cell)
        {
            return new ForagingEstimate(normal, transport.Rate(Compound.Ammonia, water[Compound.Ammonia].Mean),
                transport.Rate(Compound.Phosphates, water[Compound.Phosphates].Mean), 0);
        }

        var pressure = resources.ForagingPressure;
        var n = water[Compound.Ammonia].Sample(Compound.Ammonia, transport,
            LocalDraw(Compound.Ammonia, nitrogen), rules, pressure.Ammonia, pressure.Groups);
        var p = water[Compound.Phosphates].Sample(Compound.Phosphates, transport,
            LocalDraw(Compound.Phosphates, phosphorus), rules, pressure.Phosphate, pressure.Groups);

        var strategy = ForagingRules.Effective(cell, cell.Foraging);
        float pursuit = normal * (float)PredationEffectivenessPressure.HuntingEffort(cell);
        if (strategy == ForagingStrategy.Drift)
            return new ForagingEstimate(pursuit, n.Passive, p.Passive, 0);

        var target = Chemoreception.Target(cell.Organelles.Organelles);
        bool senseN = target == Compound.Ammonia && nitrogen > 0;
        bool senseP = target == Compound.Phosphates && phosphorus > 0;
        var sensed = senseN ? n : senseP ? p : default;
        if (strategy == ForagingStrategy.Generalist)
        {
            double roaming = ForagingRules.CanSwim(cell) ? normal : 0;
            double guided = roaming * rules.SignalRecovery;
            double relocation = roaming * rules.SearchRecovery;
            return new ForagingEstimate(Math.Max(pursuit, normal),
                senseN ? n.Rate(guided, guided) : n.Rate(relocation, 0),
                senseP ? p.Rate(guided, guided) : p.Rate(relocation, 0), relocation);
        }

        if (strategy == ForagingStrategy.FollowSignal)
        {
            double relocation = sensed.Cue * rules.SearchRecovery;
            return new ForagingEstimate(Math.Max(pursuit, (float)(sensed.Cue * rules.SignalDuty)),
                senseN ? n.Passive + n.SignalGain * rules.SignalRecovery : n.Rate(relocation, 0),
                senseP ? p.Passive + p.SignalGain * rules.SignalRecovery : p.Rate(relocation, 0), relocation);
        }

        double search = Math.Max(nitrogen > 0 ? n.Shortage : 0, phosphorus > 0 ? p.Shortage : 0);
        double early = strategy == ForagingStrategy.Hybrid ? Math.Min(sensed.Early, 1 - search) : 0;
        double movement = search * rules.SearchDuty + early * rules.EarlyDuty;
        double incidental = (search + early) * rules.SearchRecovery;
        double directed = search * rules.SignalRecovery + early * rules.EarlyRecovery;
        return new ForagingEstimate(Math.Max(pursuit, (float)movement),
            senseN ? n.Rate(directed, directed, rules.SignalRecovery) :
                n.Rate(incidental, 0, nitrogen > 0 ? rules.SearchRecovery : 0),
            senseP ? p.Rate(directed, directed, rules.SignalRecovery) :
                p.Rate(incidental, 0, phosphorus > 0 ? rules.SearchRecovery : 0), incidental);
    }

    // Conditioning on the focal cell adds one cell in its live sample to the expected
    // number of neighbours. It does not add a cell to the census or withdraw any stock.
    public static double LocalDraw(Compound compound, double units)
    {
        return SimulationParameters.GetCompound(compound).Physical.ToAttomoles(units) /
            (CladeBudget.AttomolesPerPicomole * SulfideSources.Volume);
    }

    /// <summary>
    ///   Community division demand in pmol per µL, measured once for all candidates.
    /// </summary>
    internal readonly record struct Pressure(double Ammonia, double Phosphate, double Groups)
    {
        // Probability of at least one group in the same volume under the spawner's Poisson model.
        public double OccupiedFraction => -double.ExpM1(-Groups);

        public static Pressure Measure(Dictionary<Species, double> neighbours, SimulationCache cache)
        {
            double nitrogen = 0;
            double phosphate = 0;
            double groups = 0;
            foreach (var (resident, density) in neighbours)
            {
                var design = cache.ResolveSpecies(resident);
                if (density <= 0 || design is not MicrobeSpecies and not MulticellularSpecies)
                    continue;

                var costs = cache.GetTotalReproductionCost(design);

                // A colony arrives together, but every cell draws its own division cost.
                groups += design is MicrobeSpecies microbe ?
                    MicrobeSpawner.ExpectedGroups(microbe, density, SulfideSources.Volume) :
                    density * SulfideSources.Volume;
                nitrogen += density * costs.GetValueOrDefault(Compound.Ammonia);
                phosphate += density * costs.GetValueOrDefault(Compound.Phosphates);
            }

            return new Pressure(SimulationParameters.GetCompound(Compound.Ammonia).Physical.ToAttomoles(nitrogen) /
                CladeBudget.AttomolesPerPicomole,
                SimulationParameters.GetCompound(Compound.Phosphates).Physical.ToAttomoles(phosphate) /
                CladeBudget.AttomolesPerPicomole, groups);
        }
    }
}
