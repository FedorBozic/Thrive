namespace AutoEvo;

using System;
using System.Collections.Generic;
using System.Linq;
using Xoshiro.PRNG64;
using Operation = MutationPlan.Operation;

/// <summary>
///   Distribute pure deletions across species within the ordinary search budget.
///   Only reserve draws whose random choices can be made before evaluating the plan.
/// </summary>
internal sealed class RemovalAllocation(bool bySpecies, long seed, double mp, bool injectorFirst = false)
{
    // Close to the previous final-draw treatment's mean of 8.9 substitutions per world.
    public const int DeletionBudget = 8;

    private readonly Dictionary<uint, List<OrganelleDefinition>> targets = new();

    public List<Slot> Slots { get; } = new();

    internal List<Action> FinishPatches { get; } = new();

    internal Slot? Reserve(MicrobeSpecies parent, int patch, int habitat, int draw, MutationPlan? plan, Random random)
    {
        if (!parent.IsBacteria || parent.PlayerSpecies || mp < Constants.ORGANELLE_REMOVE_COST ||
            plan?.Type is not (Operation.IncreaseExpression or Operation.DecreaseExpression or
                Operation.ImproveEfficiency or Operation.ChangeForaging))
        {
            return null;
        }

        if (!targets.TryGetValue(parent.ID, out var systems))
        {
            systems = ExtraMutationSearch.RemovableSystems(parent);

            // For a given opening inventory, both allocation rules try the same first loss for
            // this species even if they choose different patches or take turns differently.
            systems.Shuffle(new XoShiRo256starstar(WorldSeed.Derive(seed, WorldSeed.Domain.AutoEvoExtraSearch,
                parent.ID)));

            // Lab diagnostic only. Move the injector to the front of the draw order
            // without changing any other targets' relative order or the scheduling RNG.
            if (injectorFirst && systems.Find(o => o.PenetrationSlider != null) is { } injector)
            {
                systems.Remove(injector);
                systems.Add(injector);
            }

            targets.Add(parent.ID, systems);
        }

        if (systems.Count == 0)
            return null;

        // Adjust uses one random starting index. ChangeForaging is deterministic.
        // Spend that exact draw now so later plans, especially acquisitions, are unchanged.
        int? start = plan.Type == Operation.ChangeForaging ? null : random.Next(parent.Organelles.Count);
        var slot = new Slot(parent, patch, habitat, draw, plan, start);
        Slots.Add(slot);
        return slot;
    }

    internal void Complete(List<ExtraMutationSearch.Trial> attempts)
    {
        var random = new XoShiRo256starstar(WorldSeed.Derive(seed, WorldSeed.Domain.AutoEvoExtraSearch));
        var turns = new Dictionary<long, int>();
        var available = Slots.ToList();
        while (attempts.Count < DeletionBudget && available.Count > 0)
        {
            // Rotate through eligible groups. Within one, choose a partner uniformly
            // before choosing a slot. More paid draws do not give that partner more votes.
            var groups = available.GroupBy(s => bySpecies ? (long)s.Parent : s.Patch).ToArray();
            int fewest = groups.Min(g => turns.GetValueOrDefault(g.Key));
            var next = groups.Where(g => turns.GetValueOrDefault(g.Key) == fewest).ToArray();
            var group = next[random.Next(next.Length)];
            turns[group.Key] = fewest + 1;
            var partners = group.GroupBy(s => bySpecies ? (long)s.Patch : s.Parent).ToArray();
            var draws = partners[random.Next(partners.Length)].ToArray();
            var slot = draws[random.Next(draws.Length)];
            var systems = targets[slot.Parent];
            var target = systems[^1];
            systems.RemoveAt(systems.Count - 1);
            slot.Trial = new ExtraMutationSearch.Trial(slot.Species, slot.Patch, slot.Habitat, target, seed)
            {
                Draw = slot.Draw,
                Operation = nameof(Operation.RemoveSystem),
                Displaced = slot.Operation,
                Design = CladeMutations.WithoutSystem(slot.Species, target),
            };
            attempts.Add(slot.Trial);
            available.Remove(slot);
            if (systems.Count == 0)
                available.RemoveAll(s => s.Parent == slot.Parent);
        }

        foreach (var finish in FinishPatches)
            finish();

        FinishPatches.Clear();
        targets.Clear();
    }

    public sealed class Slot(MicrobeSpecies species, int patch, int habitat, int draw, MutationPlan plan, int? start)
    {
        public uint Parent => species.ID;
        public int Patch => patch;
        public int Habitat => habitat;
        public int Draw => draw;
        public string Operation => plan.Type.ToString();

        internal MicrobeSpecies Species => species;
        internal MutationPlan Plan => plan;
        internal int? SliderStart => start;
        internal ExtraMutationSearch.Trial? Trial { get; set; }
    }
}
