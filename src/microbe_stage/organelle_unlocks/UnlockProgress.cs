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
    public const ushort SERIALIZATION_VERSION = 4;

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

    // A developed system remains known even when the player removes its last installed copy.
    private readonly Dictionary<OrganelleDefinition, uint> knownVisualOrigins = new();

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
    public bool UnlockOrganelle(OrganelleDefinition organelle, GameProperties game, bool endosymbiosis = false,
        uint visualOrigin = 0)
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

        if (visualOrigin == 0 && game.GameWorld.PlayerSpecies is MicrobeSpecies player &&
            game.GameWorld.Map.CurrentPatch is { } patch)
        {
            visualOrigin = OrganelleTemplate.FindVisualOrigin(player.Organelles, organelle);
            if (visualOrigin == 0)
                visualOrigin = VisualOriginFor(game.GameWorld, patch, player, organelle);
        }

        var firstTimeUnlocking = unlockedOrganelles.Add(organelle);

        if (firstTimeUnlocking)
        {
            recentlyUnlocked.Add(organelle);
            if (visualOrigin != 0)
                knownVisualOrigins[organelle] = visualOrigin;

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
        knownVisualOrigins.Remove(organelle);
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
        return organelle.AvailableFromStart ? organelle.MeetsUnlockConditions(worldAndPlayerData) :
            Discoveries.IsOffered(organelle) && AutoEvo.OrganelleDiscoverySelection.CanUseOffer(
                worldAndPlayerData, organelle);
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
        writer.Write(knownVisualOrigins.Count);
        foreach (var (definition, origin) in knownVisualOrigins)
        {
            writer.WriteObject(definition);
            writer.Write(origin);
        }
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

        knownVisualOrigins.Clear();
        if (version >= 4)
        {
            int count = reader.ReadInt32();
            for (int i = 0; i < count; ++i)
                knownVisualOrigins.Add(reader.ReadObject<OrganelleDefinition>(), reader.ReadUInt32());
        }
        else
        {
            // Match the shared legacy pattern on templates, including systems currently uninstalled.
            foreach (var definition in unlockedOrganelles)
            {
                if (definition.RequiresDevelopment)
                    knownVisualOrigins[definition] = ConservedVisualTraits.SystemOrigin(0, 0, 0, definition);
            }
        }
    }

    internal void InheritStartingEquipment(Species species)
    {
        if (species is not MicrobeSpecies cell)
            return;

        // Offers and acquired equipment belong to the previous clade when switching after extinction.
        unlockedOrganelles.RemoveWhere(definition => definition.RequiresDevelopment);
        recentlyUnlocked.Clear();
        knownVisualOrigins.Clear();
        Discoveries.ReservePlayerOffers();

        // A fossil or replacement clade can start with equipment already present.
        foreach (var system in cell.Organelles)
        {
            var definition = system.Definition;
            if (!definition.DisabledForGameplay && !definition.AvailableFromStart)
            {
                unlockedOrganelles.Add(definition);
                if (system.VisualOrigin != 0)
                    knownVisualOrigins.TryAdd(definition, system.VisualOrigin);

                Discoveries.Acquired(definition);
            }
        }
    }

    /// <summary>
    ///   Resolve a new editor addition when it is placed. A later patch change must not substitute another donor.
    ///   Only a committed unlock remembers this origin outside the edited layout.
    /// </summary>
    internal uint VisualOriginFor(GameWorld world, Patch patch, MicrobeSpecies cell, OrganelleDefinition definition)
    {
        if (knownVisualOrigins.TryGetValue(definition, out var known))
            return known;

        if (!definition.AvailableFromStart && cell.IsBacteria && !PlayerKnows(definition) &&
            patch.GetGeneDonors(cell).TryGetValue(definition, out var donor))
        {
            return donor.VisualOrigin;
        }

        return ConservedVisualTraits.SystemOrigin(world.WorldSettings.Seed, world.TotalPassedTime, cell.ID,
            definition);
    }

    internal bool PlayerKnows(OrganelleDefinition organelle)
    {
        return unlockedOrganelles.Contains(organelle);
    }
}
