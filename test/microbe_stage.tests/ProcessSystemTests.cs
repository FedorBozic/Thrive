using System.Collections.Generic;
using GdUnit4;
using Systems;
using static GdUnit4.Assertions;

/// <summary>
///   Tests how organelle processes become the active processes of a cell.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class ProcessSystemTests
{
    [TestCase]
    public void PathwayLevelsStartAtOneAndScaleOnlyTheirOwnReaction()
    {
        foreach (var definition in SimulationParameters.Instance.GetAllOrganelles())
        {
            if (definition.ExpressionSlider is not { } expression)
                continue;

            var system = new OrganelleTemplate(definition, default, 0);
            var initial = ProcessSystem.GetOrganelleProcesses(system);
            AssertThat(expression.Level(null)).IsEqual(1);
            AssertThat(expression.Factor(1)).IsEqual(1.0f);
            var settings = system.ModifiableUpgrades = new OrganelleUpgrades();
            settings.SetSlider(expression, 2);
            var active = ProcessSystem.GetOrganelleProcesses(system);
            for (int i = 0; i < initial.Count; ++i)
            {
                var multiplier = initial[i].Process.InternalName == expression.Process ? 1.1f : 1.0f;
                AssertThat(active[i].Rate).IsEqualApprox(initial[i].Rate * multiplier, 0.00001f);
                AssertThat(active[i].Process).IsSame(initial[i].Process);
            }

            if (!definition.Sliders.TryGetValue("energyEfficiency", out var efficiency))
                continue;

            AssertThat(efficiency.Level(null)).IsEqual(1);
            var product = SimulationParameters.GetCompound(efficiency.Output);
            var baseline = OrganelleCard.GetMainProcess(system)!;
            AssertThat(baseline.InternalName).IsEqual(efficiency.Process);
            settings.SetSlider(efficiency, efficiency.Max);
            var improved = OrganelleCard.GetMainProcess(system)!;
            AssertThat(improved.Outputs[product]).IsGreater(baseline.Outputs[product]);
            AssertThat(improved.Inputs).IsEqual(baseline.Inputs);
            AssertThat(efficiency.YieldAt(efficiency.Max)).IsEqualApprox(
                efficiency.YieldAt(1) + (efficiency.Max - 1) * efficiency.PerLevel, 0.00001);
            AssertThat(BacterialExpression.Investment(definition, settings)).IsEqual(1.1f);
        }
    }

    [TestCase("chromatophore", "pigmentPurple", "chromatophore_photosynthesisPurple")]
    [TestCase("chloroplast", "pigmentRed", "photosynthesisRed")]
    [TestCase("oxytoxyProteins", "macrolide", "bacterial_macrolideSynthesis")]
    [TestCase("oxytoxy", "channel", "channelInhibitorSynthesis")]
    public void ExpressionFollowsReplacementReaction(string name, string upgrade, string reaction)
    {
        var definition = SimulationParameters.Instance.GetOrganelleType(name);
        var settings = new OrganelleUpgrades { ModifiableUnlockedFeatures = [upgrade] };
        var system = new OrganelleTemplate(definition, default, 0) { ModifiableUpgrades = settings };
        var initial = ProcessSystem.GetOrganelleProcesses(system);
        settings.SetSlider(definition.ExpressionSlider!, 2);
        AssertThat(OrganelleCard.GetMainProcess(system)!.InternalName).IsEqual(reaction);
        var active = ProcessSystem.GetOrganelleProcesses(system);
        for (int i = 0; i < initial.Count; ++i)
        {
            var multiplier = initial[i].Process.InternalName == reaction ? 1.1f : 1.0f;
            AssertThat(active[i].Rate).IsEqualApprox(initial[i].Rate * multiplier, 0.00001f);
        }
    }

    [TestCase]
    public void NewlyAddedPumpRunsAtItsDeclaredRate()
    {
        var definition = SimulationParameters.Instance.GetOrganelleType("rhodopsin");
        var pump = new OrganelleTemplate(definition, new Hex(0, 0), 0);
        AssertThat(ProcessSystem.GetOrganelleProcesses(pump)[0].Rate).IsEqual(definition.RunnableProcesses[0].Rate);
    }

    [TestCase]
    public void ActiveProcessesKeepDistinctYields()
    {
        var definition = SimulationParameters.Instance.GetOrganelleType("acetogenesis");
        var first = new OrganelleTemplate(definition, new Hex(0, 0), 0);
        var second = new OrganelleTemplate(definition, new Hex(1, 0), 0);
        var upgrades = second.ModifiableUpgrades = new OrganelleUpgrades();
        var slider = definition.Sliders["energyEfficiency"];
        upgrades.SetSlider(slider, 6);
        List<TweakedProcess>? active = null;
        ProcessSystem.ComputeActiveProcessList([first, second], ref active);
        AssertThat(active).HasSize(2);
        AssertThat(active[1].Process.ProcessId).IsNotEqual(active[0].Process.ProcessId);
        upgrades.SetSlider(slider, slider.Default);
        ProcessSystem.ComputeActiveProcessList([first, second], ref active);
        AssertThat(active).HasSize(1);
        AssertThat(active[0].Rate).IsEqual(2.0f);
    }

    [TestCase]
    public void ActiveProcessList_RebuildsRatesAndOrderWhilePreservingSpeedControls()
    {
        var parameters = SimulationParameters.Instance;
        var toxinVacuole = new OrganelleTemplate(parameters.GetOrganelleType("oxytoxy"), new Hex(0, 0), 0);
        var cytoplasm = new OrganelleTemplate(parameters.GetOrganelleType("cytoplasm"), new Hex(1, 0), 0);
        var secondCytoplasm = new OrganelleTemplate(cytoplasm.Definition, new Hex(2, 0), 0);
        var chloroplast = new OrganelleTemplate(parameters.GetOrganelleType("chloroplast"), new Hex(-1, 0), 0);
        var glycolysis = parameters.GetBioProcess("glycolysis_cytoplasm");
        var toxinSynthesis = parameters.GetBioProcess("cytotoxinSynthesis");
        var cytoplasmRate = cytoplasm.Definition.Processes![glycolysis.InternalName];
        List<TweakedProcess>? activeProcesses = null;

        ProcessSystem.ComputeActiveProcessList([toxinVacuole, cytoplasm, chloroplast], ref activeProcesses);

        AssertThat(activeProcesses).HasSize(3);
        AssertThat(activeProcesses[0].Process).IsSame(toxinSynthesis);
        AssertThat(activeProcesses[1].Process).IsSame(glycolysis);
        AssertThat(activeProcesses[2].Process).IsSame(parameters.GetBioProcess("photosynthesis"));

        var previousList = activeProcesses;
        activeProcesses[1] = new TweakedProcess(glycolysis, cytoplasmRate) { SpeedMultiplier = 0.25f };

        ProcessSystem.ComputeActiveProcessList([cytoplasm, secondCytoplasm, toxinVacuole], ref activeProcesses);

        AssertThat(ReferenceEquals(activeProcesses, previousList)).IsTrue();
        AssertThat(activeProcesses).HasSize(2);
        AssertThat(activeProcesses[0].Process).IsSame(glycolysis);
        AssertThat(activeProcesses[0].Rate).IsEqual(2 * cytoplasmRate);
        AssertThat(activeProcesses[0].SpeedMultiplier).IsEqual(0.25f);
        AssertThat(activeProcesses[1].Process).IsSame(toxinSynthesis);
        AssertThat(activeProcesses[1].Rate).IsEqual(toxinVacuole.Definition.Processes![toxinSynthesis.InternalName]);
    }

    [TestCase]
    public void ActiveProcessList_UsesUpgradeProcessForOnlyTheUpgradedOrganelle()
    {
        var parameters = SimulationParameters.Instance;
        var toxinVacuole = parameters.GetOrganelleType("oxytoxy");
        var standard = new OrganelleTemplate(toxinVacuole, new Hex(0, 0), 0);
        var upgraded = new OrganelleTemplate(toxinVacuole, new Hex(1, 0), 0)
        {
            ModifiableUpgrades = new OrganelleUpgrades { ModifiableUnlockedFeatures = ["oxytoxy"] },
        };
        List<TweakedProcess>? activeProcesses = null;

        ProcessSystem.ComputeActiveProcessList([upgraded, standard], ref activeProcesses);

        AssertThat(activeProcesses).HasSize(2);
        AssertThat(activeProcesses[0].Process).IsSame(parameters.GetBioProcess("oxytoxySynthesis"));
        AssertThat(activeProcesses[1].Process).IsSame(parameters.GetBioProcess("cytotoxinSynthesis"));
    }
}
