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
    // Append after all ordinary shortlists. No draw, attempt or shortlist slot is taken from
    // another mutation. A widely distributed carrier still gets only one extra candidate.
    public static void OfferRemovals(CladeCommunity[] sites, double mp, List<RunResults.PossibleSpecies> proposals)
    {
        if (mp < Constants.ORGANELLE_REMOVE_COST)
            return;

        var origins = new Dictionary<MicrobeSpecies, (Patch Patch, double Density)>();
        foreach (var site in sites)
        {
            foreach (var cell in site.Cells)
            {
                if (cell.Identity is MicrobeSpecies parent && cell.Opening > origins.GetValueOrDefault(parent).Density)
                    origins[parent] = (site.Patch, cell.Opening);
            }
        }

        // Use the densest opening patch (lowest ID on a tie), with all its occupied habitats.
        foreach (var (parent, origin) in origins)
        {
            if (CladeMutations.WithoutInjector(parent) is not { } design)
                continue;

            proposals.Add(new RunResults.PossibleSpecies(design, new(origin.Patch, 0),
                RunResults.NewSpeciesType.FillNiche, parent) { GuaranteedRemoval = true });
        }
    }

    public void Generate(CladeCommunity site, CladeRules rules, SimulationConfiguration config,
        Action<MicrobeSpecies, MicrobeSpecies>? observeProposal = null, ExtraMutationSearch? extra = null)
    {
        var patch = site.Patch;
        var settings = rules.Strategies;
        var profile = config.Results.Accounting == null ? null :
            new PopulationAccounting.MutationProfile(patch.ID, site.Cells.Count)
            {
                Habitats = site.Habitats.Select(h => new PopulationAccounting.HabitatSearch(h.Habitat.Name)).ToArray(),
            };
        long start = Stopwatch.GetTimestamp();
        long seed = WorldSeed.Derive(config.SelectionSeed, WorldSeed.Domain.AutoEvoModifySpecies, patch.ID);
        var random = new XoShiRo256starstar(seed);
        var cache = new SimulationCache(config.WorldSettings);
        var candidates = new List<Proposal>();
        var searches = site.Habitats.Select((h, index) => new Search(index, h.Site, AvailableSources(h.Site),
            h.Site.Cells.Sum(c => c.Opening),
            new CladeMutations(h.Site.Patch, cache, global, random, seed, exhaustive)))
            .ToArray();
        var residents = Enumerable.Range(0, site.Cells.Count).OrderBy(i => site.Cells[i].Identity.ID).ToList();
        residents.Shuffle(random);
        double mp = Constants.BASE_MUTATION_POINTS * config.WorldSettings.AIMutationMultiplier;
        int remaining = settings.MaxAttemptsPerPatch;
        var supplements = extra is { WithinBudget: false } ? extra : null;
        var allocation = extra?.Allocation;
        var pending = allocation == null ? null : new List<(LocalMenu Menu, RemovalAllocation.Slot Slot)>();

        // Split the attempt budget fairly, using a seeded order for the remainder. Empty
        // categories drop out of the draw. An unsuccessful operation still costs one attempt.
        for (int i = 0; i < residents.Count && (remaining > 0 || supplements != null); ++i)
        {
            int index = residents[i];
            if (site.Cells[index].Design is not MicrobeSpecies parent)
                continue;

            var additional = supplements?.Attempts.Where(a => a.Patch == patch.ID && a.Parent == parent.ID).ToArray();
            if (remaining == 0 && additional is not { Length: > 0 })
                continue;

            // Take turns among this lineage's occupied habitats. The seeded order decides
            // the remainder when there are fewer attempts than opportunities.
            var menus = new List<LocalMenu>();
            foreach (var search in searches)
            {
                var local = search.Site.Cells[index];
                if (local.Opening <= 0)
                    continue;

                menus.Add(new LocalMenu(search, local,
                    Menu(local, rules, search.Available, search.Site.Cells, search.Density)));
            }

            if (menus.Count > 1)
                menus.Shuffle(random);

            int attempts = Math.Min(settings.AttemptsPerClade, (int)Math.Ceiling((double)remaining /
                (residents.Count - i)));
            int cursor = 0;
            while (attempts > 0 && menus.Count > 0)
            {
                cursor %= menus.Count;
                var menu = menus[cursor];
                var search = menu.Search;
                bool repair = !menu.Tried && settings.ATPRepairRounds > 0 && menu.Resident.NetATP < 0;
                var plan = repair ? null : Draw(menu.Categories, random);
                if (!repair && plan == null)
                {
                    menus.RemoveAt(cursor);
                    continue;
                }

                menu.Tried = true;
                ++cursor;
                --attempts;
                --remaining;
                bool sequence = plan?.Type == MutationPlan.Operation.Sequence;
                if (profile != null)
                {
                    ++profile.Attempts;
                    ++profile.Habitats[search.Index].Attempts;
                    if (sequence)
                        ++profile.CompositeAttempts;
                }

                int draw = settings.MaxAttemptsPerPatch - remaining;
                if (allocation?.Reserve(parent, patch.ID, search.Index, draw, plan, random) is { } slot)
                {
                    pending!.Add((menu, slot));
                    continue;
                }

                // The patch RNG has no later draws once either cap is reached on the last
                // resident. Spend this attempt once, even if the deletion fails local screening.
                ExtraMutationSearch.Trial? redirected = null;
                if (extra is { WithinBudget: true, Allocation: null } &&
                    (remaining == 0 || (attempts == 0 && i == residents.Count - 1)))
                {
                    redirected = extra.Redirect(parent, patch.ID, search.Index, plan, config.SelectionSeed, mp);
                }

                var child = redirected?.Design;
                if (redirected == null)
                {
                    var proposal = repair ?
                        search.Actions.RestoreEnergy(menu.Resident, search.Site, rules, mp, profile) :
                        search.Actions.TryPlan(parent, plan!, mp);
                    child = proposal?.Species as MicrobeSpecies;
                }

                if (child != null)
                    Evaluate(menu, parent, child, draw, sequence, redirected);
            }

            // Continue each selected habitat's menu without replacement. The two arms share
            // the ordinary shortlist cap and local viability test, even on a failed extra draw.
            if (additional != null)
            {
                foreach (var attempt in additional)
                {
                    var search = searches[attempt.Habitat];
                    var menu = menus.FirstOrDefault(m => m.Search == search);
                    var child = ExtraCandidate(parent, attempt, menu, cache, rules, mp);
                    if (child == null)
                        continue;

                    attempt.Design = child;
                    var trial = new CladeBudget(child, child, search.Site.Patch, cache, rules, search.Site.Resources,
                        search.Site.Cells);
                    double rate = search.Site.ReplacementRate(search.Site.Cells[index], trial);
                    if (rate <= 0)
                        continue;

                    attempt.Viable = true;
                    candidates.Add(new Proposal(parent, child, rate, CladeRules.Divergence(parent, child) > 0,
                        search.Index, attempt));
                }
            }

            cache.Clear();
        }

        if (allocation != null)
        {
            // Wait for all patches. Only execute the chosen operation in each reserved slot.
            // Restore the original order before breaking ties on the ordinary shortlist.
            long elapsed = Stopwatch.GetTimestamp() - start;
            allocation.FinishPatches.Add(() =>
            {
                long resumed = Stopwatch.GetTimestamp();
                foreach (var (menu, slot) in pending!)
                {
                    var child = slot.Trial?.Design ?? menu.Search.Actions.TryPlan(slot.Species, slot.Plan, mp,
                        slot.SliderStart)?.Species as MicrobeSpecies;
                    if (child != null)
                        Evaluate(menu, slot.Species, child, slot.Draw, false, slot.Trial);
                }

                candidates.Sort((a, b) => a.Draw.CompareTo(b.Draw));
                Shortlist(config, patch, settings, candidates, profile, resumed - elapsed);
            });
            return;
        }

        Shortlist(config, patch, settings, candidates, profile, start);

        void Evaluate(LocalMenu menu, MicrobeSpecies parent, MicrobeSpecies child, int draw, bool sequence,
            ExtraMutationSearch.Trial? redirected)
        {
            var search = menu.Search;
            observeProposal?.Invoke(parent, child);
            if (profile != null)
            {
                ++profile.Generated;
                if (GainsInjector(parent, child))
                    ++profile.InjectorProposals;

                if (child.ArmorPoints > parent.ArmorPoints)
                    ++profile.ArmorProposals;

                if (sequence)
                    ++profile.CompositeCandidates;
            }

            bool structural = CladeRules.Divergence(parent, child) > 0;
            if (parent.PlayerSpecies && !structural)
                return;

            var trial = new CladeBudget(child, child, search.Site.Patch, cache, rules, search.Site.Resources,
                search.Site.Cells);
            double rate = search.Site.ReplacementRate(menu.Resident, trial);
            if (profile != null && structural && GainsInjector(child, parent))
                profile.InjectorRemovals.Add(new(parent.ID, rate > 0, redirected != null));

            if (rate > 0)
            {
                redirected?.Viable = true;
                candidates.Add(new Proposal(parent, child, rate, structural, search.Index, redirected, draw));
            }
        }
    }

    private static void Shortlist(SimulationConfiguration config, Patch patch, EvolutionaryStrategies settings,
        List<Proposal> candidates, PopulationAccounting.MutationProfile? profile, long start)
    {
        // Give each lineage a chance to improve and to diversify before spending the rest of
        // the shortlist on additional alternatives. The final decision tests the entire range.
        var shortlisted = candidates.GroupBy(p => (p.Parent, p.Structural, p.HabitatIndex))
            .SelectMany(g => g.OrderByDescending(p => p.Rate).Select((p, rank) => (Proposal: p, Rank: rank)))
            .OrderBy(x => x.Rank).ThenByDescending(x => x.Proposal.Rate).Take(settings.ShortlistSize);
        foreach (var (proposal, _) in shortlisted)
        {
            proposal.Extra?.Shortlisted = true;
            proposal.Child.UpdateInitialCompounds();
            proposal.Child.OnEdited();
            config.Results.AddPossibleMutation(proposal.Child, new(patch, 0), RunResults.NewSpeciesType.FillNiche,
                proposal.Parent, habitatIndex: proposal.HabitatIndex);
            if (profile != null)
            {
                ++profile.Shortlisted;
                ++profile.Habitats[proposal.HabitatIndex].Shortlisted;
                if (GainsInjector(proposal.Parent, proposal.Child))
                    ++profile.InjectorShortlisted;

                if (proposal.Child.ArmorPoints > proposal.Parent.ArmorPoints)
                    ++profile.ArmorShortlisted;
            }
        }

        if (profile != null)
        {
            profile.SearchMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            config.Results.Accounting!.MutationProfiles.Add(profile);
        }
    }

    private static bool GainsInjector(MicrobeSpecies parent, MicrobeSpecies child)
    {
        var system = SimulationParameters.Instance.GetOrganelleType("contractileInjector");
        return CommonMutationFunctions.FindSystem(child, system) >= 0 &&
            CommonMutationFunctions.FindSystem(parent, system) < 0;
    }

    private static HashSet<Source> AvailableSources(CladeCommunity site)
    {
        var sources = new HashSet<Source>();
        foreach (var (_, supply) in site.Resources.Sources)
        {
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

    private MicrobeSpecies? ExtraCandidate(MicrobeSpecies parent, ExtraMutationSearch.Trial attempt, LocalMenu? menu,
        SimulationCache cache, CladeRules rules, double mp)
    {
        if (global.ExtraSearch == ExtraMutationSearch.Treatment.Removal)
        {
            attempt.Operation = "RemoveSystem";
            return CladeMutations.WithoutSystem(parent, attempt.Target);
        }

        if (menu == null)
        {
            attempt.Operation = "Exhausted";
            return null;
        }

        var random = new XoShiRo256starstar(attempt.Seed);
        var site = menu.Search.Site;
        var actions = new CladeMutations(site.Patch, cache, global, random, attempt.Seed, exhaustive);
        bool repair = !menu.Tried && rules.Strategies.ATPRepairRounds > 0 && menu.Resident.NetATP < 0;
        menu.Tried = true;
        var plan = repair ? null : Draw(menu.Categories, random);
        attempt.Operation = repair ? "RestoreEnergy" : plan?.Type.ToString() ?? "Exhausted";
        var candidate = repair ? actions.RestoreEnergy(menu.Resident, site, rules, mp, null) :
            plan == null ? null : actions.TryPlan(parent, plan, mp);
        if (candidate is not { Species: MicrobeSpecies child })
            return null;

        // Only the original attempts can supply a new injector, including transfers and
        // composite plans. Charge this slot without a reroll to preserve the original odds.
        if (!GainsInjector(parent, child))
            return child;

        attempt.ExcludedInjector = true;
        return null;
    }

    private readonly record struct Proposal(MicrobeSpecies Parent, MicrobeSpecies Child, double Rate,
        bool Structural, int HabitatIndex, ExtraMutationSearch.Trial? Extra = null, int Draw = 0);

    private sealed record Search(int Index, CladeCommunity Site, HashSet<Source> Available, double Density,
        CladeMutations Actions);

    private sealed record LocalMenu(Search Search, CladeBudget Resident, Category[] Categories)
    {
        public bool Tried { get; set; }
    }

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
