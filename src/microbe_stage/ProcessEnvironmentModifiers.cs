using System.Collections.Generic;
using static ProcessModifierFunctions;

/// <summary>
///   Shared environmental responses. Input rates use the requested time of day. Patch stock and transport
///   responses belong to separate calculations, so neither is multiplied into the live reaction rate.
/// </summary>
public sealed class ProcessEnvironmentModifiers
{
    private readonly ProcessModifierDefinition ambient;
    private readonly ThermalOptimum thermal;
    private readonly NormalizedSaturation antenna;
    private readonly SaturatingFraction iron;
    private readonly SaturatingFraction hydrogen;
    private readonly Inhibition oxygen;
    private readonly SaturatingBonus pump;

    internal ProcessEnvironmentModifiers(ProcessModifierRegistry.Bindings bindings)
    {
        Pigments = bindings.Bind<PigmentResponse>("pigmentEfficiency", ProcessModifierSource.Pigment,
            ProcessModifierTarget.ProcessSpeed);
        ambient = bindings.Bind<ProcessModifierDefinition>("ambientSupply", ProcessModifierSource.Ambient,
            ProcessModifierTarget.ProcessSpeed, expectedFunction: ProcessModifierFunction.InputRatio);
        thermal = bindings.Bind<ThermalOptimum>("thermalResponse", ProcessModifierSource.Heat,
            ProcessModifierTarget.ProcessSpeed);
        antenna = bindings.Bind<NormalizedSaturation>("lightAntenna", ProcessModifierSource.Sunlight,
            ProcessModifierTarget.ProcessSpeed);
        hydrogen = bindings.Bind<SaturatingFraction>("hydrogenSupply", ProcessModifierSource.DissolvedHydrogen,
            ProcessModifierTarget.ProcessSpeed);
        oxygen = bindings.Bind<Inhibition>("oxygenInhibition", ProcessModifierSource.OxygenInhibition,
            ProcessModifierTarget.ProcessSpeed);
        iron = bindings.Bind<SaturatingFraction>("ferrousIronSupply", ProcessModifierSource.DissolvedIron,
            ProcessModifierTarget.PatchProduction);
        pump = bindings.Bind<SaturatingBonus>("pumpTransport", ProcessModifierSource.PumpActivity,
            ProcessModifierTarget.OrganicUptake);
        BiomeSupply = bindings.Bind<ProcessModifierDefinition>("biomeSupply", ProcessModifierSource.BiomeInput,
            ProcessModifierTarget.ProcessSpeed, expectedFunction: ProcessModifierFunction.Availability);
        SelfSupply = bindings.Bind<ProcessModifierDefinition>("selfSupply", ProcessModifierSource.SelfSupply,
            ProcessModifierTarget.ProcessSpeed, expectedFunction: ProcessModifierFunction.Availability);
        StoredInput = bindings.Bind<ProcessModifierDefinition>("storedInput", ProcessModifierSource.Inventory,
            ProcessModifierTarget.ProcessSpeed, expectedFunction: ProcessModifierFunction.Availability);
        OutputSpace = bindings.Bind<ProcessModifierDefinition>("outputSpace", ProcessModifierSource.FreeSpace,
            ProcessModifierTarget.ProcessSpeed, expectedFunction: ProcessModifierFunction.Availability);
    }

    public PigmentResponse Pigments { get; }
    public float OptimalTemperature => thermal.Optimum;
    internal ProcessModifierDefinition BiomeSupply { get; }
    internal ProcessModifierDefinition SelfSupply { get; }
    internal ProcessModifierDefinition StoredInput { get; }
    internal ProcessModifierDefinition OutputSpace { get; }

    public float TemperatureEffect(float temperature)
    {
        return thermal.Evaluate(temperature);
    }

    public float EffectiveLight(BioProcess process, float light)
    {
        return light <= 0 || !process.ModifierLinks.LightAntenna ? light : antenna.Evaluate(light);
    }

    /// <summary>
    ///   Combined pigment and ambient response for self-supply calculations, Auto-Evo and inspection.
    /// </summary>
    public float SpeedFactor(BioProcess process, IBiomeConditions biome, CompoundAmountType amountType,
        List<ProcessModifierEffect>? effects = null)
    {
        float factor = Pigments.Efficiency(process.Pigment, biome, effects);
        factor *= InhibitionFactor(process, biome, amountType, effects);
        foreach (var input in process.Inputs)
        {
            if (!input.Key.IsEnvironmental)
                continue;

            var compound = input.Key.ID;
            float available = biome.TryGetCompound(compound, amountType, out var value) ? value.Ambient : 0;
            factor *= InputRate(process, compound, input.Value, available, effects);
        }

        return factor;
    }

    public float InhibitionFactor(BioProcess process, IBiomeConditions biome, CompoundAmountType amountType,
        List<ProcessModifierEffect>? effects = null)
    {
        if (!process.ModifierLinks.OxygenInhibition)
            return 1;

        biome.TryGetCompound(Compound.Oxygen, amountType, out var gas);
        float rate = oxygen.Evaluate(gas.Ambient);
        effects?.Add(new ProcessModifierEffect(oxygen.Definition, gas.Ambient, rate, Compound.Oxygen,
            oxygen.HalfSaturation));
        return rate;
    }

    /// <summary>
    ///   An antenna replaces the linear light response. Report the final rate for that input once.
    /// </summary>
    public float InputRate(BioProcess process, Compound compound, float requirement, float available,
        List<ProcessModifierEffect>? effects = null)
    {
        var definition = ambient;
        float rate;
        if (compound == Compound.Temperature)
        {
            definition = thermal.Definition;
            rate = thermal.Evaluate(available);
            requirement = thermal.Optimum;
        }
        else if (compound == Compound.Hydrogen && process.ModifierLinks.HydrogenSupply)
        {
            definition = hydrogen.Definition;
            requirement = hydrogen.HalfSaturation;
            rate = hydrogen.Evaluate(available);
        }
        else if (compound == Compound.Carbondioxide && process.ModifierLinks.HydrogenSupply)
        {
            // Extra inorganic carbon cannot compensate for a shortage of electron donors.
            rate = System.Math.Min(1, available / requirement);
        }
        else if (compound == Compound.Sunlight && process.ModifierLinks.LightAntenna)
        {
            definition = antenna.Definition;
            rate = EffectiveLight(process, available) / requirement;
        }
        else
        {
            rate = available / requirement;
        }

        effects?.Add(new ProcessModifierEffect(definition, available, rate, compound, requirement));
        return rate;
    }

    /// <summary>
    ///   Auto-Evo only. Insoluble deposits cannot supply the dissolved ferrous iron needed for fixation.
    ///   The live cell already consumes actual iron from its compound bag.
    /// </summary>
    public float PatchProductionFactor(BioProcess process, IBiomeConditions biome,
        List<ProcessModifierEffect>? effects = null)
    {
        if (!process.ModifierLinks.DissolvedIron)
            return 1;

        biome.TryGetCompound(Compound.Iron, CompoundAmountType.Biome, out var available);
        float stock = available.Amount * available.Density;
        float factor = iron.Evaluate(stock);
        effects?.Add(new ProcessModifierEffect(iron.Definition, stock, factor, Compound.Iron, iron.HalfSaturation));
        return factor;
    }

    /// <summary>
    ///   Applied once to the total pump activity. Retain double precision for the organic uptake calculation.
    /// </summary>
    public double PumpTransport(double activity, List<ProcessModifierEffect>? effects = null)
    {
        double factor = pump.Evaluate(activity);
        effects?.Add(new ProcessModifierEffect(pump.Definition, (float)activity, (float)factor));
        return factor;
    }
}
