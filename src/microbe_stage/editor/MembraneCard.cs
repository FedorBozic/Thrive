using System;
using Godot;

/// <summary>
///   Shared structure card for cell-wide settings. Bacterial shape controls belong to the
///   icon's upgrade tree. The detailed readings appear with protein allocation.
/// </summary>
public partial class MembraneCard : PanelContainer
{
#pragma warning disable CA2213 // Child controls
    private readonly OrganelleDial volume = new()
    {
        Name = "CellVolume",
        ShowSectorValue = true,
        Colour = new Color("61dcfa"),
        MinValue = 35,
        MaxValue = 800,
        Step = 5,
        Value = 100,
        ValueSuffix = "%",
    };

    private readonly OrganelleDial fluidity = new()
    {
        Name = "Fluidity",
        Colour = new Color("63ebbb"),
        ShowSectorValue = true,
    };

    private readonly Label cost = new();
    private readonly OrganelleDial permeability = new()
    {
        Name = "IonPermeability",
        Colour = new Color("ffbf73"),
        MinValue = 70,
        MaxValue = 100,
        Step = 15,
        Value = 100,
        ValueSuffix = "%",
        ShowSectorValue = true,
    };
    private readonly GridContainer breakdown = new() { Name = "MaintenanceBreakdown", Columns = 2 };
    private readonly Label health = new();
    private readonly ProgressBar costGauge = new();
    private readonly ProgressBar healthGauge = new();

    private float? originalCost;
    private float? originalHealth;

    public VBoxContainer Details { get; } = new() { Name = "Details" };

    public Label Heading { get; } = new()
    {
        Name = "Heading",
        Text = "MEMBRANE",
        SizeFlagsHorizontal = SizeFlags.ExpandFill,
        TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
    };
#pragma warning restore CA2213

    internal OrganelleDial Volume => volume;
    internal OrganelleDial Fluidity => fluidity;
    internal OrganelleDial Permeability => permeability;

    public void Initialize(Slider rigidity, BacterialFormSelector form, Action<int, bool> changeVolume,
        Action<MembraneComposition> changeComposition)
    {
        Name = "Membrane";
        var (_, _, face) = OrganelleCard.CreateFrame(this, new VBoxContainer(), Heading);

        volume.AccessibilityName = volume.ThriveTooltip = Localization.Translate("STRUCTURE_VOLUME");
        fluidity.AccessibilityName = fluidity.ThriveTooltip = Localization.Translate("STRUCTURE_FLUIDITY");
        permeability.AccessibilityName = permeability.ThriveTooltip =
            Localization.Translate("MEMBRANE_ION_PERMEABILITY");

        fluidity.MinValue = -rigidity.MaxValue;
        fluidity.MaxValue = -rigidity.MinValue;
        fluidity.Step = rigidity.Step;
        SetRigidity(rigidity.Value);

        // Configure sectors before adding the controls. Otherwise the second dial initializes as a half-ring.
        volume.SetSector(0, 3);
        fluidity.SetSector(2, 3);
        permeability.SetSector(1, 3);
        foreach (var dial in new[] { volume, fluidity, permeability })
        {
            dial.CustomMinimumSize = Vector2.One * OrganelleDial.Diameter;
            dial.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
            dial.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            face.AddChild(dial);
        }

        permeability.ValueChanged += _ =>
        {
            if (!permeability.Dragging)
                changeComposition(SelectedComposition());
        };
        permeability.DragEnded += _ => changeComposition(SelectedComposition());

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

        MembraneComposition SelectedComposition()
        {
            return (MembraneComposition)(int)((permeability.MaxValue - permeability.Value) / permeability.Step);
        }

        void UpdateForm()
        {
            volume.Visible = form.Visible;
            permeability.Visible = form.Visible;
            fluidity.SetSector(form.Visible ? 2 : 0, form.Visible ? 3 : 0);
        }
    }

    public void InitializeDetails(Control morphology)
    {
        Details.AddThemeConstantOverride("separation", 5);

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
        AddReading("OSMOREGULATION", cost, costGauge, SimulationParameters.GetCompound(Compound.ATP).LoadedIcon);
        breakdown.AddThemeConstantOverride("v_separation", 1);
        Details.AddChild(breakdown);
        AddReading("HEALTH", health, healthGauge, GD.Load<Texture2D>("res://assets/textures/gui/bevel/HealthIcon.png"));
    }

    public void SetComposition(MembraneComposition composition)
    {
        var shape = new MorphologySettings { Composition = composition };
        permeability.SetValueNoSignal(100 * shape.MembraneProperties.IonPermeability);
        permeability.QueueRedraw();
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

    public void UpdateReadings(CellularMaintenance maintenance, float hp)
    {
        float atp = maintenance.Total;
        originalCost ??= atp;
        originalHealth ??= hp;
        cost.Text = $"{atp:0.###} ATP/s";
        health.Text = $"{hp:0.#} HP";
        SetGauge(costGauge, atp, originalCost.Value, true);
        SetGauge(healthGauge, hp, originalHealth.Value, false);

        int index = 0;
        foreach (var (title, amount) in MaintenanceDisplay.Lines(maintenance))
        {
            SetDetail(index++, title, false);
            SetDetail(index++, amount, true);
        }

        while (index < breakdown.GetChildCount())
            breakdown.GetChild<Label>(index++).Hide();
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

    private void SetDetail(int index, string text, bool number)
    {
        if (index == breakdown.GetChildCount())
        {
            var label = new Label { MouseFilter = MouseFilterEnum.Ignore };
            label.AddThemeFontSizeOverride("font_size", 13);
            if (number)
            {
                label.HorizontalAlignment = HorizontalAlignment.Right;
            }
            else
            {
                label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                label.Modulate = new Color("bdd6e5");
            }

            breakdown.AddChild(label);
        }

        var detail = breakdown.GetChild<Label>(index);
        detail.Text = text;
        detail.Show();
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
