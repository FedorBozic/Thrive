namespace AutoEvo;

using System.Collections.Generic;
using System.Linq;

/// <summary>
///   Step that selects the best mutation for each species and registers all new species in results
/// </summary>
/// <remarks>
///   <para>
///     Clade flux has already selected in-place successors before this step. The miche comparison
///     uses the tree occupants to find out which species lost all niches, so this must run after all
///     <see cref="ModifyExistingSpecies"/> steps have finished. This changes the modifiable miche trees by putting
///     back the parent species in place of the mutations that are applied to them. So later steps won't see those
///     mutated species as occupants. This must only be ran once per run, as running this again on the same results
///     would add the mutation populations again and would use the already changed miche trees.
///   </para>
/// </remarks>
public class RegisterNewSpecies : IRunStep
{
    private readonly GameWorld world;
    private readonly HashSet<Species> oldSpecies;

    public RegisterNewSpecies(GameWorld world, HashSet<Species> oldSpecies)
    {
        this.world = world;
        this.oldSpecies = oldSpecies;
    }

    public int TotalSteps => 1;
    public bool CanRunConcurrently => false;

    public bool RunStep(RunResults results)
    {
        if (results.ResourceUse.CladeFlux)
        {
            // In-place adaptations have already competed under the original ID across all patches.
            foreach (var child in results.GetPossibleSpeciesList())
            {
                results.AddNewSpecies(child.Species, child.InitialPopulationInPatches, child.AddType,
                    child.ParentSpecies, false);
            }

            return true;
        }

        var currentSpecies = new HashSet<Species>();
        foreach (var patch in world.Map.Patches)
        {
            results.GetModifiableMicheForPatch(patch.Value).GetOccupants(currentSpecies);
        }

        var displacedSpecies = new HashSet<Species>();
        var handledSpecies = new HashSet<Species>();

        foreach (var species in oldSpecies)
        {
            if (!currentSpecies.Contains(species))
                displacedSpecies.Add(species);
        }

        // Concurrent patch workers can finish in either order. Keep the seeded order within
        // each patch, including ties between equally successful children of one parent.
        var modifiedSpecies = results.GetPossibleSpeciesList().OrderBy(s => s.InitialPopulationInPatches.Key.ID)
            .ToList();
        Dictionary<Species, Species>? selectedParentMutations = null;

        // A displaced lineage can still share resources elsewhere. As before, the best
        // same-stage successor carries the parent's identity and phenotype change across all patches.
        foreach (var displaced in displacedSpecies.OrderBy(s => s.ID))
        {
            if (displaced.PlayerSpecies)
                continue;

            RunResults.PossibleSpecies? bestSpecies = null;
            double bestPopulation = 0;

            foreach (var species in modifiedSpecies)
            {
                if (species.ParentSpecies == displaced)
                {
                    var speciesPopulation = species.InitialPopulationInPatches.Value;
                    if (speciesPopulation > bestPopulation)
                    {
                        bestSpecies = species;
                        bestPopulation = speciesPopulation;
                    }
                }
            }

            if (bestSpecies != null)
            {
                // If the mutant species is in the same Stage as the parent, it can be applied as a mutation
                if (bestSpecies.Value.Species.GetType() == displaced.GetType())
                {
                    results.AddMutationResultForSpecies(displaced, bestSpecies.Value.Species,
                        bestSpecies.Value.InitialPopulationInPatches);

                    handledSpecies.Add(bestSpecies.Value.Species);
                    selectedParentMutations ??= new Dictionary<Species, Species>(ReferenceEqualityComparer.Instance);
                    selectedParentMutations.Add(bestSpecies.Value.Species, displaced);

                    continue;
                }

                // If the mutant transitions to a new Stage, it cannot be applied to the parent species as a mutation.
                // It inherits the founding patch. Other patches keep their own parent populations.
                if (handledSpecies.Add(bestSpecies.Value.Species))
                {
                    results.AddNewSpecies(bestSpecies.Value.Species,
                        bestSpecies.Value.InitialPopulationInPatches, bestSpecies.Value.AddType,
                        displaced, true);
                }
            }
        }

        // Add other mutations as full new species (that split off)
        foreach (var species in modifiedSpecies)
        {
            if (handledSpecies.Add(species.Species))
            {
                results.AddNewSpecies(species.Species, species.InitialPopulationInPatches, species.AddType,
                    species.ParentSpecies, false);
            }
        }

        // For any occupant species that ends up being applied as a mutation to its parent species,
        // transfer its "occupant slot" to that parent species.
        if (selectedParentMutations != null)
        {
            foreach (var patch in world.Map.Patches)
            {
                ApplySelectedParentMutations(results.GetModifiableMicheForPatch(patch.Value), selectedParentMutations);
            }
        }

        return true;
    }

    private static void ApplySelectedParentMutations(Miche miche, Dictionary<Species, Species> selectedParentMutations)
    {
        if (miche.IsLeafNode())
        {
            if (miche.Occupant != null && selectedParentMutations.TryGetValue(miche.Occupant, out var parent))
                miche.Occupant = parent;

            return;
        }

        foreach (var child in miche.Children)
        {
            ApplySelectedParentMutations(child, selectedParentMutations);
        }
    }
}
