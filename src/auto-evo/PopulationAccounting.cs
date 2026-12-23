namespace AutoEvo;

using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
///   Optional, transient laboratory observations. References resolve to final IDs after species registration.
/// </summary>
internal sealed class PopulationAccounting
{
    private readonly Dictionary<Species, Species> successors = new(ReferenceEqualityComparer.Instance);

    public List<ColonySearch> ColonyTrials { get; } = new();

    public List<MutationProfile> MutationProfiles { get; } = new();

    public AllocationProfile? Allocation { get; set; }
    public double MigrationMs { get; set; }
    public double DiscoveryMs { get; set; }
    public List<object> DiscoveryAwards { get; } = new();

    // Historical HoldsNiche flag for comparing lab runs. These occupants have no allocation rights.
    public Dictionary<Patch, HashSet<Species>> OpeningOccupants { get; } = new();

    public List<Source> Sources { get; } = new();
    public List<Outcome> Results { get; } = new();
    public List<object> Water { get; } = new();

    public IEnumerable<object> CladeFlux => Clades.Select(row => new
    {
        row.Patch,
        row.Budget.Identity.ID,
        row.Budget.Fitness,
        row.Budget.NetATP,
        row.Budget.Nitrogen,
        row.Budget.Phosphorus,
        NitrogenLimit = double.IsFinite(row.Budget.NitrogenLimit) ? (double?)row.Budget.NitrogenLimit : null,
        row.Budget.PhosphorusLimit,
        row.Budget.Primary,
        row.Budget.Food,
        Niches = row.Budget.Niches.Order(StringComparer.Ordinal).ToArray(),
        Routes = row.Budget.Routes.Select(r => new
        {
            Source = r.Source.ToString(),
            Donor = r.Donor.ToString(),
            r.Need,
        }),
    });

    public NutrientCohort[]? Nutrients { get; private set; }

    public List<object> DispersalTrials { get; } = new();
    public List<PhototrophyTrial> PhototrophyTrials { get; } = new();
    public List<PhototrophyTrial> PhotosystemTrials { get; } = new();
    public List<object> Transfers { get; } = new();
    public List<object> Rejections { get; } = new();
    public List<object> FounderRechecks { get; } = new();
    public List<object> Adjustments { get; } = new();
    public List<object> DensityTransfers { get; } = new();

    public IEnumerable<object> Outcomes => Results.Select(r => new
    {
        successors.GetValueOrDefault(r.Species, r.Species).ID,
        r.Patch,
        Founder = r.Parent.HasValue,
        r.Parent,
        r.Previous,
        r.Opening,
        r.FoundingDensity,
        r.FeedingDensity,
        r.Eligible,
        r.HoldsNiche,
        r.Capacity,
        r.Killed,
        Births = Math.Max(0, r.Population - r.Opening + r.Killed),
        Deaths = Math.Max(r.Killed, r.Opening - r.Population),
        r.Energy,
        r.Cost,
        r.OrganicShare,
        r.HydrolaseShare,
        r.Population,
        SettledDensity = r.SettledDensity ?? r.Population,
    });

    // Capture cell mass at selection, before a successor can replace its parent in place.
    // Resolve IDs here, after registration, just as for the matching demographic outcomes.
    public IEnumerable<object> OrganicMatter => Results.Select(r => new
    {
        successors.GetValueOrDefault(r.Species, r.Species).ID,
        r.Patch,
        Founder = r.Parent.HasValue,
        r.Flux,
    });

    public IEnumerable<object> Budgets => Sources.Select(s => new
    {
        s.Patch,
        s.Leaf,
        s.Pressure,
        s.Available,
        s.Accessible,
        s.Processable,
        Compound = s.Supply.Organic switch
        {
            ParticulateOrganicPressure => "POM",
            DissolvedOrganicPressure => "DOM",
            _ => s.Supply.Compound.ToString(),
        },
        Exuded = s.Supply.ExudedBiomass(s.Allocated),
        s.Supply.IsPrey,
        Hunt = s.Supply.Prey is { } prey ? new
        {
            Prey = successors.GetValueOrDefault(prey, prey).ID,
            s.PreyFounder,
            s.Supply.Exposed,
            Biomass = s.Supply.PreyBiomass,
            s.Supply.EnergyPerKill,
            s.Demand,
            s.Killed,
        }
        : null,
        s.Supply.Chunk,
        s.Supply.Stock,
        s.Supply.MaxWithdrawal,
        s.Allocated,
        Unused = Math.Max(0, s.Available - s.Allocated),
        Awards = s.Awards.Select(a => new
        {
            successors.GetValueOrDefault(a.Recipient, a.Recipient).ID,
            a.Founder,
            a.Energy,
            a.Performance,
            a.Limit,
            a.RunoffOnly,
            a.IronEnergy,
            Donor = a.Donor.ToString(),
            a.DonorPicomoles,
        }),
    });

    private List<(int Patch, CladeBudget Budget)> Clades { get; } = new();

    public void RecordClade(int patch, CladeBudget budget)
    {
        Clades.Add((patch, budget));
    }

    public void Rebind(Species candidate, Species parent)
    {
        successors[candidate] = parent;
    }

    // IDs have settled, but the original phenotypes and opening water still exist. Keep the
    // laboratory calculation independent of the caches used to select and score mutations.
    public void CaptureNutrients(GameWorld world)
    {
        var cache = new SimulationCache(world.WorldSettings);
        if (Clades.Count > 0)
        {
            // The winning representative has already competed, but its parent still holds the
            // previous design until ApplyResults. Capture the actual cost on the selection side.
            Nutrients = Clades.Select((row, index) =>
            {
                var design = row.Budget.Design;
                var cost = cache.GetTotalReproductionCost(design);
                return new NutrientCohort(row.Budget.Identity.ID, row.Patch, Results[index].Parent.HasValue,
                    cost[Compound.Ammonia], cost[Compound.Phosphates],
                    ReproductionCompoundPressure.FeasibleAmmonia(design, world.Map.Patches[row.Patch], cache));
            }).ToArray();
            return;
        }

        Nutrients = Results.Select(r => new NutrientCohort(successors.GetValueOrDefault(r.Species, r.Species).ID,
            r.Patch, r.Parent.HasValue, cache.GetTotalReproductionCost(r.Species)[Compound.Ammonia],
            cache.GetTotalReproductionCost(r.Species)[Compound.Phosphates],
            ReproductionCompoundPressure.FeasibleAmmonia(r.Species, world.Map.Patches[r.Patch], cache))).ToArray();
    }

    public void RecordFounder(Species species, double opening, float energy, float cost, double capacity,
        double closing)
    {
        foreach (var trial in PhototrophyTrials.Concat(PhotosystemTrials))
        {
            if (ReferenceEquals(trial.Candidate, species))
            {
                trial.Opening = opening;
                trial.Energy = energy;
                trial.Cost = cost;
                trial.Capacity = capacity;
                trial.Closing = closing;
                return;
            }
        }
    }

    internal readonly record struct Outcome(Species Species, int Patch, uint? Parent, float Energy, float Cost,
        double Previous, double Opening, bool Eligible, double Capacity, double Population, bool HoldsNiche,
        double Killed, OrganicMatterFlux Flux, int OrganicShare, int HydrolaseShare, double? FoundingDensity = null,
        double? FeedingDensity = null, double? SettledDensity = null);

    internal readonly record struct NutrientCohort(uint ID, int Patch, bool Founder, float AmmoniaCost,
        float PhosphateCost, float FeasibleAmmoniaPerSecond);

    internal readonly record struct PressureComparison(string Pressure, float Candidate, float Opponent,
        float? Margin);

    // The top-level phases are disjoint. The detailed timers measure work inside those phases.
    internal sealed class AllocationProfile
    {
        public double SetupMs { get; set; }
        public double OpeningWaterMs { get; set; }
        public double OpeningAllocationMs { get; set; }
        public double AdaptationMs { get; set; }
        public double FounderMs { get; set; }
        public double SolveMs { get; set; }
        public double PublishMs { get; set; }

        public int Allocations { get; set; }
        public int SplitTrials { get; set; }
        public int Budgets { get; set; }
        public int DailyFluxCalls { get; set; }
        public int Solves { get; set; }
        public double BudgetMs { get; set; }
        public double PrimaryMs { get; set; }
        public double FoodMs { get; set; }
        public double MembershipMs { get; set; }

        // Included in FoodMs, starting with the exposure calculation.
        public double PreyMs { get; set; }
    }

    // Candidate IDs can change during registration. Match by reference until the
    // population pass has recorded a definitive rejection or successful recruitment.
    internal sealed class PhototrophyTrial(int patch, MicrobeSpecies parent, MicrobeSpecies? candidate,
        bool won, double? estimate, bool fixation, bool pump, string target)
    {
        public int Patch => patch;
        public uint Parent { get; } = parent.ID;
        public bool Won { get; set; } = won;
        public double? Estimate { get; set; } = estimate;
        public bool Fixation => fixation;
        public bool Pump => pump;
        public string Target { get; set; } = target;
        public string Route { get; init; } = "Acquisition";
        public bool First { get; init; }
        public double Spent { get; init; }
        public double TrialSize { get; set; }
        public double? Supported { get; set; }
        public bool Tested { get; set; }
        public bool Inserted { get; set; }
        public bool Minority { get; set; }
        public string? MinorityDecision { get; set; }
        public string? RetryDecision { get; set; }
        public string? FinalDecision { get; set; }
        public PhototrophyCompetition? Competition { get; set; }
        public double? Opening { get; set; }
        public float Energy { get; set; }
        public float Cost { get; set; }
        public double Capacity { get; set; }
        public double Closing { get; set; }
        internal MicrobeSpecies? Candidate => candidate;
    }

    // The minority challenge uses the opening residents, even when admission rules prevent
    // a split. Its energy and capacity must stay separate from the final, settled awards.
    internal sealed class PhototrophyCompetition
    {
        public double ParentPopulation { get; init; }
        public bool ParentPump { get; init; }
        public bool ParentRedox { get; init; }
        public bool CandidateRedox { get; init; }
        public float UnitCost { get; set; }
        public float Energy { get; set; }
        public float Dissolved { get; set; }
        public float Particulate { get; set; }
        public string? Contest { get; set; }
        public string? Competitor { get; set; }
        public List<PressureComparison>? Pressures { get; set; }
    }

    /// <summary>
    ///   The first two counts concern individual size mutations. The last two concern complete
    ///   designs reaching the patch competition, potentially after additional mutations.
    /// </summary>
    internal sealed class ColonySearch(int patch, int size, bool compact)
    {
        public int Patch => patch;
        public int Size => size;
        public bool Compact => compact;
        public int Proposed { get; set; }
        public int Passed { get; set; }
        public int Tested { get; set; }
        public int Won { get; set; }
    }

    internal sealed class MutationProfile(int patch, int residents)
    {
        public int Patch => patch;
        public int Residents => residents;
        public long Candidates { get; set; }
        public int Attempts { get; set; }
        public int Generated { get; set; }
        public int RepairAttempts { get; set; }
        public int RepairEvaluations { get; set; }
        public int Repairs { get; set; }
        public int CompositeAttempts { get; set; }
        public int CompositeCandidates { get; set; }
        public int Shortlisted { get; set; }
        public long Sorted { get; set; }
        public int SkippedSelf { get; set; }
        public int PreyConsidered { get; set; }
        public int PreyDeferred { get; set; }
        public int HuntersTested { get; set; }
        public int DefencesTested { get; set; }
        public double SearchMs { get; set; }
        public double PruningMs { get; set; }
        public double SortingMs { get; set; }
        public long ReusedDecisions { get; set; }
        public long StrengthEvaluations { get; set; }
    }

    internal sealed class Source(int patch, int leaf, string pressure, ResourceSupply supply)
    {
        public readonly List<(Species Recipient, bool Founder, float Energy, double Performance, double Limit,
            bool RunoffOnly, double IronEnergy, Compound Donor, double DonorPicomoles)> Awards = new();

        public bool PreyFounder { get; set; }
        public double Killed { get; set; }
        public double Demand { get; set; }
        public int Patch => patch;
        public int Leaf => leaf;
        public string Pressure => pressure;
        public ResourceSupply Supply => supply;
        public double Available => supply.Available;
        public double Allocated => Awards.Sum(a => (double)a.Energy);
        public double Accessible { get; private set; }
        public double Processable { get; private set; }

        public void RecordCladeAccess(double potential)
        {
            Accessible = Available;
            Processable = Math.Min(Available, potential);
        }

        // Record eligibility before rounding catches and dropping zero awards. Access describes
        // the source, whereas processing also includes the current cohorts' uptake limits.
        public void RecordAccess(List<ResourceCompetition.Claim> claims)
        {
            double direct = 0;
            double runoff = 0;
            foreach (var claim in claims)
            {
                if (claim.RunoffOnly)
                {
                    runoff += claim.Limit;
                }
                else
                {
                    direct += claim.Limit;
                }
            }

            double leak = Available * Constants.AUTO_EVO_CHUNK_LEAK_MULTIPLIER;
            Accessible = direct > 0 ? Available : runoff > 0 ? leak : 0;
            Processable = Math.Min(Accessible, direct + Math.Min(leak, runoff));
        }
    }
}
