using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AutoEvo;
using GdUnit4;
using Saving.Serializers;
using SharedBase.Archive;
using static GdUnit4.Assertions;
using Operation = AutoEvo.MutationPlan.Operation;
using Source = AutoEvo.EcologicalNiche.Source;

/// <summary>
///   Reconcile the resource shares and founding decisions with the actual cell and patch definitions.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class CladeFluxTests
{
    [TestCase]
    public void FlatSuppliesMatchOpeningResourcesAcrossPatchesAndTreatments()
    {
        var world = Vent();
        var vent = world.Map.CurrentPatch!;
        var other = world.NewMicrobeSpecies("Test", "prey");
        other.ApplyMutation(world.PlayerSpecies);
        other.OnEdited();
        vent.AddSpecies(other, 20);
        vent.CurrentSnapshot.OrganicMatter = new OrganicReservoir.Stock(5, 3);
        MarineChemistry.SetStock(vent, Compound.Iron, 1);
        vent.Biome.ModifyLongTermCondition(Compound.Oxygen, new BiomeCompoundProperties { Ambient = 0.2f });
        foreach (var global in new[]
                 {
                     world.AutoEvoGlobalCache,
                     new AutoEvoGlobalCache(world.WorldSettings) { DisableHydrolysis = true },
                     new AutoEvoGlobalCache(world.WorldSettings)
                     {
                         DisableOrganicUptake = true, DisableThermosynthesis = true,
                     },
                 })
        {
            var cache = new SimulationCache(world.WorldSettings);
            foreach (var patch in world.Map.Patches.Values)
            {
                var resources = new PatchResources(patch, cache, global);
                var leaves = new List<Miche>();
                new GenerateMiche(patch, cache, global).GenerateMicheTree(global).GetLeafNodes(leaves);
                int count = 0;
                for (int i = 0; i < leaves.Count; ++i)
                {
                    var pressure = leaves[i].Pressure;
                    if (pressure is ReproductionCompoundPressure or PredatorRoot)
                        continue;

                    var source = resources.Sources[count];
                    AssertThat(count + resources.ReportOffset).IsEqual(i);
                    AssertThat(source.Pressure.GetType() == pressure.GetType()).IsTrue();
                    AssertThat(source.Supply == ResourceSupply.Read(pressure, patch, cache)).IsTrue();
                    ++count;
                }

                AssertThat(resources.Sources.Count).IsEqual(count);
            }
        }
    }

    [TestCase]
    public void OpeningFoodTracksReplacementPreyAndDoesNotGrantRespiratoryIronWithoutOxygen()
    {
        var world = Vent();
        var patch = world.Map.CurrentPatch!;
        MarineChemistry.SetStock(patch, Compound.Iron, 2);
        patch.Biome.ModifyLongTermCondition(Compound.Oxygen, default);
        var cache = new SimulationCache(world.WorldSettings);
        var player = (MicrobeSpecies)world.PlayerSpecies;
        var global = world.AutoEvoGlobalCache;
        var solo = new PatchResources(patch, cache, global);
        AssertThat(solo.Sources.Any(s => s.Supply.IsPrey || s.Supply.Compound == Compound.Iron)).IsFalse();

        var other = world.NewMicrobeSpecies("Test", "prey");
        other.ApplyMutation(player);
        other.OnEdited();
        patch.AddSpecies(other, 12);
        var edited = player.Clone(true);
        edited.OnEdited();
        cache.SetSpeciesReplacements(new Dictionary<Species, Species> { [player] = edited });
        var resources = new PatchResources(patch, cache, global);
        var prey = resources.Sources.Where(s => s.Supply.IsPrey).Select(s => s.Supply.Prey).ToArray();
        AssertThat(prey.Length).IsEqual(2);
        AssertThat(prey.Contains(edited)).IsTrue();
        AssertThat(prey.Contains(other)).IsTrue();
        AssertThat(prey.Contains(player)).IsFalse();
    }

    [TestCase]
    public void PredictionUsesOnlyFlatResourcesAndReportsAllocationWork()
    {
        var world = Vent();
        var results = Predict(world);
        AssertThat(results.InspectPatchMicheData()).IsEmpty();
        AssertThat(results.Accounting!.Sources.Count).IsGreater(0);
        var profile = results.Accounting.Allocation!;
        AssertThat(profile.Solves).IsEqual(1);
        AssertThat(profile.DailyFluxCalls).IsEqual(5);
        AssertThat(profile.Budgets).IsGreater(0);
        AssertThat(profile.Allocations).IsGreater(0);
        AssertThat(profile.SplitTrials).IsEqual(0);
        AssertThat(results.GetPatchEnergyResults(world.PlayerSpecies).Count).IsGreater(0);
    }

    [TestCase]
    public void FoodChainKeepsSourceIdentityAndEnergyThroughArchive()
    {
        var world = Vent();
        var patch = world.Map.CurrentPatch!;
        var consumer = world.PlayerSpecies;
        var prey = world.NewMicrobeSpecies("Test", "prey");
        var other = world.NewMicrobeSpecies("Test", "prey");
        prey.ApplyMutation(consumer);
        other.ApplyMutation(consumer);
        prey.OnEdited();
        other.OnEdited();
        var results = new RunResults();
        var global = world.AutoEvoGlobalCache;
        results.AddPopulationResultForSpecies(consumer, patch, 0.25);
        results.AddPopulationResultForSpecies(prey, patch, 0.5);
        results.AddPopulationResultForSpecies(other, patch, 0.1);

        // Use the same pressure for two actual victims, as in a split. Ignore unused pools.
        var hunt = new PredationEffectivenessPressure(prey);
        results.AddTrackedEnergyForSpecies(consumer, patch, hunt, 1, 1, 2, 100, prey);
        results.AddTrackedEnergyForSpecies(consumer, patch, hunt, 1, 1, 3, 100, other);
        results.AddTrackedEnergyForSpecies(consumer, patch, global.HydrogenPressure, 1, 1, 4, 100);
        results.AddTrackedEnergyForSpecies(consumer, patch, global.OrganicPressure, 1, 1, 5, 100);
        results.AddTrackedEnergyForSpecies(consumer, patch, global.ParticlePressure, 1, 1, 6, 100);
        results.AddTrackedEnergyForSpecies(consumer, patch, global.GlucoseCloudPressure, 1, 1, 0, 100);
        results.AddTrackedEnergyConsumptionForSpecies(consumer, patch, 20, 1);

        using var data = new MemoryStream();
        var manager = new ThriveArchiveManager();
        using var writer = new SArchiveMemoryWriter(data, manager, false);
        manager.OnStartNewWrite(writer);
        writer.WriteObject(results);
        manager.OnFinishWrite(writer);
        data.Position = 0;
        using var reader = new SArchiveMemoryReader(data, manager, false);
        manager.OnStartNewRead(reader);
        var loaded = reader.ReadObjectOrNull<RunResults>();
        manager.OnFinishRead(reader);

        AssertThat(loaded).IsNotNull();
        var residents = loaded!.GetPopulationsByPatch().Single();
        AssertThat(residents.Value.Count).IsEqual(3);
        var flows = loaded.FoodChainResidents(residents.Key).Single(r => r.Species.ID == consumer.ID)
            .EnergyResults[residents.Key].FoodEnergy;
        AssertThat(flows.Count).IsEqual(5);
        AssertThat(flows.Values.Sum()).IsEqual(20.0f);
        AssertThat(flows.Single(f => f.Key.Provider?.ID == prey.ID).Value).IsEqual(2.0f);
        AssertThat(flows.Single(f => f.Key.Provider?.ID == other.ID).Value).IsEqual(3.0f);
        AssertThat(flows.Keys.Where(k => k.Provider != null).All(k => residents.Value.ContainsKey(k.Provider!)))
            .IsTrue();
        AssertThat(flows[new RunResults.FoodSource(RunResults.FoodKind.Compound, Compound.Hydrogen)]).IsEqual(4.0f);
        AssertThat(flows[new RunResults.FoodSource(RunResults.FoodKind.Dissolved)]).IsEqual(5.0f);
        AssertThat(flows[new RunResults.FoodSource(RunResults.FoodKind.Particulate)]).IsEqual(6.0f);
    }

    [TestCase]
    public void EditedAndOrdinaryRunsExposeOnlyFundedFoodWithoutTrees()
    {
        var world = Vent();
        var patch = world.Map.CurrentPatch!;
        var player = (MicrobeSpecies)world.PlayerSpecies;
        var design = player.Clone(true);
        design.OnEdited();
        var prediction = new EditorAutoEvoRun(world, world.AutoEvoGlobalCache, player, design, patch);
        for (int i = 0; i < 100 && !prediction.Finished; ++i)
            prediction.OneStep();

        AssertThat(prediction.WasSuccessful).IsTrue();
        CheckFood(prediction.Results!, design);
        var edited = prediction.Results!.FoodChainResidents(patch).Single(r => r.Species == design);
        AssertThat(edited.OldPopulationInPatches[patch]).IsEqual(patch.GetSpeciesDensity(player));
        var support = edited.EnergyResults[patch].Forecast!;
        AssertThat(support.Fitness).IsGreater(0.0);
        AssertThat(support.Capacity)
            .IsBetween(0.0, Math.Min(support.Energy, Math.Min(support.Ammonia, support.Phosphate)));
        AssertThat(support.EnergyLimited || support.AmmoniaLimited || support.PhosphateLimited).IsTrue();
        AssertThat(support.Capacity).IsEqualApprox(edited.EnergyResults[patch].UnadjustedPopulation, 0.001);
        AssertThat(world.Map.Patches.Count).IsGreater(1);
        AssertThat(prediction.Results.GetGlobalPopulation(design)).IsEqual(
            edited.NewPopulationInPatches.Values.Sum() / world.Map.Patches.Count);

        var run = EvolutionLab.Advance(world, 17, dynamics: "clade");
        CheckFood(run.Results!, player);
        AssertThat(run.Results!.GetPatchEnergyResults(player)[patch].Forecast).IsNull();

        void CheckFood(RunResults results, Species expected)
        {
            AssertThat(results.InspectPatchMicheData()).IsEmpty();
            var energy = results.GetPatchEnergyResults(expected)[patch];
            AssertThat(energy.FoodEnergy.Values.All(value => value > 0)).IsTrue();
            AssertThat(energy.FoodEnergy.Keys.Any(key => key.Compound == Compound.Hydrogen)).IsTrue();
            AssertThat(energy.FoodEnergy.Values.Sum()).IsEqualApprox(energy.TotalEnergyGathered, 0.001f);
        }
    }

    [TestCase]
    public void EditorDistinguishesLightATPFromCarbonForGrowth()
    {
        var world = Vent();
        var patch = world.Map.CurrentPatch!;
        var player = (MicrobeSpecies)world.PlayerSpecies;
        patch.Biome.ModifyLongTermCondition(Compound.Sunlight, new BiomeCompoundProperties { Ambient = 1 });
        patch.Biome.CurrentCompoundAmounts[Compound.Sunlight] = default;
        var pump = Design(25, "rhodopsin");
        var cache = new SimulationCache(world.WorldSettings);
        var budget = new CladeBudget(pump, pump, patch, cache, CladeRules.For(world)!,
            new PatchResources(patch, cache, world.AutoEvoGlobalCache));
        AssertThat(budget.NetATP).IsGreater(0.0);
        var unfed = Forecast(pump);
        AssertThat(unfed.Forecast!.Failure == CladeBudget.Barrier.Carbon).IsTrue();
        AssertThat(unfed.Forecast.Capacity).IsEqual(0.0);
        AssertThat(unfed.FoodEnergy.Count).IsEqual(0);

        // At this expression the small cell can't cover maintenance on glycolysis alone. Either
        // a larger cytoplasm or a light pump can make the carbon-fixing pathway viable.
        var crowded = Forecast(Design(0, "chromatophore"));
        AssertThat(crowded.Forecast!.Failure == CladeBudget.Barrier.Maintenance).IsTrue();
        foreach (var design in new[] { Design(100, "chromatophore"), Design(0, "rhodopsin", "chromatophore") })
        {
            var photosynthesis = Forecast(design);
            AssertThat(photosynthesis.Forecast!.Capacity).IsGreater(0.0);
            AssertThat(photosynthesis.FoodEnergy.Keys.Single().Compound).IsEqual(Compound.Sunlight);
        }

        patch.Biome.ModifyLongTermCondition(Compound.Sunlight, default);
        AssertThat(Forecast(pump).Forecast!.Failure == CladeBudget.Barrier.Maintenance).IsTrue();

        patch.Biome.ModifyLongTermCondition(Compound.Sunlight, new BiomeCompoundProperties { Ambient = 1 });
        patch.Biome.ModifyLongTermCondition(Compound.Glucose, new BiomeCompoundProperties { Amount = 1, Density = 1 });
        var fed = Forecast(pump);
        AssertThat(fed.Forecast!.Capacity).IsGreater(0.0);
        AssertThat(fed.FoodEnergy.Keys.Single().Compound).IsEqual(Compound.Glucose);

        MicrobeSpecies Design(int volumeChange, params string[] systems)
        {
            var cell = player.Clone(true);
            cell.Morphology = cell.Morphology with { VolumeChange = volumeChange };
            cell.Organelles.Remove(cell.Organelles.Single(o => o.Definition.InternalName == "acetogenesis"));
            cell.Organelles.Remove(cell.Organelles.Single(o => o.Definition.HasPilusComponent));
            foreach (var name in systems)
            {
                var definition = SimulationParameters.Instance.GetOrganelleType(name);
                var upgrades = new OrganelleUpgrades();
                upgrades.SetSlider(definition.ExpressionSlider!, 31);
                if (definition.Sliders.TryGetValue("energyEfficiency", out var efficiency))
                    upgrades.SetSlider(efficiency, 2);

                var system = new OrganelleTemplate(definition, default, 0) { ModifiableUpgrades = upgrades };
                AssertThat(BacterialSystemLayout.FindSpace(cell.Organelles, system)).IsTrue();
                cell.Organelles.Add(system);
            }

            cell.OnEdited();
            return cell;
        }

        RunResults.SpeciesPatchEnergyResults Forecast(MicrobeSpecies design)
        {
            var run = new EditorAutoEvoRun(world, world.AutoEvoGlobalCache, player, design, patch);
            for (int i = 0; i < 100 && !run.Finished; ++i)
                run.OneStep();

            AssertThat(run.WasSuccessful).IsTrue();
            return run.Results!.GetPatchEnergyResults(design)[patch];
        }
    }

    [TestCase]
    public void IndependentMigrationTrialsShareOpeningResourcesWithoutSpendingThem()
    {
        var world = Vent();
        var vent = world.Map.CurrentPatch!;
        var player = (MicrobeSpecies)world.PlayerSpecies;
        var migrant = world.NewMicrobeSpecies("Test", "arrival");
        migrant.ApplyMutation(player);
        migrant.OnEdited();
        var trials = new CladeTrials(world, world.AutoEvoGlobalCache, CladeRules.For(world)!, true);
        double stock = HydrogenCycle.Stock(vent);
        double opening = vent.GetSpeciesDensity(player);
        double shared = trials.ArrivalSupport(migrant, vent, 0.01);
        AssertThat(shared).IsGreater(0.01);
        AssertThat(trials.ArrivalSupport(player, vent, 1)).IsEqual(0.0);
        AssertThat(trials.ArrivalSupport(migrant, vent, double.NaN)).IsEqual(0.0);
        AssertThat(trials.ArrivalSupport(migrant, vent, PopulationDynamics.Resolution)).IsEqual(0.0);
        AssertThat(trials.ArrivalSupport(migrant, vent, 0.01)).IsEqual(shared);
        AssertThat(vent.GetSpeciesDensity(player)).IsEqual(opening);
        AssertThat(vent.SpeciesInPatch.ContainsKey(migrant)).IsFalse();
        AssertThat(HydrogenCycle.Stock(vent)).IsEqual(stock);

        // The first user in an empty destination still gets a provisional water budget.
        vent.RemoveSpecies(player);
        var alone = new CladeTrials(world, world.AutoEvoGlobalCache, CladeRules.For(world)!, true);
        AssertThat(alone.ArrivalSupport(migrant, vent, 0.01)).IsGreater(shared);
        MarineChemistry.SetStock(vent, Compound.Phosphates, 0);
        var depleted = new CladeTrials(world, world.AutoEvoGlobalCache, CladeRules.For(world)!, true);
        AssertThat(depleted.ArrivalSupport(migrant, vent, 0.01)).IsEqual(0.0);
        AssertThat(vent.SpeciesInPatch).IsEmpty();
    }

    [TestCase]
    public void OnlyTheSuitableFractionOfAnEmptyDestinationSupportsAnArrival()
    {
        var world = Vent();
        var patch = world.Map.CurrentPatch!;
        var cell = (MicrobeSpecies)world.PlayerSpecies;
        cell.ModifiableTolerances.PreferredTemperature = 98;
        cell.ModifiableTolerances.TemperatureTolerance = 1;
        cell.OnEdited();
        var original = CladeRules.For(world)!;
        var rules = new CladeRules
        {
            MinimumTolerance = 0.95,
            ReproductionATPPerUnit = original.ReproductionATPPerUnit,
            SecondsPerDay = original.SecondsPerDay,
        };
        var discovery = new CladeTrials(world, world.AutoEvoGlobalCache, rules, false);
        var baseline = cell.Clone(true);
        baseline.OnAttemptedInAutoEvo(true, false);
        var habitats = HabitatResources.Partition(world, patch);
        int hot = Array.FindIndex(habitats, h => h.Name == "blackSmoker");
        int cold = Array.FindIndex(habitats, h => h.Name == null);
        double local = discovery.DiscoverySupport(cell, baseline, patch, hot);
        AssertThat(local).IsGreater(0.0);
        AssertThat(discovery.DiscoverySupport(cell, baseline, patch, cold)).IsEqual(0.0);
        AssertThat(discovery.DiscoverySupport(cell, baseline, patch)).IsEqualApprox(local * 0.01, 1e-10);

        patch.RemoveSpecies(cell);
        var migration = new CladeTrials(world, world.AutoEvoGlobalCache, rules, true);
        var observations = new List<CladeTrials.Arrival>();
        double capacity = migration.ArrivalSupport(cell, patch, 1, observations);
        AssertThat(observations.Count).IsEqual(4);
        AssertThat(observations.Single(h => h.Capacity > 0).Name!).IsEqual("blackSmoker");
        AssertThat(capacity).IsEqualApprox(observations[hot].Capacity * 0.01, 1e-10);
        AssertThat(patch.SpeciesInPatch).IsEmpty();
    }

    [TestCase]
    public void MigrationStepDoesNotRequireAnyMicheTrees()
    {
        var world = Vent();
        var source = world.Map.CurrentPatch!;
        var wild = world.NewMicrobeSpecies("Test", "migrant");
        wild.ApplyMutation(world.PlayerSpecies);
        wild.OnEdited();
        source.AddSpecies(wild, 1);
        var trials = new CladeTrials(world, world.AutoEvoGlobalCache, CladeRules.For(world)!, true);
        var results = new RunResults { Accounting = new PopulationAccounting() };
        var move = new MigrateSpecies(wild, world.Map, world.WorldSettings, trials.Cache, 17) { Trials = trials };
        AssertThat(move.CanRunConcurrently).IsFalse();
        AssertThat(move.RunStep(results)).IsTrue();
        AssertThat(results.Accounting.DispersalTrials.Count).IsGreater(0);
        AssertThat(results.InspectPatchMicheData()).IsEmpty();
        AssertThat(source.GetSpeciesDensity(wild)).IsEqual(1.0);
    }

    [TestCase]
    public void OversizedMigrationEstablishesOnlyTheSupportedDensityAfterDilution()
    {
        var world = Vent();
        var source = world.Map.CurrentPatch!;
        var target = source.Adjacent.Single();
        var wild = world.NewMicrobeSpecies("Test", "migrant");
        wild.ApplyMutation(world.PlayerSpecies);
        wild.ModifiableTolerances.PreferredTemperature = 4;
        wild.OnEdited();
        HydrogenCycle.SetStock(target, 1);
        const double opening = 1e8;
        source.AddSpecies(wild, opening);

        var trials = new CladeTrials(world, world.AutoEvoGlobalCache, CladeRules.For(world)!, true);
        double delivery = HabitatWater.Delivery(source.BiomeType, target.BiomeType);
        double offered = opening * SpeciesMigration.DispersalFraction * delivery;
        double support = trials.ArrivalSupport(wild, target, offered);
        AssertThat(support).IsGreater(PopulationDynamics.Resolution).IsLess(offered);

        var results = new RunResults();
        results.AddPopulationResultForSpecies(wild, source, opening);
        var move = new MigrateSpecies(wild, world.Map, world.WorldSettings, trials.Cache, 17) { Trials = trials };
        move.RunStep(results);
        results.LimitMigrations();
        var prediction = results.GetSpeciesPopulationsByPatch(wild, true);
        results.ApplyResults(world, false);

        AssertThat(prediction[target]).IsEqualApprox(support, 1e-10);
        AssertThat(target.GetSpeciesDensity(wild)).IsEqual(prediction[target]);
        AssertThat(source.GetSpeciesDensity(wild)).IsEqualApprox(opening - support / delivery, 1e-7);
    }

    [TestCase]
    public void DiscoveryComparesEqualMinoritiesAndRestoresTheParent()
    {
        var world = Vent();
        var patch = world.Map.CurrentPatch!;
        var player = (MicrobeSpecies)world.PlayerSpecies;
        var baseline = player.Clone(true);
        baseline.OnAttemptedInAutoEvo(true, false);
        var trials = new CladeTrials(world, world.AutoEvoGlobalCache, CladeRules.For(world)!, false);
        double stock = HydrogenCycle.Stock(patch);
        double opening = patch.GetSpeciesDensity(player);
        double before = trials.DiscoverySupport(player, baseline, patch);
        AssertThat(before).IsGreater(0.0);
        var variant = baseline.Clone(true);
        var system = SimulationParameters.Instance.GetOrganelleType("hydrogenase");
        var addition = CommonMutationFunctions.PrepareBacterialSystem(variant, system);
        AssertThat(addition).IsNotNull();
        variant.Organelles.Add(addition!);
        variant.OnAttemptedInAutoEvo(true, false);
        double after = trials.DiscoverySupport(player, variant, patch);
        AssertThat(double.IsFinite(after)).IsTrue();
        AssertThat(trials.DiscoverySupport(player, baseline, patch)).IsEqual(before);
        AssertThat(patch.GetSpeciesDensity(player)).IsEqual(opening);
        AssertThat(HydrogenCycle.Stock(patch)).IsEqual(stock);
        AssertThat(CommonMutationFunctions.FindSystem(player, system)).IsEqual(-1);

        MarineChemistry.SetStock(patch, Compound.Phosphates, 0);
        var depleted = new CladeTrials(world, world.AutoEvoGlobalCache, CladeRules.For(world)!, false);
        AssertThat(depleted.DiscoverySupport(player, variant, patch)).IsEqual(0.0);
        AssertThat(depleted.DiscoverySupport(player, baseline, patch)).IsEqual(0.0);
    }

    [TestCase]
    public void AncestralHydrogenBudgetPaysUpkeepAndTurnoverOnce()
    {
        var world = Vent();
        var patch = world.Map.CurrentPatch!;
        var cell = (MicrobeSpecies)world.PlayerSpecies;
        var community = Community(world);
        community.Add(cell, cell, 100);
        var budget = community.Cells.Single();
        var route = budget.Routes.Single(r => r.Source == Compound.Hydrogen);
        AssertThat(budget.Fitness).IsGreater(0.0);

        // Include shelf crawling savings and construction of the pili and thin wall once.
        AssertThat(route.Need).IsBetween(0.000946, 0.000948);
        AssertThat(budget.Phosphorus).IsBetween(8.95e-6, 8.96e-6);
        double before = HydrogenCycle.Stock(patch);
        var result = Predict(world);

        // Excess phosphate at a different vent cannot pay for a hydrogen-rich sample.
        var habitats = result.ResourceUse.Habitats[patch.ID];
        double hydrogen = habitats.Sum(h => h.Area * h.Water[Compound.Hydrogen].Available!.Value);
        double phosphate = habitats.Sum(h => h.Area * h.Water[Compound.Phosphates].Available!.Value);
        AssertThat(hydrogen).IsBetween(0.101, 0.102);
        AssertThat(phosphate / budget.Phosphorus).IsGreater(hydrogen / route.Need);
        double expected = 0;
        double used = 0;
        foreach (var habitat in habitats)
        {
            var local = new CladeCommunity(habitat.CreateView(patch), new SimulationCache(world.WorldSettings),
                CladeRules.For(world)!, world.AutoEvoGlobalCache).Evaluate(cell, cell);
            double support = 0;
            if (local.Fitness > 0)
            {
                double need = local.Routes.Single(r => r.Source == Compound.Hydrogen).Need;
                support = Math.Min(habitat.Water[Compound.Hydrogen].Available!.Value / need,
                    Math.Min(habitat.Water[Compound.Phosphates].Available!.Value / local.Phosphorus,
                        habitat.Water[Compound.Ammonia].Available!.Value / local.Nitrogen));
                used += habitat.Area * support * need;
            }

            var row = result.ResourceUse.LocalDensities.Single(r => r.Patch == patch.ID && r.Habitat == habitat.Name);
            AssertThat(row.Density).IsEqualApprox(support, 1e-8);
            expected += habitat.Area * support;
        }

        AssertThat(result.GetPopulationInPatch(cell, patch)).IsEqualApprox(expected, 1e-8);
        AssertThat(HydrogenCycle.Stock(patch)).IsEqual(before);
        world.OnTimePassed(1, result);
        var debit = result.ResourceUse.HydrogenBalances!.Single(r => r.Patch == patch.ID);
        AssertThat(Math.Abs(debit.Used - used)).IsLess(1e-10);
        AssertThat(habitats.Sum(h => h.Area * h.Water[Compound.Hydrogen].Used!.Value))
            .IsEqualApprox(debit.Used, 1e-10);
    }

    [TestCase]
    public void AHotSpecialistCompetesOnlyInItsOnePercentOfThePatch()
    {
        var world = Vent();
        var patch = world.Map.CurrentPatch!;
        var hot = (MicrobeSpecies)world.PlayerSpecies;
        hot.ModifiableTolerances.PreferredTemperature = 98;
        hot.ModifiableTolerances.TemperatureTolerance = 1;
        hot.OnEdited();
        var cold = world.NewMicrobeSpecies("Test", "cold");
        cold.ApplyMutation(hot);
        cold.ModifiableTolerances.PreferredTemperature = 4;
        cold.OnEdited();
        patch.AddSpecies(cold, 25);

        var original = CladeRules.For(world)!;
        var rules = new CladeRules
        {
            MinimumTolerance = 0.95,
            ReproductionATPPerUnit = original.ReproductionATPPerUnit,
            SecondsPerDay = original.SecondsPerDay,
        };
        var community = new CladeCommunity(patch, new SimulationCache(world.WorldSettings), rules,
            world.AutoEvoGlobalCache);
        community.Add(hot, hot, 100);
        community.Add(cold, cold, 25);
        community.PrepareHabitats(world);
        foreach (var compound in HabitatResources.Compounds)
            community.Supply[compound] = 0.001;

        community.Allocate();
        var black = community.Habitats.Single(h => h.Habitat.Name == "blackSmoker").Site.Cells;
        var background = community.Habitats.Single(h => h.Habitat.Name == null).Site.Cells;
        AssertThat(black[0].Fitness).IsGreater(0.0);
        AssertThat(black[1].Fitness).IsEqual(0.0);
        AssertThat(background[0].Fitness).IsEqual(0.0);
        AssertThat(background[1].Fitness).IsGreater(0.0);
        AssertThat(black[0].Capacity).IsGreater(0.0);
        AssertThat(background[1].Capacity).IsGreater(0.0);
        var settings = world.WorldSettings;
        var config = new SimulationConfiguration(settings.AutoEvoConfiguration, world.Map, settings);
        CladeCensus.Publish(community, config);
        AssertThat(config.Results.GetPopulationInPatch(hot, patch)).IsEqualApprox(black[0].Capacity * 0.01, 1e-10);
        AssertThat(config.Results.GetPopulationInPatch(cold, patch)).IsGreater(0.0);
        AssertThat(patch.CurrentSnapshot.HabitatDensities.Count).IsEqual(0);
        AssertThat(patch.Biome.GetCompound(Compound.Temperature, CompoundAmountType.Biome).Ambient).IsEqual(98.0f);
    }

    [TestCase]
    public void OnlyCommittedSurvivorsCarryAnAmmoniaLimitIntoDiscovery()
    {
        var world = Vent();
        var patch = world.Map.CurrentPatch!;
        var player = world.PlayerSpecies;
        var community = Community(world);
        community.Add(player, player, 100);
        community.PrepareHabitats(world);
        community.Supply[Compound.Ammonia] = 0.00001;
        community.Allocate();
        var settings = world.WorldSettings;
        var config = new SimulationConfiguration(settings.AutoEvoConfiguration, world.Map, settings);
        CladeCensus.Publish(community, config);
        var limited = patch.CurrentSnapshot.AmmoniaLimited;
        AssertThat(limited.Count).IsEqual(0);
        AssertThat(config.Results.ResourceUse.AmmoniaLimited.Count).IsGreater(0);
        config.Results.ApplyResults(world, false);
        foreach (var (habitat, site) in community.Habitats)
        {
            var cell = site.Cells.Single();
            AssertThat(limited.Contains((player.ID, habitat.Name))).IsEqual(
                cell.Capacity > cell.Killed && cell.NitrogenLimit == cell.Capacity);
        }

        // A subsequent phosphate limit replaces the evidence even if the ammonia stock is unchanged.
        community.Supply[Compound.Phosphates] = 1e-12;
        community.Allocate();
        config = new SimulationConfiguration(settings.AutoEvoConfiguration, world.Map, settings);
        CladeCensus.Publish(community, config);
        AssertThat(limited.Count).IsGreater(0);
        config.Results.ApplyResults(world, false);
        AssertThat(limited.Count).IsEqual(0);
    }

    [TestCase]
    public void AppliedHabitatCensusSurvivesArchiveAndScalesToTheNextOpening()
    {
        var world = Vent();
        var patch = world.Map.CurrentPatch!;
        var player = world.PlayerSpecies;
        var result = Predict(world);
        AssertThat(patch.CurrentSnapshot.HabitatDensities.Count).IsEqual(0);
        result.ApplyResults(world, false);
        var previous = patch.CurrentSnapshot.HabitatDensities;
        AssertThat(previous.Count).IsEqual(4);
        var copy = (PatchSnapshot)patch.CurrentSnapshot.Clone();
        copy.HabitatDensities.Clear();
        AssertThat(previous.Count).IsEqual(4);

        using var data = new MemoryStream();
        var manager = new ThriveArchiveManager();
        using var writer = new SArchiveMemoryWriter(data, manager, false);
        manager.OnStartNewWrite(writer);
        writer.WriteObject(patch.CurrentSnapshot);
        manager.OnFinishWrite(writer);
        data.Position = 0;
        using var reader = new SArchiveMemoryReader(data, manager, false);
        manager.OnStartNewRead(reader);
        var loaded = reader.ReadObjectOrNull<PatchSnapshot>()!;
        manager.OnFinishRead(reader);
        foreach (var (key, value) in previous)
            AssertThat(loaded.HabitatDensities[key]).IsEqual(value);

        var site = Community(world);
        double opening = result.GetPopulationInPatch(player, patch) * 0.6;
        site.Add(player, player, opening);
        site.PrepareHabitats(world);
        foreach (var (habitat, local) in site.Habitats)
        {
            double density = previous[(player.ID, habitat.Name)];
            AssertThat(local.Cells.Single().Opening).IsEqualApprox(density * 0.6, 1e-9);
        }

        AssertThat(site.Habitats.Sum(h => h.Habitat.Area * h.Site.Cells.Single().Opening))
            .IsEqualApprox(opening, 1e-10);
    }

    [TestCase]
    public void RareAndCommonCladesSharePhosphorusRegardlessOfOpeningCounts()
    {
        var world = Vent();
        var community = Community(world);
        var common = (MicrobeSpecies)world.PlayerSpecies;
        var rare = world.NewMicrobeSpecies("Test", "rare");
        rare.ApplyMutation(common);
        rare.OnEdited();
        community.Add(common, common, 100);
        community.Add(rare, rare, 0.000001);
        var first = community.Cells[0];
        var second = community.Cells[1];
        community.Supply[Compound.Phosphates] = 10 * first.Phosphorus;
        community.Allocate();
        AssertThat(second.Capacity).IsGreater(0.0);
        AssertThat(Math.Abs(first.Capacity + second.Capacity - 10)).IsLess(1e-8);
        AssertThat(Math.Abs(first.Capacity / second.Capacity - first.Fitness / second.Fitness)).IsLess(1e-8);
    }

    [TestCase]
    public void IndependentEnergyRoutesSumBeforeTheSingleNutrientCeiling()
    {
        var world = Vent();
        var cell = (MicrobeSpecies)world.PlayerSpecies;
        var community = Community(world);
        community.Add(cell, cell, 1);
        var budget = community.Cells.Single();
        var route = budget.Routes.Single(r => r.Source == Compound.Hydrogen);

        // Isolate the allocation algebra from the expression search. Two identical enzymes
        // draw one hydrogen pool, alongside a separate sulfide route.
        budget.Routes.Add(route);
        budget.Routes.Add(new CladeBudget.Route(Compound.Hydrogensulfide, Compound.Hydrogensulfide, 0.001, 1));
        community.Supply[Compound.Hydrogen] = route.Need * 99;
        community.Supply[Compound.Hydrogensulfide] = 0.003;
        community.Supply[Compound.Phosphates] = 10 * budget.Phosphorus;
        community.Allocate();
        AssertThat(Math.Abs(budget.Primary - 102)).IsLess(1e-8);
        AssertThat(Math.Abs(budget.Capacity - 10)).IsLess(1e-8);

        // The chart needs 102 for the energy bar even though only ten cells' worth was funded.
        var settings = world.WorldSettings;
        var config = new SimulationConfiguration(settings.AutoEvoConfiguration, world.Map, settings)
        {
            CollectEnergyInformation = true,
            ReplacedSpecies = { [cell.Clone(true)] = cell },
        };
        var sample = HabitatResources.Partition(world, community.Patch).First() with { Area = 1 };
        community.Habitats.Add((sample, community));
        CladeCensus.Publish(community, config);
        var energy = config.Results.GetPatchEnergyResults(cell)[community.Patch];
        AssertThat(energy.Forecast!.Energy).IsEqualApprox(102.0, 1e-8);
        AssertThat(energy.Forecast.Phosphate).IsEqualApprox(10.0, 1e-8);
        AssertThat(energy.UnadjustedPopulation).IsEqualApprox(10.0, 1e-5);
        AssertThat(energy.FoodEnergy.Count).IsEqual(2);
    }

    [TestCase]
    public void GlucoseDilutesMembershipAndThreeRolesCanEachCountInFull()
    {
        var world = Vent();
        var cell = (MicrobeSpecies)world.PlayerSpecies;
        var niches = CladeRules.For(world)!.Niches;
        var diet = new Dictionary<Source, double>
        {
            [Source.Acetogenesis] = 30,
            [Source.DissolvedOrganics] = 30,
            [Source.ParticulateOrganics] = 30,
            [Source.Glucose] = 10,
        };

        var matches = niches.Where(n => n.Value.Criteria.Matches(cell, diet, diet.Values.Sum())).ToArray();
        AssertThat(matches.Length).IsEqual(3);
        AssertThat(matches.All(n => n.Key is "acetogen" or "dissolvedOrganicConsumer" or
            "particulateOrganicConsumer")).IsTrue();
        diet[Source.Glucose] += 0.001;
        AssertThat(niches.Any(n => n.Value.Criteria.Matches(cell, diet, diet.Values.Sum()))).IsFalse();
        AssertThat(niches.Any(n => n.Value.Criteria.Matches(cell, new Dictionary<Source, double>
            { [Source.Glucose] = 1 }, 1))).IsFalse();
    }

    [TestCase]
    public void CombinedSourcesAndIndependentRequirementsMustBothMatch()
    {
        var cell = (MicrobeSpecies)Vent().PlayerSpecies;
        var criteria = new EcologicalNiche.Conditions
        {
            EnergyShares =
            [
                new() { Sources = [Source.DissolvedOrganics, Source.ParticulateOrganics], Minimum = 0.3 },
                new() { Sources = [Source.Prey], Minimum = 0.3, Maximum = 0.6 },
            ],
            Forms = [cell.Morphology.Form],
            RequiredSystems = [cell.Organelles.First().Definition.InternalName],
        };
        var energy = new Dictionary<Source, double>
        {
            [Source.DissolvedOrganics] = 1,
            [Source.ParticulateOrganics] = 2,
            [Source.Prey] = 6,
            [Source.Other] = 1,
        };

        AssertThat(criteria.Valid()).IsTrue();
        AssertThat(criteria.Matches(cell, energy, 10)).IsTrue();
        energy[Source.Prey] = 7;
        energy[Source.Other] = 0;
        AssertThat(criteria.Matches(cell, energy, 10)).IsFalse();
        AssertThat(new EcologicalNiche.EnergyShare
            { Sources = [Source.Prey, Source.Prey], Minimum = 0.3 }.Valid()).IsFalse();
        AssertThat(new EcologicalNiche.EnergyShare { Sources = [Source.Prey], Minimum = 1.1 }.Valid()).IsFalse();
    }

    [TestCase]
    public void MinorOrganicUptakeDoesNotCreateASecondDivergencePoint()
    {
        var world = Vent();
        var parent = (MicrobeSpecies)world.PlayerSpecies;
        var community = Community(world);
        community.Add(parent, parent, 20);
        var donor = community.Cells.Single();
        var child = parent.Clone(true);
        child.Morphology = child.Morphology with { OrganicShare = 5 };
        child.OnEdited();
        var candidate = community.Evaluate(child, child);
        community.Allocate();
        AssertThat(CladeRules.Divergence(parent, child)).IsEqual(1);
        AssertThat(community.TrialSplit(donor, candidate)).IsFalse();
        AssertThat(candidate.Energy[Source.DissolvedOrganics]).IsGreater(0.0);
        AssertThat(candidate.Niches.SetEquals(["acetogen"])).IsTrue();
        AssertThat(donor.Opening).IsEqual(20.0);

        community.Supply[Compound.Hydrogen] = 0;
        community.Allocate();
        AssertThat(community.TrialSplit(donor, candidate)).IsTrue();
        AssertThat(candidate.Niches.SetEquals(["dissolvedOrganicConsumer"])).IsTrue();
        AssertThat(donor.Niches).IsEmpty();
        AssertThat(community.Cells.Count).IsEqual(1);
    }

    [TestCase]
    public void FormAndFlagellumSplitWhileSizeAndExpressionStayWithinClade()
    {
        var world = Vent();
        var ancestor = (MicrobeSpecies)world.PlayerSpecies;
        var child = ancestor.Clone(true);
        child.Morphology = child.Morphology with { VolumeChange = 5 };
        AssertThat(CladeRules.Divergence(ancestor, child)).IsEqual(0);
        child.Morphology = child.Morphology.ChangeForm(BacterialForm.Rod);
        var flagellum = new OrganelleTemplate(SimulationParameters.Instance.GetOrganelleType("flagellum"), default, 0);
        AssertThat(BacterialSystemLayout.FindSpace(child.Organelles, flagellum)).IsTrue();
        child.Organelles.Add(flagellum);
        var rules = CladeRules.For(world)!;
        AssertThat(CladeRules.Divergence(ancestor, child) >= rules.DivergenceThreshold).IsTrue();
        var niche = rules.Niches["acetogen"];
        AssertThat(niche.Target(1000)).IsGreater(niche.Target(10));
        AssertThat(niche.Target(0)).IsEqual(niche.Minimum);
    }

    [TestCase]
    public void FasterMinorVariantKeepsTheResidentIdentityAndThePlayerIsUntouched()
    {
        var world = Vent();
        var patch = world.Map.CurrentPatch!;
        var parent = world.NewMicrobeSpecies("Test", "parent");
        parent.ApplyMutation(world.PlayerSpecies);
        parent.ModifiableBehaviour.Activity = Constants.MAX_SPECIES_ACTIVITY;
        parent.OnEdited();
        patch.AddSpecies(parent, 25);
        var faster = parent.Clone(true);
        faster.ModifiableBehaviour.Activity = 0;
        faster.OnEdited();
        var results = new RunResults { Accounting = new PopulationAccounting() };
        results.AddPossibleMutation(faster, new(patch, 0), RunResults.NewSpeciesType.FillNiche, parent);
        var player = (MicrobeSpecies)world.PlayerSpecies;
        results.AddPossibleMutation(faster.Clone(true), new(patch, 0), RunResults.NewSpeciesType.FillNiche, player);
        Predict(world, results);
        AssertThat(results.GetPossibleSpeciesList()).IsEmpty();
        AssertThat(results.GetSpeciesResultForInternalUse(parent).MutatedProperties).IsSame(faster);
        AssertThat(results.GetSpeciesResultForInternalUse(player).MutatedProperties).IsNull();
        AssertThat(results.GetPopulationInPatch(parent, patch)).IsGreater(0.0);
        AssertThat(results.SpeciesHasResults(faster)).IsFalse();
    }

    [TestCase]
    public void AHotAdaptationCannotReplaceAColdWaterSpecialistAcrossItsRange()
    {
        var world = Vent();
        var patch = world.Map.CurrentPatch!;
        var resident = world.NewMicrobeSpecies("Test", "cold");
        resident.ApplyMutation(world.PlayerSpecies);
        resident.ModifiableTolerances.PreferredTemperature = 4;
        resident.ModifiableTolerances.TemperatureTolerance = 1;
        resident.OnEdited();
        patch.AddSpecies(resident, 25);
        var variant = resident.Clone(true);
        variant.ModifiableTolerances.PreferredTemperature = 98;
        variant.OnEdited();
        var community = Community(world);
        AssertThat(community.Evaluate(resident, variant).Fitness)
            .IsGreater(community.Evaluate(resident, resident).Fitness);

        var results = new RunResults();
        results.AddPossibleMutation(variant, new(patch, 0), RunResults.NewSpeciesType.FillNiche, resident);
        Predict(world, results);
        AssertThat(results.GetSpeciesResultForInternalUse(resident).MutatedProperties).IsNull();

        // The same improvement wins when the entire opening cohort lives at the smoker.
        patch.CurrentSnapshot.HabitatDensities[(resident.ID, "blackSmoker")] = 2500;
        results = new RunResults();
        results.AddPossibleMutation(variant, new(patch, 0), RunResults.NewSpeciesType.FillNiche, resident);
        Predict(world, results);
        AssertThat(results.GetSpeciesResultForInternalUse(resident).MutatedProperties).IsSame(variant);
    }

    [TestCase]
    public void DependentLightCannotSpendTheSameIronTwice()
    {
        var world = Vent();
        var patch = world.Map.CurrentPatch!;
        patch.Biome.ModifyLongTermCondition(Compound.Sunlight, new BiomeCompoundProperties { Ambient = 1 });
        var community = Community(world);
        var cell = (MicrobeSpecies)world.PlayerSpecies;
        community.Add(cell, cell, 1);
        var budget = community.Cells.Single();
        budget.Routes.Clear();
        budget.Routes.Add(new CladeBudget.Route(Compound.Sunlight, Compound.Iron, 0.001, 1));
        budget.Routes.Add(new CladeBudget.Route(Compound.Sunlight, Compound.Iron, 0.001, 1));
        community.Supply[Compound.Iron] = 0.003;
        community.Allocate();
        AssertThat(Math.Abs(budget.Primary - 3)).IsLess(1e-8);
        AssertThat(budget.Niches.SetEquals(["photoferrotroph"])).IsTrue();
        budget.Routes.Add(new CladeBudget.Route(Compound.Sunlight, Compound.Invalid, 0, 1));
        community.Supply[Compound.Iron] = 0;
        community.Allocate();
        AssertThat(budget.Primary).IsGreater(3.0);
        AssertThat(budget.Niches.SetEquals(["oxygenicPhototroph"])).IsTrue();
        budget.Routes.Clear();
        budget.Routes.Add(new CladeBudget.Route(Compound.Sunlight, Compound.Hydrogensulfide, 0.001, 1));
        community.Allocate();
        AssertThat(budget.Niches.SetEquals(["sulfidePhototroph"])).IsTrue();
    }

    [TestCase]
    public void FailedFounderRestoresDonorBeforeSelection()
    {
        var world = Vent();
        var patch = world.Map.CurrentPatch!;
        var parent = (MicrobeSpecies)world.PlayerSpecies;
        var community = Community(world);
        community.Add(parent, parent, 10);
        community.PrepareHabitats(world);
        var child = parent.Clone(true);
        child.Morphology = child.Morphology.ChangeForm(BacterialForm.Rod) with { OrganicShare = 5 };
        child.OnEdited();
        community.SelectFounder([new(child, new(patch, 0), RunResults.NewSpeciesType.FillNiche, parent)],
            new Random(11));
        AssertThat(community.Cells.Count).IsEqual(2);
        community.PrepareHabitats(world);
        community.Supply[Compound.Phosphates] = 0;
        community.Allocate();
        AssertThat(community.RejectUnsupportedFounder()).IsTrue();
        AssertThat(community.Cells.Single().Opening).IsEqual(10.0);
    }

    [TestCase]
    public void FounderMustQualifyAndKeepTheSameVacancyInOneHabitat()
    {
        var world = Vent();
        var patch = world.Map.CurrentPatch!;
        var parent = (MicrobeSpecies)world.PlayerSpecies;
        var original = CladeRules.For(world)!;
        var rules = new CladeRules
        {
            SecondsPerDay = original.SecondsPerDay,
            ReproductionATPPerUnit = original.ReproductionATPPerUnit,
            MinimumTolerance = original.MinimumTolerance,
            DivergenceThreshold = original.DivergenceThreshold,
        };
        rules.Niches.Add("acetogen", new EcologicalNiche
        {
            Minimum = 1,
            PerDecade = 1,
            Criteria = original.Niches["acetogen"].Criteria,
        });

        patch.CurrentSnapshot.HabitatDensities[(parent.ID, "blackSmoker")] = 100;
        patch.CurrentSnapshot.HabitatDensities[(parent.ID, null)] = 0.5;
        var site = new CladeCommunity(patch, new SimulationCache(world.WorldSettings), rules, world.AutoEvoGlobalCache);
        site.Add(parent, parent, 1.5);
        site.PrepareHabitats(world);
        foreach (var compound in HabitatResources.Compounds)
            site.Supply[compound] = 1;

        int hot = site.Habitats.FindIndex(h => h.Habitat.Name == "blackSmoker");
        int cold = site.Habitats.FindIndex(h => h.Habitat.Name == null);
        var child = parent.Clone(true);

        // Isolate vacancy selection from the cold penalty on a more expensive shape.
        child.ModifiableTolerances.PreferredTemperature = 51;
        child.ModifiableTolerances.TemperatureTolerance = 50;
        child.Morphology = child.Morphology.ChangeForm(BacterialForm.Rod) with { OrganicShare = 5 };
        child.OnEdited();
        var proposal = new RunResults.PossibleSpecies(child, new(patch, 0),
            RunResults.NewSpeciesType.FillNiche, parent);
        site.SelectFounder([proposal with { HabitatIndex = cold }], new Random(11));
        AssertThat(site.Cells.Count).IsEqual(1);
        site.SelectFounder([proposal with { HabitatIndex = hot }], new Random(11));
        AssertThat(site.Cells.Count).IsEqual(2);
        site.PrepareHabitats(world);
        site.Allocate();
        AssertThat(site.Habitats[cold].Site.Cells[1].Niches.Contains("acetogen")).IsTrue();
        var smoker = site.Habitats[hot].Site;
        smoker.Supply[Compound.Phosphates] = 0;
        smoker.Allocate();
        AssertThat(site.RejectUnsupportedFounder()).IsTrue();
        AssertThat(site.Cells.Single().Opening).IsEqual(1.5);
    }

    [TestCase]
    public void AbsentPhosphatePreventsLocalReproduction()
    {
        var world = Vent();
        var patch = world.Map.CurrentPatch!;
        MarineChemistry.SetStock(patch, Compound.Phosphates, 0);
        var results = Predict(world);
        AssertThat(results.GetPopulationInPatch(world.PlayerSpecies, patch)).IsEqual(0.0);
    }

    [TestCase]
    public void AttachmentAndCrawlingAffectTheGroundedBudgetOnly()
    {
        var world = Vent();
        var patch = world.Map.CurrentPatch!;
        var cache = new SimulationCache(world.WorldSettings);
        var water = (BiomeConditions)patch.Biome.Clone();
        water.PatchType = BiomeType.Epipelagic;
        var mobile = Design(3, 2);
        var hold = Design(3, 0);
        var sessile = Design(3, 0);
        sessile.ModifiableBehaviour.Activity = 0;
        var weak = Design(1, 2);
        var inactive = Design(0, 2);
        var open = cache.GetEnergyBalanceForSpecies(mobile, water);
        var active = cache.GetEnergyBalanceForSpecies(mobile, patch.Biome);
        var idle = cache.GetEnergyBalanceForSpecies(sessile, patch.Biome);
        AssertThat(cache.GetEnergyBalanceForSpecies(hold, patch.Biome).Osmoregulation).IsEqual(open.Osmoregulation);
        AssertThat(active.Osmoregulation).IsLess(cache.GetEnergyBalanceForSpecies(weak, patch.Biome).Osmoregulation);
        AssertThat(idle.Osmoregulation).IsLess(open.Osmoregulation);
        AssertThat(active.TotalMovement).IsLess(idle.TotalMovement);
        AssertThat(idle.TotalMovement).IsEqual(open.TotalMovement);
        AssertThat(cache.GetSpeedForSpecies(mobile, patch.Biome)).IsGreater(cache.GetSpeedForSpecies(mobile, water));
        AssertThat(cache.GetSpeedForSpecies(mobile, water)).IsEqual(cache.GetSpeedForSpecies(mobile));
        AssertThat(cache.GetEnergyBalanceForSpecies(inactive, patch.Biome).Osmoregulation)
            .IsEqual(open.Osmoregulation);
        AssertThat(cache.GetEnergyBalanceForSpecies(inactive, patch.Biome).TotalMovement)
            .IsEqual(open.TotalMovement);
        var community = Community(world);
        var crawling = community.Evaluate(mobile, mobile);
        var swimming = community.Evaluate(hold, hold);
        AssertThat(crawling.NetATP).IsGreater(swimming.NetATP);
        AssertThat(crawling.Cost).IsLess(swimming.Cost);

        MicrobeSpecies Design(int adhesion, int locomotion)
        {
            var cell = ((MicrobeSpecies)world.PlayerSpecies).Clone(true);
            var system = cell.Organelles.Single(o => o.Definition.HasPilusComponent);
            system.ModifiableUpgrades!.SetSlider(system.Definition.Sliders[PilusStrength.AdhesionId], adhesion);
            system.ModifiableUpgrades.SetSlider(system.Definition.Sliders[PilusStrength.LocomotionId], locomotion);
            cell.ModifiableBehaviour.Activity = 0.5f * Constants.MAX_SPECIES_ACTIVITY;
            cell.OnEdited();
            return cell;
        }
    }

    [TestCase]
    public void SurfaceUseFollowsObservedForagingAndMotorChoices()
    {
        var world = Vent();
        var vent = world.Map.CurrentPatch!.Biome;
        var shelf = (BiomeConditions)vent.Clone();
        shelf.PatchType = BiomeType.Seafloor;
        var cell = ((MicrobeSpecies)world.PlayerSpecies).Clone(true);
        var crawler = SurfaceActivity.Estimate(cell, shelf);
        var gaps = SurfaceActivity.Estimate(cell, vent);

        // Attachment is measured over living time. The propulsion mix excludes setup and stopped ticks.
        AssertThat(crawler.Attached).IsBetween(0.87f, 0.93f);
        AssertThat(crawler.Crawling).IsBetween(0.95f, 1.0f);
        AssertThat(gaps.Attached).IsLess(crawler.Attached);
        AssertThat(gaps.Crawling).IsLess(crawler.Crawling);
        AssertThat(gaps.Crawling).IsGreater(gaps.Attached);

        var faster = cell.Clone(true);
        var pili = faster.Organelles.Single(o => o.Definition.HasPilusComponent);
        pili.ModifiableUpgrades!.SetSlider(pili.Definition.Sliders[PilusStrength.LocomotionId], 5);
        faster.OnEdited();
        AssertThat(SurfaceActivity.Estimate(faster, vent).Attached).IsLess(gaps.Attached);
        AssertThat(SurfaceActivity.Estimate(faster, vent).Crawling).IsLess(gaps.Crawling);

        var resting = cell.Clone(true);
        resting.ModifiableBehaviour.Activity = 0;
        var sessile = SurfaceActivity.Estimate(resting, shelf);
        AssertThat(sessile.Attached).IsGreater(0.9f);
        AssertThat(sessile.Crawling).IsEqual(0.0f);

        var filament = cell.Clone(true);
        filament.Morphology = filament.Morphology.ChangeForm(BacterialForm.Filament);
        filament.OnEdited();
        var motor = new OrganelleTemplate(SimulationParameters.Instance.GetOrganelleType("flagellum"), default, 0);
        AssertThat(BacterialSystemLayout.FindSpace(cell.Organelles, motor)).IsTrue();
        cell.Organelles.Add(motor);
        cell.OnEdited();

        // Brief ATP recovery stops do not qualify as completed attachment.
        foreach (var swimmer in new[] { cell, filament })
        {
            var activity = SurfaceActivity.Estimate(swimmer, shelf);
            AssertThat(activity.DamageFactor).IsEqual(1.0f);
            AssertThat(activity.Crawling).IsEqual(0.0f);
        }
    }

    [TestCase]
    public void WallMutationsUseEditorPricesAndPreserveTheParent()
    {
        var world = Vent();
        var parent = (MicrobeSpecies)world.PlayerSpecies;
        var actions = Actions(world);
        var plan = CladeRules.For(world)!.Strategies.Exploration.Single(p => p.Type == Operation.AdjustWallThickness);
        AssertThat(actions.TryPlan(parent, plan, 4).HasValue).IsFalse();
        var thicker = actions.TryPlan(parent, plan, 5)!.Value;
        AssertThat(thicker.MP).IsEqual(0.0);
        var child = (MicrobeSpecies)thicker.Species;
        AssertThat(Thickness(child)).IsEqual(2);
        var thinner = actions.TryPlan(child, plan, 2)!.Value;
        AssertThat(thinner.MP).IsEqual(0.0);
        AssertThat(Thickness((MicrobeSpecies)thinner.Species)).IsEqual(1);
        AssertThat(Thickness(child)).IsEqual(2);
        AssertThat(Thickness(parent)).IsEqual(1);
        AssertThat(child.ArmorPoints).IsEqual(2);
        AssertThat(parent.ArmorPoints).IsEqual(1);
        AssertThat(MicrobeInternalCalculations.CalculateBaseHealth(child))
            .IsEqual(MicrobeInternalCalculations.CalculateBaseHealth(parent));

        static int Thickness(MicrobeSpecies cell)
        {
            var wall = cell.Organelles.Single(o => o.Definition.WallThicknessSlider != null);
            return wall.Definition.WallThicknessSlider!.Level(wall.Upgrades);
        }
    }

    [TestCase]
    public void CladeSearchCanChangeBothPilusLevelsAtEditorPrices()
    {
        var world = Vent();
        var parent = (MicrobeSpecies)world.PlayerSpecies;
        var actions = Actions(world);
        var plan = CladeRules.For(world)!.Strategies.Universal.Single(p => p.Type == Operation.AdjustPili);
        var variants = new HashSet<PilusStrength>();
        for (int i = 0; i < 40; ++i)
        {
            var result = actions.TryPlan(parent, plan, 5)!.Value;
            var child = (MicrobeSpecies)result.Species;
            var levels = PilusStrength.Best(child.Organelles.Organelles);
            variants.Add(levels);
            AssertThat(result.MP).IsEqual(levels.Adhesion + levels.Locomotion > 3 ? 0.0 : 3.0);
        }

        AssertThat(variants.SetEquals([new(0, 2), new(2, 2), new(1, 1), new(1, 3)])).IsTrue();
        AssertThat(PilusStrength.Best(parent.Organelles.Organelles) == new PilusStrength(1, 2)).IsTrue();
        AssertThat(actions.TryPlan(parent, plan, 1).HasValue).IsFalse();

        var bare = parent.Clone(true);
        var pili = bare.Organelles.Single(o => o.Definition.HasPilusComponent);
        bare.Organelles.Remove(pili);
        bare.OnEdited();
        double price = pili.Definition.MPCost + pili.Definition.Sliders[PilusStrength.AdhesionId].IncreaseCost;
        AssertThat(actions.TryPlan(bare, plan, price - 1).HasValue).IsFalse();
        var acquired = actions.TryPlan(bare, plan, price)!.Value;
        AssertThat(acquired.MP).IsEqual(0.0);
        var added = (MicrobeSpecies)acquired.Species;
        AssertThat(PilusStrength.Best(added.Organelles.Organelles) == new PilusStrength(1, 0)).IsTrue();
    }

    [TestCase]
    public void SingleProteinAndCompoundMutationsShareTheEditorBudget()
    {
        var world = Vent();
        var parent = (MicrobeSpecies)world.PlayerSpecies;
        var rules = CladeRules.For(world)!;
        var actions = Actions(world);
        var increase = rules.Niches["acetogen"].Strategies.Single(p => p.Type == Operation.IncreaseExpression);
        var improve = rules.Niches["acetogen"].Strategies.Single(p => p.Type == Operation.ImproveEfficiency);
        var plan = new MutationPlan { Type = Operation.Sequence, Steps = [increase, improve] };
        var system = parent.Organelles.Single(o => o.Definition.InternalName == "acetogenesis");
        double first = system.Definition.Sliders["expression"].IncreaseCost;
        double second = system.Definition.Sliders["energyEfficiency"].IncreaseCost;
        AssertThat(actions.TryPlan(parent, increase, first)!.Value.MP).IsEqual(0.0);
        AssertThat(actions.TryPlan(parent, plan, first + second - 0.01).HasValue).IsFalse();
        var result = actions.TryPlan(parent, plan, first + second)!.Value;
        AssertThat(result.MP).IsEqual(0.0);
        var child = (MicrobeSpecies)result.Species;
        var changed = child.Organelles.Single(o => o.Definition == system.Definition);
        AssertThat(changed.Upgrades!.SliderLevels!.Count).IsEqual(2);
        AssertThat(CladeRules.Divergence(parent, child)).IsEqual(0);
        AssertThat(system.Upgrades).IsNull();
    }

    [TestCase]
    public void ForagingRequiresTransportButMaySkipAnUnavailableOptionalStep()
    {
        var world = Vent();
        var parent = (MicrobeSpecies)world.PlayerSpecies;
        var actions = Actions(world);
        var digest = new MutationPlan { Type = Operation.IncreaseHydrolases };
        AssertThat(actions.TryPlan(parent, digest, 100).HasValue).IsFalse();
        var plan = new MutationPlan
        {
            Type = Operation.Sequence,
            Steps =
            [
                new() { Type = Operation.IncreaseOrganicTransport },
                digest,
                new() { Type = Operation.AcquireSystem, System = "acetogenesis", Optional = true },
            ],
        };
        var child = (MicrobeSpecies)actions.TryPlan(parent, plan, 100)!.Value.Species;
        AssertThat(child.Morphology.OrganicShare).IsEqual(5);
        AssertThat(child.Morphology.HydrolaseShare).IsEqual(5);
        AssertThat(child.PlayerSpecies).IsFalse();
        AssertThat(parent.Morphology.OrganicShare).IsEqual(0);
        AssertThat(parent.Morphology.HydrolaseShare).IsEqual(0);
    }

    [TestCase]
    public void AcquisitionRequiresDiscoveryOrAnOpeningDonor()
    {
        var world = Vent();
        var player = (MicrobeSpecies)world.PlayerSpecies;
        var wild = world.NewMicrobeSpecies("Test", "recipient");
        wild.ApplyMutation(player);
        wild.OnEdited();
        world.Map.CurrentPatch!.AddSpecies(wild, 2);
        var plan = new MutationPlan { Type = Operation.AcquireSystem, System = "hydrogenase" };
        var before = Actions(world);
        AssertThat(before.TryPlan(wild, plan, 100).HasValue).IsFalse();
        var protein = SimulationParameters.Instance.GetOrganelleType("hydrogenase");
        var addition = new OrganelleTemplate(protein, default, 0) { VisualOrigin = 101 };
        AssertThat(BacterialSystemLayout.FindSpace(player.Organelles, addition)).IsTrue();
        player.Organelles.Add(addition);
        player.OnEdited();
        AssertThat(before.TryPlan(wild, plan, 100).HasValue).IsFalse();
        var after = Actions(world);
        AssertThat(after.TryPlan(wild, plan, protein.MPCost - 1).HasValue).IsFalse();
        var recipient = (MicrobeSpecies)after.TryPlan(wild, plan, protein.MPCost)!.Value.Species;
        AssertThat(recipient.Organelles.Last().VisualOrigin).IsEqual(addition.VisualOrigin);
        AssertThat(recipient.Organelles.Last().Upgrades).IsNull();
    }

    [TestCase]
    public void InvalidStrategiesAreRejectedBeforeSearch()
    {
        AssertThat(MutationPlan.Valid([new() { Type = Operation.Sequence }])).IsFalse();
        AssertThat(MutationPlan.Valid([new() { Type = Operation.IncreaseExpression, Weight = -1 }])).IsFalse();
        AssertThat(MutationPlan.Valid([new() { Type = Operation.AcquireSystem, System = "unknown" }])).IsFalse();
        AssertThat(MutationPlan.Valid([new() { Type = Operation.AdjustTolerance, Optional = true }])).IsFalse();
    }

    [TestCase]
    public void CladeSearchIsBoundedAndNeverRunsInAPrediction()
    {
        var world = Vent();
        var settings = CladeRules.For(world)!.Strategies;
        AssertThat(Predict(world).Accounting!.MutationProfiles).IsEmpty();
        var run = EvolutionLab.Advance(world, 17, dynamics: "clade");
        var profile = run.Results!.Accounting!.MutationProfiles.Single();
        AssertThat(profile.Attempts).IsBetween(1, Math.Min(settings.MaxAttemptsPerPatch, settings.AttemptsPerClade));
        AssertThat(profile.CompositeAttempts).IsGreater(0);
        AssertThat(profile.Generated).IsGreater(0);
        AssertThat(profile.Habitats.Count(h => h.Attempts > 0)).IsEqual(4);
        AssertThat(profile.Habitats.Sum(h => h.Attempts)).IsEqual(profile.Attempts);
        AssertThat(profile.Habitats.Sum(h => h.Shortlisted)).IsEqual(profile.Shortlisted);

        // A player-only patch may generate only in-place improvements, all ineligible.
        AssertThat(profile.Shortlisted).IsBetween(0, Math.Min(profile.Generated, settings.ShortlistSize));
        AssertThat(profile.StrengthEvaluations).IsEqual(0L);
    }

    [TestCase]
    public void ExpansionCanTargetAnUnoccupiedRoleOnlyWhenItsResourceIsPresent()
    {
        var world = Vent();
        var patch = world.Map.CurrentPatch!;
        var original = CladeRules.For(world)!;
        var rules = new CladeRules
        {
            SecondsPerDay = original.SecondsPerDay,
            ReproductionATPPerUnit = original.ReproductionATPPerUnit,
            MinimumTolerance = original.MinimumTolerance,
            Strategies = new EvolutionaryStrategies
            {
                ExpansionWeight = 1,
                AttemptsPerClade = 4,
                MaxAttemptsPerPatch = 4,
                ShortlistSize = 1,
            },
        };
        rules.Niches.Add("scavenger", new EcologicalNiche
        {
            Minimum = 1,
            Criteria = original.Niches["dissolvedOrganicConsumer"].Criteria,
            Strategies = [new() { Type = Operation.IncreaseOrganicTransport }],
        });
        var proposal = Search().GetPossibleSpeciesList().Single();
        AssertThat(proposal.ParentSpecies).IsSame(world.PlayerSpecies);
        AssertThat(((MicrobeSpecies)proposal.Species).Morphology.OrganicShare).IsEqual(5);
        patch.CurrentSnapshot.OrganicMatter = new OrganicReservoir.Stock(0, 0);
        AssertThat(Search().GetPossibleSpeciesList()).IsEmpty();

        RunResults Search()
        {
            var site = Community(world);
            site.Add(world.PlayerSpecies, world.PlayerSpecies, 25);
            site.PrepareHabitats(world);
            site.Allocate();
            var settings = world.WorldSettings;
            var config = new SimulationConfiguration(settings.AutoEvoConfiguration, world.Map, settings);
            new CladeMutationSearch(world.AutoEvoGlobalCache, false).Generate(site, rules, config);
            return config.Results;
        }
    }

    [TestCase]
    public void MutationSearchUsesOnlyOccupiedSamplesWithTheRequiredEnergySource()
    {
        var world = Vent();
        var patch = world.Map.CurrentPatch!;
        var player = world.PlayerSpecies;
        var original = CladeRules.For(world)!;
        var rules = new CladeRules
        {
            SecondsPerDay = original.SecondsPerDay,
            ReproductionATPPerUnit = original.ReproductionATPPerUnit,
            MinimumTolerance = original.MinimumTolerance,
            Strategies = new EvolutionaryStrategies
            {
                ExpansionWeight = 1,
                AttemptsPerClade = 4,
                MaxAttemptsPerPatch = 4,
                ShortlistSize = 4,
            },
        };

        // The proposal itself is always affordable. Only thermal water offers the opportunity.
        rules.Niches.Add("thermal", new EcologicalNiche
        {
            Minimum = 1,
            Criteria = original.Niches["thermotroph"].Criteria,
            Strategies = [new() { Type = Operation.IncreaseOrganicTransport }],
        });
        AssertThat(Search().SetEquals(["blackSmoker", "alkalineVent"])).IsTrue();
        patch.CurrentSnapshot.HabitatDensities[(player.ID, "diffuseVent")] = 100;
        AssertThat(Search().Count).IsEqual(0);
        patch.CurrentSnapshot.HabitatDensities[(player.ID, "alkalineVent")] = 100;
        AssertThat(Search().SetEquals(["alkalineVent"])).IsTrue();

        HashSet<string?> Search()
        {
            var site = Community(world);
            site.Add(player, player, 10);
            site.PrepareHabitats(world);
            site.Allocate();
            var settings = world.WorldSettings;
            var config = new SimulationConfiguration(settings.AutoEvoConfiguration, world.Map, settings);
            new CladeMutationSearch(world.AutoEvoGlobalCache, false).Generate(site, rules, config);
            return config.Results.GetPossibleSpeciesList().Select(p => site.Habitats[p.HabitatIndex!.Value]
                .Habitat.Name).ToHashSet();
        }
    }

    [TestCase]
    public void DeficitGoalMeasuresRealEnergyWithoutEditingTheStarter()
    {
        var settings = new WorldGenerationSettings
        {
            Seed = 101,
            PreferSunlitWater = true,
            Origin = WorldGenerationSettings.LifeOrigin.Panspermia,
        };
        var world = GameProperties.StartNewMicrobeGame(settings).GameWorld;
        var patch = world.Map.CurrentPatch!;
        patch.Biome.ModifyLongTermCondition(Compound.Glucose, default);
        var community = Community(world);
        var parent = (MicrobeSpecies)world.PlayerSpecies;
        community.Add(parent, parent, 25);
        var resident = community.Cells.Single();
        AssertThat(resident.NetATP).IsLess(0.0);
        var profile = new PopulationAccounting.MutationProfile(patch.ID, 1);
        var result = Actions(world).RestoreEnergy(resident, community, CladeRules.For(world)!, 100, profile);
        AssertThat(result.HasValue).IsTrue();
        var trial = community.Evaluate(parent, result!.Value.Species);
        AssertThat(trial.Fitness).IsGreater(0.0);
        AssertThat(trial.NetATP).IsGreater(0.0);
        AssertThat(profile.RepairEvaluations).IsGreater(1);
        AssertThat(profile.Repairs).IsEqual(1);
        AssertThat(parent.Morphology.OrganicShare).IsEqual(0);
        AssertThat(resident.Opening).IsEqual(25.0);
    }

    private static CladeMutations Actions(GameWorld world)
    {
        return new CladeMutations(world.Map.CurrentPatch!, new SimulationCache(world.WorldSettings),
            world.AutoEvoGlobalCache, new Random(17), 17, true);
    }

    private static GameWorld Vent()
    {
        var world = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 }).GameWorld;
        var patch = world.Map.CurrentPatch!;
        patch.Biome.ModifyLongTermCondition(Compound.Glucose, default);
        return world;
    }

    private static CladeCommunity Community(GameWorld world)
    {
        var patch = world.Map.CurrentPatch!;
        var cache = new SimulationCache(world.WorldSettings);
        var community = new CladeCommunity(patch, cache, CladeRules.For(world)!, world.AutoEvoGlobalCache);
        Compound[] compounds =
        [
            Compound.Ammonia, Compound.Phosphates, Compound.Hydrogen, Compound.Hydrogensulfide, Compound.Iron,
        ];
        foreach (var compound in compounds)
        {
            community.Supply.Add(compound, 1);
        }

        return community;
    }

    private static RunResults Predict(GameWorld world, RunResults? results = null)
    {
        results ??= new RunResults { Accounting = new PopulationAccounting() };
        var settings = world.WorldSettings;
        new CalculatePopulation(settings.AutoEvoConfiguration, settings, world.Map, null, true)
            { CladeWorld = world }.RunStep(results);
        results.ResourceUse.ResolveDensities(world, results);
        return results;
    }
}
