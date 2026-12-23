namespace AutoEvo;

using System.Collections.Generic;
using System.Linq;

/// <summary>
///   One disjoint sample of patch water. A null name is the surrounding water. Concentrations
///   are µM and daily rates are pmol per local µL. Multiply by Area once to recover a contribution
///   to the patch. No habitat owns another copy of the patch stock.
/// </summary>
internal sealed record HabitatResources(string? Name, double Area, float Temperature, float Ph)
{
    public static IReadOnlyList<Compound> Compounds { get; } =
    [
        Compound.Phosphates, Compound.Ammonia, Compound.Hydrogen, Compound.Hydrogensulfide, Compound.Iron,
    ];

    public Dictionary<Compound, Budget> Water { get; } = new(Compounds.Count);

    /// <summary>
    ///   Partition the opening inventory and external loads before testing any residents.
    /// </summary>
    public static HabitatResources[] Partition(GameWorld world, Patch patch)
    {
        var profile = MarineChemistry.Sources(patch);
        var distribution = MarineChemistry.Distribute(world, patch, evolution: true);
        var habitats = profile.Habitats;
        double remaining = (100 - habitats.Sum(h => h.Value.SourcesPerScreen)) / 100;
        var result = new HabitatResources[habitats.Length + (remaining > 0 ? 1 : 0)];
        var template = patch.BiomeTemplate;
        float temperature = template.EvolutionBackgroundTemperature ??
            patch.Biome.GetCompound(Compound.Temperature, CompoundAmountType.Biome).Ambient;
        float ph = template.EvolutionBackgroundPh ?? patch.Biome.Ph;
        for (int i = 0; i < habitats.Length; ++i)
        {
            var (name, habitat) = habitats[i];
            result[i] = new HabitatResources(name, habitat.EvolutionArea, habitat.Temperature ?? temperature,
                habitat.Ph ?? ph);
        }

        if (remaining > 0)
            result[^1] = new HabitatResources(null, remaining, temperature, ph);

        foreach (var compound in Compounds)
        {
            var plume = distribution.For(compound);
            double mean = plume.Background + plume.Excess;
            double focused = profile.FocusedLoad(compound, evolution: true);
            for (int i = 0; i < result.Length; ++i)
            {
                var local = result[i];
                double enrichment = 0;
                if (i < habitats.Length && focused > 0)
                {
                    var habitat = habitats[i].Value;
                    enrichment = habitat.Focus * habitat.Input(compound) / focused / local.Area;
                }

                // Background water occurs everywhere. Only the focus of this particular source
                // enriches it. Fresh input can be positive even with a depleted opening stock.
                double concentration = plume.Background + plume.Excess * enrichment;
                double input = plume.Input - plume.FocusedInput + plume.FocusedInput * enrichment;

                // The same exposed fraction of the local inventory participates everywhere. This
                // preserves the solved patch limits, including phosphate refinement and recycling.
                double factor = mean > 0 ? concentration / mean : 0;
                local.Water.Add(compound, new Budget(concentration, input) { Enrichment = factor });
            }
        }

        return result;
    }

    public bool UsesPatchConditions(Patch patch)
    {
        return Name == null && Area == 1 && patch.BiomeTemplate.EvolutionBackgroundTemperature == null &&
            patch.BiomeTemplate.EvolutionBackgroundPh == null;
    }

    public Patch CreateView(Patch patch)
    {
        var view = patch.CreateHabitatView();
        var temperature = view.Biome.GetCompound(Compound.Temperature, CompoundAmountType.Biome);
        temperature.Ambient = Temperature;
        view.Biome.ModifyLongTermCondition(Compound.Temperature, temperature, true);
        view.Biome.Ph = Ph;
        foreach (var (compound, budget) in Water)
        {
            if (compound == Compound.Hydrogen)
            {
                HydrogenCycle.SetStock(view, budget.Concentration);
            }
            else
            {
                MarineChemistry.SetStock(view, compound, budget.Concentration / MarineChemistry.MicromolarPerUnit);
            }
        }

        return view;
    }

    internal readonly record struct Budget(double Concentration, double Input)
    {
        public double? Available { get; init; }
        public double? Used { get; init; }
        internal double Enrichment { get; init; }
    }
}
