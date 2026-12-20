using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;
using ThriveScriptsShared;
using static ProcessModifierFunctions;

/// <summary>
///   Binds the shared biological modifiers once. Keep the capacity and speed stages separate so that
///   cached process rates and predictions use the same arithmetic as live cells.
/// </summary>
public sealed class ProcessModifierRegistry
{
    private readonly NormalizedSaturation expression;
    private readonly StageCurve development;
    private readonly SaturatingBonus catalysis;
    private readonly SubstrateTradeoff substrate;
    private readonly EnvironmentalOptimum environment;

    private ProcessModifierRegistry(Dictionary<string, ProcessModifierDefinition> definitions)
    {
        Definitions = new ReadOnlyDictionary<string, ProcessModifierDefinition>(definitions);
        var bindings = new Bindings(definitions);

        expression = bindings.Bind<NormalizedSaturation>("systemExpression", ProcessModifierSource.Expression,
            ProcessModifierTarget.SystemOutput);
        development = bindings.Bind<StageCurve>("pathwayDevelopment", ProcessModifierSource.Development,
            ProcessModifierTarget.SystemOutput);
        catalysis = bindings.Bind<SaturatingBonus>("proteinCatalysis", ProcessModifierSource.ProteinQuality,
            ProcessModifierTarget.ProcessSpeed);
        substrate = bindings.Bind<SubstrateTradeoff>("substrateSpecialisation", ProcessModifierSource.ProteinBias,
            ProcessModifierTarget.ProcessSpeed);
        environment = bindings.Bind<EnvironmentalOptimum>("environmentalSpecialisation",
            ProcessModifierSource.ProteinLocal, ProcessModifierTarget.ProcessSpeed);

        Tolerances = new ToleranceModifiers(bindings);
        Environment = new ProcessEnvironmentModifiers(bindings);
        bindings.CheckComplete();

        // Individually finite coefficients can still overflow at an attainable trait level.
        float maximumSpeed = Catalysis(ProteinAdaptation.MaxQuality) * (1 + substrate.Turnover) *
            environment.Evaluate(1, 0, 0);
        if (!float.IsFinite(ExpressionOutput(BacterialExpression.Maximum) * maximumSpeed))
            throw Invalid("process_modifiers", "Combined modifiers overflow at maximum expression or specialisation");
    }

    public IReadOnlyDictionary<string, ProcessModifierDefinition> Definitions { get; }

    public ToleranceModifiers Tolerances { get; }
    public ProcessEnvironmentModifiers Environment { get; }

    public static ProcessModifierRegistry Load(string json)
    {
        try
        {
            // Reject duplicate IDs and parameter keys instead of silently using the last occurrence.
            var data = JObject.Parse(json, new JsonLoadSettings
            {
                DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error,
            });

            // Json.NET would otherwise coerce booleans or numeric strings into balance coefficients.
            foreach (var (id, token) in data)
            {
                if (token is not JObject item || item["Parameters"] is not JObject parameters ||
                    item["Display"] is not JObject display || display["ShowWhenNeutral"]?.Type != JTokenType.Boolean)
                {
                    throw Invalid(id, "Expected Parameters and Display with a boolean ShowWhenNeutral");
                }

                foreach (var (name, value) in parameters)
                {
                    if (value?.Type is not (JTokenType.Integer or JTokenType.Float))
                        throw Invalid(id, "Expected a numeric parameter " + name);
                }
            }

            var serializer = JsonSerializer.Create(new JsonSerializerSettings
            {
                MissingMemberHandling = MissingMemberHandling.Error,
                Converters = { new StringEnumConverter { AllowIntegerValues = false } },
            });

            var definitions = data.ToObject<Dictionary<string, ProcessModifierDefinition>>(serializer);
            return new ProcessModifierRegistry(definitions!);
        }
        catch (JsonException e)
        {
            throw new InvalidRegistryDataException("Invalid process_modifiers.json: " + e.Message, e);
        }
    }

    public float ExpressionOutput(float level)
    {
        return expression.Evaluate(level);
    }

    public float PathwayActivity(int stage)
    {
        return development.Evaluate(stage);
    }

    public float Catalysis(int quality)
    {
        return catalysis.Evaluate(quality);
    }

    public float Capacity(float level, int stage, List<ProcessModifierEffect>? effects = null)
    {
        float output = ExpressionOutput(level);
        float activity = PathwayActivity(stage);
        effects?.Add(new ProcessModifierEffect(expression.Definition, level, output));
        effects?.Add(new ProcessModifierEffect(development.Definition, stage, activity));
        return output * activity;
    }

    public float Performance(in ProteinAdaptation protein, float supply, float temperature, float ph,
        List<ProcessModifierEffect>? effects = null)
    {
        float quality = Catalysis(protein.Quality);
        float rate = substrate.Evaluate(protein.Bias / (float)ProteinAdaptation.MaxFocus, supply);
        float local = environment.Evaluate(protein.Local / (float)ProteinAdaptation.MaxFocus,
            temperature - protein.Temperature, ph - protein.Ph);

        effects?.Add(new ProcessModifierEffect(catalysis.Definition, protein.Quality, quality));
        effects?.Add(new ProcessModifierEffect(substrate.Definition, protein.Bias, rate));
        effects?.Add(new ProcessModifierEffect(environment.Definition, protein.Local, local));
        return quality * rate * local;
    }

    /// <summary>
    ///   Replaces the contents of a caller-owned list with the contributions from one system.
    ///   Use the original upgrades, before merging rates from systems with different expression levels.
    /// </summary>
    public ProcessModifierBreakdown GetBreakdown(IReadOnlyOrganelleUpgrades? upgrades, BioProcess process,
        IBiomeConditions biome, List<ProcessModifierEffect> effects)
    {
        effects.Clear();
        float capacity = Capacity(upgrades?.Expression ?? 1, upgrades?.Development ?? 0, effects);
        float speed = ProteinFactor(upgrades?.Protein ?? default, process, biome, effects);
        return new ProcessModifierBreakdown(capacity, speed);
    }

    /// <summary>
    ///   Inspect one unmerged system including whole-cell tolerances, pigment and environmental substrates.
    ///   The list is replaced. Group the contributions by target so upkeep and health stay separate from speed.
    /// </summary>
    public EnvironmentalProcessBreakdown GetBreakdown(IReadOnlyOrganelleUpgrades? upgrades, BioProcess process,
        IBiomeConditions biome, in ToleranceResult scores, CompoundAmountType amountType,
        List<ProcessModifierEffect> effects)
    {
        var system = GetBreakdown(upgrades, process, biome, effects);
        var cell = Tolerances.Resolve(scores, effects);
        float ambient = Environment.SpeedFactor(process, biome, amountType, effects);
        return new EnvironmentalProcessBreakdown(system, cell, ambient);
    }

    internal float ProteinFactor(in ProteinAdaptation protein, BioProcess process, IBiomeConditions biome,
        List<ProcessModifierEffect>? effects = null)
    {
        var conditions = SampleProteinConditions(protein, process, biome);
        return ProteinFactor(protein, conditions, effects);
    }

    internal float ProteinFactor(in ProteinAdaptation protein, in ProteinConditions conditions,
        List<ProcessModifierEffect>? effects)
    {
        if (protein.Local == 0 && protein.Bias == 0)
        {
            float quality = Catalysis(protein.Quality);
            effects?.Add(new ProcessModifierEffect(catalysis.Definition, protein.Quality, quality));
            effects?.Add(new ProcessModifierEffect(substrate.Definition, 0, 1));
            effects?.Add(new ProcessModifierEffect(environment.Definition, 0, 1));
            return quality;
        }

        return Performance(protein, conditions.Supply, conditions.Temperature, conditions.Ph, effects);
    }

    internal ProteinConditions SampleProteinConditions(in ProteinAdaptation protein, BioProcess process,
        IBiomeConditions biome)
    {
        if (protein.Local == 0 && protein.Bias == 0)
            return default;

        // Use the limiting external substrate. Cloud amount times density estimates patch
        // supply. Actual consumption is still constrained by the compounds the cell holds.
        float supply = float.MaxValue;
        if (protein.Bias != 0)
        {
            foreach (var (input, demand) in process.Inputs)
            {
                if (input.ID is Compound.ATP or Compound.Temperature ||
                    !biome.TryGetCompound(input.ID, CompoundAmountType.Biome, out var available))
                {
                    continue;
                }

                float amount = input.IsEnvironmental ?
                    available.Ambient / Math.Max(substrate.MinimumDemand, demand) :
                    available.Density * available.Amount / substrate.CloudScale;
                supply = Math.Min(supply, Math.Max(0, amount));
            }
        }

        return new ProteinConditions(supply == float.MaxValue ? substrate.Crossover : supply,
            ProteinAdaptation.PatchTemperature(biome), biome.Ph);
    }

    internal ProcessModifierLinks ResolveLinks(BioProcess process)
    {
        var links = default(ProcessModifierLinks);
        foreach (var id in process.Modifiers)
        {
            if (string.IsNullOrEmpty(id) || !Definitions.TryGetValue(id, out var definition))
                throw Invalid(process.InternalName, "Unknown process modifier " + id);

            bool light = process.Inputs.ContainsKey(SimulationParameters.GetCompound(Compound.Sunlight));
            switch (definition.Source)
            {
                case ProcessModifierSource.DissolvedHydrogen when !links.HydrogenSupply &&
                    process.Inputs.ContainsKey(SimulationParameters.GetCompound(Compound.Hydrogen)):
                    links = links with { HydrogenSupply = true };
                    break;
                case ProcessModifierSource.OxygenInhibition when !links.OxygenInhibition:
                    links = links with { OxygenInhibition = true };
                    break;
                case ProcessModifierSource.Sunlight when light && !links.LightAntenna:
                    links = links with { LightAntenna = true };
                    break;
                case ProcessModifierSource.DissolvedIron when light && !links.DissolvedIron &&
                    process.Inputs.ContainsKey(SimulationParameters.GetCompound(Compound.Iron)) &&
                    process.Outputs.ContainsKey(SimulationParameters.GetCompound(Compound.Glucose)):
                    links = links with { DissolvedIron = true };
                    break;
                case ProcessModifierSource.PumpActivity when light && !links.PumpTransport &&
                    process.Outputs.ContainsKey(SimulationParameters.GetCompound(Compound.ATP)):
                    links = links with { PumpTransport = true };
                    break;
                default:
                    throw Invalid(process.InternalName, "Duplicate or incompatible process modifier " + id);
            }
        }

        return links;
    }

    private static InvalidRegistryDataException Invalid(string id, string message)
    {
        return new InvalidRegistryDataException(id, nameof(ProcessModifierDefinition), message);
    }

    /// <summary>
    ///   Each definition must be consumed once by a compatible simulation rule at load time.
    /// </summary>
    internal sealed class Bindings(Dictionary<string, ProcessModifierDefinition> definitions)
    {
        private readonly Dictionary<string, ProcessModifierDefinition> remaining = new(definitions);

        public T Bind<T>(string id, ProcessModifierSource source, ProcessModifierTarget target,
            ProcessModifierOperation operation = ProcessModifierOperation.Multiply,
            ProcessModifierFunction? expectedFunction = null)
        {
            if (!remaining.Remove(id, out var definition) || definition == null)
                throw Invalid(id, "Missing modifier");

            definition.Check(id);
            if (expectedFunction.HasValue && definition.Function != expectedFunction.Value)
                throw Invalid(id, $"Expected {expectedFunction.Value} for {source}");

            if (definition.Source != source || definition.Target != target ||
                definition.Operation != operation || Resolve(definition) is not T curve)
            {
                throw Invalid(id, $"Expected {source} with {operation} on {target} using {typeof(T).Name}");
            }

            return curve;
        }

        public void CheckComplete()
        {
            if (remaining.Count != 0)
                throw Invalid(string.Join(", ", remaining.Keys), "Unrecognised modifier");
        }
    }
}
