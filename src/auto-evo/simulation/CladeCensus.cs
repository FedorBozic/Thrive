namespace AutoEvo;

using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
///   Publish one accepted solution. Compute catches, nutrient ceilings and donor withdrawals
///   in local water first. Weight each contribution to the patch by its area exactly once.
/// </summary>
internal static class CladeCensus
{
    public static void Publish(CladeCommunity community, SimulationConfiguration config)
    {
        var patch = community.Patch;
        var results = config.Results;
        var habitats = community.Habitats;
        var organic = new Dictionary<ResourceSupply, double>();
        double primary = 0;
        foreach (var (habitat, site) in habitats)
        {
            PublishAwards(community, site, habitat, config, organic);
            primary += habitat.Area * site.Cells.Sum(c => c.Primary * c.UsedFraction);
        }

        // Each organic reservoir has a single withdrawal, even if several habitats fed from it.
        foreach (var (supply, mass) in organic)
            results.ResourceUse.RecordOrganic(patch, supply, mass);

        for (int i = 0; i < community.Cells.Count; ++i)
            PublishPopulation(community, i, config);

        results.ResourceUse.RecordPrimarySupport(patch.ID, primary);
        results.ResourceUse.Habitats[patch.ID] = habitats.Select(h => h.Habitat).ToArray();
        foreach (var (compound, amount) in community.Supply)
        {
            results.Accounting?.Water.Add(new
            {
                Patch = patch.ID,
                Compound = compound.ToString(),
                Available = amount,
                Used = habitats.Sum(h => h.Habitat.Area * h.Habitat.Water[compound].Used!.Value),
                MicromolarPerUnit = compound == Compound.Hydrogen ? 1 : MarineChemistry.MicromolarPerUnit,
            });
        }
    }

    private static void PublishAwards(CladeCommunity community, CladeCommunity site, HabitatResources habitat,
        SimulationConfiguration config, Dictionary<ResourceSupply, double> organic)
    {
        var results = config.Results;
        var accounting = results.Accounting;
        var patch = community.Patch;
        var founder = community.Founder?.Species;
        double area = habitat.Area;
        var used = new Dictionary<Compound, double>();
        foreach (var group in site.Awards.GroupBy(a => (a.Index, a.Supply)))
        {
            var (index, supply) = group.Key;
            var pressure = site.Resources.PressureAt(index, supply);
            double allocated = 0;
            double withdrawn = 0;
            double available = supply.Organic == null ? supply.Available : group.Sum(a => a.Density * a.Cell.Cost);
            if (supply.IsPrey && site.Resources.MetabolicInjector)
            {
                // Reserve each struck victim once. The rest retain the ordinary catch price.
                available = supply.Exposed * supply.EnergyPerKill;
                foreach (var award in group)
                {
                    if (award.Spill is { } meal)
                        available += award.Injected * (meal.Potential - supply.EnergyPerKill);
                }
            }

            var portion = supply with
            {
                Available = (float)(area * available),
                Stock = area * supply.Stock,
                MaxWithdrawal = area * supply.MaxWithdrawal,
                Exposed = area * supply.Exposed,
            };

            var source = accounting == null ? null :
                new PopulationAccounting.Source(patch.ID, index + site.Resources.ReportOffset, pressure.GetType().Name,
                    portion) { Habitat = habitat.Name };

            foreach (var award in group)
            {
                var cell = award.Cell;
                double density = award.Density * cell.UsedFraction;
                float energy = (float)(area * density * cell.Cost);

                // Keep the attacker even when it recovers no food. A hunter can also have a
                // conventional award against the same prey, so attribute only this strike.
                if (source != null && award.Injected > 0)
                {
                    source.Injectors ??= new();
                    source.Injectors.Add((cell.Identity, cell.Identity == founder, area * award.Injected, energy,
                        area * award.Recovered, area * award.Nitrogen, area * award.Phosphorus,
                        area * award.Carbon * cell.UsedFraction,
                        area * award.Injected * (award.Spill?.Potential ?? supply.EnergyPerKill)));
                }

                if (energy <= 0)
                    continue;

                allocated += energy;
                bool photo = supply.Compound == Compound.Sunlight;
                if (award.Donor != Compound.Invalid)
                {
                    double consumption = density * award.Need;
                    used[award.Donor] = used.GetValueOrDefault(award.Donor) + consumption;
                    results.ResourceUse.RecordDonor(patch, award.Donor, area * consumption, photo);
                }

                double organicMass = supply.Organic == null ? 0 : area * density * award.Need;
                withdrawn += organicMass;
                double ironEnergy = photo && award.Donor == Compound.Iron ? energy : 0;
                source?.Awards.Add((cell.Identity, cell.Identity == founder, energy, cell.Fitness,
                    area * award.Density * cell.Cost, award.Runoff, ironEnergy, award.Donor,
                    award.Donor == Compound.Invalid ? 0 : area * density * award.Need, organicMass));
            }

            var victim = supply.Prey == null ? null : site.Cells.First(c => c.Design == supply.Prey);
            if (config.CollectEnergyInformation)
            {
                double total = group.Where(a => a.Density > 0).Select(a => a.Cell).Distinct().Sum(c => c.Fitness);

                // A mixed photosystem is still one light claim in the editor. Track the original
                // prey identity even if its temporary design won an adaptation.
                foreach (var share in group.GroupBy(a => a.Cell))
                {
                    var cell = share.Key;
                    float energy = (float)(area * share.Sum(a => a.Density) * cell.UsedFraction * cell.Cost);
                    if (energy <= 0)
                        continue;

                    results.AddTrackedEnergyForSpecies(cell.Identity, patch, pressure, (float)(area * cell.Fitness),
                        (float)(area * total), energy, portion.Available, victim?.Identity);
                }
            }

            if (victim != null)
            {
                if (source != null)
                {
                    source.Killed = area * victim.Killed;
                    source.InjectorKills = area * victim.InjectorKills;
                    source.Unrecovered = area * victim.Unrecovered;
                    source.PreyFounder = victim.Identity == founder;
                    source.Demand = source.Awards.Sum(a => a.Limit);
                }
            }
            else if (allocated > 0)
            {
                if (supply.Organic != null)
                {
                    organic[supply] = organic.GetValueOrDefault(supply) + withdrawn;
                }
                else
                {
                    results.ResourceUse.Record(patch, portion, allocated);
                }
            }

            if (source != null && (allocated > 0 || source.Killed > 0))
            {
                source.RecordCladeAccess(area * group.Sum(a => a.Density * a.Cell.Cost));
                accounting!.Sources.Add(source);
            }
        }

        // Only residual uptake participates in the water cycle. Direct prey transfer
        // cannot also generate a local return or phosphate export from a water withdrawal.
        used[Compound.Phosphates] = site.Cells.Sum(c => c.Capacity * c.Phosphorus - c.PreyPhosphorus);
        used[Compound.Ammonia] = site.Cells.Sum(c => c.Capacity * c.Nitrogen - c.PreyNitrogen);
        foreach (var (compound, amount) in site.Supply)
        {
            habitat.Water[compound] = habitat.Water[compound] with
            {
                Available = amount,
                Used = used.GetValueOrDefault(compound),
            };
        }
    }

    private static void PublishPopulation(CladeCommunity community, int index, SimulationConfiguration config)
    {
        var patch = community.Patch;
        var results = config.Results;
        var founder = community.Founder;
        var cell = community.Cells[index];
        var identity = cell.Identity;
        bool child = identity == founder?.Species;
        double capacity = 0;
        double killed = 0;
        double unrecovered = 0;
        double injected = 0;
        double exposed = 0;
        double energy = 0;
        double energyLimit = 0;
        double nitrogen = 0;
        double phosphorus = 0;
        double reproduction = 0;
        double fixation = 0;
        double largestArea = 0;
        var maintenance = default(CellularMaintenance);
        var unfundedMaintenance = default(CellularMaintenance);
        bool forecast = config.CollectEnergyInformation && config.ReplacedSpecies.ContainsValue(identity);
        var failure = CladeBudget.Barrier.NoSource;
        bool energyLimited = false;
        bool ammoniaLimited = false;
        bool phosphateLimited = false;
        foreach (var (habitat, site) in community.Habitats)
        {
            var local = site.Cells[index];
            double area = habitat.Area;
            double supported = area * local.Capacity;
            capacity += supported;
            killed += area * local.Killed;
            unrecovered += area * local.Unrecovered;
            injected += area * local.InjectorKills;
            exposed += area * local.ExposedPopulation;
            energyLimit += area * (local.Primary + local.Food);
            nitrogen += area * local.NitrogenLimit;
            phosphorus += area * local.PhosphorusLimit;
            if (supported > 0)
            {
                if (forecast)
                    maintenance += local.Maintenance.Scale((float)supported);

                energy += supported * local.Cost;
                reproduction += supported * local.FedFitness;
                fixation += supported * local.Fixation;
                energyLimited |= local.Capacity == local.Primary + local.Food;
                if (local.Capacity == local.NitrogenLimit)
                {
                    ammoniaLimited = true;

                    // Only surviving residents experienced this limit. A later arrival has no local budget yet.
                    if (local.Capacity > local.Killed)
                        results.ResourceUse.AmmoniaLimited.Add((patch.ID, identity, habitat.Name));
                }

                phosphateLimited |= local.Capacity == local.PhosphorusLimit;
            }
            else if (area > largestArea)
            {
                // If nothing survived, the editor has room for one explanation. Use the
                // largest habitat's barrier, including a viable design with no funded route.
                largestArea = area;
                failure = local.GetSupportBarrier();
                unfundedMaintenance = local.Maintenance;
            }

            results.Accounting?.RecordClade(patch.ID, habitat.Name, local,
                child && founder is { HabitatIndex: { } origin } chosen && community.Habitats[origin].Site == site ?
                    chosen.FounderNiche : null);
            if (community.Habitats.Count > 1)
            {
                results.ResourceUse.LocalDensities.Add((patch.ID, identity, habitat.Name,
                    Math.Max(0, local.Capacity - local.Killed)));
            }
        }

        // Apply the numerical floor only to the full patch census. Averaging limits before
        // taking their minimum would let phosphate in one habitat fund cells in another.
        double density = Math.Max(0, capacity - killed);
        if (density <= PopulationDynamics.Resolution)
            density = 0;

        float cost = capacity > 0 ? (float)(energy / capacity) : cell.Cost;
        var flux = OrganicMatterFlux.Estimate(cell.Opening, density, killed, cell.Mass,
            OrganicMatterFlux.Reference, true, unrecovered, community.Resources.MetabolicInjector ? injected : null);
        results.ResourceUse.RecordRelease(patch.ID, flux, identity.PlayerSpecies && !child);
        if (config.CollectEnergyInformation)
        {
            results.AddTrackedEnergyConsumptionForSpecies(identity, patch, (float)energy, cost);
            if (forecast)
            {
                // Match the per-cell cost above, or the habitat explaining the failure.
                results.GetPatchEnergyResults(identity)[patch].Forecast = new CladeBudget.Forecast(
                    energyLimit, nitrogen, phosphorus, capacity, killed, capacity > 0 ? reproduction / capacity : 0,
                    capacity > 0 ? CladeBudget.Barrier.None : failure,
                    energyLimited, ammoniaLimited, phosphateLimited,
                    capacity > 0 ? maintenance.Scale((float)(1 / capacity)) : unfundedMaintenance);
            }
        }

        var bacterium = cell.Design as MicrobeSpecies;
        results.Accounting?.Results.Add(new PopulationAccounting.Outcome(identity, patch.ID,
            child ? founder?.ParentSpecies.ID : null, (float)energy, cost,
            child ? 0 : results.GetPopulationInPatch(identity, patch), cell.Opening, energy > 0,
            capacity, density, null, killed, flux,
            bacterium?.Morphology.OrganicShare ?? 0, bacterium?.Morphology.HydrolaseShare ?? 0,
            child || founder?.ParentSpecies == identity ? cell.Opening : null, exposed,
            Design: cell.Design, Fixation: capacity > 0 ? (float)(fixation / capacity) : 0));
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
}
