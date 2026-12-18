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
        Births = Math.Max(0, r.Population - r.Opening),
        Deaths = Math.Max(0, r.Opening - r.Population),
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
        s.Allocated,
        Unused = Math.Max(0, s.Available - s.Allocated),
        Awards = s.Awards.Select(a => new
        {
            successors.GetValueOrDefault(a.Recipient, a.Recipient).ID,
            a.Founder,
            a.Energy,
            a.Performance,
        }),
    });

    public void Rebind(Species candidate, Species parent)
    {
        successors[candidate] = parent;
    }

    internal readonly record struct Outcome(Species Species, int Patch, uint? Parent, float Energy, float Cost,
        long Previous, long Opening, bool Eligible, long Capacity, long Population, bool HoldsNiche);

    internal sealed class Source(int patch, int leaf, string pressure, double available)
    {
        public readonly List<(Species Recipient, bool Founder, float Energy, double Performance)> Awards = new();

        public int Patch => patch;
        public int Leaf => leaf;
        public string Pressure => pressure;
        public double Available => available;
        public double Allocated => Awards.Sum(a => (double)a.Energy);
    }
}
