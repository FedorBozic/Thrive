/// <summary>
///   Cell-wide tolerance responses and ambient input factor, before inventory constraints.
/// </summary>
public readonly record struct ProcessModifierBreakdown(ResolvedMicrobeTolerances Cell, float Ambient);

/// <summary>
///   One evaluated effect. Input is the trait, score or available amount. For substrate effects the compound
///   identifies the input or product, and Requirement is the reference amount or demand. Keep separate targets
///   separate when displaying or combining rows. Resistance upkeep is additive with a neutral value of zero.
/// </summary>
public readonly record struct ProcessModifierEffect(ProcessModifierDefinition Definition, float Input, float Value,
    Compound Compound = Compound.Invalid, float Requirement = 0)
{
    public float Multiplier => Definition.Operation == ProcessModifierOperation.Multiply ? Value : 1;
    public float Addend => Definition.Operation == ProcessModifierOperation.Add ? Value : 0;
    public bool Visible => Definition.Display.ShowWhenNeutral || Multiplier != 1 || Addend != 0;
}

/// <summary>
///   Resolved once for each process. The default reaction only uses common modifiers.
/// </summary>
internal readonly record struct ProcessModifierLinks(bool LightAntenna, bool DissolvedIron, bool PumpTransport,
    bool HydrogenSupply, bool OxygenInhibition);
