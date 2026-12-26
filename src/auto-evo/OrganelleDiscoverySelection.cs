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
    private readonly List<(MicrobeSpecies Cell, List<Sample> Samples)> residents = new();
    private readonly List<Candidate> candidates = new();
    private readonly CladeRules? rules;

    public OrganelleDiscoverySelection(GameWorld world, AutoEvoGlobalCache global,
        WorldAndPlayerDataSource? editorPreview = null)
    {
        this.world = world;
        this.global = global;
        rules = global.UseMichePopulation ? null : CladeRules.For(world);
        var habitats = new Dictionary<MicrobeSpecies, List<Sample>>();
        var views = new Dictionary<Patch, Sample[]>();
        foreach (var patch in world.Map.Patches.Values.OrderBy(p => p.ID))
        {
            foreach (var (species, density) in patch.SpeciesInPatch)
            {
                if (density <= 0 || species is not MicrobeSpecies { IsBacteria: true } cell || cell.Obsolete)
                    continue;

                // The player can act only in the patch they enter the editor from.
                if (cell.PlayerSpecies && (patch != world.Map.CurrentPatch || cell != world.PlayerSpecies))
                    continue;

                if (!habitats.TryGetValue(cell, out var samples))
                    habitats[cell] = samples = new List<Sample>();

                // Preview a destination without moving the player or making another discovery draw.
                var target = cell.PlayerSpecies && editorPreview != null ? editorPreview.CurrentPatch : patch;
                if (!views.TryGetValue(target, out var local))
                    views[target] = local = Partition(world, target, rules);

                samples.AddRange(Occupied(local, cell));
            }
        }

        foreach (var (cell, samples) in habitats.OrderBy(pair => pair.Key.ID))
            residents.Add((cell, samples));
    }

    public enum Eligibility
    {
        None,
        WildOnly,
        Player,
    }

    internal int Count => candidates.Count;

    // An offer earned in a microbiome must remain usable in the editor while that sample
    // is still occupied. Show one complete qualifying sample in the checklist, or the
    // first occupied sample if none qualifies. Never combine requirements across samples.
    public static bool CanUseOffer(WorldAndPlayerDataSource source, OrganelleDefinition definition,
        LocalizedStringBuilder? checklist = null)
    {
        if (definition.UnlockConditions == null)
            return true;

        var world = source.World;
        if (world.PlayerSpecies is not MicrobeSpecies cell || definition.DisabledForGameplay)
            return ConditionSet.EvaluateAlternatives(definition.UnlockConditions, source, checklist);

        var rules = world.AutoEvoGlobalCache.UseMichePopulation ? null : CladeRules.For(world);
        Sample? first = null;
        foreach (var sample in Occupied(Partition(world, source.CurrentPatch, rules), cell))
        {
            first ??= sample;
            if (!sample.MeetsRequirements(definition))
                continue;

            if (checklist != null)
                ConditionSet.EvaluateAlternatives(definition.UnlockConditions, sample, checklist);

            return true;
        }

        if (checklist != null && first != null)
            ConditionSet.EvaluateAlternatives(definition.UnlockConditions, first, checklist);

        return false;
    }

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
        if ((world.WorldSettings.LAWK && !definition.LAWK) ||
            (global.DisableThermosynthesis && definition.InternalName == "thermosynthase"))
        {
            return false;
        }

        foreach (var (cell, samples) in residents)
        {
            if (definition.IsIncompatibleWithMembrane(cell.MembraneType))
            {
                continue;
            }

            if (cell.PlayerSpecies)
            {
                if (aiOnly || world.UnlockProgress.UnlockAll || world.UnlockProgress.PlayerKnows(definition))
                {
                    continue;
                }
            }
            else if (!definition.AutoEvoCanPlace && !definition.AutoEvoCanDevelop)
            {
                continue;
            }

            var eligible = samples.FindAll(s => s.MeetsRequirements(definition));
            if (eligible.Count == 0)
                continue;

            var addition = CommonMutationFunctions.PrepareBacterialSystem(cell, definition);
            if (addition != null)
                candidates.Add(new Candidate(cell, eligible, addition));
        }

        return candidates.Count > 0;
    }

    public (MicrobeSpecies Cell, OrganelleTemplate Addition) Choose(OrganelleDefinition definition, Random random)
    {
        if (candidates.Count == 1)
            return (candidates[0].Cell, candidates[0].Addition);

        // Compare equal minority cohorts against the same residents. These trials never withdraw resources.
        var support = CreateTrial();
        double total = 0;
        foreach (var candidate in candidates)
        {
            var baseline = candidate.Cell.Clone(true);
            baseline.OnAttemptedInAutoEvo(true, false);
            var variant = candidate.Cell.Clone(true);
            variant.Organelles.Add(candidate.Addition.Clone());
            variant.OnAttemptedInAutoEvo(true, false);

            // Measure relative benefit in each eligible sample before averaging. A patch
            // with more microbiomes still contributes only one weight to the world draw.
            candidate.Weight = candidate.Samples.GroupBy(s => s.Patch).Average(patch =>
            {
                double weight = 0;
                double area = 0;
                foreach (var sample in patch)
                {
                    double before = support(candidate.Cell, baseline, sample);
                    double after = support(candidate.Cell, variant, sample);
                    weight += sample.Area * Weight(before, after);
                    area += sample.Area;
                }

                return weight / area;
            });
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

    private static Sample[] Partition(GameWorld world, Patch patch, CladeRules? rules)
    {
        if (rules == null)
            return [new Sample(patch, patch, 0, null, 1)];

        return HabitatResources.Partition(world, patch).Select((h, index) =>
            new Sample(patch, h.UsesPatchConditions(patch) ? patch : h.CreateView(patch), index, h.Name, h.Area))
            .ToArray();
    }

    private static IEnumerable<Sample> Occupied(Sample[] samples, MicrobeSpecies cell)
    {
        // Uniform density for new arrivals and saves without local history, as in PrepareHabitats.
        var previous = samples[0].Patch.CurrentSnapshot.HabitatDensities;
        bool known = HasHistory(cell.ID);
        foreach (var sample in samples)
        {
            if (known && previous.GetValueOrDefault((cell.ID, sample.Name)) <= 0)
                continue;

            bool competitor = false;
            foreach (var (other, density) in sample.Patch.SpeciesInPatch)
            {
                if (density > 0 && other.ID != cell.ID && other is MicrobeSpecies { Obsolete: false } &&
                    (previous.GetValueOrDefault((other.ID, sample.Name)) > 0 || !HasHistory(other.ID)))
                {
                    competitor = true;
                    break;
                }
            }

            yield return sample with
            {
                SharesHabitat = competitor,
                AmmoniaLimited = sample.Patch.CurrentSnapshot.AmmoniaLimited.Contains((cell.ID, sample.Name)),
            };
        }

        bool HasHistory(uint id)
        {
            return samples.Length > 1 && samples.Any(s => previous.GetValueOrDefault((id, s.Name)) > 0);
        }
    }

    private Func<MicrobeSpecies, MicrobeSpecies, Sample, double> CreateTrial()
    {
        // Earlier awards in this turn have already changed the winners. Never carry a budget
        // or a cached process speed from one discovery draw into the next one.
        if (rules != null)
        {
            var trials = new CladeTrials(world, global, rules, false);
            return (parent, design, sample) => trials.DiscoverySupport(parent, design, sample.Patch, sample.Index);
        }

        // Preserve the experimental control and mixed-stage worlds.
        var cache = new SimulationCache(world.WorldSettings);
        var competition = new ResourceCompetition();
        var trees = new Dictionary<Patch, Miche>();
        bool strict = world.WorldSettings.AutoEvoConfiguration.StrictNicheCompetition;
        return (parent, design, sample) =>
        {
            var patch = sample.Patch;
            if (!trees.TryGetValue(patch, out var tree))
            {
                tree = new GenerateMiche(patch, cache, global).GenerateMicheTree(global);
                trees.Add(patch, tree);
            }

            return competition.TrialCapacity(parent, design, patch, tree, cache, strict);
        };
    }

    internal sealed record Sample(Patch Patch, Patch View, int Index, string? Name, double Area)
        : IUnlockStateDataSource
    {
        public bool SharesHabitat { get; init; }
        public bool AmmoniaLimited { get; init; }

        public bool MeetsRequirements(OrganelleDefinition definition)
        {
            return definition.UnlockConditions == null ||
                ConditionSet.EvaluateAlternatives(definition.UnlockConditions, this);
        }
    }

    private sealed record Candidate(MicrobeSpecies Cell, List<Sample> Samples, OrganelleTemplate Addition)
    {
        public double Weight { get; set; }
    }
}
