namespace AutoEvo;

using System;
using System.Linq;
using Newtonsoft.Json;
using ThriveScriptsShared;

/// <summary>
///   Draw a category, then a plan within that category. Unavailable categories release their
///   share of the search budget. These weights never enter the reproductive fitness calculation.
/// </summary>
[JsonObject(MissingMemberHandling = MissingMemberHandling.Error)]
internal sealed class EvolutionaryStrategies
{
    public int AttemptsPerClade { get; init; }
    public int MaxAttemptsPerPatch { get; init; }
    public int ShortlistSize { get; init; }
    public double UniversalWeight { get; init; }
    public double SpecialisationWeight { get; init; }
    public double ExpansionWeight { get; init; }
    public double ExplorationWeight { get; init; }
    public double VacancyBoost { get; init; }
    public int ATPRepairRounds { get; init; }
    public MutationPlan[] ATPRepairs { get; init; } = [];
    public MutationPlan[] Universal { get; init; } = [];
    public MutationPlan[] Exploration { get; init; } = [];

    public void Check(string name)
    {
        double[] weights = [UniversalWeight, SpecialisationWeight, ExpansionWeight, ExplorationWeight];
        if (AttemptsPerClade < 1 || MaxAttemptsPerPatch < 1 || ShortlistSize < 1 ||
            weights.Any(w => w < 0 || !double.IsFinite(w)) || !(weights.Sum() > 0) ||
            VacancyBoost < 0 || !double.IsFinite(VacancyBoost) ||
            ATPRepairRounds is < 0 or > 10 || (ATPRepairRounds > 0 && (!MutationPlan.Valid(ATPRepairs) ||
                ATPRepairs.Any(p => p.Weight != 1 || p.Type == MutationPlan.Operation.Sequence))) ||
            !MutationPlan.Valid(Universal) || !MutationPlan.Valid(Exploration))
        {
            throw new InvalidRegistryDataException(name, nameof(EvolutionaryStrategies), "Invalid mutation settings");
        }
    }
}
