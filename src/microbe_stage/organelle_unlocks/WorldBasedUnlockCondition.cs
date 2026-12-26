namespace UnlockConstraints;

using System.Globalization;
using AutoEvo;
using Newtonsoft.Json;
using ThriveScriptsShared;

/// <summary>
///   An unlock condition that relies on world data to track progress
/// </summary>
public abstract class WorldBasedUnlockCondition : IUnlockCondition
{
    public abstract bool Satisfied(IUnlockStateDataSource data);

    public abstract void GenerateTooltip(LocalizedStringBuilder builder, IUnlockStateDataSource data);

    public virtual void Resolve(SimulationParameters parameters)
    {
    }

    public virtual void Check(string name)
    {
    }
}

/// <summary>
///   The player species produces more than a specified amount of ATP.
/// </summary>
public class AtpProductionAbove : WorldBasedUnlockCondition
{
    [JsonProperty]
    public float Atp;

    public override bool Satisfied(IUnlockStateDataSource data)
    {
        if (data is not WorldAndPlayerDataSource worldAndPlayerData)
            return false;

        var energyBalance = worldAndPlayerData.PlayerDataSource.EnergyBalance;

        if (energyBalance == null)
            return false;

        return energyBalance.TotalProduction >= Atp;
    }

    public override void GenerateTooltip(LocalizedStringBuilder builder, IUnlockStateDataSource data)
    {
        builder.Append(new LocalizedString("UNLOCK_CONDITION_ATP_PRODUCTION_ABOVE", Atp));
    }
}

/// <summary>
///   The player species produces a specified amount more ATP than it uses.
/// </summary>
public class ExcessAtpAbove : WorldBasedUnlockCondition
{
    [JsonProperty]
    public float Atp;

    public override bool Satisfied(IUnlockStateDataSource data)
    {
        if (data is not WorldAndPlayerDataSource worldAndPlayerData)
            return false;

        var energyBalance = worldAndPlayerData.PlayerDataSource.EnergyBalance;

        if (energyBalance == null)
            return false;

        return energyBalance.FinalBalance >= Atp;
    }

    public override void GenerateTooltip(LocalizedStringBuilder builder, IUnlockStateDataSource data)
    {
        builder.Append(new LocalizedString("UNLOCK_CONDITION_EXCESS_ATP_ABOVE", Atp));
    }
}

/// <summary>
///   The player species has speed that is slower than a certain speed.
/// </summary>
public class SpeedBelow : WorldBasedUnlockCondition
{
    [JsonProperty]
    public float Threshold;

    public override bool Satisfied(IUnlockStateDataSource data)
    {
        if (data is not WorldAndPlayerDataSource worldAndPlayerData)
            return false;

        return worldAndPlayerData.PlayerDataSource.Speed < Threshold;
    }

    public override void GenerateTooltip(LocalizedStringBuilder builder, IUnlockStateDataSource data)
    {
        builder.Append(new LocalizedString("UNLOCK_CONDITION_SPEED_BELOW", Threshold));
    }
}

/// <summary>
///   The same local water sample supplies every environmental requirement on a route.
/// </summary>
public class PatchCompound : WorldBasedUnlockCondition
{
    [JsonProperty]
    public float? Min;

    [JsonProperty]
    public float? Max;

    [JsonProperty]
    public Compound Compound;

    // A dissolved donor can be scarce but must be accessible without breaking down chunks.
    [JsonProperty]
    public bool DissolvedPresent;

    [JsonProperty]
    public bool AmbientPresent;

    [JsonProperty]
    public float? MinimumMicromolar;

    [JsonProperty]
    public bool AllowMineralChunks;

    public override bool Satisfied(IUnlockStateDataSource data)
    {
        return data switch
        {
            OrganelleDiscoverySelection.Sample sample => Satisfied(sample.View.Biome),
            WorldAndPlayerDataSource source => Satisfied(source.CurrentPatch.Biome),
            _ => false,
        };
    }

    public bool Satisfied(IBiomeConditions biome)
    {
        if (AmbientPresent)
            return biome.TryGetCompound(Compound, CompoundAmountType.Biome, out var gas) && gas.Ambient > 0;

        if (MinimumMicromolar is { } minimum)
        {
            if (AllowMineralChunks && HasMineralSource(biome))
                return true;

            return biome.TryGetCompound(Compound, CompoundAmountType.Biome, out var cloud) &&
                cloud.Amount > 0 && cloud.Density > 0 &&
                (float)(MarineChemistry.DissolvedStock(Compound, cloud) * MarineChemistry.MicromolarPerUnit) >= minimum;
        }

        if (DissolvedPresent)
        {
            return biome.TryGetCompound(Compound, CompoundAmountType.Biome, out var supply) &&
                supply.Density > 0 && supply.Amount > 0;
        }

        var current = Patch.GetCompoundAmountForDisplay(biome, Compound);
        return (!Min.HasValue || current >= Min) && (!Max.HasValue || current <= Max);
    }

    public override void GenerateTooltip(LocalizedStringBuilder builder, IUnlockStateDataSource data)
    {
        var compoundDefinition = SimulationParameters.GetCompound(Compound);
        var compoundName = compoundDefinition.InternalName;
        if (AmbientPresent)
        {
            builder.Append(new LocalizedString("UNLOCK_CONDITION_GAS_PRESENT", compoundName));
            return;
        }

        if (MinimumMicromolar is { } minimum)
        {
            builder.Append(AllowMineralChunks ?
                new LocalizedString("UNLOCK_CONDITION_DISSOLVED_OR_CHUNKS", compoundName, minimum) :
                new LocalizedString("UNLOCK_CONDITION_DISSOLVED_MINIMUM", compoundName, minimum));
            return;
        }

        if (DissolvedPresent)
        {
            builder.Append(new LocalizedString("UNLOCK_CONDITION_DISSOLVED_PRESENT", compoundName));
            return;
        }

        var formattedMin = FormatAmount(Min, compoundDefinition);
        var formattedMax = FormatAmount(Max, compoundDefinition);

        if (formattedMin != null && formattedMax != null)
        {
            builder.Append(new LocalizedString("UNLOCK_CONDITION_COMPOUND_IS_BETWEEN", compoundName, formattedMin,
                formattedMax));
        }
        else if (formattedMin != null)
        {
            builder.Append(new LocalizedString("UNLOCK_CONDITION_COMPOUND_AT_LEAST", compoundName, formattedMin));
        }
        else if (formattedMax != null)
        {
            builder.Append(new LocalizedString("UNLOCK_CONDITION_COMPOUND_AT_MOST", compoundName, formattedMax));
        }
    }

    public override void Check(string name)
    {
        if (Compound == Compound.Invalid)
        {
            throw new InvalidRegistryDataException(name, GetType().Name,
                "Compound is not set");
        }

        int modes = (DissolvedPresent ? 1 : 0) + (AmbientPresent ? 1 : 0) + (MinimumMicromolar.HasValue ? 1 : 0) +
            (Min.HasValue || Max.HasValue ? 1 : 0);
        if (modes != 1 || Min > Max || (AllowMineralChunks && !MinimumMicromolar.HasValue) ||
            (MinimumMicromolar is { } minimum && (!float.IsFinite(minimum) || minimum <= 0 ||
                Compound is not (Compound.Iron or Compound.Hydrogensulfide))) ||
            (AmbientPresent && Compound is not (Compound.Nitrogen or Compound.Oxygen or Compound.Carbondioxide)) ||
            (Min.HasValue && !float.IsFinite(Min.Value)) || (Max.HasValue && !float.IsFinite(Max.Value)))
        {
            throw new InvalidRegistryDataException(name, GetType().Name,
                "Specify one valid display range, gas presence, or dissolved mineral requirement");
        }
    }

    private bool HasMineralSource(IBiomeConditions biome)
    {
        // Match the deposits used by PatchResources. Even cells with a wall can collect their runoff.
        return Compound == Compound.Iron ? Available("ironSmallChunk") || Available("ironBigChunk") :
            Available("sulfurSmallChunk") || Available("sulfurMediumChunk") || Available("sulfurLargeChunk");

        bool Available(string name)
        {
            return biome.Chunks.TryGetValue(name, out var chunk) && chunk.Density > 0 && !chunk.EasterEgg &&
                chunk.Compounds != null && chunk.Compounds.TryGetValue(Compound, out var amount) && amount.Amount > 0;
        }
    }

    private object? FormatAmount(float? amount, CompoundDefinition definition)
    {
        if (amount == null)
            return null;

        return Compound switch
        {
            Compound.Sunlight or Compound.Oxygen or Compound.Carbondioxide or Compound.Nitrogen =>
                new LocalizedString("PERCENTAGE_VALUE", amount),
            Compound.Temperature =>
                new LocalizedString("VALUE_WITH_UNIT", amount / 100, definition.Unit ?? string.Empty),
            _ => amount.Value.ToString(CultureInfo.CurrentCulture),
        };
    }
}

public class AmmoniaLimited : WorldBasedUnlockCondition
{
    public override bool Satisfied(IUnlockStateDataSource data)
    {
        return data is OrganelleDiscoverySelection.Sample { AmmoniaLimited: true };
    }

    public override void GenerateTooltip(LocalizedStringBuilder builder, IUnlockStateDataSource data)
    {
        builder.Append(new LocalizedString("UNLOCK_CONDITION_AMMONIA_LIMITED"));
    }
}

public class SharedHabitat : WorldBasedUnlockCondition
{
    public override bool Satisfied(IUnlockStateDataSource data)
    {
        return data is OrganelleDiscoverySelection.Sample { SharesHabitat: true };
    }

    public override void GenerateTooltip(LocalizedStringBuilder builder, IUnlockStateDataSource data)
    {
        builder.Append(new LocalizedString("UNLOCK_CONDITION_SHARED_HABITAT"));
    }
}

public class ThermalGradient : WorldBasedUnlockCondition
{
    public override bool Satisfied(IUnlockStateDataSource data)
    {
        return data is OrganelleDiscoverySelection.Sample sample && HydrothermalFlow.Potential(sample.View) > 0;
    }

    public override void GenerateTooltip(LocalizedStringBuilder builder, IUnlockStateDataSource data)
    {
        builder.Append(new LocalizedString("UNLOCK_CONDITION_THERMAL_GRADIENT", HydrothermalFlow.MinimumTemperature));
    }
}
