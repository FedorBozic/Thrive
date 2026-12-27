namespace AutoEvo;

using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using ThriveScriptsShared;

/// <summary>
///   Game pacing and physiological assumptions shared by the game, predictions and laboratory.
///   The rules belong to the registry, independent of the archive of an individual world.
/// </summary>
internal sealed class CladeRules
{
    public bool Enabled { get; init; }
    public double SecondsPerDay { get; init; }
    public double ReproductionATPPerUnit { get; init; }
    public double MinimumTolerance { get; init; }
    public int DivergenceThreshold { get; init; }
    public double OverflowProbability { get; init; }
    public ForagingRules Foraging { get; init; } = new();

    [JsonIgnore]
    public Dictionary<string, EcologicalNiche> Niches { get; set; } = new();

    [JsonIgnore]
    public EvolutionaryStrategies Strategies { get; set; } = new();

    public static CladeRules? For(GameWorld world)
    {
        if (SimulationParameters.Instance.AutoEvoConfiguration is not PredefinedAutoEvoConfiguration
            { CladeFlux.Enabled: true } configuration)
        {
            return null;
        }

        // Later stages still use organism counts and the original population model.
        return world.Map.FindAllSpeciesWithPopulation().All(s => s is MicrobeSpecies) ?
            configuration.CladeFlux : null;
    }

    public static int Divergence(MicrobeSpecies parent, MicrobeSpecies child)
    {
        // Expression, continuous size changes and copies of the same organelle do not split a clade.
        int points = parent.Morphology.Form == child.Morphology.Form ? 0 : 1;
        if (parent.IsBacteria != child.IsBacteria || (parent.ColonySize > 1) != (child.ColonySize > 1))
            points += 2;

        if (parent.MembraneType != child.MembraneType)
            ++points;

        // Gaining transport or extracellular digestion counts once. Subsequent slider changes do not.
        if ((parent.Morphology.OrganicShare > 0) != (child.Morphology.OrganicShare > 0))
            ++points;
        if ((parent.Morphology.HydrolaseShare > 0) != (child.Morphology.HydrolaseShare > 0))
            ++points;

        var systems = new HashSet<OrganelleDefinition>();
        foreach (var organelle in parent.Organelles)
            systems.Add(organelle.Definition);

        var changed = new HashSet<OrganelleDefinition>();
        foreach (var organelle in child.Organelles)
            changed.Add(organelle.Definition);

        systems.SymmetricExceptWith(changed);
        return points + systems.Count;
    }

    public bool CanSplit(CladeBudget parent, CladeBudget child)
    {
        if (parent.Design is not MicrobeSpecies ancestor || child.Design is not MicrobeSpecies descendant)
            return parent.Design.GetType() != child.Design.GetType();

        int points = Divergence(ancestor, descendant);
        if (points > 0 && child.Niches.Except(parent.Niches).Any())
            ++points;

        return points >= DivergenceThreshold;
    }

    public void Check(string name)
    {
        if (!Enabled)
            return;

        if (!(SecondsPerDay > 0 && double.IsFinite(SecondsPerDay)) ||
            !(ReproductionATPPerUnit > 0 && double.IsFinite(ReproductionATPPerUnit)) ||
            MinimumTolerance is not (>= 0 and <= 1) || OverflowProbability is not (>= 0 and <= 1) ||
            DivergenceThreshold < 1 || Niches.Count == 0 || Niches.Values.Any(n => n == null))
        {
            throw new InvalidRegistryDataException(name, nameof(CladeRules), "Invalid clade flux settings");
        }

        if (Foraging == null || !Foraging.Valid())
            throw new InvalidRegistryDataException(name, nameof(CladeRules), "Invalid foraging settings");

        Strategies.Check(name);
        foreach (var (id, niche) in Niches)
            niche.Check(id);
    }
}
