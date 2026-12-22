using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
///   An alternative for one organelle. Configure writes only to a candidate clone. Select updates
///   any additional controls, such as the toxin statistics, when the player previews this option.
///   For staged upgrades, supply the IDs of reversible neighbours on each node and mark the
///   inherited root. Installed always indicates the current editor state.
/// </summary>
public sealed record OrganelleUpgradeChoice(string Id, string Name, string Description, bool Installed,
    Action<OrganelleUpgrades> Configure, Texture2D? Icon = null, Action? Select = null,
    IReadOnlyCollection<string>? Neighbours = null, bool Inherited = false, UpgradeIconButton.DrawIcon? Draw = null)
{
    public static IEnumerable<OrganelleUpgradeChoice> Features(OrganelleTemplate organelle)
    {
        var upgrades = organelle.Definition.AvailableUpgrades;
        var installed = organelle.Upgrades?.UnlockedFeatures.FirstOrDefault(upgrades.ContainsKey) ??
            Constants.ORGANELLE_UPGRADE_SPECIAL_NONE;

        // A definition can omit the explicit "none" entry. Keep the unmodified organelle reachable.
        if (!upgrades.ContainsKey(Constants.ORGANELLE_UPGRADE_SPECIAL_NONE))
        {
            yield return new OrganelleUpgradeChoice(Constants.ORGANELLE_UPGRADE_SPECIAL_NONE,
                Localization.Translate("UPGRADE_NAME_NONE"), Localization.Translate("UPGRADE_DESCRIPTION_NONE"),
                installed == Constants.ORGANELLE_UPGRADE_SPECIAL_NONE, ClearFeatures);
        }

        foreach (var (id, upgrade) in upgrades)
        {
            yield return new OrganelleUpgradeChoice(id, upgrade.Name, upgrade.Description, id == installed,
                candidate =>
                {
                    ClearFeatures(candidate);
                    if (!upgrade.IsDefault)
                        candidate.ModifiableUnlockedFeatures.Add(id);
                }, upgrade.LoadedIcon);
        }

        void ClearFeatures(OrganelleUpgrades candidate)
        {
            candidate.ModifiableUnlockedFeatures.RemoveAll(upgrades.ContainsKey);
        }
    }
}
