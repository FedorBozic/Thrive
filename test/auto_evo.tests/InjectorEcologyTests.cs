using System;
using System.Collections.Generic;
using System.Linq;
using AutoEvo;
using GdUnit4;
using static GdUnit4.Assertions;
using Recovery = AutoEvo.PreyNutrient.Recovery;

/// <summary>
///   Wild mutation plans and matched clade communities with deliberately equipped carriers.
///   Exercise contact, selection and material budgets independently of live input.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class InjectorEcologyTests
{
    [TestCase]
    public void WildAcquisitionUsesOneSystemAndPaysForBothPartsOfTheFeedingPlan()
    {
        var world = World();
        var parent = Strain(world);
        var actions = new CladeMutations(world.Map.CurrentPatch!, new SimulationCache(world.WorldSettings),
            world.AutoEvoGlobalCache, new Random(17), 17, true);
        var definition = SimulationParameters.Instance.GetOrganelleType("contractileInjector");
        var plans = CladeRules.For(world)!.Niches["predator"].Strategies;
        var simple = plans.Single(p => p.System == definition.InternalName);
        var feeding = plans.Single(p => p.Steps.Any(s => s.System == definition.InternalName));
        AssertThat(definition.AutoEvoCanPlace).IsFalse();
        AssertThat(definition.AutoEvoCanDevelop).IsTrue();
        AssertThat(actions.TryPlan(parent, simple, definition.MPCost - 1).HasValue).IsFalse();
        var result = actions.TryPlan(parent, simple, definition.MPCost)!.Value;
        var carrier = (MicrobeSpecies)result.Species;
        AssertThat(result.MP).IsEqual(0.0);
        AssertThat(carrier.Organelles.Count(o => o.Definition == definition)).IsEqual(1);
        AssertThat(actions.TryPlan(carrier, simple, 100).HasValue).IsFalse();
        AssertThat(actions.TryPlan(parent, feeding, definition.MPCost).HasValue).IsFalse();
        var shape = parent.Morphology with { OrganicShare = 5 };
        double total = definition.MPCost + parent.Morphology.MutationCostTo(shape);
        var feeder = actions.TryPlan(parent, feeding, total)!.Value;
        AssertThat(feeder.MP).IsEqual(0.0);
        AssertThat(((MicrobeSpecies)feeder.Species).Morphology.OrganicShare).IsEqual(5);
        AssertThat(CladeRules.Divergence(parent, (MicrobeSpecies)feeder.Species)).IsEqual(2);
        AssertThat(parent.Organelles.Any(o => o.Definition == definition)).IsFalse();
        AssertThat(parent.Morphology.OrganicShare).IsEqual(0);
    }

    [TestCase]
    public void GranulesAreOptionalPaidEquipmentAndPreserveInjectorDraws()
    {
        var world = World();
        var parent = Strain(world);
        var control = new AutoEvoGlobalCache(world.WorldSettings) { DisableCarbohydrateReserves = true };
        var cache = new SimulationCache(world.WorldSettings);
        var system = SimulationParameters.Instance.GetOrganelleType("glycogenGranules");
        var plan = new MutationPlan { Type = MutationPlan.Operation.AcquireSystem, System = system.InternalName };
        var actions = Actions(world.AutoEvoGlobalCache, 1);
        AssertThat(Actions(control, 1).TryPlan(parent, plan, 100).HasValue).IsFalse();
        AssertThat(actions.TryPlan(parent, plan, system.MPCost - 1).HasValue).IsFalse();
        var acquired = actions.TryPlan(parent, plan, system.MPCost)!.Value;
        var carrier = (MicrobeSpecies)acquired.Species;
        AssertThat(acquired.MP).IsEqual(0.0);
        AssertThat(actions.TryPlan(carrier, plan, 100).HasValue).IsFalse();
        AssertThat(CladeRules.Divergence(parent, carrier)).IsEqual(1);
        var removed = CladeMutations.WithoutSystem(carrier, system);
        AssertThat(removed.Organelles.Count).IsEqual(parent.Organelles.Count);
        AssertThat(removed.Organelles.Any(o => o.Definition == system)).IsFalse();

        // Leave non-weapon choices available. If only the injector is eligible in the old pool,
        // preserving its probability means that every such draw must still offer the injector.
        var bare = SimulationCacheTestFixtures.CreateMicrobe(354, "bare", "single", "cytoplasm");
        var any = new MutationPlan { Type = MutationPlan.Operation.AcquireSystem };
        bool injector = false;
        bool granules = false;
        for (int i = 0; i < 64; ++i)
        {
            var before = (MicrobeSpecies)Actions(control, i).TryPlan(bare, any, 100)!.Value.Species;
            var after = (MicrobeSpecies)Actions(world.AutoEvoGlobalCache, i).TryPlan(bare, any, 100)!.Value.Species;
            bool armed = after.Organelles.Any(o => o.Definition.PenetrationSlider != null);
            AssertThat(armed).IsEqual(before.Organelles.Any(o => o.Definition.PenetrationSlider != null));
            injector |= armed;
            granules |= after.Organelles.Any(o => o.Definition == system);
        }

        AssertThat(injector && granules).IsTrue();

        CladeMutations Actions(AutoEvoGlobalCache global, int seed)
        {
            return new CladeMutations(world.Map.CurrentPatch!, cache, global, new Random(seed), seed, true);
        }
    }

    [TestCase]
    public void WildTuningChangesOnlyOnePaidSliderAndPreservesTheInheritedLayout()
    {
        var world = World();
        var actions = new CladeMutations(world.Map.CurrentPatch!, new SimulationCache(world.WorldSettings),
            world.AutoEvoGlobalCache, new Random(17), 17, true);
        var plan = CladeRules.For(world)!.Niches["predator"].Strategies
            .Single(p => p.Type == MutationPlan.Operation.AdjustInjector);
        var parent = Carrier(world, sites: 6);
        AssertThat(actions.TryPlan(Strain(world), plan, 100).HasValue).IsFalse();
        AssertThat(actions.TryPlan(parent, plan, 4).HasValue).IsFalse();
        var observed = new System.Collections.Generic.HashSet<OrganelleSlider.Kind>();
        for (int i = 0; i < 30; ++i)
        {
            var mutant = actions.TryPlan(parent, plan, 5)!.Value;
            var child = (MicrobeSpecies)mutant.Species;
            var weapon = child.Organelles.Single(o => o.Definition.PenetrationSlider != null);
            AssertThat(mutant.MP).IsEqual(0.0);
            AssertThat(InjectorUpgrades.From(weapon.Upgrades).Abundance).IsEqual(6);
            observed.Add(weapon.Definition.Sliders.Values.Single(s => s.Level(weapon.Upgrades) == 1).Effect);
        }

        AssertThat(observed.Count).IsEqual(3);
        var original = parent.Organelles.Single(o => o.Definition.PenetrationSlider != null);
        AssertThat(original.Definition.Sliders.Values.All(s => s.Level(original.Upgrades) == 0)).IsTrue();
    }

    [TestCase]
    public void BlockedTargetsAndEmptyWaterCostNoATP()
    {
        var world = World();
        var hunter = Carrier(world);
        var prey = (MicrobeSpecies)world.PlayerSpecies;
        var alone = Allocate(world, (hunter, 100));
        var blocked = Allocate(world, (hunter, 100), (Wall(prey, 5), 100));
        var exposed = Allocate(world, (hunter, 100), (prey, 100));
        AssertThat(alone.Cells[0].Injector!.ShotsPerSecond).IsEqual(0.0);
        AssertThat(blocked.Cells[0].Injector!.ATPPerSecond).IsEqual(0.0f);
        AssertThat(blocked.Cells[1].Killed).IsEqual(0.0);
        AssertThat(exposed.Cells[0].Injector!.ATPPerSecond).IsGreater(0.0f);
        AssertThat(exposed.Cells[0].Cost).IsGreater(blocked.Cells[0].Cost);
        AssertThat(exposed.Cells[1].Killed).IsGreater(0.0);
        AssertThat(exposed.Cells[1].Unrecovered).IsLess(exposed.Cells[1].Killed);
        AssertThat(exposed.Cells[0].PreySupport).IsGreater(0.0);
    }

    [TestCase]
    public void SpillFeedsAnUnmodifiedMembraneWithoutChangingStrikesOrSpendingTheSameDayTwice()
    {
        var world = World();
        var hunter = Carrier(world);
        var prey = Strain(world);
        var legacy = new AutoEvoGlobalCache(world.WorldSettings) { LegacyInjectorRecovery = true };
        var old = Allocate(world, legacy, (hunter, 1), (prey, 1));
        var site = Allocate(world, (hunter, 1), (prey, 1));
        var hunt = site.Cells[0].Injector!;
        AssertThat(hunt.ShotsPerSecond).IsEqual(old.Cells[0].Injector!.ShotsPerSecond);
        AssertThat(hunt.ATPPerSecond).IsEqual(old.Cells[0].Injector!.ATPPerSecond);
        AssertThat(hunt.Against(prey).Kills).IsEqual(old.Cells[0].Injector!.Against(prey).Kills);
        AssertThat(old.Cells[0].PreySupport).IsEqual(0.0);
        AssertThat(site.Cells[0].PreySupport).IsGreater(0.0);
        var award = site.Awards.Single(a => a.Injected > 0);
        double release = Constants.COMPOUND_MAKEUP_RELEASE_FRACTION;
        AssertThat(award.Nitrogen / award.Injected).IsGreater(0.85).IsLessEqual(release);
        AssertThat(award.Phosphorus / award.Injected).IsGreater(0.85).IsLessEqual(release);
        AssertThat(award.Carbon).IsGreater(0.0).IsLess(award.Nitrogen);

        var many = hunt.Recover(site.Cells[1], 10, award.Supply.EnergyPerKill, award.Cell.Cost);
        AssertThat(many.Nitrogen).IsGreater(0.0).IsLess(0.5);
        AssertThat(many.Phosphorus).IsGreater(0.0).IsLess(0.5);
        AssertThat(many.Energy * 10).IsEqualApprox(award.Spill!.Value.Energy, 1e-10);

        // Price the very same strike with the previous glucose inventory and energy convention.
        var control = new AutoEvoGlobalCache(world.WorldSettings) { FixedInjectorEnergy = true };
        var baseline = Allocate(world, control, (hunter, 1), (prey, 1)).Awards.Single(a => a.Injected > 0);
        AssertThat(baseline.Injected).IsEqual(award.Injected);
        AssertThat(baseline.Nitrogen).IsEqual(award.Nitrogen);
        AssertThat(baseline.Phosphorus).IsEqual(award.Phosphorus);
        AssertThat(baseline.Density).IsLess(award.Density);

        // Even a group immune to the weapon can compete for the public cloud.
        var neighbours = Wall(Strain(world), 5);
        var crowded = Allocate(world, (hunter, 1), (prey, 1), (neighbours, 100000));
        var shared = crowded.Awards.Single(a => a.Injected > 0);
        AssertThat(shared.Nitrogen / shared.Injected).IsLess(award.Nitrogen / award.Injected);
        AssertThat(shared.Phosphorus / shared.Injected).IsLess(award.Phosphorus / award.Injected);
    }

    [TestCase]
    public void IsolatedWalledHunterCanCollectTheBodyButIsLimitedByCatabolism()
    {
        // The isolated AI scavenging trial empties the victim's stores. Compare the
        // forecast's one day to the same structural inventory before nutrient clipping.
        var world = World();
        var hunter = SimulationCacheTestFixtures.CreateMicrobe(2, "carrier", "single", "cytoplasm",
            "contractileInjector", "peptidoglycan");
        hunter.Morphology = hunter.Morphology with { OrganicShare = 10, HydrolaseShare = 5 };
        hunter.OnEdited();
        var victim = SimulationCacheTestFixtures.CreateMicrobe(3, "prey", "single", "cytoplasm");
        var site = Allocate(world, (hunter, 1), (victim, 1));
        var prey = site.Cells[1];

        // The live trial supplies an initial energy reserve and forces one lethal contact.
        // Neither cytoplasm-only strain can maintain a population in glucose-free water.
        var cache = new SimulationCache(world.WorldSettings);
        var biome = site.Patch.Biome;
        double power = cache.GetCatabolicCapacity(hunter, biome, out _, out double burn);
        double maintenance = cache.GetEnergyBalanceForSpecies(hunter, biome).TotalConsumptionStationary;
        var rules = CladeRules.For(world)!;
        var hunt = InjectorHunt.Plan(hunter, site.Patch, cache, rules, site.Cells, 1,
            site.Resources, power, burn, maintenance)!;
        AssertThat(hunt.Against(victim).Kills).IsGreater(0.0);
        var meal = hunt.Recover(prey, 1, prey.Mass * ResourceSupply.EnergyPerBiomass, site.Cells[0].Cost);
        double glucose = MicrobeSpecies.StructuralGlucose(prey.Mass);
        double collected = meal.Accessible * Constants.COMPOUND_MAKEUP_RELEASE_FRACTION * glucose;
        AssertThat(meal.Nitrogen * prey.NitrogenUnits).IsEqualApprox(15.3, 0.1);
        AssertThat(meal.Phosphorus * prey.PhosphorusUnits).IsEqualApprox(15.3, 0.1);
        AssertThat(collected).IsEqualApprox(0.904, 0.01);
        AssertThat(meal.Carbon * glucose).IsGreater(0.0).IsLess(collected);
        double division = (site.Cells[0].NitrogenUnits + site.Cells[0].PhosphorusUnits) * rules.ReproductionATPPerUnit;
        double demand = (maintenance + hunt.ATPPerSecond) * rules.SecondsPerDay +
            division * OrganicMatterFlux.Reference.Turnover;
        double support = power * rules.SecondsPerDay / demand;
        AssertThat(support).IsGreater(0.0).IsLess(1.0);
        AssertThat(meal.Energy * meal.Potential / site.Cells[0].Cost).IsEqualApprox(support, 1e-7);
    }

    [TestCase]
    public void GlycogenFeedsOnlyTheGapBetweenKillsAndNeverCreatesEnergy()
    {
        var world = World();
        var hunter = Carrier(world);
        var prey = Strain(world);
        var granules = SimulationParameters.Instance.GetOrganelleType("glycogenGranules");
        var addition = new OrganelleTemplate(granules, default, 0);
        AssertThat(BacterialSystemLayout.FindSpace(hunter.Organelles, addition)).IsTrue();
        hunter.Organelles.Add(addition);
        hunter.OnEdited();
        var site = Allocate(world, (hunter, 1), (prey, 1));
        var cache = new SimulationCache(world.WorldSettings);
        var rules = CladeRules.For(world)!;
        var victim = site.Cells[1];
        var hunt = Plan(0.001);
        var daily = Meal(1);
        var alternate = Meal(0.5);
        var rare = Meal(0.001);
        AssertThat(daily.Carbon).IsGreater(0.0);
        AssertThat(alternate.Carbon).IsEqualApprox(2 * daily.Carbon, 1e-8);
        AssertThat(alternate.Nitrogen).IsEqual(daily.Nitrogen);
        AssertThat(alternate.Phosphorus).IsEqual(daily.Phosphorus);
        AssertThat(rare.Carbon).IsGreater(alternate.Carbon);
        AssertThat(rare.Carbon).IsEqualApprox(rare.Accessible * Constants.COMPOUND_MAKEUP_RELEASE_FRACTION, 1e-8);
        AssertThat(Meal(4).Carbon * 4).IsEqualApprox(daily.Carbon, 1e-8);

        // A larger meal can fill the basal pool too. Only the added reserve earns use beyond today.
        var large = Strain(world);
        large.Morphology = large.Morphology with { VolumeChange = 200 };
        large.OnEdited();
        site = Allocate(world, (hunter, 1), (large, 1));
        victim = site.Cells[1];
        hunt = Plan(0.001);
        double body = MicrobeSpecies.StructuralGlucose(victim.Mass);
        double stored = (Meal(0.001).Carbon - Meal(1).Carbon) * body;
        cache.GetStorageCapacity(hunter, Compound.Glucose, out float capacity);
        AssertThat(stored).IsEqualApprox(capacity, 1e-7);

        hunt = Plan(0);
        AssertThat(Meal(0.001).Carbon).IsEqual(0.0);

        InjectorHunt Plan(double burn)
        {
            return InjectorHunt.Plan(hunter, site.Patch, cache, rules, site.Cells, 1, site.Resources, 1,
                burn, 0.2)!;
        }

        InjectorHunt.Meal Meal(double kills)
        {
            return hunt.Recover(victim, kills, victim.Mass * ResourceSupply.EnergyPerBiomass, site.Cells[0].Cost);
        }
    }

    [TestCase]
    public void PreyFuelPaysForMaintenanceReassemblyAndReplacementAtTheLocalYield()
    {
        const double burn = 0.01;
        const double atp = 2;
        const double maintenance = 0.5;
        const double reassembly = 0.25;
        const double division = 150;
        const double day = 60;
        double turnover = OrganicMatterFlux.Reference.Turnover;
        double demand = (maintenance + reassembly) * day + division * turnover;
        double construction = MicrobeSpecies.StructuralGlucose(1) * turnover;
        var budget = LocalMetabolism.Food(burn, atp, maintenance + reassembly, division, 1, day);
        AssertThat(budget.GlucosePerDay).IsEqualApprox(construction + demand * burn / atp, 1e-10);
        AssertThat(budget.SupportedDays).IsEqual(1.0);
        var efficient = LocalMetabolism.Food(burn, atp * 2, maintenance + reassembly, division, 1, day);
        AssertThat(efficient.GlucosePerDay - construction)
            .IsEqualApprox((budget.GlucosePerDay - construction) / 2, 1e-10);
        var slow = LocalMetabolism.Food(burn, atp / 4, maintenance + reassembly, division, 1, day);
        AssertThat(slow.SupportedDays).IsEqualApprox(0.5, 1e-10);
        AssertThat(LocalMetabolism.Food(0, atp, maintenance, division, 1, day).SupportedDays).IsEqual(0.0);
        AssertThat(LocalMetabolism.Food(burn, 0, maintenance, division, 1, day).SupportedDays).IsEqual(0.0);
    }

    [TestCase]
    public void ArmourPenetrationStrengthAndReassemblyChangeLethalContacts()
    {
        var world = World();
        var prey = (MicrobeSpecies)world.PlayerSpecies;
        var hunter = Carrier(world);
        var thin = Allocate(world, (hunter, 100), (prey, 100));
        var thick = Allocate(world, (hunter, 100), (Wall(prey, 4), 100));
        var reinforced = Carrier(world, penetration: 2);
        var pierced = Allocate(world, (reinforced, 100), (Wall(prey, 5), 100));
        var stronger = Allocate(world, (Carrier(world, 2, 3), 100), (Wall(prey, 5), 100));
        var faster = Allocate(world, (Carrier(world, 2, speed: 3), 100), (Wall(prey, 5), 100));
        AssertThat(thick.Cells[1].Killed).IsBetween(0.0, thin.Cells[1].Killed);
        AssertThat(pierced.Cells[1].Killed).IsGreater(0.0);
        AssertThat(stronger.Cells[1].Killed).IsGreater(pierced.Cells[1].Killed);
        AssertThat(faster.Cells[1].Killed).IsGreater(pierced.Cells[1].Killed);
        AssertThat(faster.Cells[0].Injector!.ATPPerSecond).IsGreater(pierced.Cells[0].Injector!.ATPPerSecond);
    }

    [TestCase]
    public void AllSitesAndAllTargetsShareOneCycle()
    {
        var world = World();
        var first = (MicrobeSpecies)world.PlayerSpecies;
        var second = Strain(world);
        var single = Carrier(world);
        var belt = Carrier(world, sites: 10);
        var front = Allocate(world, (single, 100), (first, 100));
        var ring = Allocate(world, (belt, 100), (first, 100));
        AssertThat(ring.Cells[0].Injector!.ShotsPerSecond).IsGreater(front.Cells[0].Injector!.ShotsPerSecond);

        var many = Allocate(world, (belt, 100), (first, 1e6), (second, 1e6));
        var hunt = many.Cells[0].Injector!;
        AssertThat(hunt.ShotsPerSecond).IsGreater(0.0).IsLess(1.0 / InjectorCombat.Cycle.BaseDuration);
        AssertThat(hunt.ATPPerSecond).IsEqualApprox((float)(0.25 * hunt.ShotsPerSecond), 1e-6f);
        AssertThat(many.Cells[1].Killed).IsEqualApprox(many.Cells[2].Killed, 1e-8);
    }

    [TestCase]
    public void MultipleHuntersShareExposureAndOnlyRecoverUsableFood()
    {
        var world = World();
        var prey = (MicrobeSpecies)world.PlayerSpecies;
        var hunter = Carrier(world, organic: 10);
        var rival = Carrier(world);
        var site = Allocate(world, (hunter, 100), (rival, 100), (prey, 50));
        var victim = site.Cells[2];
        AssertThat(victim.Killed).IsGreater(0.0).IsLessEqual(Math.Min(victim.Capacity, victim.Opening) / 4);
        AssertThat(victim.Unrecovered).IsGreater(0.0).IsLess(victim.Killed);
        AssertThat(site.Cells[0].PreySupport).IsGreater(0.0);
        AssertThat(site.Cells[1].PreySupport).IsGreater(0.0);
        AssertThat(site.Cells[0].Killed).IsGreater(0.0);
        AssertThat(site.Cells[1].Killed).IsGreater(0.0);

        var first = site.Cells.Select(c => c.Killed).ToArray();
        site.Allocate();
        AssertThat(site.Cells.Select(c => c.Killed).SequenceEqual(first)).IsTrue();
        foreach (var cell in site.Cells)
        {
            double carbon = site.Awards.Where(a => a.Supply.Prey == cell.Design && a.Injected > 0)
                .Sum(a => a.Carbon * a.Cell.UsedFraction);
            AssertThat(carbon).IsEqualApprox(cell.InjectorKills - cell.Unrecovered, 1e-8);
        }
    }

    [TestCase]
    public void EncrustationProtectsAttachedMembers()
    {
        var world = World();
        var hunter = Carrier(world);
        var free = Strain(world);
        free.ModifiableBehaviour.Activity = 0;
        var pili = free.Organelles.Single(o => o.Definition.HasPilusComponent);
        pili.ModifiableUpgrades!.SetSlider(pili.Definition.Sliders[PilusStrength.AdhesionId], 0);
        free.OnEdited();
        var attached = free.Clone(true);
        pili = attached.Organelles.Single(o => o.Definition.HasPilusComponent);
        pili.ModifiableUpgrades!.SetSlider(pili.Definition.Sliders[PilusStrength.AdhesionId], 5);
        attached.OnEdited();

        var open = Allocate(world, (hunter, 100), (free, 100));
        var sheltered = Allocate(world, (hunter, 100), (attached, 100));
        var baseline = open.Cells[0].Injector!.Against(free).Kills;
        AssertThat(sheltered.Cells[0].Injector!.Against(attached).Kills).IsGreater(0.0).IsLess(baseline);
    }

    [TestCase]
    public void ConventionalAndInjectedMealsUseOneFiniteRequirement()
    {
        var diet = default(PreyNutrient);
        diet.Offer(4, false);
        diet.Offer(2, true);

        // Ten energy-funded cells can consume four units conventionally. Four units
        // from water and two intercepted units support 6 / (2 - 4 / 10) cells.
        double capacity = diet.Limit(2, 2, 10);
        AssertThat(capacity).IsEqual(3.75);
        AssertThat(diet.Used(2, capacity, capacity / 10)).IsEqual(3.5);
        AssertThat(diet.WaterDemand(2, capacity, 10)).IsEqual(4.0);
        AssertThat(diet.Used(0, capacity, 1)).IsEqual(0.0);
        AssertThat(diet.Used(2, 0.5, 0.05)).IsEqual(1.0);
        AssertThat(diet.WaterDemand(2, 0.5, 10)).IsEqual(0.0);
        AssertThat(double.IsPositiveInfinity(diet.Limit(0, 0.25, 10))).IsTrue();
    }

    [TestCase(true)]
    [TestCase(false)]
    public void PreyOnlyRelievesTheMissingElementAndCannotCreateMoreTargets(bool nitrogen)
    {
        var world = World();
        var hunter = Carrier(world, organic: 10);
        var victim = Strain(world);
        var baseline = Test(Recovery.Energy);
        var wrong = Test(nitrogen ? Recovery.Phosphorus : Recovery.Nitrogen);
        var matched = Test(nitrogen ? Recovery.Nitrogen : Recovery.Phosphorus);
        var both = Test(Recovery.Combined);
        AssertThat(baseline.PreyNitrogen + baseline.PreyPhosphorus).IsEqual(0.0);
        AssertThat(wrong.Capacity).IsEqual(baseline.Capacity);
        AssertThat(matched.Capacity).IsGreater(baseline.Capacity);
        AssertThat(both.Capacity).IsEqual(matched.Capacity);
        AssertThat(both.PreyNitrogen).IsGreater(0.0);
        AssertThat(both.PreyPhosphorus).IsGreater(0.0);
        AssertThat(both.FedFitness).IsGreater(baseline.FedFitness);
        AssertThat(both.SelectionRate).IsGreater(baseline.SelectionRate);

        CladeBudget Test(Recovery mode)
        {
            var global = new AutoEvoGlobalCache(world.WorldSettings) { PreyRecovery = mode };
            var site = Allocate(world, global, (hunter, 100), (victim, 100));
            site.Supply[nitrogen ? Compound.Ammonia : Compound.Phosphates] = 0.00001;
            site.Allocate();
            var cell = site.Cells[0];
            var prey = site.Cells[1];
            var award = site.Awards.Single(a => a.Injected > 0);
            AssertThat(prey.Killed).IsEqual(award.Injected);
            AssertThat(prey.Killed).IsLessEqual(prey.ExposedPopulation / 4);
            AssertThat(cell.UsedFraction).IsLess(1.0);
            double n = (mode & Recovery.Nitrogen) != 0 ? award.Nitrogen * prey.BodyNitrogen : 0;
            double p = (mode & Recovery.Phosphorus) != 0 ? award.Phosphorus * prey.BodyPhosphorus : 0;
            AssertThat(cell.PreyNitrogen).IsEqualApprox(Math.Min(n, cell.Capacity * cell.Nitrogen), 1e-15);
            AssertThat(cell.PreyPhosphorus).IsEqualApprox(Math.Min(p, cell.Capacity * cell.Phosphorus), 1e-15);
            site.Allocate();
            AssertThat(site.Cells[0].Capacity).IsEqual(cell.Capacity);
            AssertThat(site.Cells[1].Killed).IsEqual(award.Injected);
            return cell;
        }
    }

    [TestCase]
    public void SelectionRewardsOnlyRealisedHuntingReturns()
    {
        var world = World();
        var prey = Strain(world);
        var hunter = Carrier(world);
        var site = Allocate(world, (hunter, 100), (prey, 100));
        var resident = site.Cells[0];
        double original = resident.PreySupport;
        AssertThat(original).IsGreater(0.0);
        AssertThat(resident.SelectionRate).IsGreater(resident.Fitness);

        var feeder = hunter.Clone(true);
        feeder.Morphology = feeder.Morphology with { OrganicShare = 10 };
        feeder.OnEdited();
        var trial = site.Evaluate(hunter, feeder);
        double rate = site.ReplacementRate(resident, trial);
        AssertThat(trial.Injector!.Against(hunter).Kills).IsEqual(0.0);
        AssertThat(trial.PreySupport).IsGreater(0.0);
        AssertThat(rate).IsGreater(trial.Fitness);
        AssertThat(rate).IsEqualApprox(Allocate(world, (feeder, 100), (prey, 100)).Cells[0].SelectionRate, 1e-10);
        AssertThat(resident.PreySupport).IsEqual(original);
    }

    [TestCase]
    public void ReplaySilencesOnlyTheFocalWeaponAndPreservesTheAcceptedCommunity()
    {
        var world = World();
        var hunter = Carrier(world, organic: 5);
        var rival = Carrier(world, organic: 10);
        var site = Allocate(world, (hunter, 100), (rival, 100));
        var resident = site.Cells[0];
        var original = site.Awards.ToArray();
        double before = site.Cells[1].Killed;
        var stripped = CladeMutations.WithoutInjector(hunter)!;
        AssertThat(stripped.Morphology).IsEqual(hunter.Morphology);
        AssertThat(stripped.ID).IsEqual(hunter.ID);
        AssertThat(stripped.Organelles.Count).IsEqual(hunter.Organelles.Count - 1);

        var silent = site.TrialReplacement(resident, hunter, true);
        AssertThat(silent.Injector == null).IsTrue();
        AssertThat(silent.Mass).IsEqual(resident.Mass);
        AssertThat(silent.Cost).IsLess(resident.Cost);
        AssertThat(silent.InjectorKills).IsGreater(0.0);
        var removed = site.TrialReplacement(resident, stripped);
        AssertThat(removed.Mass).IsLess(resident.Mass);
        var independent = Allocate(world, (stripped, 100), (rival, 100));
        AssertThat(removed.Survivors).IsEqualApprox(independent.Cells[0].Survivors, 1e-9);
        var active = site.TrialReplacement(resident, hunter);
        AssertThat(active.Survivors).IsEqualApprox(resident.Survivors, 1e-9);
        AssertThat(active.Injector!.ShotsPerSecond).IsGreater(0.0);
        AssertThat(site.Awards.SequenceEqual(original)).IsTrue();
        AssertThat(site.Cells[1].Killed).IsEqual(before);
    }

    [TestCase]
    public void ExtraBudgetDrawsDistinctLegalSystemsAcrossTheOpeningRange()
    {
        var world = World();
        var hunter = Carrier(world, organic: 5);
        var other = Strain(world);
        var first = Allocate(world, (hunter, 100), (other, 100), ((MicrobeSpecies)world.PlayerSpecies, 500));
        var second = new CladeCommunity(world.Map.Patches.Values.First(p => p != first.Patch),
            new SimulationCache(world.WorldSettings), CladeRules.For(world)!, world.AutoEvoGlobalCache);
        second.Add(hunter, hunter, 200);
        first.PrepareHabitats(world);
        second.PrepareHabitats(world);
        var expanded = new ExtraMutationSearch(ExtraMutationSearch.Treatment.Expanded, 100, 17,
            Constants.ORGANELLE_REMOVE_COST, [first, second]);
        var targeted = new ExtraMutationSearch(ExtraMutationSearch.Treatment.Removal, 100, 17,
            Constants.ORGANELLE_REMOVE_COST, [first, second]);
        var attempts = targeted.Attempts;
        AssertThat(attempts.Count).IsLess(100);
        AssertThat(attempts.Take(2).Select(a => a.Parent).Distinct().Count()).IsEqual(2);
        AssertThat(attempts.All(a => a.Parent != world.PlayerSpecies.ID && a.Opportunity != "cytoplasm")).IsTrue();
        AssertThat(attempts.Select(a => (a.Parent, a.Opportunity)).Distinct().Count()).IsEqual(attempts.Count);
        AssertThat(attempts.Select(a => (a.Parent, a.Patch, a.Habitat, a.Opportunity))
            .SequenceEqual(expanded.Attempts.Select(a => (a.Parent, a.Patch, a.Habitat, a.Opportunity)))).IsTrue();
        AssertThat(attempts.Count(a => a.Opportunity == "contractileInjector")).IsEqual(1);
        AssertThat(new ExtraMutationSearch(ExtraMutationSearch.Treatment.Removal, 16, 17,
            Constants.ORGANELLE_REMOVE_COST - 1, [first, second]).Attempts.Count).IsEqual(0);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ExtraAttemptsRespectTheOrdinaryShortlistAndCannotAddInjectors(bool removal)
    {
        var world = World();
        var mode = removal ? ExtraMutationSearch.Treatment.Removal : ExtraMutationSearch.Treatment.Expanded;
        var global = new AutoEvoGlobalCache(world.WorldSettings) { ExtraSearch = mode };
        var first = Strain(world);
        var second = Strain(world);
        var site = Allocate(world, (first, 100), (second, 100));
        site.PrepareHabitats(world);
        site.Allocate();
        var original = CladeRules.For(world)!;
        var acquire = original.Niches["predator"].Strategies.Single(p => p.System == "contractileInjector");
        var rules = new CladeRules
        {
            SecondsPerDay = original.SecondsPerDay,
            ReproductionATPPerUnit = original.ReproductionATPPerUnit,
            MinimumTolerance = original.MinimumTolerance,
            DivergenceThreshold = original.DivergenceThreshold,
            Strategies = new EvolutionaryStrategies
            {
                UniversalWeight = 1,
                Universal = [acquire, acquire],
                AttemptsPerClade = 1,
                MaxAttemptsPerPatch = 1,
                ShortlistSize = 1,
            },
        };

        // Only one family gets a regular draw. Both still get their scheduled extra attempt.
        var settings = world.WorldSettings;
        var config = new SimulationConfiguration(settings.AutoEvoConfiguration, world.Map, settings)
        {
            SelectionSeed = 17,
            Results = new RunResults { Accounting = new PopulationAccounting() },
        };
        var extra = new ExtraMutationSearch(mode, 2, 17, 100, [site]);
        new CladeMutationSearch(global, false).Generate(site, rules, config, extra: extra);
        var profile = config.Results.Accounting!.MutationProfiles.Single();
        AssertThat(profile.Attempts).IsEqual(1);
        AssertThat(profile.InjectorProposals).IsEqual(1);
        AssertThat(config.Results.GetPossibleSpeciesList().Count).IsLessEqual(1);
        AssertThat(extra.Attempts.Count).IsEqual(2);
        foreach (var attempt in extra.Attempts)
        {
            AssertThat(attempt.ExcludedInjector).IsEqual(!removal);
            AssertThat(attempt.Generated).IsEqual(removal);
            if (removal)
            {
                var parent = attempt.Parent == first.ID ? first : second;
                AssertThat(attempt.Design!.Organelles.Count).IsEqual(parent.Organelles.Count - 1);
                AssertThat(attempt.Design.Organelles.Any(o => o.Definition == attempt.Target)).IsFalse();
                AssertThat(attempt.Design.Morphology).IsEqual(parent.Morphology);
                AssertThat(CladeRules.Divergence(parent, attempt.Design)).IsEqual(1);
            }
        }
    }

    [TestCase]
    public void SpeciesRemovalIsTheDefaultFromTheFirstEligibleTurn()
    {
        var world = World();
        AssertThat(world.AutoEvoGlobalCache.ExtraSearch == ExtraMutationSearch.Treatment.PerSpecies).IsTrue();
        AssertThat(world.AutoEvoGlobalCache.RetryFailedSplits).IsFalse();
        AssertThat(world.AutoEvoGlobalCache.GuaranteeInjectorRemoval).IsFalse();
        var first = EvolutionLab.SearchForTurn(null, 1) ?? ExtraMutationSearch.Default;
        AssertThat(first == ExtraMutationSearch.Treatment.PerSpecies).IsTrue();
        AssertThat(EvolutionLab.SearchForTurn(ExtraMutationSearch.Treatment.InjectorFirst, 1) ==
            ExtraMutationSearch.Treatment.InjectorFirst).IsTrue();
        AssertThat(EvolutionLab.SearchForTurn(ExtraMutationSearch.Treatment.PerSpecies, 6) ==
            ExtraMutationSearch.Treatment.None).IsTrue();
        AssertThat(EvolutionLab.SearchForTurn(ExtraMutationSearch.Treatment.PerSpecies, 7) ==
            ExtraMutationSearch.Treatment.PerSpecies).IsTrue();
    }

    [TestCase]
    public void InjectorPriorityChangesOnlyWhichSystemIsTriedOnAnExistingTurn()
    {
        var world = World();
        var carriers = Enumerable.Range(0, RemovalAllocation.DeletionBudget).Select(_ => Carrier(world)).ToArray();
        var plan = new MutationPlan { Type = MutationPlan.Operation.ImproveEfficiency };
        var normal = Allocate(world.AutoEvoGlobalCache.ExtraSearch);
        var priority = Allocate(ExtraMutationSearch.Treatment.InjectorFirst);
        AssertThat(normal.Count).IsEqual(carriers.Length);
        AssertThat(normal.Any(t => t.Opportunity != "contractileInjector")).IsTrue();
        AssertThat(priority.All(t => t.Opportunity == "contractileInjector")).IsTrue();
        AssertThat(normal.Select(t => (t.Parent, t.Patch, t.Draw, t.Displaced))
            .SequenceEqual(priority.Select(t => (t.Parent, t.Patch, t.Draw, t.Displaced)))).IsTrue();

        List<ExtraMutationSearch.Trial> Allocate(ExtraMutationSearch.Treatment mode)
        {
            var search = new ExtraMutationSearch(mode, 16, 17, 100, []);
            var random = new Random(17);
            var allocation = search.Allocation!;
            for (int i = 0; i < carriers.Length; ++i)
            {
                allocation.Reserve(carriers[i], i, 0, 1, plan, random);
                allocation.Reserve(carriers[i], 10, 0, i + 1, plan, random);
            }

            allocation.Complete(search.Attempts);
            return search.Attempts;
        }
    }

    [TestCase]
    public void AllocationRotatesPatchesOrSpeciesAcrossTheSamePaidDraws()
    {
        var world = World();
        var widespread = Carrier(world);
        var local = Enumerable.Range(0, RemovalAllocation.DeletionBudget).Select(_ => Strain(world)).ToArray();
        var plan = new MutationPlan { Type = MutationPlan.Operation.ImproveEfficiency };
        var byPatch = AllocateDraws(false);
        var bySpecies = AllocateDraws(true);
        AssertThat(byPatch.Select(t => t.Patch).Distinct().Count()).IsEqual(local.Length);
        AssertThat(bySpecies.Select(t => t.Parent).Distinct().Count()).IsEqual(local.Length);
        foreach (var group in byPatch.GroupBy(t => t.Parent))
        {
            var match = bySpecies.FirstOrDefault(t => t.Parent == group.Key);
            if (match != null)
                AssertThat(group.First().Opportunity).IsEqual(match.Opportunity);
        }

        List<ExtraMutationSearch.Trial> AllocateDraws(bool species)
        {
            var allocation = new RemovalAllocation(species, 17, 100);
            var random = new Random(17);
            for (int i = 0; i < local.Length; ++i)
            {
                allocation.Reserve(widespread, i, 0, 1, plan, random);
                allocation.Reserve(local[i], i, 0, 2, plan, random);
            }

            var attempts = new List<ExtraMutationSearch.Trial>();
            allocation.Complete(attempts);
            AssertThat(attempts.Count).IsEqual(local.Length);
            AssertThat(attempts.Select(t => (t.Parent, t.Target)).Distinct().Count()).IsEqual(attempts.Count);
            AssertThat(attempts.All(t => t.Generated && t.Draw == (t.Parent == widespread.ID ? 1 : 2))).IsTrue();
            return attempts;
        }
    }

    [TestCase]
    public void AllocationProtectsAcquisitionAndDoesNotInventDrawsWhenTargetsRunOut()
    {
        var world = World();
        var carrier = Carrier(world);
        var random = new Random(41);
        var expected = new Random(41);
        var allocation = new RemovalAllocation(true, 17, 100);
        var slider = new MutationPlan { Type = MutationPlan.Operation.DecreaseExpression };
        var foraging = new MutationPlan { Type = MutationPlan.Operation.ChangeForaging };
        var player = (MicrobeSpecies)world.PlayerSpecies;
        allocation.Reserve(player, 1, 0, 1, slider, random);
        allocation.Reserve(carrier, 1, 0, 2, null, random);
        foreach (var type in new[]
        {
            MutationPlan.Operation.Sequence, MutationPlan.Operation.HorizontalTransfer,
            MutationPlan.Operation.AcquireSystem, MutationPlan.Operation.AdjustInjector,
        })
        {
            allocation.Reserve(carrier, 1, 0, 3, new MutationPlan { Type = type }, random);
        }

        AssertThat(allocation.Slots.Count).IsEqual(0);
        var slot = allocation.Reserve(carrier, 1, 0, 4, slider, random)!;
        AssertThat(slot.SliderStart!.Value).IsEqual(expected.Next(carrier.Organelles.Count));
        for (int i = 0; i < RemovalAllocation.DeletionBudget; ++i)
            allocation.Reserve(carrier, 1, 0, i + 5, foraging, random);

        var attempts = new List<ExtraMutationSearch.Trial>();
        allocation.Complete(attempts);
        AssertThat(random.Next()).IsEqual(expected.Next());
        AssertThat(attempts.Count).IsEqual(ExtraMutationSearch.RemovableSystems(carrier).Count);
        AssertThat(attempts.Select(t => t.Draw).Distinct().Count()).IsEqual(attempts.Count);
        AssertThat(attempts.Count(t => t.Opportunity == "contractileInjector")).IsEqual(1);
        var low = new RemovalAllocation(false, 17, Constants.ORGANELLE_REMOVE_COST - 1);
        AssertThat(low.Reserve(carrier, 1, 0, 4, slider, random) == null).IsTrue();
    }

    [TestCase]
    public void BudgetedRemovalProtectsRepairsAndAcquisitionsAndNeverRepeatsATarget()
    {
        var world = World();
        var carrier = Carrier(world);
        var site = Allocate(world, (carrier, 100));
        var search = new ExtraMutationSearch(ExtraMutationSearch.Treatment.WithinBudget, 16, 17, 100, [site]);
        var plan = new MutationPlan { Type = MutationPlan.Operation.AdjustActivity };
        AssertThat(search.Attempts.Count).IsEqual(0);
        AssertThat(search.Redirect(carrier, 1, 0, null, 17, 100) == null).IsTrue();
        foreach (var type in new[]
        {
            MutationPlan.Operation.Sequence, MutationPlan.Operation.HorizontalTransfer,
            MutationPlan.Operation.AcquireSystem, MutationPlan.Operation.RepairATPDeficit,
            MutationPlan.Operation.AdjustPili, MutationPlan.Operation.AdjustInjector,
        })
        {
            AssertThat(search.Redirect(carrier, 1, 0, new MutationPlan { Type = type }, 17, 100) == null).IsTrue();
        }

        AssertThat(search.Redirect((MicrobeSpecies)world.PlayerSpecies, 1, 0, plan, 17, 100) == null).IsTrue();
        AssertThat(search.Redirect(carrier, 1, 0, plan, 17, Constants.ORGANELLE_REMOVE_COST - 1) == null).IsTrue();
        AssertThat(search.Attempts.Count).IsEqual(0);
        for (int i = 0; i < carrier.Organelles.Count + 1; ++i)
            search.Redirect(carrier, i, 0, plan, 17, 100);

        AssertThat(search.Attempts.Count(a => a.Opportunity == "contractileInjector")).IsEqual(1);
        AssertThat(search.Attempts.Select(a => a.Opportunity).Distinct().Count()).IsEqual(search.Attempts.Count);
    }

    [TestCase(1, false)]
    [TestCase(64, false)]
    [TestCase(64, true)]
    public void LastPaidSlotCanChangeWithoutAddingAttemptsOrDisplacingAcquisition(int cap, bool acquisition)
    {
        var world = World();
        var mode = ExtraMutationSearch.Treatment.WithinBudget;
        var global = new AutoEvoGlobalCache(world.WorldSettings) { ExtraSearch = mode };
        var site = Allocate(world, (Strain(world), 100), (Strain(world), 100));
        site.PrepareHabitats(world);
        site.Allocate();
        var original = CladeRules.For(world)!;
        var plan = acquisition ? original.Niches["predator"].Strategies.Single(p => p.System == "contractileInjector") :
            new MutationPlan { Type = MutationPlan.Operation.TuneReceptor, ReceptorUpgrade = "ammonia" };
        var rules = new CladeRules
        {
            SecondsPerDay = original.SecondsPerDay,
            ReproductionATPPerUnit = original.ReproductionATPPerUnit,
            MinimumTolerance = original.MinimumTolerance,
            DivergenceThreshold = original.DivergenceThreshold,
            Strategies = new EvolutionaryStrategies
            {
                UniversalWeight = 1,
                Universal = [plan],
                AttemptsPerClade = 1,
                MaxAttemptsPerPatch = cap,
                ShortlistSize = 1,
            },
        };

        var settings = world.WorldSettings;
        var config = new SimulationConfiguration(settings.AutoEvoConfiguration, world.Map, settings)
        {
            SelectionSeed = 17,
            Results = new RunResults { Accounting = new PopulationAccounting() },
        };
        var search = new ExtraMutationSearch(mode, 16, 17, 100, [site]);
        new CladeMutationSearch(global, false).Generate(site, rules, config, extra: search);
        var profile = config.Results.Accounting!.MutationProfiles.Single();
        AssertThat(profile.Attempts).IsEqual(Math.Min(2, cap));
        AssertThat(profile.Habitats.Sum(h => h.Attempts)).IsEqual(profile.Attempts);
        AssertThat(profile.Shortlisted).IsLessEqual(1);
        AssertThat(profile.InjectorProposals).IsEqual(acquisition ? 2 : 0);
        AssertThat(search.Attempts.Count).IsEqual(acquisition ? 0 : 1);
        if (!acquisition)
        {
            var trial = search.Attempts.Single();
            AssertThat(trial.Displaced).IsEqual("TuneReceptor");
            AssertThat(profile.Generated).IsEqual(1);
            AssertThat(profile.Habitats[trial.Habitat].Shortlisted).IsEqual(trial.Shortlisted ? 1 : 0);
        }
    }

    [TestCase]
    public void GuaranteedRemovalAddsOneLegalOfferAcrossTheWholeRange()
    {
        var world = World();
        var hunter = Carrier(world, organic: 5);
        var plain = Strain(world);
        var first = Allocate(world, (hunter, 100), (plain, 250), ((MicrobeSpecies)world.PlayerSpecies, 100));
        var second = new CladeCommunity(world.Map.Patches.Values.First(p => p != first.Patch),
            new SimulationCache(world.WorldSettings), CladeRules.For(world)!, world.AutoEvoGlobalCache);
        second.Add(hunter, hunter, 200);
        var ordinary = new RunResults.PossibleSpecies(hunter, new(first.Patch, 0),
            RunResults.NewSpeciesType.FillNiche, plain);
        var proposals = new List<RunResults.PossibleSpecies> { ordinary };
        CladeMutationSearch.OfferRemovals([first, second], 0, proposals);
        AssertThat(proposals.Count).IsEqual(1);
        CladeMutationSearch.OfferRemovals([first, second], Constants.ORGANELLE_REMOVE_COST, proposals);
        AssertThat(proposals.Count).IsEqual(2);
        AssertThat(proposals[0] == ordinary).IsTrue();
        var removal = proposals[1];
        AssertThat(removal.GuaranteedRemoval).IsTrue();
        AssertThat(removal.ParentSpecies == hunter && removal.InitialPopulationInPatches.Key == second.Patch).IsTrue();
        AssertThat(removal.HabitatIndex == null).IsTrue();
        var design = (MicrobeSpecies)removal.Species;
        AssertThat(CladeRules.Divergence(hunter, design)).IsEqual(1);
        AssertThat(design.Morphology).IsEqual(hunter.Morphology);
        AssertThat(hunter.Organelles.Any(o => o.Definition.PenetrationSlider != null)).IsTrue();
        AssertThat(design.Organelles.Any(o => o.Definition.PenetrationSlider != null)).IsFalse();
    }

    [TestCase(false)]
    [TestCase(true)]
    public void NicheRemovalCompetesOnlyAfterFailureAndCannotBypassDivergence(bool retry)
    {
        var world = World();
        var hunter = Carrier(world);
        var design = CladeMutations.WithoutInjector(hunter)!;
        var site = Allocate(world, (hunter, 100));
        site.PrepareHabitats(world);
        site.Allocate();

        // Give a successful minority one more role than the parent, independent of vacancy targets.
        foreach (var (_, habitat) in site.Habitats)
            habitat.Cells.Single().Niches.Clear();

        var divergent = design.Clone(true);
        divergent.Morphology = divergent.Morphology.ChangeForm(BacterialForm.Rod);
        divergent.OnEdited();
        var proposal = new RunResults.PossibleSpecies(design, new(site.Patch, 0),
            RunResults.NewSpeciesType.FillNiche, hunter);
        var barriers = new Dictionary<Species, CladePopulation.AdaptationBarrier>();
        var selection = CladePopulation.SelectAdaptations(new() { [site.Patch] = site },
            [proposal, proposal with { Species = divergent }], CladeRules.For(world)!, barriers, retry);
        AssertThat(barriers[design] == CladePopulation.AdaptationBarrier.NewNiche).IsTrue();
        AssertThat(barriers[divergent] == CladePopulation.AdaptationBarrier.Divergence).IsTrue();
        AssertThat(selection.Winners.Count).IsEqual(0);
        AssertThat(selection.Retry([site])).IsEqual(retry);
        AssertThat(selection.Retry([site])).IsFalse();
        if (retry)
            AssertThat(selection.Winners[hunter].Design == design).IsTrue();
    }

    [TestCase]
    public void EstablishedDaughterAndEquivalentDesignStayOutOfReplacementUntilRefunded()
    {
        var world = World();
        var parent = Strain(world);
        var site = Allocate(world, (parent, 10));
        site.PrepareHabitats(world);
        var child = parent.Clone(true);
        child.Morphology = child.Morphology.ChangeForm(BacterialForm.Rod) with { OrganicShare = 5 };
        child.OnEdited();
        var proposal = new RunResults.PossibleSpecies(child, new(site.Patch, 0),
            RunResults.NewSpeciesType.FillNiche, parent);
        var selection = new CladeAdaptations(true, true);
        var ordinary = parent.Clone(true);
        selection.Consider(proposal with { Species = ordinary }, site.Patch, 1, false);
        selection.Consider(proposal with { Species = Wall(parent, 1) }, site.Patch, 1, true);
        selection.Consider(proposal, site.Patch, 3, true);
        selection.Consider(proposal with { Species = child.Clone(true) }, site.Patch, 2, true);
        site.SelectFounder([proposal], new Random(11));
        selection.ObserveFounder(site);
        AssertThat(site.Founder?.Species == child).IsTrue();
        AssertThat(selection.Retry([site])).IsFalse();
        AssertThat(selection.Winners[parent].Design == ordinary).IsTrue();

        var updated = site.WithReplacements();
        updated.PrepareHabitats(world);
        foreach (var compound in HabitatResources.Compounds)
            updated.Supply[compound] = compound == Compound.Phosphates ? 0 : 1;

        updated.Allocate();
        AssertThat(updated.RejectUnsupportedFounder()).IsTrue();
        AssertThat(updated.Cells.Single().Opening).IsEqual(10.0);
        AssertThat(selection.Retry([updated])).IsTrue();
        AssertThat(selection.Winners[parent].Design == child).IsTrue();
        AssertThat(child.FormattedName).IsEqual(parent.FormattedName);
        var results = new RunResults { Accounting = new PopulationAccounting() };
        selection.Publish(results, [updated]);
        AssertThat(results.GetSpeciesResultForInternalUse(parent).MutatedProperties == child).IsTrue();
        AssertThat(results.GetPossibleSpeciesList().Count).IsEqual(0);
    }

    [TestCase]
    public void LegacyRecoverySeparatesInterceptionFromNutrientLimitedSupport()
    {
        var world = World();
        var cache = new SimulationCache(world.WorldSettings);
        var prey = Strain(world);
        var hunter = Carrier(world, organic: 5);
        var legacy = new AutoEvoGlobalCache(world.WorldSettings) { LegacyInjectorRecovery = true };
        var site = Allocate(world, legacy, (hunter, 100), (prey, 100));
        var first = InjectorReplay.Trace(site, site.Cells[0], cache);
        AssertThat(first.Potential).IsGreater(0.0);
        AssertThat(first.Accessible / first.Potential).IsEqualApprox(0.175, 1e-7);
        AssertThat(first.Realised).IsGreater(0.0).IsLessEqual(first.Accessible + 1e-12);

        site.Supply[Compound.Phosphates] = 1e-12;
        site.Allocate();
        var limited = InjectorReplay.Trace(site, site.Cells[0], cache);
        AssertThat(limited.Processed).IsGreater(limited.Realised);
        AssertThat(limited.SupportFromRecovery).IsEqual(0.0);
        AssertThat(limited.FullRecoveryGain).IsEqual(0.0);
    }

    [TestCase]
    public void UnfedKillsProvideNoDirectSupportAndStillCostATP()
    {
        var world = World();
        var hunter = Carrier(world);
        var legacy = new AutoEvoGlobalCache(world.WorldSettings) { LegacyInjectorRecovery = true };
        var site = Allocate(world, legacy, (hunter, 100), (Strain(world), 100));
        var cell = site.Cells[0];
        var recovery = InjectorReplay.Trace(site, cell, new SimulationCache(world.WorldSettings));
        AssertThat(recovery.Potential).IsGreater(0.0);
        AssertThat(recovery.Realised).IsEqual(0.0);
        AssertThat(recovery.SupportFromRecovery).IsEqual(0.0);
        AssertThat(cell.PreyNitrogen + cell.PreyPhosphorus).IsEqual(0.0);
        AssertThat(cell.Injector!.ATPPerSecond).IsGreater(0.0f);
        AssertThat(site.TrialReplacement(cell, hunter, true).Survivors).IsGreaterEqual(cell.Survivors);
    }

    [TestCase]
    public void SurvivalCanOutweighSlowerDivisionOnlyUnderAttack()
    {
        var world = World();
        var prey = Strain(world);
        var resistant = Wall(prey, 5);
        var hunter = Carrier(world);
        var safe = Allocate(world, (prey, 100));
        var threatened = Allocate(world, (prey, 100), (hunter, 500));
        var candidate = threatened.Evaluate(prey, resistant);
        var resident = threatened.Cells[0];
        double before = resident.Killed;
        AssertThat(candidate.Fitness).IsLess(resident.Fitness);
        AssertThat(safe.ReplacementRate(safe.Cells[0], safe.Evaluate(prey, resistant)))
            .IsLess(safe.Cells[0].SelectionRate);
        AssertThat(threatened.ReplacementRate(resident, candidate)).IsGreater(resident.SelectionRate);
        AssertThat(candidate.Killed).IsEqual(0.0);
        AssertThat(resident.Killed).IsEqual(before);
        AssertThat(threatened.Cells[1].Injector!.ShotsPerSecond).IsGreater(0.0);
    }

    [TestCase]
    public void LowATPStallsReassemblyAndColoniesStillLoseIndividualMembers()
    {
        var world = World();
        var hunter = Carrier(world);
        var prey = Strain(world);
        prey.ColonySize = 3;
        prey.OnEdited();
        var site = Allocate(world, (hunter, 200), (prey, 100));
        AssertThat(site.Cells[1].Killed).IsGreater(0.0);
        var cache = new SimulationCache(world.WorldSettings);
        var rules = CladeRules.For(world)!;
        var limited = InjectorHunt.Plan(hunter, site.Patch, cache, rules, site.Cells, 0.001, site.Resources, 1)!;
        var stalled = InjectorHunt.Plan(hunter, site.Patch, cache, rules, site.Cells, 0, site.Resources, 1)!;
        AssertThat(limited.ATPPerSecond).IsGreater(0.0f).IsLessEqual(0.001f);
        AssertThat(limited.Against(prey).Kills).IsLess(site.Cells[0].Injector!.Against(prey).Kills);
        AssertThat(stalled.ShotsPerSecond).IsEqual(0.0);
        AssertThat(stalled.Against(prey).Kills).IsEqual(0.0);
    }

    [TestCase]
    public void NutrientLimitsReduceRecoveryAndDoNotRefundFiredShots()
    {
        var world = World();
        var prey = (MicrobeSpecies)world.PlayerSpecies;
        var hunter = Carrier(world, organic: 10);
        var site = Allocate(world, (hunter, 100), (prey, 100));
        double shots = site.Cells[0].Injector!.ShotsPerSecond;
        site.Supply[Compound.Phosphates] = 0.00001;
        site.Allocate();
        var target = site.Cells[1];
        var carrier = site.Cells[0];
        AssertThat(carrier.Injector!.ShotsPerSecond).IsEqual(shots);
        AssertThat(carrier.UsedFraction).IsGreater(0.0).IsLess(1.0);
        AssertThat(target.Unrecovered).IsGreater(0.0).IsLess(target.Killed);
        var award = site.Awards.Single(a => a.Injected > 0);
        AssertThat(target.Killed - target.Unrecovered).IsEqualApprox(award.Carbon * carrier.UsedFraction, 1e-10);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void SelectionRetainsArmourOnlyWithAnArmedNeighbour(bool armed)
    {
        var world = World();
        var patch = world.Map.CurrentPatch!;
        var prey = Strain(world);
        var candidate = Wall(prey, 5);
        patch.AddSpecies(prey, 500);
        patch.AddSpecies(armed ? Carrier(world) : Strain(world), 500);
        var results = new RunResults { Accounting = new PopulationAccounting() };
        results.AddPossibleMutation(candidate, new(patch, 0), RunResults.NewSpeciesType.FillNiche, prey);
        new CalculatePopulation(world.WorldSettings.AutoEvoConfiguration, world.WorldSettings, world.Map, null, true)
            { CladeWorld = world }.RunStep(results);
        var winner = results.GetSpeciesResultForInternalUse(prey).MutatedProperties;
        AssertThat(ReferenceEquals(winner, candidate)).IsEqual(armed);
        AssertThat(results.Accounting.Results.Single(r => r.Species == prey).Killed).IsEqual(0.0);
    }

    [TestCase]
    public void DiscoveryAndArrivalTrialsExposeOnlyTheirOwnApplicants()
    {
        var world = World();
        var hunter = Carrier(world);
        var prey = Strain(world);
        var site = Allocate(world, (hunter, 200));
        double trial = site.TrialCapacity(prey, 50, null);
        var accepted = Allocate(world, (hunter, 200), (prey, 50));
        AssertThat(trial).IsGreater(0.0).IsLess(accepted.Cells[1].Capacity);
        AssertThat(trial).IsEqualApprox(accepted.Cells[1].Survivors, 1e-10);
        AssertThat(site.Cells.Count).IsEqual(1);
        AssertThat(site.Cells[0].Injector!.ShotsPerSecond).IsEqual(0.0);

        var donor = accepted.Cells[1];
        double killed = donor.Killed;
        var resistant = Wall(prey, 5);
        var applicant = accepted.Evaluate(prey, resistant);
        accepted.TrialSplit(donor, applicant);
        AssertThat(applicant.Killed).IsEqual(0.0);
        AssertThat(accepted.TrialCapacity(resistant, applicant.Opening, donor))
            .IsEqualApprox(applicant.Survivors, 1e-10);
        AssertThat(donor.Killed).IsEqual(killed);
        AssertThat(donor.Opening).IsEqual(50.0);
    }

    [TestCase]
    public void AcceptedCensusPublishesRecoveredMealsAndResidueOnce()
    {
        var world = World();
        var patch = world.Map.CurrentPatch!;
        var hunter = Carrier(world);
        patch.AddSpecies(hunter, 100);
        var results = new RunResults { Accounting = new PopulationAccounting() };
        new CalculatePopulation(world.WorldSettings.AutoEvoConfiguration, world.WorldSettings, world.Map, null, true)
            { CladeWorld = world }.RunStep(results);
        var victim = results.Accounting.Results.Single(r => r.Patch == patch.ID && r.Species == world.PlayerSpecies);
        var sources = results.Accounting.Sources.Where(s => s.Patch == patch.ID && s.Supply.Prey == victim.Species)
            .ToArray();
        AssertThat(victim.Killed).IsGreater(0.0);
        AssertThat(victim.Population).IsEqualApprox(victim.Capacity - victim.Killed, 1e-9);
        AssertThat(sources.Sum(s => s.InjectorKills)).IsEqualApprox(victim.Killed, 1e-9);
        AssertThat(sources.Sum(s => s.Injectors!.Single(i => i.Hunter == hunter).Kills))
            .IsEqualApprox(victim.Killed, 1e-9);
        AssertThat(sources.Sum(s => s.Allocated)).IsGreater(0.0);
        AssertThat(victim.Flux.Ingested).IsGreater(0.0);
        AssertThat(victim.Flux.Ingested).IsEqualApprox(sources.Sum(s => s.Injectors!.Sum(i => i.Carbon)) *
            victim.Flux.UnitMass, 1e-9);
        AssertThat(victim.Flux.GrazingResidue + victim.Flux.Ingested)
            .IsEqualApprox(victim.Killed * victim.Flux.UnitMass, 1e-9);
    }

    private static GameWorld World()
    {
        var world = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 }).GameWorld;
        world.Map.CurrentPatch!.Biome.ModifyLongTermCondition(Compound.Glucose, default);
        return world;
    }

    private static MicrobeSpecies Strain(GameWorld world)
    {
        var strain = world.NewMicrobeSpecies("Test", "strain");
        strain.ApplyMutation(world.PlayerSpecies);
        strain.OnEdited();
        return strain;
    }

    private static MicrobeSpecies Wall(MicrobeSpecies original, int thickness)
    {
        var cell = original.Clone(true);
        var wall = cell.Organelles.Single(o => o.Definition.WallThicknessSlider != null);
        wall.ModifiableUpgrades = new OrganelleUpgrades();
        wall.ModifiableUpgrades.SetSlider(wall.Definition.WallThicknessSlider!, thickness);
        cell.OnEdited();
        return cell;
    }

    private static MicrobeSpecies Carrier(GameWorld world, int penetration = 0, int strength = 0,
        int speed = 0, int sites = 1, int organic = 0)
    {
        var cell = Strain(world);
        var definition = SimulationParameters.Instance.GetOrganelleType("contractileInjector");
        var weapon = new OrganelleTemplate(definition, default, 0);
        var upgrades = new OrganelleUpgrades();
        if (sites > 1)
            upgrades.CustomUpgradeData = new InjectorUpgrades(InjectorArrangement.Equatorial, sites);

        upgrades.SetSlider(definition.PenetrationSlider!, penetration);
        upgrades.SetSlider(definition.PayloadStrengthSlider!, strength);
        upgrades.SetSlider(definition.ReassemblySpeedSlider!, speed);
        weapon.ModifiableUpgrades = upgrades;
        AssertThat(BacterialSystemLayout.FindSpace(cell.Organelles, weapon)).IsTrue();
        cell.Organelles.Add(weapon);
        cell.Morphology = cell.Morphology with { OrganicShare = organic };
        cell.OnEdited();
        return cell;
    }

    private static CladeCommunity Allocate(GameWorld world, params (MicrobeSpecies Design, double Opening)[] cells)
    {
        return Allocate(world, world.AutoEvoGlobalCache, cells);
    }

    private static CladeCommunity Allocate(GameWorld world, AutoEvoGlobalCache global,
        params (MicrobeSpecies Design, double Opening)[] cells)
    {
        var site = new CladeCommunity(world.Map.CurrentPatch!, new SimulationCache(world.WorldSettings),
            CladeRules.For(world)!, global);
        foreach (var compound in HabitatResources.Compounds)
            site.Supply[compound] = compound == Compound.Hydrogen ? 0.15 : 1;

        foreach (var (design, opening) in cells)
            site.Add(design, design, opening);

        site.Allocate();
        return site;
    }
}
