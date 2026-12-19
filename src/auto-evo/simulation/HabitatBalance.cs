namespace AutoEvo;

using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
///   Local resource renewal for a fixed census. Only accepted claims can enter this calculation.
///   All working stocks are temporary. The live reservoirs still advance once per selection interval.
/// </summary>
internal sealed class HabitatBalance
{
    internal const double CarbonPerBiomass = 12.4 / 12000;
    internal const double PhosphateUptake = 0.000006;
    private const double Turnover = 0.1;
    private const double Retained = 1 - ResourceSupply.ExudationFraction;

    private readonly Dictionary<int, Diet> diets = new();

    // In-place mutations are assigned their final identity after the accepted diet was recorded.
    public void Rebind(int patch, Species candidate, Species parent)
    {
        if (diets.TryGetValue(patch, out var diet) && diet.Residents.TryGetValue(candidate, out var resident))
            resident.Identity = parent;
    }

    public double Scale(Patch patch, Species species)
    {
        if (diets.TryGetValue(patch.ID, out var diet) && diet.Settled.TryGetValue(species, out var scale))
            return scale;

        return patch.DensityPerMember(species);
    }

    public void Record(int patch, List<Award> awards, Dictionary<Species, Cohort> survivors)
    {
        var diet = new Diet();
        foreach (var (species, cohort) in survivors)
        {
            diet.Residents.Add(species, new Resident(species, cohort));
            diet.Cells += cohort.Abundance;
            diet.Mass += cohort.Mass * cohort.Abundance;
            diet.Quota += cohort.Phosphate * cohort.Abundance;
        }

        if (diet.Cells <= 0)
        {
            diets.Remove(patch);
            return;
        }

        diet.Mass /= diet.Cells;
        diet.Quota /= diet.Cells;
        foreach (var award in awards)
        {
            if (!diet.Residents.TryGetValue(award.Consumer, out var resident) || resident.Cohort.Capacity <= 0)
                continue;

            var cohort = resident.Cohort;
            double conversion = cohort.Capacity / cohort.Energy;
            var source = award.Source;
            double energy = award.Energy;
            if (source.Prey is { } prey)
            {
                if (survivors.TryGetValue(prey, out var target))
                {
                    // Hunters share one prey cohort's turnover, even when their conversion efficiencies differ.
                    var existing = diet.Prey.GetValueOrDefault(prey);
                    double gain = energy * conversion * OrganicMatterFlux.Reference.Ingestion;
                    diet.Prey[prey] = new Catch(existing.Request + energy / source.EnergyPerKill,
                        source.PreyBiomass, existing.Capacity + gain, target.Abundance / diet.Cells);
                    resident.Hunts.Add((prey, gain));
                }

                continue;
            }

            if (source.Organic is DissolvedOrganicPressure)
            {
                diet.Dissolved += energy / DissolvedOrganicPressure.NetYield;
                diet.DissolvedCapacity += energy * conversion;
                resident.Dissolved += energy * conversion;
                continue;
            }

            if (source.Organic is ParticulateOrganicPressure)
            {
                diet.Particles += energy / ParticulateOrganicPressure.ParticleYield;
                diet.ParticleCapacity += energy * conversion;
                resident.Particles += energy * conversion;
                continue;
            }

            // Deposits and glucose still pay today's consumers but have no perpetual yield.
            if (source.Compound == Compound.Glucose)
            {
                resident.Glucose += energy * conversion;
                continue;
            }

            if (source.Chunk != null && source.Compound != Compound.Radiation)
            {
                resident.DepositShare += energy / cohort.Energy;
                continue;
            }

            double carbon = conversion * cohort.Mass * CarbonPerBiomass * Turnover;
            if (award.IronEnergy > 0)
            {
                diet.Iron += award.IronEnergy * carbon * 4 / Retained;
                diet.IronCapacity += award.IronEnergy * conversion;
                resident.Iron += award.IronEnergy * conversion;
                diet.PhotoIron += award.IronEnergy;
                energy = Math.Max(0, energy - award.IronEnergy);
            }

            if (source.Compound == Compound.Iron)
            {
                diet.Iron += energy * carbon * 30 / 0.70;
                diet.IronCapacity += energy * conversion;
                resident.Iron += energy * conversion;
            }
            else if (source.Compound == Compound.Hydrogensulfide)
            {
                diet.Sulfide += energy * carbon / (0.465 * Retained);
                diet.SulfideCapacity += energy * conversion;
                resident.Sulfide += energy * conversion;
                diet.SulfurProduction += energy;
            }
            else
            {
                diet.Independent += energy * conversion;
                resident.Independent += energy * conversion;
                if (source.FixesCarbon)
                    diet.Primary += energy;
            }
        }

        diets[patch] = diet;
    }

    /// <summary>
    ///   Solve in stable patch order, including unoccupied water in transport. Leave the previous
    ///   assessment intact if a novel configuration cannot reach a stationary balance.
    /// </summary>
    public int Calculate(GameWorld world, OrganicReservoir.Site[] sites, Dictionary<int, OrganicReservoir.Plume>? lift)
    {
        var patches = sites.Select(s => world.Map.Patches[s.ID]).ToArray();
        var active = patches.Select(p => diets.GetValueOrDefault(p.ID) ?? new Diet()).ToArray();
        var water = new HabitatWater(world, patches);
        var transport = new IronCycle(sites);
        var opening = sites.ToDictionary(s => s.ID, _ => default(OrganicReservoir.Stock));
        var releases = new Dictionary<int, OrganicReservoir.Stock>();
        var consumption = new Dictionary<int, double>();
        var processing = new Dictionary<int, OrganicReservoir.Processing>();
        var plumes = lift?.ToDictionary(e => e.Key, e => e.Value with
        {
            Fraction = e.Value.Fraction * HabitatWater.VentDelivery,
        });

        // Daily processing preserves the reservoir's 3:1 ratio of passive dissolution to loss.
        var rates = new OrganicReservoir.Rates(0.1, 0.025, 0.075, 0, OrganicReservoir.Reference.Sinking);
        var iron = new double[sites.Length];
        var sulfide = new double[sites.Length];
        var ferric = new double[sites.Length];
        var oxidised = new double[sites.Length];
        var returned = new double[sites.Length];
        for (int step = 1; step <= 1024; ++step)
        {
            water.SolveMinerals(active, returned, iron, sulfide);
            bool stable = true;
            for (int i = 0; i < sites.Length; ++i)
            {
                var cell = active[i];
                if (cell.Cells <= 0)
                    continue;

                int id = sites[i].ID;
                var food = opening[id];
                cell.IronShare = Share(iron[i] * ResourceSupply.MobileFraction, cell.Iron);
                cell.SulfurShare = Share(sulfide[i] * ResourceSupply.MobileFraction, cell.Sulfide);
                cell.SolubleShare = Share(food.Dissolved * DissolvedOrganicPressure.AccessibleFraction,
                    cell.Dissolved);
                cell.ParticleShare = Share(food.Particulate * ParticulateOrganicPressure.HydrolysableFraction,
                    cell.Particles);

                double maximum = cell.Independent + cell.IronShare * cell.IronCapacity +
                    cell.SulfurShare * cell.SulfideCapacity + cell.SolubleShare * cell.DissolvedCapacity +
                    cell.ParticleShare * cell.ParticleCapacity;
                double eaten = 0;
                foreach (var prey in cell.Prey.Values)
                {
                    double taken = Math.Min(prey.Request, cell.Density * Turnover * prey.Fraction);
                    maximum += prey.Capacity * taken / prey.Request;
                    eaten += taken * prey.Mass;
                }

                double density = Math.Min(maximum, water.PhosphateLimit(i, active));
                double potential = density * (1 - Turnover + PhosphateUptake / cell.Quota);
                double use = maximum > 0 ? Math.Min(1, potential / maximum) : 0;
                stable &= Close(cell.Density, density) && Close(cell.Use, use);
                cell.Density = density;
                cell.Use = use;
                cell.PhosphateShare = Share(density, maximum);

                double debris = Math.Max(0, density * Turnover * cell.Mass -
                    OrganicMatterFlux.Reference.Ingestion * eaten * use);
                double soluble = OrganicMatterFlux.Reference.Soluble * debris;
                releases[id] = new OrganicReservoir.Stock(soluble, debris - soluble);
                double primary = cell.Primary + cell.PhotoIron * cell.IronShare +
                    cell.SulfurProduction * cell.SulfurShare;
                double exuded = use * primary * ResourceSupply.ExudationFraction /
                    (Retained * ResourceSupply.EnergyPerBiomass);
                consumption[id] = Math.Min(food.Dissolved * DissolvedOrganicPressure.AccessibleFraction,
                    cell.Dissolved) * use;
                processing[id] = new OrganicReservoir.Processing(exuded, Math.Min(cell.Particles,
                    food.Particulate * ParticulateOrganicPressure.HydrolysableFraction) * use);
                oxidised[i] = cell.Iron * cell.IronShare * use;
            }

            var organic = OrganicReservoir.Advance(sites, opening, releases, rates, consumption, processing, plumes);
            var cycle = transport.Advance(patches, organic, ferric, oxidised);
            for (int i = 0; i < sites.Length; ++i)
            {
                int id = sites[i].ID;
                var before = opening[id];
                var after = organic[i].Closing;
                stable &= Close(before.Dissolved, after.Dissolved) && Close(before.Particulate, after.Particulate) &&
                    Close(returned[i], cycle[i].Reduced);
                opening[id] = after;
                returned[i] = cycle[i].Reduced;
                ferric[i] = cycle[i].Closing;
            }

            if (!stable)
                continue;

            for (int i = 0; i < sites.Length; ++i)
            {
                var cell = active[i];
                cell.Settle();
                patches[i].CurrentSnapshot.Support = cell.Cells > 0 ?
                    new HabitatSupport(true, cell.Density, cell.IronShare, cell.SulfurShare, cell.SolubleShare,
                        cell.ParticleShare, cell.PhosphateShare) : default;
            }

            return step;
        }

        return -1;
    }

    private static bool Close(double first, double second)
    {
        return Math.Abs(first - second) <= 1e-12 + 1e-7 * Math.Abs(second);
    }

    private static double Share(double available, double request)
    {
        return request > 0 ? Math.Min(1, available / request) : 1;
    }

    internal readonly record struct Award(Species Consumer, ResourceSupply Source, double Energy, double IronEnergy);

    internal readonly record struct Cohort(long Population, double Mass, double Phosphate, double Energy,
        double Capacity, double Surviving = -1)
    {
        public double Abundance => Surviving < 0 ? Population : Surviving;
    }

    internal readonly record struct Catch(double Request, double Mass, double Capacity, double Fraction);

    internal sealed class Resident(Species species, Cohort cohort)
    {
        public readonly Cohort Cohort = cohort;
        public readonly List<(Species Prey, double Capacity)> Hunts = new();
        public Species Identity = species;
        public double Independent;
        public double Iron;
        public double Sulfide;
        public double Dissolved;
        public double Particles;
        public double Glucose;
        public double DepositShare;
    }

    internal sealed class Diet
    {
        public readonly Dictionary<Species, Resident> Residents = new(ReferenceEqualityComparer.Instance);
        public readonly Dictionary<Species, double> Settled = new(ReferenceEqualityComparer.Instance);
        public readonly Dictionary<Species, Catch> Prey = new(ReferenceEqualityComparer.Instance);
        public double Cells;
        public double Mass;
        public double Quota;
        public double Iron;
        public double Sulfide;
        public double Dissolved;
        public double Particles;
        public double IronCapacity;
        public double SulfideCapacity;
        public double DissolvedCapacity;
        public double ParticleCapacity;
        public double PhotoIron;
        public double SulfurProduction;
        public double Primary;
        public double Independent;
        public double Density;
        public double Use = 1;
        public double IronShare;
        public double SulfurShare;
        public double SolubleShare;
        public double ParticleShare;
        public double PhosphateShare;

        // Resolve each diet only once, after the entire network has converged. Preserve the same
        // prey turnover and nutrient limits used by the community calculation.
        public void Settle()
        {
            foreach (var resident in Residents.Values)
            {
                double target = resident.Independent + resident.Iron * IronShare + resident.Sulfide * SulfurShare +
                    resident.Dissolved * SolubleShare + resident.Particles * ParticleShare;
                foreach (var (species, capacity) in resident.Hunts)
                {
                    var prey = Prey[species];
                    target += capacity * Share(Density * Turnover * prey.Fraction, prey.Request);
                }

                var cohort = resident.Cohort;
                double next = PopulationDynamics.AdvanceDensity(cohort.Abundance,
                    target * PhosphateShare + resident.Glucose, resident.DepositShare);
                Settled[resident.Identity] = next / cohort.Population;
            }
        }
    }
}
