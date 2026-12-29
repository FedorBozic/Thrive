using System;
using System.Collections.Generic;
using ThriveScriptsShared;

/// <summary>
///   Coefficients are bound once when the registry loads. Evaluate in single precision, in simulation order.
/// </summary>
internal static class ProcessModifierFunctions
{
    // Only the loader uses this dispatch. The simulation calls the resolved value types directly.
    public static object Resolve(ProcessModifierDefinition definition)
    {
        var parameters = new Dictionary<string, float>(definition.Parameters);
        object curve;
        switch (definition.Function)
        {
            case ProcessModifierFunction.NormalizedSaturation:
                curve = new NormalizedSaturation(definition, Read("HalfSaturation"));
                break;
            case ProcessModifierFunction.SaturatingBonus:
                curve = new SaturatingBonus(definition, Read("MaximumBonus"), Read("HalfSaturation"));
                break;
            case ProcessModifierFunction.ScoreFloor:
            case ProcessModifierFunction.ScoreWithBonus:
            {
                float minimum = Read("Minimum");
                float bonus = definition.Function == ProcessModifierFunction.ScoreWithBonus ? Read("BonusFloor") : 1;
                if (minimum > 1 || bonus < 1)
                    throw Invalid("Expected a penalty floor at or below one and a bonus floor at or above one");

                curve = new ScoreResponse(definition, minimum, bonus);
                break;
            }

            case ProcessModifierFunction.ThermalLeakage:
                curve = new ThermalLeakage(definition, Read("HotPerDegree"), Read("ColdPerDegree"),
                    Read("MaximumDegrees"));
                break;
            case ProcessModifierFunction.InverseScore:
            {
                float maximum = Read("Maximum");
                if (maximum < 1)
                    throw Invalid("The maximum cost must be at least one");

                curve = new InverseScore(definition, maximum);
                break;
            }

            case ProcessModifierFunction.CappedCost:
                curve = new CappedCost(definition, Read("Cost"), Read("Maximum"));
                break;
            case ProcessModifierFunction.SpectralYield:
                curve = new PigmentResponse(definition, Read);
                break;
            case ProcessModifierFunction.ThermalOptimum:
                curve = new ThermalOptimum(definition, Read("Optimum"));
                break;
            case ProcessModifierFunction.Inhibition:
                curve = new Inhibition(definition, Read("HalfSaturation"));
                break;
            case ProcessModifierFunction.SaturatingFraction:
                curve = new SaturatingFraction(definition, Read("HalfSaturation"));
                break;
            case ProcessModifierFunction.Availability:
            case ProcessModifierFunction.InputRatio:
                curve = definition;
                break;
            default:
                throw Invalid("Unknown function");
        }

        if (parameters.Count != 0)
            throw Invalid("Unexpected parameters " + string.Join(", ", parameters.Keys));

        return curve;

        float Read(string name)
        {
            if (!parameters.Remove(name, out float value))
                throw Invalid("Missing parameter " + name);

            return value;
        }

        InvalidRegistryDataException Invalid(string message)
        {
            return new InvalidRegistryDataException(definition.InternalName,
                nameof(ProcessModifierDefinition), message);
        }
    }

    public readonly record struct ScoreResponse(ProcessModifierDefinition Definition, float Minimum, float BonusFloor)
    {
        public float Evaluate(double score, List<ProcessModifierEffect>? effects)
        {
            // The original penalty uses a float, but the perfect adaptation check uses the full score.
            // Even a tiny positive difference above one can qualify for the minimum bonus.
            float input = (float)score;
            float factor = 1;
            if (input < 1)
            {
                factor = Math.Max(Minimum, input);
            }
            else if (score > 1 && Definition.Function == ProcessModifierFunction.ScoreWithBonus)
            {
                factor = Math.Max(BonusFloor, input);
            }

            effects?.Add(new ProcessModifierEffect(Definition, input, factor));
            return factor;
        }
    }

    public readonly record struct ThermalLeakage(ProcessModifierDefinition Definition, float HotPerDegree,
        float ColdPerDegree, float MaximumDegrees)
    {
        // Return the excess for the additive ATP ledger. The inspection row shows the full leak multiplier.
        public float Excess(float degrees, List<ProcessModifierEffect>? effects)
        {
            float increase = Math.Min(Math.Abs(degrees), MaximumDegrees) *
                (degrees > 0 ? HotPerDegree : ColdPerDegree);
            effects?.Add(new ProcessModifierEffect(Definition, degrees, 1 + increase));
            return increase;
        }
    }

    public readonly record struct InverseScore(ProcessModifierDefinition Definition, float Maximum)
    {
        public float Evaluate(float score, List<ProcessModifierEffect>? effects)
        {
            float factor = score < 1 ? Math.Min(Maximum, 2 - score) : 1;
            effects?.Add(new ProcessModifierEffect(Definition, score, factor));
            return factor;
        }
    }

    public readonly record struct CappedCost(ProcessModifierDefinition Definition, float Cost, float Maximum)
    {
        public float Evaluate(float investment, List<ProcessModifierEffect>? effects)
        {
            float cost = investment > 0 ? Math.Min(Maximum, investment * Cost) : 0;
            effects?.Add(new ProcessModifierEffect(Definition, investment, cost));
            return cost;
        }
    }

    public readonly record struct ThermalOptimum(ProcessModifierDefinition Definition, float Optimum)
    {
        public float Evaluate(float temperature)
        {
            float relative = temperature / Optimum;

            // A lower configured optimum can put a hot vent beyond the descending side of the curve.
            return Math.Clamp(relative, 0, Math.Max(0, 2 - relative));
        }
    }

    public readonly record struct Inhibition(ProcessModifierDefinition Definition, float HalfSaturation)
    {
        public float Evaluate(float stock)
        {
            return HalfSaturation / (HalfSaturation + stock);
        }
    }

    public readonly record struct SaturatingFraction(ProcessModifierDefinition Definition, float HalfSaturation)
    {
        public float Evaluate(float stock)
        {
            return stock / (stock + HalfSaturation);
        }
    }

    public readonly record struct NormalizedSaturation(ProcessModifierDefinition Definition,
        float HalfSaturation)
    {
        public float Evaluate(float level)
        {
            return (1 + HalfSaturation) * level / (HalfSaturation + level);
        }
    }

    public readonly record struct SaturatingBonus(ProcessModifierDefinition Definition,
        float MaximumBonus, float HalfSaturation)
    {
        public double Evaluate(double activity)
        {
            return 1 + MaximumBonus * activity / (activity + HalfSaturation);
        }
    }
}
