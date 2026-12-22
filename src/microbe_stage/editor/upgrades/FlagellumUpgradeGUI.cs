using System;
using Godot;

/// <summary>
///   Length controls for a flagellum and distribution of the inherited bacterial system.
/// </summary>
public partial class FlagellumUpgradeGUI : VBoxContainer, IOrganelleUpgrader
{
#pragma warning disable CA2213
    [Export]
    private Slider lengthSlider = null!;

    private BacterialFlagellum? preview;
    private Label? lengthReading;
    private OptionButton? arrangement;

    // Owned by the membrane cache.
    private MembranePointData? surface;
#pragma warning restore CA2213

    /// <inheritdoc/>
    public event Action? OnSettingsChanged;

    private FlagellarArrangement Pattern => (FlagellarArrangement)(arrangement?.Selected ?? 0);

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

        // Use the editing shape, including changes made this generation. Only the preview owns
        // its material so changing the settings never modifies the installed system.
        if (organelle.BacterialGeometry is { } geometry &&
            organelle.Definition.TryGetGraphicsScene(organelle.Upgrades, out var scene, true))
        {
            arrangement = GetNode<OptionButton>("Arrangement");
            foreach (var pattern in Enum.GetValues<FlagellarArrangement>())
                arrangement.AddItem($"{NameOf(pattern)}  ×{BacterialFlagellarLayout.MotorCount(pattern)}");

            var installed = organelle.Upgrades?.CustomUpgradeData as FlagellumUpgrades;
            arrangement.Select((int)(installed?.Arrangement ?? default));
            arrangement.Show();
            var membrane = ((MicrobeSpecies)currentGame.GameWorld.PlayerSpecies).MembraneType;
            surface = MembraneComputationHelpers.GetOrComputeMembraneShape([], membrane, true, geometry.Shape);
            var viewport = GetNode<SubViewport>("Preview/Viewport");
            viewport.Msaa3D = Settings.Instance.MSAAResolution;
            viewport.GetNode<MeshInstance3D>("Body").Mesh = surface.GeneratedMesh;
            preview = scene.LoadedScene.Instantiate<BacterialFlagellum>();
            preview.Configure(organelle.VisualOrigin, organelle.Upgrades);
            viewport.AddChild(preview);
            preview.Arrange(surface, Pattern);
            viewport.GetParent<Control>().Show();
            lengthReading = GetNode<Label>("Length");
            lengthReading.Show();
            UpdatePreview((float)lengthSlider.Value);
        }
    }

    public bool ApplyChanges(ICellEditorComponent editorComponent, OrganelleUpgrades organelleUpgrades)
    {
        organelleUpgrades.CustomUpgradeData = new FlagellumUpgrades((float)lengthSlider.Value, Pattern);

        return true;
    }

    public bool IsCurrentStateDefault()
    {
        return Pattern == FlagellarArrangement.Monotrichous &&
            MathUtils.IsEqualApproximately((float)lengthSlider.Value, 0, MathUtils.EPSILON);
    }

    private static string NameOf(FlagellarArrangement pattern)
    {
        return pattern switch
        {
            FlagellarArrangement.Monotrichous => Localization.Translate("FLAGELLA_MONOTRICHOUS"),
            FlagellarArrangement.Lophotrichous => Localization.Translate("FLAGELLA_LOPHOTRICHOUS"),
            FlagellarArrangement.Amphitrichous => Localization.Translate("FLAGELLA_AMPHITRICHOUS"),
            FlagellarArrangement.Amphilophotrichous => Localization.Translate("FLAGELLA_AMPHILOPHOTRICHOUS"),
            FlagellarArrangement.Lateral => Localization.Translate("FLAGELLA_LATERAL"),
            FlagellarArrangement.Peritrichous => Localization.Translate("FLAGELLA_PERITRICHOUS"),
            FlagellarArrangement.Equatorial => Localization.Translate("FLAGELLA_EQUATORIAL"),
            _ => throw new ArgumentOutOfRangeException(nameof(pattern)),
        };
    }

    private void OnArrangementSelected(long index)
    {
        preview!.Arrange(surface!, (FlagellarArrangement)index);
        UpdatePreview((float)lengthSlider.Value);
        OnSettingsChanged?.Invoke();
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

        // Turn the cell sideways to give the longest axis room in the inspector.
        var camera = GetNode<Camera3D>("Preview/Viewport/Camera");
        var bounds = surface!.GeneratedMesh.GetAabb();
        foreach (var motor in preview.Motors)
            bounds = bounds.Merge(motor.Transform * motor.CustomAabb);

        var centre = bounds.GetCenter();
        camera.Position = new Vector3(centre.X, 40, centre.Z);
        camera.Size = 1.15f * Math.Max(bounds.Size.X, bounds.Size.Z / 2);
    }
}
