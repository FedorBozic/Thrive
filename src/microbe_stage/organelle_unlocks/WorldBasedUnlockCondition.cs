namespace UnlockConstraints;

using System.Globalization;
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
///   The player's current patch has a certain amount of certain compound.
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

    public override bool Satisfied(IUnlockStateDataSource data)
    {
        return data is WorldAndPlayerDataSource source && Satisfied(source.CurrentPatch.Biome);
    }

    public bool Satisfied(IBiomeConditions biome)
    {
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

        if (DissolvedPresent == (Min.HasValue || Max.HasValue) || Min > Max ||
            (Min.HasValue && !float.IsFinite(Min.Value)) || (Max.HasValue && !float.IsFinite(Max.Value)))
        {
            throw new InvalidRegistryDataException(name, GetType().Name,
                "Specify either DissolvedPresent or a valid Min/Max range");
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
