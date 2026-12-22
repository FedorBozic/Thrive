using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Systems;

/// <summary>
///   One installed system or a group of physical copies. The equation is per reaction, so only
///   yield changes the displayed quantities. Selecting it opens the detailed process inspector.
/// </summary>
public partial class OrganelleCard : PanelContainer
{
    private readonly List<(OrganelleSlider Slider, Godot.Range Range, Label? Label)> controls = new();

#pragma warning disable CA2213 // Owned by this card
    private readonly VBoxContainer body = new();
    private readonly TextureRect icon = new()
    {
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
        SizeFlagsVertical = SizeFlags.ShrinkCenter,
        CustomMinimumSize = new Vector2(46, 46),
        MouseFilter = MouseFilterEnum.Ignore,
    };

    private readonly Label reading = new()
    {
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
        SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
        CustomMinimumSize = new Vector2(70, 0),
        MouseFilter = MouseFilterEnum.Ignore,
        Visible = false,
    };

    private readonly Button reaction = new()
    {
        Name = "InspectSystem",
        Flat = true,
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
    };

    private BioProcess? mainProcess;

    public Label Title { get; } = new()
    {
        SizeFlagsHorizontal = SizeFlags.ExpandFill,
        MouseFilter = MouseFilterEnum.Stop,
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
        VerticalAlignment = VerticalAlignment.Center,
    };

    public Button Remove { get; } = ActionButton("Remove", "×", "DELETE_ORGANELLE");
    public Button Upgrade { get; } = ActionButton("Upgrade", "↑", "MODIFY");
    public OptionButton Copies { get; } = new() { FitToLongestItem = false, Visible = false };
#pragma warning restore CA2213

    public void Initialize(OrganelleDefinition definition, Action inspect, Action modify, Action? remove,
        Action<OrganelleSlider, int, bool> change, Action? actions = null)
    {
        Name = definition.InternalName;
        UseParentMaterial = true;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var style = new StyleBoxFlat
        {
            BgColor = new Color("071e2bdc"),
            BorderColor = new Color("497b9299"),
            ContentMarginLeft = 6,
            ContentMarginRight = 6,
            ContentMarginTop = 4,
            ContentMarginBottom = 7,
        };
        style.SetBorderWidthAll(1);
        style.SetCornerRadiusAll(5);
        AddThemeStyleboxOverride("panel", style);
        AddChild(body);
        body.AddThemeConstantOverride("separation", 2);
        var header = new HBoxContainer { CustomMinimumSize = new Vector2(0, 34) };
        header.AddThemeConstantOverride("separation", 1);
        body.AddChild(header);
        Title.Text = definition.NameWithoutSpecialCharacters;
        Title.AddThemeFontOverride("font", GD.Load<Font>("res://assets/fonts/Lato-Bold.ttf"));
        Title.AddThemeFontSizeOverride("font_size", 15);
        Title.AddThemeColorOverride("font_color", new Color("e1f5ff"));
        header.AddChild(Title);
        header.AddChild(Upgrade);
        Upgrade.Visible = !string.IsNullOrEmpty(definition.UpgradeGUI) || definition.AvailableUpgrades.Count > 0;
        Upgrade.Flat = false;
        Upgrade.AddThemeColorOverride("font_color", new Color("75e1fb"));
        Upgrade.Pressed += modify;
        Remove.AddThemeColorOverride("font_color", new Color("ff948d"));
        header.AddChild(Remove);
        Remove.Visible = remove != null;
        if (remove != null)
            Remove.Pressed += remove;

        body.AddChild(new ColorRect
        {
            Color = new Color("65c3e575"),
            CustomMinimumSize = new Vector2(0, 1),
            MouseFilter = MouseFilterEnum.Ignore,
        });
        body.AddChild(reaction);
        reaction.AddThemeFontOverride("font", GD.Load<Font>("res://assets/fonts/Lato-Regular.ttf"));
        reaction.AddThemeFontSizeOverride("font_size", 13);
        reaction.AddThemeColorOverride("font_color", new Color("a9dced"));
        reaction.Pressed += inspect;
        var face = new PanelContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        face.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
        body.AddChild(face);
        icon.Texture = definition.LoadedIcon;
        face.AddChild(icon);
        reading.AddThemeFontOverride("font", Title.GetThemeFont("font"));
        reading.AddThemeFontSizeOverride("font_size", 11);
        face.AddChild(reading);
        face.Visible = definition.Sliders.Count <= 2;
        if (definition.Sliders.Count > 0)
            AddSettings(face, definition, change);

        body.AddChild(Copies);
        if (actions != null)
        {
            var menu = ActionButton("Actions", "⋯", "MODIFY");
            menu.Pressed += actions;
            header.AddChild(menu);
        }
    }

    public void ShowCopy(OrganelleTemplate copy)
    {
        var processes = ProcessSystem.GetOrganelleProcesses(copy);
        reaction.Visible = processes.Count > 0;
        mainProcess = processes.Count > 0 ? processes[0].Process : null;
        if (mainProcess != null)
            ShowProcess(mainProcess);

        foreach (var (slider, range, label) in controls)
        {
            range.SetValueNoSignal(slider.Level(copy.Upgrades));
            range.QueueRedraw();
            ShowSetting(slider, range, label);
        }
    }

    private static Button ActionButton(string name, string text, string tooltip)
    {
        var button = new Button
        {
            Name = name,
            Text = text,
            Flat = true,
            CustomMinimumSize = new Vector2(21, 24),
            TooltipText = Localization.Translate(tooltip),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        button.AddThemeFontSizeOverride("font_size", 16);
        return button;
    }

    private static string Formula(KeyValuePair<Compound, double> term)
    {
        string symbol = term.Key switch
        {
            Compound.Iron => "Fe",
            Compound.Hydrogen => "H₂",
            Compound.Carbondioxide => "CO₂",
            Compound.Oxygen => "O₂",
            Compound.Nitrogen => "N₂",
            Compound.Glucose => "G",
            _ => SimulationParameters.GetCompound(term.Key).Name,
        };

        return term.Value == 1 ? symbol : $"{term.Value:0.###}{symbol}";
    }

    private void ShowProcess(BioProcess process)
    {
        var recipe = process.Stoichiometry;
        reaction.TooltipText = process.Name + "\n" + Localization.Translate("PROCESS_INSPECT");
        reaction.Text = recipe == null ? process.Name :
            string.Join(" + ", recipe.Inputs.Select(Formula)) + " → " +
            string.Join(" + ", recipe.Outputs.Select(Formula));
    }

    private void AddSettings(PanelContainer face, OrganelleDefinition definition,
        Action<OrganelleSlider, int, bool> change)
    {
        var ring = definition.Sliders.Count > 2 ? null : new HBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            LayoutDirection = LayoutDirectionEnum.Ltr,
        };
        if (ring != null)
        {
            ring.AddThemeConstantOverride("separation", 0);
            face.AddChild(ring);
        }

        foreach (var slider in definition.Sliders.Values)
        {
            Label? label = null;
            Godot.Range range;
            if (ring != null)
            {
                var dial = new OrganelleDial();
                range = dial;
                dial.ActivityChanged += UpdateReading;
                ring.AddChild(range);
            }
            else
            {
                label = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
                label.AddThemeFontOverride("font", Title.GetThemeFont("font"));
                label.AddThemeFontSizeOverride("font_size", 13);
                body.AddChild(label);
                range = new HSlider { Scrollable = false, CustomMinimumSize = new Vector2(0, 18) };
                body.AddChild(range);
            }

            range.Name = slider.InternalName;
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
                dial.DragStarted += () => dragging = true;
                dial.DragEnded += EndDrag;
            }
        }
    }

    private void ShowSetting(OrganelleSlider slider, Godot.Range range, Label? label)
    {
        int level = (int)range.Value;
        string reading = Localization.Translate("PATHWAY_SLIDER").FormatSafe(slider.Name, level,
            slider.IncreaseCost, slider.DecreaseCost);
        if (label != null)
        {
            label.Text = $"{slider.Name}  {level}";
        }
        else
        {
            UpdateReading();
        }

        range.TooltipText = reading + "\n" + slider.Description;
    }

    private void UpdateReading()
    {
        var (slider, range, _) = controls.Find(item => item.Range is OrganelleDial { Dragging: true });
        if (range == null)
            (slider, range, _) = controls.Find(item => item.Range is OrganelleDial { Hovered: true });

        if (range == null)
            (slider, range, _) = controls.Find(item => item.Range.HasFocus());

        if (range is not OrganelleDial dial)
        {
            reading.Hide();
            icon.Show();
            return;
        }

        var value = slider.Effect == OrganelleSlider.Kind.Yield ?
            $"{slider.YieldAt((int)dial.Value):0.###}" : $"×{slider.Factor((int)dial.Value):0.##}";
        reading.Text = $"{slider.Name}\n{value}";
        reading.Modulate = dial.Colour;
        reading.Show();
        icon.Hide();
    }
}
