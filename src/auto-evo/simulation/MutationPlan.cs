namespace AutoEvo;

using System;
using System.Linq;
using Newtonsoft.Json;

/// <summary>
///   One mutation or a bounded sequence of operations sharing the same MP budget.
///   A required step that cannot be performed discards the entire proposal.
/// </summary>
[JsonObject(MissingMemberHandling = MissingMemberHandling.Error)]
internal sealed class MutationPlan
{
    public enum Operation
    {
        Invalid,
        Sequence,
        AcquireSystem,
        HorizontalTransfer,
        IncreaseExpression,
        DecreaseExpression,
        ImproveEfficiency,
        RepairATPDeficit,
        AdjustTolerance,
        AdjustActivity,
        ReduceActivity,
        IncreaseAggression,
        IncreaseOrganicTransport,
        IncreaseHydrolases,
        ChangeMorphology,
        ChangeMembrane,
        ChangeColonySize,
        GrowForPrey,
        ImproveMovement,
        AdjustPili,
        AdjustWallThickness,
        AdjustInjector,
        RemoveSystem,
        ChangeForaging,
        TuneReceptor,
        AdjustPermeability,
        AdjustPhPreference,
    }

    public Operation Type { get; init; }
    public string? System { get; init; }
    public ForagingStrategy? Strategy { get; init; }
    public string? ReceptorUpgrade { get; init; }
    public int AmmoniaCaptureStep { get; init; }
    public int PhosphateCaptureStep { get; init; }
    public double Weight { get; init; } = 1;
    public bool Optional { get; init; }
    public MutationPlan[] Steps { get; init; } = [];

    public static bool Valid(MutationPlan[] plans)
    {
        return plans is { Length: > 0 } && plans.All(p => p != null && p.Validate(false));
    }

    private bool Validate(bool step)
    {
        if (Type == Operation.Invalid || !Enum.IsDefined(Type) || Steps == null ||
            !(Weight > 0 && double.IsFinite(Weight)) || (step ? Weight != 1 : Optional))
        {
            return false;
        }

        bool tunesTransport = AmmoniaCaptureStep != 0 || PhosphateCaptureStep != 0;
        if (Type == Operation.TuneReceptor)
        {
            return System == null && Steps.Length == 0 && Strategy == null && !tunesTransport &&
                ReceptorUpgrade is Constants.ORGANELLE_UPGRADE_SPECIAL_NONE or "ammonia" &&
                SimulationParameters.Instance.GetOrganelleType("chemoreceptor").AvailableUpgrades
                    .ContainsKey(ReceptorUpgrade);
        }

        if (ReceptorUpgrade != null)
            return false;

        if (Type == Operation.ChangeForaging)
        {
            if (System != null || Steps.Length != 0)
                return false;

            // Change one nutrient by one level without also changing the inherited swimming policy.
            if (Strategy is { } strategy)
                return !tunesTransport && Enum.IsDefined(strategy);

            return (AmmoniaCaptureStep, PhosphateCaptureStep) is (-1 or 1, 0) or (0, -1 or 1);
        }

        if (Strategy != null || tunesTransport)
            return false;

        if (Type == Operation.Sequence)
        {
            return !step && System == null && Steps.Length >= 2 &&
                Steps.All(s => s != null && s.Validate(true)) && Steps.Any(s => !s.Optional);
        }

        if (Steps.Length != 0)
            return false;

        if (System == null)
            return true;

        var parameters = SimulationParameters.Instance;
        if (!parameters.DoesOrganelleExist(System))
            return false;

        var definition = parameters.GetOrganelleType(System);
        return Type switch
        {
            Operation.AcquireSystem => true,
            Operation.IncreaseExpression or Operation.DecreaseExpression =>
                definition.Sliders.Values.Any(s => s.Effect == OrganelleSlider.Kind.Expression),
            Operation.ImproveEfficiency => definition.Sliders.Values.Any(s => s.Effect == OrganelleSlider.Kind.Yield),
            _ => false,
        };
    }
}
