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
        var hunt = InjectorHunt.Plan(hunter, site.Patch, cache, rules, site.Cells, new(1, 0),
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
            return InjectorHunt.Plan(hunter, site.Patch, cache, rules, site.Cells, new(1, 0), site.Resources, 1,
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
    public void InitialTargetSelectionSaturatesAndCrossingsRequireAlignment()
    {
        AssertThat(InjectorHunt.OpeningChance(0, 100)).IsEqual(0.0);
        AssertThat(InjectorHunt.OpeningChance(1, 0)).IsEqual(0.0);
        double single = InjectorHunt.OpeningChance(0.25, 1);
        AssertThat(single).IsEqualApprox(1 - Math.Exp(-Math.PI * 625 / (95 * 95)), 1e-10);
        AssertThat(InjectorHunt.OpeningChance(0.25, 2)).IsGreater(single).IsLess(2 * single);
        AssertThat(InjectorHunt.OpeningChance(1, 1e6)).IsEqual(1.0);
        AssertThat(InjectorHunt.Interception(0.3, 0, 0)).IsEqual(1.0);
        double crossing = InjectorHunt.Interception(0.3, 0.3, 0);
        AssertThat(crossing).IsGreater(0.0).IsLess(1.0);
        AssertThat(InjectorHunt.Interception(0.3, 0.5, 0)).IsLess(crossing);
        AssertThat(InjectorHunt.Interception(0.3, 0.3, 2)).IsGreater(crossing).IsLess(1.0);
    }

    [TestCase]
    public void InitialPassCoversNewWaterOnceAndDoesNotDuplicateSearch()
    {
        double disc = InjectorHunt.OpeningChance(0.25, 1);
        double advance = InjectorHunt.InitialAdvance(0.2, 0.25, 20, 0);
        AssertThat(advance).IsGreater(InjectorHunt.InitialAdvance(0.2, 0.25, 20, 1));
        AssertThat(InjectorHunt.InitialAdvance(0, 1, 20, 0)).IsEqual(0.0);
        AssertThat(InjectorHunt.InitialAdvance(0.25, 1, 60, 0)).IsEqual((double)SulfideSources.Pitch);
        AssertThat(InjectorHunt.OpeningChance(0, 1, advance)).IsEqual(0.0);
        AssertThat(InjectorHunt.OpeningChance(0.25, 1, advance)).IsGreater(disc).IsLess(1.0);
        AssertThat(InjectorHunt.OpeningChance(0.25, 1, advance, 1)).IsEqual(disc);
        AssertThat(InjectorHunt.OpeningChance(0.25, 1e6, advance)).IsEqual(1.0);
        AssertThat(InjectorHunt.SweepRetention(0.25, 0, 20)).IsEqual(1.0);
        AssertThat(InjectorHunt.SweepRetention(0.25, 1, 20)).IsGreater(0.0).IsLess(1.0);
    }

    [TestCase]
    public void StrongCurrentsDisruptClosingOnAnAnchorBeyondTheSeafloorReference()
    {
        AssertThat(InjectorHunt.AnchoredApproach(0.3, 0.25, 0)).IsEqual(1.0);
        AssertThat(InjectorHunt.AnchoredApproach(0.3, 0.25, 1)).IsEqual(1.0);
        double strong = InjectorHunt.AnchoredApproach(0.3, 0.25, 2);
        AssertThat(strong).IsGreater(0.0).IsLess(1.0);
        AssertThat(InjectorHunt.AnchoredApproach(0.3, 0.25, 3)).IsLess(strong);
        AssertThat(InjectorHunt.AnchoredApproach(0.6, 0.25, 2)).IsGreater(strong).IsLess(1.0);
        AssertThat(InjectorHunt.AnchoredApproach(0, 0, 2)).IsEqual(0.25);
    }

    [TestCase]
    public void PersistentDriftOnlyDisruptsOpeningPursuitBeyondTheReferenceField()
    {
        AssertThat(InjectorHunt.PursuitRetention(0.3, 0.25, 1, 0.2)).IsEqual(1.0);
        AssertThat(InjectorHunt.PursuitRetention(0.3, 0.25, 3, 0.5)).IsEqual(1.0);
        double broad = InjectorHunt.PursuitRetention(0.3, 0.25, 2, 0.2);
        AssertThat(broad).IsGreater(0.0).IsLess(1.0);
        AssertThat(InjectorHunt.PursuitRetention(0.3, 0.25, 3, 0.2)).IsLess(broad);
        AssertThat(InjectorHunt.PursuitRetention(0.6, 0.25, 2, 0.2)).IsGreater(broad);
        AssertThat(InjectorHunt.PursuitRetention(0, 0, 2, 0.2)).IsEqual(0.0);
    }

    [TestCase]
    public void SustainedSearchLosesSeparatedTargetsInBroadStrongFlow()
    {
        AssertThat(InjectorHunt.SearchRetention(1, 0.2, 6, 20, 0).Anchored).IsEqual(1.0);
        AssertThat(InjectorHunt.SearchRetention(3, 0.5, 6, 20, 0).Free).IsEqual(1.0);
        AssertThat(InjectorHunt.SearchRetention(3, 0.5, 6, 20, 0).Anchored).IsEqual(1.0);
        var moving = InjectorHunt.SearchRetention(2, 0.2, 6, 20, 0);
        var fixedHunter = InjectorHunt.SearchRetention(2, 0.2, 6, 20, 1);
        var shared = InjectorHunt.SearchRetention(2, 0.2, 0, 20, 0);
        AssertThat(moving.Anchored).IsGreater(0.0).IsLess(moving.Free);
        AssertThat(moving.Free).IsLess(1.0);
        AssertThat(fixedHunter.Anchored).IsEqual(1.0);
        AssertThat(fixedHunter.Free).IsEqualApprox(moving.Anchored, 1e-10);
        AssertThat(shared.Free).IsEqual(1.0);
        AssertThat(shared.Anchored).IsEqual(moving.Anchored);
        AssertThat(InjectorHunt.SearchRetention(3, 0.2, 6, 20, 0).Anchored).IsLess(moving.Anchored);
        AssertThat(InjectorHunt.SearchRetention(2, 0.2, 6, 10, 0).Free).IsGreater(moving.Free);
    }

    [TestCase]
    public void ConfinedSearchRequiresTwoSwimmersAndOnlyRecoversMisses()
    {
        AssertThat(SurfaceActivity.HasSwimmingPropulsion(PredationMotilityTests.Design("crawl", false))).IsFalse();
        AssertThat(SurfaceActivity.HasSwimmingPropulsion(PredationMotilityTests.Design("passive", false))).IsFalse();
        AssertThat(SurfaceActivity.HasSwimmingPropulsion(PredationMotilityTests.Design("flagellum", false))).IsTrue();
        double banks = InjectorHunt.Confinement(0.3, 0.25, 20);
        AssertThat(InjectorHunt.ConfinedSearch(0.1, banks, 0)).IsEqual(1.0);
        AssertThat(InjectorHunt.ConfinedSearch(0.1, 0, banks)).IsEqual(1.0);
        AssertThat(InjectorHunt.ConfinedSearch(1, banks, banks)).IsEqual(1.0);
        double retries = InjectorHunt.ConfinedSearch(0.1, banks, banks);
        AssertThat(retries).IsGreater(1.0).IsLess(1 / 0.1);
        AssertThat(InjectorHunt.ConfinedSearch(0.1, banks, 0.2)).IsLess(retries);
        AssertThat(InjectorHunt.ConfinedSearch(0.8, banks, banks)).IsLess(retries).IsLess(1 / 0.8);
    }

    [TestCase]
    public void BanksRecoverMissedOpeningsAndDelayedReturns()
    {
        double banks = InjectorHunt.Confinement(0.3, 0.25, 20);
        AssertThat(banks).IsGreater(0.0).IsLess(1.0);
        AssertThat(InjectorHunt.Confinement(0, 0.25, 20)).IsEqual(0.0);
        AssertThat(InjectorHunt.Confinement(0.01, 0.25, 20)).IsLess(banks);
        AssertThat(InjectorHunt.ConfinedOpening(0, banks)).IsEqual(0.0);
        AssertThat(InjectorHunt.ConfinedOpening(1, banks)).IsEqual(1.0);
        AssertThat(InjectorHunt.ConfinedOpening(0.2, banks)).IsGreater(0.2).IsLess(1.0);
        var open = InjectorEncounter.Estimate(2.5, 2, 0.3, 0.3, 0.25, 0.75, 0.12, 0, 0);
        var pool = InjectorEncounter.Estimate(2.5, 2, 0.3, 0.3, 0.25, 0.75, 0.12, 0, 0, bankInterception: banks);
        AssertThat(pool.Held).IsEqual(open.Held);
        AssertThat(pool.PromptReturn).IsEqual(open.PromptReturn);
        AssertThat(pool.LateReturn).IsGreater(open.LateReturn).IsLess(1 - open.Held - open.PromptReturn);
        AssertThat(pool.KeepAim * pool.LateReturn).IsEqualApprox(open.KeepAim * open.LateReturn, 1e-10);
    }

    [TestCase]
    public void CrawlersCanLoseAndRegainProtectionBetweenWholeHits()
    {
        var held = new InjectorEncounter(1, 0, 0, 0);
        var smooth = new InjectorEncounter.Protection(held, 12.5, 1);
        var broken = smooth with { Duty = 0.6 };
        AssertThat(smooth.Transition(1).Attach).IsEqual(0.0);
        AssertThat(smooth.Transition(2.5).Attach).IsEqual(1.0);
        AssertThat(broken.Transition(6).Attach).IsGreater(broken.Transition(2.5).Attach);
        AssertThat(broken.Transition(6).Keep).IsLess(broken.Transition(2.5).Keep);

        // Free then protected needs three hits. A protected start needs four
        // unless the crawler releases. A five second window excludes strike three.
        AssertThat(held.Resolve(50, 25, 2.5, 60, 0, smooth).Shots).IsEqual(3.0);
        AssertThat(held.Resolve(50, 25, 2.5, 60, 0, smooth, true).Shots).IsEqual(4.0);
        AssertThat(held.Resolve(50, 25, 2.5, 5, 0, smooth).Kills).IsEqual(0.0);
        AssertThat(held.Resolve(50, 25, 2.5, 5, 0, broken).Kills).IsEqualApprox(
            1 - broken.Transition(2.5).Attach, 1e-10);
        var mixed = held.Resolve(50, 25, 2.5, 60, 0, broken, true);
        AssertThat(mixed.Kills).IsEqualApprox(1.0, 1e-10);
        AssertThat(mixed.Shots).IsGreater(3.0).IsLess(4.0);

        // Reattachment also changes the chance of another pass.
        var lost = smooth with { Anchored = default };
        AssertThat(held.Resolve(50, 25, 2.5, 60, 0, lost).Shots).IsEqual(2.0);
    }

    [TestCase]
    public void CrawlerHistoriesShareTimeAndDoNotCreateShotsAfterTheDayEnds()
    {
        var sequence = new InjectorEncounter(0.25, 0.25, 0.5, 1);
        var breaks = new InjectorEncounter.Protection(sequence, 0.5, 0.6);
        var fixedPosture = sequence.Resolve(100, 1, 2, 60);
        var changing = sequence.Resolve(100, 1, 2, 60, 1, breaks, true);
        AssertThat(changing.Kills).IsEqual(0.0);
        AssertThat(changing.Shots).IsEqualApprox(fixedPosture.Shots, 1e-10);
        AssertThat(changing.Waiting).IsEqualApprox(fixedPosture.Waiting, 1e-10);
        AssertThat(changing.Shots).IsLess(30.0);
    }

    [TestCase]
    public void OpeningContactPrecedesSustainedSearchAndSharesItsClock()
    {
        // A ready port can take the initial opportunity without waiting for an earlier cycle.
        AssertThat(InjectorHunt.EncounterRates(0, 0.25, 4).SearchRate).IsEqual(0.125);
        var partial = InjectorHunt.EncounterRates(0.4, 0.25, 4);
        AssertThat(partial.OpeningScale).IsEqual(1.0);
        AssertThat(partial.SearchRate).IsEqualApprox(0.6 * 0.125, 1e-10);
        var full = InjectorHunt.EncounterRates(1.2, 100, 4);
        AssertThat(full.OpeningScale).IsEqualApprox(1 / 1.2, 1e-10);
        AssertThat(full.SearchRate).IsEqual(0.0);
    }

    [TestCase]
    public void ReturnsDependOnClosingSpeedAndCrossingOpportunities()
    {
        const double interval = InjectorCombat.Cycle.BaseDuration;
        const double duration = 2;
        double held = Math.Exp(-interval / duration);
        AssertThat(FollowUp(0.5)).IsEqual(held);
        AssertThat(FollowUp(0.3)).IsEqual(held);
        AssertThat(FollowUp(0.3, 0.1)).IsGreater(held);
        double slow = FollowUp(0.28);
        double fast = FollowUp(0.1);
        AssertThat(slow).IsGreater(held).IsLess(fast);
        AssertThat(fast).IsLess(1.0);

        static double FollowUp(double prey, double crossing = 0)
        {
            var encounter = InjectorEncounter.Estimate(interval, duration, 0.3, prey, 1, 1, crossing, 1, 0);
            return encounter.Held + encounter.PromptReturn + encounter.LateReturn;
        }
    }

    [TestCase]
    public void RepeatedCrossingsRequireTimeToTurnAndAddOnlyDelayedReturns()
    {
        var free = InjectorEncounter.Estimate(2.5, 2, 0.3, 0.3, 0.25, 0.75, 0.12, 0, 0);
        var fixedPort = InjectorEncounter.Estimate(2.5, 2, 0.3, 0.3, 0.25, 0.75, 0.12, 0, 1);
        var fixedTarget = InjectorEncounter.Estimate(2.5, 2, 0.3, 0.3, 0.25, 0.75, 0.12, 0, 0, true);
        var slow = InjectorEncounter.Estimate(2.5, 2, 0.02, 0.02, 0.25, 0.75, 0.12, 0, 0);
        AssertThat(free.Held).IsEqual(fixedPort.Held);
        AssertThat(free.PromptReturn).IsEqual(fixedPort.PromptReturn);
        AssertThat(fixedTarget == fixedPort).IsTrue();
        AssertThat(free.KeepAim * free.LateReturn).IsEqualApprox(fixedPort.KeepAim * fixedPort.LateReturn, 1e-10);
        AssertThat(free.LateReturn).IsGreater(fixedPort.LateReturn).IsLess(1 - free.Held - free.PromptReturn);
        AssertThat(slow.PromptReturn + slow.LateReturn).IsEqualApprox((1 - slow.Held) * 0.12, 1e-10);
        AssertThat(free.Resolve(50, 25, 2.5, 60, 0).Waiting).IsGreater(fixedPort.Resolve(50, 25, 2.5, 60, 0).Waiting);
    }

    [TestCase]
    public void RegenerationRequiresATPAfterTheCooldownAndPreservesWholeStrikes()
    {
        var limited = new PredationMovement(1.35, 1.75f);
        AssertThat(InjectorEncounter.HealingFraction(limited, 0.75, 60)).IsEqual(0.0);
        AssertThat(InjectorEncounter.HealingFraction(new(1.75, 1.75f), 0.75, 60)).IsEqual(1.0);
        AssertThat(InjectorEncounter.HealingFraction(new(0.99, 1), 0.75, 60)).IsEqualApprox(2.5 / 55, 1e-6);
        AssertThat(InjectorEncounter.HealingFraction(limited, 13.9, 60)).IsEqualApprox(0.5, 1e-6);

        // The first return at six seconds can kill an ATP-depleted target. A healed
        // target needs a third shot which cannot fit in ten seconds.
        var delayed = new InjectorEncounter(0, 0, 1, 3.5);
        AssertThat(delayed.Resolve(50, 25, 2.5, 10, 0).Kills).IsEqual(1.0);
        AssertThat(delayed.Resolve(50, 25, 2.5, 10, 0.5).Kills).IsEqual(0.5);
        AssertThat(delayed.Resolve(50, 25, 2.5, 10, 1).Kills).IsEqual(0.0);
        AssertThat(delayed.Resolve(50, 25, 2.5, 60, 0.5).Shots).IsEqual(2.5);
        AssertThat(delayed.Resolve(50, 25, 2.5, 60, 0.5).Waiting).IsEqual(5.25);
    }

    [TestCase]
    public void DifferentialDriftActsOnReturnsAfterADelayedPass()
    {
        var calm = Estimate(0, 1);
        var shared = Estimate(1, 0);
        var anchored = Estimate(1, 1);
        AssertThat(calm == Estimate(0, 0)).IsTrue();
        AssertThat(shared.ReturnAfterDelay).IsEqual(1.0);
        AssertThat(anchored.ReturnAfterDelay).IsGreater(0.0).IsLess(1.0);
        AssertThat(anchored.Held).IsEqual(shared.Held);
        AssertThat(anchored.LateReturn).IsGreater(shared.LateReturn);
        AssertThat(anchored.PromptReturn + anchored.LateReturn).IsEqualApprox(
            shared.PromptReturn + shared.LateReturn, 1e-10);
        AssertThat(anchored.Resolve(50, 12.5, 2.5, 60).Kills).IsLess(shared.Resolve(50, 12.5, 2.5, 60).Kills);
        AssertThat(shared.Resolve(50, 12.5, 2.5, 60).Kills).IsLess(calm.Resolve(50, 12.5, 2.5, 60).Kills);

        static InjectorEncounter Estimate(double flow, double oneAnchored) =>
            InjectorEncounter.Estimate(2.5, 2, 0.3, 0.02, 0.25, 0.75, 0, flow, oneAnchored);
    }

    [TestCase]
    public void DifficultReturnAffectsOnlyTheNextReacquisition()
    {
        // The second hit is delayed half the time. Those paths need a third hit, which
        // can still land through continuous contact even when a new return is impossible.
        var held = new InjectorEncounter(0.5, 0, 0.5, 3.5, 0);
        var separated = new InjectorEncounter(0, 0.5, 0.5, 3.5, 0);
        AssertThat(held.Resolve(50, 25, 2.5, 60).Kills).IsEqual(0.75);
        AssertThat(separated.Resolve(50, 25, 2.5, 60).Kills).IsEqual(0.5);
        AssertThat(held.Resolve(50, 25, 2.5, 60).Shots).IsEqual(2.25);
        AssertThat(separated.Resolve(50, 25, 2.5, 60).Shots).IsEqual(2.0);

        // A prompt second hit lets the hunter repeat the approach. On a delayed
        // second hit it must still start over, with the same recovery and cost.
        var aligned = new InjectorEncounter(0, 0.5, 0.5, 3.5, 0, 1);
        AssertThat(aligned.Resolve(50, 12.5, 2.5, 60).Kills).IsEqual(0.5);
        AssertThat(separated.Resolve(50, 12.5, 2.5, 60).Kills).IsEqual(0.125);
    }

    [TestCase]
    public void WoundedPreyCanRecoverPartiallyBetweenStrikes()
    {
        const double cycle = InjectorCombat.Cycle.BaseDuration;
        var quick = new InjectorEncounter(0, 1, 0, 0);
        var delayed = new InjectorEncounter(0, 0, 1, 3.5);
        var mixed = new InjectorEncounter(0, 0.5, 0.5, 3.5);
        AssertThat(quick.Resolve(50, 25, cycle, 60).Shots).IsEqual(2.0);
        var result = delayed.Resolve(50, 25, cycle, 60);
        AssertThat(result.Kills).IsEqual(1.0);
        AssertThat(result.Shots).IsEqual(3.0);
        AssertThat(result.Waiting).IsEqual(7.0);
        AssertThat(mixed.Resolve(50, 25, cycle, 60).Shots).IsEqual(2.5);
        AssertThat(delayed.Resolve(50, 25, cycle, 10).Kills).IsEqual(0.0);
        AssertThat(delayed.Resolve(50, 50, cycle, 60).Shots).IsEqual(1.0);

        // Slow reassembly alone can allow complete healing, even without a break in contact.
        var held = new InjectorEncounter(1, 0, 0, 0);
        AssertThat(held.Resolve(50, 25, 25, 60).Shots).IsEqual(1.0);
        AssertThat(held.Resolve(50, 25, 25, 60).Kills).IsEqual(0.0);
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
        AssertThat(victim.Killed).IsGreater(0.0).IsLessEqual(victim.ExposedPopulation);
        double attempts = site.Cells.Take(2).Sum(c => c.Opening * c.Injector!.Against(prey).Kills);
        double expected = victim.ExposedPopulation * (1 - Math.Exp(-attempts / victim.Opening));
        AssertThat(victim.InjectorKills).IsEqualApprox(expected, 1e-9);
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
            AssertThat(prey.Killed).IsLessEqual(prey.ExposedPopulation);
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

    [TestCase(false)]
    [TestCase(true)]
    public void SurvivalCanOutweighSlowerDivisionUnderSufficientAttack(bool swimming)
    {
        var world = World();
        var prey = Strain(world);
        var resistant = Wall(prey, 5);
        var hunter = Carrier(world);
        if (swimming)
            SimulationCacheTestFixtures.ConfigureSwimmingGrazer(hunter);

        var safe = Allocate(world, (prey, 100));
        var threatened = Allocate(world, (prey, 100), (hunter, 500));
        var candidate = threatened.Evaluate(prey, resistant);
        var resident = threatened.Cells[0];
        double before = resident.Killed;
        AssertThat(candidate.Fitness).IsLess(resident.Fitness);
        AssertThat(safe.ReplacementRate(safe.Cells[0], safe.Evaluate(prey, resistant)))
            .IsLess(safe.Cells[0].SelectionRate);

        // The flagellated specialist spends less on routine movement and pursues actively.
        // Its attacks make the five-point wall worth its growth penalty at this density.
        AssertThat(threatened.Cells[1].NetATP).IsGreater(0.0);
        AssertThat(before).IsGreater(0.0);
        double rate = threatened.ReplacementRate(resident, candidate);
        if (swimming)
        {
            AssertThat(rate).IsGreater(resident.SelectionRate);
        }
        else
        {
            AssertThat(rate).IsLess(resident.SelectionRate);
        }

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
        var limited = InjectorHunt.Plan(hunter, site.Patch, cache, rules, site.Cells, new(0.001, 0),
            site.Resources, 1)!;
        var stalled = InjectorHunt.Plan(hunter, site.Patch, cache, rules, site.Cells, new(0, 1), site.Resources, 1)!;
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

    [TestCase(false, false, 500, false)]
    [TestCase(true, false, 500, false)]
    [TestCase(false, true, 500, false)]
    [TestCase(true, true, 500, true)]
    [TestCase(false, false, 1000, false)]
    [TestCase(true, false, 1000, true)]
    public void SelectionRetainsArmourOnlyWithAnArmedNeighbour(bool armed, bool concentrated, int density,
        bool expectedArmour)
    {
        var world = World();
        var patch = world.Map.CurrentPatch!;

        // All contestants inherit the same pH preference and temperature range.
        var ancestor = (MicrobeSpecies)world.PlayerSpecies;
        ancestor.ModifiableTolerances.PreferredPh = 8.5f;
        ancestor.OnEdited();
        var prey = Strain(world);
        var candidate = Wall(prey, 5);
        var neighbour = armed ? Carrier(world) : Strain(world);
        patch.AddSpecies(prey, 500);
        patch.AddSpecies(neighbour, density);

        // Compare increased contact from sharing an outlet with a denser neighbour in mixed water.
        // Keep the original 500 vs 500 mixed-water case as the low-contact control.
        if (concentrated)
        {
            patch.CurrentSnapshot.HabitatDensities[(prey.ID, "alkalineVent")] = 500;
            patch.CurrentSnapshot.HabitatDensities[(neighbour.ID, "alkalineVent")] = density;
        }

        var results = new RunResults { Accounting = new PopulationAccounting() };
        results.AddPossibleMutation(candidate, new(patch, 0), RunResults.NewSpeciesType.FillNiche, prey);
        new CalculatePopulation(world.WorldSettings.AutoEvoConfiguration, world.WorldSettings, world.Map, null, true)
            { CladeWorld = world }.RunStep(results);
        var winner = results.GetSpeciesResultForInternalUse(prey).MutatedProperties;
        AssertThat(ReferenceEquals(winner, candidate)).IsEqual(expectedArmour);
        var killed = results.Accounting.Results.Single(r => r.Species == prey).Killed;
        if (armed && !expectedArmour)
        {
            AssertThat(killed).IsGreater(0.0);
        }
        else
        {
            AssertThat(killed).IsEqual(0.0);
        }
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
