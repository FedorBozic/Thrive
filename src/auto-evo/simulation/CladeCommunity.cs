namespace AutoEvo;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

/// <summary>
///   Local allocation in cells/µL. A clade gets one claim per pool regardless of its previous
///   abundance or the number of enzymes that use the pool. Only realised support is withdrawn.
/// </summary>
internal sealed class CladeCommunity(Patch patch, SimulationCache cache, CladeRules rules, AutoEvoGlobalCache global,
    PopulationAccounting.AllocationProfile? profile = null, bool migration = false,
    MarineChemistry.Distribution? distribution = null, HabitatResources? sample = null,
    Dictionary<Species, double>? neighbours = null)
{
    public readonly PatchResources Resources = new(patch, cache, global, migration, distribution, sample, neighbours,
        rules.SecondsPerDay);
    public readonly List<CladeBudget> Cells = new();
    public readonly Dictionary<Compound, double> Supply = new();
    public readonly List<(HabitatResources Habitat, CladeCommunity Site)> Habitats = new();

    private readonly ResourceCompetition competition = new();
    private readonly Dictionary<Species, CladeBudget> consumers = new(ReferenceEqualityComparer.Instance);
    private readonly List<Award> awards = new();
    private readonly Dictionary<Compound, double> weights = new();
    private readonly Dictionary<string, double> vacancies = new();
    private RunResults.PossibleSpecies? founder;

    public Patch Patch => patch;
    public IReadOnlyList<Award> Awards => awards;
    public RunResults.PossibleSpecies? Founder => founder;

    public CladeBudget Evaluate(Species identity, Species design)
    {
        long start = profile == null ? 0 : Stopwatch.GetTimestamp();
        var budget = new CladeBudget(identity, design, patch, cache, rules, Resources);
        if (profile != null)
        {
            ++profile.Budgets;
            profile.BudgetMs += Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }

        return budget;
    }

    public void Add(Species identity, Species design, double opening)
    {
        var budget = Evaluate(identity, design);
        budget.Opening = opening;
        Cells.Add(budget);
    }

    // A migrant brings its own cohort. A discovery tests a minority of an existing lineage.
    // Only opening residents are prey. Neither trial needs a niche vacancy or structural change.
    public double TrialCapacity(MicrobeSpecies design, double density, CladeBudget? donor)
    {
        if (density <= 0)
            return 0;

        var candidate = Evaluate(design, design);
        if (candidate.Fitness <= 0)
            return 0;

        Preview(candidate, density, donor, false);
        return candidate.Capacity;
    }

    // Test the same minority that a split would introduce. Leave the resident memberships
    // at their original values so a candidate cannot create its own vacancy by displacing a rival.
    public bool TrialSplit(CladeBudget parent, CladeBudget child, double? fraction = null)
    {
        double density = fraction * parent.Opening ?? PopulationDynamics.MinorityDensity(parent.Opening);
        if (child.Fitness <= 0 || density <= PopulationDynamics.Resolution)
            return false;

        Preview(child, density, parent, true);
        return child.Niches.Count > 0 && rules.CanSplit(parent, child);
    }

    public void SelectFounder(RunResults.PossibleSpecies[] proposals, Random random)
    {
        if (Cells.Count == 0 || !proposals.Any(p => p.InitialPopulationInPatches.Key == patch))
            return;

        // Measure vacancies before a minority can displace a resident. Preserve one overflow
        // draw and one founding cohort per patch, regardless of the number of local samples.
        Allocate();
        bool overflow = random.NextDouble() < rules.OverflowProbability;
        double best = 0;
        for (int i = 0; i < Habitats.Count; ++i)
        {
            var (habitat, site) = Habitats[i];
            site.MeasureVacancies(overflow);
            foreach (var proposal in proposals)
            {
                if (proposal.InitialPopulationInPatches.Key != patch ||
                    (proposal.HabitatIndex is { } origin && origin != i))
                {
                    continue;
                }

                int index = Cells.FindIndex(c => c.Identity == proposal.ParentSpecies);
                if (index < 0 || Cells[index].Opening <= PopulationDynamics.Resolution * 4)
                    continue;

                var parent = site.Cells[index];
                if (parent.Opening <= 0 || (proposal.Species is MicrobeSpecies candidate &&
                    Cells.Any(c => c.Design is MicrobeSpecies resident &&
                        CladeRules.Divergence(resident, candidate) == 0)))
                {
                    continue;
                }

                var child = site.Evaluate(proposal.Species, proposal.Species);
                double fraction = PopulationDynamics.MinorityDensity(Cells[index].Opening) / Cells[index].Opening;
                if (!site.TrialSplit(parent, child, fraction) ||
                    habitat.Area * child.Capacity <= PopulationDynamics.Resolution)
                {
                    continue;
                }

                // A role can only contribute its own local vacancy, diet and fitness together.
                foreach (var id in child.Niches)
                {
                    double score = site.vacancies.GetValueOrDefault(id) * child.Fitness;
                    if (score <= best)
                        continue;

                    best = score;
                    founder = proposal with { HabitatIndex = i, FounderNiche = id };
                }
            }
        }

        if (founder is not { } chosen)
            return;

        var donor = Cells.First(c => c.Identity == chosen.ParentSpecies);
        var selected = Evaluate(chosen.Species, chosen.Species);
        selected.Opening = PopulationDynamics.MinorityDensity(donor.Opening);
        donor.Opening -= selected.Opening;
        MutationLogicFunctions.NameNewSpecies(random, chosen.Species, chosen.ParentSpecies);
        Cells.Add(selected);

        // Rebuild the local openings with the same fraction of the parent that was tried.
        if (Habitats[0].Site != this)
            Habitats.Clear();
    }

    // Prepare the same detached water, donors and local openings for search, independent
    // trials and final settlement. An empty migration destination still needs its partition.
    public void PrepareHabitats(GameWorld world)
    {
        if ((Cells.Count == 0 && !migration) || Habitats.Count > 0)
            return;

        var habitats = HabitatResources.Partition(world, patch);
        if (habitats.Length == 1 && habitats[0].UsesPatchConditions(patch))
        {
            Habitats.Add((habitats[0], this));
            return;
        }

        var sources = MarineChemistry.Sources(patch);
        var openings = new (Species Original, double[]? Shares)[Cells.Count];
        for (int i = 0; i < Cells.Count; ++i)
        {
            // A split partitions the parent's opening distribution. A migration, player
            // adjustment or editor replacement may have changed the patch total since then.
            var cell = Cells[i];
            var original = founder is { } trial && cell.Identity == trial.Species ? trial.ParentSpecies :
                patch.SpeciesInPatch.Keys.FirstOrDefault(s => cache.ResolveSpecies(s) == cell.Design) ?? cell.Identity;
            openings[i] = (original, MicrobeSpawnHabitats.Shares(patch, original.ID, sources.Habitats));
        }

        var densities = new double[Cells.Count];
        var nearby = new Dictionary<Species, double>(Cells.Count);
        var liveWater = distribution ?? MarineChemistry.Distribute(world, patch);
        for (int h = 0; h < habitats.Length; ++h)
        {
            var habitat = habitats[h];
            int index = habitat.Name == null ? 0 : h + 1;
            var weights = habitat.SpawnWeights(sources);
            var view = habitat.CreateView(patch);
            nearby.Clear();
            for (int i = 0; i < Cells.Count; ++i)
            {
                var cell = Cells[i];
                var (original, shares) = openings[i];
                densities[i] = cell.Opening;
                double exposure = 1;
                if (shares != null)
                {
                    // Keep the ecological opening in its own habitat. A shared water sample
                    // can also be drained by cells on the other side of the boundary.
                    densities[i] *= shares[index] / habitat.Area;
                    exposure = 0;
                    for (int j = 0; j < shares.Length; ++j)
                        exposure += weights[j] * shares[j];
                }

                nearby[cell.Design] = nearby.GetValueOrDefault(cell.Design) + cell.Opening * exposure;
                if (cell.Identity != founder?.Species)
                    view.SpeciesInPatch[original] = densities[i];
            }

            var local = new CladeCommunity(view, cache, rules, global, profile, migration, liveWater, habitat, nearby);
            for (int i = 0; i < Cells.Count; ++i)
                local.Add(Cells[i].Identity, Cells[i].Design, densities[i]);

            Habitats.Add((habitat, local));
        }
    }

    public bool Uses(Compound compound)
    {
        return Habitats.Count == 0 ? Cells.Any(c => c.Uses(compound)) :
            Habitats.Any(h => h.Site.Cells.Any(c => c.Uses(compound)));
    }

    public void ProjectSupply()
    {
        foreach (var (habitat, site) in Habitats)
        {
            if (site == this)
                continue;

            foreach (var (compound, amount) in Supply)
                site.Supply[compound] = amount * habitat.Water[compound].Enrichment;
        }
    }

    public void Allocate()
    {
        if (Habitats.Count == 0)
        {
            AllocateResources();
            return;
        }

        ProjectSupply();
        foreach (var (_, site) in Habitats)
            site.AllocateResources();
    }

    public bool RejectUnsupportedFounder()
    {
        if (founder is not { HabitatIndex: { } origin, FounderNiche: { } niche } trial)
            return false;

        int index = Cells.FindIndex(c => c.Identity == trial.ParentSpecies);
        var (habitat, site) = Habitats[origin];
        var child = site.Cells[^1];
        if (habitat.Area * (child.Capacity - child.Killed) > PopulationDynamics.Resolution &&
            child.Niches.Contains(niche) && rules.CanSplit(site.Cells[index], child))
        {
            return false;
        }

        // A failed split cannot dilute any resident's share, spend stock or claim a permanent ID.
        Cells[index].Opening += Cells[^1].Opening;
        Cells.RemoveAt(Cells.Count - 1);
        Habitats.Clear();
        founder = null;
        return true;
    }

    private void MeasureVacancies(bool overflow)
    {
        vacancies.Clear();
        double density = Cells.Sum(c => c.Opening);
        foreach (var (id, niche) in rules.Niches)
        {
            int target = niche.Target(density);
            int count = Cells.Count(c => c.Niches.Contains(id));
            if (count < target)
            {
                vacancies[id] = niche.Priority * (1 - count / (double)target);
            }
            else if (overflow)
            {
                vacancies[id] = 0.01 * niche.Priority;
            }
        }
    }

    private void Preview(CladeBudget candidate, double density, CladeBudget? donor, bool measureNiches)
    {
        double opening = donor?.Opening ?? 0;
        candidate.Opening = density;
        if (donor != null)
            donor.Opening -= density;

        Cells.Add(candidate);
        try
        {
            AllocateResources(candidate, measureNiches);
        }
        finally
        {
            Cells.RemoveAt(Cells.Count - 1);
            if (donor != null)
                donor.Opening = opening;
        }
    }

    private void AllocateResources(CladeBudget? candidate = null, bool measureNiches = true)
    {
        long start = profile == null ? 0 : Stopwatch.GetTimestamp();
        awards.Clear();
        weights.Clear();
        foreach (var cell in Cells)
        {
            cell.Primary = cell.Food = cell.ExposedPopulation = 0;
            if (candidate == null || candidate == cell)
            {
                cell.Energy.Clear();
                cell.Niches.Clear();
            }
        }

        AllocatePrimary();
        if (profile != null)
        {
            ++profile.Allocations;
            if (candidate != null)
                ++profile.SplitTrials;

            profile.PrimaryMs += Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            start = Stopwatch.GetTimestamp();
        }

        AllocateFood();
        if (profile != null)
        {
            profile.FoodMs += Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            start = Stopwatch.GetTimestamp();
        }

        if (!measureNiches)
            return;

        // Use the same realised energy as Publish, including glucose and unclassified sources.
        foreach (var award in awards)
        {
            var cell = award.Cell;
            if (candidate != null && candidate != cell)
                continue;

            var source = EcologicalNiche.Classify(award.Supply, award.Donor);
            double energy = award.Density * cell.UsedFraction * cell.Cost;
            cell.Energy[source] = cell.Energy.GetValueOrDefault(source) + energy;
        }

        foreach (var cell in Cells)
        {
            if (candidate == null || candidate == cell)
                MatchNiches(cell, cell.Capacity);
        }

        if (profile != null)
            profile.MembershipMs += Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    private void MatchNiches(CladeBudget cell, double capacity)
    {
        if (capacity <= PopulationDynamics.Resolution || cell.Design is not MicrobeSpecies design)
            return;

        double total = cell.Energy.Values.Sum();
        foreach (var (id, niche) in rules.Niches)
        {
            if (niche.Criteria.Matches(design, cell.Energy, total, patch.Biome))
                cell.Niches.Add(id);
        }
    }

    private void AllocatePrimary()
    {
        foreach (var (compound, _) in Supply)
            weights[compound] = Cells.Where(c => c.Uses(compound)).Sum(c => c.Fitness);

        foreach (var cell in Cells)
        {
            if (cell.Fitness <= 0)
                continue;

            cell.NitrogenLimit = cell.Nitrogen > 0 ? Share(Compound.Ammonia, cell) / cell.Nitrogen :
                double.PositiveInfinity;
            cell.PhosphorusLimit = Share(Compound.Phosphates, cell) / cell.Phosphorus;
        }

        for (int i = 0; i < Resources.Sources.Count; ++i)
        {
            var supply = Resources.Sources[i].Supply;
            var compound = supply.Compound;
            bool molecular = Resources.Water.ContainsKey(compound);
            if ((supply.Chunk != null && compound != Compound.Radiation) ||
                compound is Compound.Invalid or Compound.Glucose)
            {
                continue;
            }

            weights.TryAdd(compound, Cells.Where(c => c.Uses(compound)).Sum(c => c.Fitness));
            int start = awards.Count;
            double converted = 0;
            foreach (var cell in Cells)
            {
                if (cell.Fitness <= 0)
                    continue;

                double density = 0;
                foreach (var route in cell.Routes)
                {
                    if (route.Source != compound)
                        continue;

                    double amount = molecular ? double.PositiveInfinity :
                        supply.Available * cell.Fitness / weights[compound] *
                        cell.Fraction(route, compound) / cell.Cost;
                    if (route.Need > 0)
                    {
                        amount = Math.Min(amount, Share(route.Donor, cell) *
                            cell.Fraction(route, route.Donor) / route.Need);
                    }

                    if (amount <= 0 || !double.IsFinite(amount))
                        continue;

                    density += amount;
                    awards.Add(new Award(i, supply, cell, amount, route.Donor, route.Need));
                }

                cell.Primary += density;
                converted += density * cell.Cost;
            }

            if (!molecular)
                continue;

            // Report the equivalent energy of a donor after conversion by the competing cells.
            // MaxWithdrawal is zero because these withdrawals use molecular units directly.
            supply = supply with { Available = (float)converted, MaxWithdrawal = 0 };
            for (int j = start; j < awards.Count; ++j)
                awards[j] = awards[j] with { Supply = supply };
        }
    }

    private double Share(Compound compound, CladeBudget cell)
    {
        return weights[compound] > 0 ? Supply[compound] * cell.Fitness / weights[compound] : 0;
    }

    private void AllocateFood()
    {
        competition.Opening.Clear();
        consumers.Clear();
        foreach (var cell in Cells)
        {
            consumers[cell.Design] = cell;
            competition.Opening[cell.Design] = cell.Opening;
        }

        competition.PrepareFood(Resources, patch, cache);

        // Freeze prey eligibility before any hunting awards. No catch can fund another catch.
        bool hunting = false;
        long preyStart = 0;

        // PatchResources always lists all other food before prey.
        for (int i = 0; i < competition.Supplies.Count; ++i)
        {
            int index = competition.SourceIndices[i];
            var supply = competition.Supplies[i];
            if (supply.Prey is { } prey)
            {
                if (!hunting)
                {
                    if (profile != null)
                        preyStart = Stopwatch.GetTimestamp();

                    foreach (var cell in Cells)
                        cell.ExposedPopulation = Math.Min(cell.Opening, cell.Capacity);

                    hunting = true;
                }

                if (!consumers.TryGetValue(prey, out var victim))
                    continue;

                supply = ResourceSupply.FromPrey(prey, victim.ExposedPopulation);
            }
            else if (supply.Organic == null && supply.Compound != Compound.Glucose &&
                supply.Chunk == null && Resources.Sources[index].Pressure is not EndosymbiosisPressure)
            {
                continue;
            }

            if (supply.Compound == Compound.Radiation || supply.Available <= 0)
                continue;

            competition.ScoreFood(Resources, index, supply, patch, cache, consumers);
            foreach (var claim in competition.Claims)
            {
                if (claim.Energy <= 0)
                    continue;

                var cell = consumers[claim.Species];
                double density = claim.Energy / (double)cell.Cost;
                cell.Food += density;
                awards.Add(new Award(index, supply, cell, density, Compound.Invalid, 0, claim.RunoffOnly));
            }
        }

        if (profile != null && hunting)
            profile.PreyMs += Stopwatch.GetElapsedTime(preyStart).TotalMilliseconds;
    }

    internal readonly record struct Award(int Index, ResourceSupply Supply, CladeBudget Cell, double Density,
        Compound Donor, double Need, bool Runoff = false);
}
