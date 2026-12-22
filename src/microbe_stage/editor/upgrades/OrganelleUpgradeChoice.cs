using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
///   An alternative for one organelle. Configure writes only to a candidate clone. Select updates
///   any additional controls, such as the toxin statistics, when the player previews this option.
///   For staged upgrades the definition supplies the edges and the parent supplies the root.
/// </summary>
public sealed record OrganelleUpgradeChoice(string Id, string Name, string Description, bool Installed,
    Action<OrganelleUpgrades> Configure, Texture2D? Icon = null, Action? Select = null,
    UpgradeIconButton.DrawIcon? Draw = null, string? UnavailableReason = null)
{
    public static string ActiveId(OrganelleDefinition definition, IReadOnlyOrganelleUpgrades? upgrades)
    {
        if (definition.HasMovementComponent)
            return ((upgrades?.CustomUpgradeData as FlagellumUpgrades)?.Arrangement ?? default).ToString();

        if (definition.HasLysosomeComponent)
            return (upgrades?.CustomUpgradeData as LysosomeUpgrades)?.Enzyme.InternalName ?? Constants.LIPASE_ENZYME;

        if (definition.HasChemoreceptorComponent)
        {
            return upgrades?.CustomUpgradeData is ChemoreceptorUpgrades { TargetSpecies: not null } ?
                "Species" : "Compound";
        }

        if (definition.AvailableUpgrades.Count == 0 && !definition.UpgraderSkipDefaultControls &&
            definition.Components.Storage == null)
        {
            return definition.InternalName;
        }

        return upgrades?.CustomUpgradeData switch
        {
            StorageComponentUpgrades { SpecializedFor: not Compound.Invalid } storage =>
                SimulationParameters.GetCompound(storage.SpecializedFor).InternalName,
            _ => upgrades?.UnlockedFeatures.FirstOrDefault(definition.AvailableUpgrades.ContainsKey) ??
                Constants.ORGANELLE_UPGRADE_SPECIAL_NONE,
        };
    }

    public static string? FormConflict(OrganelleDefinition definition, IReadOnlyOrganelleUpgrades? upgrades,
        BacterialForm form)
    {
        if (definition.UpgradeRules.Count == 0)
            return null;

        var id = ActiveId(definition, upgrades);
        if (!definition.UpgradeRules.TryGetValue(id, out var rule) || rule.Allows(form))
            return null;

        var name = definition.HasMovementComponent ?
            FlagellumUpgradeGUI.NameOf(Enum.Parse<FlagellarArrangement>(id)) :
            definition.AvailableUpgrades.TryGetValue(id, out var feature) ? feature.Name :
            definition.NameWithoutSpecialCharacters;
        return Localization.Translate("UPGRADE_CHANGE_FIRST").FormatSafe(name);
    }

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
