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
    public readonly Dictionary<Compound, double> Supply = new();
    public readonly List<(HabitatResources Habitat, CladeCommunity Site)> Habitats = new();

    private readonly ResourceCompetition competition = new();
    private readonly Dictionary<Species, CladeBudget> consumers = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Compound, double> weights = new();
    private readonly Dictionary<string, double> vacancies = new();
    private List<Award> awards = new();
    private List<Award> trialAwards = new();
    private List<CladeBudget> trialCells = new();
    private RunResults.PossibleSpecies? founder;

    public Patch Patch => patch;
    public List<CladeBudget> Cells { get; private set; } = new();
    public IReadOnlyList<Award> Awards => awards;
    public RunResults.PossibleSpecies? Founder => founder;

    // A late replacement changes the resident design, not the already partitioned openings.
    // Preserve the donor link so the next solve can still reject and refund the minority.
    public CladeCommunity WithReplacements()
    {
        var updated = new CladeCommunity(patch, cache, rules, global, profile, distribution: distribution)
        {
            founder = Founder,
        };
        foreach (var cell in Cells)
            updated.Add(cell.Identity, cache.ResolveSpecies(cell.Identity), cell.Opening);

        return updated;
    }

    public CladeBudget Evaluate(Species identity, Species design, bool assembling = false)
    {
        long start = profile == null ? 0 : Stopwatch.GetTimestamp();
        var budget = new CladeBudget(identity, design, patch, cache, rules, Resources, assembling ? null : Cells);
        if (profile != null)
        {
            ++profile.Budgets;
            profile.BudgetMs += Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }

        return budget;
    }

    public void Add(Species identity, Species design, double opening)
    {
        var budget = Evaluate(identity, design, true);
        budget.Opening = opening;
        Cells.Add(budget);
    }

    // A migrant brings its own cohort. A discovery tests a minority of an existing lineage.
    // Each trial includes the applicant's own exposure, without changing the resident census.
    public double TrialCapacity(MicrobeSpecies design, double density, CladeBudget? donor)
    {
        if (density <= 0)
            return 0;

        var candidate = Evaluate(design, design);
        if (candidate.Fitness <= 0)
            return 0;

        Preview(candidate, density, donor, false);
        return candidate.Survivors;
    }

    // Diagnostics need the full allocation even when the selection shortcut would suffice.
    // The candidate's own fire can be suppressed independently of all other attackers.
    public CladeBudget TrialReplacement(CladeBudget parent, Species design, bool disableInjector = false)
    {
        var candidate = new CladeBudget(parent.Identity, design, patch, cache, rules, Resources, Cells,
            disableInjector);
        Preview(candidate, parent.Opening, parent, false, true);
        return candidate;
    }

    // Compare the candidate at exactly its parent's density. Skip the allocation when
    // neither side of any changed pair can attack and the parent has no hunting returns.
    public double ReplacementRate(CladeBudget parent, CladeBudget candidate)
    {
        if (candidate.Fitness <= 0)
            return 0;

        foreach (var other in Cells)
        {
            if (other == parent || other.Opening <= 0)
                continue;

            if (parent.Killed > 0 || parent.PreySupport > 0 || candidate.Injector != null ||
                other.Injector != null ||
                cache.GetPredationScore(candidate.Design, other.Design, patch.Biome, false) > 0 ||
                cache.GetPredationScore(other.Design, candidate.Design, patch.Biome, false) > 0)
            {
                Preview(candidate, parent.Opening, parent, false, true);
                return candidate.Survivors > 0 || parent.Survivors <= 0 ? candidate.SelectionRate : 0;
            }
        }

        return candidate.FedFitness;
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
                    habitat.Area * child.Survivors <= PopulationDynamics.Resolution)
                {
                    continue;
                }

                // A role can only contribute its own local vacancy, diet and fitness together.
                foreach (var id in child.Niches)
                {
                    double score = site.vacancies.GetValueOrDefault(id) * child.SelectionRate;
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
        // A rejected daughter may still compete in place and must retain its parent's name.
        trial.Species.Genus = trial.ParentSpecies.Genus;
        trial.Species.Epithet = trial.ParentSpecies.Epithet;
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

    private void Preview(CladeBudget candidate, double density, CladeBudget? donor, bool measureNiches,
        bool replace = false)
    {
        candidate.Opening = density;
        trialCells.Clear();
        foreach (var cell in Cells)
        {
            if (cell == donor && replace)
            {
                trialCells.Add(candidate);
                continue;
            }

            var copy = cell.TrialCopy();
            if (cell == donor)
                copy.Opening -= density;

            trialCells.Add(copy);
        }

        if (!replace)
            trialCells.Add(candidate);

        (Cells, trialCells) = (trialCells, Cells);
        (awards, trialAwards) = (trialAwards, awards);
        try
        {
            AllocateResources(candidate, measureNiches);
        }
        finally
        {
            (Cells, trialCells) = (trialCells, Cells);
            (awards, trialAwards) = (trialAwards, awards);
        }
    }

    private void AllocateResources(CladeBudget? candidate = null, bool measureNiches = true)
    {
        long start = profile == null ? 0 : Stopwatch.GetTimestamp();
        awards.Clear();
        weights.Clear();
        for (int i = 0; i < Cells.Count; ++i)
        {
            var cell = Cells[i];

            // Reprice resident weapons against the actual trial or split, including the
            // attacker's new ATP demand if a formerly impervious target has lost its wall.
            if (cell.Injector != null && cell != candidate)
            {
                var updated = Evaluate(cell.Identity, cell.Design);
                updated.Opening = cell.Opening;
                Cells[i] = cell = updated;
            }

            cell.Primary = cell.Food = cell.ImportedLoad = cell.ExposedPopulation = 0;
            cell.Killed = cell.InjectorKills = cell.Unrecovered = cell.PreySupport = cell.Meals = 0;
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
            if (award.Density <= 0 || (candidate != null && candidate != cell))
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

            double nitrogen = cell.Uses(Compound.Ammonia) ? Share(Compound.Ammonia, cell) / cell.Nitrogen :
                cell.Nitrogen > 0 ? 0 : double.PositiveInfinity;
            double phosphorus = cell.Uses(Compound.Phosphates) ? Share(Compound.Phosphates, cell) / cell.Phosphorus : 0;
            cell.BeginDiet(nitrogen, phosphorus);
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

        int firstFood = awards.Count;
        int firstPrey = competition.Supplies.Count;
        for (int i = 0; i < firstPrey; ++i)
        {
            int index = competition.SourceIndices[i];
            var supply = competition.Supplies[i];
            if (supply.Organic == null && supply.Compound != Compound.Glucose &&
                supply.Chunk == null && Resources.Sources[index].Pressure is not EndosymbiosisPressure)
            {
                continue;
            }

            if (supply.Compound != Compound.Radiation && supply.HasSupply)
                AllocateSource(index, supply);
        }

        // Share one processing and reserve limit across independent glucose, DOM and
        // hydrolysate claims before exposing the fed population to hunters.
        for (int i = firstFood; i < awards.Count; ++i)
        {
            var award = awards[i];
            var cell = award.Cell;
            if (!award.ImportedCarbon || cell.ImportedLoad <= cell.Opening)
                continue;

            double density = award.Density * (cell.Opening / cell.ImportedLoad);
            cell.Food -= award.Density - density;
            awards[i] = award with { Density = density };
        }

        // A catch cannot fund another catch, even when both cells are armed.
        long start = profile == null ? 0 : Stopwatch.GetTimestamp();
        competition.PreparePrey(Resources, Cells);
        int firstCatch = awards.Count;
        for (int i = firstPrey; i < competition.Supplies.Count; ++i)
        {
            var supply = competition.Supplies[i];
            if (supply.Available > 0)
                AllocateSource(competition.SourceIndices[i], supply);
        }

        // Share handling across actual kills after competition. No feeding can expose
        // more targets this turn. The control has already priced carbon in AllocateSource.
        if (!global.LegacyInjectorRecovery)
        {
            for (int i = firstCatch; i < awards.Count; ++i)
            {
                var award = awards[i];

                // A non-dividing attacker can remove prey but cannot claim dietary support.
                if (award.Injected <= 0 || award.Cell.Fitness <= 0)
                    continue;

                var hunter = award.Cell;
                var victim = consumers[award.Supply.Prey!];
                var meal = hunter.Injector!.Recover(victim, hunter.Meals / hunter.Opening, award.Supply.EnergyPerKill,
                    hunter.Cost, hunter.ImportedLoad / hunter.Opening);
                double density = award.Injected * meal.Energy * meal.Potential / hunter.Cost;
                hunter.Food += density;
                hunter.PreySupport += density;
                awards[i] = award with { Density = density, Spill = meal };
            }
        }

        // All prey supplies and competing claims are now frozen. A whole victim carries
        // the full growth recipe, including any nitrogen it fixed itself. Interception and
        // ingestion precede the hunter's use of each element, including carbon.
        if (global.PreyRecovery != PreyNutrient.Recovery.Energy && firstCatch < awards.Count)
        {
            for (int i = firstCatch; i < awards.Count; ++i)
            {
                var award = awards[i];
                var victim = consumers[award.Supply.Prey!];
                if ((global.PreyRecovery & PreyNutrient.Recovery.Nitrogen) != 0)
                    award.Cell.DietaryNitrogen.Offer(award.Nitrogen * victim.BodyNitrogen, award.Injected > 0);
                if ((global.PreyRecovery & PreyNutrient.Recovery.Phosphorus) != 0)
                    award.Cell.DietaryPhosphorus.Offer(award.Phosphorus * victim.BodyPhosphorus, award.Injected > 0);
            }

            foreach (var cell in Cells)
            {
                if (cell.PreySupport > 0 || cell.Meals > 0)
                    cell.ApplyDiet();
            }
        }

        // All diets now have their final nutrient ceilings. Conventional hunters take only
        // usable food. A lethal injection still removes the victim if none can be recovered.
        for (int i = firstCatch; i < awards.Count; ++i)
        {
            var award = awards[i];
            var victim = consumers[award.Supply.Prey!];
            double taken = award.Density * award.Cell.UsedFraction * award.Cell.Cost / award.Supply.EnergyPerKill;
            if (award.Injected > 0)
            {
                victim.InjectorKills += award.Injected;
                if (global.MetabolicInjector)
                    taken = award.Carbon * award.Cell.UsedFraction;

                victim.Unrecovered += Math.Max(0, award.Injected - taken);
                taken = award.Injected;
            }

            victim.Killed = Math.Min(award.Supply.Exposed, victim.Killed + taken);
        }

        if (profile != null)
            profile.PreyMs += Stopwatch.GetElapsedTime(start).TotalMilliseconds;

        void AllocateSource(int index, ResourceSupply supply)
        {
            competition.ScoreFood(Resources, index, supply, patch, cache, consumers);
            foreach (var claim in competition.Claims)
            {
                if (claim.Energy <= 0)
                    continue;

                var cell = consumers[claim.Species];
                double need = supply.Organic != null ? cell.OrganicNeed(supply) : 0;
                double density = claim.Energy / (need > 0 ? need : cell.Cost);
                cell.Food += density;
                if (supply.IsPrey)
                    cell.PreySupport += density;

                var award = new Award(index, supply, cell, density, Compound.Invalid, need, claim.RunoffOnly);
                cell.ImportedLoad += award.CarbonLoad;

                awards.Add(award);
            }

            foreach (var (hunter, kills, recovery) in competition.Injections)
            {
                hunter.Meals += kills;
                double density = kills * recovery * supply.EnergyPerKill / hunter.Cost;
                hunter.Food += density;
                hunter.PreySupport += density;
                awards.Add(new Award(index, supply, hunter, density, Compound.Invalid, 0, Injected: kills));
            }
        }
    }

    internal readonly record struct Award(int Index, ResourceSupply Supply, CladeBudget Cell, double Density,
        Compound Donor, double Need, bool Runoff = false, double Injected = 0, InjectorHunt.Meal? Spill = null)
    {
        public bool ImportedCarbon => Supply.Organic != null ||
            (Supply.Compound == Compound.Glucose && Cell.CloudThroughput > 0);

        // Free glucose is offered as energy per population step. Organics are priced in
        // cell-days. Compare fractions of the same enzyme capacity, never those raw amounts.
        public double CarbonLoad => Supply.Organic != null ? Density / Cell.CarbonThroughput :
            ImportedCarbon ? Density / Cell.CloudThroughput : 0;

        public double Recovered => Density * Cell.Cost / Supply.EnergyPerKill;
        public double Carbon => Spill is { } meal ? Injected * meal.Carbon :
            Recovered * OrganicMatterFlux.Reference.Ingestion;

        // Whole victim equivalents for each element, before clipping to the hunter's remaining needs.
        public double Nitrogen => Spill is { } meal ? Injected * meal.Nitrogen :
            Recovered * OrganicMatterFlux.Reference.Ingestion;
        public double Phosphorus => Spill is { } meal ? Injected * meal.Phosphorus :
            Recovered * OrganicMatterFlux.Reference.Ingestion;
    }
}
