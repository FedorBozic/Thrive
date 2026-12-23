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

    // Comparable lab diagnostic only. The clade budget tests its own ATP surplus.
    public float MetabolicScore(Species species, Patch target)
    {
        return Cache.GetPressureScore(global.MetabolicStabilityPressure, target, species);
    }

    public double ArrivalSupport(MicrobeSpecies migrant, Patch destination, double delivered)
    {
        if (delivered <= PopulationDynamics.Resolution || !double.IsFinite(delivered) ||
            destination.SpeciesInPatch.ContainsKey(migrant))
        {
            return 0;
        }

        var site = GetCommunity(destination);
        return site.TrialCapacity(migrant, delivered, null);
    }

    public double DiscoverySupport(MicrobeSpecies parent, MicrobeSpecies design, Patch patch)
    {
        var site = GetCommunity(patch);
        var donor = site.Cells.Find(c => c.Identity == parent);
        return donor == null ? 0 :
            site.TrialCapacity(design, PopulationDynamics.MinorityDensity(donor.Opening), donor);
    }

    private CladeCommunity GetCommunity(Patch patch)
    {
        supply ??= Prepare();
        var (site, index) = communities[patch];
        if (site.Supply.Count == 0)
            supply.Apply(site, index, true);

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
            var site = new CladeCommunity(target, Cache, rules, global, migration: migration);
            sites[i] = site;
            communities.Add(target, (site, i));
            foreach (var (resident, density) in target.SpeciesInPatch.OrderBy(p => p.Key.ID))
            {
                if (density > 0 && resident is MicrobeSpecies)
                    site.Add(resident, resident, density);
            }
        }

        return new CladePopulation.WaterSupply(new HabitatWater(world, patches, true), patches, sites, null);
    }
}
