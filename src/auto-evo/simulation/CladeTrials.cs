namespace AutoEvo;

using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
///   A private census for independent, provisional trials. Use one for the migration phase
///   and a fresh one for each contested discovery, as the preceding winner may have changed.
///   Callers must run serially. No trial publishes awards or spends patch stocks.
/// </summary>
internal sealed class CladeTrials(GameWorld world, AutoEvoGlobalCache global, CladeRules rules, bool migration)
{
    private readonly Dictionary<Patch, (CladeCommunity Site, int Index)> communities = new();
    private CladePopulation.WaterSupply? supply;

    public SimulationCache Cache { get; } = new(world.WorldSettings);

    public double ArrivalSupport(MicrobeSpecies migrant, Patch destination, double delivered,
        List<Arrival>? observations = null)
    {
        if (delivered <= PopulationDynamics.Resolution || !double.IsFinite(delivered) ||
            destination.SpeciesInPatch.ContainsKey(migrant))
        {
            return 0;
        }

        // Uniform delivery gives every local µL the same initial concentration. Unsuitable
        // water contributes zero to the patch capacity that caps the accepted arrival.
        double support = 0;
        foreach (var (habitat, site) in GetCommunity(destination).Habitats)
        {
            double capacity = site.TrialCapacity(migrant, delivered, null);
            support += habitat.Area * capacity;
            observations?.Add(new Arrival(habitat.Name, habitat.Area, capacity,
                MicrobeEnvironmentalToleranceCalculations.CalculateTotalToleranceScore(migrant, site.Patch.Biome),
                Cache.GetPressureScore(global.MetabolicStabilityPressure, site.Patch, migrant)));
        }

        return support;
    }

    public double DiscoverySupport(MicrobeSpecies parent, MicrobeSpecies design, Patch patch, int? habitatIndex = null)
    {
        var community = GetCommunity(patch);
        int index = community.Cells.FindIndex(c => c.Identity == parent);
        if (index < 0)
            return 0;

        if (habitatIndex is { } local)
            return Support(community.Habitats[local].Site);

        return community.Habitats.Sum(h => h.Habitat.Area * Support(h.Site));

        double Support(CladeCommunity site)
        {
            var donor = site.Cells[index];
            return site.TrialCapacity(design, PopulationDynamics.MinorityDensity(donor.Opening), donor);
        }
    }

    private CladeCommunity GetCommunity(Patch patch)
    {
        supply ??= Prepare();
        var (site, index) = communities[patch];
        if (site.Supply.Count == 0)
        {
            supply.Apply(site, index, true);
            site.ProjectSupply();
        }

        return site;
    }

    private CladePopulation.WaterSupply Prepare()
    {
        // Include neighbours in the water balance even when they never receive a trial. A
        // candidate can be the first user of a resource, including in an entirely empty patch.
        var patches = world.Map.Patches.Values.OrderBy(p => p.ID).ToArray();
        var sites = new CladeCommunity[patches.Length];
        for (int i = 0; i < patches.Length; ++i)
        {
            var target = patches[i];
            var site = new CladeCommunity(target, Cache, rules, global, migration: migration,
                distribution: MarineChemistry.Distribute(world, target));
            sites[i] = site;
            communities.Add(target, (site, i));
            foreach (var (resident, density) in target.SpeciesInPatch.OrderBy(p => p.Key.ID))
            {
                if (density > 0 && resident is MicrobeSpecies)
                    site.Add(resident, resident, density);
            }

            site.PrepareHabitats(world);
        }

        return new CladePopulation.WaterSupply(new HabitatWater(world, patches, true), patches, sites, null);
    }

    internal readonly record struct Arrival(string? Name, double Area, double Capacity, double Tolerance,
        float Metabolic);
}
