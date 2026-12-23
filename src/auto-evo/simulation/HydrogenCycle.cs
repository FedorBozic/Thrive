namespace AutoEvo;

using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
///   Dissolved H₂ in pmol/µL (numerically µM). Unlike atmospheric fractions, this stock belongs
///   to the water. Rates are model assumptions per representative day, not a planetary inventory.
/// </summary>
internal static class HydrogenCycle
{
    // One energy conversion for the contested opening stock. Longer-term support also
    // depends on carbon retained per unit of turnover (see HabitatBalance).
    public const float EnergyPerUnit = 2400;

    public static void Initialize(PatchMap map, Patch spring, WorldGenerationSettings settings)
    {
        // The same geological spring exists even when the player starts at a vent.
        foreach (var patch in map.Patches.Values)
        {
            double variation = 0.75 + 0.5 * (patch.DynamicDataSeed & 65535) / 65535.0;
            patch.CurrentSnapshot.HasSpring = patch == spring;
            double input = MarineChemistry.Sources(patch).Hydrogen;
            patch.CurrentSnapshot.HydrogenInput =
                input * variation * HydrothermalFlow.Activity(settings.GeologicalActivity);
            SetStock(patch, patch.CurrentSnapshot.HydrogenInput / Loss(patch));
        }
    }

    public static double Stock(Patch patch)
    {
        return patch.Biome.TryGetCompound(Compound.Hydrogen, CompoundAmountType.Biome, out var h) ? h.Ambient : 0;
    }

    public static void SetStock(Patch patch, double amount)
    {
        patch.Biome.ModifyLongTermCondition(Compound.Hydrogen, new BiomeCompoundProperties { Ambient = (float)amount });
    }

    public static double Loss(Patch patch)
    {
        // Gas escape is faster at exposed surfaces. Oxidation provides a further sink.
        patch.Biome.TryGetCompound(Compound.Oxygen, CompoundAmountType.Biome, out var oxygen);
        var chemistry = SimulationParameters.Instance.MarineChemistry;
        double escape = MarineChemistry.Exposed(patch.BiomeType) ?
            chemistry.SurfaceHydrogenEscapePerDay : chemistry.HydrogenEscapePerDay;
        return escape + chemistry.HydrogenOxidationPerDay * Math.Clamp(oxygen.Ambient, 0, 1);
    }

    public static double Exchange(Patch a, Patch b)
    {
        // Symmetric water exchange, with no more than one percent exported in a step.
        return 0.01 / Math.Max(a.Adjacent.Count, b.Adjacent.Count);
    }

    public static void Advance(PatchMap map, Dictionary<(int Patch, Compound Compound, string? Chunk), double> requests,
        List<Balance>? ledger)
    {
        // Commit once, after computing every transfer against the same opening concentrations.
        var changes = new List<Balance>(map.Patches.Count);
        foreach (var patch in map.Patches.Values.OrderBy(p => p.ID))
        {
            double opening = Stock(patch);
            double used = Math.Min(opening * ResourceSupply.MobileFraction,
                requests.GetValueOrDefault((patch.ID, Compound.Hydrogen, null)));
            double exchange = 0;
            foreach (var neighbour in patch.Adjacent.OrderBy(p => p.ID))
                exchange += (Stock(neighbour) - opening) * Exchange(patch, neighbour);

            double input = patch.CurrentSnapshot.HydrogenInput;
            double lost = opening * Loss(patch);
            double closing = opening + input + exchange - lost - used;
            changes.Add(new Balance(patch.ID, opening, input, exchange, used, lost, closing));
        }

        foreach (var change in changes)
            SetStock(map.Patches[change.Patch], change.Closing);

        ledger?.AddRange(changes);
    }

    internal readonly record struct Balance(int Patch, double Opening, double Input, double Exchange, double Used,
        double Lost, double Closing);
}
