using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using ThriveScriptsShared;

/// <summary>
///   One named source of dissolved compounds. Its rates describe the whole patch.
///   Physical sources also define local conditions for evolution. Several habitats can share
///   one field of outlets in the play area.
/// </summary>
internal sealed class Microbiome
{
    [JsonRequired]
    public Dictionary<Compound, double> InputsPerDay { get; init; } = null!;

    public bool? WhenSpring { get; init; }
    public bool AbstractOnly { get; init; }
    public bool FixedInPlace { get; init; } = true;
    public bool AtChimneys { get; init; }
    public HashSet<string>? OutletVariants { get; init; }
    public double SourcesPerScreen { get; init; }
    public double RenewalPerDay { get; init; }
    public double FocusedFraction { get; init; }
    public float? Temperature { get; init; }
    public float? Ph { get; init; }
    public HashSet<Compound>? PlayAreaBackground { get; init; }

    [JsonIgnore]
    public double EvolutionArea => AbstractOnly ? 0 : SourcesPerScreen / 100;

    [JsonIgnore]
    public double Focus => AbstractOnly ? 0 : FocusedFraction;

    [JsonIgnore]
    public float Spacing => (float)Math.Sqrt(MicrobeSpawner.ReferenceArea / SourcesPerScreen);

    public static double MixingCoverage(double mixing)
    {
        double reference = SimulationParameters.Instance.MarineChemistry.ReferenceMixingPerDay;
        return 0.5 + mixing / (mixing + reference);
    }

    public static void CheckConditions(string biome, string name, float? temperature, float? ph)
    {
        if ((temperature is { } degrees && (!float.IsFinite(degrees) || degrees <= -273.15f)) ||
            (ph is { } acidity && (!float.IsFinite(acidity) || acidity is < 0 or > 14)))
        {
            throw new InvalidRegistryDataException(biome, nameof(Microbiome), $"{name}: invalid temperature or pH");
        }
    }

    public void Check(string biome, string name)
    {
        if (string.IsNullOrWhiteSpace(name) || InputsPerDay == null || InputsPerDay.Count == 0)
            throw Invalid("Each source needs a name and compound inputs");

        CheckConditions(biome, name, Temperature, Ph);
        if (PlayAreaBackground != null && !PlayAreaBackground.IsSubsetOf(InputsPerDay.Keys))
            throw Invalid("Background compounds must be present in the source");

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

        if (OutletVariants != null && (!AtChimneys || AbstractOnly || OutletVariants.Count == 0 ||
                OutletVariants.Any(string.IsNullOrWhiteSpace)))
        {
            throw Invalid("Outlet variants require a shared physical outlet field and non-empty names");
        }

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
        return Math.Sqrt(Focus * RenewalPerDay) * MixingCoverage(mixing);
    }
}
