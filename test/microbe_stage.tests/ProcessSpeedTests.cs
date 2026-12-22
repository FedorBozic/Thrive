using System;
using System.Collections.Generic;
using System.Linq;
using Components;
using GdUnit4;
using Systems;
using Test.Utils;
using static GdUnit4.Assertions;

/// <summary>
///   Checks that estimated throughput agrees with actual process execution and compound accounting.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class ProcessSpeedTests
{
    [TestCase("glycolysis", Compound.Glucose, Compound.ATP, 2.0)]
    [TestCase("glycolysis_cytoplasm", Compound.Glucose, Compound.ATP, 2.0)]
    [TestCase("clostridial_fermentation", Compound.Glucose, Compound.ATP, 3.0)]
    [TestCase("hydrogenosome_fermentation", Compound.Glucose, Compound.ATP, 4.0)]
    [TestCase("protein_respiration", Compound.Glucose, Compound.ATP, 20.0)]
    [TestCase("respiration", Compound.Glucose, Compound.ATP, 30.0)]
    [TestCase("nitrogenaseReaction", Compound.ATP, Compound.Ammonia, 0.125)]
    [TestCase("nitrogenFixing", Compound.ATP, Compound.Ammonia, 0.125)]
    [TestCase("bacterial_photoferrotrophy", Compound.Iron, Compound.Glucose, 1.0 / 24)]
    [TestCase("bacterial_sulfidePhototrophy", Compound.Hydrogensulfide, Compound.Glucose, 1.0 / 12)]
    public void LiveInventoriesObeyMolecularYields(string name, Compound input, Compound output, double yieldPerInput)
    {
        var process = SimulationParameters.Instance.GetBioProcess(name);
        var actual = Run(process, CreateBiome(process), 2, 0.75f, 0.5f);
        double used = SimulationParameters.GetCompound(input).Physical.ToAttomoles(
            actual.Before[input] - actual.After.GetValueOrDefault(input));
        double made = SimulationParameters.GetCompound(output).Physical.ToAttomoles(actual.After[output]);
        AssertThat(used > 0).IsTrue();
        AssertThat(made / used).IsEqualApprox(yieldPerInput, yieldPerInput * 0.0001);
    }

    [TestCase("bacterial_photoferrotrophy", Compound.Glucose)]
    [TestCase("iron_chemolithoautotrophy", Compound.ATP)]
    public void FerricDepositsTrackOnlyIronActuallyOxidised(string name, Compound product)
    {
        var process = SimulationParameters.Instance.GetBioProcess(name);
        var active = new TweakedProcess(process, 1);
        var bag = new CompoundBag(100);
        var enabled = CreateBiome(process);
        var disabled = CreateBiome(process, 0);
        const float initial = 0.1f;
        bag.Compounds[Compound.Iron] = initial;

        RunProcesses([active], bag, disabled, 1, 1);
        AssertThat(bag.FerricIronAttomoles).IsEqual(0.0);
        RunProcesses([active], bag, enabled, 1, 0.5f);
        double retained = bag.FerricIronAttomoles;
        float used = initial - bag.GetCompoundAmount(Compound.Iron);
        var calibration = SimulationParameters.GetCompound(Compound.Iron).Physical;
        AssertThat(retained).IsGreater(0.0);
        AssertThat(retained).IsEqualApprox(calibration.ToAttomoles(used), 0.0001);

        RunProcesses([active], bag, disabled, 1, 1);
        AssertThat(bag.FerricIronAttomoles).IsEqual(retained);
        bag.Compounds[product] = bag.NominalCapacity;
        RunProcesses([active], bag, enabled, 1, 1);
        AssertThat(bag.FerricIronAttomoles).IsEqual(retained);

        bag.Compounds[product] = 0;
        bag.Compounds[Compound.Iron] = used * 0.5f;
        RunProcesses([active], bag, enabled, 1, 0.5f);
        AssertClose(bag.GetCompoundAmount(Compound.Iron), 0);
        AssertThat(bag.FerricIronAttomoles).IsEqualApprox(retained * 1.5, 0.0001);
        AssertThat(bag.ElementalSulfurAttomoles).IsEqual(0.0);
    }

    [TestCase]
    public void DualPhototrophRetainsEachMineralIndependently()
    {
        var iron = SimulationParameters.Instance.GetBioProcess("bacterial_photoferrotrophy");
        var sulfur = SimulationParameters.Instance.GetBioProcess("bacterial_sulfidePhototrophy");
        var bag = new CompoundBag(100);
        bag.Compounds[Compound.Iron] = 0.1f;
        bag.Compounds[Compound.Hydrogensulfide] = 0.1f;
        var light = CreateBiome(iron);
        List<TweakedProcess> processes = [new(iron, 1), new(sulfur, 2)];
        RunProcesses(processes, bag, light, 1, 0.5f);
        double retained = bag.FerricIronAttomoles;
        double granules = bag.ElementalSulfurAttomoles;
        AssertThat(retained).IsGreater(0.0);
        AssertThat(granules).IsGreater(0.0);

        bag.TakeCompound(Compound.Iron, 1);
        RunProcesses(processes, bag, light, 1, 0.5f);
        AssertThat(bag.FerricIronAttomoles).IsEqual(retained);
        AssertThat(bag.ElementalSulfurAttomoles).IsGreater(granules);
    }

    [TestCase]
    public void SulfurGranulesTrackOnlySulfideConsumedByPhototrophy()
    {
        var process = SimulationParameters.Instance.GetBioProcess("bacterial_sulfidePhototrophy");
        var active = new TweakedProcess(process, 2);
        var bag = new CompoundBag(100);
        var light = CreateBiome(process);
        var dark = CreateBiome(process, 0);
        const Compound donor = Compound.Hydrogensulfide;
        const float initial = 0.1f;
        bag.Compounds[donor] = initial;

        RunProcesses([active], bag, dark, 1, 1);
        AssertThat(bag.ElementalSulfurAttomoles).IsEqual(0.0);
        RunProcesses([active], bag, light, 1, 0.5f);
        double retained = bag.ElementalSulfurAttomoles;
        float remaining = bag.GetCompoundAmount(donor);
        var calibration = SimulationParameters.GetCompound(donor).Physical;
        AssertThat(retained).IsGreater(0.0);
        AssertThat(retained).IsEqualApprox(calibration.ToAttomoles(initial - remaining), 0.0001);

        RunProcesses([active], bag, dark, 1, 1);
        AssertThat(bag.ElementalSulfurAttomoles).IsEqual(retained);
        bag.Compounds[Compound.Glucose] = bag.NominalCapacity;
        RunProcesses([active], bag, light, 1, 1);
        AssertThat(bag.ElementalSulfurAttomoles).IsEqual(retained);

        bag.Compounds[Compound.Glucose] = 0;
        var chemo = SimulationParameters.Instance.GetBioProcess("bacterial_ChemoSynthesis");
        RunProcesses([new TweakedProcess(chemo, 1)], bag, CreateBiome(chemo), 1, 1);
        AssertThat(bag.GetCompoundAmount(donor)).IsLess(remaining);
        AssertThat(bag.ElementalSulfurAttomoles).IsEqual(retained);

        // Supply half of the measured demand for the same illuminated interval.
        float limited = (initial - remaining) * 0.5f;
        bag.Compounds[donor] = limited;
        RunProcesses([active], bag, light, 1, 0.5f);
        AssertClose(bag.GetCompoundAmount(donor), 0);
        AssertThat(bag.ElementalSulfurAttomoles).IsEqualApprox(retained + calibration.ToAttomoles(limited), 0.0001);
    }

    [TestCase("bacterial_rhodopsin")]
    [TestCase("bacterial_sulfidePhototrophy")]
    [TestCase("bacterial_photoferrotrophy")]
    public void PhototrophicInnovationsRequireLightAndDoNotProduceOxygen(string name)
    {
        var process = SimulationParameters.Instance.GetBioProcess(name);
        var dark = CreateBiome(process, 0);
        AssertClose(Run(process, dark, 1, 1, 1).Speed, 0);
        var light = CreateBiome(process);
        var actual = Run(process, light, 1, 1, 1);
        AssertThat(actual.Speed > 0).IsTrue();
        AssertClose(actual.After.GetValueOrDefault(Compound.Oxygen), 0);
        bool pump = name == "bacterial_rhodopsin";
        AssertThat(actual.After.GetValueOrDefault(Compound.ATP) > 0).IsEqual(pump);
        AssertThat(actual.After.GetValueOrDefault(Compound.Glucose) > 0).IsEqual(!pump);
        if (pump)
            return;

        var donor = name == "bacterial_photoferrotrophy" ? Compound.Iron : Compound.Hydrogensulfide;
        AssertThat(actual.Before[donor] > actual.After[donor]).IsTrue();
        var bag = new CompoundBag(100);
        RunProcesses([new TweakedProcess(process)], bag, light, 1, 1);
        AssertClose(bag.GetCompoundAmount(Compound.Glucose), 0);
    }

    [TestCase("rusticyanin")]
    [TestCase("metabolosome")]
    [TestCase("hydrogenase")]
    [TestCase("rhodopsin")]
    [TestCase("thermosynthase")]
    public void EfficiencyImprovesEnergyRecoveryWithoutChangingSpeed(string name)
    {
        var definition = SimulationParameters.Instance.GetOrganelleType(name);
        var system = new OrganelleTemplate(definition, default, 0);
        var efficiency = definition.Sliders["energyEfficiency"];
        var baseline = OrganelleCard.GetMainProcess(system)!;
        var biome = CreateBiome(baseline);
        var original = Run(baseline, biome, 1, 1, 1);
        var upgrades = system.ModifiableUpgrades = new OrganelleUpgrades();
        upgrades.SetSlider(efficiency, efficiency.Max);
        var variant = OrganelleCard.GetMainProcess(system)!;
        var predicted = ProcessSystem.CalculateProcessMaximumSpeed(new TweakedProcess(variant), 1, biome,
            CompoundAmountType.Current, false);
        var actual = Run(variant, biome, 1, 1, 1);
        AssertThat(original.Speed).IsGreater(0.0f);
        AssertClose(actual.Speed, original.Speed);
        AssertClose(predicted.CurrentSpeed, actual.Speed);
        AssertClose(predicted.WritableOutputs[efficiency.Output], actual.After[efficiency.Output]);
        AssertClose(actual.After[efficiency.Output], original.After[efficiency.Output] * 1.05f);
    }

    [TestCase(1, 0.95)]
    [TestCase(2, 0.96)]
    [TestCase(6, 1.0)]
    public void EfficiencyChangesLiveAndPredictedYieldAtConstantInput(int level, double expected)
    {
        var definition = SimulationParameters.Instance.GetOrganelleType("acetogenesis");
        var system = new OrganelleTemplate(definition, new Hex(0, 0), 0);
        var upgrades = system.ModifiableUpgrades = new OrganelleUpgrades();
        upgrades.SetSlider(definition.Sliders["energyEfficiency"], level);
        var active = ProcessSystem.GetOrganelleProcesses(system)[0];
        var process = active.Process;
        var recipe = process.Stoichiometry!;
        AssertThat(recipe.Inputs[Compound.Hydrogen]).IsEqual(12.0);
        AssertThat(recipe.Inputs[Compound.Carbondioxide]).IsEqual(6.0);
        AssertThat(recipe.Outputs[Compound.Glucose]).IsEqualApprox(expected, 1e-8);
        AssertThat(recipe.ResidualCarbon).IsEqualApprox(6 * (1 - expected), 1e-8);
        var biome = CreateBiome(process, 1);
        var predicted = ProcessSystem.CalculateProcessMaximumSpeed(active, 1, biome, CompoundAmountType.Current, false);
        var actual = Run(process, biome, 1, 1, 1);
        AssertClose(actual.Speed, 0.5f);
        AssertClose(predicted.CurrentSpeed, actual.Speed);
        AssertClose(predicted.WritableOutputs[Compound.Glucose], actual.After[Compound.Glucose]);
        var glucose = SimulationParameters.GetCompound(Compound.Glucose);
        AssertClose(actual.After[Compound.Glucose],
            (float)glucose.Physical.FromAttomoles(0.5 * expected * recipe.TurnoverAttomolesPerSecond));
    }

    [TestCase("glycolysis")]
    [TestCase("respiration")]
    [TestCase("photosynthesis")]
    [TestCase("photosynthesisRed")]
    [TestCase("photosynthesisPurple")]
    [TestCase("chromatophore_photosynthesis")]
    [TestCase("chromatophore_photosynthesisRed")]
    [TestCase("chromatophore_photosynthesisPurple")]
    [TestCase("bacterial_rhodopsin")]
    [TestCase("bacterial_sulfidePhototrophy")]
    [TestCase("bacterial_photoferrotrophy")]
    public void MaximumSpeed_AgreesWithRuntimeAndStoichiometry(string processName)
    {
        var process = SimulationParameters.Instance.GetBioProcess(processName);
        foreach (var ambientFactor in new[] { 0.5f, 1.0f, 1.5f })
        {
            var biome = CreateBiome(process, ambientFactor);
            var environmentModifier = Photosynthesis.Efficiency(process.Pigment, biome) *
                MathF.Pow(ambientFactor, process.Inputs.Count(input => input.Key.IsEnvironmental));
            if (processName == "bacterial_photoferrotrophy")
                environmentModifier *= 1.12f / (0.12f + ambientFactor);

            foreach (var (rate, modifier, delta) in new[]
                     {
                         (1.0f, 1.0f, 1.0f), (2, 1, 0.5f), (1, 2, 0.5f), (1, 0.64f, 1), (5, 0.8f, 0.25f),
                     })
            {
                var expected = environmentModifier * (rate * modifier);
                var predicted = ProcessSystem.CalculateProcessMaximumSpeed(new TweakedProcess(process, rate),
                    modifier, biome, CompoundAmountType.Current, false);
                var actual = Run(process, biome, rate, modifier, delta);

                AssertClose(predicted.CurrentSpeed, expected);
                AssertClose(actual.Speed, expected);
                foreach (var input in process.Inputs.Where(input => !input.Key.IsEnvironmental))
                    AssertClose(predicted.WritableInputs[input.Key.ID], input.Value * expected);

                foreach (var output in process.Outputs)
                    AssertClose(predicted.WritableOutputs[output.Key.ID], output.Value * expected);

                foreach (var compound in process.Inputs.Keys.Concat(process.Outputs.Keys)
                             .Where(compound => !compound.IsEnvironmental).Distinct())
                {
                    var netCoefficient = process.Outputs.GetValueOrDefault(compound) -
                        process.Inputs.GetValueOrDefault(compound);
                    AssertClose(actual.After.GetValueOrDefault(compound.ID) -
                        actual.Before.GetValueOrDefault(compound.ID), netCoefficient * expected * delta);
                }
            }
        }
    }

    [TestCase("glycolysis")]
    [TestCase("respiration")]
    [TestCase("photosynthesis")]
    public void MaximumSpeed_EqualRateProductsHaveIdenticalResults(string processName)
    {
        var process = SimulationParameters.Instance.GetBioProcess(processName);
        var biome = CreateBiome(process, 0.7f);
        var first = ProcessSystem.CalculateProcessMaximumSpeed(new TweakedProcess(process, 4), 1,
            biome, CompoundAmountType.Current, false);
        var second = ProcessSystem.CalculateProcessMaximumSpeed(new TweakedProcess(process, 5), 0.8f,
            biome, CompoundAmountType.Current, false);

        AssertThat(first.CurrentSpeed).IsEqual(second.CurrentSpeed);
        AssertThat(first.ATPProduction).IsEqual(second.ATPProduction);
        AssertThat(first.ATPConsumption).IsEqual(second.ATPConsumption);
        AssertThat(first.Efficiency).IsEqual(second.Efficiency);
        AssertThat(first.WritableInputs).IsEqual(second.WritableInputs);
        AssertThat(first.WritableOutputs).IsEqual(second.WritableOutputs);
        AssertThat(first.AvailableAmounts).IsEqual(second.AvailableAmounts);
        AssertThat(first.AvailableRates).IsEqual(second.AvailableRates);
        AssertThat(first.FullSpeedRequiredEnvironmentalInputs).IsEqual(second.FullSpeedRequiredEnvironmentalInputs);
        AssertThat(first.LimitingCompounds).IsEqual(second.LimitingCompounds);
    }

    [TestCase("glycolysis")]
    [TestCase("respiration")]
    [TestCase("photosynthesis")]
    [TestCase("cytotoxinSynthesis")]
    public void ScaleSpeed_KeepsFlowsAndDerivedFieldsConsistent(string processName)
    {
        var process = SimulationParameters.Instance.GetBioProcess(processName);
        var biome = CreateBiome(process);
        var info = ProcessSystem.CalculateProcessMaximumSpeed(new TweakedProcess(process, 2), 0.8f,
            biome, CompoundAmountType.Current, false);
        var available = new Dictionary<Compound, float>(info.AvailableAmounts);
        var rates = new Dictionary<Compound, float>(info.AvailableRates);
        var workMemory = new Dictionary<Compound, float>();

        foreach (var modifier in new[] { 0.5f, 0.0f })
        {
            info.ScaleSpeed(modifier, workMemory);
            var expectedSpeed = modifier == 0 ? 0 : 0.8f;
            AssertClose(info.CurrentSpeed, expectedSpeed);
            AssertClose(info.ATPProduction,
                process.Outputs.GetValueOrDefault(SimulationParameters.GetCompound(Compound.ATP)) * expectedSpeed);
            AssertClose(info.ATPConsumption,
                process.Inputs.GetValueOrDefault(SimulationParameters.GetCompound(Compound.ATP)) * expectedSpeed);

            foreach (var input in process.Inputs)
            {
                if (input.Key.IsEnvironmental)
                {
                    AssertThat(info.FullSpeedRequiredEnvironmentalInputs.ContainsKey(input.Key.ID)).IsTrue();
                    AssertThat(info.FullSpeedRequiredEnvironmentalInputs[input.Key.ID]).IsEqual(input.Value);
                }
                else
                {
                    AssertClose(info.WritableInputs[input.Key.ID], input.Value * expectedSpeed);
                }
            }

            foreach (var output in process.Outputs)
                AssertClose(info.WritableOutputs[output.Key.ID], output.Value * expectedSpeed);

            AssertThat(info.AvailableAmounts).IsEqual(available);
            AssertThat(info.AvailableRates).IsEqual(rates);
        }
    }

    [TestCase]
    public void Runtime_AccumulatesInventoryAndCapacityLimits()
    {
        var process = SimulationParameters.Instance.GetBioProcess("glycolysis");
        float demand = process.Inputs[SimulationParameters.GetCompound(Compound.Glucose)];
        float halfSupply = demand * 0.5f;
        var actual = Run(process, CreateBiome(process), 1, 1, 1, halfSupply, 0.5f);

        AssertClose(actual.Speed, 0.25f);
        AssertClose(actual.After[Compound.Glucose], demand * 0.25f);
        AssertClose(actual.After[Compound.ATP], 0.5f);
    }

    [TestCase(5.0f, 0.5f, true)]
    [TestCase(0.5f, 0.25f, false)]
    [TestCase(0.0f, 0.0f, false)]
    public void Runtime_ReportsOnlyTheTightestInventoryLimit(float space, float fraction, bool inputLimited)
    {
        var process = SimulationParameters.Instance.GetBioProcess("glycolysis");
        float demand = process.Inputs[SimulationParameters.GetCompound(Compound.Glucose)];
        float halfSupply = demand * 0.5f;
        var active = new TweakedProcess(process);
        var bag = new CompoundBag(0);
        bag.AddSpecificCapacityForCompound(Compound.Glucose, 10);
        bag.AddSpecificCapacityForCompound(Compound.ATP, space);
        bag.Compounds[Compound.Glucose] = halfSupply;
        var effects = new List<ProcessModifierEffect>();
        var statistics = RunProcesses([active], bag, CreateBiome(process), 1, 1, effects: effects);
        var limit = effects.Single(e => e.Definition.Source is ProcessModifierSource.Inventory or
            ProcessModifierSource.FreeSpace);
        AssertThat(limit.Compound).IsEqual(inputLimited ? Compound.Glucose : Compound.ATP);
        AssertThat(limit.Input).IsEqual(inputLimited ? halfSupply : space);
        AssertThat(limit.Requirement).IsEqual(inputLimited ? demand : 2);
        AssertThat(limit.Multiplier).IsEqual(fraction);
        AssertThat(statistics.Processes[active].LatestStepSpeed).IsEqual(fraction);
        AssertClose(bag.GetCompoundAmount(Compound.Glucose), halfSupply - demand * fraction);
        AssertClose(bag.GetCompoundAmount(Compound.ATP), 2 * fraction);
    }

    [TestCase]
    public void Runtime_StopsAtOrBelowCumulativeMinimumFraction()
    {
        var process = SimulationParameters.Instance.GetBioProcess("glycolysis");
        float demand = process.Inputs[SimulationParameters.GetCompound(Compound.Glucose)];
        float halfSupply = demand * 0.5f;
        var minimum = Constants.MINIMUM_RUNNABLE_PROCESS_FRACTION;
        foreach (var fraction in new[] { minimum * 0.75f, minimum, float.BitIncrement(minimum) })
        {
            var actual = Run(process, CreateBiome(process), 1, 1, 1, halfSupply, fraction * 2);
            if (fraction <= minimum)
            {
                AssertThat(actual.Speed).IsEqual(0.0f);
                AssertThat(actual.After.GetValueOrDefault(Compound.Glucose)).IsEqual(halfSupply);
                AssertThat(actual.After.GetValueOrDefault(Compound.ATP)).IsEqual(0.0f);
            }
            else
            {
                AssertThat(actual.Speed).IsEqual(fraction);
                AssertThat(actual.After[Compound.Glucose]).IsLess(halfSupply);
                AssertThat(actual.After[Compound.ATP]).IsGreater(0.0f);
            }
        }
    }

    [TestCase("glycolysis")]
    [TestCase("photosynthesis")]
    public void Runtime_PreservesManualAndToxinControls(string processName)
    {
        var process = SimulationParameters.Instance.GetBioProcess(processName);
        foreach (var (manual, toxin) in new[] { (0.0f, 0.0f), (0.5f, 0), (2, 0), (1, 0.5f), (1, -1) })
        {
            var actual = Run(process, CreateBiome(process), 1, 1, 1, manual: manual, toxin: toxin);
            float toxinModifier = 1;
            if (process.Outputs.ContainsKey(SimulationParameters.GetCompound(Compound.ATP)))
            {
                if (toxin < 0)
                {
                    toxinModifier = 0;
                }
                else if (toxin > 0)
                {
                    toxinModifier = toxin;
                }
            }

            AssertClose(actual.Speed, MathF.Min(manual, 1) * toxinModifier);
        }
    }

    [TestCase("respiration")]
    [TestCase("photosynthesis")]
    public void WorldEffect_UsesEffectiveSpeedAndIndependentBalance(string processName)
    {
        var process = SimulationParameters.Instance.GetBioProcess(processName);
        var actual = ProcessSystem.CalculateEffectiveProcessSpeedForEffect(new TweakedProcess(process, 2),
            0.5f, CreateBiome(process), 0.8f, 1.05f, null);
        var expected = 2 * (0.8f * 1.05f) * (process.IsMetabolismProcess ? 0.5f : 1);
        AssertClose(actual, expected);
    }

    [TestCase]
    public void MaximumSpeed_DistinguishesBiomePresenceFromStoredInputs()
    {
        var process = SimulationParameters.Instance.GetBioProcess("glycolysis");
        var biome = CreateBiome(process);
        biome.ChangeableCompounds.Remove(Compound.Glucose);
        var tweaked = new TweakedProcess(process);
        AssertThat(ProcessSystem.CalculateProcessMaximumSpeed(tweaked, 1, biome, CompoundAmountType.Current, true)
            .CurrentSpeed).IsEqual(0.0f);
        AssertThat(ProcessSystem.CalculateProcessMaximumSpeed(tweaked, 1, biome, CompoundAmountType.Current, false)
            .CurrentSpeed).IsEqual(1.0f);
        AssertThat(Run(process, biome, 1, 1, 1).Speed).IsEqual(1.0f);

        biome.Chunks["food"] = new ChunkConfiguration
        {
            Density = 1,
            Compounds = new Dictionary<Compound, ChunkConfiguration.ChunkCompound>
            {
                [Compound.Glucose] = new() { Amount = 1 },
            },
        };
        AssertThat(ProcessSystem.CalculateProcessMaximumSpeed(tweaked, 1, biome, CompoundAmountType.Current, true)
            .CurrentSpeed).IsEqual(1.0f);

        var toxin = SimulationParameters.Instance.GetBioProcess("cytotoxinSynthesis");
        var empty = new BiomeConditions(new Dictionary<Compound, BiomeCompoundProperties>(), null, null, null, null)
        {
            Chunks = new Dictionary<string, ChunkConfiguration>(),
        };
        AssertThat(ProcessSystem.CalculateProcessMaximumSpeed(new TweakedProcess(toxin), 1,
            empty, CompoundAmountType.Current, true).CurrentSpeed).IsEqual(1.0f);
    }

    [TestCase]
    public void MaximumSpeed_SelectsRequestedTimeWhileRuntimeUsesCurrent()
    {
        var process = SimulationParameters.Instance.GetBioProcess("photosynthesis");
        var biome = CreateBiome(process);
        biome.CurrentCompoundAmounts[Compound.Sunlight] = new BiomeCompoundProperties { Ambient = 0.5f };
        biome.AverageCompounds[Compound.Sunlight] = new BiomeCompoundProperties { Ambient = 0.25f };
        var tweaked = new TweakedProcess(process, 2);
        AssertClose(ProcessSystem.CalculateProcessMaximumSpeed(tweaked, 0.8f, biome,
            CompoundAmountType.Current, false).CurrentSpeed, 0.8f);
        AssertClose(ProcessSystem.CalculateProcessMaximumSpeed(tweaked, 0.8f, biome,
            CompoundAmountType.Average, false).CurrentSpeed, 0.4f);
        AssertClose(Run(process, biome, 2, 0.8f, 1).Speed, 0.8f);

        biome.CurrentCompoundAmounts[Compound.Sunlight] = new BiomeCompoundProperties { Ambient = 0 };
        AssertThat(ProcessSystem.CalculateProcessMaximumSpeed(tweaked, 0.8f, biome,
            CompoundAmountType.Current, false).CurrentSpeed).IsEqual(0.0f);
        AssertThat(Run(process, biome, 2, 0.8f, 1).Speed).IsEqual(0.0f);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Runtime_MultipleConstraintsPreserveStoichiometryInEitherOrder(bool reverse)
    {
        var inputs = new[] { Compound.Glucose, Compound.Ammonia };
        var outputs = new[] { Compound.ATP, Compound.Oxytoxy };
        if (reverse)
        {
            Array.Reverse(inputs);
            Array.Reverse(outputs);
        }

        var process = CreateSyntheticProcess(inputs, outputs);
        var bag = new CompoundBag(0);
        bag.Compounds[Compound.Glucose] = 0.5f;
        bag.Compounds[Compound.Ammonia] = 0.25f;
        bag.AddSpecificCapacityForCompound(Compound.ATP, 0.125f);
        bag.AddSpecificCapacityForCompound(Compound.Oxytoxy, 0.0625f);
        var tweaked = new TweakedProcess(process);
        var statistics = RunProcesses(new List<TweakedProcess> { tweaked }, bag, CreateBiome(process), 1, 1);

        AssertThat(statistics.Processes[tweaked].CurrentSpeed).IsEqual(0.0625f);
        AssertThat(bag.GetCompoundAmount(Compound.Glucose)).IsEqual(0.4375f);
        AssertThat(bag.GetCompoundAmount(Compound.Ammonia)).IsEqual(0.1875f);
        AssertThat(bag.GetCompoundAmount(Compound.ATP)).IsEqual(0.0625f);
        AssertThat(bag.GetCompoundAmount(Compound.Oxytoxy)).IsEqual(0.0625f);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Runtime_CumulativeMinimumAppliesAcrossInputsOrOutputs(bool limitOutputs)
    {
        var process = CreateSyntheticProcess(new[] { Compound.Glucose, Compound.Ammonia },
            new[] { Compound.ATP, Compound.Oxytoxy });
        var minimum = Constants.MINIMUM_RUNNABLE_PROCESS_FRACTION;
        foreach (var fraction in new[] { minimum * 0.75f, minimum, float.BitIncrement(minimum) })
        {
            var bag = new CompoundBag(0);
            if (limitOutputs)
            {
                bag.Compounds[Compound.Glucose] = 1;
                bag.Compounds[Compound.Ammonia] = 1;
                bag.AddSpecificCapacityForCompound(Compound.ATP, 0.5f);
                bag.AddSpecificCapacityForCompound(Compound.Oxytoxy, fraction);
            }
            else
            {
                bag.Compounds[Compound.Glucose] = 0.5f;
                bag.Compounds[Compound.Ammonia] = fraction;
                bag.AddSpecificCapacityForCompound(Compound.ATP, 10);
                bag.AddSpecificCapacityForCompound(Compound.Oxytoxy, 10);
            }

            var before = new Dictionary<Compound, float>(bag.Compounds);
            var tweaked = new TweakedProcess(process);
            var statistics = RunProcesses(new List<TweakedProcess> { tweaked }, bag, CreateBiome(process), 1, 1);
            if (fraction <= minimum)
            {
                AssertThat(statistics.Processes[tweaked].CurrentSpeed).IsEqual(0.0f);
                AssertThat(bag.GetCompoundAmount(Compound.Glucose)).IsEqual(before[Compound.Glucose]);
                AssertThat(bag.GetCompoundAmount(Compound.Ammonia)).IsEqual(before[Compound.Ammonia]);
                AssertThat(bag.GetCompoundAmount(Compound.ATP)).IsEqual(0.0f);
                AssertThat(bag.GetCompoundAmount(Compound.Oxytoxy)).IsEqual(0.0f);
            }
            else
            {
                AssertThat(statistics.Processes[tweaked].CurrentSpeed).IsEqual(fraction);
                AssertThat(bag.GetCompoundAmount(Compound.ATP)).IsEqual(fraction);
                AssertThat(bag.GetCompoundAmount(Compound.Oxytoxy)).IsEqual(fraction);
            }
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Runtime_SharedInventoryIsConsumedInProcessOrder(bool reverse)
    {
        var first = new TweakedProcess(SimulationParameters.Instance.GetBioProcess("glycolysis"));
        var second = new TweakedProcess(SimulationParameters.Instance.GetBioProcess("glycolysis_cytoplasm"));
        if (reverse)
            (first, second) = (second, first);

        var glucose = SimulationParameters.GetCompound(Compound.Glucose);
        var atp = SimulationParameters.GetCompound(Compound.ATP);
        var bag = new CompoundBag(10);
        bag.Compounds[Compound.Glucose] = first.Process.Inputs[glucose];
        var statistics =
            RunProcesses(new List<TweakedProcess> { first, second }, bag, CreateBiome(first.Process), 1, 1);
        AssertThat(statistics.Processes[first].CurrentSpeed).IsEqual(1.0f);
        AssertThat(statistics.Processes[second].CurrentSpeed).IsEqual(0.0f);
        AssertThat(bag.GetCompoundAmount(Compound.Glucose)).IsEqual(0.0f);
        AssertThat(bag.GetCompoundAmount(Compound.ATP)).IsEqual(first.Process.Outputs[atp]);
    }

    /// <summary>
    ///   Synthetic stoichiometry exercises multiple ordinary inputs/outputs through the real ECS system.
    /// </summary>
    private static BioProcess CreateSyntheticProcess(IEnumerable<Compound> inputs, IEnumerable<Compound> outputs)
    {
        var process = new BioProcess { Name = "Multiple constraints", InternalName = "testMultipleConstraints" };
        foreach (var input in inputs)
            process.Inputs.Add(SimulationParameters.GetCompound(input), 1);

        foreach (var output in outputs)
            process.Outputs.Add(SimulationParameters.GetCompound(output), 1);

        return process;
    }

    private static BiomeConditions CreateBiome(BioProcess process, float ambientFactor = 1)
    {
        var compounds = new Dictionary<Compound, BiomeCompoundProperties>();
        foreach (var compound in SimulationParameters.Instance.GetAllCompounds().Values)
        {
            compounds[compound.ID] = new BiomeCompoundProperties
            {
                Ambient = compound.ID == Compound.Temperature ? 15 : 0,
                Amount = 1000,
                Density = 1,
            };
        }

        foreach (var input in process.Inputs.Where(input => input.Key.IsEnvironmental))
        {
            compounds[input.Key.ID] = new BiomeCompoundProperties
            {
                Ambient = input.Value * ambientFactor,
                Amount = 1000,
                Density = 1,
            };
        }

        return new BiomeConditions(compounds, null, null, null, null)
        {
            Chunks = new Dictionary<string, ChunkConfiguration>(),
        };
    }

    private static RunResult Run(BioProcess process, BiomeConditions biome, float rate, float modifier, float delta,
        float? glucose = null, float? atpCapacity = null, float manual = 1, float toxin = 0)
    {
        var bag = new CompoundBag(0);
        foreach (var compound in SimulationParameters.Instance.GetAllCompounds().Values)
        {
            bag.AddSpecificCapacityForCompound(compound.ID,
                compound.ID == Compound.ATP && atpCapacity.HasValue ? atpCapacity.Value : 1000000);
        }

        foreach (var input in process.Inputs.Where(input => !input.Key.IsEnvironmental))
            bag.Compounds[input.Key.ID] = input.Value * 100;

        if (glucose.HasValue)
            bag.Compounds[Compound.Glucose] = glucose.Value;

        var before = new Dictionary<Compound, float>(bag.Compounds);
        var tweaked = new TweakedProcess(process, rate) { SpeedMultiplier = manual };
        var statistics = RunProcesses(new List<TweakedProcess> { tweaked }, bag, biome, modifier, delta, toxin);
        var speed = statistics.Processes.TryGetValue(tweaked, out var processStatistics) ?
            processStatistics.CurrentSpeed :
            0;
        return new RunResult(before, new Dictionary<Compound, float>(bag.Compounds), speed);
    }

    private static ProcessStatistics RunProcesses(List<TweakedProcess> processes, CompoundBag bag,
        BiomeConditions biome, float modifier, float delta, float toxin = 0,
        List<ProcessModifierEffect>? effects = null)
    {
        using var world = new TestWorldSimulation();
        var statistics = new ProcessStatistics();
        if (effects != null)
            statistics.GetAndMarkUsed(processes[0]).ModifierEffects = effects;

        world.EntitySystem.Create(new CompoundStorage { Compounds = bag },
            new BioProcesses
            {
                ActiveProcesses = processes,
                ProcessStatistics = statistics,
                ATPProductionSpeedModifier = toxin,
            },
            new MicrobeEnvironmentalEffects { ProcessSpeedModifier = modifier });
        var system = new ProcessSystem(world.EntitySystem);
        system.SetBiome(biome);
        system.BeforeUpdate(delta);
        system.Update(delta);
        system.AfterUpdate(delta);
        return statistics;
    }

    private static void AssertClose(float actual, float expected)
    {
        AssertThat(float.IsFinite(actual)).IsTrue();
        AssertThat(MathF.Abs(actual - expected) <= 1e-7f + MathF.Abs(expected) * 1e-5f).IsTrue();
    }

    private sealed record RunResult(Dictionary<Compound, float> Before, Dictionary<Compound, float> After, float Speed);
}
