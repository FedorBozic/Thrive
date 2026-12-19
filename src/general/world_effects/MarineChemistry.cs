using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
///   Dissolved Fe(II), reduced sulfur, total ammonia and phosphate in equal-volume water samples.
///   Chunks are separate deposits. One micromole per litre is one picomole per microlitre.
///   Only the committed world step mixes water and removes precipitates.
/// </summary>
internal static class MarineChemistry
{
    // Concentrations are comparable in the water ledger. A stage cloud is a gameplay pickup,
    // with a different amount of dissolved material per pickup for each nutrient.
    public const double MicromolarPerUnit = 5;

    public static double DissolvedStock(Compound compound, BiomeCompoundProperties cloud)
    {
        return (double)cloud.Density * cloud.Amount / CloudUnitsPerStock(compound);
    }

    public static double Stock(Patch patch, Compound compound)
    {
        return patch.Biome.TryGetCompound(compound, CompoundAmountType.Biome, out var cloud) ?
            DissolvedStock(compound, cloud) : 0;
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
        var level = compound switch
        {
            Compound.Iron => world.WorldSettings.IronLevel,
            Compound.Hydrogensulfide => world.WorldSettings.HydrogenSulfideLevel,
            Compound.Ammonia => world.WorldSettings.AmmoniaLevel,
            Compound.Phosphates => world.WorldSettings.PhosphatesLevel,
            _ => throw new ArgumentOutOfRangeException(nameof(compound)),
        };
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
            bool exposed = patch.BiomeType is BiomeType.Epipelagic or BiomeType.Coastal or BiomeType.Tidepool
                or BiomeType.Estuary;
            var supply = VentAmmonia(world, patch, oxygen.Ambient, opening.Ammonia + transfer.Ammonia);
            var balance = React(patch.ID, opening, transfer, oxygen.Ambient, source, supply,
                exposed ? patch.Biome.Ph : null);
            SetStock(patch, Compound.Iron, balance.Closing.Iron);
            SetStock(patch, Compound.Hydrogensulfide, balance.Closing.Sulfide);
            SetStock(patch, Compound.Ammonia, balance.Closing.Ammonia);
            SetStock(patch, Compound.Phosphates, balance.Closing.Phosphate);
            world.ActiveResourceUse?.MineralBalances?.Add(balance);
        }
    }

    internal static Balance React(int patch, Water opening, Water exchange, double oxygen, bool source,
        double ammoniaInput = 0, double? surfacePh = null)
    {
        var mixed = opening + exchange + new Water(0, 0, ammoniaInput);

        // FeS removes equal molar amounts. Fresh discharge maintains unmixed microenvironments.
        // A kinetic approximation lets some dissolved sulfide escape even in ferruginous water.
        double contact = source ? 0.12 : 0.9;
        double precipitated = Math.Min(mixed.Iron, mixed.Sulfide) * contact * mixed.Iron / (mixed.Iron + 4);
        var remaining = mixed - new Water(precipitated, precipitated);

        // Abiotic losses act on the residual even where organisms also consumed the substrate.
        double oxidation = Math.Clamp(oxygen / Constants.HYDROGEN_SULFIDE_NATURAL_DECAY_INCREASE_PER_OXYGEN *
            Constants.HYDROGEN_SULFIDE_NATURAL_DECAY_FACTOR_OXYGEN, 0, 1);
        double decay = source ? 0 : Constants.HYDROGEN_SULFIDE_NATURAL_DECAY_FACTOR;
        double oxidised = remaining.Iron * oxidation;

        // One effective exchange with the atmosphere per interval. Only NH3 escapes.
        // Approximate seawater speciation at a fixed reference temperature, not a kinetic rate.
        double escape = surfacePh.HasValue ? 1 / (1 + Math.Pow(10, 9.45 - surfacePh.Value)) : 0;

        // Partition phosphate onto newly formed ferric hydroxides. Solve for the residual
        // dissolved concentration so a large precipitation pulse cannot overdraw the pool.
        const double partition = 0.02;
        double dissolved = remaining.Phosphate / (1 + partition * oxidised * MicromolarPerUnit);
        var lost = new Water(oxidised, remaining.Sulfide * (decay + (1 - decay) * oxidation),
            remaining.Ammonia * escape, remaining.Phosphate - dissolved);

        // Remove inaccessible traces rather than generating a niche for a rounding residual.
        var closing = remaining - lost;
        closing = new Water(closing.Iron < 0.0001 ? 0 : closing.Iron, closing.Sulfide < 0.0001 ? 0 : closing.Sulfide,
            closing.Ammonia, closing.Phosphate);
        return new Balance(patch, opening, exchange, precipitated, remaining - closing, closing, ammoniaInput);
    }

    internal static void SetStock(Patch patch, Compound compound, double stock)
    {
        patch.Biome.ChangeableCompounds.TryGetValue(compound, out var cloud);
        if (cloud.Amount <= 0)
        {
            if (stock <= 0)
                return;

            cloud.Amount = compound switch
            {
                Compound.Iron => 500000,
                Compound.Hydrogensulfide => 62500,
                Compound.Ammonia => Constants.AMMONIA_PRODUCTION_DEFAULT_CLOUD_AMOUNT,
                Compound.Phosphates => 250000,
                _ => throw new ArgumentOutOfRangeException(nameof(compound)),
            };
        }

        cloud.Density = (float)(stock * CloudUnitsPerStock(compound) / cloud.Amount);
        patch.Biome.ModifyLongTermCondition(compound, cloud);
    }

    private static double CloudUnitsPerStock(Compound compound)
    {
        // The open-water template represents 30 µM NHx and 0.1 µM dissolved inorganic P.
        // Keep existing pickup doses, editor costs and saved cloud representations intact.
        return compound switch
        {
            Compound.Ammonia => 2,
            Compound.Phosphates => 750,
            _ => 1,
        };
    }

    private static double VentAmmonia(GameWorld world, Patch patch, float oxygen, double mixed)
    {
        // Model reducing water-rock reactions only at active anoxic discharge sites.
        // As for Fe(II), replace a fraction of the deficit, even in uninhabited water.
        if (patch.BiomeType != BiomeType.Vents || oxygen > Constants.MIN_OXYGEN_BEFORE_OXIDATION ||
            world.WorldSettings.GeologicalActivity == WorldGenerationSettings.GeologicalActivityEnum.Dormant ||
            world.WorldSettings.AmmoniaLevel == WorldGenerationSettings.CompoundLevel.None ||
            !patch.Biome.TryGetCompound(Compound.Nitrogen, CompoundAmountType.Biome, out var gas) || gas.Ambient <= 0 ||
            !patch.BiomeTemplate.Conditions.TryGetCompound(Compound.Ammonia, CompoundAmountType.Biome, out var cloud))
        {
            return 0;
        }

        double target = DissolvedStock(Compound.Ammonia, cloud) *
            world.GetEventCompoundProductionCoefficient(Compound.Ammonia);
        return 0.08 * Math.Max(0, target - mixed);
    }

    private static Water Read(Patch patch)
    {
        return new Water(Stock(patch, Compound.Iron), Stock(patch, Compound.Hydrogensulfide),
            Stock(patch, Compound.Ammonia), Stock(patch, Compound.Phosphates));
    }

    internal readonly record struct Balance(int Patch, Water Opening, Water Exchange, double Precipitated,
        Water Lost, Water Closing, double AmmoniaInput);

    internal readonly record struct Water(double Iron, double Sulfide, double Ammonia = 0, double Phosphate = 0)
    {
        public static Water operator +(Water left, Water right)
        {
            return new Water(left.Iron + right.Iron, left.Sulfide + right.Sulfide,
                left.Ammonia + right.Ammonia, left.Phosphate + right.Phosphate);
        }

        public static Water operator -(Water left, Water right)
        {
            return new Water(left.Iron - right.Iron, left.Sulfide - right.Sulfide,
                left.Ammonia - right.Ammonia, left.Phosphate - right.Phosphate);
        }

        public static Water operator *(Water water, double fraction)
        {
            return new Water(water.Iron * fraction, water.Sulfide * fraction, water.Ammonia * fraction,
                water.Phosphate * fraction);
        }
    }
}
