using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using ThriveScriptsShared;

/// <summary>
///   One named source of dissolved compounds. Its rates describe the whole patch.
///   Every point in a physical source carries the same mixture.
/// </summary>
internal sealed class Microbiome
{
    [JsonRequired]
    public Dictionary<Compound, double> InputsPerDay { get; init; } = null!;

    public bool? WhenSpring { get; init; }
    public bool AbstractOnly { get; init; }
    public bool FixedInPlace { get; init; } = true;
    public bool AtChimneys { get; init; }
    public double SourcesPerScreen { get; init; }
    public double RenewalPerDay { get; init; }
    public double FocusedFraction { get; init; }

    [JsonIgnore]
    public double Focus => AbstractOnly ? 0 : FocusedFraction;

    [JsonIgnore]
    public float Spacing => (float)Math.Sqrt(MicrobeSpawner.ReferenceArea / SourcesPerScreen);

    public void Check(string biome, string name)
    {
        if (string.IsNullOrWhiteSpace(name) || InputsPerDay == null || InputsPerDay.Count == 0)
            throw Invalid("Each source needs a name and compound inputs");

        foreach (var (compound, amount) in InputsPerDay)
        {
            if (compound is not (Compound.Hydrogen or Compound.Iron or Compound.Hydrogensulfide or
                Compound.Ammonia or Compound.Phosphates) || !double.IsFinite(amount) || amount < 0)
            {
                throw Invalid($"Unsupported compound or invalid input for {compound}");
            }
        }

        if (!double.IsFinite(RenewalPerDay) || RenewalPerDay is < 0 or > 1 ||
            !double.IsFinite(FocusedFraction) || FocusedFraction is < 0 or > 1)
        {
            throw Invalid("RenewalPerDay and FocusedFraction must be between zero and one");
        }

        if (!double.IsFinite(SourcesPerScreen) || SourcesPerScreen < 0 ||
            (!AbstractOnly && (SourcesPerScreen <= 0 || Spacing < 1 || !float.IsFinite(Spacing) ||
                RenewalPerDay <= 0 || FocusedFraction <= 0)))
        {
            throw Invalid("Physical sources need positive density, renewal and focus with resolvable spacing");
        }

        if (WhenSpring.HasValue && biome != "tidepool")
            throw Invalid("Spring selection requires the tide pool biome");

        if (AtChimneys && biome != "aavolcanic_vent")
            throw Invalid("Chimney placement requires the volcanic vent biome");

        InvalidRegistryDataException Invalid(string message)
        {
            return new InvalidRegistryDataException(biome, nameof(Microbiome), $"{name}: {message}");
        }
    }

    public double Input(Compound compound)
    {
        return InputsPerDay.GetValueOrDefault(compound);
    }

    public double Coverage(double mixing)
    {
        var chemistry = SimulationParameters.Instance.MarineChemistry;
        return Math.Sqrt(Focus * RenewalPerDay) * (0.5 + mixing / (mixing + chemistry.ReferenceMixingPerDay));
    }
}
