using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using AutoEvo;

/// <summary>
///   One frozen clade census from a lab checkpoint. No advancement, founder, dispersal, resource
///   settlement or mutation is committed. Replace only the focal carrier in each independent trial.
/// </summary>
internal static class InjectorReplay
{
    public static void Write(string path, GameWorld world, int generation, bool disableHeat,
        PreyNutrient.Recovery recovery = PreyNutrient.Recovery.Combined, bool legacyInjectorRecovery = false,
        bool fixedInjectorEnergy = false, bool disableCarbohydrateReserves = false)
    {
        var timer = Stopwatch.StartNew();
        var rules = CladeRules.For(world) ?? throw new InvalidDataException("Expected microbial clade flux");
        var global = new AutoEvoGlobalCache(world.WorldSettings)
        {
            DisableThermosynthesis = disableHeat,
            PreyRecovery = recovery,
            LegacyInjectorRecovery = legacyInjectorRecovery,
            FixedInjectorEnergy = fixedInjectorEnergy,
            DisableCarbohydrateReserves = disableCarbohydrateReserves,
        };
        var cache = new SimulationCache(world.WorldSettings);
        var residents = world.Map.FindAllSpeciesWithPopulation().ToList();
        var removals = residents.OfType<MicrobeSpecies>().Where(c => !c.PlayerSpecies && Armed(c))
            .ToDictionary(c => c, c => CladeMutations.WithoutInjector(c) ??
                throw new InvalidDataException("Expected a removable bacterial injector"));
        var patches = world.Map.Patches.Values.OrderBy(p => p.ID).ToArray();
        var communities = new Dictionary<Patch, CladeCommunity>();
        foreach (var patch in patches)
        {
            var site = new CladeCommunity(patch, cache, rules, global,
                distribution: MarineChemistry.Distribute(world, patch));
            communities.Add(patch, site);
            foreach (var resident in residents)
            {
                double opening = patch.GetSpeciesSimulationPopulation(resident);
                if (opening > 0)
                    site.Add(resident, resident, opening);
            }

            site.PrepareHabitats(world);
        }

        var water = new HabitatWater(world, patches, true);
        var ordered = patches.Select(p => communities[p]).ToArray();

        // The mutation screen uses provisional water and the ordinary next-turn search budget.
        // Test a guaranteed removal separately, without adding it to the actual shortlist.
        CladePopulation.SupplyWater(water, patches, ordered, true, null);
        long seed = WorldSeed.Derive(world.WorldSettings.Seed, WorldSeed.Domain.AutoEvoModifySpecies, generation + 1);
        var search = new CladeMutationSearch(global, false);
        var generated = new Dictionary<MicrobeSpecies, int>();
        var config = new SimulationConfiguration(world.WorldSettings.AutoEvoConfiguration, world.Map,
            world.WorldSettings) { SelectionSeed = seed };

        // Unarmed residents and distant patches compete for the same eight paid opportunities.
        var extra = new ExtraMutationSearch(global.ExtraSearch, rules.Strategies.AttemptsPerClade, seed,
            Constants.BASE_MUTATION_POINTS * world.WorldSettings.AIMutationMultiplier, ordered);
        foreach (var site in ordered)
        {
            if (site.Cells.Count == 0)
                continue;

            site.Allocate();
            search.Generate(site, rules, config, (parent, child) =>
            {
                if (removals.ContainsKey(parent) && !Armed(child))
                    generated[parent] = generated.GetValueOrDefault(parent) + 1;
            }, extra);
        }

        extra.Allocation!.Complete(extra.Attempts);
        var proposed = config.Results.GetPossibleSpeciesList().Where(p =>
            p.ParentSpecies is MicrobeSpecies parent && removals.ContainsKey(parent)).ToArray();
        var offered = proposed.Where(p => p.Species is MicrobeSpecies child && !Armed(child))
            .Select(p => p.ParentSpecies).ToHashSet();
        var winners = CladePopulation.SelectAdaptations(communities, proposed, rules).Winners;
        var alternatives = removals.Select(p => new RunResults.PossibleSpecies(p.Value, default,
            RunResults.NewSpeciesType.FillNiche, p.Key)).ToArray();
        var barriers = new Dictionary<Species, CladePopulation.AdaptationBarrier>(ReferenceEqualityComparer.Instance);
        var beneficial = CladePopulation.SelectAdaptations(communities, alternatives, rules, barriers).Winners;

        // The population comparison uses the settled water of the unchanged community. All
        // replacements compete for this same supply. Keep the results local to the trial.
        int passes = CladePopulation.Solve(water, patches, ordered, null);
        var observations = new List<object>();
        foreach (var community in ordered)
        {
            foreach (var (habitat, site) in community.Habitats)
            {
                foreach (var cell in site.Cells)
                {
                    if (cell.Identity is not MicrobeSpecies hunter || !removals.TryGetValue(hunter, out var stripped))
                        continue;

                    var silent = site.TrialReplacement(cell, hunter, true);
                    var removed = site.TrialReplacement(cell, stripped);
                    observations.Add(new
                    {
                        Patch = community.Patch.ID,
                        Habitat = habitat.Name,
                        habitat.Area,
                        hunter.ID,
                        cell.Opening,
                        Active = Measure(cell),
                        Silent = Measure(silent),
                        Removed = Measure(removed),
                        Recovery = Trace(site, cell, cache),
                    });
                }
            }
        }

        using var process = Process.GetCurrentProcess();
        var report = new
        {
            world.WorldSettings.Seed,
            Generation = generation,
            SearchSeed = seed,
            Patches = patches.Length,
            Passes = passes,
            Seconds = timer.Elapsed.TotalSeconds,
            PeakBytes = process.PeakWorkingSet64,
            Carriers = removals.Keys.OrderBy(c => c.ID).Select(c => new
            {
                c.ID,
                c.Population,
                c.Morphology.OrganicShare,
                c.Morphology.HydrolaseShare,
                RemovalWinsAlone = beneficial.ContainsKey(c),
                RemovalBarrier = barriers.TryGetValue(removals[c], out var barrier) ? barrier.ToString() :
                    beneficial.ContainsKey(c) ? null : "NoRateGain",
                RemovalProposals = generated.GetValueOrDefault(c),
                RemovalShortlisted = offered.Contains(c),
                RemovalSelected = winners.TryGetValue(c, out var winner) && !Armed(winner.Design),

                // Append a pure loss after ordinary proposals. The incumbent keeps a tie.
                RemovalWithOffer = (winners.TryGetValue(c, out var best) && !Armed(best.Design)) ||
                    (beneficial.TryGetValue(c, out var removal) && removal.Gain > best.Gain),
            }),
            Observations = observations,
        };
        using (var output = File.Create(path + ".tmp"))
            JsonSerializer.Serialize(output, report);

        File.Move(path + ".tmp", path, true);
    }

    internal static RecoveryBudget Trace(CladeCommunity site, CladeBudget cell, SimulationCache cache)
    {
        double kills = 0;
        double potential = 0;
        double accessible = 0;
        double processed = 0;
        double dissolved = 0;
        double particulate = 0;
        foreach (var award in site.Awards)
        {
            if (award.Cell != cell)
                continue;

            double energy = award.Density * cell.Cost;
            if (award.Injected > 0)
            {
                kills += award.Injected;
                double offered = award.Injected * (award.Spill?.Potential ?? award.Supply.EnergyPerKill);
                potential += offered;
                accessible += offered * (award.Spill?.Accessible ??
                    InjectorHunt.InterceptedFraction((MicrobeSpecies)cell.Design, award.Supply.Prey!, cache,
                        site.Resources));
                processed += energy;
            }
            else if (award.Supply.Organic is DissolvedOrganicPressure)
            {
                dissolved += energy * cell.UsedFraction;
            }
            else if (award.Supply.Organic is ParticulateOrganicPressure)
            {
                particulate += energy * cell.UsedFraction;
            }
        }

        // Hold contacts, other awards, operating cost and incoming deaths fixed. Extra energy
        // cannot exceed local nutrient support. This upper bound grants even inaccessible material.
        double without = cell.Primary + cell.Food - (processed > 0 ? processed / cell.Cost : 0);
        double full = without + (potential > 0 ? potential / cell.Cost : 0);
        return new RecoveryBudget(kills, potential, accessible, processed, processed * cell.UsedFraction,
            dissolved, particulate, Math.Max(0, cell.Capacity - without),
            Math.Max(0, Math.Min(full, cell.NutrientLimit) - cell.Capacity));
    }

    private static bool Armed(MicrobeSpecies cell)
    {
        return cell.Organelles.Any(o => o.Definition.PenetrationSlider != null);
    }

    private static object Measure(CladeBudget cell)
    {
        return new
        {
            cell.Capacity,
            cell.Killed,
            cell.InjectorKills,
            cell.Survivors,
            cell.Fitness,
            cell.FedFitness,
            cell.PreyNitrogen,
            cell.PreyPhosphorus,
            cell.SelectionRate,
            cell.Cost,
            cell.Mass,
            Shots = cell.Injector?.ShotsPerSecond ?? 0,
            Reassembly = cell.Injector?.ATPPerSecond ?? 0,
            Energy = cell.Capacity * cell.Cost,
            PreyEnergy = cell.PreySupport * cell.UsedFraction * cell.Cost,
            NutrientLimited = cell.UsedFraction is > 0 and < 1,
        };
    }

    internal readonly record struct RecoveryBudget(double Kills, double Potential, double Accessible,
        double Processed, double Realised, double Dissolved, double Particulate, double SupportFromRecovery,
        double FullRecoveryGain);
}
