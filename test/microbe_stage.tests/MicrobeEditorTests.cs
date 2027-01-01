using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using AutoEvo;
using GdUnit4;
using Godot;
using UnlockConstraints;
using static GdUnit4.Assertions;

[TestSuite]
[RequireGodotRuntime]
public class MicrobeEditorTests
{
    [TestCase]
    public void MembraneChoicesMatchTooltipsAndShareLipase()
    {
        var parameters = SimulationParameters.Instance;
        var choices = parameters.GetAllMembranes().OrderBy(m => m.EditorButtonOrder).ToArray();
        AssertThat(choices.Select(m => m.InternalName).ToArray()).ContainsExactly("single", "double");

        var tooltips = ToolTipManager.Instance.GetNode<Control>("GroupHolder/membraneSelection");
        AssertThat(tooltips.GetChildCount()).IsEqual(choices.Length);
        foreach (var membrane in choices)
        {
            var tooltip = ToolTipManager.Instance.GetToolTip<SelectionMenuToolTip>(membrane.InternalName,
                "membraneSelection");
            AssertThat(tooltip).IsNotNull();
        }

        AssertThat(parameters.GetHydrolyticEnzymes().Single().InternalName).IsEqual(Constants.LIPASE_ENZYME);
    }

    [TestCase]
    public async Task PredictionUsesLocalLimitsAndClearsStaleFoodWhenPhosphateRunsOut()
    {
        var world = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 }).GameWorld;
        var player = (MicrobeSpecies)world.PlayerSpecies;
        var patch = world.Map.CurrentPatch!;
        patch.Biome.ModifyLongTermCondition(Compound.Glucose, default);
        var design = player.Clone(true);
        design.OnEdited();
        var tree = (SceneTree)Engine.GetMainLoop();
        var panel = GD.Load<PackedScene>("res://src/microbe_stage/editor/EditorAutoEvoPredictionPanel.tscn")
            .Instantiate<EditorAutoEvoPredictionPanel>();
        try
        {
            tree.Root.AddChild(panel);
            panel.Size = new Vector2(275, 236);
            var body = panel.GetNode<ScrollContainer>("VBoxContainer/Body");
            var chart = body.GetNode<CladePredictionChart>("MarginContainer/CladePredictionChart");
            var legacy = body.GetNode<Control>("MarginContainer/VBoxContainer");
            var details = panel.GetNode<TextureButton>("VBoxContainer/Header/HBoxContainer/Details");
            AssertThat(details.ThriveTooltip).IsEqual("PREDICTION_DETAILS_OPEN_TOOLTIP");
            AssertThat(details.TooltipText).IsEmpty();
            var button = (Button)panel.FindChild("MichesViewButton");
            var prediction = Predict();
            panel.DisplayRun(prediction, player, design, null, patch);
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);

            AssertThat(chart.IsVisibleInTree()).IsTrue();
            AssertThat(legacy.Visible).IsFalse();
            AssertThat(body.GetVScrollBar().Visible).IsFalse();
            AssertThat(body.GetHScrollBar().Visible).IsFalse();
            AssertThat(chart.ThriveTooltip).Contains(patch.Name.ToString());
            AssertThat(chart.ThriveTooltip).Contains(Localization.Translate("MAINTENANCE_ENVELOPE"));
            AssertThat(chart.ThriveTooltip).Contains(Localization.Translate("MAINTENANCE_IONS"));
            AssertThat(chart.ThriveTooltip).Contains(Localization.Translate("MAINTENANCE_CYTOPLASM"));
            var hydrogen = SimulationParameters.GetCompound(Compound.Hydrogen).Name;
            AssertThat(chart.ThriveTooltip).Contains(hydrogen);
            AssertThat(button.Disabled).IsFalse();
            details.GrabFocus();
            AssertThat(details.HasFocus()).IsTrue();
            details.EmitSignal(BaseButton.SignalName.Pressed);
            var text = (CustomRichTextLabel)panel.FindChild("ExplanationText");
            AssertThat(text.ExtendedBbcode!).Contains(MicrobePopulation.Mean(
                prediction.Results!.GetGlobalPopulation(design)).ToString());

            panel.ShowWaiting();
            AssertThat(chart.Visible).IsFalse();
            AssertThat(button.Disabled).IsTrue();
            AssertThat(text.ExtendedBbcode!).IsEqual(Localization.Translate("NO_DATA_TO_SHOW"));
            MarineChemistry.SetStock(patch, Compound.Phosphates, 0);
            panel.DisplayRun(Predict(), player, design, null, patch);
            panel.OnTranslationsChanged();
            AssertThat(chart.ThriveTooltip).Contains(Localization.Translate("CLADE_NO_PHOSPHATE"));
            AssertThat(chart.ThriveTooltip).Contains(Localization.Translate("MAINTENANCE_PROTEINS"));
            AssertThat(chart.ThriveTooltip.Contains(hydrogen, System.StringComparison.Ordinal)).IsFalse();
            AssertThat(chart.Visible).IsTrue();
        }
        finally
        {
            panel.Free();
        }

        EditorAutoEvoRun Predict()
        {
            var run = new EditorAutoEvoRun(world, world.AutoEvoGlobalCache, player, design, patch);
            for (int i = 0; i < 100 && !run.Finished; ++i)
                run.OneStep();

            AssertThat(run.WasSuccessful).IsTrue();
            return run;
        }
    }

    [TestCase]
    public void EmptyDestinationKeepsWorldComparisonAndExplainsMissingResidents()
    {
        var world = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 }).GameWorld;
        var patch = world.Map.CurrentPatch!;
        var empty = world.Map.Patches.Values.First(p => p.SpeciesInPatch.Count == 0);
        var list = new VBoxContainer();
        try
        {
            var hp = new CellStatDistribution();
            var speed = new CellStatDistribution();
            var theme = GD.Load<Theme>("res://src/gui_common/thrive_theme.tres");
            var healthRow = new CellStatsIndicator { Name = "HP", Description = "HP_COLON", Value = 100 };
            var speedRow = new CellStatsIndicator { Name = "Speed", Description = "SPEED_COLON", Value = 0 };
            list.AddChild(healthRow);
            list.AddChild(speedRow);
            hp.Attach(healthRow, theme, true);
            speed.Attach(speedRow, theme, false);
            CellStatDistribution.Populate(world.Map, empty, hp, speed);
            var worldwide = Localization.Translate("CELL_STAT_WORLD_BELOW");
            AssertThat(hp.AccessibilityName).Contains(worldwide.FormatSafe($"{1:P1}"));
            AssertThat(speed.AccessibilityName).Contains(worldwide.FormatSafe($"{0:P1}"));
            foreach (var chart in new[] { hp, speed })
            {
                string missing = Localization.Translate("CELL_STAT_NO_RESIDENTS");
                AssertThat(chart.ThriveTooltip).Contains(missing);
                AssertThat(chart.ThriveTooltip).Contains(Localization.Translate("WORLD"));
                AssertThat(chart.ThriveTooltip.Split(missing).Length).IsEqual(2);
                chart.SelectPatch(patch);
                AssertThat(chart.ThriveTooltip.Contains(missing, System.StringComparison.Ordinal)).IsFalse();
            }
        }
        finally
        {
            list.Free();
        }
    }

    [TestCase]
    public void SurveyLabelsUseFundedCompoundsAndGroupHunting()
    {
        var world = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 }).GameWorld;
        var patch = world.Map.CurrentPatch!;
        var species = world.PlayerSpecies;
        var global = world.AutoEvoGlobalCache;
        var results = new RunResults();
        results.AddTrackedEnergyForSpecies(species, patch, global.SunlightCompoundPressure, 1, 1, 4, 100);
        results.AddTrackedEnergyForSpecies(species, patch, global.HydrogenPressure, 1, 1, 1, 100);
        foreach (var prey in new[] { world.NewMicrobeSpecies("Test", "one"), world.NewMicrobeSpecies("Test", "two") })
        {
            results.AddTrackedEnergyForSpecies(species, patch, new PredationEffectivenessPressure(prey), 1, 1, 1, 100);
        }

        var sources = new List<(string Name, double Energy)>();
        var total = SpeciesSampleReport.ReadEnergy(results.GetPatchEnergyResults(species)[patch], sources);
        AssertThat(total).IsEqual(7.0);
        AssertThat(sources.Count).IsEqual(3);
        AssertThat(sources[0].Name).IsEqual(SimulationParameters.GetCompound(Compound.Sunlight).Name);
        AssertThat(sources[1].Name).IsEqual(Localization.Translate("SURVEY_HUNTING"));
        AssertThat(sources[1].Energy).IsEqual(2.0);
        AssertThat(sources[2].Name).IsEqual(SimulationParameters.GetCompound(Compound.Hydrogen).Name);
    }

    [TestCase]
    public async Task FoodChainShowsFundedResourcesAndClearsOnPatchChange()
    {
        var world = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 }).GameWorld;
        var patch = world.Map.CurrentPatch!;
        var species = world.PlayerSpecies;
        var global = world.AutoEvoGlobalCache;
        var results = new RunResults();
        results.AddPopulationResultForSpecies(species, patch, 0.3);
        results.AddTrackedEnergyForSpecies(species, patch, global.HydrogenPressure, 1, 1, 3, 100);
        results.AddTrackedEnergyForSpecies(species, patch, global.OrganicPressure, 1, 1, 2, 100);
        results.AddTrackedEnergyForSpecies(species, patch, global.GlucoseCloudPressure, 1, 1, 0, 100);
        var tree = (SceneTree)Engine.GetMainLoop();
        var viewer = GD.Load<PackedScene>("res://src/microbe_stage/editor/PopupMicheViewer.tscn")
            .Instantiate<PopupMicheViewer>();
        try
        {
            tree.Root.AddChild(viewer);
            viewer.ShowResults(patch, results, world.WorldSettings);
            var graph = viewer.GetNode<FoodChainDisplay>("Popup/HBoxContainer/FoodScroll/FoodChainDisplay");
            for (int i = 0; i < 120 && graph.CalculateAverageNodePosition().X < 100; ++i)
                await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);

            AssertThat(graph.CalculateAverageNodePosition().X).IsGreater(100.0f);
            AssertThat(graph.FindSpecies(species.ID)).IsSame(species);
            AssertThat(graph.GetChildren().OfType<FoodChainResource>().Count()).IsEqual(2);
            var button = graph.GetChildren().OfType<SpeciesResultButton>().Single();
            button.GrabFocus();
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            AssertThat(button.HasFocus()).IsTrue();
            button.EmitSignal(SpeciesResultButton.SignalName.SpeciesSelected, species.ID);
            var details = viewer.GetNode<SpeciesDetailsPanel>("Popup/HBoxContainer/VBoxContainer/SpeciesDetailsPanel");
            AssertThat(details.PreviewSpecies).IsSame(species);
            var hexes = (CellHexesPreview)details.FindChild("CellHexPreview");
            AssertThat(hexes.Visible).IsFalse();
            AssertThat(hexes.PreviewSpecies).IsNull();

            viewer.ShowResults(patch.Adjacent.First(), results, world.WorldSettings);
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            AssertThat(graph.FindSpecies(species.ID)).IsNull();
            AssertThat(graph.GetChildren().OfType<FoodChainResource>()).IsEmpty();
            AssertThat(graph.GetChildren().OfType<Label>().Count()).IsEqual(1);
        }
        finally
        {
            viewer.Free();
        }
    }

    [TestCase]
    public void MembraneCardSeparatesVolumeAndFluidityFromFormSettings()
    {
        var rigidity = new HSlider { MinValue = -10, MaxValue = 10 };
        var card = new MembraneCard();
        var form = card.Form;
        var component = GD.Load<PackedScene>("res://src/microbe_stage/editor/CellEditorComponent.tscn")
            .Instantiate<CellEditorComponent>();
        int volumeChange = 0;
        try
        {
            AssertThat(component.FindChild("MembraneTypes", true, false)).IsNull();
            AssertThat(component.FindChild("Morphology", true, false)).IsNull();
            var ph = (Slider)component.FindChild("PhSlider", true, false);
            var tolerances = component.FindChildren("*", "Control", true, false)
                .OfType<TolerancesEditorSubComponent>().Single();
            AssertThat(tolerances.IsAncestorOf(ph)).IsTrue();
            AssertThat(ph.Step).IsEqualApprox(0.1, 0.00001);

            form.Initialize(_ => { }, _ => { }, _ => (0, true));
            var requested = MembraneComposition.Standard;
            card.Initialize(rigidity, (change, _) => volumeChange = change,
                level => requested = level);
            ((SceneTree)Engine.GetMainLoop()).Root.AddChild(card);
            var rod = default(MorphologySettings).ChangeForm(BacterialForm.Rod);
            form.Refresh(rod, rod, false);

            var permeability = card.Permeability;
            AssertThat(permeability.Value).IsEqual(100.0);
            permeability.Value = 70;
            AssertThat(requested == MembraneComposition.HighlyReinforced).IsTrue();
            card.SetComposition(MembraneComposition.Reinforced);
            AssertThat(permeability.Value).IsEqual(85.0);
            AssertThat(requested == MembraneComposition.HighlyReinforced).IsTrue();
            permeability.Value = 100;
            AssertThat(requested == MembraneComposition.Standard).IsTrue();

            var volume = (OrganelleDial)card.FindChild("CellVolume", true, false);
            var fluidity = (OrganelleDial)card.FindChild("Fluidity", true, false);
            var visible = card.FindChildren("*", "Range", true, false).OfType<OrganelleDial>()
                .Where(d => d.IsVisibleInTree()).ToArray();
            AssertThat(visible).ContainsExactly(volume, fluidity, permeability);

            // Test before Godot's deferred layout pass.
            foreach (var dial in visible)
                dial.Size = dial.CustomMinimumSize;

            var top = permeability.Size / 2 + Vector2.Up * (permeability.Size.X / 2 - 10);
            AssertThat(permeability._HasPoint(top)).IsTrue();
            AssertThat(volume._HasPoint(top)).IsFalse();
            AssertThat(fluidity._HasPoint(top)).IsFalse();
            AssertThat(permeability._HasPoint(permeability.Size / 2)).IsFalse();
            using var click = new InputEventMouseButton
            {
                ButtonIndex = MouseButton.Left,
                Position = top,
                Pressed = true,
            };
            permeability._GuiInput(click);
            AssertThat(requested == MembraneComposition.Standard).IsTrue();
            click.Pressed = false;
            permeability._GuiInput(click);
            AssertThat(requested == MembraneComposition.Reinforced).IsTrue();
            AssertThat(volume.ThriveTooltip).IsEqual(Localization.Translate("STRUCTURE_VOLUME"));
            AssertThat(fluidity.ThriveTooltip).IsEqual(Localization.Translate("STRUCTURE_FLUIDITY"));
            AssertThat(permeability.ThriveTooltip).IsEqual(Localization.Translate("MEMBRANE_ION_PERMEABILITY"));
            AssertThat(card.Heading.Text).IsEqual("MEMBRANE");
            AssertThat(volume.Value).IsEqual(100.0);
            volume.Value = 115;
            AssertThat(volumeChange).IsEqual(15);
            fluidity.Value = 3;
            AssertThat(rigidity.Value).IsEqual(-3.0);
            card.SetVolume(-65);
            card.SetRigidity(4);
            AssertThat(volume.Value).IsEqual(35.0);
            AssertThat(fluidity.Value).IsEqual(-4.0);
            AssertThat(volumeChange).IsEqual(15);
            AssertThat(rigidity.Value).IsEqual(-3.0);

            form.Hide();
            AssertThat(volume.IsVisibleInTree()).IsFalse();
            AssertThat(permeability.IsVisibleInTree()).IsFalse();
            AssertThat(fluidity.CustomMinimumSize.X).IsEqual(OrganelleDial.Diameter);
            form.Show();
            AssertThat(volume.IsVisibleInTree()).IsTrue();
            AssertThat(permeability.IsVisibleInTree()).IsTrue();
            AssertThat(fluidity.CustomMinimumSize.X).IsEqual(OrganelleDial.Diameter);
        }
        finally
        {
            component.Free();
            card.Free();
            rigidity.Free();
        }
    }

    [TestCase]
    public void TransportProteinCardKeepsIndependentDialsAtBasalUptake()
    {
        var card = new TransportProteinCard();
        var edits = new List<(int Ammonia, int Phosphate, bool Preview)>();
        try
        {
            card.Initialize((ammonia, phosphate, preview) => edits.Add((ammonia, phosphate, preview)));
            ((SceneTree)Engine.GetMainLoop()).Root.AddChild(card);
            AssertThat(card.FindChildren("*", "BaseButton", true, false).Count).IsEqual(0);
            var icon = card.FindChildren("*", "TextureRect", true, false).OfType<TextureRect>().Single();
            AssertThat(icon.Texture.ResourcePath.GetFile()).IsEqual("TransportProteinIcon.svg");
            var title = card.FindChildren("*", "Label", true, false).OfType<Label>()
                .Single(l => l.Text == Localization.Translate("TRANSPORT_PROTEIN"));
            AssertThat(title.ThriveTooltip).Contains((1.0f / 30).ToString("P1"));

            var mixed = new MorphologySettings { AmmoniaCapture = 3, PhosphateCapture = 1 };
            foreach (var shape in new[] { mixed, mixed with { PhosphateCapture = 2 }, default })
            {
                card.SetCapture(shape);
                AssertThat(card.Ammonia.Value).IsEqual((double)shape.AmmoniaCapture);
                AssertThat(card.Phosphate.Value).IsEqual((double)shape.PhosphateCapture);
            }

            AssertThat(edits).IsEmpty();
            foreach (var dial in new[] { card.Ammonia, card.Phosphate })
            {
                AssertThat(dial.IsVisibleInTree()).IsTrue();
                AssertThat(dial.CustomMinimumSize.X).IsEqual(OrganelleDial.Diameter / 2);
                AssertThat(dial.MaxValue).IsEqual((double)NutrientUptake.MaximumCapture);
                dial.Size = dial.CustomMinimumSize;
            }

            using var key = new InputEventAction { Action = "ui_right", Pressed = true };
            card.Phosphate._GuiInput(key);
            AssertThat(edits.Single() == (0, 1, false)).IsTrue();

            using var press = new InputEventMouseButton
            {
                ButtonIndex = MouseButton.Left,
                Position = new Vector2(card.Ammonia.Size.X - 8, 9),
                Pressed = true,
            };
            card.Ammonia._GuiInput(press);
            AssertThat(edits.Last() == (3, 1, true)).IsTrue();
            press.Pressed = false;
            card.Ammonia._GuiInput(press);
            AssertThat(edits.Last() == (3, 1, false)).IsTrue();
            card.SetCapture(mixed);
            AssertThat(card.Ammonia.ThriveTooltip).Contains(Localization.Translate("NUTRIENT_TRACE_RATE")
                .FormatSafe(1.6));
            AssertThat(card.Phosphate.ThriveTooltip).Contains(Localization.Translate("NUTRIENT_CAPTURE_MEMBRANE")
                .FormatSafe(1.0f / 30));
        }
        finally
        {
            card.Free();
        }
    }

    [TestCase]
    public void ExoenzymesHaveSeparateUptakeAndDigestionDialsAndOneRemoval()
    {
        var card = new ExoenzymesCard();
        var edits = new List<(int Dissolved, int Particulate, bool Preview)>();
        try
        {
            card.Initialize((dissolved, particulate, preview) => edits.Add((dissolved, particulate, preview)));
            ((SceneTree)Engine.GetMainLoop()).Root.AddChild(card);
            var fresh = default(MorphologySettings).InstallExoenzymes(default);
            card.SetShares(fresh);
            card.Show();
            AssertThat(card.Dissolved.Value).IsEqual(5.0);
            AssertThat(card.Particulate.Value).IsEqual(0.0);
            AssertThat(card.Dissolved.MinValue).IsEqual(5.0);
            AssertThat(card.Dissolved.MaxValue).IsEqual(15.0);
            AssertThat(card.Particulate.MaxValue).IsEqual(10.0);
            AssertThat(edits).IsEmpty();
            AssertThat(card.FindChildren("*", "TextureRect", true, false).OfType<TextureRect>().Single()
                .Texture.ResourcePath.GetFile()).IsEqual("ExoenzymesIcon.svg");

            using var key = new InputEventAction { Action = "ui_right", Pressed = true };
            card.Dissolved._GuiInput(key);
            AssertThat(edits.Single() == (10, 0, false)).IsTrue();
            card.Particulate.Size = card.Particulate.CustomMinimumSize;
            using var press = new InputEventMouseButton
            {
                ButtonIndex = MouseButton.Left,
                Position = new Vector2(8, 9),
                Pressed = true,
            };
            card.Particulate._GuiInput(press);
            AssertThat(edits.Last() == (10, 10, true)).IsTrue();
            press.Pressed = false;
            card.Particulate._GuiInput(press);
            AssertThat(edits.Last() == (10, 10, false)).IsTrue();

            card.SetShares(fresh with { OrganicShare = 15, HydrolaseShare = 5 });
            AssertThat(card.Dissolved.Value).IsEqual(15.0);
            AssertThat(card.Particulate.Value).IsEqual(5.0);
            AssertThat(edits.Count).IsEqual(3);
            card.FindChild("Remove", true, false).EmitSignal(BaseButton.SignalName.Pressed);
            AssertThat(edits.Last() == (0, 0, false)).IsTrue();
        }
        finally
        {
            card.Free();
        }
    }

    [TestCase]
    public void FormTreeUsesInheritedNeighboursAndCurrentPrices()
    {
        var selector = new BacterialFormSelector();
        var original = new MorphologySettings(0, 0, 0, 50, OrganicShare: 5);
        var current = original;
        try
        {
            selector.Initialize(Apply, _ => { }, next => (15, next.Form != BacterialForm.Rod));
            ((SceneTree)Engine.GetMainLoop()).Root.AddChild(selector);
            Apply(original);
            var tree = selector.BuildTree();
            tree.Open();
            foreach (Control button in tree.GetNode("Graph").GetChildren())
                AssertThat(tree.GetRect().Encloses(button.GetRect())).IsTrue();

            AssertThat(Choice(BacterialForm.Coccus).Selected).IsTrue();
            AssertThat(Choice(BacterialForm.Rod).Disabled).IsTrue();
            AssertThat(Choice(BacterialForm.Disc).Disabled).IsFalse();
            AssertThat(Choice(BacterialForm.Triangle).Disabled).IsTrue();
            AssertThat(Choice(BacterialForm.Mobius).Disabled).IsTrue();
            Press(BacterialForm.Rod);
            AssertThat(current == original).IsTrue();
            Press(BacterialForm.Pear);
            AssertThat(current.Form).IsEqual(BacterialForm.Pear);
            AssertThat(tree.IsVisibleInTree()).IsTrue();
            AssertThat(Choice(BacterialForm.Pear).Selected).IsTrue();
            AssertThat(Choice(BacterialForm.Coccus).Disabled).IsFalse();
            Press(BacterialForm.Disc);
            AssertThat(current.Form).IsEqual(BacterialForm.Disc);
            AssertThat(Choice(BacterialForm.Triangle).Disabled).IsTrue();
            Press(BacterialForm.Triangle);
            AssertThat(current.Form).IsEqual(BacterialForm.Disc);
            Press(BacterialForm.Coccus);
            AssertThat(current == original).IsTrue();
            tree.Close();

            original = original.ChangeForm(BacterialForm.Disc) with { Flattening = 65 };
            Apply(original);
            selector.BuildTree();
            Press(BacterialForm.Triangle);
            AssertThat(current.Flattening).IsEqual(65);
            AssertThat(current.RelativeVolume).IsEqual(1.5f);
            selector.Refresh(original, current, true);
            selector.BuildTree();
            var all = tree.GetNode("Graph").GetChildren().Cast<UpgradeIconButton>().ToList();
            AssertThat(all.Count).IsEqual(System.Enum.GetValues<BacterialForm>().Length);
            AssertThat(all.Count(button => button.Disabled)).IsEqual(1);
            Press(BacterialForm.Mobius);
            AssertThat(current.Form).IsEqual(BacterialForm.Mobius);

            UpgradeIconButton Choice(BacterialForm form) => tree.GetNode<UpgradeIconButton>("Graph/" + form);
            void Press(BacterialForm form) => Choice(form).EmitSignal(BaseButton.SignalName.Pressed);
        }
        finally
        {
            selector.Free();
        }

        void Apply(MorphologySettings requested)
        {
            current = requested;
            selector.Refresh(original, current, false);
        }
    }

    [TestCase]
    public void AllFormsExposeTheirSettingsAndOnlyTheirValidTransitions()
    {
        var selector = new BacterialFormSelector();
        var current = default(MorphologySettings);
        var original = current;
        int commits = 0;
        try
        {
            selector.Initialize(next =>
            {
                ++commits;
                current = next;
                selector.Refresh(original, current, false);
            }, _ => { }, _ => (15, true));
            ((SceneTree)Engine.GetMainLoop()).Root.AddChild(selector);
            var dials = selector.FindChildren("*", "Range", true, false).OfType<OrganelleDial>().ToArray();
            var toggle = (CheckButton)selector.FindChild("LeftHanded", true, false);
            var forms = System.Enum.GetValues<BacterialForm>();
            int edges = forms.Sum(from => forms.Count(to => from != to &&
                (default(MorphologySettings) with { Form = from }).CanEvolveTo(to))) / 2;
            foreach (var form in forms)
            {
                original = default(MorphologySettings).ChangeForm(form) with { VolumeChange = 35 };
                current = original;
                selector.Refresh(original, current, false);
                var tree = selector.BuildTree();
                AssertThat(tree.GetNode("Graph").GetChildCount()).IsEqual(forms.Length);
                AssertThat(tree.ConnectionCount).IsEqual(edges);
                int count = form switch
                {
                    BacterialForm.Coccus => 0,
                    BacterialForm.Pear or BacterialForm.Horseshoe or BacterialForm.Cube or BacterialForm.Torus or
                        BacterialForm.Disc => 1,
                    BacterialForm.Star or BacterialForm.YFork or BacterialForm.Dendritic or BacterialForm.Rod or
                        BacterialForm.Filament => 3,
                    _ => 2,
                };
                AssertThat(dials.Count(d => d.Visible)).IsEqual(count);
                for (int i = 0; i < count; ++i)
                {
                    AssertThat(tree.GetNode("Inspector").IsAncestorOf(dials[i])).IsTrue();
                    if (i + 1 < count)
                        AssertThat(dials[i].GetNode(dials[i].FocusNeighborBottom) == dials[i + 1]).IsTrue();
                }

                AssertThat(toggle.Visible).IsEqual(form is BacterialForm.Mobius or BacterialForm.Helix);
                if (toggle.Visible)
                {
                    toggle.ButtonPressed = true;
                    AssertThat(current.LeftHanded).IsTrue();
                }

                foreach (var dial in dials.Where(d => d.Visible))
                {
                    int before = commits;
                    var previous = current;
                    dial.Value = dial.Value < dial.MaxValue ? dial.Value + dial.Step : dial.Value - dial.Step;
                    AssertThat(commits).IsEqual(before + 1);
                    AssertThat(current != previous).IsTrue();
                    AssertThat(current.VolumeChange).IsEqual(35);
                }

                foreach (var target in forms)
                {
                    var choice = tree.GetNode<UpgradeIconButton>("Graph/" + target);
                    bool allowed = target != form && original.CanEvolveTo(target);
                    AssertThat(!choice.Disabled).IsEqual(allowed);
                }
            }
        }
        finally
        {
            selector.Free();
        }
    }

    [TestCase]
    public void FormTreePreservesSharedSettingsAndRestoresInheritedDimensions()
    {
        var selector = new BacterialFormSelector();
        var original = default(MorphologySettings);
        var current = original;
        try
        {
            selector.Initialize(next =>
            {
                current = next;
                selector.Refresh(original, current, false);
            }, _ => { }, _ => (15, true));
            ((SceneTree)Engine.GetMainLoop()).Root.AddChild(selector);
            Choose(BacterialForm.Square, BacterialForm.Cube, new MorphologySettings { Angularity = 95 });
            AssertThat(current.Angularity).IsEqual(95);
            Choose(BacterialForm.Torus, BacterialForm.Mobius, new MorphologySettings { RingRadius = 75 });
            AssertThat(current.RingRadius).IsEqual(75);
            Choose(BacterialForm.Wave, BacterialForm.Helix,
                new MorphologySettings { QuarterTurns = 9, WaveAmplitude = 60 });
            AssertThat(current.QuarterTurns).IsEqual(9);
            AssertThat(current.WaveAmplitude).IsEqual(60);
            Choose(BacterialForm.YFork, BacterialForm.Dendritic,
                new MorphologySettings { ArmLength = 85, ArmWidth = 65, ForkAngle = 105 });
            AssertThat(current.ArmLength).IsEqual(85);
            AssertThat(current.ForkAngle).IsEqual(105);
            Choose(BacterialForm.Horseshoe, BacterialForm.Spiral, new MorphologySettings { SweepDegrees = 270 });
            var dials = selector.FindChildren("*", "Range", true, false).OfType<OrganelleDial>().ToArray();
            AssertThat(dials[1].MaxValue).IsEqual(8.0);
            selector.Refresh(original, current with { VolumeChange = 50 }, false);
            selector.BuildTree().GetNode<UpgradeIconButton>("Graph/Horseshoe")
                .EmitSignal(BaseButton.SignalName.Pressed);
            AssertThat(current.SweepDegrees).IsEqual(270);
            AssertThat(current.VolumeChange).IsEqual(50);

            void Choose(BacterialForm from, BacterialForm to, MorphologySettings settings)
            {
                original = settings with { Form = from };
                selector.Refresh(original, original, false);
                selector.BuildTree().GetNode<UpgradeIconButton>("Graph/" + to)
                    .EmitSignal(BaseButton.SignalName.Pressed);
                AssertThat(current.Form).IsEqual(to);
            }
        }
        finally
        {
            selector.Free();
        }
    }

    [TestCase]
    public void MorphologyDragKeepsItsOwnSectorAndCommitsOnce()
    {
        var selector = new BacterialFormSelector();
        var rod = default(MorphologySettings).ChangeForm(BacterialForm.Rod);
        int commits = 0;
        var preview = rod;
        var final = rod;
        try
        {
            selector.Initialize(next =>
            {
                ++commits;
                final = next;
            }, next =>
            {
                preview = next;
                selector.Refresh(rod, next, false);
            }, _ => (0, true));
            ((SceneTree)Engine.GetMainLoop()).Root.AddChild(selector);
            selector.Refresh(rod, rod, false);
            var dials = selector.FindChildren("*", "Range", true, false).OfType<OrganelleDial>().ToArray();
            var centre = dials[0].Size / 2;
            var left = centre + Vector2.Left * (centre.X - 10);
            AssertThat(dials.Any(d => d._HasPoint(centre))).IsFalse();
            AssertThat(dials.Count(d => d._HasPoint(left))).IsEqual(1);
            for (int i = 0; i < dials.Length; ++i)
            {
                var direction = Vector2.Down.Rotated((i + 0.5f) * System.MathF.Tau / dials.Length);
                var point = centre + direction * (centre.X - 10);
                AssertThat(dials.Single(d => d._HasPoint(point)) == dials[i]).IsTrue();
            }

            using var press = new InputEventMouseButton
            {
                ButtonIndex = MouseButton.Left,
                Position = left,
                Pressed = true,
            };
            dials[0]._GuiInput(press);
            AssertThat(preview.Elongation > rod.Elongation).IsTrue();
            using var motion = new InputEventMouseMotion
            {
                ButtonMask = MouseButtonMask.Left,
                Position = centre + Vector2.Up * (centre.X - 10),
            };
            dials[0]._GuiInput(motion);
            AssertThat(commits).IsEqual(0);
            AssertThat(preview.Elongation).IsEqual(100);
            AssertThat(preview.Taper).IsEqual(0);
            press.Pressed = false;
            dials[0]._GuiInput(press);
            AssertThat(commits).IsEqual(1);
            AssertThat(final == preview).IsTrue();
        }
        finally
        {
            selector.Free();
        }
    }

    [TestCase]
    public void DiscoveryCardTracksWildAndPlayerEligibilityWithoutLosingProgress()
    {
        var world = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 }).GameWorld;
        var here = world.Map.CurrentPatch!;
        var away = world.Map.Patches.Values.First(p => p != here);
        var wild = world.NewMicrobeSpecies("Test", "competitor");
        wild.ApplyMutation(world.PlayerSpecies);
        wild.OnEdited();
        away.AddSpecies(wild, 1.25);
        foreach (var patch in world.Map.Patches.Values)
            SetLight(patch, 0);

        var definition = SimulationParameters.Instance.GetOrganelleType("chromatophore");
        var card = new OrganelleCard();
        try
        {
            card.InitializeDiscovery(definition);
            ((SceneTree)Engine.GetMainLoop()).Root.AddChild(card);
            var chance = (Label)card.FindChild("Chance", true, false);
            var rate = (Label)card.FindChild("Rate", true, false);
            var icons = card.FindChildren("*", "TextureRect", true, false).Cast<TextureRect>().ToArray();
            var tint = icons.Single(i => i.Texture == definition.LoadedIcon).SelfModulate;
            AssertThat(tint.R == tint.G && tint.G == tint.B && tint.R < 1).IsTrue();
            AssertThat(icons.Any(i => i.Texture == SimulationParameters.GetCompound(Compound.Carbondioxide).LoadedIcon))
                .IsTrue();
            var controls = card.FindChildren("*", "Control", true, false).Cast<Control>();
            AssertThat(controls.Any(c => c is Godot.Range or BaseButton && c.IsVisibleInTree())).IsFalse();

            SetLight(away, 0.5f);
            Refresh(here);
            AssertThat(chance.Text).IsEqual(Localization.Translate("PERCENTAGE_VALUE").FormatSafe(0));
            AssertThat(chance.GetThemeColor("font_color")).IsEqual(Colors.White);
            AssertThat(rate.Visible).IsTrue();
            AssertThat(rate.Text).Contains(Localization.Translate("PERCENTAGE_VALUE").FormatSafe(0.1));

            // Previewing a move changes eligibility without moving the player or advancing time.
            Refresh(away);
            var green = chance.GetThemeColor("font_color");
            AssertThat(green.G > green.R && green.G > green.B).IsTrue();
            AssertThat(world.Map.CurrentPatch).IsSame(here);
            world.OnTimePassed(12.5 / Constants.EDITOR_TIME_JUMP_MILLION_YEARS);
            SetLight(away, 0);
            Refresh(here);
            AssertThat(chance.Text).IsEqual("/");
            AssertThat(rate.Visible).IsFalse();

            world.OnTimePassed(20.0 / Constants.EDITOR_TIME_JUMP_MILLION_YEARS);
            SetLight(here, 0.5f);
            Refresh(here);
            AssertThat(chance.Text).IsEqual(Localization.Translate("PERCENTAGE_VALUE").FormatSafe(1.25));
            AssertThat(chance.GetThemeColor("font_color")).IsEqual(green);
            AssertThat(rate.Visible).IsTrue();
        }
        finally
        {
            card.Free();
        }

        static void SetLight(Patch patch, float light)
        {
            // Set both the current conditions and the baseline restored by patch events next turn.
            patch.Biome.StartingSunlightValue = light;
            patch.Biome.Compounds.TryGetValue(Compound.Sunlight, out var sunlight);
            sunlight.Ambient = light;
            patch.Biome.ModifyLongTermCondition(Compound.Sunlight, sunlight);
        }

        void Refresh(Patch destination)
        {
            var source = WorldAndPlayerDataSource.ForMicrobe(world, destination, (MicrobeSpecies)world.PlayerSpecies,
                new());
            var selection = new OrganelleDiscoverySelection(world, world.AutoEvoGlobalCache, source);
            card.ShowDiscovery(world.UnlockProgress.Discoveries.GetChance(definition),
                definition.ExNovoDiscoveryChancePerMillionYears, selection.PreviewEligibility(definition));
        }
    }

    [TestCase]
    public void StandaloneIconLightsBothSidesOnHover()
    {
        var definition = SimulationParameters.Instance.GetOrganelleType("cytoplasm");
        var card = new OrganelleCard();
        try
        {
            card.Initialize(definition, () => { }, _ => { }, null, (_, _, _) => { });
            ((SceneTree)Engine.GetMainLoop()).Root.AddChild(card);
            card.ShowCopy(new OrganelleTemplate(definition, default, 0));
            var icon = card.FindChildren("*", "TextureRect", true, false).Cast<TextureRect>()
                .Single(item => item.Texture == definition.LoadedIcon);
            AssertThat(icon.SelfModulate).IsEqual(new Color(definition.IconColour!));
            AssertThat(icon.Material is ShaderMaterial).IsEqual(Settings.Instance.GUILightEffectsEnabled.Value);
            AssertThat(card.IsProcessing()).IsFalse();

            icon.GetParent().EmitSignal(Control.SignalName.MouseEntered);
            AssertThat(card.IsProcessing()).IsTrue();
            card._Process(0.08);
            var glow = icon.GetInstanceShaderParameter("activity").AsVector2();
            AssertThat(glow.X > 0 && glow.X < 1).IsTrue();
            AssertThat(glow.X).IsEqual(glow.Y);
            card._Process(0.25);
            AssertThat(icon.GetInstanceShaderParameter("activity").AsVector2()).IsEqual(Vector2.One);
            AssertThat(card.IsProcessing()).IsFalse();

            icon.GetParent().EmitSignal(Control.SignalName.MouseExited);
            card._Process(0.25);
            AssertThat(icon.GetInstanceShaderParameter("activity").AsVector2()).IsEqual(Vector2.Zero);
            AssertThat(card.IsProcessing()).IsFalse();
        }
        finally
        {
            card.Free();
        }
    }

    [TestCase]
    public void StarterWallHasOneThicknessDial()
    {
        var game = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 });
        var cell = (MicrobeSpecies)game.GameWorld.PlayerSpecies;
        var wall = cell.Organelles.Single(o => o.Definition.InternalName == "peptidoglycan");
        var card = new OrganelleCard();
        try
        {
            var edits = new List<(string Slider, int Level, bool Preview)>();
            card.Initialize(wall.Definition, () => { }, _ => { }, null,
                (slider, level, preview) => edits.Add((slider.InternalName, level, preview)));
            ((SceneTree)Engine.GetMainLoop()).Root.AddChild(card);
            card.ShowCopy(wall);
            AssertThat(cell.CanEngulf).IsFalse();
            var warning = card.FindChildren("*", "Label", true, false).OfType<Label>()
                .Single(label => label.Text == Localization.Translate("CANNOT_ENGULF"));
            AssertThat(warning.IsVisibleInTree()).IsTrue();
            var dial = card.FindChildren("*", "Range", true, false).OfType<OrganelleDial>().Single();
            AssertThat(dial.Value).IsEqual(1.0);
            AssertThat(dial.MinValue).IsEqual(1.0);
            AssertThat(dial.MaxValue).IsEqual(5.0);
            dial.Value = 5;
            AssertThat(edits.Single() == ("thickness", 5, false)).IsTrue();
            AssertThat(dial.ThriveTooltip).Contains("+5 AP");
            card.ShowCopy(wall);
            AssertThat(dial.Value).IsEqual(1.0);
        }
        finally
        {
            card.Free();
        }
    }

    [TestCase]
    public void HoverLinksRecognizeNestedControlsAndForgetReplacedReadings()
    {
        var links = new EditorHoverLinks();
        var card = new PanelContainer();
        var heading = new Button();
        var dial = new OrganelleDial();
        var otherDial = new OrganelleDial();
        var row = new HBoxContainer();
        var shared = new Control();
        var otherRow = new Control();
        var value = new Label();
        var graph = new Control();
        try
        {
            card.AddChild(heading);
            card.AddChild(dial);
            card.AddChild(otherDial);
            row.AddChild(value);
            links.Add(card, row, 1, dial);
            links.AddModifier(card, otherRow, false, otherDial);
            links.Add(card, shared, 1);
            links.AddAlias(graph, row);
            AssertThat(links.FindEndpoint(heading)).IsSame(card);
            AssertThat(links.FindEndpoint(dial)).IsSame(dial);
            AssertThat(links.FindEndpoint(value)).IsSame(row);
            AssertThat(links.FindEndpoint(graph)).IsSame(graph);

            var selected = new List<EditorHoverLinks.Link>();
            links.CollectLinks(card, selected);
            AssertThat(selected.Count).IsEqual(3);
            links.CollectLinks(dial, selected);
            AssertThat(selected.Count).IsEqual(2);
            AssertThat(selected.Exists(link => link.Reading == row)).IsTrue();
            AssertThat(selected.Exists(link => link.Reading == shared)).IsTrue();
            links.CollectLinks(graph, selected);
            AssertThat(selected.Single().Source).IsSame(card);
            AssertThat(selected.Single().Reading).IsSame(graph);
            AssertThat(links.GetFlow(selected.Single()).Share).IsEqual(1.0f);

            links.Clear();
            links.CollectLinks(card, selected);
            AssertThat(selected.Count).IsEqual(0);
            AssertThat(links.FindEndpoint(heading)).IsNull();
            AssertThat(links.FindEndpoint(value)).IsNull();
            AssertThat(links.FindEndpoint(graph)).IsNull();
        }
        finally
        {
            links.Free();
            card.Free();
            row.Free();
            otherRow.Free();
            shared.Free();
            graph.Free();
        }
    }

    [TestCase]
    public void HoverFlowUsesGrossSharesAndKeepsDirectionFromEitherEndpoint()
    {
        var links = new EditorHoverLinks();
        var card = new Control();
        var other = new Control();
        var row = new Control();
        var blocked = new Control();
        try
        {
            var selected = new List<EditorHoverLinks.Link>();
            links.Add(card, row, 4);
            links.Add(card, row, 4);
            links.Add(card, row, -1);
            links.Add(other, row, -3);
            links.Add(blocked, row, 0);
            AssertThat(links.FindEndpoint(blocked)).IsNull();

            // Equal production and consumption, with both directions on a single card.
            links.CollectLinks(row, selected);
            AssertThat(selected.Count).IsEqual(3);
            var supply = links.GetFlow(selected.Single(l => l.Amount > 0));
            var use = links.GetFlow(selected.Single(l => l.Source == other));
            AssertThat(supply.Share).IsEqual(0.5f);
            AssertThat(supply.ToCard).IsFalse();
            AssertThat(supply.Colour.B).IsGreater(supply.Colour.R);
            AssertThat(use.Share).IsEqual(-0.375f);
            AssertThat(use.ToCard).IsTrue();
            AssertThat(use.Colour.R).IsGreater(use.Colour.B);
            AssertThat(supply.Strength).IsGreater(use.Strength);

            links.CollectLinks(card, selected);
            AssertThat(selected.Count).IsEqual(2);
            AssertThat(links.GetFlow(selected.Single(l => l.Amount > 0)).Share).IsEqual(supply.Share);
            AssertThat(links.GetFlow(selected.Single(l => l.Amount < 0)).Share).IsEqual(-0.125f);

            // Adding to a cost has the same direction as production but the opposite colour.
            links.Clear();
            links.Add(card, row, 3, scale: 0.5f, lowerIsBetter: true);
            links.Add(other, row, 1, scale: 0.5f, lowerIsBetter: true);
            links.AddModifier(card, blocked, false);
            links.CollectLinks(card, selected);
            var cost = links.GetFlow(selected.Single(l => l.Reading == row));
            AssertThat(cost.Share).IsEqual(0.375f);
            AssertThat(cost.ToCard).IsFalse();
            AssertThat(cost.Colour).IsEqual(use.Colour);
            var penalty = links.GetFlow(selected.Single(l => l.Reading == blocked));
            AssertThat(penalty.Colour).IsEqual(use.Colour);
            AssertThat(penalty.ToCard).IsTrue();

            links.AddModifier(other, row, false, lowerIsBetter: true);
            links.CollectLinks(row, selected);
            var saving = links.GetFlow(selected.Single(l => l.Modifier));
            AssertThat(saving.ToCard).IsTrue();
            AssertThat(saving.Colour).IsEqual(supply.Colour);
        }
        finally
        {
            links.Free();
            card.Free();
            other.Free();
            row.Free();
            blocked.Free();
        }
    }

    [TestCase]
    public void MaintenanceBarUpdatesItsBreakdownAfterRemovingTransporters()
    {
        var panel = GD.Load<PackedScene>("res://src/microbe_stage/OrganismStatisticsPanel.tscn")
            .Instantiate<OrganismStatisticsPanel>();
        try
        {
            ((SceneTree)Engine.GetMainLoop()).Root.AddChild(panel);
            using var style = new LabelSettings();
            var readings = new EditorMaintenanceReadout();
            panel.EnableMaintenanceReadout(readings, style, style);
            var bars = (Control)panel.FindChild("ATPBarContainer", true, false);
            var upkeep = bars.GetNode<Control>("CellMaintenance");
            var total = upkeep.GetNode<Label>("Maintenance/Total");
            var lines = upkeep.GetNode<GridContainer>("MaintenanceBreakdown");
            AssertThat(upkeep.HasNode("Metabolism")).IsFalse();
            readings.SetReadingsVisible(true);
            var gauge = upkeep.GetNode<ProgressBar>("CostGauge");
            var demand = new MaintenanceDemand(0.30f, 0.45f, 0.15f, 0.35f);
            var cost = new CellularMaintenance(demand, OrganicTransport: 0.1f);
            var balance = new EnergyBalanceInfoFull();
            var tooltip = ToolTipManager.Instance.GetToolTip(EnergyBalanceInfoFull.OSMOREGULATION_KEY,
                "processesConsumption")!;
            foreach (var current in new[] { cost, cost with { OrganicTransport = 0 } })
            {
                balance.Maintenance = current;
                balance.TotalConsumption = current.Total;
                balance.Consumption[EnergyBalanceInfoFull.OSMOREGULATION_KEY] = current.Total;
                panel.UpdateEnergyBalance(balance);
                AssertThat(total.Text).IsEqual($"{current.Total:0.###} ATP/s");
                AssertThat(gauge.Value).IsEqualApprox(current.Total, 0.00001);
                AssertThat(gauge.MaxValue).IsEqualApprox(cost.Total * 2, 0.00001);
                var visible = lines.GetChildren().OfType<Label>().Where(label => label.Visible);
                var expected = MaintenanceDisplay.Lines(current).SelectMany(line => new[] { line.Name, line.Value });
                AssertThat(visible.Select(label => label.Text).ToArray()).ContainsExactly(expected.ToArray());
                AssertThat(tooltip.Description).IsEqual(MaintenanceDisplay.Describe(current));
                AssertThat(tooltip.Description!.Contains(Localization.Translate("ORGANIC_TRANSPORTERS"),
                    System.StringComparison.Ordinal)).IsEqual(current.OrganicTransport > 0);
            }

            var hp = (Control)panel.FindChild("Hp", true, false);
            var health = hp.GetNode<ProgressBar>("../HealthGauge");
            AssertThat(health.GetIndex()).IsEqual(hp.GetIndex() + 1);
            panel.UpdateHitpoints(50);
            panel.UpdateHitpoints(60);
            AssertThat(health.Value).IsEqual(60.0);
            AssertThat(health.MaxValue).IsEqual(100.0);
            AssertThat(health.ThriveTooltip)
                .IsEqual(Localization.Translate("STRUCTURE_OPENING_VALUE").FormatSafe("50"));

            readings.SetReadingsVisible(false);
            AssertThat(upkeep.Visible).IsFalse();
            AssertThat(health.Visible).IsFalse();
            readings.SetReadingsVisible(true);
            AssertThat(upkeep.Visible).IsTrue();
            AssertThat(health.Visible).IsTrue();
        }
        finally
        {
            panel.Free();
        }
    }

    [TestCase]
    public void ArmorAndDigestionStatsTrackWallRemoval()
    {
        var panel = GD.Load<PackedScene>("res://src/microbe_stage/OrganismStatisticsPanel.tscn")
            .Instantiate<OrganismStatisticsPanel>();
        try
        {
            panel.ShowArmorStat = true;
            panel.ShowDigestionSpeedStat = true;
            panel.ShowDigestionEfficiencyStat = true;
            ((SceneTree)Engine.GetMainLoop()).Root.AddChild(panel);
            var speed = (Control)panel.FindChild("DigestionSpeed");
            var efficiency = (Control)panel.FindChild("DigestionEfficiency");
            var cell = SimulationCacheTestFixtures.CreateMicrobe(1, "Cell", "single", "cytoplasm", "peptidoglycan");
            var armor = (CellStatsIndicator)panel.FindChild("Armor");
            panel.UpdateArmorPoints(cell.ArmorPoints);
            AssertThat(armor.Visible).IsTrue();
            AssertThat(armor.GetNode<TextureRect>("Icon").Texture.ResourcePath)
                .IsEqual("res://assets/textures/gui/bevel/ArmorIcon.svg");
            AssertThat(armor.GetNode<Label>("HBoxContainer/Value").Text).IsEqual("1");
            panel.UpdateDigestionVisibility(cell.CanEngulf);
            AssertThat(speed.Visible).IsFalse();
            AssertThat(efficiency.Visible).IsFalse();

            cell.Organelles.Remove(cell.Organelles[1]);
            panel.UpdateArmorPoints(cell.ArmorPoints);
            AssertThat(armor.GetNode<Label>("HBoxContainer/Value").Text).IsEqual("0");
            panel.UpdateDigestionVisibility(cell.CanEngulf);
            AssertThat(speed.Visible).IsTrue();
            AssertThat(efficiency.Visible).IsTrue();
        }
        finally
        {
            panel.Free();
        }
    }

    [TestCase]
    public void StarterPilusCardHasIndependentAdhesionAndLocomotionDials()
    {
        var game = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 });
        var species = (MicrobeSpecies)game.GameWorld.PlayerSpecies;
        var system = species.Organelles.Single(o => o.Definition.HasPilusComponent);
        var card = new OrganelleCard();
        try
        {
            var edits = new List<(string Slider, int Level, bool Preview)>();
            card.Initialize(system.Definition, () => { }, _ => { }, null,
                (slider, level, preview) => edits.Add((slider.InternalName, level, preview)));
            ((SceneTree)Engine.GetMainLoop()).Root.AddChild(card);
            card.ShowCopy(system);
            var dials = card.FindChildren("*", "Range", true, false).OfType<OrganelleDial>().ToArray();
            AssertThat(dials.Length).IsEqual(2);
            AssertThat(dials[0].Value).IsEqual(1.0);
            AssertThat(dials[1].Value).IsEqual(2.0);
            AssertThat(edits.Count).IsEqual(0);

            dials[0].Value = 0;
            AssertThat(edits.Single() == (PilusStrength.AdhesionId, 0, false)).IsTrue();
            dials[1].Value = 5;
            AssertThat(edits.Last() == (PilusStrength.LocomotionId, 5, false)).IsTrue();
            AssertThat(dials[0].Value).IsEqual(0.0);
            card.ShowCopy(system);
            AssertThat(dials[0].Value).IsEqual(1.0);
            AssertThat(dials[1].Value).IsEqual(2.0);
        }
        finally
        {
            card.Free();
        }
    }

    [TestCase]
    public void AcetogenesisCardUsesCompoundTexturesAndUpdatesYield()
    {
        var definition = SimulationParameters.Instance.GetOrganelleType("acetogenesis");
        var recipe = definition.RunnableProcesses[0].Process.Stoichiometry!;
        var efficiency = definition.Sliders["energyEfficiency"];
        var card = new OrganelleCard();
        try
        {
            card.Initialize(definition, () => { }, _ => { }, null, (_, _, _) => { });
            ((SceneTree)Engine.GetMainLoop()).Root.AddChild(card);
            card.ShowCopy(new OrganelleTemplate(definition, default, 0));
            var equation = card.FindChildren("*", "HFlowContainer", true, false).Single();
            var terms = equation.GetChildren().Cast<HBoxContainer>().ToArray();
            int index = 0;
            foreach (var (compound, amount) in recipe.Inputs.Concat(recipe.Outputs))
            {
                var term = terms[index++];
                AssertThat(term.GetChild<Label>(1).Text)
                    .IsEqual(amount.ToString("0.######", CultureInfo.CurrentCulture));
                AssertThat(term.GetChild<TextureRect>(2).Texture)
                    .IsSame(SimulationParameters.GetCompound(compound).LoadedIcon);
            }

            var icon = card.FindChildren("*", "TextureRect", true, false).Cast<TextureRect>()
                .Single(item => item.Texture == definition.LoadedIcon);
            AssertThat(icon.SelfModulate).IsEqual(new Color(definition.IconColour!));
            var dials = card.FindChildren("*", "Range", true, false).OfType<OrganelleDial>().ToArray();
            AssertThat(dials[0].Colour).IsEqual(icon.SelfModulate.Darkened(0.24f));
            AssertThat(dials[1].Colour).IsEqual(icon.SelfModulate.Lightened(0.34f));
            dials[1].EmitSignal(Control.SignalName.MouseEntered);
            AssertThat(icon.Visible).IsTrue();
            AssertThat(dials[1].ThriveTooltip).Contains(efficiency.Name);
            dials[1]._Process(0.04);
            float highlight = dials[1].Highlight;
            AssertThat(highlight > 0 && highlight < 1).IsTrue();

            // Reverse a partial hover without jumping to full brightness.
            dials[1].EmitSignal(Control.SignalName.MouseExited);
            AssertThat(dials[1].Highlight).IsEqual(highlight);
            dials[1]._Process(0.02);
            AssertThat(dials[1].Highlight < highlight && dials[1].Highlight > 0).IsTrue();
            dials[1]._Process(0.25);
            AssertThat(dials[1].Highlight).IsEqual(0.0f);
            AssertThat(dials[1].IsProcessing()).IsFalse();

            dials[1].Value = efficiency.Default + 2;
            double expected = recipe.Outputs[efficiency.Output] + 2 * efficiency.PerLevel;
            AssertThat(terms[^1].GetChild<Label>(1).Text)
                .IsEqual(expected.ToString("0.######", CultureInfo.CurrentCulture));
        }
        finally
        {
            card.Free();
        }
    }

    [TestCase]
    public async Task InjectorRingSharesThreeArcsAndLeavesTheUpgradeIconFree()
    {
        var definition = SimulationParameters.Instance.GetOrganelleType("contractileInjector");
        var card = new OrganelleCard();
        var tree = (SceneTree)Engine.GetMainLoop();
        try
        {
            card.Initialize(definition, () => { }, _ => { }, null, (_, _, _) => { });
            tree.Root.AddChild(card);
            card.ShowCopy(new OrganelleTemplate(definition, default, 0));
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);

            var left = (OrganelleDial)card.FindChild("penetration", owned: false);
            var top = (OrganelleDial)card.FindChild("reassemblySpeed", owned: false);
            var right = (OrganelleDial)card.FindChild("payloadStrength", owned: false);
            var button = (UpgradeIconButton)card.FindChild("UpgradeIcon", owned: false);
            AssertThat(card.FindChildren("*", "HSlider", true, false).Count).IsEqual(0);
            AssertThat(left.GetGlobalRect()).IsEqual(top.GetGlobalRect());
            AssertThat(right.GetGlobalRect()).IsEqual(top.GetGlobalRect());
            AssertThat(button.GetGlobalRect().GetCenter()).IsEqual(top.GetGlobalRect().GetCenter());
            AssertThat(button._HasPoint(button.Size / 2)).IsTrue();

            // Sample every degree between the seams, including the gaps next to the handles.
            OrganelleDial[] arcs = [left, top, right];
            var centre = top.Size / 2;
            AssertThat(arcs.Any(dial => dial._HasPoint(centre))).IsFalse();
            for (int angle = 0; angle < 360; ++angle)
            {
                var offset = Vector2.Down.Rotated((angle + 0.5f) * System.MathF.Tau / 360) * (centre.X - 10);
                AssertThat(arcs.Single(dial => dial._HasPoint(centre + offset)) == arcs[angle / 120]).IsTrue();
                AssertThat(button._HasPoint(button.Size / 2 + offset)).IsFalse();
            }

            AssertThat(top.GetNode(top.FocusNeighborBottom) == left).IsTrue();
            AssertThat(left.GetNode(left.FocusNeighborBottom) == right).IsTrue();
            AssertThat(right.GetNode(right.FocusNeighborBottom) == button).IsTrue();
            AssertThat(button.GetNode(button.FocusNeighborTop) == right).IsTrue();
        }
        finally
        {
            card.Free();
        }
    }

    [TestCase]
    public void InjectorCardPreviewsCycleAndWorldAdjustedRebuildCost()
    {
        var definition = SimulationParameters.Instance.GetOrganelleType("contractileInjector");
        var card = new OrganelleCard { EnergyCostMultiplier = 2 };
        var edits = new List<(OrganelleSlider Slider, int Level, bool Preview)>();
        try
        {
            card.Initialize(definition, () => { }, _ => { }, null,
                (slider, level, preview) => edits.Add((slider, level, preview)));
            ((SceneTree)Engine.GetMainLoop()).Root.AddChild(card);
            var copy = new OrganelleTemplate(definition, default, 0);
            card.ShowCopy(copy);
            var speed = (OrganelleDial)card.FindChild("reassemblySpeed", owned: false);
            var cycle = (Label)card.FindChild("InjectorCycle", owned: false);
            string format = Localization.Translate("INJECTOR_CYCLE");
            AssertThat(cycle.Text).IsEqual(format.FormatSafe(2.5f, 0.5f));
            using var press = new InputEventMouseButton
            {
                ButtonIndex = MouseButton.Left,
                Pressed = true,
                Position = speed.Size / 2 + Vector2.Up.Rotated(System.MathF.PI / 4) * 39,
            };
            speed._GuiInput(press);
            AssertThat(cycle.Text).IsEqual(format.FormatSafe(1.9975f, 0.8f));
            AssertThat(edits.Single() == (definition.ReassemblySpeedSlider, 3, true)).IsTrue();
            press.Pressed = false;
            speed._GuiInput(press);
            AssertThat(edits.Count).IsEqual(2);
            AssertThat(edits.Last() == (definition.ReassemblySpeedSlider, 3, false)).IsTrue();
            card.ShowCopy(copy);
            AssertThat(speed.Value).IsEqual(0.0);
            AssertThat(cycle.Text).IsEqual(format.FormatSafe(2.5f, 0.5f));
        }
        finally
        {
            card.Free();
        }
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void SystemCardUsesOnlyConfiguredSliders(int count)
    {
        var original = SimulationParameters.Instance.GetOrganelleType("acetogenesis");
        var definition = new OrganelleDefinition { InternalName = "example", Name = original.Name };
        if (count > 0)
            definition.Sliders.Add("expression", original.ExpressionSlider!);
        if (count > 1)
            definition.Sliders.Add("energyEfficiency", original.Sliders["energyEfficiency"]);
        if (count > 2)
        {
            definition.Sliders.Add("rate", new OrganelleSlider
            {
                InternalName = "rate",
                Effect = OrganelleSlider.Kind.Rate,
                Min = 1,
                Max = 10,
                Default = 5,
                PerLevel = 0.1,
            });
        }

        var card = new OrganelleCard();
        var edits = new List<(string Name, int Level, bool Preview)>();
        try
        {
            card.Initialize(definition, () => { }, _ => { }, null,
                (slider, level, preview) => edits.Add((slider.InternalName, level, preview)));
            ((SceneTree)Engine.GetMainLoop()).Root.AddChild(card);
            card.ShowCopy(new OrganelleTemplate(original, default, 0));
            var ranges = card.FindChildren("*", "Range", true, false);
            var dials = ranges.OfType<OrganelleDial>().ToArray();
            AssertThat(dials.Length).IsEqual(count <= 2 ? count : 0);
            AssertThat(ranges.OfType<HSlider>().Count()).IsEqual(count >= 3 ? count : 0);
            AssertThat(card.FindChild("UpgradeIcon", owned: false) == null).IsTrue();
            AssertThat(edits).IsEmpty();
            if (count == 0)
                return;

            if (count == 3)
            {
                ranges.OfType<HSlider>().First().Value = 12;
                AssertThat(edits.Single() == ("expression", 12, false)).IsTrue();
                return;
            }

            var dial = dials[0];
            var atTop = new Vector2(49, 9);
            using var press = new InputEventMouseButton
            {
                ButtonIndex = MouseButton.Left,
                Pressed = true,
                Position = atTop,
            };
            dial._GuiInput(press);
            AssertThat(edits.Single().Preview).IsTrue();
            AssertThat(dial.Value).IsEqual(count == 1 ? 16.0 : 31.0);
            press.Pressed = false;
            dial._GuiInput(press);
            AssertThat(edits.Count).IsEqual(2);
            AssertThat(edits.Last().Preview).IsFalse();

            // Simulate a release consumed outside the dial, then moving back without a button down.
            press.Pressed = true;
            press.Position = new Vector2(9, 49);
            dial._GuiInput(press);
            using var motion = new InputEventMouseMotion
            {
                ButtonMask = MouseButtonMask.Left,
                Position = new Vector2(-80, 180),
            };
            dial._GuiInput(motion);
            double lastPreview = dial.Value;
            AssertThat(dial.Dragging).IsTrue();
            motion.ButtonMask = 0;
            motion.Position = atTop;
            dial._GuiInput(motion);
            AssertThat(dial.Dragging).IsFalse();
            AssertThat(dial.Value).IsEqual(lastPreview);
            AssertThat(edits.Last() == ("expression", (int)lastPreview, false)).IsTrue();
            press.Pressed = false;
            dial._GuiInput(press);
            AssertThat(edits.Count(edit => !edit.Preview)).IsEqual(2);

            // Losing window focus also ends capture, even if the mouse never returns.
            press.Pressed = true;
            press.Position = atTop;
            dial._GuiInput(press);
            dial._Notification((int)Node.NotificationWMWindowFocusOut);
            AssertThat(dial.Dragging).IsFalse();
            AssertThat(dial.IsProcessing()).IsFalse();
            AssertThat(edits.Count(edit => !edit.Preview)).IsEqual(3);

            if (count == 2)
            {
                AssertThat(dials[1].Value).IsEqual(1.0);
                press.Position = new Vector2(0, 9);
                press.Pressed = true;
                dials[1]._GuiInput(press);
                press.Pressed = false;
                dials[1]._GuiInput(press);
                AssertThat(edits.Last() == ("energyEfficiency", 6, false)).IsTrue();
                AssertThat(dial.Value).IsEqual(31.0);
            }
        }
        finally
        {
            card.Free();
        }
    }

    [TestCase]
    public void UndoAndRedoKeepPathwaySliderCostsIndependent()
    {
        var species = SimulationCacheTestFixtures.CreateMicrobe(1092, "Edit", "single", "cytoplasm", "acetogenesis");
        var system = species.Organelles[1];
        var expression = system.Definition.Sliders["expression"];
        var efficiency = system.Definition.Sliders["energyEfficiency"];
        var edits = new MicrobeEditsFacade(species);
        var history = new EditorActionHistory<EditorAction>();
        var comparer = new MicrobeSpeciesComparer();
        var initial = new OrganelleUpgrades();
        var expressed = initial.Clone();
        expressed.SetSlider(expression, 3);
        var improved = expressed.Clone();
        improved.SetSlider(efficiency, 3);
        history.AddAction(new SingleEditorAction<OrganelleUpgradeActionData>(_ => { }, _ => { },
            new OrganelleUpgradeActionData(initial, expressed, system)));
        history.AddAction(new SingleEditorAction<OrganelleUpgradeActionData>(_ => { }, _ => { },
            new OrganelleUpgradeActionData(expressed, improved, system)));
        AssertThat(Cost()).IsEqual(42.0);
        AssertThat(history.Undo()).IsTrue();
        AssertThat(Cost()).IsEqual(2.0);
        AssertThat(history.Undo()).IsTrue();
        AssertThat(Cost()).IsEqual(0.0);
        AssertThat(history.Redo()).IsTrue();
        AssertThat(history.Redo()).IsTrue();
        AssertThat(Cost()).IsEqual(42.0);

        double Cost()
        {
            var actions = new List<EditorCombinableActionData>();
            history.GetPerformedActionData(actions);
            edits.SetActiveActions(actions);
            return comparer.Compare(species, edits, Constants.MAX_SINGLE_EDIT_MP_COST);
        }
    }

    [TestCase("photoferrotrophy", Compound.Iron, 1.0f)]
    [TestCase("sulfidePhototrophy", Compound.Hydrogensulfide, 0.01f)]
    public void PatchChecklistMatchesBothUnlockEvaluators(string name, Compound donor, float minimum)
    {
        var game = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 });
        var world = game.GameWorld;
        var patch = world.Map.Patches.Values.First(p => p.BiomeType == BiomeType.Epipelagic);
        var source = new WorldAndPlayerDataSource(world, patch, new UnlockData(), Stage.MicrobeStage);
        var definition = SimulationParameters.Instance.GetOrganelleType(name);
        AssertThat(definition.UnlockConditions!.Single().Requirements.Length).IsEqual(2);

        patch.Biome.ModifyLongTermCondition(Compound.Sunlight, new BiomeCompoundProperties { Ambient = 0.01f });
        patch.Biome.ModifyLongTermCondition(donor, default);
        Check(true, false);
        MarineChemistry.SetStock(patch, donor, minimum * 0.99 / MarineChemistry.MicromolarPerUnit);
        Check(true, false);
        MarineChemistry.SetStock(patch, donor, minimum / MarineChemistry.MicromolarPerUnit);
        Check(true, true);
        patch.Biome.ModifyLongTermCondition(Compound.Sunlight, new BiomeCompoundProperties { Ambient = 0.0099f });
        Check(false, true);
        patch.Biome.ModifyLongTermCondition(donor, new BiomeCompoundProperties { Amount = 2, Density = 0 });
        Check(false, false);

        void Check(bool light, bool supply)
        {
            AssertThat(definition.MeetsUnlockConditions(source)).IsEqual(light && supply);
            AssertThat(world.UnlockProgress.CanDevelop(definition, source, game)).IsFalse();
            AssertThat(definition.MeetsPatchRequirements(patch.Biome)).IsEqual(light && supply);
            var checklist = new LocalizedStringBuilder();
            definition.GenerateUnlockRequirementsText(checklist, source);
            var rows = checklist.ToString().Split('\n');
            AssertThat(rows.Length).IsEqual(2);
            AssertThat(rows[0].Contains(light ? "CheckB.svg" : "CheckA.svg")).IsTrue();
            AssertThat(rows[1].Contains(supply ? "CheckB.svg" : "CheckA.svg")).IsTrue();
            AssertThat(rows[0].Contains(new LocalizedString("PERCENTAGE_VALUE", 1).ToString())).IsTrue();
            AssertThat(rows[1].Contains(SimulationParameters.GetCompound(donor).InternalName)).IsTrue();
        }
    }

    [TestCase]
    public void StatisticAlternativesShowEachResultIncludingUnmetRoutes()
    {
        var game = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 });
        var world = game.GameWorld;
        var source = new WorldAndPlayerDataSource(world, world.Map.CurrentPatch!, new UnlockData(), Stage.MicrobeStage);
        var lysosome = SimulationParameters.Instance.GetOrganelleType("lysosome");
        AssertThat(lysosome.MeetsUnlockConditions(source)).IsFalse();
        world.StatisticsTracker.TotalDigestedByPlayer.Increment(10);
        AssertThat(lysosome.MeetsUnlockConditions(source)).IsTrue();
        AssertThat(world.UnlockProgress.CanDevelop(lysosome, source, game)).IsFalse();
        var checklist = new LocalizedStringBuilder();
        lysosome.GenerateUnlockRequirementsText(checklist, source);
        var rows = checklist.ToString().Split('\n');
        AssertThat(rows.Length).IsEqual(3);
        AssertThat(rows[0].Contains("CheckA.svg")).IsTrue();
        AssertThat(rows[1]).IsEqual(Localization.Translate("OR_UNLOCK_CONDITION"));
        AssertThat(rows[2].Contains("CheckB.svg")).IsTrue();
    }

    [TestCase]
    public void DamageAndPatchAlternativesUseTheConfiguredSource()
    {
        var game = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 });
        var world = game.GameWorld;
        var source = new WorldAndPlayerDataSource(world, world.Map.CurrentPatch!, new UnlockData(), Stage.MicrobeStage);
        var definition = SimulationParameters.Instance.GetOrganelleType("melanosome");
        source.CurrentPatch.Biome.ModifyLongTermCondition(Compound.Sunlight, default);
        world.StatisticsTracker.PlayerReceivedDamage.IncrementDamage("radiation", 1);
        AssertThat(definition.UnlockConditions!.Any(set => set.Satisfied(source))).IsTrue();
        var checklist = new LocalizedStringBuilder();
        definition.GenerateUnlockRequirementsText(checklist, source);
        var rows = checklist.ToString().Split('\n');
        AssertThat(rows[0].Contains("CheckB.svg")).IsTrue();
        AssertThat(rows[0].Contains(Localization.Translate("DAMAGE_SOURCE_RADIATION"))).IsTrue();
        AssertThat(rows[2].Contains("CheckA.svg")).IsTrue();
    }

    [TestCase]
    public void EukaryoticOrganellesStayUnavailableEvenWithAllUnlocksOrFreebuild()
    {
        var game = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 });
        var world = game.GameWorld;
        var patch = world.Map.CurrentPatch!;
        var source = new WorldAndPlayerDataSource(world, patch, new UnlockData(), Stage.MicrobeStage);
        var progress = world.UnlockProgress;
        var parameters = SimulationParameters.Instance;
        var disabled = parameters.GetAllOrganelles().Where(o => o.RequiresNucleus || o.InternalName == "nucleus");
        foreach (var organelle in disabled)
        {
            AssertThat(organelle.AutoEvoCanPlace).IsFalse();
            AssertThat(progress.CanDevelop(organelle, source, game)).IsFalse();
            AssertThat(progress.UnlockOrganelle(organelle, game)).IsFalse();
        }

        progress.UnlockAll = true;
        AssertThat(disabled.Any(o => progress.CanDevelop(o, source, game))).IsFalse();
        AssertThat(progress.CanDevelop(parameters.GetOrganelleType("chromatophore"), source, game)).IsTrue();
        progress.UnlockAll = false;
        game.EnterFreeBuild();
        AssertThat(disabled.Any(o => progress.CanDevelop(o, source, game))).IsFalse();

        var donor = new MicrobeSpecies(1, "Test", "Donor");
        donor.Organelles.Add(new OrganelleTemplate(parameters.GetOrganelleType("chromatophore"), default, 0));
        var options = new List<(OrganelleDefinition, int)>();
        MicrobeInternalCalculations.CalculatePossibleEndosymbiontsFromSpecies(donor, options, false);
        AssertThat(options).IsEmpty();
    }

    [TestCase("rhodopsin")]
    [TestCase("hydrogenase")]
    [TestCase("chromatophore")]
    [TestCase("flagellum")]
    public void DevelopIsOfferedOnlyForEligibleMissingSystems(string name)
    {
        var definition = SimulationParameters.Instance.GetOrganelleType(name);
        var button = new Button();
        var selection = new MicrobePartSelection { Undiscovered = true, MPCost = definition.MPCost };
        try
        {
            Update();
            AssertThat(button.Visible).IsFalse();
            selection.Undiscovered = false;
            selection.DiscoveryOffered = true;
            Update();
            AssertThat(button.Text.Contains(Localization.Translate("DISCOVERY_DEVELOP_NOW"))).IsTrue();
            AssertThat(button.Visible).IsTrue();
            var cost = Localization.Translate("MP_COST").FormatSafe(selection.MPCost);
            AssertThat(button.Text.Contains(cost)).IsTrue();
            selection.Locked = true;
            Update();
            AssertThat(button.Disabled).IsTrue();
            selection.Locked = false;
            Update(active: true);
            AssertThat(button.Visible).IsFalse();
            Update(active: true, unlimited: true);
            AssertThat(button.Visible).IsFalse();
            Update(unlimited: true);
            AssertThat(button.Visible).IsTrue();
            AssertThat(button.Disabled).IsFalse();
            AssertThat(button.Text.Contains(cost)).IsFalse();
        }
        finally
        {
            button.Free();
            selection.Free();
        }

        void Update(bool active = false, bool unlimited = false)
        {
            BacterialSystemsPanel.UpdateAcquisition(button, definition, selection, active, unlimited, false);
        }
    }

    [TestCase]
    public void PlacedPartsUseDevelopOnlyForTheFirstCopy()
    {
        var selection = GD.Load<PackedScene>("res://src/microbe_stage/editor/MicrobePartSelection.tscn")
            .Instantiate<MicrobePartSelection>();
        try
        {
            ((SceneTree)Engine.GetMainLoop()).Root.AddChild(selection);
            var icon = selection.GetNode<Button>("VBoxContainer/Button");
            int presses = 0;
            selection.UpdateDevelopment(true, () => ++presses);
            var develop = selection.GetNode<Button>("VBoxContainer/Develop");
            AssertThat(icon.Disabled).IsTrue();
            AssertThat(develop.Disabled).IsFalse();
            AssertThat(presses).IsEqual(0);
            develop.EmitSignal(BaseButton.SignalName.Pressed);
            AssertThat(presses).IsEqual(1);

            selection.UpdateDevelopment(false, () => ++presses);
            AssertThat(icon.Disabled).IsFalse();
            AssertThat(develop.Visible).IsFalse();
        }
        finally
        {
            selection.Free();
        }
    }

    [TestCase]
    public void UndoAndRedoKeepTheChosenVisualOriginWithoutUnlockingTheSystem()
    {
        using var fixture = new MicrobeEditorTestFixture(false);
        var world = fixture.Game.GameWorld;
        var donor = world.NewMicrobeSpecies("Test", "donor");
        donor.ApplyMutation(world.PlayerSpecies);
        var system = fixture.Template("chromatophore", 0);
        AssertThat(BacterialSystemLayout.FindSpace(donor.Organelles, system)).IsTrue();
        system.VisualOrigin = 356;
        donor.Organelles.Add(system);
        donor.OnEdited();
        fixture.Patch.AddSpecies(donor, 1);

        fixture.Seed(fixture.Template("cytoplasm", 0));
        fixture.Perform(fixture.PlayerPlacement("chromatophore", 1));
        AssertThat(fixture.At(1).VisualOrigin).IsEqual(system.VisualOrigin);
        fixture.Undo();
        fixture.Patch.RemoveSpecies(donor);
        fixture.Redo();
        AssertThat(fixture.At(1).VisualOrigin).IsEqual(system.VisualOrigin);
        AssertThat(world.UnlockProgress.PlayerKnows(system.Definition)).IsFalse();
    }

    [TestCase]
    public void BacterialSystemsRetainTheirAnchorAndRejectTheNucleus()
    {
        using var fixture = new MicrobeEditorTestFixture(false);
        var ancestor = fixture.Template("cytoplasm", 0);
        fixture.Seed(ancestor);
        fixture.Invoke("UpdateBacterialGeometry");
        AssertThat(BacterialSystemLayout.CanRemove(fixture.Layout, ancestor)).IsFalse();
        foreach (var name in new[] { "flagellum", "pilus", "chromatophore", "chromatophore" })
        {
            var addition = fixture.Template(name, 0);
            int previous = fixture.Layout.Count;
            AssertThat(BacterialSystemLayout.FindSpace(fixture.Layout, addition)).IsTrue();
            AssertThat(fixture.Layout.Count).IsEqual(previous);
            fixture.Perform(fixture.PlayerPlacement(name, addition.Position.Q, addition.Position.R));
            AssertThat(fixture.Layout.Count).IsEqual(previous + 1);
            AssertThat(fixture.Layout.GetIslandHexes([], [], [], new Queue<Hex>())).IsEqual(0);
        }

        AssertThat(fixture.At(0).Definition.InternalName).IsEqual("cytoplasm");
        var flagella = fixture.Layout.Single(o => o.Definition.HasMovementComponent);
        AssertThat(BacterialSystemLayout.FindSpace(fixture.Layout, fixture.Template("flagellum", 0))).IsFalse();
        AssertThat(fixture.Invoke("CreateAddOrganelleAction", fixture.Template("flagellum", 3))).IsNull();
        AssertThat(MicrobeInternalCalculations.GetOrganelleDirection(flagella)).IsEqual(Vector3.Forward);
        AssertThat(fixture.At(0, -1).Definition.InternalName).IsEqual("pilus");
        AssertThat(fixture.Invoke("CreateAddOrganelleAction", fixture.Template("nucleus", 2))).IsNull();
        fixture.Undo();
        AssertThat(fixture.Layout.Count).IsEqual(4);
        fixture.Redo();
        AssertThat(fixture.Layout.Count).IsEqual(5);
        var copies = fixture.Layout.Where(o => o.Definition.InternalName == "chromatophore").ToArray();
        AssertThat(copies[0].VisualOrigin).IsNotEqual(0U);
        AssertThat(copies[1].VisualOrigin).IsEqual(copies[0].VisualOrigin);
    }

    [TestCase]
    public void RemovingInternalSystemPreservesAnchorUntilNucleusPlacement()
    {
        using var fixture = new MicrobeEditorTestFixture(false);
        var left = fixture.Template("cytoplasm", -1);
        var bridge = fixture.Template("rusticyanin", 0);
        var right = fixture.Template("pilus", 1, rotation: 3);
        fixture.Seed(left, bridge, right);
        AssertThat(BacterialSystemLayout.CanRemove(fixture.Layout, left)).IsFalse();
        AssertThat(BacterialSystemLayout.CanRemove(fixture.Layout, bridge)).IsTrue();
        fixture.Perform(new CombinedEditorAction(fixture.Removal(0)));
        fixture.AssertLayout(left, right);
        fixture.Undo();
        fixture.AssertLayout(left, bridge, fixture.Template("pilus", 1, rotation: 3));
        fixture.Redo();
        AssertThat(fixture.Layout.GetIslandHexes([], [], [], new Queue<Hex>())).IsGreater(0);
        var nucleus = fixture.Template("nucleus", 0);
        AssertThat(BacterialSystemLayout.FindSpace(fixture.Layout, nucleus)).IsTrue();
        foreach (var (system, position) in BacterialSystemLayout.NucleusMoves(fixture.Layout, nucleus))
            system.Position = position;

        fixture.Layout.Add(nucleus);
        AssertThat(fixture.Layout.GetIslandHexes([], [], [], new Queue<Hex>())).IsEqual(0);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void PlacementRemovalAndRepeatedHistoryTraversalPreserveEveryIntermediateLayout(
        bool cloneLayoutBetweenActions)
    {
        using var fixture = new MicrobeEditorTestFixture(cloneLayoutBetweenActions,
            cloneLayoutBetweenActions);
        fixture.Perform(fixture.Placement("cytoplasm", 0));
        fixture.Perform(fixture.Movement(0, 3, 2));
        fixture.Perform(fixture.Movement(3, 6, 4));
        fixture.Perform(fixture.Removal(6));

        for (int cycle = 0; cycle < 3; ++cycle)
        {
            fixture.AssertLayout();
            fixture.Undo();
            fixture.AssertLayout(fixture.Template("cytoplasm", 6, rotation: 4));
            fixture.Undo();
            fixture.AssertLayout(fixture.Template("cytoplasm", 3, rotation: 2));
            fixture.Undo();
            fixture.AssertLayout(fixture.Template("cytoplasm", 0));
            fixture.Undo();
            fixture.AssertLayout();
            AssertThat(fixture.History.Undo()).IsFalse();
            fixture.Redo();
            fixture.AssertLayout(fixture.Template("cytoplasm", 0));
            fixture.Redo();
            fixture.AssertLayout(fixture.Template("cytoplasm", 3, rotation: 2));
            fixture.Redo();
            fixture.AssertLayout(fixture.Template("cytoplasm", 6, rotation: 4));
            fixture.Redo();
            fixture.AssertLayout();
            AssertThat(fixture.History.Redo()).IsFalse();
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void RotationWithoutTranslationCanBeUndoneAndRedone(bool cloneLayoutBetweenActions)
    {
        using var fixture = new MicrobeEditorTestFixture(cloneLayoutBetweenActions,
            cloneLayoutBetweenActions);
        fixture.Seed(fixture.Template("mitochondrion", 0));
        fixture.Perform(fixture.Movement(0, 0, 2));
        fixture.Perform(fixture.Movement(0, 0, 5));
        fixture.AssertLayout(fixture.Template("mitochondrion", 0, rotation: 5));
        fixture.Undo();
        fixture.AssertLayout(fixture.Template("mitochondrion", 0, rotation: 2));
        fixture.Undo();
        fixture.AssertLayout(fixture.Template("mitochondrion", 0));
        fixture.Redo(2);
        fixture.AssertLayout(fixture.Template("mitochondrion", 0, rotation: 5));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void MoveBackToPlacementOriginThenRemoveRestoresTheRecordedRotation(bool cloneLayoutBetweenActions)
    {
        using var fixture = new MicrobeEditorTestFixture(cloneLayoutBetweenActions,
            cloneLayoutBetweenActions);
        fixture.Perform(fixture.Placement("cytoplasm", 0, rotation: 1));
        fixture.Perform(fixture.Movement(0, 3, 2));
        fixture.Perform(fixture.Movement(3, 0, 4));
        fixture.Perform(fixture.Removal(0));
        fixture.Undo(3);
        fixture.AssertLayout(fixture.Template("cytoplasm", 0, rotation: 1));
        fixture.Undo();
        fixture.AssertLayout();
        fixture.Redo(4);
        fixture.AssertLayout();
    }

    [TestCase(false)]
    [TestCase(true)]
    public void MovingOntoCytoplasmDoesNotMakePlacementUndoRemoveTheRestoredCytoplasm(bool cloneLayoutBetweenActions)
    {
        using var fixture = new MicrobeEditorTestFixture(cloneLayoutBetweenActions,
            cloneLayoutBetweenActions);
        fixture.Seed(fixture.Template("cytoplasm", 3, rotation: 2));
        fixture.Perform(fixture.Placement("cytoplasm", 0));
        fixture.Perform(fixture.Removal(3), fixture.Movement(0, 3, 2));
        fixture.Undo();
        fixture.AssertLayout(fixture.Template("cytoplasm", 0), fixture.Template("cytoplasm", 3, rotation: 2));
        fixture.Undo();
        fixture.AssertLayout(fixture.Template("cytoplasm", 3, rotation: 2));
        fixture.Redo(2);
        fixture.AssertLayout(fixture.Template("cytoplasm", 3, rotation: 2));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void RemovingThenReplacingWithDifferentDefinitionAtSameOriginRestoresTheRightOrganelle(
        bool cloneLayoutBetweenActions)
    {
        using var fixture = new MicrobeEditorTestFixture(cloneLayoutBetweenActions,
            cloneLayoutBetweenActions);
        fixture.Seed(fixture.Template("mitochondrion", 0, rotation: 2));
        fixture.Perform(fixture.Removal(0));
        fixture.Perform(fixture.Placement("cytoplasm", 0, rotation: 4));
        fixture.Perform(fixture.Movement(0, 3, 1));
        fixture.Undo(2);
        fixture.AssertLayout();
        fixture.Undo();
        fixture.AssertLayout(fixture.Template("mitochondrion", 0, rotation: 2));
        fixture.Redo();
        fixture.AssertLayout();
        fixture.Redo(2);
        fixture.AssertLayout(fixture.Template("cytoplasm", 3, rotation: 1));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void MultiHexPlacementRestoresAllReplacedCytoplasmOnUndo(bool cloneLayoutBetweenActions)
    {
        using var fixture = new MicrobeEditorTestFixture(cloneLayoutBetweenActions,
            cloneLayoutBetweenActions);
        var replacement = fixture.Template("mitochondrion", 0, rotation: 2);
        var cytoplasm = replacement.RotatedHexes.Select(hex =>
            fixture.Template("cytoplasm", hex.Q, hex.R)).ToArray();
        fixture.Seed(cytoplasm);
        fixture.Perform(fixture.Placement("mitochondrion", 0, rotation: 2));
        fixture.AssertLayout(replacement);
        fixture.Perform(fixture.Movement(0, 5, 4));
        fixture.Undo(2);
        fixture.AssertLayout(cytoplasm);
        fixture.Redo();
        fixture.AssertLayout(replacement);
        fixture.Redo();
        fixture.AssertLayout(fixture.Template("mitochondrion", 5, rotation: 4));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void NestedCombinedPlacementsAndMovesUndoAsSingleSteps(bool cloneLayoutBetweenActions)
    {
        using var fixture = new MicrobeEditorTestFixture(cloneLayoutBetweenActions,
            cloneLayoutBetweenActions);
        fixture.Perform(new CombinedEditorAction(fixture.Placement("cytoplasm", -3),
            fixture.Placement("cytoplasm", 3)), fixture.Placement("cytoplasm", 0, 3));
        fixture.Perform(fixture.Movement(-3, -6, 1), fixture.Movement(3, 6, 2),
            fixture.Movement(0, 0, 3, 3, 6));
        fixture.Undo();
        fixture.AssertLayout(fixture.Template("cytoplasm", -3), fixture.Template("cytoplasm", 3),
            fixture.Template("cytoplasm", 0, 3));
        fixture.Undo();
        fixture.AssertLayout();
        fixture.Redo(2);
        fixture.AssertLayout(fixture.Template("cytoplasm", -6, rotation: 1),
            fixture.Template("cytoplasm", 6, rotation: 2), fixture.Template("cytoplasm", 0, 6, 3));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void CombinedRemovalAndReplacementAtSameLocationRespectsReverseUndoOrder(bool cloneLayoutBetweenActions)
    {
        using var fixture = new MicrobeEditorTestFixture(cloneLayoutBetweenActions,
            cloneLayoutBetweenActions);
        fixture.Seed(fixture.Template("mitochondrion", 0, rotation: 3));
        fixture.Perform(fixture.Removal(0), fixture.Placement("cytoplasm", 0, rotation: 2));
        fixture.AssertLayout(fixture.Template("cytoplasm", 0, rotation: 2));
        fixture.Undo();
        fixture.AssertLayout(fixture.Template("mitochondrion", 0, rotation: 3));
        fixture.Redo();
        fixture.AssertLayout(fixture.Template("cytoplasm", 0, rotation: 2));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void EditingAfterUndoDiscardsOnlyTheRedoBranch(bool cloneLayoutBetweenActions)
    {
        using var fixture = new MicrobeEditorTestFixture(cloneLayoutBetweenActions,
            cloneLayoutBetweenActions);
        fixture.Perform(fixture.Placement("cytoplasm", 0));
        fixture.Perform(fixture.Movement(0, 3, 2));
        fixture.Perform(fixture.Removal(3));
        fixture.Undo(2);
        fixture.Perform(fixture.Movement(0, -3, 4));
        AssertThat(fixture.History.CanRedo()).IsFalse();
        fixture.AssertLayout(fixture.Template("cytoplasm", -3, rotation: 4));
        fixture.Undo(2);
        fixture.AssertLayout();
        fixture.Redo(2);
        fixture.AssertLayout(fixture.Template("cytoplasm", -3, rotation: 4));
        AssertThat(fixture.History.Redo()).IsFalse();
    }

    [TestCase(false)]
    [TestCase(true)]
    public void RemovingMovedPreexistingOrganelleCanBeRedoneAfterUndoingAndRedoingTheMove(
        bool cloneLayoutBetweenActions)
    {
        using var fixture = new MicrobeEditorTestFixture(cloneLayoutBetweenActions,
            cloneLayoutBetweenActions);
        fixture.Seed(fixture.Template("cytoplasm", 0));
        fixture.Perform(fixture.Movement(0, 3, 2));
        fixture.Perform(fixture.Removal(3));
        fixture.Undo(2);
        fixture.AssertLayout(fixture.Template("cytoplasm", 0));
        fixture.Redo();
        fixture.AssertLayout(fixture.Template("cytoplasm", 3, rotation: 2));
        fixture.Redo();
        fixture.AssertLayout();
    }

    [TestCase]
    public void PlacedAndMovedOrganelleCanBeUndoneAfterReopeningCellType()
    {
        using var fixture = new MicrobeEditorTestFixture();
        fixture.Perform(fixture.Placement("cytoplasm", 0));
        fixture.Perform(fixture.Movement(0, 3, 2));
        fixture.ReopenCellType();
        fixture.Undo();
        fixture.AssertLayout(fixture.Template("cytoplasm", 0));
        fixture.Undo();
        fixture.AssertLayout();
        fixture.Redo(2);
        fixture.AssertLayout(fixture.Template("cytoplasm", 3, rotation: 2));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void NewCellBetweenMovesSupportsUndoAndRedoAcrossTheReset(bool cloneLayoutBetweenActions)
    {
        using var fixture = new MicrobeEditorTestFixture(reopenBetweenActions: cloneLayoutBetweenActions);
        fixture.Seed(fixture.Template("cytoplasm", -3));
        fixture.Perform(fixture.Placement("cytoplasm", 0));
        fixture.Perform(fixture.Movement(0, 3, 2));
        fixture.Perform(fixture.NewCell());
        fixture.AssertLayout(fixture.Template("cytoplasm", 0));
        fixture.Perform(fixture.Placement("cytoplasm", 6));
        fixture.Perform(fixture.Movement(6, 9, 4));
        fixture.Undo(2);
        fixture.AssertLayout(fixture.Template("cytoplasm", 0));
        fixture.Undo();
        fixture.AssertLayout(fixture.Template("cytoplasm", -3), fixture.Template("cytoplasm", 3, rotation: 2));
        fixture.Undo(2);
        fixture.AssertLayout(fixture.Template("cytoplasm", -3));
        fixture.Redo(5);
        fixture.AssertLayout(fixture.Template("cytoplasm", 0), fixture.Template("cytoplasm", 9, rotation: 4));
    }

    /// <summary>
    ///   Regression test for https://github.com/Revolutionary-Games/Thrive/issues/4781 where redoing a second
    ///   placement replacing the starting cytoplasm after a new cell action failed to find the cytoplasm to remove
    /// </summary>
    [TestCase(false)]
    [TestCase(true)]
    public void RedoingCytoplasmReplacementAfterNewCellFindsTheRecreatedCytoplasm(bool multicellular)
    {
        using var fixture = new MicrobeEditorTestFixture(multicellular);
        fixture.Seed(fixture.Template("cytoplasm", 0));
        fixture.Perform(fixture.PlayerPlacement("metabolosome", 0));
        fixture.AssertLayout(fixture.Template("metabolosome", 0));
        fixture.Perform(fixture.NewCell());
        fixture.AssertLayout(fixture.Template("cytoplasm", 0));
        fixture.Perform(fixture.PlayerPlacement("metabolosome", 0));
        fixture.AssertLayout(fixture.Template("metabolosome", 0));

        for (int cycle = 0; cycle < 2; ++cycle)
        {
            fixture.Undo();
            fixture.AssertLayout(fixture.Template("cytoplasm", 0));
            fixture.Undo();
            fixture.AssertLayout(fixture.Template("metabolosome", 0));
            fixture.Undo();
            fixture.AssertLayout(fixture.Template("cytoplasm", 0));
            AssertThat(fixture.History.CanUndo()).IsFalse();

            fixture.Redo();
            fixture.AssertLayout(fixture.Template("metabolosome", 0));
            fixture.Redo();
            fixture.AssertLayout(fixture.Template("cytoplasm", 0));
            fixture.Redo();
            fixture.AssertLayout(fixture.Template("metabolosome", 0));
            AssertThat(fixture.History.CanRedo()).IsFalse();
        }
    }

    [TestCase]
    public void UndoAndRedoAcrossCellTypesKeepTheirLayoutsAndActionContextsSeparate()
    {
        using var fixture = new MicrobeEditorTestFixture();
        fixture.Perform(fixture.Placement("cytoplasm", 0));
        fixture.Perform(fixture.Movement(0, 3, 2));
        fixture.SelectCellType("Second");
        fixture.Perform(fixture.Placement("mitochondrion", 0));
        fixture.Perform(fixture.Movement(0, 3, 4));
        fixture.SelectCellType("First");

        fixture.Undo();
        AssertThat(fixture.SelectedCellTypeName).IsEqual("Second");
        fixture.AssertLayout(fixture.Template("mitochondrion", 0));
        fixture.Undo();
        fixture.AssertLayout();
        fixture.Undo();
        AssertThat(fixture.SelectedCellTypeName).IsEqual("First");
        fixture.AssertLayout(fixture.Template("cytoplasm", 0));
        fixture.Undo();
        fixture.AssertLayout();
        fixture.Redo(4);
        AssertThat(fixture.SelectedCellTypeName).IsEqual("Second");
        fixture.AssertLayout(fixture.Template("mitochondrion", 3, rotation: 4));
        fixture.SelectCellType("First");
        fixture.AssertLayout(fixture.Template("cytoplasm", 3, rotation: 2));
    }

    [TestCase]
    public void NewActionInAnotherCellTypeAfterUndoDoesNotRedoDiscardedEdits()
    {
        using var fixture = new MicrobeEditorTestFixture();
        fixture.Perform(fixture.Placement("cytoplasm", 0));
        fixture.Perform(fixture.Movement(0, 3, 2));
        fixture.SelectCellType("Second");
        fixture.Perform(fixture.Placement("mitochondrion", 0));
        fixture.Undo(2);
        fixture.SelectCellType("Second");
        fixture.Perform(fixture.Placement("cytoplasm", -3));

        AssertThat(fixture.History.CanRedo()).IsFalse();
        fixture.Undo(2);
        fixture.AssertLayout();
        fixture.Redo(2);
        fixture.AssertLayout(fixture.Template("cytoplasm", -3));
        fixture.SelectCellType("First");
        fixture.AssertLayout(fixture.Template("cytoplasm", 0));
    }

    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public void OrganelleRemovalRecoversCloneAtRecordedLocation(bool redoRemoval, bool stalePositionOccupied)
    {
        using var fixture = new MicrobeEditorTestFixture();
        var originalLocation = new Hex(0, 0);
        var original = fixture.Template("cytoplasm", 0);
        EditorCombinableActionData data = redoRemoval ?
            new OrganelleRemoveActionData(original) :
            new OrganellePlacementActionData(original, originalLocation, 0);

        // The action retains the old instance after a move, clone, and undo of the move.
        original.Position = new Hex(2, 0);
        original.Orientation = 1;
        fixture.Seed(fixture.Template("cytoplasm", 0));
        if (stalePositionOccupied)
            fixture.Seed(fixture.Template("cytoplasm", 2, rotation: 1));

        fixture.Invoke(redoRemoval ? "DoOrganelleRemoveAction" : "UndoOrganellePlaceAction", data);
        fixture.AssertLayout(stalePositionOccupied ? [fixture.Template("cytoplasm", 2, rotation: 1)] : []);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void OrganelleInsertionRestoresRecordedTransform(bool undoRemoval)
    {
        using var fixture = new MicrobeEditorTestFixture();
        var organelle = fixture.Template("cytoplasm", 0);
        EditorCombinableActionData data = undoRemoval ?
            new OrganelleRemoveActionData(organelle) :
            new OrganellePlacementActionData(organelle, new Hex(0, 0), 0);
        organelle.Position = new Hex(2, 0);
        organelle.Orientation = 1;

        fixture.Invoke(undoRemoval ? "UndoOrganelleRemoveAction" : "DoOrganellePlaceAction", data);
        fixture.AssertLayout(fixture.Template("cytoplasm", 0));
    }

    [TestCase]
    public void EditorAction_HistoryResetKeepsActionsAfterResetWhenPreviousActionIsCombined()
    {
        using var fixture = new MicrobeEditorTestFixture();
        fixture.Perform(fixture.Placement("cytoplasm", 0), fixture.Placement("cytoplasm", 3),
            fixture.Placement("cytoplasm", 6));
        var oldOrganelles = fixture.Layout.ToArray();
        fixture.Perform(fixture.NewCell());
        fixture.Perform(fixture.Placement("cytoplasm", 9));
        var newOrganelle = fixture.At(9);

        foreach (var organelle in oldOrganelles)
            AssertThat(fixture.History.HexPlacedThisSession<OrganelleTemplate, CellType>(organelle)).IsFalse();
        AssertThat(fixture.History.HexPlacedThisSession<OrganelleTemplate, CellType>(newOrganelle)).IsTrue();

        fixture.Undo(2);
        fixture.AssertLayout(oldOrganelles);
        foreach (var organelle in oldOrganelles)
            AssertThat(fixture.History.HexPlacedThisSession<OrganelleTemplate, CellType>(organelle)).IsTrue();
        AssertThat(fixture.History.HexPlacedThisSession<OrganelleTemplate, CellType>(newOrganelle)).IsFalse();
    }

    private sealed class UnlockData : IPlayerDataSource
    {
        public EnergyBalanceInfoSimple? EnergyBalance => null;
        public float Speed => 20;
    }
}
