using System;
using Newtonsoft.Json;

/// <summary>
///   Inherited decisions during routine bacterial foraging. Generalist retains the ordinary
///   run and tumble AI. Threats, mate calls, hunting and habitat boundaries have their own rules.
/// </summary>
internal enum ForagingStrategy
{
    Generalist,
    Drift,
    FollowSignal,
    Depletion,
    Hybrid,
}

/// <summary>
///   Live thresholds and the corresponding population estimates from CladeFlux.Foraging.
///   Concentrations are fractions of normal local water, times are gameplay seconds.
/// </summary>
[JsonObject(MissingMemberHandling = MissingMemberHandling.Error)]
internal sealed class ForagingRules
{
    public double LeaveBelow { get; init; }
    public double SettleAt { get; init; }
    public double ApproachBelow { get; init; }
    public double MinimumGain { get; init; }
    public float Thrust { get; init; }
    public float MinimumATP { get; init; }
    public float StopDistance { get; init; }
    public float FirstReviewSeconds { get; init; }
    public float ReviewSeconds { get; init; }
    public float MaximumSearchSeconds { get; init; }
    public float HealthReserve { get; init; }
    public float ATPReserve { get; init; }
    public float NearDivision { get; init; }
    public float MinimumProgress { get; init; }
    public float SignalDuty { get; init; }
    public float SearchDuty { get; init; }
    public float EarlyDuty { get; init; }
    public double SignalRecovery { get; init; }
    public double SearchRecovery { get; init; }
    public double EarlyRecovery { get; init; }

    public static ForagingStrategy Effective(MicrobeSpecies cell, ForagingStrategy strategy)
    {
        if (!cell.IsBacteria || strategy == ForagingStrategy.Generalist)
            return ForagingStrategy.Generalist;

        if (strategy == ForagingStrategy.Drift || !CanSwim(cell))
            return ForagingStrategy.Drift;

        return WithReceptor(strategy, Chemoreception.Target(cell.Organelles.Organelles));
    }

    public static bool CanSwim(MicrobeSpecies cell)
    {
        if (cell.Behaviour.Activity < Constants.SESSILE_ACTIVITY_THRESHOLD)
            return false;

        bool swimmer = cell.Morphology.StrokeStrength > 0;
        for (int i = 0; !swimmer && i < cell.Organelles.Count; ++i)
            swimmer = cell.Organelles[i].Definition.HasMovementComponent;

        return swimmer;
    }

    public static ForagingStrategy WithReceptor(ForagingStrategy strategy, Compound target)
    {
        // Losing the receptor still permits unguided relocation. A follower has no such search.
        if (target is not (Compound.Ammonia or Compound.Phosphates))
            return strategy == ForagingStrategy.FollowSignal ? ForagingStrategy.Drift : ForagingStrategy.Depletion;

        return strategy;
    }

    public bool Valid()
    {
        return LeaveBelow > 0 && LeaveBelow < SettleAt && SettleAt < ApproachBelow && ApproachBelow <= 1 &&
            MinimumGain is > 0 and <= 1 && Thrust is > 0 and <= 1 && MinimumATP >= 0 && float.IsFinite(MinimumATP) &&
            StopDistance is >= 0 and < Chemoreception.Range && ReviewSeconds > 0 &&
            FirstReviewSeconds >= 2 * ReviewSeconds && MaximumSearchSeconds >= FirstReviewSeconds &&
            float.IsFinite(MaximumSearchSeconds) && HealthReserve is > 0 and <= 1 && ATPReserve >= 0 &&
            ATPReserve <= MinimumATP && NearDivision is > 0 and <= 1 && MinimumProgress is > 0 and <= 1 &&
            SignalDuty is > 0 and <= 1 && SearchDuty is > 0 and <= 1 && EarlyDuty is > 0 and <= 1 &&
            SignalRecovery is > 0 and <= 1 && SearchRecovery is > 0 and <= 1 && EarlyRecovery is > 0 and <= 1;
    }
}
