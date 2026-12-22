namespace AutoEvo;

using System;
using System.Collections.Generic;
using System.Linq;
using UnlockConstraints;

/// <summary>
///   Searches the settled census for a world turn or editor preview. A clade gets one entry regardless of its range.
///   Fitness comparisons are only needed on a successful draw with more than one eligible clade.
/// </summary>
internal sealed class OrganelleDiscoverySelection
{
    private readonly GameWorld world;
    private readonly AutoEvoGlobalCache global;
    private readonly List<(MicrobeSpecies Cell, List<Patch> Patches)> residents = new();
    private readonly List<Candidate> candidates = new();
    private readonly WorldAndPlayerDataSource? playerData;

    public OrganelleDiscoverySelection(GameWorld world, AutoEvoGlobalCache global,
        WorldAndPlayerDataSource? editorPreview = null)
    {
        this.world = world;
        this.global = global;
        var habitats = new Dictionary<MicrobeSpecies, List<Patch>>();
        foreach (var patch in world.Map.Patches.Values.OrderBy(p => p.ID))
        {
            foreach (var (species, density) in patch.SpeciesInPatch)
            {
                if (density <= 0 || species is not MicrobeSpecies { IsBacteria: true } cell || cell.Obsolete)
                    continue;

                // The player can act only in the patch they enter the editor from.
                if (cell.PlayerSpecies && (patch != world.Map.CurrentPatch || cell != world.PlayerSpecies))
                    continue;

                if (!habitats.TryGetValue(cell, out var patches))
                    habitats[cell] = patches = new List<Patch>();

                patches.Add(patch);
            }
        }

        foreach (var (cell, patches) in habitats.OrderBy(pair => pair.Key.ID))
        {
            residents.Add((cell, patches));

            // Preview the destination without moving the player or making another discovery draw.
            if (cell.PlayerSpecies)
                playerData = editorPreview ?? WorldAndPlayerDataSource.ForMicrobe(world, patches[0], cell, new());
        }
    }

    public enum Eligibility
    {
        None,
        WildOnly,
        Player,
    }

    internal int Count => candidates.Count;

    public Eligibility PreviewEligibility(OrganelleDefinition definition)
    {
        if (!world.WorldSettings.Difficulty.OrganelleUnlocksEnabled ||
            definition.ExNovoDiscoveryChancePerMillionYears == 0 || !FindEligibleClades(definition, false))
        {
            return Eligibility.None;
        }

        return candidates.Any(c => c.Cell.PlayerSpecies) ? Eligibility.Player : Eligibility.WildOnly;
    }

    public bool HasCarrier(OrganelleDefinition definition)
    {
        foreach (var (cell, _) in residents)
        {
            if (CommonMutationFunctions.FindSystem(cell, definition) >= 0)
                return true;
        }

        return false;
    }

    public bool FindEligibleClades(OrganelleDefinition definition, bool aiOnly)
    {
        candidates.Clear();
        foreach (var (cell, patches) in residents)
        {
            if (CommonMutationFunctions.FindSystem(cell, definition) >= 0 ||
                definition.IsIncompatibleWithMembrane(cell.MembraneType))
            {
                continue;
            }

            if (cell.PlayerSpecies)
            {
                if (aiOnly || world.UnlockProgress.UnlockAll || world.UnlockProgress.PlayerKnows(definition) ||
                    playerData == null || !definition.MeetsUnlockConditions(playerData))
                {
                    continue;
                }
            }
            else if ((!definition.AutoEvoCanPlace && !definition.AutoEvoCanDevelop) ||
                (global.DisableThermosynthesis && definition.InternalName == "thermosynthase") ||
                !patches.Any(p => definition.MeetsPatchRequirements(p.Biome)))
            {
                continue;
            }

            var addition = new OrganelleTemplate(definition, default, 0);
            if (BacterialSystemLayout.FindSpace(cell.Organelles, addition))
                candidates.Add(new Candidate(cell, patches, addition));
        }

        return candidates.Count > 0;
    }

    public (MicrobeSpecies Cell, OrganelleTemplate Addition) Choose(OrganelleDefinition definition, Random random)
    {
        if (candidates.Count == 1)
            return (candidates[0].Cell, candidates[0].Addition);

        // Compare equal minority cohorts against the same residents. These trials never withdraw resources.
        var cache = new SimulationCache(world.WorldSettings);
        var competition = new ResourceCompetition();
        var trees = new Dictionary<Patch, Miche>();
        bool strict = world.WorldSettings.AutoEvoConfiguration.StrictNicheCompetition;
        double total = 0;
        foreach (var candidate in candidates)
        {
            var baseline = candidate.Cell.Clone(true);
            baseline.OnAttemptedInAutoEvo(true, false);
            var variant = candidate.Cell.Clone(true);
            variant.Organelles.Add(candidate.Addition.Clone());
            variant.OnAttemptedInAutoEvo(true, false);

            double weight = 0;
            int count = 0;
            foreach (var patch in candidate.Patches)
            {
                if (!candidate.Cell.PlayerSpecies && !definition.MeetsPatchRequirements(patch.Biome))
                    continue;

                if (!trees.TryGetValue(patch, out var tree))
                {
                    tree = new GenerateMiche(patch, cache, global).GenerateMicheTree(global);
                    trees.Add(patch, tree);
                }

                double before = competition.TrialCapacity(candidate.Cell, baseline, patch, tree, cache, strict);
                double after = competition.TrialCapacity(candidate.Cell, variant, patch, tree, cache, strict);
                weight += Weight(before, after);
                ++count;
            }

            candidate.Weight = weight / count;
            total += candidate.Weight;
        }

        double draw = random.NextDouble() * total;
        foreach (var candidate in candidates)
        {
            draw -= candidate.Weight;
            if (draw < 0)
                return (candidate.Cell, candidate.Addition);
        }

        return (candidates[^1].Cell, candidates[^1].Addition);
    }

    internal static double Weight(double before, double after)
    {
        // Bound the influence of near-zero support and retain a positive chance even for a costly innovation.
        double sum = before + after;
        return sum > 0 && double.IsFinite(sum) ? 1 + 0.9 * (after - before) / sum : 1;
    }

    private sealed record Candidate(MicrobeSpecies Cell, List<Patch> Patches, OrganelleTemplate Addition)
    {
        public double Weight { get; set; }
    }
}
