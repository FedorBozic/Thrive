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
        return GenerateOrganelleAdditionMutants(baseSpecies, mp, lawk, random, biomeToConsider,
            requireDiscovery: cache.WorldSettings.Difficulty.OrganelleUnlocksEnabled);
    }

    internal static MicrobeSpecies? RecruitPhotosystem(MicrobeSpecies parent, double mp, bool lawk,
        IBiomeConditions biome, out double spent)
    {
        spent = 0;
        var definition = SimulationParameters.Instance.GetOrganelleType("chromatophore");
        if (!parent.IsBacteria || parent.PlayerSpecies || !definition.AutoEvoCanPlace ||
            (lawk && !definition.LAWK) || definition.IsIncompatibleWithMembrane(parent.MembraneType) ||
            FindSystem(parent, definition) >= 0 || mp < definition.MPCost || !definition.MeetsPatchRequirements(biome))
        {
            return null;
        }

        var child = parent.Clone(true);
        var system = new OrganelleTemplate(definition, new Hex(0, 0), 0);
        if (!BacterialSystemLayout.FindSpace(child.Organelles, system))
            return null;

        child.Organelles.AddFast(system, new List<Hex>(), new List<Hex>());
        spent = definition.MPCost;
        return child;
    }

    internal List<Mutant>? GenerateOrganelleAdditionMutants(Species baseSpecies, double mp, bool lawk, Random random,
        IBiomeConditions biome, bool separatePhotosystems = false, bool requireDiscovery = true)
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
                    // Separate alternatives let selection compare more enzyme with a higher
                    // product yield. Repeated proposals can combine levels within the MP budget.
                    foreach (var slider in organelle.Sliders.Values)
                    {
                        if (slider.Effect is OrganelleSlider.Kind.Expression or OrganelleSlider.Kind.Yield &&
                            TryAdjustSlider(baseMicrobeSpecies, index, slider, 1, mp, out var variant))
                        {
                            mutated.Add(variant);
                        }
                    }

                    continue;
                }

                if (separatePhotosystems && organelle.InternalName == "chromatophore")
                    continue;
            }

            // Existing systems can still change expression or yield, or be copied. First acquisition goes through
            // world discovery or a separate horizontal transfer proposal from a resident clade.
            if (organelle.MPCost > mp || (FindSystem(baseMicrobeSpecies, organelle) < 0 &&
                    ((requireDiscovery && !organelle.AvailableFromStart) || !organelle.MeetsPatchRequirements(biome))))
            {
                continue;
            }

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
