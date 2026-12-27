using System;
using System.Linq;

/// <summary>
///   Shared starting designs for live tide pool trials and their Auto-Evo counterparts.
///   The controller, AI relatives and census must all use the same inherited behaviour.
/// </summary>
internal readonly record struct ForagingTrial(ForagingStrategy Strategy, bool Equipped, int Bias)
{
    public static ForagingTrial FromName(string name)
    {
        return name switch
        {
            "trace" => new(ForagingStrategy.Drift, false, -3),
            "mixed" => new(ForagingStrategy.Drift, false, 3),
            "signal" => new(ForagingStrategy.FollowSignal, true, 3),
            "wait" => new(ForagingStrategy.Depletion, true, 3),
            "hybrid" => new(ForagingStrategy.Hybrid, true, 3),

            // The two equipment controls start with ordinary roaming and evolve freely.
            "PhotoBare" => new(ForagingStrategy.Generalist, false, 3),
            "PhotoEquipped" => new(ForagingStrategy.Generalist, true, 3),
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
            AmmoniaBias = Bias, PhosphateBias = -3, OtherNutrientBias = Bias,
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
            cell.Morphology.AmmoniaBias != Bias || cell.Morphology.PhosphateBias != -3 ||
            cell.Morphology.OtherNutrientBias != Bias)
        {
            throw new InvalidOperationException($"Trial cell no longer matches the {Strategy} design");
        }
    }
}
