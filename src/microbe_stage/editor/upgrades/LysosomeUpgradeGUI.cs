using System.Collections.Generic;
using Godot;

/// <summary>
///   Each hydrolytic enzyme is an alternative. A lysosome without an upgrade provides lipase.
/// </summary>
public partial class LysosomeUpgradeGUI : VBoxContainer, IOrganelleUpgradeChoices
{
    public IEnumerable<OrganelleUpgradeChoice> GetChoices(OrganelleTemplate organelle)
    {
        var enzymes = SimulationParameters.Instance.GetHydrolyticEnzymes();
        var installed = (organelle.Upgrades?.CustomUpgradeData as LysosomeUpgrades)?.Enzyme.InternalName ??
            Constants.LIPASE_ENZYME;
        foreach (var enzyme in enzymes)
        {
            yield return new OrganelleUpgradeChoice(enzyme.InternalName, enzyme.Name, enzyme.Description,
                enzyme.InternalName == installed,
                candidate => candidate.CustomUpgradeData = new LysosomeUpgrades(enzyme));
        }
    }
}
