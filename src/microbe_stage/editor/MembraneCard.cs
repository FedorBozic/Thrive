using System;
using Godot;

/// <summary>
///   Compact membrane controls for the structure list. The original editor sliders remain the source
///   of truth for edit limits, mutation costs and undo.
/// </summary>
public partial class MembraneCard : VBoxContainer
{
#pragma warning disable CA2213 // Child controls
    private readonly VBoxContainer details = new() { Name = "Details" };
    private readonly Label fluidity = new();
    private readonly HSlider fluiditySlider = new() { Name = "Fluidity" };
    private readonly Label cost = new();
    private readonly Label health = new();
    private readonly ProgressBar costGauge = new();
    private readonly ProgressBar healthGauge = new();
    private Button header = null!;
#pragma warning restore CA2213

    private float? originalCost;
    private float? originalHealth;

    public static Button Header(string title, Texture2D? icon, bool expanded = false)
    {
        var button = new Button
        {
            Name = "Expand",
            Text = title,
            Icon = icon,
            ExpandIcon = true,
            Alignment = HorizontalAlignment.Left,
            CustomMinimumSize = new Vector2(0, 44),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            ToggleMode = true,
            ButtonPressed = expanded,
        };
        var accent = Color.FromString(Settings.Instance.InterfaceAccent.Value, Colors.SkyBlue);
        button.AddThemeConstantOverride("icon_max_width", 29);
        button.AddThemeConstantOverride("h_separation", 10);
        var heading = GD.Load<LabelSettings>("res://src/gui_common/fonts/Title-SemiBold-AlmostSmaller.tres");
        button.AddThemeFontOverride("font", heading.Font);
        button.AddThemeFontSizeOverride("font_size", 17);
        foreach (var state in new[] { "normal", "hover", "pressed", "hover_pressed" })
        {
            var background = new StyleBoxFlat
            {
                ContentMarginLeft = 9,
                ContentMarginRight = 32,
                BgColor = state == "normal" ? new Color("102c3b80") : new Color("174359ab"),
                BorderWidthBottom = state == "normal" ? 1 : 2,
                BorderColor = accent with { A = state == "normal" ? 0.34f : 0.85f },
            };
            button.AddThemeStyleboxOverride(state, background);
            button.AddThemeColorOverride("font_" + state + "_color", heading.FontColor);
        }

        button.AddThemeColorOverride("font_color", new Color("e3f4ff"));
        var indicator = new Label
        {
            Text = expanded ? "−" : "+",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
            Modulate = accent,
        };
        indicator.AddThemeFontSizeOverride("font_size", 24);
        button.AddChild(indicator);
        indicator.SetAnchorsAndOffsetsPreset(LayoutPreset.RightWide);
        indicator.OffsetLeft = -32;
        button.Toggled += open => indicator.Text = open ? "−" : "+";
        return button;
    }

    /// <summary>
    ///   Reveal the natural layout through a moving clip, so text and sliders never stretch.
    ///   Measure again when translations, wrapped labels or membrane options change height.
    /// </summary>
    public static void AddDetails(Container parent, Button toggle, Control body)
    {
        var clip = new Control
        {
            Name = "Reveal",
            ClipContents = true,
            MouseFilter = MouseFilterEnum.Pass,
            Visible = toggle.ButtonPressed,
        };
        parent.AddChild(clip);
        clip.AddChild(body);
        body.SetAnchorsAndOffsetsPreset(LayoutPreset.TopWide);
        float progress = toggle.ButtonPressed ? 1 : 0;
        Tween? motion = null;
        body.MinimumSizeChanged += Measure;
        Measure();
        toggle.Toggled += open =>
        {
            motion?.Kill();
            clip.Show();
            float target = open ? 1 : 0;
            float duration = Math.Clamp(body.GetCombinedMinimumSize().Y / 1200, 0.25f, 0.38f);
            motion = clip.CreateTween();
            motion.TweenMethod(Callable.From<float>(Reveal), progress, target,
                    duration * MathF.Sqrt(MathF.Abs(target - progress)))
                .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
            motion.Finished += () =>
            {
                clip.Visible = open;
                motion = null;
            };
        };

        void Measure()
        {
            clip.CustomMinimumSize = new Vector2(0, body.GetCombinedMinimumSize().Y * progress);
        }

        void Reveal(float fraction)
        {
            progress = fraction;
            float fade = Math.Clamp(fraction / 0.7f, 0, 1);
            body.Modulate = Colors.White with { A = fade * fade * (3 - 2 * fade) };
            Measure();
        }
    }

    public void Initialize(Slider rigidity, CollapsibleList types, Control morphology, BacterialFormSelector form)
    {
        Name = "Membrane";
        header = Header("MEMBRANE", null);
        AddChild(header);
        form.Reparent(this, false);
        form.VisibilityChanged += UpdateTitle;
        UpdateTitle();
        AddDetails(this, header, details);
        details.AddThemeConstantOverride("separation", 5);
        AddReading("OSMOREGULATION", cost, costGauge, SimulationParameters.GetCompound(Compound.ATP).LoadedIcon);
        AddReading("HEALTH", health, healthGauge, GD.Load<Texture2D>("res://assets/textures/gui/bevel/HealthIcon.png"));
        details.AddChild(new HSeparator());
        AddSlider(Localization.Translate("STRUCTURE_FLUIDITY"), fluidity, fluiditySlider, -rigidity.MaxValue,
            -rigidity.MinValue, rigidity.Step);
        fluiditySlider.RegisterToolTipForControl("rigiditySlider", "editor");

        // Keep the original sliders with their existing bindings.
        morphology.Reparent(details, false);
        foreach (var row in new[] { "InteriorRow", "SurfaceRow", "EnzymesRow" })
            morphology.GetNode<Control>(row).Hide();

        foreach (var name in new[] { "Organic", "Hydrolase" })
        {
            var row = morphology.GetNode<HBoxContainer>(name + "Row");
            var slider = morphology.GetNode<Slider>(name);
            slider.Reparent(row, false);
            row.MoveChild(slider, 1);
            slider.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            slider.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            slider.CustomMinimumSize = new Vector2(98, 24);
            var value = row.GetNode<Label>("Value");
            value.CustomMinimumSize = new Vector2(49, 0);
            value.HorizontalAlignment = HorizontalAlignment.Right;
        }

        details.AddChild(new HSeparator());
        types.Reparent(details, false);
        fluiditySlider.ValueChanged += value =>
        {
            rigidity.Value = -value;
            SetRigidity(rigidity.Value);
        };

        void UpdateTitle()
        {
            header.Text = form.Visible ? Localization.Translate("MORPHOLOGY_AND_MEMBRANE") : "MEMBRANE";
        }
    }

    public void ApplyReadingStyle(LabelSettings reading)
    {
        foreach (var label in new[] { cost, health, fluidity })
            label.LabelSettings = reading;

        var morphology = details.GetNode<Control>("Morphology");
        foreach (Label label in morphology.FindChildren("Value", "Label", true, false))
            label.LabelSettings = reading;

        foreach (Label label in morphology.FindChildren("Name", "Label", true, false))
        {
            label.AddThemeFontSizeOverride("font_size", 13);
            label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            label.CustomMinimumSize = new Vector2(100, 0);
        }
    }

    public void SetRigidity(double value)
    {
        fluiditySlider.SetValueNoSignal(-value);
        fluidity.Text = (-value).ToString("+0;-0;0");
    }

    public void UpdateReadings(MembraneType membrane, float atp, float hp)
    {
        header.Icon = membrane.LoadedIcon;
        header.TooltipText = membrane.Name;
        originalCost ??= atp;
        originalHealth ??= hp;
        cost.Text = $"{atp:0.###} ATP/s";
        health.Text = $"{hp:0.#} HP";
        SetGauge(costGauge, atp, originalCost.Value, true);
        SetGauge(healthGauge, hp, originalHealth.Value, false);
    }

    private static void SetGauge(ProgressBar bar, float value, float original, bool expense)
    {
        bar.MaxValue = Math.Max(0.001, Math.Max(value, original * 2));
        bar.Value = value;
        var marker = bar.GetChild<ColorRect>(0);
        float fraction = (float)(original / bar.MaxValue);
        marker.AnchorLeft = fraction;
        marker.AnchorRight = fraction;
        var fill = (StyleBoxFlat)bar.GetThemeStylebox("fill");
        fill.BgColor = expense ? new Color("ff997b") : new Color("73dec1");
        bar.TooltipText = Localization.Translate("STRUCTURE_OPENING_VALUE").FormatSafe(original.ToString("0.###"));
    }

    private HBoxContainer AddLine(string title, Label value)
    {
        var line = new HBoxContainer();
        details.AddChild(line);
        var label = new Label { Text = title, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        label.AddThemeFontSizeOverride("font_size", 14);
        line.AddChild(label);
        value.AddThemeFontSizeOverride("font_size", 14);
        line.AddChild(value);
        return line;
    }

    private void AddReading(string title, Label value, ProgressBar gauge, Texture2D? texture)
    {
        var line = AddLine(title, value);
        var icon = new TextureRect
        {
            Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(18, 18),
        };
        line.AddChild(icon);
        line.MoveChild(icon, 0);
        gauge.ShowPercentage = false;
        gauge.Step = 0;
        gauge.CustomMinimumSize = new Vector2(0, 5);
        gauge.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = new Color("203748") });
        gauge.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = Colors.White });
        details.AddChild(gauge);
        gauge.AddChild(new ColorRect
        {
            Color = new Color("e5f5ff"),
            AnchorBottom = 1,
            OffsetTop = -2,
            OffsetBottom = 2,
            OffsetLeft = -1,
            OffsetRight = 1,
            MouseFilter = MouseFilterEnum.Ignore,
        });
    }

    private void AddSlider(string title, Label value, HSlider slider, double min, double max, double step)
    {
        var line = AddLine(title, value);
        slider.MinValue = min;
        slider.MaxValue = max;
        slider.Step = step;
        slider.Scrollable = false;
        slider.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        slider.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        slider.CustomMinimumSize = new Vector2(105, 24);
        line.AddChild(slider);
        line.MoveChild(slider, 1);
        value.CustomMinimumSize = new Vector2(49, 0);
        value.HorizontalAlignment = HorizontalAlignment.Right;
    }
}
