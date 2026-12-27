namespace AutoEvo;

using System;
using System.Collections.Generic;

/// <summary>
///   Water within one habitat, in µM. The live plume occupies only part of the area
///   represented by an Auto-Evo spring or outlet. Split the local inventory once.
/// </summary>
internal readonly record struct NutrientField(double Background, double Inside, double Coverage, double Approach)
{
    // A square sample has a boundary strip one receptor range wide on each side.
    private const double Interior = 1 - 2.0 * Chemoreception.Range / SulfideSources.Pitch;
    private const double EdgeFraction = 1 - Interior * Interior;

    public double Mean => Background + (Inside - Background) * Coverage;

    // Inflow in µM per chemical day. Neighbour demand in substrate units per sample per second.
    public double Diffuse { get; init; }
    public double Focused { get; init; }
    public double Neighbours { get; init; }
    public double LightNeighbours { get; init; }
    public PriorUse Prior { get; init; }

    public static Dictionary<Compound, NutrientField> Read(Patch patch,
        MarineChemistry.Distribution? distribution = null, HabitatResources? habitat = null)
    {
        var sources = MarineChemistry.Sources(patch);
        var water = new Dictionary<Compound, NutrientField>(HabitatResources.Compounds.Count);
        foreach (var compound in HabitatResources.Compounds)
        {
            double mean = HabitatResources.Concentration(patch, compound);
            var plume = distribution?.For(compound) ?? default;
            double coverage = 0;
            double reachable = 0;
            if (plume.Excess > 0 && habitat is not { Name: null })
            {
                foreach (var (name, site) in sources.Sites)
                {
                    if ((habitat != null && name != habitat.Name) || site.Input(compound) <= 0)
                        continue;

                    double area = sources.Coverage(site);
                    double radius = Math.Sqrt(area / Math.PI) + Chemoreception.Range / site.Spacing;
                    coverage += area;
                    reachable += Math.PI * radius * radius;
                }
            }

            double share = habitat?.Area ?? 1;
            double diffuse = plume.Input - plume.FocusedInput;
            double focused = habitat == null ? plume.FocusedInput :
                Math.Max(0, habitat.Water[compound].Input - diffuse);
            if (distribution != null)
            {
                foreach (var neighbour in patch.Adjacent)
                {
                    double exchange = HabitatWater.Exchange(patch, neighbour, compound);
                    diffuse += HabitatResources.Concentration(neighbour, compound) * exchange;
                }
            }

            var field = From(mean, plume, coverage / share, reachable / share);
            water.Add(compound, field with { Diffuse = diffuse, Focused = focused });
        }

        return water;
    }

    /// <summary>
    ///   Use the opening residents for both recent use of this water and subsequent competition.
    ///   The focal cell and its future daughters have made no withdrawals yet.
    /// </summary>
    public static ForagingEstimate.Pressure ApplyResidents(Dictionary<Compound, NutrientField> water,
        BiomeConditions biome, Dictionary<Species, double> neighbours, SimulationCache cache, double secondsPerDay)
    {
        var pressure = ForagingEstimate.Pressure.Measure(neighbours, cache);
        if (pressure.Groups <= 0)
            return pressure;

        // All candidates see the same neighbouring enzymes, including those of other
        // pathways that use the same substrate. Never add daughters during a forecast.
        foreach (var (resident, density) in neighbours)
        {
            var target = cache.ResolveSpecies(resident);
            if (target is not MicrobeSpecies { IsBacteria: true } || density <= 0)
                continue;

            double cells = density * SulfideSources.Volume;
            foreach (var process in cache.GetActiveProcessList(target))
            {
                var route = CladeBudget.Route.Read(process, target, biome, cache);
                if (route.InputRate <= 0)
                    continue;

                var field = water[route.Donor];
                double demand = route.InputRate * cells;
                water[route.Donor] = route.Source == Compound.Sunlight ?
                    field with { LightNeighbours = field.LightNeighbours + demand } :
                    field with { Neighbours = field.Neighbours + demand };
            }
        }

        // A previous visit is independent of the current arrivals. Charge the mean demand
        // conditional on at least one group, so sparse patches retain untouched samples.
        double occupied = pressure.OccupiedFraction;
        foreach (var compound in HabitatResources.Compounds)
        {
            var field = water[compound];
            if (field.Background <= 0 || !SimulationParameters.GetCompound(compound).Uptake.HasValue)
                continue;

            double demand = compound switch
            {
                Compound.Ammonia => pressure.Ammonia,
                Compound.Phosphates => pressure.Phosphate,
                _ => ForagingEstimate.LocalDraw(compound, (field.Neighbours + field.LightNeighbours) * secondsPerDay),
            };

            // Half a representative day, using one division quota per day for growth.
            // Only diffuse inputs replace background. The plume keeps its own supply.
            double used = Math.Clamp(0.5 * (demand / occupied - field.Diffuse), 0, field.Background);
            water[compound] = field with { Prior = new PriorUse(occupied, used) };
        }

        return pressure;
    }

    public static NutrientField From(double mean, MarineChemistry.Plume plume, double coverage, double reachable)
    {
        if (mean <= 0 || plume.Excess <= 0 || coverage <= 0 || coverage >= 1 || mean <= plume.Background)
            return new NutrientField(mean, mean, 0, 0);

        double inside = plume.Background + (mean - plume.Background) / coverage;
        return new NutrientField(plume.Background, inside, coverage, Math.Clamp(reachable - coverage, 0, 1 - coverage));
    }

    /// <summary>
    ///   Focal and neighbour demand are costs per µL for one division. Average the response
    ///   over the spawner's Poisson group counts before combining background and plumes.
    ///   Approximate time spent in the same water by an exponential distribution with mean half
    ///   a cycle (a random observation during one division). The tail beyond exhaustion gives
    ///   zero transport. Evaluate the remaining water at its conditional mean concentration.
    /// </summary>
    public Encounter Sample(Compound compound, NutrientUptake transport, double focal, ForagingRules rules,
        double neighbours = 0, double groups = 0)
    {
        if (Inside <= 0)
            return default;

        var curve = transport.For(SimulationParameters.GetCompound(compound));
        var prior = Prior;
        double background = Background;
        double poor = 0;
        double shortage = 0;
        double depletedUptake = 0;
        double early = 0;
        double gradient = 0;
        double gain = 0;
        if (background <= 0)
        {
            shortage = 1;
        }
        else if (groups > 0 && neighbours > 0)
        {
            // Count sparse arrivals individually. Collapse the crowded tail to its conditional
            // mean to bound the work without capping the census or dropping any demand.
            double perGroup = neighbours / groups;
            double probability = Math.Exp(-groups);
            double remaining = 1;
            double demand = neighbours;
            for (int count = 0; count < 12 && remaining > 1e-10 && probability > 0; ++count)
            {
                double weight = Math.Min(probability, remaining);
                Accumulate(focal + count * perGroup, weight);
                remaining -= weight;
                demand -= weight * count * perGroup;
                probability *= groups / (count + 1);
            }

            if (remaining > 0)
                Accumulate(focal + Math.Max(0, demand) / remaining, remaining);
        }
        else
        {
            Accumulate(focal + neighbours, 1);
        }

        // Discharge is renewed at the source. Passive exposure is area weighted. A
        // detector can only redirect cells that are within range of a useful rise.
        double peak = IncomingRate(Inside);
        double fresh = IncomingRate(Background);
        double cue = Inside - Background >= Chemoreception.MinimumRelativeGain * Background ? Approach : 0;
        double ordinary = 1 - Coverage;
        double edge = (ordinary - cue) * EdgeFraction;
        double shortageGain = ordinary * Math.Max(0, shortage * fresh - depletedUptake);
        return new Encounter(ordinary * poor + Coverage * peak, ordinary * (fresh - poor),
            cue * (peak - fresh), ordinary * shortage, shortageGain, (cue + edge) * early, cue + edge * gradient,
            cue * (peak - poor) + edge * gain);

        double IncomingRate(double concentration)
        {
            return (1 - prior.Chance) * curve.Rate(concentration) +
                prior.Chance * curve.Rate(concentration - prior.Used);
        }

        void Accumulate(double draw, double weight)
        {
            if (prior.Used <= 0)
            {
                Observe(background, draw, weight);
                return;
            }

            Observe(background, draw, weight * (1 - prior.Chance));
            Observe(background - prior.Used, draw, weight * prior.Chance);
        }

        double MeanRate(double opening, double draw)
        {
            if (draw <= 0)
                return curve.Rate(opening);

            double time = 2 * opening / draw;
            double spent = Math.Exp(-time);
            double local = time < 0.001 ? opening * 0.5 : opening / (1 - spent) - draw * 0.5;
            return (1 - spent) * curve.Rate(local);
        }

        void Observe(double opening, double draw, double weight)
        {
            double rate = MeanRate(opening, draw);
            poor += weight * rate;

            // Behaviour thresholds are relative to undepleted background, even on arrival.
            double low = Below(rules.LeaveBelow);
            shortage += weight * low;

            // Exponential residence is memoryless. Once below the threshold, the same uptake
            // estimate starts at the threshold, or at the opening stock if already depleted.
            if (low > 0)
                depletedUptake += weight * low * MeanRate(Math.Min(opening, background * rules.LeaveBelow), draw);

            // Test each possible destination separately. A small chance of finding fresh
            // water must not become a guaranteed weak signal out of every exhausted sample.
            Compare(1, weight * (1 - prior.Chance));
            if (prior.Chance > 0)
                Compare(1 - prior.Used / background, weight * prior.Chance);

            void Compare(double destination, double chance)
            {
                double approach = Math.Min(rules.ApproachBelow, destination - rules.MinimumGain);
                early += chance * Math.Max(0, Below(approach) - low);
                double detectable = Math.Min(destination - Chemoreception.MinimumBackgroundGain,
                    destination / (1 + Chemoreception.MinimumRelativeGain));
                if (detectable < 0)
                    return;

                // A detected destination has its own concentration. Using the average
                // incoming water here would discount rare fresh encounters twice.
                double detected = chance * Below(detectable);
                gradient += detected;
                gain += detected * Math.Max(0, curve.Rate(destination * background) - rate);
            }

            double Below(double fraction)
            {
                double excess = opening - background * fraction;
                return excess <= 0 ? 1 : draw > 0 ? Math.Exp(-2 * excess / draw) : 0;
            }
        }
    }

    internal readonly record struct PriorUse(double Chance, double Used)
    {
        public double Mean => Chance * Used;
    }

    internal readonly record struct Encounter(double Passive, double Lost, double Rich, double Shortage,
        double ShortageGain, double Early, double Cue, double SignalGain)
    {
        public double Rate(double recovery, double directed, double shortageRecovery = 0)
        {
            double gain = Lost * recovery;
            if (shortageRecovery > 0 && Shortage > 0)
            {
                // ShortageGain already includes the probability of leaving for this nutrient.
                // Early moves and searches for the other nutrient can only recover the remaining loss.
                double other = Shortage < 1 ? (recovery - Shortage * shortageRecovery) / (1 - Shortage) : 0;
                gain = ShortageGain * shortageRecovery + Math.Max(0, Lost - ShortageGain) * other;
            }

            return Passive + gain + Rich * directed;
        }
    }
}
