using System;
using System.Collections.Generic;
using Godot;

/// <summary>
///   The four bacterial families and the three outlines available to plates. Eligibility always uses the
///   cell at the start of the editor visit, even after switching families, undoing or loading a save.
/// </summary>
public partial class BacterialFormSelector : VBoxContainer
{
#pragma warning disable CA2213 // Child controls
    private readonly HBoxContainer variants = new() { Name = "Variants" };
    private readonly Label guidance = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    private readonly Dictionary<Button, BacterialForm> choices = new();
    private Button plate = null!;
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
#pragma warning restore CA2213

    public void Initialize(Slider template, Action<MorphologySettings> commit)
    {
        Name = "Form";
        var families = new HBoxContainer { Name = "Families" };
        AddChild(families);
        AddChoice(families, BacterialForm.Coccus, Localization.Translate("MORPHOLOGY_COCCUS"));
        AddChoice(families, BacterialForm.Rod, Localization.Translate("MORPHOLOGY_ROD"));
        AddChoice(families, BacterialForm.Pear, Localization.Translate("MORPHOLOGY_PEAR"));
        plate = AddChoice(families, BacterialForm.Disc, Localization.Translate("MORPHOLOGY_PLATE"));
        plate.Name = "Plate";
        AddChild(variants);
        AddChoice(variants, BacterialForm.Disc, Localization.Translate("MORPHOLOGY_DISC"));
        AddChoice(variants, BacterialForm.Triangle, Localization.Translate("MORPHOLOGY_TRIANGLE"));
        AddChoice(variants, BacterialForm.Square, Localization.Translate("MORPHOLOGY_SQUARE"));
        guidance.AddThemeFontSizeOverride("font_size", 13);
        AddChild(guidance);

        Asymmetry = AddSlider(template, "PolarAsymmetry", Localization.Translate("MORPHOLOGY_POLAR_ASYMMETRY"),
            out asymmetryValue);
        Flattening = AddSlider(template, "Flattening", Localization.Translate("MORPHOLOGY_FLATTENING"),
            out flatteningValue);
        Angularity = AddSlider(template, "Angularity", Localization.Translate("MORPHOLOGY_ANGULARITY"),
            out angularityValue);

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
                BacterialForm.Rod or BacterialForm.Pear => Localization.Translate("MORPHOLOGY_VIA_COCCUS"),
                _ => Localization.Translate("MORPHOLOGY_VIA_DISC"),
            };
            guidance.Text = hint.FormatSafe(MorphologySettings.FormCost * costMultiplier);
        }

        UpdateSlider(Asymmetry, asymmetryValue, value.PolarAsymmetry, value.Form == BacterialForm.Pear);
        UpdateSlider(Flattening, flatteningValue, value.Flattening, value.IsPlate);
        UpdateSlider(Angularity, angularityValue, value.Angularity, value.HasCorners);
    }

    private static void UpdateSlider(Slider slider, Label reading, int value, bool visible)
    {
        slider.GetParent<Control>().Visible = visible;
        slider.SetValueNoSignal(value);
        reading.Text = $"{value}%";
    }

    private BacterialForm Target(Button button, BacterialForm form)
    {
        // Selecting the active plate family must not silently change its variant.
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
