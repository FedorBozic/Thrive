namespace AutoEvo;

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Xoshiro.PRNG64;

/// <summary>
///   Main class for miche-based population simulation.
///   This contains the algorithm for determining how much population species gain or lose
/// </summary>
public static class MichePopulation
{
    public static void Simulate(SimulationConfiguration parameters, SimulationCache? existingCache,
        Random randomSource)
    {
        if (existingCache?.MatchesSettings(parameters.WorldSettings) == false)
            throw new ArgumentException("Given cache doesn't match world settings");

        // This only seems to help a bit, so caching entirely in an auto-evo task by adding the cache parameter
        // to IRunStep.RunStep might not be worth the effort at all
        var cache = existingCache ?? new SimulationCache(parameters.WorldSettings);
        cache.SetSpeciesReplacements(parameters.ReplacedSpecies);

        var insertWorkMemory = new Miche.InsertWorkingMemory();
        var workMemory = new WorkingMemory();

        var random = new XoShiRo256starstar(randomSource.NextInt64());

        var speciesToSimulate = CopyInitialPopulationsToResults(parameters);

        IEnumerable<KeyValuePair<int, Patch>> patchesToSimulate = parameters.OriginalMap.Patches;

        // Skip patches not configured to be simulated in order to run faster
        if (parameters.PatchesToRun.Count > 0)
        {
            patchesToSimulate = patchesToSimulate.Where(p => parameters.PatchesToRun.Contains(p.Value));
        }

        var patchesList = patchesToSimulate.ToList();

        while (parameters.StepsLeft > 0)
        {
            RunSimulationStep(parameters, speciesToSimulate, patchesList, insertWorkMemory, workMemory, random, cache);
            --parameters.StepsLeft;
        }
    }

    /// <summary>
    ///   Estimates potential founder population for admission only. Competition sets the actual population.
    /// </summary>
    public static int CalculatePopulationInPatch(Species species, Miche miche,
        Patch patch, SimulationCache cache)
    {
        // This assumes that only leaf nodes have energy, but the way Selection Pressures are designed
        // this is a reasonable assumption
        var leafNodes = new List<Miche>();
        miche.GetLeafNodes(leafNodes, x => x.Occupant == species);

        var individualCost = CalculateIndividualCost(species, patch.Biome, cache);

        return (int)(leafNodes.Sum(x => x.Pressure.GetEnergy(patch, cache)) / individualCost);
    }

    /// <summary>
    ///   Calculates the energy cost of an individual of a species. Used to calculate populations from total gained
    ///   energy per species.
    /// </summary>
    /// <returns>Cost of individual population unit of a species</returns>
    public static float CalculateIndividualCost(Species species, BiomeConditions biomeConditions,
        SimulationCache cache)
    {
        if (species is not MicrobeSpecies and not MulticellularSpecies)
        {
            throw new ArgumentException("Unhandled species type passed");
        }

        var energyBalanceInfo = cache.GetEnergyBalanceForSpecies(species, biomeConditions);

        return energyBalanceInfo.TotalConsumptionStationary + energyBalanceInfo.TotalMovement
            * species.Behaviour.Activity / Constants.MAX_SPECIES_ACTIVITY;
    }

    /// <summary>
    ///   Populates the initial population numbers taking config into account
    /// </summary>
    private static List<Species> CopyInitialPopulationsToResults(SimulationConfiguration parameters)
    {
        var species = new List<Species>();

        // Copy non-excluded species
        foreach (var candidateSpecies in parameters.OriginalMap.FindAllSpeciesWithPopulation())
        {
            if (parameters.ReplacedSpecies.TryGetValue(candidateSpecies, out var replacement))
            {
                // Copy replacement species to simulate
                species.Add(replacement);

#if DEBUG
                if (replacement.ID != candidateSpecies.ID)
                {
                    GD.PrintErr("Replacement species ID should match the replaced species, otherwise bad " +
                        "things will happen");
                }
#endif
                continue;
            }

            species.Add(candidateSpecies);
        }

        // TODO: this can probably be removed soon finally
        foreach (var entry in species)
        {
            // Trying to find where a null comes from https://github.com/Revolutionary-Games/Thrive/issues/3004
            if (entry == null)
                throw new Exception("Species in a simulation run is null");
        }

        // Prepare population numbers for each patch for each of the included species
        var patches = parameters.OriginalMap.Patches.Values;

        var results = parameters.Results;

        var ensuredPatches = parameters.EnsurePatchesHaveSpecies;

        foreach (var currentSpecies in species)
        {
            var currentResult = results.GetSpeciesResultForInternalUse(currentSpecies);

            foreach (var patch in patches)
            {
                long currentPopulation = patch.GetSpeciesSimulationPopulation(currentSpecies);

                // If this is a replacement species, this instead takes the original species' population
                if (currentPopulation == 0)
                {
                    Species? isExtraFor = null;

                    foreach (var tuple in parameters.ReplacedSpecies)
                    {
                        if (tuple.Value == currentSpecies)
                        {
                            isExtraFor = tuple.Key;
                            break;
                        }
                    }

                    if (isExtraFor != null)
                    {
                        currentPopulation = patch.GetSpeciesSimulationPopulation(isExtraFor);
                    }
                }

                // Apply migrations
                foreach (var migration in parameters.Migrations)
                {
                    if (migration.Item1 == currentSpecies)
                    {
                        if (migration.Item2.From == patch)
                        {
                            currentPopulation -= migration.Item2.Population;
                        }
                        else if (migration.Item2.To == patch)
                        {
                            currentPopulation += migration.Item2.Population;
                        }
                    }
                }

                // Apply ensured population amounts for the simulation to add species to patches it is not normally in
                if (ensuredPatches != null)
                {
                    if (ensuredPatches.TryGetValue(patch, out var speciesToEnsure) && speciesToEnsure == currentSpecies)
                    {
                        currentPopulation = Math.Max(currentPopulation,
                            Constants.AUTO_EVO_PREDICTION_MOVE_EMPTY_EXTRA_POPULATION);
                    }
                }

                // All species, even ones not in a patch, need to have their population numbers added
                // as the simulation expects to be able to get the populations
                currentResult.NewPopulationInPatches[patch] = currentPopulation;
            }
        }

        return species;
    }

    private static void RunSimulationStep(SimulationConfiguration parameters, List<Species> species,
        IEnumerable<KeyValuePair<int, Patch>> patchesToSimulate, Miche.InsertWorkingMemory insertWorkingMemory,
        WorkingMemory workMemory, Random random, SimulationCache cache)
    {
        foreach (var entry in patchesToSimulate)
        {
            // Simulate the species in each patch taking into account the already computed populations
            SimulatePatchStep(parameters, entry.Value,
                species.Where(s => parameters.Results.GetPopulationInPatch(s, entry.Value) > 0), insertWorkingMemory,
                workMemory, random, cache);
        }
    }

    /// <summary>
    ///   The heart of the simulation that handles the processed parameters and calculates future populations.
    /// </summary>
    private static void SimulatePatchStep(SimulationConfiguration simulationConfiguration, Patch patch,
        IEnumerable<Species> genericSpecies, Miche.InsertWorkingMemory insertWorkingMemory, WorkingMemory workMemory,
        Random random, SimulationCache cache)
    {
        _ = random;

        var populations = simulationConfiguration.Results;
        bool trackEnergy = simulationConfiguration.CollectEnergyInformation;

        if (!TryPreparePatchStep(simulationConfiguration, patch, genericSpecies, populations, insertWorkingMemory,
                workMemory, cache))
        {
            return;
        }

        // Each failed pass removes at least one candidate. Only the final allocation is committed.
        var sourceStart = populations.Accounting?.Sources.Count ?? 0;
        while (true)
        {
            for (int i = 0; i < workMemory.LeafNodes.Count; ++i)
            {
                var node = workMemory.LeafNodes[i];
                float totalScore = CalculateLeafSpeciesScores(simulationConfiguration, patch, node, workMemory, cache);

                if (totalScore > 0 || populations.Accounting != null)
                    AccumulateLeafEnergy(populations, patch, node, trackEnergy, workMemory, totalScore, cache, i);
            }

            if (!RemoveFailedFounders(populations, patch, workMemory, cache))
                break;

            if (populations.Accounting is { } accounting)
                accounting.Sources.RemoveRange(sourceStart, accounting.Sources.Count - sourceStart);

            foreach (var species in workMemory.Species)
            {
                workMemory.Energy[species] = 0;
                if (trackEnergy && populations.SpeciesHasResults(species))
                    populations.GetPatchEnergyResults(species).Remove(patch);
            }
        }

        WritePatchPopulationResults(simulationConfiguration, patch, populations, trackEnergy, workMemory, cache);
    }

    /// <summary>
    ///   Prepares the patch species and rebuilds leaf and energy scratch when there are species to simulate.
    /// </summary>
    /// <returns>False only when there are no species in the patch.</returns>
    private static bool TryPreparePatchStep(SimulationConfiguration simulationConfiguration, Patch patch,
        IEnumerable<Species> genericSpecies, RunResults populations, Miche.InsertWorkingMemory insertWorkingMemory,
        WorkingMemory workMemory, SimulationCache cache)
    {
        // Note that this modifies the miche tree while simulating
        var miche = populations.GetModifiableMicheForPatch(patch);

        var species = workMemory.Species;
        species.Clear();

        // TODO: switch this to something else that doesn't require a memory allocation to iterate
        foreach (var currentSpecies in genericSpecies)
        {
            if (simulationConfiguration.ReplacedSpecies.TryGetValue(currentSpecies, out var replacement))
            {
                miche.InsertSpecies(replacement, patch, null, cache, false, insertWorkingMemory);

                species.Add(replacement);
                continue;
            }

            species.Add(currentSpecies);
        }

        // Candidates have temporary identities and are only present in their founding patch.
        workMemory.Founders.Clear();
        foreach (var candidate in populations.GetPossibleSpeciesList())
        {
            if (candidate.InitialPopulationInPatches.Key != patch)
                continue;

            workMemory.Founders.Add(candidate.Species);
            species.Add(candidate.Species);
        }

        // Skip if there aren't any species in this patch
        if (species.Count < 1)
            return false;

        var leafNodes = workMemory.LeafNodes;
        leafNodes.Clear();

        miche.GetLeafNodes(leafNodes);

        // TODO: check if energy should be calculated as doubles because the summed numbers can get pretty high that
        // might benefit from extra precision
        var energyDictionary = workMemory.Energy;
        energyDictionary.Clear();
        foreach (var currentSpecies in species)
        {
            energyDictionary.Add(currentSpecies, 0.0f);
        }

        return true;
    }

    /// <summary>
    ///   Rebuilds per-leaf scoring scratch and stores species scores in working memory.
    /// </summary>
    /// <returns>Total score across the species in this leaf.</returns>
    private static float CalculateLeafSpeciesScores(SimulationConfiguration simulationConfiguration, Patch patch,
        Miche node, WorkingMemory workMemory, SimulationCache cache)
    {
        var species = workMemory.Species;
        var currentBackTraversal = workMemory.BackTraversal;
        var scoresDictionary = workMemory.Scores;
        var occupantScores = workMemory.OccupantScores;

        float totalScore = 0;

        scoresDictionary.Clear();
        foreach (var entry in species)
        {
            scoresDictionary[entry] = 0;
        }

        currentBackTraversal.Clear();
        node.BackTraversal(currentBackTraversal);

        occupantScores.Clear();
        var occupantSpecies = node.Occupant;

        if (occupantSpecies is not null and not MicrobeSpecies and not MulticellularSpecies)
        {
            throw new InvalidOperationException(
                $"Miche occupant type {occupantSpecies.GetType().Name} is incompatible with cellular population " +
                "scoring");
        }

        foreach (var currentSpecies in species)
        {
            if (currentSpecies is not MicrobeSpecies and not MulticellularSpecies)
                continue;

            var traversalScore = 0.0f;

            var count = currentBackTraversal.Count;
            for (int i = 0; i < count; ++i)
            {
                var currentMiche = currentBackTraversal[i];
                var rawScore = cache.GetPressureScore(currentMiche.Pressure, patch, currentSpecies);

                if (rawScore <= 0)
                {
                    traversalScore = 0;
                    break;
                }

                var occupantScore = 0.0f;

                if (occupantSpecies != null)
                {
                    // Only read resident scores when a species reaches this part of the path.
                    // Reached entries form a prefix, even when earlier species stop at a zero raw score.
                    if (i == occupantScores.Count)
                    {
                        occupantScores.Add(cache.GetPressureScore(currentMiche.Pressure, patch, occupantSpecies));
                    }

                    occupantScore = occupantScores[i];
                }

                // If the occupant is somehow terrible, avoid division by zero
                if (occupantScore <= 0)
                {
                    // And give a relative score above 1 so that this is considered better than the
                    // current occupant
                    traversalScore += 2 * currentMiche.Pressure.Weight;
                    continue;
                }

                // Weighted score is intentionally not used here as negatives break everything
                var score = rawScore / occupantScore * currentMiche.Pressure.Weight;

                if (simulationConfiguration.WorldSettings.AutoEvoConfiguration.StrictNicheCompetition)
                    score *= score;

                traversalScore += score;
            }

            totalScore += traversalScore;
            scoresDictionary[currentSpecies] += traversalScore;
        }

        return totalScore;
    }

    private static void AccumulateLeafEnergy(RunResults populations, Patch patch, Miche node, bool trackEnergy,
        WorkingMemory workMemory, float totalScore, SimulationCache cache, int leaf)
    {
        var species = workMemory.Species;
        var scoresDictionary = workMemory.Scores;
        var energyDictionary = workMemory.Energy;

        var availableEnergy = node.Pressure.GetEnergy(patch, cache);
        PopulationAccounting.Source? source = null;
        if (populations.Accounting is { } accounting)
        {
            source = new PopulationAccounting.Source(patch.ID, leaf, node.Pressure.GetType().Name, availableEnergy);
            accounting.Sources.Add(source);
        }

        if (totalScore <= 0)
            return;

        foreach (var currentSpecies in species)
        {
            var micheEnergy = availableEnergy * (scoresDictionary[currentSpecies] / totalScore);

            if (micheEnergy > 0)
                source?.Awards.Add((currentSpecies, workMemory.Founders.Contains(currentSpecies), micheEnergy));

            if (trackEnergy && micheEnergy > 0)
            {
                populations.AddTrackedEnergyForSpecies(currentSpecies, patch, node.Pressure,
                    scoresDictionary[currentSpecies], totalScore, micheEnergy, availableEnergy);
            }

            energyDictionary[currentSpecies] += micheEnergy;
        }
    }

    private static bool RemoveFailedFounders(RunResults results, Patch patch, WorkingMemory memory,
        SimulationCache cache)
    {
        if (memory.Founders.Count == 0)
            return false;

        var candidates = results.GetPossibleSpeciesList();
        bool retry = false;
        for (int i = candidates.Count - 1; i >= 0; --i)
        {
            var candidate = candidates[i];
            var species = candidate.Species;
            if (!memory.Founders.Contains(species))
                continue;

            var cost = CalculateIndividualCost(species, patch.Biome, cache);
            var population = (long)(memory.Energy[species] / cost);
            if (population > Constants.AUTO_EVO_MINIMUM_VIABLE_POPULATION)
            {
                candidate.InitialPopulationInPatches = new KeyValuePair<Patch, long>(patch, population);
                candidates[i] = candidate;
                continue;
            }

            // Mutation search only changes occupants. The original tree has the same leaf order.
            if (!retry)
            {
                memory.OriginalLeaves.Clear();
                results.GetReadOnlyMicheForPatch(patch).GetLeafNodes(memory.OriginalLeaves);
                retry = true;
            }

            for (int j = 0; j < memory.LeafNodes.Count; ++j)
            {
                if (memory.LeafNodes[j].Occupant == species)
                    memory.LeafNodes[j].Occupant = memory.OriginalLeaves[j].Occupant;
            }

            results.Accounting?.Rejections.Add(new
            {
                Patch = patch.ID,
                Parent = candidate.ParentSpecies.ID,
                Population = population,
            });
            candidates.RemoveAt(i);
            memory.Species.Remove(species);
            memory.Founders.Remove(species);
            results.DiscardCandidate(species);
        }

        return retry;
    }

    private static void WritePatchPopulationResults(SimulationConfiguration simulationConfiguration, Patch patch,
        RunResults populations, bool trackEnergy, WorkingMemory workMemory, SimulationCache cache)
    {
        var species = workMemory.Species;
        var leafNodes = workMemory.LeafNodes;
        var energyDictionary = workMemory.Energy;

        foreach (var currentSpecies in species)
        {
            if (currentSpecies is not MicrobeSpecies and not MulticellularSpecies)
            {
                var population = simulationConfiguration.Results.GetPopulationInPatch(currentSpecies, patch);
                populations.AddPopulationResultForSpecies(currentSpecies, patch, population);
                continue;
            }

            var individualCost = CalculateIndividualCost(currentSpecies, patch.Biome, cache);
            long newPopulation = (long)(energyDictionary[currentSpecies] / individualCost);

            // Remove any species that don't hold a miche
            // Probably should make this a setting and throw a multiplier here
            // It does give a large speed-up though
            bool isOccupantSomewhere = false;

            foreach (var leafNode in leafNodes)
            {
                if (leafNode.Occupant == currentSpecies)
                {
                    isOccupantSomewhere = true;
                    break;
                }
            }

            if (!isOccupantSomewhere && !currentSpecies.PlayerSpecies)
                newPopulation = 0;

            // Can't survive without enough population
            if (newPopulation < Constants.AUTO_EVO_MINIMUM_VIABLE_POPULATION)
                newPopulation = 0;

            if (trackEnergy)
            {
                populations.AddTrackedEnergyConsumptionForSpecies(currentSpecies, patch,
                    energyDictionary[currentSpecies], individualCost);
            }

            // Registration assigns the founder share once, either to a new ID or to a displaced parent.
            bool founder = workMemory.Founders.Contains(currentSpecies);
            populations.Accounting?.Results.Add((currentSpecies, patch.ID, founder,
                energyDictionary[currentSpecies], individualCost, newPopulation));

            if (!founder)
                populations.AddPopulationResultForSpecies(currentSpecies, patch, newPopulation);
        }
    }

    /// <summary>
    ///   Reuses collection capacity between patches in one simulation. Contents are rebuilt for each patch or leaf.
    /// </summary>
    private sealed class WorkingMemory
    {
        public readonly HashSet<Species> Species = new();
        public readonly List<Miche> LeafNodes = new();
        public readonly List<Miche> OriginalLeaves = new();
        public readonly HashSet<Species> Founders = new(ReferenceEqualityComparer.Instance);
        public readonly Dictionary<Species, float> Energy = new();
        public readonly List<Miche> BackTraversal = new();
        public readonly Dictionary<Species, float> Scores = new();
        public readonly List<float> OccupantScores = new();
    }
}
