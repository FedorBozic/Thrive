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
    public void PilusSlidersPreviewAndChargeIndependentProteinAndSurfaceCosts()
    {
        var definition = SimulationParameters.Instance.GetOrganelleType("pilus");
        var system = new OrganelleTemplate(definition, default, 0);
        var adhesion = definition.Sliders[PilusStrength.AdhesionId];
        var locomotion = definition.Sliders[PilusStrength.LocomotionId];
        var initial = BacterialPhysiology.SystemDemand(system, 1, null, 1);
        var adhesive = BacterialPhysiology.SystemDemand(system, 1, system, 1, adhesion);
        var mobile = BacterialPhysiology.SystemDemand(system, 1, system, 1, locomotion);
        AssertThat(adhesive.Enzymes).IsGreater(mobile.Enzymes);
        AssertThat(mobile.Enzymes).IsGreater(initial.Enzymes);
        AssertThat(mobile.Surface).IsGreater(adhesive.Surface);
        AssertThat(adhesive.Surface).IsGreater(initial.Surface);

        var upgrades = system.ModifiableUpgrades = new OrganelleUpgrades();
        upgrades.SetSlider(adhesion, 1);
        AssertThat(BacterialPhysiology.SystemDemand(system, 1, null, 1) == adhesive).IsTrue();
        var preview = BacterialPhysiology.SystemDemand(system, 1, system, 2, locomotion);
        upgrades.SetSlider(locomotion, 2);
        AssertThat(BacterialPhysiology.SystemDemand(system, 1, null, 1) == preview).IsTrue();
        AssertThat(BacterialExpression.SliderCost(definition, null, upgrades)).IsEqual(15.0);
        AssertThat(BacterialExpression.SliderCost(definition, upgrades, null)).IsEqual(6.0);
    }

    [TestCase]
    public void PilusStrengthPreviewsKeepTheInstalledFibreCount()
    {
        var definition = SimulationParameters.Instance.GetOrganelleType("pilus");
        var upgrades = new OrganelleUpgrades { CustomUpgradeData = new PilusUpgrades(PilusArrangement.Bipolar, 12) };
        var system = new OrganelleTemplate(definition, default, 0) { ModifiableUpgrades = upgrades };
        var adhesion = definition.Sliders[PilusStrength.AdhesionId];
        var locomotion = definition.Sliders[PilusStrength.LocomotionId];
        var initial = BacterialPhysiology.SystemDemand(system, 1, null, 1);
        AssertThat(initial.Surface).IsEqualApprox(0.08f, 0.000001f);
        AssertThat(initial.Enzymes).IsEqualApprox(0.08f, 0.000001f);
        upgrades.SetSlider(adhesion, 5);
        var preview = BacterialPhysiology.SystemDemand(system, 1, system, 5, locomotion);
        AssertThat(preview.Surface).IsEqualApprox(0.34f, 0.000001f);
        AssertThat(preview.Enzymes).IsEqualApprox(0.34f, 0.000001f);
        upgrades.SetSlider(locomotion, 5);
        AssertThat(BacterialPhysiology.SystemDemand(system, 1, null, 1) == preview).IsTrue();
    }

    [TestCase(-65)]
    [TestCase(0)]
    [TestCase(700)]
    public void AllPilusLayoutsCountTotalFibresWithoutMultiplyingStrength(int volumeChange)
    {
        var shape = new MorphologySettings { VolumeChange = volumeChange };
        var body = new BacterialGeometry(shape);
        var definition = SimulationParameters.Instance.GetOrganelleType("pilus");
        var upgrades = new OrganelleUpgrades();
        upgrades.SetSlider(definition.Sliders[PilusStrength.AdhesionId], 1);
        upgrades.SetSlider(definition.Sliders[PilusStrength.LocomotionId], 2);
        var system = new OrganelleTemplate(definition, default, 0)
        {
            ModifiableUpgrades = upgrades,
            BacterialGeometry = body,
        };

        foreach (var arrangement in Enum.GetValues<PilusArrangement>())
        {
            var (minimum, maximum, step, _) = PilusUpgrades.Range(arrangement);
            for (int count = minimum; count <= maximum; count += step)
            {
                upgrades.CustomUpgradeData = new PilusUpgrades(arrangement, count, 80, -25);
                var budget = BacterialPhysiology.Calculate([system], shape);
                AssertThat(budget.CytoplasmLoad).IsEqualApprox(0.08f / body.Volume, 0.000001f);
                AssertThat(budget.MembraneLoad).IsEqualApprox((0.112f + 0.005f * count) / body.Area, 0.000001f);
                AssertThat(budget.ProteinLoad).IsEqualApprox((0.084f + 0.005f * count) / body.Volume, 0.000001f);
                AssertThat(BacterialExpression.Construction(system)).IsEqualApprox(1.64f, 0.000001f);
                AssertThat(BacterialExpression.Maintenance(system)).IsEqual(0.0f);
            }
        }
    }

    [TestCase]
    public void ExpressionAndEfficiencyHaveSeparateCostsAndEffects()
    {
        var definition = SimulationParameters.Instance.GetOrganelleType("acetogenesis");
        var system = new OrganelleTemplate(definition, new Hex(0, 0), 0);
        var expression = definition.Sliders["expression"];
        var efficiency = definition.Sliders["energyEfficiency"];
        var initial = ProcessSystem.GetOrganelleProcesses(system)[0];
        var demand = BacterialPhysiology.SystemDemand(system, 1, null, 1);
        var upgrades = system.ModifiableUpgrades = new OrganelleUpgrades();
        AssertThat(expression.Level(null)).IsEqual(1);
        AssertThat(efficiency.Level(null)).IsEqual(1);
        upgrades.SetSlider(expression, 6);
        var expressed = BacterialPhysiology.SystemDemand(system, 1, null, 1);
        AssertThat(expressed.Interior).IsEqual(demand.Interior * 1.5f);
        AssertThat(expressed.Surface).IsEqual(demand.Surface * 1.5f);
        AssertThat(expressed.Enzymes).IsEqual(demand.Enzymes * 1.5f);
        AssertThat(BacterialExpression.SliderCost(definition, null, upgrades)).IsEqual(5.0);
        AssertThat(BacterialExpression.SliderCost(definition, upgrades, null)).IsEqual(2.5);
        var before = upgrades.Clone();
        var active = ProcessSystem.GetOrganelleProcesses(system)[0];
        AssertThat(active.Rate).IsEqual(initial.Rate * 1.5f);
        upgrades.SetSlider(efficiency, 2);
        var improved = ProcessSystem.GetOrganelleProcesses(system)[0];
        AssertThat(improved.Rate).IsEqual(active.Rate);
        AssertThat(BacterialPhysiology.SystemDemand(system, 1, null, 1) == expressed).IsTrue();
        AssertThat(BacterialExpression.SliderCost(definition, before, upgrades)).IsEqual(20.0);
        AssertThat(BacterialExpression.SliderCost(definition, upgrades, before)).IsEqual(15.0);
        AssertThat(efficiency.Level(before)).IsEqual(1);
        AssertThat(improved.Process.Stoichiometry!.Outputs[Compound.Glucose]).IsEqual(0.96);
        AssertThat(initial.Process.Stoichiometry!.Outputs[Compound.Glucose]).IsEqual(0.95);
        upgrades.SetSlider(efficiency, 100);
        AssertThat(efficiency.Level(upgrades)).IsEqual(efficiency.Max);
        upgrades.SetSlider(efficiency, -100);
        AssertThat(efficiency.Level(upgrades)).IsEqual(efficiency.Min);
        upgrades.SetSlider(efficiency, efficiency.Default);
        AssertThat(upgrades.Equals(before)).IsTrue();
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
        var effects = new List<ProcessModifierEffect>();
        var result = modifiers.GetBreakdown(process, biome, scores, CompoundAmountType.Current, effects);
        var active = new TweakedProcess(process, 2);
        var prediction = ProcessSystem.CalculateProcessMaximumSpeed(active, result.Cell.ProcessSpeedModifier, biome,
            CompoundAmountType.Current, false);
        AssertThat(prediction.CurrentSpeed > 0).IsTrue();
        AssertThat(prediction.CurrentSpeed).IsEqual(result.Ambient *
            (active.Rate * result.Cell.ProcessSpeedModifier));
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
        var effects = new List<ProcessModifierEffect>(24);
        var scores = new ToleranceResult { TemperatureScore = 0.91, PressureScore = 1.1, OxygenScore = 1, UVScore = 1 };
        var modifiers = parameters.ProcessModifiers;
        const CompoundAmountType point = CompoundAmountType.Current;
        float total = modifiers.GetBreakdown(process, biome, scores, point, effects).Cell.ProcessSpeedModifier;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; ++i)
        {
            total += modifiers.GetBreakdown(process, biome, scores, point, effects).Cell.ProcessSpeedModifier;
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        AssertThat(total > 0).IsTrue();
        AssertThat(allocated).IsEqual(0L);
    }
}
