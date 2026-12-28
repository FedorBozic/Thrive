using System;
using System.Collections.Generic;
using Godot;

/// <summary>
///   The pilus inspector's three controls set abundance, spread and in-plane rotation here.
///   Keep drafts separate so comparing patterns doesn't overwrite the last edit on another branch.
/// </summary>
public partial class InjectorUpgradeGUI : VBoxContainer, IOrganelleUpgrader, IOrganelleUpgradeChoices
{
    private readonly Dictionary<InjectorArrangement, InjectorUpgrades> drafts = new();

#pragma warning disable CA2213
    private Slider abundance = null!;
    private Slider spread = null!;
    private Slider rotation = null!;
    private AppendagePreview preview = null!;
#pragma warning restore CA2213

    private InjectorArrangement selected;
    private bool changingPattern;
    private float singleSiteLoad;
    private float installedLoad;

    public event Action? OnSettingsChanged;

    public override void _Ready()
    {
        preview = GetNode<AppendagePreview>("Preview");
        abundance = GetNode<Slider>("Controls/Abundance");
        spread = GetNode<Slider>("Controls/Spread");
        rotation = GetNode<Slider>("Controls/Inclination");
        rotation.MinValue = -InjectorUpgrades.MaximumRotation;
        rotation.MaxValue = InjectorUpgrades.MaximumRotation;
    }

    public void OnStartFor(OrganelleTemplate organelle, GameProperties currentGame, float costMultiplier)
    {
        if (organelle.BacterialGeometry is not { } geometry ||
            !organelle.Definition.TryGetGraphicsScene(organelle.Upgrades, out var scene, true))
        {
            Hide();
            return;
        }

        // Use the edited cell's volume, allocation and both injector dials for the comparison.
        float protein = BacterialPhysiology.Demand(organelle.Definition, geometry.Volume).Enzymes;
        protein *= BacterialExpression.Investment(organelle.Definition, organelle.Upgrades);
        singleSiteLoad = BacterialPhysiology.CalculateProteinLoad(geometry.Shape, protein, out _);
        installedLoad = singleSiteLoad * InjectorUpgrades.From(organelle.Upgrades).ProteinFactor;

        var parent = (MicrobeSpecies)currentGame.GameWorld.PlayerSpecies;
        var surface = MembraneComputationHelpers.GetOrComputeMembraneShape([], parent.MembraneType, true,
            geometry.Shape);
        preview.Display(surface, scene.LoadedScene.Instantiate<ContractileInjector>());
    }

    public IEnumerable<OrganelleUpgradeChoice> GetChoices(OrganelleTemplate organelle)
    {
        var installed = InjectorUpgrades.From(organelle.Upgrades);
        foreach (var pattern in Enum.GetValues<InjectorArrangement>())
        {
            bool active = installed.Arrangement == pattern;
            drafts[pattern] = active ? installed : new InjectorUpgrades(pattern, rotation: installed.Rotation);
            var (name, hint) = Describe(pattern);
            yield return new OrganelleUpgradeChoice(pattern.ToString(), name, hint, active, candidate =>
            {
                var draft = drafts[pattern];
                candidate.CustomUpgradeData = draft == InjectorUpgrades.Default ? null : draft;
            }, Select: () => SelectPattern(pattern), Draw: FlagellarIcon.ForInjector(pattern));
        }
    }

    public bool ApplyChanges(ICellEditorComponent editorComponent, OrganelleUpgrades organelleUpgrades)
    {
        // Each choice applies its draft to a clone, preserving the penetration level.
        return true;
    }

    public bool IsCurrentStateDefault()
    {
        return drafts[selected] == InjectorUpgrades.Default;
    }

    private static (string Name, string Hint) Describe(InjectorArrangement pattern)
    {
        return pattern switch
        {
            InjectorArrangement.Polar => (Localization.Translate("PILI_POLAR"),
                Localization.Translate("INJECTOR_POLAR_HINT")),
            InjectorArrangement.RearPolar => (Localization.Translate("PILI_REAR_POLAR"),
                Localization.Translate("INJECTOR_REAR_POLAR_HINT")),
            InjectorArrangement.Bipolar => (Localization.Translate("PILI_BIPOLAR"),
                Localization.Translate("INJECTOR_BIPOLAR_HINT")),
            InjectorArrangement.Lateral => (Localization.Translate("FLAGELLA_LATERAL"),
                Localization.Translate("INJECTOR_LATERAL_HINT")),
            InjectorArrangement.Peritrichous => (Localization.Translate("FLAGELLA_PERITRICHOUS"),
                Localization.Translate("INJECTOR_PERITRICHOUS_HINT")),
            InjectorArrangement.Equatorial => (Localization.Translate("FLAGELLA_EQUATORIAL"),
                Localization.Translate("INJECTOR_EQUATORIAL_HINT")),
            _ => throw new ArgumentOutOfRangeException(nameof(pattern)),
        };
    }

    private void SelectPattern(InjectorArrangement pattern)
    {
        changingPattern = true;
        selected = pattern;
        var draft = drafts[pattern];
        var (minimum, maximum, step, _) = InjectorUpgrades.Range(pattern);
        abundance.MinValue = minimum;
        abundance.MaxValue = maximum;
        abundance.Step = step;
        abundance.SetValueNoSignal(draft.Abundance);
        spread.SetValueNoSignal(draft.Spread);
        rotation.SetValueNoSignal(draft.Rotation);
        changingPattern = false;
        UpdateDistribution(draft);
    }

    private void OnDistributionChanged(double value)
    {
        if (changingPattern || !drafts.ContainsKey(selected))
            return;

        var draft = new InjectorUpgrades(selected, (int)abundance.Value, (int)spread.Value, (int)rotation.Value);
        drafts[selected] = draft;
        UpdateDistribution(draft);
        OnSettingsChanged?.Invoke();
    }

    private void UpdateDistribution(InjectorUpgrades draft)
    {
        spread.Visible = draft.HasSpread;
        GetNode<Label>("Controls/SpreadTitle").Visible = draft.HasSpread;
        GetNode<Label>("Controls/Width").Visible = draft.HasSpread;
        GetNode<Label>("Controls/Count").Text = draft.Abundance.ToString();
        GetNode<Label>("Controls/Width").Text = $"{draft.Spread}%";
        GetNode<Label>("Controls/Angle").Text = $"{draft.Rotation:+0;-0;0}°";
        float load = singleSiteLoad * draft.ProteinFactor;
        GetNode<Label>("Protein/Load").Text = load == installedLoad ?
            $"{load:P1}" : $"{installedLoad:P1} → {load:P1}";
        preview.UpdateInjectors(draft);
    }
}
