using System;
using Godot;

/// <summary>
///   Upgrade GUI for the flagellum that allows changing its length
/// </summary>
public partial class FlagellumUpgradeGUI : VBoxContainer, IOrganelleUpgrader
{
#pragma warning disable CA2213
    [Export]
    private Slider lengthSlider = null!;

    private BacterialFlagellum? preview;
    private Label? lengthReading;
#pragma warning restore CA2213

    /// <inheritdoc/>
    public event Action? OnSettingsChanged;

    public override void _Ready()
    {
        // Make sure GUI follows code constants
        lengthSlider.MaxValue = Constants.FLAGELLA_MAX_UPGRADE_LENGHT;
        lengthSlider.MinValue = Constants.FLAGELLA_MIN_UPGRADE_LENGHT;
    }

    public void OnStartFor(OrganelleTemplate organelle, GameProperties currentGame, float costMultiplier)
    {
        if (organelle.Upgrades?.CustomUpgradeData is FlagellumUpgrades flagellumUpgrades)
        {
            lengthSlider.Value = flagellumUpgrades.LengthFraction;
        }
        else
        {
            lengthSlider.Value = 0;
        }

        // Preview the actual inherited coil at a fixed magnification. The viewport owns its own
        // material so neither dragging the slider nor cancelling edits the cell in the background.
        if (organelle.BacterialGeometry != null &&
            organelle.Definition.TryGetGraphicsScene(organelle.Upgrades, out var scene, true))
        {
            var viewport = GetNode<SubViewport>("Preview/Viewport");
            viewport.Msaa3D = Settings.Instance.MSAAResolution;
            preview = scene.LoadedScene.Instantiate<BacterialFlagellum>();
            preview.Rotation = Vector3.Down * (MathF.PI / 2);
            preview.Configure(organelle.VisualOrigin, organelle.Position, organelle.Upgrades);
            viewport.AddChild(preview);
            viewport.GetParent<Control>().Show();
            lengthReading = GetNode<Label>("Length");
            lengthReading.Show();
            UpdatePreview((float)lengthSlider.Value);
        }
    }

    public bool ApplyChanges(ICellEditorComponent editorComponent, OrganelleUpgrades organelleUpgrades)
    {
        organelleUpgrades.CustomUpgradeData = new FlagellumUpgrades((float)lengthSlider.Value);

        return true;
    }

    public bool IsCurrentStateDefault()
    {
        return MathUtils.IsEqualApproximately((float)lengthSlider.Value, 0, MathUtils.EPSILON);
    }

    private void OnLengthChanged(float value)
    {
        UpdatePreview(value);
        OnSettingsChanged?.Invoke();
    }

    private void UpdatePreview(float value)
    {
        if (preview == null || lengthReading == null)
            return;

        preview.SetLength(value);
        lengthReading.Text = $"{BacterialFlagellum.RelativeLength(value):0.###}×";
    }
}
