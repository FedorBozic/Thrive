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
            workMemory.FirstStep = false;
            --parameters.StepsLeft;
        }
    }

    /// <summary>
    ///   Estimates potential founder population for admission only. Competition sets the actual population.
    /// </summary>
    public static int CalculatePopulationInPatch(Species species, Miche miche,
        Patch patch, SimulationCache cache)
    {
        return CalculatePopulationInPatch(species, miche, patch, cache, out _);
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

        float cost = energyBalanceInfo.TotalConsumptionStationary + energyBalanceInfo.TotalMovement
            * species.Behaviour.Activity / Constants.MAX_SPECIES_ACTIVITY;

        // Pay for the mature cell and for synthesis associated with balanced turnover and
        // leakage. Only supported survivors can release that material (see OrganicMatterFlux).
        if (species is MicrobeSpecies { IsBacteria: true } cell)
        {
            cost *= 1 + 0.15f * (cell.BiomassPerCell - 1);
            if (cell.Morphology.OrganicShare > 0)
            {
                // Limit biomass supported by recycled food even for unusually cheap large cells.
                cost = Math.Max(cost, (float)ResourceSupply.EnergyPerBiomass * cell.BiomassPerCell);
                cost += 0.01f * cell.Morphology.OrganicShare * cell.BiomassPerCell;

                // Secreted enzymes must be replaced even if no particle is found.
                cost += 0.015f * cell.Morphology.HydrolaseShare * cell.BiomassPerCell;
            }
        }

        var rates = OrganicMatterFlux.Reference;
        float mass = species is MicrobeSpecies microbe ? microbe.BiomassPerCell :
            species.GetPredationTargetSizeFactor();
        return cost + (float)((rates.Turnover + rates.Leakage) * ResourceSupply.EnergyPerBiomass * mass);
    }

    internal static int CalculatePopulationInPatch(Species species, Miche miche, Patch patch, SimulationCache cache,
        out double support)
    {
        // This assumes that only leaf nodes have energy, but the way Selection Pressures are designed
        // this is a reasonable assumption
        var leafNodes = new List<Miche>();
        miche.GetLeafNodes(leafNodes, x => x.Occupant == species);

        // Both organic leaves share the same survival pressures. Winning either can support
        // a mixed diet, just as in the actual allocation. Count each accessible source once.
        if (leafNodes.Any(x => x.Pressure is DissolvedOrganicPressure or ParticulateOrganicPressure))
        {
            miche.GetLeafNodes(leafNodes, x => x.Occupant != species &&
                x.Pressure is DissolvedOrganicPressure or ParticulateOrganicPressure &&
                cache.GetPressureScore(x.Pressure, patch, species) > 0);
        }

        var individualCost = CalculateIndividualCost(species, patch.Biome, cache);

        var available = leafNodes.Sum(x =>
            ResourceSupply.Read(x.Pressure, patch, cache).AccessibleEnergy(species, patch, cache));
        support = PopulationDynamics.Support(available, individualCost);
        return (int)Math.Min(int.MaxValue, PopulationDynamics.Capacity(available, individualCost));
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

        // Each retry removes a candidate or tests a retained parent's replacement once.
        // Only the final allocation is committed.
        workMemory.Replacements.Clear();
        workMemory.TriedReplacement.Clear();
        var sourceStart = populations.Accounting?.Sources.Count ?? 0;
        var competition = workMemory.Competition;
        bool strict = simulationConfiguration.WorldSettings.AutoEvoConfiguration.StrictNicheCompetition;
        while (true)
        {
            PrepareDemography(populations, patch, workMemory);
            competition.Prepare(workMemory.LeafNodes, patch, cache, workMemory.Parents);
            workMemory.Withdrawals.Clear();
            workMemory.Awards.Clear();
            for (int i = 0; i < competition.Supplies.Count; ++i)
            {
                int leaf = competition.SourceIndices[i];
                var node = workMemory.LeafNodes[leaf];
                var supply = competition.Supplies[i];
                double totalScore = competition.Score(node, supply, patch, cache, strict);

                if (totalScore > 0 || populations.Accounting != null)
                    AccumulateLeafEnergy(populations, patch, node, trackEnergy, workMemory, totalScore, supply, leaf);
            }

            if (!workMemory.FirstStep || workMemory.Founders.Count == 0 ||
                !ReconsiderFounders(populations, patch, workMemory, cache))
            {
                break;
            }

            if (populations.Accounting is { } accounting)
                accounting.Sources.RemoveRange(sourceStart, accounting.Sources.Count - sourceStart);

            foreach (var species in workMemory.Species)
            {
                workMemory.Energy[species] = 0;
                if (trackEnergy && populations.SpeciesHasResults(species))
                    populations.GetPatchEnergyResults(species).Remove(patch);
            }
        }

        // A replaced parent cannot keep a stale niche and force its successor to become a
        // separate species. The child still has to earn that particular niche next generation.
        foreach (var leaf in workMemory.LeafNodes)
        {
            if (leaf.Occupant != null && workMemory.Replacements.Contains(leaf.Occupant))
            {
                workMemory.Occupants.Remove(leaf.Occupant);
                leaf.Occupant = null;
            }
        }

        // Only the accepted pass may affect stocks. Predictions never apply their results to the world.
        foreach (var withdrawal in workMemory.Withdrawals)
            populations.ResourceUse.Record(patch, withdrawal.Source, withdrawal.Energy, withdrawal.IronEnergy);

        WritePatchPopulationResults(patch, populations, trackEnergy, workMemory, cache);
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
            if (candidate.InitialPopulationInPatches.Key != patch ||
                (!workMemory.FirstStep && candidate.InitialPopulationInPatches.Value <= 0))
            {
                continue;
            }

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
            if (!workMemory.FirstStep && simulationConfiguration.CollectEnergyInformation &&
                populations.SpeciesHasResults(currentSpecies))
            {
                populations.GetPatchEnergyResults(currentSpecies).Remove(patch);
            }
        }

        return true;
    }

    private static void AccumulateLeafEnergy(RunResults populations, Patch patch, Miche node, bool trackEnergy,
        WorkingMemory workMemory, double totalScore, ResourceSupply supply, int leaf)
    {
        var availableEnergy = supply.Available;
        PopulationAccounting.Source? source = null;
        if (populations.Accounting is { } accounting)
        {
            source = new PopulationAccounting.Source(patch.ID, leaf, node.Pressure.GetType().Name, supply);
            if (supply.Prey is { } prey)
            {
                source.PreyFounder = workMemory.Founders.Contains(prey);
                source.Killed = workMemory.Competition.Kills.GetValueOrDefault(prey);
                foreach (var claim in workMemory.Competition.Claims)
                    source.Demand += claim.Limit;
            }

            source.RecordAccess(workMemory.Competition.Claims);
            accounting.Sources.Add(source);
        }

        if (totalScore <= 0)
            return;

        double allocated = 0;
        double ironEnergy = 0;
        foreach (var claim in workMemory.Competition.Claims)
        {
            var species = claim.Species;
            float energy = claim.Energy;
            if (energy <= 0)
                continue;

            allocated += energy;
            ironEnergy += claim.IronEnergy;
            workMemory.Awards.Add(new HabitatBalance.Award(species, supply, energy, claim.IronEnergy));
            source?.Awards.Add((species, workMemory.Founders.Contains(species), energy, claim.Performance,
                claim.Limit, claim.RunoffOnly, claim.IronEnergy));
            if (trackEnergy)
            {
                populations.AddTrackedEnergyForSpecies(species, patch, node.Pressure, (float)claim.Weight,
                    (float)totalScore, energy, availableEnergy);
            }

            workMemory.Energy[species] += energy;
        }

        if ((supply.MaxWithdrawal > 0 || supply.FixesCarbon) && allocated > 0)
            workMemory.Withdrawals.Add((supply, allocated, ironEnergy));
    }

    /// <summary>
    ///   Partition the previous local population before competing. A parent and its offspring can
    ///   only compete with the cells they actually retain. Trial passes never debit the results.
    /// </summary>
    private static void PrepareDemography(RunResults results, Patch patch, WorkingMemory memory)
    {
        memory.Occupants.Clear();
        foreach (var leaf in memory.LeafNodes)
        {
            if (leaf.Occupant != null)
                memory.Occupants.Add(leaf.Occupant);
        }

        memory.Opening.Clear();
        memory.Competition.FoundingDensities.Clear();
        foreach (var species in memory.Species)
        {
            if (!memory.Founders.Contains(species))
                memory.Opening[species] = results.GetPopulationInPatch(species, patch);
        }

        memory.FounderIndices.Clear();
        memory.Parents.Clear();
        if (memory.Founders.Count > 0)
            AllocateFounders(results.GetPossibleSpeciesList(), patch, memory);
    }

    private static void AllocateFounders(List<RunResults.PossibleSpecies> candidates, Patch patch, WorkingMemory memory)
    {
        memory.Families.Clear();
        memory.SiblingDensity.Clear();
        memory.FoundingOrder.Clear();
        for (int i = 0; i < candidates.Count; ++i)
        {
            var candidate = candidates[i];
            var species = candidate.Species;
            if (!memory.Founders.Contains(species))
                continue;

            memory.FounderIndices.Add(species, i);
            memory.Parents.Add(species, candidate.ParentSpecies);
            if (!memory.FirstStep)
            {
                // Subsequent simulation steps advance the same cohort without splitting the parent again.
                memory.Opening[species] = candidate.InitialPopulationInPatches.Value;
                continue;
            }

            // A single minority phenotype can bud from a resident that still holds
            // its niche. It has no siblings in this patch and no exclusive food.
            if (candidate.Minority)
            {
                var donor = candidate.ParentSpecies;
                if (!donor.PlayerSpecies && memory.Occupants.Contains(donor) && memory.Opening.ContainsKey(donor))
                {
                    double density = memory.Opening[donor] * patch.DensityPerMember(donor);
                    double split = PopulationDynamics.MinorityDensity(density);
                    memory.Competition.SetFoundingDensity(donor, density - split);
                    memory.Competition.SetFoundingDensity(species, split);
                }

                continue;
            }

            if (!memory.Occupants.Contains(species))
                continue;

            // Rank siblings using their admission estimates. Actual support can only be known
            // after assigning the cells that will compete.
            memory.FoundingOrder.Add((i, candidate.InitialPopulationInPatches.Value));
            var parent = candidate.ParentSpecies;
            if (!memory.Families.TryGetValue(parent, out var family))
            {
                // The player and later stages retain their existing integer allocation rules.
                long available = memory.Opening.GetValueOrDefault(parent);
                if (parent.PlayerSpecies || memory.Occupants.Contains(parent))
                {
                    const int minimum = Constants.AUTO_EVO_MINIMUM_VIABLE_POPULATION;
                    bool canSplit = !parent.PlayerSpecies && available >= 2 * minimum;
                    available /= 4;
                    if (canSplit)
                        available = Math.Max(minimum, available);
                }

                family = (available, 0);
            }

            memory.Families[parent] = (family.Remaining, family.Count + 1);
        }

        // When there are too few cells for all siblings, prefer the best supported. Ties follow
        // the seeded mutation order within the patch, independent of other patches' worker order.
        memory.FoundingOrder.Sort(static (a, b) => a.Capacity != b.Capacity ?
            b.Capacity.CompareTo(a.Capacity) : a.Index.CompareTo(b.Index));
        foreach (var (index, _) in memory.FoundingOrder)
        {
            var candidate = candidates[index];
            var parent = candidate.ParentSpecies;
            var family = memory.Families[parent];
            if (parent is MicrobeSpecies { PlayerSpecies: false })
            {
                if (!memory.Opening.ContainsKey(parent))
                    continue;

                // Divide the concentration once, before choosing numerical representatives.
                // A displaced parent leaves all its local cells to the winning siblings.
                if (!memory.Competition.FoundingDensities.ContainsKey(parent))
                {
                    double density = memory.Opening[parent] * patch.DensityPerMember(parent);
                    double donated = memory.Occupants.Contains(parent) && !memory.Replacements.Contains(parent) ?
                        density / 4 : density;
                    memory.Competition.SetFoundingDensity(parent, density - donated);
                    memory.SiblingDensity[parent] = donated / family.Count;
                }

                memory.Competition.SetFoundingDensity(candidate.Species, memory.SiblingDensity[parent]);
                continue;
            }

            long viable = Math.Min(family.Count, family.Remaining / Constants.AUTO_EVO_MINIMUM_VIABLE_POPULATION);
            if (viable < 1)
                continue;

            long share = family.Remaining / viable;
            memory.Opening[parent] -= share;
            memory.Opening[candidate.Species] = share;
            memory.Families[parent] = (family.Remaining - share, family.Count - 1);
        }
    }

    private static bool ReconsiderFounders(RunResults results, Patch patch, WorkingMemory memory,
        SimulationCache cache)
    {
        var densities = memory.Competition.FoundingDensities;

        // If a whole-family transfer failed, go back to the original split before discarding
        // a viable daughter. Recheck other families too, as their food shares may have changed.
        foreach (var (child, parent) in memory.Parents)
        {
            if (memory.Replacements.Contains(parent) &&
                !CanFund(child, densities.GetValueOrDefault(child), true))
            {
                memory.Replacements.Remove(parent);
                return true;
            }
        }

        // If an allocated sibling fails competition, retry before rejecting siblings still
        // waiting for a cohort. Restoring an occupant can also change the available donor pool.
        if (RemoveFailedFounders(results, patch, memory, cache, true) ||
            RemoveFailedFounders(results, patch, memory, cache, false))
        {
            return true;
        }

        foreach (var parent in memory.Families.Keys)
        {
            if (densities.TryGetValue(parent, out double retained) && retained > 0 &&
                !CanFund(parent, retained, false) && memory.TriedReplacement.Add(parent))
            {
                memory.Replacements.Add(parent);
                return true;
            }
        }

        return false;

        bool CanFund(Species species, double density, bool requireGrowth)
        {
            float cost = CalculateIndividualCost(species, patch.Biome, cache);
            double support = PopulationDynamics.Support(memory.Energy[species], cost);
            return density > 0 && (requireGrowth ? support > density : support >= density);
        }
    }

    private static bool RemoveFailedFounders(RunResults results, Patch patch, WorkingMemory memory,
        SimulationCache cache, bool hasCohort)
    {
        var candidates = results.GetPossibleSpeciesList();
        bool retry = false;
        for (int i = candidates.Count - 1; i >= 0; --i)
        {
            var candidate = candidates[i];
            var species = candidate.Species;
            if (!memory.Founders.Contains(species) || memory.Opening.ContainsKey(species) != hasCohort)
                continue;

            var cost = CalculateIndividualCost(species, patch.Biome, cache);
            var population = PopulationDynamics.Capacity(memory.Energy[species], cost);
            bool continuous = memory.Competition.FoundingDensities.TryGetValue(species, out double density);
            if (continuous ? density > 0 && PopulationDynamics.Support(memory.Energy[species], cost) > density :
                population > Constants.AUTO_EVO_MINIMUM_VIABLE_POPULATION &&
                PopulationDynamics.Advance(memory.Opening[species], population,
                    memory.Competition.Kills.GetValueOrDefault(species)) > 0)
            {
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

            results.Accounting?.RecordFounder(species, memory.Opening.GetValueOrDefault(species),
                memory.Energy[species], cost, population, 0);
            results.Accounting?.Rejections.Add(new
            {
                Patch = patch.ID,
                Parent = candidate.ParentSpecies.ID,
                Population = population,
                InsufficientFounders = !hasCohort,
                TrialDensity = density,
                Support = PopulationDynamics.Support(memory.Energy[species], cost),
            });
            candidates.RemoveAt(i);
            memory.Species.Remove(species);
            memory.Founders.Remove(species);
            results.DiscardCandidate(species);
        }

        return retry;
    }

    private static void WritePatchPopulationResults(Patch patch, RunResults populations, bool trackEnergy,
        WorkingMemory memory, SimulationCache cache)
    {
        var candidates = populations.GetPossibleSpeciesList();
        memory.Survivors.Clear();
        foreach (var species in memory.Species)
        {
            if (species is not MicrobeSpecies and not MulticellularSpecies)
                continue;

            var individualCost = CalculateIndividualCost(species, patch.Biome, cache);
            float energy = memory.Energy[species];
            long opening = memory.Opening[species];
            bool eligible = opening > 0 && energy > 0;
            bool founder = memory.FounderIndices.TryGetValue(species, out int index);
            long killed = memory.Competition.Kills.GetValueOrDefault(species);
            bool continuous = memory.Competition.FoundingDensities.TryGetValue(species, out double density);
            long capacity = founder || continuous ? PopulationDynamics.Capacity(energy, individualCost) :
                PopulationDynamics.ResidentCapacity(energy, individualCost, patch.DensityPerMember(species),
                    patch.CurrentSnapshot.Support.Density);
            if (continuous && density > 0 && PopulationDynamics.Support(energy, individualCost) >= density)
            {
                // A funded fractional cohort needs enough representatives to survive the
                // integer census. Never count this sampling floor as renewable energy.
                capacity = Math.Max(capacity, Constants.AUTO_EVO_MINIMUM_VIABLE_POPULATION + killed);
            }

            long population = PopulationDynamics.Advance(opening, capacity, killed);

            if (trackEnergy)
                populations.AddTrackedEnergyConsumptionForSpecies(species, patch, energy, individualCost);

            var flux = OrganicMatterFlux.Estimate(opening, capacity, killed,
                species is MicrobeSpecies cell ? cell.BiomassPerCell : species.GetPredationTargetSizeFactor(),
                OrganicMatterFlux.Reference);

            // The extra representatives of a dilute split cannot create detritus or leakage.
            double materialScale = continuous && opening > 0 ? density / opening : 1;
            populations.ResourceUse.RecordRelease(patch.ID, flux, materialScale);
            if (population > 0 && species is MicrobeSpecies)
            {
                double quota = 0.000015 * species.TotalReproductionCost[Compound.Phosphates] /
                    (Constants.MICROBE_REPRODUCTION_COST_BASE_PHOSPHATES + 1);
                if (quota > 0)
                {
                    var donor = founder ? candidates[index].ParentSpecies : species;
                    double scale = continuous ? materialScale : patch.DensityPerMember(donor);
                    double surviving = (opening - killed) * scale;
                    memory.Survivors[species] = new HabitatBalance.Cohort(population, flux.UnitMass, quota,
                        energy, individualCost > 0 ? energy / (double)individualCost : 0, surviving);
                }
            }

            populations.Accounting?.Results.Add(new PopulationAccounting.Outcome(species, patch.ID,
                founder ? candidates[index].ParentSpecies.ID : null, energy, individualCost,
                founder ? 0 : populations.GetPopulationInPatch(species, patch), opening, eligible, capacity,
                population, memory.Occupants.Contains(species), killed, flux,
                species is MicrobeSpecies { IsBacteria: true } bacterium ? bacterium.Morphology.OrganicShare : 0,
                species is MicrobeSpecies { IsBacteria: true } producer ? producer.Morphology.HydrolaseShare : 0,
                continuous ? density : null, memory.Competition.FeedingDensity(species, opening, patch)));

            // Registration assigns this population once, either to a new ID or to a displaced parent.
            if (founder)
            {
                populations.Accounting?.RecordFounder(species, opening, energy, individualCost, capacity, population);
                var candidate = candidates[index];
                candidate.InitialPopulationInPatches = new KeyValuePair<Patch, long>(patch, population);
                candidates[index] = candidate;
            }
            else
            {
                populations.AddPopulationResultForSpecies(species, patch, population);
            }
        }

        populations.ResourceUse.Habitat.Record(patch.ID, memory.Awards, memory.Survivors);
    }

    /// <summary>
    ///   Reuses collection capacity between patches in one simulation. Contents are rebuilt for each patch or leaf.
    /// </summary>
    private sealed class WorkingMemory
    {
        public readonly HashSet<Species> Species = new();
        public readonly HashSet<Species> Occupants = new(ReferenceEqualityComparer.Instance);
        public readonly ResourceCompetition Competition = new();
        public readonly List<HabitatBalance.Award> Awards = new();
        public readonly Dictionary<Species, HabitatBalance.Cohort> Survivors = new(ReferenceEqualityComparer.Instance);
        public readonly List<(ResourceSupply Source, double Energy, double IronEnergy)> Withdrawals = new();
        public readonly Dictionary<Species, Species> Parents = new(ReferenceEqualityComparer.Instance);
        public readonly Dictionary<Species, int> FounderIndices = new(ReferenceEqualityComparer.Instance);
        public readonly HashSet<Species> Replacements = new(ReferenceEqualityComparer.Instance);
        public readonly HashSet<Species> TriedReplacement = new(ReferenceEqualityComparer.Instance);
        public readonly Dictionary<Species, double> SiblingDensity = new(ReferenceEqualityComparer.Instance);
        public readonly Dictionary<Species, (long Remaining, int Count)> Families =
            new(ReferenceEqualityComparer.Instance);
        public readonly List<(int Index, long Capacity)> FoundingOrder = new();
        public readonly List<Miche> LeafNodes = new();
        public readonly List<Miche> OriginalLeaves = new();
        public readonly HashSet<Species> Founders = new(ReferenceEqualityComparer.Instance);
        public readonly Dictionary<Species, float> Energy = new();
        public bool FirstStep = true;

        public Dictionary<Species, long> Opening => Competition.Opening;
    }
}
