using System;
using System.Collections.Generic;
using Godot;

/// <summary>
///   Applies the microbe HUD theme to the editor without changing the shared panel scenes.
/// </summary>
internal sealed class EditorReadoutStyle : IDisposable
{
    public static readonly Color UnusedCapacity = new("405e71");

    private readonly EditorProjection projection;

#pragma warning disable CA2213 // Owned by the editor scene
    private readonly EditorHoverLinks links = new();
    private readonly BacterialSystemsPanel systems;
    private readonly OrganismStatisticsPanel statistics;
    private readonly CellStatDistribution health = new();
    private readonly CellStatDistribution speed = new();
#pragma warning restore CA2213

    private readonly ShaderMaterial glass = new()
    {
        Shader = GD.Load<Shader>("res://shaders/EnvironmentGlass.gdshader"),
    };

    private readonly StyleBoxFlat tooltipSurface = new()
    {
        BgColor = new Color("061825ee"),
        BorderWidthTop = 2,
        ShadowSize = 5,
        ShadowColor = new Color("010b163d"),
    };

    private readonly StyleBoxFlat reaction = new() { BgColor = new Color("193e538c") };
    private readonly List<Action> restoreTooltip = new();
    private Control? activeTooltip;
    private bool linksDirty = true;
    private (float Body, float Motors) thrust;

    private (Vector2 Direction, Vector4 Pane) reflection;

    public EditorReadoutStyle(CellEditorComponent editor, OrganismStatisticsPanel statistics,
        EditorAutoEvoPredictionPanel prediction)
    {
        this.statistics = statistics;
        const string fonts = "res://src/gui_common/fonts/";
        var heading = GD.Load<LabelSettings>(fonts + "Title-SemiBold-AlmostSmaller.tres");
        var section = GD.Load<LabelSettings>(fonts + "Title-SemiBold-Tiny.tres");
        var body = (LabelSettings)GD.Load<LabelSettings>(fonts + "Body-Regular-Small.tres").Duplicate();
        body.FontColor = new Color("bed6e2");
        body.FontSize = 13;
        var reading = new LabelSettings
        {
            Font = GD.Load<Font>("res://assets/fonts/variants/RobotoMono-Regular.tres"),
            FontColor = new Color("e3f5fa"),
            FontSize = 13,
            ShadowSize = 1,
            ShadowColor = new Color("000a10b3"),
            ShadowOffset = Vector2.Down,
        };

        tooltipSurface.BorderColor = Color.FromString(Settings.Instance.InterfaceAccent.Value, Colors.SkyBlue);
        var native = (StyleBoxFlat)tooltipSurface.Duplicate();
        native.SetContentMarginAll(9);
        var theme = (Theme)editor.Theme.Duplicate();
        theme.SetStylebox("panel", "TooltipPanel", native);
        theme.SetFontSize("font_size", "TooltipLabel", 14);
        theme.SetColor("font_color", "TooltipLabel", new Color("d5eef9"));
        editor.Theme = theme;
        editor.GetNode<Control>("../MicrobeEditorTabButtons").Theme = theme;
        editor.GetNode<Control>("../EditorCommonBottomLeftButtons").Theme = theme;
        editor.VisibilityChanged += () => UpdateTooltip(null);

        var surface = new StyleBoxFlat { BgColor = new Color("06151d9e") };
        var track = new StyleBoxFlat { BgColor = new Color("142d4077"), ContentMarginLeft = 5 };
        var thumb = new StyleBoxFlat { BgColor = new Color("92cfea88"), ContentMarginLeft = 4 };
        foreach (var panel in new PanelContainer[] { statistics, prediction })
        {
            panel.Material = glass;
            panel.AddThemeStyleboxOverride("panel", surface);
            var stack = panel.GetNode<VBoxContainer>("VBoxContainer");
            var header = stack.GetNode<MarginContainer>("Header");
            header.AddThemeConstantOverride("margin_bottom", 4);
            header.GetNode<Label>(panel == statistics ? "Title" : "HBoxContainer/Title").LabelSettings = heading;
            var scroll = stack.GetNode<ScrollContainer>(panel == statistics ? "Body/ScrollContainer" : "Body");
            var bar = scroll.GetVScrollBar();
            bar.AddThemeStyleboxOverride("scroll", track);
            bar.AddThemeStyleboxOverride("grabber", thumb);
            bar.CustomMinimumSize = new Vector2(6, 0);
            var list = scroll.GetNode<VBoxContainer>("MarginContainer/VBoxContainer");
            var rows = panel == statistics ? list : list.GetNode<VBoxContainer>("VBoxContainer");
            foreach (var child in rows.GetChildren())
            {
                if (child is not CellStatsIndicator row)
                    continue;

                var label = row.GetNode<Label>("Description");
                label.LabelSettings = body;
                label.CustomMinimumSize = new Vector2(80, 0);
                row.GetNode<TextureRect>("Icon").CustomMinimumSize = new Vector2(20, 20);
                var value = row.GetNode<Label>("HBoxContainer/Value");
                value.LabelSettings = reading;
                if (panel == prediction)
                {
                    label.CustomMinimumSize = new Vector2(96, 0);
                    label.SizeFlagsHorizontal = Control.SizeFlags.Fill;
                    value.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                    value.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                    value.HorizontalAlignment = HorizontalAlignment.Right;
                }
            }
        }

        var left = editor.GetNode<PanelContainer>("LeftPanel/MainPanel");
        left.Material = glass;
        var tabs = editor.GetNode<Control>("../MicrobeEditorTabButtons");
        var common = editor.GetNode<Control>("../EditorCommonBottomLeftButtons");
        var tools = editor.GetNode<Control>("EditorComponentBottomLeftButtons");
        var confirm = editor.GetNode<Control>("BottomRight");
        var panels = new[]
        {
            left.GetParent<Control>(), editor.GetNode<Control>("RightPanel"), tabs,
            editor.GetNode<Control>("TopPanel"), editor.GetNode<Control>("MarginContainer"),
        };
        StyleControls(left, track, thumb);
        systems = (BacterialSystemsPanel)left.FindChild("BacterialSystems", true, false);
        var cardStack = systems.GetNode<ScrollContainer>("Scroll");
        cardStack.Material = glass;
        var rail = cardStack.GetVScrollBar();
        rail.CustomMinimumSize = new Vector2(12, 0);

        // Leave space beside the cards while keeping the entire gutter draggable.
        var railStyle = new StyleBoxFlat
        {
            BgColor = new Color("16304396"),
            BorderWidthRight = 7,
            BorderColor = Colors.Transparent,
        };
        rail.AddThemeStyleboxOverride("scroll", railStyle);
        foreach (var state in new[] { "grabber", "grabber_highlight", "grabber_pressed" })
        {
            var handleStyle = (StyleBoxFlat)railStyle.Duplicate();
            handleStyle.BgColor = state == "grabber" ? new Color("92cfeab0") : new Color("bfeaff");
            rail.AddThemeStyleboxOverride(state, handleStyle);
        }

        left.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());

        // Keep a fixed glass header above the cards. Other editor pages still use the full backing.
        left.Draw += () =>
        {
            var size = left.Size;
            if (cardStack.IsVisibleInTree())
                size.Y = (left.GetGlobalTransform().AffineInverse() * cardStack.GlobalPosition).Y - 8;

            left.DrawStyleBox(surface, new Rect2(Vector2.Zero, size));
        };
        cardStack.VisibilityChanged += left.QueueRedraw;
        cardStack.Resized += left.QueueRedraw;
        systems.Membrane.ApplyReadingStyle(reading);
        var addNew = cardStack.GetNode<Button>("List/Acquisition/AddNew");
        addNew.AddThemeFontOverride("font", heading.Font);
        addNew.AddThemeFontSizeOverride("font_size", 17);
        addNew.AddThemeColorOverride("font_color", heading.FontColor);
        var sliderTrack = new StyleBoxFlat { BgColor = new Color("4161799c"), ContentMarginTop = 3 };
        var filled = new StyleBoxFlat { BgColor = new Color("72c5ee"), ContentMarginTop = 3 };
        var handle = new GradientTexture2D
        {
            Width = 6,
            Height = 14,
            Gradient = new Gradient { Colors = new[] { new Color("bbe9ff"), new Color("69bde9") } },
        };
        foreach (HSlider slider in left.FindChildren("*", "HSlider", true, false))
        {
            slider.AddThemeStyleboxOverride("slider", sliderTrack);
            slider.AddThemeStyleboxOverride("grabber_area", filled);
            slider.AddThemeStyleboxOverride("grabber_area_highlight", filled);
            slider.AddThemeIconOverride("grabber", handle);
            slider.AddThemeIconOverride("grabber_highlight", handle);
        }

        foreach (ProgressBar gauge in systems.FindChildren("*", "ProgressBar", true, false))
            gauge.CustomMinimumSize = new Vector2(40, 5);

        StyleControls(tabs, track, thumb);
        StyleControls(confirm, track, thumb);
        StyleToolbar(common, tools);
        var points = left.GetNode<Control>("VBoxContainer/MarginContainer2/MutationPointsBar");
        points.GetNode<TextureRect>("MPIcon").Material =
            GD.Load<ShaderMaterial>("res://src/gui_common/InterfaceAccentIcon.tres");
        var main = points.GetNode<ProgressBar>("MarginContainer/MPBarMain");
        main.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = new Color("245777") });
        points.GetNode<ProgressBar>("MarginContainer/MPBarSubtract")
            .AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = new Color("88cdef") });
        foreach (Label label in main.FindChildren("*", "Label", true, false))
            label.LabelSettings = body;

        var stats = statistics.GetNode<VBoxContainer>(
            "VBoxContainer/Body/ScrollContainer/MarginContainer/VBoxContainer");
        var hp = stats.GetNode<CellStatsIndicator>("Hp");
        var armor = stats.GetNode<CellStatsIndicator>("Armor");
        var swim = stats.GetNode<CellStatsIndicator>("Speed");
        stats.MoveChild(swim, armor.GetIndex() + 1);
        health.Attach(hp, theme, true);
        speed.Attach(swim, theme, false);
        stats.GetNode<Label>("CompoundStorageStatistics/Label").LabelSettings = section;
        stats.GetNode<Label>("CompoundBalanceDisplay/Label").LabelSettings = section;
        stats.GetNode<Label>("HBoxContainer/SpecializationTitle").LabelSettings = body;
        stats.GetNode<Label>("HBoxContainer/SpecializationValue").LabelSettings = reading;
        stats.GetNode<Label>("Generation/Description").LabelSettings = body;
        stats.GetNode<Label>("Generation/Description").SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        stats.GetNode<Label>("Generation/Value").LabelSettings = reading;
        statistics.ATPBalanceNormalText = section;
        statistics.ATPBalanceNotEnoughText = (LabelSettings)section.Duplicate();
        statistics.ATPBalanceNotEnoughText.FontColor = new Color("ff947d");
        var field = new StyleBoxFlat
        {
            BgColor = new Color("173549b0"),
            ContentMarginLeft = 6,
            ContentMarginTop = 3,
            ContentMarginBottom = 3,
        };

        var controls = new[]
        {
            "ATPBalancePanel/VBoxContainer/ATPBalanceMode",
            "CompoundBalanceDisplay/CompoundBalanceMode",
            "ProcessListButton",
        };

        foreach (var path in controls)
        {
            var button = stats.GetNode<Button>(path);
            button.AddThemeStyleboxOverride("normal", field);
            button.AddThemeFontSizeOverride("font_size", 13);
        }

        var balance = stats.GetNode<VBoxContainer>("ATPBalancePanel/VBoxContainer/ATPBarContainer");
        foreach (var child in balance.GetChildren())
        {
            if (child is not HBoxContainer line)
                continue;

            var segments = line.GetChild<SegmentedBar>(0);
            segments.CustomMinimumSize = new Vector2(176, 19);

            // Segment icons use the current height before the first container layout pass.
            segments.Size = new Vector2(segments.Size.X, 19);
            segments.Modulate = Colors.White with { A = 0.78f };
            var value = line.GetNode<Label>("Label");
            value.LabelSettings = reading;
            value.HorizontalAlignment = HorizontalAlignment.Right;
        }

        var predictionStack = prediction.GetNode<VBoxContainer>("VBoxContainer");
        var separator = new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore };
        predictionStack.AddChild(separator);
        predictionStack.MoveChild(separator, 1);
        var forecast = predictionStack.GetNode<VBoxContainer>("Body/MarginContainer/VBoxContainer");
        forecast.GetNode<Label>("HBoxContainer/HFlowContainer/SuggestionLabel").LabelSettings = body;
        foreach (var key in new[] { "Best", "Worst" })
        {
            var patch = forecast.GetNode<VBoxContainer>("VBoxContainer/" + key);
            patch.GetNode<Label>("Label").LabelSettings = section;
            patch.GetNode<Label>("Value").LabelSettings = reading;
        }

        var right = statistics.GetParent<Container>();
        right.AddChild(systems.Capacity);
        right.MoveChild(systems.Capacity, 0);
        editor.AddChild(links);
        links.Initialize(panels[0], panels[1], cardStack,
            statistics.GetNode<ScrollContainer>("VBoxContainer/Body/ScrollContainer"), systems.Capacity);
        systems.Capacity.Initialize(links, panels[1], glass, surface);
        projection = new EditorProjection(editor, panels, cardStack);
    }

    // Keep linear progress so reversing direction mid-fade picks up from the current brightness.
    public static float AdvanceRingHighlight(float progress, float target, double delta)
    {
        float step = (float)delta / 0.16f;
        return Math.Clamp(target, progress - step, progress + step);
    }

    public static void DrawRingTrack(CanvasItem canvas, Vector2 centre, float radius)
    {
        canvas.DrawArc(centre, radius, 0, MathF.Tau, 96, new Color("071c2a"), 8, true);
        canvas.DrawArc(centre, radius + 7, 0, MathF.Tau, 96, new Color("85cffc44"), 1, true);
    }

    public static void DrawRingSegment(CanvasItem canvas, Vector2 centre, float radius, float start, float end,
        Color tint, float highlight)
    {
        tint = tint.Lightened(0.35f * highlight);

        if (Settings.Instance.GUILightEffectsEnabled)
            canvas.DrawArc(centre, radius, start, end, 64, tint with { A = 0.16f }, 10, true);

        canvas.DrawArc(centre, radius, start, end, 64, tint, 5.5f + 2.5f * highlight, true);
    }

    public void Dispose()
    {
        UpdateTooltip(null);
        tooltipSurface.Dispose();
        reaction.Dispose();
        glass.Dispose();
        projection.Dispose();
    }

    public void CompareCells(PatchMap map, Patch patch)
    {
        CellStatDistribution.Populate(map, patch, health, speed);
    }

    public void SelectPatch(Patch patch)
    {
        health.SelectPatch(patch);
        speed.SelectPatch(patch);
    }

    public void AlignControls(Vector2 point)
    {
        projection.AlignControls(point);
    }

    public void InvalidateLinks()
    {
        linksDirty = true;
    }

    public void UpdateThrust((float Body, float Motors) value)
    {
        thrust = value;
        InvalidateLinks();
    }

    public void Update(Control panel, double delta)
    {
        HudGlassReflection.Update(panel, glass, ref reflection);
        projection.Update(panel, delta);
        if (linksDirty)
        {
            links.Clear();
            statistics.AddContributorLinks(links, systems, thrust);
            links.AddAlias(health, health.Indicator);
            links.AddAlias(speed, speed.Indicator);
            linksDirty = false;
        }

        links.Update(delta);
        UpdateTooltip(panel.IsVisibleInTree() ? ToolTipManager.Instance.MainToolTip?.ToolTipNode : null);
    }

    private static void StyleControls(Control panel, StyleBox track, StyleBox thumb)
    {
        var normal = new StyleBoxFlat
        {
            BgColor = new Color("123248a8"),
            ContentMarginTop = 5,
            ContentMarginBottom = 5,
            ContentMarginLeft = 5,
            ContentMarginRight = 5,
        };
        var hover = (StyleBoxFlat)normal.Duplicate();
        hover.BgColor = new Color("255068cc");
        var active = (StyleBoxFlat)normal.Duplicate();
        active.BgColor = new Color("235474dd");
        active.BorderWidthBottom = 2;
        active.BorderColor = Color.FromString(Settings.Instance.InterfaceAccent.Value, Colors.SkyBlue);

        // Selected organelle and membrane glyphs use black ink.
        var selectedPart = (StyleBoxFlat)active.Duplicate();
        selectedPart.BgColor = active.BorderColor.Lightened(0.24f) with { A = 0.87f };
        foreach (Button button in panel.FindChildren("*", "Button", true, false))
        {
            if (button is CheckBox or CheckButton or OptionButton or ColorPickerButton || button.Name == "Expand")
                continue;

            button.AddThemeStyleboxOverride("normal", button.Name == "ConfirmButton" ? active : normal);
            button.AddThemeStyleboxOverride("hover", hover);
            var pressed = button.GetParent().GetParent() is MicrobePartSelection ? selectedPart : active;
            button.AddThemeStyleboxOverride("pressed", pressed);
            button.AddThemeStyleboxOverride("hover_pressed", pressed);
            button.AddThemeColorOverride("font_pressed_color", Colors.White);
            button.AddThemeColorOverride("font_hover_pressed_color", Colors.White);
            if (!button.HasThemeColorOverride("font_color"))
                button.AddThemeColorOverride("font_color", new Color("cee8f5"));
        }

        foreach (ScrollContainer scroll in panel.FindChildren("*", "ScrollContainer", true, false))
        {
            var bar = scroll.GetVScrollBar();
            bar.AddThemeStyleboxOverride("scroll", track);
            bar.AddThemeStyleboxOverride("grabber", thumb);
            bar.CustomMinimumSize = new Vector2(6, 0);
        }
    }

    private static void StyleToolbar(Control common, Control tools)
    {
        var atlas = GD.Load<Texture2D>("res://assets/textures/gui/microbe_toolbar.svg");
        foreach (var (key, column) in new[] { ("MenuButton", 0), ("StatisticsButton", 6), ("HelpButton", 9) })
        {
            var button = common.GetNode<TextureButton>("HBoxContainer/" + key);
            var icon = new AtlasTexture { Atlas = atlas, Region = new Rect2(column * 32, 0, 32, 32) };
            HUDBottomBar.StyleToolbarButton(button, icon);
        }

        var strip = new StyleBoxFlat
        {
            BgColor = new Color("051722bc"),
            ContentMarginLeft = 8,
            ContentMarginRight = 8,
        };
        var field = tools.GetNode<LineEdit>("HBoxContainer/HBoxContainer/SpeciesName");
        field.AddThemeStyleboxOverride("normal", strip);
        var focus = (StyleBoxFlat)strip.Duplicate();
        focus.BorderWidthBottom = 1;
        focus.BorderColor = new Color("83dcff");
        field.AddThemeStyleboxOverride("focus", focus);
        var editIcons = GD.Load<Texture2D>("res://assets/textures/gui/editor_toolbar.svg");
        var buttons = tools.GetNode<Control>("HBoxContainer");
        var symmetry = buttons.GetNode<BaseButton>("SymmetryButton");
        symmetry.GetNode<TextureRect>("SymmetryIcon").Material =
            GD.Load<ShaderMaterial>("res://src/gui_common/InterfaceAccentIcon.tres");
        HUDBottomBar.StyleToolbarButton(symmetry, null);
        var keys = new[] { "UndoButton", "RedoButton", "NewButton", "HBoxContainer/RandomizeButton" };
        for (int i = 0; i < keys.Length; ++i)
        {
            var icon = new AtlasTexture { Atlas = editIcons, Region = new Rect2(i * 32, 0, 32, 32) };
            HUDBottomBar.StyleToolbarButton(buttons.GetNode<BaseButton>(keys[i]), icon);
        }

        foreach (var root in new[] { common, tools })
        {
            var row = root.GetNode<HBoxContainer>("HBoxContainer");
            row.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            row.Draw += () => row.DrawStyleBox(strip, new Rect2(Vector2.Zero, row.Size));
        }
    }

    // The manager reuses its tooltip controls in other stages. Scope overrides to the current hover.
    private void UpdateTooltip(Control? tooltip)
    {
        if (activeTooltip == tooltip)
            return;

        foreach (var restore in restoreTooltip)
            restore();

        restoreTooltip.Clear();
        activeTooltip = tooltip;
        if (tooltip == null)
            return;

        var oldMaterial = tooltip.Material;
        tooltip.Material = glass;
        restoreTooltip.Add(() =>
        {
            if (GodotObject.IsInstanceValid(tooltip))
                tooltip.Material = oldMaterial;
        });
        OverrideBox(tooltip, "panel", tooltipSurface);
        foreach (Control child in tooltip.FindChildren("*", "Control", true, false))
        {
            if (child is ProcessList list)
            {
                // ProcessList creates its equations only after the tooltip becomes visible.
                list.ChildEnteredTree += StyleEquation;
                restoreTooltip.Add(() =>
                {
                    if (GodotObject.IsInstanceValid(list))
                        list.ChildEnteredTree -= StyleEquation;
                });
            }
            else if (child is ChemicalEquation)
            {
                StyleEquation(child);
            }
            else if (child is HSeparator)
            {
                var line = new StyleBoxLine { Color = tooltipSurface.BorderColor with { A = 0.5f } };
                OverrideBox(child, "separator", line);
            }
            else if (child is Label label && label.Name == "Title")
            {
                var original = label.LabelSettings;
                label.LabelSettings = GD.Load<LabelSettings>("res://src/gui_common/fonts/Title-SemiBold-Smaller.tres");
                restoreTooltip.Add(() =>
                {
                    if (GodotObject.IsInstanceValid(label))
                        label.LabelSettings = original;
                });
            }
        }
    }

    private void StyleEquation(Node node)
    {
        if (node is not ChemicalEquation equation)
            return;

        foreach (var state in new[] { "normal", "pressed", "disabled", "hover", "hover_pressed" })
            OverrideBox(equation, state, reaction);

        var original = equation.DefaultTitleFont;
        var title = equation.GetNode<Label>("MarginContainer/VBoxContainer/HBoxContainer/Label");
        var heading = GD.Load<LabelSettings>("res://src/gui_common/fonts/Title-SemiBold-Tiny.tres");
        equation.DefaultTitleFont = heading;
        if (title.LabelSettings == original)
            title.LabelSettings = heading;

        restoreTooltip.Add(() =>
        {
            if (!GodotObject.IsInstanceValid(equation))
                return;

            equation.DefaultTitleFont = original;
            if (title.LabelSettings == heading)
                title.LabelSettings = original;
        });
    }

    private void OverrideBox(Control control, string key, StyleBox replacement)
    {
        var original = control.HasThemeStyleboxOverride(key) ? control.GetThemeStylebox(key) : null;
        control.AddThemeStyleboxOverride(key, replacement);
        restoreTooltip.Add(() =>
        {
            if (!GodotObject.IsInstanceValid(control))
                return;

            if (original != null)
            {
                control.AddThemeStyleboxOverride(key, original);
            }
            else
            {
                control.RemoveThemeStyleboxOverride(key);
            }
        });
    }
}
