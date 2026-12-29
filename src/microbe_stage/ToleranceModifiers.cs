using System.Collections.Generic;
using static ProcessModifierFunctions;

/// <summary>
///   Converts already calculated tolerance scores into cell-wide effects. Keep effects in the same order
///   within each target so live cells, the editor and Auto-Evo have identical rounding.
/// </summary>
public sealed class ToleranceModifiers
{
    private readonly ScoreResponse temperatureSpeed;
    private readonly ScoreResponse temperatureHealth;
    private readonly InverseScore temperatureOsmoregulation;
    private readonly ThermalLeakage temperaturePermeability;
    private readonly ScoreResponse pressureSpeed;
    private readonly ScoreResponse pressureHealth;
    private readonly InverseScore pressureOsmoregulation;
    private readonly ScoreResponse oxygenSpeed;
    private readonly ScoreResponse oxygenHealth;
    private readonly CappedCost oxygenResistanceCost;
    private readonly ScoreResponse uvSpeed;
    private readonly ScoreResponse uvHealth;
    private readonly CappedCost uvResistanceCost;

    internal ToleranceModifiers(ProcessModifierRegistry.Bindings bindings)
    {
        temperatureSpeed = bindings.Bind<ScoreResponse>("temperatureSpeed",
            ProcessModifierSource.TemperatureScore, ProcessModifierTarget.ProcessSpeed,
            expectedFunction: ProcessModifierFunction.ScoreWithBonus);
        temperatureHealth = bindings.Bind<ScoreResponse>("temperatureHealth",
            ProcessModifierSource.TemperatureScore, ProcessModifierTarget.Health,
            expectedFunction: ProcessModifierFunction.ScoreFloor);
        temperatureOsmoregulation = bindings.Bind<InverseScore>("temperatureOsmoregulation",
            ProcessModifierSource.TemperatureScore, ProcessModifierTarget.Osmoregulation);
        temperaturePermeability = bindings.Bind<ThermalLeakage>("temperaturePermeability",
            ProcessModifierSource.DegreesOutsideTolerance, ProcessModifierTarget.IonLeakage);
        pressureSpeed = bindings.Bind<ScoreResponse>("pressureSpeed",
            ProcessModifierSource.PressureScore, ProcessModifierTarget.ProcessSpeed,
            expectedFunction: ProcessModifierFunction.ScoreFloor);
        pressureHealth = bindings.Bind<ScoreResponse>("pressureHealth",
            ProcessModifierSource.PressureScore, ProcessModifierTarget.Health,
            expectedFunction: ProcessModifierFunction.ScoreWithBonus);
        pressureOsmoregulation = bindings.Bind<InverseScore>("pressureOsmoregulation",
            ProcessModifierSource.PressureScore, ProcessModifierTarget.Osmoregulation);
        oxygenSpeed = bindings.Bind<ScoreResponse>("oxygenSpeed",
            ProcessModifierSource.OxygenScore, ProcessModifierTarget.ProcessSpeed,
            expectedFunction: ProcessModifierFunction.ScoreFloor);
        oxygenHealth = bindings.Bind<ScoreResponse>("oxygenHealth",
            ProcessModifierSource.OxygenScore, ProcessModifierTarget.Health,
            expectedFunction: ProcessModifierFunction.ScoreFloor);
        oxygenResistanceCost = bindings.Bind<CappedCost>("oxygenResistanceCost",
            ProcessModifierSource.OxygenResistance, ProcessModifierTarget.ResistanceUpkeep,
            ProcessModifierOperation.Add);
        uvSpeed = bindings.Bind<ScoreResponse>("uvSpeed",
            ProcessModifierSource.UVScore, ProcessModifierTarget.ProcessSpeed,
            expectedFunction: ProcessModifierFunction.ScoreFloor);
        uvHealth = bindings.Bind<ScoreResponse>("uvHealth",
            ProcessModifierSource.UVScore, ProcessModifierTarget.Health,
            expectedFunction: ProcessModifierFunction.ScoreFloor);
        uvResistanceCost = bindings.Bind<CappedCost>("uvResistanceCost",
            ProcessModifierSource.UVResistance, ProcessModifierTarget.ResistanceUpkeep,
            ProcessModifierOperation.Add);
    }

    /// <summary>
    ///   Appends one row per target and stressor when inspecting a cell. The resistance slider costs
    ///   are added together separately from the multiplier for environmental stress.
    /// </summary>
    public ResolvedMicrobeTolerances Resolve(in ToleranceResult scores, List<ProcessModifierEffect>? effects = null)
    {
        return new ResolvedMicrobeTolerances
        {
            ProcessSpeedModifier = temperatureSpeed.Evaluate(scores.TemperatureScore, effects) *
                pressureSpeed.Evaluate(scores.PressureScore, effects) *
                oxygenSpeed.Evaluate(scores.OxygenScore, effects) * uvSpeed.Evaluate(scores.UVScore, effects),
            HealthModifier = temperatureHealth.Evaluate(scores.TemperatureScore, effects) *
                pressureHealth.Evaluate(scores.PressureScore, effects) *
                oxygenHealth.Evaluate(scores.OxygenScore, effects) * uvHealth.Evaluate(scores.UVScore, effects),

            // The old whole-cell response still applies to layouts without a bacterial leakage budget.
            PreferredPh = scores.PreferredPh,
            BacterialTemperature = scores.BacterialTemperature,
            ExcessPermeability = ExcessPermeability(scores.BacterialTemperature, effects),
            OsmoregulationModifier = (scores.BacterialTemperature.HasValue ? 1 :
                temperatureOsmoregulation.Evaluate((float)scores.TemperatureScore, effects)) *
                pressureOsmoregulation.Evaluate((float)scores.PressureScore, effects),
            SliderOsmoregulationAdditionalModifier =
                ResistanceCost(scores.OxygenResistance, scores.UVResistance, effects),
        };
    }

    public float ExcessPermeability(MembraneTemperature? temperature, List<ProcessModifierEffect>? effects = null)
    {
        return temperature is { } band ? temperaturePermeability.Excess(band.DegreesOutsideTolerance, effects) : 0;
    }

    public float ResistanceCost(float oxygen, float uv, List<ProcessModifierEffect>? effects = null)
    {
        return oxygenResistanceCost.Evaluate(oxygen, effects) + uvResistanceCost.Evaluate(uv, effects);
    }
}
