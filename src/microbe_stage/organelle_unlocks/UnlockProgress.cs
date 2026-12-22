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
    public const ushort SERIALIZATION_VERSION = 3;

    /// <summary>
    ///   The organelles that the player can use.
    ///   Initially only the starting equipment is available.
    /// </summary>
    private readonly HashSet<OrganelleDefinition> unlockedOrganelles =
        SimulationParameters.Instance.GetAllOrganelles()
            .Where(o => !o.DisabledForGameplay && !o.RequiresDevelopment)
            .ToHashSet();

    /// <summary>
    ///   Organelles unlocked since the last time in the editor.
    /// </summary>
    private readonly HashSet<OrganelleDefinition> recentlyUnlocked = new();

    /// <summary>
    ///   If true, <see cref="CanDevelop"/> ignores conditions but still requires reaching the organelle's stage
    /// </summary>
    public bool UnlockAll { get; set; }

    public OrganelleDiscoveries Discoveries { get; } = new();

    public ushort CurrentArchiveVersion => SERIALIZATION_VERSION;
    public ArchiveObjectType ArchiveObjectType => (ArchiveObjectType)ThriveArchiveObjectType.UnlockProgress;

    public static bool SupportsGameState(MainGameState state)
    {
        return state == MainGameState.MicrobeStage;
    }

    /// <summary>
    ///   Unlock an organelle, returning true if this is the first time it has been unlocked.
    /// </summary>
    public bool UnlockOrganelle(OrganelleDefinition organelle, GameProperties game, bool endosymbiosis = false)
    {
        if (!RequiresUnlock(organelle, game))
            return false;

        bool offered = Discoveries.IsOffered(organelle);
        if (!endosymbiosis && !organelle.AvailableFromStart && !offered)
        {
            // Develop checks the donor at purchase time. A retained system also counts if the player
            // picked another destination before finishing the edit. Undo removes it from this layout.
            var world = game.GameWorld;
            if (world.PlayerSpecies is not MicrobeSpecies { IsBacteria: true } cell ||
                (!cell.Organelles.Any(o => o.Definition == organelle) &&
                    world.Map.CurrentPatch?.GetGeneDonors(cell).ContainsKey(organelle) != true))
            {
                return false;
            }
        }

        var firstTimeUnlocking = unlockedOrganelles.Add(organelle);

        if (firstTimeUnlocking)
        {
            recentlyUnlocked.Add(organelle);

            // A transfer leaves the independent discovery clock of a repeatable system alone.
            if (offered || !organelle.AllowRepeatedExNovoDiscovery)
                Discoveries.Acquired(organelle);
        }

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
        GameProperties game)
    {
        if (organelle.DisabledForGameplay)
            return false;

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

        if (!RequiresUnlock(organelle, game))
            return true;

        // A local donor supplies the system independently of the requirements for a new origin.
        if (worldAndPlayerData.GeneDonorFor(organelle) != null)
            return true;

        // The offer lasts through this editor visit. Moving to a new patch can still change eligibility.
        return (organelle.AvailableFromStart || Discoveries.IsOffered(organelle)) &&
            organelle.MeetsUnlockConditions(worldAndPlayerData);
    }

    public bool RequiresUnlock(OrganelleDefinition organelle, GameProperties game)
    {
        return !organelle.DisabledForGameplay && organelle.RequiresDevelopment && !game.FreeBuild && !UnlockAll &&
            !unlockedOrganelles.Contains(organelle);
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
        Discoveries.Write(writer);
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

        recentlyUnlocked.Clear();
        foreach (var item in reader.ReadObject<HashSet<OrganelleDefinition>>())
        {
            recentlyUnlocked.Add(item);
        }

        UnlockAll = reader.ReadBool();
        if (version >= 3)
            Discoveries.Read(reader);
    }

    internal void InheritStartingEquipment(Species species)
    {
        if (species is not MicrobeSpecies cell)
            return;

        // Offers and acquired equipment belong to the previous clade when switching after extinction.
        unlockedOrganelles.RemoveWhere(definition => definition.RequiresDevelopment);
        recentlyUnlocked.Clear();
        Discoveries.ReservePlayerOffers();

        // A fossil or replacement clade can start with equipment already present.
        foreach (var system in cell.Organelles)
        {
            var definition = system.Definition;
            if (!definition.DisabledForGameplay && !definition.AvailableFromStart)
            {
                unlockedOrganelles.Add(definition);
                Discoveries.Acquired(definition);
            }
        }
    }

    internal bool PlayerKnows(OrganelleDefinition organelle)
    {
        return unlockedOrganelles.Contains(organelle);
    }
}
