using System;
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

    public float Catalysis => 1 + 0.6f * Quality / (Quality + 4);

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
        // Saturating substrate response relative to a generalist. The affinity specialist
        // reaches saturation earlier but its maximum turnover is lower.
        float focus = Bias / (float)MaxFocus;
        float turnover = 1 + 0.35f * focus;
        float binding = 1 + 0.75f * focus;
        float rate = turnover * (1 + supply) / (binding + supply);
        float heat = (temperature - Temperature) / 20;
        float acidity = (ph - Ph) / 1.2f;
        float match = 1 / (1 + heat * heat + acidity * acidity);
        return Catalysis * rate * (1 + Local / (float)MaxFocus * (0.65f * match - 0.4f));
    }

    public float Factor(BioProcess process, IBiomeConditions biome)
    {
        if (Local == 0 && Bias == 0)
            return Catalysis;

        // Use the limiting external substrate. Cloud amount times density estimates patch
        // supply. Actual consumption is still constrained by the compounds the cell holds.
        float supply = float.MaxValue;
        if (Bias != 0)
        {
            foreach (var (input, demand) in process.Inputs)
            {
                if (input.ID is Compound.ATP or Compound.Temperature ||
                    !biome.TryGetCompound(input.ID, CompoundAmountType.Biome, out var available))
                {
                    continue;
                }

                float amount = input.IsEnvironmental ? available.Ambient / Math.Max(0.001f, demand) :
                    available.Density * available.Amount / 5;
                supply = Math.Min(supply, Math.Max(0, amount));
            }
        }

        // At this crossover both strategies have the same rate.
        return Performance(supply == float.MaxValue ? 8.0f / 7 : supply, PatchTemperature(biome), biome.Ph);
    }
}
