using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using AutoEvo;
using Godot;
using Systems;

/// <summary>
///   A discovery preview, installed system or group of physical copies. Installed cards open
///   the process inspector. Discovery cards always show the base reaction.
/// </summary>
public partial class OrganelleCard : PanelContainer
{
    private static readonly StringName Activity = new("activity");
    private static readonly StringName TopActivity = new("topActivity");

    private readonly List<(OrganelleSlider Slider, Godot.Range Range, Label? Label)> controls = new();

#pragma warning disable CA2213 // Owned by this card
    private readonly VBoxContainer body = new();
    private readonly TextureRect icon = CreateIcon();

    private readonly Button inspectProcess = new() { Name = "InspectSystem", Flat = true };
    private readonly HFlowContainer equation = new()
    {
        Alignment = FlowContainer.AlignmentMode.Center,
        MouseFilter = MouseFilterEnum.Ignore,
        LayoutDirection = LayoutDirectionEnum.Ltr,
    };

    // Reuse the compound controls while dragging a yield slider.
    private readonly List<(HBoxContainer Group, Label Operator, Label Amount, TextureRect Icon)> terms = new();
    private Label? discoveryChance;
    private Label? discoveryRate;
    private Label? injectorCycle;
    private BioProcess? mainProcess;
    private BioProcess? displayedProcess;
    private OrganelleTemplate? displayedInjector;
    private float wallAmmoniaPerLevel;
    private float iconProgress;
    private bool iconHovered;

    public Label Title { get; } = new()
    {
        SizeFlagsHorizontal = SizeFlags.ExpandFill,
        MouseFilter = MouseFilterEnum.Stop,
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
        VerticalAlignment = VerticalAlignment.Center,
    };

    public Button Remove { get; } = CreateRemoveButton();
    public OptionButton Copies { get; } = new() { FitToLongestItem = false, Visible = false };
#pragma warning restore CA2213

    public float EnergyCostMultiplier { get; init; } = 1;

    // A nucleated cell may also have incidental glycolysis before the actual pathway.
    public static BioProcess? GetMainProcess(OrganelleTemplate copy)
    {
        var processes = ProcessSystem.GetOrganelleProcesses(copy);
        if (copy.Definition.ExpressionSlider is { } expression)
        {
            foreach (var item in processes)
            {
                if (expression.Matches(item.Process))
                    return item.Process;
            }
        }

        return processes.Count > 0 ? processes[0].Process : null;
    }

    public void Initialize(OrganelleDefinition definition, Action inspect, Action<Control> modify, Action? remove,
        Action<OrganelleSlider, int, bool> change, Action? actions = null, bool bacterial = true)
    {
        var (header, face) = CreateLayout(definition);
        Remove.Visible = remove != null;
        if (remove != null)
            Remove.Pressed += remove;

        inspectProcess.Pressed += inspect;
        icon.SelfModulate = definition.IconTint;
        if (definition.IconColour != null)
        {
            if (definition.Sliders.Count == 0)
            {
                face.MouseEntered += () => SetIconHover(true);
                face.MouseExited += () => SetIconHover(false);
            }

            EnableProjection(icon);
        }

        bool canUpgrade = OrganelleUpgradeGUI.IsAvailable(definition, bacterial);
        bool useDials = definition.Sliders.Count is 1 or 2 || definition.ReassemblySpeedSlider != null;
        face.Visible = canUpgrade || definition.Sliders.Count == 0 || useDials;
        if (definition.Sliders.Count > 0)
            AddSettings(face, definition, change);

        if (canUpgrade)
        {
            // The circular target leaves each surrounding arc in control of its own drag.
            var tooltip = Localization.Translate("MODIFY_ORGANELLE");
            var button = new UpgradeIconButton
            {
                Name = "UpgradeIcon",
                Overlay = true,
                CustomMinimumSize = Vector2.One * (useDials ? 58 : 66),
                SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
                AccessibilityName = definition.NameWithoutSpecialCharacters + " " + tooltip,
            };
            button.ThriveTooltip = tooltip;
            button.Pressed += () => modify(button);
            face.AddChild(button);

            if (definition.ReassemblySpeedSlider != null)
            {
                // The three dials overlap, so directional focus needs an explicit route through the card.
                LinkFocus(controls[2].Range, controls[0].Range);
                LinkFocus(controls[0].Range, controls[1].Range);
                LinkFocus(controls[1].Range, button);
            }
        }

        body.AddChild(Copies);
        if (actions != null)
        {
            var menu = ActionButton("Actions", "⋯", "MODIFY");
            menu.Pressed += actions;
            header.AddChild(menu);
        }
    }

    public void InitializeDiscovery(OrganelleDefinition definition)
    {
        var (_, face) = CreateLayout(definition);
        body.AddChild(Copies);
        Remove.Hide();
        inspectProcess.Hide();

        // Exclude incidental glycolysis and use the unmodified recipe, even for an upgraded relative.
        var processes = ProcessSystem.GetBacterialProcesses(definition.RunnableProcesses);
        if (processes.Count > 0)
            ShowProcess(processes[0].Process);

        icon.SelfModulate = new Color("aaaaaa91");
        discoveryChance = new Label
        {
            Name = "Chance",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        discoveryChance.AddThemeFontOverride("font", Title.GetThemeFont("font"));
        discoveryChance.AddThemeFontSizeOverride("font_size", 23);
        discoveryChance.AddThemeColorOverride("font_outline_color", new Color("04141df0"));
        discoveryChance.AddThemeConstantOverride("outline_size", 5);
        face.AddChild(discoveryChance);

        discoveryRate = new Label
        {
            Name = "Rate",
            HorizontalAlignment = HorizontalAlignment.Center,
            SizeFlagsVertical = SizeFlags.ShrinkEnd,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        discoveryRate.AddThemeFontSizeOverride("font_size", 13);
        discoveryRate.AddThemeColorOverride("font_color", new Color("bed6e2"));
        face.AddChild(discoveryRate);
    }

    public override void _Ready()
    {
        SetProcess(false);
    }

    public override void _Process(double delta)
    {
        // Dials light up their own part of the icon. A standalone icon lights up as a whole.
        float target = iconHovered ? 1 : 0;
        iconProgress = EditorReadoutStyle.AdvanceRingHighlight(iconProgress, target, delta);
        icon.SetInstanceShaderParameter(Activity, Vector2.One * MathUtils.SmoothStep(iconProgress));
        if (iconProgress == target)
            SetProcess(false);
    }

    public void ShowCopy(OrganelleTemplate copy)
    {
        mainProcess = GetMainProcess(copy);
        displayedInjector = copy.Definition.PenetrationSlider == null ? null : copy;
        if (copy.Definition.WallThicknessSlider != null)
        {
            wallAmmoniaPerLevel = copy.Definition.InitialComposition[Compound.Ammonia] *
                (copy.BacterialGeometry?.Area ?? 1);
        }

        if (OrganelleUpgradeGUI.IsAvailable(copy.Definition, copy.BacterialGeometry != null))
        {
            var definition = copy.Definition;
            var texture = definition.LoadedIcon;
            if (copy.Upgrades != null)
            {
                foreach (var id in copy.Upgrades.UnlockedFeatures)
                {
                    if (definition.AvailableUpgrades.TryGetValue(id, out var feature) && feature.LoadedIcon != null)
                    {
                        texture = feature.LoadedIcon;
                        break;
                    }
                }
            }

            icon.Texture = texture;
            icon.SelfModulate = texture == definition.LoadedIcon ? Photosynthesis.SystemColour(copy) : Colors.White;
        }

        // Keep the equation row's minimum height for systems without a reaction.
        inspectProcess.Visible = mainProcess != null;
        equation.Visible = mainProcess != null;
        if (mainProcess != null)
            ShowProcess(mainProcess);

        foreach (var (slider, range, label) in controls)
        {
            range.SetValueNoSignal(slider.Level(copy.Upgrades));
            range.QueueRedraw();
            ShowSetting(slider, range, label);
        }
    }

    internal static Button CreateRemoveButton()
    {
        var button = ActionButton("Remove", "×", "DELETE_ORGANELLE");
        button.AddThemeColorOverride("font_color", new Color("ff948d"));
        return button;
    }

    internal static TextureRect CreateIcon()
    {
        return new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            CustomMinimumSize = new Vector2(66, 66),
            MouseFilter = MouseFilterEnum.Ignore,
        };
    }

    internal static void EnableProjection(TextureRect icon)
    {
        icon.TextureFilter = TextureFilterEnum.LinearWithMipmaps;
        var projection = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/OrganelleIcon.gdshader") };
        var lighting = Settings.Instance.GUILightEffectsEnabled;
        icon.TreeEntered += () =>
        {
            SetLighting(lighting);
            lighting.OnChanged += SetLighting;
        };
        icon.TreeExiting += () => lighting.OnChanged -= SetLighting;

        void SetLighting(bool enabled)
        {
            icon.Material = enabled ? projection : null;
        }
    }

    internal static void SetDialHighlights(TextureRect icon, float left, float right)
    {
        icon.SetInstanceShaderParameter(Activity, new Vector2(left, right));
    }

    internal static HBoxContainer CreateRing()
    {
        var ring = new HBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            LayoutDirection = LayoutDirectionEnum.Ltr,
        };
        ring.AddThemeConstantOverride("separation", 0);
        return ring;
    }

    internal static (HBoxContainer Header, PanelContainer Summary, PanelContainer Face) CreateFrame(
        PanelContainer card, VBoxContainer body, Control title)
    {
        card.UseParentMaterial = true;
        card.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var style = new StyleBoxFlat
        {
            BgColor = new Color("06151da8"),
            ContentMarginLeft = 6,
            ContentMarginRight = 6,
            ContentMarginTop = 4,
            ContentMarginBottom = 7,
        };
        card.AddThemeStyleboxOverride("panel", style);
        card.AddChild(body);
        body.AddThemeConstantOverride("separation", 2);
        var header = new HBoxContainer { CustomMinimumSize = new Vector2(0, 34) };
        header.AddThemeConstantOverride("separation", 1);
        body.AddChild(header);
        title.AddThemeFontOverride("font", GD.Load<Font>("res://assets/fonts/Lato-Bold.ttf"));
        title.AddThemeFontSizeOverride("font_size", 15);
        title.AddThemeColorOverride("font_color", new Color("e1f5ff"));
        header.AddChild(title);

        body.AddChild(new ColorRect
        {
            Color = new Color("65c3e575"),
            CustomMinimumSize = new Vector2(0, 1),
            MouseFilter = MouseFilterEnum.Ignore,
        });
        var summary = new PanelContainer { CustomMinimumSize = new Vector2(0, 27) };
        body.AddChild(summary);
        summary.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());

        // Reserve the same space as a dial on every card so icons line up across rows.
        var face = new PanelContainer
        {
            CustomMinimumSize = new Vector2(0, OrganelleDial.Diameter),
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        face.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
        body.AddChild(face);
        return (header, summary, face);
    }

    internal void ShowDiscovery(double chance, double rate, OrganelleDiscoverySelection.Eligibility eligibility)
    {
        bool active = eligibility != OrganelleDiscoverySelection.Eligibility.None;
        bool playerEligible = eligibility == OrganelleDiscoverySelection.Eligibility.Player;
        string percentage = Localization.Translate("PERCENTAGE_VALUE");
        discoveryChance!.Text = active ? percentage.FormatSafe(Math.Round(chance * 100, 3)) : "/";
        discoveryChance.AddThemeColorOverride("font_color", playerEligible ? new Color("82f5ae") : Colors.White);
        discoveryRate!.Visible = active;
        discoveryRate.Text = "+" + percentage.FormatSafe(Math.Round(rate * 100, 3)) +
            " / " + Localization.Translate("MEGA_YEARS");
    }

    private static void LinkFocus(Control above, Control below)
    {
        above.FocusNeighborBottom = above.GetPathTo(below);
        below.FocusNeighborTop = below.GetPathTo(above);
    }

    private static Button ActionButton(string name, string text, string tooltip)
    {
        var button = new Button
        {
            Name = name,
            Text = text,
            Flat = true,
            CustomMinimumSize = new Vector2(21, 24),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        button.ThriveTooltip = Localization.Translate(tooltip);
        button.AddThemeFontSizeOverride("font_size", 16);
        return button;
    }

    private void ShowSetting(OrganelleSlider slider, Godot.Range range, Label? label)
    {
        int level = (int)range.Value;
        string reading = Localization.Translate("PATHWAY_SLIDER").FormatSafe(slider.Name, level,
            slider.IncreaseCost, slider.DecreaseCost);
        if (label != null)
            label.Text = $"{slider.Name}  {level}";

        if (slider.Effect == OrganelleSlider.Kind.WallThickness)
        {
            var effect = slider.Description.FormatSafe(slider.WallArmorPoints(level),
                (level * wallAmmoniaPerLevel).ToString("0.###", CultureInfo.CurrentCulture));
            range.ThriveTooltip = $"{reading}\n{effect}";
            return;
        }

        if (slider.Effect == OrganelleSlider.Kind.ReassemblySpeed)
        {
            var cycle = new InjectorCombat.Cycle(slider.Factor(level));
            float cost = cycle.ReassemblyATP * EnergyCostMultiplier;
            injectorCycle!.Text = Localization.Translate("INJECTOR_CYCLE").FormatSafe(cycle.Duration, cost);
            string effect = slider.Description.FormatSafe(cycle.ReassemblyDuration, cycle.Duration, cost);
            range.ThriveTooltip = $"{reading}\n{effect}";
            return;
        }

        if (slider.IsInjectorProteinSetting && displayedInjector != null)
        {
            string protein = BacterialExpression.InjectorInvestment(displayedInjector.Definition,
                displayedInjector.Upgrades, slider, level).ToString("P0");
            string effect = slider.Effect == OrganelleSlider.Kind.Penetration ?
                slider.Description.FormatSafe(level, protein, (0.5f * (1 + slider.Factor(level))).ToString("P0")) :
                slider.Description.FormatSafe(slider.PayloadDamage(level), protein);
            range.ThriveTooltip = $"{reading}\n{effect}";
            return;
        }

        if (slider.IsPilusSetting)
        {
            string effect = slider.Effect == OrganelleSlider.Kind.Adhesion ?
                slider.Description.FormatSafe(PilusStrength.DamageReduction(level).ToString("P0"),
                    PilusStrength.MaintenanceReduction(level).ToString("P0")) :
                slider.Description.FormatSafe(
                    PilusStrength.CrawlSpeed(level).ToString("0.#", CultureInfo.CurrentCulture),
                    PilusStrength.CrawlCostFraction(level).ToString("P0"));
            range.ThriveTooltip = $"{reading}\n{effect}";
            return;
        }

        bool changesYield = slider.Effect == OrganelleSlider.Kind.Yield;
        string product = changesYield ? SimulationParameters.GetCompound(slider.Output).Name : string.Empty;
        var value = changesYield ? $"{slider.YieldAt(level):0.######} {product}" : $"×{slider.Factor(level):0.##}";
        range.ThriveTooltip = $"{reading}  ({value})\n" +
            slider.Description?.FormatSafe(slider.Default, slider.PerLevel, product);
    }

    private (HBoxContainer Header, PanelContainer Face) CreateLayout(OrganelleDefinition definition)
    {
        Name = definition.InternalName;
        Title.Text = definition.NameWithoutSpecialCharacters;
        var (header, reaction, face) = CreateFrame(this, body, Title);
        header.AddChild(Remove);
        reaction.AddChild(inspectProcess);
        equation.AddThemeConstantOverride("h_separation", 2);
        equation.AddThemeConstantOverride("v_separation", 1);
        equation.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        reaction.AddChild(equation);
        if (definition.WallThicknessSlider != null)
        {
            var warning = new Label
            {
                Text = Localization.Translate("CANNOT_ENGULF"),
                HorizontalAlignment = HorizontalAlignment.Center,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            warning.AddThemeFontSizeOverride("font_size", 14);
            warning.AddThemeColorOverride("font_color", new Color("ffca80"));
            reaction.AddChild(warning);
        }
        else if (definition.ReassemblySpeedSlider != null)
        {
            // Leave room for the top sector's level between the timing readout and the ring.
            face.AddThemeStyleboxOverride("panel", new StyleBoxEmpty { ContentMarginTop = 14 });
            injectorCycle = new Label
            {
                Name = "InjectorCycle",
                HorizontalAlignment = HorizontalAlignment.Center,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            injectorCycle.AddThemeFontSizeOverride("font_size", 14);
            injectorCycle.AddThemeColorOverride("font_color", new Color("a8e9ff"));
            reaction.AddChild(injectorCycle);
        }

        icon.Texture = definition.LoadedIcon;
        face.AddChild(icon);
        return (header, face);
    }

    private void ShowProcess(BioProcess process)
    {
        if (process == displayedProcess)
            return;

        displayedProcess = process;
        int used = 0;
        bool output = false;
        bool first = true;
        var description = new StringBuilder(process.Name).AppendLine();

        // Prefer net molecular coefficients. In the legacy recipes, ambient inputs are
        // conditions for running the process, not amounts withdrawn from the cell.
        if (process.Stoichiometry is { } recipe)
        {
            foreach (var (compound, amount) in recipe.Inputs)
                AddTerm(SimulationParameters.GetCompound(compound), amount);

            output = true;
            foreach (var (compound, amount) in recipe.Outputs)
                AddTerm(SimulationParameters.GetCompound(compound), amount);
        }
        else
        {
            foreach (var (compound, amount) in process.Inputs)
                AddTerm(compound, compound.IsEnvironmental ? null : amount);

            output = true;
            foreach (var (compound, amount) in process.Outputs)
                AddTerm(compound, amount);
        }

        for (int i = used; i < terms.Count; ++i)
            terms[i].Group.Hide();

        inspectProcess.ThriveTooltip = description.AppendLine().Append(Localization.Translate("PROCESS_INSPECT"))
            .ToString();

        void AddTerm(CompoundDefinition compound, double? amount)
        {
            if (used == terms.Count)
                CreateTerm();

            var term = terms[used++];
            string symbol = first ? string.Empty : output ? "→" : "+";
            first = false;
            output = false;
            string number = amount is null or 1 ? string.Empty :
                amount.Value.ToString("0.######", CultureInfo.CurrentCulture);
            term.Group.Show();
            term.Operator.Text = symbol;
            term.Operator.Visible = symbol.Length > 0;

            // Keep precise yield changes on the same line without rounding away small steps.
            term.Amount.AddThemeFontSizeOverride("font_size", number.Length > 4 ? 11 : 13);
            term.Amount.Text = number;
            term.Amount.Visible = number.Length > 0;
            term.Icon.Texture = compound.LoadedIcon;

            if (symbol.Length > 0)
                description.Append(' ').Append(symbol).Append(' ');
            if (number.Length > 0)
                description.Append(number).Append(' ');

            description.Append(compound.Name);
        }
    }

    private void CreateTerm()
    {
        // Keep each coefficient and icon together when a long equation wraps. All
        // input passes through the equation to the inspector button underneath it.
        var group = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        group.AddThemeConstantOverride("separation", 1);
        equation.AddChild(group);
        var symbol = AddLabel();
        var amount = AddLabel();
        var compound = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(16, 16),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        group.AddChild(compound);
        terms.Add((group, symbol, amount, compound));

        Label AddLabel()
        {
            var label = new Label { MouseFilter = MouseFilterEnum.Ignore };
            label.AddThemeFontOverride("font", GD.Load<Font>("res://assets/fonts/Lato-Regular.ttf"));
            label.AddThemeFontSizeOverride("font_size", 13);
            label.AddThemeColorOverride("font_color", new Color("c4e7f5"));
            group.AddChild(label);
            return label;
        }
    }

    private void AddSettings(PanelContainer face, OrganelleDefinition definition,
        Action<OrganelleSlider, int, bool> change)
    {
        var tint = definition.IconTint;
        if (definition.ReassemblySpeedSlider is { } speed)
        {
            // Keep the control order used for icon lighting (left, right, top). The sectors
            // themselves are numbered clockwise from six o'clock (left, top, right).
            AddSector(definition.PenetrationSlider!, 0, tint.Darkened(0.24f));
            AddSector(definition.PayloadStrengthSlider!, 2, tint.Lightened(0.34f));
            AddSector(speed, 1, new Color("71d8ff"));
            return;
        }

        var ring = definition.Sliders.Count <= 2 ? CreateRing() : null;
        if (ring != null)
            face.AddChild(ring);

        foreach (var slider in definition.Sliders.Values)
        {
            if (ring != null)
            {
                var dial = new OrganelleDial
                {
                    Colour = definition.Sliders.Count == 1 ? tint :
                        controls.Count == 0 ? tint.Darkened(0.24f) : tint.Lightened(0.34f),
                };
                ring.AddChild(dial);
                Bind(slider, dial);
            }
            else
            {
                var label = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
                label.AddThemeFontOverride("font", Title.GetThemeFont("font"));
                label.AddThemeFontSizeOverride("font_size", 13);
                body.AddChild(label);
                var range = new HSlider { Scrollable = false, CustomMinimumSize = new Vector2(0, 18) };
                body.AddChild(range);
                Bind(slider, range, label);
            }
        }

        void AddSector(OrganelleSlider slider, int index, Color colour)
        {
            var dial = new OrganelleDial
            {
                Colour = colour,
                ShowSectorValue = true,
                CustomMinimumSize = Vector2.One * OrganelleDial.Diameter,
                SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
            };
            dial.SetSector(index, 3);
            face.AddChild(dial);
            Bind(slider, dial);
        }

        void Bind(OrganelleSlider slider, Godot.Range range, Label? label = null)
        {
            range.Name = slider.InternalName;
            range.AccessibilityName = slider.Name;
            range.MinValue = slider.Min;
            range.MaxValue = slider.Max;
            range.Step = 1;
            controls.Add((slider, range, label));
            bool dragging = false;
            range.ValueChanged += value =>
            {
                ShowSetting(slider, range, label);
                if (slider.Effect == OrganelleSlider.Kind.Yield && mainProcess?.InternalName == slider.Process)
                    ShowProcess(slider.Apply(new TweakedProcess(mainProcess, 1), (int)value).Process);

                change(slider, (int)value, dragging);
            };

            void EndDrag(bool changed)
            {
                dragging = false;
                change(slider, (int)range.Value, false);
            }

            if (range is HSlider horizontal)
            {
                horizontal.DragStarted += () => dragging = true;
                horizontal.DragEnded += EndDrag;
            }
            else
            {
                var dial = (OrganelleDial)range;
                if (definition.IconColour != null)
                    dial.HighlightChanged += UpdateProjection;

                dial.DragStarted += () => dragging = true;
                dial.DragEnded += EndDrag;
            }
        }
    }

    private void SetIconHover(bool hovered)
    {
        iconHovered = hovered;
        SetProcess(true);
    }

    private void UpdateProjection()
    {
        float left = ((OrganelleDial)controls[0].Range).Highlight;
        float right = controls.Count == 1 ? left : ((OrganelleDial)controls[1].Range).Highlight;
        SetDialHighlights(icon, left, right);
        if (controls.Count == 3)
            icon.SetInstanceShaderParameter(TopActivity, ((OrganelleDial)controls[2].Range).Highlight);
    }
}
