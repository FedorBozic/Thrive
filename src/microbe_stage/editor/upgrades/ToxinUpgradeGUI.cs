using System;
using System.Collections.Generic;
using Godot;
using Systems;

/// <summary>
///   Upgrades for toxin vacuole and prokaryotic variant of it
/// </summary>
public partial class ToxinUpgradeGUI : VBoxContainer, IOrganelleUpgrader, IOrganelleUpgradeChoices
{
#pragma warning disable CA2213
    [Export]
    private CellStatsIndicator damageIndicator = null!;

    [Export]
    private CellStatsIndicator damagePerOxygenIndicator = null!;

    [Export]
    private CellStatsIndicator baseMovementIndicator = null!;

    [Export]
    private CellStatsIndicator atpIndicator = null!;

    [Export]
    private Slider toxicitySlider = null!;

#pragma warning restore CA2213

    private ToxinType latestToxinType;

    /// <inheritdoc/>
    public event Action? OnSettingsChanged;

    public override void _Ready()
    {
        base._Ready();

        var percentage = Localization.Translate("PERCENTAGE_VALUE");
        damagePerOxygenIndicator.Format = percentage;
        baseMovementIndicator.Format = percentage;
        atpIndicator.Format = percentage;
    }

    public IEnumerable<OrganelleUpgradeChoice> GetChoices(OrganelleTemplate organelle)
    {
        foreach (var feature in OrganelleUpgradeChoice.Features(organelle))
        {
            var type = ToxinUpgradeNames.ToxinTypeFromName(feature.Id);
            yield return feature with { Select = () => UpdateStatIndicators(type) };
        }
    }

    public void OnStartFor(OrganelleTemplate organelle, GameProperties currentGame, float costMultiplier)
    {
        var type = organelle.Upgrades.GetToxinTypeFromUpgrades();
        if (organelle.Upgrades?.CustomUpgradeData is ToxinUpgrades toxin && type != toxin.BaseType)
            GD.PrintErr("Mismatch between custom toxin upgrade data and unlocked features list");

        toxicitySlider.SetValueNoSignal((organelle.Upgrades?.CustomUpgradeData as ToxinUpgrades)?.Toxicity ??
            Constants.DEFAULT_TOXICITY);
        UpdateStatIndicators(type);
    }

    public bool ApplyChanges(ICellEditorComponent editorComponent, OrganelleUpgrades organelleUpgrades)
    {
        // Read the candidate's feature so each branch previews the correct toxin at the current strength.
        organelleUpgrades.CustomUpgradeData = new ToxinUpgrades(organelleUpgrades.GetToxinTypeFromUpgrades(),
            (float)toxicitySlider.Value);
        return true;
    }

    public bool IsCurrentStateDefault()
    {
        return latestToxinType == ToxinType.Cytotoxin &&
            MathUtils.IsEqualApproximately((float)toxicitySlider.Value, Constants.DEFAULT_TOXICITY,
                MathUtils.EPSILON);
    }

    private void UpdateStatIndicators(ToxinType toxinType)
    {
        damageIndicator.Visible = true;
        damagePerOxygenIndicator.Visible = false;
        baseMovementIndicator.Visible = false;
        atpIndicator.Visible = false;

        latestToxinType = toxinType;

        UpdateToxinStats(toxinType);
    }

    private void UpdateToxinStats(ToxinType toxinType)
    {
        var damageMultiplier =
            MicrobeEmissionSystem.ToxinAmountMultiplierFromToxicity((float)toxicitySlider.Value, toxinType);

        switch (toxinType)
        {
            case ToxinType.Oxytoxy:
            {
                damageIndicator.Value = (float)Math.Round(Constants.OXYTOXY_DAMAGE * damageMultiplier, 1);
                damagePerOxygenIndicator.Visible = true;
                damagePerOxygenIndicator.Value = -100 * Constants.OXYTOXY_DAMAGE_DEBUFF_PER_ORGANELLE;
                baseMovementIndicator.Value = 0;
                atpIndicator.Value = 0;
                break;
            }

            case ToxinType.Cytotoxin:
            {
                damageIndicator.Value = (float)Math.Round(Constants.CYTOTOXIN_DAMAGE * damageMultiplier, 1);
                damagePerOxygenIndicator.Value = 0;
                baseMovementIndicator.Value = 0;
                atpIndicator.Value = 0;
                break;
            }

            case ToxinType.Macrolide:
            {
                damageIndicator.Value = 0;
                damagePerOxygenIndicator.Value = 0;
                baseMovementIndicator.Visible = true;
                baseMovementIndicator.Value =
                    (float)Math.Round(100 * Constants.MACROLIDE_BASE_MOVEMENT_DEBUFF * damageMultiplier);
                atpIndicator.Value = 0;
                break;
            }

            case ToxinType.ChannelInhibitor:
            {
                damageIndicator.Value = 0;
                damagePerOxygenIndicator.Value = 0;
                baseMovementIndicator.Value = 0;
                atpIndicator.Visible = true;
                atpIndicator.Value = (float)Math.Round(100 * Constants.CHANNEL_INHIBITOR_ATP_DEBUFF * damageMultiplier);
                break;
            }

            case ToxinType.OxygenMetabolismInhibitor:
            {
                damageIndicator.Value = (float)Math.Round(Constants.OXYGEN_INHIBITOR_DAMAGE * damageMultiplier, 1);
                damagePerOxygenIndicator.Visible = true;
                damagePerOxygenIndicator.Value = 100 * Constants.OXYGEN_INHIBITOR_DAMAGE_BUFF_PER_ORGANELLE;
                baseMovementIndicator.Value = 0;
                atpIndicator.Value = 0;
                break;
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(toxinType), toxinType, null);
        }
    }

    private void OnToxicityChanged(float value)
    {
        _ = value;

        // Update stats as the toxicity affects these
        UpdateToxinStats(latestToxinType);
        OnSettingsChanged?.Invoke();
    }
}
