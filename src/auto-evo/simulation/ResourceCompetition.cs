namespace AutoEvo;

using System;
using System.Collections.Generic;

/// <summary>
///   Scores the local cohorts competing for one food source. Reuse within one simulation or migration step.
/// </summary>
internal sealed class ResourceCompetition
{
    private readonly List<Miche> path = new();
    private readonly List<(Species Species, double Count, double LogScore, float Attack)> scores = new();
    private readonly List<Miche> leaves = new();
    private readonly List<Claim> runoff = new();
    private readonly List<Claim> direct = new();

    private readonly Dictionary<Compound, double> pools = new();

    private readonly Dictionary<Species, double> accessiblePrey = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Species, int> preyLeaves = new(ReferenceEqualityComparer.Instance);

    private double photoBudget;
    private double respiratoryShare;

    // Each isolated calibration can vary handling, yield and avoidance independently.
    public double YieldPerBiomass { get; init; } = ResourceSupply.EnergyPerBiomass;
    public bool LinearHandling { get; init; }
    public bool UnrestrictedMinerals { get; init; }
    public bool IncludeAvoidanceInForaging { get; init; }

    public Dictionary<Species, double> Kills { get; } = new(ReferenceEqualityComparer.Instance);
    public List<int> SourceIndices { get; } = new();
    public List<ResourceSupply> Supplies { get; } = new();

    public Dictionary<Species, double> Opening { get; } = new(ReferenceEqualityComparer.Instance);
    public List<Claim> Claims { get; } = new();
    public List<(CladeBudget Hunter, double Kills, double Recovery)> Injections { get; } = new();

    // Opening accessible biomass for the last target, for the miche accounting ledger.
    public double DepletionPool { get; private set; }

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

    public void Prepare(List<Miche> sources, Patch patch, SimulationCache cache,
        Dictionary<Species, Species>? parents = null)
    {
        ResetSupplies();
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
                if (preyLeaves.TryGetValue(parent, out int index) && Opening.TryGetValue(child, out double count) &&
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

        ResourceSupply PreySupply(Species prey, double density)
        {
            return ResourceSupply.FromPrey(prey, density, YieldPerBiomass);
        }
    }

    public void PrepareFood(PatchResources resources, Patch patch, SimulationCache cache)
    {
        ResetSupplies();
        for (int i = 0; i < resources.Sources.Count; ++i)
        {
            var (pressure, supply) = resources.Sources[i];
            if (pressure is PredationEffectivenessPressure target)
            {
                var prey = cache.ResolveSpecies(target.Prey);
                preyLeaves.TryAdd(prey, i);
            }
            else
            {
                // Dissolved and mineral forms of a compound share the same saturation pool.
                Add(i, pressure is EndosymbiosisPressure ? ResourceSupply.Read(pressure, patch, cache) : supply);
            }
        }
    }

    // Freeze every target at once. The saturation denominator and the actual catch must use
    // the same exposed biomass, including distinct trial cohorts and recently split founders.
    public void PreparePrey(PatchResources resources, List<CladeBudget> cells)
    {
        if (cells.Count < 2)
            return;

        int extra = resources.Sources.Count;
        foreach (var cell in cells)
        {
            cell.ExposedPopulation = Math.Min(cell.Opening, cell.Capacity);
            if (cell.ExposedPopulation <= 0)
                continue;

            if (!preyLeaves.TryGetValue(cell.Design, out int index))
                index = extra++;

            Add(index, ResourceSupply.FromPrey(cell.Design, cell.ExposedPopulation));
        }
    }

    public void ScoreFood(PatchResources resources, int index, ResourceSupply supply, Patch patch,
        SimulationCache cache, Dictionary<Species, CladeBudget> clades)
    {
        scores.Clear();
        Claims.Clear();
        Injections.Clear();
        double pool = pools.GetValueOrDefault(supply.Compound);
        var pressure = resources.PressureAt(index, supply);
        double organicWeight = 0;
        foreach (var (species, count) in Opening)
        {
            var consumer = clades[species];
            if (count <= 0 || (consumer.Fitness <= 0 && !consumer.CanFireAtMaintenance))
                continue;

            // A cell can kill without being able to metabolise the victim. The opening
            // schedule already includes encounters with the entire local target density.
            if (consumer.Injector != null && supply.Prey is { } prey)
            {
                var attack = consumer.Injector.Against(prey);
                var victim = clades[prey];
                double kills = count * attack.Kills * (victim.ExposedPopulation / victim.Opening);
                if (kills > 0)
                    Injections.Add((consumer, kills, consumer.Fitness > 0 ? attack.Recovery : 0));
            }

            if (consumer.Fitness <= 0 ||
                !resources.CanConsume(consumer, pressure, supply, cache, clades, out float attackScore))
            {
                continue;
            }

            if (supply.Organic != null)
            {
                double limit = count * consumer.OrganicLimit(supply) *
                    (1 - 0.65 * PredationEffectivenessPressure.HuntingEffort(species));
                Claims.Add(new Claim(species, 1, consumer.Fitness, limit));
                organicWeight += consumer.Fitness;
                continue;
            }

            double capture = supply.CaptureFactor(species, cache, pool);
            if (capture > 0 && double.IsFinite(capture))
                scores.Add((species, count, 0, attackScore));
        }

        // For organics the distributed amount is gross stock. Only the receiving clade
        // knows how many cells this amount supports at its local glucose yield.
        if (supply.Organic != null)
        {
            Distribute(Claims, supply.MaxWithdrawal, organicWeight);
        }
        else
        {
            AllocateClaims(supply, patch, cache, pool, 0, false, clades);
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
        DepletionPool = 0;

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

        return AllocateClaims(supply, patch, cache, pool, best, strict, null);
    }

    /// <summary>
    ///   Tests a proposed cohort against the unmodified destination population. Each migration plans
    ///   independently. Actual arrivals will compete together in the following population step.
    /// </summary>
    public bool CanEstablish(Species migrant, double density, Patch target, Miche tree, SimulationCache cache,
        bool strict)
    {
        return density > PopulationDynamics.Resolution &&
            ArrivalSupport(migrant, density, target, tree, cache, strict) >= density;
    }

    // Recheck smaller pulses in the optional variable-sized migration treatment.
    internal double SizeMigration(Species migrant, double proposed, Patch target, Miche tree, SimulationCache cache,
        bool strict, out double supported)
    {
        supported = Math.Min(proposed, ArrivalSupport(migrant, proposed, target, tree, cache, strict));
        if (supported <= PopulationDynamics.Resolution)
            return 0;

        return supported >= proposed || CanEstablish(migrant, supported, target, tree, cache, strict) ? supported : 0;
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
        SimulationCache cache, bool strict, PopulationAccounting.PhototrophyCompetition? trace = null)
    {
        double density = patch.GetSpeciesDensity(parent);
        double split = PopulationDynamics.MinorityDensity(density);
        if (split <= 0)
            return 0;

        PrepareSplit(patch, parent, candidate, split);
        return EvaluateCohort(candidate, patch, tree, cache, strict, trace);
    }

    // Compete in cells/µL after transport loss.
    internal double ArrivalSupport(Species migrant, double density, Patch target, Miche tree, SimulationCache cache,
        bool strict)
    {
        if (density <= 0 || !double.IsFinite(density) || target.SpeciesInPatch.ContainsKey(migrant))
            return 0;

        Opening.Clear();
        Opening[migrant] = density;
        foreach (var (resident, population) in target.SpeciesInPatch)
            Opening.Add(resident, population);

        return EvaluateCohort(migrant, target, tree, cache, strict, null);
    }

    private double AllocateClaims(ResourceSupply supply, Patch patch, SimulationCache cache, double pool,
        double best, bool strict, Dictionary<Species, CladeBudget>? clades)
    {
        double total = 0;
        double demand = 0;
        double weightedPool = 0;
        foreach (var (species, count, score, attack) in scores)
        {
            // Strict competition magnifies biological differences without squaring the population.
            double performance = clades == null ? Math.Exp((score - best) * (strict ? 2 : 1)) : 1;
            double weight = clades == null ? count * performance : clades[species].Fitness;

            double consumers = count;
            double ironFraction = 0;
            double preyPool = supply.IsPrey ? AccessiblePrey(species, patch, cache, clades != null) : 0;
            double uptake = supply.IsPrey ?
                consumers * supply.HuntingLimit(cache.GetBaseHexSizeForSpecies(species), preyPool, attack,
                    LinearHandling) :
                consumers * supply.Uptake(species, patch, cache, pool, out ironFraction);

            // Apply the last committed assessment equally in trials, migration and resident competition.
            if (clades == null && species is MicrobeSpecies &&
                (supply.Compound != Compound.Invalid || supply.Organic != null))
            {
                uptake *= (ProvisionalSupport ?? patch.CurrentSnapshot.Support).Throughput(supply, ref ironFraction);
            }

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
            weightedPool += uptake * preyPool;
        }

        double available = supply.Available;
        if (supply.Prey is { } prey && available > 0)
        {
            // Share one declining stock across all opponents. Freeze the opening division of
            // effort between targets, so visiting one prey first cannot free time for another.
            double combined = demand;
            foreach (var injection in Injections)
                combined += injection.Kills * supply.PreyBiomass;

            // Approximate different diets by the accessible pool weighted by opening demand.
            // This is exact for a single ordinary prey and preserves equivalent cohort splits.
            // Injectors already have a time budget, so their contribution uses the dilute limit.
            DepletionPool = combined > 0 ? weightedPool / combined : 0;
            double rate = combined / supply.ExposedBiomass;
            double fraction = PopulationDynamics.PreyLossFraction(DepletionPool, rate);
            double share = rate > 0 ? fraction / rate : 0;
            for (int i = 0; i < Injections.Count; ++i)
            {
                var (hunter, attempts, recovery) = Injections[i];
                Injections[i] = (hunter, attempts * share, recovery);
            }

            double killed = Math.Min(supply.Exposed, demand * share / supply.PreyBiomass);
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

    private void ResetSupplies()
    {
        Injections.Clear();
        pools.Clear();
        Supplies.Clear();
        SourceIndices.Clear();
        preyLeaves.Clear();
        accessiblePrey.Clear();
        Kills.Clear();
    }

    private void Add(int index, ResourceSupply supply)
    {
        SourceIndices.Add(index);
        Supplies.Add(supply);
        if (supply.Compound != Compound.Invalid)
        {
            // Supply and uptake limits are net. Saturation depends on gross substrate concentration.
            pools[supply.Compound] = pools.GetValueOrDefault(supply.Compound) + supply.Available / supply.Retained;
        }
    }

    private void PrepareSplit(Patch patch, Species parent, Species candidate, double split)
    {
        Opening.Clear();
        foreach (var (resident, population) in patch.SpeciesInPatch)
            Opening.Add(resident, population);

        Opening[parent] = patch.GetSpeciesDensity(parent) - split;
        Opening[candidate] = split;
    }

    private double EvaluateCohort(Species migrant, Patch target, Miche tree, SimulationCache cache, bool strict,
        PopulationAccounting.PhototrophyCompetition? trace)
    {
        leaves.Clear();
        tree.GetLeafNodes(leaves);

        float cost = MichePopulation.CalculateIndividualCost(migrant, target.Biome, cache);
        if (trace != null)
            trace.UnitCost = cost;

        float energy = 0;
        Prepare(leaves, target, cache);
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

                break;
            }
        }

        return PopulationDynamics.Capacity(energy, cost);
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

    private double AccessiblePrey(Species predator, Patch patch, SimulationCache cache, bool simultaneous)
    {
        if (accessiblePrey.TryGetValue(predator, out double total))
            return total;

        // Share handling time across edible targets only. An inaccessible colony or the
        // predator's own population should never dilute the supply of another prey species.
        foreach (var source in Supplies)
        {
            if (source.Prey is { } prey && source.Available > 0 &&
                PredationEffectivenessPressure.ScoreAgainst(predator, prey, patch, cache, simultaneous) > 0)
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
