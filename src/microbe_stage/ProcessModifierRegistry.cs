using System.Collections.Generic;
using System.Collections.ObjectModel;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;
using ThriveScriptsShared;
using static ProcessModifierFunctions;

/// <summary>
///   Binds the shared tolerance and environmental responses once at load time.
/// </summary>
public sealed class ProcessModifierRegistry
{
    private ProcessModifierRegistry(Dictionary<string, ProcessModifierDefinition> definitions)
    {
        Definitions = new ReadOnlyDictionary<string, ProcessModifierDefinition>(definitions);
        var bindings = new Bindings(definitions);

        Tolerances = new ToleranceModifiers(bindings);
        Environment = new ProcessEnvironmentModifiers(bindings);
        bindings.CheckComplete();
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

    /// <summary>
    ///   Replace the effect list with cell and environmental responses. The organelle's sliders
    ///   are already reflected in the selected recipe and rate.
    /// </summary>
    public ProcessModifierBreakdown GetBreakdown(BioProcess process, IBiomeConditions biome,
        in ToleranceResult scores, CompoundAmountType amountType, List<ProcessModifierEffect> effects)
    {
        effects.Clear();
        var cell = Tolerances.Resolve(scores, effects);
        float ambient = Environment.SpeedFactor(process, biome, amountType, effects);
        return new ProcessModifierBreakdown(cell, ambient);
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
