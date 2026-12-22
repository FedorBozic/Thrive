using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;

/// <summary>
///   Expression editor for bacterial machinery. Copy selection allows different upgrades on each instance.
///   Keep the controls alive between edits so that focus, scroll position and tooltip bindings survive.
/// </summary>
public partial class BacterialSystemsPanel : VBoxContainer
{
    private const int PanelGap = 12;

    private readonly List<SystemRow> rows = new();

#pragma warning disable CA2213 // Children are owned and freed by the panel.
    private readonly BiochemistryEditor chemistry = new();
    private readonly ScrollContainer scroll = new() { Name = "Scroll" };
    private readonly ScrollContainer catalogue = new() { Name = "Catalogue" };
    private readonly ScrollContainer budget = new() { Name = "Budget" };
    private readonly VBoxContainer organelles = new() { Name = "Organelles", UseParentMaterial = true };
    private readonly Button allocation = new();
    private readonly Button explore = new() { Text = "BIOCHEMISTRY" };
    private readonly Button addNew = new() { Name = "AddNew" };
    private readonly VBoxContainer gatedSystems = new();
    private readonly Label help = new();
    private Control transport = null!;
    private Control organic = null!;
    private PanelContainer management = null!;
    private UndiscoveredOrganellesButton undiscovered = null!;
    private UndiscoveredOrganellesTooltip requirements = null!;
#pragma warning restore CA2213

    private IReadOnlyList<OrganelleTemplate>? currentSystems;
    private MorphologySettings shape;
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
        Action<OrganelleTemplate, OrganelleSlider?, int, bool> change, Func<OrganelleTemplate, float> limit,
        Action<OrganelleTemplate> inspect, Control morphologyPanel, Action openPalette, Action? endosymbiosis,
        PackedScene lockedButton, PackedScene lockedTooltip)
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
        choices.AddChild(gatedSystems);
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

        var definitions = selections.Keys.Where(d => !d.RequiresNucleus && d.EditorButtonGroup is not
                (OrganelleDefinition.OrganelleGroup.Multicellular or OrganelleDefinition.OrganelleGroup.Macroscopic))
            .OrderBy(d => d.EditorButtonGroup).ToList();
        AddChild(chemistry);
        chemistry.Initialize(definitions.Where(d => d.RequiresDevelopment).Select(d => (d, selections[d])),
            add, () => ShowPage(scroll));
        var pathways = new Button { Text = "BIOCHEMISTRY" };
        pathways.Pressed += () => ShowPage(chemistry);

        // Keep the ordering stable when expression changes.
        foreach (var definition in definitions)
        {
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
            (definition.RequiresDevelopment ? gatedSystems : choices).AddChild(plus);
            plus.RegisterToolTipForControl(definition.InternalName, "organelleSelection");
            plus.Pressed += () => add(definition);

            var slider = new HSlider
            {
                Name = "Expression",
                MinValue = definition.ExpressionSlider?.Min ?? BacterialExpression.Minimum * 100,
                MaxValue = definition.ExpressionSlider?.Max ?? BacterialExpression.Maximum * 100,
                Step = 1,
                Scrollable = false,
                CustomMinimumSize = new Vector2(0, 22),
            };

            Label? expressionLabel = null;
            if (definition.ExpressionSlider is { } expression)
                expressionLabel = AddSliderLabel(details, slider, expression);

            details.AddChild(slider);
            var ceiling = new Label { Modulate = new Color("a6c9d5") };
            ceiling.AddThemeFontSizeOverride("font_size", 13);
            details.AddChild(ceiling);
            var extra = new VBoxContainer();
            details.AddChild(extra);
            var options = new HBoxContainer();
            details.AddChild(options);
            var copies = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, FitToLongestItem = false };
            options.AddChild(copies);
            var inspectButton = new Button { Name = "InspectSystem", Text = Localization.Translate("PROCESS_INSPECT") };
            inspectButton.AddThemeFontSizeOverride("font_size", 14);
            options.AddChild(inspectButton);
            var upgrade = new Button { Text = "MODIFY" };
            options.AddChild(upgrade);

            var entry = new SystemRow(definition, selections[definition], panel, minus, plus, count, price, options,
                copies, slider, upgrade, ceiling, inspectButton, expressionLabel);
            inspectButton.Pressed += () => inspect(entry.Selected);
            foreach (var control in definition.Sliders.Values)
            {
                if (control == definition.ExpressionSlider)
                    continue;

                var range = new HSlider
                {
                    Name = control.InternalName,
                    MinValue = control.Min,
                    MaxValue = control.Max,
                    Step = 1,
                    Scrollable = false,
                    CustomMinimumSize = new Vector2(0, 22),
                };
                var label = AddSliderLabel(extra, range, control);
                extra.AddChild(range);
                entry.Additional.Add((control, range, label));
                bool preview = false;
                range.DragStarted += () => preview = true;
                range.ValueChanged += value =>
                {
                    ShowSlider(label, control, (int)value);
                    change(entry.Selected, control, (int)value, preview);
                };
                range.DragEnded += _ =>
                {
                    preview = false;
                    change(entry.Selected, control, (int)range.Value, false);
                };
            }

            bool dragging = false;
            slider.DragStarted += () => dragging = true;
            slider.ValueChanged += value =>
            {
                if (dragging)
                {
                    float level = definition.ExpressionSlider?.Factor((int)value) ?? (float)value / 100;
                    ShowLevel(entry, level);
                    UpdateBudget(entry.Selected, level);
                }

                change(entry.Selected, definition.ExpressionSlider, (int)value, dragging);
            };
            slider.DragEnded += _ =>
            {
                dragging = false;
                change(entry.Selected, definition.ExpressionSlider, (int)slider.Value, false);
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

        if (endosymbiosis != null)
        {
            var integrate = new Button { Text = "ENDOSYMBIOSIS_BUTTON" };
            integrate.Pressed += endosymbiosis;
            choices.AddChild(integrate);
        }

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

    public void UpdateUnlocks(bool lawk)
    {
        chemistry.UpdateUnlocks(lawk);
        var text = new LocalizedStringBuilder();
        text.Append(new LocalizedString("ORGANELLE_DEVELOPMENT_HELP"));
        int count = 0;
        foreach (var row in rows)
        {
            var definition = row.Definition;
            if (!row.Selection.Undiscovered || row.Selection.UnlockRequirements == null || (lawk && !definition.LAWK))
                continue;

            ++count;
            UndiscoveredOrganellesTooltip.AppendRequirements(text, definition, row.Selection.UnlockRequirements);
        }

        undiscovered.Count = count;
        undiscovered.Visible = count > 0;
        requirements.UnlockText = text;
    }

    public void Refresh(IReadOnlyList<OrganelleTemplate> systems, MorphologySettings morphology, bool unlimited)
    {
        if (HexMode)
        {
            HexMode = false;
            organelles.Hide();
            management.Show();
            ShowPage(scroll);
        }

        chemistry.Refresh(systems, unlimited);

        int offers = rows.Count(r => r.Selection.DiscoveryOffered && !r.Selection.Undiscovered);
        addNew.Text = offers > 0 ? Localization.Translate("DISCOVERY_ADD_NEW").FormatSafe(offers) :
            "+   " + Localization.Translate("STRUCTURE_ADD_NEW");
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
            if (definition.RequiresDevelopment)
            {
                var development = chemistry.GetDevelopment(definition);
                row.Plus.Visible = !active && development.Available;
                row.Plus.Disabled = selection.Locked;
                row.Plus.Text = definition.NameWithoutSpecialCharacters + "\n" + development.Action;
            }
            else
            {
                row.Plus.Visible = !active && selection.Visible && !selection.Undiscovered;
                row.Plus.Disabled = selection.Locked;
                row.Plus.Text = "+   " + definition.NameWithoutSpecialCharacters + (unlimited ? string.Empty :
                    "   " + Localization.Translate("MP_COST").FormatSafe(selection.MPCost));
            }

            row.Minus.Visible = active && systems.Count > 1 && definition.InternalName != "cytoplasm";
            row.Minus.Disabled = systems.Count <= 1;
            row.Count.Visible = active;
            row.Slider.Visible = active;
            row.Ceiling.Visible = active;
            row.Upgrade.Visible = !string.IsNullOrEmpty(definition.UpgradeGUI) ||
                definition.AvailableUpgrades.Count > 0;
            row.Copies.Visible = items.Count > 1;
            row.Inspect.Visible = definition.RunnableProcesses.Count > 0;
            row.Options.Visible = active && (row.Upgrade.Visible || row.Copies.Visible || row.Inspect.Visible);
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

    private static Label AddSliderLabel(VBoxContainer parent, HSlider range, OrganelleSlider slider)
    {
        var label = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        label.AddThemeFontSizeOverride("font_size", 14);
        parent.AddChild(label);
        range.TooltipText = slider.Description;
        return label;
    }

    private static void ShowSlider(Label label, OrganelleSlider slider, int level)
    {
        string value = level.ToString(CultureInfo.CurrentCulture);
        if (slider.Effect == OrganelleSlider.Kind.Yield)
        {
            var product = SimulationParameters.GetCompound(slider.Output);
            value += $"  ({slider.YieldAt(level):0.###} {product.Name})";
        }
        else if (slider.Effect == OrganelleSlider.Kind.Rate)
        {
            value += $"  (×{slider.Factor(level):0.###})";
        }

        label.Text = Localization.Translate("PATHWAY_SLIDER").FormatSafe(slider.Name, value,
            slider.IncreaseCost, slider.DecreaseCost);
    }

    private void ShowLevel(SystemRow row, float level)
    {
        row.Count.Text = Localization.Translate("BACTERIAL_OUTPUT").FormatSafe(
            (row.Definition.RunnableProcesses.Count > 0 ? level : BacterialExpression.Output(level))
                .ToString("F2", CultureInfo.CurrentCulture));
        if (row.Definition.ExpressionSlider is { } expression)
            ShowSlider(row.ExpressionLabel!, expression, expression.ExpressionLevel(level));

        row.Count.Modulate = Colors.Aquamarine;
        row.Price.Text = Localization.Translate("BACTERIAL_INVESTMENT").FormatSafe(
            level.ToString("F2", CultureInfo.CurrentCulture));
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

    private void ShowSelected(SystemRow row)
    {
        var level = row.Selected.Upgrades?.Expression ?? 1;
        float limit = expressionLimit(row.Selected);

        // Changing a Range maximum can otherwise emit a new edit while switching legacy copies.
        row.Slider.SetValueNoSignal(row.Slider.MinValue);
        var expression = row.Definition.ExpressionSlider;
        row.Slider.MaxValue = expression?.ExpressionLevel(limit) ?? MathF.Round(limit * 100);
        row.Slider.SetValueNoSignal(expression?.ExpressionLevel(level) ?? level * 100);
        foreach (var (control, range, label) in row.Additional)
        {
            int value = control.Level(row.Selected.Upgrades);
            range.SetValueNoSignal(value);
            ShowSlider(label, control, value);
        }

        float maximum = expression == null ? BacterialExpression.Maximum : expression.Factor(expression.Max);
        var caption = limit == maximum ?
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

    private sealed record SystemRow(OrganelleDefinition Definition, MicrobePartSelection Selection,
        PanelContainer Container, Button Minus, Button Plus, Label Count, Label Price, HBoxContainer Options,
        OptionButton Copies, HSlider Slider, Button Upgrade, Label Ceiling, Button Inspect,
        Label? ExpressionLabel)
    {
        public List<(OrganelleSlider Control, HSlider Range, Label Label)> Additional { get; } = new();
        public List<OrganelleTemplate> Items { get; } = new();
        public OrganelleTemplate Selected => Items[Copies.Visible ? Copies.Selected : Items.Count - 1];
    }
}
