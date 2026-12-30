using System;
using System.Collections.Generic;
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
    public void VentHabitatsShareOneChimneyFieldAndHaveDifferentWater()
    {
        var world = CreateWorld();
        var patch = world.Map.CurrentPatch!;
        var profile = MarineChemistry.Sources(patch);
        var outlet = profile.Sites.Single();
        AssertThat(outlet.Key).IsEqual("hydrothermalVent");
        AssertThat(outlet.Value.SourcesPerScreen).IsEqualApprox(5.0427824, 1e-12);
        AssertThat(profile.Renewal).IsEqualApprox(0.01, 1e-12);
        AssertThat(profile.Hydrogen).IsEqualApprox(0.12, 1e-12);
        AssertThat(profile.Input.Phosphate).IsEqualApprox(0.00115, 1e-12);
        var live = MarineChemistry.Distribute(world, patch);
        AssertThat(live.Hydrogen.Coverage).IsEqualApprox(0.1, 1e-12);
        AssertThat(live.Ammonia.Coverage).IsEqualApprox(0.1, 1e-12);
        AssertThat(live.Iron.Coverage).IsEqualApprox(0.1, 1e-12);
        AssertThat(live.Sulfide.Coverage).IsEqualApprox(0.1, 1e-12);
        AssertThat(live.Phosphate.Coverage).IsEqual(0.0);

        var habitats = HabitatResources.Partition(world, patch);
        var background = habitats.Single(h => h.Name == null);
        var black = habitats.Single(h => h.Name == "blackSmoker");
        var alkaline = habitats.Single(h => h.Name == "alkalineVent");
        var diffuse = habitats.Single(h => h.Name == "diffuseVent");
        AssertThat(background.Area).IsEqualApprox(0.949572176, 1e-12);
        AssertThat(black.Area).IsEqual(0.01);
        AssertThat(alkaline.Area).IsEqual(0.01);
        AssertThat(diffuse.Area).IsEqualApprox(0.030427824, 1e-12);
        AssertThat(background.Temperature).IsEqual(4.0f);
        AssertThat(black.Temperature).IsGreater(alkaline.Temperature);
        AssertThat(alkaline.Temperature).IsGreater(diffuse.Temperature);
        AssertThat(black.Ph).IsLess(diffuse.Ph);
        AssertThat(alkaline.Ph).IsGreater(background.Ph);
        AssertThat(alkaline.Water[Compound.Hydrogen].Concentration)
            .IsGreater(black.Water[Compound.Hydrogen].Concentration);
        AssertThat(black.Water[Compound.Hydrogensulfide].Concentration)
            .IsGreater(diffuse.Water[Compound.Hydrogensulfide].Concentration);
        AssertThat(alkaline.Water[Compound.Iron].Concentration).IsEqual(background.Water[Compound.Iron].Concentration);
        AssertThat(black.Water[Compound.Phosphates].Input).IsEqual(0.0);
        AssertThat(diffuse.Water[Compound.Phosphates].Concentration)
            .IsGreater(background.Water[Compound.Phosphates].Concentration);
        AssertThat(patch.Biome.GetCompound(Compound.Temperature, CompoundAmountType.Biome).Ambient).IsEqual(98.0f);
    }

    [TestCase]
    public void LocalInventoriesInputsAndDailyBudgetsReconcileAcrossTheMap()
    {
        var world = CreateWorld();
        var patches = world.Map.Patches.Values.OrderBy(p => p.ID).ToArray();
        var water = new HabitatWater(world, patches, true);
        var occupied = patches.Select(_ => true).ToArray();
        var supply = HabitatResources.Compounds.ToDictionary(c => c, c => water.DailyFlux(c, patches, occupied));
        for (int i = 0; i < patches.Length; ++i)
        {
            var patch = patches[i];
            var rates = MarineChemistry.Describe(world, patch, MarineChemistry.Read(patch) *
                MarineChemistry.MicromolarPerUnit);
            var available = supply.ToDictionary(s => s.Key, s => s.Value[i]);
            var habitats = HabitatResources.Partition(world, patch);
            AssertThat(habitats.Sum(h => h.Area)).IsEqualApprox(1.0, 1e-12);
            AssertThat(habitats.All(h => h.Area > 0)).IsTrue();
            if (patch.BiomeType == BiomeType.Epipelagic)
                AssertThat(habitats.Single().Area).IsEqual(1.0);

            if (patch.BiomeType == BiomeType.Tidepool)
            {
                var local = habitats.Single(h => h.Name != null);
                AssertThat(local.Name!).IsEqual(patch.CurrentSnapshot.HasSpring ? "spring" : "runoffPocket");
                AssertThat(local.Ph).IsEqual(patch.Biome.Ph);
                AssertThat(local.Temperature)
                    .IsEqual(patch.Biome.GetCompound(Compound.Temperature, CompoundAmountType.Biome).Ambient);
            }

            foreach (var compound in HabitatResources.Compounds)
            {
                double mean = compound == Compound.Hydrogen ? HydrogenCycle.Stock(patch) :
                    MarineChemistry.Stock(patch, compound) * MarineChemistry.MicromolarPerUnit;
                double input = compound == Compound.Hydrogen ? patch.CurrentSnapshot.HydrogenInput :
                    rates.Source.Input.Amount(compound);
                AssertThat(habitats.Sum(h => h.Area * h.Water[compound].Concentration)).IsEqualApprox(mean, 1e-10);
                AssertThat(habitats.Sum(h => h.Area * h.Water[compound].Input)).IsEqualApprox(input, 1e-12);
                AssertThat(habitats.Sum(h => h.Area * h.Water[compound].Enrichment * available[compound]))
                    .IsEqualApprox(available[compound], 1e-12);
                double exposure = compound is Compound.Ammonia or Compound.Phosphates ?
                    1 : ResourceSupply.MobileFraction;
                foreach (var habitat in habitats)
                {
                    var pool = habitat.Water[compound];
                    AssertThat(pool.Enrichment * available[compound])
                        .IsBetween(0.0, pool.Concentration * exposure + 1e-10);
                }
            }
        }
    }

    [TestCase]
    public void PhosphateInputCannotReplaceDepletedOpeningStockOrBypassDisabledSources()
    {
        var world = CreateWorld();
        var patch = world.Map.CurrentPatch!;
        MarineChemistry.SetStock(patch, Compound.Phosphates, 0);
        var habitats = HabitatResources.Partition(world, patch);
        AssertThat(habitats.All(h => h.Water[Compound.Phosphates].Concentration == 0)).IsTrue();
        AssertThat(habitats.Single(h => h.Name == "diffuseVent").Water[Compound.Phosphates].Input).IsGreater(0.0);

        MarineChemistry.SetStock(patch, Compound.Phosphates, 1);
        world.WorldSettings.PhosphatesLevel = WorldGenerationSettings.CompoundLevel.None;
        foreach (var habitat in HabitatResources.Partition(world, patch))
        {
            var phosphate = habitat.Water[Compound.Phosphates];
            AssertThat(phosphate.Input).IsEqual(0.0);
            AssertThat(phosphate.Concentration).IsEqualApprox(MarineChemistry.MicromolarPerUnit, 1e-6);
        }
    }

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
            var result = React(water);
            AssertThat(result.Precipitated).IsBetween(0.0, Math.Min(iron, 4));
            AssertThat(result.Precipitated > 0).IsEqual(iron > 0);
            AssertThat(Math.Abs(result.Closing.Iron + result.Lost.Iron + result.Precipitated - iron)).IsLess(1e-8);
            AssertThat(Math.Abs(result.Closing.Sulfide + result.Lost.Sulfide + result.Precipitated - 4)).IsLess(1e-8);
            AssertThat(result.Lost.Sulfide).IsGreater(0.0);
            var oxygenated = React(water, 0.15);
            AssertThat(oxygenated.Closing.Sulfide).IsLess(result.Closing.Sulfide);
        }
    }

    [TestCase]
    public void OpenWaterConcentrationsExcludeSolidDeposits()
    {
        var world = CreateWorld();
        var ocean = world.Map.Patches.Values.First(p => p.BiomeType == BiomeType.Epipelagic);
        var vent = world.Map.CurrentPatch!;
        var water = MarineChemistry.Read(ocean) * MarineChemistry.MicromolarPerUnit;
        AssertThat(water.Iron).IsBetween(49.67, 49.69);
        AssertThat(water.Sulfide).IsBetween(0.0, 1e-10);
        AssertThat(water.Ammonia).IsBetween(8.23, 8.25);
        AssertThat(water.Phosphate).IsBetween(0.163, 0.164);
        var opening = MarineChemistry.Read(vent) * MarineChemistry.MicromolarPerUnit;
        AssertThat(opening.Iron).IsBetween(382.74, 382.75);
        AssertThat(opening.Sulfide).IsBetween(1.35, 1.36);
        AssertThat(opening.Ammonia).IsBetween(49.78, 49.79);
        AssertThat(opening.Phosphate).IsBetween(0.114, 0.116);

        // Without biology the coupled opening should already balance one day of losses and imports.
        MarineChemistry.Advance(world);
        var closing = MarineChemistry.Read(vent) * MarineChemistry.MicromolarPerUnit;
        AssertThat(closing.Iron).IsEqualApprox(opening.Iron, 0.00005);
        AssertThat(closing.Sulfide).IsEqualApprox(opening.Sulfide, 1e-6);
        AssertThat(closing.Ammonia).IsEqualApprox(opening.Ammonia, 1e-5);
        AssertThat(closing.Phosphate).IsEqualApprox(opening.Phosphate, 1e-7);
    }

    [TestCase]
    public void DissolvedNutrientsRespondToAirContactAndIronOxidation()
    {
        var water = new MarineChemistry.Water(20, 0, 6, 0.02);
        var deep = React(water);
        var acidic = React(water, ph: 6.6);
        var alkaline = React(water, ph: 8.1);
        var oxic = React(water, 0.2);
        AssertThat(deep.Lost.Ammonia).IsEqualApprox(0.00006, 1e-10);
        AssertThat(acidic.Lost.Ammonia).IsGreater(0.0);
        AssertThat(alkaline.Lost.Ammonia).IsGreater(acidic.Lost.Ammonia);
        AssertThat(deep.Lost.Phosphate).IsEqualApprox(0.00000002, 1e-12);
        AssertThat(oxic.Lost.Phosphate).IsGreater(deep.Lost.Phosphate);
        AssertThat(oxic.Closing.Phosphate).IsGreater(0.0);
        AssertThat(oxic.Lost.Phosphate + oxic.Closing.Phosphate).IsEqual(water.Phosphate);
    }

    [TestCase]
    public void AbioticNitrogenRecoveryRequiresAnActiveSource()
    {
        var world = CreateWorld();
        var vent = world.Map.CurrentPatch!;
        foreach (var patch in world.Map.Patches.Values)
            patch.Biome.ModifyLongTermCondition(Compound.Ammonia, default);

        world.WorldSettings.AmmoniaLevel = WorldGenerationSettings.CompoundLevel.None;
        MarineChemistry.Advance(world);
        MarineChemistry.AddRunoff(world, vent, Compound.Ammonia, 1);
        AssertThat(MarineChemistry.Stock(vent, Compound.Ammonia)).IsEqual(0.0);
        world.WorldSettings.AmmoniaLevel = WorldGenerationSettings.CompoundLevel.Average;
        world.WorldSettings.GeologicalActivity = WorldGenerationSettings.GeologicalActivityEnum.Dormant;
        MarineChemistry.Advance(world);
        AssertThat(MarineChemistry.Stock(vent, Compound.Ammonia)).IsEqual(0.0);
        world.WorldSettings.GeologicalActivity = WorldGenerationSettings.GeologicalActivityEnum.Average;
        MarineChemistry.Advance(world);
        AssertThat(MarineChemistry.Stock(vent, Compound.Ammonia)).IsBetween(0.0999, 0.1001);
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

        world.WorldSettings.IronLevel = WorldGenerationSettings.CompoundLevel.None;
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

        AssertThat(Math.Abs(total - 100 * (1 - 0.01001))).IsLess(0.0001);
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

        // Isolate glycolysis from glucose produced by the ancestral carbon fixation pathway.
        HydrogenCycle.SetStock(patch, 0);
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
            .IsEqual(Constants.INITIAL_SPECIES_POPULATION);
        AssertThat(world.PlayerSpecies.Population)
            .IsEqual(Constants.INITIAL_SPECIES_POPULATION / world.Map.Patches.Count);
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
    public void SystemsPayForExpressedMachineryInBothBalances()
    {
        var world = CreateWorld();
        SetGlycolyticAncestor(world);
        var patch = world.Map.CurrentPatch!;
        var cell = ((MicrobeSpecies)world.PlayerSpecies).Clone(true);
        var pathway = SimulationParameters.Instance.GetOrganelleType("acetogenesis");
        var upgrades = new OrganelleUpgrades();
        upgrades.SetSlider(pathway.ExpressionSlider!, 3);
        var location = new Hex(1, 0);
        cell.Organelles.Add(new OrganelleTemplate(pathway, location, 0) { ModifiableUpgrades = upgrades });
        cell.OnEdited();

        var layout = new OrganelleLayout<PlacedOrganelle>();
        layout.SetBacterialShape(cell.Morphology);
        layout.Add(new PlacedOrganelle(cell.Organelles[0].Definition, new Hex(0, 0), 0, null));
        layout.Add(new PlacedOrganelle(pathway, location, 0, upgrades));
        var demand = Components.OrganelleContainerHelpers.CalculateMaintenance(layout);
        float turnover = BacterialPhysiology.Demand(pathway, 1).Enzymes * 1.2f;
        AssertThat(demand.ProteinTurnover).IsEqualApprox(0.10f + turnover, 0.00001f);
        AssertThat(demand.Total).IsEqualApprox(1 + turnover, 0.00001f);
        var balance = new SimulationCache(world.WorldSettings).GetEnergyBalanceForSpecies(cell, patch.Biome);
        AssertThat(balance.Maintenance.Base).IsEqual(demand);
        AssertThat(balance.BaseMovement).IsEqual(Constants.BASE_MOVEMENT_ATP_COST);
        var ancestor = new SimulationCache(world.WorldSettings).GetEnergyBalanceForSpecies(world.PlayerSpecies,
            patch.Biome);
        AssertThat(demand with { ProteinTurnover = 0 }).IsEqual(ancestor.Maintenance.Base with { ProteinTurnover = 0 });
        AssertThat(balance.Osmoregulation).IsEqualApprox(ancestor.Osmoregulation * demand.Total, 0.0001f);
        AssertThat(layout.HexCount).IsEqual(2);
    }

    [TestCase]
    public void WildIronRequiresLightAndDissolvedIronInTheSamePatch()
    {
        var world = CreateWorld();
        var cell = ((MicrobeSpecies)world.PlayerSpecies).Clone(true);
        var patch = world.Map.Patches.Values.First(p => p.BiomeType == BiomeType.Epipelagic);
        var vent = world.Map.CurrentPatch!;
        vent.Biome.ModifyLongTermCondition(Compound.Sunlight, default);
        var iron = new BiomeCompoundProperties { Density = 0.2f, Amount = 1 };
        vent.Biome.ModifyLongTermCondition(Compound.Iron, iron);
        patch.Biome.ModifyLongTermCondition(Compound.Iron, default);
        AssertThat(ModifyExistingSpecies.DevelopPhototrophy(cell, vent, 100, true, out _)).IsNull();
        var pump = ModifyExistingSpecies.DevelopPhototrophy(cell, patch, 100, true, out _)!;
        AssertThat(pump.Organelles[^1].Definition.Innovation == PhototrophicPathway.Pump).IsTrue();
        patch.Biome.ModifyLongTermCondition(Compound.Iron, iron);
        var candidate = ModifyExistingSpecies.DevelopPhototrophy(cell, patch, 100, true, out _)!;
        AssertThat(candidate.Organelles[^1].Definition.Innovation == PhototrophicPathway.Iron).IsTrue();
    }

    [TestCase]
    public void IronLimitedPhotosystemsReturnUnusedLightToOxygenicProducers()
    {
        var world = CreateWorld();
        var iron = world.PlayerSpecies;
        var mixed = (Species)iron.Clone();
        var oxygenic = (Species)iron.Clone();
        var claims = new System.Collections.Generic.List<ResourceCompetition.Claim>
        {
            new(iron, 1, 1, 100, IronFraction: 1),
            new(mixed, 1, 1, 100, IronFraction: 0.5),
            new(oxygenic, 1, 1, 100),
        };

        ResourceCompetition.Distribute(claims, 90, 3);
        ResourceCompetition.LimitIron(claims, 90, 3, 9);
        AssertThat(claims.Sum(c => c.IronEnergy)).IsEqual(9.0);
        AssertThat(claims.Sum(c => c.Energy)).IsEqual(90.0f);
        AssertThat(claims.Single(c => c.Species == iron).Energy).IsEqual(6.0f);
        AssertThat(claims.Single(c => c.Species == mixed).IronEnergy).IsEqual(3.0);
        AssertThat(claims.Single(c => c.Species == oxygenic).Energy).IsEqual(42.0f);
    }

    [TestCase]
    public void OnlyCommittedIronProductionPrecipitatesAndSurvivesReload()
    {
        var world = CreateWorld();
        var patch = world.Map.Patches.Values.First(p => p.BiomeType == BiomeType.Epipelagic);
        var results = new RunResults { Accounting = new PopulationAccounting() };
        double before = MarineChemistry.Stock(patch, Compound.Iron);
        var light = new ResourceSupply(Compound.Sunlight, null, 400, 0, 0);
        var dissolved = new ResourceSupply(Compound.Iron, null, 100, before, 0.3);
        results.ResourceUse.Record(patch, light, 400, 250);
        results.ResourceUse.Record(patch, dissolved, 50);
        AssertThat(patch.CurrentSnapshot.FerricPrecipitate).IsEqual(0.0);
        AssertThat(MarineChemistry.Stock(patch, Compound.Iron)).IsEqual(before);
        world.OnTimePassed(1, results);
        var change = results.ResourceUse.Changes!.Single(c =>
            c.Patch == patch.ID && c.Compound == "Iron" && c.Chunk == null);
        AssertThat(change.Consumed).IsEqual(0.4);
        AssertThat(patch.CurrentSnapshot.FerricPrecipitate).IsEqual(0.25);
        var copy = (PatchSnapshot)patch.CurrentSnapshot.Clone();
        var file = Path.GetTempFileName();
        try
        {
            EvolutionLab.SaveWorld(world, file);
            var loaded = EvolutionLab.LoadWorld(file);
            var current = loaded.Map.Patches[patch.ID].CurrentSnapshot;
            AssertThat(current.FerricPrecipitate).IsEqual(0.25);
            AssertThat(current.ReactiveFerric).IsEqual(2.0);
            AssertThat(current.ReactiveFerric).IsEqual(copy.ReactiveFerric);
            loaded.OnTimePassed(1, new RunResults());
            AssertThat(loaded.Map.Patches[patch.ID].CurrentSnapshot.FerricPrecipitate).IsEqual(0.0);
            AssertThat(copy.FerricPrecipitate).IsEqual(0.25);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [TestCase]
    public void LabForagersKeepTheOriginalCensusAndRequireNewFixation()
    {
        var scenarios = new[] { "SunlitForager", "SunlitPump", "SunlitRedox" };
        foreach (var scenario in scenarios)
        {
            var world = CreateWorld();
            var patch = world.Map.CurrentPatch!;
            double opening = patch.GetSpeciesSimulationPopulation(world.PlayerSpecies);
            EvolutionCalibration.SeedForager(world, scenario);
            var forager = (MicrobeSpecies)patch.SpeciesInPatch.Keys.Single(s => !s.PlayerSpecies);
            AssertThat(patch.GetSpeciesDensity(forager)).IsEqual(opening / 4);
            AssertThat(world.PlayerSpecies.Population + forager.Population).IsEqual(opening / world.Map.Patches.Count);
            AssertThat(forager.Organelles.Any(o => o.Definition.Innovation == PhototrophicPathway.Iron)).IsFalse();
            bool redox = scenario == "SunlitRedox";
            var pump = forager.Organelles.SingleOrDefault(o => o.Definition.InternalName == "rhodopsin");
            AssertThat(pump != null).IsEqual(scenario != "SunlitForager");
            AssertThat(forager.Organelles.Any(o => o.Definition.InternalName == "rusticyanin")).IsEqual(redox);
        }
    }

    [TestCase]
    public void FixationSharesSurplusAtpAfterOtherCosts()
    {
        // Two reactions together need 4 ATP. Non-fixation costs account for another 3.
        AssertThat(ReproductionCompoundPressure.SupportedOutput(2, 4, 3, 7)).IsEqual(0.0f);
        AssertThat(ReproductionCompoundPressure.SupportedOutput(2, 4, 5, 7)).IsEqual(1.0f);
        AssertThat(ReproductionCompoundPressure.SupportedOutput(2, 4, 9, 7)).IsEqual(2.0f);
    }

    [TestCase]
    public void NitrogenFixationDependsOnEquipmentAndAvailableNitrogen()
    {
        var world = CreateWorld();
        var patch = world.Map.CurrentPatch!;
        var cell = ((MicrobeSpecies)world.PlayerSpecies).Clone(true);
        patch.Biome.ModifyLongTermCondition(Compound.Nitrogen, new BiomeCompoundProperties { Ambient = 1 });
        AssertThat(Rate()).IsEqual(0.0f);
        var definition = SimulationParameters.Instance.GetOrganelleType("nitrogenase");
        var system = new OrganelleTemplate(definition, new Hex(0, 0), 0);
        AssertThat(BacterialSystemLayout.FindSpace(cell.Organelles, system)).IsTrue();
        cell.Organelles.Add(system);
        cell.OnEdited();
        AssertThat(Rate()).IsGreater(0.0f);
        patch.Biome.ModifyLongTermCondition(Compound.Nitrogen, default);
        AssertThat(Rate()).IsEqual(0.0f);

        float Rate()
        {
            return ReproductionCompoundPressure.FeasibleAmmonia(cell, patch, new SimulationCache(world.WorldSettings));
        }
    }

    [TestCase(BacterialForm.Coccus, BacterialForm.Pear, 0)]
    [TestCase(BacterialForm.Coccus, BacterialForm.Disc, 10)]
    [TestCase(BacterialForm.Disc, BacterialForm.Triangle, 0)]
    [TestCase(BacterialForm.Disc, BacterialForm.Square, 0)]
    public void CrowdedPhototrophCanEnterANicheByChangingForm(BacterialForm original, BacterialForm target,
        int organicShare)
    {
        var settings = new WorldGenerationSettings
        {
            Seed = 101,
            Origin = WorldGenerationSettings.LifeOrigin.Panspermia,
            PreferSunlitWater = true,
        };
        var world = GameProperties.StartNewMicrobeGame(settings).GameWorld;
        EvolutionCalibration.SeedForager(world, "SunlitForager");
        var patch = world.Map.CurrentPatch!;
        var parent = patch.SpeciesInPatch.Keys.OfType<MicrobeSpecies>().Single(s => !s.PlayerSpecies);
        parent.Morphology = new MorphologySettings(0, 0, 0, 100, OrganicShare: organicShare).ChangeForm(original);
        foreach (var name in new[] { "chromatophore", "rhodopsin" })
        {
            var definition = SimulationParameters.Instance.GetOrganelleType(name);
            var slider = definition.ExpressionSlider!;
            var upgrades = new OrganelleUpgrades();
            upgrades.SetSlider(slider, slider.Max);
            var system = new OrganelleTemplate(definition, default, 0) { ModifiableUpgrades = upgrades };
            AssertThat(BacterialSystemLayout.FindSpace(parent.Organelles, system)).IsTrue();
            parent.Organelles.Add(system);
        }

        parent.ModifiableBehaviour.Activity = 0;
        parent.OnEdited();
        var cache = new SimulationCache(settings);
        var strategy = new GeneralAvoidPredationSelectionPressure.ChangeBacterialDimensions();
        var choices = strategy.MutationsOf(parent, MorphologySettings.FormCost, settings.LAWK, new Random(101),
            patch.Biome, cache)!;
        var candidate = choices.Select(v => (MicrobeSpecies)v.Species).Single(s => s.Morphology.Form == target);

        // Isolate this one mutation from the rest of the shortlist. Admission still uses the full patch tree.
        var generate = new GenerateMiche(patch, cache, world.AutoEvoGlobalCache);
        var tree = generate.PopulateMiche(generate.GenerateMicheTree(world.AutoEvoGlobalCache));
        candidate.OnAttemptedInAutoEvo(true, false);
        AssertThat(candidate.Morphology.RelativeVolume).IsEqual(parent.Morphology.RelativeVolume);
        AssertThat(candidate.Physiology.ProteinLoad).IsEqual(parent.Physiology.ProteinLoad);
        AssertThat(candidate.Physiology.MembraneLoad).IsLess(parent.Physiology.MembraneLoad);
        AssertThat(tree.InsertSpecies(candidate, patch, null, cache, false, new Miche.InsertWorkingMemory())).IsTrue();
    }

    // With a wall the pump wins a niche directly. Without it the parent is displaced, and
    // even after restoration the surviving sibling prevents a second grant to the pump.
    [TestCase(103, 100, -41, false, "reference")]
    [TestCase(103, 100, -41, false, "founders")]
    [TestCase(103, 100, -41, true, "reference")]
    [TestCase(103, 100, -41, true, "founders")]
    [TestCase(104, 200, -41, false, "reference")]
    [TestCase(104, 200, -41, false, "founders")]
    [TestCase(104, 200, -41, true, "reference")]
    [TestCase(104, 200, -41, true, "founders")]
    [TestCase(101, 200, -47, false, "reference")]
    [TestCase(101, 200, -47, false, "founders")]
    [TestCase(101, 200, -47, true, "reference")]
    [TestCase(101, 200, -47, true, "founders")]
    [TestCase(101, 200, -41, false, "reference")]
    [TestCase(101, 200, -41, false, "founders")]
    [TestCase(101, 200, -41, true, "reference")]
    [TestCase(101, 200, -41, true, "founders")]
    [TestCase(102, 25, -41, false, "reference")]
    [TestCase(102, 25, -41, false, "founders")]
    public void RestoredDonorCannotAlsoFundAPumpWhenItsSiblingWins(int worldSeed, int density, int volumeChange,
        bool keepWall, string treatment)
    {
        var world = CreateUnrestrictedSunlitWorld(worldSeed);

        // Reproduce the original glycolytic donor competition without a second primary energy source.
        SetGlycolyticAncestor(world, keepWall);
        foreach (var site in world.Map.Patches.Values)
        {
            HydrogenCycle.SetStock(site, 0);
            site.CurrentSnapshot.HydrogenInput = 0;
        }

        EvolutionCalibration.SeedForager(world, "SunlitForager");
        var patch = world.Map.CurrentPatch!;

        // Isolate pump admission from iron and the trace sulfide now imported from distant vents.
        MarineChemistry.SetStock(patch, Compound.Iron, 0);
        MarineChemistry.SetStock(patch, Compound.Hydrogensulfide, 0);

        // Limit glycolysis through cytoplasm volume so the pump has to retry admission.
        var carrier = patch.SpeciesInPatch.Keys.OfType<MicrobeSpecies>().Single(s => !s.PlayerSpecies);
        carrier.Morphology = carrier.Morphology with { VolumeChange = volumeChange };
        carrier.OnEdited();

        // A larger donor raises the quarter-share threshold for the provisional winner.
        patch.UpdateSpeciesSimulationPopulation(carrier, density);

        var seed = WorldSeed.Derive(world.WorldSettings.Seed, WorldSeed.Domain.AutoEvoModifySpecies, 1);
        var run = EvolutionLab.Advance(world, seed, disableThermosynthesis: true, treatment: treatment,
            dynamics: "both");
        var accounting = run.Results!.Accounting!;
        var trial = accounting.PhototrophyTrials.Single(t => t.Patch == patch.ID);
        AssertThat(accounting.PhotosystemTrials.Any(t => t.Patch == patch.ID && t.Won)).IsTrue();
        AssertThat(trial.Minority).IsFalse();
        AssertThat(trial.MinorityDecision).IsEqual(keepWall ? "WonNiche" : "ParentDisplaced");
        AssertThat(trial.Won).IsEqual(keepWall);
        if (!keepWall && treatment == "founders")
        {
            AssertThat(trial.RetryDecision).IsEqual("SiblingWon");
        }
        else
        {
            AssertThat(trial.RetryDecision).IsNull();
        }
    }

    [TestCase("SunlitForager", false)]
    [TestCase("SunlitPump", false)]
    [TestCase("SunlitRedox", true)]
    public void IronFixationIsOfferedIndependentlyOfTheParentsProteins(string scenario, bool expressed)
    {
        var world = CreateUnrestrictedSunlitWorld(101);
        EvolutionCalibration.SeedForager(world, scenario);
        var patch = world.Map.CurrentPatch!;
        var cell = (MicrobeSpecies)patch.SpeciesInPatch.Keys.Single(s => !s.PlayerSpecies);
        var protein = cell.Organelles.SingleOrDefault(o => o.Definition.InternalName == "rusticyanin");
        AssertThat(protein != null).IsEqual(expressed);
        var iron = SimulationParameters.Instance.GetOrganelleType("photoferrotrophy");
        AssertThat(iron.MeetsPatchRequirements(patch.Biome)).IsTrue();
        var candidate = ModifyExistingSpecies.DevelopPhototrophy(cell, patch, 100, true, out _)!;
        AssertThat(candidate.Organelles.Single(o => o.Definition == iron).Upgrades).IsNull();
        AssertThat(world.GenerationHistory[0].AllSpeciesData[cell.ID].Population).IsEqual(cell.Population);
        AssertThat(cell.Population + world.PlayerSpecies.Population)
            .IsEqual(Constants.INITIAL_SPECIES_POPULATION / world.Map.Patches.Count);

        var run = EvolutionLab.Advance(world, 123, disableThermosynthesis: true, dynamics: "both");
        var trial = run.Results!.Accounting!.PhototrophyTrials.Single(t => t.Patch == patch.ID);
        AssertThat(trial.Competition!.ParentRedox).IsEqual(expressed);
        AssertThat(trial.Competition.CandidateRedox).IsEqual(expressed);
        AssertThat(trial.Competition.ParentPump).IsEqual(scenario != "SunlitForager");
        AssertThat(trial.Fixation).IsTrue();
    }

    [TestCase]
    public void WildOxygenicMutationRequiresCurrentLightButNoPumpOrIron()
    {
        var world = CreateWorld();
        var patch = world.Map.Patches.Values.First(p => p.BiomeType == BiomeType.Epipelagic);
        patch.Biome.ModifyLongTermCondition(Compound.Iron, default);
        var cell = ((MicrobeSpecies)world.PlayerSpecies).Clone(true);
        var strategy = new AddOrganelleAnywhere(o => o.InternalName == "chromatophore");
        var random = new Random(103);
        var dark = world.Map.CurrentPatch!.Biome;
        dark.ModifyLongTermCondition(Compound.Sunlight, default);
        AssertThat(strategy.GenerateOrganelleAdditionMutants(cell, 100, true, random, dark,
            requireDiscovery: false)!).IsEmpty();
        AssertThat(AddOrganelleAnywhere.RecruitPhotosystem(cell, 50, true, dark, out _)).IsNull();
        AssertThat(strategy.GenerateOrganelleAdditionMutants(cell, 100, true, random, patch.Biome)!).IsEmpty();
        AssertThat(strategy.GenerateOrganelleAdditionMutants(cell, 100, true, random, patch.Biome,
            requireDiscovery: false)!.Count).IsEqual(1);
        var candidate = AddOrganelleAnywhere.RecruitPhotosystem(cell, 50, true, patch.Biome, out var spent)!;
        AssertThat(spent).IsEqual(50.0);
        AssertThat(candidate.Organelles[^1].Upgrades).IsNull();
        AssertThat(AddOrganelleAnywhere.RecruitPhotosystem(candidate, 100, true, patch.Biome, out _)).IsNull();
    }

    [TestCase]
    public void MixedDetritivoreAdmissionCountsOnlyDigestibleSourcesOnce()
    {
        var world = CreateWorld();
        var patch = world.Map.CurrentPatch!;
        patch.CurrentSnapshot.OrganicMatter = new OrganicReservoir.Stock(100, 200);
        var cell = ((MicrobeSpecies)world.PlayerSpecies).Clone(true);
        var tree = new Miche(new RootPressure());
        var dissolved = new Miche(new DissolvedOrganicPressure()) { Occupant = cell };
        var particles = new Miche(new ParticulateOrganicPressure());
        tree.AddChild(dissolved);
        tree.AddChild(particles);
        foreach (int enzymes in new[] { 0, 5 })
        {
            cell.Morphology = cell.Morphology with { OrganicShare = 5, HydrolaseShare = enzymes };
            cell.OnEdited();
            var cache = new SimulationCache(world.WorldSettings);
            float total = dissolved.Pressure.GetEnergy(patch);
            if (enzymes > 0)
                total += particles.Pressure.GetEnergy(patch);

            double estimate = total / (double)MichePopulation.CalculateIndividualCost(cell, patch.Biome, cache);
            AssertThat(MichePopulation.CalculatePopulationInPatch(cell, tree, patch, cache)).IsEqual(estimate);
            if (enzymes > 0)
            {
                particles.Occupant = cell;
                AssertThat(MichePopulation.CalculatePopulationInPatch(cell, tree, patch, cache)).IsEqual(estimate);
            }
        }
    }

    [TestCase]
    public void PhotosystemAcquisitionSpendsPointsAndPreservesTheAncestor()
    {
        var world = CreateWorld();
        var patch = world.Map.Patches.Values.First(p => p.BiomeType == BiomeType.Epipelagic);
        var parent = ((MicrobeSpecies)world.PlayerSpecies).Clone(true);
        parent = ModifyExistingSpecies.DevelopPhototrophy(parent, patch, 100, true, out _)!;

        var definition = SimulationParameters.Instance.GetOrganelleType("chromatophore");
        var strategy = new AddOrganelleAnywhere(o => o == definition);
        AssertThat(strategy.GenerateOrganelleAdditionMutants(parent, 100, true, new Random(1), patch.Biome,
            true)!).IsEmpty();
        AssertThat(AddOrganelleAnywhere.RecruitPhotosystem(parent, 49, true, patch.Biome, out _)).IsNull();
        var add = AddOrganelleAnywhere.RecruitPhotosystem(parent, 100, true, patch.Biome, out double addition)!;
        AssertThat(addition).IsEqual(50.0);
        AssertThat(parent.Organelles.Any(o => o.Definition == definition)).IsFalse();
        AssertThat(add.Organelles.Single(o => o.Definition == definition).Upgrades).IsNull();
        AssertThat(AddOrganelleAnywhere.RecruitPhotosystem(add, 100, true, patch.Biome, out _)).IsNull();
    }

    [TestCase]
    public void WildLightPathwaysStartAtFullActivityAndCannotBeBoughtTwice()
    {
        var world = CreateWorld();
        var patch = world.Map.Patches.Values.First(p => p.BiomeType == BiomeType.Epipelagic);
        var parent = ((MicrobeSpecies)world.PlayerSpecies).Clone(true);
        var first = ModifyExistingSpecies.DevelopPhototrophy(parent, patch, 100, true, out _, true)!;
        var definition = SimulationParameters.Instance.GetOrganelleType("photoferrotrophy");
        var pump = first.Organelles.Single(o => o.Definition.Innovation == PhototrophicPathway.Pump);
        AssertThat(pump.Upgrades).IsNull();
        AssertThat(ModifyExistingSpecies.DevelopPhototrophy(first, patch, 100, true, out _, true)).IsNull();
        AssertThat(ModifyExistingSpecies.DevelopPhototrophy(first, patch, 1, true, out _)).IsNull();
        AssertThat(definition.AutoEvoCanPlace).IsFalse();
        var second = ModifyExistingSpecies.DevelopPhototrophy(first, patch, 100, true, out _)!;
        var iron = second.Organelles.Single(o => o.Definition == definition);
        AssertThat(iron.Upgrades).IsNull();
        AssertThat(ModifyExistingSpecies.DevelopPhototrophy(second, patch, 100, true, out _)).IsNull();
        AssertThat(first.Organelles.Any(o => o.Definition == definition)).IsFalse();
        AssertThat(parent.Organelles.Count).IsEqual(4);
        AssertThat(parent.Organelles.Any(o => o.Definition.HasPilusComponent)).IsTrue();
        AssertThat(parent.Organelles.Any(o => o.Definition.InternalName == "acetogenesis")).IsTrue();
    }

    [TestCase]
    public void DimLightBenefitsIronPhotosystemsButDarknessAndMissingDonorDoNot()
    {
        var world = CreateWorld();
        var patch = world.Map.Patches.Values.First(p => p.BiomeType == BiomeType.Epipelagic);
        var cell = ((MicrobeSpecies)world.PlayerSpecies).Clone(true);
        var carrier = ModifyExistingSpecies.DevelopPhototrophy(cell, patch, 100, true, out _)!;
        carrier.OnEdited();
        var process = SimulationParameters.Instance.GetBioProcess("bacterial_photoferrotrophy");
        AssertThat(Photosynthesis.EffectiveLight(process, 0)).IsEqual(0.0f);
        AssertThat(Photosynthesis.EffectiveLight(process, 1)).IsEqual(1.0f);
        AssertThat(Photosynthesis.EffectiveLight(process, 0.01f)).IsBetween(0.08f, 0.09f);
        var light = SimulationParameters.GetCompound(Compound.Sunlight);
        var glucose = SimulationParameters.GetCompound(Compound.Glucose);
        var cache = new SimulationCache(world.WorldSettings);
        AssertThat(cache.GetCompoundGeneratedFrom(light, glucose, carrier, patch.Biome, out double share))
            .IsGreater(0.0f);
        AssertThat(share).IsEqual(1.0);
        var iron = patch.Biome.ChangeableCompounds[Compound.Iron];
        iron.Density = 0;
        patch.Biome.ModifyLongTermCondition(Compound.Iron, iron);
        cache = new SimulationCache(world.WorldSettings);
        AssertThat(cache.GetCompoundGeneratedFrom(light, glucose, carrier, patch.Biome)).IsEqual(0.0f);
        var pump = ModifyExistingSpecies.DevelopPhototrophy(cell, patch, 100, true, out _)!;
        AssertThat(pump.Organelles[^1].Definition.Innovation == PhototrophicPathway.Pump).IsTrue();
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
        AssertThat(Math.Abs(balances.Sum(b => b.Exchange.Ammonia))).IsLess(1e-8);
        AssertThat(Math.Abs(balances.Sum(b => b.Exchange.Phosphate))).IsLess(1e-8);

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
                AssertThat(Math.Abs(MarineChemistry.Stock(patch, Compound.Ammonia) - entry.Closing.Ammonia))
                    .IsLess(0.0001);
                AssertThat(Math.Abs(MarineChemistry.Stock(patch, Compound.Phosphates) - entry.Closing.Phosphate))
                    .IsLess(0.000001);
            }
        }
        finally
        {
            File.Delete(file);
        }
    }

    [TestCase]
    public void OrganicRespirationPaysForIronOnceAndOnlyAfterDeposition()
    {
        var world = CreateWorld();
        var patch = world.Map.CurrentPatch!;
        var first = new RunResults { Accounting = new PopulationAccounting() };
        first.ResourceUse.Record(patch, new ResourceSupply(Compound.Sunlight, null, 400, 0, 0), 400, 250);
        var food = new ResourceSupply(Compound.Invalid, null, 10, 20, 10, Organic: new DissolvedOrganicPressure());
        first.ResourceUse.Record(patch, food, 10);
        world.OnTimePassed(1, first);
        var opening = first.ResourceUse.IronBalances!.Single(b => b.Patch == patch.ID);
        AssertThat(opening.Reduced).IsEqual(0.0);
        AssertThat(opening.Closing).IsEqual(1.25);

        var second = new RunResults { Accounting = new PopulationAccounting() };
        second.ResourceUse.Record(patch, food, 10);
        world.OnTimePassed(1, second);
        var closing = second.ResourceUse.IronBalances!.Single(b => b.Patch == patch.ID);
        AssertThat(closing.Opening).IsEqual(opening.Closing);
        AssertThat(closing.Reduced).IsEqual(IronCycle.Reduce(1.25, 10, 0));
        AssertThat(closing.Reduced).IsGreater(0.0);
        AssertThat(second.ResourceUse.OrganicBalances!.Single(b => b.Patch == patch.ID).Consumed).IsEqual(10.0);
        AssertThat(Math.Abs(closing.Opening - closing.Closing - closing.Buried - closing.Reduced)).IsLess(1e-12);
        AssertThat(IronCycle.Reduce(1, 10000, 0)).IsEqual(0.1);
        AssertThat(IronCycle.Reduce(1, 10000, 0.2)).IsEqual(0.0);
        AssertThat(IronCycle.Reduce(1, 0, 0)).IsEqual(0.0);
    }

    [TestCase]
    public void FerricParticlesSettleOneLayerAndOnlyPrivateHydrolysisPays()
    {
        var world = CreateWorld();
        var sites = OrganicReservoir.Describe(world.Map);
        var patches = sites.Select(s => world.Map.Patches[s.ID]).ToArray();
        int origin = Array.FindIndex(patches, p => p.BiomeType == BiomeType.Epipelagic);
        var ferric = new double[sites.Length];
        ferric[origin] = 10;
        var stock = sites.ToDictionary(s => s.ID, _ => new OrganicReservoir.Stock(0, 100));
        var activity = sites.ToDictionary(s => s.ID, _ => new OrganicReservoir.Processing(0, 10));
        var organic = OrganicReservoir.Advance(sites, stock, sites.ToDictionary(s => s.ID,
            _ => default(OrganicReservoir.Stock)), OrganicReservoir.Reference, processing: activity);
        var balances = new IronCycle(sites).Advance(patches, organic, ferric, new double[sites.Length]);
        AssertThat(balances[origin].Reduced).IsEqual(IronCycle.Reduce(10, 6.5, 0));
        AssertThat(balances[origin].Exported).IsGreater(0.0);
        AssertThat(balances.Sum(r => r.Imported)).IsEqual(balances[origin].Exported);
        AssertThat(balances.Where(r => r.Imported > 0).All(r => r.Exported == 0 && r.Reduced == 0)).IsTrue();
    }

    [TestCase]
    public void PartialRenewalOnlyRestrictsIronDependentPhotosystems()
    {
        var light = new ResourceSupply(Compound.Sunlight, null, 200, 0, 0);
        var support = new HabitatSupport(true, 0.42, 0, 1, 1, 1, 1);
        double fraction = 0.5;
        AssertThat(default(HabitatSupport).Throughput(light, ref fraction)).IsEqual(1.0);
        double remaining = support.Throughput(light, ref fraction);
        AssertThat(remaining).IsEqual(0.75);
        AssertThat(remaining * fraction).IsEqual(0.25);
        AssertThat(remaining * (1 - fraction)).IsEqual(0.5);
        AssertThat(support.Throughput(light with { Compound = Compound.Glucose }, ref fraction)).IsEqual(1.0);
    }

    [TestCase]
    public void EcologicalPassesRepriceLivingCohortsWithoutAdvancingTheWorld()
    {
        var world = CreateWorld();
        var patch = world.Map.CurrentPatch!;
        var species = world.PlayerSpecies;
        var results = new RunResults();
        var cache = new SimulationCache(world.WorldSettings);
        var global = new AutoEvoGlobalCache(world.WorldSettings) { DisableThermosynthesis = true };
        new GenerateMiche(patch, cache, global).RunStep(results);
        var light = new ResourceSupply(Compound.Sunlight, null, 1000, 0, 0);
        var before = patch.CurrentSnapshot.OrganicMatter;
        var density = patch.GetSpeciesDensity(species);
        var time = world.TotalPassedTime;
        var habitat = results.ResourceUse.Habitat;
        habitat.Record(patch.ID, [new HabitatBalance.Award(species, light, 1000, 0)],
            new() { [species] = new HabitatBalance.Cohort(0.5, 1, 0.000015, 1000, 1000) });
        habitat.Refine(world, results, false);
        AssertThat(habitat.ExtraPasses).IsBetween(1, 8);
        AssertThat(habitat.RenewalFailed).IsFalse();
        AssertThat(patch.CurrentSnapshot.Support.Assessed).IsFalse();
        AssertThat(world.TotalPassedTime).IsEqual(time);
        AssertThat(patch.GetSpeciesDensity(species)).IsEqual(density);
        AssertThat(patch.CurrentSnapshot.OrganicMatter == before).IsTrue();
        AssertThat(results.ResourceUse.OrganicBalances == null).IsTrue();
        AssertThat(habitat.SettledDensity(patch.ID, species, density)).IsEqual(density);
    }

    [TestCase]
    public void AcceptedDietComputesFractionalSupportWithoutLabAccounting()
    {
        var world = CreateWorld();
        var patch = world.Map.Patches.Values.First(p => p.BiomeType == BiomeType.Epipelagic);
        var species = world.PlayerSpecies;
        var results = new RunResults();
        var light = new ResourceSupply(Compound.Sunlight, null, 1000, 0, 0);
        results.ResourceUse.Habitat.Record(patch.ID, [new HabitatBalance.Award(species, light, 1000, 1000)],
            new() { [species] = new HabitatBalance.Cohort(1000, 1, 0.000015, 1000, 1000) });
        AssertThat(patch.CurrentSnapshot.Support.Assessed).IsFalse();
        world.OnTimePassed(1, results);
        AssertThat(results.ResourceUse.HabitatIterations).IsGreater(0);
        var support = patch.CurrentSnapshot.Support;
        AssertThat(support.Assessed).IsTrue();
        AssertThat(support.Density).IsGreater(0.0).IsLess(1000.0);
        AssertThat(support.Iron).IsLess(1.0);
        AssertThat(patch.CurrentSnapshot.ReactiveFerric).IsEqual(0.0);
        AssertThat(results.ResourceUse.IronBalances == null).IsTrue();
        AssertThat(((PatchSnapshot)patch.CurrentSnapshot.Clone()).Support == support).IsTrue();

        var file = Path.GetTempFileName();
        try
        {
            EvolutionLab.SaveWorld(world, file);
            var restored = EvolutionLab.LoadWorld(file).Map.Patches[patch.ID];
            AssertThat(restored.CurrentSnapshot.Support == support).IsTrue();
            AssertThat(MicrobePopulation.DescribeSupport(restored)).IsEqual(MicrobePopulation.DescribeSupport(patch));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [TestCase]
    public void SplittingACatchBetweenHuntersDoesNotMultiplyPreyTurnover()
    {
        var world = CreateWorld();
        var patch = world.Map.Patches.Values.First(p => p.BiomeType == BiomeType.Vents);
        var prey = world.PlayerSpecies;
        var first = (Species)prey.Clone();
        var second = (Species)prey.Clone();
        var light = new ResourceSupply(Compound.Sunlight, null, 100, 0, 0);
        var hunt = new ResourceSupply(Compound.Invalid, null, 100, 0, 0, prey, 100, 1, 1);
        var cohort = new HabitatBalance.Cohort(100, 1, 0.000015, 100, 100);
        var balance = new HabitatBalance();
        balance.Record(patch.ID, [new(prey, light, 2, 0), new(first, hunt, 50, 0), new(second, hunt, 50, 0)],
            new(ReferenceEqualityComparer.Instance)
            {
                [prey] = cohort,
                [first] = cohort,
                [second] = cohort,
            });
        AssertThat(balance.Calculate(world, OrganicReservoir.Describe(world.Map), null)).IsGreater(0);

        // Two cells from light, plus 70% conversion of turnover from one third of the community.
        double expected = 2 / (1 - 0.70 * 0.1 / 3);
        AssertThat(Math.Abs(patch.CurrentSnapshot.Support.Density - expected)).IsLess(0.000001);
    }

    [TestCase]
    public void OxygenProductionScalesWithFractionalLocalDensity()
    {
        float Produced(double density)
        {
            var world = CreateWorld();
            var patch = world.Map.Patches.Values.First(p => p.BiomeType == BiomeType.Epipelagic);
            patch.Biome.ModifyLongTermCondition(Compound.Oxygen, default);
            var producer = ((MicrobeSpecies)world.PlayerSpecies).Clone(true);
            var thylakoids = new OrganelleTemplate(
                SimulationParameters.Instance.GetOrganelleType("chromatophore"), new Hex(0, 0), 0);
            AssertThat(BacterialSystemLayout.FindSpace(producer.Organelles, thylakoids)).IsTrue();
            producer.Organelles.Add(thylakoids);
            producer.OnEdited();
            patch.AddSpecies(producer, density);
            new PhotosynthesisProductionEffect(world).OnTimePassed(1, 50000000);
            return patch.Biome.Compounds[Compound.Oxygen].Ambient;
        }

        float oxygen = Produced(0.125);
        AssertThat(oxygen).IsGreater(0.0f);
        AssertThat(Produced(0.25) / oxygen).IsBetween(1.99f, 2.01f);
    }

    [TestCase]
    public void SparsePlayerDensityRemainsLocalUntilAutoEvoAppliesGameplayEffects()
    {
        var world = CreateWorld();
        var species = world.PlayerSpecies;
        var source = world.Map.CurrentPatch!;
        var target = world.Map.Patches.Values.First(p => p != source);
        source.UpdateSpeciesSimulationPopulation(species, 0.125);
        target.AddSpecies(species, 0.25);
        world.Map.UpdateGlobalPopulations();
        AssertThat(species.Population).IsEqual(0.375 / world.Map.Patches.Count);

        world.AlterSpeciesPopulationInCurrentPatch(species, -0.125, "test", true, 0.5f);
        AssertThat(source.GetSpeciesGameplayPopulation(species)).IsEqual(0.046875);
        AssertThat(source.GetSpeciesDensity(species)).IsEqual(0.125);
        AssertThat(world.Map.GetSpeciesGlobalGameplayPopulation(species))
            .IsEqual(0.296875 / world.Map.Patches.Count);
        AssertThat(world.Map.GetSpeciesGlobalSimulationPopulation(species)).IsEqual(species.Population);
    }

    [TestCase]
    public void EditorMovesAndRescueRespectDiluteDonors()
    {
        var world = CreateWorld();
        var species = world.PlayerSpecies;
        var source = world.Map.CurrentPatch!;
        var destination = source.Adjacent.First();
        source.UpdateSpeciesSimulationPopulation(species, 0.125);

        var results = new RunResults();
        results.AddPopulationResultForSpecies(species, source, 0);
        AssertThat(results.EnsureIsNotExtinct(species, source)).IsTrue();
        AssertThat(results.GetPopulationInPatch(species, source)).IsEqual(0.03125);

        world.Map.SettlePlayerPatch(destination, species);
        AssertThat(destination.GetSpeciesDensity(species)).IsEqual(0.0125);
        source.MovePopulationTo(destination, species, 0.025);
        world.Map.SettlePlayerPatch(destination, species);
        AssertThat(source.GetSpeciesDensity(species) + destination.GetSpeciesDensity(species)).IsEqual(0.125);
        AssertThat(Math.Abs(destination.GetSpeciesDensity(species) - 0.0375)).IsLess(1e-12);
    }

    [TestCase]
    public void FractionalDensityMixesAndSurvivesReload()
    {
        var world = CreateWorld();
        var source = world.Map.CurrentPatch!;
        var target = world.Map.Patches.Values.First(p => p != source);
        var species = world.PlayerSpecies;
        source.UpdateSpeciesSimulationPopulation(species, 0.5);
        target.AddSpecies(species, 0.25);
        source.MovePopulationTo(target, species, 0.25);
        AssertThat(source.GetSpeciesDensity(species)).IsEqual(0.25);
        AssertThat(target.GetSpeciesDensity(species)).IsEqual(0.5);
        AssertThat(MicrobePopulation.FormatDensity(0.00001)).IsNotEqual("0");
        var snapshot = (PatchSnapshot)source.CurrentSnapshot.Clone();
        source.MovePopulationTo(target, species, 500, 0.001);
        AssertThat(source.GetSpeciesDensity(species)).IsEqual(0.0);
        AssertThat(snapshot.SpeciesInPatch[species]).IsEqual(0.25);
        AssertThat(Math.Abs(target.GetSpeciesDensity(species) - 0.50025)).IsLess(1e-12);

        var file = Path.GetTempFileName();
        try
        {
            EvolutionLab.SaveWorld(world, file);
            var restored = EvolutionLab.LoadWorld(file);
            AssertThat(restored.Map.Patches[target.ID].GetSpeciesDensity(restored.PlayerSpecies))
                .IsEqual(target.GetSpeciesDensity(species));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [TestCase]
    public void DiluteLineageKeepsItsOwnDietThroughInPlaceSuccession()
    {
        var world = CreateWorld();
        var patch = world.Map.CurrentPatch!;
        var parent = world.PlayerSpecies;
        var candidate = (Species)parent.Clone();
        var habitat = new HabitatBalance();
        var light = new ResourceSupply(Compound.Sunlight, null, 100, 0, 0);
        habitat.Record(patch.ID, [new(candidate, light, 1, 0)],
            new() { [candidate] = new HabitatBalance.Cohort(0.5, 1, 0.000015, 1, 0.5) });
        AssertThat(habitat.Calculate(world, OrganicReservoir.Describe(world.Map), null)).IsGreater(0);
        AssertThat(patch.CurrentSnapshot.Support.Density).IsEqual(0.5);
        var results = new RunResults();
        results.AddPossibleMutation(candidate, new KeyValuePair<Patch, double>(patch, 7),
            RunResults.NewSpeciesType.FillNiche, parent);
        results.ResolveDensities(habitat);
        results.AddMutationResultForSpecies(parent, candidate, results.GetPossibleSpeciesList()[0]
            .InitialPopulationInPatches);
        AssertThat(results.GetPopulationInPatch(parent, patch)).IsEqual(0.5);
    }

    [TestCase]
    public void LocalBudgetsRespectDilutionAndPhosphateSupply()
    {
        var world = CreateWorld();
        var patches = world.Map.Patches.Values.OrderBy(p => p.ID).ToArray();
        var diets = patches.Select(_ => new HabitatBalance.Diet { Quota = 0.000015 }).ToArray();
        int vent = Array.FindIndex(patches, p => p.BiomeType == BiomeType.Vents);
        AssertThat(new HabitatWater(world, patches).PhosphateLimit(vent, diets)).IsGreater(0.0);
        world.WorldSettings.PhosphatesLevel = WorldGenerationSettings.CompoundLevel.None;
        AssertThat(new HabitatWater(world, patches).PhosphateLimit(vent, diets)).IsEqual(0.0);
        AssertThat(MarineChemistry.Sources(patches[vent]).Input.Iron).IsEqual(4.0);
        AssertThat(React(new MarineChemistry.Water(1, 0), 0.2).Lost.Iron).IsGreater(0.49);
        AssertThat(MarineChemistry.Sources(patches.First(p => p.BiomeType == BiomeType.Epipelagic))
            .Input.Sulfide).IsEqual(0.0);
        AssertThat(HabitatWater.Delivery(BiomeType.Vents, BiomeType.Seafloor)).IsEqual(0.001);
        AssertThat(HabitatWater.Delivery(BiomeType.Seafloor, BiomeType.Vents)).IsEqual(1.0);
    }

    private static void SetGlycolyticAncestor(GameWorld world, bool keepWall = false)
    {
        var cell = (MicrobeSpecies)world.PlayerSpecies;
        cell.Organelles.Remove(cell.Organelles.Single(o => o.Definition.InternalName == "acetogenesis"));
        cell.Organelles.Remove(cell.Organelles.Single(o => o.Definition.HasPilusComponent));
        if (!keepWall)
            cell.Organelles.Remove(cell.Organelles.Single(o => o.Definition.WallThicknessSlider != null));

        cell.OnEdited();
    }

    // Exercise the dedicated niche proposals in a world where discovery restrictions are disabled.
    private static GameWorld CreateUnrestrictedSunlitWorld(int seed)
    {
        var settings = new WorldGenerationSettings
        {
            Seed = seed,
            Origin = WorldGenerationSettings.LifeOrigin.Panspermia,
            PreferSunlitWater = true,
        };
        var difficulty = settings.Difficulty.Clone();
        difficulty.OrganelleUnlocksEnabled = false;
        settings.Difficulty = difficulty;
        return GameProperties.StartNewMicrobeGame(settings).GameWorld;
    }

    private static MarineChemistry.Balance React(MarineChemistry.Water water, double oxygen = 0, double? ph = null)
    {
        var biome = ph.HasValue ? BiomeType.Epipelagic : BiomeType.Bathypelagic;
        var rates = MarineChemistry.Calculate(default, biome, ph ?? 7, oxygen,
            water * MarineChemistry.MicromolarPerUnit);
        return MarineChemistry.React(0, water, default, rates);
    }

    private static GameWorld CreateWorld()
    {
        return GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 }).GameWorld;
    }
}
