using System;
using System.Collections.Generic;

/// <summary>
///   Simulation-time transfers into and out of a compound bag. HUD samples are transient.
///   Reserves are measured independently of attributed transfers.
/// </summary>
public sealed class CompoundFlowAccount
{
    private readonly Dictionary<(Compound Compound, string Source, bool Gain), Flow> pending = new();
    private readonly Dictionary<Compound, float> previous = new();
    private float elapsed;
    private bool started;
    private CellularMaintenance pendingMaintenance;

    public enum Limit
    {
        None,
        Input,
        Space,
        PartialInput,
        Mixed,
    }

    public Dictionary<(Compound Compound, string Source, bool Gain), Flow> Rates { get; } = new();
    public Dictionary<Compound, float> Net { get; } = new();
    public int Revision { get; private set; }

    /// <summary>
    ///   Demand over the same interval as Rates. The recorded transfer shows how much was actually paid.
    /// </summary>
    public CellularMaintenance Maintenance { get; private set; }

    // Latest bacterial reading. The demand above can span several different waters.
    internal (float Water, float Preferred)? LastPh { get; set; }
    internal MembraneTemperature? LastTemperature { get; set; }

    // In controlled experiments keep the same account on a cell or fragment for its
    // whole observation period. These are actual bag transfers, before rate conversion.
    internal bool Cumulative { get; init; }
    internal IReadOnlyDictionary<(Compound Compound, string Source, bool Gain), Flow> Totals => pending;

    public void Record(Compound compound, string source, bool gain, float actual, float extra = 0,
        Limit reason = Limit.None, Compound limiter = Compound.Invalid)
    {
        var key = (compound, source, gain);
        var last = pending.GetValueOrDefault(key);
        float unusedInput = reason == Limit.PartialInput ? extra : 0;
        if (extra <= 0 || reason == Limit.PartialInput)
        {
            reason = last.Reason;
            limiter = last.Limiter;
        }
        else if (last.Extra > last.UnusedInput && (last.Reason != reason || last.Limiter != limiter))
        {
            reason = Limit.Mixed;
            limiter = Compound.Invalid;
        }

        pending[key] = new Flow(last.Actual + actual, last.Extra + Math.Max(0, extra), reason, limiter,
            last.UnusedInput + unusedInput);
    }

    public void RecordMaintenance(in CellularMaintenance maintenance, float delta)
    {
        pendingMaintenance += maintenance.Scale(delta);
    }

    public void BeginTick(CompoundBag bag, float delta)
    {
        if (Cumulative)
            return;

        if (started)
        {
            elapsed += delta;
            if (elapsed < 0.75f)
                return;

            Maintenance = pendingMaintenance.Scale(1 / elapsed);
            Rates.Clear();
            foreach (var (key, flow) in pending)
            {
                Rates.Add(key, flow with
                {
                    Actual = flow.Actual / elapsed,
                    Extra = flow.Extra / elapsed,
                    UnusedInput = flow.UnusedInput / elapsed,
                });
            }

            Net.Clear();
            foreach (var (id, amount) in previous)
                Net[id] = (bag.GetCompoundAmount(id) - amount) / elapsed;

            foreach (var (id, amount) in bag.Compounds)
                Net.TryAdd(id, amount / elapsed);

            ++Revision;
        }

        started = true;
        elapsed = 0;
        previous.Clear();
        foreach (var (id, amount) in bag.Compounds)
            previous.Add(id, amount);

        pending.Clear();
        pendingMaintenance = default;
    }

    public readonly record struct Flow(float Actual, float Extra, Limit Reason, Compound Limiter, float UnusedInput);
}
