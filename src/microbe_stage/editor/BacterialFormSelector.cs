using System;
using System.Linq;
using Godot;
using UnlockConstraints;

/// <summary>
///   Opens the inherited form tree from the membrane icon. Form-specific dials live in the tree,
///   preview a single setting during a drag and commit once on release.
/// </summary>
public partial class BacterialFormSelector : Control
{
    private const float WheelSize = 144;

#pragma warning disable CA2213 // Child controls
    private readonly UpgradeIconButton icon = new() { Name = "Shape" };
    private readonly UpgradeTree tree = new() { Name = "Upgrades" };
    private readonly CheckButton leftHanded = new() { Name = "LeftHanded" };
    private readonly Label title = new() { TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
    private readonly UpgradeIconButton glyph = new()
    {
        Selected = true,
        Disabled = true,
        MouseFilter = MouseFilterEnum.Ignore,
    };

    private readonly Setting[] settings = new Setting[3];
#pragma warning restore CA2213

    private Action<MorphologySettings> commit = null!;
    private Func<MorphologySettings, (double Cost, bool Affordable)> price = null!;
    private Func<BacterialForm, string?>? conflict;
    private MorphologySettings inherited;
    private MorphologySettings current;
    private bool unrestricted;
    private bool refreshing;
    private int visibleDials = -1;

    public void Initialize(Action<MorphologySettings> apply, Action<MorphologySettings> preview,
        Func<MorphologySettings, (double Cost, bool Affordable)> getPrice,
        Func<BacterialForm, string?>? blockedBy = null)
    {
        Name = "Form";
        commit = apply;
        price = getPrice;
        conflict = blockedBy;
        MouseFilter = MouseFilterEnum.Ignore;
        SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        CustomMinimumSize = Vector2.One * 58;
        AddChild(icon);
        icon.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        icon.AddChild(tree);
        icon.Pressed += OpenTree;
        tree.Closed += () => icon.GrabFocus();
        icon.ThriveTooltip = Localization.Translate("BACTERIAL_MORPHOLOGY");

        var inspector = new PanelContainer { Name = "Inspector", MouseFilter = MouseFilterEnum.Stop };
        inspector.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color("0d283b"),
            ContentMarginLeft = 16,
            ContentMarginRight = 16,
            ContentMarginTop = 12,
            ContentMarginBottom = 12,
        });
        tree.AttachInspector(inspector, 260);
        tree.SetInspectorHeight(300);
        var controls = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        inspector.AddChild(controls);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        title.AddThemeFontSizeOverride("font_size", 18);
        title.AddThemeColorOverride("font_color", new Color("a4e2ff"));
        controls.AddChild(title);
        var wheel = new Control
        {
            Name = "Wheel",
            CustomMinimumSize = Vector2.One * WheelSize,
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
        };
        controls.AddChild(wheel);
        wheel.AddChild(glyph);

        Color[] colours = [new("61dcfa"), new("c395ff"), new("63ebbb")];
        for (int i = 0; i < settings.Length; ++i)
        {
            var dial = new OrganelleDial { Name = "Dial" + i, Colour = colours[i], Size = Vector2.One * WheelSize };
            dial.SetSector(i, settings.Length);
            wheel.AddChild(dial);
            var row = new HBoxContainer();
            controls.AddChild(row);
            var label = new Label
            {
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
            };
            var value = new Label { HorizontalAlignment = HorizontalAlignment.Right };
            row.AddChild(label);
            row.AddChild(value);
            foreach (var reading in new[] { label, value })
            {
                reading.AddThemeFontSizeOverride("font_size", 14);
                reading.AddThemeColorOverride("font_color", colours[i]);
            }

            var setting = new Setting(dial, row, label, value);
            settings[i] = setting;
            dial.ValueChanged += amount =>
            {
                if (refreshing || !dial.Visible)
                    return;

                var requested = setting.Change(current, (int)amount);
                if (dial.Dragging)
                {
                    preview(requested);
                }
                else
                {
                    commit(requested);
                }
            };
            dial.DragEnded += _ => commit(setting.Change(current, (int)dial.Value));
        }

        leftHanded.AddThemeFontSizeOverride("font_size", 13);
        leftHanded.Toggled += enabled => commit(current with { LeftHanded = enabled });
        controls.AddChild(leftHanded);
    }

    public void Refresh(MorphologySettings original, MorphologySettings value, bool freeBuild)
    {
        inherited = original;
        unrestricted = freeBuild;
        if (value.Form != current.Form || icon.Icon == null)
            glyph.Icon = icon.Icon = BacterialFormIcon.For(value.Form);

        current = value;
        title.Text = Title(value.Form);
        icon.AccessibilityName = title.Text + " " + icon.ThriveTooltip;
        bool mobius = value.Form == BacterialForm.Mobius;
        leftHanded.Text = mobius ? Localization.Translate("MORPHOLOGY_LEFT_TWIST") :
            Localization.Translate("MORPHOLOGY_LEFT_HANDED");
        leftHanded.Visible = mobius || value.Form == BacterialForm.Helix;
        leftHanded.SetPressedNoSignal(value.LeftHanded);

        // Godot can emit ValueChanged when changing limits (e.g. bend angle to arm count).
        refreshing = true;
        int count = 0;
        if (value.Form == BacterialForm.Rod)
        {
            Add(Localization.Translate("MORPHOLOGY_ELONGATION"), value.Elongation,
                (s, v) => s with { Elongation = v }, -100, unit: string.Empty);
            Add(Localization.Translate("MORPHOLOGY_TAPER"), value.Taper,
                (s, v) => s with { Taper = v }, 0, unit: string.Empty);
            Add(Localization.Translate("MORPHOLOGY_CURVATURE"), value.Curvature,
                (s, v) => s with { Curvature = v }, -100, unit: string.Empty);
        }
        else if (value.Form == BacterialForm.Pear)
        {
            Add(Localization.Translate("MORPHOLOGY_POLAR_ASYMMETRY"), value.PolarAsymmetry,
                (s, v) => s with { PolarAsymmetry = v });
        }
        else if (value.IsPlate || value.Form == BacterialForm.Cube)
        {
            if (value.IsPlate)
            {
                Add(Localization.Translate("MORPHOLOGY_FLATTENING"), value.Flattening,
                    (s, v) => s with { Flattening = v });
            }

            if (value.HasCorners)
            {
                Add(Localization.Translate("MORPHOLOGY_ANGULARITY"), value.Angularity,
                    (s, v) => s with { Angularity = v });
            }
        }
        else if (value.IsRing)
        {
            Add(Localization.Translate("MORPHOLOGY_RING_RADIUS"), value.RingRadius,
                (s, v) => s with { RingRadius = v });
            if (mobius)
            {
                Add(Localization.Translate("MORPHOLOGY_BAND_THICKNESS"), value.BandThickness,
                    (s, v) => s with { BandThickness = v });
            }
        }
        else if (value.Form == BacterialForm.Horseshoe)
        {
            Add(Localization.Translate("MORPHOLOGY_SWEEP"), value.SweepDegrees,
                (s, v) => s with { SweepDegrees = v }, 150, 300, unit: "°");
        }
        else if (value.Form is BacterialForm.Spiral or BacterialForm.Helix or BacterialForm.Wave)
        {
            bool spiral = value.Form == BacterialForm.Spiral;
            if (spiral)
            {
                Add(Localization.Translate("MORPHOLOGY_COIL_SPACING"), value.CoilSpacing,
                    (s, v) => s with { CoilSpacing = v });
            }
            else
            {
                Add(value.Form == BacterialForm.Helix ? Localization.Translate("MORPHOLOGY_HELIX_RADIUS") :
                    Localization.Translate("MORPHOLOGY_AMPLITUDE"), value.WaveAmplitude,
                    (s, v) => s with { WaveAmplitude = v });
            }

            Add(value.Form == BacterialForm.Wave ? Localization.Translate("MORPHOLOGY_WAVES") :
                Localization.Translate("MORPHOLOGY_TURNS"), value.QuarterTurns,
                (s, v) => s with { QuarterTurns = v }, 4, spiral ? 8 : 9, 1, string.Empty, 4);
        }
        else if (value.Form == BacterialForm.Filament)
        {
            Add(Localization.Translate("MORPHOLOGY_FILAMENT_LENGTH"), value.FilamentLength,
                (s, v) => s with { FilamentLength = v });
            Add(Localization.Translate("MORPHOLOGY_FLEXIBILITY"), value.Flexibility,
                (s, v) => s with { Flexibility = v });
            Add(Localization.Translate("MORPHOLOGY_UNDULATION"), value.Undulation,
                (s, v) => s with { Undulation = v }, 0, hint: Localization.Translate("MORPHOLOGY_UNDULATION_HINT"));
        }
        else if (value.IsBranched)
        {
            Add(Localization.Translate("MORPHOLOGY_ARM_LENGTH"), value.ArmLength, (s, v) => s with { ArmLength = v });
            Add(Localization.Translate("MORPHOLOGY_ARM_WIDTH"), value.ArmWidth, (s, v) => s with { ArmWidth = v });
            if (value.Form == BacterialForm.Star)
            {
                Add(Localization.Translate("MORPHOLOGY_ARM_COUNT"), value.ArmCount,
                    (s, v) => s with { ArmCount = v }, 3, 8, 1, string.Empty);
            }
            else if (value.HasForkAngle)
            {
                Add(Localization.Translate("MORPHOLOGY_FORK_ANGLE"), value.ForkAngle,
                    (s, v) => s with { ForkAngle = v }, 80, 120, unit: "°");
            }
        }

        if (visibleDials != count)
            ArrangeDials(count);

        refreshing = false;
        if (!settings.Any(setting => setting.Dial.Dragging))
            tree.RefreshOptions();

        void Add(string title, int amount, Func<MorphologySettings, int, MorphologySettings> change,
            int min = MorphologySettings.MinimumShaping, int max = 100, int step = 5, string unit = "%",
            int divisor = 1, string? hint = null)
        {
            var setting = settings[count++];
            setting.Change = change;
            var dial = setting.Dial;
            dial.MinValue = min;
            dial.MaxValue = max;
            dial.Step = step;
            dial.SetValueNoSignal(amount);
            setting.Label.Text = title;
            setting.Value.Text = $"{amount / (float)divisor:0.##}{unit}";
            dial.AccessibilityName = title;
            dial.ThriveTooltip = title + "  " + setting.Value.Text + (hint == null ? string.Empty : "\n" + hint);
            setting.Row.ThriveTooltip = dial.ThriveTooltip;
        }
    }

    public UpgradeTree BuildTree()
    {
        tree.Populate(Localization.Translate("BACTERIAL_MORPHOLOGY"), unrestricted ?
                Localization.Translate("FREEBUILDING") : Localization.Translate("MORPHOLOGY_TREE_HINT"),
            inherited.Form, Enum.GetValues<BacterialForm>(),
            SimulationParameters.Instance.BacterialForms.Adjacent,
            Describe, target => commit(ChangeTo(target)));
        return tree;
    }

    internal static string Title(BacterialForm form)
    {
        return form switch
        {
            BacterialForm.Coccus => Localization.Translate("MORPHOLOGY_COCCUS"),
            BacterialForm.Rod => Localization.Translate("MORPHOLOGY_ROD"),
            BacterialForm.Pear => Localization.Translate("MORPHOLOGY_PEAR"),
            BacterialForm.Disc => Localization.Translate("MORPHOLOGY_DISC"),
            BacterialForm.Triangle => Localization.Translate("MORPHOLOGY_TRIANGLE"),
            BacterialForm.Square => Localization.Translate("MORPHOLOGY_SQUARE"),
            BacterialForm.SingleStalk => Localization.Translate("MORPHOLOGY_SINGLE_STALK"),
            BacterialForm.TwinStalks => Localization.Translate("MORPHOLOGY_TWIN_STALKS"),
            BacterialForm.YFork => Localization.Translate("MORPHOLOGY_Y_FORK"),
            BacterialForm.TFork => Localization.Translate("MORPHOLOGY_T_FORK"),
            BacterialForm.Star => Localization.Translate("MORPHOLOGY_STAR"),
            BacterialForm.Dendritic => Localization.Translate("MORPHOLOGY_DENDRITIC"),
            BacterialForm.Horseshoe => Localization.Translate("MORPHOLOGY_HORSESHOE"),
            BacterialForm.Wave => Localization.Translate("MORPHOLOGY_WAVE"),
            BacterialForm.Spiral => Localization.Translate("MORPHOLOGY_SPIRAL"),
            BacterialForm.Helix => Localization.Translate("MORPHOLOGY_HELIX"),
            BacterialForm.Filament => Localization.Translate("MORPHOLOGY_FILAMENT"),
            BacterialForm.Cube => Localization.Translate("MORPHOLOGY_CUBE"),
            BacterialForm.Torus => Localization.Translate("MORPHOLOGY_TORUS"),
            BacterialForm.Mobius => Localization.Translate("MORPHOLOGY_MOBIUS"),
            _ => throw new ArgumentOutOfRangeException(nameof(form)),
        };
    }

    private void ArrangeDials(int count)
    {
        visibleDials = count;
        glyph.Size = Vector2.One * (count == 0 ? WheelSize - 16 : WheelSize - 42);
        glyph.Position = (Vector2.One * WheelSize - glyph.Size) / 2;

        // The sectors overlap, so directional focus cannot infer the order from their rectangles.
        for (int i = 0; i < settings.Length; ++i)
        {
            var setting = settings[i];
            var dial = setting.Dial;
            dial.Visible = i < count;
            setting.Row.Visible = i < count;
            if (i >= count)
                continue;

            dial.SetSector(i, count);
            dial.FocusNeighborTop = i > 0 ? dial.GetPathTo(settings[i - 1].Dial) : new NodePath();
            dial.FocusNeighborBottom = i + 1 < count ? dial.GetPathTo(settings[i + 1].Dial) : new NodePath();
        }
    }

    private void OpenTree()
    {
        BuildTree().OpenFrom(icon);
    }

    private MorphologySettings ChangeTo(BacterialForm target)
    {
        return target == inherited.Form ? current.RestoreForm(inherited) : current.ChangeForm(target);
    }

    private UpgradeTree.Option Describe(BacterialForm form)
    {
        var glyph = BacterialFormIcon.For(form);
        var title = Title(form);
        if (form == current.Form)
            return new UpgradeTree.Option(title, glyph, false, true, Localization.Translate("SELECTED"));

        var conflictReason = conflict?.Invoke(form);
        var checklist = conflictReason == null ? null : ConditionSet.AppendRequirement(null, false, conflictReason);
        bool eligible = unrestricted || inherited.CanEvolveTo(form);
        if (!unrestricted && form != inherited.Form)
        {
            var neighbours = SimulationParameters.Instance.BacterialForms.Neighbours(form).Select(Title);
            var text = Localization.Translate("UPGRADE_REQUIRES_PARENT").FormatSafe(string.Join(", ", neighbours));
            checklist = ConditionSet.AppendRequirement(checklist, eligible, text);
        }

        if (conflictReason != null || !eligible)
            return new UpgradeTree.Option(title, glyph, false, Requirements: checklist);

        if (unrestricted)
            return new UpgradeTree.Option(title, glyph, true);

        var (cost, affordable) = price(ChangeTo(form));
        string caption = Localization.Translate("MP_COST").FormatSafe((-cost).ToString("+0.##;-0.##;0"));
        if (!affordable)
        {
            checklist = ConditionSet.AppendRequirement(checklist, false,
                caption + " · " + Localization.Translate("NOT_ENOUGH_MUTATION_POINTS"));
        }

        return new UpgradeTree.Option(title, glyph, affordable, Caption: caption, Requirements: checklist);
    }

    private sealed record Setting(OrganelleDial Dial, HBoxContainer Row, Label Label, Label Value)
    {
        public Func<MorphologySettings, int, MorphologySettings> Change { get; set; } = null!;
    }
}
