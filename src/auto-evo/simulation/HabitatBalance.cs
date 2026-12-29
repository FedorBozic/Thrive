namespace AutoEvo;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

/// <summary>
///   Local resource renewal for a fixed census. Only accepted claims can enter this calculation.
///   All working stocks are temporary. The live reservoirs still advance once per selection interval.
/// </summary>
internal sealed class HabitatBalance
{
    internal const double CarbonPerBiomass = MicrobeSpecies.CarbonPerBiomass;
    internal const double PhosphateUptake = 0.000006;
    private const double Turnover = 0.1;
    private const double Retained = 1 - ResourceSupply.ExudationFraction;

    private readonly Dictionary<int, Diet> diets = new();

    public int ExtraPasses { get; private set; }
    public int RefinedPatches { get; private set; }
    public bool Converged { get; private set; }
    public bool RenewalFailed { get; private set; }
    public double RefinementMilliseconds { get; private set; }
    public double MaximumChange { get; private set; }

    // A completed run can be inspected or discarded without mutating any live patch.
    public void Publish(PatchMap map)
    {
        foreach (var (id, patch) in map.Patches)
            patch.CurrentSnapshot.Support = diets.TryGetValue(id, out var diet) ? diet.Support : default;
    }

    public double SettledDensity(int patch, Species species, double fallback)
    {
        if (diets.TryGetValue(patch, out var diet) && diet.Settled.TryGetValue(species, out double density))
            return density > PopulationDynamics.Resolution ? density : 0;

        return fallback;
    }

    public void Record(int patch, List<Award> awards, Dictionary<Species, Cohort> survivors)
    {
        var diet = new Diet();
        foreach (var (species, cohort) in survivors)
        {
            diet.Residents.Add(species, new Resident(cohort));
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
            else if (source.Compound == Compound.Hydrogen)
            {
                // Two H₂ per fixed carbon plus an allowance for energy conservation.
                // The six-to-one total is a model yield, not reaction stoichiometry.
                diet.Hydrogen += energy * carbon * 6 / Retained;
                diet.HydrogenCapacity += energy * conversion;
                resident.Hydrogen += energy * conversion;
                diet.HydrogenProduction += energy;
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
    ///   Relax the accepted community before registering new identities. A pass replaces the
    ///   estimate of each lineage's diet at the new density. It cannot split another founder,
    ///   withdraw another stock, kill a second cohort or advance the live patch clock.
    /// </summary>
    public void Refine(GameWorld world, RunResults results, bool disablePlumes)
    {
        if (!diets.Values.Any(d => d.Independent + d.IronCapacity + d.SulfideCapacity + d.HydrogenCapacity > 0))
            return;

        long start = Stopwatch.GetTimestamp();
        var sites = OrganicReservoir.Describe(world.Map);
        var plumes = disablePlumes ? null : HydrothermalFlow.Plumes(world);
        var cache = new SimulationCache(world.WorldSettings);
        var competition = new ResourceCompetition();
        var parents = new Dictionary<Species, Species>(ReferenceEqualityComparer.Instance);
        foreach (var candidate in results.GetPossibleSpeciesList())
            parents.Add(candidate.Species, candidate.ParentSpecies);

        var leaves = new List<Miche>();
        var awards = new List<Award>();
        var cohorts = new Dictionary<Species, Cohort>(ReferenceEqualityComparer.Instance);
        int stable = 0;

        // The last diet is always resolved by the ordinary time step. Stop early only when
        // changes in individual lineages and in renewable support are both small across the map.
        const int maximumPasses = 8;
        for (int pass = 0; pass < maximumPasses; ++pass)
        {
            if (Calculate(world, sites, plumes, false) < 0)
            {
                RenewalFailed = true;
                break;
            }

            MaximumChange = 0;
            int eligible = 0;
            foreach (var (id, diet) in diets)
            {
                if (!diet.CanRefine)
                    continue;

                ++eligible;
                var patch = world.Map.Patches[id];
                double previous = diet.PreviousSupport ?? patch.CurrentSnapshot.Support.Density;
                double change = Math.Abs(diet.Density - previous) / Math.Max(1e-12, Math.Max(diet.Density, previous));
                double difference = 0;
                double total = 0;
                foreach (var (species, resident) in diet.Residents)
                {
                    double density = diet.Settled[species];
                    difference += Math.Abs(density - resident.Cohort.Abundance);
                    total += density;
                }

                MaximumChange = Math.Max(MaximumChange, Math.Max(change,
                    difference / Math.Max(1e-12, Math.Max(total, diet.Cells))));
            }

            if (eligible == 0)
                break;

            stable = MaximumChange <= 0.01 ? stable + 1 : 0;
            if (stable >= 2)
            {
                Converged = true;
                break;
            }

            foreach (var site in sites)
            {
                if (!diets.TryGetValue(site.ID, out var diet) || !diet.CanRefine)
                    continue;

                if (!diet.PreviousSupport.HasValue)
                    ++RefinedPatches;

                var patch = world.Map.Patches[site.ID];
                leaves.Clear();
                results.GetModifiableMicheForPatch(patch).GetLeafNodes(leaves);
                competition.Opening.Clear();
                competition.ProvisionalSupport = diet.Support;
                cohorts.Clear();
                awards.Clear();
                foreach (var (species, resident) in diet.Residents)
                {
                    var cohort = resident.Cohort;
                    double density = diet.Settled[species];

                    // Keep the initial demographic step. Under-relax subsequent estimates to
                    // damp alternation as a lineage switches between food and nutrient limits.
                    if (diet.PreviousSupport.HasValue)
                        density = (density + cohort.Abundance) * 0.5;

                    competition.Opening[species] = density;
                    cohorts.Add(species, cohort with { Abundance = density, Energy = 0, Capacity = 0 });
                }

                competition.Prepare(leaves, patch, cache, parents);
                for (int i = 0; i < competition.Supplies.Count; ++i)
                {
                    var source = competition.Supplies[i];
                    var leaf = leaves[competition.SourceIndices[i]];
                    competition.Score(leaf, source, patch, cache,
                        world.WorldSettings.AutoEvoConfiguration.StrictNicheCompetition);
                    foreach (var claim in competition.Claims)
                    {
                        if (claim.Energy <= 0)
                            continue;

                        var species = claim.Species;
                        awards.Add(new Award(species, source, claim.Energy, claim.IronEnergy));
                        var cohort = cohorts[species];
                        double cost = MichePopulation.CalculateIndividualCost(species, patch.Biome, cache);
                        double energy = cohort.Energy + claim.Energy;
                        cohorts[species] = cohort with { Energy = energy, Capacity = cost > 0 ? energy / cost : 0 };
                    }
                }

                Record(site.ID, awards, cohorts);
                if (diets.TryGetValue(site.ID, out var next))
                    next.PreviousSupport = diet.Density;
            }

            ++ExtraPasses;
        }

        // The final solve supplies absolute densities for registration and summaries.
        foreach (var diet in diets.Values)
            diet.Settled.Clear();

        RefinementMilliseconds = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    /// <summary>
    ///   Solve in stable patch order, including unoccupied water in transport. Leave the previous
    ///   assessment intact if a novel configuration cannot reach a stationary balance.
    /// </summary>
    public int Calculate(GameWorld world, OrganicReservoir.Site[] sites, Dictionary<int, OrganicReservoir.Plume>? lift,
        bool publish = true)
    {
        var patches = sites.Select(s => world.Map.Patches[s.ID]).ToArray();
        var active = patches.Select(p => diets.GetValueOrDefault(p.ID) ?? new Diet()).ToArray();
        foreach (var diet in active)
        {
            diet.Density = 0;
            diet.Use = 1;
        }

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
        var hydrogen = new double[sites.Length];
        var ferric = new double[sites.Length];
        var oxidised = new double[sites.Length];
        var returned = new double[sites.Length];
        for (int step = 1; step <= 1024; ++step)
        {
            water.SolveMinerals(active, returned, iron, sulfide);
            water.SolveHydrogen(active, hydrogen);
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
                cell.HydrogenShare = Share(hydrogen[i] * ResourceSupply.MobileFraction, cell.Hydrogen);
                cell.SolubleShare = Share(food.Dissolved * DissolvedOrganicPressure.AccessibleFraction,
                    cell.Dissolved);
                cell.ParticleShare = Share(food.Particulate * ParticulateOrganicPressure.HydrolysableFraction,
                    cell.Particles);

                double maximum = cell.Independent + cell.IronShare * cell.IronCapacity +
                    cell.SulfurShare * cell.SulfideCapacity + cell.SolubleShare * cell.DissolvedCapacity +
                    cell.ParticleShare * cell.ParticleCapacity + cell.HydrogenShare * cell.HydrogenCapacity;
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
                    cell.SulfurProduction * cell.SulfurShare + cell.HydrogenProduction * cell.HydrogenShare;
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
                if (publish)
                    patches[i].CurrentSnapshot.Support = cell.Support;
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

    internal readonly record struct Cohort(double Abundance, double Mass, double Phosphate, double Energy,
        double Capacity);

    internal readonly record struct Catch(double Request, double Mass, double Capacity, double Fraction);

    internal sealed class Resident(Cohort cohort)
    {
        public readonly Cohort Cohort = cohort;
        public readonly List<(Species Prey, double Capacity)> Hunts = new();
        public double Independent;
        public double Iron;
        public double Sulfide;
        public double Hydrogen;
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
        public double Hydrogen;
        public double Dissolved;
        public double Particles;
        public double IronCapacity;
        public double SulfideCapacity;
        public double HydrogenCapacity;
        public double HydrogenProduction;
        public double HydrogenShare;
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
        public double? PreviousSupport;

        // The finite glucose pulse and the reprieve before a community finds any renewable
        // resource both belong to the geological interval. Repeating either creates a boom or
        // an extinction from the same opening stocks. Keep those diets in the transport solve.
        public bool CanRefine => Density > 1e-12 && !Residents.Values.Any(r => r.Glucose > 0);

        public HabitatSupport Support => Cells > 0 ?
            new HabitatSupport(true, Density, IronShare, SulfurShare, SolubleShare, ParticleShare, PhosphateShare,
                HydrogenShare) :
            default;

        // Resolve each diet only once, after the entire network has converged. Preserve the same
        // prey turnover and nutrient limits used by the community calculation.
        public void Settle()
        {
            Settled.Clear();
            foreach (var (identity, resident) in Residents)
            {
                double target = resident.Independent + resident.Iron * IronShare + resident.Sulfide * SulfurShare +
                    resident.Dissolved * SolubleShare + resident.Particles * ParticleShare +
                    resident.Hydrogen * HydrogenShare;
                foreach (var (species, capacity) in resident.Hunts)
                {
                    var prey = Prey[species];
                    target += capacity * Share(Density * Turnover * prey.Fraction, prey.Request);
                }

                var cohort = resident.Cohort;
                double next = PopulationDynamics.AdvanceDensity(cohort.Abundance,
                    target * PhosphateShare + resident.Glucose, resident.DepositShare);
                Settled[identity] = next;
            }
        }
    }
}
