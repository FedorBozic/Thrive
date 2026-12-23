namespace AutoEvo;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Xoshiro.PRNG64;

/// <summary>
///   Select one representative per lineage, then solve every occupied patch against the same
///   opening world. Only the accepted allocation can spend resources or change the census.
/// </summary>
internal static class CladePopulation
{
    private static readonly Compound[] Water =
    [
        Compound.Phosphates, Compound.Ammonia, Compound.Hydrogen, Compound.Hydrogensulfide, Compound.Iron,
    ];

    public static void Simulate(SimulationConfiguration config, GameWorld world, CladeRules rules,
        SimulationCache cache, List<Species> residents)
    {
        var results = config.Results;
        results.ResourceUse.CladeFlux = true;
        var patches = world.Map.Patches.Values.OrderBy(p => p.ID).ToArray();
        var communities = new Dictionary<Patch, CladeCommunity>();
        foreach (var patch in patches)
        {
            bool include = config.PatchesToRun.Count == 0 || config.PatchesToRun.Contains(patch);
            var community = new CladeCommunity(patch, cache, rules);
            communities.Add(patch, community);
            if (include)
            {
                results.GetModifiableMicheForPatch(patch).GetLeafNodes(community.Leaves);
            }
            else
            {
                // A single-patch survey still shares incoming flux with occupied neighbouring patches.
                var generator = new GenerateMiche(patch, cache, world.AutoEvoGlobalCache);
                generator.GenerateMicheTree(world.AutoEvoGlobalCache).GetLeafNodes(community.Leaves);
            }

            foreach (var resident in residents)
            {
                double opening = results.GetPopulationInPatch(resident, patch);
                if (opening > 0)
                    community.Add(resident, resident, opening);
            }
        }

        var proposals = results.GetPossibleSpeciesList().OrderBy(p => p.InitialPopulationInPatches.Key.ID).ToArray();
        results.GetPossibleSpeciesList().Clear();
        if (proposals.Length > 0)
        {
            var replacements = SelectAdaptations(communities, results, proposals, rules);
            cache.SetSpeciesReplacements(replacements);
            foreach (var (patch, community) in communities)
            {
                var random = new XoShiRo256starstar(WorldSeed.Derive(config.SelectionSeed,
                    WorldSeed.Domain.AutoEvoModifySpecies, patch.ID));
                community.SelectFounder(proposals, random);
            }
        }

        long start = Stopwatch.GetTimestamp();
        var water = new HabitatWater(world, patches, true);
        foreach (var compound in Water)
        {
            var occupied = patches.Select(p => communities[p].Cells.Any(c => c.Uses(compound))).ToArray();
            var flux = water.DailyFlux(compound, patches, occupied);
            for (int i = 0; i < patches.Length; ++i)
                communities[patches[i]].Supply[compound] = flux[i];
        }

        var ordered = patches.Select(p => communities[p]).ToArray();
        foreach (var community in ordered)
        {
            if (community.Cells.Count > 0)
                community.Allocate();
        }

        // Only trial allocations are repeated. Stocks, releases and catches are committed once.
        int pass = 1;
        while (water.RefinePhosphate(ordered, pass > 5))
        {
            if (++pass >= 64)
            {
                // Preserve the conservative simultaneous estimate in a pathological food web.
                Godot.GD.PushWarning("Clade phosphate allocation did not converge. Using full exposure.");
                var occupied = ordered.Select(site => site.Cells.Any(c => c.Fitness > 0)).ToArray();
                var fallback = water.DailyFlux(Compound.Phosphates, patches, occupied);
                for (int i = 0; i < ordered.Length; ++i)
                {
                    ordered[i].Supply[Compound.Phosphates] = fallback[i];
                    ordered[i].Allocate();
                }

                pass = -1;
                break;
            }
        }

        results.ResourceUse.RecordFluxSolve(pass, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        foreach (var (patch, community) in communities)
        {
            if (community.Cells.Count == 0 || (config.PatchesToRun.Count > 0 && !config.PatchesToRun.Contains(patch)))
                continue;

            community.Publish(config);
        }
    }

    // A local improvement becomes the representative everywhere. Compare density-weighted rates
    // across the original range and never sacrifice a viable population for an adaptation elsewhere.
    private static Dictionary<Species, Species> SelectAdaptations(Dictionary<Patch, CladeCommunity> communities,
        RunResults results, RunResults.PossibleSpecies[] proposals, CladeRules rules)
    {
        var replacements = new Dictionary<Species, Species>(ReferenceEqualityComparer.Instance);
        foreach (var family in proposals.GroupBy(p => p.ParentSpecies))
        {
            if (family.Key is not MicrobeSpecies { PlayerSpecies: false } parent)
                continue;

            var range = communities.Values.Where(p => p.Cells.Any(c => c.Identity == parent)).ToList();
            double best = 0;
            MicrobeSpecies? winner = null;
            foreach (var proposal in family)
            {
                if (proposal.Species is not MicrobeSpecies design ||
                    CladeRules.Divergence(parent, design) >= rules.DivergenceThreshold)
                {
                    continue;
                }

                double gain = 0;
                foreach (var patch in range)
                {
                    var current = patch.Cells.First(c => c.Identity == parent);
                    var next = patch.Evaluate(parent, design);
                    if ((current.Fitness > 0 && next.Fitness <= 0) || rules.CanSplit(current, next) ||
                        current.Routes.Any(r => !next.Uses(r.Source)))
                    {
                        gain = 0;
                        break;
                    }

                    gain += (next.Fitness - current.Fitness) * current.Opening;
                }

                if (gain > best)
                {
                    best = gain;
                    winner = design;
                }
            }

            if (winner == null)
                continue;

            replacements.Add(parent, winner);
            results.Accounting?.Rebind(winner, parent);
            results.AddMutationResultForSpecies(parent, winner, new KeyValuePair<Patch, double>(range[0].Patch, 0));
            foreach (var patch in range)
            {
                int index = patch.Cells.FindIndex(c => c.Identity == parent);
                var successor = patch.Evaluate(parent, winner);
                successor.Opening = patch.Cells[index].Opening;
                patch.Cells[index] = successor;
            }
        }

        return replacements;
    }
}
