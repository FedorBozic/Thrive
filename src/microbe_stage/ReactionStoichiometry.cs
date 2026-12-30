using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using ThriveScriptsShared;

/// <summary>
///   Net molecular equivalents per reaction. The turnover sets the rate at process speed one.
///   Only stored compounds are converted to bag units. Gas exchange is measured independently of
///   the ambient concentrations used to limit speed and the patch model's long-term gas proxies.
/// </summary>
public sealed class ReactionStoichiometry
{
    [JsonProperty(Required = Required.Always)]
    public double TurnoverAttomolesPerSecond { get; init; }

    [JsonProperty(Required = Required.Always)]
    public Dictionary<Compound, double> Inputs { get; init; } = new();

    [JsonProperty(Required = Required.Always)]
    public Dictionary<Compound, double> Outputs { get; init; } = new();

    /// <summary>
    ///   Carbon equivalents in untracked end products, for example pyruvate from glycolysis.
    ///   This closes the substrate carbon balance without adding another food source.
    /// </summary>
    public double ResidualCarbon { get; init; }

    /// <summary>
    ///   Retain the sulfur from consumed sulfide as solid inclusions inside the cell.
    /// </summary>
    public bool DepositsElementalSulfur { get; init; }

    /// <summary>
    ///   Retain oxidised iron on the cell surface, separately from its ferrous substrate buffer.
    /// </summary>
    public bool DepositsFerricIron { get; init; }

    public void Check(string name)
    {
        if (!double.IsFinite(TurnoverAttomolesPerSecond) || TurnoverAttomolesPerSecond <= 0 ||
            !double.IsFinite(ResidualCarbon) || ResidualCarbon < 0 || Inputs.Count == 0 || Outputs.Count == 0)
        {
            throw new InvalidRegistryDataException(name, nameof(ReactionStoichiometry), "Invalid molecular reaction");
        }

        CheckSide(name, Inputs);
        CheckSide(name, Outputs);

        if (DepositsElementalSulfur &&
            (!Inputs.ContainsKey(Compound.Hydrogensulfide) || Outputs.ContainsKey(Compound.Hydrogensulfide)))
        {
            throw new InvalidRegistryDataException(name, nameof(ReactionStoichiometry),
                "Elemental sulfur deposition requires a sulfide input and no sulfide output");
        }

        if (DepositsFerricIron && (!Inputs.ContainsKey(Compound.Iron) || Outputs.ContainsKey(Compound.Iron)))
        {
            throw new InvalidRegistryDataException(name, nameof(ReactionStoichiometry),
                "Ferric deposition requires a ferrous input and no ferrous output");
        }

        double carbonBalance = Carbon(Inputs) - Carbon(Outputs) - ResidualCarbon;
        double nitrogenBalance = Nitrogen(Inputs) - Nitrogen(Outputs);
        if (!double.IsFinite(carbonBalance) || Math.Abs(carbonBalance) > 1e-8 ||
            !double.IsFinite(nitrogenBalance) || Math.Abs(nitrogenBalance) > 1e-8)
        {
            throw new InvalidRegistryDataException(name, nameof(ReactionStoichiometry),
                "Unbalanced substrate carbon or fixed nitrogen");
        }
    }

    /// <summary>
    ///   Compile once for the existing simulation, editor, AI and Auto-Evo paths.
    /// </summary>
    public void Resolve(BioProcess process, SimulationParameters parameters)
    {
        ResolveSide(process, parameters, Inputs, process.Inputs);
        ResolveSide(process, parameters, Outputs, process.Outputs);
    }

    // Recover more or less of the same substrate as product. The remainder stays in untracked
    // products. Check each variant so a slider cannot create carbon or fixed nitrogen.
    internal ReactionStoichiometry WithYield(string name, Compound output, double delta)
    {
        var products = new Dictionary<Compound, double>(Outputs);
        products[output] += delta;
        double residual = Carbon(Inputs) - Carbon(products);
        var result = new ReactionStoichiometry
        {
            TurnoverAttomolesPerSecond = TurnoverAttomolesPerSecond,
            Inputs = Inputs,
            Outputs = products,
            ResidualCarbon = Math.Abs(residual) < 1e-10 ? 0 : residual,
            DepositsElementalSulfur = DepositsElementalSulfur,
            DepositsFerricIron = DepositsFerricIron,
        };
        result.Check(name);
        return result;
    }

    private static double Carbon(Dictionary<Compound, double> side)
    {
        // ATP represents energy transfer through a recycled carrier, not a net carbon source.
        return 6 * (side.GetValueOrDefault(Compound.Glucose) + side.GetValueOrDefault(Compound.Mucilage)) +
            side.GetValueOrDefault(Compound.Carbondioxide) + side.GetValueOrDefault(Compound.DissolvedOrganicMatter) +
            side.GetValueOrDefault(Compound.ParticulateOrganicMatter);
    }

    private static double Nitrogen(Dictionary<Compound, double> side)
    {
        return 2 * side.GetValueOrDefault(Compound.Nitrogen) + side.GetValueOrDefault(Compound.Ammonia);
    }

    private void CheckSide(string name, Dictionary<Compound, double> side)
    {
        foreach (var (compound, coefficient) in side)
        {
            double amount = coefficient * TurnoverAttomolesPerSecond;
            if (compound == Compound.Invalid || !double.IsFinite(amount) || amount <= 0)
            {
                throw new InvalidRegistryDataException(name, nameof(ReactionStoichiometry),
                    "Invalid stoichiometric coefficient for " + compound);
            }
        }
    }

    private void ResolveSide(BioProcess process, SimulationParameters parameters,
        Dictionary<Compound, double> side, Dictionary<CompoundDefinition, float> resolved)
    {
        foreach (var definition in resolved.Keys)
        {
            if (definition.Physical.AttomolesPerUnit.HasValue)
            {
                throw new InvalidRegistryDataException(process.InternalName, nameof(ReactionStoichiometry),
                    "Declare all molecular amounts in the stoichiometry block");
            }
        }

        foreach (var (compound, coefficient) in side)
        {
            var definition = parameters.GetCompoundDefinition(compound);
            if (definition.IsEnvironmental && compound is Compound.Oxygen or Compound.Carbondioxide or
                Compound.Hydrogen or Compound.Nitrogen)
            {
                if (ReferenceEquals(side, Inputs) && !resolved.ContainsKey(definition))
                {
                    throw new InvalidRegistryDataException(process.InternalName, nameof(ReactionStoichiometry),
                        "Missing environmental requirement for " + compound);
                }

                continue;
            }

            if (definition.Physical.AttomolesPerUnit == null)
            {
                throw new InvalidRegistryDataException(process.InternalName, nameof(ReactionStoichiometry),
                    "No molecular conversion for " + compound);
            }

            float rate = (float)definition.Physical.FromAttomoles(coefficient * TurnoverAttomolesPerSecond);
            if (!float.IsFinite(rate) || rate <= 0 || !resolved.TryAdd(definition, rate))
            {
                throw new InvalidRegistryDataException(process.InternalName, nameof(ReactionStoichiometry),
                    "Invalid or duplicate molecular rate for " + compound);
            }
        }
    }
}
