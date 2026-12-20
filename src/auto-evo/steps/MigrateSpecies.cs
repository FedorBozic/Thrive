namespace AutoEvo;

using System;
using System.Collections.Generic;
using Xoshiro.PRNG32;

/// <summary>
///   Step that generates species migrations for each species
/// </summary>
/// <remarks>
///   <para>
///     This doesn't change the miche trees as this only scores the readonly miche trees.
///     That's why this can run concurrently with <see cref="ModifyExistingSpecies"/>. This also means that
///     migrations are determined based on the miche trees before mutations were added to them.
///   </para>
/// </remarks>
public class MigrateSpecies : IRunStep
{
    private readonly Species species;
    private readonly PatchMap map;
    private readonly WorldGenerationSettings worldSettings;
    private readonly SimulationCache cache;
    private readonly Random random;
    private readonly ResourceCompetition competition = new();

    public MigrateSpecies(Species species, PatchMap map, WorldGenerationSettings worldSettings, SimulationCache cache,
        long seed)
    {
        this.species = species;
        this.cache = cache;
        this.map = map;
        this.worldSettings = worldSettings;

        random = new XoShiRo128starstar(seed);
    }

    public int TotalSteps => 1;

    public bool CanRunConcurrently => true;

    internal bool FractionalMigration { get; init; } = true;

    public bool RunStep(RunResults results)
    {
        // Player has a separate GUI to control their migrations purposefully so auto-evo doesn't do it automatically
        if (species.PlayerSpecies)
            return true;

        // To limit species migrations to the actual limit, we need to pick random patches to try to migrate from
        // to ensure all patches have a chance to eventually send some population
        int attemptsLeft = worldSettings.AutoEvoConfiguration.MoveAttemptsPerSpecies;

        var sourcePatches = new List<Patch>();

        // To prevent generating duplicate migrations this needs to remember target patches. This limitation is a
        // data model limitation where a single target patch cannot have a species migrate to it form multiple patches
        // at once.
        var usedTargets = new HashSet<Patch>();

        foreach (var patch in map.Patches.Values)
        {
            if (!patch.SpeciesInPatch.ContainsKey(species))
                continue;

            sourcePatches.Add(patch);
        }

        sourcePatches.Shuffle(random);

        // To not randomly pick the same adjacent patch multiple times as a migration target
        var shuffledNeighbours = new List<Patch>();

        foreach (var patch in sourcePatches)
        {
            if (attemptsLeft <= 0)
            {
                // Stop checking once all attempts are used up even if there are still patches this species is in
                break;
            }

            var population = patch.GetSpeciesSimulationPopulation(species);

            if (FractionalMigration && species is MicrobeSpecies ?
                patch.GetSpeciesDensity(species) <= 0 : population < Constants.AUTO_EVO_MINIMUM_MOVE_POPULATION)
            {
                continue;
            }

            // First try all empty neighbor patches in random order
            shuffledNeighbours.Clear();
            foreach (var adjacent in patch.Adjacent)
            {
                if (adjacent.SpeciesInPatch.Count < 1)
                {
                    shuffledNeighbours.Add(adjacent);
                }
            }

            shuffledNeighbours.Shuffle(random);

            // Try to generate a migration. If successful, do not try non-empty target patches.
            if (GenerateMigrations(results, shuffledNeighbours, usedTargets, patch, population, ref attemptsLeft))
                continue;

            // Try all non-empty neighbor patches in random order
            shuffledNeighbours.Clear();
            foreach (var adjacent in patch.Adjacent)
            {
                // Don't waste calculation time or migration attempts on migrating to patches the species is already in
                if (adjacent.SpeciesInPatch.ContainsKey(species))
                    continue;

                if (adjacent.SpeciesInPatch.Count > 0)
                {
                    shuffledNeighbours.Add(adjacent);
                }
            }

            shuffledNeighbours.Shuffle(random);

            GenerateMigrations(results, shuffledNeighbours, usedTargets, patch, population, ref attemptsLeft);
        }

        return true;
    }

    private bool GenerateMigrations(RunResults results, List<Patch> shuffledNeighbours, HashSet<Patch> usedTargets,
        Patch patch, long population, ref int attemptsLeft)
    {
        foreach (var target in shuffledNeighbours)
        {
            // Skip checking population send to the same patch multiple times
            if (usedTargets.Contains(target))
                continue;

            --attemptsLeft;

            // We get a readonly copy of the miche tree to avoid hitting into a problem where a species mutation
            // generation was just processing the patch and ended up modifying it
            var targetMiche = results.GetReadOnlyMicheForPatch(target);

            bool strict = worldSettings.AutoEvoConfiguration.StrictNicheCompetition;
            double delivery = HabitatWater.Delivery(patch.BiomeType, target.BiomeType);
            double departure = 0;
            double support = 0;
            long moveAmount;
            long supported;
            long accepted;
            if (FractionalMigration && species is MicrobeSpecies)
            {
                departure = patch.GetSpeciesDensity(species) * SpeciesMigration.DispersalFraction;
                double arrival = departure * delivery;
                support = competition.ArrivalSupport(species, arrival, target, targetMiche, cache, strict);
                moveAmount = PopulationDynamics.RepresentativeSample(arrival);
                supported = PopulationDynamics.RepresentativeSample(support);

                // Ignore concentrations below the absolute tolerance of the renewal calculation.
                accepted = arrival > 1e-12 && support >= arrival ? moveAmount : 0;
            }
            else
            {
                // Legacy microbe control and later stages still select a random number of individuals.
                moveAmount = (long)random.Next(population * Constants.AUTO_EVO_MINIMUM_MOVE_POPULATION_FRACTION,
                    population * Constants.AUTO_EVO_MAXIMUM_MOVE_POPULATION_FRACTION);
                accepted = competition.SizeMigration(species, moveAmount, target, targetMiche, cache,
                    strict, out supported, species is MicrobeSpecies ? patch.DensityPerMember(species) * delivery : 1);
            }

            if (results.Accounting is { } accounting)
            {
                lock (accounting.DispersalTrials)
                {
                    accounting.DispersalTrials.Add(new
                    {
                        species.ID,
                        From = patch.ID,
                        To = target.ID,
                        Count = moveAmount,
                        Supported = supported,
                        Accepted = accepted,
                        ArrivalDensity = departure * delivery,
                        SupportedDensity = support,
                        Tolerance = species is MicrobeSpecies cell ?
                            MicrobeEnvironmentalToleranceCalculations.CalculateTotalToleranceScore(cell, target.Biome) :
                            (double?)null,
                        Metabolic = targetMiche.Children.Count > 0 &&
                            targetMiche.Children[0].Pressure is MetabolicStabilityPressure stability ?
                            cache.GetPressureScore(stability, target, species) : (float?)null,
                        Viable = accepted > 0,
                    });
                }
            }

            if (accepted > 0)
            {
                results.AddMigrationResultForSpecies(species, new SpeciesMigration(patch, target, accepted)
                {
                    DepartureLimit = departure,
                });
                usedTargets.Add(target);

                // Only one migration per patch
                return true;
            }

            if (attemptsLeft <= 0)
                break;
        }

        return false;
    }
}
