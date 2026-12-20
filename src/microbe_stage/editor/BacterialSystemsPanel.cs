using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using UnlockConstraints;

/// <summary>
///   Expression editor for bacterial machinery. Copy selection allows different upgrades on each instance.
///   Keep the controls alive between edits so that focus, scroll position and tooltip bindings survive.
/// </summary>
public partial class BacterialSystemsPanel : VBoxContainer
{
    private readonly List<SystemRow> rows = new();
    private readonly List<Label> loads = new();
    private readonly List<ProgressBar> bars = new();

#pragma warning disable CA2213 // Children are owned and freed by the panel.
    private readonly ProteinEditor proteinEditor = new();
    private readonly BiochemistryEditor chemistry = new();
    private readonly Label heading = new();
    private readonly Label help = new();
    private UndiscoveredOrganellesButton undiscovered = null!;
    private UndiscoveredOrganellesTooltip requirements = null!;
#pragma warning restore CA2213

    private IReadOnlyList<OrganelleTemplate>? currentSystems;
    private MorphologySettings shape;
    private MicrobeSpecies? ancestor;
    private IBiomeConditions? environment;
    private bool freebuild;
    private Func<OrganelleTemplate, float> expressionLimit = null!;

    public override void _ExitTree()
    {
        if (IsInstanceValid(requirements))
            ToolTipManager.Instance.ClearToolTips("lockedBacterialSystems");
    }

    public void Initialize(Dictionary<OrganelleDefinition, MicrobePartSelection> selections,
        Action<OrganelleDefinition> add, Action<OrganelleTemplate> remove, Action<OrganelleTemplate> modify,
        Action<OrganelleTemplate, float, bool> change, Func<OrganelleTemplate, float> limit,
        Action<OrganelleTemplate, ProteinAdaptation> changeProtein, Action<OrganelleTemplate> inspect,
        Action<OrganelleDefinition> develop,
        Control morphologyPanel,
        Action endosymbiosis, PackedScene lockedButton, PackedScene lockedTooltip)
    {
        expressionLimit = limit;
        Name = "BacterialSystems";
        AddThemeConstantOverride("separation", 6);
        heading.AddThemeFontSizeOverride("font_size", 19);
        AddChild(heading);

        AddMeter("CYTOPLASM");
        AddMeter("MEMBRANE");
        AddMeter(Localization.Translate("BACTERIAL_SYSTEM_PROTEINS"));
        var tabs = new HBoxContainer();
        AddChild(tabs);
        var group = new ButtonGroup();
        var machinery = new Button
        {
            Name = "Machinery",
            Text = Localization.Translate("BACTERIAL_MACHINERY"),
            ButtonGroup = group,
            ToggleMode = true,
            ButtonPressed = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        var allocation = new Button
        {
            Name = "Allocation",
            Text = Localization.Translate("BACTERIAL_ALLOCATION"),
            ButtonGroup = group,
            ToggleMode = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        tabs.AddChild(machinery);
        tabs.AddChild(allocation);
        machinery.AddThemeFontSizeOverride("font_size", 14);
        allocation.AddThemeFontSizeOverride("font_size", 14);
        var explore = new Button { Name = "Biochemistry", Text = Localization.Translate("BIOCHEMISTRY") };
        explore.AddThemeFontSizeOverride("font_size", 15);
        AddChild(explore);
        explore.Pressed += () => ShowDetail(chemistry, true);
        help.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        help.AddThemeFontSizeOverride("font_size", 13);
        AddChild(help);

        var scroll = new ScrollContainer
        {
            Name = "Scroll",
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        AddChild(scroll);
        var list = new VBoxContainer { Name = "List", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        scroll.AddChild(list);

        var budget = new ScrollContainer
        {
            Name = "Budget",
            Visible = false,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        AddChild(budget);
        var shares = new VBoxContainer { Name = "Shares", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        shares.AddThemeConstantOverride("separation", 6);
        budget.AddChild(shares);

        // These scene controls already have the morphology action bindings for undo and save compatibility.
        foreach (var name in new[] { "GrowthRow", "Growth", "TransportRow", "Transport", "MetabolismRow" })
            morphologyPanel.GetNode<Control>(name).Reparent(shares, false);

        allocation.Toggled += active =>
        {
            budget.Visible = active;
            scroll.Visible = !active;
            help.Visible = !active;
            explore.Visible = !active;
        };
        var explanation = new Label
        {
            Text = Localization.Translate("BACTERIAL_ALLOCATION_HELP"),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        explanation.AddThemeFontSizeOverride("font_size", 14);
        shares.AddChild(explanation);

        AddChild(proteinEditor);
        proteinEditor.Initialize(changeProtein, () => ShowProteinEditor(null), inspect);

        var innovations = SimulationParameters.Instance.GetAllOrganelles()
            .Where(d => d.Innovation != PhototrophicPathway.None).ToList();
        AddChild(chemistry);
        chemistry.Initialize(innovations, develop, () => ShowDetail(chemistry, false));

        // Keep the ordering stable when expression changes. The nucleus is the transition out of this editor.
        foreach (var definition in selections.Keys.OrderBy(d => d.EditorButtonGroup).Concat(innovations))
        {
            selections.TryGetValue(definition, out var selection);
            if (definition.RequiresNucleus ||
                definition.EditorButtonGroup == OrganelleDefinition.OrganelleGroup.Multicellular ||
                definition.EditorButtonGroup == OrganelleDefinition.OrganelleGroup.Macroscopic)
            {
                continue;
            }

            var row = new VBoxContainer { Name = definition.InternalName };
            list.AddChild(row);
            row.AddChild(new HSeparator());
            var line = new HBoxContainer { Name = "Controls" };
            row.AddChild(line);
            var icon = new TextureRect
            {
                Texture = definition.LoadedIcon,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                CustomMinimumSize = new Vector2(34, 34),
            };
            line.AddChild(icon);
            icon.RegisterToolTipForControl(definition.InternalName, "organelleSelection");

            var details = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            line.AddChild(details);
            var title = new Label
            {
                Text = definition.UntranslatedName,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
            };
            title.AddThemeFontSizeOverride("font_size", 15);
            details.AddChild(title);
            var price = new Label();
            price.AddThemeFontSizeOverride("font_size", 13);
            details.AddChild(price);

            var minus = StepButton("Remove", "-");
            line.AddChild(minus);
            var count = new Label
            {
                CustomMinimumSize = new Vector2(24, 0),
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            count.AddThemeFontSizeOverride("font_size", 14);
            line.AddChild(count);
            var plus = StepButton("Acquire", "+");
            line.AddChild(plus);
            var slider = new HSlider
            {
                Name = "Expression",
                MinValue = BacterialExpression.Minimum * 100,
                MaxValue = BacterialExpression.Maximum * 100,
                Step = 1,
                Scrollable = false,
                CustomMinimumSize = new Vector2(0, 22),
            };
            row.AddChild(slider);
            var ceiling = new Label { Modulate = new Color("a6c9d5") };
            ceiling.AddThemeFontSizeOverride("font_size", 13);
            row.AddChild(ceiling);
            var options = new HBoxContainer();
            row.AddChild(options);
            var copies = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, FitToLongestItem = false };
            options.AddChild(copies);
            var proteins = new Button { Name = "Evolve", Text = Localization.Translate("BACTERIAL_EVOLVE") };
            proteins.AddThemeFontSizeOverride("font_size", 14);
            options.AddChild(proteins);
            var upgrade = new Button { Text = "MODIFY" };
            options.AddChild(upgrade);

            var entry = new SystemRow(definition, selection, row, minus, plus, count, price, options, copies,
                slider, upgrade, ceiling, proteins);
            proteins.Pressed += () => ShowProteinEditor(entry.Selected);
            bool dragging = false;
            slider.DragStarted += () => dragging = true;
            slider.ValueChanged += value =>
            {
                float level = (float)value / 100;
                if (dragging)
                {
                    ShowLevel(entry, level);
                    UpdateBudget(entry.Selected, level);
                }

                change(entry.Selected, level, dragging);
            };
            slider.DragEnded += _ =>
            {
                dragging = false;
                change(entry.Selected, (float)slider.Value / 100, false);
                UpdateBudget();
            };
            copies.ItemSelected += _ => ShowSelected(entry);
            rows.Add(entry);
            plus.Pressed += () => add(definition);
            minus.Pressed += () => remove(entry.Selected);
            upgrade.Pressed += () => modify(entry.Selected);
        }

        undiscovered = lockedButton.Instantiate<UndiscoveredOrganellesButton>();
        undiscovered.Visible = false;
        list.AddChild(undiscovered);
        requirements = lockedTooltip.Instantiate<UndiscoveredOrganellesTooltip>();
        ToolTipManager.Instance.AddToolTip(requirements, "lockedBacterialSystems");
        undiscovered.RegisterToolTipForControl(requirements, true);

        var integrate = new Button { Text = "ENDOSYMBIOSIS_BUTTON" };
        integrate.Pressed += endosymbiosis;
        list.AddChild(integrate);
    }

    public void UpdateUnlocks(WorldAndPlayerDataSource source, bool lawk)
    {
        var text = new LocalizedStringBuilder();
        text.Append(new LocalizedString("ORGANELLES_WILL_BE_UNLOCKED_NEXT_GENERATION"));
        int count = 0;
        foreach (var row in rows)
        {
            var definition = row.Definition;
            if (row.Selection?.Undiscovered != true || (lawk && !definition.LAWK))
                continue;

            ++count;
            text.Append("\n\n");
            text.Append(new LocalizedString("UNLOCK_WITH_ANY_OF_FOLLOWING", definition.Name.Replace("\n", " ")));
            text.Append(" ");
            definition.GenerateUnlockRequirementsText(text, source);
        }

        undiscovered.Count = count;
        undiscovered.Visible = count > 0;
        requirements.UnlockText = text;
    }

    public void Refresh(IReadOnlyList<OrganelleTemplate> systems, MorphologySettings morphology,
        MicrobeSpecies parent, IBiomeConditions biome, bool unlimited, double costMultiplier)
    {
        chemistry.Refresh(systems, parent, biome, unlimited, costMultiplier);
        ancestor = parent;
        environment = biome;
        freebuild = unlimited;
        if (proteinEditor.System is { } target)
        {
            if (systems.Contains(target))
            {
                proteinEditor.Refresh(parent, biome, unlimited);
            }
            else
            {
                ShowProteinEditor(null);
            }
        }

        heading.Text = Localization.Translate("BACTERIAL_SYSTEMS");
        help.Text = Localization.Translate("BACTERIAL_SYSTEMS_HELP");
        currentSystems = systems;
        shape = morphology;
        UpdateBudget();

        foreach (var row in rows)
        {
            var selection = row.Selection;
            var definition = row.Definition;
            var items = row.Items;
            items.Clear();
            for (int i = 0; i < systems.Count; ++i)
            {
                if (ReferenceEquals(systems[i].Definition, definition))
                    items.Add(systems[i]);
            }

            bool available = selection != null && selection.Visible && !selection.Undiscovered;
            row.Container.Visible = available || items.Count > 0;
            bool active = items.Count > 0;
            row.Plus.Visible = !active;
            row.Plus.Disabled = !available || selection!.Locked;
            row.Minus.Visible = active && definition.InternalName != "cytoplasm";
            row.Minus.Disabled = systems.Count <= 1;
            row.Count.Visible = active;
            bool precursor = active && items[0].Upgrades?.Development == 1;
            row.Slider.Visible = active && !precursor;
            row.Ceiling.Visible = active && !precursor;
            row.Upgrade.Visible = !string.IsNullOrEmpty(definition.UpgradeGUI) ||
                definition.AvailableUpgrades.Count > 0;
            row.Copies.Visible = items.Count > 1;
            row.Proteins.Visible = !precursor && definition.RunnableProcesses.Count > 0;
            row.Options.Visible = active && (row.Upgrade.Visible || row.Copies.Visible || row.Proteins.Visible);
            if (!active)
            {
                if (selection != null)
                    row.Price.Text = Localization.Translate("MP_COST").FormatSafe(selection.MPCost);

                continue;
            }

            int previous = row.Copies.Selected;
            row.Copies.Clear();
            for (int i = 0; i < items.Count; ++i)
            {
                var marker = items[i].Upgrades == null ? string.Empty : " *";
                row.Copies.AddItem($"#{i + 1}{marker}");
            }

            row.Copies.Select(Math.Clamp(previous, 0, items.Count - 1));
            ShowSelected(row);
        }
    }

    public void PreviewAllocation(MorphologySettings requested)
    {
        if (currentSystems != null)
            ShowBudget(BacterialPhysiology.Calculate(currentSystems, requested));
    }

    private static Button StepButton(string name, string text)
    {
        return new Button
        {
            Name = name,
            Text = text,
            CustomMinimumSize = new Vector2(34, 34),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
    }

    private void ShowLevel(SystemRow row, float level)
    {
        row.Count.Text = Localization.Translate("BACTERIAL_OUTPUT").FormatSafe(
            ProteinEditor.Output(row.Selected, level, environment!));
        row.Count.Modulate = Colors.Aquamarine;
        row.Price.Text = Localization.Translate("BACTERIAL_INVESTMENT").FormatSafe(
            (level * BiochemicalHistory.Investment(row.Selected.Upgrades)).ToString("F2", CultureInfo.CurrentCulture));
    }

    private void ShowDetail(ScrollContainer detail, bool active)
    {
        // This view opens from Machinery only. Leave the separate allocation tab hidden on return.
        foreach (var child in GetChildren().OfType<Control>())
        {
            if (child != proteinEditor && child != chemistry && child.Name != "Budget")
                child.Visible = !active;
        }

        detail.Visible = active;
    }

    private void ShowProteinEditor(OrganelleTemplate? system)
    {
        ShowDetail(proteinEditor, system != null);
        proteinEditor.System = system;
        if (system != null)
        {
            proteinEditor.ScrollVertical = 0;
            proteinEditor.Refresh(ancestor!, environment!, freebuild);
        }
    }

    private void ShowSelected(SystemRow row)
    {
        var level = row.Selected.Upgrades?.Expression ?? 1;
        float limit = expressionLimit(row.Selected);

        // Changing a Range maximum can otherwise emit a new edit while switching legacy copies.
        row.Slider.SetValueNoSignal(row.Slider.MinValue);
        row.Slider.MaxValue = MathF.Round(limit * 100);
        row.Slider.SetValueNoSignal(level * 100);
        var caption = limit == BacterialExpression.Maximum ?
            Localization.Translate("BACTERIAL_MAXIMUM") : Localization.Translate("BACTERIAL_GENERATION_LIMIT");
        row.Ceiling.Text = caption.FormatSafe(limit.ToString("F2", CultureInfo.CurrentCulture));
        ShowLevel(row, level);
    }

    private void AddMeter(string title)
    {
        var line = new HBoxContainer();
        AddChild(line);
        var label = new Label { Text = title, CustomMinimumSize = new Vector2(100, 0) };
        label.AddThemeFontSizeOverride("font_size", 14);
        line.AddChild(label);
        var bar = new ProgressBar
        {
            ShowPercentage = false,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            CustomMinimumSize = new Vector2(40, 8),
            MaxValue = 1,
        };
        bar.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = new Color("192936") });
        bar.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = Colors.White });
        line.AddChild(bar);
        bars.Add(bar);
        var value = new Label
        {
            CustomMinimumSize = new Vector2(62, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        value.AddThemeFontSizeOverride("font_size", 14);
        line.AddChild(value);
        loads.Add(value);
    }

    private void UpdateBudget(OrganelleTemplate? preview = null, float level = 1)
    {
        if (currentSystems == null)
            return;

        ShowBudget(BacterialPhysiology.Calculate(currentSystems, shape, preview, level));
    }

    private void ShowBudget(BacterialPhysiology budget)
    {
        UpdateMeter(0, budget.CytoplasmLoad);
        UpdateMeter(1, budget.MembraneLoad);
        UpdateMeter(2, budget.ProteinLoad);
    }

    private void UpdateMeter(int index, float load)
    {
        var colour = load > 1 ? Colors.Orange : Colors.Aquamarine;
        loads[index].Text = $"{load:P0}";
        loads[index].Modulate = colour;
        bars[index].Value = load;
        bars[index].Modulate = colour;
    }

    private sealed record SystemRow(OrganelleDefinition Definition, MicrobePartSelection? Selection,
        VBoxContainer Container, Button Minus, Button Plus, Label Count, Label Price, HBoxContainer Options,
        OptionButton Copies, HSlider Slider, Button Upgrade, Label Ceiling, Button Proteins)
    {
        public List<OrganelleTemplate> Items { get; } = new();
        public OrganelleTemplate Selected => Items[Copies.Visible ? Copies.Selected : Items.Count - 1];
    }
}
