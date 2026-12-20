using System;
using System.Collections.Generic;
using SharedBase.Archive;

/// <summary>
///   Inherited properties of one bacterial metabolic system. Zero is the ancestral generalist.
///   Positive bias favours rapid turnover, negative bias favours binding scarce substrates.
///   The response curves and patch concentrations are game balance approximations.
/// </summary>
// TODO: When Auto-Evo is redesigned, add protein mutations, preserve profiles across replacement
// upgrades and evaluate specialists against seasonal and neighbouring patch conditions.
public readonly record struct ProteinAdaptation(int Quality, int Bias, int Local, float Temperature, float Ph)
{
    public const int MaxQuality = 8;
    public const int MaxFocus = 4;

    public float Catalysis => Quality == 0 ? 1 : SimulationParameters.Instance.ProcessModifiers.Catalysis(Quality);

    public static float PatchTemperature(IBiomeConditions biome)
    {
        return biome.TryGetCompound(Compound.Temperature, CompoundAmountType.Biome, out var value) ?
            value.Ambient : 20;
    }

    public static ProteinAdaptation Read(ISArchiveReader reader)
    {
        if (!reader.ReadBool())
            return default;

        return new ProteinAdaptation(Math.Clamp(reader.ReadInt32(), 0, MaxQuality),
            Math.Clamp(reader.ReadInt32(), -MaxFocus, MaxFocus), Math.Clamp(reader.ReadInt32(), 0, MaxFocus),
            reader.ReadFloat(), reader.ReadFloat());
    }

    public void Write(ISArchiveWriter writer)
    {
        writer.Write(this != default);
        if (this == default)
            return;

        writer.Write(Quality);
        writer.Write(Bias);
        writer.Write(Local);
        writer.Write(Temperature);
        writer.Write(Ph);
    }

    public int CostTo(ProteinAdaptation next)
    {
        return 18 * Math.Abs(next.Quality - Quality) + 10 * Math.Abs(next.Bias - Bias) +
            12 * Math.Abs(next.Local - Local);
    }

    // Each axis can change once per generation. Retain the ancestral optimum until the lineage
    // has returned to the generalist state, including when the player edits repeatedly.
    public ProteinAdaptation Limit(ProteinAdaptation requested, IBiomeConditions biome, bool freebuild)
    {
        int step = freebuild ? 2 * MaxQuality : 1;
        int quality = Math.Clamp(requested.Quality, Math.Max(0, Quality - step), Math.Min(MaxQuality, Quality + step));
        int bias = Math.Clamp(requested.Bias, Math.Max(-MaxFocus, Bias - step), Math.Min(MaxFocus, Bias + step));
        int local = Math.Clamp(requested.Local, Math.Max(0, Local - step), Math.Min(MaxFocus, Local + step));
        if (local == 0)
            return new ProteinAdaptation(quality, bias, 0, 0, 0);

        return new ProteinAdaptation(quality, bias, local, Local > 0 ? Temperature : PatchTemperature(biome),
            Local > 0 ? Ph : biome.Ph);
    }

    public float Performance(float supply, float temperature, float ph)
    {
        return SimulationParameters.Instance.ProcessModifiers.Performance(this, supply, temperature, ph);
    }

    public float Factor(BioProcess process, IBiomeConditions biome, List<ProcessModifierEffect>? effects = null)
    {
        if (Local == 0 && Bias == 0 && effects == null)
            return Catalysis;

        return SimulationParameters.Instance.ProcessModifiers.ProteinFactor(this, process, biome, effects);
    }
}
