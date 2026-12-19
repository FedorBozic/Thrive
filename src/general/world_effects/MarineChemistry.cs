using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
///   Dissolved Fe(II) and reduced sulfur in equal-volume water samples. Chunks are separate deposits.
///   Only the committed world step mixes water and removes precipitates.
/// </summary>
internal static class MarineChemistry
{
    // A provisional common concentration scale for the two dissolved pools only.
    public const double MicromolarPerUnit = 5;

    public static double Stock(Patch patch, Compound compound)
    {
        return patch.Biome.TryGetCompound(compound, CompoundAmountType.Biome, out var cloud) ?
            (double)cloud.Density * cloud.Amount : 0;
    }

    public static float IronSource(Patch patch, float supply)
    {
        if (patch.BiomeType is not (BiomeType.Vents or BiomeType.Seafloor or BiomeType.Cave) ||
            !patch.BiomeTemplate.Conditions.TryGetCompound(Compound.Iron, CompoundAmountType.Biome, out var source) ||
            !patch.Biome.ChangeableCompounds.TryGetValue(Compound.Iron, out var cloud) || cloud.Amount <= 0)
        {
            return 0;
        }

        if (patch.Biome.TryGetCompound(Compound.Oxygen, CompoundAmountType.Biome, out var oxygen) &&
            oxygen.Ambient > Constants.MIN_OXYGEN_BEFORE_OXIDATION)
        {
            return 0;
        }

        return source.Density * source.Amount * supply / cloud.Amount;
    }

    public static void AddRunoff(GameWorld world, Patch patch, Compound compound, double amount)
    {
        var level = compound == Compound.Iron ?
            world.WorldSettings.IronLevel : world.WorldSettings.HydrogenSulfideLevel;
        if (level == WorldGenerationSettings.CompoundLevel.None)
            return;

        var input = amount * world.GetEventCompoundProductionCoefficient(compound);
        SetStock(patch, compound, Stock(patch, compound) + input);
    }

    public static void Advance(GameWorld world)
    {
        var exchange = new Dictionary<int, Water>();
        var snapshots = world.Map.Patches.Values.OrderBy(p => p.ID).ToArray();

        // Each connection exchanges the same volume in both directions. Normalising by the larger
        // degree bounds every donor's combined exports, even in a many-way fork. Read all openings
        // before writing to prevent a single plume crossing multiple layers during one interval.
        foreach (var patch in snapshots)
        {
            var opening = Read(patch);
            foreach (var neighbour in patch.Adjacent.OrderBy(p => p.ID))
            {
                if (neighbour.ID <= patch.ID)
                    continue;

                bool vertical = patch.Region == neighbour.Region && patch.Depth[0] != neighbour.Depth[0];
                bool upwelling = vertical && (patch.ActivePatchEvents.ContainsKey(PatchEventTypes.Upwelling) ||
                    neighbour.ActivePatchEvents.ContainsKey(PatchEventTypes.Upwelling));
                var fraction = (upwelling ? 0.35 : 0.08) / Math.Max(patch.Adjacent.Count, neighbour.Adjacent.Count);
                var transfer = (opening - Read(neighbour)) * fraction;
                exchange[patch.ID] = exchange.GetValueOrDefault(patch.ID) - transfer;
                exchange[neighbour.ID] = exchange.GetValueOrDefault(neighbour.ID) + transfer;
            }
        }

        foreach (var patch in snapshots)
        {
            var opening = Read(patch);
            var transfer = exchange.GetValueOrDefault(patch.ID);
            patch.Biome.TryGetCompound(Compound.Oxygen, CompoundAmountType.Biome, out var oxygen);
            bool source = patch.BiomeType is BiomeType.Vents or BiomeType.Cave;
            var balance = React(patch.ID, opening, transfer, oxygen.Ambient, source);
            SetStock(patch, Compound.Iron, balance.Closing.Iron);
            SetStock(patch, Compound.Hydrogensulfide, balance.Closing.Sulfide);
            world.ActiveResourceUse?.MineralBalances?.Add(balance);
        }
    }

    internal static Balance React(int patch, Water opening, Water exchange, double oxygen, bool source)
    {
        var mixed = opening + exchange;

        // FeS removes equal molar amounts. Fresh discharge maintains unmixed microenvironments.
        // A kinetic approximation lets some dissolved sulfide escape even in ferruginous water.
        double contact = source ? 0.12 : 0.9;
        double precipitated = Math.Min(mixed.Iron, mixed.Sulfide) * contact * mixed.Iron / (mixed.Iron + 4);
        var remaining = mixed - new Water(precipitated, precipitated);

        // Abiotic losses act on the residual even where organisms also consumed the substrate.
        double oxidation = Math.Clamp(oxygen / Constants.HYDROGEN_SULFIDE_NATURAL_DECAY_INCREASE_PER_OXYGEN *
            Constants.HYDROGEN_SULFIDE_NATURAL_DECAY_FACTOR_OXYGEN, 0, 1);
        double decay = source ? 0 : Constants.HYDROGEN_SULFIDE_NATURAL_DECAY_FACTOR;
        var lost = new Water(remaining.Iron * oxidation, remaining.Sulfide * (decay + (1 - decay) * oxidation));

        // Remove inaccessible traces rather than generating a niche for a rounding residual.
        var closing = remaining - lost;
        closing = new Water(closing.Iron < 0.0001 ? 0 : closing.Iron, closing.Sulfide < 0.0001 ? 0 : closing.Sulfide);
        return new Balance(patch, opening, exchange, precipitated, remaining - closing, closing);
    }

    private static Water Read(Patch patch)
    {
        return new Water(Stock(patch, Compound.Iron), Stock(patch, Compound.Hydrogensulfide));
    }

    private static void SetStock(Patch patch, Compound compound, double stock)
    {
        patch.Biome.ChangeableCompounds.TryGetValue(compound, out var cloud);
        if (cloud.Amount <= 0)
        {
            if (stock <= 0)
                return;

            cloud.Amount = compound == Compound.Iron ? 500000 : 62500;
        }

        cloud.Density = (float)(stock / cloud.Amount);
        patch.Biome.ModifyLongTermCondition(compound, cloud);
    }

    internal readonly record struct Balance(int Patch, Water Opening, Water Exchange, double Precipitated,
        Water Lost, Water Closing);

    internal readonly record struct Water(double Iron, double Sulfide)
    {
        public static Water operator +(Water left, Water right)
        {
            return new Water(left.Iron + right.Iron, left.Sulfide + right.Sulfide);
        }

        public static Water operator -(Water left, Water right)
        {
            return new Water(left.Iron - right.Iron, left.Sulfide - right.Sulfide);
        }

        public static Water operator *(Water water, double fraction)
        {
            return new Water(water.Iron * fraction, water.Sulfide * fraction);
        }
    }
}
