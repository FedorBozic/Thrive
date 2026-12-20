using System.Collections.Generic;
using System.Linq;
using AutoEvo;
using GdUnit4;
using Systems;
using static GdUnit4.Assertions;

/// <summary>
///   Checks that each inspection context explains the values from its own calculation.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class ProcessInspectionTests
{
    [TestCase]
    public void SourcesMatchBothTheReactionAndTheProteinProfile()
    {
        var definition = SimulationParameters.Instance.GetOrganelleType("cytoplasm");
        var protein = new ProteinAdaptation(4, 0, 0, 0, 0);
        var systems = new List<OrganelleTemplate>
        {
            new(definition, new Hex(0, 0), 0)
            {
                ModifiableUpgrades = new OrganelleUpgrades { Expression = 2, Protein = protein },
            },
            new(definition, new Hex(1, 0), 0)
            {
                ModifiableUpgrades = new OrganelleUpgrades { Expression = 0.5f, Protein = protein },
            },
            new(definition, new Hex(2, 0), 0),
        };
        var active = new List<TweakedProcess>();
        ProcessSystem.ComputeActiveProcessList(systems, ref active);
        var data = new ProcessInspection(active.Find(p => p.Protein == protein), 1);
        data.DescribeCell(systems, default);
        AssertThat(data.Sources.Count).IsEqual(2);
        AssertThat(data.Sources[0].Rate + data.Sources[1].Rate).IsEqual(data.Process.Rate);
        AssertThat(data.Sources[0].Effects[0].Input).IsEqual(2.0f);
        AssertThat(data.Sources[1].Effects[0].Input).IsEqual(0.5f);
        AssertThat(data.CellEffects.Count).IsEqual(12);
    }

    [TestCase]
    public void EditorRetainsInternalSupplyAndDemandWithoutScalingExpressionTwice()
    {
        var definition = SimulationParameters.Instance.GetOrganelleType("cytoplasm");
        var systems = new List<OrganelleTemplate> { new(definition, new Hex(0, 0), 0) };
        var active = ProcessSystem.GetOrganelleProcesses(systems[0]);
        var limits = new EditorSupplyLimits();
        limits.Current.Reset(CompoundAmountType.Current, 1);
        limits.Current.GetGroupLimits(0).SetProcessLimit(active[0].Process,
            new SelfSupplyLimits.ProcessLimit(0.5f, Compound.Glucose));
        var details = new List<ProcessInspection>();
        var predictions = new CellEditorStatisticsCalculator().CalculateProcessStatistics(systems, active,
            new ResolvedMicrobeTolerances { ProcessSpeedModifier = 0.81f },
            new EnergyBalanceInfoFull { TotalConsumption = 1, TotalProduction = 4 },
            SimulationParameters.Instance.GetBiome("default").Conditions, 1,
            new CellEditorStatisticsCalculator.CellSupplyLimits(limits, 0), details);
        limits.Current.Reset(CompoundAmountType.Current, 0);
        AssertThat(details[0].Speed).IsEqual(predictions[0].CurrentSpeed);
        AssertThat(details[0].Speed > 0).IsTrue();
        AssertThat(details[0].Regulation).IsEqual(0.25f);
        AssertThat(details[0].Effects[0].Definition.InternalName).IsEqual("selfSupply");
        AssertThat(details[0].Effects[0].Multiplier).IsEqual(0.5f);
    }

    [TestCase]
    public void LiveCaptureReadsTheLastStepAndDetachesOnClose()
    {
        var process = SimulationParameters.Instance.GetBioProcess("glycolysis");
        var stats = new ProcessStatistics().GetAndMarkUsed(new TweakedProcess(process));
        var data = new ProcessInspection(stats);
        AssertThat(data.ReadLive()).IsTrue();
        AssertThat(data.WaitingForSample).IsTrue();
        stats.BeginFrame(0.1f);
        stats.CurrentSpeed = 1;
        stats.BeginFrame(0.1f);
        stats.CurrentSpeed = 0.25f;
        stats.InspectedCellSpeed = 0.75f;
        stats.InspectedATPControl = 0.5f;
        var effect = SimulationParameters.Instance.ProcessModifiers.Definitions["outputSpace"];
        stats.ModifierEffects!.Add(new ProcessModifierEffect(effect, 1, 0.5f, Compound.ATP, 2));
        AssertThat(data.ReadLive()).IsTrue();
        AssertThat(data.WaitingForSample).IsFalse();
        AssertThat(data.Speed).IsEqual(0.25f);
        AssertThat(data.CellSpeed).IsEqual(0.75f);
        AssertThat(data.Regulation).IsEqual(0.5f);
        stats.BeginFrame(0.1f);
        AssertThat(data.Effects[0].Compound).IsEqual(Compound.ATP);
        data.StopReading();
        AssertThat(stats.ModifierEffects == null).IsTrue();

        var external = new List<ProcessModifierEffect>();
        stats.ModifierEffects = external;
        data.ReadLive();
        data.StopReading();
        AssertThat(ReferenceEquals(stats.ModifierEffects, external)).IsTrue();
    }

    [TestCase]
    public void FirstInspectionBetweenTicksUsesTheLastMeasuredBottleneck()
    {
        var registry = SimulationParameters.Instance.ProcessModifiers;
        var process = SimulationParameters.Instance.GetBioProcess("glycolysis");
        var stats = new ProcessStatistics().GetAndMarkUsed(new TweakedProcess(process));
        stats.BeginFrame(0.1f);
        stats.SetInspectionInputs(default, Godot.Vector3.One, 0.8f);
        var limit = new ProcessModifierEffect(registry.Definitions["outputSpace"], 0, 0, Compound.ATP, 2);
        stats.InspectedBottleneck = limit;
        stats.CurrentSpeed = 0;
        AssertThat(stats.ModifierEffects == null).IsTrue();

        // Hover, then open the inspector without any intervening simulation step.
        foreach (var reader in new[] { new ProcessInspection(stats), new ProcessInspection(stats) })
        {
            AssertThat(reader.ReadLive()).IsTrue();
            AssertThat(reader.WaitingForSample).IsFalse();
            AssertThat(reader.Effects.Contains(limit)).IsTrue();
            AssertThat(reader.CellSpeed).IsEqual(0.8f);
            AssertThat(reader.Speed).IsEqual(0.0f);
            reader.StopReading();
            AssertThat(stats.ModifierEffects == null).IsTrue();
        }
    }

    [TestCase]
    public void CompoundHoverPrioritisesAStoppedReactionAndSeparatesCellHealth()
    {
        var parameters = SimulationParameters.Instance;
        var definitions = parameters.ProcessModifiers.Definitions;
        var data = new ProcessInspection(new TweakedProcess(parameters.GetBioProcess("glycolysis")), 1);
        data.CellEffects.Add(new ProcessModifierEffect(definitions["temperatureHealth"], 0, 0));
        data.Effects.Add(new ProcessModifierEffect(definitions["outputSpace"], 1, 0.5f, Compound.ATP));
        data.Effects.Add(new ProcessModifierEffect(definitions["proteinCatalysis"], 2, 1.2f));
        data.Effects.Add(new ProcessModifierEffect(definitions["storedInput"], 0, 0, Compound.Glucose));

        data.Effects.Add(new ProcessModifierEffect(definitions["substrateSpecialisation"], 0, 1));
        var list = new ProcessFactorList { Compact = true };
        try
        {
            list.DisplayPreview(data, 1);
            var labels = list.GetChildren().OfType<Godot.Control>().Where(row => row.Visible)
                .Select(row => row.GetChild<Godot.HBoxContainer>(0).GetChild<Godot.Label>(1).Text).ToList();
            AssertThat(labels.Exists(name => name.StartsWith(definitions["storedInput"].Name,
                System.StringComparison.Ordinal))).IsTrue();
            AssertThat(labels.Contains(definitions["proteinCatalysis"].Name)).IsTrue();
            AssertThat(labels.Exists(name => name.StartsWith(definitions["outputSpace"].Name,
                System.StringComparison.Ordinal))).IsTrue();
            AssertThat(labels.Contains(definitions["temperatureHealth"].Name)).IsFalse();
            AssertThat(labels.Contains(definitions["substrateSpecialisation"].Name)).IsFalse();
            AssertThat(labels.Contains(SimulationParameters.GetCompound(Compound.Glucose).Name)).IsTrue();
            AssertThat(labels.Contains(SimulationParameters.GetCompound(Compound.ATP).Name)).IsTrue();
        }
        finally
        {
            list.Free();
        }
    }

    [TestCase]
    public void ListKeepsTheBlockingFactorNearTheProductsAndHidesNeutralRowsOnRefresh()
    {
        var registry = SimulationParameters.Instance.ProcessModifiers.Definitions;
        var reaction = SimulationParameters.Instance.GetBioProcess("glycolysis");
        var data = new ProcessInspection(new TweakedProcess(reaction), 1);
        data.DescribeCell(new List<OrganelleTemplate>(), default);
        data.Effects.Add(new ProcessModifierEffect(registry["proteinCatalysis"], 0, 1));
        data.Effects.Add(new ProcessModifierEffect(registry["storedInput"], 0, 0, Compound.Glucose, 1));
        var list = new ProcessFactorList();
        try
        {
            list.Display(data, true);
            int count = list.GetChildCount();
            AssertThat(HasCatalysis()).IsTrue();
            list.Display(data, false);
            AssertThat(HasCatalysis()).IsFalse();
            AssertThat(list.GetChild<Godot.Control>(1).TooltipText
                .StartsWith(registry["storedInput"].Description, System.StringComparison.Ordinal)).IsTrue();
            list.Display(data, true);
            AssertThat(list.GetChildCount()).IsEqual(count);
            AssertThat(HasCatalysis()).IsTrue();
        }
        finally
        {
            list.Free();
        }

        bool HasCatalysis()
        {
            return list.GetChildren().OfType<Godot.Control>()
                .Any(c => c.Visible && c.TooltipText == registry["proteinCatalysis"].Description);
        }
    }

    [TestCase]
    public void InspectorShowsStoredTransfersAndDistinguishesAmbientInputsAndOutputs()
    {
        var parameters = SimulationParameters.Instance;
        var list = new ProcessFactorList();
        try
        {
            var data = new ProcessInspection(new TweakedProcess(parameters.GetBioProcess("respiration")), 1)
            {
                Speed = 2,
            };
            list.Display(data, false);

            // At speed two the calibrated recipe turns over 14/3 amol of glucose per second.
            // The ambient proxy coefficients are both one and must never be read as gas exchange.
            var gas = Localization.Translate("PROCESS_AMBIENT_OUTPUT");
            string glucose = (14.0 / 3).ToString("G4", System.Globalization.CultureInfo.CurrentCulture);
            AssertThat(Value(Compound.Glucose)).IsEqual("−" + glucose);
            AssertThat(Value(Compound.Oxygen)).IsEqual(gas.FormatSafe("−28"));
            AssertThat(Value(Compound.ATP)).IsEqual("+140");
            AssertThat(Value(Compound.Carbondioxide)).IsEqual(gas.FormatSafe("+28"));

            list.DisplayPreview(data, 1);
            AssertThat(Value(Compound.Glucose)).IsEqual("−" + glucose);
            AssertThat(Value(Compound.ATP)).IsEqual("+140");

            data.Speed = 0;
            list.Display(data, false);
            AssertThat(Value(Compound.Glucose)).IsEqual("0");
            AssertThat(Value(Compound.ATP)).IsEqual("0");
        }
        finally
        {
            list.Free();
        }

        string Value(Compound compound)
        {
            string name = SimulationParameters.GetCompound(compound).Name;
            return list.GetChildren().OfType<Godot.Control>().Where(row => row.Visible)
                .Select(row => row.GetChild<Godot.HBoxContainer>(0))
                .Single(line => line.GetChild<Godot.Label>(1).Text == name).GetChild<Godot.Label>(2).Text;
        }
    }

    [TestCase]
    public void PatchInspectionMatchesAutoEvoAcrossBiomes()
    {
        var world = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 }).GameWorld;
        var species = (MicrobeSpecies)world.PlayerSpecies;
        var pathway = new OrganelleTemplate(SimulationParameters.Instance.GetOrganelleType("photoferrotrophy"),
            new Hex(0, 0), 0)
        {
            ModifiableUpgrades = new OrganelleUpgrades
            {
                Protein = new ProteinAdaptation(4, -2, 2, 20, 7.4f),
                Expression = 1.3f,
            },
        };
        AssertThat(BacterialSystemLayout.FindSpace(species.Organelles, pathway)).IsTrue();
        species.Organelles.Add(pathway);
        species.OnEdited();
        var cache = new SimulationCache(world.WorldSettings);
        foreach (var patch in world.Map.Patches.Values)
        {
            var biome = patch.Biome;
            var inspections = ProcessInspection.InPatch(species, biome, cache);
            var cell = cache.GetEnvironmentalTolerances(species, biome);
            var limits = cache.GetSelfSupplyLimits(species, biome);
            AssertThat(inspections.Count >= 2).IsTrue();
            foreach (var inspection in inspections)
            {
                var prediction = cache.GetProcessMaximumSpeed(inspection.Process, cell.ProcessSpeedModifier,
                    biome, limits);
                AssertThat(inspection.Speed).IsEqual(prediction.CurrentSpeed);
                AssertThat(inspection.Effects.Exists(e => e.Definition.Target == ProcessModifierTarget.PatchProduction))
                    .IsEqual(inspection.Process.Process.ModifierLinks.DissolvedIron);
            }
        }
    }
}
