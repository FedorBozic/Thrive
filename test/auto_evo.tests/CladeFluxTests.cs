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
                    var expected = ResourceSupply.Read(pressure, patch, cache);
                    if (expected.Organic != null)
                    {
                        // Clades keep the same stock and accessibility, pricing it only after allocation.
                        expected = expected with { Available = 0 };
                    }

                    AssertThat(source.Supply == expected).IsTrue();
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
        AssertThat(support.Maintenance.Base.Total).IsEqualApprox(1.25f, 0.0001f);
        AssertThat(support.Maintenance.Attachment).IsLess(0.0f);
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
        AssertThat(unfed.Forecast.Maintenance.Total).IsGreater(0.0f);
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
    public void CladeMutationsTuneOneNutrientPerStepWithinTheEditorLimits()
    {
        var world = Vent();
        var parent = world.NewMicrobeSpecies("Test", "specialist");
        parent.ApplyMutation(world.PlayerSpecies);
        var shape = parent.Morphology with { AmmoniaCapture = 3, PhosphateCapture = 0 };
        parent.Morphology = shape;
        parent.OnEdited();

        var mutation = new GeneralAvoidPredationSelectionPressure.ChangeBacterialDimensions(allowCapture: true);
        var variants = mutation.MutationsOf(parent, 5, true, new Random(101), world.Map.CurrentPatch!.Biome,
            new SimulationCache(world.WorldSettings))!;
        var settings = variants.Select(v => ((MicrobeSpecies)v.Species).Morphology)
            .Where(s => s.AmmoniaCapture != shape.AmmoniaCapture || s.PhosphateCapture != shape.PhosphateCapture)
            .ToList();
        AssertThat(settings.Count).IsEqual(2);
        AssertThat(settings.Contains(shape with { AmmoniaCapture = 2 })).IsTrue();
        AssertThat(settings.Contains(shape with { PhosphateCapture = 1 })).IsTrue();
    }

    [TestCase]
    public void CaptureSitesCompeteWithOrganicAndOtherMembraneSystems()
    {
        var pump = SimulationParameters.Instance.GetOrganelleType("rusticyanin");
        var systems = new[] { new OrganelleTemplate(pump, default, 0), new OrganelleTemplate(pump, default, 0) };
        var shape = new MorphologySettings { OrganicShare = 10 };
        var baseline = BacterialPhysiology.Calculate(systems, shape);
        var upgraded = BacterialPhysiology.Calculate(systems, shape with { AmmoniaCapture = 3, PhosphateCapture = 3 });
        AssertThat(baseline.MembraneLoad).IsEqualApprox(0.92f, 0.00001f);
        AssertThat(upgraded.MembraneLoad).IsEqualApprox(1.12f, 0.00001f);
        AssertThat(upgraded.UptakeFactor).IsEqualApprox(1 / 1.12f, 0.00001f);
        AssertThat(upgraded.ProteinLoad).IsEqual(baseline.ProteinLoad);
        AssertThat(upgraded.MetabolismFactor).IsEqualApprox(baseline.MetabolismFactor / 1.12f, 0.00001f);
    }

    [TestCase]
    public void ExtraCaptureReducesNutrientWaitMainlyInDiluteWater()
    {
        var world = Vent();
        var patch = world.Map.CurrentPatch!;
        var parent = (MicrobeSpecies)world.PlayerSpecies;
        var upgraded = parent.Clone(true);
        upgraded.Morphology = upgraded.Morphology with { AmmoniaCapture = 3, PhosphateCapture = 3 };
        upgraded.OnEdited();

        foreach (double scale in new[] { 0.05, 50.0 })
        {
            MarineChemistry.SetStock(patch, Compound.Ammonia, 8 * scale / MarineChemistry.MicromolarPerUnit);
            MarineChemistry.SetStock(patch, Compound.Phosphates, 0.08 * scale / MarineChemistry.MicromolarPerUnit);
            var community = Community(world);
            var slow = community.Evaluate(parent, parent);
            var fast = community.Evaluate(parent, upgraded);
            AssertThat(slow.NetATP).IsEqual(fast.NetATP);
            AssertThat(slow.Nitrogen).IsEqual(fast.Nitrogen);
            AssertThat(slow.Phosphorus).IsEqual(fast.Phosphorus);
            AssertThat(slow.Fitness).IsGreater(0.0);
            AssertThat(fast.Fitness).IsGreater(0.0);
            if (scale < 1)
            {
                AssertThat(fast.Fitness).IsGreater(1.2 * slow.Fitness);
            }
            else
            {
                AssertThat(fast.Fitness / slow.Fitness).IsBetween(1.0, 1.005);
            }
        }

        // With the same membrane investment, target the scarcer nutrient.
        MarineChemistry.SetStock(patch, Compound.Ammonia, 400 / MarineChemistry.MicromolarPerUnit);
        MarineChemistry.SetStock(patch, Compound.Phosphates, 0.004 / MarineChemistry.MicromolarPerUnit);
        var phosphate = parent.Clone(true);
        phosphate.Morphology = phosphate.Morphology with { PhosphateCapture = 3 };
        phosphate.OnEdited();
        var ammonia = parent.Clone(true);
        ammonia.Morphology = ammonia.Morphology with { AmmoniaCapture = 3 };
        ammonia.OnEdited();
        var habitat = Community(world);
        AssertThat(habitat.Evaluate(parent, phosphate).Fitness).IsGreater(habitat.Evaluate(parent, ammonia).Fitness);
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
        AssertThat(budget.Exposure.HasValue).IsTrue();
        AssertThat(route.InputRate).IsGreater(0.0);
        AssertThat(route.Donor).IsEqual(Compound.Hydrogen);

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
    public void PopulationSupportPricesOrganicTransportOnceByBiomass()
    {
        var world = Vent();
        var cell = ((MicrobeSpecies)world.PlayerSpecies).Clone(true);
        cell.Morphology = cell.Morphology with { OrganicShare = 10, VolumeChange = 100 };
        cell.ModifiableBehaviour.Activity = 0;
        cell.OnEdited();
        var cache = new SimulationCache(world.WorldSettings);
        var biome = world.Map.CurrentPatch!.Biome;
        var balance = cache.GetEnergyBalanceForSpecies(cell, biome);
        AssertThat(balance.Maintenance.OrganicTransport).IsEqualApprox(0.2f, 0.00001f);
        float mass = cell.BiomassPerCell;
        float cellular = (balance.TotalConsumptionStationary - 0.2f) * (1 + 0.15f * (mass - 1));
        float expected = Math.Max(cellular, 0.96f * mass) + 0.1f * mass + 0.12f * 0.96f * mass;
        AssertThat(PopulationDynamics.CalculateIndividualCost(cell, biome, cache)).IsEqualApprox(expected, 0.00001f);
    }

    [TestCase]
    public void ExoenzymesScaleDigestionSeparatelyBeforeTransportSaturates()
    {
        var world = Vent();
        var patch = world.Map.CurrentPatch!;
        patch.CurrentSnapshot.OrganicMatter = new OrganicReservoir.Stock(60, 160);
        var cache = new SimulationCache(world.WorldSettings);
        var soluble = Rates(5, 0);
        var digesting = Rates(5, 5);
        var faster = Rates(5, 10);
        AssertThat(soluble.Dissolved).IsGreater(0.0);
        AssertThat(soluble.Particles).IsEqual(0.0);
        AssertThat(digesting.Dissolved).IsEqual(soluble.Dissolved);
        AssertThat(digesting.Particles).IsGreater(0.0);
        AssertThat(faster.Particles / digesting.Particles).IsEqualApprox(4.0 / 3, 1e-8);
        AssertThat(Rates(10, 0).Dissolved / soluble.Dissolved).IsEqualApprox(4.0 / 3, 1e-8);

        (double Dissolved, double Particles) Rates(int uptake, int digestion)
        {
            var cell = ((MicrobeSpecies)world.PlayerSpecies).Clone(true);
            cell.Morphology = cell.Morphology with { OrganicShare = uptake, HydrolaseShare = digestion };
            cell.OnEdited();
            return DissolvedOrganicPressure.ImportRates(cell, patch, cache, 0, true);
        }
    }

    [TestCase]
    public void ImportedCarbonSharesOneProcessingLimitAndPreservesSeparateStocks()
    {
        var world = Vent();
        var patch = world.Map.CurrentPatch!;
        patch.Biome.ModifyLongTermCondition(Compound.Glucose,
            new BiomeCompoundProperties { Amount = 100, Density = 1 });
        var opening = new OrganicReservoir.Stock(1000, 1000);
        patch.CurrentSnapshot.OrganicMatter = opening;
        var cell = ((MicrobeSpecies)world.PlayerSpecies).Clone(true);
        cell.Morphology = cell.Morphology with { OrganicShare = 10, HydrolaseShare = 5 };
        cell.OnEdited();
        var community = Community(world);
        community.Add(cell, cell, 10);
        community.Allocate();
        var budget = community.Cells.Single();
        var imports = community.Awards.Where(a => a.ImportedCarbon).ToArray();
        AssertThat(imports.Length).IsEqual(3);
        AssertThat(imports.All(a => a.Density > 0)).IsTrue();
        double total = imports.Sum(a => a.Density);
        AssertThat(budget.ImportedLoad).IsGreater(budget.Opening);
        AssertThat(imports.Sum(a => a.CarbonLoad)).IsEqualApprox(budget.Opening, 1e-8);
        foreach (var award in imports.Where(a => a.Supply.Organic != null))
        {
            double captured = award.Supply.Organic is ParticulateOrganicPressure ?
                ParticulateOrganicPressure.PrivateFraction : 1;
            AssertThat(award.Need * captured * DissolvedOrganics.GlucosePerUnit)
                .IsEqualApprox(budget.GlucosePerDay, 1e-10);
            AssertThat(award.Need * award.Density).IsLess(award.Supply.MaxWithdrawal);
        }

        // A design trial is not a second settlement of either carbon pool.
        community.Allocate();
        AssertThat(community.Awards.Where(a => a.ImportedCarbon).Sum(a => a.Density)).IsEqualApprox(total, 1e-8);
        AssertThat(patch.CurrentSnapshot.OrganicMatter == opening).IsTrue();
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
        AssertThat(candidate.Maintenance.OrganicTransport).IsEqualApprox(0.05f, 0.00001f);
        AssertThat(candidate.Maintenance.Total - donor.Maintenance.Total).IsEqualApprox(0.05f, 0.00001f);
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
    public void PermeabilityMutationsPayForOneStepAndPreserveTheParent()
    {
        var world = Vent();
        var parent = (MicrobeSpecies)world.PlayerSpecies;
        var biome = world.Map.CurrentPatch!.Biome;
        var cache = new SimulationCache(world.WorldSettings);
        var actions = Actions(world);
        var strategies = CladeRules.For(world)!.Strategies;
        var plan = strategies.Exploration.Single(p => p.Type == Operation.AdjustPermeability);
        AssertThat(strategies.ATPRepairs.Any(p => p.Type == plan.Type)).IsTrue();
        AssertThat(actions.TryPlan(parent, plan, 4).HasValue).IsFalse();
        var mutation = actions.TryPlan(parent, plan, 5)!.Value;
        AssertThat(mutation.MP).IsEqual(0.0);
        var child = (MicrobeSpecies)mutation.Species;
        AssertThat(parent.Morphology.Composition == MembraneComposition.Standard).IsTrue();
        var reinforced = parent.Morphology with { Composition = MembraneComposition.Reinforced };
        AssertThat(child.Morphology == reinforced).IsTrue();
        AssertThat(CladeRules.Divergence(parent, child)).IsEqual(0);
        var options = new MetabolicStabilityPressure.AdjustPermeability()
            .MutationsOf(child, 5, true, new Random(1), biome, cache)!;
        AssertThat(options.Count).IsEqual(2);
        var tight = options.Select(o => (MicrobeSpecies)o.Species)
            .Single(c => c.Morphology.Composition == MembraneComposition.HighlyReinforced);
        var back = (MicrobeSpecies)actions.TryPlan(tight, plan, 5)!.Value.Species;
        AssertThat(back.Morphology == child.Morphology).IsTrue();
        AssertThat(tight.Clone(true).Morphology == tight.Morphology).IsTrue();
        AssertThat(tight.MembraneType == parent.MembraneType).IsTrue();
        AssertThat(tight.MembraneRigidity).IsEqual(parent.MembraneRigidity);
        AssertThat(cache.GetEnergyBalanceForSpecies(parent, biome).Maintenance.Base.Total)
            .IsEqualApprox(1.25f, 0.00001f);
        AssertThat(cache.GetEnergyBalanceForSpecies(child, biome).Maintenance.Base.Total)
            .IsEqualApprox(1.255f, 0.00001f);
        AssertThat(cache.GetEnergyBalanceForSpecies(tight, biome).Maintenance.Base.Total)
            .IsEqualApprox(1.265f, 0.00001f);
    }

    [TestCase]
    public void LocalPhSelectsAnAffordablePreferenceAndReducesOnlyLeakage()
    {
        var world = Vent();
        var patch = world.Map.CurrentPatch!;
        var parent = (MicrobeSpecies)world.PlayerSpecies;
        var site = HabitatResources.Partition(world, patch).Single(h => h.Name == "alkalineVent").CreateView(patch);
        var cache = new SimulationCache(world.WorldSettings);
        var actions = new CladeMutations(site, cache, world.AutoEvoGlobalCache, new Random(17), 17, true);
        var strategies = CladeRules.For(world)!.Strategies;
        var plan = strategies.Universal.Single(p => p.Type == Operation.AdjustPhPreference);
        AssertThat(strategies.ATPRepairs.Any(p => p.Type == plan.Type)).IsTrue();
        AssertThat(actions.TryPlan(parent, plan, 0).HasValue).IsFalse();
        var partial = (MicrobeSpecies)actions.TryPlan(parent, plan, 5)!.Value.Species;
        AssertThat(partial.Tolerances.PreferredPh).IsEqual(6.0f);
        var mutation = actions.TryPlan(parent, plan, 30)!.Value;
        AssertThat(mutation.MP).IsEqual(0.0);
        var adapted = (MicrobeSpecies)mutation.Species;
        AssertThat(parent.Tolerances.PreferredPh).IsEqual(5.5f);
        AssertThat(adapted.Tolerances.PreferredPh).IsEqual(8.5f);
        AssertThat(actions.TryPlan(adapted, plan, 30).HasValue).IsFalse();

        var stressed = cache.GetEnergyBalanceForSpecies(parent, site.Biome).Maintenance;
        var local = cache.GetEnergyBalanceForSpecies(adapted, site.Biome).Maintenance;
        AssertThat(stressed.Base == local.Base).IsTrue();
        AssertThat(local.Base.Total).IsEqualApprox(1.25f, 0.00001f);
        AssertThat(stressed.PhStress).IsEqualApprox(0.30f, 0.00001f);
        AssertThat(local.PhStress).IsEqual(0.0f);
        AssertThat(cache.GetEnergyBalanceForSpecies(parent, patch.Biome).Maintenance.PhStress).IsEqual(0.0f);
        AssertThat(cache.GetEnergyBalanceForSpecies(adapted, patch.Biome).Maintenance.PhStress)
            .IsEqualApprox(0.30f, 0.00001f);
    }

    [TestCase]
    public void LocalTemperatureChangesLeakageWithoutChargingTheWholeCell()
    {
        var world = Vent();
        var patch = world.Map.CurrentPatch!;
        var parent = (MicrobeSpecies)world.PlayerSpecies;
        var alkaline = HabitatResources.Partition(world, patch).Single(h => h.Name == "alkalineVent")
            .CreateView(patch);
        var cache = new SimulationCache(world.WorldSettings);
        var cold = cache.GetEnergyBalanceForSpecies(parent, alkaline.Biome).Maintenance;
        AssertThat(cold.PhStress).IsEqualApprox(0.3f, 0.00001f);
        AssertThat(cold.TemperatureStress).IsEqualApprox(0.15f, 0.00001f);
        AssertThat(cold.Environment).IsEqualApprox(0, 0.00001f);

        var adapted = parent.Clone(true);
        adapted.ModifiableTolerances.PreferredTemperature = 65;
        adapted.OnEdited();
        var local = cache.GetEnergyBalanceForSpecies(adapted, alkaline.Biome).Maintenance;
        AssertThat(local.Base == cold.Base).IsTrue();
        AssertThat(local.PhStress).IsEqual(cold.PhStress);
        AssertThat(local.TemperatureStress).IsEqual(0.0f);
        var hot = cache.GetEnergyBalanceForSpecies(adapted, patch.Biome).Maintenance;
        AssertThat(hot.PhStress).IsEqual(0.0f);
        AssertThat(hot.TemperatureStress).IsEqualApprox(0.15f, 0.00001f);
        AssertThat(hot.Environment).IsEqualApprox(0, 0.00001f);
        AssertThat(cache.GetEnergyBalanceForSpecies(parent, patch.Biome).Maintenance.TemperatureStress).IsEqual(0.0f);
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
    public void ForagingPlansRequireHardwareAndPayForTuningWithoutChangingTheParent()
    {
        var world = Vent();
        var player = (MicrobeSpecies)world.PlayerSpecies;
        var plans = CladeRules.For(world)!.Strategies.Universal;
        var increase = plans.Single(p => p.AmmoniaCaptureStep == 1);
        var decrease = plans.Single(p => p.AmmoniaCaptureStep == -1);
        var drift = plans.Single(p => p.Strategy == ForagingStrategy.Drift);
        var follow = plans.Single(p => p.Steps.Any(s => s.Strategy == ForagingStrategy.FollowSignal));
        var actions = Actions(world);
        AssertThat(actions.TryPlan(player, follow, 100).HasValue).IsFalse();
        AssertThat(actions.TryPlan(player, decrease, 5).HasValue).IsFalse();
        AssertThat(actions.TryPlan(player, increase, 4).HasValue).IsFalse();
        var result = actions.TryPlan(player, increase, 5)!.Value;
        var child = (MicrobeSpecies)result.Species;
        AssertThat(result.MP).IsEqual(0.0);
        AssertThat(child.Foraging == player.Foraging).IsTrue();
        AssertThat(child.Behaviour.Activity).IsEqual(player.Behaviour.Activity);
        AssertThat(child.Morphology.AmmoniaCapture).IsEqual(1);
        AssertThat(child.Morphology.PhosphateCapture).IsEqual(0);
        var reverted = (MicrobeSpecies)actions.TryPlan(child, decrease, 5)!.Value.Species;
        AssertThat(reverted.Morphology == player.Morphology).IsTrue();
        AssertThat(player.Foraging == ForagingStrategy.Generalist).IsTrue();
        AssertThat(player.Morphology.AmmoniaCapture).IsEqual(0);
        AssertThat(player.Morphology.PhosphateCapture).IsEqual(0);
        AssertThat(CladeRules.Divergence(player, child)).IsEqual(0);

        // A locally available donor still charges the recipient for both systems.
        child = (MicrobeSpecies)actions.TryPlan(child, drift, 0)!.Value.Species;
        AssertThat(child.Morphology.AmmoniaCapture).IsEqual(1);
        var recipient = world.NewMicrobeSpecies("Test", "swimmer");
        child.UpdateInitialCompounds();
        recipient.ApplyMutation(child);
        recipient.ModifiableBehaviour.Activity = 0;
        recipient.OnEdited();
        world.Map.CurrentPatch!.AddSpecies(recipient, 10);
        foreach (string name in new[] { "flagellum", "chemoreceptor" })
        {
            var system = new OrganelleTemplate(SimulationParameters.Instance.GetOrganelleType(name), default, 0);
            AssertThat(BacterialSystemLayout.FindSpace(player.Organelles, system)).IsTrue();
            player.Organelles.Add(system);
        }

        player.OnEdited();
        actions = Actions(world);
        AssertThat(actions.TryPlan(recipient, follow, 99).HasValue).IsFalse();
        var equipped = actions.TryPlan(recipient, follow, 100)!.Value;
        AssertThat(equipped.MP).IsEqual(0.0);
        var swimmer = (MicrobeSpecies)equipped.Species;
        AssertThat(swimmer.Clone(true).Foraging == ForagingStrategy.FollowSignal).IsTrue();
        AssertThat(swimmer.Behaviour.Activity).IsEqual(Constants.SESSILE_ACTIVITY_THRESHOLD);
        AssertThat(recipient.Behaviour.Activity).IsEqual(0.0f);
        AssertThat(Chemoreception.Target(swimmer.Organelles.Organelles) == Compound.Phosphates).IsTrue();
        AssertThat(recipient.Foraging == ForagingStrategy.Drift).IsTrue();
        AssertThat(recipient.Organelles.Count).IsEqual(child.Organelles.Count);

        var ammonia = plans.Single(p => p.ReceptorUpgrade == "ammonia");
        var phosphate = plans.Single(p => p.ReceptorUpgrade == Constants.ORGANELLE_UPGRADE_SPECIAL_NONE);
        AssertThat(actions.TryPlan(recipient, ammonia, 5).HasValue).IsFalse();
        AssertThat(actions.TryPlan(swimmer, ammonia, 4).HasValue).IsFalse();
        var tuned = actions.TryPlan(swimmer, ammonia, 5)!.Value;
        AssertThat(tuned.MP).IsEqual(0.0);
        var sensor = (MicrobeSpecies)tuned.Species;
        AssertThat(Chemoreception.Target(sensor.Organelles.Organelles) == Compound.Ammonia).IsTrue();
        AssertThat(sensor.Foraging == ForagingStrategy.FollowSignal).IsTrue();
        var restored = (MicrobeSpecies)actions.TryPlan(sensor, phosphate, 5)!.Value.Species;
        AssertThat(Chemoreception.Target(restored.Organelles.Organelles) == Compound.Phosphates).IsTrue();
    }

    [TestCase]
    public void OnlyExplicitSwimmingPlansRestoreActivityAndStillRequireEquipment()
    {
        var world = Vent();
        var parent = world.NewMicrobeSpecies("Test", "resting");
        parent.ApplyMutation(world.PlayerSpecies);

        // Start above zero so both gain and loss proposals can test the inherited activity.
        parent.Morphology = parent.Morphology with { AmmoniaCapture = 1, PhosphateCapture = 1 };
        parent.Foraging = ForagingStrategy.Depletion;
        parent.ModifiableBehaviour.Activity = Constants.SESSILE_ACTIVITY_THRESHOLD - 1;
        parent.OnEdited();

        var plans = CladeRules.For(world)!.Strategies.Universal;
        var actions = Actions(world);
        var wait = plans.Single(p => p.Steps.Any(s => s.Strategy == ForagingStrategy.Depletion));
        AssertThat(actions.TryPlan(parent, wait, 0).HasValue).IsFalse();

        var flagellum = new OrganelleTemplate(SimulationParameters.Instance.GetOrganelleType("flagellum"), default, 0);
        AssertThat(BacterialSystemLayout.FindSpace(parent.Organelles, flagellum)).IsTrue();
        parent.Organelles.Add(flagellum);
        parent.OnEdited();
        var hybrid = plans.Single(p => p.Steps.Any(s => s.Strategy == ForagingStrategy.Hybrid));
        AssertThat(actions.TryPlan(parent, hybrid, 0).HasValue).IsFalse();

        // An explicit request can reactivate the same inherited policy at no MP cost.
        var restored = (MicrobeSpecies)actions.TryPlan(parent, wait, 0)!.Value.Species;
        AssertThat(restored.Behaviour.Activity).IsEqual(Constants.SESSILE_ACTIVITY_THRESHOLD);
        AssertThat(ForagingRules.Effective(restored, restored.Foraging) == ForagingStrategy.Depletion).IsTrue();
        AssertThat(actions.TryPlan(restored, wait, 0).HasValue).IsFalse();

        foreach (var plan in plans.Where(p => p.Type == Operation.ChangeForaging &&
                     p.Strategy is null or ForagingStrategy.Drift or ForagingStrategy.Generalist))
        {
            var child = (MicrobeSpecies)actions.TryPlan(parent, plan, 100)!.Value.Species;
            AssertThat(child.Behaviour.Activity).IsEqual(parent.Behaviour.Activity);
        }

        AssertThat(parent.Behaviour.Activity).IsEqual(Constants.SESSILE_ACTIVITY_THRESHOLD - 1);
        AssertThat(parent.Foraging == ForagingStrategy.Depletion).IsTrue();
    }

    [TestCase(500, true)]
    [TestCase(2000, false)]
    public void ActivityCanRestoreAnInheritedSearchWithoutChangingEquipment(int density, bool selected)
    {
        var world = Vent();
        var patch = world.Map.CurrentPatch!;
        var parent = world.NewMicrobeSpecies("Test", "resting");
        parent.ApplyMutation(world.PlayerSpecies);

        // Keep the search comparison adapted to open water and the alkaline outlet.
        parent.ModifiableTolerances.PreferredPh = 8.5f;
        var flagellum = new OrganelleTemplate(SimulationParameters.Instance.GetOrganelleType("flagellum"), default, 0);
        AssertThat(BacterialSystemLayout.FindSpace(parent.Organelles, flagellum)).IsTrue();
        parent.Organelles.Add(flagellum);
        parent.Foraging = ForagingStrategy.Depletion;
        parent.ModifiableBehaviour.Activity = 0;
        parent.OnEdited();

        var strategies = CladeRules.For(world)!.Strategies;
        var adjust = strategies.Universal.Single(p => p.Type == Operation.AdjustActivity);
        var reduce = strategies.ATPRepairs.Single(p => p.Type == Operation.ReduceActivity);
        var actions = Actions(world);
        AssertThat(actions.TryPlan(parent, reduce, 0).HasValue).IsFalse();
        var child = (MicrobeSpecies)actions.TryPlan(parent, adjust, 0)!.Value.Species;
        AssertThat(child.Behaviour.Activity).IsGreater(Constants.SESSILE_ACTIVITY_THRESHOLD);
        AssertThat(ForagingRules.Effective(child, child.Foraging) == ForagingStrategy.Depletion).IsTrue();
        AssertThat(child.Organelles.Count).IsEqual(parent.Organelles.Count);
        AssertThat(parent.Behaviour.Activity).IsEqual(0.0f);
        AssertThat(ForagingRules.Effective(parent, parent.Foraging) == ForagingStrategy.Drift).IsTrue();

        // When some water is still fresh, selection can accept the activity change alone.
        // At the higher density nearly all previous visitors exhausted the local phosphate.
        patch.AddSpecies(parent, density);
        MarineChemistry.SetStock(patch, Compound.Phosphates, 0.02 / MarineChemistry.MicromolarPerUnit);
        var site = Community(world);
        AssertThat(site.Evaluate(parent, child).Fitness).IsGreater(site.Evaluate(parent, parent).Fitness);
        var results = new RunResults { Accounting = new PopulationAccounting() };
        results.AddPossibleMutation(child, new(patch, 0), RunResults.NewSpeciesType.FillNiche, parent);
        Predict(world, results);
        var mutation = results.GetSpeciesResultForInternalUse(parent).MutatedProperties;
        if (selected)
        {
            AssertThat(mutation).IsSame(child);
        }
        else
        {
            AssertThat(mutation).IsNull();
        }

        var fast = child.Clone(true);
        fast.ModifiableBehaviour.Activity = Constants.MAX_SPECIES_ACTIVITY;
        var slower = (MicrobeSpecies)actions.TryPlan(fast, adjust, 0)!.Value.Species;
        AssertThat(slower.Behaviour.Activity).IsLess(Constants.MAX_SPECIES_ACTIVITY);
    }

    [TestCase("trace", "Drift", false)]
    [TestCase("mixed", "Drift", false)]
    [TestCase("signal", "FollowSignal", true)]
    [TestCase("wait", "Depletion", true)]
    [TestCase("hybrid", "Hybrid", true)]
    public void LiveAndWildTrialCellsUseTheSameForagingStrategy(string name, string expected, bool equipped)
    {
        var world = new GameWorld(new WorldGenerationSettings
        {
            Seed = 101, Origin = WorldGenerationSettings.LifeOrigin.Pond,
        });
        var player = (MicrobeSpecies)world.PlayerSpecies;
        var wild = world.NewMicrobeSpecies("Test", name);
        wild.ApplyMutation(player);

        var trial = ForagingTrial.FromName(name);
        trial.Configure(player);
        trial.Configure(wild);
        foreach (var cell in new[] { player, wild, wild.Clone(true) })
        {
            AssertThat(cell.Foraging.ToString()).IsEqual(expected);
            AssertThat(ForagingRules.Effective(cell, cell.Foraging).ToString()).IsEqual(expected);
            AssertThat(cell.Morphology.AmmoniaCapture).IsEqual(name == "trace" ? 3 : 0);
            AssertThat(cell.Morphology.PhosphateCapture).IsEqual(3);
            AssertThat(ForagingRules.CanSwim(cell)).IsEqual(equipped);
            AssertThat(Chemoreception.Target(cell.Organelles.Organelles) == Compound.Phosphates).IsEqual(equipped);
        }
    }

    [TestCase(100)]
    [TestCase(2000)]
    public void AContestedPhosphateSupplyCanFavourSwimmingButNeverCreatesNutrients(int density)
    {
        var world = Vent();
        var patch = world.Map.CurrentPatch!;
        var parent = (MicrobeSpecies)world.PlayerSpecies;
        var cell = parent.Clone(true);
        foreach (string name in new[] { "flagellum", "chemoreceptor" })
        {
            var system = new OrganelleTemplate(SimulationParameters.Instance.GetOrganelleType(name), default, 0);
            AssertThat(BacterialSystemLayout.FindSpace(cell.Organelles, system)).IsTrue();
            cell.Organelles.Add(system);
        }

        cell.OnEdited();
        var plans = CladeRules.For(world)!.Strategies.Universal;
        var actions = Actions(world);
        var follow = Variant(ForagingStrategy.FollowSignal);
        var hybrid = Variant(ForagingStrategy.Hybrid);
        var wait = Variant(ForagingStrategy.Depletion);
        var drift = Variant(ForagingStrategy.Drift);
        MarineChemistry.SetStock(patch, Compound.Ammonia, 50 / MarineChemistry.MicromolarPerUnit);
        MarineChemistry.SetStock(patch, Compound.Phosphates, 10 / MarineChemistry.MicromolarPerUnit);

        // An isolated cell in abundant water has almost no detectable rise to follow.
        patch.SpeciesInPatch[parent] = 0;
        var alone = Community(world);
        AssertThat(alone.Evaluate(parent, drift).Fitness).IsEqualApprox(alone.Evaluate(parent, follow).Fitness, 1e-9);

        // Even a sparse census has a small chance of several groups sharing the sample.
        // The extra movement should cost less than one part per million of growth here.
        patch.SpeciesInPatch[parent] = 25;
        var sparse = Community(world);
        var idle = sparse.Evaluate(parent, drift);
        var occasional = sparse.Evaluate(parent, follow);
        AssertThat(occasional.NetATP).IsLess(idle.NetATP);
        AssertThat(occasional.Fitness / idle.Fitness).IsEqualApprox(1.0, 1e-6);

        MarineChemistry.SetStock(patch, Compound.Phosphates, 0.02 / MarineChemistry.MicromolarPerUnit);
        patch.SpeciesInPatch[parent] = density;
        var busy = Community(world);
        var passive = busy.Evaluate(parent, drift);
        var active = busy.Evaluate(parent, follow);
        AssertThat(passive.Fitness).IsLess(idle.Fitness);
        AssertThat(active.Fitness).IsGreater(passive.Fitness);
        AssertThat(active.NetATP).IsLess(passive.NetATP);
        AssertThat(active.Cost).IsGreater(passive.Cost);
        AssertThat(active.Phosphorus).IsEqual(passive.Phosphorus);

        // When almost all destinations are empty, signal following spends less than blind searches.
        var prior = busy.Resources.Water[Compound.Phosphates].Prior;
        AssertThat(prior.Used).IsEqualApprox(0.02, 1e-8);
        if (density == 2000)
        {
            AssertThat(prior.Chance).IsGreater(0.98);
            AssertThat(busy.Evaluate(parent, hybrid).NetATP).IsLess(active.NetATP);
        }
        else
        {
            AssertThat(prior.Chance).IsLess(0.2);
            AssertThat(busy.Evaluate(parent, hybrid).NetATP).IsGreater(active.NetATP);
        }

        AssertThat(busy.Evaluate(parent, wait).NetATP).IsGreater(busy.Evaluate(parent, hybrid).NetATP);
        var ammonia = (MicrobeSpecies)actions.TryPlan(follow, plans.Single(p => p.ReceptorUpgrade == "ammonia"),
            5)!.Value.Species;
        AssertThat(active.Fitness).IsGreater(busy.Evaluate(parent, ammonia).Fitness);
        var hunter = drift.Clone(true);
        hunter.ModifiableBehaviour.Aggression = Constants.MAX_SPECIES_AGGRESSION;
        hunter.OnEdited();
        AssertThat(busy.Evaluate(parent, hunter).NetATP).IsLess(passive.NetATP);
        var rules = CladeRules.For(world)!.Foraging;
        var transport = new NutrientUptake(1, cell.Organelles.BacterialGeometry);
        var costs = new SimulationCache(world.WorldSettings).GetTotalReproductionCost(cell);
        var n = costs[Compound.Ammonia];
        var p = costs[Compound.Phosphates];
        AssertThat(ForagingEstimate.For(cell, rules, busy.Resources, transport, n, p).Phosphate)
            .IsGreater(ForagingEstimate.For(drift, rules, busy.Resources, transport, n, p).Phosphate);
        MarineChemistry.SetStock(patch, Compound.Phosphates, 0);
        AssertThat(Community(world).Evaluate(parent, follow).Fitness).IsEqual(0.0);

        MicrobeSpecies Variant(ForagingStrategy strategy)
        {
            var plan = plans.Concat(plans.SelectMany(p => p.Steps)).First(p => p.Strategy == strategy);
            return (MicrobeSpecies)actions.TryPlan(cell, plan, 0)!.Value.Species;
        }
    }

    [TestCase(Compound.Ammonia)]
    [TestCase(Compound.Phosphates)]
    public void ExtraCaptureHelpsMostWhenTheSameInventoryIsDispersed(Compound nutrient)
    {
        var rules = CladeRules.For(Vent())!.Foraging;
        var shape = new MorphologySettings { AmmoniaCapture = 3, PhosphateCapture = 3 };
        var normal = new NutrientUptake(1, null);
        var extra = new NutrientUptake(1, new BacterialGeometry(shape));
        double half = normal.For(SimulationParameters.GetCompound(nutrient)).HalfSaturation;
        var water = new NutrientField(half / 10, half / 10, 0, 0);
        var cloud = new NutrientField(0, 10 * half, 0.01, 0);
        AssertThat(water.Mean).IsEqualApprox(cloud.Mean, 1e-10);
        AssertThat(Gain(water)).IsEqualApprox(1.30, 1e-10);
        AssertThat(Gain(cloud)).IsBetween(1.0, 1.006);

        double Gain(NutrientField field)
        {
            return field.Sample(nutrient, extra, 0, rules).Passive / field.Sample(nutrient, normal, 0, rules).Passive;
        }
    }

    [TestCase]
    public void PlumesRedistributeStockBeforeApplyingSaturatingTransport()
    {
        var rules = CladeRules.For(Vent())!.Foraging;
        var transport = new NutrientUptake(1, null);
        const Compound Nutrient = Compound.Phosphates;
        var plume = new MarineChemistry.Plume(0.02, 0.08, 0.1, 0, 0);
        var field = NutrientField.From(0.1, plume, 0.1, 0.4);
        AssertThat(field.Mean).IsEqualApprox(0.1, 1e-9);
        var fresh = field.Sample(Nutrient, transport, 0, rules);
        AssertThat(fresh.Passive).IsLess(transport.Rate(Nutrient, field.Mean));
        AssertThat(fresh.Cue).IsEqualApprox(0.3, 1e-9);
        AssertThat(fresh.Rate(1, 1)).IsGreater(fresh.Passive);
        AssertThat(fresh.Rate(1, 1)).IsLess(transport.Rate(Nutrient, field.Inside));
        var crowded = field.Sample(Nutrient, transport, 1, rules);
        AssertThat(crowded.Shortage).IsGreater(fresh.Shortage);
        AssertThat(crowded.Passive).IsLess(fresh.Passive);
        AssertThat(crowded.Rate(1, 1)).IsEqualApprox(fresh.Rate(1, 1), 1e-9);
        var empty = NutrientField.From(0, plume, 0.1, 0.4).Sample(Nutrient, transport, 1, rules);
        AssertThat(empty.Rate(1, 1)).IsEqual(0.0);
    }

    [TestCase]
    public void APreviouslyUsedSampleCanAlreadyBeShortBeforeTheFocalCellFeeds()
    {
        var rules = CladeRules.For(Vent())!.Foraging;
        var uptake = new NutrientUptake(1, null);
        const Compound Nutrient = Compound.Phosphates;
        var field = new NutrientField(1, 1, 0, 0) { Prior = new NutrientField.PriorUse(0.25, 1) };
        var arrival = field.Sample(Nutrient, uptake, 0, rules);
        AssertThat(arrival.Shortage).IsEqualApprox(0.25, 1e-10);
        AssertThat(arrival.Passive).IsEqualApprox(0.75 * uptake.Rate(Nutrient, 1), 1e-8);
        AssertThat(field.Mean).IsEqual(1.0);

        // A signal requires a depleted starting tile and a richer adjacent tile.
        double interior = 1 - 2.0 * Chemoreception.Range / SulfideSources.Pitch;
        AssertThat(arrival.Cue).IsEqualApprox(0.25 * 0.75 * (1 - interior * interior), 1e-9);
        AssertThat(arrival.SignalGain).IsEqualApprox(arrival.Cue * uptake.Rate(Nutrient, 1), 1e-9);

        // Use the original threshold even if only half of the background remains on arrival.
        var partial = field with { Prior = new NutrientField.PriorUse(1, 0.5) };
        double expected = Math.Exp(-2 * (0.5 - rules.LeaveBelow));
        AssertThat(partial.Sample(Nutrient, uptake, 1, rules).Shortage).IsEqualApprox(expected, 1e-10);
    }

    [TestCase(Compound.Ammonia)]
    [TestCase(Compound.Phosphates)]
    public void DepletionSearchValuesTheWaterBeingLeft(Compound nutrient)
    {
        var rules = CladeRules.For(Vent())!.Foraging;
        var uptake = new NutrientUptake(1, null);
        var field = new NutrientField(1, 1, 0, 0);
        var encounter = field.Sample(nutrient, uptake, 1, rules);
        var depleted = new NutrientField(rules.LeaveBelow, rules.LeaveBelow, 0, 0);
        double origin = depleted.Sample(nutrient, uptake, 1, rules).Passive;
        double recovery = encounter.Shortage * rules.SignalRecovery;
        double expected = encounter.Passive + recovery * (uptake.Rate(nutrient, 1) - origin);
        AssertThat(encounter.Rate(recovery, 0, rules.SignalRecovery)).IsEqualApprox(expected, 1e-10);
        AssertThat(expected).IsGreater(encounter.Rate(recovery, 0));

        // Only the empty quarter of the water prompts a departure. Three quarters of destinations are fresh.
        var visited = field with { Prior = new NutrientField.PriorUse(0.25, 1) };
        var arrival = visited.Sample(nutrient, uptake, 0, rules);
        double gain = 0.25 * 0.75 * uptake.Rate(nutrient, 1);
        AssertThat(arrival.ShortageGain).IsEqualApprox(gain, 1e-10);
        AssertThat(arrival.Rate(0.25 * rules.SearchRecovery, 0, rules.SearchRecovery))
            .IsEqualApprox(arrival.Passive + rules.SearchRecovery * gain, 1e-10);

        var empty = field with { Prior = new NutrientField.PriorUse(1, 1) };
        AssertThat(empty.Sample(nutrient, uptake, 0, rules).Rate(1, 0, 1)).IsEqual(0.0);
    }

    [TestCase(Compound.Iron)]
    [TestCase(Compound.Hydrogensulfide)]
    public void PriorUseOnlyReducesTheBackgroundAndMovementEncountersSimilarWater(Compound donor)
    {
        var field = new NutrientField(4, 12, 0.25, 0) { Prior = new NutrientField.PriorUse(0.5, 2) };
        var pool = new LocalMetabolism.Pool(donor, field, 1, null, 0);
        AssertThat(pool.Water).IsEqualApprox(3 * 0.75, 1e-10);
        AssertThat(pool.Plume).IsEqualApprox(11 * 0.25, 1e-10);
        pool.Use(100, 1, 0, 1, 0);
        AssertThat(pool.Water + pool.Plume).IsEqualApprox(0.0, 1e-10);
        pool.Use(0, 1, 1, 1, 0);
        AssertThat(pool.Water + pool.Plume).IsEqualApprox(field.Mean - field.Prior.Mean, 1e-10);
    }

    [TestCase]
    public void SharedWaterCountsNearbyResidentsWithoutMovingTheHabitatCensus()
    {
        var world = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings
        {
            Seed = 101,
            Origin = WorldGenerationSettings.LifeOrigin.Pond,
        }).GameWorld;
        var patch = world.Map.CurrentPatch!;
        var species = (MicrobeSpecies)world.PlayerSpecies;
        var sources = MarineChemistry.Sources(patch);
        var (name, source) = sources.Habitats.Single();
        double mapped = sources.Coverage(source);
        double density = patch.GetSpeciesSimulationPopulation(species);
        double expected = MicrobeSpawner.ExpectedGroups(species, density, SulfideSources.Volume);
        AssertThat(expected).IsEqualApprox(MicrobeSpawner.ExpectedGroups(patch, species) *
            SulfideSources.Volume / MicrobeSpawner.SectorVolume, 1e-6);

        // A new lineage without a census spawns uniformly.
        var fresh = Community(world);
        fresh.Add(species, species, density);
        fresh.PrepareHabitats(world);
        foreach (var (_, site) in fresh.Habitats)
            AssertThat(site.Resources.ForagingPressure.Groups).IsEqualApprox(expected, 1e-10);

        patch.CurrentSnapshot.HabitatDensities[(species.ID, name)] = density / source.EvolutionArea;
        var specialised = Community(world);
        specialised.Add(species, species, density);
        specialised.PrepareHabitats(world);
        var outlet = specialised.Habitats.Single(h => h.Habitat.Name == name).Site;
        var open = specialised.Habitats.Single(h => h.Habitat.Name == null).Site;
        AssertThat(open.Cells.Single().Opening).IsEqual(0.0);
        AssertThat(outlet.Cells.Single().Opening * source.EvolutionArea).IsEqualApprox(density, 1e-9);

        // A small outlet and the surrounding water share a sample. Spawning conserves groups
        // over the physical area. Settlement still uses the evolutionary area above.
        var inside = outlet.Resources.ForagingPressure;
        var outside = open.Resources.ForagingPressure;
        AssertThat(outside.Groups).IsGreater(0.0);
        AssertThat(inside.Groups).IsGreater(expected);
        AssertThat(inside.Groups).IsLess(expected / mapped);
        AssertThat(inside.Groups * mapped + outside.Groups * (1 - mapped)).IsEqualApprox(expected, 1e-10);
        AssertThat(inside.Phosphate * mapped + outside.Phosphate * (1 - mapped))
            .IsEqualApprox(fresh.Resources.ForagingPressure.Phosphate, 1e-10);
        AssertThat(inside.Ammonia * mapped + outside.Ammonia * (1 - mapped))
            .IsEqualApprox(fresh.Resources.ForagingPressure.Ammonia, 1e-10);
    }

    [TestCase]
    public void SharedChimneysCountEachResidentOnceAcrossTheMappedField()
    {
        var world = Vent();
        var patch = world.Map.CurrentPatch!;
        var sources = MarineChemistry.Sources(patch);
        var field = sources.Sites.Single().Value;
        double coverage = sources.Coverage(field);
        var totals = new double[sources.Habitats.Length + 1];
        foreach (var habitat in HabitatResources.Partition(world, patch))
        {
            double area = habitat.Name == null ? 1 - coverage :
                coverage * sources.Habitats.Single(h => h.Key == habitat.Name).Value.SourcesPerScreen /
                field.SourcesPerScreen;
            var weights = habitat.SpawnWeights(sources);
            for (int i = 0; i < weights.Length; ++i)
                totals[i] += area * weights[i];
        }

        foreach (double total in totals)
            AssertThat(total).IsEqualApprox(1.0, 1e-10);
    }

    [TestCase]
    public void GroupArrivalsChangeEncounterFrequencyAndPreserveCellDemand()
    {
        var world = Vent();
        var species = world.NewMicrobeSpecies("Test", "chain");
        species.ApplyMutation(world.PlayerSpecies);
        species.OnEdited();
        var neighbours = new Dictionary<Species, double> { [species] = 1 / SulfideSources.Volume };
        var cache = new SimulationCache(world.WorldSettings);
        var single = ForagingEstimate.Pressure.Measure(neighbours, cache);
        species.ColonySize = 4;
        var chain = ForagingEstimate.Pressure.Measure(neighbours, cache);
        AssertThat(single.Groups).IsEqualApprox(1.0, 1e-10);
        AssertThat(chain.Groups).IsEqualApprox(0.25, 1e-10);
        AssertThat(chain.Phosphate).IsEqual(single.Phosphate);
        AssertThat(chain.Ammonia).IsEqual(single.Ammonia);

        // Independently sum the Poisson distribution for a quarter group per sample.
        var rules = CladeRules.For(world)!.Foraging;
        var uptake = new NutrientUptake(1, null);
        var water = new NutrientField(0.2, 0.2, 0, 0);
        const Compound Nutrient = Compound.Phosphates;
        double expected = 0;
        double probability = Math.Exp(-0.25);
        for (int count = 0; count < 20; ++count)
        {
            double draw = single.Phosphate * (1 + count * 4);
            expected += probability * Math.Exp(-2 * water.Background * (1 - rules.LeaveBelow) / draw);
            probability *= 0.25 / (count + 1);
        }

        var result = water.Sample(Nutrient, uptake, single.Phosphate, rules, chain.Phosphate, chain.Groups);
        AssertThat(result.Shortage).IsEqualApprox(expected, 1e-9);
        var full = water.Sample(Nutrient, uptake, single.Phosphate, rules, 1000, 10000);
        AssertThat(full.Shortage).IsEqualApprox(
            water.Sample(Nutrient, uptake, single.Phosphate + 1000, rules).Shortage, 1e-10);
    }

    [TestCase]
    public void HabitatEncountersConserveTheOpeningInventory()
    {
        var world = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings
        {
            Seed = 101,
            Origin = WorldGenerationSettings.LifeOrigin.Pond,
        }).GameWorld;
        var patch = world.Map.CurrentPatch!;
        var distribution = MarineChemistry.Distribute(world, patch);
        var original = NutrientField.Read(patch, distribution);
        var field = original[Compound.Phosphates];
        AssertThat(field.Inside).IsGreater(field.Background);
        AssertThat(field.Inside).IsEqualApprox(distribution.Phosphate.Inside, 1e-6);
        var totals = new Dictionary<Compound, double>();
        foreach (var habitat in HabitatResources.Partition(world, patch))
        {
            var sample = NutrientField.Read(habitat.CreateView(patch), distribution, habitat);
            foreach (var (compound, local) in sample)
            {
                if (habitat.Name == null)
                    AssertThat(local.Approach).IsEqual(0.0);

                totals[compound] = totals.GetValueOrDefault(compound) + habitat.Area * local.Mean;
            }
        }

        foreach (var compound in HabitatResources.Compounds)
            AssertThat(totals[compound]).IsEqualApprox(original[compound].Mean, 1e-6);
    }

    [TestCase(Compound.Iron)]
    [TestCase(Compound.Hydrogensulfide)]
    public void SubstrateAndEnergyAreFiniteAcrossDivisions(Compound donor)
    {
        var field = new NutrientField(2, 2, 0, 0);
        var cell = new LocalMetabolism.Cell(0.03, 100, 0, 1, 0.1, 0.1, 0.5, 1.0 / 90, 0);
        var (local, remaining) = Simulate(donor, field, cell, 0.05);
        AssertThat(local.Divisions).IsGreater(0);
        AssertThat(local.Powered).IsLess(1.0);
        AssertThat(remaining.Water).IsBetween(0.0, 0.02);
        AssertThat(remaining.Stored).IsBetween(0.0, 0.05);
        AssertThat(local.Glucose).IsBetween(0.0, cell.GlucoseCapacity);
        AssertThat(local.ATP).IsBetween(0.0, cell.ATPCapacity);

        var swimming = Simulate(donor, field, cell with { CrossingsPerSecond = 0.02 }, 0.05);
        AssertThat(swimming.Result.Powered).IsGreater(local.Powered);
        AssertThat(swimming.Pool.Water).IsGreater(remaining.Water);
        var crowded = Simulate(donor, field with { Neighbours = 0.01 }, cell, 0.05);
        AssertThat(crowded.Result.Powered).IsLess(local.Powered);
        var renewed = Simulate(donor, field with { Diffuse = 2 }, cell, 0.05);
        AssertThat(renewed.Result.Powered).IsGreater(local.Powered);
        AssertThat(Simulate(donor, field, cell, 0.05).Result == local).IsTrue();
    }

    [TestCase]
    public void DivisionDoesNotReplenishWaterOrAddCompetitorsToTheCensus()
    {
        var field = new NutrientField(100, 100, 0, 0) { Neighbours = 0.005 };

        // With no stores to divide, both cells need exactly 0.01 substrate per second. The same
        // neighbours draw 0.005 per second over three days regardless of how often we divide.
        var cell = new LocalMetabolism.Cell(0.03, 100, 0, 1, 0, 0, 0, 0, 0);
        var resting = Simulate(Compound.Hydrogen, field, cell, 0);
        var growing = Simulate(Compound.Hydrogen, field, cell with { Fitness = 1.0 / 90 }, 0);
        AssertThat(growing.Result.Divisions).IsEqual(6);
        AssertThat(growing.Pool.Water).IsEqualApprox(100 - 540 * 0.015, 1e-8);
        AssertThat(growing.Pool.Water).IsEqualApprox(resting.Pool.Water, 1e-8);
    }

    [TestCase]
    public void DivisionSplitsStoresAndNightDrawsDownGlucose()
    {
        var field = new NutrientField(100, 100, 0, 0);
        var cell = new LocalMetabolism.Cell(0.03, 100, 0, 1, 1, 1, 1, 0, 0);
        var steady = Simulate(Compound.Iron, field, cell, 0.1);
        AssertThat(steady.Result.Powered).IsEqualApprox(1.0, 1e-8);
        var (split, pool) = Simulate(Compound.Iron, field, cell with { Fitness = 1.0 / 135 }, 0.1);
        AssertThat(split.Divisions).IsEqual(4);
        AssertThat(split.Glucose).IsEqualApprox(0.5, 1e-6);
        AssertThat(split.ATP).IsEqualApprox(0.5, 1e-6);
        AssertThat(pool.Stored).IsEqualApprox(0.05, 1e-6);

        var buffered = Simulate(Compound.Iron, field, cell, 0.1, true);
        var small = Simulate(Compound.Iron, field, cell with { GlucoseCapacity = 0.05 }, 0.1, true);
        AssertThat(buffered.Result.Powered).IsGreater(small.Result.Powered);
        var empty = Simulate(Compound.Iron, default, cell with { InitialGlucose = 0 }, 0.1);
        AssertThat(empty.Result.Powered).IsEqual(0.0);
        AssertThat(empty.Pool.Fraction(540)).IsEqual(0.0);
    }

    [TestCase]
    public void TwoReactionsDrawFromOneTransporterAndShareOneWaterSample()
    {
        var field = new NutrientField(100, 100, 0, 0);
        var curve = new NutrientUptake(1, null).For(SimulationParameters.GetCompound(Compound.Iron));
        var pools = new[] { new LocalMetabolism.Pool(Compound.Iron, field, 1, curve, 0) };
        pools[0].Rates.Add(new CladeBudget.Route(Compound.Iron, Compound.Iron, 0, 0.5, 0.01, true));
        pools[0].Rates.Add(new CladeBudget.Route(Compound.Sunlight, Compound.Iron, 0, 0.01, 0.02));
        var cell = new LocalMetabolism.Cell(0.01, 100, 0, 1.5, 0, 0, 0, 0, 0);
        var result = LocalMetabolism.Run(pools, default, cell, [1], 1, 60);
        AssertThat(result.Powered).IsEqualApprox(1.0, 1e-8);
        AssertThat(pools[0].Water).IsEqualApprox(100 - 3 * 0.03, 1e-8);
    }

    [TestCase("photoferrotrophy", Compound.Iron, 24)]
    [TestCase("sulfidePhototrophy", Compound.Hydrogensulfide, 12)]
    public void LightFixationCannotExceedTransportOfItsOwnDonor(string name, Compound donor, int ratio)
    {
        var world = Vent();
        var patch = world.Map.CurrentPatch!;
        patch.Biome.ModifyLongTermCondition(Compound.Sunlight, new BiomeCompoundProperties { Ambient = 1 });
        MarineChemistry.SetStock(patch, donor, 100 / MarineChemistry.MicromolarPerUnit);
        var cell = ((MicrobeSpecies)world.PlayerSpecies).Clone(true);
        cell.Organelles.Remove(cell.Organelles.Single(o => o.Definition.InternalName == "acetogenesis"));
        var system = new OrganelleTemplate(SimulationParameters.Instance.GetOrganelleType(name), default, 0);
        AssertThat(BacterialSystemLayout.FindSpace(cell.Organelles, system)).IsTrue();
        cell.Organelles.Add(system);
        cell.Foraging = ForagingStrategy.Drift;
        cell.OnEdited();
        var cache = new SimulationCache(world.WorldSettings);
        var transport = new NutrientUptake(cell.MembraneType.ResourceAbsorptionFactor *
            cache.GetPhysiology(cell).UptakeFactor, cell.Organelles.BacterialGeometry);
        var budget = Community(world).Evaluate(cell, cell);
        var route = budget.Routes.Single(r => r.Donor == donor);
        AssertThat(budget.Exposure.HasValue).IsTrue();
        AssertThat(route.Source).IsEqual(Compound.Sunlight);
        double glucose = SimulationParameters.GetCompound(Compound.Glucose).Physical.ToAttomoles(route.Rate);
        double supply = SimulationParameters.GetCompound(donor).Physical.ToAttomoles(transport.Rate(donor, 100));
        AssertThat(glucose).IsGreater(0.0);
        AssertThat(ratio * glucose).IsLessEqual(supply + 1e-6);
    }

    [TestCase(0)]
    [TestCase(100)]
    public void AForagingChangeCanReplaceAWildPhotoferrotrophInPlace(int activity)
    {
        var world = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings
        {
            Seed = 101,
            Origin = WorldGenerationSettings.LifeOrigin.Pond,
        }).GameWorld;
        var patch = world.Map.CurrentPatch!;
        var parent = world.NewMicrobeSpecies("Test", "photoferrotroph");
        parent.ApplyMutation(world.PlayerSpecies);
        parent.Organelles.Remove(parent.Organelles.Single(o => o.Definition.InternalName == "acetogenesis"));
        foreach (string name in new[] { "photoferrotrophy", "flagellum", "chemoreceptor" })
        {
            var system = new OrganelleTemplate(SimulationParameters.Instance.GetOrganelleType(name), default, 0);
            AssertThat(BacterialSystemLayout.FindSpace(parent.Organelles, system)).IsTrue();
            parent.Organelles.Add(system);
        }

        parent.Morphology = parent.Morphology with { PhosphateCapture = 3 };
        parent.Foraging = ForagingStrategy.Drift;
        parent.ModifiableBehaviour.Activity = activity;
        parent.OnEdited();
        patch.AddSpecies(parent, 2000);

        // Crowding alone does not imply a shortage. Give these equally equipped cells
        // the same scarce phosphate concentration as the contested uptake test.
        MarineChemistry.SetStock(patch, Compound.Phosphates, 0.02 / MarineChemistry.MicromolarPerUnit);

        // Restrict the draw to the three registered swimming sequences. Let the normal
        // search build the shortlist, then compete with the unmodified resident.
        var original = CladeRules.For(world)!;
        var rules = new CladeRules
        {
            SecondsPerDay = original.SecondsPerDay,
            ReproductionATPPerUnit = original.ReproductionATPPerUnit,
            MinimumTolerance = original.MinimumTolerance,
            Foraging = original.Foraging,
            Strategies = new EvolutionaryStrategies
            {
                UniversalWeight = 1,
                Universal = original.Strategies.Universal.Where(p => p.Steps.Any(s => s.Strategy != null)).ToArray(),
                AttemptsPerClade = 3,
                MaxAttemptsPerPatch = 3,
                ShortlistSize = 3,
            },
        };
        var site = Community(world);
        site.Add(parent, parent, patch.SpeciesInPatch[parent]);
        site.PrepareHabitats(world);
        var settings = world.WorldSettings;
        var config = new SimulationConfiguration(settings.AutoEvoConfiguration, world.Map, settings);
        var results = config.Results;
        results.Accounting = new PopulationAccounting();
        new CladeMutationSearch(world.AutoEvoGlobalCache, false).Generate(site, rules, config);
        AssertThat(results.GetPossibleSpeciesList().Count).IsEqual(3);
        float expectedActivity = Math.Max(activity, Constants.SESSILE_ACTIVITY_THRESHOLD);
        foreach (var proposal in results.GetPossibleSpeciesList())
        {
            AssertThat(proposal.Species.Behaviour.Activity).IsEqual(expectedActivity);
        }

        AssertThat(parent.Behaviour.Activity).IsEqual((float)activity);

        Predict(world, results);
        var winner = (MicrobeSpecies)results.GetSpeciesResultForInternalUse(parent).MutatedProperties!;
        AssertThat(winner).IsNotNull();
        AssertThat(winner.Foraging is ForagingStrategy.FollowSignal or ForagingStrategy.Hybrid or
            ForagingStrategy.Depletion).IsTrue();
        AssertThat(results.GetSpeciesResultForInternalUse(world.PlayerSpecies).MutatedProperties).IsNull();
    }

    [TestCase]
    public void InvalidStrategiesAreRejectedBeforeSearch()
    {
        AssertThat(MutationPlan.Valid([new() { Type = Operation.Sequence }])).IsFalse();
        AssertThat(MutationPlan.Valid([new() { Type = Operation.IncreaseExpression, Weight = -1 }])).IsFalse();
        AssertThat(MutationPlan.Valid([new() { Type = Operation.AcquireSystem, System = "unknown" }])).IsFalse();
        AssertThat(MutationPlan.Valid([new() { Type = Operation.AdjustTolerance, Optional = true }])).IsFalse();
        AssertThat(MutationPlan.Valid([new() { Type = Operation.ChangeForaging }])).IsFalse();
        AssertThat(MutationPlan.Valid([new() { Type = Operation.ChangeForaging, PhosphateCaptureStep = 2 }])).IsFalse();
        var both = new MutationPlan
        {
            Type = Operation.ChangeForaging,
            AmmoniaCaptureStep = 1,
            PhosphateCaptureStep = 1,
        };
        var bundled = new MutationPlan
        {
            Type = Operation.ChangeForaging,
            Strategy = ForagingStrategy.Drift,
            PhosphateCaptureStep = 1,
        };
        AssertThat(MutationPlan.Valid([both])).IsFalse();
        AssertThat(MutationPlan.Valid([bundled])).IsFalse();
        AssertThat(MutationPlan.Valid([new() { Type = Operation.TuneReceptor, ReceptorUpgrade = "typo" }])).IsFalse();
        AssertThat(MutationPlan.Valid([new() { Type = Operation.ReduceActivity, AmmoniaCaptureStep = 1 }])).IsFalse();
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

        // Give the two thermal samples the same pH burden.
        var player = (MicrobeSpecies)world.PlayerSpecies;
        player.ModifiableTolerances.PreferredPh = 7.5f;
        player.OnEdited();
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

    private static (LocalMetabolism.Result Result, LocalMetabolism.Pool Pool) Simulate(Compound donor,
        NutrientField field, LocalMetabolism.Cell cell, double capacity, bool cycle = false)
    {
        var definition = SimulationParameters.GetCompound(donor);
        var pool = new LocalMetabolism.Pool(donor, field, 1, definition.Uptake, capacity);
        pool.Rates.Add(new CladeBudget.Route(Compound.Sunlight, donor, 0, 0.025, 0.025));
        var pools = new[] { pool };
        var light = LocalMetabolism.Daylight(new WorldGenerationSettings
        {
            DayNightCycleEnabled = cycle,
            DaytimeFraction = 0.5f,
        });
        var result = LocalMetabolism.Run(pools, default, cell, light, 180, 60);
        return (result, pools[0]);
    }

    private static CladeCommunity Community(GameWorld world)
    {
        var patch = world.Map.CurrentPatch!;
        var cache = new SimulationCache(world.WorldSettings);
        var community = new CladeCommunity(patch, cache, CladeRules.For(world)!, world.AutoEvoGlobalCache);
        foreach (var compound in HabitatResources.Compounds)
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
