namespace AutoEvo;

using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
///   Material per equal-volume patch sample. Transform the opening inventory, exchange once,
///   then deposit this step's releases. Neither migration nor the feeding budgets use these pools.
/// </summary>
public static class OrganicReservoir
{
    // Provisional fractions per selection interval. The primordial supply is a one-time endowment.
    public static Stock Primordial => new(25, 0);
    public static Rates Reference => new(0.20, 0.05, 0.15, 0.25, 0.30);

    public static Balance[] Advance(Site[] sites, IReadOnlyDictionary<int, Stock> opening,
        IReadOnlyDictionary<int, Stock> releases, Rates rates,
        IReadOnlyDictionary<int, double>? consumption = null)
    {
        if (!Fraction(rates.DissolvedLoss) || !Fraction(rates.ParticleLoss) || !Fraction(rates.Dissolution) ||
            !Fraction(rates.Diffusion) || !Fraction(rates.Sinking) || rates.ParticleLoss + rates.Dissolution > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(rates));
        }

        // Keep the arithmetic independent of hash set iteration order, including after a reload.
        var ordered = sites.OrderBy(s => s.ID).ToArray();
        var indices = new Dictionary<int, int>(ordered.Length);
        var balances = new Balance[ordered.Length];
        var mobile = new Stock[ordered.Length];
        var incoming = new Stock[ordered.Length];
        var outgoing = new Stock[ordered.Length];

        for (int i = 0; i < ordered.Length; ++i)
        {
            var site = ordered[i];
            indices.Add(site.ID, i);
            var start = opening[site.ID];
            var release = releases.GetValueOrDefault(site.ID);
            if (!start.Valid || !release.Valid)
                throw new ArgumentException("Invalid organic stock or release");

            double consumed = consumption?.GetValueOrDefault(site.ID) ?? 0;
            if (!double.IsFinite(consumed) || consumed < 0 || consumed > start.Dissolved)
                throw new ArgumentException("Invalid organic withdrawal", nameof(consumption));

            double remaining = start.Dissolved - consumed;
            var mineralised = new Stock(remaining * rates.DissolvedLoss, start.Particulate * rates.ParticleLoss);
            double converted = start.Particulate * rates.Dissolution;
            mobile[i] = new Stock(remaining - mineralised.Dissolved + converted,
                Math.Max(0, start.Particulate - mineralised.Particulate - converted));
            balances[i] = new Balance(site.ID, start, release, mineralised, converted, default, default, default,
                consumed);
        }

        for (int i = 0; i < ordered.Length; ++i)
        {
            var source = ordered[i];
            int deeper = 0;
            foreach (int id in source.Adjacent)
            {
                if (Below(source, ordered[indices[id]]))
                    ++deeper;
            }

            foreach (int id in source.Adjacent)
            {
                int j = indices[id];
                var destination = ordered[j];

                // The same conductance in either direction keeps equal concentrations at equilibrium.
                // Normalising by the larger degree bounds the total exported even at a hub.
                double gradient = Math.Max(0, mobile[i].Dissolved - mobile[j].Dissolved);
                double dissolved = gradient * rates.Diffusion /
                    Math.Max(source.Adjacent.Length, destination.Adjacent.Length);
                double particles = Below(source, destination) ? mobile[i].Particulate * rates.Sinking / deeper : 0;
                var transfer = new Stock(dissolved, particles);
                outgoing[i] += transfer;
                incoming[j] += transfer;
            }
        }

        for (int i = 0; i < balances.Length; ++i)
        {
            var retained = new Stock(Math.Max(0, mobile[i].Dissolved - outgoing[i].Dissolved),
                Math.Max(0, mobile[i].Particulate - outgoing[i].Particulate));
            var closing = retained + incoming[i] + balances[i].Release;
            if (!closing.Valid)
                throw new InvalidOperationException("Organic stock overflow");

            balances[i] = balances[i] with { Inflow = incoming[i], Outflow = outgoing[i], Closing = closing };
        }

        return balances;
    }

    internal static Site[] Describe(PatchMap map)
    {
        return map.Patches.Values.OrderBy(p => p.ID).Select(p => new Site(p.ID, p.Region.ID, p.Depth[0],
            p.Depth[1], p.Adjacent.Select(n => n.ID).Order().ToArray())).ToArray();
    }

    private static bool Fraction(double value)
    {
        return value is >= 0 and <= 1;
    }

    // A horizontal map connection is not evidence of a continuous water column.
    private static bool Below(Site from, Site to)
    {
        return from.Region == to.Region && from.Top >= 0 && from.Bottom > from.Top &&
            to.Top >= from.Bottom && to.Bottom > to.Top;
    }

    public readonly record struct Stock(double Dissolved, double Particulate)
    {
        internal bool Valid => double.IsFinite(Dissolved) && double.IsFinite(Particulate) &&
            Dissolved >= 0 && Particulate >= 0;

        public static Stock operator +(Stock left, Stock right)
        {
            return new Stock(left.Dissolved + right.Dissolved, left.Particulate + right.Particulate);
        }
    }

    public readonly record struct Site(int ID, int Region, int Top, int Bottom, int[] Adjacent);

    public readonly record struct Rates(double DissolvedLoss, double ParticleLoss, double Dissolution,
        double Diffusion, double Sinking);

    public readonly record struct Balance(int Patch, Stock Opening, Stock Release, Stock Mineralised,
        double Dissolution, Stock Inflow, Stock Outflow, Stock Closing, double Consumed = 0);
}
