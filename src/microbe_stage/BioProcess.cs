using System.Collections.Generic;
using Newtonsoft.Json;
using SharedBase.Archive;
using ThriveScriptsShared;

/// <summary>
///   Definition of a bio process that cells can do in the form of a TweakedProcess.
/// </summary>
public class BioProcess : RegistryType
{
    /// <summary>
    ///   User visible pretty name
    /// </summary>
    [TranslateFrom(nameof(untranslatedName))]
    public string Name = null!;

    /// <summary>
    ///   Inputs the process requires. The keys are compound names and values are amounts
    /// </summary>
    [JsonIgnore]
    public Dictionary<CompoundDefinition, float> Inputs = new();

    [JsonIgnore]
    public Dictionary<CompoundDefinition, float> Outputs = new();

    /// <summary>
    ///   True when this is a metabolism process
    /// </summary>
    public bool IsMetabolismProcess;

    // Placed organelles can contribute their own glycolysis. Bacterial systems share one cytoplasm.
    public bool EukaryoticOnly;
    public bool ScalesWithCytoplasm;

    public Photosynthesis.Pigment Pigment;

    /// <summary>
    ///   ID of the process for more efficient matching. Note that this is not persistent! But calculated at game
    ///   startup each time. So do not save this in any permanent data.
    /// </summary>
    [JsonIgnore]
    public ushort ProcessId;

#pragma warning disable 169,649 // Used through reflection (and JSON)
    private string? untranslatedName;

    // To make JSON loading work, we need to use temporary data holders
    [JsonProperty(nameof(Inputs))]
    private Dictionary<Compound, float>? inputsRaw;

    [JsonProperty(nameof(Outputs))]
    private Dictionary<Compound, float>? outputsRaw;
#pragma warning restore 169,649

    // Yield levels are compiled once alongside the registered recipe. Each uses the same flow
    // name but a distinct process ID, so caches and merged process lists keep the yields separate.
    private List<BioProcess>? variants;

    [JsonIgnore]
    public override ArchiveObjectType ArchiveObjectType => (ArchiveObjectType)ThriveArchiveObjectType.BioProcess;

    /// <summary>
    ///   Optional responses specific to this reaction. Common ambient and pigment effects are implicit.
    /// </summary>
    [JsonProperty(Required = Required.DisallowNull)]
    public IReadOnlyList<string> Modifiers { get; init; } = [];

    /// <summary>
    ///   If present, supplies the stored material rates. Raw entries retain environmental controls
    ///   and non-molecular gameplay units. Both paths populate the same resolved inputs and outputs.
    /// </summary>
    [JsonProperty]
    public ReactionStoichiometry? Stoichiometry { get; private set; }

    internal int VariantIndex { get; private set; }

    internal ProcessModifierLinks ModifierLinks { get; private set; }

    public static object ReadFromArchive(ISArchiveReader reader, ushort version, int referenceId)
    {
        return SimulationParameters.Instance.GetBioProcess(ReadInternalName(reader, version));
    }

    public override void Check(string name)
    {
        if (inputsRaw == null || outputsRaw == null)
        {
            throw new InvalidRegistryDataException(name, GetType().Name,
                "Empty inputs or outputs");
        }

        Stoichiometry?.Check(name);

        if (inputsRaw.Count == 0 && outputsRaw.Count == 0 && Stoichiometry == null)
        {
            throw new InvalidRegistryDataException(name, GetType().Name,
                "Process has no inputs AND no outputs");
        }

        foreach (var input in inputsRaw)
        {
            if (!float.IsFinite(input.Value) || input.Value <= 0)
            {
                throw new InvalidRegistryDataException(name, GetType().Name,
                    "Non-positive amount of input compound " + input.Key + " found");
            }
        }

        foreach (var output in outputsRaw)
        {
            if (!float.IsFinite(output.Value) || output.Value <= 0)
            {
                throw new InvalidRegistryDataException(name, GetType().Name,
                    "Non-positive amount of output compound " + output.Key + " found");
            }
        }

        TranslationHelper.CopyTranslateTemplatesToTranslateSource(this);
    }

    public void Resolve(SimulationParameters simulationParameters)
    {
        ProcessId = simulationParameters.GetNextProcessId();

        // Resolve inputs and outputs
        foreach (var entry in inputsRaw!)
        {
            Inputs[simulationParameters.GetCompoundDefinition(entry.Key)] = entry.Value;
        }

        foreach (var entry in outputsRaw!)
        {
            Outputs[simulationParameters.GetCompoundDefinition(entry.Key)] = entry.Value;
        }

        Stoichiometry?.Resolve(this, simulationParameters);

        ModifierLinks = simulationParameters.ProcessModifiers.ResolveLinks(this);
    }

    public override void ApplyTranslations()
    {
        TranslationHelper.ApplyTranslations(this);
        if (variants != null)
        {
            foreach (var variant in variants)
                variant.ApplyTranslations();
        }
    }

    public override string ToString()
    {
        return Name;
    }

    internal BioProcess GetVariant(int index)
    {
        return index == 0 ? this : variants![index - 1];
    }

    internal BioProcess CreateYieldVariant(SimulationParameters parameters, Compound output, double delta)
    {
        if (delta == 0)
            return this;

        var variant = (BioProcess)MemberwiseClone();
        variant.variants = null;
        variant.Inputs = new();
        variant.Outputs = new();
        if (Stoichiometry != null)
        {
            variant.Stoichiometry = Stoichiometry.WithYield(InternalName, output, delta);
        }
        else
        {
            // Legacy light, radiation and heat reactions specify output directly in bag units.
            float amount = (float)(outputsRaw![output] + delta);
            if (!float.IsFinite(amount) || amount <= 0)
                throw new InvalidRegistryDataException(InternalName, nameof(BioProcess), "Invalid output yield");

            variant.outputsRaw = new Dictionary<Compound, float>(outputsRaw) { [output] = amount };
        }

        variant.Resolve(parameters);
        (variants ??= new()).Add(variant);
        variant.VariantIndex = variants.Count;
        return variant;
    }
}
