using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
///   A vacuole can store all compounds or specialize in one eligible compound.
/// </summary>
public partial class VacuoleUpgradeGUI : VBoxContainer, IOrganelleUpgradeChoices
{
    /// <summary>
    ///   We need to explicitly block some compounds from upgrades as there's no way to otherwise skip these based on
    ///   just the properties of the compounds in the JSON.
    /// </summary>
    public static readonly Compound[] BlockedSpecializedCompounds = [Compound.Radiation, Compound.Temperature];

    public IEnumerable<OrganelleUpgradeChoice> GetChoices(OrganelleTemplate organelle)
    {
        // Environmental compounds and agents other than mucilage have separate storage rules.
        var choices = SimulationParameters.Instance.GetAllCompounds().Values
            .Where(c => !c.IsEnvironmental && (!c.IsAgent || c.ID == Compound.Mucilage) &&
                !BlockedSpecializedCompounds.Contains(c.ID)).ToList();

        var installed = (organelle.Upgrades?.CustomUpgradeData as StorageComponentUpgrades)?.SpecializedFor;
        float capacity = organelle.Definition.Components.Storage!.Capacity;
        yield return new OrganelleUpgradeChoice(Constants.ORGANELLE_UPGRADE_SPECIAL_NONE,
            Localization.Translate("UPGRADE_NAME_NONE"),
            Localization.Translate("VACUOLE_NOT_SPECIALIZED_DESCRIPTION").FormatSafe(capacity),
            !choices.Any(c => c.ID == installed),
            candidate => candidate.CustomUpgradeData = new StorageComponentUpgrades(Compound.Invalid));

        var description = Localization.Translate("VACUOLE_SPECIALIZED_DESCRIPTION").FormatSafe(capacity * 2);
        foreach (var compound in choices)
        {
            yield return new OrganelleUpgradeChoice(compound.InternalName, compound.Name, description,
                compound.ID == installed, candidate => candidate.CustomUpgradeData =
                    new StorageComponentUpgrades(compound.ID), compound.LoadedIcon);
        }
    }
}
