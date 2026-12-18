namespace AutoEvo;

using System;
using System.Collections.Generic;

/// <summary>
///   Scores the local cohorts competing for one food source. Reuse within one simulation or migration step.
/// </summary>
internal sealed class ResourceCompetition
{
    private readonly List<Miche> path = new();
    private readonly List<(Species Species, long Count, double LogScore)> scores = new();
    private readonly List<Miche> leaves = new();

    public Dictionary<Species, long> Opening { get; } = new(ReferenceEqualityComparer.Instance);
    public List<Claim> Claims { get; } = new();

    /// <summary>
    ///   Fills Claims and returns their total weight. Scaling by the best per capita score keeps the
    ///   weights finite even when pressures use very different units. The scale cancels in each share.
    /// </summary>
    public double Score(Miche leaf, Patch patch, SimulationCache cache, bool strict, Species? required = null)
    {
        path.Clear();
        leaf.BackTraversal(path);
        scores.Clear();
        Claims.Clear();

        double best = double.NegativeInfinity;
        foreach (var (species, count) in Opening)
        {
            if (count <= 0 || species is not MicrobeSpecies and not MulticellularSpecies)
                continue;

            double score = LogPerformance(species, patch, cache);
            if (!double.IsFinite(score))
            {
                // Migration checks the proposed cohort first and can skip unrelated sources.
                if (species == required)
                    return 0;

                continue;
            }

            scores.Add((species, count, score));
            best = Math.Max(best, score);
        }

        double total = 0;
        foreach (var (species, count, score) in scores)
        {
            // Strict competition magnifies biological differences without squaring the population.
            double performance = Math.Exp((score - best) * (strict ? 2 : 1));
            double weight = count * performance;
            Claims.Add(new Claim(species, performance, weight));
            total += weight;
        }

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
        foreach (var leaf in leaves)
        {
            float available = leaf.Pressure.GetEnergy(target, cache);
            if (available <= 0)
                continue;

            double total = Score(leaf, target, cache, strict, migrant);
            foreach (var claim in Claims)
            {
                if (claim.Species != migrant)
                    continue;

                energy += claim.Share(available, total);
                if (PopulationDynamics.Capacity(energy, cost) >= count)
                    return true;

                break;
            }
        }

        return false;
    }

    private double LogPerformance(Species species, Patch patch, SimulationCache cache)
    {
        // Give acquisition and conversion a voice independent of the number of common survival
        // pressures. Geometric means preserve ratios within each pressure and reward specialisation.
        double resource = 0;
        double resourceWeight = 0;
        double survival = 0;
        double survivalWeight = 0;
        for (int i = 0; i < path.Count; ++i)
        {
            var pressure = path[i].Pressure;
            float raw = cache.GetPressureScore(pressure, patch, species);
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

    public readonly record struct Claim(Species Species, double Performance, double Weight)
    {
        public float Share(float available, double total)
        {
            return (float)(available * (Weight / total));
        }
    }
}
