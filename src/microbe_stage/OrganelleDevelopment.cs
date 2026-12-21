using System;

/// <summary>
///   Shared cost, output and generation limits for systems and placed organelles.
/// </summary>
public static class OrganelleDevelopment
{
    public const int DevelopmentCost = 15;
    public const int Mature = 4;

    // A weak side activity uses less machinery than a dedicated, independently regulated copy.
    public static float Investment(IReadOnlyOrganelleUpgrades? upgrades)
    {
        return upgrades?.Development == 1 ? 0.5f : 1;
    }

    public static float Activity(int stage)
    {
        return SimulationParameters.Instance.ProcessModifiers.PathwayActivity(stage);
    }

    // An installed system without an explicit development stage functions at full strength.
    public static int StageOf(IReadOnlyOrganelleTemplate? system)
    {
        if (system == null)
            return 0;

        return system.Upgrades?.Development is > 0 and var stage ? stage : Mature;
    }

    public static int NextStage(int inherited, int current, bool freebuild)
    {
        if (freebuild)
            return Math.Min(current + 1, Mature);

        // Reacquiring a removed system restores the inherited stage, never a second increment.
        return current == 0 ? Math.Max(1, inherited) : Math.Min(current + 1, Math.Min(Mature, inherited + 1));
    }
}
