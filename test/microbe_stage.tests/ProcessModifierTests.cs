using System;
using System.Collections.Generic;
using GdUnit4;
using Systems;
using ThriveScriptsShared;
using static GdUnit4.Assertions;

/// <summary>
///   Checks the breakdown against the process rates and environment used by the simulation.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class ProcessModifierTests
{
    [TestCase]
    public void CapacityAppliesBeforeMergingAndProteinSpeedAppliesOnce()
    {
        var parameters = SimulationParameters.Instance;
        var process = parameters.GetBioProcess("glycolysis");
        var biome = parameters.GetBiome("aavolcanic_vent").Conditions;
        var protein = new ProteinAdaptation(4, -2, 3, 25, 7);
        var first = new OrganelleUpgrades { Expression = 2.17f, Development = 2, Protein = protein };
        var second = new OrganelleUpgrades { Expression = 0.45f, Protein = protein };
        var effects = new List<ProcessModifierEffect>();
        var breakdown = parameters.ProcessModifiers.GetBreakdown(first, process, biome, effects);

        AssertThat(effects.Count).IsEqual(5);
        AssertThat(effects[0].Input).IsEqual(first.Expression);
        AssertThat(effects[1].Input).IsEqual((float)first.Development);
        AssertThat(effects[2].Multiplier).IsEqual(protein.Catalysis);
        AssertThat(effects[3].Input).IsEqual((float)protein.Bias);
        AssertThat(effects[4].Input).IsEqual((float)protein.Local);
        AssertThat(effects[0].Multiplier * effects[1].Multiplier).IsEqual(breakdown.Capacity);
        AssertThat(effects[2].Multiplier * effects[3].Multiplier * effects[4].Multiplier).IsEqual(breakdown.Speed);
        AssertThat(breakdown.Speed).IsEqual(protein.Factor(process, biome));

        var other = parameters.ProcessModifiers.GetBreakdown(second, process, biome, effects);
        AssertThat(effects.Count).IsEqual(5);
        AssertThat(effects[1].Visible).IsFalse();
        const float baseRate = 1.31f;
        const float modifier = 0.73f;
        var merged = new List<TweakedProcess>();
        var source = new List<TweakedProcess> { new(process, baseRate) };
        ProcessSystem.MergeProcessLists(merged, first.GetExpressedProcesses(source));
        ProcessSystem.MergeProcessLists(merged, second.GetExpressedProcesses(source));
        AssertThat(merged.Count).IsEqual(1);
        float capacity = baseRate * breakdown.Capacity + baseRate * other.Capacity;
        AssertThat(merged[0].Rate).IsEqual(capacity);
        var speed = ProcessSystem.CalculateProcessMaximumSpeed(merged[0], modifier, biome,
            CompoundAmountType.Current, false);
        AssertThat(speed.CurrentSpeed).IsEqual(capacity * modifier * breakdown.Speed);
    }

    [TestCase]
    public void NeutralRowsAreAvailableWithTranslatedMetadata()
    {
        var parameters = SimulationParameters.Instance;
        var process = parameters.GetBioProcess("respiration");
        var biome = parameters.GetBiome("default").Conditions;
        var effects = new List<ProcessModifierEffect>();
        var result = parameters.ProcessModifiers.GetBreakdown(null, process, biome, effects);
        AssertThat(result.Capacity).IsEqual(1.0f);
        AssertThat(result.Speed).IsEqual(1.0f);
        AssertThat(effects.Count).IsEqual(5);
        foreach (var effect in effects)
        {
            AssertThat(effect.Visible).IsFalse();
            var definition = effect.Definition;
            AssertThat(parameters.ProcessModifiers.Definitions[definition.InternalName] == definition).IsTrue();
            AssertThat(definition.Name.Contains('_')).IsFalse();
            AssertThat(definition.Description.Contains('_')).IsFalse();
        }
    }

    [TestCase(0.1f, 5.0f, 0.1f)]
    [TestCase(0.9f, 0.5f, 0.05f)]
    [TestCase(0.9f, -1.0f, 0.0f)]
    public void ProteinUsesLimitingAmbientOrCloudSupply(float oxygen, float glucose, float supply)
    {
        var process = SimulationParameters.Instance.GetBioProcess("respiration");
        var compounds = new Dictionary<Compound, BiomeCompoundProperties>
        {
            [Compound.Oxygen] = new() { Ambient = oxygen },
            [Compound.Glucose] = new() { Amount = glucose, Density = 0.5f },
            [Compound.Temperature] = new() { Ambient = 14 },
        };
        var biome = new BiomeConditions(compounds, null, null, null, null) { Ph = 6.1f };
        var protein = new ProteinAdaptation(3, -4, 2, 25, 8);
        AssertThat(protein.Factor(process, biome)).IsEqual(protein.Performance(supply, 14, 6.1f));
    }

    [TestCase]
    public void MissingExternalSubstratesUseTheCrossover()
    {
        var process = SimulationParameters.Instance.GetBioProcess("respiration");
        var biome = new BiomeConditions([], null, null, null, null);
        for (int bias = -4; bias <= 4; ++bias)
        {
            var protein = new ProteinAdaptation(3, bias, 2, 25, 8);
            AssertThat(protein.Factor(process, biome)).IsEqual(protein.Performance(8.0f / 7, 20, 7));
        }
    }

    [TestCase]
    public void RejectsUnknownDuplicateAndIncompatibleLinks()
    {
        var parameters = SimulationParameters.Instance;
        var source = parameters.GetBioProcess("bacterial_photoferrotrophy");
        var modifiers = parameters.ProcessModifiers;
        BioProcess Reaction(params string[] links)
        {
            return new BioProcess
            {
                InternalName = "test",
                Inputs = source.Inputs,
                Outputs = source.Outputs,
                Modifiers = links,
            };
        }

        AssertThrown(() => modifiers.ResolveLinks(Reaction("missing"))).IsInstanceOf<InvalidRegistryDataException>();
        AssertThrown(() => modifiers.ResolveLinks(Reaction("lightAntenna", "lightAntenna")))
            .IsInstanceOf<InvalidRegistryDataException>();
        AssertThrown(() => modifiers.ResolveLinks(Reaction("pumpTransport")))
            .IsInstanceOf<InvalidRegistryDataException>();
        AssertThrown(() => modifiers.ResolveLinks(Reaction("ambientSupply")))
            .IsInstanceOf<InvalidRegistryDataException>();
    }

    [TestCase]
    public void LightResponseAppliesOnceAndDissolvedIronOnlyLimitsPatchProduction()
    {
        var parameters = SimulationParameters.Instance;
        var modifiers = parameters.ProcessModifiers;
        var process = parameters.GetBioProcess("bacterial_photoferrotrophy");
        var biome = new BiomeConditions(new Dictionary<Compound, BiomeCompoundProperties>
        {
            [Compound.Sunlight] = new() { Ambient = 0.01f },
            [Compound.Carbondioxide] = new() { Ambient = 0.15f },
            [Compound.Iron] = new() { Amount = 4, Density = 0.5f },
        }, null, null, null, null) { Chunks = new Dictionary<string, ChunkConfiguration>() };
        var scores = new ToleranceResult { TemperatureScore = 0.6, PressureScore = 1.01, OxygenScore = 1, UVScore = 1 };
        var protein = new ProteinAdaptation(3, -2, 1, 20, 7);
        var upgrades = new OrganelleUpgrades { Expression = 2, Development = 2, Protein = protein };
        var effects = new List<ProcessModifierEffect>();
        var result = modifiers.GetBreakdown(upgrades, process, biome, scores, CompoundAmountType.Current, effects);
        var active = new TweakedProcess(process, result.System.Capacity) { Protein = protein };
        var prediction = ProcessSystem.CalculateProcessMaximumSpeed(active, result.Cell.ProcessSpeedModifier, biome,
            CompoundAmountType.Current, false);
        AssertThat(prediction.CurrentSpeed > 0).IsTrue();
        AssertThat(prediction.CurrentSpeed).IsEqual(result.Ambient *
            (active.Rate * result.Cell.ProcessSpeedModifier * result.System.Speed));
        AssertThat(effects.FindAll(e => e.Definition.InternalName == "pigmentEfficiency").Count).IsEqual(1);
        var light = effects.FindAll(e => e.Definition.InternalName == "lightAntenna");
        AssertThat(light.Count).IsEqual(1);
        AssertThat(light[0].Input).IsEqual(0.01f);
        AssertThat(light[0].Multiplier).IsEqual(1.12f * 0.01f / (0.12f + 0.01f));
        AssertThat(effects.Exists(e => e.Definition.Target == ProcessModifierTarget.PatchProduction)).IsFalse();
        AssertThat(modifiers.Environment.PatchProductionFactor(process, biome, effects)).IsEqual(0.5f);
        AssertThat(effects[^1].Compound).IsEqual(Compound.Iron);
        AssertThat(effects[^1].Multiplier).IsEqual(0.5f);
        AssertThat(modifiers.Environment.PumpTransport(0.25, effects)).IsEqual(1.5);
        AssertThat(effects[^1].Definition.Target).IsEqual(ProcessModifierTarget.OrganicUptake);
    }

    [TestCase]
    public void SelfSupplyReplacesTheBiomeAvailabilityCheck()
    {
        var process = SimulationParameters.Instance.GetBioProcess("glycolysis");
        var active = new TweakedProcess(process);
        var biome = new BiomeConditions([], null, null, null, null) { Chunks = [] };
        var effects = new List<ProcessModifierEffect>();
        var absent = ProcessSystem.CalculateProcessMaximumSpeed(active, 1, biome, CompoundAmountType.Current,
            true, effects);
        AssertThat(absent.CurrentSpeed).IsEqual(0.0f);
        AssertThat(effects[0].Definition.InternalName).IsEqual("biomeSupply");
        AssertThat(effects[0].Compound).IsEqual(Compound.Glucose);
        AssertThat(effects[0].Multiplier).IsEqual(0.0f);

        var limits = new SelfSupplyLimits();
        limits.Reset(CompoundAmountType.Current, 0);
        limits.SetProcessLimit(process, new SelfSupplyLimits.ProcessLimit(0.25f, Compound.Glucose));
        effects.Clear();
        var supplied = ProcessSystem.CalculateProcessMaximumSpeed(active, 1, biome, CompoundAmountType.Current,
            limits, effects);
        AssertThat(supplied.CurrentSpeed).IsEqual(0.25f);
        AssertThat(effects[0].Definition.InternalName).IsEqual("selfSupply");
        AssertThat(effects[0].Compound).IsEqual(Compound.Glucose);
        AssertThat(effects[0].Multiplier).IsEqual(0.25f);
        AssertThat(effects.Exists(e => e.Definition.InternalName == "biomeSupply")).IsFalse();
    }

    [TestCase]
    public void RepeatedEvaluationNeedsNoManagedAllocations()
    {
        var parameters = SimulationParameters.Instance;
        var process = parameters.GetBioProcess("bacterial_photoferrotrophy");
        var biome = parameters.GetBiome("default").Conditions;
        var protein = new ProteinAdaptation(4, 3, 2, 25, 8);
        var upgrades = new OrganelleUpgrades { Expression = 2.4f, Development = 2, Protein = protein };
        var effects = new List<ProcessModifierEffect>(24);
        var scores = new ToleranceResult { TemperatureScore = 0.91, PressureScore = 1.1, OxygenScore = 1, UVScore = 1 };
        var modifiers = parameters.ProcessModifiers;
        const CompoundAmountType point = CompoundAmountType.Current;
        float total = modifiers.GetBreakdown(upgrades, process, biome, scores, point, effects).System.Speed;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; ++i)
        {
            total += protein.Factor(process, biome);
            total += modifiers.GetBreakdown(upgrades, process, biome, scores, point, effects).System.Speed;
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        AssertThat(total > 0).IsTrue();
        AssertThat(allocated).IsEqual(0L);
    }
}
