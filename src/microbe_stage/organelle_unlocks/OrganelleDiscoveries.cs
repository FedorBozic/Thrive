using System;
using System.Collections.Generic;
using System.Linq;
using AutoEvo;
using SharedBase.Archive;
using UnlockConstraints;
using Xoshiro.PRNG64;

/// <summary>
///   One discovery clock per system in this world. Only completed turns advance it.
///   An offer is consumed by committing the editor, or reserved for a wild clade next turn.
/// </summary>
public sealed class OrganelleDiscoveries
{
    private readonly Dictionary<OrganelleDefinition, Discovery> discoveries = new();

    private double lastTurnTime;

    public enum Status
    {
        Undiscovered,
        OfferedToPlayer,
        ReservedForAI,
        Acquired,
    }

    internal IEnumerable<OrganelleDefinition> TrackedSystems => discoveries.Keys;

    public Status GetStatus(OrganelleDefinition definition)
    {
        return discoveries.GetValueOrDefault(definition).Phase;
    }

    public bool IsOffered(OrganelleDefinition definition)
    {
        return GetStatus(definition) == Status.OfferedToPlayer;
    }

    public double GetChance(OrganelleDefinition definition)
    {
        return Chance(definition, discoveries.GetValueOrDefault(definition).EligibleMillionYears);
    }

    public void AppendRequirements(LocalizedStringBuilder builder, OrganelleDefinition definition,
        WorldAndPlayerDataSource source)
    {
        var donor = source.GeneDonorFor(definition);
        if (donor == null && GetStatus(definition) != Status.Acquired)
        {
            definition.GenerateUnlockRequirementsText(builder, source);
            if (definition.AvailableFromStart)
                return;

            if (definition.UnlockConditions != null)
                builder.Append("\n\n");
        }

        string icon = donor != null || IsOffered(definition) ? "CheckB" : "CheckA";
        builder.Append($"[img center width=16 height=16]res://assets/textures/gui/bevel/{icon}.svg[/img] ");
        if (donor != null)
        {
            builder.Append(new LocalizedString("HORIZONTAL_GENE_TRANSFER_FROM", donor.GetDisplayName()));
            return;
        }

        switch (GetStatus(definition))
        {
            case Status.OfferedToPlayer:
                builder.Append(new LocalizedString("DISCOVERY_THIS_TURN"));
                break;
            case Status.ReservedForAI:
                builder.Append(new LocalizedString("DISCOVERY_RESERVED"));
                break;
            case Status.Acquired:
                builder.Append(new LocalizedString("DISCOVERY_OTHER_CLADE"));
                break;
            default:
            {
                var chance = new LocalizedString("PERCENTAGE_VALUE", Math.Round(GetChance(definition) * 100, 3));
                var rate = new LocalizedString("PERCENTAGE_VALUE",
                    Math.Round(definition.ExNovoDiscoveryChancePerMillionYears * 100, 3));
                builder.Append(new LocalizedString("DISCOVERY_CHANCE", chance, rate));
                break;
            }
        }
    }

    internal void Acquired(OrganelleDefinition definition)
    {
        if (definition.AllowRepeatedExNovoDiscovery)
        {
            discoveries.Remove(definition);
        }
        else
        {
            discoveries[definition] = new Discovery(Status.Acquired, 0);
        }
    }

    internal void ReservePlayerOffers()
    {
        foreach (var (definition, discovery) in discoveries)
        {
            if (discovery.Phase == Status.OfferedToPlayer)
                discoveries[definition] = new Discovery(Status.ReservedForAI, 0);
        }
    }

    internal void RecordFounders(PatchMap map)
    {
        // A seeded clade can go extinct or lose a system during the very first competition.
        foreach (var patch in map.Patches.Values)
        {
            foreach (var (species, density) in patch.SpeciesInPatch)
            {
                if (density <= 0 || species is not MicrobeSpecies cell)
                    continue;

                foreach (var system in cell.Organelles)
                {
                    var definition = system.Definition;
                    if (!definition.AvailableFromStart && !definition.AllowRepeatedExNovoDiscovery)
                        Acquired(definition);
                }
            }
        }
    }

    internal void Advance(GameWorld world, AutoEvoGlobalCache global, RunResults? results)
    {
        double elapsed = (world.TotalPassedTime - lastTurnTime) / 1_000_000;
        if (elapsed <= 0)
            return;

        lastTurnTime = world.TotalPassedTime;
        if (world.PlayerSpecies is not MicrobeSpecies || !world.WorldSettings.Difficulty.OrganelleUnlocksEnabled)
            return;

        ReservePlayerOffers();

        // Isolate the draw from parallel mutation searches, predictions, reloads and UI refreshes.
        var random = new XoShiRo256starstar(WorldSeed.Derive(world.WorldSettings.Seed,
            WorldSeed.Domain.OrganelleDiscovery, BitConverter.DoubleToInt64Bits(lastTurnTime)));
        var selection = new OrganelleDiscoverySelection(world, global);

        foreach (var definition in SimulationParameters.Instance.GetAllOrganelles()
                     .OrderBy(o => o.InternalName, StringComparer.Ordinal))
        {
            if (definition.AvailableFromStart || definition.DisabledForGameplay || definition.Unimplemented ||
                (world.WorldSettings.LAWK && !definition.LAWK))
            {
                continue;
            }

            var discovery = discoveries.GetValueOrDefault(definition);
            if (discovery.Phase == Status.Acquired || (discovery.Phase == Status.Undiscovered &&
                    definition.ExNovoDiscoveryChancePerMillionYears == 0))
            {
                continue;
            }

            // A clade introduced after world creation can also bring equipment with it.
            if (!definition.AllowRepeatedExNovoDiscovery && selection.HasCarrier(definition))
            {
                Acquired(definition);
                continue;
            }

            bool reserved = discovery.Phase == Status.ReservedForAI;
            if (!selection.FindEligibleClades(definition, reserved))
                continue;

            if (!reserved)
            {
                double years = discovery.EligibleMillionYears + elapsed;
                discoveries[definition] = new Discovery(Status.Undiscovered, years);
                if (random.NextDouble() >= Chance(definition, years))
                    continue;
            }

            var winner = selection.Choose(definition, random);
            results?.Accounting?.DiscoveryAwards.Add(new
            {
                System = definition.InternalName,
                winner.Cell.ID,
                Eligible = selection.Count,
                Reserved = reserved,
                Offer = winner.Cell.PlayerSpecies,
            });

            var name = new LocalizedString(definition.UntranslatedName);
            if (winner.Cell.PlayerSpecies)
            {
                discoveries[definition] = new Discovery(Status.OfferedToPlayer, 0);
                world.LogEvent(new LocalizedString("DISCOVERY_PLAYER_OFFER", name), true, true);
                continue;
            }

            // The choice is final. A second niche contest here could silently discard a guaranteed award.
            winner.Addition.VisualOrigin = ConservedVisualTraits.SystemOrigin(world.WorldSettings.Seed,
                lastTurnTime, winner.Cell.ID, definition);
            winner.Cell.Organelles.Add(winner.Addition);
            winner.Cell.OnEdited();
            results?.RecordDiscovery(winner.Cell);
            Acquired(definition);
            world.LogEvent(new LocalizedString("DISCOVERY_WILD_ACQUIRED", winner.Cell.GetDisplayName(), name),
                false, true);
        }
    }

    internal void Write(ISArchiveWriter writer)
    {
        writer.Write(lastTurnTime);
        writer.Write(discoveries.Count);
        foreach (var (definition, discovery) in discoveries)
        {
            writer.WriteObject(definition);
            writer.Write((int)discovery.Phase);
            writer.Write(discovery.EligibleMillionYears);
        }
    }

    internal void Read(ISArchiveReader reader)
    {
        lastTurnTime = reader.ReadDouble();
        discoveries.Clear();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; ++i)
        {
            var definition = reader.ReadObject<OrganelleDefinition>();
            discoveries.Add(definition, new Discovery((Status)reader.ReadInt32(), reader.ReadDouble()));
        }
    }

    private static double Chance(OrganelleDefinition definition, double eligibleMillionYears)
    {
        return Math.Min(1, definition.ExNovoDiscoveryChancePerMillionYears * eligibleMillionYears);
    }

    private readonly record struct Discovery(Status Phase, double EligibleMillionYears);
}
