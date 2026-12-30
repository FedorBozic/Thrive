namespace AutoEvo;

using System;
using System.Collections.Generic;
using Components;
using Systems;

/// <summary>
///   Expected contact combat for one cell in the opening community. The firing budget is
///   shared across targets and sites. Kills are independent of the ability to use the debris.
/// </summary>
internal sealed class InjectorHunt
{
    // Incidental drift in swimming score units.
    internal const double Drift = 6 * SurfaceActivity.PredationSpeedScale;

    private const double SearchSpeed = 0.25;

    // Configured speed of the seafloor current in the paired pursuit recordings.
    private const double ReferenceCurrent = 1.5;
    private const double OpeningSeconds = 20;

    private readonly Dictionary<Species, Attack> attacks = new(ReferenceEqualityComparer.Instance);

    private Intake throughput;
    private Intake jet;
    private double processingLimit;
    private double glycogenCapacity;
    private double publicShare;
    private LocalMetabolism.FoodBudget? food;

    public double ShotsPerSecond { get; private set; }
    public float ATPPerSecond { get; private set; }
    public bool CanFeed { get; private set; }
    public bool CanCollectNutrients { get; private set; }

    public static InjectorHunt? Plan(Species design, Patch patch, SimulationCache cache, CladeRules rules,
        List<CladeBudget>? opponents, PredationMovement movement, PatchResources resources, double catabolism,
        double glucoseBurn = 0, double stationary = 0, double? currentSpeed = null)
    {
        if (design is not MicrobeSpecies { IsBacteria: true } hunter)
            return null;

        foreach (var system in hunter.Organelles.Organelles)
        {
            if (system.Definition.PenetrationSlider != null)
            {
                var hunt = new InjectorHunt();
                double waterSpeed = currentSpeed ?? patch.BiomeTemplate.WaterCurrents.Speed;
                hunt.Schedule(hunter, system, patch, cache, rules, opponents, movement, resources, catabolism,
                    glucoseBurn, stationary, Math.Max(0, waterSpeed) / ReferenceCurrent);
                return hunt;
            }
        }

        return null;
    }

    // First access during the private jet. The earlier forecast applied this fraction
    // to the entire victim and is retained as a matched laboratory control.
    public static double InterceptedFraction(MicrobeSpecies hunter, Species prey, SimulationCache cache,
        PatchResources resources)
    {
        if (hunter.CanEngulf && cache.GetEngulfingCellSize(hunter) >=
            cache.GetBaseHexSizeForSpecies(prey) * Constants.ENGULF_SIZE_RATIO_REQ)
        {
            return 1;
        }

        var shape = hunter.Morphology;
        if (!resources.OrganicUptake || shape.OrganicShare <= 0)
            return 0;

        return InjectorWound.OrganicFraction(shape.OrganicShare, resources.Hydrolysis ? shape.HydrolaseShare : 0);
    }

    public Attack Against(Species target)
    {
        return attacks.GetValueOrDefault(target);
    }

    // Each real kill gets at most a day of collection. All prey share that day's transport,
    // storage and processing. Granules can also supply the interval until the next meal.
    public Meal Recover(CladeBudget victim, double killsPerHunter, double energyPerKill, double hunterCost,
        double importedLoad = 0)
    {
        var attack = Against(victim.Design);
        double meals = Math.Max(1, killsPerHunter);
        double nitrogen = Fraction(victim.NitrogenUnits, jet.Nitrogen, throughput.Nitrogen);
        double phosphorus = Fraction(victim.PhosphorusUnits, jet.Phosphorus, throughput.Phosphorus);
        if (food is { } budget)
        {
            // Forecast structure alone. No live bag is available at the census.
            double body = MicrobeSpecies.StructuralGlucose(victim.Mass);
            double collected = Fraction(body, jet.Glucose, throughput.Glucose);
            double release = Constants.COMPOUND_MAKEUP_RELEASE_FRACTION;
            double potential = budget.GlucosePerDay > 0 ? body * release / budget.GlucosePerDay * hunterCost : 0;

            // Ambient food already occupies part of the same catabolic machinery.
            // The strike and its nitrogen and phosphorus recovery remain independent.
            double remaining = budget.Throughput * Math.Max(0, 1 - importedLoad);
            double daily = Math.Min(budget.SupportedDays, remaining) * budget.GlucosePerDay;
            double use = daily;
            if (glycogenCapacity > 0 && killsPerHunter is > 0 and < 1)
            {
                // A steady-state average over all hunters. Only count glucose that fits in the
                // granules and can be consumed before the next kill, including other targets.
                use = Math.Min(daily + glycogenCapacity, daily / killsPerHunter);
            }

            double used = body > 0 ? Math.Min(collected, use / (meals * body)) : 0;
            return new Meal(used / release, nitrogen, phosphorus, collected / release, potential, used);
        }

        // Matched control with the original structural inventory and fixed energy per catch.
        double glucose = (victim.NitrogenUnits + victim.PhosphorusUnits) *
            Constants.ADDITIONAL_DIGESTIBLE_GLUCOSE_AMOUNT_MULTIPLIER;
        double sugar = Fraction(glucose, jet.Glucose, throughput.Glucose);
        double accessible = Math.Min(1, sugar / OrganicMatterFlux.Reference.Ingestion);
        double energy = Math.Min(accessible, processingLimit / (meals * energyPerKill));
        return new Meal(energy, nitrogen, phosphorus, accessible, energyPerKill,
            energy * OrganicMatterFlux.Reference.Ingestion);

        double Fraction(double body, double first, double daily)
        {
            if (body <= 0 || daily <= 0)
                return 0;

            double released = body * Constants.COMPOUND_MAKEUP_RELEASE_FRACTION;
            double direct = Math.Min(first, released) * attack.Interception;
            double available = direct + (released - direct) * publicShare;
            return Math.Min(available, daily / meals) / body;
        }
    }

    // One initial selection shared by all eligible groups. Include the strip swept by the
    // detection disc on the first pass, excluding encounters already counted by ordinary search.
    internal static double OpeningChance(double aggression, double groups, double advance = 0, double overlap = 0)
    {
        const double area = SulfideSources.Pitch * SulfideSources.Pitch;
        double radiusSquared = Constants.MICROBE_AI_PREY_RANGE_SQUARED * aggression;
        double strip = 2 * Math.Sqrt(radiusSquared) * advance / area;
        return -double.ExpM1(-groups * (Math.PI * radiusSquared / area + Math.Max(0, strip - overlap)));
    }

    internal static double InitialAdvance(double speed, double focus, double seconds, double flow)
    {
        // Count at most one crossing of the sample. A fast pass leaves less time both to
        // spot the target and to turn towards it. Closing speed in the seafloor current
        // was 5.88 units/s compared with 7.05 in still water.
        double distance = seconds * speed * Math.Sqrt(focus) / SurfaceActivity.PredationSpeedScale;
        double dwell = SearchSpeed / Math.Max(SearchSpeed, speed);
        return Math.Min(distance, SulfideSources.Pitch) * dwell * dwell / (1 + 0.2 * flow);
    }

    // Reaching a swimmer is distinct from keeping a port on it during a crossing.
    // Additional sites cover more angles but cannot help close the distance.
    internal static double Interception(double speed, double escape, double extra)
    {
        double aim = (speed * speed + Drift * Drift) * (1 + extra);
        return aim / (aim + escape * escape);
    }

    // A free cell can drift out of the sight disc while the other is anchored. This
    // loss of new search area applies only to the initial pass.
    internal static double SweepRetention(double aggression, double flow, double seconds)
    {
        double radius = Math.Sqrt(Constants.MICROBE_AI_PREY_RANGE_SQUARED * aggression);
        double drift = flow * seconds * Drift / SurfaceActivity.PredationSpeedScale;
        return drift > 0 ? radius / (radius + drift) : 1;
    }

    // Even after detection, a swimming hunter can be swept past a fixed target.
    // The seafloor observations already include ordinary drift. Compare the squared
    // speed towards the target with the extra drift above that reference.
    internal static double AnchoredApproach(double speed, double focus, double flow)
    {
        if (flow <= 1)
            return 1;

        double directed = speed * speed * focus;
        return (directed + Drift * Drift) / (directed + Drift * Drift * flow * flow);
    }

    // At equal amplitude a broad current can carry the hunter away for an entire
    // approach. Estimate the fraction of excess drift that persists beyond the
    // seafloor's spatial scale.
    internal static double PursuitRetention(double speed, double focus, double flow, double inverseScale)
    {
        double drift = PersistentDrift(flow, inverseScale);
        double closing = speed * Math.Sqrt(focus);
        return drift > 0 ? closing / (closing + drift) : 1;
    }

    // A drifting cell can leave the local sample before the next encounter. Compare
    // excess displacement over one pass with the distance to the edge. Two free
    // cells share some of the flow. Estimate the differential part using the same
    // shear proxy as GeneralAvoidPredationSelectionPressure. Two anchors stay put.
    internal static (double Free, double Anchored) SearchRetention(double flow, double inverseScale,
        double chaoticness, double window, double hunterAttached)
    {
        double distance = PersistentDrift(flow, inverseScale) * window / SurfaceActivity.PredationSpeedScale;
        if (distance <= 0)
            return (1, 1);

        const double edge = SulfideSources.Pitch * 0.5;
        double shear = Math.Clamp(flow * ReferenceCurrent * inverseScale * Math.Sqrt(Math.Max(0, chaoticness)), 0, 3);
        double shared = edge / (edge + distance * shear / (1 + shear));
        double separate = edge / (edge + distance);
        return (shared + hunterAttached * (separate - shared), separate + hunterAttached * (1 - separate));
    }

    // Nominal tidepool throats span 29–36 world units across a 95-unit sample.
    // A hunter must travel far enough to take advantage of a turn at a bank.
    internal static double Confinement(double speed, double focus, double window)
    {
        const double width = 32;
        double travel = speed * Math.Sqrt(focus) * window / SurfaceActivity.PredationSpeedScale;
        return (1 - width / SulfideSources.Pitch) * Math.Min(1, travel / width);
    }

    // Repeated opportunities after a missed approach converge to one selection
    // even in a crowded pool. The probability here includes selecting any group.
    internal static double ConfinedOpening(double chance, double confinement)
    {
        return chance / (1 - confinement * (1 - chance));
    }

    // A swimmer can cross the hunter's path again after a missed pass. Both must
    // cover the channel. Apply retries to the probability of a successful pass so
    // the resulting rate cannot exceed the rate of opportunities before alignment.
    internal static double ConfinedSearch(double success, double hunterConfinement, double preyConfinement)
    {
        double banks = Math.Min(hunterConfinement, preyConfinement);
        return success > 0 && banks > 0 ? ConfinedOpening(success, banks) / success : 1;
    }

    // The port starts ready. Both phases share one clock, even when their prey mixes differ.
    internal static (double OpeningScale, double SearchRate) EncounterRates(double openingTime, double search,
        double occupied)
    {
        if (openingTime >= 1)
            return (1 / openingTime, 0);

        return (1, search * (1 - openingTime) / (1 + search * occupied));
    }

    private static double PersistentDrift(double flow, double inverseScale)
    {
        const double seafloorScale = 0.5;
        double broad = Math.Clamp(1 - inverseScale / seafloorScale, 0, 1);
        return Drift * Math.Max(0, flow - 1) * broad;
    }

    private void Schedule(MicrobeSpecies hunter, OrganelleTemplate weapon, Patch patch, SimulationCache cache,
        CladeRules rules, List<CladeBudget>? opponents, PredationMovement movement, PatchResources resources,
        double catabolism, double glucoseBurn, double stationary, double flow)
    {
        var cycle = InjectorCombat.Cycle.From(weapon);
        double cost = cycle.ReassemblyATP * cache.WorldSettings.EnergyCostMultiplier;
        double interval = cycle.Duration;
        if (cost > 0)
        {
            if (movement.Available <= 0)
                return;

            // Reassembly can interrupt propulsion. Stretch the cycle only if even stopping
            // the motors cannot supply the live reassembly rate.
            interval += Math.Max(0, cost / movement.Available - cycle.ReassemblyDuration);
        }

        var layout = InjectorUpgrades.From(weapon.Upgrades);
        double aggression = hunter.Behaviour.Aggression / Constants.MAX_SPECIES_AGGRESSION;
        double activity = hunter.Behaviour.Activity / Constants.MAX_SPECIES_ACTIVITY;
        double focus = hunter.Behaviour.Focus / Constants.MAX_SPECIES_FOCUS;
        var posture = SurfaceActivity.Estimate(hunter, patch.Biome);
        double desiredSpeed = posture.Speed(cache.GetSpeedForSpecies(hunter), cache.PredationCrawlSpeedScale) *
            Math.Sqrt(activity);
        double extra = (layout.Abundance - 1) * (0.5 + layout.Spread / 200.0);
        double radius = 4 * Constants.MICROBE_MIN_ABSORB_RADIUS * hunter.Morphology.Scale;
        double volume = Math.PI * radius * radius * MicrobeSpawner.MicrolitresPerArea;
        double window = Math.Min(OpeningSeconds, rules.SecondsPerDay);

        // Match MicrobeTerrainSystem.SetPatch. A glaciated pool has no banks.
        bool tidepool = patch.BiomeType == BiomeType.Tidepool;
        bool banks = tidepool && patch.Background == patch.BiomeTemplate.Background;
        bool interrupted = banks || patch.BiomeType == BiomeType.Vents;
        bool swimmingHunter = banks && posture.Attached == 0 && SurfaceActivity.HasSwimmingPropulsion(hunter);
        double neighbours = 0;
        double groups = 0;
        var targets = new List<Target>();
        if (opponents == null)
        {
            foreach (var (resident, density) in patch.SpeciesInPatch)
                Consider(cache.ResolveSpecies(resident), density, null);
        }
        else
        {
            foreach (var cell in opponents)
                Consider(cell.Design, cell.Opening, cell.Movement);
        }

        if (groups <= 0)
            return;

        double nearby = OpeningChance(aggression, groups);
        double retained = SweepRetention(aggression, flow, window);
        var water = patch.BiomeTemplate.WaterCurrents;
        var searchRetention = SearchRetention(flow, water.InverseScale, water.Chaoticness, window, posture.Attached);
        double retention, confinement, coverage;
        double speed, pursuit, shots, occupied, immediate, swept, openingShots, openingTime, anchoredApproach;
        double openingScale, searchRate;

        // Charge only the cycles actually scheduled across all prey. Fully funded cells
        // finish on the first pass. For constrained cells solve for the thrust left after
        // those shots, bracketing the solution in case the firing rate changes steeply.
        float low = 0;
        float high = movement.Power();
        float power = high;
        for (int pass = 0; ; ++pass)
        {
            speed = desiredSpeed * power;
            pursuit = aggression * speed * speed / (speed * speed + SearchSpeed * SearchSpeed);

            // A planted pilus fixes the direction of the front port even when the cell moves
            // towards its target. Additional sites still cover their own angles.
            double alignment = (0.2 + 0.5 * pursuit + 0.2 * focus) * (1 - 0.75 * posture.Attached);
            coverage = 1 - (1 - alignment) * Math.Pow(0.75, extra);

            // A fast pass shortens the time to recognise and turn towards a new target.
            // Scale the sustained search by time in range above the reference speed.
            // Keep the incidental contact rate even for extremely fast swimmers.
            double dwell = SearchSpeed / Math.Max(SearchSpeed, speed);
            double search = Math.Max(0.15, (0.15 + 1.5 * pursuit) * dwell) * coverage / 10;
            double approach = speed * speed / (speed * speed + Drift * Drift) * (1 - 0.75 * posture.Attached);
            double advance = InitialAdvance(speed, focus, window, flow);
            double overlap = approach > 0 ? search * window / approach : 0;
            double perGroup = approach / groups / rules.SecondsPerDay;
            immediate = nearby * perGroup;
            swept = (OpeningChance(aggression, groups, advance, overlap) - nearby) * perGroup;
            anchoredApproach = AnchoredApproach(speed, focus, flow);
            retention = PursuitRetention(speed, focus, flow, water.InverseScale);
            confinement = banks ? Confinement(speed, focus, window) : 0;
            shots = occupied = openingShots = openingTime = 0;
            for (int i = 0; i < targets.Count; ++i)
                targets[i] = AttackTarget(targets[i]);

            // A new contact waits for the preceding cycle and any delayed return.
            // Only actual strikes spend reassembly ATP, shared across all prey and sites.
            (openingScale, searchRate) = EncounterRates(openingTime, search, occupied);
            ShotsPerSecond = openingShots * openingScale + shots * searchRate;
            ATPPerSecond = (float)(ShotsPerSecond * cost);
            float funded = movement.Power(ATPPerSecond);
            if (Math.Abs(funded - power) < 1e-6f || pass >= 24)
                break;

            if (funded < power)
            {
                high = power;
            }
            else
            {
                low = power;
            }

            power = pass < 4 && funded > low && funded < high ? funded : (low + high) * 0.5f;
        }

        double recoverable = 0;
        foreach (var target in targets)
        {
            double kills = (target.OpeningKills * openingScale + target.Kills * searchRate) * rules.SecondsPerDay;
            if (resources.LegacyInjectorRecovery)
            {
                attacks[target.Prey] = new Attack(kills, target.Recovery);
                recoverable += kills * target.Recovery * PredationEffectivenessPressure.Biomass(target.Prey) *
                    ResourceSupply.EnergyPerBiomass;
            }
            else
            {
                CanCollectNutrients |= kills > 0;
                attacks[target.Prey] = new Attack(kills, 0, target.Recovery);
            }
        }

        double processing = catabolism * ResourceSupply.EnergyPerCatabolicCapacity;
        if (!resources.LegacyInjectorRecovery)
        {
            if (!CanCollectNutrients)
                return;

            CanFeed = processing > 0;
            publicShare = 1 / (1 + neighbours);

            // Match the clade's float upkeep before converting to the food ledger's doubles.
            double upkeep = (float)(stationary + movement.Paid(ATPPerSecond));
            SetThroughput(hunter, cache, rules, processing, catabolism, glucoseBurn, upkeep + ATPPerSecond,
                resources.MetabolicInjector);
            return;
        }

        double uptake = recoverable > 0 ? Math.Min(1, processing / recoverable) : 0;
        CanCollectNutrients = CanFeed = uptake > 0;
        foreach (var (target, attempt) in attacks)
            attacks[target] = new Attack(attempt.Kills, attempt.Recovery * uptake);

        void Consider(Species design, double density, PredationMovement? opening)
        {
            if (density <= 0 || design is not MicrobeSpecies prey)
                return;

            // A spill is public even to relatives and impenetrable neighbours. Use the
            // expected extra groups within the live search radius in this habitat.
            neighbours += MicrobeSpawner.ExpectedGroups(prey, density, volume);
            if (design.ID == hunter.ID)
                return;

            int armor = MicrobeInternalCalculations.CalculateArmorPoints(prey.Organelles.Organelles);
            double damage = InjectorCombat.Damage(weapon, armor);

            // The AI skips fully blocked targets, including during a pursuit of another cell.
            if (damage <= 0)
                return;

            var surface = SurfaceActivity.Estimate(prey, patch.Biome);

            // Both armed participants start with their own pre-shot budget. Using the other
            // cell's freshly scheduled shots here would make the result depend on census order.
            var budget = opening ?? PredationMovement.For(prey, cache.GetEnergyBalanceForSpecies(prey, patch.Biome));
            double travel = surface.Speed(cache.GetSpeedForSpecies(prey), cache.PredationCrawlSpeedScale) *
                Math.Sqrt(prey.Behaviour.Activity / Constants.MAX_SPECIES_ACTIVITY) * budget.Power();
            double escape = travel * (0.75 + prey.Behaviour.Fear / Constants.MAX_SPECIES_FEAR);
            double count = MicrobeSpawner.ExpectedGroups(prey, density, SulfideSources.Volume);
            groups += count;
            double healing = InjectorEncounter.HealingFraction(budget, cache.GetStorageCapacity(prey, Compound.ATP),
                rules.SecondsPerDay);
            double bankTurns = swimmingHunter && surface.Attached == 0 && SurfaceActivity.HasSwimmingPropulsion(prey) ?
                Confinement(travel, 1, window) : 0;
            targets.Add(new Target(prey, count, damage, surface, escape, bankTurns, budget.Power(), healing,
                MicrobeInternalCalculations.CalculateBaseHealth(prey) * (prey.IsBacteria ? 1 : 2),
                InterceptedFraction(hunter, prey, cache, resources)));
        }

        Target AttackTarget(Target target)
        {
            double closing = (speed + Drift) / (speed + Drift + target.Escape);
            double aim = Interception(speed, target.Escape, extra);
            double encounters = target.Groups * closing * aim;
            double retries = ConfinedSearch(coverage * closing * aim, confinement, target.BankTurns);

            // Fast approaches often overshoot. Allow a focused hunter to come back during
            // the same attack sequence. Each further hit spends another shared firing cycle.
            double duration = (2 + 6 * focus + 4 * pursuit) * closing / (1 + speed / SearchSpeed);
            double crossing = (1 - target.Power) * aim * Math.Min(1, target.Escape / Math.Max(speed, Drift));

            // Average encounters after counting whole strikes. Armour and attachment each
            // apply once, to a single colony member. No toxin resistance applies to a spike.
            double kills = 0;
            double openingKills = 0;
            var surface = target.Surface;
            var free = Sequence(false);
            var attached = surface.Attached > 0 ? Sequence(true) : default;
            double reduced = target.Damage * (1 - PilusStrength.DamageReduction(surface.Pili.Adhesion));
            double duty = interrupted ? SurfaceActivity.InterruptedCrawl(surface.Pili).Attached : 1;
            var protection = new InjectorEncounter.Protection(attached, reduced, duty);
            Strike(1 - surface.Attached, false);
            if (surface.Attached > 0)
                Strike(surface.Attached, true);

            return target with { Kills = kills, OpeningKills = openingKills };

            InjectorEncounter Sequence(bool anchored)
            {
                return InjectorEncounter.Estimate(interval, duration, speed, target.Escape, focus, power,
                    crossing, flow, anchored ? 1 - posture.Attached : posture.Attached, anchored, confinement * aim);
            }

            void Strike(double fraction, bool anchored)
            {
                // A pilus cancels drift on its own cell. Resolve each prey posture before
                // averaging, so the extra risk applies on the same paths as protection.
                double oneAnchored = anchored ? 1 - posture.Attached : posture.Attached;
                bool changes = surface.Crawling > 0 && (!anchored || interrupted);
                var result = changes ?
                    free.Resolve(target.Health, target.Damage, interval, rules.SecondsPerDay,
                        target.HealingFraction, protection, anchored) :
                    (anchored ? attached : free).Resolve(target.Health, anchored ? reduced : target.Damage,
                        interval, rules.SecondsPerDay, target.HealingFraction);
                double weight = encounters * fraction;
                if (anchored)
                    weight *= 1 - oneAnchored * (1 - anchoredApproach);

                double opening = weight * (immediate + swept * (1 - oneAnchored * (1 - retained)));
                if (anchored)
                    opening *= 1 - oneAnchored * (1 - retention);

                if (confinement > 0 && opening > 0)
                {
                    double share = target.Groups / groups * fraction / rules.SecondsPerDay;
                    opening = share * ConfinedOpening(opening / share, confinement);
                }

                // Only ordinary search changes. Keep the opening and wounded returns
                // separate, then charge all resulting strikes to the same clock.
                if (tidepool)
                {
                    weight *= retries;
                }
                else
                {
                    weight *= anchored ? searchRetention.Anchored : searchRetention.Free;
                }

                double time = interval * result.Shots + result.Waiting;
                kills += weight * result.Kills;
                shots += weight * result.Shots;
                occupied += weight * time;
                openingKills += opening * result.Kills;
                openingShots += opening * result.Shots;
                openingTime += opening * time;
            }
        }
    }

    private void SetThroughput(MicrobeSpecies hunter, SimulationCache cache, CladeRules rules, double processing,
        double catabolism, double glucoseBurn, double maintenance, bool metabolic)
    {
        const double duration = (OrganelleReleaseHelpers.FirstRelease - CytoplasmSpill.Start) /
            Constants.MEMBRANE_DISSOLVE_SPEED;
        var geometry = hunter.Organelles.BacterialGeometry;
        var transport = new NutrientUptake(hunter.MembraneType.ResourceAbsorptionFactor *
            cache.GetPhysiology(hunter).UptakeFactor, geometry);
        var growth = MicrobeReproductionSystem.CalculateFreeCompoundsAndLimits(cache.WorldSettings,
            hunter.Morphology.RelativeVolume, false, 1, 1).RemainingAllowedCompoundUse;
        var costs = cache.GetTotalReproductionCost(hunter);
        double nitrogen = costs[Compound.Ammonia];
        double phosphorus = costs[Compound.Phosphates];
        double combined = nitrogen + phosphorus;
        processingLimit = processing;
        double glucoseUse = glucoseBurn * (catabolism > 0 ? Math.Min(1, maintenance / catabolism) : 0);
        if (metabolic)
        {
            var budget = LocalMetabolism.Food(glucoseBurn, catabolism, maintenance,
                combined * rules.ReproductionATPPerUnit, hunter.BiomassPerCell, rules.SecondsPerDay);
            food = budget;
            glucoseUse = budget.GlucosePerDay * budget.SupportedDays / rules.SecondsPerDay;
            CanFeed = glucoseUse > 0;
        }

        jet = new Intake(Rate(Compound.Glucose) * duration, Rate(Compound.Ammonia) * duration,
            Rate(Compound.Phosphates) * duration);
        throughput = new Intake(Budget(Compound.Glucose, glucoseUse),
            Budget(Compound.Ammonia, growth * nitrogen / combined),
            Budget(Compound.Phosphates, growth * phosphorus / combined));

        double Rate(Compound compound) => transport.For(SimulationParameters.GetCompound(compound)).MaximumRate;

        double Budget(Compound compound, double consumption)
        {
            double capacity = cache.GetStorageCapacity(hunter, compound, out float reserve);
            if (compound == Compound.Glucose)
                glycogenCapacity = reserve;

            return capacity > 0 ? Math.Min(Rate(compound) * rules.SecondsPerDay,
                capacity + consumption * rules.SecondsPerDay) : 0;
        }
    }

    internal readonly record struct Attack(double Kills, double Recovery, double Interception = 0);

    // Potential is game energy per kill before uptake and daily use limits. Accessible and Energy
    // are fractions of it. Carbon, Nitrogen and Phosphorus are fractions of the whole victim.
    internal readonly record struct Meal(double Energy, double Nitrogen, double Phosphorus, double Accessible,
        double Potential, double Carbon);

    private readonly record struct Target(MicrobeSpecies Prey, double Groups, double Damage, SurfaceActivity Surface,
        double Escape, double BankTurns, double Power, double HealingFraction, double Health, double Recovery,
        double Kills = 0, double OpeningKills = 0);

    private readonly record struct Intake(double Glucose, double Nitrogen, double Phosphorus);
}
