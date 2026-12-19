namespace AutoEvo;

using System;
using System.Linq;

/// <summary>
///   Reactive ferric particles in pmol/µL. Only carbon already captured by organic consumers
///   can return ferrous iron. Reduction earns no second energy award.
/// </summary>
internal sealed class IronCycle
{
    private readonly int[][] below;
    private readonly double[] imports;
    private readonly Balance[] balances;

    public IronCycle(OrganicReservoir.Site[] sites)
    {
        var indices = sites.Select((site, i) => (site.ID, i)).ToDictionary(pair => pair.ID, pair => pair.i);
        below = sites.Select(site => site.Adjacent.Select(id => indices[id])
            .Where(j => OrganicReservoir.Below(site, sites[j])).ToArray()).ToArray();
        imports = new double[sites.Length];
        balances = new Balance[sites.Length];
    }

    public static double Reduce(double ferric, double captured, double oxygen)
    {
        if (oxygen > Constants.MIN_OXYGEN_BEFORE_OXIDATION)
            return 0;

        // Use half of the organic processing allowance as a proxy for respired carbon.
        double carbon = captured * DissolvedOrganicPressure.ProcessingFraction * 0.5 *
            HabitatBalance.CarbonPerBiomass;
        return Math.Min(ferric * 0.1, carbon * 4);
    }

    public Balance[] Advance(Patch[] patches, OrganicReservoir.Balance[] organic, double[] ferric, double[] oxidised)
    {
        Array.Clear(imports);
        for (int i = 0; i < patches.Length; ++i)
        {
            var patch = patches[i];
            var food = organic[i];
            if (patch.ID != food.Patch)
                throw new InvalidOperationException("Inconsistent iron and organic patch order");

            patch.Biome.TryGetCompound(Compound.Oxygen, CompoundAmountType.Biome, out var oxygen);
            double captured = food.Consumed + food.Activity.Hydrolysed * ParticulateOrganicPressure.PrivateFraction;
            double reduced = Reduce(ferric[i], captured, oxygen.Ambient);
            double remainder = ferric[i] - reduced;
            double buried = remainder * 0.05;
            double exported = 0;
            if (below[i].Length > 0)
            {
                exported = (remainder - buried) * OrganicReservoir.Reference.Sinking;
                foreach (int j in below[i])
                    imports[j] += exported / below[i].Length;
            }

            balances[i] = new Balance(patch.ID, ferric[i], oxidised[i], reduced, buried, exported, 0,
                remainder - buried - exported + oxidised[i]);
        }

        for (int i = 0; i < patches.Length; ++i)
            balances[i] = balances[i] with { Imported = imports[i], Closing = balances[i].Closing + imports[i] };

        return balances;
    }

    internal readonly record struct Balance(int Patch, double Opening, double Oxidised, double Reduced, double Buried,
        double Exported, double Imported, double Closing);
}
