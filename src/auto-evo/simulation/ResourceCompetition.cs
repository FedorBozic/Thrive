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

    private readonly Dictionary<Compound, double> pools = new();

    private readonly Dictionary<Species, double> accessiblePrey = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Species, int> preyLeaves = new(ReferenceEqualityComparer.Instance);

    public Dictionary<Species, long> Kills { get; } = new(ReferenceEqualityComparer.Instance);
    public List<int> SourceIndices { get; } = new();
    public List<ResourceSupply> Supplies { get; } = new();

    public Dictionary<Species, long> Opening { get; } = new(ReferenceEqualityComparer.Instance);
    public List<Claim> Claims { get; } = new();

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

    public void Prepare(List<Miche> sources, Patch patch, SimulationCache cache,
        Dictionary<Species, Species>? parents = null)
    {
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
                    Add(i, ResourceSupply.FromPrey(prey, Opening.GetValueOrDefault(prey)));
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
                    Add(index, ResourceSupply.FromPrey(child, count));
                }
            }
        }

        void Add(int index, ResourceSupply supply)
        {
            SourceIndices.Add(index);
            Supplies.Add(supply);
            if (supply.Compound != Compound.Invalid)
                pools[supply.Compound] = pools.GetValueOrDefault(supply.Compound) + supply.Available;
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
            double food = supply.IsPrey ? AccessiblePrey(species, patch, cache) : pool;
            double uptake = count * supply.Uptake(species, patch, cache, food, attack);
            if (!double.IsFinite(uptake) || uptake <= 0 || weight <= 0)
                continue;

            Claims.Add(new Claim(species, performance, weight, uptake));
            total += weight;
            demand += uptake;
        }

        double available = supply.Available;
        if (supply.Prey is { } prey && available > 0)
        {
            // Hunters increasingly encounter the same exposed prey. Pool their effort before
            // rounding to whole deaths, then share only the energy of that single catch.
            // Even a rounded-up catch must fit within the hunters' combined handling limits.
            double expected = supply.Exposed * (demand / (available + demand));
            long killed = (long)Math.Min(Math.Floor(expected + 0.5), demand / supply.EnergyPerKill);
            Kills.Add(prey, killed);
            available = killed * supply.EnergyPerKill;
        }

        Distribute(Claims, available, total);
        return total;
    }

    /// <summary>
    ///   Tests a proposed cohort against the unmodified destination population. Each migration plans
    ///   independently. Actual arrivals will compete together in the following population step.
    /// </summary>
    public bool CanEstablish(Species migrant, long count, Patch target, Miche tree, SimulationCache cache, bool strict)
    {
        if (count < Constants.AUTO_EVO_MINIMUM_VIABLE_POPULATION)
            return false;

        Opening.Clear();
        Opening.Add(migrant, count);
        foreach (var (resident, population) in target.SpeciesInPatch)
            Opening.Add(resident, population);

        leaves.Clear();
        tree.GetLeafNodes(leaves);

        float cost = MichePopulation.CalculateIndividualCost(migrant, target.Biome, cache);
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
                if (PopulationDynamics.Capacity(energy, cost) >= count)
                    return true;

                break;
            }
        }

        return false;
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
                total += source.Available;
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
        float Energy = 0);
}
