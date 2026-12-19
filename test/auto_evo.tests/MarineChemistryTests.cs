using System;
using System.IO;
using System.Linq;
using AutoEvo;
using GdUnit4;
using Systems;
using static GdUnit4.Assertions;

/// <summary>
///   Checks transfers, competing chemical sinks and the environmental requirements of iron oxidation.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class MarineChemistryTests
{
    [TestCase]
    public void ThermalWorkNeedsAColdReservoirAndHasOneSharedBudget()
    {
        var world = CreateWorld();
        var vent = world.Map.CurrentPatch!;
        var cache = new AutoEvoGlobalCache(world.WorldSettings);
        var pressure = cache.TemperatureCompoundPressure;
        AssertThat(vent.BiomeType == BiomeType.Vents).IsTrue();
        vent.Biome.ModifyLongTermCondition(Compound.Temperature, new BiomeCompoundProperties { Ambient = 98 });
        foreach (var patch in vent.Adjacent)
            patch.Biome.ModifyLongTermCondition(Compound.Temperature, new BiomeCompoundProperties { Ambient = 98 });

        AssertThat(pressure.GetEnergy(vent)).IsEqual(0.0f);
        foreach (var patch in vent.Adjacent)
            patch.Biome.ModifyLongTermCondition(Compound.Temperature, new BiomeCompoundProperties { Ambient = 4 });

        AssertThat(pressure.GetEnergy(vent)).IsBetween(2380.0f, 2382.0f);
        world.WorldSettings.GeologicalActivity = WorldGenerationSettings.GeologicalActivityEnum.Dormant;
        var dormant = new AutoEvoGlobalCache(world.WorldSettings);
        AssertThat(dormant.TemperatureCompoundPressure.GetEnergy(vent)).IsLess(pressure.GetEnergy(vent));
        world.WorldSettings.LAWK = true;
        AssertThat(new AutoEvoGlobalCache(world.WorldSettings).HasTemperature).IsFalse();
    }

    [TestCase]
    public void VentDischargeReachesOnlyTheConnectedOverlyingWater()
    {
        var world = CreateWorld();
        var source = world.Map.CurrentPatch!;
        source.CurrentSnapshot.OrganicMatter = new OrganicReservoir.Stock(1000, 500);
        var run = EvolutionLab.Advance(world, 123);
        var row = run.Results!.ResourceUse.OrganicBalances!.Single(b => b.Patch == source.ID);
        AssertThat(row.Lifted.Dissolved).IsGreater(0.0);
        var target = world.Map.Patches[row.Plume.Target];
        AssertThat(target.IsOceanicPatch()).IsTrue();
        AssertThat(target.Depth[1]).IsEqual(source.Depth[0]);
        AssertThat(target.Region == source.Region).IsTrue();
        AssertThat(source.Adjacent.Contains(target)).IsFalse();

        run = EvolutionLab.Advance(world, 124, disablePlumes: true);
        AssertThat(run.Results!.ResourceUse.OrganicBalances!.Any(b => b.Lifted != default)).IsFalse();
    }

    [TestCase]
    public void EventsUseTheAgeOfTheWorld()
    {
        var generation = PatchEventUtils.GenerationAt(750000000);
        AssertThat(generation).IsEqual(15.0);
        AssertThat(PatchEventUtils.GetChanceOfTriggering(generation, Constants.UPWELLING_CHANCE_DIMINISH_DURATION,
            Constants.UPWELLING_INITIAL_CHANCE, Constants.UPWELLING_FINAL_CHANCE,
            WorldGenerationSettings.GeologicalActivityEnum.Average)).IsEqual(Constants.UPWELLING_FINAL_CHANCE);
    }

    [TestCase]
    public void PrecipitationIsEquimolarAndLimitedByBothReactants()
    {
        foreach (double iron in new[] { 0.0, 0.5, 20.0 })
        {
            var water = new MarineChemistry.Water(iron, 4);
            var result = MarineChemistry.React(0, water, default, 0, false);
            AssertThat(result.Precipitated).IsBetween(0.0, Math.Min(iron, 4));
            AssertThat(result.Precipitated > 0).IsEqual(iron > 0);
            AssertThat(Math.Abs(result.Closing.Iron + result.Precipitated - iron)).IsLess(1e-8);
            AssertThat(Math.Abs(result.Closing.Sulfide + result.Lost.Sulfide + result.Precipitated - 4)).IsLess(1e-8);
            AssertThat(result.Lost.Sulfide).IsGreater(0.0);
            var oxygenated = MarineChemistry.React(0, water, default, 0.15, false);
            AssertThat(oxygenated.Closing.Sulfide).IsLess(result.Closing.Sulfide);
        }
    }

    [TestCase]
    public void MixingCannotCreateMaterialOrMoveTheSamePulseTwice()
    {
        var world = CreateWorld();
        var origin = world.Map.CurrentPatch!;
        foreach (var patch in world.Map.Patches.Values)
        {
            patch.Biome.ModifyLongTermCondition(Compound.Iron, default);
            patch.Biome.ModifyLongTermCondition(Compound.Hydrogensulfide, default);
            patch.Biome.ModifyLongTermCondition(Compound.Oxygen, default);
            patch.CurrentSnapshot.ActivePatchEvents[PatchEventTypes.Upwelling] = new PatchEventProperties();
        }

        origin.Biome.ModifyLongTermCondition(Compound.Iron, new BiomeCompoundProperties { Amount = 100, Density = 1 });
        MarineChemistry.Advance(world);

        double total = 0;
        foreach (var patch in world.Map.Patches.Values)
        {
            double stock = MarineChemistry.Stock(patch, Compound.Iron);
            total += stock;
            if (patch != origin && !origin.Adjacent.Contains(patch))
                AssertThat(stock).IsEqual(0.0);
        }

        AssertThat(Math.Abs(total - 100)).IsLess(0.0001);
        AssertThat(MarineChemistry.Stock(origin, Compound.Iron)).IsLess(100.0);
    }

    [TestCase]
    public void GlucoseDecaysInEmptyPatches()
    {
        var world = CreateWorld();
        var patch = world.Map.Patches.Values.First(p => p.SpeciesInPatch.Count == 0);
        double before = MarineChemistry.Stock(patch, Compound.Glucose);
        AssertThat(before).IsGreater(0.0);
        new GlucoseReductionEffect(world).OnTimePassed(1, 50000000);
        AssertThat(MarineChemistry.Stock(patch, Compound.Glucose)).IsEqual(0.0);
    }

    [TestCase]
    public void PrimordialSugarHasOneShortGracePeriodOnlyOnEasierSettings()
    {
        double turn = Constants.EDITOR_TIME_JUMP_MILLION_YEARS * 1000000.0;
        AssertThat(GlucoseReductionEffect.RetentionAfterJump(0.8f, turn)).IsEqual(0.0f);
        AssertThat(GlucoseReductionEffect.RetentionAfterJump(0.5f, turn)).IsEqual(0.0f);
        AssertThat(GlucoseReductionEffect.RetentionAfterJump(0.9f, turn)).IsBetween(0.49f, 0.51f);
        AssertThat(GlucoseReductionEffect.RetentionAfterJump(0.95f, 2 * turn)).IsEqual(0.0f);
        AssertThat(GlucoseReductionEffect.RetentionAfterJump(1, 2 * turn)).IsEqual(1.0f);
    }

    [TestCase]
    public void GlucoseDisappearsAcrossTheMapAfterUptakeAndStaysAbsent()
    {
        var world = CreateWorld();
        for (int i = 0; i < 3; ++i)
        {
            world.OnTimePassed(1, new RunResults());
            foreach (var patch in world.Map.Patches.Values)
                AssertThat(MarineChemistry.Stock(patch, Compound.Glucose)).IsEqual(0.0);
        }
    }

    [TestCase]
    public void ExhaustedCloudDoesNotSupplyGlucoseButOrganicFoodStillWorks()
    {
        var world = CreateWorld();
        var patch = world.Map.CurrentPatch!;
        var cell = (MicrobeSpecies)world.PlayerSpecies;
        var glucose = SimulationParameters.GetCompound(Compound.Glucose);
        var atp = SimulationParameters.GetCompound(Compound.ATP);
        AssertThat(ProcessSystem.IsInputCompoundAvailableInBiome(Compound.Glucose, patch.Biome)).IsTrue();

        new GlucoseReductionEffect(world).OnTimePassed(1, 50000000);
        var cache = new SimulationCache(world.WorldSettings);
        AssertThat(patch.GetTotalChunkCompoundAmount(Compound.Glucose)).IsEqual(0.0f);
        AssertThat(ProcessSystem.IsInputCompoundAvailableInBiome(Compound.Glucose, patch.Biome)).IsFalse();
        AssertThat(cache.GetCompoundGeneratedFrom(glucose, atp, cell, patch.Biome)).IsEqual(0.0f);
        AssertThat(cache.GetCatabolicCapacity(cell, patch.Biome)).IsGreater(0.0f);

        cell.Morphology = cell.Morphology with { OrganicShare = 5 };
        cell.OnEdited();
        patch.CurrentSnapshot.OrganicMatter = new OrganicReservoir.Stock(100, 0);
        cache = new SimulationCache(world.WorldSettings);
        AssertThat(new DissolvedOrganicPressure().Score(cell, patch, cache)).IsGreater(0.0f);
        AssertThat(new MetabolicStabilityPressure(1).Score(cell, patch, cache)).IsGreater(0.0f);
    }

    [TestCase(101)]
    [TestCase(108)]
    public void SurfaceControlPlacesTheSameAncestorInOpenWater(int seed)
    {
        var settings = new WorldGenerationSettings
        {
            Seed = seed,
            Origin = WorldGenerationSettings.LifeOrigin.Panspermia,
            PreferSunlitWater = true,
        };
        var world = GameProperties.StartNewMicrobeGame(settings).GameWorld;
        var patch = world.Map.CurrentPatch!;
        AssertThat(patch.BiomeType is BiomeType.Epipelagic or BiomeType.IceShelf).IsTrue();
        AssertThat(patch.GetSpeciesSimulationPopulation(world.PlayerSpecies))
            .IsEqual((long)Constants.INITIAL_SPECIES_POPULATION);
    }

    [TestCase]
    public void LegacyFadeExperimentKeepsItsOwnSugarSchedule()
    {
        var world = CreateWorld();
        var results = new RunResults();
        results.ResourceUse.UseLegacyGlucoseDecay = true;
        world.OnTimePassed(1, results);
        AssertThat(MarineChemistry.Stock(world.Map.CurrentPatch!, Compound.Glucose)).IsGreater(0.0);
    }

    [TestCase]
    public void RemovingAmbientSugarDoesNotEraseOtherCloudChannels()
    {
        var plane = new CompoundCloudPlane
        {
            Compounds = [Compound.Phosphates, Compound.Glucose, Compound.Ammonia, Compound.Iron],
            Density = [new System.Numerics.Vector4(1, 2, 3, 4)],
            OldDensity = [new System.Numerics.Vector4(5, 6, 7, 8)],
        };

        try
        {
            plane.ScaleCompound(Compound.Glucose, 0);
            AssertThat(plane.Density[0]).IsEqual(new System.Numerics.Vector4(1, 0, 3, 4));
            AssertThat(plane.OldDensity[0]).IsEqual(new System.Numerics.Vector4(5, 0, 7, 8));
        }
        finally
        {
            plane.Free();
        }
    }

    [TestCase]
    public void IronOxidationNeedsOxygen()
    {
        var patch = CreateWorld().Map.CurrentPatch!;
        foreach (var name in new[] { "ferrosynthesis", "iron_chemolithoautotrophy" })
        {
            var process = SimulationParameters.Instance.GetBioProcess(name);
            patch.Biome.ModifyLongTermCondition(Compound.Oxygen, default);
            AssertThat(ProcessSystem.CalculateEnvironmentalSpeedFactor(process, patch.Biome,
                CompoundAmountType.Biome)).IsEqual(0.0f);
            patch.Biome.ModifyLongTermCondition(Compound.Oxygen, new BiomeCompoundProperties { Ambient = 0.1f });
            AssertThat(ProcessSystem.CalculateEnvironmentalSpeedFactor(process, patch.Biome,
                CompoundAmountType.Biome)).IsGreater(0.0f);
        }
    }

    [TestCase]
    public void MineralAccountingSurvivesReload()
    {
        var world = CreateWorld();
        var results = new RunResults { Accounting = new PopulationAccounting() };
        world.OnTimePassed(1, results);
        var balances = results.ResourceUse.MineralBalances!;
        AssertThat(balances.Count).IsEqual(world.Map.Patches.Count);
        AssertThat(Math.Abs(balances.Sum(b => b.Exchange.Iron))).IsLess(1e-8);
        AssertThat(Math.Abs(balances.Sum(b => b.Exchange.Sulfide))).IsLess(1e-8);

        var file = Path.GetTempFileName();
        try
        {
            EvolutionLab.SaveWorld(world, file);
            var restored = EvolutionLab.LoadWorld(file);
            foreach (var entry in balances)
            {
                var patch = restored.Map.Patches[entry.Patch];
                AssertThat(Math.Abs(MarineChemistry.Stock(patch, Compound.Iron) - entry.Closing.Iron)).IsLess(0.0001);
                AssertThat(Math.Abs(MarineChemistry.Stock(patch, Compound.Hydrogensulfide) - entry.Closing.Sulfide))
                    .IsLess(0.0001);
            }
        }
        finally
        {
            File.Delete(file);
        }
    }

    private static GameWorld CreateWorld()
    {
        return GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 }).GameWorld;
    }
}
