using System;
using Godot;

/// <summary>
///   Shared structure card for the two cell-wide settings. Bacterial shape controls belong to the
///   icon's upgrade tree. The heading opens membrane selection and its detailed readings.
/// </summary>
public partial class MembraneCard : PanelContainer
{
#pragma warning disable CA2213 // Child controls
    private readonly OrganelleDial volume = new()
    {
        Name = "CellVolume",
        Colour = new Color("61dcfa"),
        MinValue = 35,
        MaxValue = 800,
        Step = 5,
        Value = 100,
        ValueSuffix = "%",
    };

    private readonly OrganelleDial fluidity = new() { Name = "Fluidity", Colour = new Color("63ebbb") };

    private readonly Label cost = new();
    private readonly Label health = new();
    private readonly ProgressBar costGauge = new();
    private readonly ProgressBar healthGauge = new();

    private float? originalCost;
    private float? originalHealth;

    public VBoxContainer Details { get; } = new() { Name = "Details" };

    public Button Heading { get; } = new()
    {
        Name = "Heading",
        Flat = true,
        SizeFlagsHorizontal = SizeFlags.ExpandFill,
        Alignment = HorizontalAlignment.Left,
        TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
        MouseDefaultCursorShape = CursorShape.PointingHand,
    };
#pragma warning restore CA2213

    internal OrganelleDial Volume => volume;
    internal OrganelleDial Fluidity => fluidity;

    public void Initialize(Slider rigidity, BacterialFormSelector form, Action<int, bool> changeVolume)
    {
        Name = "Membrane";
        Heading.Text = Localization.Translate("MEMBRANE");
        Heading.ThriveTooltip = Localization.Translate("MEMBRANE_TYPES");
        Heading.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
        var (_, _, face) = OrganelleCard.CreateFrame(this, new VBoxContainer(), Heading);

        var ring = OrganelleCard.CreateRing();
        volume.AccessibilityName = volume.ThriveTooltip = Localization.Translate("STRUCTURE_VOLUME");
        fluidity.AccessibilityName = fluidity.ThriveTooltip = Localization.Translate("STRUCTURE_FLUIDITY");

        fluidity.MinValue = -rigidity.MaxValue;
        fluidity.MaxValue = -rigidity.MinValue;
        fluidity.Step = rigidity.Step;
        SetRigidity(rigidity.Value);
        ring.AddChild(volume);
        ring.AddChild(fluidity);
        face.AddChild(ring);
        form.Reparent(face, false);
        form.VisibilityChanged += UpdateForm;
        UpdateForm();

        volume.ValueChanged += value => changeVolume((int)value - 100, volume.Dragging);
        volume.DragEnded += _ => changeVolume((int)volume.Value - 100, false);
        fluidity.ValueChanged += _ =>
        {
            if (!fluidity.Dragging)
                ApplyFluidity();
        };
        fluidity.DragEnded += _ => ApplyFluidity();

        void ApplyFluidity()
        {
            rigidity.Value = -fluidity.Value;
            SetRigidity(rigidity.Value);
        }

        void UpdateForm()
        {
            volume.Visible = form.Visible;
            fluidity.SetSplit(form.Visible);
        }
    }

    public void InitializeDetails(CollapsibleList types, Control morphology)
    {
        Details.AddThemeConstantOverride("separation", 5);
        AddReading("OSMOREGULATION", cost, costGauge, SimulationParameters.GetCompound(Compound.ATP).LoadedIcon);
        AddReading("HEALTH", health, healthGauge, GD.Load<Texture2D>("res://assets/textures/gui/bevel/HealthIcon.png"));
        Details.AddChild(new HSeparator());

        // Keep the original sliders with their existing bindings.
        morphology.Reparent(Details, false);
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

        Details.AddChild(new HSeparator());
        types.Reparent(Details, false);
    }

    public void SetVolume(int change)
    {
        volume.SetValueNoSignal(100 + change);
        volume.QueueRedraw();
    }

    public void ApplyReadingStyle(LabelSettings reading)
    {
        cost.LabelSettings = reading;
        health.LabelSettings = reading;

        var morphology = Details.GetNode<Control>("Morphology");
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
        fluidity.SetValueNoSignal(-value);
        fluidity.QueueRedraw();
    }

    public void UpdateReadings(float atp, float hp)
    {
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
        bar.ThriveTooltip = Localization.Translate("STRUCTURE_OPENING_VALUE").FormatSafe(original.ToString("0.###"));
    }

    private HBoxContainer AddLine(string title, Label value)
    {
        var line = new HBoxContainer();
        Details.AddChild(line);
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
        Details.AddChild(gauge);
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
}
