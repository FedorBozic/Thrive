using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AutoEvo;
using GdUnit4;
using Systems;
using static GdUnit4.Assertions;

[TestSuite]
[RequireGodotRuntime]
public class HydrogenCycleTests
{
    [TestCase]
    public void OriginsShareTheSameAncestorAndGeology()
    {
        var vent = CreateWorld(WorldGenerationSettings.LifeOrigin.Vent);
        var pond = CreateWorld(WorldGenerationSettings.LifeOrigin.Pond);
        var spring = pond.Map.CurrentPatch!;
        AssertThat(spring.BiomeType == BiomeType.Tidepool).IsTrue();
        AssertThat(HydrogenCycle.Stock(vent.Map.CurrentPatch!)).IsGreater(HydrogenCycle.Stock(spring));
        foreach (var patch in pond.Map.Patches.Values)
        {
            var same = vent.Map.Patches[patch.ID];
            AssertThat(patch.CurrentSnapshot.HydrogenInput).IsEqual(same.CurrentSnapshot.HydrogenInput);
            AssertThat(HydrogenCycle.Stock(patch)).IsEqual(HydrogenCycle.Stock(same));
            AssertThat(patch.GetCompoundAmountForDisplay(Compound.Hydrogen)).IsEqual((float)HydrogenCycle.Stock(patch));
            if (patch != spring && patch.BiomeType == BiomeType.Tidepool)
                AssertThat(patch.CurrentSnapshot.HydrogenInput).IsLess(spring.CurrentSnapshot.HydrogenInput);
        }

        foreach (var world in new[] { vent, pond })
        {
            var ancestor = (MicrobeSpecies)world.PlayerSpecies;
            AssertThat(ancestor.Organelles.Count).IsEqual(4);
            AssertThat(ancestor.Morphology.Composition == MembraneComposition.Standard).IsTrue();
            AssertThat(ancestor.Tolerances.PreferredPh).IsEqual(world.Map.CurrentPatch!.Biome.Ph);
            var budget = new SimulationCache(world.WorldSettings)
                .GetEnergyBalanceForSpecies(ancestor, world.Map.CurrentPatch!.Biome).Maintenance;
            AssertThat(budget.Base.Envelope).IsEqualApprox(0.30f, 0.00001f);
            AssertThat(budget.Base.IonHomeostasis).IsEqualApprox(0.45f, 0.00001f);
            AssertThat(budget.Base.BasalCytoplasm).IsEqual(0.15f);
            AssertThat(budget.Base.ProteinTurnover).IsEqualApprox(0.35f, 0.00001f);
            AssertThat(budget.Base.Total).IsEqualApprox(1.25f, 0.00001f);
            AssertThat(budget.PhStress).IsEqual(0.0f);
            AssertThat(budget.TemperatureStress).IsEqual(0.0f);
            var wall = ancestor.Organelles.Single(o => o.Definition.InternalName == "peptidoglycan");
            AssertThat(wall.Definition.Unique).IsTrue();
            AssertThat(wall.Definition.Sliders["thickness"].Level(wall.Upgrades)).IsEqual(1);
            var pili = ancestor.Organelles.Single(o => o.Definition.HasPilusComponent);
            AssertThat(pili.VisualOrigin & 3u).IsEqual(0u);
            AssertThat(pili.Upgrades?.CustomUpgradeData is PilusUpgrades
                { Arrangement: PilusArrangement.Peritrichous, Abundance: 6 }).IsTrue();
            AssertThat(PilusStrength.From(pili.Definition, pili.Upgrades) == new PilusStrength(1, 2)).IsTrue();
            AssertThat(ancestor.Organelles.Any(o => o.Definition.InternalName == "acetogenesis")).IsTrue();
            AssertThat(ancestor.Organelles.Any(o => o.Definition.InternalName == "cytoplasm")).IsTrue();
            AssertThat(ancestor.Morphology.RelativeVolume).IsEqual(1.0f);
        }
    }

    [TestCase]
    public void FixationNeedsBothSubstratesAndRespondsToOxygen()
    {
        var world = CreateWorld(WorldGenerationSettings.LifeOrigin.Pond);
        var patch = world.Map.CurrentPatch!;
        var process = SimulationParameters.Instance.GetBioProcess("acetogenesis");
        var effects = new List<ProcessModifierEffect>();
        var environment = SimulationParameters.Instance.ProcessModifiers.Environment;
        patch.Biome.ModifyLongTermCondition(Compound.Carbondioxide, new BiomeCompoundProperties { Ambient = 0.1f });
        HydrogenCycle.SetStock(patch, 0.025);
        float rate = environment.SpeedFactor(process, patch.Biome, CompoundAmountType.Average, effects);
        AssertThat(rate).IsEqual(0.5f);
        AssertThat(effects.Any(e => e.Definition.InternalName == "hydrogenSupply")).IsTrue();
        AssertThat(effects.Any(e => e.Definition.InternalName == "oxygenInhibition")).IsTrue();
        patch.Biome.ModifyLongTermCondition(Compound.Oxygen, new BiomeCompoundProperties { Ambient = 0.005f });
        AssertThat(ProcessSystem.CalculateEnvironmentalSpeedFactor(process, patch.Biome, CompoundAmountType.Current))
            .IsEqual(rate / 2);
        HydrogenCycle.SetStock(patch, 0);
        AssertThat(environment.SpeedFactor(process, patch.Biome, CompoundAmountType.Average)).IsEqual(0.0f);
        HydrogenCycle.SetStock(patch, 10);
        patch.Biome.ModifyLongTermCondition(Compound.Carbondioxide, default);
        AssertThat(environment.SpeedFactor(process, patch.Biome, CompoundAmountType.Average)).IsEqual(0.0f);
    }

    [TestCase]
    public void RepairCanRaiseGlucoseSupplyWithoutImportingGlucose()
    {
        var world = CreateWorld(WorldGenerationSettings.LifeOrigin.Pond);
        var patch = world.Map.CurrentPatch!;
        var parent = ((MicrobeSpecies)world.PlayerSpecies).Clone(true);

        // Isolate the original acetogenesis repair threshold from substrate-dependent maintenance.
        parent.Organelles.Remove(parent.Organelles.Single(o => o.Definition.HasPilusComponent));
        parent.OnEdited();
        parent.ModifiableBehaviour.Activity = 0;
        patch.Biome.ModifyLongTermCondition(Compound.Glucose, default);
        patch.Biome.ModifyLongTermCondition(Compound.Carbondioxide, new BiomeCompoundProperties { Ambient = 0.1f });
        patch.Biome.ModifyLongTermCondition(Compound.Oxygen, default);

        // Just below stationary upkeep. Either one expression step or one yield step suffices.
        HydrogenCycle.SetStock(patch, 0.01833);
        var repair = new RepairAtpDeficit();
        var cache = new SimulationCache(world.WorldSettings);
        var random = new Random(1);
        AssertThat(cache.GetEnergyBalanceForSpecies(parent, patch.Biome).FinalBalanceStationary).IsLess(0.0f);
        var variants = repair.MutationsOf(parent, 20, true, random, patch.Biome, cache)!;
        AssertThat(variants.Count).IsEqual(2);
        foreach (var variant in variants)
        {
            var candidate = (MicrobeSpecies)variant.Species;
            var system = candidate.Organelles.Single(o => o.Definition.InternalName == "acetogenesis");
            var change = system.Upgrades!.SliderLevels!.Single();
            AssertThat(change.Value).IsEqual(2);
            AssertThat(variant.MP).IsEqual(change.Key == "expression" ? 19.0 : 0.0);
            AssertThat(cache.GetEnergyBalanceForSpecies(candidate, patch.Biome).FinalBalanceStationary)
                .IsGreater(0.0f);
            AssertThat(repair.MutationsOf(candidate, 100, true, random, patch.Biome, cache)).IsNull();
        }

        // At this concentration, extra expression only raises the deficit. No yield
        // step is affordable, and a missing substrate cannot be repaired by either slider.
        HydrogenCycle.SetStock(patch, 0.0002);
        AssertThat(repair.MutationsOf(parent, 1, true, random, patch.Biome, new SimulationCache(world.WorldSettings)))
            .IsNull();
        HydrogenCycle.SetStock(patch, 0);
        AssertThat(repair.MutationsOf(parent, 100, true, random, patch.Biome, new SimulationCache(world.WorldSettings)))
            .IsNull();
    }

    [TestCase]
    public void RepairIncludesAdhesionEvenWithoutAnAttachmentSite()
    {
        var world = CreateWorld(WorldGenerationSettings.LifeOrigin.Pond);
        var patch = world.Map.CurrentPatch!;
        var parent = ((MicrobeSpecies)world.PlayerSpecies).Clone(true);
        parent.Organelles.Remove(parent.Organelles.Single(o => o.Definition.HasPilusComponent));
        parent.ModifiableBehaviour.Activity = 0;
        parent.OnEdited();
        parent.ColonySize = 8;
        patch.Biome.ModifyLongTermCondition(Compound.Glucose, default);
        patch.Biome.ModifyLongTermCondition(Compound.Carbondioxide, new BiomeCompoundProperties { Ambient = 0.1f });
        patch.Biome.ModifyLongTermCondition(Compound.Oxygen, default);
        HydrogenCycle.SetStock(patch, 0.01833);

        // One step repairs a solitary cell, but this chain needs more expression to cover its links.
        var cache = new SimulationCache(world.WorldSettings);
        var repair = new RepairAtpDeficit();
        var first = repair.MutationsOf(parent, 1, true, new Random(1), patch.Biome, cache)!.Single();
        var complete = repair.MutationsOf(parent, 10, true, new Random(1), patch.Biome, cache)!.Single();
        var balance = cache.GetEnergyBalanceForSpecies(first.Species, patch.Biome);
        AssertThat(balance.Maintenance.Colony).IsEqualApprox(1.275f * 0.1925f, 0.0001f);
        AssertThat(balance.FinalBalanceStationary).IsLess(0.0f);
        AssertThat(cache.GetEnergyBalanceForSpecies(complete.Species, patch.Biome).FinalBalanceStationary)
            .IsGreater(0.0f);
    }

    [TestCase]
    public void RepairStopsAtTheFirstSolventLevelOrTheAvailableBudget()
    {
        var world = CreateWorld(WorldGenerationSettings.LifeOrigin.Pond);
        var patch = world.Map.CurrentPatch!;
        var parent = ((MicrobeSpecies)world.PlayerSpecies).Clone(true);

        // Isolate the original acetogenesis repair threshold from substrate-dependent maintenance.
        parent.Organelles.Remove(parent.Organelles.Single(o => o.Definition.HasPilusComponent));
        parent.OnEdited();
        parent.ModifiableBehaviour.Activity = 0;
        patch.Biome.ModifyLongTermCondition(Compound.Glucose, default);
        patch.Biome.ModifyLongTermCondition(Compound.Carbondioxide, new BiomeCompoundProperties { Ambient = 0.1f });
        patch.Biome.ModifyLongTermCondition(Compound.Oxygen, default);
        HydrogenCycle.SetStock(patch, 0.015);
        var repair = new RepairAtpDeficit();
        var cache = new SimulationCache(world.WorldSettings);
        var random = new Random(1);
        var partial = repair.MutationsOf(parent, 1, true, random, patch.Biome, cache)!.Single();
        var complete = repair.MutationsOf(parent, 10, true, random, patch.Biome, cache)!.Single();
        AssertThat(partial.MP).IsEqual(0.0);
        AssertThat(complete.MP).IsEqual(8.0);
        float deficit = cache.GetEnergyBalanceForSpecies(parent, patch.Biome).FinalBalanceStationary;
        AssertThat(cache.GetEnergyBalanceForSpecies(partial.Species, patch.Biome).FinalBalanceStationary)
            .IsGreater(deficit).IsLess(0.0f);
        AssertThat(cache.GetEnergyBalanceForSpecies(complete.Species, patch.Biome).FinalBalanceStationary)
            .IsGreater(0.0f);
    }

    [TestCase]
    public void AncestorCanMaintainItselfAfterTheGlucoseCloudsDisappear()
    {
        var starts = new[] { WorldGenerationSettings.LifeOrigin.Vent, WorldGenerationSettings.LifeOrigin.Pond };
        foreach (var origin in starts)
        {
            var world = CreateWorld(origin);
            var patch = world.Map.CurrentPatch!;
            new GlucoseReductionEffect(world).OnTimePassed(1, 50000000);
            AssertThat(ProcessSystem.IsInputCompoundAvailableInBiome(Compound.Glucose, patch.Biome)).IsFalse();
            var cache = new SimulationCache(world.WorldSettings);
            var fed = cache.GetEnergyBalanceForSpecies(world.PlayerSpecies, patch.Biome);
            AssertThat(fed.FinalBalanceStationary).IsGreater(0.0f);

            // Test both local ambient values a starter can encounter in the live patch.
            var plume = MarineChemistry.Distribute(world, patch).Hydrogen;
            foreach (double concentration in new[] { plume.Background, plume.Inside })
            {
                HydrogenCycle.SetStock(patch, concentration);
                cache = new SimulationCache(world.WorldSettings);
                var local = cache.GetEnergyBalanceForSpecies(world.PlayerSpecies, patch.Biome);
                AssertThat(local.FinalBalanceStationary).IsGreater(0.0f);
            }

            HydrogenCycle.SetStock(patch, 0);
            cache = new SimulationCache(world.WorldSettings);
            var starved = cache.GetEnergyBalanceForSpecies(world.PlayerSpecies, patch.Biome);
            AssertThat(starved.FinalBalanceStationary).IsLess(0.0f);
        }
    }

    [TestCase]
    public void OnlyAcceptedProductionConsumesHydrogenAndExudesCarbon()
    {
        var world = CreateWorld(WorldGenerationSettings.LifeOrigin.Pond);
        var patch = world.Map.CurrentPatch!;
        var pressure = new AutoEvoGlobalCache(world.WorldSettings).HydrogenPressure;
        var source = ResourceSupply.Read(pressure, patch, new SimulationCache(world.WorldSettings));
        var results = new RunResults { Accounting = new PopulationAccounting() };
        double opening = HydrogenCycle.Stock(patch);
        double earned = source.Available * 0.5;
        AssertThat(earned).IsGreater(0.0);
        results.ResourceUse.Record(patch, source, earned);
        AssertThat(HydrogenCycle.Stock(patch)).IsEqual(opening);
        world.OnTimePassed(1, results);
        var ledger = results.ResourceUse.HydrogenBalances!;
        var change = ledger.Single(c => c.Patch == patch.ID);
        AssertThat(Math.Abs(ledger.Sum(c => c.Exchange))).IsLess(1e-10);
        AssertThat(change.Used).IsEqual(opening * ResourceSupply.MobileFraction * 0.5);
        AssertThat(Math.Abs(change.Closing - HydrogenCycle.Stock(patch))).IsLess(1e-7);
        AssertThat(ledger.Where(c => c.Patch != patch.ID).All(c => c.Used == 0)).IsTrue();
        var organic = results.ResourceUse.OrganicBalances!.Single(c => c.Patch == patch.ID);
        AssertThat(organic.Activity.Exuded).IsEqual(source.ExudedBiomass(earned));
    }

    [TestCase]
    public void SupplyLimitsSupportedDensityAndSurvivesSave()
    {
        var world = CreateWorld(WorldGenerationSettings.LifeOrigin.Pond);
        var patch = world.Map.CurrentPatch!;
        var species = world.PlayerSpecies;
        var source = new ResourceSupply(Compound.Hydrogen, null, 1000, 10, 1);
        var results = new RunResults();
        results.ResourceUse.Habitat.Record(patch.ID, [new HabitatBalance.Award(species, source, 1000, 0)],
            new() { [species] = new HabitatBalance.Cohort(1000, 1, 0.000015, 1000, 1000) });
        world.OnTimePassed(1, results);
        var support = patch.CurrentSnapshot.Support;
        AssertThat(support.Density).IsGreater(0.0).IsLess(1000.0);
        AssertThat(support.Hydrogen).IsGreater(0.0).IsLess(1.0);
        var file = Path.GetTempFileName();
        try
        {
            EvolutionLab.SaveWorld(world, file);
            var copy = EvolutionLab.LoadWorld(file).Map.Patches[patch.ID];
            AssertThat(copy.CurrentSnapshot.Support == support).IsTrue();
            AssertThat(copy.CurrentSnapshot.HydrogenInput).IsEqual(patch.CurrentSnapshot.HydrogenInput);
            AssertThat(copy.CurrentSnapshot.HasSpring).IsTrue();
            copy.CurrentSnapshot.HydrogenInput = 0;
            AssertThat(MarineChemistry.Sources(copy).Sites.Single().Key).IsEqual("spring");
            AssertThat(HydrogenCycle.Stock(copy)).IsEqual(HydrogenCycle.Stock(patch));
        }
        finally
        {
            File.Delete(file);
        }

        foreach (var other in world.Map.Patches.Values)
            other.CurrentSnapshot.HydrogenInput = 0;

        var again = new RunResults();
        again.ResourceUse.Habitat.Record(patch.ID, [new HabitatBalance.Award(species, source, 1000, 0)],
            new() { [species] = new HabitatBalance.Cohort(1000, 1, 0.000015, 1000, 1000) });
        world.OnTimePassed(1, again);
        AssertThat(patch.CurrentSnapshot.Support.Density).IsEqual(0.0);
    }

    private static GameWorld CreateWorld(WorldGenerationSettings.LifeOrigin origin)
    {
        var settings = new WorldGenerationSettings { Seed = 101, Origin = origin };
        return GameProperties.StartNewMicrobeGame(settings).GameWorld;
    }
}
