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
    public void BiochemicalOpportunitiesCombinePastHabitatsAndInheritedFamilies()
    {
        var parameters = SimulationParameters.Instance;
        var species = new MicrobeSpecies(1, "Test", "Phototroph") { IsBacteria = true };
        species.Organelles.Add(new OrganelleTemplate(parameters.GetOrganelleType("rusticyanin"), new Hex(0, 0), 0));
        var vent = new BiomeConditions(new Dictionary<Compound, BiomeCompoundProperties>
        {
            [Compound.Iron] = new() { Amount = 1, Density = 1 },
        }, null, null, null, null) { Chunks = new Dictionary<string, ChunkConfiguration>() };
        var history = default(BiochemicalHistory).Observe(species, vent);
        var pumpDefinition = parameters.GetOrganelleType("rhodopsin");
        var iron = parameters.GetOrganelleType("photoferrotrophy");
        var sulfur = parameters.GetOrganelleType("sulfidePhototrophy");
        AssertThat(pumpDefinition.MeetsLineageRequirements(history)).IsFalse();
        AssertThat(history.Iron).IsTrue();
        var pool = new BiomeConditions(new Dictionary<Compound, BiomeCompoundProperties>
        {
            [Compound.Sunlight] = new() { Ambient = 0.8f },
        }, null, null, null, null) { Chunks = new Dictionary<string, ChunkConfiguration>() };
        species.Organelles.Clear();
        var pump = new OrganelleTemplate(pumpDefinition, new Hex(0, 0), 0)
        {
            ModifiableUpgrades = new OrganelleUpgrades { Development = 1 },
        };
        species.Organelles.Add(pump);
        history = history.Observe(species, pool);
        AssertThat(pumpDefinition.MeetsLineageRequirements(history)).IsTrue();
        AssertThat(iron.MeetsLineageRequirements(history.Observe(species, pool))).IsFalse();
        var precursorRate = ProcessSystem.GetOrganelleProcesses(pump)[0].Rate;
        pump.ModifiableUpgrades.Development = 2;
        AssertThat(ProcessSystem.GetOrganelleProcesses(pump)[0].Rate > precursorRate).IsTrue();
        history = history.Observe(species, pool);
        AssertThat(iron.MeetsLineageRequirements(history)).IsTrue();
        AssertThat(sulfur.MeetsLineageRequirements(history)).IsFalse();
        AssertThat(sulfur.MeetsLineageRequirements(history with
        {
            Sulfide = true,
            Families = history.Families | ProteinFamilies.SulfurOxidation,
        })).IsTrue();
        AssertThat(BiochemicalHistory.Suitable(pool, PhototrophicPathway.Iron)).IsFalse();
    }

    [TestCase]
    public void ActiveProcessesKeepDistinctEnzymeVariants()
    {
        var definition = SimulationParameters.Instance.GetOrganelleType("cytoplasm");
        var first = new OrganelleTemplate(definition, new Hex(0, 0), 0);
        var second = new OrganelleTemplate(definition, new Hex(1, 0), 0);
        var profile = new ProteinAdaptation(2, 1, 0, 0, 0);
        second.ModifiableUpgrades = new OrganelleUpgrades { Protein = profile };
        List<TweakedProcess>? active = null;
        ProcessSystem.ComputeActiveProcessList([first, second], ref active);
        AssertThat(active).HasSize(2);
        AssertThat(active[1].Protein == profile).IsTrue();
        second.ModifiableUpgrades.Protein = default;
        ProcessSystem.ComputeActiveProcessList([first, second], ref active);
        AssertThat(active).HasSize(1);
        AssertThat(active[0].Protein == default).IsTrue();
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
