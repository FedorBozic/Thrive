using System.Collections.Generic;

public interface IReadOnlyOrganelleUpgrades
{
    public ProteinAdaptation Protein { get; }

    public float Expression { get; }

    public IReadOnlyList<string> UnlockedFeatures { get; }

    public IComponentSpecificUpgrades? CustomUpgradeData { get; }

    public OrganelleUpgrades? Clone();
}
