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
    PopulationAccounting.AllocationProfile? profile = null, bool migration = false)
{
    public readonly PatchResources Resources = new(patch, cache, global, migration);
    public readonly List<CladeBudget> Cells = new();
    public readonly Dictionary<Compound, double> Supply = new();

    private readonly ResourceCompetition competition = new();
    private readonly Dictionary<Species, CladeBudget> consumers = new(ReferenceEqualityComparer.Instance);
    private readonly List<Award> awards = new();
    private readonly Dictionary<Compound, double> weights = new();
    private readonly Dictionary<string, double> vacancies = new();
    private RunResults.PossibleSpecies? founder;

    public Patch Patch => patch;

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
    public bool TrialSplit(CladeBudget parent, CladeBudget child)
    {
        if (child.Fitness <= 0 || parent.Opening <= PopulationDynamics.Resolution * 4)
            return false;

        Preview(child, PopulationDynamics.MinorityDensity(parent.Opening), parent, true);
        return child.Niches.Count > 0 && rules.CanSplit(parent, child);
    }

    public void SelectFounder(RunResults.PossibleSpecies[] proposals, Random random)
    {
        if (Cells.Count == 0 || !proposals.Any(p => p.InitialPopulationInPatches.Key == patch))
            return;

        AllocateResources();
        double density = Cells.Sum(c => c.Opening);
        bool overflow = random.NextDouble() < rules.OverflowProbability;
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

        double best = 0;
        CladeBudget? selected = null;
        foreach (var proposal in proposals)
        {
            if (proposal.InitialPopulationInPatches.Key != patch)
                continue;

            var parent = Cells.Find(c => c.Identity == proposal.ParentSpecies);
            if (parent == null || parent.Opening <= PopulationDynamics.Resolution * 4)
                continue;

            var child = Evaluate(proposal.Species, proposal.Species);
            if (child.Design is MicrobeSpecies candidate && Cells.Any(c => c.Design is MicrobeSpecies resident &&
                    CladeRules.Divergence(resident, candidate) == 0))
            {
                continue;
            }

            if (!TrialSplit(parent, child))
                continue;

            // Prefer the least filled eligible niche. The target is a pacing control, never a cull.
            double priority = child.Niches.Max(id => vacancies.GetValueOrDefault(id));

            if (priority * child.Fitness > best)
            {
                best = priority * child.Fitness;
                selected = child;
                founder = proposal;
            }
        }

        if (selected == null || founder is not { } chosen)
            return;

        var donor = Cells.First(c => c.Identity == chosen.ParentSpecies);
        selected.Opening = PopulationDynamics.MinorityDensity(donor.Opening);
        donor.Opening -= selected.Opening;
        MutationLogicFunctions.NameNewSpecies(random, chosen.Species, chosen.ParentSpecies);
        Cells.Add(selected);
    }

    public void Allocate()
    {
        AllocateResources();
    }

    public bool RejectUnsupportedFounder()
    {
        if (founder is not { } trial)
            return false;

        var donor = Cells.First(c => c.Identity == trial.ParentSpecies);
        var child = Cells[^1];
        if (child.Niches.Any(vacancies.ContainsKey) && rules.CanSplit(donor, child))
            return false;

        // A failed split cannot dilute any resident's share, spend stock or claim a permanent ID.
        donor.Opening += child.Opening;
        Cells.RemoveAt(Cells.Count - 1);
        founder = null;
        return true;
    }

    public void Publish(SimulationConfiguration config, GameWorld world)
    {
        var results = config.Results;
        var accounting = results.Accounting;
        var used = new Dictionary<Compound, double>();
        foreach (var group in awards.GroupBy(a => (a.Index, a.Supply)))
        {
            var (index, supply) = group.Key;
            var pressure = Resources.Sources[index].Pressure;
            double total = group.Select(a => a.Cell).Distinct().Sum(c => c.Fitness);
            double allocated = 0;
            var source = accounting == null ? null :
                new PopulationAccounting.Source(patch.ID, index + Resources.ReportOffset, pressure.GetType().Name,
                    supply);

            foreach (var award in group)
            {
                var cell = award.Cell;
                double density = award.Density * cell.UsedFraction;
                float energy = (float)(density * cell.Cost);
                if (energy <= 0)
                    continue;

                allocated += energy;
                bool photo = supply.Compound == Compound.Sunlight;
                if (award.Donor != Compound.Invalid)
                {
                    double consumption = density * award.Need;
                    used[award.Donor] = used.GetValueOrDefault(award.Donor) + consumption;
                    results.ResourceUse.RecordDonor(patch, award.Donor, consumption, photo);
                }

                double ironEnergy = photo && award.Donor == Compound.Iron ? energy : 0;
                source?.Awards.Add((cell.Identity, cell.Identity == founder?.Species, energy,
                    cell.Fitness, award.Density * cell.Cost, award.Runoff, ironEnergy, award.Donor,
                    density * award.Need));
            }

            if (config.CollectEnergyInformation)
            {
                // Keep the registered lineage as the prey, even if its temporary design won an adaptation.
                var preyIdentity = supply.Prey == null ? null : consumers[supply.Prey].Identity;

                // A mixed photosystem is still one light claim in the editor.
                foreach (var share in group.GroupBy(a => a.Cell))
                {
                    var cell = share.Key;
                    float energy = (float)(share.Sum(a => a.Density) * cell.UsedFraction * cell.Cost);
                    if (energy <= 0)
                        continue;

                    results.AddTrackedEnergyForSpecies(cell.Identity, patch, pressure, (float)cell.Fitness,
                        (float)total, energy, supply.Available, preyIdentity);
                }
            }

            if (supply.Prey is { } prey)
            {
                var victim = Cells.First(c => c.Design == prey);
                victim.Killed = Math.Min(supply.Exposed, allocated / supply.EnergyPerKill);
                if (source != null)
                {
                    source.Killed = victim.Killed;
                    source.PreyFounder = victim.Identity == founder?.Species;
                    source.Demand = group.Sum(a => a.Density * a.Cell.Cost);
                }
            }
            else if (allocated > 0)
            {
                // Molecular donors were charged above. Keep the existing organic reservoir transfers.
                results.ResourceUse.Record(patch, supply, allocated);
            }

            if (source != null && allocated > 0)
            {
                source.RecordCladeAccess(group.Sum(a => a.Density * a.Cell.Cost));
                accounting!.Sources.Add(source);
            }
        }

        foreach (var cell in Cells)
        {
            double density = Math.Max(0, cell.Capacity - cell.Killed);
            if (density <= PopulationDynamics.Resolution)
                density = 0;

            bool child = cell.Identity == founder?.Species;
            var flux = OrganicMatterFlux.Estimate(cell.Opening, density, cell.Killed, cell.Mass,
                OrganicMatterFlux.Reference, true);
            var identity = cell.Identity;
            float energy = (float)(cell.Capacity * cell.Cost);
            results.ResourceUse.RecordRelease(patch.ID, flux, identity.PlayerSpecies && !child);
            if (config.CollectEnergyInformation)
            {
                results.AddTrackedEnergyConsumptionForSpecies(identity, patch, energy, cell.Cost);
                if (config.ReplacedSpecies.ContainsValue(identity))
                {
                    results.GetPatchEnergyResults(identity)[patch].Forecast = new CladeBudget.Forecast(
                        cell.Primary + cell.Food, cell.NitrogenLimit, cell.PhosphorusLimit, cell.Capacity,
                        cell.Killed, cell.Fitness, cell.Failure);
                }
            }

            var bacterium = cell.Design as MicrobeSpecies;
            accounting?.Results.Add(new PopulationAccounting.Outcome(identity, patch.ID,
                child ? founder?.ParentSpecies.ID : null, energy, cell.Cost,
                child ? 0 : results.GetPopulationInPatch(identity, patch), cell.Opening, energy > 0,
                cell.Capacity, density,
                null, cell.Killed, flux,
                bacterium?.Morphology.OrganicShare ?? 0, bacterium?.Morphology.HydrolaseShare ?? 0,
                child || founder?.ParentSpecies == identity ? cell.Opening : null, cell.ExposedPopulation));
            accounting?.RecordClade(patch.ID, cell);
            if (child && founder is { } candidate)
            {
                candidate.InitialPopulationInPatches = new KeyValuePair<Patch, double>(patch, density);
                results.GetPossibleSpeciesList().Add(candidate);
            }
            else
            {
                results.AddPopulationResultForSpecies(identity, patch, density);
            }
        }

        results.ResourceUse.RecordPrimarySupport(patch.ID, Cells.Sum(c => c.Primary * c.UsedFraction));
        used[Compound.Phosphates] = Cells.Sum(c => c.Capacity * c.Phosphorus);
        used[Compound.Ammonia] = Cells.Sum(c => c.Capacity * c.Nitrogen);
        results.ResourceUse.Habitats[patch.ID] = HabitatResources.Partition(world, patch, Supply, used);
        foreach (var (compound, amount) in Supply)
        {
            accounting?.Water.Add(new
            {
                Patch = patch.ID,
                Compound = compound.ToString(),
                Available = amount,
                Used = used.GetValueOrDefault(compound),
                MicromolarPerUnit = compound == Compound.Hydrogen ? 1 : MarineChemistry.MicromolarPerUnit,
            });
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
            if ((candidate != null && candidate != cell) || cell.Capacity <= PopulationDynamics.Resolution ||
                cell.Design is not MicrobeSpecies design)
            {
                continue;
            }

            double total = cell.Energy.Values.Sum();
            foreach (var (id, niche) in rules.Niches)
            {
                if (niche.Criteria.Matches(design, cell.Energy, total))
                    cell.Niches.Add(id);
            }
        }

        if (profile != null)
            profile.MembershipMs += Stopwatch.GetElapsedTime(start).TotalMilliseconds;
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
            bool molecular = compound is Compound.Hydrogen or Compound.Hydrogensulfide or Compound.Iron;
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

    private readonly record struct Award(int Index, ResourceSupply Supply, CladeBudget Cell, double Density,
        Compound Donor, double Need, bool Runoff = false);
}
