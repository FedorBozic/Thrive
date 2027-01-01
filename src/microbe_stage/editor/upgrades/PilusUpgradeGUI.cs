using System;
using System.Collections.Generic;
using Godot;

/// <summary>
///   Each arrangement has an independent draft. Applying an edit changes the one installed system.
/// </summary>
public partial class PilusUpgradeGUI : VBoxContainer, IOrganelleUpgrader, IOrganelleUpgradeChoices
{
    private readonly Dictionary<PilusArrangement, PilusUpgrades> drafts = new();

#pragma warning disable CA2213
    private Slider abundance = null!;
    private Slider spread = null!;
    private Slider inclination = null!;
    private BacterialPilus? preview;
    private MembranePointData? surface;
#pragma warning restore CA2213

    private PilusArrangement selected;
    private OrganelleOccupancy occupancy = null!;
    private PilusStrength strength;
    private bool changingPattern;

    public event Action? OnSettingsChanged;

    public override void _Ready()
    {
        abundance = GetNode<Slider>("Controls/Abundance");
        spread = GetNode<Slider>("Controls/Spread");
        inclination = GetNode<Slider>("Controls/Inclination");
        inclination.MinValue = -FlagellarDistribution.MaximumInclination;
        inclination.MaxValue = FlagellarDistribution.MaximumInclination;
    }

    public void OnStartFor(OrganelleTemplate organelle, GameProperties currentGame, float costMultiplier)
    {
        if (organelle.BacterialGeometry is not { } geometry ||
            !organelle.Definition.TryGetGraphicsScene(null, out var scene, true))
        {
            Hide();
            return;
        }

        var parent = (MicrobeSpecies)currentGame.GameWorld.PlayerSpecies;
        occupancy = organelle.Definition.Occupancy;
        strength = PilusStrength.From(organelle.Definition, organelle.Upgrades);
        GetNode<AppendageOccupancy>("Occupancy").StartFor(organelle, geometry);
        surface = MembraneComputationHelpers.GetOrComputeMembraneShape([], parent.MembraneType, true, geometry.Shape);
        preview = scene.LoadedScene.Instantiate<BacterialPilus>();
        preview.Configure(organelle.VisualOrigin);
        GetNode<AppendagePreview>("Preview").Display(surface, preview);
    }

    public IEnumerable<OrganelleUpgradeChoice> GetChoices(OrganelleTemplate organelle)
    {
        if (preview == null)
            yield break;

        var installed = PilusUpgrades.From(organelle.Upgrades);
        foreach (var pattern in Enum.GetValues<PilusArrangement>())
        {
            var draft = installed.Arrangement == pattern ? installed :
                new PilusUpgrades(pattern, inclination: installed.Inclination);
            drafts[pattern] = draft;
            var (name, hint) = Describe(pattern);
            yield return new OrganelleUpgradeChoice(pattern.ToString(), name, hint,
                installed.Arrangement == pattern, candidate =>
                {
                    candidate.CustomUpgradeData = drafts[pattern] == PilusUpgrades.Default ? null : drafts[pattern];
                }, Select: () => SelectPattern(pattern), Draw: FlagellarIcon.ForPili(pattern));
        }
    }

    public bool ApplyChanges(ICellEditorComponent editorComponent, OrganelleUpgrades organelleUpgrades)
    {
        // Each choice writes its own draft, including when pricing an unselected node.
        return true;
    }

    public bool IsCurrentStateDefault()
    {
        return drafts[selected] == PilusUpgrades.Default;
    }

    private static (string Name, string Hint) Describe(PilusArrangement pattern)
    {
        return pattern switch
        {
            PilusArrangement.Polar => (Localization.Translate("PILI_POLAR"), Localization.Translate("PILI_POLAR_HINT")),
            PilusArrangement.RearPolar => (Localization.Translate("PILI_REAR_POLAR"),
                Localization.Translate("PILI_REAR_POLAR_HINT")),
            PilusArrangement.Bipolar => (Localization.Translate("PILI_BIPOLAR"),
                Localization.Translate("PILI_BIPOLAR_HINT")),
            PilusArrangement.Lateral => (Localization.Translate("FLAGELLA_LATERAL"),
                Localization.Translate("PILI_LATERAL_HINT")),
            PilusArrangement.Peritrichous => (Localization.Translate("FLAGELLA_PERITRICHOUS"),
                Localization.Translate("PILI_PERITRICHOUS_HINT")),
            PilusArrangement.Equatorial => (Localization.Translate("FLAGELLA_EQUATORIAL"),
                Localization.Translate("PILI_EQUATORIAL_HINT")),
            _ => throw new ArgumentOutOfRangeException(nameof(pattern)),
        };
    }

    private void SelectPattern(PilusArrangement pattern)
    {
        changingPattern = true;
        selected = pattern;
        var draft = drafts[pattern];
        var (minimum, maximum, step, _) = PilusUpgrades.Range(pattern);
        abundance.MinValue = minimum;
        abundance.MaxValue = maximum;
        abundance.Step = step;
        abundance.SetValueNoSignal(draft.Abundance);
        spread.SetValueNoSignal(draft.Spread);
        inclination.SetValueNoSignal(draft.Inclination);
        changingPattern = false;
        Show();
        UpdateDistribution(draft);
    }

    private void OnDistributionChanged(double value)
    {
        if (changingPattern || preview == null)
            return;

        var draft = new PilusUpgrades(selected, (int)abundance.Value, (int)spread.Value, (int)inclination.Value);
        drafts[selected] = draft;
        UpdateDistribution(draft);
        OnSettingsChanged?.Invoke();
    }

    private void UpdateDistribution(PilusUpgrades draft)
    {
        spread.Visible = draft.HasSpread;
        GetNode<Label>("Controls/SpreadTitle").Visible = draft.HasSpread;
        GetNode<Label>("Controls/Width").Visible = draft.HasSpread;
        GetNode<Label>("Controls/Count").Text = draft.Abundance.ToString();
        GetNode<Label>("Controls/Width").Text = $"{draft.Spread}%";
        GetNode<Label>("Controls/Angle").Text = $"{draft.Inclination:+0;-0;0}°";
        GetNode<AppendageOccupancy>("Occupancy").Preview(occupancy.PilusDemand(draft, strength));
        GetNode<AppendagePreview>("Preview").UpdatePili(surface!, preview!, draft);
    }
}
