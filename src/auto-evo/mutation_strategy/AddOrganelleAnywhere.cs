namespace AutoEvo;

using System;
using System.Collections.Generic;
using System.Linq;
using static CommonMutationFunctions;

/// <summary>
///   Adds a random, valid organelle to a valid position. Doesn't place multicellular or later organelles.
/// </summary>
public class AddOrganelleAnywhere : IMutationStrategy<Species>
{
    private readonly Direction direction;
    private readonly OrganelleDefinition[] allOrganelles;
    private readonly OrganelleDefinition[] bacterialSystems;

    public AddOrganelleAnywhere(Func<OrganelleDefinition, bool> criteria, Direction direction = Direction.Neutral,
        Func<BioProcess, bool>? reaction = null)
    {
        allOrganelles = SimulationParameters.Instance.GetAllOrganelles().Where(criteria).Where(CanPlaceInMicrobeStage)
            .ToArray();

        this.direction = direction;
        bacterialSystems = reaction == null ? allOrganelles :
            allOrganelles.Where(o => o.RunnableProcesses.Any(p => !p.Process.EukaryoticOnly && reaction(p.Process)))
                .ToArray();
    }

    public bool Repeatable => true;

    // Formatter and inspect code disagree here.
    // ReSharper disable InvokeAsExtensionMethod
    public static AddOrganelleAnywhere ThatUseCompound(CompoundDefinition compound,
        Direction direction = Direction.Neutral)
    {
        return new AddOrganelleAnywhere(
            organelle => Enumerable.Any(organelle.RunnableProcesses, proc => proc.Process.Inputs.ContainsKey(compound)),
            direction, p => p.Inputs.ContainsKey(compound));
    }

    public static AddOrganelleAnywhere ThatUseCompound(Compound compound, Direction direction
        = Direction.Neutral)
    {
        var compoundResolved = SimulationParameters.GetCompound(compound);

        return ThatUseCompound(compoundResolved, direction);
    }

    public static AddOrganelleAnywhere ThatCreateCompound(CompoundDefinition compound,
        Direction direction = Direction.Neutral)
    {
        return new AddOrganelleAnywhere(organelle => organelle.HasDefaultProcessOutput(compound), direction,
            p => p.Outputs.ContainsKey(compound));
    }

    public static AddOrganelleAnywhere ThatCreateCompound(Compound compound,
        Direction direction = Direction.Neutral)
    {
        var compoundResolved = SimulationParameters.GetCompound(compound);

        return ThatCreateCompound(compoundResolved, direction);
    }

    public static AddOrganelleAnywhere ThatConvertBetweenCompounds(CompoundDefinition fromCompound,
        CompoundDefinition toCompound,
        Direction direction = Direction.Neutral)
    {
        return new AddOrganelleAnywhere(organelle => Enumerable.Any(organelle.RunnableProcesses, proc =>
            proc.Process.Inputs.ContainsKey(fromCompound) &&
            proc.Process.Outputs.ContainsKey(toCompound)), direction,
            p => p.Inputs.ContainsKey(fromCompound) && p.Outputs.ContainsKey(toCompound));
    }

    // ReSharper restore InvokeAsExtensionMethod

    public static AddOrganelleAnywhere ThatConvertBetweenCompounds(Compound fromCompound, Compound toCompound,
        Direction direction = Direction.Neutral)
    {
        var fromCompoundResolved = SimulationParameters.GetCompound(fromCompound);
        var toCompoundResolved = SimulationParameters.GetCompound(toCompound);

        return ThatConvertBetweenCompounds(fromCompoundResolved, toCompoundResolved, direction);
    }

    public List<Mutant>? MutationsOf(Species baseSpecies, double mp, bool lawk,
        Random random, BiomeConditions biomeToConsider, SimulationCache cache)
    {
        return GenerateOrganelleAdditionMutants(baseSpecies, mp, lawk, random);
    }

    // A proxy for the cost of acquiring coupled photosystems. Either sustained photoheterotrophy
    // or an established fixation pathway suffices. Pumps are not reaction-centre ancestors.
    internal static bool CanRecruitPhotosystems(MicrobeSpecies cell)
    {
        if (cell.History.Sunlit < 2 || !cell.History.Families.HasFlag(ProteinFamilies.LightHarvesting))
            return false;

        foreach (var system in cell.Organelles)
        {
            int stage = system.Upgrades?.Development ?? 0;
            if (system.Definition.Innovation == PhototrophicPathway.Pump && stage >= 3)
                return true;

            if (system.Definition.Innovation is PhototrophicPathway.Iron or PhototrophicPathway.Sulfur &&
                stage is 0 or >= 2)
            {
                return true;
            }
        }

        return false;
    }

    // Compare investing in extra machinery with gradually reallocating an inherited
    // photosystem. Both routes pay the full acquisition price. Reducing expression
    // also costs MP and leaves the ancestral protein available at low expression.
    internal static MicrobeSpecies? RecruitPhotosystem(MicrobeSpecies parent, double mp, bool lawk,
        bool reallocate, out double spent)
    {
        spent = 0;
        var definition = SimulationParameters.Instance.GetOrganelleType("chromatophore");
        if (!parent.IsBacteria || parent.PlayerSpecies || !definition.AutoEvoCanPlace ||
            !definition.RequiresPhototrophicAdaptation || (lawk && !definition.LAWK) ||
            definition.IsIncompatibleWithMembrane(parent.MembraneType) || !CanRecruitPhotosystems(parent))
        {
            return null;
        }

        const float increment = 0.5f;
        int current = FindSystem(parent, definition);
        MicrobeSpecies child;
        if (current < 0)
        {
            if (mp < definition.MPCost)
                return null;

            child = parent.Clone(true);
            var system = new OrganelleTemplate(definition, new Hex(0, 0), 0)
            {
                ModifiableUpgrades = new OrganelleUpgrades { Expression = increment },
            };
            if (!BacterialSystemLayout.FindSpace(child.Organelles, system))
                return null;

            child.Organelles.AddFast(system, new List<Hex>(), new List<Hex>());
            spent = definition.MPCost;
        }
        else
        {
            // Once at normal expression, leave further specialisation to ordinary mutations.
            if ((parent.Organelles[current].Upgrades?.Expression ?? 1) >= 1 ||
                !TryAdjustExpression(parent, current, increment, mp, out var variant))
            {
                return null;
            }

            child = (MicrobeSpecies)variant.Species;
            spent = mp - variant.MP;
        }

        if (!reallocate)
            return child;

        float remaining = increment;
        foreach (var system in child.Organelles)
        {
            if (system.Definition.Innovation == PhototrophicPathway.None)
                continue;

            float before = system.Upgrades?.Expression ?? 1;
            float after = Math.Max(BacterialExpression.Minimum, before - remaining);
            if (before <= after)
                continue;

            spent += BacterialExpression.Cost(before, after);
            if (spent > mp)
                return null;

            var upgrades = system.ModifiableUpgrades ??= new OrganelleUpgrades();
            upgrades.Expression = after;
            remaining -= before - after;
            if (remaining <= MathUtils.EPSILON)
                break;
        }

        return remaining < increment ? child : null;
    }

    internal List<Mutant>? GenerateOrganelleAdditionMutants(Species baseSpecies, double mp, bool lawk, Random random,
        bool separatePhotosystems = false)
    {
        if (baseSpecies is not MicrobeSpecies baseMicrobeSpecies)
            return null;

        if (mp <= 0 || (!baseMicrobeSpecies.IsBacteria && mp < Constants.ORGANELLE_CHEAPEST_COST))
            return null;

        var pool = baseMicrobeSpecies.IsBacteria ? bacterialSystems : allOrganelles;
        var candidateCount = Math.Min(pool.Length, Constants.AUTO_EVO_ORGANELLE_ADD_ATTEMPTS);
        Span<int> candidateIndices = stackalloc int[candidateCount];
        SelectCandidateIndices(pool.Length, candidateIndices, random);

        var mutated = new List<Mutant>();

        // TODO: reuse this memory somehow
        var workMemory1 = new List<Hex>();
        var workMemory2 = new List<Hex>();
        var workMemory3 = new HashSet<Hex>();

        // Iterate randomly selected organelles
        foreach (var i in candidateIndices)
        {
            var organelle = pool[i];

            // Important to not accidentally add non-LAWK organelles in a LAWK game
            if (!organelle.LAWK && lawk)
                continue;

            if (organelle.RequiresNucleus && baseMicrobeSpecies.IsBacteria)
                continue;

            if (organelle.IsIncompatibleWithMembrane(baseMicrobeSpecies.MembraneType))
                continue;

            if (baseMicrobeSpecies.IsBacteria)
            {
                int index = FindSystem(baseMicrobeSpecies, organelle);
                if (index >= 0)
                {
                    if (TryAdjustExpression(baseMicrobeSpecies, index, 0.5f, mp, out var variant))
                        mutated.Add(variant);

                    continue;
                }

                if (organelle.RequiresPhototrophicAdaptation &&
                    (separatePhotosystems || !CanRecruitPhotosystems(baseMicrobeSpecies)))
                {
                    continue;
                }
            }

            if (organelle.MPCost > mp)
                continue;

            // Don't add duplicate unique organelles
            if (organelle.Unique && baseMicrobeSpecies.Organelles.Select(x => x.Definition).Contains(organelle))
                continue;

            var newSpecies = (MicrobeSpecies)baseSpecies.Clone();

            // In the rare case that adding the organelle fails, this can skip adding it to be tested as the species
            // is not any different
            if (AddOrganelle(organelle, direction, newSpecies, workMemory1, workMemory2, workMemory3, random))
            {
                mutated.Add(new Mutant(newSpecies, mp - organelle.MPCost));
            }
        }

        return mutated;
    }
}
