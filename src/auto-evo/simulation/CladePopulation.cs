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
    internal enum AdaptationBarrier
    {
        Divergence,
        Viability,
        NewNiche,
        Survival,
    }

    public static void Simulate(SimulationConfiguration config, GameWorld world, CladeRules rules,
        SimulationCache cache, List<Species> residents)
    {
        var results = config.Results;
        results.ResourceUse.CladeFlux = true;
        results.PopulationPatchCount = world.Map.Patches.Count;
        var global = config.CladeCache ?? world.AutoEvoGlobalCache;
        PopulationAccounting.AllocationProfile? profile = null;
        if (results.Accounting != null)
        {
            profile = new PopulationAccounting.AllocationProfile();
            results.Accounting.Allocation = profile;
            results.Accounting.PreyRecovery = global.PreyRecovery;
            results.Accounting.LegacyInjectorRecovery = global.LegacyInjectorRecovery;
            results.Accounting.MetabolicInjector = global.MetabolicInjector;
            results.Accounting.CarbohydrateReserves = !global.DisableCarbohydrateReserves;
        }

        long start = profile == null ? 0 : Stopwatch.GetTimestamp();
        var patches = world.Map.Patches.Values.OrderBy(p => p.ID).ToArray();
        var communities = new Dictionary<Patch, CladeCommunity>();
        foreach (var patch in patches)
        {
            // A single-patch survey still shares incoming flux with occupied neighbouring patches.
            var community = new CladeCommunity(patch, cache, rules, global, profile,
                distribution: MarineChemistry.Distribute(world, patch));
            communities.Add(patch, community);
            foreach (var resident in residents)
            {
                double opening = results.GetPopulationInPatch(resident, patch);
                if (opening > 0)
                    community.Add(resident, resident, opening);
            }
        }

        if (profile != null)
            profile.SetupMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;

        var timer = Stopwatch.StartNew();
        var water = new HabitatWater(world, patches, true);
        var ordered = patches.Select(p => communities[p]).ToArray();
        CladeAdaptations? adaptations = null;
        if (config.MutationSearch != null || results.GetPossibleSpeciesList().Count > 0)
        {
            foreach (var site in ordered)
                site.PrepareHabitats(world);

            SupplyWater(water, patches, ordered, true, profile);
            if (profile != null)
                profile.OpeningWaterMs = timer.Elapsed.TotalMilliseconds;

            ExtraMutationSearch? extra = null;
            if (config.MutationSearch != null && global.ExtraSearch != ExtraMutationSearch.Treatment.None)
            {
                extra = new ExtraMutationSearch(global.ExtraSearch, rules.Strategies.AttemptsPerClade,
                    config.SelectionSeed, Constants.BASE_MUTATION_POINTS * config.WorldSettings.AIMutationMultiplier,
                    ordered);
                results.Accounting?.ExtraSearch = extra;
            }

            foreach (var site in ordered)
            {
                if (site.Cells.Count == 0)
                    continue;

                site.Allocate();

                // Keep the habitat and mutation timers disjoint for the laboratory.
                timer.Stop();
                config.MutationSearch?.Generate(site, rules, config, extra: extra);
                timer.Start();
            }

            // The default and its lab comparisons need all paid draws before any patch shortlists.
            if (extra?.Allocation is { } allocation)
            {
                timer.Stop();
                allocation.Complete(extra.Attempts);
                timer.Start();
            }

            if (profile != null)
                profile.OpeningAllocationMs = timer.Elapsed.TotalMilliseconds - profile.OpeningWaterMs;

            start = Stopwatch.GetTimestamp();
            var candidates = results.GetPossibleSpeciesList();
            if (global.GuaranteeInjectorRemoval && config.MutationSearch != null)
            {
                CladeMutationSearch.OfferRemovals(ordered,
                    Constants.BASE_MUTATION_POINTS * config.WorldSettings.AIMutationMultiplier, candidates);
            }

            var proposals = candidates.OrderBy(p => p.GuaranteedRemoval)
                .ThenBy(p => p.InitialPopulationInPatches.Key.ID).ToArray();
            candidates.Clear();
            adaptations = SelectAdaptations(communities, proposals, rules, retry: global.RetryFailedSplits,
                observe: results.Accounting != null);
            if (adaptations.Winners.Count > 0)
            {
                ApplyReplacements(adaptations);
                SupplyWater(water, patches, ordered, true, profile);
            }

            if (profile != null)
            {
                profile.AdaptationMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                start = Stopwatch.GetTimestamp();
            }

            foreach (var (patch, community) in communities)
            {
                var random = new XoShiRo256starstar(WorldSeed.Derive(config.SelectionSeed,
                    WorldSeed.Domain.AutoEvoModifySpecies, patch.ID));
                community.SelectFounder(proposals, random);
                adaptations.ObserveFounder(community);
            }

            if (profile != null)
                profile.FounderMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }

        // Recheck only after the simultaneous solution. If a founder loses its role, restore its
        // parent and solve again so a rejected user cannot intercept another patch's incoming flux.
        start = Stopwatch.GetTimestamp();
        int pass;
        bool rejected;
        do
        {
            if (profile != null)
                ++profile.Solves;

            foreach (var community in ordered)
                community.PrepareHabitats(world);

            pass = Solve(water, patches, ordered, profile);
            rejected = false;
            foreach (var community in ordered)
                rejected |= community.RejectUnsupportedFounder();

            // Retry only after every provisional founder has survived the joint allocation.
            // Winners strictly improve and founders can only drop out. Never redraw vacancies.
            if (!rejected && adaptations != null && adaptations.Retry(ordered))
            {
                ApplyReplacements(adaptations);
                rejected = true;
            }
        }
        while (rejected);

        adaptations?.Publish(results, ordered);
        results.ResourceUse.RecordFluxSolve(pass, timer.Elapsed.TotalMilliseconds);
        if (profile != null)
        {
            profile.SolveMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            start = Stopwatch.GetTimestamp();
        }

        foreach (var (patch, community) in communities)
        {
            if (community.Cells.Count == 0 || (config.PatchesToRun.Count > 0 && !config.PatchesToRun.Contains(patch)))
                continue;

            CladeCensus.Publish(community, config);
        }

        if (profile != null)
            profile.PublishMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;

        void ApplyReplacements(CladeAdaptations selection)
        {
            // Use a fresh mapping so indirect prey and habitat scores cannot cross solve contexts.
            var replacements = new Dictionary<Species, Species>(ReferenceEqualityComparer.Instance);
            foreach (var (parent, winner) in selection.Winners)
                replacements.Add(parent, winner.Design);

            cache.SetSpeciesReplacements(replacements);
            for (int i = 0; i < ordered.Length; ++i)
            {
                var current = ordered[i];
                if (!current.Cells.Any(c => c.Design != cache.ResolveSpecies(c.Identity)))
                    continue;

                var updated = current.WithReplacements();
                updated.PrepareHabitats(world);
                ordered[i] = communities[current.Patch] = updated;
            }
        }
    }

    internal static void SupplyWater(HabitatWater water, Patch[] patches, CladeCommunity[] sites, bool trial,
        PopulationAccounting.AllocationProfile? profile)
    {
        var supply = new WaterSupply(water, patches, sites, profile);
        for (int i = 0; i < sites.Length; ++i)
            supply.Apply(sites[i], i, trial && sites[i].Cells.Count > 0);
    }

    internal static int Solve(HabitatWater water, Patch[] patches, CladeCommunity[] ordered,
        PopulationAccounting.AllocationProfile? profile)
    {
        SupplyWater(water, patches, ordered, false, profile);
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
                var occupied = ordered.Select(site => site.Uses(Compound.Phosphates)).ToArray();
                var fallback = water.DailyFlux(Compound.Phosphates, patches, occupied);
                if (profile != null)
                    ++profile.DailyFluxCalls;

                for (int i = 0; i < ordered.Length; ++i)
                {
                    ordered[i].Supply[Compound.Phosphates] = fallback[i];
                    ordered[i].Allocate();
                }

                pass = -1;
                break;
            }
        }

        return pass;
    }

    // A local improvement becomes the representative everywhere. Compare density-weighted rates
    // across the original range and never sacrifice a viable population for an adaptation elsewhere.
    internal static CladeAdaptations SelectAdaptations(Dictionary<Patch, CladeCommunity> communities,
        RunResults.PossibleSpecies[] proposals, CladeRules rules,
        Dictionary<Species, AdaptationBarrier>? barriers = null, bool retry = false, bool observe = false)
    {
        var selection = new CladeAdaptations(retry, observe);
        foreach (var family in proposals.GroupBy(p => p.ParentSpecies))
        {
            if (family.Key is not MicrobeSpecies { PlayerSpecies: false } parent)
                continue;

            var range = new List<(Patch Patch, CladeCommunity Site, CladeBudget Cell, double Area, double Fraction)>();
            foreach (var (patch, community) in communities)
            {
                int index = community.Cells.FindIndex(c => c.Identity == parent);
                if (index < 0)
                    continue;

                double opening = community.Cells[index].Opening;
                double fraction = PopulationDynamics.MinorityDensity(opening) / opening;
                foreach (var (habitat, site) in community.Habitats)
                {
                    var cell = site.Cells[index];
                    if (cell.Opening > 0)
                        range.Add((patch, site, cell, habitat.Area, fraction));
                }
            }

            if (range.Count == 0)
                continue;

            foreach (var proposal in family)
            {
                if (proposal.Species is not MicrobeSpecies design)
                    continue;

                int points = CladeRules.Divergence(parent, design);
                if (points >= rules.DivergenceThreshold)
                {
                    barriers?[design] = AdaptationBarrier.Divergence;
                    selection.Consider(proposal, range[0].Patch, 0, false, AdaptationBarrier.Divergence);
                    continue;
                }

                double gain = 0;
                bool newNiche = false;
                AdaptationBarrier? barrier = null;
                foreach (var (_, site, current, area, fraction) in range)
                {
                    var next = site.Evaluate(parent, design);
                    if ((current.Fitness > 0 && next.Fitness <= 0) || current.Routes.Any(r => !next.Uses(r.Source)))
                    {
                        barrier = AdaptationBarrier.Viability;
                        gain = 0;
                        break;
                    }

                    if (!newNiche && points > 0 && points + 1 == rules.DivergenceThreshold &&
                        site.TrialSplit(current, next, fraction))
                    {
                        barrier = AdaptationBarrier.NewNiche;
                        newNiche = true;
                        if (!retry)
                        {
                            gain = 0;
                            break;
                        }

                        // The minority trial wrote local density and awards. Score a fresh
                        // full-density replacement against the same unmodified opening census.
                        next = site.Evaluate(parent, design);
                    }

                    double rate = site.ReplacementRate(current, next);
                    if (current.Survivors > 0 && rate <= 0)
                    {
                        barrier = AdaptationBarrier.Survival;
                        gain = 0;
                        break;
                    }

                    gain += (rate - current.SelectionRate) * current.Opening * area;
                }

                if (barrier.HasValue)
                    barriers?[design] = barrier.Value;

                selection.Consider(proposal, range[0].Patch, gain, newNiche, barrier);
            }
        }

        return selection;
    }

    /// <summary>
    ///   Shared exposure for one census. Calculate first-user flux only for patches that actually
    ///   receive a trial. The final population solve uses the simultaneous budgets unchanged.
    /// </summary>
    internal sealed class WaterSupply
    {
        private readonly List<(Compound Compound, bool[] Occupied, double[] Flux)> budgets = new();
        private readonly HabitatWater water;
        private readonly Patch[] patches;
        private readonly PopulationAccounting.AllocationProfile? profile;

        public WaterSupply(HabitatWater water, Patch[] patches, CladeCommunity[] sites,
            PopulationAccounting.AllocationProfile? profile)
        {
            this.water = water;
            this.patches = patches;
            this.profile = profile;
            foreach (var compound in HabitatResources.Compounds)
            {
                var occupied = sites.Select(site => site.Uses(compound)).ToArray();
                budgets.Add((compound, occupied, water.DailyFlux(compound, patches, occupied)));
                if (profile != null)
                    ++profile.DailyFluxCalls;
            }
        }

        public void Apply(CladeCommunity site, int index, bool trial)
        {
            foreach (var (compound, occupied, flux) in budgets)
            {
                double available = flux[index];
                if (trial && !occupied[index])
                {
                    // Only this hypothetical first user competes with the real opening community.
                    occupied[index] = true;
                    available = water.DailyFlux(compound, patches, occupied)[index];
                    occupied[index] = false;
                    if (profile != null)
                        ++profile.DailyFluxCalls;
                }

                site.Supply[compound] = available;
            }
        }
    }
}
