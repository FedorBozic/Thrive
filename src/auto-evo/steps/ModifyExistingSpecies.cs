namespace AutoEvo;

using System;
using System.Collections.Generic;
using System.Threading;
using Godot;
using Xoshiro.PRNG64;
using static CommonMutationFunctions;
using Stopwatch = System.Diagnostics.Stopwatch;

/// <summary>
///   Uses miches to create a mutation for an existing species. Also creates new species from existing ones as
///   mutations.
/// </summary>
/// <remarks>
///   <para>
///     This changes the modifiable miche tree of the patch by inserting the mutated species into it (rejected
///     mutations are replaced with the previous occupants at the end). This means that no other step that uses
///     the modifiable miche tree of the same patch may run at the same time as this, and there must only be one
///     instance of this step per patch in a run. All later steps see the tree with the mutations in it.
///     This can run concurrently with instances of this step for other patches and with
///     <see cref="MigrateSpecies"/>, as that uses the readonly miche trees.
///   </para>
///   <para>
///     This keeps state between the sub steps, so an instance of this can't be reused after it has completed.
///   </para>
/// </remarks>
public class ModifyExistingSpecies : IRunStep
{
    internal const int PreySearchLimit = 6;

    // TODO: Possibly make this a performance setting?
    private const int TotalMutationsToTry = 20;

    private static int autoEvoCacheCounter;

    private readonly long searchSeed;
    private readonly List<(uint Id, double Rank)> preyRanks = new();
    private readonly HashSet<uint> sampledPrey = new();

    private readonly Patch patch;
    private readonly SimulationCache cache;

    private readonly WorldGenerationSettings worldSettings;

    private readonly HashSet<Species> speciesWorkMemory = new();
    private readonly HashSet<Species> newOccupantsWorkMemory = new();

    // TODO: this class was originally written with a bunch of LINQ and temporary memory allocations. This has been
    // converted to use persistent memory to avoid allocations but maybe the algorithm should be reworked with the
    // new constraints in mind to get rid of the mess of fields

    private readonly HashSet<Species> workMemory = new();

    private readonly Miche.InsertWorkingMemory insertWorkingMemory = new();

    private readonly List<Miche> predatorCalculationMemory2 = new();

    // Specialization only needs equality by internal name. Avoid the global persistent hash lock
    // and reuse this step's scratch dictionary across variants.
    private readonly Dictionary<OrganelleDefinition, int> specializationMemory = new(
        EqualityComparer<OrganelleDefinition>.Create(static (a, b) => Equals(a, b),
            static definition => definition.InternalName.GetHashCode()));

    private readonly List<Mutant> temporaryMutations1 = new();
    private readonly List<Mutant> temporaryMutations2 = new();

    private readonly List<Hex> hexTemporaryMemory1 = new();
    private readonly List<Hex> hexTemporaryMemory2 = new();
    private readonly HashSet<Hex> hexTemporaryMemory3 = new();

    private readonly List<Species> lastGeneratedMutations = new();

    private readonly Stack<SelectionPressure> pressureStack = new();

    private readonly MutationSorter mutationSorter;
    private readonly GenerateMutationsWorkingMemory generateMutationsWorkingMemory = new();
    private readonly Random random;

    private readonly List<Mutation> mutationsToTry = new();
    private readonly HashSet<Species> handledMutations = new();
    private readonly HashSet<Species> rejectedMutations = new(ReferenceEqualityComparer.Instance);

    private readonly List<(Miche Leaf, Species? Occupant)> leafOccupantsBeforeMutations = new();

    private readonly List<Miche> nonEmptyLeafNodes = new();
    private readonly List<Miche> emptyLeafNodes = new();

    private Dictionary<Species, double>.Enumerator speciesEnumerator;

    private Dictionary<(int Size, bool Compact), PopulationAccounting.ColonySearch>? colonyTrials;
    private PopulationAccounting.MutationProfile? profile;
    private ResourceCompetition? huntingTrial;
    private List<Miche>? huntingTargets;
    private (Mutation Candidate, double Value) chain;
    private (Mutation Candidate, double Value) rosette;
    private (Mutation Candidate, double Value) hunter;
    private (Mutation Candidate, double Value) phototroph;
    private (Mutation Candidate, double Value) photosystem;
    private ResourceCompetition? innovationTrial;
    private List<PopulationAccounting.PhototrophyTrial>? photosystemTrials;
    private PopulationAccounting.PhototrophyTrial? selectedPhotosystem;
    private int reserved;
    private Species? minority;
    private double minoritySupport;
    private bool displacedPhotosystemParent;
    private bool displacedPrecursorParent;
    private PopulationAccounting.PhototrophyTrial? precursorTrial;
    private Miche? miche;

    private Step step;

    public ModifyExistingSpecies(Patch patch, SimulationCache cache, WorldGenerationSettings worldSettings,
        long seed)
    {
        this.patch = patch;
        this.cache = cache;
        this.worldSettings = worldSettings;

        mutationSorter = new MutationSorter(patch, cache);

        searchSeed = seed;
        random = new XoShiRo256starstar(seed);

        // Patch species count is used to know how many steps there are to perform
        TotalSteps = patch.SpeciesInPatch.Count;
        speciesEnumerator = patch.SpeciesInPatch.GetEnumerator();
    }

    private enum Step
    {
        /// <summary>
        ///   This runs once for each species (plus one base case)
        /// </summary>
        Mutations,

        MutationFilter,

        MutationTest,

        FinalApply,
    }

    /// <summary>
    ///   See <see cref="Step"/> for explanation on the step count
    /// </summary>
    public int TotalSteps => 4 + field;

    public bool CanRunConcurrently => true;

    internal bool ExhaustivePreySearch { get; init; }
    internal bool ReconsiderFounders { get; init; } = true;

    public static int GetNextAutoEvoAttemptCacheNumber()
    {
        // This wraps around after 4 billion species tries, which should at most cause a small glitch in auto-evo
        // score caching
        return Interlocked.Increment(ref autoEvoCacheCounter);
    }

    public bool RunStep(RunResults results)
    {
        // Set up miche data if missing
        if (miche == null)
        {
            miche = results.GetModifiableMicheForPatch(patch);
            if (results.Accounting != null)
            {
                colonyTrials = new Dictionary<(int, bool), PopulationAccounting.ColonySearch>();
                profile = new PopulationAccounting.MutationProfile(patch.ID, patch.SpeciesInPatch.Count);
            }

            miche.GetOccupants(speciesWorkMemory);

            miche.GetLeafNodes(nonEmptyLeafNodes, emptyLeafNodes, x => x.Occupant != null);
        }

        // This auto-evo step is split into sub steps so that each run doesn't take many seconds like it would
        // otherwise
        switch (step)
        {
            case Step.Mutations:
            {
                // For each existing species, add adaptations based on the existing pressures

                // Process mutations for one species per step
                if (speciesEnumerator.MoveNext())
                {
                    var species = speciesEnumerator.Current.Key;

                    if (species is MicrobeSpecies or MulticellularSpecies)
                    {
                        GetMutationsForSpecies(species, patch.SpeciesInPatch.Count);

                        // If the species is a MicrobeSpecies, check if it can become Multicellular,
                        // and if so, generate Multicellular mutants.
                        if (species is MicrobeSpecies microbeSpecies)
                        {
                            var multicellularBase = AttemptBecomingMulticellular(microbeSpecies);

                            if (multicellularBase != null)
                                GetMutationsForSpecies(multicellularBase, patch.SpeciesInPatch.Count, species);
                        }
                    }
                }
                else
                {
                    // All mutations generated, next is the step to try them
                    step = Step.MutationFilter;

                    // Reset this for another enumeration later
                    speciesEnumerator = patch.SpeciesInPatch.GetEnumerator();

                    // Just for safety, generate any mutations still missing in case the miche data and species in
                    // the patch are not in sync
                    foreach (var species in speciesWorkMemory)
                    {
                        if (patch.SpeciesInPatch.ContainsKey(species))
                            continue;

                        // This is really only a problem as this doesn't allow the splitting into steps to work well
                        GD.PrintErr("Miche tree has a species not in the patch populations, still calculating " +
                            "mutations for it");

                        if (species is MicrobeSpecies or MulticellularSpecies)
                        {
                            GetMutationsForSpecies(species, patch.SpeciesInPatch.Count);
                        }
                    }
                }

                break;
            }

            case Step.MutationFilter:
            {
                // Disregard "mutations" that result in identical species"
                mutationsToTry.RemoveAll(m => m.ParentSpecies == m.MutatedSpecies);

                // Then shuffle and take only as many mutations as we want to try
                mutationsToTry.Shuffle(random);

                // Protect a small number of locally useful alternatives through the random
                // shortlist only. Each still needs a donor cohort and enough resources to establish.
                reserved = 0;
                Reserve(chain, ref reserved);
                Reserve(rosette, ref reserved);
                Reserve(hunter, ref reserved);
                if (profile != null)
                {
                    profile.HuntersTested = hunter.Value > 0 ? 1 : 0;
                    profile.DefencesTested = reserved - profile.HuntersTested;
                }

                Reserve(phototroph, ref reserved);
                Reserve(photosystem, ref reserved);

                while (mutationsToTry.Count > TotalMutationsToTry)
                {
                    mutationsToTry.RemoveAt(mutationsToTry.Count - 1);
                }

                foreach (var mutation in mutationsToTry)
                {
#if DEBUG
                    if (mutation.MutatedSpecies.AutoEvoAttemptCache == 0)
                        throw new Exception("Mutation has no cache number, so missing a call to OnAttemptedInAutoEvo");
#endif
                }

                step = Step.MutationTest;
                break;
            }

            case Step.MutationTest:
            {
                if (mutationsToTry.Count > 0)
                {
                    // As new mutations may later be rejected, we need to store the previous occupants to restore.
                    // Keep leaf references in a list because Occupant participates in Miche's hash code.
                    CaptureLeafOccupants(miche, leafOccupantsBeforeMutations);
                }

                Miche? organic = null;
                if (profile != null && phototroph.Candidate.MutatedSpecies is MicrobeSpecies candidate)
                {
                    var parent = (MicrobeSpecies)phototroph.Candidate.ParentSpecies;
                    int stage = Development(candidate, PhototrophicPathway.Iron);
                    precursorTrial = new PopulationAccounting.PhototrophyTrial(patch.ID, parent, candidate,
                        false, null, stage, Development(candidate, PhototrophicPathway.Pump), "Absent");
                    if (stage == 0)
                    {
                        foreach (var (leaf, _) in leafOccupantsBeforeMutations)
                        {
                            if (leaf.Pressure is DissolvedOrganicPressure)
                            {
                                organic = leaf;
                                break;
                            }
                        }
                    }
                }

                // Record the actual competitor at the loss. A later winner may never
                // have competed directly against the reserved precursor.
                Species? opponent = null;
                bool heldOrganic = false;

                // Add these mutant species into a new miche to test them
                foreach (var mutation in mutationsToTry)
                {
                    // All candidates entering the result tree need valid initial compounds, even if their
                    // population will be too low to pass FinalApply and call OnEdited.
                    mutation.MutatedSpecies.UpdateInitialCompounds();

#if DEBUG
                    if (mutation.MutatedSpecies.InitialCompounds.Count < 1)
                        throw new InvalidOperationException("Mutated species must have at least one initial compound.");
#endif

                    // WARNING: this modifies the miche tree meaning that no other step may be running at the same time
                    // that uses the miche tree for the same patch. And no further auto-evo steps after this can use
                    // the original miche tree state.
                    bool inserted = miche.InsertSpecies(mutation.MutatedSpecies, patch, null, cache, false,
                        insertWorkingMemory);
                    if (ReferenceEquals(mutation.MutatedSpecies, selectedPhotosystem?.Candidate))
                    {
                        selectedPhotosystem.Tested = true;
                        selectedPhotosystem.Inserted = inserted;
                    }

                    if (precursorTrial != null)
                    {
                        if (ReferenceEquals(mutation.MutatedSpecies, precursorTrial.Candidate))
                        {
                            precursorTrial.Tested = true;
                            precursorTrial.Inserted = inserted;
                            heldOrganic = ReferenceEquals(organic?.Occupant, precursorTrial.Candidate);
                        }

                        if (precursorTrial.Tested && !ReferenceEquals(organic?.Occupant, precursorTrial.Candidate))
                            opponent ??= organic?.Occupant;
                    }
                }

                newOccupantsWorkMemory.Clear();
                miche.GetOccupants(newOccupantsWorkMemory);

                var decision = ConsiderMinority(photosystem.Candidate, newOccupantsWorkMemory);
                displacedPhotosystemParent = decision == "ParentDisplaced";
                if (selectedPhotosystem != null)
                    selectedPhotosystem.MinorityDecision = decision;

                decision = minority == null ? ConsiderMinority(phototroph.Candidate, newOccupantsWorkMemory) :
                    "SlotTaken";
                displacedPrecursorParent = decision == "ParentDisplaced";
                if (precursorTrial != null)
                    TracePrecursor(precursorTrial, decision, organic, opponent, heldOrganic);

                step = Step.FinalApply;
                break;
            }

            case Step.FinalApply:
            {
                double? estimate = null;
                var winners = new Dictionary<Species, int>(ReferenceEqualityComparer.Instance);
                foreach (var mutation in mutationsToTry)
                {
                    if (newOccupantsWorkMemory.Contains(mutation.MutatedSpecies))
                    {
                        var donor = mutation.ParentSpecies;
                        winners[donor] = winners.GetValueOrDefault(donor) + 1;
                    }
                }

                foreach (var mutation in mutationsToTry)
                {
                    if (colonyTrials != null && mutation.MutatedSpecies is MicrobeSpecies { ColonySize: > 1 } child &&
                        mutation.ParentSpecies is MicrobeSpecies parent &&
                        (parent.ColonySize != child.ColonySize || parent.CompactColony != child.CompactColony))
                    {
                        var trial = GetColonyTrial(child);
                        ++trial.Tested;
                        if (newOccupantsWorkMemory.Contains(child))
                            ++trial.Won;
                    }

                    // Check which mutations still hold a niche after all insertions. The sole exception
                    // is a rare variant that has already demonstrated support against residents.
                    // TODO: make sure that the handledMutations contains check here properly detects duplicate
                    // mutations (microbe species equality comparison may not be fully setup for this use case)
                    bool rare = ReferenceEquals(mutation.MutatedSpecies, minority);
                    if ((!rare && !newOccupantsWorkMemory.Contains(mutation.MutatedSpecies)) ||
                        !handledMutations.Add(mutation.MutatedSpecies))
                    {
                        continue;
                    }

                    var newPopulation = rare ? minoritySupport :
                        MichePopulation.CalculatePopulationInPatch(mutation.MutatedSpecies, miche!, patch, cache);

                    // Competition decides the final split. Screen the provisional share in the same units.
                    double localDensity = patch.GetSpeciesDensity(mutation.ParentSpecies);
                    bool viable = rare || (localDensity > 0 &&
                        newPopulation > localDensity / (4 * winners[mutation.ParentSpecies]));

                    if (ReferenceEquals(mutation.MutatedSpecies, phototroph.Candidate.MutatedSpecies))
                        estimate = newPopulation;

                    if (ReferenceEquals(mutation.MutatedSpecies, selectedPhotosystem?.Candidate))
                        selectedPhotosystem.Estimate = newPopulation;

                    var multicellularMutant = mutation.MutatedSpecies as MulticellularSpecies;

                    // TODO This method of nulling and later restoring gameplay cells should be a temporary hack
                    multicellularMutant?.RestoreGameplayCellsForAutoEvo();

                    if (viable)
                    {
                        // For Multicellular species, we need to calculate the gameplay shape here before OnEdited
                        // as otherwise it fails
                        if (multicellularMutant != null)
                        {
                            multicellularMutant.RepositionCellTypesToOrigin();
                            MulticellularLayoutHelpers.UpdateGameplayLayoutForAutoEvo(
                                multicellularMutant.ModifiableGameplayCells, multicellularMutant.ModifiableEditorCells,
                                hexTemporaryMemory1, hexTemporaryMemory2, hexTemporaryMemory3);
                        }

                        // OnEdited is expensive, so we only run it here on species that exit auto-evo
                        mutation.MutatedSpecies.OnEdited();

                        // OnEdited can reposition cell-type organelles. Rebuild the gameplay layout after OnEdited so
                        // the editor layout and the cell shapes are validated using the same final cell types.
                        // This duplicates the work, but for now is required to have auto-evo working.
                        if (multicellularMutant != null)
                        {
                            MulticellularLayoutHelpers.UpdateGameplayLayoutForAutoEvo(
                                multicellularMutant.ModifiableGameplayCells, multicellularMutant.ModifiableEditorCells,
                                hexTemporaryMemory1, hexTemporaryMemory2, hexTemporaryMemory3);
                        }

                        // Only apply a new name and colour to results that are actually kept
                        MutationLogicFunctions.NameNewSpecies(random, mutation.MutatedSpecies, mutation.ParentSpecies);

                        if (mutation.MutatedSpecies is MicrobeSpecies microbeSpecies &&
                            mutation.ParentSpecies is MicrobeSpecies parentMicrobeSpecies)
                        {
                            MutationLogicFunctions.ColourNewMicrobeSpecies(random, microbeSpecies,
                                parentMicrobeSpecies);
                        }

                        if (mutation.MutatedSpecies is MulticellularSpecies multicellularSpecies &&
                            mutation.ParentSpecies is MulticellularSpecies parentMulticellularSpecies)
                        {
                            MutationLogicFunctions.ColourNewMulticellularSpecies(random, multicellularSpecies,
                                parentMulticellularSpecies);
                        }

                        results.AddPossibleMutation(mutation.MutatedSpecies,
                            new KeyValuePair<Patch, double>(patch, newPopulation), mutation.AddType,
                            mutation.ParentSpecies, rare);
                    }
                    else
                    {
                        rejectedMutations.Add(mutation.MutatedSpecies);
                    }
                }

                // Preserve the competition result separately from the admission decision.
                if (precursorTrial?.Candidate is { } precursor)
                    precursorTrial.Target = DiagnoseTrial(precursor);

                if (selectedPhotosystem?.Candidate is { } system)
                    selectedPhotosystem.Target = DiagnoseTrial(system, true);

                RestoreRejectedOccupants(results);
                if (ReconsiderFounders && minority == null && reserved > 0)
                    DeferBlockedFounders(results);

                if (ReferenceEquals(phototroph.Candidate.MutatedSpecies, minority) && minority != null)
                    estimate = minoritySupport;

                if (colonyTrials != null && results.Accounting is { } accounting)
                {
                    lock (accounting.ColonyTrials)
                    {
                        if (precursorTrial?.Candidate is { } trial)
                        {
                            precursorTrial.Won = newOccupantsWorkMemory.Contains(trial);
                            precursorTrial.Estimate = estimate;
                            precursorTrial.Minority = ReferenceEquals(minority, trial);
                            accounting.PhototrophyTrials.Add(precursorTrial);
                        }

                        if (selectedPhotosystem?.Candidate is { } oxygenic)
                        {
                            selectedPhotosystem.Won = newOccupantsWorkMemory.Contains(oxygenic);
                            selectedPhotosystem.Minority = ReferenceEquals(minority, oxygenic);
                        }

                        if (photosystemTrials != null)
                            accounting.PhotosystemTrials.AddRange(photosystemTrials);

                        accounting.ColonyTrials.AddRange(colonyTrials.Values);
                        accounting.MutationProfiles.Add(profile!);
                    }
                }

                return true;
            }

            default:
                throw new ArgumentOutOfRangeException();
        }

        // More steps to run
        return false;
    }

    // Only bound the number of prey-specific mutation proposals. The competition, defence and
    // hunting simulations still see every prey species, including those too rare to expose a cell.
    internal static void SamplePrey(Patch patch, uint parent, long seed, List<(uint Id, double Rank)> ranks,
        HashSet<uint> selected)
    {
        ranks.Clear();
        selected.Clear();
        if (patch.SpeciesInPatch.Count <= PreySearchLimit + 1)
            return;

        var sampler = new XoShiRo256starstar(WorldSeed.Derive(seed, WorldSeed.Domain.AutoEvoModifySpecies, parent));
        foreach (var (species, count) in patch.SpeciesInPatch)
        {
            if (species.ID == parent || species is not MicrobeSpecies and not MulticellularSpecies)
                continue;

            // Exponential races sample without replacement. Sublinear weights temper the impact of
            // abundance, and one uniform draw keeps small or newly arrived lineages in play.
            double biomass = ResourceSupply.FromPrey(species, count).ExposedBiomass;
            double rank = -Math.Log(1 - sampler.NextDouble()) /
                Math.Sqrt(Math.Max(PopulationDynamics.Resolution, biomass));
            ranks.Add((species.ID, rank));
        }

        if (ranks.Count <= PreySearchLimit)
            return;

        selected.Add(ranks[sampler.Next(ranks.Count)].Id);
        ranks.Sort(static (a, b) => a.Rank == b.Rank ? a.Id.CompareTo(b.Id) : a.Rank.CompareTo(b.Rank));
        foreach (var candidate in ranks)
        {
            selected.Add(candidate.Id);
            if (selected.Count == PreySearchLimit)
                break;
        }
    }

    internal static int HuntingVolume(MicrobeSpecies parent, MicrobeSpecies prey)
    {
        float threshold = prey.BaseHexSize * prey.ColonySize * Constants.ENGULF_SIZE_RATIO_REQ;
        int current = 100 + parent.Morphology.VolumeChange;
        if (parent.BaseHexSize >= threshold)
            return current;

        // Follow the existing quarter-volume grid and allow at most one doubling per step.
        int volume = 25 * (int)MathF.Ceiling(threshold * Constants.EUKARYOTIC_ENGULF_SIZE_MULTIPLIER * 4);
        return volume <= Math.Min(800, 2 * current) ? volume : 0;
    }

    // A pump and an iron redox protein can be recruited before oxygenic photosynthesis.
    // Only a descendant can recombine the two inherited families into a carbon fixation route.
    internal static MicrobeSpecies? DevelopPhototrophy(MicrobeSpecies parent, Patch patch, double mp, bool lawk,
        out double remaining, bool pumpOnly = false)
    {
        remaining = 0;
        if (!parent.IsBacteria || parent.PlayerSpecies || parent.History.Sunlit == 0 ||
            !patch.Biome.TryGetCompound(Compound.Sunlight, CompoundAmountType.Biome, out var light) ||
            light.Ambient < BiochemicalHistory.MinimumLight)
        {
            return null;
        }

        var parameters = SimulationParameters.Instance;
        var pathway = parameters.GetOrganelleType("photoferrotrophy");
        var oxygenic = parameters.GetOrganelleType("chromatophore");
        bool iron = !pumpOnly && pathway.AutoEvoCanDevelop && MarineChemistry.Stock(patch, Compound.Iron) > 0 &&
            BiochemicalHistory.Suitable(patch.Biome, PhototrophicPathway.Iron);
        bool pumpRoute = oxygenic.AutoEvoCanPlace && oxygenic.RequiresPhototrophicAdaptation &&
            FindSystem(parent, oxygenic) < 0 && !AddOrganelleAnywhere.CanRecruitPhotosystems(parent);
        if (!iron && !pumpRoute)
            return null;

        int index = FindSystem(parent, pathway);
        bool ready = iron && (index >= 0 || parent.History.CanDevelop(PhototrophicPathway.Iron));
        if (index >= 0 && parent.Organelles[index].Upgrades?.Development is null or 0 or BiochemicalHistory.Mature)
            return null;

        var child = parent.Clone(true);
        if (ready)
        {
            if (!Develop(pathway))
                return null;

            // Reallocate a portion of the detritivore investment as fixation develops.
            // Leave transport in place so a weak first reaction can supplement feeding.
            var shape = child.Morphology;
            var next = shape with
            {
                OrganicShare = shape.OrganicShare > 5 ? shape.OrganicShare - 5 : shape.OrganicShare,
                HydrolaseShare = Math.Max(0, shape.HydrolaseShare - 5),
            };
            double cost = shape.MutationCostTo(next);
            if (cost <= mp)
            {
                child.Morphology = next;
                mp -= cost;
            }
        }
        else
        {
            // These proteins cost MP and space even when respiration cannot run. A precursor
            // must compete on its existing diet. No fixation energy is granted for a pump.
            bool added = false;
            var pump = parameters.GetOrganelleType("rhodopsin");
            if (!parent.History.Families.HasFlag(ProteinFamilies.LightHarvesting) ||
                (pumpRoute && FindSystem(parent, pump) >= 0))
            {
                added = Develop(pump);
            }

            // Defer the inactive redox protein until the cell has an inherited light
            // system. Otherwise the first pump competes with the transporters it needs.
            if (iron && !parent.History.Families.HasFlag(ProteinFamilies.IronOxidation) &&
                (FindSystem(parent, pump) >= 0 || parent.History.Families.HasFlag(ProteinFamilies.LightHarvesting)))
            {
                added |= Develop(parameters.GetOrganelleType("rusticyanin"));
            }

            if (!added)
                return null;

            // Try a photoheterotrophic intermediate with the usual cost of organic transport.
            var shape = child.Morphology;
            var food = patch.CurrentSnapshot.OrganicMatter;
            if (shape.OrganicShare < 15 && (food.Dissolved > 0 || food.Particulate > 0))
            {
                var next = shape with { OrganicShare = Math.Min(15, shape.OrganicShare + 5) };
                double cost = shape.MutationCostTo(next);
                if (next.HydrolaseShare <= next.HydrolaseLimit && cost <= mp)
                {
                    child.Morphology = next;
                    mp -= cost;
                }
            }

            // Like the ordinary detritivore search, spend remaining MP on processing
            // particulate material. This gives a precursor access to both organic pools.
            shape = child.Morphology;
            if (food.Particulate > 0 && shape.HydrolaseShare + 5 <= shape.HydrolaseLimit)
            {
                var next = shape with { HydrolaseShare = shape.HydrolaseShare + 5 };
                double cost = shape.MutationCostTo(next);
                if (cost <= mp)
                {
                    child.Morphology = next;
                    mp -= cost;
                }
            }
        }

        // Light-powered uptake cannot compensate for a processing bottleneck. Use the
        // regular expression increment and MP cost for the ancestral glycolytic machinery.
        int cytoplasm = FindSystem(parent, parameters.GetOrganelleType("cytoplasm"));
        if (ready && cytoplasm >= 0 && (parent.Organelles[cytoplasm].Upgrades?.Expression ?? 1) <= 1 &&
            TryAdjustExpression(child, cytoplasm, 0.5f, mp, out var variant))
        {
            child = (MicrobeSpecies)variant.Species;
            mp = variant.MP;
        }

        remaining = mp;
        return child;

        bool Develop(OrganelleDefinition definition)
        {
            int existing = FindSystem(parent, definition);
            if (existing >= 0)
            {
                int stage = parent.Organelles[existing].Upgrades?.Development ?? 0;
                if (stage == 0 || stage >= BiochemicalHistory.Mature || mp < BiochemicalHistory.DevelopmentCost)
                    return false;

                mp -= BiochemicalHistory.DevelopmentCost;
                child.Organelles[existing].ModifiableUpgrades!.Development =
                    BiochemicalHistory.NextStage(stage, stage, false);

                // A dedicated pump needs twice the machinery of its first side activity.
                // Lower expression at this transition so it fits the old membrane budget.
                // Higher specific activity still improves transport at half expression.
                if (definition.Innovation == PhototrophicPathway.Pump && stage == 1)
                {
                    var upgrades = child.Organelles[existing].ModifiableUpgrades!;
                    float reduced = BacterialExpression.Clamp(upgrades.Expression * 0.5f);
                    double cost = BacterialExpression.Cost(upgrades.Expression, reduced);
                    if (cost <= mp)
                    {
                        upgrades.Expression = reduced;
                        mp -= cost;
                    }
                }

                return true;
            }

            if (definition.MPCost > mp || (lawk && !definition.LAWK) ||
                definition.IsIncompatibleWithMembrane(child.MembraneType))
            {
                return false;
            }

            var addition = new OrganelleTemplate(definition, new Hex(0, 0), 0);
            if (definition.Innovation != PhototrophicPathway.None)
            {
                addition.ModifiableUpgrades = new OrganelleUpgrades
                {
                    Development = 1,
                    Expression = definition.Innovation == PhototrophicPathway.Pump ? 0.5f : 1,
                };
            }
            else
            {
                // Keep the redox precursor weakly expressed in anoxic water. It still
                // pays its full acquisition cost and consumes membrane and protein space.
                addition.ModifiableUpgrades = new OrganelleUpgrades { Expression = 0.1f };
            }

            if (!BacterialSystemLayout.FindSpace(child.Organelles, addition))
                return false;

            child.Organelles.AddFast(addition, new List<Hex>(), new List<Hex>());
            mp -= definition.MPCost;
            return true;
        }
    }

    private static int Development(MicrobeSpecies cell, PhototrophicPathway pathway)
    {
        foreach (var system in cell.Organelles)
        {
            if (system.Definition.Innovation == pathway)
                return system.Upgrades?.Development ?? 0;
        }

        return 0;
    }

    private static void CaptureLeafOccupants(Miche node, List<(Miche Leaf, Species? Occupant)> snapshot)
    {
        if (node.IsLeafNode())
        {
            snapshot.Add((node, node.Occupant));
            return;
        }

        foreach (var child in node.Children)
        {
            CaptureLeafOccupants(child, snapshot);
        }
    }

    // Keep the two routes comparable. Test identical cohorts against the same
    // residents before inserting any new species. Only the best local proposal
    // takes a place in the bounded shortlist. For the same parent a tie favours the cheaper addition.
    private void ConsiderPhotosystems(MicrobeSpecies parent, double mp)
    {
        if (!patch.Biome.TryGetCompound(Compound.Sunlight, CompoundAmountType.Biome, out var light) ||
            light.Ambient < BiochemicalHistory.MinimumLight)
        {
            return;
        }

        var definition = SimulationParameters.Instance.GetOrganelleType("chromatophore");
        if (!definition.AutoEvoCanPlace || !definition.RequiresPhototrophicAdaptation)
            return;

        int index = FindSystem(parent, definition);
        if (index >= 0 && (parent.Organelles[index].Upgrades?.Expression ?? 1) >= 1)
            return;

        if (!AddOrganelleAnywhere.CanRecruitPhotosystems(parent))
        {
            Record(null, "Blocked", "Prerequisites", 0);
            return;
        }

        Test(false);
        Test(true);

        void Test(bool shift)
        {
            var candidate = AddOrganelleAnywhere.RecruitPhotosystem(parent, mp, worldSettings.LAWK, shift,
                out double spent);
            var trace = Record(candidate, shift ? "Reallocate" : "Add", candidate == null ?
                "Unavailable" : "Rank", spent);
            if (candidate == null)
                return;

            candidate.OnAttemptedInAutoEvo(true, false, specializationMemory);
            double capacity = EvaluateTrial(parent, candidate);
            if (trace != null)
                trace.Supported = capacity;

            if (capacity <= photosystem.Value)
                return;

            photosystem = (new Mutation(parent, candidate, RunResults.NewSpeciesType.FillNiche), capacity);
            selectedPhotosystem = trace;
        }

        PopulationAccounting.PhototrophyTrial? Record(MicrobeSpecies? cell, string route, string target, double cost)
        {
            if (profile == null)
                return null;

            photosystemTrials ??= new List<PopulationAccounting.PhototrophyTrial>();
            var row = new PopulationAccounting.PhototrophyTrial(patch.ID, parent, cell, false, null,
                Development(parent, PhototrophicPathway.Iron), Development(parent, PhototrophicPathway.Pump), target)
            {
                Route = route,
                First = index < 0,
                Spent = cell == null ? 0 : cost,
                TrialSize = cell == null ? 0 : PopulationDynamics.MinorityDensity(patch.GetSpeciesDensity(parent)),
            };
            photosystemTrials.Add(row);
            return row;
        }
    }

    private double EvaluateTrial(Species parent, Species candidate)
    {
        innovationTrial ??= new ResourceCompetition();
        return innovationTrial.TrialCapacity(parent, candidate, patch, miche!, cache,
            worldSettings.AutoEvoConfiguration.StrictNicheCompetition);
    }

    // A resident can support a rare variant without losing its entire niche.
    // Limit this to one novel intermediate per patch and never take founders
    // from a sibling that won a niche. The full population pass checks it again.
    private string ConsiderMinority(Mutation proposal, HashSet<Species> occupants)
    {
        if (proposal.MutatedSpecies is not MicrobeSpecies candidate ||
            proposal.ParentSpecies is not MicrobeSpecies { PlayerSpecies: false } parent)
        {
            return "Ineligible";
        }

        if (occupants.Contains(candidate))
            return "WonNiche";
        if (!occupants.Contains(parent))
            return "ParentDisplaced";
        double density = patch.GetSpeciesDensity(parent);
        if (density <= 0)
            return "AbsentParent";

        if (HasWinningSibling(parent, occupants))
            return "SiblingWon";

        if (CheckInnovation(candidate) is { } rejection)
            return rejection;

        double support = EvaluateTrial(parent, candidate);
        if (support <= PopulationDynamics.MinorityDensity(density))
            return "InsufficientSupport";

        minority = candidate;
        minoritySupport = support;
        return "Admitted";
    }

    private bool HasWinningSibling(Species parent, HashSet<Species> occupants)
    {
        foreach (var trial in mutationsToTry)
        {
            if (trial.ParentSpecies == parent && occupants.Contains(trial.MutatedSpecies))
                return true;
        }

        return false;
    }

    private string? CheckInnovation(MicrobeSpecies candidate)
    {
        // Distinguish acquiring a redox partner from merely having a pump. The first
        // weak fixation reaction may also coexist with its heterotrophic ancestor.
        var parameters = SimulationParameters.Instance;
        var oxygenic = parameters.GetOrganelleType("chromatophore");
        var redox = parameters.GetOrganelleType("rusticyanin");
        int pump = Development(candidate, PhototrophicPathway.Pump);
        int iron = Development(candidate, PhototrophicPathway.Iron);
        bool recruiting = ReferenceEquals(candidate, photosystem.Candidate.MutatedSpecies);
        if (!recruiting && (iron > 1 || (iron == 0 && pump == 0)))
            return "IneligibleStage";

        // Don't repeatedly introduce the same pathway after it has established locally.
        bool paired = FindSystem(candidate, redox) >= 0;
        foreach (var (resident, count) in patch.SpeciesInPatch)
        {
            if (count <= 0 || resident is not MicrobeSpecies cell)
                continue;

            if (recruiting)
            {
                if (FindSystem(cell, oxygenic) >= 0)
                    return "AlreadyPresent";
            }
            else if (iron == 1)
            {
                if (FindSystem(cell, parameters.GetOrganelleType("photoferrotrophy")) >= 0)
                    return "AlreadyPresent";
            }
            else if (Development(cell, PhototrophicPathway.Pump) >= pump && (!paired || FindSystem(cell, redox) >= 0))
            {
                return "AlreadyPresent";
            }
        }

        return null;
    }

    private void DeferBlockedFounders(RunResults results)
    {
        // Use the same reserved shortlist in its existing order. These are local defence,
        // hunting and metabolic proposals that have already paid the normal mutation costs.
        // Never give a winner that failed its own screen a second, smaller cohort.
        speciesWorkMemory.Clear();
        miche!.GetOccupants(speciesWorkMemory);
        for (int i = 0; i < reserved; ++i)
        {
            var proposal = mutationsToTry[i];
            if (proposal.ParentSpecies is not MicrobeSpecies { PlayerSpecies: false } parent ||
                proposal.MutatedSpecies is not MicrobeSpecies cell || newOccupantsWorkMemory.Contains(cell) ||
                (speciesWorkMemory.Contains(parent) && !HasWinningSibling(parent, speciesWorkMemory)))
            {
                continue;
            }

            bool precursor = ReferenceEquals(phototroph.Candidate.MutatedSpecies, cell);
            bool recruiting = ReferenceEquals(photosystem.Candidate.MutatedSpecies, cell);
            if ((precursor || recruiting) && CheckInnovation(cell) != null)
                continue;

            var trace = precursor ? precursorTrial : recruiting ? selectedPhotosystem : null;
            results.DeferFounder(patch.ID, new RunResults.FounderAlternative(parent, cell, proposal.AddType,
                random, trace));
        }
    }

    private void RestoreRejectedOccupants(RunResults results)
    {
        // For any leaf node occupied by a mutant that was rejected, restore the previous occupant.
        if (rejectedMutations.Count == 0)
            return;

        foreach (var (leaf, previousOccupant) in leafOccupantsBeforeMutations)
        {
            if (leaf.Occupant != null && rejectedMutations.Contains(leaf.Occupant))
                leaf.Occupant = previousOccupant;
        }

        // Only the preliminary loss of a parent's last niche is reversible here. Do not
        // reopen failed bids, take another minority slot, or displace a surviving sibling.
        if (!ReconsiderFounders || minority != null || (!displacedPhotosystemParent && !displacedPrecursorParent))
            return;

        speciesWorkMemory.Clear();
        miche!.GetOccupants(speciesWorkMemory);
        if (displacedPhotosystemParent)
            Retry(photosystem.Candidate, selectedPhotosystem);

        if (minority == null && displacedPrecursorParent)
            Retry(phototroph.Candidate, precursorTrial);

        void Retry(Mutation proposal, PopulationAccounting.PhototrophyTrial? trace)
        {
            if (!speciesWorkMemory.Contains(proposal.ParentSpecies))
                return;

            string decision = ConsiderMinority(proposal, speciesWorkMemory);
            if (trace != null)
                trace.RetryDecision = decision;

            if (minority == null)
                return;

            var cell = (MicrobeSpecies)proposal.MutatedSpecies;
            var parent = (MicrobeSpecies)proposal.ParentSpecies;
            cell.OnEdited();
            MutationLogicFunctions.NameNewSpecies(random, cell, parent);
            MutationLogicFunctions.ColourNewMicrobeSpecies(random, cell, parent);
            results.AddPossibleMutation(cell, new KeyValuePair<Patch, double>(patch, minoritySupport),
                proposal.AddType, parent, true);
            if (trace != null)
                trace.Estimate = minoritySupport;
        }
    }

    // Laboratory only. Replay a small split even when an earlier admission rule
    // prevented the real test. Never change a niche, donor count or withdrawal.
    private void TracePrecursor(PopulationAccounting.PhototrophyTrial trial, string decision,
        Miche? organic, Species? opponent, bool heldOrganic)
    {
        var parent = (MicrobeSpecies)phototroph.Candidate.ParentSpecies;
        var candidate = trial.Candidate!;
        var redox = SimulationParameters.Instance.GetOrganelleType("rusticyanin");
        var trace = new PopulationAccounting.PrecursorTrial
        {
            ParentPopulation = patch.GetSpeciesSimulationPopulation(parent),
            ParentPump = Development(parent, PhototrophicPathway.Pump),
            ParentRedox = FindSystem(parent, redox) >= 0,
            CandidateRedox = FindSystem(candidate, redox) >= 0,
        };

        trial.Precursor = trace;
        trial.MinorityDecision = decision;
        if (trial.Development != 0)
            return;

        var observationCache = new SimulationCache(worldSettings);
        double density = patch.GetSpeciesDensity(parent);
        if (density > 0)
        {
            trial.TrialSize = PopulationDynamics.MinorityDensity(density);
            trial.Supported = new ResourceCompetition().TrialCapacity(parent, candidate, patch, miche!,
                observationCache, worldSettings.AutoEvoConfiguration.StrictNicheCompetition, trace);
        }

        if (organic == null)
        {
            trace.Contest = "Absent";
            return;
        }

        if (opponent == null)
        {
            trace.Contest = heldOrganic ? "Held" : "Blocked";
            return;
        }

        trace.Contest = heldOrganic ? "Displaced" : "Lost";
        trace.Competitor = ReferenceEquals(opponent, parent) ? "Parent" : "Resident";
        foreach (var mutation in mutationsToTry)
        {
            if (ReferenceEquals(mutation.MutatedSpecies, opponent))
            {
                trace.Competitor = ReferenceEquals(mutation.ParentSpecies, parent) ? "Sibling" : "OtherMutant";
                break;
            }
        }

        // Use the same traversal and weighted pairwise scores as Miche.InsertSpecies.
        // A zero score prunes the branch before the total margin is considered.
        trace.Pressures = new List<PopulationAccounting.PressureComparison>();
        foreach (var node in organic.BackTraversal(new List<Miche>()))
        {
            var pressure = node.Pressure;
            float proposed = pressure.Score(candidate, patch, observationCache);
            float rival = pressure.Score(opponent, patch, observationCache);
            float margin = pressure.WeightedComparedScores(proposed, rival);
            trace.Pressures.Add(new PopulationAccounting.PressureComparison(pressure.GetType().Name,
                proposed, rival, float.IsFinite(margin) ? margin : null));
            if (!SelectionPressure.HasAccess(proposed))
            {
                trace.Contest = "Blocked";
                break;
            }
        }
    }

    private string DiagnoseTrial(MicrobeSpecies trial, bool oxygenic = false)
    {
        bool fixation = oxygenic || Development(trial, PhototrophicPathway.Iron) > 0;
        foreach (var (leaf, _) in leafOccupantsBeforeMutations)
        {
            bool target = fixation ?
                leaf.Pressure is EnvironmentalCompoundPressure pressure &&
                pressure.GetUsedCompoundType() == Compound.Sunlight :
                leaf.Pressure is DissolvedOrganicPressure;
            if (!target)
                continue;

            if (ReferenceEquals(leaf.Occupant, trial))
                return "Won";

            foreach (var node in leaf.BackTraversal(new List<Miche>()))
            {
                if (!SelectionPressure.HasAccess(cache.GetPressureScore(node.Pressure, patch, trial)))
                    return node.Pressure.GetType().Name;
            }

            return "Competition";
        }

        return "Absent";
    }

    private void PruneMutations(List<Mutant> addResultsTo, Species parent, List<Mutant> mutated)
    {
        if (mutated.Count == 0)
            return;

        long start = profile == null ? 0 : Stopwatch.GetTimestamp();
        foreach (var variant in mutated)
        {
            if (mutationSorter.Passes(parent, variant.Species))
                addResultsTo.Add(variant);
        }

        if (profile != null)
        {
            profile.Candidates += mutated.Count;
            profile.PruningMs += Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }
    }

    private void GetTopMutations(List<Mutant> result,
        List<Mutant> mutated, int amount, MutationSorter sorter)
    {
        result.Clear();

        long start = profile == null ? 0 : Stopwatch.GetTimestamp();
        mutated.Sort(sorter);

        if (profile != null)
        {
            profile.Sorted += mutated.Count;
            profile.SortingMs += Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }

        foreach (var tuple in mutated)
        {
            result.Add(tuple);
            if (result.Count >= amount)
                break;
        }
    }

    private void Reserve((Mutation Candidate, double Value) choice, ref int reserved)
    {
        if (choice.Value <= 0)
            return;

        // A defence can already be among the candidates from the standard search.
        int index = mutationsToTry.IndexOf(choice.Candidate);
        if (index >= 0)
            mutationsToTry.RemoveAt(index);

        mutationsToTry.Insert(reserved++, choice.Candidate);
    }

    private void ConsiderDefences(MicrobeSpecies parent, List<Mutant> variants)
    {
        foreach (var variant in variants)
        {
            var group = (MicrobeSpecies)variant.Species;
            if (group.ColonySize <= parent.ColonySize)
                continue;

            double blocked = 0;
            foreach (var (resident, population) in patch.SpeciesInPatch)
            {
                if (population <= 0 || resident.ID == parent.ID ||
                    !cache.ColonyPreventsFeeding(resident, group) ||
                    (parent.ColonySize > 1 && cache.ColonyPreventsFeeding(resident, parent)))
                {
                    continue;
                }

                float before = PredationEffectivenessPressure.ScoreAgainst(resident, parent, patch, cache);
                if (before <= 0)
                    continue;

                // Weapons can remain effective even after engulfment becomes impossible.
                float after = PredationEffectivenessPressure.ScoreAgainst(resident, group, patch, cache);
                blocked += patch.GetSpeciesDensity(resident) *
                    Math.Max(0, before / (before + 0.5) - after / (after + 0.5));
            }

            if (blocked <= 0)
                continue;

            double value = blocked * GeneralAvoidPredationSelectionPressure.ForagingFactor(group, patch, cache) /
                MichePopulation.CalculateIndividualCost(group, patch.Biome, cache);
            ref var best = ref (group.CompactColony ? ref rosette : ref chain);
            if (value > best.Value)
                best = (new Mutation(parent, group, RunResults.NewSpeciesType.SplitDueToMutation), value);
        }
    }

    private void ConsiderHunter(MicrobeSpecies parent, double mp)
    {
        MicrobeSpecies? target = null;
        double bestFood = 0;
        var shape = parent.Morphology;
        foreach (var (resident, population) in patch.SpeciesInPatch)
        {
            if (resident.ID == parent.ID || resident is not MicrobeSpecies prey || population <= 0)
                continue;

            int volume = HuntingVolume(parent, prey);
            var candidate = parent.Morphology with { VolumeChange = volume - 100 };
            if (volume == 0 || parent.Morphology.MutationCostTo(candidate) > mp ||
                !PredationEffectivenessPressure.CanDigest(parent, prey))
            {
                continue;
            }

            var supply = ResourceSupply.FromPrey(prey, population);
            double food = supply.Available / candidate.RelativeVolume;
            if (food <= bestFood)
                continue;

            bestFood = food;
            target = prey;
            shape = candidate;
        }

        if (target == null)
            return;

        // Behaviour changes are free like ChangeBehaviorScore. Physical growth spends normal MP.
        float aggression = Math.Min(Constants.MAX_SPECIES_AGGRESSION, parent.Behaviour.Aggression + 100);
        if (aggression == parent.Behaviour.Aggression && shape == parent.Morphology)
            return;

        var candidateHunter = parent.Clone(true);
        candidateHunter.Morphology = shape;
        candidateHunter.ModifiableBehaviour.Aggression = aggression;
        candidateHunter.OnAttemptedInAutoEvo(true, false, specializationMemory);
        float attack = PredationEffectivenessPressure.ScoreAgainst(candidateHunter, target, patch, cache);
        if (attack <= 0)
            return;

        if (huntingTargets == null)
        {
            huntingTargets = new List<Miche>();
            miche!.GetLeafNodes(huntingTargets, node => node.Pressure is PredationEffectivenessPressure);
        }

        huntingTrial ??= new ResourceCompetition();
        double value = huntingTrial.HuntingReturn(parent, candidateHunter, target, patch, huntingTargets,
            cache, worldSettings.AutoEvoConfiguration.StrictNicheCompetition);
        if (value >= 1 && value > hunter.Value)
            hunter = (new Mutation(parent, candidateHunter, RunResults.NewSpeciesType.FillNiche), value);
    }

    private void AddRandomMutations(List<Mutant> result,
        List<Mutant> mutated, int amount)
    {
        mutated.Shuffle(random);

        foreach (var tuple in mutated)
        {
            result.Add(tuple);
            if (result.Count >= amount)
                break;
        }
    }

    private PopulationAccounting.ColonySearch GetColonyTrial(MicrobeSpecies cell)
    {
        var key = (cell.ColonySize, cell.CompactColony);
        if (!colonyTrials!.TryGetValue(key, out var trial))
        {
            trial = new PopulationAccounting.ColonySearch(patch.ID, cell.ColonySize, cell.CompactColony);
            colonyTrials.Add(key, trial);
        }

        return trial;
    }

    private void GetMutationsForSpecies(Species species, int speciesInPatch, Species? trueParent = null)
    {
        // We avoid auto-evo taking forever by skipping any (probably player) species that has far too many cells
        if (species is MulticellularSpecies { GameplayCells.Count: > Constants.AUTO_EVO_CUTOFF_CELL_COUNT })
            return;

        double totalMP = Constants.BASE_MUTATION_POINTS * worldSettings.AIMutationMultiplier;

        generateMutationsWorkingMemory.Clear();
        pressureStack.Clear();

        var inputSpecies = generateMutationsWorkingMemory.GetMutationsAtDepth(0);
        inputSpecies.Add(new Mutant(species, totalMP));

        long start = profile == null ? 0 : Stopwatch.GetTimestamp();
        if (!ExhaustivePreySearch)
            SamplePrey(patch, species.ID, searchSeed, preyRanks, sampledPrey);

        GenerateMutations(species, miche!, 1, false, speciesInPatch, trueParent);
        mutationSorter.Clear();
        if (species is MicrobeSpecies { IsBacteria: true, PlayerSpecies: false } bacterium)
            ConsiderPhotosystems(bacterium, totalMP);

        if (species is MicrobeSpecies { IsBacteria: true, PlayerSpecies: false, CanEngulf: true } cell)
            ConsiderHunter(cell, totalMP);

        if (species is MicrobeSpecies parent &&
            DevelopPhototrophy(parent, patch, totalMP, worldSettings.LAWK, out double remaining) is { } candidate)
        {
            // The regular search can combine proteins with local acclimation. Allow the
            // precursor trial the same option using only the unspent mutation points.
            var adapted = new ModifyEnvironmentalTolerance().MutationsOf(candidate, remaining,
                worldSettings.LAWK, random, patch.Biome, cache);
            if (adapted is { Count: > 0 })
                candidate = (MicrobeSpecies)adapted[0].Species;

            // Ordinary metabolic trials can also reduce discretionary movement at no MP
            // cost. A passively feeding precursor can trade activity for maintenance.
            if (candidate.Morphology.OrganicShare > 0 && Development(candidate, PhototrophicPathway.Iron) == 0)
            {
                var slower = new ChangeBehaviorScore(ChangeBehaviorScore.BehaviorAttribute.Activity, -150)
                    .MutationsOf(candidate, remaining, worldSettings.LAWK, random, patch.Biome, cache);
                if (slower is { Count: > 0 })
                    candidate = (MicrobeSpecies)slower[0].Species;
            }

            candidate.OnAttemptedInAutoEvo(true, false, specializationMemory);

            // Prioritise more advanced trials, breaking ties by the size of the resident cohort.
            int stage = Development(candidate, PhototrophicPathway.Iron);

            // A stage-two pump can specialise further even in iron-rich water. The alternative
            // enters the ordinary shortlist and competes for the same food as every other cell.
            if (stage == 1 && Development(parent, PhototrophicPathway.Pump) == 2 &&
                DevelopPhototrophy(parent, patch, totalMP, worldSettings.LAWK, out _, true) is { } alternative)
            {
                alternative.OnAttemptedInAutoEvo(true, false, specializationMemory);
                mutationsToTry.Add(new Mutation(parent, alternative, RunResults.NewSpeciesType.FillNiche));
            }

            stage = stage > 0 ? stage + 2 : Development(candidate, PhototrophicPathway.Pump);
            double value = stage + 1 - 1.0 / (1 + patch.GetSpeciesDensity(parent));
            if (value > phototroph.Value)
                phototroph = (new Mutation(parent, candidate, RunResults.NewSpeciesType.FillNiche), value);
        }

        if (profile != null)
            profile.SearchMs += Stopwatch.GetElapsedTime(start).TotalMilliseconds;

        // Only the shortlisted candidates can be used again. Release discarded variants and reuse
        // the dictionary storage for the next parent instead of retaining a whole patch of attempts.
        cache.Clear();
    }

    /// <summary>
    ///   Returns a new list of all species that have filled a predation miche to eat the provided species.
    /// </summary>
    /// <param name="result">List of species</param>
    /// <param name="micheTree">Miche tree to search</param>
    /// <param name="species">Species to search for Predation miches of</param>
    private void PredatorsOf(List<Species> result, Miche micheTree, Species species)
    {
        result.Clear();

        workMemory.Clear();
        predatorCalculationMemory2.Clear();

        micheTree.GetLeafNodes(predatorCalculationMemory2);

        foreach (var potentialMiche in predatorCalculationMemory2)
        {
            if (potentialMiche.Pressure is PredationEffectivenessPressure pressure && pressure.Prey == species)
            {
                potentialMiche.GetOccupants(workMemory);
            }
        }

        foreach (var predator in workMemory)
        {
            result.Add(predator);
        }
    }

    /// <summary>
    ///   Adds a new list of all possible species that might emerge in response to the provided pressures,
    ///   as well as a copy of the original species to <see cref="mutationsToTry"/>.
    /// </summary>
    private void GenerateMutations(Species baseSpecies, Miche currentMiche, int depth, bool lastChild,
        int speciesInPatch, Species? trueParent = null)
    {
        // A mutant keeps its parent's ID during search, so it cannot hunt this target.
        if (currentMiche.Pressure is PredationEffectivenessPressure target)
        {
            bool self = target.Prey.ID == baseSpecies.ID;
            bool skip = self || (sampledPrey.Count > 0 && !sampledPrey.Contains(target.Prey.ID));
            if (profile != null)
            {
                if (self)
                {
                    ++profile.SkippedSelf;
                }
                else if (skip)
                {
                    ++profile.PreyDeferred;
                }
                else
                {
                    ++profile.PreyConsidered;
                }
            }

            if (skip)
            {
                if (lastChild)
                    generateMutationsWorkingMemory.ClearDepth(depth - 1);

                return;
            }
        }

        var baseSpeciesMutant = new Mutant(baseSpecies,
            Constants.BASE_MUTATION_POINTS * worldSettings.AIMutationMultiplier);

        var inputSpecies = generateMutationsWorkingMemory.GetMutationsAtDepth(depth - 1);

        var outputSpecies = generateMutationsWorkingMemory.GetMutationsAtDepth(depth);
        outputSpecies.Clear();
        outputSpecies.AddRange(inputSpecies);

        pressureStack.Push(currentMiche.Pressure);
        mutationSorter.Setup(baseSpecies, pressureStack, profile);

        // TODO: avoid this temporary memory allocation somehow (this is slightly tricky as this method is called
        // recursively)
        var mutations = currentMiche.Pressure.Mutations.ToArray();
        mutations.Shuffle(random);

        bool lawk = worldSettings.LAWK;
        var maxVariants = Constants.MAX_VARIANTS_IN_MUTATIONS;

        // lower max variants for predation miches because compared to others it creates a lot of similar mutations
        if (currentMiche.Pressure is PredationEffectivenessPressure)
            maxVariants = Math.Max(maxVariants / speciesInPatch, 5);

        var halfMaxVariants = maxVariants / 2;

        foreach (var mutationStrategy in mutations)
        {
            temporaryMutations1.Clear();
            temporaryMutations1.AddRange(outputSpecies);
            temporaryMutations1.Add(baseSpeciesMutant);

            for (int i = 0; i < Constants.AUTO_EVO_MAX_MUTATION_RECURSIONS; ++i)
            {
                temporaryMutations2.Clear();

                foreach (var speciesTuple in temporaryMutations1)
                {
                    // For SelectionPressures that have a maximum score, no reason to generate mutations for species
                    // that already have the maximum score
                    var produceMutations = true;
                    if (currentMiche.Pressure.IsThresholdPressure)
                    {
                        var score = currentMiche.Pressure.Score(speciesTuple.Species, patch, cache);
                        if (score >= Constants.AUTO_EVO_THRESHOLD_MICHE_MAX_SCORE)
                            produceMutations = false;
                    }

                    List<Mutant>? mutated = null;
                    if (produceMutations)
                    {
                        // TODO: this seems like the longest part, so splitting this into multiple steps (maybe bundling
                        // up mutation strategies) would be good to have the auto-evo steps flow more smoothly
                        mutated = mutationStrategy switch
                        {
                            GeneralAvoidPredationSelectionPressure.ChangeColonySize colony =>
                                colony.Propose(speciesTuple.Species, speciesTuple.MP, patch),
                            AddOrganelleAnywhere add => add.GenerateOrganelleAdditionMutants(speciesTuple.Species,
                                speciesTuple.MP, lawk, random, true),
                            _ => mutationStrategy.MutationsOf(speciesTuple.Species, speciesTuple.MP, lawk, random,
                                patch.Biome, cache),
                        };
                    }

                    if (mutated != null)
                    {
                        // Multiple pressures can modify one lineage in the same generation. Compare against
                        // the unmodified ancestor before scoring, even if a strategy removed and reacquired a system.
                        if (baseSpecies is MicrobeSpecies { IsBacteria: true } parent)
                        {
                            for (int j = mutated.Count - 1; j >= 0; --j)
                            {
                                if (mutated[j].Species is MicrobeSpecies { IsBacteria: true } child &&
                                    !BacterialExpression.WithinGenerationLimit(parent, child))
                                {
                                    mutated.RemoveAt(j);
                                }
                            }

                            if (mutated.Count == 0)
                                continue;
                        }

                        // Make sure the species stats are up to date as pruning will calculate scores etc.
                        foreach (var tuple in mutated)
                        {
#if DEBUG
                            if (tuple.Species.AutoEvoAttemptCache != 0)
                                throw new Exception("Mutation shouldn't have a cache number yet");
#endif

                            if (tuple.Species is MicrobeSpecies microbe)
                            {
                                microbe.OnAttemptedInAutoEvo(true, false, specializationMemory);
                            }
                            else
                            {
                                tuple.Species.OnAttemptedInAutoEvo(true, false);
                            }

                            // If the visual hash of a species needs to be consistent while in the cache, then this
                            // would need to be called
                            // tuple.Species.OnEdited();
                        }

                        if (mutationStrategy is GeneralAvoidPredationSelectionPressure.ChangeColonySize &&
                            ReferenceEquals(speciesTuple.Species, baseSpecies) && baseSpecies is MicrobeSpecies cell)
                        {
                            ConsiderDefences(cell, mutated);
                        }

                        int start = temporaryMutations2.Count;
                        PruneMutations(temporaryMutations2, speciesTuple.Species, mutated);
                        if (colonyTrials != null &&
                            mutationStrategy is GeneralAvoidPredationSelectionPressure.ChangeColonySize)
                        {
                            foreach (var variant in mutated)
                            {
                                if (variant.Species is MicrobeSpecies { ColonySize: > 1 } proposal)
                                    ++GetColonyTrial(proposal).Proposed;
                            }

                            for (int j = start; j < temporaryMutations2.Count; ++j)
                            {
                                if (temporaryMutations2[j].Species is MicrobeSpecies { ColonySize: > 1 } passed)
                                    ++GetColonyTrial(passed).Passed;
                            }
                        }
                    }
                }

                temporaryMutations1.Clear();
                PruneMutations(temporaryMutations1, baseSpecies, temporaryMutations2);

                // This section is complicated to look at, but essentially:
                // If the number of temporary species going into the next round would be too many,
                // prune also the pre-mutation species, and then select the top + a random selection of all species
                // But, if the number of species falls too low after pruning,
                // fall back to selecting pre-pruning, pre-mutation species
                if (temporaryMutations1.Count + outputSpecies.Count > maxVariants)
                {
                    PruneMutations(temporaryMutations1, baseSpecies, outputSpecies);
                    GetTopMutations(temporaryMutations2, temporaryMutations1, halfMaxVariants, mutationSorter);

                    var remainingVariants = halfMaxVariants - temporaryMutations1.Count;
                    if (remainingVariants > 0)
                    {
                        temporaryMutations1.Clear();
                        GetTopMutations(temporaryMutations1, outputSpecies, remainingVariants, mutationSorter);
                        temporaryMutations2.AddRange(temporaryMutations1);
                        AddRandomMutations(temporaryMutations2, outputSpecies, halfMaxVariants);
                    }
                    else
                    {
                        AddRandomMutations(temporaryMutations2, temporaryMutations1, halfMaxVariants / 2);
                        temporaryMutations1.Clear();
                        GetTopMutations(temporaryMutations1, outputSpecies, halfMaxVariants / 2, mutationSorter);
                        temporaryMutations2.AddRange(temporaryMutations1);
                    }

                    outputSpecies.Clear();
                    outputSpecies.AddRange(temporaryMutations2);
                }
                else
                {
                    outputSpecies.AddRange(temporaryMutations1);
                }

                if (temporaryMutations1.Count == 0)
                    break;

                if (!mutationStrategy.Repeatable)
                    break;
            }
        }

        if (lastChild)
            generateMutationsWorkingMemory.ClearDepth(depth - 1);

        if (currentMiche.IsLeafNode())
        {
            lastGeneratedMutations.Clear();

            GetTopMutations(temporaryMutations1, outputSpecies, worldSettings.AutoEvoConfiguration.MutationsPerSpecies,
                mutationSorter);
            foreach (var topMutation in temporaryMutations1)
            {
                lastGeneratedMutations.Add(topMutation.Species);
            }

            var resultType = (currentMiche.Occupant == baseSpecies) ?
                RunResults.NewSpeciesType.SplitDueToMutation :
                RunResults.NewSpeciesType.FillNiche;

            foreach (var species in lastGeneratedMutations)
            {
                // If there is a designated parent species different from the base species, use that.
                if (trueParent != null)
                {
                    mutationsToTry.Add(new Mutation(trueParent, species, RunResults.NewSpeciesType.SplitDueToMutation));
                }
                else
                {
                    mutationsToTry.Add(new Mutation(baseSpecies, species, resultType));
                }
            }

            pressureStack.Pop();
        }
        else
        {
            // Prune out any results that don't improve this branch
            temporaryMutations1.Clear();
            PruneMutations(temporaryMutations1, baseSpecies, outputSpecies);
            outputSpecies.Clear();
            outputSpecies.AddRange(temporaryMutations1);

            if (outputSpecies.Count != 0)
            {
                int childCount = currentMiche.Children.Count;
                int index = 0;

                foreach (var child in currentMiche.Children)
                {
                    bool isLast = index == childCount - 1;
                    GenerateMutations(baseSpecies, child, depth + 1, isLast, speciesInPatch, trueParent);
                    ++index;
                }
            }

            pressureStack.Pop();
        }
    }

    private MulticellularSpecies? AttemptBecomingMulticellular(MicrobeSpecies baseMicrobeSpecies)
    {
        // We don't generate new Multicellular species for the player species.
        if (baseMicrobeSpecies.PlayerSpecies)
            return null;

        var organelles = baseMicrobeSpecies.Organelles;

        // Right now the only requirement for becoming multicellular is that the species has a Binding Agent.
        // (the in-gameplay requirement of having a colony of size 5 can be supposed to happen anytime)
        // If more requirements are added for the player, that should extend to auto-evo as well.
        var hasBindingFeature = false;
        var count = organelles.Count;
        for (int i = 0; i < count; ++i)
        {
            if (organelles[i].Definition.HasBindingFeature)
            {
                hasBindingFeature = true;
                break;
            }
        }

        if (!hasBindingFeature)
            return null;

        var newSpecies = baseMicrobeSpecies.GenerateMulticellularVersion(true, hexTemporaryMemory1,
            hexTemporaryMemory2, hexTemporaryMemory3, true);
        newSpecies.OnAttemptedInAutoEvo(true, false);
        return newSpecies;
    }

    private record struct Mutation(Species ParentSpecies, Species MutatedSpecies, RunResults.NewSpeciesType AddType);

    /// <summary>
    ///   One patch, one parent and one fixed path of pressures. Every node calls Setup before
    ///   pruning or sorting. A parent node never resumes scoring after descending into its children.
    /// </summary>
    internal sealed class MutationSorter(Patch patch, SimulationCache cache) : IComparer<Mutant>
    {
        // Reuse only within one branch. Strength depends on the species, not its remaining MP.
        // Reference identity keeps different variants with the same species ID separate.
        private readonly Dictionary<Species, float> strengths = new(ReferenceEqualityComparer.Instance);

        // Use the unique attempt number assigned before pruning to avoid hashing every rejected cell.
        private readonly Dictionary<int, bool> decisions = new();
        private readonly List<float> baseScores = new();

        // Use the concrete Stack type to avoid allocating an enumerator in GetStrength.
        private Stack<SelectionPressure> pressures = null!;
        private Species baseSpecies = null!;
        private PopulationAccounting.MutationProfile? profile;

        public void Setup(Species species, Stack<SelectionPressure> selectionPressures,
            PopulationAccounting.MutationProfile? accounting)
        {
            Clear();
            pressures = selectionPressures;
            baseSpecies = species;
            profile = accounting;
        }

        public void Clear()
        {
            strengths.Clear();
            decisions.Clear();
            baseScores.Clear();
        }

        public bool Passes(Species parent, Species candidate)
        {
            // A strategy first compares against its immediate precursor, which may be a
            // temporary variant. Only comparisons against the original parent are reusable.
            int attempt = candidate.AutoEvoAttemptCache;
            bool original = ReferenceEquals(parent, baseSpecies);
            if (original && attempt != 0 && decisions.TryGetValue(attempt, out bool passed))
            {
                if (profile != null)
                    ++profile.ReusedDecisions;

                return passed;
            }

            var combinedScores = 0.0;
            int index = 0;
            foreach (var pressure in pressures)
            {
                // Most variants are pruned. Keep the score that would otherwise repeat a scan
                // of every resident predator on each subsequent pruning pass.
                float score = pressure is GeneralAvoidPredationSelectionPressure ?
                    cache.GetPressureScore(pressure, patch, candidate) :
                    pressure.Score(candidate, patch, cache);
                float previous = original ?
                    BaseScore(index, pressure) :
                    cache.GetPressureScore(pressure, patch, parent);
                ++index;

                bool hasAccess = SelectionPressure.HasAccess(score);
                bool hadAccess = SelectionPressure.HasAccess(previous);

                // Break if the mutation fails a new pressure check.
                if (!hasAccess && hadAccess)
                {
                    combinedScores = -1;
                    break;
                }

                // Never prune if the mutation succeeds a new pressure check because the parent
                // does not fill the same niche.
                if (hasAccess && !hadAccess)
                {
                    combinedScores = 1;
                    break;
                }

                combinedScores += pressure.WeightedComparedScores(score, previous);
            }

            // Ties supply variety. Preserve duplicates in the output and the order of random draws.
            passed = combinedScores >= 0;
            if (original && attempt != 0)
                decisions.Add(attempt, passed);

            return passed;
        }

        public int Compare(Mutant x, Mutant y)
        {
            var strengthX = GetStrength(x);
            var strengthY = GetStrength(y);

            if (strengthX > strengthY)
                return -1;

            if (strengthY > strengthX)
                return 1;

            if (x.MP > y.MP)
                return -1;

            if (x.MP < y.MP)
                return 1;

            return 0;
        }

        private float BaseScore(int index, SelectionPressure pressure)
        {
            if (index == baseScores.Count)
                baseScores.Add(cache.GetPressureScore(pressure, patch, baseSpecies));

            return baseScores[index];
        }

        private float GetStrength(Mutant mutant)
        {
            if (strengths.TryGetValue(mutant.Species, out var strength))
                return strength;

            strength = 0.0f;
            int index = 0;
            foreach (var pressure in pressures)
            {
                float previous = BaseScore(index, pressure);
                float score = cache.GetPressureScore(pressure, patch, mutant.Species);
                strength += pressure.WeightedComparedScores(score, previous);
                ++index;
            }

            if (profile != null)
                ++profile.StrengthEvaluations;

            strengths.Add(mutant.Species, strength);
            return strength;
        }
    }

    /// <summary>
    ///   Working memory used to reduce memory allocations in <see cref="GenerateMutations"/>.
    /// </summary>
    private class GenerateMutationsWorkingMemory
    {
        private readonly List<List<Mutant>> currentSpecies = new();

        public List<Mutant> GetMutationsAtDepth(int depth)
        {
            while (currentSpecies.Count <= depth)
                currentSpecies.Add(new List<Mutant>());

            var result = currentSpecies[depth];

            return result;
        }

        public void ClearDepth(int depth)
        {
            currentSpecies[depth].Clear();
        }

        public void Clear()
        {
            foreach (var speciesList in currentSpecies)
            {
                speciesList.Clear();
            }
        }
    }
}
