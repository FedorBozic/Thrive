namespace AutoEvo;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Xoshiro.PRNG32;

/// <summary>
///   Step that generates species migrations for each species
/// </summary>
/// <remarks>
///   <para>
///     All offers use pre-mutation residents. Clade steps reuse a serial trial workspace. The legacy
///     comparison only scores readonly trees and can run concurrently with <see cref="ModifyExistingSpecies"/>.
///   </para>
/// </remarks>
public class MigrateSpecies : IRunStep
{
    private readonly Species species;
    private readonly PatchMap map;
    private readonly WorldGenerationSettings worldSettings;
    private readonly SimulationCache cache;
    private readonly Random random;
    private ResourceCompetition? competition;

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

    public bool CanRunConcurrently => Trials == null;

    internal CladeTrials? Trials { get; init; }

    internal bool FractionalMigration { get; init; } = true;

    private ResourceCompetition LegacyCompetition => competition ??= new ResourceCompetition();

    public bool RunStep(RunResults results)
    {
        // Player has a separate GUI to control their migrations purposefully so auto-evo doesn't do it automatically
        if (species.PlayerSpecies)
            return true;

        long start = results.Accounting == null ? 0 : Stopwatch.GetTimestamp();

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

            if (population <= PopulationDynamics.Resolution)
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

        if (results.Accounting is { } accounting)
        {
            double elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            lock (accounting.DispersalTrials)
                accounting.MigrationMs += elapsed;
        }

        return true;
    }

    private bool GenerateMigrations(RunResults results, List<Patch> shuffledNeighbours, HashSet<Patch> usedTargets,
        Patch patch, double population, ref int attemptsLeft)
    {
        foreach (var target in shuffledNeighbours)
        {
            // Skip checking population send to the same patch multiple times
            if (usedTargets.Contains(target))
                continue;

            --attemptsLeft;

            // Only the comparison and later stages need the pre-mutation copy of the tree.
            var trials = Trials;
            var tree = trials == null ? results.GetReadOnlyMicheForPatch(target) : null;
            bool strict = worldSettings.AutoEvoConfiguration.StrictNicheCompetition;
            double delivery = species is MicrobeSpecies ? HabitatWater.Delivery(patch.BiomeType, target.BiomeType) : 1;
            double departureLimit = 0;
            double moveAmount;
            double supported;
            double accepted;
            var observations = results.Accounting != null && trials != null ? new List<CladeTrials.Arrival>() : null;
            if (species is MicrobeSpecies microbe && (trials != null || FractionalMigration))
            {
                moveAmount = population * SpeciesMigration.DispersalFraction;
                double arrival = moveAmount * delivery;
                if (trials != null)
                {
                    // Any sustainable foothold can establish. Convert the destination's capacity
                    // back to a departure so application charges only the necessary source cells.
                    supported = trials.ArrivalSupport(microbe, target, arrival, observations);
                    accepted = supported > PopulationDynamics.Resolution && double.IsFinite(supported) ?
                        Math.Min(moveAmount, supported / delivery) : 0;
                }
                else
                {
                    // Keep the original full-cohort screen for the miche comparison.
                    supported = LegacyCompetition.ArrivalSupport(species, arrival, target, tree!, cache, strict);
                    accepted = arrival > PopulationDynamics.Resolution && supported >= arrival ? moveAmount : 0;
                }

                departureLimit = accepted;
            }
            else
            {
                // Variable dispersal control. Test the delivered concentration, then charge the source.
                moveAmount = population * random.Next(Constants.AUTO_EVO_MINIMUM_MOVE_POPULATION_FRACTION,
                    Constants.AUTO_EVO_MAXIMUM_MOVE_POPULATION_FRACTION);
                accepted = LegacyCompetition.SizeMigration(species, moveAmount * delivery, target, tree!, cache,
                    strict, out supported) / delivery;
            }

            if (results.Accounting is { } accounting)
            {
                double? metabolic = observations?.Sum(h => h.Area * h.Metabolic);
                if (tree != null && tree.Children.Count > 0 &&
                    tree.Children[0].Pressure is MetabolicStabilityPressure stability)
                {
                    metabolic = cache.GetPressureScore(stability, target, species);
                }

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
                        ArrivalDensity = moveAmount * delivery,
                        SupportedDensity = supported,
                        Habitats = observations,
                        Tolerance = observations?.Sum(h => h.Area * h.Tolerance) ?? (species is MicrobeSpecies cell ?
                            MicrobeEnvironmentalToleranceCalculations.CalculateTotalToleranceScore(cell, target.Biome) :
                            (double?)null),
                        Metabolic = metabolic,
                        Viable = accepted > 0,
                    });
                }
            }

            if (accepted > 0)
            {
                results.AddMigrationResultForSpecies(species, new SpeciesMigration(patch, target, accepted)
                {
                    DepartureLimit = departureLimit,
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
