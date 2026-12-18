namespace AutoEvo;

using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
///   Optional, transient laboratory observations. References resolve to final IDs after species registration.
/// </summary>
internal sealed class PopulationAccounting
{
    private readonly Dictionary<Species, Species> successors = new(ReferenceEqualityComparer.Instance);

    public List<Source> Sources { get; } = new();
    public List<Outcome> Results { get; } = new();

    public List<object> Transfers { get; } = new();
    public List<object> Rejections { get; } = new();
    public List<object> Adjustments { get; } = new();

    public IEnumerable<object> Outcomes => Results.Select(r => new
    {
        successors.GetValueOrDefault(r.Species, r.Species).ID,
        r.Patch,
        Founder = r.Parent.HasValue,
        r.Parent,
        r.Previous,
        r.Opening,
        r.Eligible,
        r.HoldsNiche,
        r.Capacity,
        r.Killed,
        Births = Math.Max(0, r.Population - r.Opening + r.Killed),
        Deaths = Math.Max(r.Killed, r.Opening - r.Population),
        r.Energy,
        r.Cost,
        r.Population,
    });

    public IEnumerable<object> Budgets => Sources.Select(s => new
    {
        s.Patch,
        s.Leaf,
        s.Pressure,
        s.Available,
        Compound = s.Supply.Compound.ToString(),
        s.Supply.IsPrey,
        Hunt = s.Supply.Prey is { } prey ? new
        {
            Prey = successors.GetValueOrDefault(prey, prey).ID,
            s.PreyFounder,
            s.Supply.Exposed,
            Biomass = s.Supply.PreyBiomass,
            s.Supply.EnergyPerKill,
            s.Demand,
            s.Killed,
        }
        : null,
        s.Supply.Chunk,
        s.Supply.Stock,
        s.Supply.MaxWithdrawal,
        s.Allocated,
        Unused = Math.Max(0, s.Available - s.Allocated),
        Awards = s.Awards.Select(a => new
        {
            successors.GetValueOrDefault(a.Recipient, a.Recipient).ID,
            a.Founder,
            a.Energy,
            a.Performance,
            a.Limit,
        }),
    });

    public void Rebind(Species candidate, Species parent)
    {
        successors[candidate] = parent;
    }

    internal readonly record struct Outcome(Species Species, int Patch, uint? Parent, float Energy, float Cost,
        long Previous, long Opening, bool Eligible, long Capacity, long Population, bool HoldsNiche, long Killed);

    internal sealed class Source(int patch, int leaf, string pressure, ResourceSupply supply)
    {
        public readonly List<(Species Recipient, bool Founder, float Energy, double Performance, double Limit)>
            Awards = new();

        public bool PreyFounder { get; set; }
        public long Killed { get; set; }
        public double Demand { get; set; }
        public int Patch => patch;
        public int Leaf => leaf;
        public string Pressure => pressure;
        public ResourceSupply Supply => supply;
        public double Available => supply.Available;
        public double Allocated => Awards.Sum(a => (double)a.Energy);
    }
}
