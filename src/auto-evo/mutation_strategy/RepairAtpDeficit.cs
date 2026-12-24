namespace AutoEvo;

using System;
using System.Collections.Generic;
using Godot;
using Systems;
using static CommonMutationFunctions;

/// <summary>
///   Tries to restore an ATP surplus by improving existing proteins or adding copies of organelles
///   that make ATP or supply its precursors.
/// </summary>
public class RepairAtpDeficit : IMutationStrategy<Species>
{
    public bool Repeatable => false;

    public List<Mutant>? MutationsOf(Species baseSpecies, double mp, bool lawk, Random random,
        BiomeConditions biomeToConsider, SimulationCache cache)
    {
        if (baseSpecies is not MicrobeSpecies parent)
            return null;

        bool moving = parent.Behaviour.Activity >= Constants.SESSILE_ACTIVITY_THRESHOLD;
        var parentEnergy = cache.GetEnergyBalanceForSpecies(parent, biomeToConsider);
        float parentBalance = moving ? parentEnergy.FinalBalance : parentEnergy.FinalBalanceStationary;
        if (parentBalance > 0)
            return null;

        var producers = FindEnergyProducers(parent);
        RepairWorkMemory? workMemory = null;
        List<Mutant>? mutants = null;

        // Keep the order of candidates independent of the order organelles were placed in the parent.
        foreach (var definition in SimulationParameters.Instance.GetAllOrganelles())
        {
            if (!producers.Contains(definition) || !CanPlaceInMicrobeStage(definition) ||
                (lawk && !definition.LAWK) || (parent.IsBacteria && definition.RequiresNucleus) ||
                definition.IsIncompatibleWithMembrane(parent.MembraneType) ||
                (!parent.IsBacteria && (definition.Unique || definition.MPCost > mp)))
            {
                continue;
            }

            // Movement direction selects the flagella that consume ATP. Slider changes preserve the direction.
            workMemory ??= new RepairWorkMemory(moving ?
                MicrobeInternalCalculations.MaximumSpeedDirection(parent.Organelles) :
                Vector3.Zero);

            if (parent.IsBacteria)
            {
                int index = FindSystem(parent, definition);
                foreach (var slider in definition.Sliders.Values)
                {
                    if (slider.Effect is not (OrganelleSlider.Kind.Expression or OrganelleSlider.Kind.Yield))
                        continue;

                    if (TryRepairProtein(parent, index, slider, mp, parentBalance, moving, biomeToConsider,
                            cache, workMemory, out var upgrade))
                    {
                        mutants ??= new List<Mutant>();
                        mutants.Add(upgrade);
                    }
                }
            }
            else if (TryRepair(parent, definition, mp, parentBalance, moving, biomeToConsider, cache, random,
                    workMemory, out var mutant))
            {
                mutants ??= new List<Mutant>();
                mutants.Add(mutant);
            }
        }

        return mutants;
    }

    // Trace stored inputs backwards through the parent's actual reactions. For example, a cell
    // using glycolysis can repair its glucose supply through acetogenesis. Cycles terminate when
    // no new input is found. Local substrate availability is checked by the full balance below.
    private static HashSet<OrganelleDefinition> FindEnergyProducers(MicrobeSpecies parent)
    {
        var required = new HashSet<CompoundDefinition> { SimulationParameters.GetCompound(Compound.ATP) };
        var producers = new HashSet<OrganelleDefinition>();
        int previous;
        do
        {
            previous = required.Count;
            foreach (var system in parent.Organelles)
            {
                foreach (var reaction in ProcessSystem.GetOrganelleProcesses(system))
                {
                    if (!required.Overlaps(reaction.Process.Outputs.Keys))
                        continue;

                    producers.Add(system.Definition);
                    foreach (var input in reaction.Process.Inputs.Keys)
                    {
                        if (!input.IsEnvironmental)
                            required.Add(input);
                    }
                }
            }
        }
        while (required.Count > previous);

        return producers;
    }

    private static bool TryRepairProtein(MicrobeSpecies parent, int index, OrganelleSlider slider, double mp,
        float parentBalance, bool moving, BiomeConditions biome, SimulationCache cache,
        RepairWorkMemory workMemory, out Mutant mutant)
    {
        // Repair runs once. Try successive levels from the same parent and stop at the first
        // surplus or when extra enzyme no longer pays for its upkeep. Keep useful partial repairs.
        mutant = default;
        float best = parentBalance;
        int remaining = slider.Max - slider.Level(parent.Organelles[index].Upgrades);
        for (int steps = 1; steps <= remaining; ++steps)
        {
            if (!TryAdjustSlider(parent, index, slider, steps, mp, out var trial))
                break;

            float balance = CalculateBalance((MicrobeSpecies)trial.Species, moving,
                workMemory.ParentMovementDirection, biome, cache, workMemory);
            if (balance <= best)
                break;

            mutant = trial;
            best = balance;
            if (best > 0)
                break;
        }

        return best > parentBalance;
    }

    private static bool TryRepair(MicrobeSpecies parent, OrganelleDefinition definition, double remainingMp,
        float parentBalance, bool moving, BiomeConditions biome, SimulationCache cache, Random random,
        RepairWorkMemory workMemory, out Mutant mutant)
    {
        var candidate = parent.Clone(true);
        var organelles = candidate.Organelles;
        var movementDirection = workMemory.ParentMovementDirection;
        float bestBalance = parentBalance;
        int bestOrganelleCount = 0;
        double bestRemainingMp = remainingMp;
        float bestSpecialization = candidate.CellTypeSpecializationBonus;

        while (remainingMp >= definition.MPCost &&
               AddOrganelle(definition, Direction.Neutral, candidate, workMemory.TemporaryHexes,
                   workMemory.TemporaryStorage2, workMemory.OccupiedHexes, random))
        {
            remainingMp -= definition.MPCost;
            candidate.CellTypeSpecializationBonus =
                MicrobeInternalCalculations.CalculateSpecializationBonus(organelles, workMemory.SpecializationCounts);

            // A new movement component can change the fastest direction after each placement.
            if (moving && definition.HasMovementComponent)
                movementDirection = MicrobeInternalCalculations.MaximumSpeedDirection(organelles);

            float balance = CalculateBalance(candidate, moving, movementDirection, biome, cache, workMemory);
            if (balance > 0)
            {
                mutant = new Mutant(candidate, remainingMp);
                return true;
            }

            // A tie keeps the earlier, cheaper layout. Even a loss can be followed by a gain on the next addition.
            if (balance > bestBalance)
            {
                bestBalance = balance;
                bestOrganelleCount = organelles.Count;
                bestRemainingMp = remainingMp;
                bestSpecialization = candidate.CellTypeSpecializationBonus;
            }
        }

        if (bestOrganelleCount == 0)
        {
            mutant = default;
            return false;
        }

        // Placements append organelles without moving earlier ones. Keep their actual positions and orientations.
        while (organelles.Count > bestOrganelleCount)
        {
            organelles.Remove(organelles[^1]);
        }

        candidate.CellTypeSpecializationBonus = bestSpecialization;
        mutant = new Mutant(candidate, bestRemainingMp);
        return true;
    }

    private static float CalculateBalance(MicrobeSpecies candidate, bool moving, Vector3 movementDirection,
        BiomeConditions biome, SimulationCache cache, RepairWorkMemory workMemory)
    {
        var specialization = candidate.CellTypeSpecializationBonus;
        var tolerances = MicrobeEnvironmentalToleranceCalculations.CalculateTolerances(candidate.Tolerances,
            candidate.Organelles, specialization, biome);
        var resolved = MicrobeEnvironmentalToleranceCalculations.ResolveToleranceValues(tolerances);

        resolved.ProcessSpeedModifier *= candidate.Physiology.MetabolismFactor;
        var energy = workMemory.Energy;
        energy.Clear();

        // The candidate changes after each placement, so its supply limits can't come from the cache
        workMemory.SupplySolver.SolveForCell(candidate.Organelles, resolved.ProcessSpeedModifier * specialization,
            biome, CompoundAmountType.Average, workMemory.SupplyLimits);

        // Mutations are new non-player species, including when the parent belongs to the player.
        ProcessSystem.ComputeEnergyBalanceSimple(candidate.Organelles, biome, resolved, specialization,
            candidate.MembraneType, movementDirection, moving, false, cache.WorldSettings, CompoundAmountType.Average,
            workMemory.SupplyLimits, cache, energy);
        SurfaceActivity.Estimate(candidate, biome).Apply(energy, candidate);
        return moving ? energy.FinalBalance : energy.FinalBalanceStationary;
    }

    /// <summary>
    ///   Temporary storage shared across the organelle types tried by one call to <see cref="MutationsOf"/>.
    /// </summary>
    private sealed class RepairWorkMemory(Vector3 parentMovementDirection)
    {
        public Vector3 ParentMovementDirection { get; } = parentMovementDirection;

        public Dictionary<OrganelleDefinition, int> SpecializationCounts { get; } = new();

        public EnergyBalanceInfoSimple Energy { get; } = new();

        public SelfSupplySolver SupplySolver { get; } = new();

        public SelfSupplyLimits SupplyLimits { get; } = new();

        /// <summary>
        ///   Rotated hex offsets of one organelle, refilled when the layout examines another organelle.
        /// </summary>
        public List<Hex> TemporaryHexes { get; } = new();

        /// <summary>
        ///   Second scratch list required by the layout placement API. It must be distinct from the first.
        /// </summary>
        public List<Hex> TemporaryStorage2 { get; } = new();

        /// <summary>
        ///   Occupied positions in the current layout, rebuilt for each placement search.
        /// </summary>
        public HashSet<Hex> OccupiedHexes { get; } = new();
    }
}
