using System;
using System.Collections.Generic;
using Godot;

/// <summary>
///   Controls the process panel contents
/// </summary>
public partial class ProcessPanel : CustomWindow
{
    [Export]
    public bool ShowCustomCloseButton;

#pragma warning disable CA2213
    [Export]
    private ProcessList processList = null!;

    [Export]
    private Container closeButtonContainer = null!;

    [Export]
    private CustomWindow processPanelExplanation = null!;

    [Export]
    private Label multicellularExplanationLabel = null!;

    [Export]
    private ShaderMaterial? glassMaterial;

    [Export]
    private ScrollContainer? fitOnFirstOpen;
#pragma warning restore CA2213

    private (Vector2 Direction, Vector4 Pane) viewOffset;
    private bool isMicrobe;

    [Signal]
    public delegate void ToggleProcessPressedEventHandler(ChemicalEquation equation, bool enabled);

    public IEnumerable<IProcessDisplayInfo>? ShownData { get; set; }

    public System.Action<IProcessDisplayInfo, int>? InspectProcess
    {
        set => processList.InspectProcess = value;
    }

    public bool IsMicrobe
    {
        get => isMicrobe;

        set
        {
            if (isMicrobe == value)
                return;

            isMicrobe = value;

            UpdateMulticellularStatus();
        }
    }

    public float ExternalSpeedModifier
    {
        get => processList.ExternalSpeedModifier;

        set => processList.ExternalSpeedModifier = value;
    }

    public override void _Ready()
    {
        closeButtonContainer.Visible = ShowCustomCloseButton;

        // To make sure processes refresh when the game is paused
        ProcessMode = ProcessModeEnum.Always;

        UpdateMulticellularStatus();
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree())
            return;

        if (glassMaterial != null)
            HudGlassReflection.Update(this, glassMaterial, ref viewOffset);

        processList.ProcessesToShow = ShownData;

        // Wait for live equations to lay out before fitting. Later changes respect the player's window size.
        if (fitOnFirstOpen != null && processList.GetChildCount() > 0 && processList.GetCombinedMinimumSize().Y > 0)
        {
            var content = processList.GetParent<Control>().GetCombinedMinimumSize().Y;
            var height = Size.Y - fitOnFirstOpen.Size.Y + content;
            Size = new Vector2(Size.X, MathF.Min(Size.Y, height));
            fitOnFirstOpen = null;
        }
    }

    public void OnHelpButtonPressed()
    {
        processPanelExplanation.PopupCenteredShrink();
    }

    private void ToggleProcessToggled(ChemicalEquation equation, bool enabled)
    {
        EmitSignal(SignalName.ToggleProcessPressed, equation, enabled);
    }

    private void UpdateMulticellularStatus()
    {
        multicellularExplanationLabel.Visible = !isMicrobe;

        WindowTitle = isMicrobe ?
            Localization.Translate("PROCESS_PANEL_TITLE_MICROBE") :
            Localization.Translate("PROCESS_PANEL_TITLE");
    }
}
