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
    private const int PanelGap = 12;

    private readonly List<SystemRow> rows = new();

#pragma warning disable CA2213 // Children are owned and freed by the panel.
    private readonly ProteinEditor proteinEditor = new();
    private readonly BiochemistryEditor chemistry = new();
    private readonly ScrollContainer scroll = new() { Name = "Scroll" };
    private readonly ScrollContainer catalogue = new() { Name = "Catalogue" };
    private readonly ScrollContainer budget = new() { Name = "Budget" };
    private readonly VBoxContainer organelles = new() { Name = "Organelles", UseParentMaterial = true };
    private readonly Button allocation = new();
    private readonly Button explore = new() { Text = "BIOCHEMISTRY" };
    private readonly Button addNew = new() { Name = "AddNew" };
    private readonly VBoxContainer precursors = new();
    private readonly Label help = new();
    private Control transport = null!;
    private Control organic = null!;
    private PanelContainer management = null!;
    private UndiscoveredOrganellesButton undiscovered = null!;
    private UndiscoveredOrganellesTooltip requirements = null!;
#pragma warning restore CA2213

    private IReadOnlyList<OrganelleTemplate>? currentSystems;
    private MorphologySettings shape;
    private MicrobeSpecies? ancestor;
    private IBiomeConditions? environment;
    private bool freebuild;
    private double scrollTarget;
    private double scrollPosition;
    private double scrollVelocity;
    private bool settingScroll;
    private Func<OrganelleTemplate, float> expressionLimit = null!;

#pragma warning disable CA2213 // Owned by the list
    public MembraneCard Membrane { get; } = new();
#pragma warning restore CA2213

    public CapacityRings Capacity { get; } = new();

    public bool HexMode { get; private set; }

    public override void _Process(double delta)
    {
        var rail = scroll.GetVScrollBar();
        scrollTarget = Math.Clamp(scrollTarget, 0, Math.Max(0, rail.MaxValue - rail.Page));

        // Exact critically damped motion keeps consecutive notches continuous at any frame rate.
        const double rate = 24;
        double distance = scrollPosition - scrollTarget;
        double decay = Math.Exp(-rate * delta);
        double travel = (scrollVelocity + rate * distance) * delta;
        scrollPosition = scrollTarget + (distance + travel) * decay;
        scrollVelocity = (scrollVelocity - rate * travel) * decay;
        if (Math.Abs(scrollPosition - scrollTarget) < 0.5 && Math.Abs(scrollVelocity) < 12)
        {
            scrollPosition = scrollTarget;
            SetProcess(false);
        }

        settingScroll = true;
        scroll.ScrollVertical = (int)Math.Round(scrollPosition);
        settingScroll = false;
    }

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
        Control morphologyPanel, Action openPalette,
        Action endosymbiosis, PackedScene lockedButton, PackedScene lockedTooltip)
    {
        expressionLimit = limit;
        Name = "BacterialSystems";
        var list = AddPage(scroll);

        // Mirror only the scroll container so the rail stays left in every language.
        scroll.LayoutDirection = LayoutDirectionEnum.Rtl;
        scroll.VerticalScrollMode = ScrollContainer.ScrollMode.Reserve;
        scroll.FollowFocus = true;
        SetProcess(false);
        scroll.GuiInput += OnStackInput;
        scroll.VisibilityChanged += () => SetProcess(false);
        scroll.GetVScrollBar().ValueChanged += _ =>
        {
            // Native scrolling (thumb drag, keyboard focus or touch) takes over immediately.
            if (!settingScroll)
                SetProcess(false);
        };
        list.LayoutDirection = LayoutDirectionEnum.ApplicationLocale;
        list.UseParentMaterial = true;
        list.AddThemeConstantOverride("separation", PanelGap);
        organelles.AddThemeConstantOverride("separation", PanelGap);
        organelles.Hide();
        AddPanel(list, "MembranePanel", Membrane);
        list.AddChild(organelles);
        var choices = AddPage(catalogue);
        choices.AddChild(precursors);
        var shares = AddPage(budget);
        transport = morphologyPanel.GetNode<Control>("TransportRow");
        organic = morphologyPanel.GetNode<Control>("OrganicRow");
        help.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        help.AddThemeFontSizeOverride("font_size", 13);
        shares.AddChild(help);
        allocation.Pressed += () => ShowPage(budget);
        explore.Pressed += () => ShowPage(chemistry);
        addNew.Pressed += () =>
        {
            if (HexMode)
            {
                openPalette();
            }
            else
            {
                ShowPage(catalogue);
            }
        };

        // These scene controls already have the morphology action bindings for undo and save compatibility.
        foreach (var name in new[] { "GrowthRow", "Growth", "TransportRow", "Transport", "MetabolismRow" })
            morphologyPanel.GetNode<Control>(name).Reparent(shares, false);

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
        chemistry.Initialize(innovations, develop, () => ShowPage(scroll));
        var pathways = new Button { Text = "BIOCHEMISTRY" };
        pathways.Pressed += () => ShowPage(chemistry);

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

            var row = new VBoxContainer { Name = "Contents" };
            var panel = AddPanel(list, definition.InternalName, row);
            var line = new HBoxContainer { Name = "Controls" };
            row.AddChild(line);
            var details = new VBoxContainer { Name = "Details" };
            var header = MembraneCard.Header(definition.UntranslatedName, definition.LoadedIcon);
            line.AddChild(header);
            header.RegisterToolTipForControl(definition.InternalName, "organelleSelection");
            header.MouseEntered += () => ToolTipManager.Instance.ReserveLeftForHover(scroll.GetGlobalRect().End.X + 8,
                0.85);
            var minus = StepButton("Remove", "×");
            minus.AddThemeColorOverride("font_color", new Color("ff8c82"));
            minus.TooltipText = Localization.Translate("DELETE_ORGANELLE");
            line.AddChild(minus);
            MembraneCard.AddDetails(row, header, details);
            var readings = new HBoxContainer();
            details.AddChild(readings);
            var price = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            price.AddThemeFontSizeOverride("font_size", 13);
            readings.AddChild(price);
            var count = new Label();
            count.AddThemeFontSizeOverride("font_size", 14);
            readings.AddChild(count);

            var plus = new Button
            {
                Name = definition.InternalName,
                Icon = definition.LoadedIcon,
                ExpandIcon = true,
                Alignment = HorizontalAlignment.Left,
                CustomMinimumSize = new Vector2(0, 44),
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
            };
            plus.AddThemeConstantOverride("icon_max_width", 29);
            plus.AddThemeFontSizeOverride("font_size", 14);
            if (definition.Innovation != PhototrophicPathway.None)
            {
                precursors.AddChild(plus);
                plus.Pressed += () => develop(definition);
                var advance = new Button { Name = "Develop" };
                advance.Pressed += () => ShowPage(chemistry);
                details.AddChild(advance);
            }
            else
            {
                choices.AddChild(plus);
                plus.Pressed += () => add(definition);
                plus.RegisterToolTipForControl(definition.InternalName, "organelleSelection");
            }

            var slider = new HSlider
            {
                Name = "Expression",
                MinValue = BacterialExpression.Minimum * 100,
                MaxValue = BacterialExpression.Maximum * 100,
                Step = 1,
                Scrollable = false,
                CustomMinimumSize = new Vector2(0, 22),
            };
            details.AddChild(slider);
            var ceiling = new Label { Modulate = new Color("a6c9d5") };
            ceiling.AddThemeFontSizeOverride("font_size", 13);
            details.AddChild(ceiling);
            var options = new HBoxContainer();
            details.AddChild(options);
            var copies = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, FitToLongestItem = false };
            options.AddChild(copies);
            var proteins = new Button { Name = "Evolve", Text = Localization.Translate("BACTERIAL_EVOLVE") };
            proteins.AddThemeFontSizeOverride("font_size", 14);
            options.AddChild(proteins);
            var upgrade = new Button { Text = "MODIFY" };
            options.AddChild(upgrade);

            var entry = new SystemRow(definition, selection, panel, minus, plus, count, price, options, copies,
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
            minus.Pressed += () => remove(entry.Selected);
            upgrade.Pressed += () => modify(entry.Selected);
        }

        choices.AddChild(pathways);
        undiscovered = lockedButton.Instantiate<UndiscoveredOrganellesButton>();
        undiscovered.Visible = false;
        choices.AddChild(undiscovered);
        requirements = lockedTooltip.Instantiate<UndiscoveredOrganellesTooltip>();
        ToolTipManager.Instance.AddToolTip(requirements, "lockedBacterialSystems");
        undiscovered.RegisterToolTipForControl(requirements, true);

        var integrate = new Button { Text = "ENDOSYMBIOSIS_BUTTON" };
        integrate.Pressed += endosymbiosis;
        choices.AddChild(integrate);
        AddPanel(list, "Acquisition", addNew);
        addNew.CustomMinimumSize = new Vector2(0, 40);
        addNew.Text = "+   " + Localization.Translate("STRUCTURE_ADD_NEW");
        addNew.Alignment = HorizontalAlignment.Left;
        var tools = new HBoxContainer { Name = "Tools" };
        management = AddPanel(list, "Management", tools);
        foreach (var button in new[] { allocation, explore })
        {
            button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            button.AddThemeFontSizeOverride("font_size", 13);
            tools.AddChild(button);
        }

        ShowPage(scroll);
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
        if (HexMode)
        {
            HexMode = false;
            organelles.Hide();
            management.Show();
            ShowPage(scroll);
        }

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

        addNew.Text = "+   " + Localization.Translate("STRUCTURE_ADD_NEW");
        allocation.Text = Localization.Translate("BACTERIAL_ALLOCATION");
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

            bool active = items.Count > 0;
            if (active && !row.Container.Visible && catalogue.Visible)
            {
                ShowPage(scroll);
                row.Container.GetNode<Button>("Contents/Controls/Expand").ButtonPressed = true;
                scroll.CallDeferred(ScrollContainer.MethodName.EnsureControlVisible, row.Container);
            }

            row.Container.Visible = active;
            if (definition.Innovation != PhototrophicPathway.None)
            {
                var development = chemistry.GetDevelopment(definition);
                row.Plus.Visible = !active && development.Available;
                row.Plus.Text = definition.NameWithoutSpecialCharacters + "\n" + development.Action;
                row.Plus.TooltipText = development.Hint;
                row.Container.GetNode<Button>("Contents/Reveal/Details/Develop").Text = development.Available ?
                    development.Action + "  ›" : Localization.Translate("BIOCHEMISTRY") + "  ›";
            }
            else if (selection != null)
            {
                row.Plus.Visible = !active && selection.Visible && !selection.Undiscovered;
                row.Plus.Disabled = selection.Locked;
                row.Plus.Text = "+   " + definition.NameWithoutSpecialCharacters + (unlimited ? string.Empty :
                    "   " + Localization.Translate("MP_COST").FormatSafe(selection.MPCost));
            }

            row.Minus.Visible = active && systems.Count > 1 && definition.InternalName != "cytoplasm";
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
                continue;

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

    public void ShowOrganelles(IReadOnlyList<OrganelleTemplate> placed, Action<OrganelleTemplate> actions)
    {
        if (!HexMode)
        {
            HexMode = true;
            Capacity.Hide();
            organelles.Show();
            management.Hide();
            foreach (var row in rows)
                row.Container.Hide();

            ShowPage(scroll);
        }

        organelles.FreeChildren();
        foreach (var group in placed.GroupBy(o => o.Definition))
        {
            var definition = group.Key;
            var body = new VBoxContainer();
            string title = definition.NameWithoutSpecialCharacters;
            if (group.Count() > 1)
                title += $"  ×{group.Count()}";

            var contents = new VBoxContainer();
            AddPanel(organelles, definition.InternalName, contents);
            var header = MembraneCard.Header(title, definition.LoadedIcon);
            contents.AddChild(header);
            MembraneCard.AddDetails(contents, header, body);
            var description = new Label
            {
                Text = definition.Description,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
            };
            description.AddThemeFontSizeOverride("font_size", 13);
            body.AddChild(description);
            foreach (var item in group)
            {
                var button = new Button
                {
                    Text = Localization.Translate("STRUCTURE_ACTIONS").FormatSafe(item.Position.Q, item.Position.R),
                };
                button.Pressed += () => actions(item);
                body.AddChild(button);
            }
        }
    }

    public void PreviewAllocation(MorphologySettings requested)
    {
        if (currentSystems != null)
            UpdateBudget(requested: requested);
    }

    private static PanelContainer AddPanel(Container parent, string name, Control content)
    {
        var panel = new PanelContainer { Name = name, UseParentMaterial = true };
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color("06151da8"),
            ContentMarginLeft = 8,
            ContentMarginRight = 8,
            ContentMarginTop = 6,
            ContentMarginBottom = 6,
        });
        parent.AddChild(panel);
        panel.AddChild(content);
        return panel;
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

    private void OnStackInput(InputEvent input)
    {
        if (input is not InputEventMouseButton { Pressed: true } wheel ||
            wheel.ButtonIndex is not (MouseButton.WheelUp or MouseButton.WheelDown))
        {
            return;
        }

        var rail = scroll.GetVScrollBar();
        if (rail.MaxValue <= rail.Page)
            return;

        double step = (wheel.ButtonIndex == MouseButton.WheelDown ? 1 : -1) * 84 * wheel.Factor;
        if (!IsProcessing())
        {
            scrollPosition = scrollTarget = scroll.ScrollVertical;
            scrollVelocity = 0;
        }

        // Accumulate quick notches but discard any remaining travel on a direction reversal.
        if ((scrollTarget - scrollPosition) * step < 0)
        {
            scrollTarget = scrollPosition;
            scrollVelocity = 0;
        }

        scrollTarget = Math.Clamp(scrollTarget + step, 0, rail.MaxValue - rail.Page);
        scroll.AcceptEvent();
        SetProcess(true);
    }

    private VBoxContainer AddPage(ScrollContainer page)
    {
        page.SizeFlagsVertical = SizeFlags.ExpandFill;
        page.HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled;
        AddChild(page);
        var list = new VBoxContainer { Name = "List", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        list.AddThemeConstantOverride("separation", 6);
        page.AddChild(list);
        if (page != scroll)
        {
            var back = new Button { Name = "Back", Text = "BACK" };
            list.AddChild(back);
            back.Pressed += () => ShowPage(scroll);
        }

        return list;
    }

    private void ShowPage(ScrollContainer page)
    {
        foreach (var child in GetChildren().OfType<ScrollContainer>())
            child.Visible = child == page;

        if (page != scroll)
            page.ScrollVertical = 0;
    }

    private void ShowProteinEditor(OrganelleTemplate? system)
    {
        ShowPage(system != null ? proteinEditor : scroll);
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

    private void UpdateBudget(OrganelleTemplate? preview = null, float level = 1,
        MorphologySettings? requested = null)
    {
        if (currentSystems == null || HexMode)
            return;

        var morphology = requested ?? shape;
        var totals = BacterialPhysiology.Calculate(currentSystems, morphology, preview, level);
        bool overloaded = totals.CytoplasmLoad > 1 || totals.MembraneLoad > 1 || totals.ProteinLoad > 1;
        allocation.Modulate = overloaded ? Colors.Orange : Colors.White;

        Capacity.BeginUpdate(totals);
        foreach (var system in currentSystems)
        {
            var demand = BacterialPhysiology.SystemDemand(system, morphology.RelativeVolume, preview, level);
            Control? source = null;
            foreach (var row in rows)
            {
                if (row.Definition != system.Definition)
                    continue;

                source = row.Container;
                break;
            }

            Capacity.AddSource(system.Definition.InternalName, system.Definition.Name, source,
                new Vector3(demand.Interior, demand.Surface, demand.Enzymes));
        }

        var sites = BacterialPhysiology.TransportSites(morphology);
        Capacity.AddSource("transport", Localization.Translate("BACTERIAL_UPTAKE"),
            transport, Vector3.Up * sites.Nutrients * morphology.RelativeVolume, allocation);
        Capacity.AddSource("organic", Localization.Translate("ORGANIC_TRANSPORTERS"),
            organic, Vector3.Up * sites.Organics * morphology.RelativeVolume, Membrane);
        Capacity.FinishUpdate(scroll, budget);
    }

    private sealed record SystemRow(OrganelleDefinition Definition, MicrobePartSelection? Selection,
        PanelContainer Container, Button Minus, Button Plus, Label Count, Label Price, HBoxContainer Options,
        OptionButton Copies, HSlider Slider, Button Upgrade, Label Ceiling, Button Proteins)
    {
        public List<OrganelleTemplate> Items { get; } = new();
        public OrganelleTemplate Selected => Items[Copies.Visible ? Copies.Selected : Items.Count - 1];
    }
}
