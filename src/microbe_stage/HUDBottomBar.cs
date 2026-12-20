using Godot;

/// <summary>
///   The common HUD bottom left buttons
/// </summary>
public partial class HUDBottomBar : HBoxContainer
{
    /// <summary>
    ///   When false, the compound and environment toggles are hidden
    /// </summary>
    [Export]
    public bool ShowCompoundPanelToggles = true;

    /// <summary>
    ///   When false, the suicide button is hidden
    /// </summary>
    [Export]
    public bool ShowSuicideButton = true;

    /// <summary>
    ///   When false, the microbe processes button is hidden
    /// </summary>
    [Export]
    public bool ShowProcessesButton = true;

#pragma warning disable CA2213
    [Export]
    private PlayButton pauseButton = null!;

    [Export]
    private TextureButton heatButton = null!;

    [Export]
    private SpeedButton? speedButton;

    [Export]
    private TextureButton? compoundsButton;

    [Export]
    private TextureButton? environmentButton;

    [Export]
    private TextureButton? processPanelButton;

    [Export]
    private TextureButton? suicideButton;
#pragma warning restore CA2213

    private bool compoundsPressed = true;
    private bool environmentPressed = true;
    private bool processPanelPressed;

    private bool speedModePressed;
    private bool speedModeAvailable = true;

    [Signal]
    public delegate void OnPausePressedEventHandler(bool paused);

    [Signal]
    public delegate void OnProcessesPressedEventHandler();

    [Signal]
    public delegate void OnCompoundsToggledEventHandler(bool expanded);

    [Signal]
    public delegate void OnEnvironmentToggledEventHandler(bool expanded);

    [Signal]
    public delegate void OnSuicidePressedEventHandler();

    [Signal]
    public delegate void OnHeatToggledEventHandler(bool expanded);

    [Signal]
    public delegate void OnSpeedModeToggledEventHandler(bool enabled);

    [Export]
    public Texture2D? ToolbarIcons { get; set; }

    public bool Paused
    {
        get => pauseButton.Paused;
        set => pauseButton.Paused = value;
    }

    public bool CompoundsPressed
    {
        get => compoundsPressed;
        set
        {
            compoundsPressed = value;
            UpdateCompoundButton();
        }
    }

    public bool EnvironmentPressed
    {
        get => environmentPressed;
        set
        {
            environmentPressed = value;
            UpdateEnvironmentButton();
        }
    }

    public bool ProcessesPressed
    {
        get => processPanelPressed;
        set
        {
            processPanelPressed = value;
            UpdateProcessPanelButton();
        }
    }

    public bool HeatViewAvailable
    {
        get => !heatButton.Disabled;
        set
        {
            var wanted = !value;
            var previous = heatButton.Disabled;

            if (previous == wanted)
                return;

            heatButton.Disabled = wanted;

            // Ensure the heat view doesn't get stuck on
            if (wanted && heatButton.ButtonPressed)
            {
                heatButton.ButtonPressed = false;
                EmitSignal(SignalName.OnHeatToggled, false);
            }
        }
    }

    [Export]
    public bool SpeedModeAvailable
    {
        get => speedModeAvailable;
        set
        {
            speedModeAvailable = value;

            UpdateSpeedButton();
        }
    }

    public bool SpeedModePressed
    {
        get => speedModePressed;
        set
        {
            if (value == speedModePressed)
                return;

            speedModePressed = value;
            UpdateSpeedButton();
        }
    }

    [Export]
    public Control? ProcessPanelButtonControl { get; set; }

    public override void _Ready()
    {
        UpdateCompoundButton();
        UpdateEnvironmentButton();
        UpdateProcessPanelButton();
        UpdateSpeedButton();

        UpdateButtonVisibility();

        if (ToolbarIcons != null)
            ApplyToolbarIcons(ToolbarIcons);
    }

    public override void _Draw()
    {
        if (ToolbarIcons != null)
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.025f, 0.075f, 0.11f, 0.72f));
    }

    private void ApplyToolbarIcons(Texture2D atlas)
    {
        var accent = GD.Load<ShaderMaterial>("res://src/gui_common/InterfaceAccentIcon.tres");
        var light = new GradientTexture2D
        {
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = Vector2.One * 0.5f,
            FillTo = Vector2.Right + Vector2.Down * 0.5f,
            Gradient = new Gradient { Colors = new[] { Colors.White, Colors.White with { A = 0 } } },
        };
        pauseButton.GetParent<Control>().SizeFlagsVertical = SizeFlags.ShrinkCenter;
        SetToolbarIcon(GetNode<BaseButton>("OpenMenu"), 0);
        SetToolbarIcon(pauseButton.GetNode<Button>("Pause"), 1);
        SetToolbarIcon(pauseButton.GetNode<Button>("Play"), 2);
        SetToolbarIcon(environmentButton!, 3);
        SetToolbarIcon(compoundsButton!, 4);
        SetToolbarIcon(processPanelButton!, 5);
        SetToolbarIcon(GetNode<BaseButton>("StatisticsButton"), 6);
        SetToolbarIcon(GetNode<BaseButton>("SearchButton"), 7);
        SetToolbarIcon(suicideButton!, 8);
        SetToolbarIcon(GetNode<BaseButton>("QuestionMarkButton"), 9);
        SetToolbarIcon(heatButton, 10);
        if (speedButton != null)
        {
            speedButton.UseLightLabel(accent);
            SetToolbarIcon(speedButton, null);
        }

        void SetToolbarIcon(BaseButton button, int? column)
        {
            // Keep the original control responsible for focus, input, tooltips and toggle state.
            button.SelfModulate = Colors.Transparent;
            button.GetNodeOrNull<TextureRect>("Icon")?.Hide();
            var pool = new TextureRect
            {
                Material = accent,
                Texture = light,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                MouseFilter = MouseFilterEnum.Ignore,
                SelfModulate = Colors.White with { A = 0 },
                ShowBehindParent = true,
            };
            button.AddChild(pool);
            pool.SetInstanceShaderParameter("hex_hover", true);
            pool.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            pool.OffsetLeft = -12;
            pool.OffsetRight = 12;
            Tween? fade = null;
            bool illuminated = false;
            var icon = new TextureRect
            {
                Material = accent,
                MouseFilter = MouseFilterEnum.Ignore,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            };
            if (column.HasValue)
                icon.Texture = new AtlasTexture { Atlas = atlas, Region = new Rect2(column.Value * 32, 0, 32, 32) };

            button.AddChild(icon);
            icon.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

            var indicator = new ColorRect { Material = accent, MouseFilter = MouseFilterEnum.Ignore };
            button.AddChild(indicator);
            indicator.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterBottom);
            indicator.OffsetLeft = -6;
            indicator.OffsetRight = 6;
            indicator.OffsetTop = -3;
            indicator.OffsetBottom = -1;
            button.Draw += UpdateAppearance;
            UpdateAppearance();

            void UpdateAppearance()
            {
                var mode = button.GetDrawMode();
                var active = mode is BaseButton.DrawMode.Pressed or BaseButton.DrawMode.HoverPressed;
                var lit = active || mode == BaseButton.DrawMode.Hover || button.HasFocus();
                bool illuminate = !button.Disabled && Settings.Instance.GUILightEffectsEnabled &&
                    (button.IsHovered() || button.HasFocus());
                if (illuminated != illuminate)
                {
                    illuminated = illuminate;
                    fade?.Kill();
                    fade = pool.CreateTween();
                    fade.TweenProperty(pool, "self_modulate:a", illuminate ? 0.56f : 0.0f, 0.15)
                        .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
                }

                icon.SelfModulate = Colors.White with { A = button.Disabled ? 0.40f : lit ? 1 : 0.78f };
                indicator.Visible = !button.Disabled && lit;
                indicator.SelfModulate = Colors.White with { A = active ? 0.95f : 0.55f };
            }
        }
    }

    private void MenuPressed()
    {
        GUICommon.Instance.PlayButtonPressSound();
        PauseMenu.Instance.Open();
    }

    private void TogglePause()
    {
        GUICommon.Instance.PlayButtonPressSound();
        Paused = !Paused;
        EmitSignal(SignalName.OnPausePressed, Paused);
    }

    private void ProcessButtonPressed()
    {
        GUICommon.Instance.PlayButtonPressSound();
        EmitSignal(SignalName.OnProcessesPressed);
    }

    private void CompoundsButtonPressed()
    {
        GUICommon.Instance.PlayButtonPressSound();
        CompoundsPressed = !CompoundsPressed;
        EmitSignal(SignalName.OnCompoundsToggled, CompoundsPressed);
    }

    private void EnvironmentButtonPressed()
    {
        GUICommon.Instance.PlayButtonPressSound();
        EnvironmentPressed = !EnvironmentPressed;
        EmitSignal(SignalName.OnEnvironmentToggled, EnvironmentPressed);
    }

    private void SuicideButtonPressed()
    {
        GUICommon.Instance.PlayButtonPressSound();
        EmitSignal(SignalName.OnSuicidePressed);
    }

    private void HelpButtonPressed()
    {
        GUICommon.Instance.PlayButtonPressSound();
        PauseMenu.Instance.OpenToHelp();
    }

    private void StatisticsButtonPressed()
    {
        GUICommon.Instance.PlayButtonPressSound();
        ThriveopediaManager.OpenPage("CurrentWorld");
    }

    private void PausePressed(bool paused)
    {
        EmitSignal(SignalName.OnPausePressed, paused);
    }

    private void HeatButtonPressed(bool pressed)
    {
        GUICommon.Instance.PlayButtonPressSound();
        EmitSignal(SignalName.OnHeatToggled, pressed);
    }

    private void UpdateCompoundButton()
    {
        compoundsButton?.ButtonPressed = CompoundsPressed;
    }

    private void UpdateEnvironmentButton()
    {
        environmentButton?.ButtonPressed = EnvironmentPressed;
    }

    private void UpdateProcessPanelButton()
    {
        processPanelButton?.ButtonPressed = ProcessesPressed;
    }

    private void SpeedButtonPressed()
    {
        GUICommon.Instance.PlayButtonPressSound();
        SpeedModePressed = !SpeedModePressed;
        speedButton?.ApplyState(SpeedModePressed);
        EmitSignal(SignalName.OnSpeedModeToggled, SpeedModePressed);
    }

    private void UpdateSpeedButton()
    {
        if (speedButton == null)
            return;

        speedButton.ButtonPressed = SpeedModePressed;
        speedButton.ApplyState(SpeedModePressed);
        speedButton.Visible = speedModeAvailable;
    }

    private void UpdateButtonVisibility()
    {
        compoundsButton?.Visible = ShowCompoundPanelToggles;

        environmentButton?.Visible = ShowCompoundPanelToggles;

        suicideButton?.Visible = ShowSuicideButton;

        processPanelButton?.Visible = ShowProcessesButton;
    }
}
