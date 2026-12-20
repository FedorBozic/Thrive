namespace AutoEvo;

using System;
using System.Collections.Generic;

/// <summary>
///   Scores the local cohorts competing for one food source. Reuse within one simulation or migration step.
/// </summary>
internal sealed class ResourceCompetition
{
    private readonly List<Miche> path = new();
    private readonly List<(Species Species, long Count, double LogScore, float Attack)> scores = new();
    private readonly List<Miche> leaves = new();
    private readonly List<Claim> runoff = new();
    private readonly List<Claim> direct = new();

    private readonly Dictionary<Compound, double> pools = new();

    private readonly Dictionary<Species, double> accessiblePrey = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Species, int> preyLeaves = new(ReferenceEqualityComparer.Instance);

    private double photoBudget;
    private double respiratoryShare;
    private Dictionary<Species, Species>? donors;
    private Species? trial;
    private double trialScale;

    // Each isolated calibration can vary handling, yield and avoidance independently.
    public double YieldPerBiomass { get; init; } = ResourceSupply.EnergyPerBiomass;
    public bool LinearHandling { get; init; }
    public bool UnrestrictedMinerals { get; init; }
    public bool IncludeAvoidanceInForaging { get; init; }

    public Dictionary<Species, long> Kills { get; } = new(ReferenceEqualityComparer.Instance);
    public List<int> SourceIndices { get; } = new();
    public List<ResourceSupply> Supplies { get; } = new();

    public Dictionary<Species, long> Opening { get; } = new(ReferenceEqualityComparer.Instance);
    public Dictionary<Species, double> FoundingDensities { get; } = new(ReferenceEqualityComparer.Instance);
    public List<Claim> Claims { get; } = new();

    // During ecological relaxation only, feed back the provisional support from the previous pass.
    internal HabitatSupport? ProvisionalSupport { get; set; }

    /// <summary>
    ///   Saturated consumers leave their excess for the remaining competitors. At the final
    ///   price each award is the lesser of its uptake limit and its weight times that price.
    /// </summary>
    public static void Distribute(List<Claim> claims, double available, double total)
    {
        claims.Sort(static (a, b) => (a.Limit / a.Weight).CompareTo(b.Limit / b.Weight));
        for (int i = 0; i < claims.Count; ++i)
        {
            var claim = claims[i];
            double share = total > 0 ? available * (claim.Weight / total) : 0;
            if (share > claim.Limit)
            {
                claims[i] = claim with { Energy = (float)claim.Limit };
                available = Math.Max(0, available - claim.Limit);
                total -= claim.Weight;
                continue;
            }

            // All remaining claims can accept their weighted share.
            for (int j = i; j < claims.Count; ++j)
            {
                var other = claims[j];
                double amount = total > 0 ? available * (other.Weight / total) : 0;
                claims[j] = other with { Energy = (float)Math.Min(other.Limit, amount) };
            }

            break;
        }
    }

    // Return photons unused by iron-limited pathways to the common pool. A mixed lineage
    // can still use its independent photosystems up to their original processing limit.
    public static void LimitIron(List<Claim> claims, double light, double weight, double budget)
    {
        double demand = 0;
        foreach (var claim in claims)
            demand += claim.IronEnergy;

        if (demand <= budget)
            return;

        double fraction = budget / demand;
        for (int i = 0; i < claims.Count; ++i)
        {
            var claim = claims[i];
            if (claim.IronFraction <= 0)
                continue;

            double cap = claim.IronEnergy * fraction;
            claims[i] = claim with
            {
                IronLimit = cap,
                Limit = claim.Limit * (1 - claim.IronFraction) + cap,
            };
        }

        Distribute(claims, light, weight);
    }

    public void SetFoundingDensity(Species species, double density)
    {
        FoundingDensities[species] = density;
        Opening[species] = PopulationDynamics.RepresentativeSample(density);
    }

    // Use the same physical units for every consumer in an establishment contest. Otherwise
    // changing just a rival's resolution can change the amount it processes or leaves for others.
    public double FeedingDensity(Species species, long count, Patch patch)
    {
        if (FoundingDensities.Count == 0)
            return count;

        if (FoundingDensities.TryGetValue(species, out double density))
            return density;

        return count * patch.DensityPerMember(donors?.GetValueOrDefault(species) ?? species);
    }

    public void Prepare(List<Miche> sources, Patch patch, SimulationCache cache,
        Dictionary<Species, Species>? parents = null, Species? candidate = null, double scale = 1)
    {
        donors = parents;
        trial = candidate;
        trialScale = scale;
        pools.Clear();
        Supplies.Clear();
        SourceIndices.Clear();
        preyLeaves.Clear();
        accessiblePrey.Clear();
        Kills.Clear();
        for (int i = 0; i < sources.Count; ++i)
        {
            var pressure = sources[i].Pressure;
            if (pressure is PredationEffectivenessPressure target)
            {
                var prey = cache.ResolveSpecies(target.Prey);
                if (preyLeaves.TryAdd(prey, i))
                    Add(i, PreySupply(prey, Opening.GetValueOrDefault(prey)));
            }
            else
            {
                Add(i, ResourceSupply.Read(pressure, patch, cache));
            }
        }

        // Founders share their parent's path through the tree, but have their own defences,
        // biomass and opening population. Never charge the same cells to two prey budgets.
        if (parents != null)
        {
            foreach (var (child, parent) in parents)
            {
                if (preyLeaves.TryGetValue(parent, out int index) && Opening.TryGetValue(child, out long count) &&
                    preyLeaves.TryAdd(child, index))
                {
                    Add(index, PreySupply(child, count));
                }
            }
        }

        // Resolve competing claims before visiting either leaf. A migration prediction also needs
        // the residents' demand on the other route, even if the migrant cannot use that route.
        photoBudget = MarineChemistry.Stock(patch, Compound.Iron) * ResourceSupply.MobileFraction *
            ResourceSupply.LightEnergyPerIron;
        respiratoryShare = 1;
        if (photoBudget > 0 && pools.ContainsKey(Compound.Sunlight) && pools.ContainsKey(Compound.Iron))
            ShareIron(sources, patch, cache);

        ResourceSupply PreySupply(Species prey, long sample)
        {
            // A minimum computational sample cannot create edible biomass.
            double density = FeedingDensity(prey, sample, patch);
            if (density < sample)
                sample = (long)density;

            return ResourceSupply.FromPrey(prey, sample, YieldPerBiomass);
        }

        void Add(int index, ResourceSupply supply)
        {
            SourceIndices.Add(index);
            Supplies.Add(supply);
            if (supply.Compound != Compound.Invalid)
            {
                // Supply and uptake limits are net. Saturation depends on gross substrate concentration.
                pools[supply.Compound] = pools.GetValueOrDefault(supply.Compound) + supply.Available / supply.Retained;
            }
        }
    }

    /// <summary>
    ///   Fills Claims and returns their total weight. Scaling by the best per capita score keeps the
    ///   weights finite even when pressures use very different units. The scale cancels in each share.
    /// </summary>
    public double Score(Miche leaf, ResourceSupply supply, Patch patch, SimulationCache cache, bool strict,
        Species? required = null, Species? onlyConsumer = null)
    {
        path.Clear();
        leaf.BackTraversal(path);
        scores.Clear();
        Claims.Clear();

        if (supply.Available <= 0)
            return 0;

        double pool = pools.GetValueOrDefault(supply.Compound);
        double best = double.NegativeInfinity;
        foreach (var (species, count) in Opening)
        {
            if (count <= 0 || species is not MicrobeSpecies and not MulticellularSpecies)
                continue;

            if (onlyConsumer != null && species != onlyConsumer)
                continue;

            double score = LogPerformance(species, patch, cache, supply.Prey, out float attack);
            double capture = supply.CaptureFactor(species, cache, pool);
            if (capture != 1)
                score += Math.Log(capture);

            // Competition is proportional to standing density. Apply the concentration conversion
            // outside the strict fitness exponent so strict competition doesn't square abundance.
            var donor = donors?.GetValueOrDefault(species) ?? species;
            double scale = FoundingDensities.TryGetValue(species, out var density) ? density / count :
                ReferenceEquals(species, trial) ? trialScale : patch.DensityPerMember(donor);
            if (scale != 1)
                score += Math.Log(scale) / (strict ? 2 : 1);

            if (!double.IsFinite(score))
            {
                // Migration checks the proposed cohort first and can skip unrelated sources.
                if (species == required)
                    return 0;

                continue;
            }

            scores.Add((species, count, score, attack));
            best = Math.Max(best, score);
        }

        double total = 0;
        double demand = 0;
        foreach (var (species, count, score, attack) in scores)
        {
            // Strict competition magnifies biological differences without squaring the population.
            double performance = Math.Exp((score - best) * (strict ? 2 : 1));
            double weight = count * performance;

            // Subdividing a wild family cannot multiply its uptake by creating additional samples.
            double consumers = FeedingDensity(species, count, patch);
            double ironFraction = 0;
            double uptake = supply.IsPrey ?
                consumers * supply.HuntingLimit(cache.GetBaseHexSizeForSpecies(species),
                    AccessiblePrey(species, patch, cache), attack, LinearHandling) :
                consumers * supply.Uptake(species, patch, cache, pool, out ironFraction);

            // Apply the last committed assessment equally in trials, migration and resident competition.
            if (species is MicrobeSpecies && (supply.Compound != Compound.Invalid || supply.Organic != null))
                uptake *= (ProvisionalSupport ?? patch.CurrentSnapshot.Support).Throughput(supply, ref ironFraction);

            // A time budget costs independent production even when the patch runs out of prey.
            // Endosymbiosis has its own host budget and is independent of foraging.
            if (supply.Prey is { } target)
            {
                uptake *= PredationEffectivenessPressure.HandlingFactor(species, target, patch, cache);
            }
            else if (supply.Compound != Compound.Invalid || supply.Organic != null)
            {
                uptake *= 1 - 0.65 * PredationEffectivenessPressure.HuntingEffort(species);
            }

            if (!double.IsFinite(uptake) || uptake <= 0 || weight <= 0)
                continue;

            double limit = supply.IsPrey ? uptake * YieldPerBiomass : uptake;
            bool runoffOnly = !UnrestrictedMinerals && supply.RunoffOnly(species, patch, cache);
            Claims.Add(new Claim(species, performance, weight, limit, RunoffOnly: runoffOnly,
                IronFraction: ironFraction));
            total += weight;
            demand += uptake;
        }

        double available = supply.Available;
        if (supply.Prey is { } prey && available > 0)
        {
            // Hunters increasingly encounter the same exposed prey. Pool their effort before
            // rounding to whole deaths, then share only the energy of that single catch.
            // Even a rounded-up catch must fit within the hunters' combined handling limits.
            double expected = supply.Exposed * (demand / (supply.ExposedBiomass + demand));
            long killed = (long)Math.Min(Math.Floor(expected + 0.5), demand / supply.PreyBiomass);
            Kills.Add(prey, killed);
            available = killed * supply.EnergyPerKill;
        }

        if (supply.Compound == Compound.Iron && supply.Chunk == null)
            available *= respiratoryShare;

        Distribute(Claims, available, total);
        if (supply.Compound == Compound.Sunlight)
            LimitIron(Claims, available, total, photoBudget);

        if (supply.Chunk != null && !UnrestrictedMinerals)
            LimitRunoff(available);

        return total;
    }

    /// <summary>
    ///   Tests a proposed cohort against the unmodified destination population. Each migration plans
    ///   independently. Actual arrivals will compete together in the following population step.
    /// </summary>
    public bool CanEstablish(Species migrant, long count, Patch target, Miche tree, SimulationCache cache, bool strict,
        double scale = 1)
    {
        return SupportedMigrants(migrant, count, target, tree, cache, strict, scale: scale) == count &&
            count >= Constants.AUTO_EVO_MINIMUM_VIABLE_POPULATION;
    }

    /// <summary>
    ///   A large dispersal pulse can overshoot a small food supply. Recheck the smaller cohort
    ///   against residents because it can lose some of the share won by the original group.
    /// </summary>
    internal long SizeMigration(Species migrant, long proposed, Patch target, Miche tree, SimulationCache cache,
        bool strict, out long supported, double scale = 1)
    {
        supported = SupportedMigrants(migrant, proposed, target, tree, cache, strict, scale: scale);
        if (supported < Constants.AUTO_EVO_MINIMUM_VIABLE_POPULATION)
            return 0;

        if (supported == proposed || CanEstablish(migrant, supported, target, tree, cache, strict, scale))
            return supported;

        const int minimum = Constants.AUTO_EVO_MINIMUM_VIABLE_POPULATION;
        return supported > minimum && CanEstablish(migrant, minimum, target, tree, cache, strict, scale) ? minimum : 0;
    }

    /// <summary>
    ///   Screen the extra hunter trial against the actual residents. The candidate has
    ///   to cover a quarter of its parent's density on its target alone. Other prey still draw
    ///   handling time. This dry run never settles a catch or edits the patch.
    /// </summary>
    internal double HuntingReturn(Species parent, Species hunter, Species target, Patch patch,
        List<Miche> preyLeavesToTest, SimulationCache cache, bool strict)
    {
        double founders = patch.GetSpeciesDensity(parent) / 4;
        if (founders <= 0)
            return 0;

        PrepareSplit(patch, parent, hunter, founders);
        Prepare(preyLeavesToTest, patch, cache);
        for (int i = 0; i < Supplies.Count; ++i)
        {
            if (Supplies[i].Prey != target)
                continue;

            Score(preyLeavesToTest[SourceIndices[i]], Supplies[i], patch, cache, strict, required: hunter);
            foreach (var claim in Claims)
            {
                if (claim.Species != hunter)
                    continue;

                float cost = MichePopulation.CalculateIndividualCost(hunter, patch.Biome, cache);
                return cost > 0 ? claim.Energy / (founders * cost) : 0;
            }

            break;
        }

        return 0;
    }

    /// <summary>
    ///   Collection scores alone cannot limit the amount dissolved from a mineral when every
    ///   consumer is too small to ingest it. Cap their combined share and release any surplus
    ///   to whole-chunk consumers, still respecting each individual's processing limit.
    /// </summary>
    internal void LimitRunoff(double available)
    {
        double budget = available * Constants.AUTO_EVO_CHUNK_LEAK_MULTIPLIER;
        double requested = 0;
        foreach (var claim in Claims)
        {
            if (claim.RunoffOnly)
                requested += claim.Energy;
        }

        if (requested <= budget)
            return;

        runoff.Clear();
        direct.Clear();
        double runoffWeight = 0;
        double directWeight = 0;
        foreach (var claim in Claims)
        {
            if (claim.RunoffOnly)
            {
                runoff.Add(claim);
                runoffWeight += claim.Weight;
            }
            else
            {
                direct.Add(claim);
                directWeight += claim.Weight;
            }
        }

        Distribute(runoff, budget, runoffWeight);
        Distribute(direct, available - budget, directWeight);
        Claims.Clear();
        Claims.AddRange(runoff);
        Claims.AddRange(direct);
    }

    // A dry run for a rare phenotype uses actual resident competitors. Split the
    // trial cells off their parent and never settle resource withdrawals here.
    internal double TrialCapacity(Species parent, Species candidate, Patch patch, Miche tree,
        SimulationCache cache, bool strict, PopulationAccounting.PrecursorTrial? trace = null)
    {
        double density = patch.GetSpeciesDensity(parent);
        double split = PopulationDynamics.MinorityDensity(density);
        if (split <= 0)
            return 0;

        PrepareSplit(patch, parent, candidate, split);
        return EvaluateCohort(candidate, patch, tree, cache, strict, 0, 1, trace);
    }

    // Compete in cells/µL after transport loss. Only the trial has no previous scale at the destination.
    internal double ArrivalSupport(Species migrant, double density, Patch target, Miche tree, SimulationCache cache,
        bool strict)
    {
        if (density <= 0 || !double.IsFinite(density) || target.SpeciesInPatch.ContainsKey(migrant))
            return 0;

        Opening.Clear();
        FoundingDensities.Clear();
        SetFoundingDensity(migrant, density);
        foreach (var (resident, population) in target.SpeciesInPatch)
            Opening.Add(resident, population);

        return EvaluateCohort(migrant, target, tree, cache, strict, 0, 1, null);
    }

    private void PrepareSplit(Patch patch, Species parent, Species candidate, double split)
    {
        Opening.Clear();
        FoundingDensities.Clear();
        foreach (var (resident, population) in patch.SpeciesInPatch)
            Opening.Add(resident, population);

        SetFoundingDensity(parent, patch.GetSpeciesDensity(parent) - split);
        SetFoundingDensity(candidate, split);
    }

    private long SupportedMigrants(Species migrant, long count, Patch target, Miche tree, SimulationCache cache,
        bool strict, double scale)
    {
        if (count < Constants.AUTO_EVO_MINIMUM_VIABLE_POPULATION)
            return 0;

        Opening.Clear();
        FoundingDensities.Clear();
        Opening.Add(migrant, count);
        foreach (var (resident, population) in target.SpeciesInPatch)
            Opening.Add(resident, population);

        return (long)EvaluateCohort(migrant, target, tree, cache, strict, count, scale, null);
    }

    private double EvaluateCohort(Species migrant, Patch target, Miche tree, SimulationCache cache, bool strict,
        long count, double scale, PopulationAccounting.PrecursorTrial? trace)
    {
        leaves.Clear();
        tree.GetLeafNodes(leaves);

        float cost = MichePopulation.CalculateIndividualCost(migrant, target.Biome, cache);
        if (trace != null)
            trace.UnitCost = cost;

        float energy = 0;
        Prepare(leaves, target, cache, candidate: migrant, scale: scale);
        for (int i = 0; i < Supplies.Count; ++i)
        {
            Score(leaves[SourceIndices[i]], Supplies[i], target, cache, strict, migrant);
            foreach (var claim in Claims)
            {
                if (claim.Species != migrant)
                    continue;

                energy += claim.Energy;
                if (trace != null)
                {
                    trace.Energy = energy;
                    var pressure = leaves[SourceIndices[i]].Pressure;
                    if (pressure is DissolvedOrganicPressure)
                    {
                        trace.Dissolved += claim.Energy;
                    }
                    else if (pressure is ParticulateOrganicPressure)
                    {
                        trace.Particulate += claim.Energy;
                    }
                }

                if (count > 0 && PopulationDynamics.Capacity(energy, cost) >= count)
                    return count;

                break;
            }
        }

        return count > 0 ? PopulationDynamics.Capacity(energy, cost) : PopulationDynamics.Support(energy, cost);
    }

    // First pass measures feasible demand under the photon and enzyme limits. If the two
    // pathways together exceed the mobile iron pool, scale each by the same fraction.
    private void ShareIron(List<Miche> sources, Patch patch, SimulationCache cache)
    {
        int cloud = Supplies.FindIndex(static s => s.Compound == Compound.Iron && s.Chunk == null);
        if (cloud < 0)
            return;

        int light = Supplies.FindIndex(static s => s.Compound == Compound.Sunlight);
        bool strict = cache.WorldSettings.AutoEvoConfiguration.StrictNicheCompetition;
        double budget = photoBudget;
        photoBudget = double.PositiveInfinity;
        Score(sources[SourceIndices[light]], Supplies[light], patch, cache, strict);
        double photo = 0;
        foreach (var claim in Claims)
            photo += claim.IronEnergy;

        photoBudget = budget;
        if (photo <= 0)
            return;

        Score(sources[SourceIndices[cloud]], Supplies[cloud], patch, cache, strict);
        double respiratory = 0;
        foreach (var claim in Claims)
            respiratory += claim.Energy;

        var supply = Supplies[cloud];
        double demand = supply.Withdrawal(respiratory) + photo / ResourceSupply.LightEnergyPerIron;
        if (demand > supply.MaxWithdrawal)
        {
            double scale = supply.MaxWithdrawal / demand;
            photoBudget = photo * scale;
            respiratoryShare = respiratory * scale / supply.Available;
        }
    }

    private double AccessiblePrey(Species predator, Patch patch, SimulationCache cache)
    {
        if (accessiblePrey.TryGetValue(predator, out double total))
            return total;

        // Share handling time across edible targets only. An inaccessible colony or the
        // predator's own population should never dilute the supply of another prey species.
        foreach (var source in Supplies)
        {
            if (source.Prey is { } prey && source.Available > 0 &&
                PredationEffectivenessPressure.ScoreAgainst(predator, prey, patch, cache) > 0)
            {
                total += source.ExposedBiomass;
            }
        }

        accessiblePrey.Add(predator, total);
        return total;
    }

    private double LogPerformance(Species species, Patch patch, SimulationCache cache, Species? prey,
        out float attack)
    {
        attack = 0;

        // Give acquisition and conversion a voice independent of the number of common survival
        // pressures. Geometric means preserve ratios within each pressure and reward specialisation.
        double resource = 0;
        double resourceWeight = 0;
        double survival = 0;
        double survivalWeight = 0;
        for (int i = 0; i < path.Count; ++i)
        {
            var pressure = path[i].Pressure;
            float raw;
            if (prey != null && i == path.Count - 1)
            {
                attack = PredationEffectivenessPressure.ScoreAgainst(species, prey, patch, cache);
                raw = attack;
            }
            else if (pressure is GeneralAvoidPredationSelectionPressure && !IncludeAvoidanceInForaging)
            {
                // Threat guides mutation, but the catch already charges the victims. Only the
                // physical cost of the group's shape should also influence food collection.
                raw = GeneralAvoidPredationSelectionPressure.ForagingFactor(species, patch, cache);
            }
            else
            {
                raw = cache.GetPressureScore(pressure, patch, species);
            }

            if (raw <= 0 || !float.IsFinite(raw))
                return double.NegativeInfinity;

            if (pressure.Weight <= 0)
                continue;

            double contribution = pressure.Weight * Math.Log(raw);
            if (i == path.Count - 1 || pressure is CompoundConversionEfficiencyPressure)
            {
                resource += contribution;
                resourceWeight += pressure.Weight;
            }
            else
            {
                survival += contribution;
                survivalWeight += pressure.Weight;
            }
        }

        if (resourceWeight <= 0)
            return survivalWeight > 0 ? survival / survivalWeight : 0;

        if (survivalWeight <= 0)
            return resource / resourceWeight;

        return (resource / resourceWeight + survival / survivalWeight) * 0.5;
    }

    public readonly record struct Claim(Species Species, double Performance, double Weight, double Limit,
        float Energy = 0, bool RunoffOnly = false, double IronFraction = 0, double IronLimit = double.PositiveInfinity)
    {
        public double IronEnergy => Math.Min(IronLimit, Energy * IronFraction);
    }
}
