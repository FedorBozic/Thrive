using System;
using System.Collections.Generic;
using Godot;

/// <summary>
///   An inherited bacterial arrangement has one coil and length for all motors. Keep a separate
///   draft for each node so the player can compare options without losing the previous adjustments.
/// </summary>
public partial class FlagellumUpgradeGUI : VBoxContainer, IOrganelleUpgrader, IOrganelleUpgradeChoices
{
    private readonly Dictionary<FlagellarArrangement, FlagellarDistribution> drafts = new();

#pragma warning disable CA2213
    [Export]
    private Slider lengthSlider = null!;

    private Slider abundance = null!;
    private Slider spread = null!;
    private Slider inclination = null!;
    private BacterialFlagellum? preview;

    // Owned by the membrane cache.
    private MembranePointData? surface;
#pragma warning restore CA2213

    private FlagellarDistribution installed;
    private FlagellarArrangement selected;
    private MovementComponentFactory motor = null!;
    private float energyCostMultiplier;
    private bool changingPattern;

    /// <inheritdoc/>
    public event Action? OnSettingsChanged;

    public override void _Ready()
    {
        lengthSlider.MaxValue = Constants.FLAGELLA_MAX_UPGRADE_LENGHT;
        lengthSlider.MinValue = Constants.FLAGELLA_MIN_UPGRADE_LENGHT;
        abundance = GetNode<Slider>("Controls/Abundance");
        spread = GetNode<Slider>("Controls/Spread");
        inclination = GetNode<Slider>("Controls/Inclination");
        inclination.MinValue = -FlagellarDistribution.MaximumInclination;
        inclination.MaxValue = FlagellarDistribution.MaximumInclination;
    }

    public void OnStartFor(OrganelleTemplate organelle, GameProperties currentGame, float costMultiplier)
    {
        var upgrade = organelle.Upgrades?.CustomUpgradeData as FlagellumUpgrades;
        lengthSlider.SetValueNoSignal(upgrade?.LengthFraction ?? 0);
        OnLengthChanged(lengthSlider.Value);

        if (organelle.BacterialGeometry is not { } geometry ||
            !organelle.Definition.TryGetGraphicsScene(organelle.Upgrades, out var scene, true))
        {
            return;
        }

        var parent = (MicrobeSpecies)currentGame.GameWorld.PlayerSpecies;
        motor = organelle.Definition.Components.Movement!;
        energyCostMultiplier = currentGame.GameWorld.WorldSettings.EnergyCostMultiplier;
        installed = upgrade?.Distribution ?? default;
        drafts[installed.Arrangement] = installed;

        // Use this generation's edited body with a private material. The installed system stays untouched.
        surface = MembraneComputationHelpers.GetOrComputeMembraneShape([], parent.MembraneType, true, geometry.Shape);
        var viewport = GetNode<SubViewport>("Preview/Viewport");
        viewport.Msaa3D = Settings.Instance.MSAAResolution;
        viewport.GetNode<MeshInstance3D>("Body").Mesh = surface.GeneratedMesh;
        preview = scene.LoadedScene.Instantiate<BacterialFlagellum>();
        preview.Configure(organelle.VisualOrigin, organelle.Upgrades);
        viewport.AddChild(preview);
        viewport.GetParent<Control>().Show();
        GetNode<Control>("Description").Hide();
        inclination.Show();
        GetNode<Label>("Controls/InclinationTitle").Show();
        GetNode<Label>("Controls/Angle").Show();
    }

    public IEnumerable<OrganelleUpgradeChoice> GetChoices(OrganelleTemplate organelle)
    {
        if (preview == null)
        {
            var definition = organelle.Definition;
            yield return new OrganelleUpgradeChoice(definition.InternalName, definition.NameWithoutSpecialCharacters,
                string.Empty, true, _ => { });
            yield break;
        }

        var patterns = Enum.GetValues<FlagellarArrangement>();
        foreach (var pattern in patterns)
        {
            drafts.TryAdd(pattern, new FlagellarDistribution(pattern, inclination: installed.Inclination));
            yield return new OrganelleUpgradeChoice(pattern.ToString(), NameOf(pattern), Summary(pattern),
                installed.Arrangement == pattern,
                candidate => candidate.CustomUpgradeData = new FlagellumUpgrades((float)lengthSlider.Value,
                    drafts[pattern]), Select: () => SelectPattern(pattern), Draw: FlagellarIcon.For(pattern));
        }
    }

    public bool ApplyChanges(ICellEditorComponent editorComponent, OrganelleUpgrades organelleUpgrades)
    {
        // Bacterial choices configure the candidate directly, including when pricing an unselected node.
        if (preview == null)
        {
            var previous = organelleUpgrades.CustomUpgradeData as FlagellumUpgrades;
            organelleUpgrades.CustomUpgradeData = new FlagellumUpgrades((float)lengthSlider.Value,
                previous?.Distribution ?? default);
        }

        return true;
    }

    public bool IsCurrentStateDefault()
    {
        return (preview == null || drafts[selected] == default) &&
            MathUtils.IsEqualApproximately((float)lengthSlider.Value, 0, MathUtils.EPSILON);
    }

    internal static string NameOf(FlagellarArrangement pattern)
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

    private static string Summary(FlagellarArrangement pattern)
    {
        return pattern switch
        {
            FlagellarArrangement.Monotrichous => Localization.Translate("FLAGELLA_SINGLE_HINT"),
            FlagellarArrangement.Amphitrichous => Localization.Translate("FLAGELLA_BIPOLAR_HINT"),
            FlagellarArrangement.Lophotrichous => Localization.Translate("FLAGELLA_TUFT_HINT"),
            FlagellarArrangement.Amphilophotrichous => Localization.Translate("FLAGELLA_TWO_TUFTS_HINT"),
            FlagellarArrangement.Lateral => Localization.Translate("FLAGELLA_ROWS_HINT"),
            FlagellarArrangement.Equatorial => Localization.Translate("FLAGELLA_BELT_HINT"),
            FlagellarArrangement.Peritrichous => Localization.Translate("FLAGELLA_DISPERSED_HINT"),
            _ => throw new ArgumentOutOfRangeException(nameof(pattern)),
        };
    }

    private void SelectPattern(FlagellarArrangement pattern)
    {
        changingPattern = true;
        selected = pattern;
        var draft = drafts[pattern];
        var (minimum, maximum, step, _) = FlagellarDistribution.Range(pattern);
        abundance.MinValue = minimum;
        abundance.MaxValue = maximum;
        abundance.Step = step;
        abundance.SetValueNoSignal(draft.Abundance);
        spread.SetValueNoSignal(draft.Spread);
        inclination.SetValueNoSignal(draft.Inclination);

        // A single motor at each occupied pole has neither a count range nor a fan.
        abundance.Visible = spread.Visible = minimum != maximum;
        GetNode<Label>("Controls/AbundanceTitle").Visible = abundance.Visible;
        GetNode<Label>("Controls/Count").Visible = abundance.Visible;
        GetNode<Label>("Controls/SpreadTitle").Visible = spread.Visible;
        GetNode<Label>("Controls/Width").Visible = spread.Visible;

        changingPattern = false;
        UpdateDistribution();
    }

    private void OnDistributionChanged(double value)
    {
        if (changingPattern || preview == null)
            return;

        drafts[selected] = new FlagellarDistribution(selected, (int)abundance.Value, (int)spread.Value,
            (int)inclination.Value);
        UpdateDistribution();
        OnSettingsChanged?.Invoke();
    }

    private void UpdateDistribution()
    {
        var draft = drafts[selected];
        GetNode<Label>("Controls/Count").Text = draft.Abundance.ToString();
        GetNode<Label>("Controls/Width").Text = $"{draft.Spread}%";
        GetNode<Label>("Controls/Angle").Text = $"{draft.Inclination:+0;-0;0}°";
        preview!.Arrange(surface!, draft);
        FitPreview();
    }

    private void OnLengthChanged(double value)
    {
        GetNode<Label>("Controls/Length").Text = $"{BacterialFlagellum.RelativeLength((float)value):0.###}×";
        if (preview != null)
        {
            preview.SetLength((float)value);
            FitPreview();
        }

        OnSettingsChanged?.Invoke();
    }

    private void FitPreview()
    {
        var drive = FlagellarDrive.Create(motor, surface!.Morphology, drafts[selected], (float)lengthSlider.Value);
        var stats = GetNode<Label>("Performance");
        stats.Show();
        stats.Text = Localization.Translate("FLAGELLA_THRUST_PREVIEW").FormatSafe(
            drive.Forward / Constants.FLAGELLA_FORCE_DISPLAY_DIVISOR,
            drive.Reverse / Constants.FLAGELLA_FORCE_DISPLAY_DIVISOR,
            drive.Side / Constants.FLAGELLA_FORCE_DISPLAY_DIVISOR) + "\n" +
            Localization.Translate("FLAGELLA_POWER_PREVIEW").FormatSafe(drive.Steering * 100,
                drive.RunCost * energyCostMultiplier, drive.TurnCost * energyCostMultiplier);

        // A slightly oblique view makes positive and negative elevations distinguishable.
        var camera = GetNode<Camera3D>("Preview/Viewport/Camera");
        var view = new Transform3D(camera.Basis.Inverse(), Vector3.Zero);
        var bounds = view * surface!.GeneratedMesh.GetAabb();
        foreach (var motor in preview!.Motors)
            bounds = bounds.Merge(view * motor.Transform * motor.CustomAabb);

        camera.Position = camera.Basis * (bounds.GetCenter() + Vector3.Back * 40);
        camera.Size = 1.1f * Math.Max(bounds.Size.Y, bounds.Size.X / 1.75f);
    }
}
