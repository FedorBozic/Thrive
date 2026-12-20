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
            case ProcessModifierFunction.StageCurve:
            {
                var stages = new StageCurve(definition, Read("First"), Read("Second"), Read("Third"));
                if (stages.First > stages.Second || stages.Second > stages.Third || stages.Third > 1)
                    throw Invalid("Expected increasing activity up to the mature rate");

                curve = stages;
                break;
            }

            case ProcessModifierFunction.SaturatingBonus:
                curve = new SaturatingBonus(definition, Read("MaximumBonus"), Read("HalfSaturation"));
                break;
            case ProcessModifierFunction.SubstrateTradeoff:
            {
                var response = new SubstrateTradeoff(definition, Read("Turnover"), Read("Binding"),
                    Read("CloudScale"), Read("MinimumDemand"));
                if (response.Turnover >= response.Binding || response.Binding >= 1 ||
                    !float.IsFinite(response.Crossover))
                {
                    throw Invalid("Expected Turnover < Binding < 1 and a finite crossover");
                }

                curve = response;
                break;
            }

            case ProcessModifierFunction.EnvironmentalOptimum:
            {
                var local = new EnvironmentalOptimum(definition, Read("TemperatureWidth"), Read("PhWidth"),
                    Read("MatchBonus"), Read("SpecialistCost"));
                if (local.SpecialistCost >= 1 || local.MatchBonus <= local.SpecialistCost)
                    throw Invalid("Specialist cost must be below one and below the optimum bonus");

                curve = local;
                break;
            }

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

    public readonly record struct StageCurve(ProcessModifierDefinition Definition,
        float First, float Second, float Third)
    {
        public float Evaluate(int stage)
        {
            return stage switch
            {
                1 => First,
                2 => Second,
                3 => Third,
                _ => 1,
            };
        }
    }

    public readonly record struct SaturatingBonus(ProcessModifierDefinition Definition,
        float MaximumBonus, float HalfSaturation)
    {
        public float Evaluate(float quality)
        {
            return 1 + MaximumBonus * quality / (quality + HalfSaturation);
        }

        public double Evaluate(double activity)
        {
            return 1 + MaximumBonus * activity / (activity + HalfSaturation);
        }
    }

    public readonly record struct SubstrateTradeoff(ProcessModifierDefinition Definition,
        float Turnover, float Binding, float CloudScale, float MinimumDemand)
    {
        // With no external substrate the two strategies meet at this supply. Round once to float so the
        // original parameters still give precisely 8.0f / 7.
        public float Crossover { get; } = (float)((double)Binding / Turnover - 1);

        // Saturating substrate response relative to a generalist. The affinity specialist
        // reaches saturation earlier but its maximum turnover is lower.
        public float Evaluate(float focus, float supply)
        {
            float turnover = 1 + Turnover * focus;
            float binding = 1 + Binding * focus;
            return turnover * (1 + supply) / (binding + supply);
        }
    }

    public readonly record struct EnvironmentalOptimum(ProcessModifierDefinition Definition,
        float TemperatureWidth, float PhWidth, float MatchBonus, float SpecialistCost)
    {
        public float Evaluate(float local, float temperatureDifference, float phDifference)
        {
            float heat = temperatureDifference / TemperatureWidth;
            float acidity = phDifference / PhWidth;
            float match = 1 / (1 + heat * heat + acidity * acidity);
            return 1 + local * (MatchBonus * match - SpecialistCost);
        }
    }
}
