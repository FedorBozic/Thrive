using System;
using System.Collections.Generic;
using System.Linq;
using AutoEvo;
using GdUnit4;
using Systems;
using static GdUnit4.Assertions;

/// <summary>
///   Verifies that auto-evo compound throughput includes each cell's specialisation exactly once.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class SimulationCacheProcessSpeedTests
{
    [TestCase]
    public void YieldVariantsKeepSeparatePredictionsAndChargeNetMutationPoints()
    {
        var original = SimulationCacheTestFixtures.CreateMicrobe(1091, "Yield", "single", "cytoplasm", "acetogenesis");
        var candidate = original.Clone(true);
        var pathway = candidate.Organelles[1];
        var settings = new OrganelleUpgrades();
        pathway.ModifiableUpgrades = settings;
        settings.SetSlider(pathway.Definition.Sliders["energyEfficiency"], 10);
        candidate.OnEdited();

        var comparer = new MicrobeSpeciesComparer();
        AssertThat(comparer.Compare(original, candidate, Constants.MAX_SINGLE_EDIT_MP_COST)).IsEqual(100.0);
        AssertThat(comparer.Compare(candidate, original, Constants.MAX_SINGLE_EDIT_MP_COST)).IsEqual(75.0);
        var cache = SimulationCacheTestFixtures.CreateCache();
        var biome = SimulationCacheTestFixtures.CreateBiome();
        biome.ModifyLongTermCondition(Compound.Hydrogen, new BiomeCompoundProperties { Ambient = 0.025f });
        biome.ModifyLongTermCondition(Compound.Carbondioxide, new BiomeCompoundProperties { Ambient = 0.1f });
        var reference = Predict(original);
        var improved = Predict(candidate);
        AssertThat(improved.CurrentSpeed).IsGreater(0.0f).IsEqual(reference.CurrentSpeed);
        AssertThat(reference.WritableOutputs[Compound.Glucose] / improved.WritableOutputs[Compound.Glucose])
            .IsEqualApprox(0.95f, 0.00001f);

        ProcessSpeedInformation Predict(MicrobeSpecies species)
        {
            var reaction = ProcessSystem.GetOrganelleProcesses(species.Organelles[1])[0];
            return cache.GetProcessMaximumSpeed(reaction, 1, biome, null);
        }
    }

    [TestCase]
    public void MixedGlucoseYieldDependsOnActiveRespiration()
    {
        var species = SimulationCacheTestFixtures.CreateMicrobe(1083, "Mixed", "single", "cytoplasm", "metabolosome");
        var glucose = SimulationParameters.GetCompound(Compound.Glucose);
        var atp = SimulationParameters.GetCompound(Compound.ATP);
        var cache = SimulationCacheTestFixtures.CreateCache();
        var biome = SimulationCacheTestFixtures.CreateBiome();
        biome.ModifyLongTermCondition(Compound.Oxygen, default);
        AssertThat(Yield()).IsEqualApprox(2.0, 0.00001);
        biome.ModifyLongTermCondition(Compound.Oxygen, new BiomeCompoundProperties { Ambient = 0.5f });
        double intermediate = Yield();
        AssertThat(intermediate).IsGreater(2.0);
        biome.ModifyLongTermCondition(Compound.Oxygen, new BiomeCompoundProperties { Ambient = 1 });
        AssertThat(Yield()).IsBetween(intermediate, 20.0);

        double Yield()
        {
            return cache.GetCompoundConversionScoreForSpecies(glucose, atp, species, biome) *
                atp.Physical.ToAttomoles(1) / glucose.Physical.ToAttomoles(1);
        }
    }

    [TestCase(-50)]
    [TestCase(0)]
    [TestCase(100)]
    public void BacterialVolumeScalesOnePathwayAcrossEditorInspectorAndAutoEvo(int volumeChange)
    {
        var species = SimulationCacheTestFixtures.CreateMicrobe(1081, "Volume", "single", "cytoplasm");
        var ancestor = species.Clone(true);
        species.Morphology = new MorphologySettings(0, 0, 0, volumeChange);
        species.OnEdited();
        float volume = species.Morphology.RelativeVolume;
        AssertThat(species.Physiology.ProteinLoad).IsEqualApprox(0.10f, 0.00001f);
        AssertThat(species.NominalStorageCapacity).IsEqual(ancestor.NominalStorageCapacity * volume);
        VerifyThroughput(species, CytoplasmRate() * volume);
        VerifyThroughput(ancestor, CytoplasmRate());

        var biome = SimulationCacheTestFixtures.CreateBiome();
        var cache = SimulationCacheTestFixtures.CreateCache();
        var balance = new EnergyBalanceInfoFull();
        var neutral = new ResolvedMicrobeTolerances { ProcessSpeedModifier = 1, OsmoregulationModifier = 1 };
        ProcessSystem.ComputeEnergyBalanceFull(species.Organelles, biome, neutral, 1, species.MembraneType,
            Godot.Vector3.Zero, true, false, cache.WorldSettings, CompoundAmountType.Biome, null, null, balance);
        AssertThat(balance.TotalProduction).IsEqualApprox(2.4f * volume, 0.00001f);
        AssertThat(balance.BaseMovement).IsEqualApprox(MathF.Pow(volume, 2.0f / 3), 0.00001f);
        if (volumeChange == 0)
        {
            AssertThat(balance.FinalBalance).IsEqualApprox(0.4f, 0.00001f);
            AssertThat(balance.FinalBalanceStationary).IsEqualApprox(1.4f, 0.00001f);
        }

        var inspection = ProcessInspection.InPatch(species, biome, cache).Single();
        AssertThat(inspection.Sources.Single().Rate).IsEqual(CytoplasmRate() * volume);
        var limits = new EditorSupplyLimits();
        limits.Current.Reset(CompoundAmountType.Current, 1);
        var details = new List<ProcessInspection>();
        new CellEditorStatisticsCalculator().CalculateProcessStatistics(species.Organelles,
            cache.GetActiveProcessList(species), neutral, balance, biome, 1,
            new CellEditorStatisticsCalculator.CellSupplyLimits(limits, 0), details);
        AssertThat(details.Single().Process.Rate).IsEqual(inspection.Process.Rate);

        biome.ModifyLongTermCondition(Compound.Glucose, default);
        var starved = SimulationCacheTestFixtures.CreateCache().GetEnergyBalanceForSpecies(species, biome);
        AssertThat(starved.TotalProduction).IsEqual(0.0f);
        AssertThat(starved.FinalBalanceStationary).IsLess(0.0f);
    }

    [TestCase("nitrogenase")]
    [TestCase("chemoSynthesizingProteins")]
    [TestCase("oxytoxyProteins")]
    [TestCase("chromatophore")]
    [TestCase("thermosynthase")]
    public void SpecialistsNeverAddGlycolysisIncludingOverrides(string name)
    {
        var species = SimulationCacheTestFixtures.CreateMicrobe(1082, "Specialist", "single", "cytoplasm", name);
        var specialist = species.Organelles[1];
        var original = specialist.Definition.RunnableProcesses;
        AssertThat(original.Any(p => p.Process.InternalName == "glycolysis")).IsTrue();
        CheckPathways();
        foreach (var (key, upgrade) in specialist.Definition.AvailableUpgrades)
        {
            if (upgrade.OverrideProcesses == null)
                continue;

            specialist.ModifiableUpgrades = new OrganelleUpgrades { ModifiableUnlockedFeatures = [key] };
            CheckPathways();
        }

        // A nucleus restores physical recipes, even on the very same templates.
        species.Organelles.Add(SimulationCacheTestFixtures.CreateOrganelle("nucleus", new Hex(10, 0)));
        species.OnEdited();
        AssertThat(species.IsBacteria).IsFalse();
        AssertThat(ProcessSystem.GetOrganelleProcesses(specialist).Count).IsEqual(original.Count);
        AssertThat(ProcessSystem.GetOrganelleProcesses(species.Organelles[0]).Single().Rate).IsEqual(CytoplasmRate());

        void CheckPathways()
        {
            var active = SimulationCacheTestFixtures.CreateCache().GetActiveProcessList(species);
            AssertThat(active.Any(p => p.Process.InternalName == "glycolysis")).IsFalse();
            AssertThat(active.Single(p => p.Process.InternalName == "glycolysis_cytoplasm").Rate)
                .IsEqual(CytoplasmRate());
            AssertThat(ProcessSystem.GetOrganelleProcesses(specialist).Count).IsEqual(original.Count - 1);
        }
    }

    [TestCase]
    public void IronPhotosystemExpressionChangesThroughputWithoutChangingLightYield()
    {
        var biome = SimulationParameters.Instance.GetBiome("default").Conditions;
        var light = SimulationParameters.GetCompound(Compound.Sunlight);
        var glucose = SimulationParameters.GetCompound(Compound.Glucose);
        var process = SimulationParameters.Instance.GetBioProcess("bacterial_photoferrotrophy");
        double efficiency = Photosynthesis.Efficiency(process.Pigment, biome);
        float expected = (float)(process.Outputs[glucose] * efficiency / process.Inputs[light]);
        float previousRate = 0;
        foreach (float expression in new[] { 0.25f, 0.5f, 1.0f })
        {
            var species = SimulationCacheTestFixtures.CreateMicrobe(1084, "Iron", "single", "cytoplasm",
                "photoferrotrophy");
            species.Organelles[1].ModifiableUpgrades = new OrganelleUpgrades { Expression = expression };
            species.OnEdited();
            var cache = SimulationCacheTestFixtures.CreateCache();
            float rate = cache.GetActiveProcessList(species).Single(p => p.Process == process).Rate;
            AssertThat(rate).IsGreater(previousRate);
            previousRate = rate;
            SimulationCacheTestFixtures.AssertBits(
                cache.GetCompoundConversionScoreForSpecies(light, glucose, species, biome), expected);
        }
    }

    [TestCase]
    public void MixedLightYieldStillWeightsBothPigmentsByIncidentLight()
    {
        var biome = SimulationParameters.Instance.GetBiome("default").Conditions;
        var light = SimulationParameters.GetCompound(Compound.Sunlight);
        var glucose = SimulationParameters.GetCompound(Compound.Glucose);
        var species = SimulationCacheTestFixtures.CreateMicrobe(1085, "Mixed", "single", "cytoplasm",
            "photoferrotrophy", "chromatophore");
        species.Organelles[1].ModifiableUpgrades = new OrganelleUpgrades { Expression = 0.5f };
        species.OnEdited();
        var cache = SimulationCacheTestFixtures.CreateCache();
        var processes = cache.GetActiveProcessList(species);
        var iron = processes.Single(p => p.Process.InternalName == "bacterial_photoferrotrophy");
        var green = processes.Single(p => p.Process.InternalName == "chromatophore_photosynthesis");
        AssertThat(iron.Rate).IsLess(green.Rate);
        double purpleYield = iron.Process.Outputs[glucose] *
            (double)Photosynthesis.Efficiency(iron.Process.Pigment, biome);
        double greenYield = green.Process.Outputs[glucose] *
            (double)Photosynthesis.Efficiency(green.Process.Pigment, biome);
        double expected = (iron.Rate * purpleYield + green.Rate * greenYield) /
            (iron.Rate * (double)iron.Process.Inputs[light] + green.Rate * (double)green.Process.Inputs[light]);
        SimulationCacheTestFixtures.AssertBits(
            cache.GetCompoundConversionScoreForSpecies(light, glucose, species, biome), (float)expected);
    }

    [TestCase]
    public void CytoplasmInvestmentIsIndependentOfStorageAndSystemAddresses()
    {
        var species = SimulationCacheTestFixtures.CreateMicrobe(1083, "Test", "single", "cytoplasm", "cytoplasm");
        AssertThat(species.Organelles.Count).IsEqual(1);
        species.Morphology = new MorphologySettings(0, 0, 0, 100);
        float storage = species.NominalStorageCapacity;
        species.Organelles[0].ModifiableUpgrades = new OrganelleUpgrades { Expression = 2 };
        species.OnEdited();
        AssertThat(species.Physiology.ProteinLoad).IsEqualApprox(0.20f, 0.00001f);
        AssertThat(species.NominalStorageCapacity).IsEqual(storage);
        VerifyThroughput(species, CytoplasmRate() * 2 * 2);
        var rod = species.Clone(true);
        rod.Morphology = rod.Morphology with { Elongation = 100 };
        rod.Organelles[0].Position = new Hex(18, -7);
        rod.OnEdited();
        VerifyThroughput(rod, CytoplasmRate() * 2 * 2);
        AssertThat(rod.Physiology.MembraneLoad).IsLess(species.Physiology.MembraneLoad);
        AssertThat(rod.BiomassPerCell).IsGreater(species.BiomassPerCell);
    }

    [TestCase]
    public void ClonedUpgradesRecomputeExpressionIndependently()
    {
        var definition = SimulationParameters.Instance.GetOrganelleType("cytoplasm");
        var source = definition.RunnableProcesses;
        var original = new OrganelleUpgrades { Expression = 2 };
        var rate = original.GetExpressedProcesses(source, definition)[0].Rate;
        var copy = original.Clone();
        AssertThat(copy.GetExpressedProcesses(source, definition)[0].Rate).IsEqual(rate);

        copy.Expression = 3;
        var changed = copy.GetExpressedProcesses(source, definition)[0].Rate;
        AssertThat(changed).IsGreater(rate);
        AssertThat(original.GetExpressedProcesses(source, definition)[0].Rate).IsEqual(rate);

        original.Expression = 1;
        AssertThat(original.GetExpressedProcesses(source, definition)[0].Rate).IsEqual(source[0].Rate);
        AssertThat(copy.GetExpressedProcesses(source, definition)[0].Rate).IsEqual(changed);
    }

    [TestCase]
    public void GeneratedCompound_IncludesMicrobeSpecializationAcrossCacheLifetimes()
    {
        var parameters = SimulationParameters.Instance;
        var species = new MicrobeSpecies(1001, "Process", "Microbe")
        {
            IsBacteria = true,
            MembraneType = parameters.GetMembrane("single"),
        };
        species.Organelles.Add(new OrganelleTemplate(parameters.GetOrganelleType("cytoplasm"), new Hex(0, 0), 0));
        species.Organelles.Add(new OrganelleTemplate(parameters.GetOrganelleType("cytoplasm"), new Hex(1, 0), 0));
        species.Organelles.Add(new OrganelleTemplate(parameters.GetOrganelleType("nucleus"), new Hex(4, 0), 0));
        species.OnEdited();
        AssertThat(species.CellTypeSpecializationBonus).IsGreater(1.0f);

        var rawRate = CytoplasmRate() * 2;
        VerifyThroughput(species, rawRate * species.CellTypeSpecializationBonus);

        // Reading the auto-evo list must not change shared organelle process definitions.
        AssertThat(CytoplasmRate()).IsEqual(rawRate / 2);
    }

    [TestCase]
    public void GeneratedCompound_WeightsDifferentCellTypesAndRepeatedAdjacentCells()
    {
        var specialised = SimulationCacheTestFixtures.CreateCellType("Specialised", "single",
            SimulationCacheTestFixtures.CreateOrganelle("cytoplasm", new Hex(0, 0)),
            SimulationCacheTestFixtures.CreateOrganelle("cytoplasm", new Hex(1, 0)));
        var ordinary = SimulationCacheTestFixtures.CreateCellType("Ordinary", "single",
            SimulationCacheTestFixtures.CreateOrganelle("cytoplasm", new Hex(0, 0)));
        var species = SimulationCacheTestFixtures.CreateMulticellular(1002, "Processes",
            (specialised, new Hex(0, 0)), (specialised, new Hex(0, 1)), (ordinary, new Hex(-1, 0)));

        AssertThat(specialised.CellTypeSpecializationBonus).IsGreater(ordinary.CellTypeSpecializationBonus);
        var adjacency = 1 + Constants.CELL_ADJACENCY_SPECIALIZATION_BONUS;
        var expectedRate = CytoplasmRate() *
            (2 * 2 * specialised.CellTypeSpecializationBonus * adjacency + ordinary.CellTypeSpecializationBonus);
        VerifyThroughput(species, expectedRate);
    }

    [TestCase]
    public void MaintainCompoundPressure_UniformMicrobeSpecializationCancelsInRatio()
    {
        var species = SimulationCacheTestFixtures.CreateMicrobe(1003, "Maintenance", "single",
            "cytoplasm", "chloroplast", "nucleus");
        AssertThat(species.CellTypeSpecializationBonus).IsGreater(1.0f);
        var patch = CreateMaintenancePatch();
        var expected = PhotosynthesisGlucoseProduction(patch.Biome) / CytoplasmGlucoseConsumption();
        var pressure = new MaintainCompoundPressure(Compound.Glucose, 1);
        var actual = pressure.Score(species, patch, SimulationCacheTestFixtures.CreateCache());

        AssertThat(actual).IsGreater(0.0f);
        AssertThat(actual).IsLess(1.0f);
        AssertThat(MathF.Abs(actual - expected) < 1e-5f).IsTrue();
    }

    [TestCase]
    public void MaintainCompoundPressure_WeightsProductionAndConsumptionByCellSpecialization()
    {
        var producer = SimulationCacheTestFixtures.CreateCellType("Producer", "single",
            SimulationCacheTestFixtures.CreateOrganelle("chloroplast", new Hex(0, 0)));
        var consumer = SimulationCacheTestFixtures.CreateCellType("Consumer", "single",
            SimulationCacheTestFixtures.CreateOrganelle("cytoplasm", new Hex(0, 0)),
            SimulationCacheTestFixtures.CreateOrganelle("cytoplasm", new Hex(1, 0)));
        var species = SimulationCacheTestFixtures.CreateMulticellular(1004, "Maintenance",
            (producer, new Hex(0, 0)), (consumer, new Hex(1, 0)));
        AssertThat(producer.CellTypeSpecializationBonus).IsNotEqual(consumer.CellTypeSpecializationBonus);
        var patch = CreateMaintenancePatch();
        var unweighted = PhotosynthesisGlucoseProduction(patch.Biome) / (2 * CytoplasmGlucoseConsumption());
        var expected = unweighted * producer.CellTypeSpecializationBonus / consumer.CellTypeSpecializationBonus;
        var pressure = new MaintainCompoundPressure(Compound.Glucose, 1);
        var cache = SimulationCacheTestFixtures.CreateCache();
        var actual = pressure.Score(species, patch, cache);

        AssertThat(actual).IsGreater(0.0f);
        AssertThat(actual).IsLess(1.0f);
        AssertThat(MathF.Abs(actual - expected) < 1e-5f).IsTrue();
        AssertThat(MathF.Abs(actual - unweighted) > 1e-5f).IsTrue();
        AssertThat(pressure.Score(species, patch, cache)).IsEqual(actual);
    }

    private static Patch CreateMaintenancePatch()
    {
        var template = SimulationParameters.Instance.GetBiome("aavolcanic_vent");
        var conditions = SimulationCacheTestFixtures.CreateBiome();
        conditions.ChangeableCompounds[Compound.Sunlight] = new BiomeCompoundProperties { Ambient = 0.01f };
        conditions.ChangeableCompounds[Compound.Carbondioxide] = new BiomeCompoundProperties { Ambient = 0.15f };
        conditions.AverageCompounds[Compound.Sunlight] = new BiomeCompoundProperties { Ambient = 0.01f };
        conditions.AverageCompounds[Compound.Carbondioxide] = new BiomeCompoundProperties { Ambient = 0.15f };
        return new Patch(new LocalizedString("Maintenance"), 1, template, BiomeType.Vents,
            new PatchSnapshot(conditions, template.Background), 1);
    }

    private static float PhotosynthesisGlucoseProduction(IBiomeConditions biome)
    {
        var process = SimulationParameters.Instance.GetBioProcess("photosynthesis");
        var rate = SimulationParameters.Instance.GetOrganelleType("chloroplast").RunnableProcesses[0].Rate;
        float light = 0.01f * Photosynthesis.Efficiency(process.Pigment, biome);
        return process.Outputs[SimulationParameters.GetCompound(Compound.Glucose)] * rate * light;
    }

    private static float CytoplasmGlucoseConsumption()
    {
        var process = SimulationParameters.Instance.GetBioProcess("glycolysis_cytoplasm");
        return process.Inputs[SimulationParameters.GetCompound(Compound.Glucose)] * CytoplasmRate();
    }

    private static void VerifyThroughput(Species species, float expectedRate)
    {
        var cache = SimulationCacheTestFixtures.CreateCache();
        var biome = SimulationCacheTestFixtures.CreateBiome();
        var glucose = SimulationParameters.GetCompound(Compound.Glucose);
        var atp = SimulationParameters.GetCompound(Compound.ATP);
        var process = SimulationParameters.Instance.GetBioProcess("glycolysis_cytoplasm");
        var tolerance = cache.GetEnvironmentalTolerances(species, biome).ProcessSpeedModifier;
        AssertThat(tolerance).IsGreater(0.0f);
        var expected = process.Outputs[atp] * (expectedRate * tolerance);

        for (int iteration = 0; iteration < 3; ++iteration)
        {
            if (iteration == 2)
                cache.Clear();

            var actual = cache.GetCompoundGeneratedFrom(glucose, atp, species, biome);
            AssertThat(MathF.Abs(actual - expected) <= MathF.Abs(expected) * 1e-5f).IsTrue();
            var active = cache.GetActiveProcessList(species);
            AssertThat(active).HasSize(1);
            AssertThat(MathF.Abs(active[0].Rate - expectedRate) <= expectedRate * 1e-5f).IsTrue();

            // This consumer scores reaction efficiency, which does not depend on speed or specialisation.
            AssertThat(cache.GetCompoundConversionScoreForSpecies(glucose, atp, species))
                .IsEqual(process.Outputs[atp] / process.Inputs[glucose]);
        }
    }

    private static float CytoplasmRate()
    {
        var processes = SimulationParameters.Instance.GetOrganelleType("cytoplasm").RunnableProcesses;
        AssertThat(processes).HasSize(1);
        return processes[0].Rate;
    }
}
