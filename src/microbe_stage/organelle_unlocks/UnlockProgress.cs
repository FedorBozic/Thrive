using System.Collections.Generic;
using System.Linq;
using Godot;
using SharedBase.Archive;
using UnlockConstraints;

/// <summary>
///   Stores which organelles have been unlocked by the player.
/// </summary>
public class UnlockProgress : IArchiveUpdatable
{
    public const ushort SERIALIZATION_VERSION = 2;

    // Rebuilt on editor entry, including after loading an editor save. Undo and map previews must
    // neither recompute these opportunities nor turn them into permanent discoveries.
    private readonly HashSet<OrganelleDefinition> eligible = new();

    /// <summary>
    ///   The organelles that the player can use.
    ///   The default value is, by-default, unlocked organelles (ones without a condition)
    /// </summary>
    private readonly HashSet<OrganelleDefinition> unlockedOrganelles =
        SimulationParameters.Instance.GetAllOrganelles().Where(o => o.UnlockConditions == null)
            .ToHashSet();

    /// <summary>
    ///   Organelles unlocked singe the last time in the editor.
    /// </summary>
    private readonly HashSet<OrganelleDefinition> recentlyUnlocked = new();

    /// <summary>
    ///   If true, <see cref="CanDevelop"/> ignores conditions but still requires reaching the organelle's stage
    /// </summary>
    public bool UnlockAll { get; set; }

    public ushort CurrentArchiveVersion => SERIALIZATION_VERSION;
    public ArchiveObjectType ArchiveObjectType => (ArchiveObjectType)ThriveArchiveObjectType.UnlockProgress;

    public static bool SupportsGameState(MainGameState state)
    {
        return state == MainGameState.MicrobeStage;
    }

    /// <summary>
    ///   Unlock an organelle, returning true if this is the first time it has been unlocked.
    /// </summary>
    public bool UnlockOrganelle(OrganelleDefinition organelle, GameProperties game)
    {
        if (organelle.UnlockConditions == null || game.FreeBuild || UnlockAll)
            return false;

        var firstTimeUnlocking = unlockedOrganelles.Add(organelle);

        if (firstTimeUnlocking)
            recentlyUnlocked.Add(organelle);

        return firstTimeUnlocking;
    }

    /// <summary>
    ///   Undoes an organelle unlock. Should be used sparingly, for example, good to use when the user can undo an
    ///   action that unlocked something
    /// </summary>
    /// <returns>True when could be performed, false if the organelle was not marked as unlocked</returns>
    public bool UndoOrganelleUnlock(OrganelleDefinition organelle)
    {
        if (!unlockedOrganelles.Remove(organelle))
            return false;

        recentlyUnlocked.Remove(organelle);
        return true;
    }

    /// <summary>
    ///   Check eligibility separately from acquiring the organelle. Only a committed development
    ///   or an endosymbiosis action grants a permanent unlock.
    /// </summary>
    public bool CanDevelop(OrganelleDefinition organelle, WorldAndPlayerDataSource worldAndPlayerData,
        GameProperties game, bool checkConditions)
    {
        // Stage-specific organelles remain unavailable until the player reaches their stage
        if (organelle.EditorButtonGroup == OrganelleDefinition.OrganelleGroup.Multicellular &&
            worldAndPlayerData.CurrentStage < Stage.MulticellularStage)
        {
            return false;
        }

        if (organelle.EditorButtonGroup == OrganelleDefinition.OrganelleGroup.Macroscopic &&
            worldAndPlayerData.CurrentStage < Stage.MacroscopicStage)
        {
            return false;
        }

        if (organelle.UnlockConditions == null || game.FreeBuild || UnlockAll || unlockedOrganelles.Contains(organelle))
            return true;

        if (checkConditions)
        {
            eligible.Remove(organelle);
            foreach (var condition in organelle.UnlockConditions)
            {
                if (condition.Satisfied(worldAndPlayerData))
                {
                    eligible.Add(organelle);
                    break;
                }
            }
        }

        return eligible.Contains(organelle);
    }

    /// <summary>
    ///   Has the organelle been recently unlocked?
    /// </summary>
    public bool RecentlyUnlocked(OrganelleDefinition organelle)
    {
        return recentlyUnlocked.Contains(organelle);
    }

    /// <summary>
    ///   Clear recently unlocked organelles.
    /// </summary>
    public void ClearRecentlyUnlocked()
    {
        recentlyUnlocked.Clear();
    }

    public void WritePropertiesToArchive(ISArchiveWriter writer)
    {
        writer.WriteObject(unlockedOrganelles);
        writer.WriteObject(recentlyUnlocked);
        writer.Write(UnlockAll);
    }

    public void ReadPropertiesFromArchive(ISArchiveReader reader, ushort version)
    {
        if (version is > SERIALIZATION_VERSION or <= 0)
            throw new InvalidArchiveVersionException(version, SERIALIZATION_VERSION);

        unlockedOrganelles.Clear();

        if (version < 2)
        {
            // We need to allow dummy-loading protoplasm and then remove it
            var dummyPlasm = new OrganelleDefinition
            {
                InternalName = "dummy_protoplasm",
                Name = "dummy_protoplasm",
            };

            SimulationParameters.Instance.RegisterDummyCompatibilityOrganelleForLoad(dummyPlasm, "protoplasm");

            foreach (var item in reader.ReadObject<HashSet<OrganelleDefinition>>())
            {
                unlockedOrganelles.Add(item);
            }

            SimulationParameters.Instance.RemoveDummyCompatibilityOrganelles();

            if (unlockedOrganelles.RemoveWhere(o => o.InternalName == dummyPlasm.InternalName) > 0)
                GD.Print("Loaded and removed old protoplasm reference in unlocks");
        }
        else
        {
            foreach (var item in reader.ReadObject<HashSet<OrganelleDefinition>>())
            {
                unlockedOrganelles.Add(item);
            }
        }

        eligible.Clear();
        recentlyUnlocked.Clear();
        foreach (var item in reader.ReadObject<HashSet<OrganelleDefinition>>())
        {
            recentlyUnlocked.Add(item);
        }

        UnlockAll = reader.ReadBool();
    }
}
