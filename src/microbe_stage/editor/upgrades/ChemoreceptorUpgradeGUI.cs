using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
///   Upgrade GUI for the chemoreceptor to configure what it detects
/// </summary>
public partial class ChemoreceptorUpgradeGUI : VBoxContainer, IOrganelleUpgrader, IOrganelleUpgradeChoices
{
#pragma warning disable CA2213
    [Export]
    private OptionButton compoundsSelector = null!;

    [Export]
    private Label compoundLabel = null!;

    [Export]
    private OptionButton speciesSelector = null!;

    [Export]
    private Label speciesLabel = null!;

    [Export]
    private Slider maximumDistanceSlider = null!;

    [Export]
    private Slider minimumAmountSlider = null!;

    [Export]
    private Label minimumAmountLabel = null!;

    [Export]
    private TweakedColourPicker colourSelector = null!;
#pragma warning restore CA2213

    private IReadOnlyList<CompoundDefinition>? shownCompoundChoices;
    private IReadOnlyList<Species>? shownSpeciesChoices;
    private TargetType target;

    /// <inheritdoc/>
    public event Action? OnSettingsChanged;

    private enum TargetType
    {
        Compound = 0,
        Species = 1,
    }

    public override void _Ready()
    {
        compoundsSelector.Clear();
        speciesSelector.Clear();

        maximumDistanceSlider.MinValue = Constants.CHEMORECEPTOR_RANGE_MIN;
        maximumDistanceSlider.MaxValue = Constants.CHEMORECEPTOR_RANGE_MAX;
        minimumAmountSlider.MinValue = Constants.CHEMORECEPTOR_AMOUNT_MIN;
        minimumAmountSlider.MaxValue = Constants.CHEMORECEPTOR_AMOUNT_MAX;

        TypeChanged(TargetType.Compound);
    }

    public IEnumerable<OrganelleUpgradeChoice> GetChoices(OrganelleTemplate organelle)
    {
        bool species = organelle.Upgrades?.CustomUpgradeData is ChemoreceptorUpgrades { TargetSpecies: not null };
        yield return new OrganelleUpgradeChoice(nameof(TargetType.Compound), Localization.Translate("COMPOUNDS"),
            string.Empty, !species, _ => { }, Select: () => TypeChanged(TargetType.Compound));
        yield return new OrganelleUpgradeChoice(nameof(TargetType.Species), Localization.Translate("SPECIES"),
            string.Empty, species, _ => { }, Select: () => TypeChanged(TargetType.Species),
            UnavailableReason: shownSpeciesChoices?.Count > 0 ? null :
                Localization.Translate("UPGRADE_REQUIRES_SPECIES"));
    }

    public void OnStartFor(OrganelleTemplate organelle, GameProperties currentGame, float costMultiplier)
    {
        shownCompoundChoices = SimulationParameters.Instance.GetCloudCompounds()
            .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();

        foreach (var choice in shownCompoundChoices)
        {
            compoundsSelector.AddItem(choice.Name);
        }

        shownSpeciesChoices = currentGame.GameWorld.Map.FindAllSpeciesWithPopulation()
            .OrderBy(c => c.GetDisplayName(), StringComparer.OrdinalIgnoreCase).ToList();

        foreach (var choice in shownSpeciesChoices)
        {
            speciesSelector.AddItem(choice.GetDisplayName());
        }

        // Apply current upgrade values or defaults
        if (organelle.Upgrades?.CustomUpgradeData is ChemoreceptorUpgrades configuration)
        {
            LoadConfiguration(configuration, shownCompoundChoices, shownSpeciesChoices);
        }
        else
        {
            var defaultCompound =
                SimulationParameters.Instance.GetCompoundDefinition(Constants.CHEMORECEPTOR_DEFAULT_COMPOUND);
            var defaultConfiguration = new ChemoreceptorUpgrades(defaultCompound.ID, null,
                Constants.CHEMORECEPTOR_RANGE_DEFAULT, Constants.CHEMORECEPTOR_AMOUNT_DEFAULT, defaultCompound.Colour);
            LoadConfiguration(defaultConfiguration, shownCompoundChoices, shownSpeciesChoices);
        }
    }

    public bool ApplyChanges(ICellEditorComponent editorComponent, OrganelleUpgrades organelleUpgrades)
    {
        if (shownCompoundChoices == null || shownSpeciesChoices == null)
        {
            GD.PrintErr("Chemoreceptor upgrade GUI was not opened properly");
            return false;
        }

        // Force some type/compound/species to be selected
        if (compoundsSelector.Selected == -1 && compoundsSelector.ItemCount > 0)
            compoundsSelector.Selected = 0;
        if (speciesSelector.Selected == -1 && speciesSelector.ItemCount > 0)
            speciesSelector.Selected = 0;

        // Only one type of object can be detected
        Compound compoundChoice = Compound.Invalid;
        Species? speciesChoice = null;

        if (target == TargetType.Compound)
        {
            if (compoundsSelector.Selected < 0)
                return false;

            compoundChoice = shownCompoundChoices[compoundsSelector.Selected].ID;
        }
        else
        {
            if (speciesSelector.Selected < 0)
                return false;

            speciesChoice = shownSpeciesChoices[speciesSelector.Selected];
        }

        organelleUpgrades.CustomUpgradeData = new ChemoreceptorUpgrades(compoundChoice, speciesChoice,
            (float)maximumDistanceSlider.Value, (float)minimumAmountSlider.Value, colourSelector.Color);
        return true;
    }

    public bool IsCurrentStateDefault()
    {
        if (shownCompoundChoices == null || target != TargetType.Compound ||
            compoundsSelector.Selected < 0)
        {
            return false;
        }

        var selectedCompound = shownCompoundChoices[compoundsSelector.Selected];

        return selectedCompound.ID == Constants.CHEMORECEPTOR_DEFAULT_COMPOUND &&
            MathUtils.IsEqualApproximately((float)maximumDistanceSlider.Value,
                Constants.CHEMORECEPTOR_RANGE_DEFAULT, MathUtils.EPSILON) &&
            MathUtils.IsEqualApproximately((float)minimumAmountSlider.Value,
                Constants.CHEMORECEPTOR_AMOUNT_DEFAULT, MathUtils.EPSILON) &&
            colourSelector.Color == selectedCompound.Colour;
    }

    public void SelectionChanged(int index)
    {
        ApplySelectionColour();
        OnSettingsChanged?.Invoke();
    }

    private void TypeChanged(TargetType type)
    {
        if (target == type && shownCompoundChoices != null)
            return;

        target = type;

        // Make either species or compound menu visible
        speciesSelector.Visible = false;
        speciesLabel.Visible = false;
        compoundsSelector.Visible = false;
        compoundLabel.Visible = false;
        minimumAmountSlider.Visible = false;
        minimumAmountLabel.Visible = false;

        switch (type)
        {
            case TargetType.Compound:
            {
                compoundsSelector.Visible = true;
                compoundLabel.Visible = true;
                minimumAmountSlider.Visible = true;
                minimumAmountLabel.Visible = true;
                break;
            }

            case TargetType.Species:
                speciesSelector.Visible = true;
                speciesLabel.Visible = true;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(type));
        }

        ApplySelectionColour();
        OnSettingsChanged?.Invoke();
    }

    private void OnSliderValueChanged(float value)
    {
        _ = value;
        OnSettingsChanged?.Invoke();
    }

    private void OnColourChanged(Color colour)
    {
        _ = colour;
        OnSettingsChanged?.Invoke();
    }

    /// <summary>
    ///   Sets the GUI up to reflect an existing configuration
    /// </summary>
    private void LoadConfiguration(ChemoreceptorUpgrades configuration,
        IReadOnlyList<CompoundDefinition> shownCompoundChoices, IReadOnlyList<Species> shownSpeciesChoices)
    {
        if (configuration.TargetCompound != Compound.Invalid)
        {
            TypeChanged(TargetType.Compound);
            compoundsSelector.Selected = shownCompoundChoices.FindIndex(c => c.ID == configuration.TargetCompound);
        }
        else if (configuration.TargetSpecies != null)
        {
            TypeChanged(TargetType.Species);
            speciesSelector.Selected = shownSpeciesChoices.FindIndex(c => c == configuration.TargetSpecies);
        }

        maximumDistanceSlider.Value = configuration.SearchRange;
        minimumAmountSlider.Value = configuration.SearchAmount;
        colourSelector.Color = configuration.LineColour;
    }

    /// <summary>
    ///   Applies the color of a selected target to the color picker
    /// </summary>
    private void ApplySelectionColour()
    {
        if (target == TargetType.Compound && shownCompoundChoices != null
            && compoundsSelector.Selected >= 0)
        {
            colourSelector.Color = shownCompoundChoices[compoundsSelector.Selected].Colour;
        }

        if (target == TargetType.Species && shownSpeciesChoices != null
            && speciesSelector.Selected >= 0)
        {
            colourSelector.Color = shownSpeciesChoices[speciesSelector.Selected].SpeciesColour;
        }
    }
}
