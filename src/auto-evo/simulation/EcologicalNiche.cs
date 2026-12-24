namespace AutoEvo;

using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using ThriveScriptsShared;

/// <summary>
///   A local role used to pace diversification. Energy shares describe a clade's own diet after
///   competition. Overlapping roles never add energy or create additional resource claims.
/// </summary>
[JsonObject(MissingMemberHandling = MissingMemberHandling.Error)]
internal sealed class EcologicalNiche
{
    public enum Source
    {
        Other,
        Glucose,
        Acetogenesis,
        SulfurChemotrophy,
        IronChemotrophy,
        OxygenicPhotosynthesis,
        Photoferrotrophy,
        SulfidePhototrophy,
        Thermosynthesis,
        Radiotrophy,
        DissolvedOrganics,
        ParticulateOrganics,
        Prey,
    }

    public int Minimum { get; init; }
    public int PerDecade { get; init; }
    public double Priority { get; init; } = 1;
    public Conditions Criteria { get; init; } = new();
    public MutationPlan[] Strategies { get; init; } = [];

    public static Source Classify(ResourceSupply supply, Compound donor)
    {
        if (supply.IsPrey)
            return Source.Prey;

        if (supply.Organic is DissolvedOrganicPressure)
            return Source.DissolvedOrganics;

        if (supply.Organic is ParticulateOrganicPressure)
            return Source.ParticulateOrganics;

        // A coupled light/donor route earns one award. The donor distinguishes the photosystem.
        return supply.Compound switch
        {
            Compound.Sunlight when donor == Compound.Iron => Source.Photoferrotrophy,
            Compound.Sunlight when donor == Compound.Hydrogensulfide => Source.SulfidePhototrophy,
            Compound.Sunlight when donor == Compound.Invalid => Source.OxygenicPhotosynthesis,
            Compound.Hydrogen => Source.Acetogenesis,
            Compound.Hydrogensulfide => Source.SulfurChemotrophy,
            Compound.Iron => Source.IronChemotrophy,
            Compound.Temperature => Source.Thermosynthesis,
            Compound.Radiation => Source.Radiotrophy,
            Compound.Glucose => Source.Glucose,
            _ => Source.Other,
        };
    }

    public int Target(double density)
    {
        return Minimum + PerDecade * (int)Math.Floor(Math.Log10(Math.Max(1, density)));
    }

    public void Check(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || Minimum < 0 || PerDecade < 0 ||
            !(Priority > 0 && double.IsFinite(Priority)) || Criteria == null || !Criteria.Valid() ||
            !MutationPlan.Valid(Strategies))
        {
            throw new InvalidRegistryDataException(name, nameof(EcologicalNiche),
                "Invalid niche settings or strategies");
        }
    }

    [JsonObject(MissingMemberHandling = MissingMemberHandling.Error)]
    internal sealed class Conditions
    {
        public EnergyShare[] EnergyShares { get; init; } = [];
        public double MinimumVolume { get; init; }
        public double MaximumVolume { get; init; } = double.MaxValue;
        public int MinimumColonySize { get; init; } = 1;
        public int MaximumColonySize { get; init; } = int.MaxValue;
        public BacterialForm[] Forms { get; init; } = [];
        public string[] RequiredSystems { get; init; } = [];
        public string[] ForbiddenSystems { get; init; } = [];
        public double MinimumSpeed { get; init; }
        public double MinimumAggression { get; init; }

        public bool Matches(MicrobeSpecies cell, Dictionary<Source, double> energy, double total,
            BiomeConditions? biome = null)
        {
            if (total <= 0)
                return false;

            foreach (var share in EnergyShares)
            {
                if (!share.Matches(energy, total))
                    return false;
            }

            return cell.Morphology.RelativeVolume >= MinimumVolume && cell.Morphology.RelativeVolume <= MaximumVolume &&
                cell.ColonySize >= MinimumColonySize && cell.ColonySize <= MaximumColonySize &&
                (Forms.Length == 0 || Forms.Contains(cell.Morphology.Form)) &&
                (MinimumSpeed == 0 || (biome == null ? cell.BaseSpeed :
                    SurfaceActivity.Estimate(cell, biome).Speed(cell.BaseSpeed)) >= MinimumSpeed) &&
                cell.Behaviour.Aggression >= MinimumAggression * Constants.MAX_SPECIES_AGGRESSION &&
                RequiredSystems.All(HasSystem) && !ForbiddenSystems.Any(HasSystem);

            bool HasSystem(string system)
            {
                return cell.Organelles.Any(o => o.Definition.InternalName == system);
            }
        }

        public bool Valid()
        {
            return EnergyShares is { Length: > 0 } && EnergyShares.All(s => s != null && s.Valid()) &&
                MinimumVolume >= 0 && MaximumVolume >= MinimumVolume && double.IsFinite(MaximumVolume) &&
                MinimumColonySize >= 1 && MaximumColonySize >= MinimumColonySize &&
                MinimumSpeed >= 0 && double.IsFinite(MinimumSpeed) && MinimumAggression is >= 0 and <= 1 &&
                Forms != null && Forms.All(form => Enum.IsDefined(form)) &&
                RequiredSystems != null && ForbiddenSystems != null &&
                !RequiredSystems.Intersect(ForbiddenSystems).Any() &&
                RequiredSystems.Concat(ForbiddenSystems).All(s => !string.IsNullOrEmpty(s) &&
                    SimulationParameters.Instance.DoesOrganelleExist(s));
        }
    }

    [JsonObject(MissingMemberHandling = MissingMemberHandling.Error)]
    internal sealed class EnergyShare
    {
        public Source[] Sources { get; init; } = [];
        public double Minimum { get; init; }
        public double Maximum { get; init; } = 1;

        public bool Matches(Dictionary<Source, double> energy, double total)
        {
            double amount = 0;
            foreach (var source in Sources)
                amount += energy.GetValueOrDefault(source);

            return amount >= Minimum * total && (Maximum == 1 || amount <= Maximum * total);
        }

        public bool Valid()
        {
            return Minimum > 0 && Maximum >= Minimum && Maximum <= 1 && Sources is { Length: > 0 } &&
                Sources.All(s => Enum.IsDefined(s)) && Sources.Distinct().Count() == Sources.Length;
        }
    }
}
