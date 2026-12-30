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
    private const string CytoplasmName = "cytoplasm";

    private static readonly Color OrganicTransportColour = new("c69aff");

    private readonly List<SystemRow> rows = new();

#pragma warning disable CA2213 // Children are owned and freed by the panel.
    private readonly ScrollContainer scroll = new() { Name = "Scroll" };
    private readonly ScrollContainer catalogue = new() { Name = "Catalogue" };
    private readonly ScrollContainer budget = new() { Name = "Budget" };
    private readonly GridContainer systemsGrid = new() { Name = "Systems", Columns = 2, UseParentMaterial = true };
    private readonly GridContainer discoveryGrid = new()
    {
        Name = "Discoveries",
        Columns = 2,
        UseParentMaterial = true,
    };
    private readonly Button allocation = new() { Name = "ProteinAllocation" };
    private readonly Button addNew = new() { Name = "AddNew" };
    private readonly VBoxContainer gatedSystems = new();
    private Control organic = null!;
    private PanelContainer management = null!;
    private UndiscoveredOrganellesButton undiscovered = null!;
    private UndiscoveredOrganellesTooltip requirements = null!;
#pragma warning restore CA2213

    private MorphologySettings shape;
    private double scrollTarget;
    private double scrollPosition;
    private double scrollVelocity;
    private bool settingScroll;
    private bool lawk;

#pragma warning disable CA2213 // Owned by the list
    public MembraneCard Membrane { get; } = new();
    public TransportProteinCard Transport { get; } = new();
#pragma warning restore CA2213

    public CapacityRings Capacity { get; } = new();

    public bool HexMode { get; private set; }

    public float EnergyCostMultiplier { get; init; } = 1;

    internal OrganelleTemplate? Cytoplasm =>
        CurrentSystems?.FirstOrDefault(system => system.Definition.InternalName == CytoplasmName);

    /// <summary>
    ///   Statistics aggregate all copies even when the player is inspecting a particular upgrade.
    /// </summary>
    internal List<(OrganelleCard Card, List<OrganelleTemplate> Copies)> Installed { get; } = new();

    private IReadOnlyList<OrganelleTemplate>? CurrentSystems { get; set; }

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
        foreach (var grid in new[] { systemsGrid, discoveryGrid })
        {
            grid.AddThemeConstantOverride("h_separation", 8);
            grid.AddThemeConstantOverride("v_separation", 8);
        }

        systemsGrid.ThriveTooltip = Localization.Translate("BACTERIAL_SYSTEMS_HELP");
        systemsGrid.AddChild(Membrane);
        systemsGrid.AddChild(Transport);
        list.AddChild(systemsGrid);
        var choices = AddPage(catalogue);
        catalogue.UseParentMaterial = true;
        choices.UseParentMaterial = true;
        choices.AddChild(gatedSystems);
        var shares = AddPage(budget);
        organic = morphologyPanel.GetNode<Control>("OrganicRow");
        budget.FollowFocus = true;
        shares.AddChild(new Label
        {
            Text = "BACTERIAL_ALLOCATION",
            HorizontalAlignment = HorizontalAlignment.Center,
        });
        allocation.Pressed += () => ShowPage(budget);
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
        morphologyPanel.GetNode<Control>("MetabolismRow").Reparent(shares, false);

        Membrane.InitializeDetails(morphologyPanel);
        shares.AddChild(Membrane.Details);

        var explanation = new Label
        {
            Text = Localization.Translate("BACTERIAL_ALLOCATION_HELP"),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        explanation.AddThemeFontSizeOverride("font_size", 14);
        shares.AddChild(explanation);

        var definitions = selections.Keys.Where(d => d.InternalName != CytoplasmName && !d.RequiresNucleus &&
                d.EditorButtonGroup is not (OrganelleDefinition.OrganelleGroup.Multicellular or
                    OrganelleDefinition.OrganelleGroup.Macroscopic))
            .OrderBy(d => d.EditorButtonGroup);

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

            var card = new OrganelleCard { EnergyCostMultiplier = EnergyCostMultiplier };
            var entry = new SystemRow(definition, selections[definition], card, plus);
            card.Initialize(definition, () => inspect(entry.Selected), icon => modify(entry.Selected, icon),
                () => remove(entry.Selected), (slider, value, preview) =>
                {
                    if (preview && slider.IsInjectorProteinSetting)
                    {
                        float protein = BacterialExpression.InjectorInvestment(definition, entry.Selected.Upgrades,
                            slider, value);
                        UpdateBudget(entry.Selected, protein, slider);
                    }
                    else if (preview && (slider.IsPilusSetting || slider.Effect == OrganelleSlider.Kind.Expression))
                    {
                        UpdateBudget(entry.Selected, slider.IsPilusSetting ? value : slider.Factor(value), slider);
                    }

                    change(entry.Selected, slider, value, preview);
                    if (!preview)
                        UpdateBudget();
                });
            systemsGrid.AddChild(card);
            card.Title.RegisterToolTipForControl(definition.InternalName, "organelleSelection", onShow: () =>
                ToolTipManager.Instance.ReserveLeftForHover(scroll.GetGlobalRect().End.X + 8, 0.85));
            card.Copies.ItemSelected += _ => card.ShowCopy(entry.Selected);
            rows.Add(entry);
        }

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
        management = AddPanel(list, "Management", allocation);
        allocation.AddThemeFontSizeOverride("font_size", 14);

        choices.AddChild(discoveryGrid);
        ShowPage(scroll);
    }

    public void UpdateUnlocks(WorldAndPlayerDataSource source)
    {
        lawk = source.World.WorldSettings.LAWK;
        var discoveries = source.World.UnlockProgress.Discoveries;
        OrganelleDiscoverySelection? selection = null;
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
            ClearPlacedCards();
            Transport.Show();
            management.Show();
            ShowPage(scroll);
        }

        int offers = rows.Count(r => r.Selection.DiscoveryOffered && !r.Selection.Undiscovered);
        addNew.Text = offers > 0 ? Localization.Translate("DISCOVERY_ADD_NEW").FormatSafe(offers) :
            "+   " + Localization.Translate("STRUCTURE_ADD_NEW");
        allocation.Text = Localization.Translate("BACTERIAL_ALLOCATION");
        CurrentSystems = systems;
        shape = morphology;
        UpdateBudget();
        Installed.Clear();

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
            UpdateAcquisition(row.Plus, definition, selection, active, unlimited, lawk);
            row.Container.Remove.Visible = systems.Count > 1;
            row.Container.Copies.Visible = items.Count > 1;
            if (!active)
                continue;

            Installed.Add((row.Container, items));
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
            CurrentSystems = null;
            Capacity.Hide();
            Transport.Hide();
            management.Hide();
            Installed.Clear();
            foreach (var row in rows)
                row.Container.Hide();

            ShowPage(scroll);
        }

        ClearPlacedCards();
        foreach (var group in placed.GroupBy(o => o.Definition))
        {
            var definition = group.Key;
            if (definition.InternalName == CytoplasmName)
                continue;

            var card = new OrganelleCard { EnergyCostMultiplier = EnergyCostMultiplier };
            var copies = group.ToList();
            var selected = copies[0];
            card.Initialize(definition, () => inspect(selected), icon => modify(selected, icon), null,
                (slider, level, preview) => change(selected, slider, level, preview), () => actions(selected),
                bacterial: selected.BacterialGeometry != null);
            systemsGrid.AddChild(card);
            Installed.Add((card, copies));
            card.Title.ThriveTooltip = definition.Description;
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
        if (CurrentSystems != null)
            UpdateBudget(requested: requested);
    }

    internal static void UpdateAcquisition(Button button, OrganelleDefinition definition,
        MicrobePartSelection selection, bool active, bool unlimited, bool lawk)
    {
        button.Visible = !active && !selection.Undiscovered &&
            (definition.RequiresDevelopment ? !lawk || definition.LAWK : selection.Visible);
        button.Disabled = selection.Locked;
        var cost = unlimited ? string.Empty : "   " + Localization.Translate("MP_COST").FormatSafe(selection.MPCost);
        if (definition.RequiresDevelopment)
        {
            var action = selection.DiscoveryOffered ? Localization.Translate("DISCOVERY_DEVELOP_NOW") :
                Localization.Translate("BIOCHEMISTRY_DIVERSIFY");
            button.Text = definition.NameWithoutSpecialCharacters + "\n" + action + cost;
        }
        else
        {
            button.Text = "+   " + definition.NameWithoutSpecialCharacters + cost;
        }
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

    private void ClearPlacedCards()
    {
        foreach (var entry in Installed)
            entry.Card.DetachAndQueueFree();

        Installed.Clear();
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
        if (CurrentSystems == null || HexMode)
            return;

        var morphology = requested ?? shape;
        var totals = BacterialPhysiology.Calculate(CurrentSystems, morphology, preview, level, slider);
        bool overloaded = totals.CytoplasmLoad > 1 || totals.MembraneLoad > 1 || totals.ProteinLoad > 1;
        allocation.Modulate = overloaded ? Colors.Orange : Colors.White;

        Capacity.BeginUpdate(totals);
        foreach (var system in CurrentSystems)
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

        float area = morphology.SurfaceArea / default(MorphologySettings).SurfaceArea;
        Capacity.AddSource("ammonia", Transport.Ammonia.AccessibilityName, Transport.Ammonia.Colour,
            Transport.Ammonia, Vector3.Up * area * NutrientUptake.MembraneFraction(morphology.AmmoniaCapture));
        Capacity.AddSource("phosphate", Transport.Phosphate.AccessibilityName, Transport.Phosphate.Colour,
            Transport.Phosphate, Vector3.Up * area * NutrientUptake.MembraneFraction(morphology.PhosphateCapture));
        Capacity.AddSource("organic", Localization.Translate("ORGANIC_TRANSPORTERS"), OrganicTransportColour,
            organic, Vector3.Up * BacterialPhysiology.OrganicTransportArea(morphology), allocation);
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
