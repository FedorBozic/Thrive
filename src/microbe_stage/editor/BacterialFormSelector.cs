using System;
using System.Collections.Generic;
using Godot;

/// <summary>
///   The bacterial families and their variants. Eligibility always uses the
///   cell at the start of the editor visit, even after switching families, undoing or loading a save.
/// </summary>
public partial class BacterialFormSelector : VBoxContainer
{
#pragma warning disable CA2213 // Child controls
    private readonly HBoxContainer variants = new() { Name = "Variants" };
    private readonly GridContainer rods = new() { Name = "Rods", Columns = 2 };
    private readonly GridContainer branches = new() { Name = "Branches", Columns = 2 };
    private readonly HBoxContainer speculative = new() { Name = "Speculative" };
    private readonly Label guidance = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    private readonly Dictionary<Button, BacterialForm> choices = new();
    private readonly CheckButton leftHanded = new() { Name = "LeftHanded" };
    private Button plate = null!;
    private Button rod = null!;
    private Button branch = null!;
    private Button exotic = null!;
    private Label ringValue = null!;
    private Label thicknessValue = null!;
    private Label lengthValue = null!;
    private Label widthValue = null!;
    private Label countValue = null!;
    private Label angleValue = null!;
    private Label sweepValue = null!;
    private Label amplitudeValue = null!;
    private Label turnsValue = null!;
    private Label spacingValue = null!;
    private Label filamentLengthValue = null!;
    private Label flexibilityValue = null!;
    private Label undulationValue = null!;
    private Label asymmetryValue = null!;
    private Label flatteningValue = null!;
    private Label angularityValue = null!;
#pragma warning restore CA2213

    private MorphologySettings inherited;
    private MorphologySettings current;
    private bool unrestricted;

#pragma warning disable CA2213 // Child controls
    public Slider Asymmetry { get; private set; } = null!;
    public Slider Flattening { get; private set; } = null!;
    public Slider Angularity { get; private set; } = null!;
    public Slider RingRadius { get; private set; } = null!;
    public Slider BandThickness { get; private set; } = null!;
    public Slider Sweep { get; private set; } = null!;
    public Slider Amplitude { get; private set; } = null!;
    public Slider Turns { get; private set; } = null!;
    public Slider Spacing { get; private set; } = null!;
    public Slider ArmLength { get; private set; } = null!;
    public Slider ArmWidth { get; private set; } = null!;
    public Slider ArmCount { get; private set; } = null!;
    public Slider ForkAngle { get; private set; } = null!;
    public Slider FilamentLength { get; private set; } = null!;
    public Slider Flexibility { get; private set; } = null!;
    public Slider Undulation { get; private set; } = null!;
#pragma warning restore CA2213

    public void Initialize(Slider template, Action<MorphologySettings> commit)
    {
        Name = "Form";
        var families = new GridContainer { Name = "Families", Columns = 3 };
        AddChild(families);
        AddChoice(families, BacterialForm.Coccus, Localization.Translate("MORPHOLOGY_COCCUS"));
        rod = AddChoice(families, BacterialForm.Rod, Localization.Translate("MORPHOLOGY_ROD"));
        AddChoice(families, BacterialForm.Pear, Localization.Translate("MORPHOLOGY_PEAR"));
        plate = AddChoice(families, BacterialForm.Disc, Localization.Translate("MORPHOLOGY_PLATE"));
        plate.Name = "Plate";
        branch = AddChoice(families, BacterialForm.SingleStalk, Localization.Translate("MORPHOLOGY_BRANCH"));
        branch.Name = "Branch";
        exotic = AddChoice(families, BacterialForm.Cube, Localization.Translate("MORPHOLOGY_SPECULATIVE"));
        exotic.Name = "Speculative";
        AddChild(speculative);
        AddChoice(speculative, BacterialForm.Cube, Localization.Translate("MORPHOLOGY_CUBE"));
        AddChoice(speculative, BacterialForm.Torus, Localization.Translate("MORPHOLOGY_TORUS"));
        AddChoice(speculative, BacterialForm.Mobius, Localization.Translate("MORPHOLOGY_MOBIUS"));
        AddChild(rods);
        AddChoice(rods, BacterialForm.Rod, Localization.Translate("MORPHOLOGY_SIMPLE_ROD"));
        AddChoice(rods, BacterialForm.Horseshoe, Localization.Translate("MORPHOLOGY_HORSESHOE"));
        AddChoice(rods, BacterialForm.Wave, Localization.Translate("MORPHOLOGY_WAVE"));
        AddChoice(rods, BacterialForm.Spiral, Localization.Translate("MORPHOLOGY_SPIRAL"));
        AddChoice(rods, BacterialForm.Filament, Localization.Translate("MORPHOLOGY_FILAMENT"));
        AddChoice(rods, BacterialForm.Helix, Localization.Translate("MORPHOLOGY_HELIX"));
        AddChild(variants);
        AddChoice(variants, BacterialForm.Disc, Localization.Translate("MORPHOLOGY_DISC"));
        AddChoice(variants, BacterialForm.Triangle, Localization.Translate("MORPHOLOGY_TRIANGLE"));
        AddChoice(variants, BacterialForm.Square, Localization.Translate("MORPHOLOGY_SQUARE"));
        AddChild(branches);
        AddChoice(branches, BacterialForm.SingleStalk, Localization.Translate("MORPHOLOGY_SINGLE_STALK"));
        AddChoice(branches, BacterialForm.TwinStalks, Localization.Translate("MORPHOLOGY_TWIN_STALKS"));
        AddChoice(branches, BacterialForm.YFork, Localization.Translate("MORPHOLOGY_Y_FORK"));
        AddChoice(branches, BacterialForm.TFork, Localization.Translate("MORPHOLOGY_T_FORK"));
        AddChoice(branches, BacterialForm.Star, Localization.Translate("MORPHOLOGY_STAR"));
        AddChoice(branches, BacterialForm.Dendritic, Localization.Translate("MORPHOLOGY_DENDRITIC"));
        guidance.AddThemeFontSizeOverride("font_size", 13);
        AddChild(guidance);

        Asymmetry = AddSlider(template, "PolarAsymmetry", Localization.Translate("MORPHOLOGY_POLAR_ASYMMETRY"),
            out asymmetryValue);
        Flattening = AddSlider(template, "Flattening", Localization.Translate("MORPHOLOGY_FLATTENING"),
            out flatteningValue);
        Angularity = AddSlider(template, "Angularity", Localization.Translate("MORPHOLOGY_ANGULARITY"),
            out angularityValue);
        RingRadius = AddSlider(template, "RingRadius", Localization.Translate("MORPHOLOGY_RING_RADIUS"),
            out ringValue);
        BandThickness = AddSlider(template, "BandThickness", Localization.Translate("MORPHOLOGY_BAND_THICKNESS"),
            out thicknessValue);
        Sweep = AddSlider(template, "Sweep", Localization.Translate("MORPHOLOGY_SWEEP"), out sweepValue);
        Sweep.MaxValue = 300;
        Sweep.MinValue = 150;
        Amplitude = AddSlider(template, "Amplitude", Localization.Translate("MORPHOLOGY_AMPLITUDE"),
            out amplitudeValue);
        Turns = AddSlider(template, "Turns", Localization.Translate("MORPHOLOGY_TURNS"), out turnsValue);
        Turns.Step = 1;
        Turns.MinValue = 4;
        Turns.MaxValue = 9;
        leftHanded.AddThemeFontSizeOverride("font_size", 14);
        leftHanded.Toggled += enabled => commit(current with { LeftHanded = enabled });
        AddChild(leftHanded);
        FilamentLength = AddSlider(template, "FilamentLength", Localization.Translate("MORPHOLOGY_FILAMENT_LENGTH"),
            out filamentLengthValue);
        Flexibility = AddSlider(template, "Flexibility", Localization.Translate("MORPHOLOGY_FLEXIBILITY"),
            out flexibilityValue);
        Undulation = AddSlider(template, "Undulation", Localization.Translate("MORPHOLOGY_UNDULATION"),
            out undulationValue);
        Undulation.MinValue = 0;
        Undulation.TooltipText = Localization.Translate("MORPHOLOGY_UNDULATION_HINT");
        Spacing = AddSlider(template, "Spacing", Localization.Translate("MORPHOLOGY_COIL_SPACING"), out spacingValue);
        ArmLength = AddSlider(template, "ArmLength", Localization.Translate("MORPHOLOGY_ARM_LENGTH"), out lengthValue);
        ArmWidth = AddSlider(template, "ArmWidth", Localization.Translate("MORPHOLOGY_ARM_WIDTH"), out widthValue);
        ArmCount = AddSlider(template, "ArmCount", Localization.Translate("MORPHOLOGY_ARM_COUNT"), out countValue);
        ArmCount.Step = 1;
        ArmCount.MinValue = 3;
        ArmCount.MaxValue = 8;
        ForkAngle = AddSlider(template, "ForkAngle", Localization.Translate("MORPHOLOGY_FORK_ANGLE"), out angleValue);
        ForkAngle.MaxValue = 120;
        ForkAngle.MinValue = 80;

        Button AddChoice(Container parent, BacterialForm form, string title)
        {
            var button = new Button
            {
                Name = form.ToString(),
                Text = title,
                TooltipText = title,
                ToggleMode = true,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
                CustomMinimumSize = new Vector2(0, 32),
            };
            button.AddThemeFontSizeOverride("font_size", 14);
            if (parent == speculative)
                button.SizeFlagsStretchRatio = Math.Clamp(title.Length / 6.0f, 0.9f, 1.6f);

            parent.AddChild(button);
            choices.Add(button, form);
            button.Connect(BaseButton.SignalName.Pressed, Callable.From(() =>
            {
                var target = Target(button, form);
                if (target == current.Form)
                {
                    button.SetPressedNoSignal(true);
                    return;
                }

                if (unrestricted || inherited.CanEvolveTo(target))
                {
                    var next = target == inherited.Form ? current.RestoreForm(inherited) : current.ChangeForm(target);
                    commit(next);
                }
            }));
            return button;
        }
    }

    public void Refresh(MorphologySettings original, MorphologySettings value, bool freeBuild, float costMultiplier)
    {
        inherited = original;
        current = value;
        unrestricted = freeBuild;
        variants.Visible = value.IsPlate;
        rods.Visible = value.IsRod;
        branches.Visible = value.IsBranched;
        speculative.Visible = value.IsSpeculative;
        foreach (var (button, form) in choices)
        {
            var target = Target(button, form);
            button.SetPressedNoSignal(value.Form == target);
            button.Disabled = !freeBuild && !original.CanEvolveTo(target);
        }

        guidance.Visible = !freeBuild;
        if (!freeBuild)
        {
            var hint = original.Form switch
            {
                BacterialForm.Coccus => Localization.Translate("MORPHOLOGY_FROM_COCCUS"),
                BacterialForm.Disc => Localization.Translate("MORPHOLOGY_FROM_DISC"),
                BacterialForm.Square => Localization.Translate("MORPHOLOGY_FROM_SQUARE"),
                BacterialForm.Cube => Localization.Translate("MORPHOLOGY_VIA_SQUARE"),
                BacterialForm.Torus => Localization.Translate("MORPHOLOGY_FROM_TORUS"),
                BacterialForm.Mobius => Localization.Translate("MORPHOLOGY_VIA_TORUS"),
                BacterialForm.Pear => Localization.Translate("MORPHOLOGY_VIA_COCCUS"),
                BacterialForm.Rod => Localization.Translate("MORPHOLOGY_FROM_ROD"),
                BacterialForm.Horseshoe => Localization.Translate("MORPHOLOGY_FROM_HORSESHOE"),
                BacterialForm.Filament => Localization.Translate("MORPHOLOGY_VIA_ROD"),
                BacterialForm.Wave => Localization.Translate("MORPHOLOGY_FROM_WAVE"),
                BacterialForm.Helix => Localization.Translate("MORPHOLOGY_VIA_WAVE"),
                BacterialForm.Spiral => Localization.Translate("MORPHOLOGY_VIA_HORSESHOE"),
                BacterialForm.SingleStalk => Localization.Translate("MORPHOLOGY_FROM_SINGLE_STALK"),
                BacterialForm.TwinStalks => Localization.Translate("MORPHOLOGY_FROM_TWIN_STALKS"),
                BacterialForm.YFork => Localization.Translate("MORPHOLOGY_FROM_Y_FORK"),
                BacterialForm.TFork => Localization.Translate("MORPHOLOGY_FROM_T_FORK"),
                BacterialForm.Star => Localization.Translate("MORPHOLOGY_FROM_STAR"),
                BacterialForm.Dendritic => Localization.Translate("MORPHOLOGY_FROM_DENDRITIC"),
                _ => Localization.Translate("MORPHOLOGY_VIA_DISC"),
            };
            guidance.Text = hint.FormatSafe(MorphologySettings.FormCost * costMultiplier);
        }

        UpdateSlider(Asymmetry, asymmetryValue, value.PolarAsymmetry, value.Form == BacterialForm.Pear);
        UpdateSlider(Flattening, flatteningValue, value.Flattening, value.IsPlate);
        UpdateSlider(Angularity, angularityValue, value.Angularity, value.HasCorners);
        UpdateSlider(Sweep, sweepValue, value.SweepDegrees, value.Form == BacterialForm.Horseshoe);
        sweepValue.Text = $"{value.SweepDegrees}°";
        bool helix = value.Form == BacterialForm.Helix;
        bool wave = value.Form == BacterialForm.Wave;
        Amplitude.GetParent().GetNode<Label>("Name").Text = helix ?
            Localization.Translate("MORPHOLOGY_HELIX_RADIUS") : Localization.Translate("MORPHOLOGY_AMPLITUDE");
        UpdateSlider(Amplitude, amplitudeValue, value.WaveAmplitude, wave || helix);
        bool mobius = value.Form == BacterialForm.Mobius;
        UpdateSlider(RingRadius, ringValue, value.RingRadius, value.IsRing);
        UpdateSlider(BandThickness, thicknessValue, value.BandThickness, mobius);
        leftHanded.Text = mobius ? Localization.Translate("MORPHOLOGY_LEFT_TWIST") :
            Localization.Translate("MORPHOLOGY_LEFT_HANDED");
        leftHanded.Visible = helix || mobius;
        leftHanded.SetPressedNoSignal(value.LeftHanded);
        bool filament = value.Form == BacterialForm.Filament;
        UpdateSlider(FilamentLength, filamentLengthValue, value.FilamentLength, filament);
        UpdateSlider(Flexibility, flexibilityValue, value.Flexibility, filament);
        UpdateSlider(Undulation, undulationValue, value.Undulation, filament);
        UpdateSlider(Spacing, spacingValue, value.CoilSpacing, value.Form == BacterialForm.Spiral);
        if (!wave && !helix && Turns.Value > 8)
            Turns.SetValueNoSignal(8);

        Turns.MaxValue = wave || helix ? 9 : 8;
        Turns.GetParent().GetNode<Label>("Name").Text = wave ? Localization.Translate("MORPHOLOGY_WAVES") :
            Localization.Translate("MORPHOLOGY_TURNS");
        UpdateSlider(Turns, turnsValue, value.QuarterTurns, wave || helix || value.Form == BacterialForm.Spiral);
        turnsValue.Text = $"{value.QuarterTurns / 4.0f:0.##}";
        UpdateSlider(ArmLength, lengthValue, value.ArmLength, value.IsBranched);
        UpdateSlider(ArmWidth, widthValue, value.ArmWidth, value.IsBranched);
        UpdateSlider(ArmCount, countValue, value.ArmCount, value.Form == BacterialForm.Star);
        countValue.Text = $"{value.ArmCount}";
        UpdateSlider(ForkAngle, angleValue, value.ForkAngle, value.HasForkAngle);
        angleValue.Text = $"{value.ForkAngle}°";
    }

    private static void UpdateSlider(Slider slider, Label reading, int value, bool visible)
    {
        slider.GetParent<Control>().Visible = visible;
        slider.SetValueNoSignal(value);
        reading.Text = $"{value}%";
    }

    private BacterialForm Target(Button button, BacterialForm form)
    {
        // Selecting the active family must not silently change its variant.
        if (button == exotic)
        {
            if (current.IsSpeculative)
                return current.Form;

            if (inherited.IsSpeculative)
                return inherited.Form;

            return inherited.Form == BacterialForm.Horseshoe ? BacterialForm.Torus : BacterialForm.Cube;
        }

        if (button == rod && inherited.Form == BacterialForm.Torus)
            return current.IsRod ? current.Form : BacterialForm.Horseshoe;

        if (button == plate && inherited.Form == BacterialForm.Cube)
            return current.IsPlate ? current.Form : BacterialForm.Square;

        if (button == rod)
            return current.IsRod ? current.Form : inherited.IsRod ? inherited.Form : form;

        if (button == branch)
        {
            if (current.IsBranched)
                return current.Form;

            if (inherited.IsBranched)
                return inherited.Form;

            return inherited.Form == BacterialForm.Rod ? BacterialForm.YFork : BacterialForm.SingleStalk;
        }

        if (button == plate && current.IsPlate)
            return current.Form;

        return button == plate && inherited.IsPlate ? inherited.Form : form;
    }

    private Slider AddSlider(Slider template, string name, string title, out Label reading)
    {
        var row = new HBoxContainer { Name = name + "Row" };
        AddChild(row);
        var label = new Label { Name = "Name", Text = title, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddChild(label);
        var slider = (Slider)template.Duplicate(0);
        slider.Name = name;
        slider.MinValue = MorphologySettings.MinimumShaping;
        slider.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        slider.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        slider.CustomMinimumSize = new Vector2(98, 24);
        row.AddChild(slider);
        reading = new Label
        {
            Name = "Value",
            CustomMinimumSize = new Vector2(49, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        row.AddChild(reading);
        return slider;
    }
}
