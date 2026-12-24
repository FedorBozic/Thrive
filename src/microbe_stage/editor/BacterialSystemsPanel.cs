using System;
using System.Collections.Generic;
using System.Linq;
using AutoEvo;
using Godot;
using UnlockConstraints;

/// <summary>
///   Card grid for installed machinery. Copy selection allows different upgrades on each instance.
///   Keep the controls alive between edits so that focus, scroll position and tooltip bindings survive.
/// </summary>
public partial class BacterialSystemsPanel : VBoxContainer
{
    private const int PanelGap = 12;

    private static readonly Color TransportColour = new("f5ad68");
    private static readonly Color OrganicTransportColour = new("c69aff");

    private readonly List<SystemRow> rows = new();

#pragma warning disable CA2213 // Children are owned and freed by the panel.
    private readonly BiochemistryEditor chemistry = new();
    private readonly ScrollContainer scroll = new() { Name = "Scroll" };
    private readonly ScrollContainer catalogue = new() { Name = "Catalogue" };
    private readonly ScrollContainer budget = new() { Name = "Budget" };
    private readonly GridContainer systemsGrid = new() { Name = "Systems", Columns = 2, UseParentMaterial = true };
    private readonly GridContainer organelles = new() { Name = "Organelles", Columns = 2, UseParentMaterial = true };
    private readonly GridContainer discoveryGrid = new()
    {
        Name = "Discoveries",
        Columns = 2,
        UseParentMaterial = true,
    };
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
        Action<OrganelleDefinition> add, Action<OrganelleTemplate> remove, Action<OrganelleTemplate, Control> modify,
        Action<OrganelleTemplate, OrganelleSlider, int, bool> change,
        Action<OrganelleTemplate> inspect, Control morphologyPanel, Action openPalette, Action? endosymbiosis,
        PackedScene lockedButton, PackedScene lockedTooltip)
    {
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
        foreach (var grid in new[] { systemsGrid, organelles, discoveryGrid })
        {
            grid.AddThemeConstantOverride("h_separation", 8);
            grid.AddThemeConstantOverride("v_separation", 8);
        }

        organelles.Hide();
        AddPanel(list, "MembranePanel", Membrane);
        list.AddChild(systemsGrid);
        list.AddChild(organelles);
        var choices = AddPage(catalogue);
        catalogue.UseParentMaterial = true;
        choices.UseParentMaterial = true;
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
            var plus = new Button
            {
                Name = definition.InternalName,
                Icon = definition.LoadedIcon,
                ExpandIcon = true,
                Alignment = HorizontalAlignment.Left,
                CustomMinimumSize = new Vector2(0, 44),
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
            };
            if (definition.IconColour != null)
            {
                foreach (var state in new[] { "normal", "hover", "pressed", "focus" })
                    plus.AddThemeColorOverride($"icon_{state}_color", definition.IconTint);
            }

            plus.AddThemeConstantOverride("icon_max_width", 29);
            plus.AddThemeFontSizeOverride("font_size", 14);
            (definition.RequiresDevelopment ? gatedSystems : choices).AddChild(plus);
            plus.RegisterToolTipForControl(definition.InternalName, "organelleSelection");
            plus.Pressed += () => add(definition);

            var card = new OrganelleCard();
            var entry = new SystemRow(definition, selections[definition], card, plus);
            card.Initialize(definition, () => inspect(entry.Selected), icon => modify(entry.Selected, icon),
                () => remove(entry.Selected), (slider, value, preview) =>
                {
                    if (preview && (slider.Effect == OrganelleSlider.Kind.Expression || slider.IsPilusSetting))
                        UpdateBudget(entry.Selected, slider.IsPilusSetting ? value : slider.Factor(value), slider);

                    change(entry.Selected, slider, value, preview);
                    if (!preview)
                        UpdateBudget();
                });
            systemsGrid.AddChild(card);
            card.Title.RegisterToolTipForControl(definition.InternalName, "organelleSelection");
            card.Title.MouseEntered += () =>
                ToolTipManager.Instance.ReserveLeftForHover(scroll.GetGlobalRect().End.X + 8, 0.85);
            card.Copies.ItemSelected += _ => card.ShowCopy(entry.Selected);
            rows.Add(entry);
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

        choices.AddChild(discoveryGrid);
        ShowPage(scroll);
    }

    public void UpdateUnlocks(WorldAndPlayerDataSource source)
    {
        var lawk = source.World.WorldSettings.LAWK;
        var discoveries = source.World.UnlockProgress.Discoveries;
        OrganelleDiscoverySelection? selection = null;
        chemistry.UpdateUnlocks(lawk);
        var text = new LocalizedStringBuilder();
        text.Append(new LocalizedString("ORGANELLE_DEVELOPMENT_HELP"));
        int count = 0;
        foreach (var row in rows)
        {
            var definition = row.Definition;
            row.DiscoveryCard?.Hide();
            if (!row.Selection.Undiscovered || row.Selection.UnlockRequirements == null || (lawk && !definition.LAWK))
                continue;

            // A completed or reserved discovery has no active clock. Keep its status in the grouped tooltip.
            if (!definition.AvailableFromStart && discoveries.GetStatus(definition) ==
                OrganelleDiscoveries.Status.Undiscovered)
            {
                if (row.DiscoveryCard == null)
                {
                    var card = new OrganelleCard();
                    card.InitializeDiscovery(definition);
                    discoveryGrid.AddChild(card);
                    card.Title.RegisterToolTipForControl(definition.InternalName, "organelleSelection");
                    row.DiscoveryCard = card;
                }

                selection ??= new OrganelleDiscoverySelection(source.World, source.World.AutoEvoGlobalCache, source);
                row.DiscoveryCard.ShowDiscovery(discoveries.GetChance(definition),
                    definition.ExNovoDiscoveryChancePerMillionYears, selection.PreviewEligibility(definition));
                row.DiscoveryCard.Show();
                continue;
            }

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
            systemsGrid.Show();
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

            row.Container.Remove.Visible = systems.Count > 1 && definition.InternalName != "cytoplasm";
            row.Container.Copies.Visible = items.Count > 1;
            if (!active)
                continue;

            int previous = row.Container.Copies.Selected;
            row.Container.Copies.Clear();
            for (int i = 0; i < items.Count; ++i)
            {
                var marker = items[i].Upgrades == null ? string.Empty : " *";
                row.Container.Copies.AddItem($"#{i + 1}{marker}");
            }

            row.Container.Copies.Select(Math.Clamp(previous, 0, items.Count - 1));
            row.Container.ShowCopy(row.Selected);
        }
    }

    public void ShowOrganelles(IReadOnlyList<OrganelleTemplate> placed, Action<OrganelleTemplate> actions,
        Action<OrganelleTemplate> inspect, Action<OrganelleTemplate, Control> modify,
        Action<OrganelleTemplate, OrganelleSlider, int, bool> change)
    {
        if (!HexMode)
        {
            HexMode = true;
            Capacity.Hide();
            organelles.Show();
            management.Hide();
            systemsGrid.Hide();

            ShowPage(scroll);
        }

        organelles.FreeChildren();
        foreach (var group in placed.GroupBy(o => o.Definition))
        {
            var definition = group.Key;
            var card = new OrganelleCard();
            var copies = group.ToList();
            var selected = copies[0];
            card.Initialize(definition, () => inspect(selected), icon => modify(selected, icon), null,
                (slider, level, preview) => change(selected, slider, level, preview), () => actions(selected),
                bacterial: selected.BacterialGeometry != null);
            organelles.AddChild(card);
            card.Title.TooltipText = definition.Description;
            card.ShowCopy(selected);
            card.Copies.Visible = copies.Count > 1;
            foreach (var item in copies)
            {
                card.Copies.AddItem(Localization.Translate("STRUCTURE_ACTIONS")
                    .FormatSafe(item.Position.Q, item.Position.R));
            }

            card.Copies.ItemSelected += index =>
            {
                selected = copies[(int)index];
                card.ShowCopy(selected);
            };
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

    private void UpdateBudget(OrganelleTemplate? preview = null, float level = 1,
        OrganelleSlider? slider = null, MorphologySettings? requested = null)
    {
        if (currentSystems == null || HexMode)
            return;

        var morphology = requested ?? shape;
        var totals = BacterialPhysiology.Calculate(currentSystems, morphology, preview, level, slider);
        bool overloaded = totals.CytoplasmLoad > 1 || totals.MembraneLoad > 1 || totals.ProteinLoad > 1;
        allocation.Modulate = overloaded ? Colors.Orange : Colors.White;

        Capacity.BeginUpdate(totals);
        foreach (var system in currentSystems)
        {
            var definition = system.Definition;
            var demand = BacterialPhysiology.SystemDemand(system, morphology.RelativeVolume, preview, level, slider);
            Control? source = null;
            foreach (var row in rows)
            {
                if (row.Definition != definition)
                    continue;

                source = row.Container;
                break;
            }

            Capacity.AddSource(definition.InternalName, definition.Name, definition.IconTint, source,
                new Vector3(demand.Interior, demand.Surface, demand.Enzymes));
        }

        var sites = BacterialPhysiology.TransportSites(morphology);
        Capacity.AddSource("transport", Localization.Translate("BACTERIAL_UPTAKE"), TransportColour,
            transport, Vector3.Up * sites.Nutrients * morphology.RelativeVolume, allocation);
        Capacity.AddSource("organic", Localization.Translate("ORGANIC_TRANSPORTERS"), OrganicTransportColour,
            organic, Vector3.Up * sites.Organics * morphology.RelativeVolume, Membrane);
        if (morphology.StrokeProteins > 0)
        {
            Capacity.AddSource("undulation", Localization.Translate("MORPHOLOGY_UNDULATION"), new Color("64d8bc"),
                Membrane, Vector3.Back * morphology.StrokeProteins);
        }

        Capacity.FinishUpdate(scroll, budget);
    }

    private sealed record SystemRow(OrganelleDefinition Definition, MicrobePartSelection Selection,
        OrganelleCard Container, Button Plus)
    {
        public OrganelleCard? DiscoveryCard { get; set; }
        public List<OrganelleTemplate> Items { get; } = new();
        public OrganelleTemplate Selected =>
            Container.Copies.Visible ? Items[Container.Copies.Selected] : Items[^1];
    }
}
