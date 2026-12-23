namespace AutoEvo;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Xoshiro.PRNG64;
using Source = EcologicalNiche.Source;

/// <summary>
///   Seeded search over the opening community. The population step has already measured the
///   residents' diets and provisional water supply. Only shortlisted designs enter split trials.
/// </summary>
internal sealed class CladeMutationSearch(AutoEvoGlobalCache global, bool exhaustive)
{
    public void Generate(CladeCommunity site, CladeRules rules, SimulationConfiguration config)
    {
        var patch = site.Patch;
        var settings = rules.Strategies;
        var profile = config.Results.Accounting == null ? null :
            new PopulationAccounting.MutationProfile(patch.ID, site.Cells.Count);
        long start = Stopwatch.GetTimestamp();
        long seed = WorldSeed.Derive(config.SelectionSeed, WorldSeed.Domain.AutoEvoModifySpecies, patch.ID);
        var random = new XoShiRo256starstar(seed);
        var cache = new SimulationCache(config.WorldSettings);
        var actions = new CladeMutations(patch, cache, global, random, seed, exhaustive);
        var candidates = new List<Proposal>();
        var available = AvailableSources(site, cache);
        var residents = site.Cells.OrderBy(c => c.Identity.ID).ToList();
        residents.Shuffle(random);
        double density = residents.Sum(c => c.Opening);
        double mp = Constants.BASE_MUTATION_POINTS * config.WorldSettings.AIMutationMultiplier;
        int remaining = settings.MaxAttemptsPerPatch;

        // Split the attempt budget fairly, using a seeded order for the remainder. Empty
        // categories drop out of the draw. An unsuccessful operation still costs one attempt.
        for (int i = 0; i < residents.Count && remaining > 0; ++i)
        {
            var resident = residents[i];
            if (resident.Design is not MicrobeSpecies parent)
                continue;

            var menu = Menu(resident, rules, available, residents, density);
            int attempts = Math.Min(settings.AttemptsPerClade, (int)Math.Ceiling((double)remaining /
                (residents.Count - i)));
            for (int j = 0; j < attempts; ++j)
            {
                bool repair = j == 0 && settings.ATPRepairRounds > 0 && resident.NetATP < 0;
                var plan = repair ? null : Draw(menu, random);
                if (!repair && plan == null)
                    break;

                --remaining;
                bool sequence = plan?.Type == MutationPlan.Operation.Sequence;
                if (profile != null)
                {
                    ++profile.Attempts;
                    if (sequence)
                        ++profile.CompositeAttempts;
                }

                var proposal = repair ? actions.RestoreEnergy(resident, site, rules, mp, profile) :
                    actions.TryPlan(parent, plan!, mp);
                if (proposal is not { Species: MicrobeSpecies child })
                    continue;

                if (profile != null)
                {
                    ++profile.Generated;
                    if (sequence)
                        ++profile.CompositeCandidates;
                }

                bool structural = CladeRules.Divergence(parent, child) > 0;
                if (parent.PlayerSpecies && !structural)
                    continue;

                var trial = new CladeBudget(child, child, patch, cache, rules, site.Leaves);
                if (trial.Fitness > 0)
                    candidates.Add(new Proposal(parent, child, trial.Fitness, structural));
            }

            cache.Clear();
        }

        // Give each lineage a chance to improve and to diversify before spending the rest of
        // the shortlist on additional alternatives. The final decision uses the shared pools.
        var shortlisted = candidates.GroupBy(p => (p.Parent, p.Structural))
            .SelectMany(g => g.OrderByDescending(p => p.Fitness).Select((p, rank) => (Proposal: p, Rank: rank)))
            .OrderBy(x => x.Rank).ThenByDescending(x => x.Proposal.Fitness).Take(settings.ShortlistSize);
        foreach (var (proposal, _) in shortlisted)
        {
            proposal.Child.UpdateInitialCompounds();
            proposal.Child.OnEdited();
            config.Results.AddPossibleMutation(proposal.Child, new(patch, 0), RunResults.NewSpeciesType.FillNiche,
                proposal.Parent);
            if (profile != null)
                ++profile.Shortlisted;
        }

        if (profile != null)
        {
            profile.SearchMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            config.Results.Accounting!.MutationProfiles.Add(profile);
        }
    }

    private static HashSet<Source> AvailableSources(CladeCommunity site, SimulationCache cache)
    {
        var sources = new HashSet<Source>();
        foreach (var leaf in site.Leaves)
        {
            var supply = ResourceSupply.Read(leaf.Pressure, site.Patch, cache);
            if (supply.Available <= 0)
                continue;

            if (supply.IsPrey && site.Cells.Count < 2)
                continue;

            sources.Add(EcologicalNiche.Classify(supply, Compound.Invalid));
            if (supply.Compound != Compound.Sunlight)
                continue;

            if (site.Supply.GetValueOrDefault(Compound.Iron) > 0)
                sources.Add(Source.Photoferrotrophy);
            if (site.Supply.GetValueOrDefault(Compound.Hydrogensulfide) > 0)
                sources.Add(Source.SulfidePhototrophy);
        }

        return sources;
    }

    private static Category[] Menu(CladeBudget cell, CladeRules rules, HashSet<Source> available,
        List<CladeBudget> residents, double density)
    {
        var settings = rules.Strategies;
        var universal = new Category(settings.UniversalWeight);
        var specialise = new Category(settings.SpecialisationWeight);
        var expand = new Category(settings.ExpansionWeight);
        var explore = new Category(settings.ExplorationWeight);
        universal.Add(settings.Universal, 1);
        explore.Add(settings.Exploration, 1);
        foreach (var (id, niche) in rules.Niches)
        {
            if (cell.Niches.Contains(id))
            {
                specialise.Add(niche.Strategies, niche.Priority);
                continue;
            }

            // A new entrant need not hold the niche, nor already have its systems. Only the
            // opportunity is required here. Measure the 30% criterion in the actual split trial.
            if (!niche.Criteria.EnergyShares.All(s => s.Sources.Any(available.Contains)))
                continue;

            int target = niche.Target(density);
            int members = residents.Count(c => c.Niches.Contains(id));
            double vacancy = target > members ? 1 - members / (double)target : 0;
            expand.Add(niche.Strategies, niche.Priority * (1 + settings.VacancyBoost * vacancy));
        }

        return [universal, specialise, expand, explore];
    }

    private static MutationPlan? Draw(Category[] menu, Random random)
    {
        double total = 0;
        foreach (var category in menu)
            total += category.Weight;

        if (total <= 0)
            return null;

        double roll = random.NextDouble() * total;
        foreach (var category in menu)
        {
            roll -= category.Weight;
            if (roll < 0)
                return category.Take(random);
        }

        return null;
    }

    private readonly record struct Proposal(MicrobeSpecies Parent, MicrobeSpecies Child, double Fitness,
        bool Structural);

    private sealed class Category(double weight)
    {
        private readonly List<(MutationPlan Plan, double Weight)> plans = new();

        public double Weight => plans.Count > 0 ? weight : 0;

        public void Add(MutationPlan[] strategies, double priority)
        {
            // Adding more recipes to a role should not by itself make that role more probable.
            double total = strategies.Sum(plan => plan.Weight);
            foreach (var plan in strategies)
                plans.Add((plan, priority * plan.Weight / total));
        }

        public MutationPlan Take(Random random)
        {
            double roll = random.NextDouble() * plans.Sum(p => p.Weight);
            int i = 0;
            while (i < plans.Count - 1 && (roll -= plans[i].Weight) >= 0)
                ++i;

            var plan = plans[i].Plan;
            plans.RemoveAt(i);
            return plan;
        }
    }
}
