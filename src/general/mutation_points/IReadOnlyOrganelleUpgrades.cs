using System.Collections.Generic;

public interface IReadOnlyOrganelleUpgrades
{
    public IReadOnlyDictionary<string, int>? SliderLevels { get; }

    public IReadOnlyList<string> UnlockedFeatures { get; }

    public IComponentSpecificUpgrades? CustomUpgradeData { get; }

    public OrganelleUpgrades? Clone();
}
