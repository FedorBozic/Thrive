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
        List<CladeBudget>? opponents, double surplus, PatchResources resources, double catabolism,
        double glucoseBurn = 0, double maintenance = 0)
    {
        if (design is not MicrobeSpecies { IsBacteria: true } hunter)
            return null;

        foreach (var system in hunter.Organelles.Organelles)
        {
            if (system.Definition.PenetrationSlider != null)
            {
                var hunt = new InjectorHunt();
                hunt.Schedule(hunter, system, patch, cache, rules, opponents, surplus, resources, catabolism,
                    glucoseBurn, maintenance);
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
    public Meal Recover(CladeBudget victim, double killsPerHunter, double energyPerKill, double hunterCost)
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
            double daily = budget.SupportedDays * budget.GlucosePerDay;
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

    private void Schedule(MicrobeSpecies hunter, OrganelleTemplate weapon, Patch patch, SimulationCache cache,
        CladeRules rules, List<CladeBudget>? opponents, double surplus, PatchResources resources, double catabolism,
        double glucoseBurn, double maintenance)
    {
        var cycle = InjectorCombat.Cycle.From(weapon);
        double cost = cycle.ReassemblyATP * cache.WorldSettings.EnergyCostMultiplier;
        double interval = cycle.Duration;
        if (cost > 0)
        {
            if (surplus <= 0)
                return;

            // Only reassembly stalls. Even during continuous contact allow no more ATP than
            // the cell can supply after its other costs.
            interval += Math.Max(0, cost / surplus - cycle.ReassemblyDuration);
        }

        var layout = InjectorUpgrades.From(weapon.Upgrades);
        double aggression = hunter.Behaviour.Aggression / Constants.MAX_SPECIES_AGGRESSION;
        double activity = hunter.Behaviour.Activity / Constants.MAX_SPECIES_ACTIVITY;
        double focus = hunter.Behaviour.Focus / Constants.MAX_SPECIES_FOCUS;
        double speed = cache.GetSpeedForSpecies(hunter, patch.Biome) * Math.Sqrt(activity);
        double pursuit = aggression * speed / (speed + 6);
        double alignment = 0.2 + 0.5 * pursuit + 0.2 * focus;
        double extra = (layout.Abundance - 1) * (0.5 + layout.Spread / 200.0);
        double coverage = 1 - (1 - alignment) * Math.Pow(0.75, extra);

        double shots = 0;
        double recoverable = 0;
        double neighbours = 0;
        double radius = 4 * Constants.MICROBE_MIN_ABSORB_RADIUS * hunter.Morphology.Scale;
        double volume = Math.PI * radius * radius * MicrobeSpawner.MicrolitresPerArea;
        if (opponents == null)
        {
            foreach (var (resident, density) in patch.SpeciesInPatch)
                Consider(cache.ResolveSpecies(resident), density);
        }
        else
        {
            foreach (var cell in opponents)
                Consider(cell.Design, cell.Opening);
        }

        // A new contact waits for any preceding shot to finish. This bounds the combined
        // rate even if several prey are simultaneously within reach of different sites.
        double available = 1 / (1 + shots * interval);
        ShotsPerSecond = shots * available;
        ATPPerSecond = (float)(ShotsPerSecond * cost);
        double processing = catabolism * DissolvedOrganicPressure.EnergyPerCatabolicCapacity;
        if (!resources.LegacyInjectorRecovery)
        {
            if (!CanCollectNutrients)
                return;

            CanFeed = processing > 0;
            publicShare = 1 / (1 + neighbours);
            foreach (var (target, attempt) in attacks)
                attacks[target] = attempt with { Kills = attempt.Kills * available };

            SetThroughput(hunter, cache, rules, processing, catabolism, glucoseBurn, maintenance + ATPPerSecond,
                resources.MetabolicInjector);
            return;
        }

        double uptake = recoverable > 0 ? Math.Min(1, processing / (recoverable * available)) : 0;
        CanCollectNutrients = CanFeed = uptake > 0;
        foreach (var (target, attempt) in attacks)
            attacks[target] = new Attack(attempt.Kills * available, attempt.Recovery * uptake);

        void Consider(Species design, double density)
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
            double movement = surface.Speed(cache.GetSpeedForSpecies(prey)) *
                Math.Sqrt(prey.Behaviour.Activity / Constants.MAX_SPECIES_ACTIVITY);
            double escape = movement * prey.Behaviour.Fear / Constants.MAX_SPECIES_FEAR;
            double closing = (speed + 6) / (speed + escape + 6);

            // Provisional contact and retention times in gameplay seconds. Drift and
            // approaching prey allow a stationary cell to strike back. Groups arrive together.
            double encounters = MicrobeSpawner.ExpectedGroups(prey, density, SulfideSources.Volume) *
                (0.1 + movement / (movement + 6) + 2 * pursuit) * coverage * closing / 10;
            double duration = (2 + 6 * focus + 4 * pursuit) * closing;
            double retention = Math.Exp(-interval / duration);
            double health = MicrobeInternalCalculations.CalculateBaseHealth(prey) * (prey.IsBacteria ? 1 : 2);

            // Average encounters after counting whole strikes. Armour and attachment each
            // apply once, to a single colony member. No toxin resistance applies to a spike.
            double kills = 0;
            Strike(1 - surface.Attached, damage);
            if (surface.Attached > 0)
                Strike(surface.Attached, damage * (1 - PilusStrength.DamageReduction(surface.Pili.Adhesion)));

            double recovery = InterceptedFraction(hunter, prey, cache, resources);
            kills *= rules.SecondsPerDay;
            if (!resources.LegacyInjectorRecovery)
            {
                CanCollectNutrients |= kills > 0;
                attacks[prey] = new Attack(kills, 0, recovery);
                return;
            }

            attacks[prey] = new Attack(kills, recovery);
            recoverable += kills * recovery * PredationEffectivenessPressure.Biomass(prey) *
                ResourceSupply.EnergyPerBiomass;

            void Strike(double fraction, double hit)
            {
                double hits = Math.Max(1, Math.Ceiling(health / hit));
                kills += encounters * fraction * Math.Pow(retention, hits - 1);
                shots += encounters * fraction * (1 - Math.Pow(retention, hits)) / (1 - retention);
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

    private readonly record struct Intake(double Glucose, double Nitrogen, double Phosphorus);
}
