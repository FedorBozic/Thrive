# Evolution laboratory

Run the lab from a development checkout with the usual [Thrive setup](setup_instructions.md),
imported assets, restored packages and Python 3.10 or newer on PATH. No Python packages
or web server are needed. The PowerShell launcher builds the debug game and finds Godot
.NET via `-Godot`, `GODOT_BIN`, `godot-mono`, the local ThriveGodot installation or `godot`.

## First experiment

```powershell
.\Simulate.ps1 -Worlds 2 -Workers 2 -Generations 10 -Scenario NoThermosynthesis -Seed 32 -Output reports/lab/pilot -Background
Get-Content reports/lab/pilot/batch.log -Wait
```

The background command returns a coordinator PID. Ctrl+C stops the log viewer.
Each worker is a separate headless Godot process with its own profile, engine log and
worker log. The default is one worker, one world, 50 generations, seed 1 and an output
folder named by date and time under `reports/lab`. Start small. Later generations can be
much slower as diversity rises. Each process holds a game world and its history in memory.
Avoid rebuilding the game or changing its data during an experiment.

Worlds use consecutive signed 64-bit seeds. `Default` uses normal world settings.
`IronRich` and `SulfurRich` set the iron or hydrogen sulfide level to VeryHigh respectively.
Use the same seeds in different folders to compare scenarios.

For mutation experiments, `-Treatment` selects two rules independently of
the scenario. The default `combined` runs both current game rules. For
example, run `./Simulate.ps1 -Scenario SunlitPump2 -Treatment founders
-Generations 10 -Seed 108` to isolate the effect of a restored donor.

| Treatment | Ammonia from fixation | Retry after parent regains a niche |
| --- | --- | --- |
| `reference` | Previous fixed reward per process | No |
| `ammonia` | Achievable output | No |
| `founders` | Previous fixed reward per process | Yes |
| `combined` | Achievable output | Yes |

The manifest fixes the treatment on resume. Calibration has its own
fixed comparisons and does not accept a treatment.

Three controls isolate [hydrothermal effects](auto_evo.md#hydrothermal-energy).
`NoPlume` retains ordinary exchange, sinking and the shared heat budget.
`NoThermosynthesis` removes heat as an Auto-Evo food source but keeps plume
transport. `PondOrigin` selects the normal pond start on the generated map.
These switches leave the ordinary mutation menu in place.

For short early-ocean comparisons use ten generations (500 Myr).
Compare `NoThermosynthesis` with `SunlitOrigin` on the same seeds.
Both remove the thermal energy branch without disabling plumes.
The surface control starts the ancestor in the lowest-ID epipelagic
patch, falling back to ice shelf water when necessary. `SunlitNoIron`
also starts with the iron level set to None. Later events and mixing
can reintroduce iron, so inspect the opening stock for each step. These scenarios preserve the ordinary organelle registry, including
[inherited photoferrotrophy](auto_evo.md#iron-phototrophy-in-wild-lineages).

Seven additional heat-free surface controls transfer a quarter of the starting
population to a wild forager. Each receives five points each in organic
transport and hydrolases, the ancestor's tolerances and two prior exposures
to the starting habitat. `SunlitForager` has no pump. `SunlitPump` and
`SunlitPump2` have a stage-one or stage-two pump. `SunlitRedox` has the
second stage and rusticyanin at 0.10 expression. `SunlitRedoxHigh` starts
with the same equipment at 0.50 rusticyanin expression to vary the cost
of carrying the protein. None starts with carbon fixation.
These controls keep the ordinary registry unless run in an isolated
experiment with separate restrictions.

Four of these controls separate the presence of rusticyanin from the
inherited iron-oxidation family. Each forager has a stage-two pump at
0.50 expression, the light family, and the same exposure to local iron
and sunlight. Only the starting forager is manipulated.

| Scenario | Rusticyanin expression | Iron family at the first mutation search |
| --- | ---: | --- |
| `SunlitPump2` | 0 | Absent |
| `SunlitRedoxPending` | 0.10 | Absent |
| `SunlitIronHistory` | 0 | Present |
| `SunlitRedox` | 0.10 | Present |

A pending carrier can record the family after surviving the first step.
The history-only control models loss of an expressed protein after its
family was acquired. Neither control forces an innovation, protects the
forager or changes the subsequent observation rules. In particular, a
pending carrier may lose the protein or die before recording the family.
Run these conditions on the same seeds and registry. Compare the two
rows at each expression level to isolate the effect of initial eligibility.

In the compressed censuses, `PhototrophyTrials` follows the reserved
proposal. `Target` describes the DOM or sunlight branch, while `Won`
counts any niche. A missing `Estimate` means there was no admission bid.
An estimate of five or less fails admission. A zero `Opening` means
insufficient donor cells. Compare `Energy`, `Cost`, `Capacity` and
`Closing` for funded trials. The last value precedes migration.

`PhotosystemTrials` follows the separate chromatophore search in lit
patches. `First` distinguishes initial recruitment from higher expression.
`Route` separates unmet prerequisites, addition and reallocation.
`Unavailable` means the route could not produce a valid proposal.
`Spent` measures mutation points. Compare `Supported` at fixed
`TrialSize` to the subsequent admission estimate. A proposal left at
`Rank` did not advance to niche competition. For both lists, `Tested`
records entry into competition and `Inserted` records initial success
before later competitors. A `Minority` can enter with five donated
cells even when `Won` is false. The final pass may still reject it.
Older samples omit these additional diagnostics.

When precursor diagnostics are available, each world with reserved
proposals also produces `precursor_trials.csv`. The `Precursor` record
distinguishes a new redox partner from a pump upgrade. `Contest` follows
the dissolved organic matter niche only. A loss on insertion and a later
displacement are separate events. `Competitor` describes the actual rival
at the loss. The per-pressure scores and weighted differences are in
`Pressures`. The CSV reports the largest negative contribution and the
summed margin for complete contests. A blocked branch has no total.

`MinorityDecision` gives the first applicable outcome in admission order.
When a displaced donor regains a niche after preliminary rejection,
`RetryDecision` (CSV `retry`) records the second decision separately.
An empty field means no retry was recorded. `Admitted` still requires
confirmation from the final population pass. Use `closing` for survival.
A parent may be displaced, too small, or already funding a winning sibling.
The slot can also be taken, the stage ineligible, the trait already present
or support insufficient. In the lab a non-fixing precursor with at least
five donor cells also gets a hypothetical five-cell competition against
opening residents, even if the actual split was forbidden. `trialDOM` and
`trialParticles` are parts of `trialEnergy`, which includes other resources.
`supported` is the resulting capacity. It is blank when there were fewer
than five cells or the proposal already fixes carbon. Only `opening`,
`capacity` and `closing` describe the settled founder pass. These diagnostics
never supply extra cells or withdraw food.

`DispersalTrials` records the proposed `Count`, how many of those
cells the destination could support (`Supported`) and the rechecked
`Accepted` cohort before subsequent cancellation or competition.
`Tolerance` and `Metabolic` are destination scores when available.
Sunlight awards include
`IronEnergy`, the net energy from iron-dependent fixation. Its sum
divided by 1,000 should equal the patch's `FerricPrecipitate`. The lab
checks the combined withdrawal with respiration against resource changes.
Older observations lack attribution, so interpret their sunlight totals
only in the context of the pathways that were enabled.

To separate organic uptake from the synthesis cost and glucose effects,
run four cases at the same seeds. `Default` enables uptake. `NoUptake`
removes both organic food niches while retaining stock dynamics, producer
exudation and synthesis costs. `GlucoseFade` and `FadeNoUptake` repeat those cases
with the historical glucose retention rule and a cloud intervention
before selection. The three fade scenarios deliberately bypass the
[primordial sugar cutoff](auto_evo.md#primordial-sugars) in the main
game. Scale remaining glucose
density by 3/4 at generation 5, 2/3 at 6, 1/2 at 7 and zero from 8
onward in every patch. Normal depletion continues. Check cloud awards
at selection, as later world events can change the census stock.

Add `NoHydrolysis` and `FadeNoHydrolysis` to leave dissolved feeding and
exudation enabled but suppress the enzyme niche. Passive dissolution,
mineralisation and sinking remain active. These arms separate the effect of
enzyme competition from adding primary production to the dissolved pool.
All six scenarios use the same producer cost.

`SulfurAdapted` keeps default world chemistry. Immediately after the generation 3
census it adds one standard expression unit of chemosynthesizing proteins to
the living player bacterium. The first affected census is generation 4. It
does not add cells or resources, move the player, or make any later edits.
It is a controlled intervention outside the editor. Compare it with `Default`
at the same seed, including when resuming at the intervention boundary.
`IronAdapted` makes the equivalent edit with rusticyanin. `SulfurLate` waits
until after generation 8 to add chemosynthesizing proteins. Extinct lineages
remain extinct. `FullSearch` keeps default chemistry and no player edits, but
explores all prey branches during mutation search. Compare with `Default` to
measure timing and ecological effects of the six-target search limit.

```powershell
.\Simulate.ps1 -Scenario IronRich -Worlds 2 -Generations 12 -Seed 32 -Output reports/lab/iron
```

## Controlled competitions

```powershell
.\Simulate.ps1 -Scenario Calibration -Worlds 4 -Workers 4 -Seed 101 -Generations 6 -Output reports/lab/calibration
```

Each worker builds a normal seeded vent world, then runs 1,752 independent
competitions in the starting patch. Except for Matched, pairs start at 100 or 1,000 cells/µL
per strain. The number of selection rounds defaults to six. The lab reuses
the game's full scoring paths for the selected food sources, competition,
uptake limits, costs and demographic update. Food is held constant between
rounds. Mutation, migration, the player, world effects and chemical settlement
are excluded. Pressure scores are recalculated after every population change.

| Treatment | What varies | Reference |
| --- | --- | --- |
| Supply | Glucose stock of 0.25, 1, 6 or 20 | Identical ancestral strain |
| Transport | 5%, 15%, 25% or 35% of protein | 20% for transport |
| Volume | 50%, 75%, 150%, 200% or 400% | Ancestral volume |
| Protein | Maximum affinity or turnover bias, or quality 4 | Ancestral enzyme |
| Chain | 3, 4, 5, 7, 8, 12 or 17 cells | Solitary cells |
| Rosette | 4, 5 or 7 cells | Solitary cells |
| Breadth | Full investment in iron or sulphide | Half expression of each |
| Avoidance | Same chain sizes, also apply risk to food allocation | Solitary cells |
| Small | Half-volume cells in a chain | Solitary cells of the same half volume |
| Defence | 3, 4, 5 or 7 half-volume cells in a chain | Solitary cell the size of the group |
| Matched | Same as Defence, with equal initial group counts | Same total volume |
| Unrestricted | Breadth without the shared runoff cap | Half expression of each |

Only Breadth and Unrestricted use minerals. The iron fraction is 0, 0.5 or 1 of
a fixed 3,000 energy units from small iron chunks and dissolved sulphide.
All other trials use each glucose stock. Colony trials include no additional
grazer or a grazer of 2, 5 or 8 times ancestral volume. The grazer hunts
both strains without competing for glucose. Its density stays fixed at 5%
or 200% of one strain's starting density. The 200% treatment matches the
grazer density in the earlier avoidance-only experiment. `Refuge` means
adhesion closes the engulfment window for this unarmed grazer.

`TestKilled` and `ControlKilled` measure first-round predation losses.
`TestLoss` and `ControlLoss` accumulate losses over all rounds, so either
can exceed the initial cell count as births replace losses. `GrazerEnergy`
sums all rounds. The report checks it against the biomass of both catches.
Grazers in the evolving worlds must maintain their own populations.

Defence starts with the same number of individual cells. Matched starts with
one chain for every large solitary cell. In Matched the chain strain therefore
starts with its group size times the reference cell count. The dashboard
reports its share of final volume using `GrowthShare`. Other treatments start
at equal densities, so this also equals their cell share.

Each seed additionally tests 144 one-interval prey-only diets. Use `hunts.csv`
to compare three hunter sizes, four prey densities and three hunter densities,
crossed with both handling curves and yields. The linear treatment handles
size divided by 0.32 biomass units. The surface treatment uses the active
two-thirds exponent. Each pair at fixed handling must catch the same number
of cells at yields of 0.32 and 0.96. Capacity at or above opening counts as
support for the starting hunters. The test omits alternative foods and
long-term prey replacement.

A further 216 specialist trials per seed expose 100 hunters per microlitre to
four prey densities and two glucose stocks. Single cells, three-cell chains
and cellulose-protected cells test feeding windows and enzyme requirements.
The hunter has two, five or eight times ancestral volume. Its aggression of
100, 250 or 400 corresponds to zero, half or full extra pursuit effort. Only
the hunter consumes glucose, with prey replenished independently between
trials. Compare the same diet across effort levels in `specialists.csv`.

For the high glucose trials, the lab also advances the hunters once and uses
that fed population as the opening for both arms of a withdrawal experiment.
One arm keeps glucose at stock 6, the other loses glucose. Prey density stays
fixed in both arms. The eight subsequent rounds use the game's actual catch,
cost and recruitment calculations. `withdrawal.csv` records all 216 trajectories
per seed. Compare final density and the change in the last round. Surviving
on diminishing numbers is different from maintaining a population.

Another 64 trajectories per seed test recovery in a single isolated patch.
Solitary cells and three-cell chains start with 100 or 1,000 individual cells
per microlitre. Glucose stock is 0.01 for zero, two, four or six rounds, then
1 for six rounds. The zero-duration treatment is the continuous supply control.
A rival and an unarmed double-volume grazer are independently present or
absent, each held at 1,000 cells per microlitre when present. Only the focal
population is hunted. `recovery.csv` includes every round, including zeros
after extinction. Compare the final census with both the density just before
restoration and its matched continuous supply control. Even constant supply
can support fewer cells than the initial inoculum.

Open `dashboard.html` to filter the pairs. `trials.csv` gives first-round
costs, intake limits, awards, capacities, selected densities and avoidance
scores for both strains, followed by final densities. `Used` is the first
round's combined awarded fraction. `Share` is the final fraction belonging
to the variant. If both go extinct it is stored as zero and displayed as
undefined. Each worker publishes `trials.json`, `hunts.json`, `specialists.json`,
`withdrawal.json`, `recovery.json`, `invasions.json`, `organic.json`, `columns.json`, `uptake.json`, `decomposition.json` and a progress
marker when finished.
Pause and resume operate between matrices. Choose a fresh
folder to change the number of rounds. Repeated outcomes in similar vent
worlds are sensitivity checks, not independent estimates of evolutionary odds.

### Reciprocal invasions

Calibration also writes `invasions.csv`. Each world runs 54 cultures for 12
rounds with both populations free to change. A strain allocating 10%, 20% or
30% to transport competes against a 20% reference. Each starts at 25 cells/µL
in one direction and 1,000 in the other. Compare the rare strain with the
neutral 20% pair at the same seed, starting stock (0.25, 1 or 6) and external
feed. After each withdrawal, feed restores 0%, 8% or 100% of the deficit to
that starting stock. This feed applies only in the experiment.

The dashboard shows survival and changes in density and share separately.
Neither twelve rounds of persistence nor simultaneous growth establishes
long-term coexistence. Integer losses and local extinction can eliminate even
identical rare strains. The report validates both censuses, food allocation,
the stock transition and all 648 observations per completed world.

### Organic matter controls

Each Calibration world also applies seven release models to each round of
the same 64 recovery histories, with and without a grazer, rival, adhesion
and food shortage. Only the focal strain contributes. The same simulated
histories are reused, so the seven estimates per round are paired.
The dashboard reports mean release per focal round across all worlds.
Longer histories contribute more observations and extinct cohorts release zero.

The reference assumes 10% replacement, 2% leakage, 70% ingestion and 35%
solubilisation. MortalityOnly disables both replacement and leakage.
NoTurnover disables just replacement. FastTurnover raises it to 30%.
CleanCatch and MessyCatch assume 100% and 40% ingestion respectively.
MoreSoluble doubles the dissolved fraction of debris to 70%. These are
sensitivity tests. None of these values has been fitted to real ecosystems.

The worker writes `organic.json` with a zero-based index into `recovery.json`.
The report checks each treatment against that round and exports the joined
observations as `Calibration/organic.csv` when using that output directory.

### Organic uptake controls

`uptake.json` and the combined `uptake.csv` give 24 rounds for each combination
of treatment, transporter allocation (0, 5, 10 or 15%) and competition.
Each strain starts at 100 cells per microlitre. Mixed trials add a 5%
competitor. Closed starts at 5,000 dissolved units with no other source.
Producer starts at 600 and adds 320 after each round. This external input
represents an independent producer. Shutdown stops adding it after round 8.
Retained, Gradual and Abrupt use the Producer input plus a glucose cloud
reset to stock 1 each round. Gradual lowers that target by 0.25 per round
from round 5 to zero at 8. Abrupt sets it to zero from round 5.

The reporter verifies both populations, capacity, energy, releases and
stock balances including rounds after extinction. Use FocalStationaryBalance
to distinguish ATP failure from food shortage. The dashboard averages
final focal density across seeds, including zeros.

### Particle and producer controls

`decomposition.json` and `decomposition.csv` cover 30 histories per seed.
Use the same 24 rounds and starting densities as the uptake experiments.
All consumers have 5% organic uptake. Share now denotes enzyme allocation
(0, 5 or 10%). The optional rival has zero enzymes. Pulse starts at
5,000 particulate units with no replenishment. Snow starts at 600 and adds
320 at the end of each round. SnowShutdown stops after eight inputs.
Soluble repeats Snow with the same mass in dissolved form.

Exudate starts empty. A separate fixed producer cohort of 300 cells uses a
renewed hydrogen sulfide cloud of stock 5. Only what it actually exudes
enters the system. Its own births and mortality are outside the trial.
All arms include consumer turnover, mortality and passive dissolution.
Primary is the producer's retained energy. ParticleFood is the focal
strain's net energy from private capture. The reporter checks the cost
of exudation and both fractions of each hydrolysis event.

### Organic stock controls

The same producer histories supply only the surface of a three-layer
water column. The middle and deep layers have no producers. Each history
starts afresh. The reference gives each layer the one-time primordial DOM
stock. Closed disables both transport mechanisms. NoDiffusion and NoSinking
disable one each. NoPrimordial starts empty. NoLoss disables mineralisation
but leaves dissolution enabled. Sterile retains only the primordial supply.
Pulse starts empty, admits only the first release and tracks its disappearance.

The reporter verifies the full treatment matrix from `columns.json`. The
`columns.csv` export contains one balance per layer, round and treatment.
Use seed and RecoveryIndex to join the focal strain in `recovery.json`.
Patch IDs 0, 1 and 2 denote surface, middle and deep water respectively.
Means include every round. Longer histories contribute more observations.

## Progress, interruptions and continuation

The default checkpoint interval is 10 generations. Set `-Checkpoint 5` for more frequent saves.
The initial state, final generation and orderly pauses also get checkpoints.
Each world's `progress` contains its last saved generation. Refresh the dashboard from
saved data at any time, including during a run.

```powershell
.\Simulate.ps1 -Output reports/lab/pilot -ReportOnly
```

To pause a running batch, create a marker and wait for the coordinator to finish reporting.

```powershell
New-Item -ItemType File reports/lab/pilot/PAUSE
```

Active workers finish their generation and save. Queued worlds wait for the next launch.
Rename the marker before resuming. After a crash simply resume without creating a marker.

```powershell
Rename-Item reports/lab/pilot/PAUSE pause-history-1
.\Simulate.ps1 -Output reports/lab/pilot -Resume -Workers 2 -Background
```

Include `-Generations 100` with `-Resume` to extend the total target to 100. Completed worlds
at the target are skipped. Work after the last checkpoint may be recalculated. The launcher
checks the assembly, project and simulation data fingerprint. Use separate output folders
when comparing builds. Only resume your own trusted world archives.

## Reading results

- Start with **report.txt** for a short experiment overview. **summary.json** holds the
  configuration, completed counts, latest world measurements, flags and leading lineages.
- **dashboard.html** works offline. Choose a world and metric, compare curves and move
  the generation slider to inspect pathway prevalence. The world and lineage tables
  always describe the latest checkpoints. Reload the page after regenerating.
- **experiment.json** records the seed range, scenario, target, Git revision and dirty
  flag, build fingerprint and engine path. Archive the code separately for experiments
  run from an uncommitted checkout.
- Each **world-0001** style directory has a **generations.jsonl** time series and
  **lineages.json** with IDs, parents, first/last observations, mutation counts and
  peak populations. IDs are local to one world.
- **000012.json.gz** is the detailed observation at generation 12. Use Python's
  `json.load(gzip.open(path))` for a targeted query. Match species and patches by ID.
  **world.bin** is a Thrive archive for the lab. **resumes.txt** records requested
  continuation points. Ignore snapshots newer than **progress** until saved.

## Comparing builds

For a performance regression check, run the same experiment in two different folders.
Use the same worker count and resume points to make timings comparable. After both
runs finish, compare the observations directly from the checkout.

```powershell
python -B tools/compare_evolution_lab.py reports/lab/pilot reports/lab/candidate --csv reports/lab/paired.csv
```

The command checks the scenario, seed range, target, checkpoint interval and schema.
It compares all evolutionary fields, excluding elapsed times, managed heap,
pruning reuse and ranking computation counts. It sorts independent
migration records by species, source and destination. A changed species ID counts as a
difference. Exit codes are 0 for agreement, 1 for a difference and 2 for an input error.
The optional CSV contains both timings, heap sizes in bytes and changed sections per
observation. Generation zero is compared but excluded from performance statistics.
For two continuations from generation 12, use `--first 13` to exclude their common history.

## Interpretation

Generation zero is the initial world. Each later observation follows one seeded
Auto-Evo run in serial steps, the explorer's world effects and result application.
The lab keeps the player species record even if its last population falls below
the viability threshold. Living player cells contribute to the totals. Check
`playerPopulation` for the combined count across patches. `playerFirstZero`
records the first absent census. Only loss at or before the generation 3
intervention point raises an early warning. An unedited starter can gradually
lose to evolving competitors.

`playerOpening`, `playerCapacity`, `playerBirths`, `playerDeaths`,
`playerKilled` and `playerSelected` describe local selection before player
adjustments or transfers. Deaths include kills. `playerWithoutCatch`
recalculates that single step without direct deaths from hunting, using
the same food and starting counts. It does not simulate a predator-free world.

The seed of each run is derived from the world seed and generation and written to
the snapshot. The serial lab is intended to reproduce the same evolution across
checkpoint reloads with the same binary, data and settings. Test this by resuming
a shorter run in one directory and running continuously in another, then compare
from the first generation after the reload. Archived random streams retain any
pending half-word from a 32-bit draw. Older saves remain readable but cannot
recover a draw that was never written. Active patch events consume random draws
in patch ID order. Compare distributions across seeds for balance changes.

Richness counts living species. Shannon diversity uses natural logarithms and
Gini–Simpson diversity is one minus the sum of squared population shares.
Appearances and losses compare successive living IDs. Splits and mutations count
Auto-Evo records, including events involving short-lived species. They do not count
all attempted mutations. Age counts observed samples including the first.

Bacterial volume is relative to a reference cell. Shape counts use exact elongation,
taper and curvature tuples. System combinations count distinct multisets of organelle
names. Group size includes solitary bacteria. Pathways and pigments count species
with a positive configured process rate. These describe capacity. Source breadth counts
distinct positive energy awards by English source description, grouping all prey as one.
Species without awards contribute to neither breadth category. Niche occupants and
prey IDs describe selection opportunities, not observed kills.

Oxygen and carbon dioxide use mean ambient levels, iron uses mean chunk availability
and cloud resources use mean amount times density. Missing compounds contribute zero.
Patch gains and losses sum positive and negative changes separately as magnitudes.
They include all world effects. E1 cannot separate gross production, consumption and
transport from these observations. Energy is the sum of recorded allocations to
surviving species. Timing covers the Auto-Evo steps and heap figures sample managed
memory, excluding native memory and archive/report overhead.

Diagnostics highlight a final richness at most half a peak of five or more, a
dominant share of at least 80% in a multispecies world, 25 generations without
a split, mismatched patch totals and availability below 10% of initial glucose,
iron or sulfide. A crash is a one-step population loss of at least half. Recovery
requires returning to the pre-crash total before another crash is counted.
These thresholds are prompts for investigation. They have no effect on gameplay.

## Cells, biomass and groups

The microbe stage estimates local density in cells per microlitre. Each patch
contributes an equal one-microlitre sample. One simulation unit is one sampled
cell, including every member of a bacterial colony. An initial density of
100 cells/µL corresponds to about 5,000 cells in a 50 µL drop. The HUD shows the
player species in the current patch, including gameplay changes. The lab uses
the saved simulation counts for all microbe species after selection and dispersal.

The global total (`population`) pools these samples. Transferring ten units
lowers one patch by ten cells/µL and raises another by the same amount.
This preserves existing saves, founding thresholds, death penalties and spawn
rules. The sampling volume is a display convention. Patch water volumes are
unknown, so the global total cannot estimate all living cells on the planet.

The lab reports `meanDensity` across every patch, `occupiedDensity` across
inhabited patches only, `occupiedPatches` and `peakDensity`. Unoccupied worlds
report zero for all four. When comparing differently sized worlds, use density
and the number of occupied patches together. The lab measures the following additional
quantities for each living microbe species and sums them by patch and world.

- **Structural biomass** equals cells times the cost of building one newborn cell
  in units of the ancestral bacterium. One unit currently costs 17 ammonia and
  17 phosphates. The model adds these nutrient costs and divides by 34. It excludes
  stores and partial growth. This is a gameplay proxy with no physical mass scale.
- **Adult group equivalents** sum solitary cells and the estimated number of mature
  colonies. A colonial species contributes its cell count divided by its inherited
  adult size. Fourteen cells in a seven-cell species contribute two groups, even
  when those cells are split across patches. Fractions preserve small populations.
  Live fragments, growing colonies and newly divided groups can differ from this
  estimate. The stage uses group abundance in its existing logarithmic spawn curve.
- **Colony species**, **cells in colonial species**, **mature colony equivalents**
  and **biomass in colonial species** separate lineage counts from abundance.
  Mean bacterial target size includes solitary species and weights species equally.

The bacterial base division cost scales with relative volume (75%) and envelope
area (25%) using the same capsule approximation as membrane capacity. Expressed
systems add their usual construction costs once. The weights are initial tuning
choices. The resulting nutrient costs apply to live division, reproductive
selection and the existing environmental ammonia calculation. Auto-Evo values
bacterial prey by biomass. Whole-group engulfment still uses physical size.
Eukaryotes retain their existing reproduction costs and prey size factors.

Snapshots with `BiomassVersion` 1 include `Biomass` and `Groups` in species and
patch records, and `BiomassPerCell`, `AmmoniaCost` and `PhosphateCost` per species.
The report recomputes species and patch estimates from cell counts and checks
their totals against one another. Older snapshots omit these metrics.

## Population accounting

The headless lab records the final competition pass for each simulated patch.
Existing E1 observations remain readable. Their accounting coverage is zero.
Use the audited generation count in the report to distinguish missing records from
verified zero discrepancies. To compare builds, keep the old experiment folder,
use the same seeds and scenario in a fresh folder and compare equal generations.
Earlier versions did not record founder energy, so raw award totals are not directly
comparable across that boundary.

The compressed snapshot's `Accounting` object contains the following arrays.

- `Budgets` uses patch ID and zero-based leaf index into the patch's `Niches` array.
  Available energy is shared across all eligible residents and candidates. Unused
  energy had no recipient. Awards record allocation before the survival filters.
- `Outcomes` gives energy, individual cost and population after those filters.
  Join awards on patch, ID and Founder together. When a candidate replaces the
  parent, its final ID matches the displaced resident. Founder distinguishes them.
  Candidate estimates used during mutation search are never additional awards.
- `Rejections` records candidates failing the shared allocation after passing the
  initial screen. That patch is rescored with the previous niche occupants restored.
- `Adjustments` describes the player population clamp. `Transfers` gives requested,
  available and moved populations after that clamp. Transfers cannot borrow from
  incoming migrants. A capped request can move zero individuals.

The report checks source limits and reconciles individual energy and patch
populations after player adjustments and dispersal. Energy comparisons tolerate
floating-point rounding (relative tolerance 0.00001). Population checks are exact.
Discarded energy counts awards to zero-population outcomes. A declining lineage
can still have survivors after losing its last niche, so this measure alone
cannot identify all awards to species without a niche. The lab measures
allocations within Auto-Evo, independently of chemical consumption.

### Demographic continuity

With `Accounting.DemographyVersion` 1, an outcome records `Previous` individuals before splitting,
`Opening` individuals after splitting and the local `Capacity` supported by
the resource allocation. Founders start with zero prior population and identify their
local donor through `Parent`. Group by patch and donor, including the resident,
to reconcile the starting counts against both the recorded prior and the
preceding snapshot. A founder retaining its parent's ID still has a separate row.

`Births` and `Deaths` measure recruitment and losses per outcome.
With predation, both can be positive. `Deaths` already includes `Killed`.
Starting count plus recruitment minus losses gives the selected population
before player adjustments and migration.
The report checks those identities, founding transfers, growth limits, survival
and the final patch counts. See the [population step](auto_evo.md#population-step)
for the current rates. A zero demographic step count means older observations
lack coverage.

The dashboard separates survivors above capacity from vacant capacity.
Both can occur in one world because energy and competition are local.
Sums of capacities, survivors and vacancies across steps count repeated observations.

### Organic matter accounting

`Accounting.OrganicMatter` version 1 stores the rates and a list of cohort
flows keyed by patch, assigned species ID and founder status. See
[the material balance](auto_evo.md#organic-matter-production).
The reporter reconstructs each release, verifies the census and mass balance,
and flags missing or duplicated cohorts. `organicSteps` measures coverage.
The initial census and older snapshots have no organic observations.

Each world exports `organic.csv` with one row per patch and step represented
by accepted cohorts. A patch that loses its last cells can release material.
Patches without cohorts produce nothing and have no row. All material figures
use newborn ancestral biomass per one-microlitre sample per selection interval.
The generation report pools patch samples. Divide by the number of patches
in the chosen sample to obtain its mean. Avoid dividing by the closing census
when estimating release in a crash.

- `organicRelease` equals `dissolved` plus `particulate`. It also equals
  `shortfallMass` plus `turnoverMass` plus `grazingResidue` plus `leakage`.
  These are two views of the same production. Never add the views together.
- `grossBirths` and `grossDeaths` are expected cell counts including balanced
  turnover. `thresholdMass` is neither a death nor a release.
- `openingMass` plus `production` equals `selectedMass` plus `thresholdMass`,
  `ingestedMass` and `organicRelease`. `organicErrors` counts discrepancies.
  `production` is required gross synthesis, including live release.
- Summed release measures throughput. Actual retained material is tracked
  independently in the patch inventory.

### Habitat comparisons

For samples with a reservoir map, `habitats.csv` records each patch's region,
depth bounds, post-selection cells per microlitre and preceding energy awards
by source. Heat appears under Temperature. Empty patches remain in the sample.
The dashboard retains the original equal-patch mean and reports a separate
vent mean, plus `columnDensity` and `columnEnergy` for the open water column.

For the column, multiply each sample by bottom depth minus top depth and divide
the sum by total sampled thickness. Assume equal horizontal area for each
column. Include pelagic layers and ice shelf water. Exclude invalid intervals,
shelf sediments, continental patches, vents and caves. Their footprints cannot
be inferred from map coordinates and their depth ranges can overlap.
If the map has no valid layers the measure is unavailable. Reporting weights
do not change the size of local inventories, costs or migration decisions.

### Dissolved mineral accounting

Each world's `minerals.csv` records the biome and cells per microlitre, upwelling,
opening concentrations, signed water exchange, FeS precipitation, other losses and
closing concentrations for every patch. Generation zero is the initial inventory.
The opening of this balance follows the preceding uptake, supply and event changes
in that interval. A positive exchange is an import. FeS removes the same molar
amount from both pools. The reporter checks each balance against the saved cloud
and requires net exchange across the map to be zero.

New censuses also track total ammonia and dissolved inorganic phosphate.
For each nutrient, closing stock equals opening plus exchange plus any
`ventAmmonia` input minus losses. Values in `minerals.csv` are µmol/L,
numerically equal to pmol/µL. `dissolvedAmmonia` and `dissolvedPhosphate`
use the [nutrient calibration](auto_evo.md#dissolved-nitrogen-and-phosphorus).
The old cloud metrics remain in pickup units. Earlier runs lack this
calibration, even when using the lab's reference mutation rules.

`referenceN2`, `referenceO2` and `referenceCO2` estimate dissolved gas
equivalents from ambient fractions at one bar, using water at 25 °C
and 1 kg/L. The Henry coefficients come from NIST for
[nitrogen](https://webbook.nist.gov/cgi/cbook.cgi?ID=C7727379&Mask=10),
[oxygen](https://webbook.nist.gov/cgi/cbook.cgi?ID=C7782447&Mask=10)
and [carbon dioxide](https://webbook.nist.gov/cgi/cbook.cgi?ID=C124389&Mask=10).
These comparison values omit salinity, pressure and local temperature
effects. CO₂ excludes bicarbonate and carbonate. Ambient gas fractions
continue to drive metabolism.

The dashboard shows all-patch means in µmol/L on the provisional
[early ocean scale](auto_evo.md#dissolved-iron-and-sulfide). The historical Iron
metric still measures chunks in game units. Older runs without dissolved mineral
telemetry omit this panel.

### Organic stock accounting

`Reservoir` versions 1 to 4 store the patch graph, depth intervals, rates and
closing stocks. After generation zero each record includes one balance per patch,
including patches with no cells. The reporter reconstructs both pools
from the previous census, the local release and all connected neighbours.
An incomplete or inconsistent balance fails the report. Older experiments
with no inventory can still be read.

Each world's `reservoirs.csv` records opening stocks, local releases, inflows,
outflows, consumption, dissolution, mineralisation and closing stocks. For each phase
the closing amount equals opening plus local release and net inflow minus
mineralisation and consumption, plus dissolution for DOM or minus dissolution for POM.
Version 2 checks `consumedDOM` against the awarded energy of eligible
carriers, including founders, before decay or exchange. `organicEnergy`
is the net award after `processingLoss`. `organicConsumers` counts paid
patch cohorts at selection. `importers` and `importerPopulation` count
carrier species and their cells at the later census.
Only opening stock is present at selection. Do not use closing stock or
release to estimate availability to that same cohort.

Version 4 records `plumeTarget`, `plumeFraction`, `liftedDOM` and `liftedPOM`
on the source row. Total inflow and outflow already include this transfer.
The reporter verifies the route through the local bed, the residual stocks
and the debit and credit. The diffusion and sinking totals exclude uplift.
Older versions have no plume flux.

Version 3 also audits `exuded` against net primary awards, checks each
particle consumer's transporter and enzyme investment and splits
`hydrolysed` into `capturedPOM` and `sharedDOM`. Subtract the full amount
hydrolysed before passive dissolution, mineralisation and sinking. Add
exuded and shared material to closing DOM after transport. Keep these
separate from `organicRelease`, which covers only the original cohort
balance. Total energy from recycled food is `organicEnergy + particleEnergy`.
Both values already exclude processing costs. `particleConsumers` counts
paid local cohorts, while `decomposers` and `decomposerPopulation` count
enzyme-carrying species and cells in the final census.

The dashboard shows pooled stocks and means over all map patches.
`ReservoirMs` measures the stock update during world advancement separately
from Auto-Evo run time. The comparator ignores this timing and retains
every field of the organic ledger. See [the transport model](auto_evo.md#persistent-organic-stocks).

### Predation accounting

From `Accounting.PredationVersion` 1 onward, each prey budget has a `Hunt` record.
Several budgets may share the parent's leaf. Match the prey outcome using
patch, `Prey` and `PreyFounder`. The biomass per prey is fixed at feeding
time, before a mutation can change the parent's phenotype. The report checks
exposure against opening count, reconstructs the catch from handling demand,
and verifies total energy, shares, deaths and the resulting population.

`preyKilled` counts cells eaten in all patch samples, including `founderKills`.
`sharedCatches` counts prey cohorts that fed more than one hunter cohort.
`preyEnergy` and `biomassEaten` sum the energy received and biomass lost.
These are flows per generation, distinct from the surviving population.
A zero `predationSteps` count indicates that mortality observations are unavailable.

Version 2 uses a yield of 0.96 per unit of biomass. The report retains version
1's 0.32 for historical samples. `hunters` counts local cohorts with prey
awards. `majorityHunters` obtain at least half their energy from prey,
`viableHunters` can support at least five individuals on prey and
`supportedHunters` can support their opening population on prey alone.

`ColonyTrials` counts proposed adhesion and size changes and those passing
their first pruning comparison. The other two counts describe complete
mutants differing in size or arrangement from their parent that reach the
patch test and win any leaf. Additional mutations and repeated proposals
mean the four counts describe different stages of the search. A leaf winner
must still pass admission and population competition.

### Food access and mutation profiling

Where `MutationProfiles` is present, `offered` sums source energy before
competition. `accessible` counts the share with at least one eligible consumer,
including the shared runoff ceiling where appropriate. `processable` also
applies the combined handling and uptake limits of the actual cohorts.
`awarded` reflects the final catch or allocation. These are per-step energy
units. The difference between accessible and processable can include prey
that hunters lack the capacity to handle. Mineral figures isolate chunks.

Each profile records the patch and number of resident species. `peakResidents`
is the maximum local richness entering mutation search. `preyConsidered` and
`preyDeferred` count non-self prey branches reached and explored or skipped,
respectively. Older snapshots lack these counts and report zeros. Search time
includes pruning and sorting, with elapsed milliseconds summed over searches.
Concurrent patches can overlap. Candidate counts include repeated requests.
`reusedDecisions` counts skipped evaluations against the same parent and
`strengthEvaluations` counts computed ranking scores. A ranking request can
involve several comparisons or none. `reuseSteps` indicates instrumentation
coverage. The comparison tool retains candidate counts, sorted list lengths
and trial counts, which describe the actual search.
The pursuit cell count uses at least half extra hunting effort. This measures
a behavioural trait separately from energy actually obtained by hunting.

### Resource competition

From `Accounting.CompetitionVersion` 1 onward, `HoldsNiche` records whether a cohort
won any leaf in that patch. `Eligible` records actual access to food. In older
observations eligibility required a winning leaf or the player exemption.
The meaning of `ineligibleEnergy` therefore changes across this boundary.

Each award records `Performance` relative to the strongest viable competitor
on that source, including the strict competition setting. The lab multiplies
this by each recipient's opening population and reconstructs the share of
the source budget. It checks for duplicate recipients, invalid performance,
awards to absent cohorts and incorrect shares. These checks verify the
allocation given the recorded performance. They cannot verify the underlying
biological fitness calculation independently.

`usedSources` counts sources with awards, `sharedSources` counts those with
multiple recipients and `contestedEnergy` sums the budgets of shared sources.
`nonOccupantEnergy` and `nonOccupantCapacity` measure support for cohorts
without a winning leaf. These include the player. A zero `competitionSteps`
count indicates older records without these observations.

### Resource stocks and capped uptake

Competition version 2 adds an energy `Limit` per award. The report reconstructs
the proportional split after redistributing any excess above these limits.
`uptakeLimited` counts used sources with unclaimed energy. `Stock` and
`MaxWithdrawal` describe the chemical amount available at scoring and the
most the population can draw this interval. Compare these within a compound.
Light, heat, radiation and prey have energy budgets but no chemical withdrawals.

When `RunoffFraction` is present, the report also checks collective limits on
`RunoffOnly` awards and recomputes both shares after redistribution.
`runoffLimited` counts binding constraints. `ironRunoff` measures the iron
energy received through indirect access. Older runs lack this distinction.

`ResourceChanges` records the actual settlement for each affected patch,
compound and chunk type. The report reconciles the requests against the
accepted awards, checks that consumption never exceeds the stock present
and verifies that `After` equals `Before` minus `Consumed` plus `Replenished`.
These are local values at settlement. Other events and diffusion can change
the final snapshot. An entry with zero consumption can reflect geological
replenishment in an unoccupied patch. `resourceErrors` counts discrepancies
and `resourceSteps` indicates how many steps had this accounting.
