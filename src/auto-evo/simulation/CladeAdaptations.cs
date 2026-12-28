namespace AutoEvo;

using System.Collections.Generic;
using System.Linq;

/// <summary>
///   Compare proposals on a single opening census. In the split retry treatment, hold positive
///   niche candidates in reserve until the simultaneous water and founder checks have settled.
/// </summary>
internal sealed class CladeAdaptations(bool retry, bool observe)
{
    private readonly List<Trial> trials = new();
    private readonly HashSet<Species> attempted = new(ReferenceEqualityComparer.Instance);

    public Dictionary<Species, Choice> Winners { get; } = new(ReferenceEqualityComparer.Instance);

    public void Consider(RunResults.PossibleSpecies proposal, Patch patch, double gain, bool newNiche,
        CladePopulation.AdaptationBarrier? barrier = null)
    {
        var parent = (MicrobeSpecies)proposal.ParentSpecies;
        var design = (MicrobeSpecies)proposal.Species;
        var choice = new Choice(design, patch, gain);
        if (!newNiche && gain > Winners.GetValueOrDefault(parent).Gain)
            Winners[parent] = choice;

        if (!observe && !(retry && newNiche && gain > 0))
            return;

        // Record system losses even when a viability or divergence check vetoed the proposal.
        // Keep gains as a separate control for changes in establishment at a fixed acquisition rate.
        var lost = parent.Organelles.Select(o => o.Definition).Where(d =>
            CommonMutationFunctions.FindSystem(design, d) < 0).Select(d => d.InternalName).Distinct().ToArray();
        bool acquired = design.Organelles.Any(o => o.Definition.PenetrationSlider != null) &&
            !parent.Organelles.Any(o => o.Definition.PenetrationSlider != null);
        if (newNiche || lost.Length > 0 || acquired)
            trials.Add(new Trial(proposal, choice, newNiche, lost, acquired, barrier));
    }

    public void ObserveFounder(CladeCommunity community)
    {
        if (observe && community.Founder is { } founder)
            attempted.Add(founder.Species);
    }

    public bool Retry(IEnumerable<CladeCommunity> communities)
    {
        if (!retry)
            return false;

        var founders = communities.Where(c => c.Founder.HasValue).Select(c => c.Founder!.Value)
            .ToLookup(p => p.ParentSpecies);
        bool changed = false;
        foreach (var trial in trials)
        {
            var parent = trial.Proposal.ParentSpecies;
            var choice = trial.Choice;
            if (!trial.NewNiche || !(choice.Gain > Winners.GetValueOrDefault(parent).Gain))
                continue;

            // Never turn an established daughter (or another copy of its structure) into
            // its own parent. A better ordinary adaptation also keeps priority on a tie.
            if (founders[parent].Any(f => f.Species is MicrobeSpecies daughter &&
                    CladeRules.Divergence(daughter, choice.Design) == 0))
            {
                continue;
            }

            Winners[parent] = choice;
            changed = true;
        }

        return changed;
    }

    public void Publish(RunResults results, IEnumerable<CladeCommunity> communities)
    {
        foreach (var (parent, winner) in Winners)
        {
            results.Accounting?.Rebind(winner.Design, parent);
            results.AddMutationResultForSpecies(parent, winner.Design, new(winner.Patch, 0));
        }

        if (results.Accounting == null)
            return;

        // IDs are assigned after settlement. Capture which objects won now and read IDs at export.
        var founders = communities.Where(c => c.Founder.HasValue).Select(c => c.Founder!.Value.Species)
            .ToHashSet(ReferenceEqualityComparer.Instance);
        if (results.Accounting.ExtraSearch is { } extra)
        {
            foreach (var attempt in extra.Attempts)
            {
                if (attempt.Design == null)
                    continue;

                attempt.Replaced = Winners.Values.Any(w => w.Design == attempt.Design);
                attempt.Founder = founders.Contains(attempt.Design);
            }
        }

        results.Accounting.AdaptationTrials = trials.Select(t => new
        {
            Parent = t.Proposal.ParentSpecies.ID,
            Patch = t.Proposal.InitialPopulationInPatches.Key.ID,
            t.Proposal.GuaranteedRemoval,
            t.Lost,
            t.Acquired,
            t.NewNiche,
            Barrier = t.Barrier?.ToString(),
            PositiveGain = t.NewNiche && !retry ? (bool?)null : t.Choice.Gain > 0,
            Attempted = attempted.Contains(t.Choice.Design),
            Daughter = founders.Contains(t.Choice.Design) ? t.Choice.Design.ID : (uint?)null,
            Replaced = Winners.GetValueOrDefault(t.Proposal.ParentSpecies).Design == t.Choice.Design,
        });
    }

    internal readonly record struct Choice(MicrobeSpecies Design, Patch Patch, double Gain);

    private readonly record struct Trial(RunResults.PossibleSpecies Proposal, Choice Choice, bool NewNiche,
        string[] Lost, bool Acquired, CladePopulation.AdaptationBarrier? Barrier);
}
