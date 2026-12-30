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
the scenario. The default is `combined`. The retry switch only applies to
miche competition. For example, run
`./Simulate.ps1 -Dynamics both -Scenario SunlitPump -Treatment founders
-Generations 10 -Seed 108` to isolate the effect of a restored donor.

| Treatment | Ammonia from fixation | Retry after parent regains a niche |
| --- | --- | --- |
| `reference` | Previous fixed reward per process | No |
| `ammonia` | Achievable output | No |
| `founders` | Previous fixed reward per process | Yes |
| `combined` | Achievable output | Yes |

The manifest fixes the treatment on resume. Calibration has its own
fixed comparisons and does not accept a treatment.

Use `-Dynamics` to vary wild microbe dispersal and ecological settling
independently of mutation treatment. This setting is fixed on resume too.

| Dynamics | Dispersal | Additional ecological competition |
| --- | --- | --- |
| `p2a` | Sample counts | Off |
| `migration` | Fraction of cells/µL | Off |
| `settling` | Sample counts | Up to eight passes |
| `both` | Fraction of cells/µL | Miche competition and up to eight settling passes |
| `clade` (default) | Fraction of cells/µL | [Clade flux](#clade-flux-accounting) with simultaneous phosphate demand |

For each setting use separate output directories and identical scenario,
seed range and generation count. For example, run
`./Simulate.ps1 -Dynamics migration -Scenario SunlitOrigin -Seed 101 -Worlds 12 -Generations 10`.
Calibration has no population dynamics. Details are in
[Ecological settling](auto_evo.md#ecological-settling).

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
[photoferrotrophy](auto_evo.md#iron-phototrophy-in-wild-lineages).

Four additional heat-free surface controls transfer a quarter of the starting
population to a wild forager. Each receives five points each in organic
transport and hydrolases and the ancestor's tolerances. `SunlitForager` has no pump.
`SunlitPump` carries a pump. `SunlitRedox` adds rusticyanin. Both systems run at their
standard investment. The former `SunlitRedoxHigh` variant depended on an implicit expression
setting and was retired with that setting. None starts with carbon fixation.
These controls keep the ordinary registry unless run in an isolated
experiment with separate restrictions.

All four use current patch chemistry for eligibility. Compare these controls on
matched seeds to measure the effects of carrying and expressing existing machinery.

In the compressed censuses, `Discoveries` records systems once their clocks start or an
existing carrier is recorded. `Chance` is the accumulated fraction, zero after a successful
draw. `Status` distinguishes an open clock, player offer, AI reservation and acquisition.
The lab leaves player offers unspent. At the next turn they pass to an eligible wild
clade or remain reserved until one qualifies. A wild acquisition affects the next
competition. See [world discoveries](auto_evo.md#world-discoveries).

The following first-acquisition proposal diagnostics apply to runs with organelle
unlocks disabled. `PhototrophyTrials` follows the reserved
proposal. `Target` describes the DOM or sunlight branch, while `Won`
counts any niche. A missing `Estimate` means there was no admission bid.
Compare the estimate to the proposed share of the donor density.
A zero `Opening` indicates no contribution from the donor. Compare `Energy`, `Cost`, `Capacity` and
`Closing` for funded trials. The last value precedes migration.

`PhotosystemTrials` follows the separate chromatophore search in lit
patches. All current photosystem proposals are first acquisitions.
`Route` separates unmet prerequisites from addition.
`Unavailable` means the route could not produce a valid proposal.
`Spent` measures mutation points. Compare `Supported` at fixed
`TrialSize` to the subsequent admission estimate. A proposal left at
`Rank` did not advance to niche competition. For both lists, `Tested`
records entry into competition and `Inserted` records initial success
before later competitors. A `Minority` can receive up to a quarter of the donor density,
capped at one cell/µL, even when `Won` is false. The final pass may still reject it.
Older samples omit these additional diagnostics.

When phototrophy diagnostics are available, each world with reserved
proposals also produces `phototrophy_trials.csv`. The `Competition` record
records whether the parent and candidate carry a pump and rusticyanin.
`Pump` and `Fixation` report the presence of each pathway. `Contest` follows
the dissolved organic matter niche only. A loss on insertion and a later
displacement are separate events. `Competitor` describes the actual rival
at the loss. The per-pressure scores and weighted differences are in
`Pressures`. The CSV reports the largest negative contribution and the
summed margin for complete contests. A blocked branch has no total.

`MinorityDecision` gives the first applicable outcome in admission order.
When a displaced donor regains a niche after preliminary rejection,
`RetryDecision` (CSV `retry`) records the second decision separately.
`FinalDecision` (CSV `finalDecision`) records a later trial if shared
competition freed the donor. An empty field means that check did not run.
`Admitted` still requires confirmation from the final population pass.
Use `closing` for survival.
A parent may be displaced, too small, or already funding a winning sibling.
The slot can also be taken, the stage ineligible, the trait already present
or support insufficient. In the lab a non-fixing candidate can also get a hypothetical
minority competition against opening residents, even if the actual split
was forbidden. `trialDOM` and
`trialParticles` are parts of `trialEnergy`, which includes other resources.
`supported` is the resulting capacity. It is blank when no trial was run. Only `opening`,
`capacity` and `closing` describe the settled founder pass. These diagnostics
never supply extra cells or withdraw food.

`DispersalTrials` records the proposed departure (`Count`), supported density
(`Supported`) and `Accepted` departure before subsequent cancellation or
competition. `ArrivalDensity` is the proposed density after dilution. In clade flux
with `HabitatSelectionVersion == 2`, the accepted arrival is the smaller of that offer
and `SupportedDensity`, subject to the numerical floor. `Accepted` is the corresponding
source debit before dilution. All densities use cells/µL.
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

## Hydrogen comparisons

Use the same seeds for `PondOrigin`, `NoThermosynthesis` (vents) and `SunlitOrigin`.
Run each once with light pathways available and once with `-NoPhototrophy`.
Use `-NoHeat` throughout to exclude thermal awards and thermal protein mutations
while retaining hydrothermal flow. The phototrophy switch excludes light pumps as
well as photosystems. It leaves illumination and the day/night cycle in place.

```powershell
.\Simulate.ps1 -Scenario PondOrigin -Seed 101 -Worlds 4 -Generations 10 -NoHeat -Output reports/lab/spring
.\Simulate.ps1 -Scenario PondOrigin -Seed 101 -Worlds 4 -Generations 10 -NoHeat -NoPhototrophy -Hydrogen 0.1 -Output reports/lab/weak
```

`-Hydrogen` scales both the initial concentration and recurring input from 0 to 10
(default 1). The zero-supply control still carries the protein at generation zero.
These options correspond to `--no-heat`, `--no-phototrophy` and `--hydrogen` in
`tools/evolution_lab.py`. Resume uses the original conditions and saved stock.
Calibration has its own fixed conditions. Light-pump seeding requires phototrophy.

Compare home-patch density, density excluding the protected player and renewable
support separately. The habitat CSV distinguishes energy from `Hydrogen` and
`Hydrogensulfide`. The patch fields `DissolvedHydrogen` and `HydrogenInput` give
µM and pmol/µL per model day. Each `Accounting.HydrogenBalances` entry reconciles
opening plus input and net exchange less use and loss with the closing concentration.
The [game model](auto_evo.md#dissolved-hydrogen-and-acetogenesis) describes its
assumptions.

The finite planetary replay also debits H₂, replenishes the local stock, removes
escape and oxidation losses, and exchanges dissolved hydrogen between neighbours.
The older local Fe/S/P sensitivity solver holds hydrogen within each site. It uses
the same six-to-one demand assumption and local loss rates, omitting transfers of H₂.
Its equilibrium can differ from the game where neighbouring sites supply hydrogen.

## Controlled competitions

```powershell
.\Simulate.ps1 -Scenario Calibration -Worlds 4 -Workers 4 -Seed 101 -Generations 6 -Output reports/lab/calibration
```

Each worker builds a normal seeded vent world, then runs 1,696 independent
competitions in the starting patch. Except for Matched, pairs start at 100 or 1,000 cells/µL
per strain. The number of selection rounds defaults to six. The lab reuses
the game's full scoring paths for the selected food sources, competition,
uptake limits, costs and demographic update. Food is held constant between
rounds. Mutation, migration, the player, world effects and chemical settlement
are excluded. Pressure scores are recalculated after every population change.

| Treatment | What varies | Reference |
| --- | --- | --- |
| Supply | Glucose stock of 0.25, 1, 6 or 20 | Identical ancestral strain |
| Volume | 50%, 75%, 150%, 200% or 400% | Ancestral volume |
| Chain | 3, 4, 5, 7, 8, 12 or 17 cells | Solitary cells |
| Rosette | 4, 5 or 7 cells | Solitary cells |
| Breadth | Full investment in iron or sulphide | Both complete systems |
| Avoidance | Same chain sizes, also apply risk to food allocation | Solitary cells |
| Small | Half-volume cells in a chain | Solitary cells of the same half volume |
| Defence | 3, 4, 5 or 7 half-volume cells in a chain | Solitary cell the size of the group |
| Matched | Same as Defence, with equal initial group counts | Same total volume |
| Unrestricted | Breadth without the shared runoff cap | Both complete systems |

Only Breadth and Unrestricted use minerals. The iron fraction is 0, 0.5 or 1 of
a fixed 3,000 energy units from small iron chunks and dissolved sulphide.
All other trials use each glucose stock. Colony trials include no additional
grazer or a grazer of 2, 5 or 8 times ancestral volume. The grazer hunts
both strains without competing for glucose. Its density stays fixed at 5%
or 200% of one strain's starting density. The 200% treatment matches the
grazer density in the earlier avoidance-only experiment. `Refuge` means
adhesion closes the engulfment window for this unarmed grazer. The standard
grazer and prey-only cohorts have no motor. After the predation calibration,
they rely on incidental catches and weak propulsion. The regression tests
also test hunting specialists with one flagellum, maximum aggression
and focus, and half the default activity to reduce routine swimming costs.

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

A further 144 specialist trials per seed expose 100 hunters per microlitre to
four prey densities and two glucose stocks. Single cells and three-cell
chains test how prey size affects the feeding window.
The hunter has two, five or eight times ancestral volume. Its aggression of
100, 250 or 400 corresponds to zero, half or full extra pursuit effort. Only
the hunter consumes glucose, with prey replenished independently between
trials. Compare the same diet across effort levels in `specialists.csv`.

For the high glucose trials, the lab also advances the hunters once and uses
that fed population as the opening for both arms of a withdrawal experiment.
One arm keeps glucose at stock 6, the other loses glucose. Prey density stays
fixed in both arms. The eight subsequent rounds use the game's actual catch,
cost and recruitment calculations. `withdrawal.csv` records all 144 trajectories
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

Calibration also writes `invasions.csv`. Each world runs 18 cultures for 12
rounds with both populations free to change. Two identical strains compete for
the same glucose. Each starts at 25 cells/µL in one direction and
1,000 in the other. Initial glucose stock is 0.25, 1 or 6. After each withdrawal,
feed restores 0%, 8% or 100% of the deficit to that starting stock. This feed
applies only in the experiment.

The dashboard shows survival and changes in density and share separately.
Neither twelve rounds of persistence nor simultaneous growth establishes
long-term coexistence. Density losses and local extinction can eliminate even
identical rare strains. The report validates both censuses, food allocation,
the stock transition and all 216 observations per completed world. Older runs
with a Transport treatment also include 10% and 30% variants against the 20%
reference. The report still checks all 648 observations for those runs.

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

## Cell chemistry and physical units

Open **Cell chemistry** on the dashboard to compare a bacterial resident with its
surrounding water at the latest checkpoint. Select a reference reaction to see the
inputs and outputs at speed one, including pathways that have yet to evolve.
Use `-Modifiers` to see the potential rates of the reactions a resident actually
has in its patch. The lab reports potential rates after selection. The game uses
the bacterial storage limits described below. Reaction coefficients and the
nutrient ledgers retain their existing units.

Each world records the loaded `Physical` and `BacterialStorage` entries from
[`compounds.json`](../simulation_parameters/microbe_stage/compounds.json) and the
resolved process coefficients in `PhysicalUnits` in generation zero. The report
reads this snapshot even when the current checkout uses a different calibration.
Older histories without this block retain their original reports.

| World file | Contents |
| --- | --- |
| `compound_units.csv` | Quantity, basis, attomoles per unit and storage parameters where defined |
| `reaction_units.csv` | Resolved gameplay coefficients and their reference rates |
| `stoichiometry.csv` | Molecular ratios, turnover and material rates at speed one, when recorded |
| `cell_units.csv` | One row per bacterial species, occupied patch and generation, including generation zero |
| `reaction_rates.csv` | With `-Modifiers`, one row per calibrated input or output of each resident reaction |

Amounts use attomoles (amol). Rates use amol per gameplay second. The rate is
the molar ratio times the turnover times the inspected speed. For stored
materials this equals the resolved coefficient times its calibration times speed.
Match the last file to `modifiers.csv` by seed, generation, patch, species and
`reactionIndex`. Each reaction already includes its contributors and modifiers.
Summing repeated factor rows would double-count production. These rates estimate
potential under average light. They cannot be integrated over 50 million years
as continuous realised fluxes.

A blank molar conversion means that the entry has a different physical meaning.
For instance, the hydrogen coefficient for acetogenesis sets a half-saturation
concentration in µM. Hydrogen consumption is a separate molecular term.
Ambient gas fractions, relative light, collected heat, radiation exposure, toxin doses and
light charges also retain their own meanings. The ATP cost of a charge appears
as an input to its synthesis reaction. A measured zero rate remains zero.

### Molecular accounting

For a calibrated reaction in [bio_processes.json](../simulation_parameters/microbe_stage/bio_processes.json),
`Stoichiometry` gives molecular equivalents consumed and produced in one net
reaction. `TurnoverAttomolesPerSecond` sets its activity at speed one. The registry
converts stored materials to bag units once during loading. The process inspector
reports the same balance at the observed or predicted speed. Minus indicates
consumption and plus indicates production.

The outer inputs still specify environmental requirements. Outer gas outputs
carry the patch model's existing long-term response. Gas exchange in amol/s is
diagnostic and never enters the bag or debits an environmental stock twice.
For example, the starter's 0.025 µM hydrogen affinity coexists with an estimated
18.51 amol H₂/s at speed one. Each 12 H₂ and six CO₂ yield 0.95–1.00 glucose
equivalents [depending on efficiency](experimental/systems/metabolism.md#acetogenesis-slider-experiment), representing [acetate production](https://pmc.ncbi.nlm.nih.gov/articles/PMC4676187/).
The glucose pool combines metabolically usable carbon products. The table below
uses level 1 yields. Efficiency can raise the ATP output of respiration,
fermentation and iron oxidation by up to 5% at fixed inputs.

| Pathway | Net assumption per reaction |
| --- | --- |
| Glycolysis | One glucose yields [two ATP](https://www.ncbi.nlm.nih.gov/sites/books/NBK26894/) and six carbon atoms in untracked products |
| Fermentation | One glucose yields three or four ATP in [butyrate-like or acetate-like models](https://pmc.ncbi.nlm.nih.gov/articles/PMC4959221/), two CO₂ and four residual carbons |
| Respiration | One glucose and six O₂ yield six CO₂, with a provisional [20 ATP in bacteria](https://pmc.ncbi.nlm.nih.gov/articles/PMC12636570/) or [30 in mitochondria](https://www.ncbi.nlm.nih.gov/sites/books/NBK26894/) |
| Nitrogen fixation | [One N₂ and 16 ATP](https://pmc.ncbi.nlm.nih.gov/articles/PMC4057678/) yield two ammonia equivalents and one H₂ |
| Oxygenic photosynthesis | Six CO₂ yield one glucose equivalent and six O₂ |
| Anoxygenic phototrophy | Six CO₂ require [24 Fe(II)](https://pmc.ncbi.nlm.nih.gov/articles/PMC2737918/) or [12 H₂S](https://pmc.ncbi.nlm.nih.gov/articles/PMC5934491/) per glucose equivalent |
| Sulfide chemosynthesis | 0.465 fixed C per S, a game yield within a [published range](https://pmc.ncbi.nlm.nih.gov/articles/PMC5928099/) |
| Iron oxidation | Four Fe(II) per O₂, with provisional yields of 0.04 or 0.10 ATP per Fe(II) |
| Mucilage | One hexose residue per glucose equivalent |

Fermentation and respiration include their glycolytic steps. Each pathway
pays for its own glucose. Auto-Evo weights ATP yield by how much glucose
each active pathway can use in that patch. The starter's cytoplasm still
consumes 1.2 amol glucose/s and produces 2.4 amol ATP/s at speed one.

Validation covers substrate carbon and fixed nitrogen. ATP is a recycled
energy carrier. Residual carbon tracks material in unmodelled end products
without releasing extra DOM. The model omits cofactors, protons, water and
several redox products. Turnover rates and energy efficiencies are game
parameters. Temperature, radiation, light-driven pumps, toxin and light
charges retain their existing gameplay coefficients where a molecular recipe
would require an additional calibration.

### Bacterial storage and reserves

The editor's storage figure is the ATP limit. Hover over it for capacities by
compound. Each row assumes the cell can use or absorb the substance. A secretion
limit does not confer the ability to manufacture the product. The lab shows
capacity at the census size. It has no information about how full a living
cell's stores were during play.

| Material | Dissolved ceiling at reference size | Additional capacity at reference size |
| --- | ---: | ---: |
| ATP | 0.750 amol | None |
| Glucose equivalents | 0.367 amol | 128.205 amol stored carbohydrate |
| Nitrogen | 0.183 amol | 35 amol assimilated nitrogen |
| Phosphorus | 0.733 amol | 1.5 amol polyphosphate |
| Iron and hydrogen sulfide | — | 0.100 and 0.125 surface processing units |
| Toxin, mucilage and light products | — | 1, 0.5 and 0.5 product units |

These are provisional game parameters. Preserving the starter's ATP and total
carbohydrate capacities fixes two of the values. The reserve categories draw
on [bacterial storage inclusions](https://api.pageplace.de/preview/DT0400.9781292235196_A31976983/preview-9781292235196_A31976983.pdf#page=90).
The numerical limits make no claim about the measured composition of LUCA.

Multiply the dissolved concentration in mM by cell water in fL. Add reserve
attomoles scaled by relative cell volume. Apply cytoplasmic crowding once and
divide by the compound's attomoles per unit to obtain the gameplay limit.
Product limits also scale with usable volume. Fe(II) and reduced sulfur use
small buffers proportional to surface area. Their amounts describe available
substrate for processing. No free cytosolic concentration is inferred.
Hydrogen remains an environmental condition and DOM uses the existing uptake path.

Each compound has one conserved balance. Dissolved material fills first and
the remainder is held in reserve. Mobilization is immediate at the existing
consumption rate. There is no second stock to duplicate at division, on loading
or when sharing between colony members. Reserve synthesis costs, mobilization
kinetics and heritable investments in storage machinery are outside this model.
Adding a metabolic system no longer grants a bacterial storage bonus. Its
cytoplasmic demand can lower storage if the cell is crowded.

Live storage uses absolute limits. Editor and species dictionaries express
differences from the nominal capacity, including negative differences. Auto-Evo
uses the appropriate compound for cloud and chunk collection, nutrient scoring
and toxin storage. The lab records the actual species limits in `Physical.Capacities`
and the crowding multiplier in `Physical.StorageFactor`. The ATP ceiling is in
`ATPCapacityAttomoles`. Older reports without a profile omit the split.

### Calibration assumptions

- The ancestral sphere has a diameter of 1 µm. Scale its volume (π/6 fL) and
  surface area (π µm²) by the existing bacterial capsule ratios. Assume 70% of
  the volume is accessible water. Eukaryotes have no calibrated geometry here.
- One ATP unit represents 1 amol. Dividing an amount dissolved in cell water
  by that water volume in fL gives mM. ATP capacity at full storage is a ceiling.
  Glucose capacity counts hexose equivalents and may include polymer reserves.
- Cytoplasmic glycolysis anchors glucose at two ATP per glucose. This gives
  1.2 amol glucose and 2.4 amol ATP per second at speed one. Mucilage counts
  incorporated sugar residues. Iron and sulfide describe substrate processed
  using four Fe(II) per fixed carbon and 0.465 carbon per sulfide respectively.
  These are provisional pathway equivalents. They cannot give a free cytosolic
  concentration. DOM retains the habitat ledger's 12.4 fg C per biomass unit.
- The ammonia and phosphate conversions divide estimated elemental mass by
  the starter's 19 and 18 growth units. The estimates use the modern microbial
  [cell mass fits, equations 4 and 6](https://doi.org/10.1128/AEM.00493-19),
  with nitrogen and phosphorus masses of 39 V^0.38 and 2.8 V^0.15 fg for volume
  V in fL. Phosphorus has the weaker fit. The resulting factors stay fixed as
  species evolve. A species' growth costs determine its reported quotas.

In `cell_units.csv`, `_uM` means µM and `_um2` means µm². One µM supplies
1 amol per pL, or a million amol per µL. Divide the per-cell quota by the
local dissolved concentration to get the ideal water volume in pL. With
zero supply the volume is blank. Multiply the quota by the local cells/µL
and divide by a million to get the demand in µM for one doubling. For example,
100 starter cells/µL would need about 0.218 µM N and 0.0082 µM P. A colony
already contributes each member to the census. This comparison assumes
complete capture with no recycling, new inflow or losses.

## Inspecting metabolic reactions

Enable `-Modifiers` on a new experiment to record the
[process inspector](process_modifiers.md#reading-the-inspector-in-game) for
every resident microbe species in each occupied patch.

```powershell
.\Simulate.ps1 -Modifiers -Scenario SunlitOrigin -Generations 10 -Seed 101 -Output reports/lab/inspected
```

The Python option is `--modifiers`. The manifest keeps this setting on resume.
Collecting the extra data takes time and disk space, so it defaults to off.
Calibration runs and earlier histories lack the observations needed for this view.

In the dashboard, **Reaction potential** shows the latest checkpoint of the
selected world. Select a patch resident and reaction, then hover over a factor
for its definition. The generation slider controls the historical charts only.
The rates estimate what residents could produce at average light after selection.
Competition, resource allocation and live cell inventories can further limit output.

Each world has a `modifiers/NNNNNN.json.gz` file per generation including generation
zero. These files store definitions, products and individual source rates alongside
the measured inputs and effects. The report streams the history to `modifiers.csv`
in that world's folder. Use the seed, generation, patch and species to identify a
resident. A blank `reactionIndex` marks a whole-cell effect. For a reaction, a blank
`sourceIndex` marks a shared factor. Both indices are zero-based within their
parent and distinguish profiles or sources that share a name. Use `effect` for the
stable JSON ID and `target` and `operation` to interpret the raw value. The rate
columns repeat for each effect and should be read once per reaction or source.

## Comparing builds

For a performance regression check, run the same experiment in two different folders.
Use the same worker count and resume points to make timings comparable. After both
runs finish, compare the observations directly from the checkout.

```powershell
python -B tools/compare_evolution_lab.py reports/lab/pilot reports/lab/candidate --csv reports/lab/paired.csv
```

The command checks the scenario, seed range, target, checkpoint interval and schema.
It compares all evolutionary fields, excluding elapsed times, managed heap,
the optional allocation profile, pruning reuse and ranking computation counts. It sorts independent
migration records by species, source and destination. A changed species ID counts as a
difference. Exit codes are 0 for agreement, 1 for a difference and 2 for an input error.
The optional CSV contains both timings, heap sizes in bytes and changed sections per
observation. Generation zero is compared but excluded from performance statistics.
For two continuations from generation 12, use `--first 13` to exclude their common history.

## Interpretation

Generation zero is the initial world. Each later observation follows one seeded
Auto-Evo run in serial steps, the explorer's world effects and result application.
The lab keeps the player species record at zero density. `playerPopulation`
is the mean across all patches, including empty water. `playerFirstZero`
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

Bacterial volume is relative to a reference cell. Shape counts distinguish forms and exact
values of elongation, taper, curvature, polar asymmetry, flattening and angularity at any
volume. System combinations count distinct multisets of organelle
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

Each patch reports a `Density` mapping from microbe species ID to standing
cells per microlitre after selection and dispersal. An initial density of
100 cells/µL corresponds to about 5,000 cells in a 50 µL drop. The HUD shows
the player species in the current patch, including gameplay changes. Each
member of a bacterial colony contributes to the concentration.

In `DensityVersion` 2 the local `Population` and `Density` fields have
the same values for microbes. The former also covers multicellular
organisms. The global species value is a mean across all patches including
empty ones. Summing those means across microbial species gives `meanDensity`.
The `population` field retains the same value for existing report readers.
Biomass, mature group equivalents and player density follow this convention.
A world mean describes the model's equally weighted habitats. Unknown patch
volumes preclude estimating the number of living cells on the planet.

The reporter still understands archived histories with separate sampling
counts. Use `meanDensity` when comparing those histories to new experiments.

The habitat report includes `beforeMigration`, `departed`, `arrived`,
`cellsPerMicrolitre` and `supportedCellsPerMicrolitre`. The signed
`densityGap` uses the final standing concentration minus the renewable
estimate for the accepted diets. An unassessed patch has a blank gap.
Dispersal can change this difference even when the residents are in balance.
Compare each census to its own support and check how much support itself
changes before interpreting proximity as a stable equilibrium.

The lab reports `meanDensity` across every patch, `occupiedDensity` across
inhabited patches only, `occupiedPatches` and `peakDensity`. Unoccupied worlds
report zero for all four. When comparing differently sized worlds, use density
and the number of occupied patches together. The lab measures the following additional
quantities for each living microbe species, summing within patches and
averaging across patches.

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

New histories include `AmmoniaCapture`, `PhosphateCapture` (levels 0–3) and the
inherited foraging `Strategy`. Compare them with `Physiology.MembraneLoad` and
habitat concentrations. A missing field in an older history gives no measurement.

## Clade flux accounting

`Accounting.CladeFluxVersion == 1` selects the [clade model](experimental/systems/auto_evo.md#clade-flux).
The lab records one `CladeFlux` row per selected patch, habitat and ID from M3, or per patch
and ID in earlier runs. `Fitness` is in inverse seconds,
`NetATP` in game units/s, and `Nitrogen`, `Phosphorus` and each route's `Need` in pmol/cell/day.
A null `NitrogenLimit` means fixation covers replacement. `Primary` and `Food` are potential
cells/µL before nutrient limitation. The latter includes finite food and catches. For each clade
take the least of their sum and the two nutrient limits, then subtract kills.

In movement-aware histories `AvailableAfterStationary` is ATP production
less stationary demands, in game units/s. Subtract `InjectorATPPerSecond`
and cap `MovementATPPerSecond` at `RequestedMovementATPPerSecond`, with a
floor of zero. The ratio gives `MotorPower` or one with no movement cost.
`NetATP` retains any deficit at requested duty for ATP repair selection.
Only a positive surplus supports division.

In histories with [ecological niches](experimental/systems/auto_evo.md#ecological-niches),
`Accounting.CladeFlux[].Niches` lists the sorted registry IDs earned by that clade in that sample.
An empty list means no qualifying role. Earlier histories lack the field. To reproduce a share,
group `Budgets[].Awards` by patch, habitat and ID, sum realised `Energy` for that pathway and divide by
the clade's total there. Use `IsPrey`, keep DOM and POM separate and split sunlight by the
award's `Donor`. Compare with the allocation before migration. In tree-free clade runs
`HoldsNiche` is null and patch `Niches` is empty. Earlier runs retain their tree diagnostics.

### Microbiome water budgets

From M1 onward, `Patches[].Habitats` describes the water at the census, including
generation zero and empty patches. `Accounting.Habitats` is keyed by patch ID and describes
the preceding competition, using opening stock and the final allocation. Each array has
one entry per active physical habitat and one for any remaining background (`Name` null).
Use `Area` as a fraction, `Temperature` in °C and `Ph` as local pH. In `Water[compound]`,
`Concentration` is µM and `Input`, `Available` and `Used` are pmol/µL/day. The last two
are null outside a competition. The reporter checks area-weighted sums against census
stocks and inputs, and against the allocation's `Water` ledger.

With `Accounting.HabitatCompetitionVersion == 1`, local draws come from independent
[habitat competitions](experimental/integration_contracts.md#evolutionary-habitat-budgets).
Earlier records apportioned patch use by concentration. Match `CladeFlux[].Habitat` and
`Budgets[].Habitat` to the habitat name, including null. Local `Opening`, `Capacity`,
`FeedingDensity`, `Killed` and `Population` are cells per local µL. `Failure` records the
viability barrier. Weight these densities once by area to reconstruct `Outcomes`.
Source amounts, catches and awards under `Budgets` already include area. Sum them directly
for the patch. The reporter also checks nutrient shares and realised fractions per habitat.

With `Accounting.HabitatSelectionVersion` 1 or 2, `MutationProfiles[].Habitats` splits the
patch's attempts and shortlist by habitat name. A non-null `CladeFlux[].FounderNiche`
identifies the sample and role that admitted the new lineage. Exactly one row must identify
each founder and that role must still occur in its local `Niches`. Each migration screen
above the numerical floor records local `Capacity`, `Area`, `Metabolic` and `Tolerance`
in `DispersalTrials[].Habitats`. The reporter checks the area-weighted support and decision.
Version 1 required support for the entire arrival. Version 2 also checks that the accepted
departure delivers exactly the supported portion of the offer.

### Food chain records

For bacteria, `Species[].OrganicShare` and `HydrolaseShare` are percentage points
already included in `Physiology.ProteinLoad`. All three loads are fractions of
capacity. `Physiology.MetabolismFactor` is the reciprocal of the highest load,
capped at one. The `GrowthShare` in Calibration is a comparison of final populations.

`Species[].Energy[]` records the patch in `ID`. Its `Flows` list gives the structured
inputs to the editor food chain. Each entry contains `Kind`, `Compound`, the supplying
lineage's `Provider` ID for prey or hosts and positive `Energy`. Divide by the sum of
flows for this consumer and patch to obtain the displayed fractions. Keep `Dissolved`
and `Particulate` organics distinct. Combine chunk sizes within each compound. Combine
sunlight routes into one light input. Use `Accounting.Budgets` to split them by donor.

To compare across the Stage 4 transition, check the new flows against awards first.
Exclude only `Flows`, patch `Niches` and outcome `HoldsNiche` in addition to the usual
timing and profiling differences. Preserve the actual `CladeFlux[].Niches` and every award.
The standard paired comparator still flags changes to any of those records.

`Water` records available and used pmol/µL/day. Compare molecular donor use with the sum of
`DonorPicomoles` across awards and divide by `MicromolarPerUnit` to reconcile stock changes.
For these runs an award's `Limit` is its potential energy before nutrient limitation.
The report checks shares, realised withdrawals, cohorts and organic transfers separately.
Older histories use their recorded demographic rules. The separate planetary replay remains
a diagnostic extrapolation. The legacy settling and founder retry switches apply to miche runs.

## Population accounting

The headless lab records the final competition pass for each simulated patch.
Existing E1 observations remain readable. Their accounting coverage is zero.
Use the audited generation count in the report to distinguish missing records from
verified zero discrepancies. To compare builds, keep the old experiment folder,
use the same seeds and scenario in a fresh folder and compare equal generations.
Earlier versions did not record founder energy, so raw award totals are not directly
comparable across that boundary.

The compressed snapshot's `Accounting` object contains the following arrays.

- `Budgets` uses patch ID and a local source index in `Leaf`. In miche runs
  this indexes the patch's `Niches` array. In clade runs use the source fields directly.
  Available energy is shared across all eligible residents and candidates. Unused
  energy had no recipient. Awards record allocation before the survival filters.
- `Outcomes` gives energy, individual cost and population after those filters.
  Join awards on patch, ID and Founder together. When a candidate replaces the
  parent, its final ID matches the displaced resident. Founder distinguishes them.
  Candidate estimates used during mutation search are never additional awards.
- `Rejections` records candidates failing the shared allocation after passing the
  initial screen. That patch is rescored with the previous niche occupants restored.
- `FounderRechecks` records the donor, patch, trial density, support and
  admission decision for each late trial. At most one enters full competition
  per patch. Check the founder outcome for the same patch and parent to see
  whether it survived that competition.
- `Adjustments` describes the player population clamp. `Transfers` gives requested,
  available and moved populations after that clamp. Transfers cannot borrow from
  incoming migrants. `Moved` is the source debit. Multiply it by `Delivery`
  to obtain the arrival. A positive `DepartureLimit` also caps departure at
  10% of surviving density. The report matches the planned and observed
  transfers by source, destination and species using
  `DensityTransfers`.

The report checks source limits and reconciles individual energy and patch
populations after player adjustments and dispersal. Energy comparisons tolerate
floating-point rounding (relative tolerance 0.00001). Density checks allow floating-point roundoff.
Discarded energy counts awards to zero-population outcomes. A declining lineage
can still have survivors after losing its last niche, so this measure alone
cannot identify all awards to species without a niche. The lab measures
allocations within Auto-Evo, independently of chemical consumption.

### Demographic continuity

With `Accounting.DemographyVersion` 2, an outcome records `Previous` density before splitting,
`Opening` density after splitting and the local `Capacity` supported by
the resource allocation. Founders start with zero prior population and identify their
local donor through `Parent`. Group by patch and donor, including the resident,
to reconcile the starting counts against both the recorded prior and the
preceding snapshot. A founder retaining its parent's ID still has a separate row.

`Births` and `Deaths` measure recruitment and losses per outcome.
With predation, both can be positive. `Deaths` already includes `Killed`.
Opening density plus recruitment minus losses gives the provisional
food-supported result (`Population`). `SettledDensity` is the density
after renewable support and refinement, before player effects and migration.
The report uses the first for food and organic flows and the second for
checking the committed patch densities.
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

The raw cohort flux describes provisional selection. For newer observations,
the reporter also checks `Adjustments.ProtectedDeaths` against the decline,
shortfall and difficulty strength. `WithheldDissolved` and `WithheldParticulate`
must match the mass of these protected cells and the configured soluble share.
The organic totals and nutrient diagnostics retain that mass in survivors.
The reservoir receives the net release. Histories without these fields
retain the original gross release for comparison.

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
  turnover. `protectedDeaths` and `protectedMass` quantify avoided deaths
  and their mass. They are excluded from release and counted in `selectedMass`.
  `thresholdMass` is neither a death nor a release.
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
For each dissolved mineral, closing stock equals opening plus exchange and gross input,
minus losses and any FeS. In new histories use `inputIron`, `inputSulfide`, `inputAmmonia`
and `inputPhosphate`. The legacy `ventAmmonia` field is the vent subset of `inputAmmonia`.
Generation zero has no interval input. Snapshot `Patches[].WaterDistribution` gives the
current background, patch-average excess, fractional coverage, focused input per day and
total concentration inside each plume, including hydrogen. Reconstruct the mean with
`Background + Coverage × (Inside − Background)`. The lab uses patch means for metabolism.
It does not simulate individual trajectories through the live field.
Values in `minerals.csv` are µmol/L,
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

### Nitrogen and phosphorus demand

The lab estimates the cost of building new cells in each patch. This diagnostic
does not withdraw resources, cap population, change selection or enter saved
worlds. Reports from earlier runs without `Accounting.Nutrients` omit it.

The reference cell contains an assumed 0.00015 pmol of N and 0.000015 pmol
of P. The first value corresponds to the 2.1 fg N per cell oceanic mean in
[Fukuda et al. (1998)](https://doi.org/10.1128/AEM.64.9.3352-3358.1998).
The second uses the pooled molar N:P ratio of 10 in
[Fagerbakke et al. (1996)](https://hero.epa.gov/reference/2308348/).
These modern analogues give a scale for sensitivity tests. Ancient cellular
quotas and the accessible fraction of each pool remain uncertain.

Each world's `nutrients.csv` has one row per patch per interval, including
empty patches. N and P columns are pmol/µL. Counts are cells/µL. One interval
is a demographic update, not an integration over 50 million years of cell cycles.

- `openingN` and `openingP` are the preceding census's dissolved total ammonia
  and inorganic phosphate. The later opening in `minerals.csv` already includes
  effects such as the existing population-based ammonia adjustment. Subtracting
  those changes here would risk charging consumption twice.
- `living` and `selected` estimate structural stores before and after selection,
  before dispersal. Intracellular reserves are unknown. Cohorts are matched by
  patch, resolved species ID and founder status. Each quota scales separately
  with the original cohort's reproduction cost relative to the starting cell.
  Splitting a founder cohort does not create cells.
- `demand` is the sum of `recruit` and `replacement`. Recruits are the births
  before the viability cutoff. Replacement cells reflect the assumed turnover
  of supported survivors. The reporter verifies that living stock plus demand
  equals selected stock plus `debris`, ingested `prey` and unresolved `cutoff`
  losses. `leakage` is shown separately from cell construction.
- `fixationPotential` uses the energy-limited ammonia rate over one reference
  growth interval per division. `selfSuppliedN` caps this at that cohort's own
  division cost. `required` is the remainder to source from water. Phosphorus
  has no equivalent fixation. Neither atmospheric nitrogen nor solid deposits
  count toward the dissolved stock.
- `uptake` is the smaller of required and opening quantities. `deficit` is
  the uncovered amount. `fraction` is required divided by opening stock,
  blank for zero stock. `supportedBirths` scales the observed mix of births
  by the tighter element, up to the observed count. This assumes full access
  to local dissolved nutrients. Each interval starts from observed water.
  A series of surpluses does not establish a sustainable replenishment rate.
- `organic` estimates the opening organic inventory using reference quotas
  per unit biomass. `food` covers consumed DOM and privately captured POM.
  `mineralised` estimates potential recycling from the remaining old material.
  The organic pools do not track elemental composition. These estimates,
  fresh debris, shared DOM and ingested prey give no credit toward demand.

The dashboard and generation records average concentrations over all patches.
`shortPatches` counts local shortfalls and `unsupportedBirths` sums the
excess over local budgets. Unoccupied water cannot offset another patch's
shortfall. The dashboard starts the flow plots at zero before the first update.

### Persistent phosphorus accounting

Each report with nutrient observations also reconstructs `phosphorus.csv`.
This is a diagnostic replay of the observed population history. The game
never reads this file. Resumed and report-only runs replay the complete
series from the first census. Reports without nutrient data skip this step.

Each row covers one patch, interval and scenario. Amounts are pmol P/µL.
The six histories are independent and start with the observed dissolved
phosphate and the structural P of the opening cells. The tracer assigns
no phosphorus to primordial organic carbon, primary producer exudates
or leakage because their elemental composition is unknown.

| Scenario | Accessible share of local water | Replacement of supported survivors | Recovery |
|---|---:|---:|---:|
| Reference | 100% | 10% | 100% |
| NoRecycling | 100% | 10% | 0% |
| Access10 | 10% | 10% | 100% |
| Access5 | 5% | 10% | 100% |
| Turnover30 | 100% | 30% | 100% |
| Turnover100 | 100% | 100% | 100% |

1. Start from the previous diagnostic `closing` water. Pay for observed
   recruitment and the scenario's replacements from `accessible` water.
   Inaccessible phosphate remains in the pool. An unpaid `shortfall`
   never creates atoms or suppresses actual births. Only the replacement
   term scales with turnover. One complete replacement per interval is
   a sensitivity test, not a geological rate estimate.
2. Distribute the available cellular P (previous living stock plus uptake)
   over selected cells, debris, ingested prey and numerical cutoff losses,
   in proportion to the current structural costs. This simple mixing
   assumption conserves P when mutation changes quotas and when the
   observed births could not all be funded. The resulting `live` stock
   can differ from the theoretical requirement. Transfer P with the
   selected species during migration. A fractional move carries the departing
   share of structural P. Report transit dilution and player adjustments in
   `removed` and the viability cutoff separately from physical mortality.
3. Trace P in old dissolved and particulate organic pools using measured
   consumption, hydrolysis, sinking, diffusion and plume transport. Shared
   hydrolysate stays in DOM. New debris enters the two pools after transport.
   Mineralisation releases a fraction of the unconsumed old material. Hold
   private food and ingested prey in `food` for one more interval before
   assuming complete release. This optimistic recovery assumption and
   the zero-recovery comparison bound the recycling contribution. Neither
   gives same-interval credit toward uptake.
4. Apply the observed net pre-mixing change as a proportional loss or an
   absolute addition. The snapshots cannot distinguish coincident opposing
   events. Recompute simultaneous water exchange on the remaining gradients
   with the recorded connections and upwelling. Apply the observed fraction
   lost to sorption. Add `recovered` P at closing. The `observed` concentration
   remains the game's independent census value.

For each patch the reporter checks that the five opening stocks plus loads
and net transfers equal the five closing stocks plus flushing, sorption,
cutoff, player removals and withheld recovery. Water, organic and cellular
transfers must each sum to zero across the map. The dashboard compares
mean stocks across all patches and counts local shortfalls separately for
each scenario. These estimates describe the cost of the same observed
history under different assumptions. They cannot predict which organisms
would have survived under a binding limit.

### Ecological turnover and phosphate throughput

`turnover.csv` contains a local experiment for each assessed, inhabited patch at
each completed evolutionary interval. A census starts an independent
365-day window with the reference phosphorus stocks above. It uses the
observed cells per µL and divides living P by that density for the
community's mean quota. Dissolved and particulate organics and retained
food start in a single delayed recycling pool. Later censuses start from
their own tracer records. Daily outcomes never enter the evolutionary
history, and generation zero has no energy awards to replay.

The diagnostic holds the community's composition, energy awards and
surrounding water constant. The daily upper bound on cells is the sum
of energy-supported capacities of selected cohorts still resident at
census. Immigrants bring phosphorus, with no additional energy award.
Patches with no remaining locally selected cohort count as `ecoPending`
until the next assessment. These patches are excluded from the averages.
Locally selected survivors with zero capacity still count.
The model subtracts the original turnover provision before charging a
different replacement fraction using 0.96 energy units per biomass.
Leakage and maintenance stay in the price. Renewing the recorded awards
every day is an optimistic assumption, especially for food and finite
deposits. HalfEnergy tests this dependence. The windows are local
experiments with external reservoirs and cannot be summed to infer a
whole planet's supply.

The reference transport ceiling is 6 amol P per cell per day, scaled by
`water / (water + 0.040)` with concentrations in pmol/µL. In the modern
North Pacific, [Björkman et al. (2012)](https://www.frontiersin.org/journals/microbiology/articles/10.3389/fmicb.2012.00189/full)
report a community mean half-saturation concentration of 40 nM and
ambient rates of 1.6–7.4 amol per cell per day in non-pigmented bacteria.
The chosen ceiling is a sensitivity assumption. Those ambient rates are
not measurements of maximum transport in an ancient ocean. The daily
turnover, mixing, retention and processing fractions are also assumptions.

| Scenario | Change from reference |
|---|---|
| Reference | 10% turnover, 10% organic processing, 10% of processed P exported, 1% water exchange per day |
| SlowMixing / FastMixing | 0.2% / 5% water exchange |
| SlowReturn / FastReturn | 2.5% / 40% organic processing |
| NoReturn | Export all processed material |
| ClosedCycle | No exchange and no export |
| SlowUptake / FastUptake | 3 / 12 amol per cell per day |
| LowTurnover / HighTurnover | Replace 5% / 20% of cells per day |
| HalfEnergy | Half of each resident cohort's award |

Each day, flush the prescribed share of local water. Build cells from
the remaining phosphate up to the transport and energy ceilings. Today's
deaths enter the organic pool after processing the older material.
Recycled P and incoming water become available the following day. Incoming
concentration is the weighted mean of neighbouring reference water,
including unoccupied patches, using the relative exchange weights in
the mineral ledger. Isolated patches receive no external water.

The reporter checks the total P balance and records gross uptake, deaths,
recycling, exports, flushing and imports in pmol/µL. It reports cell
density after 30 and 365 days, and solves independently for the maximum
stationary density under those assumptions. At stationarity each cell
must replace its daily mortality times its quota. `criticalP` is the
water concentration that just supports this flux, blank if even saturated
uptake cannot cover it. Net imports must replace exported P. In a closed
cycle the finite inventory must also cover both living P and detritus
awaiting processing. A daily withdrawal cannot exceed unflushed water.
The smallest of these bounds and the energy capacity sets `steadyCells`.
This conditional estimate is distinct from an observed evolutionary plateau.

### Connected patches and recurring supply

`planet.csv` replays each assessed census with equal volumes of water per
patch. Each replay starts from the reference phosphorus ledger, the recorded
organic reservoirs and the closing mineral stocks. It runs for 365 model
days, or ten model years at the requested final census. These days test a
frozen ecology and have no conversion to evolutionary time. The reporter
reads completed snapshots and never supplies inputs to Auto-Evo.

The local cell quota, turnover, phosphate uptake and processing rates follow
the turnover experiment above. The mix of local residents and their energy
conversion rates stay fixed. A patch populated solely by arrivals after
selection has no local award yet. Its living P is held in reserve, and its
cells are excluded from replay density. All patches, including empty water,
count toward the denominator. The resulting mean is a map statistic in
cells/µL. It has no weighting for real ocean area or depth.

#### Water, particles and sediment

Each day, cells feed and replace losses. Water then exchanges dissolved P,
iron and sulfide once across each neighbouring pair. The transfer equals
the concentration difference times 0.01 divided by the larger of the two
neighbour counts. Vertical upwelling links use 0.04375 in place of 0.01.
All gradients use the same pre-exchange inventories. Iron and sulfide
remain in game stock units. Phosphorus uses pmol/µL.

Of yesterday's organic P, 10% is processed. Of that, 90% returns locally
and 10% settles on the seafloor in the same region, divided equally among
eligible patches. Without a regional seafloor it settles locally. One
percent of the settling flux is buried permanently. Old labile sediment
releases 1% per day. Newly released material becomes available tomorrow.
The reporter checks water, living P, organic P, sediment and cumulative
burial against the initial inventory plus weathering, net water exchange
and net settling. World exchange and net settling must cancel.

Annual weathering adds one twenty-thousandth of the initial map's dissolved
P, shared equally between coastal, tidepool and estuary patches. With no
such patches the input is zero. The modern marine P residence time of
[11,000–27,000 years](https://www.nature.com/articles/s43017-024-00603-4)
motivates the scale. Ancient weathering, burial and release rates remain
uncertain. Sulfide sources recover 8% of the deficit to their initial
concentration over 30 days. Iron follows the same rule at vents, seafloor
and caves with ambient oxygen at or below 0.01. These are sensitivity
assumptions. No further oxidation or precipitation is applied in this window.

#### What pays for growth

Each award retains the recipient's ratio of supported cells to energy.
Sunlight and ambient energy can recur. Iron-dependent sunlight shares the
same Fe(II) stock as direct iron metabolism. The daily ceiling is 18% of
each dissolved mineral stock and 12% of each awarded chunk stock. Chunks
and glucose have no replenishment. The reference charges one recorded
mineral withdrawal per full day of awards. The game has no established
conversion between a mineral withdrawal and cell-days of metabolism.

Feeding draws at most half the DOM and 40% of the POM. Of the POM draw,
35% becomes DOM after feeding. Use the recorded mass and energy for each
organic source. Historical fixed-price observations give 0.72 energy per captured unit.
All predators drawing on the same prey cohort share its day's mortality
allowance. The recorded mass per prey converts catches (`preyTaken`) to
biomass (`preyMass`). Total catches cannot exceed the biomass lost that
day. Ordinary ingestion uses 70% of the catch. Metabolic injector awards
use the recorded deaths, actual carbon consumed and energy earned. When
replaying fewer catches, scale all three by the same fraction. Remaining
losses become debris.
Old unconsumed food decays at 10% per day in assessed communities.
Debris and exudate enter after feeding. Edible carbon and structural P
have separate ledgers. Predator energy does not create extra structural P.

| Scenario | Change from Coupled |
|---|---|
| FixedAwards | Supply the recorded energy ceiling externally to isolate the cost of renewing resources |
| NoGeology | Disable weathering and mineral inputs |
| FastGeology | Recover 8% of the mineral deficit per day |
| SlowMixing | Use one fifth of the usual water transfer |
| NoBurial | Keep all sediment available for release |
| NoFood | Disable DOM, POM and prey consumption |
| MonthlyDraw / AnnualDraw | Spread a mineral withdrawal over 30 / 365 days at unchanged daily energy demand |

#### Reading the results

The reference at each census records year one. The final census records
years 1, 9 and 10 for every scenario. Flows and energy are cumulative from
the start of that replay. Subtract year 9 from year 10 for the final year's
flows. Stocks are closing values. `startingCells`, `meanCells` and
`endCells` describe the selected year alone. `cells` is the original census.

The final dashboard and `generations.jsonl` also estimate a density
supported by recurring inputs. For each dissolved fuel, count at most
the share of its use replaced by global inputs in year ten. Weight those
shares by primary energy, counting light and ambient awards in full and
finite deposits and glucose at zero. Secondary food earns no independent
credit. Multiply year ten's mean density by the smaller of this fraction
and weathering divided by burial, capped at one. Zero burial requires no
replacement. The external-energy control has no renewable estimate.

This calculation assumes constant yield and proportional losses at the
observed mix. World totals can hide local shortages. Even a flat density
can coincide with a declining mineral stock or net P burial. Interpret
this as a sensitivity estimate, never as proof of long-term equilibrium.

### Mineral calibration on archived worlds

Run the following from the checkout with Python 3.10 or newer. The source
is the E9N combined directory. Choose a new output directory for each run.

```sh
python -B tools/evolution_calibration.py reports/lab/e9n/combined --output reports/lab/e9o/final --jobs 8
```

The tool reads the two panels of four arms and twelve seeds each, checks
the ten intervals of 50 Myr and excludes Heat budgets. It uses the saved
reference phosphorus histories, resident cohorts, energy awards and
neighbour graph. It requires the E9N coupled control to reproduce the
archived patch budgets within numerical tolerance. It never starts Godot,
resumes evolution or changes the archive. The existing reports retain their
original mineral prices by default.

#### Cost per cell-day

A cell-day is one supported cell for one model day. For each award, multiply
the recipient's capacity by the fraction of its awarded energy from that
source. This gives cell-days claimed at full use. Multiply by its own
structural biomass in reference cells before pooling claims. This preserves
the recorded cost of larger cells, fractional iron dependence of sunlight,
and sharing of dissolved iron across pathways.

Use 12.4 fg C per reference cell from [Fukuda et al.](https://pubmed.ncbi.nlm.nih.gov/9726882/).
The 6.1 and 18.7 fg alternatives span one reported standard deviation.
At the existing daily replacement fraction of 0.10, a reference cell
requires 12.4 × 0.10 / 12,000 pmol C per day. The two exuding routes divide
this by 0.90 for Thrive's exudate allocation. Direct iron metabolism uses
a carbon-equivalent yield without that adjustment.

| Route | Conversion | Reference draw in fmol per cell-day |
|---|---|---:|
| Sulfide oxidation | Midpoint of [0.35–0.58 mol C per mol sulfide](https://www.nature.com/articles/s41467-018-04041-x) | 0.247 |
| Photoferrotrophy | [4 mol Fe(II) per mol C](https://pmc.ncbi.nlm.nih.gov/articles/PMC4562300/) | 0.459 |
| Direct iron oxidation | [0.70 g carbohydrate equivalent per mol Fe(II)](https://pmc.ncbi.nlm.nih.gov/articles/PMC124031/), using 30 g per mol C | 4.43 |

Vary the two oxidation yields independently over their reported ranges
(0.21–3.5 g per mol for iron). Doubling the iron cost of phototrophy is a
sensitivity test. The 4:1 value is a stoichiometric reference. The other
two analogues involve oxidants that may be scarce in early oceans. In
particular the model does not independently establish an electron acceptor
for sulfide oxidation. These are estimates of replacement production
under the recorded awards. They omit an independent maintenance cost
and cannot establish absolute growth rates in Archean seawater.

Use the archived pmol/µL per dissolved stock unit to convert the demand
back to game units. For solid deposits no such measurement exists. Test
0.01, 1 and 100 times the dissolved conversion per solid stock unit.
The deposit still runs down. Further controls slow or stop only Fe(II)
or only dissolved phosphate exchange, or disable geological mineral
inputs while retaining weathering P. Sulfide transport stays unchanged.

The `IronBudget` controls cap new dissolved iron at the equal-volume
equivalent of 45 Tmol/year. [Thompson et al.](https://pmc.ncbi.nlm.nih.gov/articles/PMC6881150/)
estimate this upper external flux at 2.5 Ga. Split the daily allowance in
proportion to local deficits, never exceeding normal replenishment. Compare
it alone, paired with slower dissolved iron or phosphate exchange, and
paired with the low P input below. Initial inventories remain available.
These controls omit microbial iron reduction. Applying an ocean-wide rate
to equal-sized game patches is a stress test of the assumed volumes.

#### External phosphorus and burial

The reference retains the original weathering and burial assumptions
for a paired comparison of mineral prices. For an independent comparison,
cross four annual dissolved inorganic phosphorus inputs with three burial
fractions. [Hao et al., Table 2](https://ntrs.nasa.gov/api/citations/20230002391/downloads/Hao_Manuscript_2020.pdf#page=34)
give 0.015–0.30 Tmol per year for late Archean riverine dissolved inorganic
P. A much earlier planet may have had little exposed land. Use zero and
0.0015 Tmol per year as low-input sensitivity cases. The latter is one
tenth of the late lower estimate. The inputs exclude recycled P.
Divide each flux by a [modern ocean volume](https://www.whoi.edu/press-room/news-release/whoi-study-calculates-volume-and-depth-of-the-worlds-oceans/)
of 1.332 × 10²¹ litres and convert mol/L to pmol/µL. Supply enters through
the existing nearshore patches. The 0.2%, 1% and 12% treatments refer
to the fraction of deposited P permanently buried. The outer values
come from [modern anoxic Baltic sediments](https://bg.copernicus.org/articles/10/3901/2013/).
These analogues bracket uncertainty. Early ferruginous sediment chemistry,
sorption, land exposure and actual ocean volume remain unconstrained.

#### Files

- `history.csv` records the independent 365-day reference windows for all
  censuses after generation zero. Pending-only patches count toward the
  raw census but have no assessed cell-days.
- `demand.csv` records full award claims for each mineral route by patch.
  `cellDays` is unweighted, `massDays` is in reference-cell equivalents,
  `pmol` is the estimated donor demand per µL, and `legacyDraw` and
  `stockUnits` compare the two withdrawal rules in stock units.
- `worlds.csv` records the 32 final scenarios for each world. Densities
  are cells/µL. The `home` fields refer to the starting patch. The remaining
  densities average equal patch samples. `year10` is the final day,
  `yearMean` averages the final year and `supported` applies the recurring
  supply estimate above. Stocks use pmol/µL. Flows use pmol/µL in year ten.
  A positive net import indicates a gain through the water network.
- `summary.csv` reports medians among worlds alive in the archived final
  census. P deficits count worlds where annual burial exceeds weathering
  by more than 10⁻¹² pmol/µL. A shortfall does not imply immediate extinction.

### In-game renewal measurements

Ordinary Auto-Evo now evaluates the local equilibrium with organic recycling,
reactive iron and diluted plumes. See [local renewal](auto_evo.md#local-renewal-and-sustainable-density)
for the effect on the next competition. The standalone comparisons below
still operate on archived histories and cannot change a world.

- `Support.Density` is renewable support for the whole patch in cells/µL,
  conditional on the accepted diets before migration. In `minerals.csv`,
  `supportedCellsPerMicrolitre` is blank for unassessed patches. Zero means
  the community has no sustainable yield from its current resources.
- `Settling` records `ExtraPasses`, `RefinedPatches`, `Converged`,
  `MaximumChange`, `RenewalFailed` and `RefinementMilliseconds` for the
  optional competition passes. Maximum change is the last provisional
  assessment before committing the final diet. Convergence means the
  early stop fired. A skipped calculation also has zero extra passes.
- `HabitatMs` times the local calculation. `HabitatIterations` is zero before
  assessment and negative if the solver retained the previous result.
- `ReactiveFerric` and `Accounting.IronBalances` track live reactive Fe(III)
  in pmol/µL. The report checks local closure and matching transfers, and
  exports `reactiveFerric`, `reducedIron`, `ferricBurial` and `ferricSettling`.
  The light-driven precipitate used for haze is a subset of new oxidation.

### Local habitat equilibrium

Run the volume-free diagnostic on the same archived combined panels with
Python 3.10 or newer. Use a new directory for the results.

```sh
python -B tools/evolution_local.py reports/lab/e9n/combined --output reports/lab/e9p/local --jobs 8
```

Each patch represents local water. There is no water volume, map total,
global mineral allowance or density target. The tool reads the same
reference phosphorus stocks, archived residents and awards as the mineral
calibration above. It uses the same biomass-specific mineral prices.
The data remain outside gameplay, Auto-Evo and saves.

#### Source concentrations and daily exchange

Each solute balance has local input, exchange with adjacent water,
first-order removal and net biological demand. A local source supplies
its endmember concentration times its renewal fraction per day. Renewal
also removes that fraction of the local concentration of the supplied
solute. Concentrations below are µmol/L, numerically equal to pmol/µL.
The source concentrations are independent of the saved starting stocks.

| Source | Daily fraction | Fe(II) | Sulfide | Phosphate |
|---|---:|---:|---:|---:|
| Vent discharge | 0.01 | 400 | 21 | — |
| Seafloor seepage | 0.00001 | 100 | — | 0.10 |
| Cave seepage | 0.000005 | 100 | — | 0.10 |
| Estuary runoff | 0.001 | 0.2 | — | 0.2 |
| Tidepool runoff | 0.00025 | 0.2 | — | 0.2 |
| Coastal runoff | 0.00005 | 0.2 | — | 0.2 |
| Ice shelf and pelagic layers | 0 | — | — | — |

All source habitats flush sulfide with their incoming water. Vents have
no P source or corresponding P flush. Ambient oxygen above 0.01 suppresses
Fe(II) input. Daily removal also includes a background fraction of 0.00001
plus 0.01 times ambient oxygen for iron, 0.03 for sulfide and 0.000001
for sorbed P. These coefficients are sensitivity assumptions.

The Fe-rich sources use the existing [early-ocean scale](auto_evo.md#dissolved-iron-and-sulfide).
The sulfide concentration draws on [modern diffuse vent water](https://academic.oup.com/femsec/article/74/1/55/2680502).
[River particle buffering](https://aslopubs.onlinelibrary.wiley.com/doi/10.4319/lo.1988.33.4part2.0649)
motivates the order of magnitude of dissolved P at continental inlets.
[Benthic Fe release](https://www.sciencedirect.com/science/article/pii/S0304420312000424)
supports treating sediment as a separate source. The local exchange
rates and runoff iron concentration are illustrative. No conversion of
an area-integrated flux to a water volume is assumed.

Exchange adds a fraction of the signed neighbour-minus-local concentration
difference, normalized by the larger degree of the two patches. The base
daily fraction is 0.01 at vent or shoreline links and 0.001 elsewhere.
For links touching open water, use 0.001 horizontally and 0.0001 vertically.
Recorded upwelling multiplies vertical exchange by 0.35/0.08. Ice shelf
counts as open water. The receiving patch feels the full gradient except
when water comes from a different, localized habitat. Vent contributions
use 0.001 of the gradient, cave, tidepool and estuary contributions use 0.1,
and seafloor or coastal contributions to open water use 0.1. These factors
apply in the receiving direction. Equal concentrations produce no transfer.
The signed exchanges need only close locally. Summing concentrations over
the map would have no physical interpretation.

[Hydrothermal plume measurements and modelling](https://agupubs.onlinelibrary.wiley.com/doi/full/10.1002/2017GL074609)
motivate substantial dilution. The coefficients for game patch boundaries
are assumptions. Separate controls vary vent and seabed delivery by a
factor of ten in both directions, or remove all attenuation. Others
independently disable, quarter or quadruple each source family, vary
ocean or vertical exchange fivefold, or vary burial between 0.2% and 12%.

#### Solving and verifying equilibrium

For each post-selection census, solve the stationary local balances with
the recorded community held fixed. At equilibrium finite deposits and
glucose cannot provide continuing energy. A daily mineral withdrawal is
bounded by both the award's demand and 18% of the dissolved inventory.
At a given realized fraction of the awards, each dissolved donor therefore
has a piecewise linear steady balance. Organic food must be supplied by
ongoing deaths and exudation, with the usual prey, processing and capture
limits. Old detritus processing equals mortality P. Of this, 90% returns
locally and 10% settles on the regional bed or locally when there is no
bed. Settling uses the same directional dilution and defaults to 1% burial.
The remaining sediment returns at 1% per day.

Eliminate unassessed water nodes from the linear transport equations
and retain their effects on neighbouring gradients. For each assessed
community, solve the phosphate uptake and supply constraints together
with the energy balance. Iterate to consistency and recover all water
concentrations. Check every local balance and advance the original daily
community model at the solution. A failed check or convergence stops
the calculation. The final local scenario also starts 20% above and below
each stationary population, holding the stationary resource pools fixed,
and measures recovery after one year.

The independent ten-year daily replay instead starts with archived
inventories and empty labile sediment. It retains finite food and mineral
use. Each day uses the opening concentrations for exchange. Ten model
years do not represent evolutionary time. A calculated equilibrium
describes replacement of the recorded community and cannot predict
subsequent adaptation, dispersal or invasion.

- `patches.csv` records the reference for intervals 1–10 and the controls
  for interval 10. Density is cells/µL and biomass is reference-cell
  equivalents per µL. `year1`, `year9` and `year10` are endpoints from
  archived stocks. `recoveryLow` and `recoveryHigh` are the separate
  one-year perturbation endpoints. Concentrations use pmol/µL and solute
  flows use pmol/µL/day. At stationarity supply plus signed exchange
  equals loss plus demand. Phosphate demand is net of recycling and
  sediment return. `pUptake` is gross replacement. A negative net P demand
  indicates a local return of P from settling elsewhere.
- `biomes.csv` reports patch medians and sample counts. Concentrations
  include empty water. Density and biomass use assessed patches only.
  Empty and pending-only patches have blank population estimates. More
  than one patch in a world may contribute to the same habitat.

### Marine snow and biological iron recycling

Use the same combined archive and a new directory for this offline diagnostic.

```sh
python -B tools/evolution_recycling.py reports/lab/e9n/combined --output reports/lab/e9q/budgets --jobs 8
```

The tool validates the archived organic releases, stocks and transfers
over all ten intervals. It solves local equilibria at the final census
with the same residents, awards, mineral prices, dilution and structural
phosphorus budget as the local habitat calculation. The original censuses,
Auto-Evo, gameplay and saves remain unchanged. No water volumes, planetary
inventories or fitted density targets enter the calculation.

#### Organic transport

The existing daily community model supplies mortality, grazing residue,
producer exudates, organic harvest and Fe(II) demand. The same reservoir
routine that audits archived organic matter advances the two edible
stocks. Only its closing stocks enter the next calculation. Consumers
can take up to half the opening DOM and hydrolyse up to 40% of opening
POM, subject to their own award limits. Of the hydrolysed material, 65%
is captured and 35% becomes public DOM. The latter is available next day.

For the daily comparison, retain the local 10% processing rate and the
reservoir's ratio of particle dissolution to loss. Of unconsumed particles,
7.5% dissolves and 2.5% is lost each day. Unconsumed DOM loses 10%.
In the settling treatment, 30% of the remaining particles leave the
source and split across adjacent deeper layers of the same region.
Empty layers pass material on subsequent days. Particles remain available
at the bed until eaten, dissolved or lost. New releases arrive last.
This isolates vertical transport with ordinary DOM diffusion disabled.
The existing structural P return and burial operate separately. Edible
carbon transfers confer no additional P.

The daily fractions are experimental. The game reservoir's selection
interval is a different time unit. [Particle remineralisation measurements](https://bg.copernicus.org/articles/10/4073/2013/)
illustrate why settling and decay should compete. A map edge has no
specified transit time. Patch transfers conserve the bookkeeping units
on each edge without estimating total ocean flux.

#### Reactive iron

Actual dissolved Fe(II) oxidation from iron metabolism and iron-dependent
light awards supplies the reactive ferric pool after transport. No initial
precipitate or iron sulfide is continuously reintroduced. Below or at
0.01 ambient oxygen, estimate how much of the existing organic respiration
could use ferric iron. Use half the 25% organic processing allowance as
a proxy for oxidizable carbon. This assumption maps an energy cost to
carbon and is uncertain. Only consumed DOM and privately captured POM
qualify. No extra energy is awarded and no second meal is withdrawn.

Use 12.4 fg C per reference biomass unit and up to four Fe(III) reduced
per C oxidized, following the idealized [carbon and iron stoichiometry](https://pmc.ncbi.nlm.nih.gov/articles/PMC6881150/).
Limit the return to 10% of opening reactive Fe(III) per day. Lose 5% of
the remainder to burial or passivation, then settle ferric particles
along the same paths as POM. Returned Fe(II) enters the local dissolved
balance once. Its original geological supply remains fixed. The archive
has no dedicated ferric reducer trait. These estimates measure potential
recycling by existing consumers.

#### Comparisons and output

- `Local` reproduces the earlier equilibrium. `Retained` enables reservoir
  dissolution and delayed release with vertical transfer and reduction off.
- `Snow` enables settling, `Iron` enables local reduction and `Combined`
  enables both. Compare each with `Retained` to isolate the effects.
- `SlowSnow` and `FastSnow` settle 10% or 60% daily. `RetainFerric` allows
  organic settling alone while keeping local reduction active.
- `LowReduction` and `HighReduction` use 10% or 100% of the organic
  processing allowance. `LowAccess` and `HighAccess` make 2% or 30% of
  reactive ferric iron accessible per day.
- `WithPlumes` additionally uses the archived organic plume paths with
  the recorded lift fraction multiplied by the local vent delivery
  factor of 0.001. `WeakPlumes` and `StrongPlumes` vary that factor tenfold
  in each direction. These controls transport both DOM and POM.

`patches.csv` records density in cells/µL, organic stocks in reference
biomass units/µL and iron, donor C and phosphate in pmol/µL. Flows are
per day. `settled` and `sunk` are incoming and outgoing ferric iron.
`donorC` is the portion actually used for reduction. `biomes.csv`
separates the number of receivers from the number with assessed diets.
Population medians exclude empty and pending patches. The median paired
`delta` need not equal the difference between medians. Every solution
must pass daily population, solute, edible stock and ferric balances.
Solver iterations are numerical steps and carry no geological duration.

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
For `Accounting.OrganicImportVersion = 1`, each award gives the gross
`OrganicWithdrawal` in biomass units. Multiply by the captured fraction and
`GlucosePerOrganicUnit` to recover glucose. The lab checks this against
the consumer's local `GlucosePerDay` times supported density, then checks
the combined withdrawals against the opening stocks. `processingLoss` and
`particleProcessing` are zero. The fixed 25% deduction belongs to earlier
histories and the legacy miche model. `particleConsumers` counts
paid local cohorts, while `decomposers` and `decomposerPopulation` count
enzyme-carrying species and cells in the final census.

The dashboard shows pooled stocks and means over all map patches.
`ReservoirMs` measures the stock update during world advancement separately
from Auto-Evo run time. The comparator ignores this timing and retains
every field of the organic ledger. See [the transport model](auto_evo.md#persistent-organic-stocks).

### Predation accounting

Continuous depletion uses `PredationVersion` 5. Compare `Hunt.Exposed` with
the area-weighted minimum of opening density and pre-hunt `FeedingDensity`.
The latter is local in `CladeFlux`. Older miche allocation has no separate
pre-hunt support calculation. For this path `Hunt.DepletionPool` gives the
demand-weighted accessible biomass used to reconstruct the catch. The
report solves the [integrated equation](experimental/systems/auto_evo.md#predation-and-selection)
by bisection independently of the game. For clade flux, check the realised
diet, deaths and residue after nutrient limits. Calibration matrices marked
`density.version` 3 also use the full available opening stock.

Clade histories from injector P1–P3 use `PredationVersion` 4. Each `Hunt` includes
the area-weighted `InjectorKills` and `Unrecovered` in victim equivalents per µL.
Multiply `Killed − Unrecovered` by `EnergyPerKill` to reconcile the awards. A kill
with no recovery has an empty award list. The matching local `CladeFlux` row uses
unweighted densities and reports the cell's `ShotsPerSecond`, `InjectorATPPerSecond`
and `SelectionRate`. `Fitness` still determines nutrient shares. The organic audit
returns unrecovered material to debris before applying the ingestion fraction to
the recovered portion.

P4 adds `Species.ArmorPoints` and a breakdown of lethal strikes in `Hunt.Injectors`.
Each entry identifies the attacker and founder flag, the area-weighted `Kills`
and the realised `Energy` specific to that attack. The food award already includes
this energy. An attacker can also hunt the same prey by other means. A null list
means no lethal injections in this catch. Histories before P4 lack this field.
`MutationProfiles` counts generated gains over the parent and their shortlisted
subset in `InjectorProposals`, `InjectorShortlisted`, `ArmorProposals` and
`ArmorShortlisted`. A proposal may fail later selection.

#### Injector motility calibration

Run the two live panels from the repository root with the Godot test prerequisites.
The ordinary test suite uses a five-second smoke trial per pairing. To collect full
logs on the integration checkout in PowerShell, run

```powershell
. .\reports\lab\master-integration\Use-ThriveMaster.ps1
$out = 'reports/lab/predation-motility'
New-Item -ItemType Directory -Path $out -Force | Out-Null
$previous = $env:THRIVE_MOTILITY_TRIALS
try {
    foreach ($panel in 'glucose', 'powered') {
        $env:THRIVE_MOTILITY_TRIALS = $panel
        dotnet run --project Scripts -- test --godot true --filter "FullyQualifiedName~PredationMotilityTests" |
            Out-File -Encoding utf8 -FilePath "$out/$panel.log"
        if ($LASTEXITCODE -ne 0) { throw "Failed $panel panel" }
    }
} finally {
    $env:THRIVE_MOTILITY_TRIALS = $previous
}
python -B tools/evolution_motility.py "$out/glucose.log" "$out/powered.log" --output "$out/results"
```

Each panel crosses four hunter designs with the same four prey designs. Only the
hunter has a default front injector and peptidoglycan to prevent engulfment.
Both cells start at 50 HP with full ATP. Use one cytoplasm, a single membrane,
default behaviour and neutral tolerances. `rest` sets activity to zero. `passive`
keeps the default 100/400 without a motor. `flagellum` adds one flagellum to
that design and `crawl` adds pili with adhesion 1 and locomotion 2 instead.
Zero activity still allows the live AI to hunt.

Use seafloor world seed 101 with currents, ground and no obstacles. After five
settling ticks, start both bodies at rest with seeded headings. Give both cells
glucose every 50 ms, withholding nitrogen and phosphorus to prevent division.
The powered control also refills both ATP stores each tick. Stop at the first
death or 60 seconds. Match AI seeds and starting geometry across treatments.

* Seeds 101–112 place the prey six units away at twelve bearings. Use these to
  study pursuit and repeat strikes separately from the search for prey.
* Seeds 113–148 sample one jittered point per square of a 6 × 6 grid across a
  95 × 95 water sample centred on the hunter, excluding separations below three.
  Set the opening density to one opponent per sample (504.28 cells/µL). Neither
  cell wraps or respawns. `OutsideFraction` measures time more than half a sample
  apart along either axis. `KillsPerDayInside` excludes that time as a sensitivity
  check. Neither denominator represents a continuously replenished population.

Compare the wider starts with `InjectorHunt.Plan` before competition, prey
exposure limits and feeding. The glucose forecast uses glycolytic production
less neutral stationary demand and the Auto-Evo movement budget. The powered
forecast supplies 1 ATP/s of surplus, enough for normal reassembly. The script
checks its contact and retention calculations against the actual shot, kill and
reassembly rates for this weapon, morphology and behaviour. From `InjectorVersion`
2 onward, `PlanRetention` includes both uninterrupted contact and a return to
the same injured prey. The measured hold and return columns remain separate.

`trials.csv` records each encounter. Pursuit means an armed injector. Reach uses
the sum of radii plus the stroke, including every actual strike. A bout is an
uninterrupted period in reach containing a strike. Cooldown resets count shots.
All targets are penetrable. A lethal wound credited to the hunter counts as a
kill. Measure the first hold from the first shot to exit or observation end.
Score retention at 2.5 seconds only when observable. Reacquisition means leaving
reach before a second hit. Travel includes drift. Low ATP means below 10% of
capacity. ATP spending comes from movement and injector flow accounts. The
last shot can end the trial before its reassembly is paid.

`summary.csv` separates pairs, start sets and energy treatments. `hunters.csv`
pools the four prey per hunter, weighting forecasts by observed time at risk.
Daily rates divide counts by elapsed hunter-days, including unsuccessful searches.
Survival uses whole trials. `pairs.csv` gives powered minus glucose differences
per matched start. `versus_passive.csv` counts wins and losses in kills when
changing one participant from passive. See the
[live comparison](experimental/experiments/established_findings.md#injector-motility-calibration).

#### Movement and target returns

Use the same PowerShell block with `$out = 'reports/lab/predation-motility/pursuit'`
and `foreach ($panel in 'glucose', 'still')`. Replace the Python command with

```powershell
python -B tools/evolution_motility.py "$out/glucose.log" "$out/still.log" --still --output "$out/results"
```

Both panels use glucose. In `still` set `CurrentAffected.EffectStrength` to −1
on both cells after body creation, then verify that the setting lasted. Match
starting positions, headings, world and AI seeds. All other movement, collision
and attachment behaviour remains live. Keep close and wider starts separate.

* `lanes.csv` records six seconds of straight travel from rest for the three
  active hunter designs. Use player input without AI, sprint or current impulses.
  Start the crawler attached after setup. Refill ATP every tick. Compare the
  first second and the average of seconds five and six with the swimming score
  and the terrain-adjusted Auto-Evo score. Read the lane records from the still log.
* `scores.csv` shows how the fully funded schedule combines movement, alignment,
  closing, weapon availability and retention. Check all original forecasts against
  the game before evaluating alternatives. Change only the hunter's crawl conversion
  offline. `crawl_unscaled` uses one score unit per world unit/s. `crawl_passive`
  and `crawl_flagellum` use each swimmer's score divided by its measured late speed.
* `traces.csv` adds the path, projection toward the prey's starting position on
  each tick, and actual drop in separation. Accumulate these only while armed
  outside reach before the first hit. Divide each total by pooled time in that
  state. A negative closing speed means separation increased.
* Before the first hit, test the fitted port's stroke against the target body
  at the pre-update poses. Repeat the ray query with only the hunter's orientation
  turned to aim at the prey. Ignore pilus sub-shapes. `FacingMisses` counts
  trials with no actual hit but at least one intersection after rotating the
  armed weapon. This diagnostic ignores turning time. A pilus pull can also
  move a body between sampling and combat.
* `pursuits.csv` pools the traces by pair and hunter. Between the first and
  second hits, record the longest uninterrupted separation, the maximum distance
  beyond reach, any sampled loss of focus or disarming while apart, and prey HP
  entering the second hit. `SingleFinalHit` counts kills with just one strike in
  the last bout. Even an unprotected target needs two hits from full health.
  `currents.csv` counts paired gains and losses in reaching, hitting and killing
  when removing current impulses. See the
  [movement results](experimental/experiments/established_findings.md#movement-and-target-returns).

#### Speed conversion across body shapes

From the repository root, with the Godot test prerequisites, run

```powershell
. .\reports\lab\master-integration\Use-ThriveMaster.ps1
$out = 'reports/lab/predation-motility/conversion'
New-Item -ItemType Directory -Path $out -Force | Out-Null
$previous = $env:THRIVE_MOTILITY_TRIALS
try {
    $env:THRIVE_MOTILITY_TRIALS = 'conversion'
    $filter = 'FullyQualifiedName~MotilityConversionTests|FullyQualifiedName~MotilityEcologyTests'
    dotnet run --project Scripts -- test --godot true --filter $filter |
        Out-File -Encoding utf8 -FilePath "$out/comparison.log"
    if ($LASTEXITCODE -ne 0) { throw 'Failed speed comparison' }
} finally {
    $env:THRIVE_MOTILITY_TRIALS = $previous
}
python -B tools/evolution_speed.py "$out/comparison.log" --output "$out/results"
```

The [live panel](../test/microbe_stage.tests/MotilityConversionTests.cs) uses the
straight runs above. Start with a cytoplasm, a wall and a front injector. Test
all bacterial forms at their presets, half and quadruple volume spheres, ±60
elongation and a filament without undulation. Cross these with no added motor,
all seven flagellar arrangements, a tilted tuft, a dense array, a single
flagellum with locomotive pili and attached crawling at levels 1, 2 and 5.
These synthetic combinations probe the response of the game physics. No
mutation, construction or long-term viability filter was applied.

* In `travel.csv`, `Forward` in the log measures signed distance along the
  commanded local axis with the body facing forward. `Late` is the mean of
  seconds five and six. Run the best thrust direction at ordinary capacity
  and with 100 extra ATP capacity on the live entity. Refill both each tick.
  `Unpaid` measures ATP demand left unsatisfied by movement, excluding unused
  input. Repeat non-forward drives with forward input at ordinary capacity.
* Divide three estimates by `Late` on the primary swimming axis. `RawScale`
  uses the Auto-Evo estimate. `ShapeScale` uses the species' `BaseSpeed`.
  `ProjectedScale` uses full design thrust times the directional response
  along the input divided by the mass of the live collision shape. Keep the
  attached lanes separate. The trial blends the swimming estimate with crawl
  speed using the original propulsion shares. Exclude zero-share crawlers
  when comparing the order of the two locomotion modes.

The [ecology panel](../test/auto_evo.tests/MotilityEcologyTests.cs) builds
two-species communities in seed 101 seafloor, vent and epipelagic patches.
Set glucose amount and density to 1, oxygen to 0.2, daily habitat supplies
to 1 each and initial densities to 100 cells/µL each. Match tolerances to
the patch. Run a fresh cache per treatment. Keep the historical conversion of
6 in `Control`. Substitute 0.016910714 in `Trial` and 0.013 and 0.034 in
`Lower` and `Upper`. The last two bracket the raw swimming results with
ample ATP. They test sensitivity to the choice of conversion. All other
speed constants, ATP costs, behaviour and handling parameters stay fixed.

* `forage.csv` pairs each motor with a single-flagellum competitor of the
  same diet at four times reference volume. Use generalist glycolysis alone,
  with rusticyanin or with chemosynthesising proteins, plus a depletion
  strategy with glycolysis alone. Compare pressures, movement, uptake, food
  support after nutrient limits, carrying capacity and selection rate.
* `hunt.csv` crosses six hunter and prey motors. Both sides have rusticyanin
  to cover maintenance. Use reference volume prey and injectors, four times
  reference volume for other hunters. Walls prevent swallowing by injector
  and toxin-only hunters. Compare engulfment alone, with cytotoxin or with
  macrolide, and repeat engulfment against prey at fear 50 with and without
  cytotoxin. `Attack` is the ordinary pair score. Injector kills follow a
  separate schedule. `Killed` is the victim density removed in one allocation.
* `changes.csv` gives relative changes for grounded comparisons involving
  at least one active crawler and a positive baseline for that metric.
  Report open water and non-crawling pairs separately as controls. See
  [results and limitations](experimental/experiments/established_findings.md#speed-conversion-and-ecological-effects).

#### Engulfment encounters and handling

Run the [engulfment fixture](../test/microbe_stage.tests/EngulfmentMotilityTests.cs)
from the repository root with the same Godot prerequisites. A regular test
run exercises one five-second start per pair. For the full comparison use

```powershell
. .\reports\lab\master-integration\Use-ThriveMaster.ps1
$out = 'reports/lab/predation-motility/engulfment'
New-Item -ItemType Directory -Path $out -Force | Out-Null
$previous = $env:THRIVE_MOTILITY_TRIALS
$replay = $env:THRIVE_ENGULF_REPLAY
try {
    $env:THRIVE_ENGULF_REPLAY = $null
    foreach ($panel in 'engulf', 'engulf-powered') {
        $env:THRIVE_MOTILITY_TRIALS = $panel
        dotnet run --project Scripts -- test --godot true --filter 'FullyQualifiedName~EngulfmentMotilityTests' |
            Out-File -Encoding utf8 -FilePath "$out/$panel.log"
        if ($LASTEXITCODE -ne 0) { throw "Failed $panel panel" }
    }
} finally {
    $env:THRIVE_MOTILITY_TRIALS = $previous
    $env:THRIVE_ENGULF_REPLAY = $replay
}
python -B tools/evolution_engulfment.py "$out/engulf.log" "$out/engulf-powered.log" --output "$out/results"
```

Use the seed 101 seafloor and the previous ecology panel's engulfment
designs. Both have cytoplasm, rusticyanin, a single membrane and default
behaviour. The hunter has four times reference volume, the target one.
Both lack a wall, toxins and injectors. Cross passive motion, level-two
crawling with level-one adhesion, one flagellum and a tuft on each side.
Both participants start unattached with full ATP. Refill glucose at each
step, plus ATP to ordinary capacity in the powered treatment. Stop
refilling the target at capture. Leave currents, AI, sprint, strain,
attachment, contact and digestion active. No terrain obstacles are spawned.

Match positions, headings and AI seeds across pairs and treatments.
Observe first capture for 60 seconds in steps of 0.05 s.

| Start | Seeds | Design |
| --- | --- | --- |
| Near | 101–112 | Twelve bearings at distance 4, inside the AI's engulf-mode threshold |
| Chase | 113–124 | Twelve bearings at distance 10, requiring approach |
| Grid | 125–160 | One jittered start per square of a 6 × 6 grid spanning 95 × 95, minimum separation 4 |

`trials.csv` records first focus, first engulf mode, first body collision
excluding pilus contacts on either cell, and the prey's phagocytosis phases.
Zero denotes an unobserved event. A capture starts with ingestion by this
hunter. Follow the prey until complete digestion, ejection or 120 seconds
after capture. `Partial` is the first observation of the partial digestion
threshold. Keep completion by day end separate from eventual completion.
The original glucose log stopped at day end. To extend such a log, set
`THRIVE_ENGULF_REPLAY` to the comma-separated captured keys in the form
`Monotrichous/passive/101` and run that panel again to a separate log.
Supply it to the script with `--follow`. It verifies the original observations
before replacing those rows. Full runs above already include follow-up.

`encounters.csv` separates start sets. Speeds are pooled path lengths per
second before capture, including drift, stops and escape. Low ATP is sampled
after the refill and before motion. `OutsideFraction` measures time more than
half the grid width apart along either axis. No prey wraps or respawns.
`paired.csv` counts starts that gained or lost a capture when ATP was refilled.
`motors.csv` changes one participant's motor at fixed opponent and seed.
A gain means an extra capture even when the prey changed.

`forecasts.csv` uses one cell of each species per sample, or 504.28 cells/µL
each, and the same provisioned patch budget as the speed panel. The script
checks each pair's handling limit, exposed prey and allocated deaths against
the one-target equations. Report losses per opening prey and per supported
prey separately. `Control` uses the old crawl scale of 6. `Conversion` uses
the gameplay predation scale on both sides. Both use the capture model of
the current checkout. Compare ordering and sensitivity across designs. A one-target encounter
has no population exposure ceiling or competing claimants. See the
[results](experimental/experiments/established_findings.md#engulfment-encounters-and-handling).

#### Currents and engulfment

Reuse the glucose log from [paired engulfment](#engulfment-encounters-and-handling).
For the still-water control repeat those starts with the same setup, AI and
glucose supply. Suppress current impulses on both bodies after physics
initialisation, when the fixture also resets their positions and velocities.
Check that the suppression holds through pursuit. The cells can leave the
initial area. There is no boundary teleport or replacement.

```powershell
. .\reports\lab\master-integration\Use-ThriveMaster.ps1
$out = 'reports/lab/predation-motility/currents'
$original = 'reports/lab/predation-motility/engulfment/engulf.log'
New-Item -ItemType Directory -Path $out -Force | Out-Null
$previous = $env:THRIVE_MOTILITY_TRIALS
$replay = $env:THRIVE_ENGULF_REPLAY
try {
    $env:THRIVE_ENGULF_REPLAY = $null
    $env:THRIVE_MOTILITY_TRIALS = 'engulf-still'
    dotnet run --project Scripts -- test --godot true --filter 'FullyQualifiedName~EngulfmentMotilityTests' |
        Out-File -Encoding utf8 -FilePath "$out/engulf-still.log"
    if ($LASTEXITCODE -ne 0) { throw 'Failed still-water comparison' }
} finally {
    $env:THRIVE_MOTILITY_TRIALS = $previous
    $env:THRIVE_ENGULF_REPLAY = $replay
}
python -B tools/evolution_engulfment.py $original "$out/engulf-still.log" --currents --output "$out/results"
```

Compare the first day only. Omit partial digestion timing because the
original day-only log did not record it. In `currents.csv` and `paired.csv`,
a gain means enabling currents added a capture at the same seed and
motor pair. A loss means it prevented one. The prey rows count captures
of that prey. Path speed includes drift, stops and turns until capture
or timeout. See the [results](experimental/experiments/established_findings.md#currents-and-engulfment).

#### Replenished prey

Run the [sustained engulfment fixture](../test/microbe_stage.tests/ReplenishedPreyTests.cs)
with the same prerequisites. Without the environment setting it runs only
three seconds with two hunters and the first seed per case.

```powershell
. .\reports\lab\master-integration\Use-ThriveMaster.ps1
$out = 'reports/lab/predation-motility/replenished'
New-Item -ItemType Directory -Path $out -Force | Out-Null
$previous = $env:THRIVE_MOTILITY_TRIALS
try {
    $env:THRIVE_MOTILITY_TRIALS = 'replenish'
    dotnet run --project Scripts -- test --godot true --filter 'FullyQualifiedName~ReplenishedPreyTests' |
        Out-File -Encoding utf8 -FilePath "$out/replenish.log"
    if ($LASTEXITCODE -ne 0) { throw 'Failed sustained engulfment panel' }
} finally {
    $env:THRIVE_MOTILITY_TRIALS = $previous
}
python -B tools/evolution_replenished.py "$out/replenish.log" --output "$out/results"
```

Hold area at four seafloor samples, 190 × 190 world units. Cross 1, 2 and
4 hunters with 1, 4 and 12 free prey. Each cell represents 126.07 cells/µL.
Reuse the seed 101 patch and glucose-fed designs above. Take the single
flagellum hunting passive prey at 4× prey volume as the reference. Change
one motor at a time to test a passive or crawling hunter and a crawling or
single-flagellum prey. Also test the reference at 1.6× prey volume. Start
each combination with seeds 201–204 for AI, position and heading. The
initial prey and replacement streams use offsets of 10,000 and 20,000.

After five setup steps, run both sides' AI at 0.05 seconds per step.
Start with full ATP, refill glucose and suppress cell division. Free
cells cross to the opposite edge, releasing any planted pilus. Local
sensing and collisions do not span the seam. Disable currents because
opposing flows at the two edges can keep a drifting cell crossing back
and forth. At the start of ingestion, replace the prey at a random point
at least six units from other free cells and hunters. Leave the original
meal in its hunter. Check the free census and reconcile meals each day.

`days.csv` includes the 60-second warm-up. Use days 1–3 together per seed
in `arenas.csv`. The hunter keeps its meals, position, energy and AI state
across days. `Live` counts new captures per hunter-day and `Digested` counts
completions in that window, including meals from warm-up. `Recent` flags
captures within one second of either cell wrapping or a prey respawning.
`StartingFraction` measures free prey time waiting for an active physics
body. Classify hunter time first by insufficient space for one more prey
(`Blocked`), then by a current AI focus on a free prey (`Focus`). The rest
(`Search`) includes other activities. `Concurrent` counts time holding at
least two meals. `Low` counts time below 10% ATP.

`comparison.csv` pools the four seeds and gives their range. `contrasts.csv`
subtracts the lower density rate from the higher one at each seed. Compare
one hunter with two or four and adjacent prey counts at fixed hunter count.
For each combination run one standard clade allocation with each habitat supply
set to one. Divide prey deaths by opening hunter density (`AutoEvo`).
The [analysis](../tools/evolution_replenished.py) checks the one-prey
equations against this allocation and the handling limit at opening
density. `FullSupport` substitutes all opening prey for the supported
population, retaining the depletion rule of the recorded version. The
original comparison exposed one quarter of supported prey.
`HandlingOnly` divides the opening handling limit by biomass per prey,
before competition. Neither diagnostic simulates live replacement.
See the [results](experimental/experiments/established_findings.md#replenished-prey).

#### Prey depletion

Use the [replenished prey](#replenished-prey) fixture and prerequisites.
Keep the six pairs, predator and prey counts, area, glucose refills,
still water and boundary rules. Start each trial with empty guts and
all original prey present. Run one 60-second day without a warm-up day.
Each of seeds 201–208 starts three fresh simulations.

```powershell
. .\reports\lab\master-integration\Use-ThriveMaster.ps1
$out = 'reports/lab/predation-motility/depletion'
New-Item -ItemType Directory -Path $out -Force | Out-Null
$previous = $env:THRIVE_MOTILITY_TRIALS
try {
    $env:THRIVE_MOTILITY_TRIALS = 'depletion'
    dotnet run --project Scripts -- test --godot true --filter 'FullyQualifiedName~ReplenishedPreyTests' |
        Out-File -Encoding utf8 -FilePath "$out/depletion.log"
    if ($LASTEXITCODE -ne 0) { throw 'Failed prey depletion panel' }
} finally {
    $env:THRIVE_MOTILITY_TRIALS = $previous
}
python -B tools/evolution_depletion.py "$out/depletion.log" --output "$out/results"
```

Remove prey from the free census when ingestion starts. Keep each meal
in the hunter until digestion completes or observation ends. Apply the
same replacement rule to every capture, including a captured replacement.

* **Immediate** adds another free prey at the end of that step.
* **Delayed** adds it after 300 further updates (15 seconds, one quarter
  of a day). Each capture has its own timer. Ignore returns after day end.
* **NoReplacement** lets the population run down. Continue measuring
  when the last free prey disappears.

The [analysis](../tools/evolution_depletion.py) checks matched starting
poses and first captures. The delayed and unreplaced histories must
agree through the step of the first return. Reconstruct the free census
from event times and check it against the observed time at each density.

* `comparison.csv` reports captures per opening hunter for the three
  schedules and allocated deaths per opening hunter for the same initial
  Auto-Evo community. Keep this forecast fixed across schedules. The
  `OriginalLoss` columns count only original victims divided by starting
  prey. `AutoEvoLoss` divides deaths by opening prey density. Compare
  directly with the unreplaced population. Paired gains subtract the
  no-replacement rate within each seed. `Higher` and `Lower` count seeds.
* `schedules.csv` pools eight runs per schedule. `EmptyFraction` measures
  time without free prey. `PerRoomDay` divides captures by hunter-days
  with room for another meal and at least one free prey in the arena.
  This conditions on opportunity, which depends on earlier captures.
* `arenas.csv` gives each seed separately. `FocusInMode` and `FocusInContact`
  count hunter-seconds in engulf mode and in body contact with the target,
  respectively, while focused on a free prey with room to eat. Sample
  before each update and exclude pilus touches. These durations can overlap.
* `availability.csv` groups arena-seconds, hunter-seconds with room and
  captures by the number free before the step. `events.csv` lists capture
  ticks (20 per second) and zero-based hunter and original prey indices.
  A prey index of −1 identifies a replacement. `Recent` uses the same
  one-second boundary and spawn check as the sustained experiment.

See the [findings](experimental/experiments/established_findings.md#prey-depletion).

#### Rescoring predation

Use the saved logs from before the [capture change](experimental/experiments/established_findings.md#predation-after-motility-calibration).
Keep the original log directories intact. The comparison reads
`engulfment/engulf.log`, `currents/engulf-still.log`, `replenished/replenish.log`
and `depletion/depletion.log` under the baseline. For the
[depletion change](experimental/experiments/established_findings.md#continuous-prey-depletion),
pass the first motility update in `--previous`. Omit this argument to compare
with the original movement and capture scores in `conversion/comparison.log`.
The forecast panel runs the same Auto-Evo communities without repeating
the live encounters. It uses the gameplay defaults in `Trial` for the
ecology grid and `Conversion` for the pair grid.

```powershell
. .\reports\lab\master-integration\Use-ThriveMaster.ps1
$base = 'reports/lab/predation-motility'
$out = "$base/continuous-depletion"
New-Item -ItemType Directory -Path $out -Force | Out-Null
$previous = $env:THRIVE_MOTILITY_TRIALS
try {
    $env:THRIVE_MOTILITY_TRIALS = 'predation-update'
    $filter = 'FullyQualifiedName~MotilityEcologyTests|FullyQualifiedName~EngulfmentMotilityTests|' +
        'FullyQualifiedName~ReplenishedPreyTests'
    dotnet run --project Scripts -- test --godot true --filter $filter *> "$out/update.log"
    if ($LASTEXITCODE -ne 0) { throw "Predation forecasts failed" }
} finally {
    $env:THRIVE_MOTILITY_TRIALS = $previous
}
python -B tools/evolution_predation_update.py $base "$out/update.log" `
    --previous "$base/predation-update/update.log" --output "$out/results"
```

* `attacks.csv` compares gameplay scores and deaths. With `--previous`,
  both movement scores, attacks, net ATP and baseline fitness must match.
  The later injector update permits net ATP and fitness to change for
  injector carriers as the number of shots changes. Every food output
  must match its control.
* `encounters.csv` compares live captures by start and current treatment
  with old and new handling fractions and losses per opening prey.
* `densities.csv` retains the old `AutoEvo` and replacement schedule columns.
  `Updated` gives revised deaths per hunter at the same supported prey density.
  `UpdatedFullSupport` removes the support restriction for comparison only.
  Compare with `NoReplacement` for first-day mortality. `Sustained` gives the
  earlier per-hunter daily mean after warm-up with immediate replenishment.

#### Rescoring injector encounters

This section describes the archived version 2 injector run. For the current
schedule use the [current-dependent replay](#replaying-the-first-pass-and-current-dependent-pursuit)
below. Keep the earlier forecast logs for comparisons.

Use the [movement and return logs](#movement-and-target-returns) in
`pursuit/glucose.log` and `pursuit/still.log`, plus `powered.log` from the
[injector calibration](#injector-motility-calibration). The archived
`continuous-depletion/update.log` used here includes both `PredationMotilityTests`
and `MotilityEcologyTests` with the calibrated movement scores, before changing
the injector schedule. Keep that log as the baseline.

```powershell
. .\reports\lab\master-integration\Use-ThriveMaster.ps1
$base = 'reports/lab/predation-motility'
$out = "$base/injector-update"
New-Item -ItemType Directory -Path $out -Force | Out-Null
$previous = $env:THRIVE_MOTILITY_TRIALS
try {
    $env:THRIVE_MOTILITY_TRIALS = 'injector-update'
    $filter = 'FullyQualifiedName~PredationMotilityTests|FullyQualifiedName~MotilityEcologyTests'
    dotnet run --project Scripts -- test --godot true --filter $filter *> "$out/update.log"
    if ($LASTEXITCODE -ne 0) { throw "Injector forecasts failed" }
} finally {
    $env:THRIVE_MOTILITY_TRIALS = $previous
}
python -B tools/evolution_predation_update.py $base "$out/update.log" --injectors `
    --previous "$base/continuous-depletion/update.log" --output "$out/results"
```

`injectors.csv` pairs each opening schedule with the same 36 wider starts
per design. Divide observed deaths by elapsed hunter-days. Compare each
of the 16 pairs at equal weight within an energy and current treatment.
`Held` and `Returned` give the two mutually exclusive contributions to
`FollowUp` after a strike. A stalled schedule has no first hit.
The analysis reconstructs both schedules and checks the reassembly bill,
movement costs and surplus. The still-water treatment uses the same glucose
forecast because the schedule has no local current input.

`attacks.csv` compares actual deaths in two-species communities after
pre-hunt support and depletion. The analysis checks all ordinary attack
and foraging outputs against the earlier run. See the
[replay results](experimental/experiments/established_findings.md#injector-pursuit-and-reacquisition).

#### Replaying movement budgets

This is the historical version 3 procedure. Retain its saved forecast log
as the control for the [version 4 replay](#replaying-opening-encounters-and-wounds).
The current build emits version 5 for every injector panel.

Use the same three live logs as the [injector replay](#rescoring-injector-encounters).
Compare version 3 with the archived `injector-update/update.log` and use
`continuous-depletion/update.log` for the funded engulfment controls.
The following command rescores the encounters without rerunning the live arenas.

```powershell
. .\reports\lab\master-integration\Use-ThriveMaster.ps1
$base = 'reports/lab/predation-motility'
$out = "$base/atp-update"
New-Item -ItemType Directory -Path $out -Force | Out-Null
$previous = $env:THRIVE_MOTILITY_TRIALS
try {
    $env:THRIVE_MOTILITY_TRIALS = 'atp-update'
    $filter = 'FullyQualifiedName~PredationMotilityTests|FullyQualifiedName~MotilityEcologyTests|' +
        'FullyQualifiedName~EngulfmentMotilityTests|FullyQualifiedName~ReplenishedPreyTests'
    dotnet run --project Scripts -- test --godot true --filter $filter *> "$out/update.log"
    if ($LASTEXITCODE -ne 0) { throw "Movement forecasts failed" }
} finally {
    $env:THRIVE_MOTILITY_TRIALS = $previous
}
python -B tools/evolution_predation_update.py $base "$out/update.log" --movement `
    --previous "$base/injector-update/update.log" --output "$out/results"
```

`injectors.csv` reports live, requested and paid movement for each side
in ATP per 60 seconds. Reconstruct the firing interval from ATP after
stationary costs and the motor fraction from the bill after paying for
shots. Verify both against the C# schedule. The single-flagellum summary
weights each forecast by the observed duration of its trials. The error
summary gives all 16 motor pairings equal weight. Check all food results,
funded attacks and engulfment plans against their archived values.
See [ATP-limited pursuit and escape](experimental/experiments/established_findings.md#atp-limited-pursuit-and-escape).

#### Diagnosing swimming injector encounters

Use the saved `atp-update/update.log`, `pursuit/glucose.log`,
`pursuit/still.log` and `powered.log` from the preceding comparisons.

```powershell
. .\reports\lab\master-integration\Use-ThriveMaster.ps1
$base = 'reports/lab/predation-motility'
python -B tools/evolution_injector_pursuit.py $base --output "$base/atp-update/pursuit"
```

The [analysis](../tools/evolution_injector_pursuit.py) selects the wider
single-flagellum hunter trials and checks seed and position matches.
Each treatment reuses 36 offsets across four prey designs.

- `stages.csv` compares successful starts, follow-ups, shots and kills.
  `InitialRange` splits the wider grid at the AI's initial 25-unit
  selection radius. `Outside` measures the fraction of time beyond the
  separate 95 × 95 sample. `KillsGivenStarts` sums the model's fatality
  for each live trial with a first hit. For crawlers use the mixture
  of two- and four-hit sequences. `ShotsGivenStarts` uses shots per
  sequence in the same way. Neither calculation changes the simulation.
- `timing.csv` stops each clock at the first shot or the end of observation.
  Divide the forecast starts per day by the fraction of time the weapon
  is available to recover the rate for an initially ready weapon. Multiply
  by observed waiting days in each interval to calculate `ConstantRateHits`.
  This tests the timing implied by a constant rate. Auto-Evo has no
  initial positions or individual event times.
- `changed_kills.csv` lists outcomes that changed when removing currents.
  `FirstMissed` is the first field absent in the unsuccessful trial.
  `Pursuit` means the injector was ever armed. `Contacts` includes any
  approach into reach. `Shots`, `SecondShot` and `Kill` follow in order.

Read the [findings and limitations](experimental/experiments/established_findings.md#swimming-injector-encounters-after-atp-calibration)
before interpreting the rates as changes to hunting success.

#### Replaying opening encounters and wounds

This is the archived version 4 procedure. Preserve its saved forecast as
the control for the [version 5 replay](#replaying-the-first-pass-and-current-dependent-pursuit).

Run the forecast panels against the same three live logs as the
[pursuit analysis](#diagnosing-swimming-injector-encounters) and the
saved version 3 forecast. Keep the previous logs in place.

```powershell
. .\reports\lab\master-integration\Use-ThriveMaster.ps1
$base = 'reports/lab/predation-motility'
$out = "$base/wound-update"
New-Item -ItemType Directory -Path $out -Force | Out-Null
$previous = $env:THRIVE_MOTILITY_TRIALS
try {
    $env:THRIVE_MOTILITY_TRIALS = 'wound-update'
    $filter = 'FullyQualifiedName~PredationMotilityTests|FullyQualifiedName~MotilityEcologyTests|' +
        'FullyQualifiedName~EngulfmentMotilityTests|FullyQualifiedName~ReplenishedPreyTests'
    dotnet run --project Scripts -- test --godot true --filter $filter *> "$out/update.log"
    if ($LASTEXITCODE -ne 0) { throw "Encounter forecasts failed" }
} finally {
    $env:THRIVE_MOTILITY_TRIALS = $previous
}
python -B tools/evolution_predation_update.py $base "$out/update.log" --wounds `
    --previous "$base/atp-update/update.log" --output "$out/results"
python -B tools/evolution_injector_pursuit.py $base --wounds --output "$out/pursuit"
```

The [replay](../tools/evolution_predation_update.py) independently follows
remaining HP through each possible strike in the single-site trial. Check
kills, shots, reassembly and movement against the game. In `injectors.csv`,
`Opening` plus `Sustained` gives attack starts per day. `Interception` is
the chance to align after closing, `Delayed` the chance of a late return
after a nonlethal strike, and `Waiting` the extra seconds spent per day
on those returns. Compare all food, ordinary attacks and engulfment controls
with version 3. Injector deaths in `attacks.csv` include support and depletion.

In `timing.csv` count `OpeningHits` once per trial in the first window,
then add `ConstantRateHits` from search during observed first-hit waiting
time to give `ExpectedHits`. The game has no starting positions, so an
individual offset receives the same average opening chance as any other
against that prey. In `stages.csv`, `ModelStarts` and `ModelKills` weight
daily output by observed hunter time as in version 3. `ModelLateGivenStarts`
counts delayed second hits given live first hits. See the
[replay results](experimental/experiments/established_findings.md#opening-encounters-and-persistent-wounds).

#### Diagnosing first hits and unfinished attacks

Use the saved version 4 [wound replay](#replaying-opening-encounters-and-wounds)
and the two glucose pursuit logs. No Godot run is needed.

```powershell
. .\reports\lab\master-integration\Use-ThriveMaster.ps1
$base = 'reports/lab/predation-motility'
python -B tools/evolution_injector_residuals.py $base --output "$base/wound-update/residuals"
```

The [diagnostic](../tools/evolution_injector_residuals.py) checks the
single-flagellum hunter forecasts and matches starting offsets across
treatments. Use wider starts for all tables except `close.csv`, which
reports the separate six-unit starts.

- In `stages.csv`, weight daily starts and kills by observed hunter-days.
  For the three first-hit windows (0–10, 10–20 and 20–60 seconds), use
  the actual starting position. Divide the opening term by its probability
  of an initial neighbour inside the AI selection radius and set it to
  zero outside. Apply ready search only until the first hit or trial end.
- For `GivenFirst`, sum the forecast kill probability over live first hits.
  For `GivenSecond`, sum that probability divided by the forecast probability
  of reaching hit two over live second hits. No first strike kills in these
  designs. For `GivenHealth`, start a sequence at the recorded HP immediately
  before strike two. `GivenHealthAndTime` also limits further strikes to
  the time remaining from that strike to 60 seconds. Keep the original
  return, delay and healing rules. Assume continued protection on crawlers
  from strike two, checking the observed 2.05 seconds of setup.
- `follow_ups.csv` splits second hits by pre-strike HP relative to 37.5
  for crawlers and 25 for other prey. Count later shots from the final
  totals. A survivor with more seconds outside the sample than elapsed
  by hit two must have been outside at some point afterwards.
- `paired.csv` compares the same seeds and prey with and without currents.
  `sensitivity.csv` resamples 36 offsets with replacement 10,000 times
  (seed 113), retaining all included prey at each sampled offset. Report
  the 2.5th and 97.5th percentiles of the time-weighted difference in
  kills per day. The design fixes one jittered start in each grid square.
  The range describes sensitivity to reweighting those starts.

See [swimming hunters in still water and against crawlers](experimental/experiments/established_findings.md#swimming-hunters-in-still-water-and-against-crawlers).

#### Replaying the first pass and current-dependent pursuit

These commands describe version 5. Keep its archived output for the
[version 6 replay](#replaying-anchored-targets-and-atp-limited-recovery).
Use the archived `wound-update/update.log`, `pursuit/glucose.log`,
`pursuit/still.log` and `powered.log`. The following runs forecasts only.

```powershell
. .\reports\lab\master-integration\Use-ThriveMaster.ps1
$base = 'reports/lab/predation-motility'
$out = "$base/current-update"
New-Item -ItemType Directory -Path $out -Force | Out-Null
$previous = $env:THRIVE_MOTILITY_TRIALS
try {
    $env:THRIVE_MOTILITY_TRIALS = 'current-update'
    $filter = 'FullyQualifiedName~PredationMotilityTests|FullyQualifiedName~MotilityEcologyTests|' +
        'FullyQualifiedName~EngulfmentMotilityTests|FullyQualifiedName~ReplenishedPreyTests'
    dotnet run --project Scripts -- test --godot true --filter $filter *> "$out/update.log"
    if ($LASTEXITCODE -ne 0) { throw "Current-dependent forecasts failed" }
} finally {
    $env:THRIVE_MOTILITY_TRIALS = $previous
}
python -B tools/evolution_predation_update.py $base "$out/update.log" --currents `
    --previous "$base/wound-update/update.log" --output "$out/results"
python -B tools/evolution_injector_residuals.py $base --currents --output "$out/residuals"
```

Version 5 logs the habitat's `CurrentSpeed` and a separate `StillWater`
forecast inside each `MotilityFuel` record. The latter passes zero to
the scheduler with the same glucose budget. Keep the biome template intact.
The [replay](../tools/evolution_predation_update.py) checks the standard
weapon and movement budgets and reconstructs both schedules. `Initial`
and `Swept` split the opening term. `ReadySearch` is the uninterrupted
daily search rate. Check this against the preceding search formula at
the same funded speed. The actual time available for searching can change.

Use the same [matched-offset diagnostic](#diagnosing-first-hits-and-unfinished-attacks)
with one window for the first 20 seconds. For prey initially inside
the selection radius use the initial disc term divided by the chance
of a neighbour. For outside starts use the new sweep term divided by the
chance of no initial neighbour. Compare both with the remaining 40 seconds
using the same first-hit waiting clocks. When resuming an attack from the
second hit classify gaps longer than five seconds as delayed. This matches
the forecast timing categories for the single-flagellum design.
See the [results](experimental/experiments/established_findings.md#first-pass-and-current-dependent-pursuit).

#### Injector current strength across biomes

Keep the original version 5 `biome-currents/run.log` for paired replays.
Choose a fresh output directory for new live recordings.

Use [MeasureBiomeCurrents](../test/microbe_stage.tests/PredationMotilityTests.cs)
for a single-flagellum hunter with a front injector against a swimmer or a
level-two crawler. Compare all six biomes with ground. Use the first patch
of each type in world 101 and seeds 213–248, one jittered offset per square
of a 6 × 6 grid. These starts are separate from the version 5 calibration.
Translate both cells together if either would start in a wall. Keep the
same poses and AI seed within each comparison. Keep terrain walls, disable
random clutter and supply glucose as in the original pursuit trials.
Stop at the first death or 60 seconds.

```powershell
. .\reports\lab\master-integration\Use-ThriveMaster.ps1
$out = 'reports/lab/predation-motility/biome-currents-v8'
New-Item -ItemType Directory -Path $out -Force | Out-Null
$previous = $env:THRIVE_MOTILITY_TRIALS
try {
    $env:THRIVE_MOTILITY_TRIALS = 'biome-currents'
    dotnet run --project Scripts -- test --godot true --filter "FullyQualifiedName~MeasureBiomeCurrents" *> "$out/run.log"
    if ($LASTEXITCODE -ne 0) { throw "Biome current trials failed" }
} finally {
    $env:THRIVE_MOTILITY_TRIALS = $previous
}
python -B tools/evolution_injector_currents.py "$out/run.log" --output "$out/results"
```

Pair native currents with suppressed current impulses on both cells after
body creation. The seafloor also covers every other native strength by
scaling the two bodies' impulse multipliers together. This holds the
current pattern and terrain fixed. The water field itself stays active
even in the paired controls. `biome-smoke` runs just the first offset.

The [analysis](../tools/evolution_injector_currents.py) checks all 32
glucose-fed forecasts against the strike schedule using each biome's
estimated attachment fraction. Use `native.csv` for actual biomes,
`ladder.csv` for the seafloor comparison and `all_cases.csv` for paired
controls. Rates use observed hunter-seconds. `FirstExpected` uses starting
range and time up to the first strike. `GivenFirst` applies the model's
average fatality per attack to observed first strikes. `Attached` measures
the fraction of time with damage protection. The two RMS columns sample
the scaled current field at the hunter and its vector difference from the
prey's field, counting an anchored prey's contribution as zero. Neither
measures actual body velocity.

In `comparison.csv` compare the native forecast with using strength 1.5
in every patch, keeping other model inputs fixed. Average absolute errors
equally over the five non-reference biomes. For both the gain in accuracy
and the change from still water, use the middle 95% of 5,000 resamples of
the 36 offsets, keeping matches together. These describe sensitivity to
starting conditions in this world. See the
[results](experimental/experiments/established_findings.md#injector-current-strength-across-biomes).

#### Replaying anchored targets and ATP-limited recovery

Use the archived version 6 build for the following comparison. Its
`current-update` panel also emits 32 `CurrentPlan` forecasts
without starting new biome encounters. Keep the version 5 logs from
`current-update/update.log` and `biome-currents/run.log`, together with the
older `pursuit/glucose.log`, `pursuit/still.log` and `powered.log`.

```powershell
. .\reports\lab\master-integration\Use-ThriveMaster.ps1
$base = 'reports/lab/predation-motility'
$out = "$base/recovery-update"
New-Item -ItemType Directory -Path $out -Force | Out-Null
$previous = $env:THRIVE_MOTILITY_TRIALS
try {
    $env:THRIVE_MOTILITY_TRIALS = 'current-update'
    $filter = 'FullyQualifiedName~PredationMotilityTests|FullyQualifiedName~MotilityEcologyTests|' +
        'FullyQualifiedName~EngulfmentMotilityTests|FullyQualifiedName~ReplenishedPreyTests'
    dotnet run --project Scripts -- test --godot true --filter $filter *> "$out/update.log"
    if ($LASTEXITCODE -ne 0) { throw "Injector forecasts failed" }
} finally {
    $env:THRIVE_MOTILITY_TRIALS = $previous
}
python -B tools/evolution_predation_update.py $base "$out/update.log" --recovery `
    --previous "$base/current-update/update.log" --output "$out/results"
```

Use `injectors.csv` for the 16 motor pairs per treatment and `attacks.csv`
for the community allocations. Both still-water schedules use zero
current speed. In `biomes.csv`, compare old and new forecasts on the
same observed times and starting positions. `Exposure` is the fraction
of approaches retained after allowing for extra drift past an anchor.
`HealingFraction` estimates the share of attacks with enough prey ATP
to regenerate. `PreviousGivenFirst`, `GivenFirstWithHealing` and
`GivenFirst` use the actual first hits. The middle estimate holds
the new movement and return schedule fixed and lets every prey heal
after the cooldown. `native_errors.csv` weights all six biomes equally
and resamples the same offsets together to compare versions.
See the [results](experimental/experiments/established_findings.md#anchored-targets-and-atp-limited-recovery).

#### Diagnosing injector pursuit by habitat

Reuse `biome-currents/run.log` (the original version 5 plans and live
trials) and `recovery-update/update.log` (the version 6 forecasts).
The [diagnostic](../tools/evolution_injector_habitats.py) checks the
paired inputs and reconstructs both schedules before reading the traces.

```powershell
. .\reports\lab\master-integration\Use-ThriveMaster.ps1
$base = 'reports/lab/predation-motility'
python -B tools/evolution_injector_habitats.py $base --output "$base/recovery-update/habitats"
```

- `stages.csv` counts trials reaching each stage at least once.
  `Armed` records any armed tick and `Reached` includes geometric
  opportunities with the port facing away. Closing and travel use only
  armed ticks outside striking reach before the first shot. `ranges.csv`
  splits the same stages by starting distance at the 25-unit AI radius.
- For the first-hit diagnostic, integrate ready search until the first
  strike or end of observation and add the opening probability conditional
  on starting range. If W seconds elapsed before that endpoint, O seconds
  were spent outside the moving 95 × 95 square and T seconds were observed,
  outside time before the endpoint lies between `max(0, O − (T − W))`
  and `min(O, W)`. The `LocalFirst` columns remove that time from ready
  search, keeping the opening term fixed. This measures sensitivity to
  separation of the one pair in the trial.
- `crawlers.csv` substitutes the observed protected fraction of total
  time at fixed movement and separately resumes the forecast at the
  observed second shot, with the recorded HP and time left. Compare
  continuous protection from that shot onwards with no further protection.
  A first hit was protected if the recorded HP exceeds what a full
  25 damage hit could leave after maximal healing, allowing one extra
  50 ms tick. HP below 37.5 indicates an unprotected hit. For a kill,
  if HP before hit two exceeds 12.5 times the number of remaining shots
  including that hit, at least one later hit needed full damage. Both
  inferences assume no other damage. The crawler traces show no low ATP.
- `paired.csv` compares matching seeds with impulses disabled in the same
  habitat or the same strength on the seafloor. Gains and losses refer
  to the named habitat relative to the control. Report the middle 95%
  of 5,000 resampled sets of offsets for count differences. Check
  `SameCentre` before interpreting differences between habitats.

See the [findings](experimental/experiments/established_findings.md#crawler-pursuit-in-strong-currents-and-tidepools).

#### Replaying injector pursuit by habitat

Use the archived version 7 build with the original live logs above and the archived
`recovery-update/update.log` from version 6. Run just the forecasts.
Choose a fresh directory when repeating this comparison.

```powershell
. .\reports\lab\master-integration\Use-ThriveMaster.ps1
$base = 'reports/lab/predation-motility'
$out = "$base/habitat-update/replay"
New-Item -ItemType Directory -Path $out | Out-Null
$previous = $env:THRIVE_MOTILITY_TRIALS
try {
    $env:THRIVE_MOTILITY_TRIALS = 'current-update'
    $filter = 'FullyQualifiedName~PredationMotilityTests|FullyQualifiedName~MotilityEcologyTests|' +
        'FullyQualifiedName~EngulfmentMotilityTests|FullyQualifiedName~ReplenishedPreyTests'
    dotnet run --project Scripts -- test --godot true --filter $filter *> "$out/update.log"
    if ($LASTEXITCODE -ne 0) { throw "Injector forecasts failed" }
} finally {
    $env:THRIVE_MOTILITY_TRIALS = $previous
}
python -B tools/evolution_predation_update.py $base "$out/update.log" --habitat `
    --previous "$base/recovery-update/update.log" --output "$out/results"
```

The [replay](../tools/evolution_predation_update.py) checks versions 5,
6 and 7 against the same 32 biome conditions and reconstructs every
branch of the single-site wound sequence. In `biomes.csv`, compare
`PreviousFirst` and `FirstExpected` with observed first hits. Count
extra openings from banks with the first pass outside the initial disc.
`PreviousReady` and `Ready` are search encounters per day with an idle
weapon at each schedule's funded speed. The replay also checks the
search terms at identical motor power. See the
[results](experimental/experiments/established_findings.md#injector-pursuit-with-banks-and-changing-protection).

#### Diagnosing sustained injector search

Reuse the final version 7 forecast from the [habitat replay](#replaying-injector-pursuit-by-habitat)
and its original inputs. The [diagnostic](../tools/evolution_injector_search.py)
runs offline. Point `$out` at the directory containing that forecast.

```powershell
. .\reports\lab\master-integration\Use-ThriveMaster.ps1
$base = 'reports/lab/predation-motility'
$out = "$base/habitat-update/final"
python -B tools/evolution_injector_search.py $base "$out/update.log" --output "$out/search"
```

- In `cases.csv` count first hits through 20 seconds as early. The
  [opening estimate](#diagnosing-injector-pursuit-by-habitat) uses actual
  starting range. Integrate ordinary search from time zero to the first
  shot or timeout. After 20 seconds it is the only source of new hits
  in this comparison. `Late` counts previously unstruck targets hit
  after that point. `Expected` sums the ready rate times each remaining
  wait. `LateKills` counts deaths of those targets even if they took
  several strikes. Exclude returns to prey already hit at the cutoff.
- `windows.csv` repeats this comparison after 25, 30 and 40 seconds.
  If W seconds of waiting remain, T seconds were observed and O were
  outside the moving sample, time inside during this wait is between
  `max(0, W − O)` and `min(W, T − O)`. Multiplying those bounds by the
  ready rate gives `LocalLower` and `LocalUpper`.
- For a separate check on each pair still at risk, assume a constant
  first-hit rate r per second and L seconds until timeout. The chance
  of a first hit is `1 − exp(−r × L)` in `FirstByDeadline`. To estimate
  `KillsByDeadline`, weight `1 − exp(−r × max(0, L − d))` by the
  probability of each lethal sequence with duration d. Use ordinary
  search's mix of starting postures. `GivenTime` substitutes actual
  first hits, retaining only lethal paths that fit by 60 seconds.
- `Ratio` divides late first hits by their expected count. For a
  sensitivity calculation only, apply this multiplier m to the
  search contribution before 20 seconds (`ScaledEarly`) and across
  the full day (`ScaledForecast`). Keep the opening, its overlap
  deduction, funded speeds and return paths fixed. If C is the ready
  rate times mean seconds occupied per search encounter, the sustained
  kill contribution scales by `m × (1 + C) / (1 + m × C)` on the shared
  clock. Multiply daily rates by observed hunter-days. `transfer.csv`
  applies the same estimate to other conditions.
- `RestartForecast` makes a separate timing comparison at the original
  search rate. Give each recorded trial one full opening opportunity
  regardless of duration. Subtract the expected seconds it occupies,
  then apply the sustained kill rate to the remaining trial time,
  including time spent on each encounter. This equals the normal
  forecast for a full day. Early deaths affect the trial durations,
  so this is a sensitivity check on the comparison itself.
- `contrasts.csv` gives observed minus expected late first hits and
  differences from the seafloor at equal current strength. Resample
  seeds 213–248 together across conditions 5,000 times. The middle
  95% describes sensitivity to offsets on this map.

See the [findings](experimental/experiments/established_findings.md#sustained-injector-search).

#### Replaying sustained injector search

Use the version 8 forecast panel and retain the original encounters,
version 6 recovery forecast and final version 7 habitat forecast.
Choose a fresh output directory when repeating the comparison.

```powershell
. .\reports\lab\master-integration\Use-ThriveMaster.ps1
$base = 'reports/lab/predation-motility'
$out = "$base/search-update"
$before = "$base/habitat-update/final/update.log"
New-Item -ItemType Directory -Path $out | Out-Null
$previous = $env:THRIVE_MOTILITY_TRIALS
try {
    $env:THRIVE_MOTILITY_TRIALS = 'current-update'
    $filter = 'FullyQualifiedName~PredationMotilityTests|FullyQualifiedName~MotilityEcologyTests|' +
        'FullyQualifiedName~EngulfmentMotilityTests|FullyQualifiedName~ReplenishedPreyTests'
    dotnet run --project Scripts -- test --godot true --filter $filter *> "$out/update.log"
    if ($LASTEXITCODE -ne 0) { throw "Injector forecasts failed" }
} finally {
    $env:THRIVE_MOTILITY_TRIALS = $previous
}
python -B tools/evolution_predation_update.py $base "$out/update.log" --search `
    --previous $before --output "$out/results"
python -B tools/evolution_injector_search.py $base "$out/update.log" `
    --previous $before --output "$out/search"
```

In `results/biomes.csv`, compare `Late` with `PreviousLate` and
`LateExpected` after 20 seconds. `PreviousATP` and `ATP` measure
reassembly spending per hunter-day. The replay checks individual
postures at the same funded speed and separately reconstructs the
scheduled shots and kills at each version's actual speed. Use
`search/cases.csv` to repeat the [timing diagnostic](#diagnosing-sustained-injector-search)
with version 8, including the pooled estuary and coastal results.
See the [findings](experimental/experiments/established_findings.md#injector-search-after-separation-and-bank-turns).

#### Paired carbohydrate reserves

In clade worlds, wild bacteria can evolve [Glycogen Granules](experimental/systems/cellular_biology.md#glycogen-granules).
Use `-NoCarbohydrateReserves` (`--no-carbohydrate-reserves`) to exclude this
system from acquisition and transfer. The manifest fixes `carbohydrateReserves`
on resume and replay. Use the switch in both arms when repeating comparisons
that predate granules.

```powershell
. .\reports\lab\master-integration\Use-ThriveMaster.ps1
$root = "reports/lab/reserve-pair"
$origins = "Default", "PondOrigin", "SunlitOrigin"
foreach ($scenario in $origins) {
    $settings = @{ Seed = 101; Worlds = 6; Workers = 4; Generations = 20; Scenario = $scenario }
    .\Simulate.ps1 @settings -Output "$root/$scenario/baseline" -NoCarbohydrateReserves
    .\Simulate.ps1 @settings -Output "$root/$scenario/reserves"
}
$paths = $origins | ForEach-Object { "$root/$_" }
python -B tools/evolution_prey_recovery.py --carbohydrate-reserves @paths --output "$root/analysis"
```

Both arms use metabolic pricing, corpse clouds, N and P recovery and per-species
system loss. The analysis rejects failed-split retries and unmatched experiments.
In `pairs.csv`, subtract baseline from reserves. In `worlds.csv`, `reserveGains`
excludes inheritance. `final_armedReserves` counts wild species with both systems.
In `turns.csv`, `supportBeyondFirstDay` sums the positive excess of realised
hunter-days over kills for each local attacker and prey pair. This is a lower
bound on support from storage between kills. A cell with limited throughput
may benefit from storage even when its meal funds less than one day.

`sites.csv` lists **every** five-census window with the same wild ID, patch
and habitat meeting the local predator and 30% injector energy tests below.
Windows overlap. Count distinct IDs within each world. `minimum` is the lowest
surviving density in that window, in local cells/µL before area weighting.
`granulesThroughout` requires granules in all five observations. `nonVentIDs`
excludes alkaline vents, black smokers and diffuse vents. `outsideVentPatchIDs`
also excludes background water in a Vents patch. The `DenseIDs` columns apply
a descriptive floor of 1 cell/µL throughout the window. This floor does not
affect the simulated niche or the original diet test.

For the paired live test run `InjectorScavengingTests` with
`THRIVE_SCAVENGING_FULL=1`. The `ReserveTrial` log entries compare otherwise
identical AI hunters after a lethal injection of a victim initially holding
0.75 glucose. Keep these separate from the empty-victim series.

#### Paired injector energy

The default [clade forecast](experimental/systems/auto_evo.md#feeding-at-a-corpse-cloud)
uses structural glucose and the hunter's daily ATP and replacement requirements.
For the previous cloud inventory and fixed catch value use `-FixedInjectorEnergy`
(`--fixed-injector-energy`). Both arms collect N and P and compete for the same
public cloud. The manifest fixes `metabolicInjector` on resume and replay.

```powershell
. .\reports\lab\master-integration\Use-ThriveMaster.ps1
$root = "reports/lab/fuel-pair"
$origins = "Default", "PondOrigin", "SunlitOrigin"
foreach ($scenario in $origins) {
    $settings = @{ Seed = 101; Worlds = 6; Workers = 4; Generations = 20; Scenario = $scenario }
    .\Simulate.ps1 @settings -Output "$root/$scenario/fixed" -FixedInjectorEnergy
    .\Simulate.ps1 @settings -Output "$root/$scenario/metabolic"
}
$paths = $origins | ForEach-Object { "$root/$_" }
python -B tools/evolution_prey_recovery.py --metabolic-injector @paths --output "$root/analysis"
```

In `pairs.csv` the differences are metabolic minus fixed. `injectorSpecialist5`
counts wild IDs that meet the local predator and 30% injector energy tests
for five consecutive censuses. As a separate test, remove only injector energy
and recompute the support ceiling with the same nutrient claims, costs and deaths.
`energyGain` measures the surviving density lost. `energyDependent5` requires a
loss of at least 30% of an ID's surviving density across its range for five
consecutive censuses. `rangeEnergy5` requires a 30% injector diet across
the range, irrespective of the local predator niche. Use the streaks in
`carriers.csv` alongside `population` and `populationShare` to distinguish
near-extinct IDs. `sameSite5` also requires the same patch and habitat for
five censuses. `siteMinimum5` reports the minimum local surviving density
over the last five censuses in the qualifying site with the highest minimum,
or zero if none qualifies. This density precedes area weighting.
`fuelSupport` is the density paid for by injector energy
after nutrient clipping, before incoming deaths. It can exceed `energyGain`
when other foods could pay the same bill.

#### Paired corpse clouds

Clade worlds default to the [public spill estimate](experimental/systems/auto_evo.md#feeding-at-a-corpse-cloud).
Use `-LegacyInjectorRecovery` (`--legacy-injector-recovery` in Python) to apply the
former interception and catabolism estimate to the entire victim. This affects
the forecast, including candidate comparisons and replays. The manifest fixes
`corpseClouds` on resume. Both arms below recover both growth nutrients.

```powershell
. .\reports\lab\master-integration\Use-ThriveMaster.ps1
$root = "reports/lab/cloud-pair"
$origins = "Default", "PondOrigin", "SunlitOrigin"
foreach ($scenario in $origins) {
    $settings = @{ Seed = 101; Worlds = 6; Workers = 6; Generations = 20; Scenario = $scenario }
    .\Simulate.ps1 @settings -Output "$root/$scenario/legacy" -LegacyInjectorRecovery
    .\Simulate.ps1 @settings -Output "$root/$scenario/clouds" -FixedInjectorEnergy
}
$paths = $origins | ForEach-Object { "$root/$_" }
python -B tools/evolution_prey_recovery.py --corpse-clouds @paths --output "$root/analysis"
```

Use the tables below with `pairs.csv` giving clouds minus legacy. Divide summed
`injectedCarbon`, `injectedNitrogen` or `injectedPhosphorus` by the corresponding
`injectedBody` total to measure the share of killed material. Carbon is realised
after clipping. Nutrients are collected before the daily requirement cap.
`jointSpecialist5` applies the same five-census test as `nutrientSpecialist5`
while withholding injector energy too. `adhesionAfterHeavyHit` counts increased
pilus adhesion in the next census of a continuing victim. Exclude new daughters.
For a baseline without prior hits subtract `afterHit` from `continued` and
`armorAfterHit` from `armorGains`, or use the corresponding adhesion counts.

#### Matched prey recovery

Clade runs default to `-PreyRecovery Combined`. Energy is present in every
arm. `Energy` withholds both growth nutrients.
`Nitrogen` and `Phosphorus` add one element each. This applies to all prey
catches. The manifest fixes `preyRecovery` on resume. Earlier trials below
predate this change. Use `-PreyRecovery Energy -LegacyInjectorRecovery` to
reproduce their food rules.

```powershell
. .\reports\lab\master-integration\Use-ThriveMaster.ps1
$root = "reports/lab/prey-recovery-example"
$origins = "Default", "PondOrigin", "SunlitOrigin"
foreach ($scenario in $origins) {
    foreach ($mode in "energy", "nitrogen", "phosphorus", "combined") {
        $settings = @{ Seed = 101; Worlds = 6; Workers = 6; Generations = 15; Scenario = $scenario }
        .\Simulate.ps1 @settings -PreyRecovery $mode -Output "$root/$scenario/$mode"
    }
}
$paths = $origins | ForEach-Object { "$root/$_" }
python -B tools/evolution_prey_recovery.py @paths --output "$root/analysis"
```

The [comparison](../tools/evolution_prey_recovery.py) checks manifests, initial
species, patches and turn seeds. Leave per-species removal at its default.
Keep wild acquisition on and split retries off.

- `worlds.csv` includes every world. `pairs.csv` subtracts the energy control
  for each seed and origin. Compare richness, persistence, energy specialists
  and the frequency of armour gains in the turn after a heavy hit. A heavy hit
  costs at least 1% of the species' opening density to lethal injections.
- `turns.csv` sums local fluxes weighted by habitat area across patches. Carbon
  uses the biomass conversion. For each element, killed material equals debris,
  ingested waste and used nutrient in pmol/µL. This is the actual clade diet.
  The older `nutrients.csv` and sediment scenarios still describe hypothetical
  whole-cohort production with their own reference quotas.
- `carriers.csv` follows wild carriers at each census. `nutrientGain` estimates
  surviving density lost if only injector N and P were withheld.
  `nitrogenGain` and `phosphorusGain` withhold one at a time. `allGain`
  also withholds injector energy. Keep other claims, water shares, operating
  costs and incoming deaths fixed. Recompute the usable fraction of ordinary
  claims. Each estimate is a separate comparison. Neither measures the net
  benefit of building the weapon. `nutrientSpecialist5` counts IDs sustaining
  at least 30% dependence on injector nutrients across their range for five
  consecutive censuses. The existing energy specialist measure is local.
- `defenses.csv` follows increases in armour or pilus adhesion within a wild
  ID. `priorLoss` and `currentLoss` are fractions of opening density lost to
  injectors. `retained5` requires the same ID to stay above its previous trait
  value for five consecutive censuses. Late gains have a blank result.

In the raw records `Hunt.Injectors[].Recovered` counts area-weighted victim
equivalents after interception and processing, before carbon clipping.
`Nitrogen` and `Phosphorus` on the same strike count their own area-weighted
victim equivalents before clipping to demand. They already include ingestion.
`CladeFlux.BodyNitrogen` and `BodyPhosphorus` are whole-cell quotas in pmol.
`PreyNitrogen` and `PreyPhosphorus` are local incorporated amounts in pmol/µL/day.
`WaterNitrogenLimit` and `WaterPhosphorusLimit` describe the original shares.
The final limits include the diet. Null denotes an unbounded limit.
`FedFitness` prices realised uptake for division while `Fitness` prices claims.

#### Live injector recovery

Run the [rupture tests](../test/microbe_stage.tests/ContractileInjectorTests.cs)
with real Jolt strikes and the live microbe systems in headless Godot.

```powershell
. .\reports\lab\master-integration\Use-ThriveMaster.ps1
dotnet run --project Scripts -- test --godot true --filter "FullyQualifiedName~MeasureInjectorMeal"
```

Use the `Godot /out:` copy of each record once. `Injector meal` reports organic
transport and hydrolase percentages, treatment, compound, opening release,
accepted deposit and fragment amount at spawn. Measure deposits through the
attacker's flow account so spending during the spill does not hide a gain.
`Injector AI` reports seed, whether both poses are held at impact, compound,
opening release and accepted deposit. AI cells have no HUD account. Use the
withdrawal from the release, which is debited only when the attacker takes food.
For each compound divide the deposit by its own opening release. Compare
[live results](experimental/experiments/established_findings.md#injector-feeding-at-rupture)
in bag units per kill separately from the daily clade budget.

#### Scavenging through division

The [live scavenging tests](../test/microbe_stage.tests/InjectorScavengingTests.cs)
start with an injector kill in a seafloor sample. Each water sample has one
fragment, no external food source and no starting glucose, ammonia or phosphate
in the participants' bags. The usual regression run follows three seconds after
fragment release with seed 101. To run all eight conditions for seeds 101–106,
use PowerShell from the repository root.

```powershell
. .\reports\lab\master-integration\Use-ThriveMaster.ps1
$root = "reports/lab/corpse-clouds"
New-Item -ItemType Directory -Force -Path $root | Out-Null
$previous = $env:THRIVE_SCAVENGING_FULL
$env:THRIVE_SCAVENGING_FULL = "1"
try {
    dotnet run --project Scripts -- test --godot true --filter "FullyQualifiedName~InjectorScavengingTests" |
        Out-File -FilePath "$root/paired.log" -Encoding utf8
    if ($LASTEXITCODE) { throw "Scavenging tests failed. See $root/paired.log" }
} finally {
    $env:THRIVE_SCAVENGING_FULL = $previous
}
python -B tools/evolution_scavenging.py "$root/paired.log" --output "$root/paired"
```

Let the membrane, physics, cloud grid, digestion and reproduction advance in
50 ms steps. Disarm the scripted hunter after the first kill so it cannot shoot
the rival. Leave AI steering enabled in `ai`. Measure at 15 seconds and at
90 seconds or death. The
[analysis](../tools/evolution_scavenging.py) reads one copy of each Godot record
and checks opening releases, matched jet deposits, bag balances and division costs.

- `summary.csv` gives means over all six attackers per condition, including those
  that died. `ReleasePercent` gives the fraction of the opening release recovered
  and `QuotaPercent` gives the fraction of one hunter's division recipe paid.
- `trials.csv` gives cumulative bag units by compound and actor. `Jet` is the
  private deposit. `Scavenged` adds later cloud pickup and accepted digestion.
  `Recovered` includes both periods. `Reproduction` counts growth withdrawals
  checked against changes in the base and organelle recipes. `QuotaPercent` is
  blank for glucose, which fuels metabolism. Fragment and water readings refer
  to the whole trial and repeat on the rival row. `Water` converts the remaining
  grid density to potential bag units using `ABSORPTION_RATIO`.
- `pairs.csv` subtracts the named reference for each seed, compound and checkpoint.
  Use `early` to compare equal exposure times. At `end` a dead hunter has had
  less time to feed. Compare `stop` with `ai` to isolate the effect of disabling
  steering and removing residual velocity at fragment release. Both now brake
  at the lethal strike. `guard` also holds the killing pose through rupture.
- `divisions.csv` covers surviving attackers only. After the isolated phase,
  disable uptake and supply ATP and the remaining nutrients until a daughter
  appears. Check that earlier growth, prey contributions and supplementary
  withdrawals sum to the full recipe. Only those trials have a value for
  `ConfirmedAtDivision` in the final hunter rows.

See the [paired results](experimental/experiments/established_findings.md#scavenging-after-an-injector-kill).

#### Matched wild injector trials

`-NoInjectors` (`--no-injectors` in Python) disables wild acquisition and transfer
before creating or restoring the lab world. The manifest keeps this setting on resume.
The control uses the same recipes and attempt limits. A prohibited acquisition spends
an attempt. The sequence of random draws may diverge once the legal choices differ.

```powershell
$pair = "reports/lab/injector-example/Default"
.\Simulate.ps1 -Seed 101 -Worlds 6 -Workers 4 -Generations 20 -Output "$pair/control" -NoInjectors
.\Simulate.ps1 -Seed 101 -Worlds 6 -Workers 4 -Generations 20 -Output "$pair/enabled"
python -B tools/evolution_injectors.py $pair --output "$pair/analysis"
```

Pass several pair folders to combine origins. The [comparison](../tools/evolution_injectors.py)
checks build fingerprints, conditions, seeds, opening species and patches, run seeds
and completion. It writes `worlds.csv`, `generations.csv` and `clades.csv`.
It uses living wild IDs across the map. A new ID is compared with its parent in
the preceding census. An inherited weapon starts a fresh streak without counting
as a gain. `eligible` counts gains with four further observations possible.
`retained` requires five consecutive armed censuses starting at acquisition.
`killing5` and `feeding5` count IDs with five consecutive positive injector kills
or energy returns. `hunting5` counts IDs that hold the predator role somewhere
in each of five consecutive censuses. The role includes all prey. `specialising5`
also requires an injector throughout the streak. `injectorSpecialist5` requires
injections alone to meet the P4 predator threshold of 30% of local energy.
`peakLocalDiet` gives the highest injector share among habitats where the clade
holds that role. `diet` measures the injector share of all energy across the map.
Compare `organic` and `hydrolase` with `priorOrganic` and `priorHydrolase` to
distinguish existing transport from a change observed at acquisition.

Defence changes compare surviving IDs across successive censuses. `afterHit`
counts transitions following any injector mortality. `afterHeavyHit` requires
injector deaths of at least 1% of the preceding opening density across the map.
Armor increases and adhesion increases are separate. Adhesion has other uses
and only protects an attached cell.

#### Frozen injector replays

P5 compares each wild carrier with two alternatives using the saved final
`world.bin` from an enabled experiment. Use ordinary `Default`, `PondOrigin` or
`SunlitOrigin` clade worlds with combined treatment. For example, after running
the [matched trials](#matched-wild-injector-trials), run

```powershell
python -B tools/evolution_injector_replay.py "$pair/enabled" --workers 4 --output "$pair/replay"
```

Pass multiple enabled folders before the options to combine origins from one
source build. Use a new output directory. The [runner](../tools/evolution_injector_replay.py)
records the checkpoint and replay builds separately. It checks seed, generation,
carrier IDs, transport settings, global density and patch openings. Add
`--report-only` to check the same inputs and rebuild the tables without Godot.
The original workers, checkpoints and histories stay untouched.

The [replay](../src/tools/InjectorReplay.cs) starts from the saved community.
It forecasts one census before mutation, migration or external effects. It
keeps the community's solved water supply fixed for the independent trials.
All local competitors keep their opening densities and designs. Reprice attacks,
ATP demand and competition against each alternative. No trial spends stocks.

| Arm | Focal design |
| --- | --- |
| Active | Actual carrier, normal competition and firing |
| Silent | Same structure and protein investment, firing and reassembly off |
| Removed | Delete the injector alone, recalculate the design and retain transport, hydrolases and behaviour |

`replay.json` records each habitat before weighting. In `clades.csv` multiply
local density and energy by area once and take the mean across all patches.
Per-cell rates use opening-density weights. `Reassembly` is ATP/cell/s.
`Survivors` is capacity less incoming predation deaths, in cells/µL.
`Survival` is the fraction of that capacity surviving. `CarryingGain` compares
active survivors with removal. `FiringGain` compares them with silence.
Differences within 1e-12 cells/µL or one part per million are labelled similar.
Summing independent trials in `worlds.csv` describes the paired effects on
the original carriers. Simultaneously removing all weapons would change opponents.

Start with the prey energy of actual lethal strikes (`Potential`). In metabolic
runs this prices all released structural glucose at the hunter's daily cost before
the handling ceiling. It is a theoretical upper bound. Apply the
glucose collection estimate (`Accessible`, interception alone in legacy), then catabolic
capacity (`Processed`) and nutrient limits (`Realised`). `SupportFromRecovery`
is the extra supported density over zero injector energy with the nutrient
ceilings held fixed. `FullRecoveryGain` is the
additional density possible with complete recovery up to the nutrient ceiling.
These bounds hold other awards, costs, attacks and incoming deaths fixed.

The selection test uses the normal provisional water, next generation seed and
mutation budget. `RemovalProposals` counts generated designs lacking an inherited
injector. `RemovalShortlisted` and `RemovalSelected` indicate a surviving proposal
and an in-place win against the other proposals respectively. Separately offer
only removal to each carrier under the same range-wide adaptation rules.
`RemovalWinsAlone` records acceptance. `RemovalBarrier` records the first failed
check. `NewNiche` means a minority could split in some habitat, which precludes
in-place replacement even if no founder would eventually establish.
`RemovalWithOffer` asks whether an injector loss would win if a pure removal
were appended after the ordinary shortlist. A tie leaves the incumbent in
place. This includes any ordinary loss that already won. No other candidate
is displaced and the extra offer does not enter the history. The replay uses
the current default search across all patches, including ones without carriers.

#### Matched removal and split trials

P6 uses two independent clade lab switches. Both default to off and the manifest
preserves them on resume. Keep wild acquisition enabled in all four arms.
These historical switches use the former search, as does the explicit
`-OriginalSearch` baseline in the historical comparisons below.

- `-GuaranteeInjectorRemoval` (`--guarantee-injector-removal`) appends one extra
  pure removal per eligible wild bacterial carrier after ordinary search. The
  system must be removable within the usual MP allowance. All other traits stay
  with the parent. The densest opening patch supplies the split opportunity
  (lowest patch ID breaks a tie). All occupied habitats there may qualify.
  Ordinary proposals retain priority on equal scores.
- `-RetryFailedSplits` (`--retry-failed-splits`) lets a proposal reserved for
  splitting solely by its new niche compete in place if it fails to establish.
  This includes losing the local vacancy and losing support during settlement.
  The rule covers all such changes, including gains. It retains the structural
  divergence limit and the normal viability, diet and survival checks. A retry
  must improve the opening range-wide rate and beat the ordinary winner. An
  established daughter blocks the same structure from the same parent. Re-solve
  after changes, refund unsupported founders and publish only the settled census.

```powershell
$root = "reports/lab/removal-example"
$origins = "Default", "PondOrigin", "SunlitOrigin"
foreach ($scenario in $origins) {
    $settings = @{ Seed = 101; Worlds = 6; Workers = 6; Generations = 15; Scenario = $scenario }
    $path = "$root/$scenario"
    .\Simulate.ps1 @settings -Output "$path/ordinary" -OriginalSearch
    .\Simulate.ps1 @settings -Output "$path/guaranteed" -GuaranteeInjectorRemoval
    .\Simulate.ps1 @settings -Output "$path/retry" -RetryFailedSplits
    .\Simulate.ps1 @settings -Output "$path/combined" -GuaranteeInjectorRemoval -RetryFailedSplits
}
$paths = $origins | ForEach-Object { "$root/$_" }
python -B tools/evolution_removal.py @paths --output "$root/analysis"
```

`Accounting.AdaptationTrials` records shortlisted wild system losses, injector
gains and candidates reserved for a new niche. `PositiveGain` is null for a niche
proposal left unscored in the ordinary rule. `Attempted` means the provisional
founder won its patch. `Daughter` identifies a founder after joint settlement.
`Replaced` identifies the selected in-place winner before final survival.
The [comparison](../tools/evolution_removal.py) checks the quartet settings, G0
census, run seeds, offer coverage and final carrier counts. In `trials.csv`,
`established` and `retainedID` require the daughter or replaced ID to be alive
in that census. `fallback` is an in-place win by a niche candidate. A lost ID
counts as an extinction. A daughter lacking the system leaves the parent's own
status independent. `worlds.csv` uses the [wild trial](#matched-wild-injector-trials)
retention definition. `pairs.csv` gives treatment minus baseline within each
origin and seed. Always include the zero-carrier worlds in paired comparisons.

#### Matched system removal trials

Use the P7 controls to separate a larger search budget from extra opportunities
to lose a system. Keep ordinary acquisition enabled. Neither P6 switch can be
combined with `-ExtraSearch`. The manifest fixes the arm on resume. The first
six generations use the former search. Starting at G7, spend one additional clade
budget (currently 16 attempts) **per world per turn**, shared across all patches.

- `-ExtraSearch Expanded` continues the selected habitat's ordinary weighted menu
  without replacement. Charge unavailable mutations and exhausted menus. Charge
  and discard any extra plan that would add an injector, including by transfer.
  This leaves all opportunities for acquiring an injector in the ordinary draws.
- `-ExtraSearch Removal` tries a pure deletion of the selected system. The target
  must be fully removable by one legal, affordable bacterial deletion. Preserve
  other systems, morphology and transport. No system gets preferential treatment.

Both treatments rotate across wild bacterial clades in seeded order without
repeating a clade/system pair. For each draw, choose an occupied patch uniformly
and then one of its occupied habitats. The same opening and seed give the same
schedule. Use a separate random stream for the extra plans. Both arms compete
for the usual 20 shortlist places per patch and face ordinary replacement and
split tests. Adding a proposal can displace another one. Later openings, ordinary
attempt totals and realised acquisitions can therefore differ.

```powershell
$root = "reports/lab/system-search-example"
$origins = "Default", "PondOrigin", "SunlitOrigin"
foreach ($scenario in $origins) {
    $settings = @{ Seed = 101; Worlds = 6; Workers = 6; Generations = 15; Scenario = $scenario }
    $path = "$root/$scenario"
    .\Simulate.ps1 @settings -Output "$path/baseline" -OriginalSearch
    .\Simulate.ps1 @settings -Output "$path/expanded" -ExtraSearch Expanded
    .\Simulate.ps1 @settings -Output "$path/removal" -ExtraSearch Removal
}
$paths = $origins | ForEach-Object { "$root/$_" }
python -B tools/evolution_system_removal.py @paths --output "$root/analysis"
```

The Python worker flags are `--extra-search expanded` and `--extra-search removal`.
`Accounting.ExtraSearch` records the cap and each scheduled trial through selection.
If the world runs out of distinct legal targets it leaves slots unused. The
[P7 comparison](../tools/evolution_system_removal.py) rejects such histories,
unequal settings, different openings through G6, different G7 ordinary attempt
and injector proposal counts, or different first extra schedules. In
`MutationProfiles`, attempts and generated proposals describe ordinary search.
Shortlist counts include the extra candidates that won a place. The habitat
audit subtracts those exact places before checking the ordinary attempt limit.

- `attempts.csv` follows each extra slot to a surviving replacement or daughter.
  `Opportunity` is the matched possible deletion. Only the removal arm must try it.
  Check separately for a discovery grant after selection.
- `systems.csv` counts presence by ID, excluding cytoplasm and nuclei. An opening
  counts once per system per wild ID per turn. Coverage requires a shortlisted
  proposal losing that system. A surviving daughter is compared with its parent's
  previous census. A disappearing ID counts as an extinction per carried system.
  Gains include discoveries. Retention requires five consecutive censuses with
  the same ID and system from the gain, excluding gains too late to follow.
- `worlds.csv` covers G7 through the last census. The `first` columns isolate
  G7 while the openings still match. Survivors are G6 IDs still
  present at the end. Effective clades are the exponential of Shannon entropy
  of wild density shares. Inventories count distinct sets of systems. Roles
  count the distinct realised niches of surviving wild IDs at the last selection.
  `pairs.csv` gives within-seed differences, treatment minus comparator.

#### System removal within the existing budget

The P8 control `-BudgetedRemoval` (`--budgeted-removal`) redirects at most one
paid attempt per occupied patch from G7. The switch is fixed in the manifest
and excludes extra search, guaranteed removal, split retries and injector
exclusion. Use ordinary clade dynamics in both arms.

Draw the last plan normally, retaining its parent and habitat. Protect ATP
repair, acquisition, transfer, composite plans, pilus changes and injector
tuning. Leave the plan alone if the parent is the player, is eukaryotic or
lacks an affordable single-copy deletion. Otherwise use a separate seeded
draw to choose a legal loss, excluding clade/system pairs already targeted
this turn. Run only the chosen deletion. Even an unsuccessful deletion costs
its slot. No other patch inherits an unused opportunity.

```powershell
$root = "reports/lab/removal-budget-example"
$origins = "Default", "PondOrigin", "SunlitOrigin"
foreach ($scenario in $origins) {
    $settings = @{ Seed = 101; Worlds = 6; Workers = 6; Generations = 15; Scenario = $scenario }
    $path = "$root/$scenario"
    .\Simulate.ps1 @settings -Output "$path/baseline" -OriginalSearch
    .\Simulate.ps1 @settings -Output "$path/budgeted" -BudgetedRemoval
}
$paths = $origins | ForEach-Object { "$root/$_" }
python -B tools/evolution_system_removal.py @paths --budgeted --output "$root/analysis"
```

In `Accounting.ExtraSearch`, mode `WithinBudget` records the number of occupied
patches as the cap. Each row in `attempts.csv` records a substitution and the
original operation in `Displaced`. These draws are **already included** in
`ordinaryAttempts` and in both patch and habitat profiles. The comparison
requires the full 16 attempts per resident up to 64 per patch and a shortlist
of at most 20. Check G7 paid attempts, ATP repairs, composite draws and
injector proposals against the paired baseline. A redirected plan can produce
a candidate where the original plan would have failed.

The same ID must lose a system and regain it within the next four censuses
to count in `reacquired`. Include only in-place losses with four turns of
follow-up in `followedLosses`. A sustained role is a distinct wild ID and
niche observed in five consecutive post-intervention censuses anywhere in
the world. `sustainedPredators` counts the all-prey role. These counts do
not identify which weapon supplied the energy.

#### Dividing paid removals among patches or species

Use `-RemovalAllocation Patch` or `-RemovalAllocation Species` to compare
which species get a chance to shed a system. Both historical rules spend up to **eight**
existing mutation attempts per world per turn from G7. This is close to
the 8.9 mean under the earlier final-draw rule. Here both treatments draw
from the same kinds of attempts and use the same limits.

- **Per patch** gives each eligible patch a turn, then chooses one eligible
  species in that patch. A widespread species can participate in many patches.
- **Per species** gives each eligible wild species ID a turn, then chooses one
  eligible patch in its range. Each species ID represents one microbial clade.

Take turns among groups with the fewest selections so far. Choose uniformly
among ties, then among eligible partners, then among their paid draws. A
species with multiple draws in a patch still has one vote there. Both rules
use the same separately shuffled list of single-copy losses for each species
at a matched opening. Never repeat a paid draw or a species/system combination
in one turn. If no eligible draws remain, leave the balance unused.

Only a standalone adjustment of expression, efficiency or foraging can be
redirected. These plans' random choices are known before trying the mutation.
This keeps the original sequence of draws, including acquisition, transfer,
ATP repair and composite plans. Run the selected operation once and restore
the original draw order before shortlisting. Use ordinary clade dynamics and
keep guaranteed injector removal, split retries and all other search controls
off. The manifest fixes the rule on resume.

```powershell
$root = "reports/lab/allocation-example"
$origins = "Default", "PondOrigin", "SunlitOrigin"
foreach ($scenario in $origins) {
    $settings = @{ Seed = 101; Worlds = 6; Workers = 6; Generations = 15; Scenario = $scenario }
    .\Simulate.ps1 @settings -Output "$root/$scenario/patch" -RemovalAllocation Patch
    .\Simulate.ps1 @settings -Output "$root/$scenario/species" -RemovalAllocation Species
}
$paths = $origins | ForEach-Object { "$root/$_" }
python -B tools/evolution_system_removal.py @paths --allocation --output "$root/analysis"
```

The worker uses `--removal-allocation patch` or `--removal-allocation species`.
`Accounting.ExtraSearch.Allocation.Slots` lists every eligible paid draw.
Match `Patch` and the one-based `Draw` to the selected attempt's parent,
habitat and displaced plan. The comparison rejects incomplete spending,
unequal G7 pools, inconsistent first targets, repeated slots and out-of-turn
selections. Each paired difference is the species result minus the patch result.

`ranges.csv` records one row per wild species per turn, including species with
no eligible draws. Count its occupied patches using positive `Previous` density
before founder transfers. This range can change between turns. Count the ID
once if it received any targeted attempt. Use `slots > 0` as the denominator
filter when measuring the fraction of eligible species reached. The loss rate
uses all systems carried at opening, including those with no targeted attempt.
Compare G7 separately, while the opening inventories and distributions still match.

#### Tracking injector persistence

Ordinary clade runs now use [per-species removal](#dividing-paid-removals-among-patches-or-species)
from the first eligible turn. Omit all search switches for this default.
`-RemovalAllocation Species` retains the historical G7 start. The former
search (`-OriginalSearch`) leaves all ordinary mutation plans in place.
The lab diagnostic `-InjectorFirst` moves the injector to the front of an
armed species' removal list. A species still has to get a turn. Both switches
exclude other search controls, guaranteed offers and split retries.
The manifest records `systemRemoval` as `species`, `original` or `injector-first`.

```powershell
$root = "reports/lab/persistence-example"
$origins = "Default", "PondOrigin", "SunlitOrigin"
foreach ($scenario in $origins) {
    $settings = @{ Seed = 101; Worlds = 6; Workers = 6; Generations = 15; Scenario = $scenario }
    .\Simulate.ps1 @settings -Output "$root/$scenario/original" -OriginalSearch
    .\Simulate.ps1 @settings -Output "$root/$scenario/species"
    .\Simulate.ps1 @settings -Output "$root/$scenario/injector-first" -InjectorFirst
}
$paths = $origins | ForEach-Object { "$root/$_" }
python -B tools/evolution_persistence.py @paths --output "$root/analysis"
$defaults = $paths | ForEach-Object { "$_/species" }
python -B tools/evolution_injector_replay.py @defaults --workers 2 --output "$root/replay"
```

The [comparison](../tools/evolution_persistence.py) matches openings and run
seeds. Check protected attempts and the census through the common history.
At the first change of target between default and priority, the eligible pool,
selected species, patch, habitat, draw and displaced operation must still match.
Later budgets can differ with the communities. Unused early turns require
exhausted draws or targets. Keep worlds with no carriers.

- `worlds.csv` balances acquisitions plus armed daughters of armed parents,
  less losses on continuing IDs and disappearances. `pairs.csv` subtracts the
  baseline from each treatment within origin and seed.
- `carriers.csv` follows the acquisition behind each final carrier, including
  daughters born as the parent sheds its own injector. Reacquisition starts a
  new lineage. `old` counts acquisitions at least five censuses old including
  the acquisition census. `recent` covers the last two censuses. Count
  proposals on the carrier's own uninterrupted run, starting one turn
  after it gained or inherited the injector.
- `openings.csv` follows every opening carrier through eligibility, selection
  for a turn and actual target. `MutationProfiles[].InjectorRemovals` includes
  ordinary and targeted losses before the shortlist. Count each opening once
  at the furthest stage reached. `AdaptationTrials[].Barrier` identifies the
  range check or split reservation. A positive in-place gain can still lose
  to another design. A daughter without an injector leaves its parent's own
  status independent.

See [results and limitations](experimental/experiments/established_findings.md#injector-persistence-under-species-removal).

#### Interpreting catches across versions

From `Accounting.PredationVersion` 1 onward, each prey budget has a `Hunt` record.
Several budgets may share the parent's leaf. Match the prey outcome using
patch, `Prey` and `PreyFounder`. The biomass per prey is fixed at feeding
time, before a mutation can change the parent's phenotype. The report checks
exposure against opening count, bounds the recovered catch by demand in clade runs
and reconstructs the catch from handling demand in miche runs. It also checks
energy, shares, deaths and the resulting population.

`preyKilled` measures mean mortality from hunting across patches, including `founderKills`.
`injectorKills` counts lethal strikes and `unrecoveredPrey` measures the portion left
unclaimed, both in the same density units.
`sharedCatches` counts prey cohorts that fed more than one hunter cohort.
`preyEnergy` and `biomassEaten` sum the energy received and the recovered prey biomass.
`injectorEnergy` measures the portion attributed to lethal injections from P4 onward.
These are flows per generation, distinct from the surviving population.
A zero `predationSteps` count indicates that mortality observations are unavailable.

Versions 3–5 retain fractional exposure and catch. Versions 2–5 use a yield
of 0.96 per unit of recovered biomass for conventional catches. With
`MetabolicInjector`, each strike records the hunter-specific `Potential`,
realised `Energy` and used `Carbon` in whole-victim equivalents.
`Recovered` is the gross energy divided by the conventional price. Use it to
separate mixed awards. It can exceed the kill count. The report retains version
1's 0.32 for historical samples. `hunters` counts local cohorts with prey
awards. `majorityHunters` obtain at least half their energy from prey,
`viableHunters` receive positive prey energy and
`supportedHunters` can support their opening population on prey alone.

`ColonyTrials` counts proposed adhesion and size changes and those passing
their first pruning comparison. The other two counts describe complete
mutants differing in size or arrangement from their parent that reach the
patch test and win any leaf. Additional mutations and repeated proposals
mean the four counts describe different stages of the search. A leaf winner
must still pass admission and population competition.

### Migration and discovery profiling

`MigrationMs` sums time spent in wild migration steps inside `Seconds`. `DiscoveryMs`
times the world discovery update when results are applied, including draws, trials and
awards. It falls outside `Seconds`. Add only `DiscoveryMs / 1000` to `Seconds` to
include both phases. Compare worker totals separately from wall time.

- `Accounting.DispersalTrials` records individual screens. In clade flux, `Metabolic`
  retains the old pressure score for comparison. From M4 both this score and `Tolerance`
  are area-weighted means. The local clade budget determines
  support. Check actual transfers separately as a source can die before application.
- `Accounting.DiscoveryAwards` records the system (`System`), winning species (`ID`),
  candidate count (`Eligible`), wild reservation (`Reserved`) and player offer
  (`Offer`) for each award. The paired comparator checks awards and ignores both timers.

### Clade allocation profiling

The lab records `AllocationProfile` for the clade population step. Timings are elapsed
milliseconds for one world and generation. Summing across workers measures total work.
Generation zero has no profile. The paired comparator ignores these diagnostics and
`HabitatMs`, and still checks convergence iterations, water budgets, individual awards,
trial outcomes and mutation counts.

- `SetupMs` covers enumeration and the initial cell budgets. `PublishMs` covers recording
  accepted results. Both are outside `HabitatMs`.
- `OpeningWaterMs`, `OpeningAllocationMs`, `AdaptationMs`, `FounderMs` and `SolveMs` divide
  habitat time into provisional supply, initial allocation, comparing changes across a
  lineage's range, local founding and final settlement including any rejected splits.
  A survey without proposals skips the opening and selection phases.
- For detail within those phases, `BudgetMs` measures community budget construction,
  `PrimaryMs` includes resetting the allocation, `FoodMs` covers food competition and
  `MembershipMs` covers energy attribution and roles. `PreyMs` is part of `FoodMs`.
  Avoid adding these timers to the phase totals. Search has its own budget evaluations.
- `Budgets` counts local cell budgets, `Allocations` includes `SplitTrials`, and `Solves`
  counts world solutions including retries. `DailyFluxCalls` counts requests for a full
  water budget, including hypothetical first users. Phosphate refinements within a solve
  are separate from those requests.

### Food access and mutation profiling

Where `MutationProfiles` is present, `offered` sums source energy before
competition. `accessible` counts the share with at least one eligible consumer,
including the shared runoff ceiling where appropriate. `processable` also
applies the combined handling and uptake limits of the actual cohorts.
`awarded` reflects the final catch or allocation. These are per-step energy
units. The difference between accessible and processable can include prey
that hunters lack the capacity to handle. Mineral figures isolate chunks.

For [clade mutation search](experimental/systems/auto_evo.md#mutation-search), each occupied
patch reports `Attempts`, completed proposals in `Generated`, the sequence subsets
`CompositeAttempts` and `CompositeCandidates`, and the viable `Shortlisted` count.
`RepairAttempts` counts deficit goals and `RepairEvaluations` counts intermediate alternatives.
`Repairs` counts proposals that restored positive ATP and reproductive fitness before selection.
These proposals still compete for admission. The historical `Candidates` field counts variants
sent to miche pruning and stays zero for the JSON search. Compare `SearchMs` summed over
patches and divided by summed `Residents` to account for changing richness. Compare `Seconds`
separately for total Auto-Evo time. `HabitatMs` excludes search, even though the clade search
runs between the initial allocation and the final population calculation.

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

For [sessility](experimental/experiments/established_findings.md#evolution-of-sessility),
use `Species[].Activity` from the applied design. The current inherited threshold is
strictly below 40. Older histories without that field have unknown activity. Compare
the same positive-density wild ID across successive censuses to count switches.
For a new ID, use `Events[].Parent` and the preceding census to distinguish a
sessile daughter of an active clade from one that inherited sessility. A clade can
be sessile even if it has no adhesive pili or lives in open water.

### Resource competition

In miche runs from `Accounting.CompetitionVersion` 1 onward, `HoldsNiche` records whether
a cohort won any leaf in that patch. `Eligible` records actual access to food. In older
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
