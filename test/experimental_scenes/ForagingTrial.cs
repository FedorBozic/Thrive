using System;
using System.Linq;

/// <summary>
///   Shared starting designs for live tide pool trials and their Auto-Evo counterparts.
///   The controller, AI relatives and census must all use the same inherited behaviour.
/// </summary>
internal readonly record struct ForagingTrial(ForagingStrategy Strategy, bool Equipped, int AmmoniaCapture)
{
    public static ForagingTrial FromName(string name)
    {
        return name switch
        {
            // The trace reference specialises in both solutes. The other designs target scarce phosphate.
            "trace" => new(ForagingStrategy.Drift, false, NutrientUptake.MaximumCapture),
            "mixed" => new(ForagingStrategy.Drift, false, 0),
            "signal" => new(ForagingStrategy.FollowSignal, true, 0),
            "wait" => new(ForagingStrategy.Depletion, true, 0),
            "hybrid" => new(ForagingStrategy.Hybrid, true, 0),

            // The two equipment controls start with ordinary roaming and evolve freely.
            "PhotoBare" => new(ForagingStrategy.Generalist, false, 0),
            "PhotoEquipped" => new(ForagingStrategy.Generalist, true, 0),
            _ => throw new ArgumentOutOfRangeException(nameof(name)),
        };
    }

    public void Configure(MicrobeSpecies cell)
    {
        cell.Organelles.Remove(cell.Organelles.Single(o => o.Definition.InternalName == "acetogenesis"));
        Add("photoferrotrophy");
        if (Equipped)
        {
            Add("flagellum");
            Add("chemoreceptor");
        }

        cell.Morphology = cell.Morphology with
        {
            AmmoniaCapture = AmmoniaCapture,
            PhosphateCapture = NutrientUptake.MaximumCapture,
        };
        cell.Foraging = Strategy;
        cell.OnEdited();
        Verify(cell);

        void Add(string name)
        {
            var system = new OrganelleTemplate(SimulationParameters.Instance.GetOrganelleType(name), default, 0);
            if (!BacterialSystemLayout.FindSpace(cell.Organelles, system))
                throw new InvalidOperationException($"Unable to place {name} in the trial cell");

            cell.Organelles.Add(system);
        }
    }

    // Only check fixed references and the unedited player. Wild descendants can change their strategy.
    public void Verify(MicrobeSpecies cell)
    {
        if (cell.Foraging != Strategy || ForagingRules.Effective(cell, cell.Foraging) != Strategy ||
            cell.Morphology.AmmoniaCapture != AmmoniaCapture ||
            cell.Morphology.PhosphateCapture != NutrientUptake.MaximumCapture)
        {
            throw new InvalidOperationException($"Trial cell no longer matches the {Strategy} design");
        }
    }
}
