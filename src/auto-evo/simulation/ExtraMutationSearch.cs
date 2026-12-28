namespace AutoEvo;

using System.Collections.Generic;
using System.Linq;
using Xoshiro.PRNG64;
using Operation = MutationPlan.Operation;

/// <summary>
///   Coordinate system removal across the opening world. By default, divide existing
///   paid draws among species. The other policies are laboratory comparisons.
/// </summary>
internal sealed class ExtraMutationSearch
{
    public const Treatment Default = Treatment.PerSpecies;

    public ExtraMutationSearch(Treatment treatment, int budget, long seed, double mp, CladeCommunity[] sites)
    {
        Mode = treatment.ToString();
        if (treatment is Treatment.PerPatch or Treatment.PerSpecies or Treatment.InjectorFirst)
        {
            WithinBudget = true;
            Budget = RemovalAllocation.DeletionBudget;
            Allocation = new RemovalAllocation(treatment != Treatment.PerPatch, seed, mp,
                treatment == Treatment.InjectorFirst);
            return;
        }

        WithinBudget = treatment == Treatment.WithinBudget;
        if (WithinBudget)
        {
            Budget = sites.Count(site => site.Cells.Count > 0);
            return;
        }

        Budget = budget;
        if (mp < Constants.ORGANELLE_REMOVE_COST)
            return;

        var ranges = new Dictionary<MicrobeSpecies, List<(CladeCommunity Site, int Index)>>();
        foreach (var site in sites)
        {
            for (int i = 0; i < site.Cells.Count; ++i)
            {
                if (site.Cells[i].Design is not MicrobeSpecies { PlayerSpecies: false, IsBacteria: true } parent ||
                    !site.Habitats.Any(h => h.Site.Cells[i].Opening > 0))
                {
                    continue;
                }

                if (!ranges.TryGetValue(parent, out var patches))
                    ranges.Add(parent, patches = new());

                patches.Add((site, i));
            }
        }

        var random = new XoShiRo256starstar(WorldSeed.Derive(seed, WorldSeed.Domain.AutoEvoExtraSearch));
        var systems = ranges.Keys.ToDictionary(p => p, RemovableSystems);
        var parents = ranges.Keys.Where(p => systems[p].Count > 0).OrderBy(p => p.ID).ToList();

        // Take turns across clades, independent of range size. Never repeat a parent/system
        // pair. Report unused slots if the world has fewer legal opportunities than the cap.
        while (parents.Count > 0 && Attempts.Count < budget)
        {
            parents.Shuffle(random);
            foreach (var parent in parents)
            {
                var choices = systems[parent];
                int target = random.Next(choices.Count);
                var range = ranges[parent];
                var (site, index) = range[random.Next(range.Count)];
                var habitats = Enumerable.Range(0, site.Habitats.Count)
                    .Where(i => site.Habitats[i].Site.Cells[index].Opening > 0).ToArray();
                int habitat = habitats[random.Next(habitats.Length)];
                long draw = WorldSeed.Derive(seed, WorldSeed.Domain.AutoEvoExtraSearch, Attempts.Count);
                Attempts.Add(new Trial(parent, site.Patch.ID, habitat, choices[target], draw));
                choices.RemoveAt(target);
                if (Attempts.Count == budget)
                    break;
            }

            parents.RemoveAll(p => systems[p].Count == 0);
        }
    }

    public enum Treatment
    {
        None,
        Expanded,
        Removal,
        WithinBudget,
        PerPatch,
        PerSpecies,
        InjectorFirst,
    }

    public string Mode { get; }
    public int Budget { get; }
    public List<Trial> Attempts { get; } = new();
    public RemovalAllocation? Allocation { get; }

    internal bool WithinBudget { get; }

    internal static List<OrganelleDefinition> RemovableSystems(MicrobeSpecies parent)
    {
        // A single deletion must eliminate an entire capability, not just one copy.
        return parent.Organelles.Where(o => o.Definition.InternalName != "nucleus" &&
                BacterialSystemLayout.CanRemove(parent.Organelles, o))
            .GroupBy(o => o.Definition).Where(g => g.Count() == 1).Select(g => g.Key).ToList();
    }

    // Leave repairs, acquisitions (including pili and transfers), sequences and injector
    // tuning alone. A protected draw or exhausted inventory forfeits this opportunity.
    internal Trial? Redirect(MicrobeSpecies parent, int patch, int habitat, MutationPlan? plan, long seed, double mp)
    {
        if (!WithinBudget || Allocation != null || parent.PlayerSpecies || !parent.IsBacteria ||
            mp < Constants.ORGANELLE_REMOVE_COST ||
            plan == null || plan.Type is Operation.AcquireSystem or Operation.HorizontalTransfer or
                Operation.Sequence or Operation.RepairATPDeficit or Operation.AdjustPili or Operation.AdjustInjector)
        {
            return null;
        }

        var choices = RemovableSystems(parent);
        choices.RemoveAll(o => Attempts.Any(a => a.Parent == parent.ID && a.Target == o));
        if (choices.Count == 0)
            return null;

        long draw = WorldSeed.Derive(seed, WorldSeed.Domain.AutoEvoExtraSearch, patch);
        var random = new XoShiRo256starstar(draw);
        var target = choices[random.Next(choices.Count)];
        var trial = new Trial(parent, patch, habitat, target, draw)
        {
            Operation = nameof(Operation.RemoveSystem),
            Displaced = plan.Type.ToString(),
            Design = CladeMutations.WithoutSystem(parent, target),
        };
        Attempts.Add(trial);
        return trial;
    }

    public sealed class Trial(MicrobeSpecies parent, int patch, int habitat, OrganelleDefinition target, long seed)
    {
        public uint Parent => parent.ID;
        public int Patch => patch;
        public int Habitat => habitat;
        public string Opportunity => target.InternalName;
        public string? Operation { get; set; }
        public string? Displaced { get; init; }
        public int? Draw { get; init; }
        public bool ExcludedInjector { get; set; }
        public bool Generated => Design != null;
        public bool Viable { get; set; }
        public bool Shortlisted { get; set; }
        public bool Replaced { get; set; }
        public uint? Daughter => Founder ? Design!.ID : null;

        internal OrganelleDefinition Target => target;
        internal long Seed => seed;
        internal MicrobeSpecies? Design { get; set; }
        internal bool Founder { get; set; }
    }
}
