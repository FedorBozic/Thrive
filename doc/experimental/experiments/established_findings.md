# Results worth retaining

These observations apply to the measured conditions. U3.1 used 480 historical runs (240 U2/U3 pairs)
and 239 additional headless Godot runs. The new runs covered 500 Myr without Heat, combined treatment,
migration and settling, 1× hydrogen. The comparison included seeds 101–112 and 2401–2412 with
51001–51024 added for open water. There were 2,629 new snapshots and 76,453 checked energy sources.

## Removing the shared transporter setting

On `codex/various-reconciliations` after `97f6ca21a`, start from the
[simplified protein budget](#protein-allocation-without-growth-and-nutrient-shares).
In a private copy, compare the original three biases with ammonia and phosphate
alone. Remove the third bias and its price from the mutation presets, keeping the
individual glucose, iron and sulfide curves at their middle settings. In both
cases use clade dynamics, combined treatment, seeds 101–112 and ten generations
in Default, PondOrigin, SunlitForager and SunlitRedox. The local results are in
`reports/lab/uptake-investigation/`. Each of the 48 pairs had identical opening
species and patches.

Although 17.6% of the original final cell density carried the shared adjustment,
removing it changed mean final density by −0.19% and species count by +0.10%.
No pair changed either measure by more than 10%. The largest density change was
9.6% in SunlitForager seed 108. Free glucose consumption matched in all pairs.
Total iron, sulfide and DOM consumption changed by −0.01%, −0.32% and −0.14%.
The [current implementation](../systems/metabolism.md#nutrient-transport)
retains the two independent nutrient adjustments. Older foraging trials used
the former third setting for iron and sulfide as well as free glucose.

After removing the shared setting from the editor and simulation, build
`b2006ea22bd5` reproduced the neutral diagnostic (`8e30cabb4484`) on seed 108
in all four starts. Density, richness, biomass, patch occupancy, player population
and resource totals matched at each generation from 0 to 10. The four replays
passed the accounting checks across 4,006 sources. See `reports/lab/remove-other/`.

Three additional diagnostic treatments replaced Traces and Peak with three
equal increases above neutral at 5 MP per step. At full investment each nutrient
reached twice the neutral rate at all concentrations before membrane crowding.
The charge was a fraction of the cell's own surface per fully upgraded nutrient.
Compare each row with the original three biases. The median uses the absolute
density change within pairs. The final three columns give pooled cell shares.

| Treatment | Mean density change | Median absolute change | Both at maximum | Membrane over capacity | Inherited Drift |
| --- | ---: | ---: | ---: | ---: | ---: |
| Original | — | — | — | 30.6% | 52.4% |
| 10% each | +4.55% | 32.2% | 81.8% | 63.1% | 83.6% |
| 20% each | −10.19% | 22.3% | 58.8% | 67.6% | 83.0% |
| 10% each, separate offers | −3.46% | 29.9% | 60.9% | 56.0% | 85.1% |

All three upgrade treatments kept mean richness within 1% of the original.
Even the separate offers still paired individual upgrades with Drift. These
trials cannot isolate its advantage from the mutation menu. The five treatments
passed the accounting checks across 269,964 sources. The ten-generation results
leave long-term evolution and live play open.

## Diminishing returns on nutrient capture

The following trials ran in a private build (`8eab71af362f`) after
[removing the shared setting](#removing-the-shared-transporter-setting).
The control used the former Traces and Peak sliders. The [subsequent implementation](#nutrient-capture-in-dilute-worlds)
adopted the dilute model. See `reports/lab/berg-purcell/Results.md` for the methods and histories.

[Berg and Purcell (1977)](https://www.sciencedirect.com/science/article/pii/S0006349577855446)
give a capture fraction near `Ns / (Ns + πR)` for N small absorbing sites of radius s
on a sphere of radius R. This gives diminishing returns with site count. The diffusion
ceiling `4πDRC` is linear in concentration C, so the fractional gain alone is the same
in dilute and rich water. With finite processing time, extra complete transporters
can also raise saturated throughput
([Handy and Lawley, 2021](https://pmc.ncbi.nlm.nih.gov/articles/PMC8390789/)).

Both trials held each solute's downstream capacity fixed. Assume the starting cell
captures half the molecules reaching the sphere and each step adds the starting
number of capture sites. At level n from 0 to 3 the relative dilute slope is
`F = 1 + n / (n + 2)`. The broad model replaces K by K/F. The dilute model
diverts a fraction `(F − 1) / 9` of capacity to sites with half-saturation K/10,
giving the neutral rate times `1 + (F − 1) / (1 + 10C/K)`. These are design
assumptions. Each step costs 5 MP and 1/30 of the cell's surface. Four independent
one-step mutations replace the preset combinations with Drift.

We reused the 48 neutral controls above and ran 96 matched worlds to generation 10.
All 105,729 new sources passed the accounting checks. Shares use pooled final cell
density. The median uses the absolute percentage change in each pair.

| Trial | Mean density change | Median absolute change | Mean richness change | Any upgrade | Either at maximum | Membrane over capacity |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Broad | −10.75% | 29.7% | −0.68% | 74.6% | 1.18% | 35.7% |
| Dilute | −4.99% | 30.0% | +0.88% | 40.7% | 0.04% | 31.9% |

Maximum investment was rare with the dilute curve. Final density still differed
by more than 10% in 38 of 48 pairs. Mutation offers also changed
against the control, so the curve alone cannot explain these differences.
No sampled resident habitat had mean ammonia or phosphate at or below 0.1K.
Local depletion can still expose cells to lower concentrations. At black smokers
the estimated mean benefit of full capture at fixed crowding was 0.27% for ammonia
and 7.47% for phosphate, weighted by opening cell density and habitat area.

A separate diagnostic (`91a0ad20f057`, Default seed 101, generation 1) used the
ancestor's body costs and ATP surplus with passive exposure. With 20% free surface,
full investment increased predicted reproduction by 27.7% for uniform 0.8 µM ammonia
and 34.5% for uniform 0.008 µM phosphate. Putting the same amount in 1% of the water
gave gains below 0.6%. Starting with a full membrane turned those gains into losses
of about 8.2%. These are single-cell forecasts with the other nutrient abundant.
They leave evolutionary success in genuinely dilute habitats and live play open.

## Nutrient capture in dilute worlds

After `dac025abd` on `codex/various-reconciliations` the [implemented capture levels](../systems/metabolism.md#nutrient-transport)
replace the signed Traces and Peak controls. The comparison used clade dynamics,
combined treatment and ten generations with Godot 4.8 .NET and .NET SDK 11.0.101.
Compare six seeds (101–106) in Default and SunlitForager under each source profile.
In private copies, scale the biome ammonia inputs to 0.5% of normal, phosphate inputs
to 1%, or both. Let connected water equilibrate and evolve normally. The game retains
its usual environmental inputs. Each pair matched in initial species, player and patches.
Local histories and scripts are in `reports/lab/dilute-capture/`.

Each row covers the same 12 seed and start combinations. Shares refer to final cell
density carrying one or more upgrades of the named nutrient. A cell can carry both.
The density change compares the two models at the same nutrient supply.

| Inputs | Ammonia capture | Phosphate capture | Old mean density | New mean density | Change |
| --- | ---: | ---: | ---: | ---: | ---: |
| Normal | 15.0% | 18.8% | 33.537 | 28.340 | −15.5% |
| Low ammonia | 81.3% | 8.4% | 2.052 | 2.308 | +12.5% |
| Low phosphate | 25.0% | 87.4% | 3.261 | 2.474 | −24.1% |
| Both low | 73.0% | 65.8% | 0.462 | 0.401 | −13.3% |

Across generations 1–10, 96.9% of opening resident density in low-ammonia worlds
experienced habitat means at or below 0.8 µM ammonia. For low phosphate, 91.2%
experienced means at or below 0.008 µM phosphate. With both inputs reduced the
respective shares were 99.4% and 97.6%. Weight residents by habitat area and
exclude new founders. Local plumes and prior uptake can change actual exposure.

Adding PondOrigin and SunlitRedox to the normal panel brings it to 24 pairs,
with mean final density −3.65%, mean richness +1.89% and median absolute paired
density change 29.7%. Only 0.08% of final cell density reached either maximum.
The aggregate conceals shifts between starts. Across all four input profiles the
60 pairs passed the accounting checks on 115,321 sources.

Eight of 12 low-phosphate pairs lost density. In 12 extra diagnostic worlds, removing
only the membrane cost lowered the over-capacity share from 68.2% to 63.0% and
changed mean final density from 2.474 to 2.434. The 9,534 additional sources passed
the same checks. This gives little evidence that reducing the membrane cost alone
would recover the former density. The relative effects of weaker dilute uptake,
the changed mutation offers and later community turnover remain open.

## Shared protein capacity

On `codex/various-reconciliations` after `9c053c0fa`, compare the Exoenzymes card with
the former metabolic share (`452b1a7be7f4`) against [one protein capacity](../systems/metabolism.md#nutrient-transport)
(`c559dd0e2a85`). Both dials now add their percentage points to the Proteins ring.
Crowding alone sets the capacity penalty. The prices, uptake curves, ATP costs and
mutation proposals stayed the same.

Run ten generations under clade dynamics and combined treatment with Godot 4.8 .NET
and .NET SDK 11.0.101. Use seeds 101–106 for all starts. Extend PondOrigin and
SunlitRedox to seed 118 after seeing the two largest shifts in the first six pairs.
The extension rebuilt the prior code in a private copy (`801fd215443f`). Replaying
SunlitRedox seed 101 there reproduced all species, patches and accounting records
after ignoring search times and the order of transfers.

Each entry gives previous → shared capacity at generation ten. Density in cells/µL and
species counts are means across worlds. The last column gives the share of total
cell density carrying hydrolases, pooled across worlds.

| Start | Pairs | Density | Species | POM digestion |
| --- | ---: | ---: | ---: | ---: |
| Default | 6 | 26.02 → 27.36 | 29.17 → 27.67 | 44.1% → 48.7% |
| PondOrigin | 18 | 34.64 → 36.67 | 38.17 → 36.67 | 24.7% → 36.7% |
| SunlitForager | 6 | 30.66 → 29.88 | 40.17 → 42.17 | 88.2% → 98.1% |
| SunlitRedox | 18 | 45.59 → 38.80 | 56.67 → 55.50 | 73.9% → 86.8% |
| NoUptake | 6 | 26.58 → 26.58 | 21.17 → 21.17 | 0% → 0% |

SunlitRedox density fell in the first six pairs and in six of the next twelve.
The mean change was −14.9% across 18 pairs. PondOrigin rose 5.9% overall despite
declines in eight pairs. Greater prevalence of hydrolases did not imply proportional
gains in captured POM. Mean cumulative capture rose 4.6% in SunlitRedox and 3.5% in
PondOrigin. Whether this advantage persists over longer histories is open.

The NoUptake control reproduced species and patch states across all 60 generation
comparisons. The 54 pairs passed the lab's accounting checks on 127,936 sources.
Local histories and per-seed comparisons are in `reports/lab/one-protein-ring/`.

## Protein allocation without growth and nutrient shares

Compared the previous [fixed nutrient transport](#fixed-nutrient-transport) build
(`2dbc14abe239`) with the [simplified protein budget](../systems/metabolism.md#nutrient-transport)
on `codex/various-reconciliations` after `97f6ca21a` (`114f84621e17`). The earlier histories
are in `reports/lab/fixed-nutrient-transport/fixed/`. The new runs and per-seed comparison
are in `reports/lab/protein-allocation/`. Both used Godot 4.8 .NET, .NET SDK 11.0.101,
clade dynamics, combined treatment and seeds 101–103. The 15 starting species across
12 pairs matched in population, form, volume, systems and construction costs.

Each pair gives previous → simplified. Density and richness are means at generation
ten. Crowded counts living bacterial species exceeding membrane capacity at that point.
DOM consumption sums withdrawals over ten generations and three seeds.

| Scenario | Cells/µL | Species | Crowded | DOM consumed |
| --- | ---: | ---: | ---: | ---: |
| Default | 41.06 → 26.39 | 32.0 → 31.3 | 41 → 22 | 1,698.57 → 2,385.29 |
| PondOrigin | 14.89 → 15.11 | 30.7 → 32.3 | 27 → 10 | 46.95 → 25.31 |
| SunlitForager | 35.83 → 30.80 | 50.3 → 45.0 | 45 → 22 | 830.38 → 1,057.45 |
| NoUptake | 18.41 → 21.22 | 22.7 → 22.7 | 25 → 20 | 0 → 0 |

Removing the general membrane reservation reduced the frequency of crowding from
485/1,577 to 264/1,539 living bacterial observations over generations 1–10. All new
observations matched the 75–100% metabolic budget and the capacity limits. Both runs
passed the accounting checks across 25,145 sources. Default density declined on all
three seeds, especially seed 102 (46.95 → 14.30 cells/µL). Changing the mutation
choices also changes subsequent lineages. These short runs cannot isolate which
change explains that decline.

In seed 101 Calibration, all 1,696 paired trials and the 216 invasion rounds matched
after excluding the retired allocation field. High organic investment became more
viable. In the Producer culture, a solitary strain allocating 15% to organic uptake
finished round 24 at 111.7 cells/µL, up from zero. Under a steady particle supply
(Snow), a solitary strain allocating 5% to uptake and 10% to hydrolases finished
at 113.93 cells/µL, also up from zero.

## Fixed nutrient transport

Compared `ac732d3b1` (lab build `e938e28fc2bf`) with the previous fixed 20% nutrient transport model
on `codex/various-reconciliations` (`2dbc14abe239`). Used Godot 4.8 .NET, .NET SDK 11.0.101,
combined treatment, clade dynamics and seeds 101–103. The 12 pairs had identical starting
species. Local histories and per-seed comparisons are under `reports/lab/fixed-nutrient-transport/`.

Each pair gives variable → fixed allocation. Density and richness are means at generation
ten. The DOM column sums patch withdrawals over ten generations and three seeds.
The last column counts living bacterial species outside 20% in the original runs at
generation ten.

| Scenario | Cells/µL | Species | DOM consumed | Outside 20% |
| --- | ---: | ---: | ---: | ---: |
| Default | 32.41 → 41.06 | 35.7 → 32.0 | 1,892.84 → 1,698.57 | 5/107 |
| PondOrigin | 10.07 → 14.89 | 26.0 → 30.7 | 245.14 → 46.95 | 13/78 |
| SunlitForager | 35.89 → 35.83 | 52.7 → 50.3 | 970.30 → 830.38 | 10/158 |
| NoUptake | 16.95 → 18.41 | 21.7 → 22.7 | 0 → 0 | 2/65 |

Of 408 baseline species, 378 retained 20%, eight used 15%, twenty used 25% and two
used 30%. All 407 species in the revised runs had 20%. Across generations 1–10,
membrane crowding reduced uptake in 485 of 1,577 living bacterial observations in
the revised runs. Uptake and metabolism matched the protein and space budgets in both
builds. The organic uptake control recorded no importers or DOM consumption.

PondOrigin had the largest exposure to the old trait. Strains outside 20% accounted
for 33% of its pooled final density. Its drop in DOM use came from seeds 102 and 103
(119.28 → 26.24 and 118.21 → 12.13). Seed 101 rose from 7.66 to 8.58. Removing
mutation choices changes the search even when all surviving strains retain 20%.
These three seeds per scenario cannot establish a lasting density or diversity effect.

The lab checked 24,127 sources. In Default seed 101 at generation nine, four
reconstructed catches exceeded exposed prey by at most 1.11 × 10⁻⁸ cells/µL.
The report now applies the simulation's exposure cap within single-precision rounding
of ordinary awards. Rechecking the saved observations left no accounting errors.
Calibration seed 101 completed 1,696 paired trials and 18 reciprocal invasion cultures.

## Shared intracellular carbon

Compared `f0126a509` (lab build `67546b273e50`) with the [organic import model](../systems/auto_evo.md#organic-import)
on `codex/organic-carbon` (`f9ccaea9fa0c`). Used Godot 4.8 .NET, .NET SDK 11.0.101,
clade dynamics, combined treatment and seeds 101–103. Each of the four scenarios ran
for six generations per seed and build. The local histories are under
`reports/lab/organic-carbon/{baseline,matched}`. The earlier `candidate` directory
contains a discarded trial that applied a daily limit to the free glucose award twice
and omitted unpriced stock from mutation search.

Each pair below gives baseline → shared carbon. Density and richness are arithmetic means
at generation six. DOM consumption sums patch biomass withdrawals over all six generations
and three seeds. The last column divides the sum of DOM awards by all awarded population
energy over the same interval. It excludes particle awards from the numerator.

| Scenario | Cells/µL | Species | DOM consumed | DOM share |
| --- | ---: | ---: | ---: | ---: |
| Default | 12.85 → 19.50 | 12.0 → 11.3 | 534.23 → 443.18 | 3.30% → 15.09% |
| PondOrigin | 1.36 → 1.25 | 10.7 → 9.7 | 337.44 → 52.25 | 7.65% → 7.37% |
| SunlitForager | 8.52 → 6.93 | 24.7 → 17.3 | 316.92 → 170.84 | 5.13% → 18.67% |
| NoUptake | 12.91 → 12.91 | 8.0 → 8.0 | 0 → 0 | 0% → 0% |

The no-uptake control reproduced species, patches, outcomes and reservoir balances at
every generation after excluding a new storage observation. All 647 funded local consumer
records passed the combined capacity check. Of those, 305 used multiple imported sources.
The lab reported zero accounting errors in both arms.

DOM supported more population per unit consumed in all three enabled scenarios. The
Default density increase depended strongly on seed 101 (7.82 → 24.30 cells/µL).
SunlitForager lost richness despite a larger DOM share. These are short runs with
three seeds. They do not establish a long-run biodiversity effect or measure how
often a swimming player encounters a plume.

## Injector search after separation and bank turns

**Godot 4.8 .NET on codex/predation-motility after bc78bb314.** The
[version 8 replay](../../evolution_lab.md#replaying-sustained-injector-search)
compared the [updated search model](../systems/auto_evo.md#contractile-injector)
with version 7 on 1,152 recorded biome encounters (36 paired offsets,
seeds 213–248) and 1,728 wider seafloor encounters (113–148).
The [timing diagnostic](#sustained-injector-search) on these encounters
informed both changes. Each row below uses 36 trials of a swimming
hunter against one prey. Late first hits are counted after 20 seconds.
Kills use the actual hunter-seconds through death or timeout.

| Habitat | Prey | Late hits live / v7 / v8 | Live kills | v7 kills | v8 kills |
| --- | --- | ---: | ---: | ---: | ---: |
| Estuary 3 | Crawler | 1 / 6.06 / 2.92 | 3 | 4.38 | 2.75 |
| Coastal 4 | Crawler | 3 / 4.94 / 1.52 | 0 | 2.94 | 1.34 |
| Estuary 3 | Swimmer | 3 / 3.41 / 2.89 | 5 | 3.58 | 3.19 |
| Coastal 4 | Swimmer | 1 / 3.83 / 1.43 | 0 | 3.69 | 1.98 |
| Tidepool 0.8 | Swimmer | 8 / 2.31 / 5.74 | 14 | 7.23 | 11.92 |
| Tidepool 0 | Swimmer | 5 / 2.38 / 5.92 | 12 | 8.18 | 13.27 |
| Tidepool 0.8 | Crawler | 5 / 4.74 / 4.74 | 24 | 16.00 | 16.00 |
| Tidepool 0 | Crawler | 5 / 5.39 / 5.39 | 22 | 21.60 | 21.60 |

**Strong currents.** Across the estuary and coast the crawler forecast
fell from 10.99 to 4.43 late first hits against four observed, and
from 7.33 to 4.09 kills against three. Swimming prey gave 4.32 late
first hits against four and 5.17 kills against five. Pooling masks
errors in opposite directions. The estuary swimmer kill estimate
worsened. There were eight early first hits there against 5.09
forecast. Neither type of prey died on the coast.

**Banks.** With moving water, the estimate for late kills of swimmers
after allowing time for follow-up strikes rose from 1.46 to 3.36
against four. In still water the daily forecast now overshoots by
1.27 kills. Both tidepool crawler controls matched version 7 exactly.

**Controls and uncertainty.** Only six of the 32 conditions changed.
The fixed seafloor matched through strength four. Mean absolute error
in kills per hunter-day across the six equally weighted native biomes
fell from 0.095 to 0.082 for crawlers and 0.085 to 0.052 for swimmers.
The middle 95% of improvements on 5,000 paired offset resamples was
−0.001 to 0.015 for crawlers and −0.014 to 0.036 for swimmers.
Both ranges include zero. Each pair had one available target on a
single map. The effect of replacement prey remains uncertain.

All 48 wider seafloor forecasts, 72 foraging cases, 756 community
attacks and 70 engulfment controls matched. The single-site replay
reconstructed the C# schedules with 25 damage before protection,
12.5 when protected and 0.25 ATP per ordinary strike. More frequent
attacks on tidepool swimmers raised reassembly spending from 0.161
to 0.265 ATP per hunter-day at strength 0.8. The hunter's remaining
ATP still limits propulsion.

## Sustained injector search

**Offline diagnostic on codex/predation-motility after bc78bb314.** The
[search analysis](../../evolution_lab.md#diagnosing-sustained-injector-search)
reuses the unchanged [version 7 forecasts](#injector-pursuit-with-banks-and-changing-protection),
1,152 biome encounters (seeds 213–248) and 216 wider seafloor controls
(113–148, glucose, still and ATP refill). One swimming injector hunter
faced one crawler or swimmer. Each pair started with a ready weapon
and ended at death or 60 seconds. There was no prey replacement.

The first 20 seconds include both the opening and ordinary search.
After that, count only first strikes on previously unhit prey. For each
window, compare live first hits with the forecast on the actual time
spent waiting. The last two columns compare live kills with the daily
forecast over observed hunter-seconds. The final column scales only
the search contribution throughout the day using the late hit ratio
from that row. This is a sensitivity calculation on the same data.

| Habitat and strength | Prey | Early live / forecast | Late live / forecast | Kills live / forecast | Scaled kills |
| --- | --- | ---: | ---: | ---: | ---: |
| Estuary 3 and coast 4 | Crawler | 8 / 12.38 | 4 / 10.99 | 3 / 7.33 | 3.65 |
| Seafloor 3 and 4 | Crawler | 15 / 14.31 | 1 / 10.05 | 7 / 7.46 | 2.40 |
| Estuary 3 and coast 4 | Swimmer | 13 / 10.72 | 4 / 7.23 | 5 / 7.27 | 4.89 |
| Seafloor 3 and 4 | Swimmer | 13 / 10.67 | 7 / 6.98 | 9 / 6.91 | 6.93 |
| Tidepool 0.8 | Swimmer | 13 / 9.80 | 8 / 2.31 | 14 / 7.23 | 14.90 |
| Tidepool 0 | Swimmer | 15 / 10.28 | 5 / 2.38 | 12 / 8.18 | 11.99 |
| Tidepool 0.8 | Crawler | 20 / 21.83 | 5 / 4.74 | 24 / 16.00 | 16.41 |
| Tidepool 0 | Crawler | 18 / 25.61 | 5 / 5.39 | 22 / 21.60 | 20.95 |

**Strong currents.** Of 64 crawlers still unhit at 20 seconds across
the estuary and coast, only four took a later hit. All four survived.
The late shortfall of seven first hits accounts for 61.5% of the total
first-hit excess. The middle 95% of paired offset resamples gave
2.3–11.0 fewer late hits than expected. Starting the comparison at
30 seconds still gives three hits against 8.2. Among the 60 misses,
median time outside the moving sample was 55.2 seconds. Restricting
search to time inside would give at most 1.83 late hits. Three of
the four late hits demonstrably followed time outside the sample.
Applying the observed 0.36× search ratio to the matched seafloor
would reduce 7.46 forecast kills to 3.92 against seven live. On the
older seafloor ATP-refill control, crawlers took no late first hits
against 8.25 expected, yet the daily forecast gave 13.30 kills against
13 live. These single pairs cannot measure arrivals of other prey.

**Tidepool swimmers.** Eight of the 23 swimmers unhit at 20 seconds
took a later hit. Four died. The 5.69 excess late hits explain 64% of
the total first-hit deficit. The paired difference in late residuals
from the seafloor at 0.8 was 7.08 hits (middle 95% 1.07–13.45).
After 30 seconds there were still five hits against 1.62. Giving
each of the 23 pairs the ready search rate and allowing time to
finish the attack predicts 1.46 late kills. Substituting actual
first-hit times gives 4.33. The observed 3.47× ratio would give
16.51 kills against 12 in still water and 31.27 against 24 for
crawlers in moving water. It does not transfer across the pool.

**Tidepool crawlers.** Three of five late hits landed by 21 seconds.
After 25 seconds there were two against 4.09 expected. Every late
first hit led to death against 3.72 predicted given the times. Across
all 25 first hits, the average forecast fatality gives 19.58 kills
against 24. There is little support here for faster sustained crawler
search.

**Trial restarts.** The 36 moving tidepool trials against crawlers
lasted 22.5 hunter-days. The daily schedule fits 20.42 attack starts
over that time. Allowing a fresh opening in every trial, charging its
time and leaving search unchanged raises predicted kills from 16.00
to 20.02. In still tidepools it overshoots, raising 21.60 to 27.80
against 22. For swimming prey in moving tidepools the change is smaller
(7.23 to 8.09), as it is for crawlers in strong currents (7.33 to 7.38).
The choice of clock matters when successful encounters end quickly.
These are separate sensitivities and their effects cannot be added.

## Injector pursuit with banks and changing protection

**Godot 4.8 .NET on codex/predation-motility after bc78bb314.** The
[version 7 replay](../../evolution_lab.md#replaying-injector-pursuit-by-habitat)
compares the [updated schedule](../systems/auto_evo.md#contractile-injector)
with version 6 on the same 1,152 biome encounters and 1,728 wider
seafloor starts. Each row uses 36 paired offsets with a single swimming
hunter. Predictions are expected kills over the actual hunter-seconds.
These encounters informed the model, including the choice to require
alignment for returns at a bank. They measure calibration on one map.

| Habitat | Current | Prey | Live kills | Version 6 | Version 7 |
| --- | ---: | --- | ---: | ---: | ---: |
| Estuary | 3 | Crawler | 3 | 5.42 | 4.38 |
| Coastal | 4 | Crawler | 0 | 4.00 | 2.94 |
| Seafloor | 3 | Crawler | 5 | 5.20 | 4.42 |
| Seafloor | 4 | Crawler | 2 | 3.91 | 3.05 |
| Vents | 0.8 | Crawler | 15 | 13.97 | 14.46 |
| Tidepool | 0.8 | Crawler | 24 | 9.63 | 16.00 |
| Tidepool | 0 | Crawler | 22 | 14.46 | 21.60 |
| Tidepool | 0.8 | Swimmer | 14 | 3.27 | 7.23 |
| Tidepool | 0 | Swimmer | 12 | 3.65 | 8.18 |

**Strong currents.** In the estuary and on the coast, expected first
hits on crawlers in the first 20 seconds fell from 14.74 to 12.38,
against eight observed. Including later search gives 23.37 first hits
against 12. Applying the revised fatality to those 12 gives 4.01 kills
against three. On the fixed seafloor at the same strengths the early
forecast remains 14.31 against 15. Crawler reattachment still changes
follow-ups there and worsens the kill estimate at strength three.

**Banks.** At native tidepool strength the first-hit estimate rose
from 19.6 to 26.6 against 25 for crawlers. Given the actual first
hits the revised forecast gives 19.6 kills against 24. In still water
the close kill estimate masks 31 forecast first hits against 23.
For swimmers at native strength it predicts 12.1 first hits against
21, but 13.0 second hits given those 21 against 14 live. The traces
cannot isolate bank geometry from placement and water motion.

**Controls.** Averaging the six native biomes equally, mean absolute
error in kills per hunter-day fell from 0.161 to 0.095 for crawlers
and 0.107 to 0.085 for swimmers. Only tidepools changed for swimming
prey. Across 16 wider seafloor pairs, errors went from 0.0564 to
0.0547 on glucose, 0.1125 to 0.1123 with extra ATP and 0.0547 to
0.0546 in still water. Ready search matched at equal motor power.
Reassembly remained 0.25 ATP per ordinary shot. Only the 36 ground
injector allocations against crawlers changed among 756 community
cases. The swimming hunter still beat all crawler hunters in 36 of
36 comparisons. All 72 foraging and 70 engulfment controls matched.

## Crawler pursuit in strong currents and tidepools

**Diagnostic on codex/predation-motility after bc78bb314.** The
[habitat analysis](../../evolution_lab.md#diagnosing-injector-pursuit-by-habitat)
uses all 1,152 [recorded encounters](#injector-current-strength-across-biomes)
and the unchanged [version 6 forecasts](#anchored-targets-and-atp-limited-recovery).
All 32 conditions were complete. Each row below uses the same 36 offsets
and AI seeds 213–248, one swimming injector hunter and one crawler.
Predictions are daily kills multiplied by actual observed hunter-days.
The last column instead applies forecast fatality to the observed first hits.

| Habitat | Strength | Armed | Reached | First hit | Second hit | Kills | Forecast | Given first hits |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Estuary | 3 | 19 | 7 | 7 | 7 | 3 | 5.4 | 2.9 |
| Coastal | 4 | 18 | 5 | 5 | 4 | 0 | 4.0 | 2.0 |
| Seafloor | 3 | 21 | 15 | 8 | 6 | 5 | 5.2 | 3.3 |
| Seafloor | 4 | 21 | 12 | 8 | 5 | 2 | 3.9 | 3.1 |
| Tidepool | 0.8 | 25 | 25 | 25 | 25 | 24 | 9.6 | 15.1 |
| Seafloor | 0.8 | 19 | 18 | 18 | 18 | 14 | 11.8 | 10.9 |
| Vents | 0.8 | 20 | 19 | 19 | 18 | 15 | 14.0 | 13.4 |

**Closing in strong currents.** With current impulses disabled in the
estuary and on the coast, hunters armed in 40 of 72 trials and struck
in all 40. With native currents they armed in 37, but 25 never reached
the target. Even among the 22 starts inside the selection radius, all
22 armed and only seven hit. During armed pursuit before the first shot,
path speed changed from 8.50 to 7.81 world units/s while net closing
speed fell from 7.12 to 3.59. The 25 failed approaches had a median
1.3 seconds of armed pursuit and 52.9 seconds outside the 95 × 95 sample.
Every target that came within reach took a hit. The fixed seafloor at
the same strengths had 11 trials reaching the target without firing.
The different current patterns matter when interpreting a speed multiplier.

**Remaining exposure.** Integrating ready search until the first strike
or timeout gives 14.7 expected first hits in the first 20 seconds
and 11.0 later against eight and four observed in the two strong biomes.
The target spent 87–89% of the wait outside the moving sample. Keeping
the opening term and counting search only inside gives 10.7–11.1 total
against 12 observed. That shortcut misses the split by starting distance.
It predicts only 1.5–1.8 hits among initially distant targets against
five live. It also underestimates the fixed seafloor at these strengths
(11.2–11.6 against 16). A local pair can separate for the rest of the
trial. The population forecast can meet other prey. These counts do
not establish a patch-wide penalty on search.

**Tidepool approaches.** Compared with the seafloor at 0.8, ten offsets
gained a kill and none lost one. In eight of these the seafloor hunter
never hit. In two it hit but failed to finish. The middle 95% of paired
offset resamples gave five to 16 additional kills. Among the 25 starts
outside selection range the tidepool had 14 first hits against eight
on the seafloor. Before first hits or timeout, crawlers spent 55–58%
of the wait outside the sample versus 77–79% on the seafloor. Closing
speeds were similar (6.83 and 6.87). Swimming prey also suffered more
kills in the tidepool (14 versus four). With impulses disabled, kills
were 22 versus 18 for crawlers and 12 versus five for swimmers.
These differences are consistent with confinement by the
[banks](../systems/environmental_graphics.md#tide-pool-maze). Placement
moved 32 tidepool pairs together to avoid walls. Only four shared the
same absolute centre with the seafloor. Terrain, placement and the
current pattern cannot be isolated from these recordings.

**Protection during pursuit.** Version 6 chooses one posture for the
entire attack. Substituting the measured 61% protected time for the
assumed 90% raises the tidepool forecast from 9.6 to 11.6 kills.
HP before hit two indicates 20 protected first hits out of 25.
In six of those 20, kills would have been impossible at 12.5 damage
for every remaining strike, even without further healing. This implies
loss of protection assuming injector damage alone. No such transitions
were required on the seafloor at 0.8. Starting from the actual second
hit time and HP, the scheduler gives 16.9 tidepool kills if protected
from then on and 23.1 if free, against 24 live. The same protected
calculation gives 4.2 in the estuary and on the coast against three live.
These are conditional diagnostics. The traces omit later strike times,
posture at impact and wall collisions.

## Anchored targets and ATP-limited recovery

**Godot 4.8 .NET on codex/predation-motility after bc78bb314.** The
[version 6 replay](../../evolution_lab.md#replaying-anchored-targets-and-atp-limited-recovery)
compares [both schedules](../systems/auto_evo.md#contractile-injector)
on the same 1,152 [biome trials](#injector-current-strength-across-biomes)
and 1,728 wider seafloor encounters. These observations informed the
changes. No live encounters were rerun. The replay completed all cases.

Use the single-flagellum hunter on glucose. Each row gives kills per
60 observed hunter-seconds at native current strength, before population
allocation. Seeds 213–248 give 36 trials per biome and prey design.

| Biome | Swimmer live | Previous | Revised | Crawler live | Previous | Revised |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Cave | 0.185 | 0.027 | 0.112 | 0.421 | 0.479 | 0.479 |
| Vents | 0.057 | 0.027 | 0.111 | 0.557 | 0.519 | 0.519 |
| Tidepool | 0.476 | 0.027 | 0.111 | 1.065 | 0.427 | 0.427 |
| Seafloor | 0.118 | 0.027 | 0.109 | 0.299 | 0.347 | 0.347 |
| Estuary | 0.146 | 0.026 | 0.105 | 0.088 | 0.252 | 0.159 |
| Coastal | 0 | 0.025 | 0.102 | 0 | 0.213 | 0.111 |

Across the six equally weighted biomes, mean absolute error fell from
0.145 to 0.107 for swimmers and from 0.193 to 0.161 for crawlers. Median
absolute errors fell from 0.106 to 0.063 and from 0.111 to 0.065.
The middle 95% of paired offset resamples gave improvements of −0.014
to 0.056 for swimmers and 0.012 to 0.032 for crawlers. The swimming
result is sensitive to starting positions. Errors grew against swimmers
on the coast and at the vents. Both prey remain underestimated in the tidepool.

**Strong currents.** In the estuary and coastal trials against crawlers
the forecast for first hits in the opening 20 seconds fell from 31.8 to
14.7 against eight live. Over the observed trial time, predicted kills
fell from 16.2 to 9.4 against three live. On the fixed seafloor at
strengths three and four, predicted rates also fell to 0.159 and 0.111
against 0.153 and 0.057 live. At or below 1.5 all crawler forecasts matched
the previous version. The extra loss during approach explains part of
the discrepancy. The model still overestimates contact in strong currents.

**Returning to swimmers.** The six native forecasts rose from 5.3 to
21.8 kills over the observed time against 31 live. Given the 69 observed
first hits, predicted second hits rose from 9.8 to 28.4 against 31 live.
The previous schedule expected 6.9 kills given those starts. Holding the
revised movement and return estimates fixed but assuming enough ATP for
every prey to heal gives 15.4 kills. Applying the ATP threshold gives
28.4. The test swimmer's 0.75 ATP capacity leaves 0.075 above the lower
threshold, exhausted in about 0.19 seconds at the requested shortfall
of 0.4 ATP/s. This estimates eligibility for recovery. The live recordings
do not measure ATP at each healing decision.

**Earlier seafloor trials.** For seeds 113–148, mean absolute error over
the 16 pairs fell from 0.0601 to 0.0547 in still water but rose from
0.0551 to 0.0564 in currents. The earlier swimmer pair had two kills
in currents, or 0.057 per day, below the revised forecast of 0.109.
Pooling both sets of offsets by elapsed time gives 0.087 live in currents
and 0.153 live in still water against 0.109 and 0.114 forecast.

**Controls.** All 16 ATP-refill forecasts, 72 food cases, 648 ordinary
attack cases, 108 fully funded injector allocations, 16 engulfment pairs
and 54 density forecasts matched the previous version. The replay checked
25 damage before protection, 12.5 when protected, a 2.5 second cycle and
0.25 ATP per shot. Shot frequency can change total spending.

## Injector current strength across biomes

**Godot 4.8 .NET on codex/predation-motility after bc78bb314.** The
[biome comparison](../../evolution_lab.md#injector-current-strength-across-biomes)
tested the unchanged [version 5 forecast](#first-pass-and-current-dependent-pursuit).
One swimming hunter with a front injector faced one swimmer or one crawler,
on glucose. All 1,152 encounters completed. There were no hunter deaths or
other causes of prey death. Each condition used the same 36 fresh offsets,
seeds 213–248. Both cells started outside striking range. Each encounter
ended at death or 60 seconds without replacement.

The table gives live kills per 60 observed hunter-seconds with current
impulses off and at native strength. The forecast uses native strength
before prey allocation. A rate can exceed one when successful trials end
early. Parentheses give actual native kills out of 36.

| Biome | Strength | Swimmer off | Swimmer live | Forecast | Crawler off | Crawler live | Forecast |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Cave | 0.5 | 0.151 | 0.185 (6) | 0.027 | 0.709 | 0.421 (12) | 0.479 |
| Vents | 0.8 | 0.119 | 0.057 (2) | 0.027 | 0.734 | 0.557 (15) | 0.519 |
| Tidepool | 0.8 | 0.375 | 0.476 (14) | 0.027 | 0.974 | 1.065 (24) | 0.427 |
| Seafloor | 1.5 | 0.151 | 0.118 (4) | 0.027 | 0.709 | 0.299 (9) | 0.347 |
| Estuary | 3 | 0.151 | 0.146 (5) | 0.026 | 0.709 | 0.088 (3) | 0.252 |
| Coastal | 4 | 0.151 | 0 (0) | 0.025 | 0.709 | 0 (0) | 0.213 |

Across the six biomes the median change from suppressed to native currents
was −0.349 kills/day against crawlers (forecast −0.253) and −0.019 against
swimmers (forecast −0.001).

**Does scaling help?** Give each of the five biomes outside the seafloor
equal weight. Compared with setting strength to 1.5 in each forecast,
using native strength reduced mean absolute error for crawlers from
0.300 to 0.222 kills/day. The reduction was 0.023–0.102 in the middle
95% of paired offset resamples. For swimmers the gain was only 0.0005
at an error of 0.156. These ranges describe starting positions within
one world. They do not measure uncertainty across worlds or habitats.

**Fixed seafloor.** Keep the same terrain and current pattern and vary
only the impulse multiplier on both bodies. The forecast follows the
direction of the crawler response. It misses much of the loss at high
strength. Swimmer kills changed little over this range.

| Strength | Swimmer live | Forecast | Crawler live | Forecast | Crawler first hits | Crawler kills |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 0 | 0.151 | 0.028 | 0.709 | 0.640 | 20 | 18 |
| 0.5 | 0.152 | 0.027 | 0.515 | 0.479 | 20 | 14 |
| 0.8 | 0.120 | 0.027 | 0.507 | 0.427 | 18 | 14 |
| 1.5 | 0.118 | 0.027 | 0.299 | 0.347 | 18 | 9 |
| 3 | 0.120 | 0.026 | 0.153 | 0.252 | 8 | 5 |
| 4 | 0.150 | 0.025 | 0.057 | 0.213 | 8 | 2 |

**Crawlers in strong currents.** On the seafloor, 17 offsets lost a kill
and one gained a kill between zero and four. The change was −0.652
kills/day (paired range −1.038 to −0.355) against −0.427 forecast.
In the native estuary and coastal encounters the hunter landed just 12
first hits in 72 starts, eight in the first 20 seconds. The range and
waiting-time diagnostic expected 31.8 early first hits. The prey spent
82% and 87% of observed time outside the hunter's 95 × 95 sample.
Over the observed hunter time Auto-Evo predicted 16.2 kills against
three live. Applying its fatality per attack to the 12 actual first
hits gives 4.1. Most of the excess precedes the first strike.

**Swimming prey.** Across native strengths there were 69 first hits
and 31 kills against 5.3 forecast. All 31 second hits followed a loss
of contact and killed the target. Even given the observed first hits,
the schedule expects just 9.8 second hits and 6.9 kills. In 26 returns
the gap exceeded five seconds, yet all 26 swimmers still had 25 HP
before hit two. [Live regeneration](../../../src/microbe_stage/systems/OsmoregulationAndHealingSystem.cs)
requires ATP after the cooldown. The forecast assumes recovery after
the cooldown. Swimmers spent about 57% of trial time below 10% ATP.
The traces do not record ATP at each healing decision.

**Habitat matters.** At equal strength 0.8, the tidepool already had
more kills than the vents with impulses disabled. In native currents,
the RMS difference in the field sampled by two swimmers was 0.131 in
the tidepool and 0.262 at the vents. Tidepool crawlers had damage
protection for 61% of observed time against 90% assumed. The two
habitats also differ in walls and usable ground. No single habitat
effect is isolated by this comparison. The apparent increase in
tidepool crawler kills with currents varied from −0.336 to +0.521
kills/day across paired resamples.

## First pass and current-dependent pursuit

**Godot 4.8 .NET on codex/predation-motility after bc78bb314.** The
[version 5 replay](../../evolution_lab.md#replaying-the-first-pass-and-current-dependent-pursuit)
compares the [previous forecast](#opening-encounters-and-persistent-wounds)
and the [revised model](../systems/auto_evo.md#contractile-injector) against
the same 36 wider starts per motor pair, seeds 113–148. These encounters
informed the changes. The ordinary forecast uses the biome current setting,
1.5 on the seafloor. The matched still-water forecast uses zero. No live
encounters were rerun.

Weight kills per 60 seconds for the single-flagellum hunter by actual
observation time against each prey. The error columns give mean absolute
error in daily kills across all 16 pairs, weighted equally.

| Treatment | Live | Previous | Revised | Previous error | Revised error |
| --- | ---: | ---: | ---: | ---: | ---: |
| Glucose, still | 0.666 | 0.390 | 0.508 | 0.0934 | 0.0601 |
| Glucose, currents | 0.449 | 0.382 | 0.383 | 0.0698 | 0.0551 |
| ATP refills, currents | 0.380 | 0.411 | 0.415 | 0.1115 | 0.1125 |

**First pass.** For the 116 glucose trials per panel starting outside
the AI's selection radius, integrate ready search until the first hit
or the end of each window. Add the conditional chance of finding prey
on the initial pass once in the first window.

| Treatment | Window | Live first hits | Previous | Revised |
| --- | --- | ---: | ---: | ---: |
| Still | 0–20 s | 35 | 16.1 | 31.2 |
| Still | 20–60 s | 22 | 20.8 | 20.8 |
| Currents | 0–20 s | 32 | 16.4 | 24.2 |
| Currents | 20–60 s | 15 | 23.5 | 23.5 |

The initial approach accounts for much of the previous timing error.
The unchanged sustained search still overpredicts late first hits in
currents. Daily forecasts count one opening per full day. Live trials
start with the weapon ready and can end early. Over the observed time
in still water the daily model predicts 67.1 attack starts versus 82
first hits. Giving the model the observed first hits raises predicted
kills from 52.6 to 62.6. Giving it the second hits as well yields
68.6 against 69 live.

**Crawlers.** On glucose with currents, the swimming hunter's forecast
against crawlers fell from 0.443 to 0.347 kills/day against 0.255 live.
In still water it rose from 0.443 to 0.640 against 0.785 live. Resume
the forecast at the recorded second hit with the actual HP and time
left. Classify a gap over five seconds as a delayed return.

| Currents, crawler HP before hit two | Trials | Live kills | Previous | Revised |
| --- | ---: | ---: | ---: | ---: |
| 37.5 | 8 | 6 | 5.9 | 5.6 |
| Above 37.5 | 9 | 2 | 5.8 | 2.5 |

The residual error in currents largely precedes those observed second
hits. Over observed time, Auto-Evo gives 22.0 starts and 10.9 kills
against 18 and eight live. Given the recorded second hits, HP and time,
the revised forecast gives 8.1 kills. The late-return group is small.
Relative drift and the ability to repeat a successful approach are
provisional explanations. The traces do not contain every subsequent
strike time. In still water the model still misses swimming prey,
giving 0.028 kills/day against 0.155 live. The powered control became
slightly less accurate.

**Controls.** Reconstructing the schedules checked the standard 0.25 ATP
per shot, existing weapon cycle, hit damage, protection and healing.
At equal funded speed the ready search rate is unchanged. Different shot
counts can change total ATP spending, speed and time available to search.
Mean deaths in 108 funded injector communities rose from 3.07 to 3.12
cells/µL. These use fully supplied motors. All 72 food cases, 648 other
attack cases, 16 engulfment pairs and 54 density forecasts matched version
4. The swimmer beat crawling carriers in all 36 matched substrate cases.

## Swimming hunters in still water and against crawlers

**Offline diagnostic on codex/predation-motility after bc78bb314.** The
[analysis](../../evolution_lab.md#diagnosing-first-hits-and-unfinished-attacks)
uses the [version 4 forecasts](#opening-encounters-and-persistent-wounds)
and the existing glucose encounters with a single-flagellum hunter. Both
participants experience currents or neither does. Each treatment has 36
wider offsets per prey design, seeds 113–148. No new live runs or balance
changes. Auto-Evo uses the same schedule for both treatments. Observed
time against each prey changes the weights in the daily comparison.

### Which part of the attack accounts for the error?

These are expected kills over the observed hunter time, then successive
diagnostics using more of the live attack history. Given first hits, keep
the model's chance to kill each prey. Given second hits, condition that
chance on reaching strike two. Finally resume the forecast from actual
HP just before strike two and the remaining trial time.

| Treatment | Forecast | Given first hits | Given second hits | Given HP and time | Live |
| --- | ---: | ---: | ---: | ---: | ---: |
| Still, all prey | 40.4 | 56.0 | 64.8 | 63.2 | 69 |
| Currents, all prey | 42.5 | 49.3 | 53.6 | 52.9 | 50 |
| Still, crawlers only | 11.3 | 16.0 | 18.0 | 17.2 | 20 |
| Currents, crawlers only | 13.9 | 12.0 | 12.7 | 11.7 | 8 |

In still water the forecast gives 57.6 starts versus 82 first hits.
Substituting the observed first hits accounts for 55% of the missing
kills. Substituting the 74 observed second hits as well accounts for
85% in total. Each substitution changes which trials contribute. These
are accounting comparisons on one calibration sample.

### Where the extra first hits occur

Removing currents gained 28 kills and lost nine at matched offsets.
Of the net 19, **18 came from beyond the initial 25-unit AI selection
radius**. Among those 116 trials, the number ever armed rose from 60
to 66, reaching prey from 54 to 59 and hitting from 47 to 57. During
armed pursuit outside reach, path speed was 9.17 with currents and
9.19 without. Closing speed rose from 6.13 to 7.40 world units/s.
The recordings cannot separate a first sighting from a decision to arm.

For these outside starts, omit the opening opportunity and apply the
ready search rate only while waiting for the first hit. Each entry is
live first hits compared with the expected count.

| Treatment | 0–10 s | 10–20 s | 20–60 s |
| --- | ---: | ---: | ---: |
| Still | 19 vs 9.1 | 16 vs 7.0 | 22 vs 20.8 |
| Currents | 16 vs 9.0 | 16 vs 7.3 | 15 vs 23.5 |

The model misses first hits during the initial approach from outside
selection range in both treatments. Continued search after 20 seconds
is close in still water and already high in currents. Each trial has
one opponent and no replenishment. A general increase in sustained
search is poorly supported.

### Which crawler attacks fail?

All 12 net additional crawler deaths in still water came from outside
initial range, with 15 kills versus three. Inside range both treatments
gave five. At the 13 matched offsets where crawlers took a second strike
in both treatments, seven died in currents and 11 in still water.

In currents 18 crawlers were hit, 17 took a second strike, 14 a third
and 11 a fourth. Six survived the fourth strike and three received a
fifth. In still water the counts were 24, 24, 23 and 22. Seven of nine
that survived strike four received a fifth. The forecast reuses a roughly
89% follow-up chance after each nonlethal strike.

The first strike in all 17 two-hit or longer crawler trials in currents
landed after attachment setup. Protection reduces damage from 25 to 12.5
against 50 HP. **Any healing before hit two raises the minimum from four
to five hits while protected.**

| HP before hit two in currents | Trials | Expected kills given HP and time | Live kills |
| --- | ---: | ---: | ---: |
| 37.5 | 8 | 5.9 | 6 |
| Above 37.5 | 9 | 5.8 | 2 |

The pre-hit HP and remaining clock explain only part of the error.
Eight of the nine survivors after strike two had at least 20 seconds
left. Five spent some time outside the moving 95 × 95 sample after
that strike, even assigning as much outside time as possible to the
earlier period. The [anchor](../../../src/microbe_stage/PilusAttachment.cs)
cancels drift on the crawler while the swimming hunter receives current
impulses. This can separate them. HP and timing after hit two were not
recorded individually, so later separation, healing and disengagement
cannot be apportioned. A delayed second strike can also mark an already
difficult pursuit.

**Limits.** Resampling the 36 offsets together across prey gave a central
95% range for live minus forecast kills/day of +0.09 to +0.50 in still
water overall and −0.35 to +0.02 against crawlers in currents. This
describes sensitivity to the grid. The crawler discrepancy is less
certain. In the separate six-unit starts (seeds 101–112), removing
currents raised crawler kills from one to seven of 12 but reduced kills
across all prey from 21 to 16 of 48. Neither a universal still-water
advantage nor a general increase in protection follows from these data.

## Opening encounters and persistent wounds

**Godot 4.8 .NET on codex/predation-motility after bc78bb314.** The
[version 4 replay](../../evolution_lab.md#replaying-opening-encounters-and-wounds)
compares the [ATP-limited schedule](#atp-limited-pursuit-and-escape)
with the [revised schedule](../systems/auto_evo.md#contractile-injector).
It reuses the same 36 wider starts per motor pair, seeds 113–148.
The observations informed the model, so this measures calibration on the
original sample. No live trials were added.

For the single-flagellum hunter, weight kills per 60 seconds by the
observed time against each prey. The last two columns give mean absolute
error in that rate across all 16 pairings, weighted equally.

| Treatment | Live | Previous | Revised | Previous error | Revised error |
| --- | ---: | ---: | ---: | ---: | ---: |
| Glucose, currents | 0.449 | 0.342 | 0.382 | 0.0735 | 0.0698 |
| Glucose, still | 0.666 | 0.349 | 0.390 | 0.1018 | 0.0934 |
| ATP refills, currents | 0.380 | 0.413 | 0.411 | 0.1143 | 0.1115 |

**Initial range and continued search.** Over the 144 glucose trials
with currents, 38 first hits came in the first ten seconds. A constant
rate predicted 10.3. Allowing one initially visible opponent gives 19.8
opening hits plus 10.4 from search. Over the remaining first-hit waiting
time the forecast moves from 31.4 to 31.9 against 33 live. This diagnostic
counts the opening once per trial. The daily forecast above counts it
once per full hunter-day. The two clocks differ when a kill ends a trial.

Adding opening opportunities without limiting time in range on fast
passes initially raised the powered forecast to 0.524 kills/day. The
revised forecast uses the existing search speed as the reference for
shortening passes. All 43 powered first hits occurred in the first ten
seconds. The forecast still expects 29.0 there and 35.2 afterwards.
Prey spent 92% of observed time outside the moving sample in that control.
The near match in daily kills conceals this timing error.

**Swimming prey.** In the glucose panel with currents, 11 of 21 trials
that reached a swimming target resulted in a hit. The estimated chance
to line up a single port after closing is 0.531. Against these swimmers,
predicted starts over observed time rose from 4.6 to 8.4 and kills from
0.48 to 0.84 against two live. Against crawlers the same hunter now
overpredicts kills by more, 13.9 versus 12.9 previously and eight live.

**Wounds.** Given the 71 observed first hits on glucose with currents,
the model assigns 6.4 second hits to holding contact and 48.7 to returning,
including 20.1 delayed returns. Live counts were four, 56 and 24.
The revised model predicts 170.8 shots given those starts, up from
152.5 against 174 live. Using the model's own starts gives 157.0 shots
and 42.5 kills versus 112.7 and 38.1 previously, against 174 and 50 live.
The standard shot still costs 0.25 ATP. Forecast reassembly rises from
0.253 to 0.353 ATP/day, leaving 80.65 for movement. The live encounter
can end before the final reassembly is paid.

The still-water forecast uses the same parameters and different exposure
weights. With the observed starts it predicts 23.1 delayed returns against
38 and 201.8 shots against 237. The forecast assumes sufficient ATP for
healing and tracks one target within an attack. Neither local current
conditions nor switching between wounded prey are resolved.

**Ecological controls.** Across 108 funded injector communities, mean
deaths rose from 2.85 to 3.07 cells/µL. On the seafloor at 100 cells/µL
per species the single-flagellum hunter went from 12.09 to 12.50 against
passive prey and 0.22 to 0.34 against a swimmer. It beat crawling hunters
in all 36 matched comparisons on substrates. All 72 food cases, 648 other
attack cases, 16 engulfment pairs and 54 density forecasts were unchanged.

## Swimming injector encounters after ATP calibration

**Offline diagnostic on codex/predation-motility after bc78bb314.** The
[pursuit analysis](../../evolution_lab.md#diagnosing-swimming-injector-encounters)
compares the [ATP-aware schedule](#atp-limited-pursuit-and-escape) with
the same 36 wider starts per prey design, seeds 113–148. Each panel
has 144 single-flagellum hunter trials. The four prey designs share the
same starting offsets. No new live trials or balance changes.

### Most of the shortfall precedes the first strike

Count at most one first hit on the single live target. For the forecast,
multiply each prey's scheduled starts and kills per day by the actual
hunter-days observed against it. In the last column give the model one
attack sequence per live first hit and keep its probability of killing
that prey unchanged. These are counts over observed time, not probabilities
of winning a trial.

| Treatment | Model starts | Live first hits | Model kills | Live kills | Model kills given live starts |
| --- | ---: | ---: | ---: | ---: | ---: |
| Glucose, currents | 48.4 | 71 | 38.1 | 50 | 53.4 |
| Glucose, still | 45.5 | 82 | 36.2 | 69 | 60.9 |
| ATP refills, currents | 54.7 | 43 | 44.5 | 41 | 36.7 |

Substituting first hits more than closes the glucose gap with currents
and accounts for 75% of it in still water. The effect reverses with ATP
refills. The isolated arena stops on a kill, and the same wounded prey
can be struck again after a long break. This substitution locates a
discrepancy without identifying a unique rate for new prey arriving.

### Starting distance and pursuit

The [AI](../../../src/microbe_stage/systems/MicrobeAISystem.cs) can select
a new target within 25 units at aggression 100/400. Seven of the 36
offsets started inside this radius despite being outside striking reach.
On glucose with currents, those 28 starts gave 20 kills versus 3.2
forecast. The other 116 gave 30 versus 34.9. In still water the two
groups gave 21 versus 3.4 and 48 versus 32.8. The forecast sees the same
density at every offset. The counts use the observed time in each group,
so an early kill also shortens the exposure used for the comparison.

While waiting for the first hit, the injector has no preceding reassembly.
Apply the model's ready firing rate to that waiting time in each interval.
On glucose with currents, the first ten seconds gave 38 hits versus 10.3
at a constant rate. The remaining time gave 33 versus 31.4. In still
water the corresponding counts were 44 versus 10.2 and 38 versus 27.9.
With refills all 43 hits began in the first ten seconds and the prey spent
92% of total observed time outside the moving sample. A single search
multiplier would obscure the initial clustering and subsequent separation.

On glucose with currents, 88 trials saw an armed hunter, 81 reached
striking distance and 71 hit. In still water the counts were 94, 86 and
82. Against the three slower prey designs, 60 of 63 armed trials reached
and all 60 hit with currents. Against swimming prey, 21 of 25 reached
but only 11 hit. These are trials reaching each milestone. The traces
do not count every detection or failed chase. As in the [approach measurements](#closing-the-gap-and-aiming),
path speed changed little when removing currents, while closing speed
rose from 5.88 to 7.05 units/s.

Removing currents gained 28 kills and lost nine at matched offsets and
prey designs. Classifying each changed pair by the first milestone the
unsuccessful trial missed gives a net 11 where the hunter never armed,
two more before the first strike, two before the second and four after
the second. The records cannot separate a failure to encounter a target
from a decision to leave the weapon disarmed.

### Late returns and additional shots

With currents, 60 second hits followed 71 first hits. Four kept contact
and 56 followed a break. Given those same starts, the model assigns
16.9 second hits to holding contact and 39.0 to returning. The total
hides the difference in how the hunters got those hits. In still water
the live split was two held and 72 returns versus 19.4 and 44.9.
One first hit in each glucose panel had less than five seconds left
without an observed second hit.

The model allows travel for a return only until healing can start.
[Live healing](../../../src/microbe_stage/systems/OsmoregulationAndHealingSystem.cs)
requires ATP and restores HP gradually. Of 24 second hits more than five
seconds after the first with currents, 23 struck a still-injured target
and 16 trials ended in a kill. In still water all 38 late returns struck
wounded prey and 34 trials ended in a kill. Against passive and activity-zero
prey, 13 kills with currents and 29 in still water required a third strike
after a late second hit. The forecast prices at most two shots in one
sequence against those prey. Even substituting live starts leaves shots
short at 152.5 versus 174 with currents and 180.4 versus 237 in still water.

Attached prey show why raising all return probabilities would be misleading.
Against crawlers with currents, 17 of 18 first hits led to a second, yet
only eight trials ended in a kill versus 13.8 expected given those starts.
In still water all 24 had a second hit and 20 ended in a kill versus 18.4.
Later strike times and HP were not recorded individually. The difference
after hit two remains unresolved.

## ATP-limited pursuit and escape

**Godot 4.8 .NET on codex/predation-motility after bc78bb314.** The
[movement replay](../../evolution_lab.md#replaying-movement-budgets)
reuses the 36 wider starts per pairing in each of the three injector
panels. The previous [return model](#injector-pursuit-and-reacquisition)
subtracted the whole desired movement bill before checking whether the
injector could rearm. In the glucose-fed single-flagellum design, 2.40 ATP/s
production minus 1.05 stationary and 1.75 requested movement left −0.40.
The [new budget](../systems/auto_evo.md#movement-during-predation) shares
1.35 ATP/s between the motors and reassembly on each side independently.

For the single-flagellum hunter, weight each of its four forecasts by
the time spent observing that pair. Rates are kills per 60 seconds.
The last two columns are mean absolute errors across *all 16 pairs*,
giving each pair equal weight.

| Treatment | Live | Previous | Revised | Previous error | Revised error |
| --- | ---: | ---: | ---: | ---: | ---: |
| Glucose, currents | 0.449 | 0 | 0.342 | 0.149 | 0.074 |
| Glucose, still | 0.666 | 0 | 0.349 | 0.197 | 0.102 |
| ATP refills, currents | 0.380 | 0.413 | 0.413 | 0.114 | 0.114 |

On glucose with currents, live hunters spent 81.43 ATP/day moving and
0.28 rebuilding. Auto-Evo now spends 80.75 and 0.25 respectively. The
flagellated prey spent 81.56 moving across its four opponents, compared
with 81.00 forecast. Each previously requested 105. Live starts include
a full 0.75 ATP store and can end on the killing shot before the last
reassembly is paid. Auto-Evo charges every cycle and uses steady production.

The forecast still misses some shots (1.01/day against 1.56 live).
Against passive prey the swimmer takes 0.512/day versus 0.888 live.
Against crawlers it takes 0.411 versus 0.255. The model has no current
input. The difference between the two glucose forecasts in the table
comes entirely from the observed time weights. These are calibration
encounters from the same seafloor arena, with both sides on the same
energy treatment.

All 72 food cases, 756 funded attack cases, 16 engulfment pairs and
54 density forecasts matched the previous values exactly. A separate
[community test](../../../test/auto_evo.tests/MotilityEcologyTests.cs)
confirms that the glucose-fed carrier can kill supported prey with no
division surplus. The deaths are unrecovered. Removing glucose eliminates
those kills. Neither treatment grants the carrier any new growth subsidy.

## Injector pursuit and reacquisition

**Godot 4.8 .NET on codex/predation-motility after bc78bb314.** The
[injector replay](../../evolution_lab.md#rescoring-injector-encounters) compares
the schedule immediately after [continuous depletion](#continuous-prey-depletion)
with the [revised schedule](../systems/auto_evo.md#contractile-injector).
Both use the same movement conversion and energy budgets. These are the
[existing encounters](#injector-motility-calibration) used to choose the
coefficients. Each row below uses the 36 wider starts against a single
flagellated hunter with ATP refilled on both sides. Rates are kills per
60 seconds of observed hunter time. Each forecast uses one prey per water
sample before population allocation.

| Prey | Live | Previous | Revised |
| --- | ---: | ---: | ---: |
| Activity zero | 0.600 | 0.097 | 0.704 |
| Passive | 0.599 | 0.099 | 0.627 |
| Crawl 2 | 0.517 | 0.032 | 0.518 |
| Single flagellum | 0.000 | 0.135 | 0.011 |

Against passive prey the revised forecast gives 0.677 first strikes per
hunter-day. After the first hit it assigns 22.0% to holding contact and
70.6% to returning after separation. Against equally fast prey, first
strikes fall to 0.142 and there is no speed advantage for returning.
The live [target returns](#following-a-wounded-target) involved a single
opponent. Switching between wounded targets in a crowd remains unmeasured.

Across all 16 motor pairs, giving each pair equal weight, mean absolute
error in daily kills fell from 0.236 to 0.114 with ATP refills, 0.178 to
0.149 on glucose and 0.225 to 0.197 on glucose in still water. The
powered forecast still underestimates hunters without motors. On glucose
the flagellated hunter's unchanged movement budget leaves −0.40 ATP/s.
It cannot fire in the forecast. Live flagellated hunters averaged 0.449
kills/day with currents and 0.666 in still water over the four prey designs.

In the [ecology panel](#speed-conversion-and-ecological-effects) at 100
cells/µL per species, mean deaths across the 108 injector communities rose
from 1.58 to 2.85 cells/µL. On the seafloor the single-flagellum carrier
went from 1.95 to 12.09 against passive prey and from 2.66 to 0.22 against
single-flagellum prey. All 72 food controls and 648 other attack cases
matched field for field. The number of shots changes total ATP spent.
The standard weapon still costs 0.25 ATP per reassembly.

In the [controlled defence test](../../../test/auto_evo.tests/InjectorEcologyTests.cs),
100 prey per µL faced 500 carriers per µL. The five-point wall now loses
against the crawling carrier. It still wins against the lab's swimming
specialist, which also has higher aggression and focus and lower routine
activity. This comparison checks selection under weak and strong attack.
The motor-only comparison is the ecology panel above.

## Continuous prey depletion

**Godot 4.8 .NET on codex/predation-motility after bc78bb314.** The
[forecast replay](../../evolution_lab.md#rescoring-predation) compares
the [motility update](#predation-after-motility-calibration) with
[continuous depletion](../systems/auto_evo.md#predation-and-selection).
Both use the same pre-hunt support, movement, attack scores and food yields.
The observed deaths come from the original [one-day trials](#prey-depletion)
without replacement. Each row starts with 408 prey across nine density
combinations and eight seeds. Supported prey are the sum of the opening
stocks after limiting each arena by its pre-hunt capacity.

| Hunter | Prey | Volume ratio | Live deaths | Supported prey | Quarter model deaths | Continuous deaths |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| Passive | Passive | 4 | 0 | 332.32 | 0.19 | 0.37 |
| Crawl 2 | Passive | 4 | 1 | 334.27 | 0.46 | 0.90 |
| Single flagellum | Passive | 4 | 338 | 304.55 | 54.70 | 247.05 |
| Single flagellum | Crawl 2 | 4 | 329 | 328.39 | 57.78 | 256.43 |
| Single flagellum | Single flagellum | 4 | 59 | 230.18 | 10.73 | 29.03 |
| Single flagellum | Passive | 1.6 | 239 | 280.50 | 42.90 | 183.26 |

Average the eight live death counts for each arena configuration. Across
the 54 configurations, mean absolute error fell from 1.853 to 0.615 deaths
per arena. Error fell in 34 of the 36 swimmer configurations. The model
still underestimates catches by swimmers and slightly increases incidental
losses to passive hunters. With 12 prey, the support restriction binds in
all 18 configurations. Live prey received glucose in a confined arena.
These results measure agreement with the calibration data under those
conditions. The replenished trials count additional meals beyond the original stock.

All 72 food controls matched field for field. The 756 attack comparisons
retained movement scores, attack scores, net ATP and baseline fitness.
Every case predicted more deaths. At 100 cells/µL on each side, mean
predicted deaths in the 108 cytotoxin-only cases rose from 16.58 to
84.16 cells/µL. The 108 injector cases rose from 1.49 to 1.58.
Single-flagellum injectors still beat crawlers in all 36 grounded comparisons.
The live depletion trials cover engulfment alone. The change in toxin
mortality is a consequence of sharing the new stock across attacks and
has no direct live calibration here.

The six-round [controlled competitions](../../evolution_lab.md#controlled-competitions)
for seed 101 completed 1,728 pairs. The 144 prey-only trials preserved
identical catches at yields of 0.32 and 0.96 for each matched handling curve,
size and density combination.

## Predation after motility calibration

**Godot 4.8 .NET on codex/predation-motility after bc78bb314.** The
[forecast replay](../../evolution_lab.md#rescoring-predation) used the original
live observations below. The earlier Auto-Evo columns in those experiments
describe the build before this change. We chose the [capture curve](../systems/auto_evo.md#predation-and-selection)
using these experiments, so this measures agreement with the calibration data.

The [depletion experiment](#prey-depletion) started with 408 prey per design
across nine density combinations and eight seeds. The table sums deaths over
one day without replacement. Fractional predictions come from the actual
allocation, weighted by the opening number of hunters in each arena.

| Hunter | Prey | Volume ratio | Live | Previous | Revised |
| --- | --- | ---: | ---: | ---: | ---: |
| Passive | Passive | 4 | 0 | 62.47 | 0.19 |
| Crawl 2 | Passive | 4 | 1 | 62.80 | 0.46 |
| Single flagellum | Passive | 4 | 338 | 57.96 | 54.70 |
| Single flagellum | Crawl 2 | 4 | 329 | 61.04 | 57.78 |
| Single flagellum | Single flagellum | 4 | 59 | 45.02 | 10.73 |
| Single flagellum | Passive | 1.6 | 239 | 45.20 | 42.90 |

Against the larger swimmer, giving the prey a flagellum reduced live losses
by 83%. The predicted reduction went from 22% to 80%. The forecast still
reverses the small difference between passive and crawling prey. With
unchanged support and one-quarter exposure, even full support allows at
most 102 deaths per design. The revised model underestimates absolute
losses to swimmers, including a larger error for flagellated prey.

In the [isolated encounters](#engulfment-encounters-and-handling) the old
handling multiplier was at least 98.15% for all 16 pairs. It now stays below
0.15% for passive and level-two crawling hunters. A single flagellum hunting
passive, crawling, single-flagellum and tufted prey retains 78.8%, 79.2%,
5.2% and 2.6% respectively. These are fractions of handling capacity.
The corresponding live grid counts with currents were 15, 13, 0 and 0 out
of 36. The same forecast applies in still water.

At 12 prey in the [replenished arenas](#replenished-prey), passive and
crawling hunters took no passive prey. Their forecasts fell from 0.690 and
0.696 to 0.002 and 0.005 deaths per hunter-day. The larger swimmer's forecast
fell from 0.609 to 0.572, compared with 6.52 live captures with replacement.
The model still shares one finite stock between hunters.

The [ecology panel](#speed-conversion-and-ecological-effects) matched every
recorded field in all 72 previous food controls, including collection pressures
and allocations. All 108 toxin-only and 108 injector results matched the
earlier conversion trial. Single-flagellum injectors beat crawling hunters in
all 36 matched comparisons on grounded habitats. This earlier schedule
omitted reacquisition, firing direction and local currents.

The targeted run passed 476 Godot tests and 28 code-only tests. Three
earlier growth and protection assertions depended on profitable motorless
hunting. The [lab regressions](../../../test/auto_evo.tests/EvolutionLabTests.cs)
retain the passive cohorts and also check a single-flagellum specialist
with maximum focus and aggression and activity 50. In the prey-only panel
the specialist could grow at 10,000 prey/µL and declined at 100. In the
[founder test](../../../test/auto_evo.tests/MichePopulationTests.cs)
it could pay its costs at 30,000 prey/µL until a dense rival was added.
These controls differ in behaviour as well as motility.

## Currents and engulfment

**Godot 4.8 .NET on codex/predation-motility after bc78bb314.** The
[current control](../../evolution_lab.md#currents-and-engulfment) replayed
all 960 glucose-fed [paired encounters](#engulfment-encounters-and-handling)
with current impulses disabled on both cells. The original run used
the seed 101 seafloor with speed 1.5, chaoticness 0.75 and inverse scale
0.5. These are single 60-second encounters without wrapping or replacement.
All starts matched by design and seed. The 16 Auto-Evo forecasts agreed
between logs. No balance changed.

Enabling currents added 13 captures and prevented seven. Total captures
rose from 180 to 186. At distance 4 the count rose from 66 to 68 of 192.
At distance 10 exactly the same 48 of 192 ended in capture. Across 576
grid starts there were 11 gains and seven losses. Each row below covers
144 grid starts per condition, pooled over the four prey designs.
Path speeds in world units/s include drift and stops before capture.

| Hunter | Still speed | With currents | Still captures | With currents | Gained | Lost |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Passive | 0.82 | 2.20 | 0 | 0 | 0 | 0 |
| Crawl 2 | 2.27 | 2.26 | 0 | 0 | 0 | 0 |
| Single flagellum | 13.93 | 14.01 | 29 | 28 | 3 | 4 |
| Tuft | 13.47 | 13.28 | 37 | 42 | 8 | 3 |

Drift more than doubled passive hunters' travel without producing a grid
capture. Crawling hunters spent over 96% of grid time attached in both
conditions. Their only two captures per condition came at distance 4.
For prey, currents raised passive grid speed from 2.01 to 3.93 and
captures of passive prey from 31 to 33. Crawling prey went from 30 to
31 captures, single-flagellum prey stayed at three and tufted prey went
from two to three. The motor ranking survived the change in flow.

The [injector comparison](#closing-the-gap-and-aiming) showed a different
effect. In 144 wider starts a single-flagellum hunter closed at 7.05
units/s in still water and 5.88 with currents. Kills fell from 69 to 50.
Crawlers fell from five kills to one. Both comparisons change currents
on both sides together, so neither isolates the response of one cell.
Neither supports crediting drift as directed pursuit.

## Prey depletion

**Godot 4.8 .NET on codex/predation-motility after bc78bb314.** The
[one-day experiment](../../evolution_lab.md#prey-depletion) repeated the
six designs and nine density combinations from the sustained hunts.
Each count represents 126.07 cells/µL. Each seed (201–208) started three
arenas with the same positions, headings and empty guts. On capture we
added a new prey immediately, after 15 seconds or never. The day lasted
60 seconds. Auto-Evo allocated once at opening densities, unchanged by
the live schedule. No balance changed.

### Density and replacement

Mean captures per hunter for a single flagellum hunting passive prey at
4× prey volume. The right column gives Auto-Evo deaths per opening hunter.
Use the **no replacement** column for losses from a finite population.

| Prey | Hunters | Immediate | 15 s delay | No replacement | Auto-Evo |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 1 | 1 | 1.00 | 1.13 | 1.00 | 0.181 |
| 1 | 2 | 1.00 | 0.69 | 0.38 | 0.105 |
| 1 | 4 | 0.78 | 0.63 | 0.25 | 0.057 |
| 4 | 1 | 3.88 | 4.00 | 2.75 | 0.669 |
| 4 | 2 | 4.56 | 2.94 | 1.81 | 0.401 |
| 4 | 4 | 4.38 | 2.41 | 1.00 | 0.222 |
| 12 | 1 | 7.38 | 7.38 | 6.50 | 1.279 |
| 12 | 2 | 7.38 | 7.38 | 5.38 | 0.644 |
| 12 | 4 | 7.16 | 5.97 | 2.97 | 0.425 |

With 12 prey, increasing hunters from one to four cut per-hunter catches
by 3% with immediate replacement, 19% with a delay and 54% with no
replacement. Auto-Evo predicted a 67% drop. Without replacement the
hunters together took 52, 86 and 95 of 96 originals at the three hunter
counts. Four hunters had no prey left for 23% of the day on average.
All eight seeds gained captures with immediate replacement at four
hunters and 12 prey. The median gain was 4.5 per hunter. At one hunter
and one prey the delayed treatment's edge came from a single extra
capture in one seed.

Across the nine densities each schedule started with 408 prey and covered
168 hunter-days. Immediate replacement gave **699 captures**, including
306 original prey and 393 replacements. The delay gave **564** (321 and
243). Without replacement the hunters took **338 originals** (82.8%).
More total captures can coincide with fewer original victims when
replacements also occupy pursuit time and storage.

### How much can exposure explain?

Auto-Evo predicted **58.0 deaths** (14.2%) across the same starts. The
pre-hunt resource allocation supported 304.6 of the 408 prey. Supplying
all 408 in the hunting calculation raised the forecast to **74.5**
(18.2%). Exposing one quarter limits even perfect capture to **102**.
Live losses without replacement exceeded a quarter of opening prey at
all nine density combinations. Excluding the 18 captures within a second
of a boundary crossing still leaves 320. The absolute gap persists even
when the live hunters have no second supply of prey.

Storage also affects the response to replacement. At 12 prey, pooling
the three hunter counts, 4× hunters lacked room for another prey 43.5%,
29.5% and 10.8% of the time with immediate, delayed and absent replacement.
They caught 406, 368 and 233 prey. At 1.6× volume the corresponding
times were 84%, 84% and 82%, with 144, 140 and 139 captures. These are
first-day rates. Compare the [sustained experiment](#replenished-prey)
for hunters that carry meals over from the previous day.

### Motility under depletion

Each row pools the same nine initial densities and eight seeds per
schedule. Immediate and delayed counts include replacement prey.
The no-replacement count includes only original victims. Scale Auto-Evo deaths
by arena volume and sum over the same 72 openings. The last column
applies the [full support diagnostic](../../evolution_lab.md#replenished-prey).

| Hunter | Prey | Immediate | 15 s delay | No replacement | Auto-Evo | Full support |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| 4× single flagellum | Passive | 699 | 564 | 338 | 58.0 | 74.5 |
| 4× single flagellum | Crawl 2 | 643 | 513 | 329 | 61.0 | 73.3 |
| 4× single flagellum | Single flagellum | 66 | 59 | 59 | 45.0 | 73.9 |
| 4× crawl 2 | Passive | 1 | 1 | 1 | 62.8 | 74.5 |
| 4× passive | Passive | 0 | 0 | 0 | 62.5 | 74.4 |
| 1.6× single flagellum | Passive | 323 | 295 | 239 | 45.2 | 61.8 |

Giving passive prey a flagellum reduced live losses without replacement
from 338 to 59. Pooling the nine density combinations separately for
each seed, the large swimming hunter caught 40–44 passive prey or
3–13 flagellated prey out of 51. At full support Auto-Evo predicted
nearly identical losses for these two prey designs. The gap of 13 deaths
in the ordinary forecast depends largely on differences in how many prey
are supported before hunting.

With 12 passive prey and no replacement, crawlers spent 2,065.5
hunter-seconds focused on a free prey with space to eat. Just 2.7 seconds
of that time were in engulf mode. We observed no body contact with the
focused prey and no captures. Large single-flagellum hunters spent 545.8
seconds focused with room, 162.3 of them in engulf mode, and took 233
prey. Conditioning on hunter time with both room and prey present gave
0 and 5.49 captures per such hunter-day respectively. These durations
describe time spent in each state. They do not count distinct pursuit
attempts or measure the probability of success per contact.

### Checks and limitations

All 432 triplets matched on starting poses and first captures, including
when none occurred. Delayed and unreplaced capture histories agreed through
the first scheduled return or day end. All 216 immediate runs at seeds
201–204 reproduced the previous experiment's warm-up day. The
[analysis](../../../tools/evolution_depletion.py) checked all 54 forecasts,
reconstructed the time at each free prey count and reconciled 4,130 captures
across 3,024 hunter-days. Only 251 meals finished digestion by day end.
Captures count removal at ingestion. Meals still in progress at day end
were not followed to completion.

The only crawler catch came within a second of a boundary crossing at
seed 203 with two hunters and four prey. All three schedules include this
same first event. The arena wraps free cells, disables currents, refills
glucose and prevents division. The eight seeds sample one seafloor setup.
The observed loss fractions cannot establish a patch-wide exposure rate.

## Replenished prey

**Godot 4.8 .NET on codex/predation-motility after bc78bb314.** The
[protocol](../../evolution_lab.md#replenished-prey) crossed three hunter
counts with three free prey counts at constant area, for six pairs of
designs. Each cell represented 126.07 cells/µL. Four seeds per combination
gave 216 live arenas. After one warm-up day we observed three consecutive
60-second days per arena, totalling 1,512 hunter-days. Each capture added
a fresh prey while the original stayed in the gut. No balance changed.

### Which density matters?

One flagellum hunting passive prey, at four times prey volume. Each
entry gives **live captures / Auto-Evo deaths per opening hunter-day**.
Each column represents 12, 24 or 48 hunter-days per row respectively.

| Free prey | 1 hunter | 2 hunters | 4 hunters |
| ---: | ---: | ---: | ---: |
| 1 | 1.25 / 0.181 | 1.00 / 0.105 | 1.15 / 0.057 |
| 4 | 4.25 / 0.669 | 3.96 / 0.401 | 3.81 / 0.222 |
| 12 | 6.75 / 1.279 | 6.75 / 0.644 | 6.35 / 0.425 |

The response to prey density persisted at all hunter counts. Quadrupling
hunters reduced the live mean per hunter by 6–10% and the allocated rate
by 67–68%. The live effect varied across seeds. At 12 prey the change
ranged from −0.75 to +0.17 captures per hunter-day. Continuous replacement
allows each hunter to keep finding prey. Auto-Evo shares one frozen pool,
so adding hunters quickly reduces each hunter's share.

At one and four prey the full opening prey population was supported before
hunting. At 12 prey the supported fraction was 71%, 56% and 66% for one,
two and four hunters. Substituting full support in the same equations
raised the forecast to 1.67, 1.07 and 0.63. Even this calculation exposes
only three prey to all the hunters together. The earlier handling step
alone, before sharing this stock, allowed 0.65, 2.02 and 3.79 prey per
hunter at 1, 4 and 12 prey. It also fell below all nine live means.

### When storage limits captures

The same motor pair with two hunter sizes. Pooling the three hunter counts
gives 84 hunter-days per row. A blocked hunter lacks room for one more
whole prey. Concurrent meals include partially digested prey.

| Volume ratio | Prey | Captured/day | Digested/day | Blocked time | Time with ≥2 meals |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 4 | 1 | 1.12 | 0.98 | 0.1% | 23.6% |
| 4 | 4 | 3.92 | 4.04 | 11.6% | 95.4% |
| 4 | 12 | 6.52 | 6.61 | 62.0% | 99.7% |
| 1.6 | 1 | 0.93 | 0.95 | 36.6% | 21.3% |
| 1.6 | 4 | 1.85 | 1.90 | 78.3% | 75.9% |
| 1.6 | 12 | 2.06 | 2.11 | 87.8% | 90.5% |

At one prey the larger hunter spent 95.2% of its time with room and no
free prey in focus. At 12 prey it held 6.16 meals on average. Digestion
took about 57 seconds per meal at both sizes, with partially digested
meals freeing space before completion. In the three measured days the
larger hunters at 12 prey captured 178, 188 and 182 prey. They completed
555 meals including some from warm-up. The high throughput persisted
after filling their initial storage.

At 1.6× volume the hunter just clears the 1.5× size threshold. Changing
size also changes movement costs and whether healthy prey recognise a
threat. The [AI](../../../src/microbe_stage/systems/MicrobeAISystem.cs)
uses a 2.5× threshold for fleeing at full health and default fear. The
smaller hunters spent over 99% of measured time below 10% ATP even with
glucose refills. The size comparison cannot isolate storage alone.

### Does motility still matter?

At 12 free prey, pooling 84 hunter-days per pair. Weight the Auto-Evo
means by the same number of opening hunters. Full support retains the
quarter exposure and sharing rules. All hunters have 4× prey volume.

| Hunter | Prey | Live/day | Auto-Evo/day | Full support/day | Time focused with room |
| --- | --- | ---: | ---: | ---: | ---: |
| Single flagellum | Passive | 6.52 | 0.609 | 0.904 | 17.5% |
| Single flagellum | Crawl 2 | 5.83 | 0.668 | 0.887 | 24.2% |
| Single flagellum | Single flagellum | 0.61 | 0.380 | 0.896 | 59.2% |
| Crawl 2 | Passive | 0 | 0.696 | 0.904 | 57.2% |
| Passive | Passive | 0 | 0.690 | 0.904 | 63.4% |

With all three prey densities combined, the swimming hunter caught 971
passive prey in 252 hunter-days. The passive and crawling hunters caught
one each. Both rare events followed a boundary crossing or replacement
within one second. The crawler had the highest attack score (476,992),
but even the lowest score in the panel (26.53) received 98.15% of the
handling multiplier. At 12 prey the crawler's advantage in allocated
deaths over the swimmer came almost entirely from more passive prey
surviving the initial competition for resources. The live contrast
persisted despite ample time with a target in focus and room to eat.
The counts do not distinguish a missed approach from a failed contact.

### Limits of the comparison

The [analysis](../../../tools/evolution_replenished.py) reproduced all
54 allocations and reconciled 2,355 post-warm-up captures with 2,388
digestions and the opening and closing meals. Free prey spent 0.11% of
their time awaiting physics bodies. Of the captures, 122 followed an
edge crossing by either cell or prey replacement within one second,
including 18 of the 84 captures of flagellated prey. This flags possible
boundary effects without identifying their cause. The arena used still
water because a pilot with currents produced repeated edge crossings.
Unlike the [single encounters](#engulfment-encounters-and-handling),
this setup keeps both populations nearby. The four seeds measure
variation within this setup. Immediate replacement, independent glucose
refills and fixed hunter counts prevent interpreting the rates as
natural mortality or sustainable population growth.

## Engulfment encounters and handling

**Godot 4.8 .NET on codex/predation-motility after bc78bb314.** The
[protocol](../../evolution_lab.md#engulfment-encounters-and-handling) crosses
four motor designs on each side, with a wall-free hunter four times the
volume of its prey. Each pair had 12 starts at distance 4, 12 at distance
10 and 36 spread over one seafloor sample. Both cells used the live AI.
Two energy treatments gave 1,920 live encounters. The original model and a
separate cache with the measured crawl conversion used the same designs.
No balance changed.

### Getting within reach

Glucose-fed captures out of **36 grid starts** per pair, within 60 seconds.
The tuft is lophotrichous and the single flagellum is monotrichous.

| Hunter ↓ / prey → | Passive | Crawl 2 | Single flagellum | Tuft |
| --- | ---: | ---: | ---: | ---: |
| Passive | 0 | 0 | 0 | 0 |
| Crawl 2 | 0 | 0 | 0 | 0 |
| Single flagellum | 15 | 13 | 0 | 0 |
| Tuft | 18 | 18 | 3 | 3 |

Across the 576 grid starts, 250 hunters focused on the target, 90 entered
engulf mode, 73 made body contact and 70 captured it. Pilus touches alone
cannot start ingestion. The three unsuccessful contacts came before engulf
mode. At the same seed and opponent across **all** start sets, replacing a
passive hunter with a single flagellum gained 76 captures and lost none.
Giving that flagellum to passive prey prevented 73 captures and added three.

The [AI](../../../src/microbe_stage/systems/MicrobeAISystem.cs) can focus on
prey at 25 units with this aggression, while the smaller cell can start
fleeing at about 19.4. The hunter enters engulf mode within about 6.3 units
and then moves at 58.8% of ordinary thrust. At distance 10 all 192 hunters
focused. Flagellated hunters captured passive or crawling prey in 48/48
cases and flagellated prey in 0/48. The other hunters caught nothing in
96 starts. At distance 4 all 192 entered engulf mode but only 68 captured.
Even slower hunters sometimes caught flagellated prey from this close.

### Energy and realised movement

The second panel refilled both ATP stores to ordinary capacity each tick.
The speeds below are pooled path length per second before capture or timeout
across all starts and opponents. They include drift, pauses and changes of
direction. The hunter is the larger cell. Each capture column covers 240
starts per hunter.

| Motor | Hunter speed, glucose | Hunter speed, ATP | Prey speed, glucose | Prey speed, ATP | Captures, glucose | Captures, ATP |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Passive | 2.37 | 2.37 | 4.07 | 4.08 | 6 | 5 |
| Crawl 2 | 2.26 | 2.26 | 2.30 | 2.31 | 2 | 2 |
| Single flagellum | 14.16 | 16.17 | 21.34 | 40.63 | 82 | 84 |
| Tuft | 13.32 | 20.80 | 21.35 | 51.97 | 96 | 82 |

Glucose-fed flagellated prey spent over 99% of their sampled time below
10% ATP. Refilling both sides gained four captures and lost 17 across
matched starts. All distance-10 outcomes stayed the same. On the grid,
flagellated hunters caught passive or crawling prey 55/144 times with
ATP and 64/144 with glucose. They caught flagellated prey 3/144 and
6/144 respectively. Neither slower hunter made a grid capture in either
treatment. Simultaneous refills cannot isolate either side's ATP effect.

### Following the meal

Of 189 glucose-fed body contacts, 186 became captures. Only 82 finished
digestion within the day. Replaying all 186 captures reproduced the original
observations and all eventually completed digestion without ejection.
Internalisation took 2.10 seconds. From the start of ingestion to complete
digestion took 56.65 seconds for passive prey, 59.70 for either flagellar
design and 61.65 for crawling prey. Counting only completed meals on day
one would have missed every captured crawler. The ATP control completed
83 of 173 meals by day end and all 173 on follow-up. The fixtures vary in body
composition as well as movement. A digestion duration does not by itself
give the interval between captures when a hunter can store several meals.

### Where the speed effect goes

1. [Pair scoring](../../../src/auto-evo/simulation/SimulationCache.cs)
   compares pursuit and escape, including sprint. A zero pursuit advantage
   still leaves an accidental catch contribution scaled by predator size,
   digestion and behaviour. In this panel attack ranged from 26.53 to
   476,992. The largest score belonged to the level-two crawler hunting
   passive prey, which made no live capture in 60 glucose-fed starts.
2. [Handling](../../../src/auto-evo/simulation/ResourceSupply.cs) multiplies
   the biomass limit by `attack / (attack + 0.5)`. The minimum score already
   earns 98.15% of that limit. With fixed biomass and density, even the full
   range of attack scores can therefore change handling by less than two
   percentage points.
3. [Allocation](../../../src/auto-evo/simulation/ResourceCompetition.cs)
   exposes a quarter of supported prey. Demand D receives the fraction
   `D / (A + D)` of exposed biomass A. At 504.28 cells/µL per participant
   this removed **88.53–89.18% of exposed prey**, or **22.13–22.30% of
   supported prey**. Support before hunting fell below the opening count
   for tufted prey. Relative to the full opening cohort the range widened
   to 19.58–22.25%. The script reconstructed all 32 allocations including
   the crawl conversion control.

With a single flagellum hunting a crawler, the conversion control raised
attack from 26.53 to 7,003 and deaths from 111.61 to 111.84 cells/µL.
Reversing the motors lowered attack from 24,501 to 26.53 and deaths from
111.98 to 111.74. The largest relative change in deaths was 0.212%.
The same saturation affects pairs without pili.

Use these comparisons for ordering and sensitivity. The live pair has
one possible catch and no replacement. The cells spent 83.5% of the grid
time before capture or timeout more than half a sample apart on at least
one axis. Population losses are fractions of a supported cohort. Directly
fitting the handling constant to the percentage of successful starts would
mix up encounters, escape, exposure and meal processing.

## Speed conversion and ecological effects

**Godot 4.8 .NET on codex/predation-motility after bc78bb314.** The
[protocol](../../evolution_lab.md#speed-conversion-across-body-shapes)
tests the earlier round-cell estimate of **0.016910714 score per world unit/s**
against 666 live runs and replays 828 local Auto-Evo comparisons. At the
time, normal runs used six for both food search and pursuit. This experiment changes only the crawl conversion in
isolated caches. It leaves swimming, steering, surface use and all the
other constants in the injector schedule alone.

### What the conversion predicts

Across 25 shapes and 11 swimming configurations, compare predicted score
divided by the mean speed in seconds five and six with the reference.
These 275 runs had enough ATP for every tick and used the motor's strongest
thrust direction. They include the two original reference designs.

| Swimming estimate | Within 0.1% | Within 10% | Range of score per world unit/s |
| --- | ---: | ---: | ---: |
| Auto-Evo thrust / estimated mass | 90 | 155 | 0.01335–0.03349 |
| Species BaseSpeed with shape response | 250 | 252 | 0.01691–0.02373 |
| Projected thrust / live shape mass | 271 | 273 | 0.01440–0.01691 |

The raw median was 0.01691. The [fast estimate](../../../src/microbe_stage/MicrobeInternalCalculations.cs)
skips directional drag. The shape calculation matched all 250 runs without
pili. Adding locomotive pili to one flagellum increased live collision mass
by about 708 without changing the estimated mass. On a sphere this reduced
travel from 42.21 to 33.66 units/s at the same score of 0.714. Using live
mass and projected thrust resolved 21 of 25 mixed cases. The four exceptions
were exactly the seven- and thirteen-link bodies. A single mass predicted
5.6–14.9% less travel than observed. The [controller](../../../src/engine/physics/PhysicalWorld.cs)
splits impulses equally between links, while [pili](../../../src/microbe_stage/FilamentPhysics.cs)
add mass locally. The contribution of joint corrections remains unmeasured.

Two other factors matter when converting scores to actual travel.

* Refilling to normal capacity each tick left unpaid motor demand in 62
  of 275 runs. Extra reserve increased speed only in these cases. On the
  sphere the dense array rose from 47.69 to 75.42 units/s. A full store can
  hold less ATP than a single tick requires.
* Of 41 alternative forward inputs, six beat the strongest thrust axis.
  A lateral drive on an undulating filament reached 55.23 units/s forward
  versus 23.78 sideways. The same drive on a sphere reached 35.42 forward
  versus 47.09 sideways. Body response and stroke direction affect which
  input gives the fastest travel.

All 75 attached runs reproduced 1.2, 2.4 or 6.0 units/s at strengths 1, 2
or 5. Exclude the three powered filament lanes from ranking because Auto-Evo
assigns them zero crawl share. **The original conversion ranked the crawler
above a single flagellum in all 72 remaining comparisons. Live travel and
the trial ranked it below in all 72.** Against passive motion the correct
order rose from 45 to 67 of 72. The round level-two seafloor hunter's
blended score went from 14.1127 to 0.04050. The factor of 355 applies to
the crawl component. The swimming contribution depends on the habitat.

### One allocation with both participants rescaled

All designs in the final panel had positive support. The 48 foraging and
378 hunting controls without an active crawler on a substrate matched on
every recorded field, including all open-water pairs. The other 24 foraging
comparisons lost 49–74% of glucose pressure, 67–85% of ammonia pressure
and 49–71% of phosphate pressure. The 12 positive chunk scores fell 53–69%.
**No nutrient uptake, relocation, realised glucose or chunk support, capacity
or selection rate changed in any of the 72 food competitions.**

[Clade allocation](../../../src/auto-evo/simulation/PatchResources.cs) checks
positive pressure for eligibility and weights claims by reproductive fitness.
All affected pressure scores stayed positive. Nutrient search uses activity
and strategy. [Metabolic sampling](../../../src/auto-evo/simulation/CladeBudget.cs)
credits crossings to swimmers, which have zero crawl share. No configured
niche specified a minimum speed. Legacy weighted competition and hypothetical
speed gates could respond differently.

Each attack treatment had 54 grounded pairs with a crawler on at least one
side. Changes below are percentages of realised prey deaths in those pairs.

| Hunter and target | Minimum | Maximum |
| --- | ---: | ---: |
| Engulfment | −0.607% | +0.608% |
| Cytotoxin alone behind a wall | 0 | 0 |
| Engulfment with cytotoxin | −0.447% | +0.507% |
| Engulfment with macrolide | −0.607% | +0.609% |
| Engulfment against less fearful prey | −0.607% | +0.609% |
| Same prey with cytotoxin defence | −1.296% | +1.308% |
| Contractile injector | −91.1% | −31.3% |

On the seafloor a level-two crawler pursuing a single-flagellum prey went
from an engulfment score of 24,501 to 26.53. The [handling formula](../../../src/auto-evo/simulation/ResourceSupply.cs)
uses attack / (attack + 0.5), so even the accidental catch score retained
98.15% of maximum handling. Kills fell from 16.93 to 16.83 cells/µL.
Reversing the motors raised kills from 16.81 to 16.92. Retaliation lowered
the score floor to 12.38. Toxin damage alone has no pursuit multiplier.

Injector kills fell in all 54 affected pairs, by a median of 68.4%. For
the 18 pairs in each category the median falls were 67.7% with just a
crawling hunter, 61.0% with just crawling prey and 84.7% with both. Slower
prey reduced the movement contribution to encounters more than easier
closing helped in these fixtures. Against passive seafloor prey the level-two
crawler went from 5.78 to 1.43 kills/µL, while the single flagellum stayed
at 1.82. **All 36 matched hunter rankings reversed** across both substrates,
three crawl strengths and six prey designs. Both sensitivity settings
reproduced those reversals and the unchanged foraging allocations.

These are single allocations in provisioned two-species communities. They
do not establish long-run selection, catch rates in live multi-target play
or a universal conversion for short pursuits. The [earlier encounters](#movement-and-target-returns)
also identified port alignment, current impulses and returns to wounded prey.

## Movement and target returns

**Diagnostic on codex/predation-motility after bc78bb314.** The
[follow-up protocol](../../evolution_lab.md#movement-and-target-returns) reuses
the [injector panel](#injector-motility-calibration). Adding movement, ray
and target observations reproduced all original fields in the 768 glucose
trials. These are repeat observations of the same encounters. A further 768
matched starts removed the current impulses on both bodies. No balance changed.

### Comparing movement units

One straight run per design used the same hunter equipment with full ATP,
fixed forward input and no sprint or currents. The crawler finished attachment
before moving. Its individual seconds oscillate with the pull cycle, so use
the mean of seconds five and six for all three designs.

| Hunter | First second, units | Late speed, units/s | Swimming score | Seafloor score |
| --- | ---: | ---: | ---: | ---: |
| Passive | 0.81 | 2.15 | 0.0364 | 0.0364 |
| Flagellum | 15.85 | 42.21 | 0.7138 | 0.7138 |
| Crawl | 2.70 | 2.40 | 0.0364 | 14.1127 |

[Swimming](../../../src/microbe_stage/MicrobeInternalCalculations.cs) divides
thrust by estimated mass. The flagellated design gets (990 + 1,000) / 2,788.
For both swimming designs the estimated mass is within 0.001% of the live
shape mass. The [physics step](../../../src/native/physics/PhysicalWorld.cpp)
applies an impulse scaled by the step length divided by 1/60 s. Repeated
impulses, inertia and damping determine live speed. Both swimmers covered
59.13 units/s per raw score unit late in the run. The injector uses the raw
score, without the editor's display multiplier.

[SurfaceActivity](../../../src/auto-evo/simulation/SurfaceActivity.cs) originally mixed
2% of the swim score with 98% of the locomotive speed multiplied by six.
For this crawler that gives 0.02 × 0.0364 + 0.98 × 2.4 × 6 = 14.113.
The conversion of six is about 355 times the measured 0.01691 score units
per world unit/s for these swimmers. This factor applies to the crawling
term alone. The [earlier study](pilus_activity.md) measured the share of
propulsion from crawling and left the speed conversion untested. The pilus
body's actual shape mass also exceeded its estimate by 26%, but mass only
affects the 2% swimming contribution here.

### How speed changes the forecast

Hold passive prey, one expected opponent, behaviour, weapon and ample ATP fixed.
The [injector schedule](../../../src/auto-evo/simulation/InjectorHunt.cs) halves
each speed for activity 100/400. Pursuit equals 0.25 × speed / (speed + 6).
It increases the rate of meeting prey, the chance of lining up the port and
the time spent in contact. The last two rows are offline calculations changing
only the multiplier on the hunter's crawl speed.

| Hunter | Pursuit | Alignment | Contacts with a strike/day | Chance of another strike | Kills/day |
| --- | ---: | ---: | ---: | ---: | ---: |
| Flagellum | 0.0140 | 25.7% | 0.200 | 49.5% | 0.099 |
| Crawl, original ×6 | 0.1351 | 31.8% | 0.680 | 53.9% | 0.366 |
| Crawl, ×1 | 0.0410 | 27.0% | 0.294 | 50.5% | 0.149 |
| Crawl, either swimmer's measured conversion | 0.00084 | 25.0% | 0.156 | 49.0% | 0.076 |

The 3.71-fold advantage comes mostly from **starting successful contacts**.
The search term contributes a factor of 2.85 and alignment another 1.24.
Closing barely changes and weapon availability reduces the advantage slightly.
Together they give 3.41 times as many starts. Retention supplies the remaining
factor of 1.09. Removing only the six still favours crawling. Using consistent
units reverses the ranking in this calculation. The separate glucose budget
can suppress swimming attacks altogether.

### Closing the gap and aiming

Each row covers 144 wider starts, with both participants making ATP from
glucose. During armed pursuit before the first hit, outside striking range,
measure travel along the path, its projection toward the prey and the actual
drop in distance to that moving prey, in world units/s.

| Hunter | Currents | Path | Toward prey | Closing | Reached | Hit | Kills |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Flagellum | On | 8.85 | 6.66 | 5.88 | 81 | 71 | 50 |
| Crawl | On | 2.01 | 1.98 | 1.00 | 17 | 4 | 1 |
| Flagellum | Off | 8.90 | 7.72 | 7.05 | 86 | 82 | 69 |
| Crawl | Off | 2.12 | 2.10 | 1.49 | 42 | 14 | 5 |

Removing current impulses on both sides gained crawlers 34 approaches into
reach and lost nine. They gained four kills and lost none. Swimmers gained
28 kills and lost nine. The ranking survived removal of drift.

An [anchor](../../../src/microbe_stage/PilusAttachment.cs) fixes the body
orientation on the bed. The cell can crawl toward a target while its
[front port](../../../src/microbe_stage/InjectorCombat.cs) points away.
With currents, all 13 crawler trials that reached but never hit had at least
one armed pose where directing the port toward the prey intersected its
body. The sampled original orientation intersected in only one of those
trials, even counting disarmed poses. Without currents the corresponding
counts were 28 of 28 and two of 28. At six units in still water against
activity-zero prey, all 12 crawlers reached the target and only three hit.
These ray queries identify opportunities. They do not simulate the time
or cost of turning or predict the extra kills a change would deliver.

### Following a wounded target

With currents, 56 of 60 second hits by flagellated hunters in wider starts
followed a break in reach. Every break included at least half a second
outside reach. The median longest break was 1.75 s and the median peak
distance beyond reach was 2.58 units. In 47 cases prey went at least one
unit beyond reach. This rules out a single tick at the range boundary as
the usual explanation.

In all 56 the injector was briefly disarmed while apart. In 55 the AI still
had the prey selected at every sampled tick outside reach. The
[AI](../../../src/microbe_stage/systems/MicrobeAISystem.cs) can retain a
focused target even while declining to attack it. In 55 returns the prey
was still injured immediately before the second hit. Of 50 total kills,
46 followed such a return between the first two hits and **42 needed just
one strike in the final bout**. A fresh target takes at least two. The
forecast requires the whole sequence within a single contact and carries
no damage to a later encounter. Without currents, 72 of 74 second hits
followed separation and 66 of 69 kills had one strike in the final bout.
These returns persist in still water. The isolated pair cannot tell us how
often a hunter would switch to a different prey in a crowd.

## Injector motility calibration

**Live Godot 4.8 .NET and Auto-Evo on codex/predation-motility after bc78bb314.**
The [protocol](../../evolution_lab.md#injector-motility-calibration) tested 16 hunter
and prey combinations across 36 wider and 12 close starts on an unobstructed
seafloor. We ran each start twice, giving 1,536 distinct trials. Both cells
received glucose throughout. In the glucose arm they had to produce their own
ATP. The powered arm also refilled both ATP stores each tick.
No hunter died and all prey deaths were credited to the injector.

Each row below covers 144 wider starts and counts trials reaching each stage at
least once. A hit requires the front port to line up with the prey. The last
columns compare kills per 60 seconds of elapsed hunter time with the opening
`InjectorHunt.Plan` rate weighted by that same exposure. Auto-Evo receives one
prey per water sample and the corresponding energy budget.

| Supply | Hunter | Armed | In reach | Hit | Second hit | Kills | Live/day | Plan/day |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Glucose | Activity 0 | 77 | 31 | 24 | 13 | 3 | 0.021 | 0.082 |
| Glucose | Passive | 70 | 31 | 24 | 15 | 6 | 0.042 | 0.082 |
| Glucose | Flagellum | 88 | 81 | 71 | 60 | 50 | 0.449 | 0 |
| Glucose | Crawl | 66 | 17 | 4 | 1 | 1 | 0.007 | 0.340 |
| Powered | Activity 0 | 72 | 38 | 37 | 33 | 30 | 0.235 | 0.082 |
| Powered | Passive | 66 | 33 | 32 | 25 | 24 | 0.187 | 0.083 |
| Powered | Flagellum | 56 | 45 | 43 | 41 | 41 | 0.380 | 0.105 |
| Powered | Crawl | 62 | 12 | 3 | 1 | 1 | 0.007 | 0.340 |

**Changing only the hunter.** Against passive prey on glucose, adding a flagellum
gained 20 kills and lost none across 36 matched starts. The powered forecast
favoured crawling over flagella by 0.366 to 0.099 kills/day against passive
prey. Live powered crawlers landed no hits on those prey. Flagellated hunters
killed 14 (0.599/day). The ordering also held at six units. Over the 48 close
starts against all prey, flagellated hunters killed 21 on glucose and 36 when
powered, compared with two and one for crawlers.

**Changing only the prey.** Glucose-fed flagellated hunters came within reach
in 21 of 36 starts against passive prey and 21 against flagellated prey.
Hits fell from 21 to 11 and kills from 20 to two. The flagellum saved the
prey in 18 matched starts and cost it none. With ATP refilled, kills fell
from 14 to zero. The powered forecast went the other way, from 0.099 to
0.135 kills/day. Extra encounters outweighed its escape penalty. This panel
measures the consequences of movement, including drift out of range. It
cannot distinguish deliberate evasion from ordinary swimming.

**Losing and recovering contact.** Flagellated hunters hit prey in 71 wider
glucose trials. In only ten did the prey stay within reach for the next 2.5
seconds. Yet 60 had another strike, 56 after leaving reach. In the powered arm,
ten of 43 held and 41 struck again. Treating every separation as the end of a hunt
misses returns to a wounded target. Holding alone also proved insufficient.
In all twelve close activity-zero pairs the glucose hunter hit and stayed in
reach through one nominal cycle. Ten struck again after a median 7.275 seconds
and none killed. All ten gaps exceeded the five-second healing cooldown. All
twelve powered pairs ended in kills with a median 2.55 seconds between strikes.

**Energy and movement.** The glucose forecast gives the flagellated hunter
2.4 ATP/s production, 1.05 stationary demand and 1.75 for movement. The
resulting −0.40 ATP/s stops the schedule before any shots. Live glucose
hunters with a flagellum spent 81.4 ATP/day moving, versus 105 budgeted,
and spent 60% of their time below 10% ATP. Powered movement cost 426.2
ATP/day. Even at activity zero, live glucose hunters spent 12.0 ATP/day
moving against a zero movement budget. Hunting can take priority over resting.

The seafloor speed inputs before weighting by activity were 14.11 for
crawling and 0.714 for a flagellum. Live glucose hunters travelled 2.27
and 7.93 units/s respectively, including currents. Crawlers spent 96.6% of
their time attached. These speed inputs and observed paths have different
units and reversed rankings. Calibration needs a common movement measure.

**Limits.** A single target can leave the sample. Across the four hunter designs
on glucose, prey spent 58–69% of observed time outside the 95 × 95 square
centred on the hunter. Counting only time inside still gives 1.17 kills/day for
flagella and 0.023 for crawling. With powered flagellated hunters, prey spent 92% outside,
so the powered comparison is particularly sensitive to replenishment. Use
the rankings and matched outcomes to diagnose the model. These trials do
not estimate population-level mortality or a replacement encounter coefficient.
No balance parameters changed.

## Estuary invasions

**Headless experiment on codex/contractile-injector after 8bc5fed4e.** Use the
[reserve panel](#glycogen-and-injector-specialisation) to find dense prey fields.
Exclude the entire vent biome. Measure opening cells/µL before hunting, in each
habitat separately. Count oxygenic energy by realised sunlight awards with
neither iron nor sulphide as donor. In 15 of the 36 histories at least one
habitat reached 500 cells/µL with ≥50% oxygenic energy. Eight sustained both
conditions in one place for five censuses, all in estuaries. Six reached
1,000, none for five censuses. The two arms share their initial maps.

**Opportunity.** In sunlit origin 104 with granules, patch 29 at the river
mouth sustained 952–1,746 cells/µL over G9–13. Injector carrier 51 faced a
mean 1,045 other groups/µL, compared with 696 for vent origin 104 ID 2 at the
alkaline vent in patch 6 over G16–20. Count a colony as one group. Despite
the abundance of potential targets, ID 51 made 0.031 kills per hunter-day
and earned 0.57% of its energy by injection. It lacked glycogen and adhesive
pili and earned 97.0% from oxygenic photosynthesis. Among 156 habitat
censuses meeting both thresholds in the reserve arm, none had a resident
with both granules and an injector.
High cell density alone cannot explain where hunting specialists appeared.

**Transplants.** In the arm with wild granules, take every estuary with a
qualifying five-census window. Rebuild the preceding checkpoint from seed
and match its species, patches, events and turn seeds. Choose the most
abundant surviving wild oxygenic phototroph at the river mouth as the
resident template. These seven sites represent four worlds.

| Origin | Seed | Patch | Checkpoint | Resident ID |
| --- | ---: | ---: | ---: | ---: |
| Sunlit | 103 | 6 | 12 | 2 |
| Sunlit | 103 | 15 | 12 | 47 |
| Sunlit | 104 | 29 | 8 | 5 |
| Vent | 101 | 31 | 11 | 3 |
| Vent | 106 | 8 | 9 | 2 |
| Vent | 106 | 11 | 10 | 2 |
| Vent | 106 | 15 | 10 | 2 |

In each copy introduce one new species at 1 cell/µL in the target patch
only. Test the G20 vent specialist (vent origin 104 ID 2), the same hunter
with only the resident's environmental tolerances, the resident with the
donor's injector, pilus, glycogen and behaviour, and the same equipped
resident without thylakoids. Pair each with a copy that starts without the
injector. Run five normal turns with matching seeds. Keep migration,
selection, equipment costs, acquisition, damage and per-species removal
unchanged. Failed splits get no in-place retry. Use the introduced ID's
patch density after migration, excluding daughter IDs. Resource allocation
can give rare clades an immediate share of local production. The first
jump is ecological support over a generation.

**Five evolving turns.** Count a persistent specialist if the same ID in the
same habitat holds the predator role, earns at least 30% of local energy
from injections and survives at ≥1 cell/µL for all five censuses. The diet
column pools awarded energy across both habitats in each patch and takes
the median over the seven sites at the fifth census.

| Introduced design | Median cells/µL | Control median | Denser than control | Injector diet | Persistent specialists |
| --- | ---: | ---: | ---: | ---: | ---: |
| Original vent hunter | 4.04 | 0.066 | 7/7 | 63.1% | 5/7 |
| Vent hunter with local tolerances | 5.60 | 0.139 | 7/7 | 58.5% | 5/7 |
| Local phototroph with hunting equipment | 377.62 | 47.11 | 5/7 | 24.1% | 0/7 |
| Same local design without thylakoids | 7.84 | 0.424 | 7/7 | 52.2% | 5/7 |

All seven estuaries supported a specialist in at least one design. The
original hunter qualified in both sunlit 103 sites, sunlit 104, vent 101
and vent 106 patch 11. Changing its tolerances exchanged sunlit 104 for
vent 106 patch 8. The local design without thylakoids qualified in both
sunlit 103 sites, vent 101 and vent 106 patches 11 and 15.

All 28 armed colonists still had the injector and granules at the fifth
census. Twenty-seven finished above their introduction density. None received
inward migrants in the founding patch. Five controls acquired injectors,
including both local phototroph controls that beat their paired armed start.
No control qualified for five censuses. The pairs test the effect of initial
equipment in evolving communities. Later adaptations and competition can
differ even with shared turn seeds.

**Late specialisation.** After seeing the first late gains, continue both
arms when the armed lineage qualified for the last three censuses but had
yet to complete five. All three selected pairs ran two more turns. Both
local phototrophs in sunlit 103 completed five at G19. Patches 6 and 15
ended at 234 and 352 cells/µL, with 53% and 63% injector energy. Their
controls ended at 11.6 and 11.4 cells/µL. In sunlit 104 the local design
without thylakoids completed five at G14 and reached 12.1 cells/µL and 77%
injector energy at G15. Do not pool these selected extensions with the
fixed five-turn comparison.

**Which return matters?** Hold firing costs, other awards, competition
and incoming deaths fixed in the fifth census. Remove each injector return
in turn and recompute surviving density before migration. Across the seven
armed local phototrophs the median losses were 91.4% without prey nitrogen,
0% without prey phosphorus and 0% without prey energy. Outcomes vary.
In sunlit 103, removing nitrogen cost 96–97% and removing energy cost
52–59%. The original vent hunter lost a median 63.1% without prey energy.
These marginal losses can overlap. They measure dependence at the observed
allocation, before any response by competitors.

**New ecological solves with designs held fixed.** Reallocate food and
water across the connected map. Compare firing, silencing the new ID only
in the target patch, removing its weapon and removing just the granules.
These are one-step tests before migration. At introduction densities of
0.1, 1 and 10 cells/µL, the original hunter grew in all 21 trials and
declined in every silent or weapon-free counterpart. At 1 cell/µL it
reached 1.41–1.87 firing and 0.42–0.89 silent. Its overall tolerance
score at the river mouths was 0.656–0.675, above the 0.5 minimum. Local
temperature or pressure tolerances each improved support at six sites,
leaving patch 8 of vent 106 unchanged.

At 1 cell/µL the equipped local phototroph had less support than an
unmodified copy of its local host in all seven estuaries. It beat the
same equipped design with the injector removed in two. Only four of
the 28 introduced designs benefited from granules on arrival. Repeat
the solve from each fifth-turn armed checkpoint at the actual new
density. All 28 supported more cells firing than either silent or
without the injector. Granules helped in 21. The first and last
comparisons also differ in resident designs, competitors and resources.

**Descendants.** In sunlit 104 patch 29 and vent 106 patches 8 and 15,
direct daughters of the original vent transplant retained the injector
and granules and acquired thylakoids. At the fifth census those daughters
reached 322, 528 and 492 cells/µL respectively. They earned 66–80% of
their local patch energy from oxygenic photosynthesis and 15–30% from
injections. Counting all descendants, the original vent treatment still
beat its control at every site.

**Scope.** These were assembled designs. The experiment demonstrates
establishment once present, leaving the probability of assembling a
viable hunter through ordinary mutations open. All 28 pairs and three
selected extensions matched turn seeds. The 292 evolving censuses passed
the accounting checks for 411,425 energy sources, population flows,
predation and elemental budgets. Local records, the archived assay and
replay instructions are under `reports/lab/estuary-invasion/`.

## Glycogen and injector specialisation

**Implemented and tested on codex/contractile-injector after 8bc5fed4e.**
Compare the same [metabolic forecast](#glucose-from-injector-kills) with and
without wild access to [Glycogen Granules](../systems/cellular_biology.md#glycogen-granules).
Use the [paired lab procedure](../../evolution_lab.md#paired-carbohydrate-reserves)
for seeds 101–106 from vent, tide-pool and sunlit origins. All 18 pairs ran
20 generations with shared initial worlds and turn seeds. Both arms have N and P
recovery, per-species removal and no failed-split retries. The injector proposal
probability and damage are unchanged. The control reproduced all 378 earlier
metabolic snapshots excluding time, memory and the treatment flag. Across 720
evolving censuses the accounting checks found no errors in 648,512 energy sources
or the demographic, prey and material ledgers. Local records are under
`reports/lab/reserve-evolution/`.

**Live AI.** Give the reference prey 0.75 glucose before rupture. Follow a
single uncontested AI hunter with empty food stores in six paired encounters.
Each victim released 1.579 glucose including structure. At 90 seconds the
ordinary hunters had collected 1.047 (66.3%), used 0.379 and stored 0.668
on average. Hunters with granules collected 1.579 (over 99.99%), used 0.385
and stored 1.194. The gain was predominantly food available for later use.
The population forecast uses structural carbon alone.

| Across 18 worlds per arm | Baseline | Granules available |
| --- | ---: | ---: |
| Hunter-days per lethal injection | 0.777 | 0.880 |
| Used carbon / body carbon killed by injection | 26.09% | 30.16% |
| Carrier density dependent on injector energy | 1.93% | 2.51% |
| Five-census local injector specialists | 16 | 12 |
| Same patch and habitat throughout | 12 | 11 |
| Same site outside vent habitats | 3 | 7 |
| Same site at ≥1 cell/µL throughout, any habitat | 7 | 3 |
| Same site at ≥1 cell/µL throughout, outside vents | 0 | 0 |
| Five-census range-wide injector diets | 5 | 5 |
| Independent injector acquisitions | 99 | 95 |
| G20 wild injector carriers | 249 | 258 |
| G20 wild species | 2,141 | 2,061 |

Pool ledger amounts for the first three ratios. Hunter-days per kill and the
fraction of body carbon used each rose in 13 pairs. The number of abundant
same-site specialists fell in four pairs and tied in 14. Final richness fell
in 11 pairs and rose in seven, with a median change of −2.5 species. Changing
the mutation pool changes later draws and competitors. The paired differences
include those changes as well as any direct effect of storage.

Wild cells gained granules 39 times excluding inheritance. At G20, 68 wild
species carried granules in 13 worlds. Just seven carried both systems, in
three worlds. Only these three worlds recorded support above one hunter-day
per kill. That excess contributed at least 14.3% of all injector support in
the treatment. Vent seed 104 alone accounted for 80% of the excess.

**Beyond the vents.** Use the same 30% diet and local predator role for five
censuses. Keep simultaneous sites separately. The 1 cell/µL floor describes
abundance and has no effect in the game. Exclude alkaline vents, black smokers
and diffuse vents. The largest five-census minimum among the seven remaining
specialists was just 0.0000333 cells/µL, at a tide-pool spring in seed 102.
Four of the seven qualified outside vent patches entirely.

Dropping the predator role requirement, the best sustained injector share
among abundant hunters outside vents was 24.9% in background water of a vent
patch. Outside the entire vent biome it was 12.5%. Only two IDs carried both
systems there for five censuses at ≥1 cell/µL. The better of those, tide-pool
seed 101 ID 2, averaged 2.39 hunter-days per kill at a spring but made just
0.049 kills per opening hunter per day. Its diet averaged 13.2% injector energy.

**One successful hunter.** Vent seed 104 ID 2 acquired granules at G11.
Its range-wide injector share rose from 14.8% at G10 to 35.0% at G11 and
stayed above 30% through G20. It reached 69.5% across its range at G20.
In patch 6 at the alkaline vent, G16–20 averaged 0.366 kills per hunter
per day, 2.44 hunter-days per kill and 82.0% injector energy. Minimum local
density there was 1,015 cells/µL. This lineage also qualified at black
smokers and diffuse vents. No other abundant specialist carried granules
throughout a qualifying window.

**Does storage help the same hunter?** Freeze each G20 community. Give each
wild injector carrier its actual opening density and settled water, then add
or remove just the granules. Repeat with the carrier's injector silent.
Sum local surviving densities with habitat area weights across its patches.
Count an advantage above a relative tolerance of 0.000001. These trials
measure immediate performance. They do not include proposal or split rules.

Of the seven actual carriers of both systems, five retained more surviving
density with granules. All five advantages disappeared when silent. Of the
other 251 injector carriers in the same arm, 65 would have benefited from
granules and 38 of those gains required firing. In the control, adding
granules helped 72 of 249 carriers. For seed 104 ID 2, the sum rose from
40.20 to 66.60 with granules. When silent it fell from 17.80 to 16.91.

**Prey.** For continuing IDs that lost at least 1% of opening density to
injectors, compare armour and pilus adhesion at the next census. The control
had eight armour and six adhesion gains in 816 observations. With granules
there were eight of each in 971 observations. All 16 came after G16, too
late for five observations in the original panel.

At G20 each of the 16 still had the increased trait. Compare the current
design with its previous wall or adhesion level, keeping other changes.
Test the weighted range-wide selection rate with provisional water, then
repeat with all opposing injectors silent. Seven of the eight higher walls
won only under fire. The eighth lost both comparisons. All eight adhesion
increases helped even without opposing injections. This measures the value
of keeping a defence at G20. It cannot establish why the trait first spread.

**Selected follow-up.** Continue copies of both vent seed 104 checkpoints
through G24 with matched turn seeds. This pair was chosen for the successful
hunter after inspecting G20. The hunter's range-wide injector diet reached
81.8% at G24. In background water in both vent patches 6 and 24, it first
completed five qualifying censuses at G21. Minimum densities at these sites
over G20–24 were 10.21 and 10.75 cells/µL. No control hunter did so. Neither
world had an abundant five-census injector specialist outside the vent biome
through G24. Background water shares a patch population with the outlets.
These observations do not establish independence from the vent populations.

**Did that hunter select for stronger walls?** In vent seed 104 four prey
increased peptidoglycan armour from one to two points. ID 35 changed at G17,
ID 62 at G19 and IDs 30 and 32 at G20. Hunter 2 caused 67–92% of their
injector losses in the preceding census. All four retained the upgrade
through G24.

Reload each preceding checkpoint and offer the evolved design against its
parent in isolation. All four upgrades won with normal firing. They reduced
lethal injections by 30.8–40.2% and improved the weighted selection rate by
0.26–0.66%. Silencing only hunter 2 reversed all four decisions, with rate
changes of −0.26 to −0.19%. These small advantages concern selection over a
generation. Immediate surviving density actually fell by 0.15–0.41% in the
normal trials. All four control wall gains retained for five censuses by G20
also required opposing fire to win, three of them from their main attacker.
There is evidence for selection by individual hunters in both arms, but no
increase in the total number of wall gains with granules.

## Glucose from injector kills

**Live recovery.** Repeat the [eight scavenging treatments](../../evolution_lab.md#scavenging-through-division)
on seeds 101–106. The reference victim had empty stores. Its calibrated structural
inventory released 0.904 glucose in place of the previous 27.54. Ammonia and
phosphate remained at 15.30 each. All 48 encounters balanced across the jet,
fragments, clouds, digestion and uptake. The 36 surviving hunters completed
the two nutrient budgets at division. See `reports/lab/fuel-evolution/live/`.

At 90 seconds the uncontested AI had recovered over 99.99% of released glucose
in all six trials, with means of 0.379 used and 0.525 still stored. Its prey
paid 83.8% of division ammonia and 85.0% of phosphate. The waiting hunter used
0.279 glucose and stored 0.625. Both survived all six encounters. The AI's
absolute glucose intake fell from about 1.05 to 0.904. The smaller inventory
explains the improvement in recovered fraction. With a rival engulfing the
fragment, the original attacker took just 7.66% of released glucose on average
and died in all six trials. It previously survived all six.

**Wild evolution.** Compare the previous cloud inventory and fixed price
with [metabolic pricing](../../evolution_lab.md#paired-injector-energy).
Run seeds 101–106 in vents, tide pools and surface water for 20 generations.
The 18 pairs share opening species, patches, turn seeds and build. Both recover
N and P, use per-species system removal and keep failed-split retries off.
Acquisition and damage are unchanged. The 378 control snapshots reproduce
the earlier public cloud arm apart from timing, memory and new diagnostic
fields. Local reports are in `reports/lab/fuel-evolution/`.

| Across 18 worlds per treatment | Fixed | Metabolic |
| --- | ---: | ---: |
| Hunter-days paid per lethal injection | 0.016 | 0.777 |
| Carbon used / killed body carbon | 1.90% | 26.09% |
| N and P collected / killed body N and P | 56.3%, 56.6% | 62.2%, 62.7% |
| Carrier density dependent on injector energy | 0.040% | 1.93% |
| Wild IDs meeting the local energy test | 0 | 16 |
| Same patch and habitat throughout | 0 | 12 |
| Wild IDs meeting the range-wide energy diet test | 0 | 5 |
| Wild IDs dependent on injector nutrients | 2 | 2 |
| Independent acquisitions | 91 | 99 |
| Still carried at the fifth census / eligible | 68/78 | 79/90 |
| Wild carriers at G20, including upgraded | 220, 14 upgraded | 249, 38 upgraded |
| Wild species at G20 | 2,115 | 2,141 |

Pool body amounts, density and kills across censuses for the first four
rows. Hunter-days are energy awards divided by the receiving cell's cost
after nutrient limits. Measure energy dependence separately by withholding
that return while retaining the collected nutrients and other claims.
Support per kill, used carbon fraction and energy dependence each rose in all
18 pairs. The G20 median injector share of wild carriers' energy rose from
0.050% to 2.37%. Final richness rose in nine pairs, fell in six and tied
in three. The paired median difference was +0.5 species.

**Which specialists persisted?** Require at least 30% injector energy
in a local predator niche for five consecutive censuses of the same wild ID.
Eight metabolic worlds qualified. Thirteen of the 16 IDs still qualified
at G20. Tightening this to the same patch and habitat leaves 12. For each,
take its best five-census minimum surviving density in a single qualifying
habitat. Seven minima were 23.97–351.81 cells/µL and the other five were
below 0.001. The separation is descriptive. No abundance cutoff determined
the original specialist count.

All seven substantial streaks occurred in 1% habitats. Five were at alkaline
vents and two at black smokers. World origin alone misses those sites. All
seven retained more surviving density in a G20 replay with firing than when
silenced or when the system was removed. Across *all* G20 carriers, firing
helped 221/249, up from 130/220. Carrying the system beat removal for 88/249,
up from 38/220. Each replay varied just one carrier at a time.

Range-wide specialization is much weaker. All five IDs with a 30% injector
diet across the range for five censuses were tiny by their last armed census
(below 0.000001 cells/µL). Six IDs lost at least 30% of surviving density
for five censuses when withholding just injector energy. One of these,
vent seed 104 ID 33, retained 0.155 cells/µL and took 53% of its energy from
injections at G20. Its range-wide diet cleared 30% for four consecutive censuses.

**Defensive responses.** Look for a stronger wall or more adhesive pili
in a continuing prey ID one census after injectors killed at least 1% of its
opening density. Among 613 control opportunities there were two wall and
one adhesion gains. Among 816 metabolic opportunities there were eight wall
and six adhesion gains. Nine metabolic gains came too late for five observations.
All five with enough follow-up retained the increase. These are repeated
observations within related communities.

For every retained gain reproduce the preceding checkpoint, offer just the
evolved design and run range-wide selection with provisional water. Repeat
with the largest prior attacker silent and then with all other species'
injectors silent, preserving construction costs. Results in `selection.csv`
show the change in weighted selection rate relative to the old design.

| Origin, seed, prey ID, generation | Trait | Normal | Main attacker silent | All opponents silent | Fewer lethal injections |
| --- | --- | ---: | ---: | ---: | ---: |
| Vents 102, ID 13, G13 | Armour | +1.565% | −0.402% | −0.402% | 28.3% |
| Vents 105, ID 17, G10 | Armour | +0.083% | −0.330% | −0.374% | 49.9% |
| Vents 105, ID 5, G14 | Armour | +0.504% | +0.393% | −0.358% | 49.2% |
| Tide pools 101, ID 9, G12 | Armour | +0.047% | −0.537% | −0.537% | 41.3% |
| Tide pools 101, ID 2, G15 | Adhesion | +2.873% | +2.769% | +2.054% | 10.7% |

All four thicker walls required opposing injectors to win. In vents 102
and tide pools 101 the principal attackers themselves met the local specialist
test during the run. Only one wall increased immediate surviving density.
The others won through the selection rule despite construction costs.
The two retained control gains reproduced the earlier vent 102 wall and tide
pool 101 adhesion results. The shared vent case is one event seen in both arms.
Neither retained adhesion gain required opposing fire. These replays establish
specific benefits of defence. Longer independent runs are needed to test
reciprocal escalation.

## Evolution with corpse clouds

Compare the [public spill estimate](../systems/auto_evo.md#feeding-at-a-corpse-cloud)
with the previous whole-meal interception model. Use [paired clade histories](../../evolution_lab.md#paired-corpse-clouds)
from vents, tide pools and surface water, seeds 101–106 through generation 20.
Both arms recover nitrogen and phosphorus. Match starting species, patches, turn seeds and build.
Keep per-species removal, normal acquisition and damage, and no failed-split retries.

**Definitions.** Follow the same wild ID for five consecutive censuses. The energy
test requires at least 30% of energy from injectors in a local predator niche.
The nutrient test requires at least 30% of surviving density across the range to
depend on injector N and P. Withhold those inputs while keeping kills, water shares,
other claims and operating costs fixed. This measures dependence on the meal.
Removing the weapon also changes construction costs, resource competition and
incoming attacks.

**Material and dependence.** Pooled across all generations, hunters collected
56.3% of the nitrogen and 56.6% of the phosphorus in their injector kills,
up from 21.2% each. Collection improved for both elements in all 18 pairs.
Realised carbon fell from 17.3% to 1.9%. Storage and use now cap glucose
collection even if the attacker can intercept the entire jet. The median
fraction of wild carriers' surviving density dependent on injector nutrients
rose from 0.62% to 2.67% across worlds. It rose in 16 pairs and fell in one.
Pooled dependence rose from 1.27% to 8.83%, or from 1.65% to 4.26% with
tide pool 101 excluded.

| Measure across 18 worlds per arm | Previous recovery | Public cloud |
| --- | ---: | ---: |
| Independent acquisitions | 90 | 91 |
| Acquisitions still carried at the fifth census, eligible only | 62/74 | 68/78 |
| Daughters inheriting the system | 93 | 181 |
| Wild carriers at generation 20 | 147 | 220 |
| Upgraded carriers at generation 20 | 12 | 14 |
| Sustained injector energy specialists | 0 | 0 |
| Sustained injector nutrient specialists | 0 | 2 |
| Wild lineages at generation 20 | 2,096 | 2,115 |

Carrier counts rose in nine pairs and fell in six. The median paired difference
was half a lineage. Wild richness rose in eight, fell in seven and was unchanged
in three, with a median difference of zero. The longest energy-specialist
stretch was three censuses. Withholding energy alongside N and P identified
the same two sustained specialists.

**Two distinct routes.** Vent seed 102, ID 14 acquired the injector at generation
6 in both histories. With public recovery, phosphorus supported 31.6–57.6% of
its surviving density over generations 9–18. Its injector energy share stayed
below 0.4%. In the control, nutrient dependence reached 30% for only two
consecutive censuses. Tide pool 101, ID 27 depended on nitrogen in generations
14–20, peaking at 59.5% dependence with an injector energy share below 0.1%.
Neither upgraded the injector during those stretches.

**Inheritance.** Tide pool 101 ended with 15 carriers in the control and 61 with
public recovery. In the latter, 58 of the 61 including ID 27 descended from
ID 2's first-generation acquisition. There were three independent acquisitions
and 74 inherited gains versus six and 13 in the control. Treat all descendants
as one family when assessing recurrence.

**Is it worth keeping?** In [frozen replays](../../evolution_lab.md#frozen-injector-replays)
of every generation-20 carrier, firing improved surviving density over a silent
weapon for 130/220 carriers with public recovery and 115/147 controls. The
stricter test includes the cost of the weapon. Keeping it beat removal for
38/220 carriers in 13 worlds, up from 7/147 in six worlds. Of the other 182,
173 did worse and nine were similar. Replaying a survivor says nothing about
carriers already lost.

Both specialists still benefited in this comparison. The vent hunter supported
0.0763 cells/µL compared with 0.0651 stripped (+17.2%). The tide-pool hunter
supported 3.211 compared with 1.301 (+146.8%). These are patch means including
empty patches. The normal selection rule also weighs division rate and uses
provisional water. Offered alone at this late census, removal won for the vent
hunter and lost for the tide-pool hunter.

**Prey.** A heavy hit killed at least 1% of opening density through injection.
Compare the next census of the same ID, excluding splits. Armour increased
after 2/613 heavy hits with public recovery and 6/272 under the old rules.
Adhesion increased after 1/613 and 0/272. Without a preceding hit of any size,
armour increased in 3/3,290 and 7/4,183 observations respectively, and adhesion
in 22/3,290 and 29/4,183. These are repeated observations. Half of the new
model's heavy hits came from tide pool 101 alone. The counts give little
evidence of a general rise in defence.

**Testing two observed adaptations.** Recreate the opening immediately before
each change. Species, patches and turn seeds matched every saved census through
that point. Advance a separate copy to recover the evolved design. Offer just
that design as a replacement at the parent's opening density, using provisional
water and normal range-wide selection. Repeat with the specialist silenced,
then with all other species' injectors silenced. Keep construction costs.

- In vent seed 102, ID 14 caused all of ID 13's injector losses in generation
  12, amounting to 3.17% of its opening density. ID 13 increased armour from
  one to two at generation 13 and retained it. In the replay the thicker wall
  cut lethal injections by 46.8% and increased the weighted selection rate by
  0.95%. Silencing ID 14 alone turned this into a 0.33% disadvantage. This is
  evidence for a specific defensive adaptation. Its immediate surviving density
  was still 0.33% lower with the thicker wall, since the wall also costs resources.
- In tide pool 101, ID 12 raised adhesion from one to two after losing 5.15%
  in generation 15. ID 27 caused only about 0.1% of those losses. The new design
  won by 6.41% with all attackers firing and by 5.91% with all other injectors
  silenced. This gain does not require predation.

**Checks.** All 36 worlds completed. The 288 control snapshots through
generation 15 reproduced the previous combined arm excluding timings, memory,
transfer order and added fields. Both surface seed 106 histories resumed from
generation 16. All 720 steps and 638,533 sources passed the lab audits.
The 9,399 local carrier replays used water solves of 4–29 passes. The batch took
25 min 45 s with six main workers. Median paired run time increased by 8.6 s.
Peak managed heap was 787 MiB. The local run is under `reports/lab/spill-evolution`,
with the comparison, defence replays and report in `analysis`.

| Origin | Median wild carriers at generation 20, old → new | Median paired change in wild richness | Median paired change in mean density (cells/µL) |
| --- | ---: | ---: | ---: |
| Vents | 7 → 8 | +1 | +0.026 |
| Tide pools | 10 → 18 | −1.5 | +1.991 |
| Surface | 7 → 6.5 | 0 | −0.247 |

## Scavenging after an injector kill

**Concentrated corpse clouds.** In six isolated encounters the AI took up
essentially **all 15.30 units each of released ammonia and phosphate**, including
the private jet. This funded **83.8% and 85.0%** of its respective division
requirements. Its glucose store filled by 15 seconds. After 90 seconds it had
accepted 1.05 of the 27.54 glucose units and 26.49 remained nearby for other
cells. All six hunters survived. The baseline AI recovered 0.30% and 0.34% of
the released nutrients and all six died.

Repeat the [eight conditions](../../evolution_lab.md#scavenging-through-division)
below with identical seeds, released inventories and division costs. Stop the
scripted attacker firing after its first kill to keep a nearby rival alive.
The numbers are means at 90 seconds or death in bag units, including the jet.

| Condition | Glucose received | Ammonia used for growth | Phosphate used for growth | Survived 90 s |
| --- | ---: | ---: | ---: | ---: |
| Equal volume, fragment sealed | 0.049 | 0.107 | 0.107 | 0/6 |
| Equal volume, waits | 1.029 | 15.300 | 15.300 | 6/6 |
| Equal volume, rival takes fragment | 0.386 | 0.130 | 0.127 | 6/6 |
| Triple volume, waits | 2.896 | 15.300 | 15.300 | 6/6 |
| Triple volume, takes fragment | 2.896 | 9.029 | 9.029 | 6/6 |
| Walled AI, steers throughout | 1.052 | 15.300 | 15.300 | 6/6 |
| Walled AI, stop at fragment release | 1.029 | 15.300 | 15.300 | 6/6 |
| Walled AI, hold through rupture then drift | 1.029 | 15.300 | 15.300 | 6/6 |

**What mattered.** A pilot kept the food in place and braked the attacker,
but left cells exposed to currents. The AI recovered only 2.18% of released
ammonia and 3.35% of phosphate. All six died. Sheltering the cell while its
membrane overlaps the spill let it keep feeding. At 15 seconds the AI had
already taken up 4.59 ammonia and 4.85 phosphate. Stopping the AI at fragment
release gave the same nutrient uptake in these close encounters. A separate
test checks that a bystander approaches a spill, feeds and flees a predator.

**Competition and growth.** Capturing a fragment after one tick left only
0.05 of each nutrient in public water. The rival spent 8.73 ammonia and
8.74 phosphate on growth. Taking the fragment secured food but cost the
triple-volume hunter some of it through digestive losses. Waiting over an
uncontested cloud gave the higher yield. All 42 surviving attackers needed
supplements to divide. Their growth accounts closed within 0.001 bag units.
The results measure a single finishing blow on stationary prey. They do not
establish wild kill frequency or how long a hunter can defend its food.

The local run in `reports/lab/corpse-clouds/` includes `pilot2/` with drift,
`paired/` with the concentrated clouds and shelter, and `comparison.csv`
matching the latter against the earlier baseline by seed and compound.

### Baseline with drifting fragments

**Result.** The public fragment supplied most of the food a stationary attacker
recovered. A reference-volume hunter waiting near the kill paid **2.22% of its
ammonia bill and 2.45% of its phosphate bill** for one division from that prey.
At triple volume, taking the fragment into the cell raised the shares to
**9.63% and 9.64%**. No hunter completed a division on the kill alone.

**Method.** [Live scavenging trials](../../evolution_lab.md#scavenging-through-division)
in headless Godot 4.8 used eight conditions for each seed 101–106. Start
in range of a stationary, 1 HP bacterium. Use the [same release](#injector-feeding-at-rupture)
of 27.54 glucose, 15.30 ammonia and 15.30 phosphate. The hunter has 10%
organic transport and 5% hydrolases. Start with empty food stores and no
other supply. Measure bag transfers through 90 seconds after fragment release
or death. The following means include the initial jet and later food. The first
five treatments hold the killing pose through rupture and let the cells drift.

| Condition | Glucose received | Ammonia used for growth | Phosphate used for growth | Survived 90 s |
| --- | ---: | ---: | ---: | ---: |
| Equal volume, fragment sealed | 0.049 | 0.107 | 0.107 | 0/6 |
| Equal volume, fragment venting | 0.408 | 0.399 | 0.440 | 6/6 |
| Equal volume, rival takes fragment | 0.394 | 0.183 | 0.170 | 6/6 |
| Triple volume, fragment venting | 0.716 | 0.949 | 0.981 | 6/6 |
| Triple volume, takes fragment | 2.819 | 4.651 | 4.659 | 6/6 |
| Walled AI, ordinary steering | 0.034 | 0.046 | 0.053 | 0/6 |
| Walled AI, stop at fragment release | 0.198 | 0.199 | 0.219 | 2/6 |
| Walled AI, hold through rupture then drift | 0.576 | 0.596 | 0.644 | 6/6 |

**Where the food went.** The equal-sized hunter collected an additional
0.359 glucose, 0.292 ammonia and 0.333 phosphate from the cloud. A sealed
fragment gave no further food and all six controls died after 40.45 seconds.
When a rival four times the prey's volume took the fragment, it spent 4.20
ammonia and 4.21 phosphate on its own growth. Both capture conditions initiated
ingestion one tick after release through the live engulfment system. They measure
the return from a successful capture. Natural capture frequency remains unknown.

The triple-volume hunter recovered about **30.4% of released ammonia and
30.5% of released phosphate** when it took the fragment. Of each nutrient,
0.496 entered in the jet, 8.48 vented and 6.32 went through digestion.
Venting continued inside the eater. Digestion deposited 3.63 of each, and
cloud pickup added 0.522 ammonia and 0.530 phosphate. The larger cell needed
48.32 of each to divide, compared with 18 for the reference hunter.

**Steering.** The three AI conditions used a wall to rule out engulfment.
At 15 seconds, before any deaths, ordinary steering collected 0.0128 ammonia
and 0.0184 phosphate after the jet. Stopping only at fragment release raised
these means to 0.0750 and 0.0928 with identical initial deposits. Holding
both poses from the hit through rupture, then stopping, yielded 0.270 and
0.318. Stopping also saves swimming ATP. Survival in this isolated sample
cannot establish the benefit of lingering when other food or threats exist.

**Division check.** Almost all deposited nutrients entered growth. Glucose
was spent on metabolism or retained in storage. After the isolated phase,
disable absorption and supply ATP and the remaining nutrients to survivors.
All 32 produced a daughter. For both nutrients the previous growth,
prey-funded growth and subsequent spending matched the division recipe
within 0.001 bag units. Growth in the 16 hunters that died never produced
a daughter. The experiment measures one finishing blow, with unchanged
acquisition, damage and split rules. It does not calibrate daily kill rates.
Local logs are under `reports/lab/injector-scavenging/`. The validated CSVs
and interactive report are in its `final/` subdirectory.

## Injector feeding at rupture

**Result.** Even with the wound in reach for the entire jet, an equal-sized
hunter with 10% organic transport and 5% hydrolases deposited **0.177% of
released glucose and 0.701% each of ammonia and phosphate**. The 45% accessible
share for that equipment greatly exceeds what the membrane can take in during
one third of a second. With the usual 90% corpse release, the deposits represent
0.159% and 0.631% respectively of the corresponding whole-prey inventories.

**Method.** [Headless Godot 4.8 tests](../../evolution_lab.md#live-injector-recovery)
used live Jolt strikes, 50 ms simulation steps and a reference-volume bacterium
with one cytoplasm at 1 HP. With empty food stores it released 27.54 glucose,
15.30 ammonia and 15.30 phosphate in bag units. Measure only the initial jet.
The controlled runs used seed 101. The flow account and the public fragment
together matched the opening release within 0.000004 units per compound.

| Hunter and contact | Glucose deposited | Ammonia deposited | Phosphate deposited |
| --- | ---: | ---: | ---: |
| Equal size, no organic transport | 0 | 0 | 0 |
| 5% transport | 0.01896 | 0.04171 | 0.04171 |
| 10% transport | 0.02528 | 0.05561 | 0.05561 |
| 10% transport, 5% hydrolases | 0.04875 | 0.10725 | 0.10725 |
| Same, left after 0.15 seconds of the jet | 0.02194 | 0.04826 | 0.04826 |
| Same, left before the jet and returned | 0 | 0 | 0 |
| Same, carcass spinning at 4 rad/s initially | 0 | 0 | 0 |
| Triple volume, can engulf, no organic transport | 0.22534 | 0.49575 | 0.49575 |

Free drift from rest matched held contact. Adding 0.5 of each compound to
the prey before the hit increased the release without increasing deposits.
A hunter starting full accepted no glucose but made room for both nutrients
before the jet. A separate fixed-capacity check rejected deposits into a full
store and accepted only the space available in a partly full one. A scavenger
could start engulfing the public remainder after both held contact and departure.

**AI movement before braking.** Six walled AI attackers with 10% organic transport and 5%
hydrolases started in striking range of stationary prey, seeds 101–106.
Pair each kill with the same encounter holding both poses at impact. With
ordinary steering, five of six got food. Mean deposits including the miss
were 0.01463 glucose and 0.03218 of each nutrient, **30% of held contact**
or **0.053% and 0.210% of the release**. All six held controls fed.
These are short-range finishing blows. The trials do not estimate kill
frequency, later use of debris or how much of a meal reaches division.
Local logs and the per-compound table are in `reports/lab/rupture-feeding/`.

## Prey nutrients

**Experiment.** [Four matched recovery settings](../../evolution_lab.md#matched-prey-recovery)
on Godot 4.8 .NET. Seeds 101–106 in vents, tide pools and surface water through
generation 15 gave 18 sets of four worlds. Use the combined clade treatment and
per-species removal from the first eligible turn. No failed-split retries, guaranteed
losses, acquisition changes or damage changes. The energy-only arm reproduced all
288 earlier default snapshots including G0 after ignoring timings, memory and
additional diagnostics. Each pair shared its opening and turn seeds.

**Result.** A hunter can depend heavily on prey phosphorus while getting little
energy from its injector. This advantage was rare. No wild ID sustained either
30% local injector energy or 30% range-wide survival dependence on injector
nutrients for five consecutive censuses. Across settings, 17 of 18 worlds
had carriers at G15. The combined setting changed final wild richness by a
median of zero species against energy alone. Three worlds gained species,
eight lost species and seven were unchanged.

| Recovery beyond energy | Final wild species | Final carriers | Held through five censuses / eligible acquisitions | G15 density from injector nutrients | Armour gains after heavy hit / opportunities |
| --- | ---: | ---: | ---: | ---: | ---: |
| None | 1,531 | 109 | 40 / 52 | 0% | 1 / 49 |
| Nitrogen | 1,530 | 125 | 40 / 51 | 0.53% | 1 / 47 |
| Phosphorus | 1,523 | 107 | 41 / 53 | 0.21% | 2 / 69 |
| Both | 1,514 | 109 | 42 / 53 | 0.92% | 2 / 69 |

Counts sum over worlds. Recovery also applies to conventional prey. For the
density column withhold only the injector nutrients, holding other claims,
incoming deaths and costs fixed. Sum the lost density and divide by pooled
surviving carrier density. The combined median among worlds with carriers
was 0.21%. The armour measure follows the same surviving ID one turn after
losing at least 1% of opening density to injectors. These few observations
share ancestry and provide little evidence of increased defensive selection.

**A concrete exception.** Vent seed 102, combined arm, ID 14 reached 33.2%
and 37.0% dependence in generations 12 and 13. At G13 it got just 3.55% of
its energy from injector kills. Withholding phosphorus alone cost 3.19 out
of 8.64 cells/µL summed across patches. Withholding nitrogen alone had no
measurable effect. This ID accounted for both observations above 30% out
of 618 combined-arm carrier censuses. It fell to 28.9% and 23.0% at G14–15.

**Does the weapon pay?** [Frozen replays](../../evolution_lab.md#frozen-injector-replays)
from each G15 checkpoint compare one further allocation. Firing beat silence
for 54/109, 85/125, 59/107 and 76/109 carriers in table order. Carrying and
firing beat removing the system for **1/109, 2/125, 5/107 and 5/109**.
In the combined arm all five wins came from just two vent worlds, seeds 102
and 104. ID 14 in seed 102 supported 28.9% more survivors firing than stripped.
Four other combined carriers tied removal within tolerance and 100 lost.
These replays test immediate survival at the saved density. The
[first live deposits](#injector-feeding-at-rupture) cover only part of the
feeding period assumed in the headless forecast.

The lab checked 395,930 sources across 1,080 turns without accounting errors.
All worlds reached low glucose. The player was absent by G3 in the surface
starts. Tide pool 104 showed an unrecovered population drop in all four arms.
Raw histories, paired tables, replays and the local report are under
`reports/lab/prey-recovery/`.

## Injector persistence under species removal

**Default change and comparison (P10).** Wild species now take turns sharing
up to eight **existing** mutation attempts per world per turn to try shedding
systems. The [earlier comparison](#removal-by-patch-or-species) found that
this gave species with small ranges more opportunities. Start as soon as a
draw qualifies. No system gets priority in play.

**Main result.** Injectors often persist without a survival advantage. Of 59
final carriers that had held one for at least five consecutive censuses on the
same ID, **49 never received a proposal to lose it during that stretch**.
Removing it increased surviving density for 48 of those 49 in the frozen
comparison. Selection can also reserve a useful loss for a split, preventing
the parent from shedding it.

**Design.** On `codex/contractile-injector`, `cc4e1a3b3` plus local changes,
run [three matched searches](../../evolution_lab.md#tracking-injector-persistence)
on build `b42283af06e2`. Use seeds 101–106 at vents, in tide pools and in
epipelagic water, combined clade dynamics through G15 (750 Myr), normal
hydrogen and phototrophy, with Heat excluded at the surface. Keep acquisition
weights, damage and recovery unchanged. Disable guaranteed removal and
failed-split retries. The former search has ordinary mutations only. The
diagnostic tries the injector first on a carrier's existing removal turn.

| Across 18 starts per search | Former search | Species default | Injector first |
| --- | ---: | ---: | ---: |
| New acquisitions | 81 | 74 | 87 |
| Armed daughters inheriting | 250 | 56 | 24 |
| Losses on continuing IDs | 16 | 20 | 46 |
| Extinct carriers | 9 | 1 | 2 |
| Final carriers | 306 | 109 | 63 |
| Worlds with final carriers | 18 | 17 | 16 |
| Acquisitions represented at G15 | 74 | 64 | 53 |
| Same ID retained for five censuses, gains through G11 | 51/59 | 40/52 | 26/58 |
| Median final share of wild density | 10.23% | 3.58% | 0.85% |

**Inheritance accounts for most of the difference.** The first two rows add
carriers and the next two subtract them. There were 194 fewer inherited
daughters and only four more shedding events under the default than under
the former search. The 109 final carriers include 49 inheriting descendants.
Of all 109, 84 descend from acquisitions by G11, including 59 on IDs that
themselves carried continuously for at least five censuses. Only 12 trace
back to gains in the last two censuses. No ID in any arm sustained the
predator role with at least 30% local energy from injectors for five censuses.

The default reduced final counts in 13 of 18 pairs (median change −8.5)
and density share in 14 (median −6.46 percentage points). Counts rose at
vents 101 and 104, tide pool 104 and surface 102 and 104. Tide pool 101 and
surface 106 alone account for 104 of the net reduction of 197. In tide pool
101 a single G1 gain accounts for all 67 former-search carriers at G15.
Under the default a better adaptation beat removal at G2. The same parent
shed the injector at G3 and still left seven armed descendants. These histories
diverge after the first changed draw. Their differences cannot be assigned
solely to injector removal.

| Median final carriers across six seeds | Former search | Species default | Injector first |
| --- | ---: | ---: | ---: |
| Vents | 11.5 | 4 | 4 |
| Tide pools | 9.5 | 5.5 | 1.5 |
| Epipelagic | 17.5 | 6.5 | 3.5 |

**Where loss stalls.** Count each wild carrier once per turn at opening.
Under the default, 460 of 503 openings had an eligible paid draw, 102 got
a turn and 25 targeted the injector. Including ordinary losses, just 43
openings produced a loss proposal. Of the 460 without one, 42 had no eligible
draw, 343 had a draw but no turn and 75 tried other systems. All 44 proposals
passed the local viability check. Counting each opening at the furthest stage
reached, four missed the shortlist, ten were reserved for splits, one had no
positive gain, eight lost to another improvement and 20 shed the injector.
None of the split proposals established an unarmed daughter in this arm.

**Targeting test.** The diagnostic targeted the injector in all 77 openings
where an armed species got a turn. Loss proposals reached 87 of 308 openings
including ordinary losses. The remaining 221 lacked either a draw (33) or
a turn (188). Relative to the default, final counts fell in 12 pairs, tied
in five and rose in one (vents 103), with a median change of −1.5. In-place
losses increased in 13 pairs. Acquisitions increased in seven and tied in
eleven. Later communities differed, so those extra gains need not be
reacquisitions by the same species.
The priority rule remains a lab diagnostic.

**Frozen G15 replays.** Replace one carrier at a time in 1,817 local comparisons
across all 18 default worlds. Active injectors produced fewer survivors than
removal for **105 of 109** carriers, similar densities for three and more
for one (vents 104, ID 26). Compared with silence at the same construction
cost, firing helped 54, hurt 34 and tied for 21. Median injector energy share
was 0.214% across the 17 worlds with carriers. These are independent,
one-census comparisons at fixed water supply. They cannot test benefits at
acquisition or indirect effects over multiple generations.

The separate next-turn selection screen uses provisional water and evaluates
the opening range. The default proposed and shortlisted injector loss for six
carriers. Four were reserved for splits and two won in-place replacement.
Offered alone, pure removal won for 63 and was reserved for a split for 46.
Appended after the ordinary shortlist, it would still win for **61**, including
the two ordinary winners. Few carriers lose a favourable comparison to a
better design in this replay. Many never get that comparison. The appended
offer bypasses the shortlist and does not change the history.

**Checks and limitations.** All 288 former-search snapshots matched the archived
budget experiment after excluding timing, memory, transfer order and new
diagnostics. The first targeted draws occurred at G2–G4. Both removal arms
redirected 1,806 attempts. Eligible draws and assignments matched up to the
first changed target, which differed in 15 pairs. The other three pairs
retained identical censuses. The 16 attempts per resident, patch cap of 64 and
shortlist cap of 20 held throughout. Different communities produced 2,527,
3,042 and 3,108 injector acquisition proposals under the same weights.

All 810 allocations converged in one to six passes. Audits checked 274,350
sources with no overdrafts, accounting errors or biomass discrepancies. At G15,
nitrogen strictly limited 6,607 and phosphorus 408 of 22,211 populated wild
habitat records under the default. Glucose fell below 10% of its initial mean
in all 54 worlds. The player was absent by G3 in all 18 surface runs.
Tide pool 104 fell from 15.94 to 3.30 cells/µL at G2 in all runs, before
any injector appeared. Only the former search regained its pre-drop density
by G15. Final mean densities were 28.85, 14.47 and 14.79 cells/µL for the
former search, default and injector-first diagnostic respectively. Six workers
finished the histories in 501 seconds. Peak reported managed heap was 262 MiB.
Local files are under `reports/lab/injector-persistence/`, including
`analysis/index.html`, `matrix/` and `replay/`.

## Removal by patch or species

**Paired allocation experiment (P9), `codex/contractile-injector`, `cc4e1a3b3`
plus local changes.** Should removal opportunities go to patches or to
species? With the same eight paid deletions per world per turn, taking turns
among species reached more species in every pair. In-place system losses
increased from **364 to 474**, up in 16 of 18 pairs with a median increase of
four. The two exceptions were vents 101 and 106. The loss rate per carried
system rose in 15 pairs. The strongest effect was among species confined to
one patch. Their loss counts and rates increased in **all 18 pairs**.

**Design.** Run the [two allocation rules](../../evolution_lab.md#dividing-paid-removals-among-patches-or-species)
for seeds 101–106 at each of three origins through G15 (750 Myr). All 36
worlds used build `fd3982405ce9`, combined clade dynamics, Heat at vents and
tide pools and no Heat in epipelagic water. Keep acquisition, damage and
recovery unchanged. Disable guaranteed removal and failed-split retries.

From G7, either rotate among eligible patches and choose a resident or rotate
among eligible species IDs and choose an occupied patch. Within a chosen
species and patch, redirect one paid expression, efficiency or foraging draw.
Both rules use the same target order for a species at a shared opening and
never repeat a species/system pair within a turn. Eight draws is close to the
[previous experiment's](#system-loss-within-the-existing-budget) mean of 8.9.
The new patch rule can revisit a patch after others have had a turn. Both
arms use a narrower set of replaceable plans than the previous experiment.

**First turn.** The identical openings had 146 wild species carrying 875
systems. Of 6,064 paid draws in each arm, 1,321 could be redirected. Both
arms generated 111 injector proposals and redirected 144 attempts. Rotating
among patches reached 73 of 144 eligible species. Rotating among species
reached 122. Of the 47 eligible species confined to one patch, the two rules
reached 14 and 38 respectively. All in-place losses totalled 22 and 30.
After G7 the communities diverged.

**G7–G15.** Both arms maintained 16 attempts per resident up to 64 per patch
and at most 20 shortlisted proposals per patch. Total paid attempts depend
on the number of residents and occupied patches. Each arm redirected exactly
1,296 attempts. Count a system once per opening wild ID per turn, excluding
cytoplasm and nuclei. Count an in-place loss only if that ID survives.

| Select first | Paid draws | Carried systems at opening | In-place losses | Losses per 100 openings | Gains | Daughter losses | Median systems/clade at G15 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Patch | 187,824 | 35,710 | 364 | 1.019 | 863 | 303 | 5.93 |
| Species | 186,240 | 34,942 | 474 | 1.357 | 857 | 288 | 5.81 |

**Who received the attempts?** Group wild species by the number of patches
occupied before selection each turn. An ID can move between groups. Count
it as reached once per turn if it received any targeted deletion. The
denominator includes only species with a legal target and a replaceable draw.
Loss counts include ordinary proposals as well as targeted ones.

| Opening range | Select first | Reached / eligible | Attempts | In-place losses | Losses per 100 openings |
| --- | --- | ---: | ---: | ---: | ---: |
| 1 patch | Patch | 87/899 (9.7%) | 91 | 48 | 0.678 |
| 1 patch | Species | 259/878 (29.5%) | 264 | 114 | 1.585 |
| 2–4 patches | Patch | 255/1,995 (12.8%) | 299 | 144 | 1.073 |
| 2–4 patches | Species | 537/1,953 (27.5%) | 552 | 200 | 1.530 |
| 5+ patches | Patch | 628/2,439 (25.7%) | 906 | 172 | 1.130 |
| 5+ patches | Species | 474/2,386 (19.9%) | 480 | 160 | 1.090 |

Among one-patch species, 295 of 1,194 opening observations in the patch arm
and 309 of 1,187 in the species arm had no eligible draw. Species rotation
cannot reach those species on those turns. Pooled reach depends on the
number of competitors each turn, which grows as the community diversifies.

**Selection.** The two arms shortlisted 971 and 963 targeted deletions.
Of these, 154 and 275 became surviving replacements. Two more species-arm
winners disappeared before the census. The rules produced 110 and 89
surviving daughters directly from targeted deletions. One-patch species
converted 26/91 and 86/264 attempts into surviving replacements. Species
in five or more patches converted 61/906 and 59/480. This is consistent with
stronger constraints on a change that must succeed across a wide range.
Range, species age and the number of competing proposals can covary.

Losses at vents rose from 112 to 130, in tide pools from 79 to 150 and in
epipelagic water from 173 to 194. Peptidoglycan losses rose from 52 to 83,
pilus losses from 105 to 131 and rhodopsin losses from 32 to 56. Gains
increased in eight pairs, decreased in eight and tied in two. Reacquisition
within four turns occurred in 1/151 and 3/231 losses with enough follow-up.

**Injectors and persistence.** The rules targeted injectors 38 and 39 times.
Total injector losses rose from 23 to 27, with three increases, four decreases
and eleven ties. There were 67 and 61 gains. At G15, 271 and 245 carriers
remained. Both arms had carriers in the same 16 worlds. Neither had carriers
in vents 103 or tide pools 102. Carrier density share rose in eight pairs
and fell in eight, with two ties. Only three and two IDs sustained the
all-prey predator role for five consecutive intervention censuses, all in
vents 101. The role includes predation through other mechanisms.

**Diversity.** All 146 G6 wild IDs survived to G15 in both arms. Final wild
ID counts totalled 1,375 and 1,370. Distinct inventories rose in 13 pairs,
but the effective clade count based on density shares fell in 12. Median
paired change in occupied roles was zero. These results support species
rotation for broadening access to removal. They give little evidence of a
consistent reduction in injector persistence or an increase in ecological diversity.

**Checks.** All 252 G0–G6 snapshots matched the earlier untreated runs after
excluding timings, memory and transfer order. G7 protected draws matched the
untreated profiles in every patch. The comparison verified equal spending,
the full first eligible pool, turn order, target uniqueness, direct outcomes
and system balances. The audit covered 540 generations and 170,689 source
budgets with no overdrafts, accounting errors or biomass discrepancies.
Glucose fell below 10% of the initial mean in every world. The player
was absent by G3 in all 12 epipelagic runs, before allocation changed.
Six workers finished the matrix in 357 seconds.
Local histories and the interactive comparison are under
`reports/lab/removal-allocation/matrix/` and `reports/lab/removal-allocation/analysis/index.html`.
Both delayed-start rules remain lab controls. The following experiment
adopted [species rotation from the first eligible turn](#injector-persistence-under-species-removal).

## System loss within the existing budget

**P8 on `codex/contractile-injector`, `cc4e1a3b3` plus local changes.**
Redirecting **0.77%** of paid attempts increased deletion coverage in all
18 matched worlds. In-place losses increased in 17 pairs and tied in vent
seed 106. The median paired increase was 8.5 losses. Removing injectors from
the counts still left 17 increases. Under this rule every world fell short
of [P7's extra deletion budget](#system-loss-and-search-budget) on coverage.

**Design.** Run [two arms](../../evolution_lab.md#system-removal-within-the-existing-budget)
through G15 (750 Myr), seeds 101–106 in vents, tide pools and epipelagic water.
All 36 worlds used build `31a1ac2ed8c8`, combined clade dynamics and P7's
origin settings, with Heat excluded at the surface. No guaranteed removals
or failed-split retries. Acquisition, damage and recovery settings stayed fixed.

From G7, allow only the final paid draw of a patch to change. Retain its
parent and habitat. Protect ATP repair, acquisitions, transfers, sequences,
pilus changes and injector tuning. Choose uniformly among legal single-copy
losses, skipping clade/system pairs already targeted this turn. No reroll.
This gives widespread clades more chances than narrow ones. P7 rotated across
eligible clades and spent 16 extra attempts per world. Both the number and
distribution of opportunities differ between those experiments.

**Matched openings.** The 18 pairs had identical censuses through G6 with
146 wild IDs and 875 systems. Both arms spent 6,064 attempts at G7, with
identical attempts by habitat and 111 injector proposals each. All 71
redirected draws came from that budget. Of these, 61 reached the shortlist,
six replaced residents and ten founded surviving daughters. Total in-place
losses rose from seven to 13, with five increases and 13 ties.

**G7–G15.** Each arm spent 16 attempts per resident up to 64 per patch,
with at most 20 shortlisted proposals per patch. Total spending diverged as
communities changed. An opening counts one system per wild ID per turn,
excluding cytoplasm and nuclei. Coverage requires a shortlisted proposal
to lose that system. Count a loss in place only on a continuing ID.

| Search | Paid attempts | Openings | Covered | In-place losses | Daughter losses | Gains | Inherited | Median systems/clade at G15 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Baseline | 185,024 | 34,520 | 1,475 (4.27%) | 233 | 202 | 893 | 6,785 | 6.44 |
| Budgeted removal | 186,272 | 36,200 | 2,329 (6.43%) | 396 | 334 | 916 | 7,072 | 5.74 |

The loss rate rose from 0.675 to 1.094 per 100 openings. Systems per clade
fell in 16 pairs. Of 3,388 occupied patch turns in the treatment, 1,440
redirected a draw. The plans displaced most often were expression increases
(295), efficiency improvements (233) and foraging changes (219). Of the
deletions, 1,308 were locally viable, 1,111 reached the shortlist, 154 won
replacement and 156 founded daughters. All direct winners survived that census.
The table includes ordinary proposals and discovery grants as well.

| System | Baseline losses | Budgeted losses | Redirected draws | Direct replacements | Direct daughters |
| --- | ---: | ---: | ---: | ---: | ---: |
| Pilus | 67 | 104 | 152 | 33 | 2 |
| Peptidoglycan | 31 | 56 | 249 | 21 | 4 |
| Flagellum | 39 | 58 | 61 | 19 | 2 |
| Rhodopsin | 27 | 50 | 139 | 26 | 8 |
| Contractile injector | 14 | 25 | 29 | 9 | 4 |
| Acetogenesis | 0 | 0 | 237 | 0 | 104 |
| Hydrogenase | 0 | 0 | 217 | 0 | 0 |

**Persistence.** Gains per paid attempt rose in nine pairs and fell in nine.
Of gains early enough to follow through five censuses, 409/427 and 400/422
persisted on the same ID. Reacquisition within four turns of an in-place
loss occurred once in 81 followable losses at baseline (pilus) and twice in
146 with budgeted removal (peptidoglycan and rhodopsin). Neither arm regained
an injector in the small eligible sample of seven and ten losses.

Injector proposals totalled 2,362 and 2,463, with 64 and 71 gains. All worlds
still had carriers at G15. Counts fell from 306 to 295 overall, down in nine
pairs, up in eight and tied in one. Median carrier shares of wild density
were 10.23% and 10.32%. Only two baseline IDs and one treatment ID held the
all-prey predator role for five consecutive intervention censuses, all in
vent seed 101. This role can draw on other modes of predation.

**Diversity and cost.** All 146 opening IDs survived in both arms.
Final clade counts totalled 1,306 and 1,402. Distinct inventories increased
in 17 pairs. Effective clade count rose in 11 and fell in seven. The number
of distinct ID/role combinations sustained for five consecutive censuses
rose from 1,134 to 1,200, but the median paired change in the number of
distinct roles at G15 was zero. Six concurrent workers completed the matrix
in 354 seconds. Median paired changes in G7–G15 search and total simulation
time were +0.06% and −3.46% respectively. Concurrent runs with diverging
communities cannot establish a speedup.

**Checks.** All 288 baseline snapshots matched P7 after excluding timings,
memory use, search telemetry and transfer order. The comparison checked
paired seeds, openings, first draws, budget limits, distinct targets, direct
outcomes and system balances. The accounting audit checked 540 generations
and 166,665 source budgets with zero overdrafts, accounting errors or biomass
discrepancies. All worlds depleted glucose below 10% of its initial mean.
As in P7, the player was absent by G3 in all 12 epipelagic runs.
Local histories and the interactive report
are in `reports/lab/removal-budget/matrix/` and
`reports/lab/removal-budget/analysis/index.html`. Normal play retains its
existing search rule.

## System loss and search budget

**P7 on `codex/contractile-injector`, `cc4e1a3b3` plus local changes.** Ordinary
search rarely offered some deletions that went on to win when sampled directly.
Targeted removal increased in-place losses and reduced the mean number of systems
per clade in **all 18 matched worlds** against both comparators. This held for
loss counts even after excluding injectors. The median increase was 22.5 losses
per world against either comparator. Adding ordinary attempts alone gave a
median change of zero against baseline.

**Design.** Run [three arms](../../evolution_lab.md#matched-system-removal-trials)
from G0 through G15 (750 Myr), seeds 101–106 for each of vents, tide pools and
epipelagic starts. Match P6's combined clade dynamics and origin settings, with
Heat excluded at the surface. All 54 worlds used build `cac627852e53`. Both
P6 controls were off. No change to damage, recovery or acquisition settings.

At G6 every baseline world had at least 19 distinct legal clade/system deletions.
From G7, spend 16 additional attempts per world per turn in the two experimental
arms. Rotate among wild bacterial clades, sampling without replacement within
each inventory. Expanded search continues the ordinary local menus. Targeted
search tries the selected pure deletion. Both face the usual local screening,
shortlist cap, range-wide adaptation and split tests. Only ordinary draws can
introduce an injector. The 34 extra draws that would have acquired one were
charged and discarded. Separate discovery awards still apply after selection.

**First intervention.** All three arms opened G7 with the same 146 wild clades
and 875 carried systems. Each made 6,064 ordinary attempts including 111
generated injector proposals. The two experimental arms used the same 288
opportunities. Baseline and expanded search each produced seven in-place system
losses. Targeted search produced 36, with more losses in 12 worlds and ties
in six against either comparator. Later communities and draws diverged.

**G7–G15.** Count a system once per wild ID per turn, excluding cytoplasm and
nuclei. Coverage is the fraction of these openings with a shortlisted deletion.
Only a continuing ID shedding a system counts as an in-place loss. A daughter
can drop a system independently of its parent. Acquisition includes discoveries.
Inheritance counts systems passed on to a new ID. The last column is the median
across worlds of the number of systems per wild clade at G15.

| Search | Openings | Coverage | In-place losses | Daughter losses | Gains | Inherited | Systems/clade |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Baseline | 34,520 | 4.27% | 233 | 202 | 893 | 6,785 | 6.44 |
| Expanded | 35,266 | 4.12% | 227 | 199 | 906 | 6,754 | 6.49 |
| Targeted | 34,446 | 8.85% | 677 | 344 | 892 | 6,830 | 5.34 |

Losses per 100 openings rose from 0.675 at baseline and 0.644 under expanded
search to 1.965 with targeted sampling. The rate increased in all 18 pairs
against either comparator.

Each experimental arm spent exactly 2,592 extra attempts. Expanded search
generated 1,474 candidates, of which 734 reached the shortlist, 98 replaced a
resident and 19 established a daughter. All 2,592 targeted deletions generated
candidates. Of these, 1,768 reached the shortlist, 497 won replacement and
151 founded surviving daughters. Seven of the 497 replacement IDs went extinct
in that census, leaving 490 surviving replacements. These counts measure direct
wins. The table above also includes changes from ordinary proposals.

| Selected systems | Baseline losses | Expanded losses | Targeted losses | Extra deletion attempts | Direct surviving replacements | Direct daughters |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Pilus | 67 | 65 | 174 | 321 | 126 | 11 |
| Peptidoglycan | 31 | 29 | 135 | 406 | 102 | 6 |
| Flagellum | 39 | 36 | 88 | 124 | 63 | 8 |
| Rhodopsin | 27 | 29 | 80 | 233 | 56 | 2 |
| Contractile injector | 14 | 15 | 37 | 56 | 20 | 2 |
| Acetogenesis | 0 | 0 | 0 | 366 | 0 | 87 |
| Hydrogenase | 0 | 0 | 0 | 457 | 0 | 4 |

The ordinary adaptation rule protects existing resource routes. Frequent deletion
proposals therefore need not translate to losses in place. Acetogenesis and
hydrogenase illustrate how different the two outcomes can be.

**Injectors.** The three arms had 64, 64 and 66 gains during the intervention.
At G15 they had 306, 296 and 244 carriers respectively. Median shares of wild
density were 10.23%, 10.65% and 4.86%. The targeted arm still had carriers in
17 of 18 worlds. It finished with fewer carriers than expanded search in 12
pairs, more in four and the same number in two. A shared removal budget put
much less pressure on one system than [P6's guaranteed removal](#injector-removal-and-failed-splits).

**Survival and diversity.** All 146 G6 wild IDs survived to G15 in every arm.
Of system gains early enough to follow for five censuses, 409/427, 430/442
and 368/406 stayed with the same ID throughout. Final wild clade counts totalled
1,306, 1,304 and 1,421. Targeted removal increased distinct system inventories
in 15/18 worlds relative to expanded search, but effective clade count (exponential
of density-weighted Shannon entropy) rose in eight and fell in ten. The median
paired change in occupied ecological roles was zero. Greater diversity of
inventories alone gives limited evidence for a broader range of ecological roles.

**Checks.** All 288 baseline snapshots matched P6 after excluding the extra
telemetry, timings, memory and transfer ordering. The
[comparison](../../../tools/evolution_system_removal.py) checked opening censuses,
turn seeds, first schedules, equal spending and inventory balances.
The habitat audit originally treated all five shortlisted designs in one G12
vent sample (seed 104, patch 24) as ordinary draws. Four were ordinary and one
was an extra chemoreceptor loss. Reconcile extra shortlist places against their
recorded patch and habitat. The corrected audit checked all 810 generations and
252,381 source budgets on the original histories with no overdrafts, accounting
errors or biomass discrepancies.
The unedited player disappeared at G2 in all 18 epipelagic worlds as in P6.
In tide pool 102, population dropped 53% in the expanded arm between G14 and
G15. The other arms also fell in the final turn. There is no follow-up census
to assess recovery. Six concurrent workers completed the matrix in 489 seconds.
Local results are under `reports/lab/system-removal/`, including
`matrix/` and `analysis/index.html`. Normal gameplay remains unchanged.

## Injector removal and failed splits

**P6 on `codex/contractile-injector`, `cc4e1a3b3` plus local changes.** Missing removal
proposals mattered more for injector persistence than the split rule. A guaranteed
proposal lowered G15 carrier counts in all 18 pairs under ordinary split rules and
all 18 pairs with retry enabled. The median paired reductions were 9.5 and 7.5
wild clades. Retry alone lowered counts in 12 pairs and raised them in six. Adding
retry to guaranteed removal lowered counts in seven pairs, tied in seven and raised
them in four. These are lab controls. Both remain off in normal play.

Run [four treatments](../../evolution_lab.md#matched-removal-and-split-trials)
from G0 to G15 (750 Myr) for the same three origins and seeds 101–106 as
[P4](#wild-injectors). Vents and tide pools include Heat. Epipelagic starts
exclude it. All 72 worlds used build `6c0f272fc25d`, combined clade dynamics,
the ordinary acquisition recipes, weights and attempts, and the same damage and
recovery settings. Every world acquired an injector. G15 density is the median
share of wild population, including zeros. Retention requires the same ID to stay
armed for five consecutive censuses from a gain by G11. Feeding counts wild IDs
with five consecutive positive injector energy awards.

| Search and selection | G15 worlds armed | G15 carriers / wild IDs | G15 density | Gains | Retained | Feeding |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Ordinary | 18/18 | 306/1,306 | 10.229% | 81 | 51/59 | 138 |
| Guaranteed removal | 11/18 | 25/1,259 | 0.004% | 85 | 9/62 | 9 |
| Retry failed splits | 18/18 | 234/1,336 | 9.854% | 89 | 48/56 | 106 |
| Both | 8/18 | 16/1,330 | 0% | 104 | 2/66 | 1 |

The extra proposal was one pure removal per eligible wild carrier per generation,
independent of its range. It entered after all ordinary shortlists and competed
with them. Retry opened in-place competition for one-step changes reserved for a
new niche when no equivalent daughter established. Structural divergence, viability,
retaining resource routes, survival and improving the range-wide rate still applied.

| Arm | Carrier openings | Removal proposals | Reserved for niche | Living daughters without injector | In-place losses (via retry) | Extinct carrier IDs | Inherited injectors |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Ordinary | 1,371 | 55 | 24 | 3 | 16 (0) | 9 | 250 |
| Guaranteed removal | 210 | 215 | 52 | 4 | 103 (0) | 2 | 45 |
| Retry failed splits | 1,125 | 39 | 17 | 0 | 27 (11) | 0 | 172 |
| Both | 187 | 198 | 37 | 6 | 130 (22) | 0 | 42 |

An opening is one armed ID at the preceding census. Ordinary removal proposals
reached the shortlist in just 50 of 1,371 openings. The 210 extra proposals
alone produced 101 replacements and four daughters. Of the 50 extra proposals
reserved for a niche, only three established daughters. With both controls,
the 187 extra proposals produced 121 replacements and six daughters. Of their
35 niche candidates, five established and 20 won in place. A daughter starts a
new ID. Only a surviving resident losing its weapon counts as an in-place loss.
The reduction in carriers came from shedding and reduced inheritance. Fewer
carrier IDs went extinct in both guaranteed arms than in ordinary search.

**Other changes.** Retry affected many traits. With retry alone, 499 shortlisted
losses of other systems were reserved for a niche. Forty established daughters
and 185 won in place, including 47 pilus losses. With both controls, these
counts were 517, 36 and 195. Across all changes, 457 and 484 retries won
respectively, including seven and five injector acquisitions. Only five of
the 941 winners had actually won a provisional founding slot and then lost
support. Most never won the slot. Altered communities change later draws,
so a fixed acquisition menu can yield different numbers of gains. These
experiments do not isolate a weapon's survival benefit or justify changing damage.

**Checks.** All 288 ordinary snapshots through G15 matched the earlier enabled
runs for simulation data after excluding timings, memory, new trial records and
the ordering of transfers. The [comparison](../../../tools/evolution_removal.py)
matched G0, run seeds, removal coverage and carrier accounting for all 18 quartets.
The standard lab reports audited 1,080 generations and 299,498 source budgets
with no overdrafts, accounting errors or biomass discrepancies. As in P4, the
unedited player disappeared at G2 in all 24 epipelagic runs. Wild counts exclude
the player throughout. Six concurrent workers completed the matrix in 458 seconds.
Local histories, standard lab reports and the paired comparison are under
`reports/lab/injector-removal/` (`matrix/` and `analysis/index.html`).

## Injector recovery and persistence

**P5 diagnostic on `codex/contractile-injector`, `cc4e1a3b3` plus P1–P5.**
Use the 18 enabled [P4 starts](#wild-injectors), seeds 101–106 per origin, with
1× hydrogen and normal light. All use combined clade flux. Only the epipelagic
scenario excludes Heat. The [replay](../../evolution_lab.md#frozen-injector-replays)
loaded G20 checkpoints from `b1016fbe2768` into build `2a7485b1176f`. For each
living wild carrier, compare the working weapon with a silent weapon of identical
construction and with removal alone. Hold other residents and the solved water
supply fixed. Recompute local competition for each alternative. Never pool the
replacements into one changed community.

The table counts carriers whose surviving density improved when firing (active
versus silent) or carrying (active versus removed). The last three columns are
medians across worlds. The survivor change compares sums over the original
carriers relative to removal. Recovery is the fraction of potential energy from
lethal injections actually awarded. Diet divides that award by all carrier energy.

| Start | Carriers | Firing helped | Carrying helped | Survivor change | Recovery | Diet |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Vents | 101 | 53 | 2 | −6.56% | 14.99% | 0.091% |
| Tide pools | 172 | 53 | 0 | −6.28% | 17.27% | 0.115% |
| Epipelagic | 158 | 105 | 0 | −9.44% | 15.61% | 0.128% |
| All | 431 | 211 | 2 | −7.74% | 15.61% | 0.094% |

**Survival.** Carrying an injector lowered surviving density for 416 clades,
raised it for two and made little difference for 13. Treat differences within
1e-12 cells/µL or one part per million as similar. Both gains occurred in vent
101. Clade 66 gained 4.4% (0.1300 versus 0.1245 cells/µL). Clade 93 started at
3.57e-11 cells/µL. The fraction surviving incoming attacks rose in 62 cases,
fell in 305 and was similar in 64. The median change was −0.0042 percentage
points. The main effect was on capacity. Even a silent weapon reduced surviving
density by a median 6.69% per carrier. Reassembly cost a median 0.00097 ATP/cell/s.
Firing raised the median paired world total by just 0.036% relative to silence.
In this model victims can still attack in the same census.

**Recovery.** All 431 carriers killed prey and 357 recovered energy. The median
world intercepted 22.33% of potential energy. Catabolic capacity imposed no
measurable further loss. Nutrient ceilings reduced the median realised fraction
to 15.61%. For example, five organic transport points without hydrolases intercept
half of the 35% soluble share when engulfment is unavailable. Even granting all
prey energy at fixed catches, other food, costs and nutrient ceilings left 410
clades below their removal alternative and seven above it. All 18 paired world
totals remained lower. This upper bound says nothing about changing encounters.

**Persistence.** Of the 431 carrier IDs, 352 began their current armed streak
through inheritance. Of 98 historical gains, 79 had a parent or preceding self
with organic transport, and only six newly gained transport alongside the weapon.
Ambient dissolved and particulate organics contributed a median 9.76% of carrier
energy in the replay. Keeping the same transport after removal preserved access.

Under the normal next-turn search budget, eight carriers generated an alternative
without the injector, six reached the shortlist and none lost it in place. When
offered on its own, removal won the in-place comparison for 174 carriers. Only
one of these 174 had a removal on the ordinary shortlist. For 255 others the
minority qualified for a new niche somewhere, so the rules reserved the design
for a possible split. The remaining two failed to improve the range-wide
selection rate. No founders were established during the diagnostic. Inheritance,
rare loss proposals and the split rule can explain retention despite low returns.
This single census of surviving carriers cannot establish selection at acquisition
or the longer-term effect of suppressing competitors.

**Checks.** All 10,971 local comparisons reconciled against the G20 openings.
Water converged in 4–7 passes. No replay failed. The selection diagnostic run
(`e9302d2be4cd`, four workers) took up to 58.7 seconds per checkpoint with a
peak working set of 820.1 MiB. It reproduced the original replay's carrier budgets.
Ordinary P5 runs through G5 for vent 105, tide pool 101 and epipelagic 106 matched
all 18 P4 snapshots including G0 apart from time and memory. Local histories and
tables are under `reports/lab/injector-replay/`, including `final/index.html`.
See the
[next controls](outstanding_hypotheses.md#wild-contractile-injectors).

## Wild injectors

On `codex/contractile-injector` at `cc4e1a3b3` plus P1–P4, compare ordinary starts
from seeds 101–106 for each of `Default` (vents), `PondOrigin` (tide pools) and
`SunlitOrigin` (epipelagic, Heat off). Run the [paired lab trials](../../evolution_lab.md#matched-wild-injector-trials)
for 20 generations of 50 Myr with clade flux, combined treatment, normal discovery,
settlement and migration. No clade starts armed. Controls exclude acquisition and
transfer. All runs use build `b1016fbe2768` with the same predator recipes and attempt
limits. The controls spend attempts on ineligible recipes. Later mutation draws and
community histories can diverge. This comparison measures the effect of availability
under the P4 menu.

Local histories and checks are under `reports/lab/injector-wild/`. The
[comparison](../../../tools/evolution_injectors.py) counts surviving wild IDs across
the map. It compares daughters with the parent's previous census to separate
inheritance from gains. A gain can come from a system proposal or a transfer.
Retention requires the same armed ID at acquisition and four further censuses.
Only gains through G16 qualify. The table shows medians across worlds for first
detection, carrier share of wild density and injector share of carrier energy.
Armor increases compare successive observations of the same ID.

| Start | First generation | Gains | Retained | G20 carriers | G20 density | G20 diet | Armor increases on / off |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Vents | 9 | 40 | 30/36 | 101/594 | 10.95% | 0.072% | 16 / 6 |
| Tide pools | 3.5 | 20 | 15/19 | 172/626 | 5.40% | 0.089% | 45 / 10 |
| Epipelagic | 5.5 | 38 | 34/35 | 158/612 | 23.03% | 0.122% | 17 / 9 |
| All 18 pairs | 5.5 | 98 | 79/90 | 431/1,832 | 10.95% | 0.086% | 78 / 25 |

All 18 enabled worlds evolved carriers by G14, including 14 by G10. All retained
carriers at G20. No control acquired one. Of 4,454 generated proposals that added
an injector, 2,801 reached the shortlist. The censuses show 86 gains at a split,
12 in existing clades and 373 daughters that inherited the system. In tide pool
101 a single gain at G1 led to 103 living carriers and 94% of wild density at G20.
Seven worlds produced upgraded injectors.

Every enabled world had a clade feeding by injection for five consecutive censuses.
Across worlds 347 IDs sustained lethal strikes and 280 sustained energy recovery
for that long. Even a tiny positive award counts. At G20, 357 of 431 carriers
recovered energy. None of 3,639 armed clade observations received 30% of map-wide
energy from injection. The maximum was 17.37%. The G20 ledgers put the median
injector share of all predation deaths at 39.3%. The median unrecovered fraction
of those injector deaths was 84.7%, measured in victim equivalents.

The predator role requires 30% of local energy from any prey. Counting all predators,
three worlds in each arm had a clade holding this role for five consecutive censuses.
Six enabled worlds had an armed predator at some point. Only vent seed 101 sustained
one for five censuses. Clade 66 held the role from G14 through G20. At G20 it received
96.5% of its energy in the alkaline vent from prey, including 29.0% from injection.
Across the map injection supplied 8.1% of its energy. Only vent seed 103 met the
local threshold on injections alone, for one census (clade 81, G14, 41.7%).

Armor increased in 78 of 13,307 surviving transitions with injectors available
and 25 of 12,787 in controls. Ten pairs had more increases with injectors, one
had fewer and seven tied. Tide pools 101 and 106 accounted for 40 of the 78
increases. Removing both pairs leaves 38 versus 23. At G20 the fraction of
wild density with at least two armor points was higher in 11 pairs, lower in
five and tied in two. The median paired difference was +0.41 percentage points.

Of 847 transitions after injector mortality of at least 1% of opening density,
34 gained armor and none lost it. Of 9,825 after smaller positive losses, 43
gained armor. Of all 77 increases after a hit, 37 occurred in unarmed prey,
including 13 after losses of at least 1%. Armor reached three points with
injectors and two in controls. Neither reached the five points that fully block
an unupgraded injector. Pilus adhesion rose 156 times versus 124 in controls.
Its other uses make this change harder to attribute to defence.

Repeated exposure, survival and ancestry affect these comparisons. These results
are consistent with defensive selection. The [P5 replays](#injector-recovery-and-persistence)
test the weapon at G20. The [wall comparison](outstanding_hypotheses.md#wild-contractile-injectors)
remains open.

The lab checked 720 generation steps and 463,613 source budgets without overdrafts
or accounting errors. Epipelagic runs in both arms logged blank player results
after the player population fell to zero at G2. The comparison excludes the player
from clade counts. The mortality ledger includes all targets.
Local tables and charts are in `reports/lab/injector-wild/comparison/`.

Large armed communities were expensive. In tide pool 101 at G19, adaptation took
88.6 of 101.5 simulation seconds. The generation included 18,140 trial allocations.
Concurrent workers limit comparisons of wall time.

## Contact predation

On `codex/contractile-injector` at `cc4e1a3b3` plus P1–P3, the
[controlled communities](../../../test/auto_evo.tests/InjectorEcologyTests.cs)
test equipped carriers directly. With a neighbour at 500 cells/µL, the same
five-point wall mutation lost to the faster-dividing resident in the unarmed
control and won when the neighbour had an injector.

For the [headless lab](../../evolution_lab.md#predation-accounting) pilot, start
seeds 101 and 102 at the vents with thermosynthesis disabled. Put the player
and a wild copy of the ancestral design at 100 cells/µL each. Equip the player
manually. Leave wild acquisition off. Run ten generations per arm with ordinary
mutation and settlement. Local histories and the driver are in
`reports/lab/injector-ecology/`. The first census gave these area-weighted totals
across prey cohorts in the starting patch, rounded to three decimals.

| Initial treatment | Injector kills/µL, 101 | Injector kills/µL, 102 | Player prey energy, 101 | Player prey energy, 102 |
| --- | ---: | ---: | ---: | ---: |
| Unarmed control | 0 | 0 | 0 | 0 |
| Front injector | 2.875 | 2.859 | 0 | 0 |
| Front injector and 10 organic uptake points | 2.875 | 2.859 | 0.765 | 0.762 |
| Front injector against 5 AP | 0 | 0 | 0 | 0 |
| Penetration 2 against 5 AP | 0.592 | 0.587 | 0 | 0 |

The default injector left the full victim mass for recycling. Organic uptake
recovered part of that mass at the same first-census kill rate. Splits were
possible from the first turn and the initially blocked worlds also recorded
kills in later generations. The ten histories cover 100 census steps and 8,703
source budgets. The lab reported zero overdrafts or accounting errors. These
checks establish the direction of the effects under the provisional contact
model. Live encounter frequency and recovery still need calibration.

## Swimming and activity

On `codex/granular-uptake` at `8dc0f1321` plus pending changes, repeat the ordinary
starts after [relocation from depleted water](#relocation-from-depleted-water).
The only model change lets an explicit [swimming proposal](../systems/auto_evo.md#bacterial-foraging)
raise activity to 40 in the same step. Use seeds 101–106 per origin, the same Godot
4.8 lab driver, ordinary competition and 20 turns of 50 Myr. All 18 opening censuses
and turn seeds matched. The strategy, niche, Auto-Evo, reaction and compound JSON
files were byte-identical. These trials have no pre-equipped test strains.

Count a swimmer anywhere in the world once it has propulsion and activity of at
least 40. For population shares, exclude the player and average the percentage
of wild bacterial density in each starting patch, weighting each world equally.
The final two columns count unique flagellated clades across the entire map
with activity below 40, irrespective of density.

| Origin | Worlds ever swimming by G20 | G20 swimmers before | G20 swimmers after | Inactive before | Inactive after |
| --- | ---: | ---: | ---: | ---: | ---: |
| Vents | 6 → 6 | 15.04% | 19.02% | 59/166 | 49/176 |
| Tide pools | 5 → 6 | 2.75% | 5.59% | 104/153 | 98/168 |
| Epipelagic, Heat off | 2 → 6 | 5.34% | 33.66% | 223/299 | 93/307 |
| All | 13 → 18 | 7.71% | 19.42% | 386/618 | 240/651 |

By G10 the count rose from 12 worlds to 17. All 18 had produced swimmers by G13.
The first swimmer appeared on the same turn as before in the 13 previously
successful worlds. In the other five it appeared on G4–10. Across the paired starts
the G20 share rose in 15 worlds. The median paired gain was 2.87 percentage points.
Offshore seeds 103 and 106 went from zero to 65.75% and 76.77%. Excluding those
two pairs leaves a mean gain of 4.27 points. All six offshore worlds logged blank
player results in both runs, which could affect competition.

At G20, waiting for depletion rose from 5.23% to 11.75% of starting patch density,
hybrid from 1.73% to 6.07% and immediate following from 0.06% to 0.16%. The
three together rose from 7.02% to 17.99%. The remaining swimmers inherited drift.
These shares measure effective policies. Time spent moving in live play was not measured.

Compare each surviving wild clade to its preceding record or the previous record of
its parent at a split. With flagella present in both records, upward crossings of 40
rose from 5 to 71. Of the latter, 62 landed exactly on 40. Another 40 crossed to
exactly 40 while gaining flagella. At G20, 203 of the 413 swimmers had activity
exactly 40. Whether these lineages sustain higher activity remains open.

**One-turn control.** Reload the original G20 worlds in both builds. Follow the same
386 inactive flagellated IDs through a normal turn. Previously 382 stayed inactive,
three lost the flagellum and one disappeared. With the change, 359 stayed inactive,
three lost the flagellum, one disappeared and 23 became swimmers at activity 40.
Eighteen chose depletion and five chose hybrid. Separately, repeat mutation search
ten times on each frozen G20 community. In 804 of 3,860 clade and draw combinations,
the shortlist included both an upward threshold crossing and a new swimming policy
in one candidate, up from zero. A shortlist does not guarantee selection.

See `reports/lab/granular-uptake/swimming-activation/` for the paired censuses,
searches and checks against `motility-survey/` and `flagella-audit/`.

## Relocation from depleted water

On `codex/granular-uptake` at `8dc0f1321` plus pending changes, repeat the
[120 higher-density trials](#foraging-at-higher-population-densities) with the same
five designs, seeds 101–103, controllers and parameter files. Change only the
[depletion search calculation](../systems/auto_evo.md#bacterial-foraging). For waiting
and hybrid cells the origin now represents water below the departure threshold.
Incoming water can still be partly depleted.

All 120 initial whole-patch division counts were unchanged. The maximum change
in growth progress over 540 seconds was 0.066 of a division. Initial fitness
remained higher for the mixed drifter than for either depletion strategy on all
12 combinations of map and starting density. Initial movement, ATP surplus and
shortage probabilities were identical. Drift and immediate following retained
all their initial predictions.

| Cells/µL | Auto-Evo before and after | Free live before | Free live after | Held live before | Held live after |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 500 | 37 | 68 | 68 | 83 | 83 |
| 750 | 30 | 47 | 47 | 61 | 58 |
| 1,000 | 24 | 54 | 59 | 57 | 57 |
| 2,000 | 19 | 0 | 0 | 0 | 0 |

Count readiness through 540 seconds, with the original stopping rules. Each column
combines five designs and three seeds per density. Both series have the same opening
forecast. Against the original trajectories, mean absolute error stayed at 2.22
divisions per lineage. Against the rerun, both sets of predictions had an error of
2.25. Five live counts changed, including one signal follower whose path already
differed before its first editor return. The rerun alone cannot isolate the effect
of scoring on live outcomes.

At 1,000, mean opening phosphate uptake for waiting rose from 0.289 to 0.324
units/s. Across the three maps, the mean relative increase in potential growth was
2.66% and in fitness after energy limits was 1.86%. The estimated fraction of
maintenance paid fell from 38.64% to 38.29%. With free population changes, live
waiting cells reached readiness 12 times and mixed drifters eight. Auto-Evo
projected four and six. At 2,000 the waiting estimate rose from 0.241 to 0.303
units/s while the mean realised rate in the first live attempt was 0.048. The
rate available from the model and realised uptake during an attempt describe
different intervals and constraints.

The 454 attempts included 334 editor returns with no surviving old AI handles,
rescues or external population effects. Eight handled stale collision references
occurred at 750. One death between ledger readings required the later sensor
sample to confirm empty ATP. See `reports/lab/granular-uptake/depleted-origins/`
for both comparisons. How much of the remaining error comes from long continuous
shortages compared with the initial growth and energy estimates?

## Foraging at higher population densities

On `codex/granular-uptake` at `8dc0f1321` plus pending changes, run 120 new
[fresh-area trials](#fresh-areas-and-prior-nutrient-use) on tide pool seeds 101–103.
Keep the same photoferrotrophs, strategy weights, currents, energy costs and spawn limit.
In the **free** series set only the starting patch population. In the **held** series
rescale the total at every opening, preserving Auto-Evo's species shares. The mixed
drifter has the swimmers' transporters. Each design plays in a separate world.

Count reproduction readiness through 540 seconds across three seeds per design
(maximum 18). Stop each lineage at six events, death or a 240-second attempt.
The Auto-Evo column sums the opening whole-patch projections across all five designs.
These projections follow one daughter in the same water for three days. Both density
treatments have identical initial projections. The 100 start reuses the earlier runs.

| Cells/µL | Density | Trace | Mixed | Wait | Hybrid | Signal | Live total | Auto-Evo |
| ---: | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 100 | Free | 18 | 18 | 18 | 18 | 18 | 90 | 60 |
| 500 | Free | 13 | 13 | 17 | 17 | 8 | 68 | 37 |
| 750 | Free | 8 | 7 | 6 | 13 | 13 | 47 | 30 |
| 1,000 | Free | 8 | 8 | 17 | 8 | 13 | 54 | 24 |
| 500 | Held | 15 | 17 | 17 | 17 | 17 | 83 | 37 |
| 750 | Held | 11 | 15 | 5 | 16 | 14 | 61 | 30 |
| 1,000 | Held | 11 | 13 | 9 | 11 | 13 | 57 | 24 |
| 2,000 | Either | 0 | 0 | 0 | 0 | 0 | 0 | 19 |

At a free start of 500, the advantage over mixed drift came entirely from seed 103.
The drifters were ready first at 68 s but died on attempt two. Waiting and the hybrid
reached their second events at 185 and 199 s. Both finished all six on every map,
including one each after 540 s. Their second openings on seed 103 had about 877–878
cells/µL compared with 1,679 for both drifters. These results include population
feedback. They cannot isolate the benefit of the motor alone.

At a free start of 1,000, waiting finished all six on every map. The median density
was 1,013 on attempt two and 192 among the eight lineages reaching attempt three.
With density held at 1,000, all three waiting lineages died. The hybrid at 750 was
the only swimmer to beat mixed drift in total events by 540 s under sustained
competition. Its one-event lead came on seed 102 at 449.5 s. The other maps tied.

Auto-Evo gave mixed drift higher initial fitness than every swimmer on every map
at 500, 750 and 1,000. At a free 1,000 start it projected six divisions for mixed
drift and four for waiting. Using each actual opening census, it estimated low
phosphate in 18.2% of mixed drift samples and 7.5% for waiting. Live values were
36.1% and 7.7%. Use the same sampling and habitat weights as in the fresh-area trials.
At 2,000 the spawn weight estimate reached the normal limit in 92% of samples.
Low phosphate occurred in 86% against 45% projected. Each series had 12 timeouts
and three deaths before any editor return. The repeated starts share seeds and
do not test whether a longer first attempt could succeed.

All 332 editor returns cleared prior AI handles without rescues or external population
effects. Six drifter profiles at 750 logged eight handled stale collision references.
All passed the policy, energy and census checks. See the scripts, logs and per-seed
results in `reports/lab/granular-uptake/density-sweep/`.

## Fresh areas and prior nutrient use

On `codex/granular-uptake` at `8dc0f1321` plus pending changes, repeat the
[15 matched live trials](#matching-inherited-foraging-strategies) on seeds 101–103.
Keep the five parameter files identical. Each editor return now clears old residents,
queued spawns and clouds. Use [prior local demand](../integration_contracts.md#a-reference-water-sample)
in both gameplay and Auto-Evo. These two changes were tested together.

All 75 editor returns kept the same patch. The live driver checked the previous AI
entity handles after the first simulation step. None of 989 remained alive. The new
sister and newly spawned groups could still compete. No extinction rescues or external
population adjustments occurred. Of 90 openings, 24 already had some dissolved
phosphate used, with a minimum of 77.66% remaining. All three maps started the first
attempt with full phosphate at the player. All five designs shared each map seed.

Compare positive-time water records through 540 seconds or the earlier endpoint.
Use the area-weighted Auto-Evo forecast from each actual live opening census.
Low phosphate means less than 10% of the full background.

| Attempts | Earlier live | Earlier forecast | Fresh area live | Fresh area forecast |
| --- | ---: | ---: | ---: | ---: |
| 1–3 | 1.49% | 1.99% | 1.84% | 2.80% |
| 4–6 | 52.04% | 0.41% | 0% | 0.45% |
| All | 27.91% | 1.17% | 0.91% | 1.61% |

The mean number of AI cells in the player's water during attempts 4–6 fell
from 5.38 to 0.56. With equal weight per attempt, mean absolute forecast error
fell from 17.23 to 1.73 percentage points. Most of the improvement came from
the disappearance of the extreme late shortages in play.

All 15 lineages reached readiness six times by 540 seconds. Mean times to the sixth
event were 409 s for the trace drifter, 434 s for the mixed drifter, 474 s for
signal following, 476 s for the hybrid and 479 s for waiting. The opening
whole-patch projections still totalled 60 divisions against 90 live events.
Those projections follow one local bacterial lineage for three days. Live play
now samples a new community on each division. The trials test local conditions
and include normal Auto-Evo turns. They do not repeat the separate 36-world
survey or establish a general ranking.

**Controlled competition.** A separate vent check crossed eight densities with
four phosphate concentrations. At 0.02 µM, previous visitors exhausted phosphate
in 18.0% of samples at 100 cells/µL and 98.1% at 2,000. The signal follower spent
less ATP than the hybrid in the latter case. Test each possible destination against
the receptor thresholds before averaging its probability. Using the mean destination
instead turned an occasional strong signal into a frequent weak one.

Live data and scripts are in `reports/lab/granular-uptake/fresh-areas/`.
The vent check is in the adjacent `inhabited-water/` directory.
How well does the half-day prior use estimate hold in more crowded patches?

## Matching inherited foraging strategies

On `codex/granular-uptake` at `8dc0f1321` plus pending changes, repeat the
[shared spawning survey](#shared-spawning) and all 15 live tide pool lineages.
The old live controller steered the player while its clade inherited Generalist.
The [shared setup](../../../test/experimental_scenes/ForagingTrial.cs) now assigns
the tested strategy before spawning. Check the player's inherited and effective
strategy on every attempt. Wild descendants remain free to mutate.

**Player population.** On seed 101 the waiting lineage opened successive attempts
at 100, 480.84, 99.75, 20.89 and 4.02 cells/µL. The [previous run](#live-census-checks)
with Generalist needed the extinction safeguard on all four returns. With the
matching strategy, all 60 returns across the 15 lineages had positive population
support before difficulty adjustments. No return needed a rescue or received an
external population effect. Normal difficulty softened 45 declines. For example,
the fourth waiting turn on seed 101 supported 0.049 cells/µL before adjustment.

**Live comparison.** Run each photoferrotroph on seeds 101–103 for up to six
attempts, stopping at death or 240 seconds without readiness. Compare the first
540 seconds or the earlier endpoint to the opening three-day projection. Each live
run starts with one clade at 100 cells/µL. The separate contest starts with the
acetogenic player at 75 and the five wild photoferrotrophs at 5 each.

| Design | Contest | Auto-Evo with live opening | Live by 540 s | Live through six attempts |
| --- | ---: | ---: | ---: | ---: |
| Trace drifter | 15 | 15 | 13 | 13 |
| Mixed transport drifter | 16 | 14 | 12 | 12 |
| Follow the signal | 10 | 9 | 12 | 12 |
| Wait for depletion | 12 | 11 | 11 | 11 |
| Hybrid | 12 | 11 | 12 | 13 |

Using the live openings, the totals at 540 seconds agree at 60. Only five of
the 15 individual projections matched. Auto-Evo predicted 26 versus 22 on seed 101,
16 versus 15 on 102 and 18 versus 23 on 103. The mean absolute error was 0.80
divisions per run compared with 0.73 using the contest. The older set of 71 live
readiness events predates both the population changes and the aligned strategies.

On seed 103 the immediate follower and hybrid overtook the mixed drifter on
their fifth readiness at 428.75 and 448.95 seconds. The trace drifter had already
reached five by 339.80 seconds. The hybrid alone reached six, at 544.70 seconds,
after the trace drifter died at 515.70 seconds. Across all designs 12 runs ended
in death and two timed out. Three seeds give limited evidence for a ranking.

**Local phosphate.** Use the opening community of each attempt to forecast the
fraction of water samples below 10% of initial dissolved phosphate. Average by
habitat area and compare to the same positive-time samples through 540 seconds
as in the [earlier analysis](#shared-spawning). Count each sample once.

| Attempts | Samples | Contest | Auto-Evo with live opening | Live |
| --- | ---: | ---: | ---: | ---: |
| 1–3 | 3,358 | 0.99% | 1.99% | 1.49% |
| 4–6 | 3,676 | 0.33% | 0.41% | 52.04% |
| 4–6, waiting only | 687 | 0.34% | 0.45% | 54.88% |
| 4–6, after 75 s within each attempt | 1,465 | 0.28% | 0.35% | 90.51% |

With equal weight per attempt, the mean absolute error was 17.23 percentage
points using the live openings and 16.68 using the contest. The old 12.97 points
used different live histories. Water began full at all 60 returns while the
number of AI cells in play carried over unchanged. The late attempts averaged
5.38 AI cells sharing the player's water sample. Auto-Evo estimated 0.039
neighbouring spawn groups. These counts use different units. Low phosphate
occurred in 58.6% of late samples with neighbours and 6.7% without. The pattern
is consistent with local competition persisting after patch density falls.
It does not isolate the effect of competition from movement or time in the water.

**Evolution.** All 846 censuses across 36 worlds and 630 fixed evaluations matched
the previous survey exactly. All five parameter files were byte-identical.
The contest already assigned the correct strategies. At G20, averaging each
starting patch equally, wild density was 94.14% drifting, 4.05% waiting,
1.80% hybrid and 0.013% following a signal. These shares include evolved
descendants and are separate from the five fixed performance comparisons.

The same seven ordinary worlds logged missing player results in both surveys.
Six caught collision references occurred in four live runs. All runs completed
their stopping rules and passed the census and energy checks. See
`reports/lab/granular-uptake/aligned-survey/` for the drivers, logs and tables.

## Live census checks

**Diagnostic and removal on `codex/granular-uptake` from `8dc0f1321`.** In the historical
tide pool runs each AI division added 50% of the clade's opening density to the Auto-Evo
result and each death subtracted 30%. On normal difficulty an AI member of the player's
clade applied one fifth of those amounts. Successful player reproduction then multiplied
the result by 1.2 and added half the opening density. None of these events occurred in the
standalone [survey](#shared-spawning). They could bypass the resources supporting the census.

All 41 completed turns for waiting, hybrid and immediate following on seeds 101–103 fit
the old adjustments starting from zero selected density. For example, the seed 101 waiting
lineage went from 246.50 to 2,460.07 cells/µL in one turn. This fits a net effect equivalent
to 79 AI divisions. The archived logs lack individual event counts and the pre-adjustment
density. The drifters also received ordinary Auto-Evo support.

**Live verification.** Remove the AI changes and player reproduction bonus. Repeat seed 101
with the same photoferrotrophs, transporters (+3, −3, +3), real currents and competition.
Each column gives the player clade's density in cells/µL at the start of a growth attempt.
The older trials predate other Auto-Evo changes. All eight new editor transitions recorded
zero external effects and identical densities before and after applying them.

| Live controller | Attempt 1 | 2 | 3 | 4 | 5 |
| --- | ---: | ---: | ---: | ---: | ---: |
| Waiting, archived | 100 | 50 | 85 | 246.50 | 2,460.07 |
| Waiting, rerun | 100 | 1 | 0.25 | 0.0625 | 0.015625 |
| Drifting, archived | 100 | 705.70 | 1,288.35 | 3,582.73 | 18,558.58 |
| Drifting, rerun | 100 | 546.42 | 112.77 | 24.06 | 4.88 |

Summing all clades at the fifth opening gives 7.62 cells/µL for waiting and 7.51 for
drifting. The old waiting patch held 2,471.27. The seed 101 standalone contest held
6.12 at G4. Treat the latter as context only. It started with 75 cells/µL of the
acetogenic player and five wild photoferrotrophs at 5 each. Each live run started
with a single player clade at 100.

The swimmer reached the editor four times with zero Auto-Evo support. Each time the
[extinction safeguard](../systems/population_and_ecology.md) retained a small population.
It died on attempt five. The drifter reached readiness five times without rescue.
Live competitors persisted across editor returns. The swimmer started attempt five with
90 AI cells in play, and local phosphate fell below 10% in 118 of 173 positive-time samples.
The patch census alone cannot recover the local history of these neighbours.

**First-turn control.** The live driver steers the player directly. Both inherited strategies
defaulted to Generalist, which uses 100/400 activity for movement. The swimmer never commanded
thrust during its first 75 s. Auto-Evo estimated −0.64 net ATP/s for the swimmer, failing
maintenance in both habitats, and +1.25 for the drifter. Assigning the swimmer the inherited
Depletion strategy in the diagnostic gave +1.11 net ATP/s and 480.84 cells/µL after the normal
player difficulty adjustment. The controller, equipment and weights stayed fixed. The inherited
strategy also governs AI relatives. The result covers one turn on one seed.

Local logs, first-turn accounts and driver are in `reports/lab/granular-uptake/census-isolation/`.
The [matched trials](#matching-inherited-foraging-strategies) follow these competitors
over several turns with the inherited strategy aligned.

## Shared spawning

On `codex/granular-uptake` at `8dc0f1321` plus pending changes, repeat the
[reversible activity survey](#reversible-activity) with [shared spawning estimates](../systems/auto_evo.md#bacterial-foraging).
All 36 starting censuses and settings matched. The strategy, niche, Auto-Evo, reaction
and compound JSON files were byte-identical. Change neighbouring demand for growth
and metabolic substrates. Keep the residence model, movement rules and daily water
accounting. Follow all six starts on seeds 101–106 to G20. Extend ordinary starts on
101–103 to G30.

Compare the five unchanged reference designs in the tide pool contest with the
[live photoferrotrophs](../systems/metabolism.md#photoferrotrophy-in-tide-pools) on seeds 101–103 through 540 seconds
or the earlier endpoint. Match attempt number to its opening census. Count positive-time
water records below 10% of initial dissolved phosphate, normally one per second. Use
the evolutionary area of each habitat to average the fixed cell's local forecasts.
Reconstruct the previous survey's estimates from its saved local populations, checking
the reconstruction against the old formula also measured directly on the new openings.
The contest and the live lineage share background chemistry. Their player species and
population histories differ. The estimate also allows for continuously supplied plumes.

| Waiting cell | Water records | Previous survey | Shared spawning | Live |
| --- | ---: | ---: | ---: | ---: |
| Attempts 1–3 | 698 | 0.57% | 1.06% | 0% |
| Attempts 4–6 | 816 | 0.33% | 0.39% | 47.30% |
| First 75 s of attempts 4–6 | 525 | 0.38% | 0.44% | 24.19% |
| Remaining time in attempts 4–6 | 291 | 0.25% | 0.29% | 89.00% |

On identical rerun populations, replacing the formula moved the late waiting estimate
from 0.334% to 0.387%. The original patch-wide diagnostic moved from 0.333% to 0.385%
between surveys. Across all 126 fixed waiting scores from G0 to G20 it rose from 0.75%
to 1.13%. The latter average includes three seeds without live controls.

The late contest estimate for waiting averaged 0.017 neighbouring groups per sample.
Live patch density would imply 1.82 solitary neighbours. The observed mean was 3.33 AI
cells. Substituting live density with uniform placement and the focal quota for all
neighbours changed the estimate from 10.95% to 11.12%. This sensitivity check lacks the
live habitat census. The opening distribution cannot track competitors arriving or
leaving during growth, or water drained before the focal cell arrived.

With one vote per attempt across the five designs, mean absolute error rose from
12.71 to 12.97 percentage points. It fell from 45.62 to 45.57 points in the 22 attempts
with low phosphate and rose from 0.44 to 0.82 in the other 59. The opening projections
gave 65 divisions after the change and 66 before, against 71 live readiness events.

| G20 starting patch | Waiting before | Waiting after | All seeking before | All seeking after |
| --- | ---: | ---: | ---: | ---: |
| Vents | 0.75% | 2.13% | 1.52% | 2.74% |
| Tide pool | 1.04% | 2.24% | 1.04% | 3.83% |
| Epipelagic, Heat off | 3.22% | 1.90% | 3.63% | 2.12% |
| Unequipped photoferrotroph | 3.17% | 5.69% | 3.21% | 5.70% |
| Equipped photoferrotroph | 7.50% | 2.50% | 11.73% | 5.77% |
| Five photoferrotrophs | 3.02% | 4.05% | 6.72% | 5.86% |

Use effective strategies and mean shares of wild bacterial density, weighting each
occupied world equally. Seeking combines immediate following, waiting and hybrid.
Mean seeking rose from 2.06% to 2.90% in ordinary starts at G20 and fell from 3.76%
to 1.86% in the nine G30 pairs. Drift led all six contests at G20. Seeds 103 and 104
accounted for almost all waiting there. Its median share fell from 0.97% to 0.0012%.
With population history held constant, how much of the remaining mismatch comes from
water depleted before a cell arrives?

Local archive `reports/lab/granular-uptake/spawn-survey/`, build `a8f6e29cb88c`,
contains 846 censuses, 630 fixed scores and 1,260 habitat comparisons. All 81 checked
ledgers passed, covering 8,120 water entries and 4,872 donor checks. Player results
were blank on some turns in tide pool 101 and all six offshore starts. Strategy shares
exclude the player.

## Reversible activity

On `codex/granular-uptake` at `8dc0f1321` plus pending changes, repeat the
[shared resource survey](#shared-metabolic-resources) with the standalone universal
activity mutation [allowed to move in either direction](../systems/auto_evo.md#bacterial-foraging).
The proposal occupies the original slot. The other reductions, all strategy weights,
scoring and chemistry stayed fixed. All 36 starting censuses and all 30 opening
fixed-design scores and encounters matched the baseline exactly.

Each entry is the mean percentage of wild bacterial density in the starting patch at
G20 across seeds 101–106. Count effective behaviour after activity and equipment checks.
Search combines waiting for depletion, immediate following and hybrid. Compare the
same opening seeds throughout. Early changes can alter subsequent mutation draws.

| Start | Waiting before | Waiting after | Search before | Search after |
| --- | ---: | ---: | ---: | ---: |
| Vents | 0.62% | 0.75% | 0.73% | 1.52% |
| Tide pool | 0.0003% | 1.04% | 0.005% | 1.04% |
| Epipelagic, Heat off | 4.95% | 3.22% | 5.41% | 3.63% |
| Unequipped photoferrotroph | 1.24% | 3.17% | 2.66% | 3.21% |
| Equipped photoferrotroph | 0.71% | 7.50% | 1.57% | 11.73% |
| Five photoferrotrophs | 1.69% | 3.02% | 2.76% | 6.72% |

In the 18 ordinary starts, mean search share moved from 2.05% to 2.06% and waiting
from 1.86% to 1.67%. Both medians remained below 0.01%. Among the 18 seeded starts
search increased in 13, with the median share rising from 0.13% to 3.38%. Drift
still led all six contests. Equipped seed 104 accounted for most of the mean gain
in waiting in that group, rising from 0.25% to 38.36%. Its group median rose from
0.05% to 0.32%. In the nine ordinary extensions through G30, waiting averaged
0.72% in vents, 3.20% in tide pools and 3.80% offshore. Offshore seed 101 fell
from 53.87% to 11.41%. The other two offshore extensions had no seekers at G30.

Across the map, compare each wild bacterial ID with its previous state, or its
parent at the previous census for a new ID. The baseline recorded 596 transitions
below activity 40 and none back in 47,126 comparisons. The rerun recorded 569 below
and five back in 45,975 comparisons, including 24,738 starting below 40. All five
increases were in existing clades. Three resumed depletion searches, one resumed
phosphate following and one lacked propulsion. Each had its highest density in a
vent at the time. Only three increases occurred by G20. Through G20, the fraction of
comparisons starting at or above 40 and ending below it fell from 549/14,351 (3.83%)
to 516/18,171 (2.84%). In the seeded starting patches, mean density share below 40
fell from 53.79% to 35.91% at G20. No G20 seeker there descended from a recorded
return. Fewer opportunities to reduce activity and subsequent changes in competition
can affect shares even without a return. The trials do not isolate these indirect
effects from one another.

Local archive `reports/lab/granular-uptake/activity-survey/`, build `50d4cc7bd35e`,
contains 846 censuses and 81 verified ledgers. All worlds finished. Player results
were blank on some turns in all six offshore worlds, tide pool 101 and unequipped
101. The survey excludes player density. Whether a more accurate estimate of local
shortages would make renewed activity pay more often remains open.

## Shared metabolic resources

On `codex/granular-uptake` from `8dc0f1321`, replace the [iron-only projection](#persistent-iron-and-energy-reserves)
with the [shared forecast](../systems/auto_evo.md#local-metabolism-and-reserves).
The same active reactions supply both primary routes and local demand for their
substrates. Move the five existing membrane curves unchanged into the compound registry.
Keep the strategy, niche and Auto-Evo JSON files byte-identical. The three-day
projection, growth clock, movement coefficients and water cycle stayed the same.

Repeat the 36 worlds on seeds 101–106 through G20. Continue the nine ordinary starts
on seeds 101–103 through G30. All 36 opening censuses and scenario settings matched.
The percentages below combine immediate following, waiting for depletion and hybrid
behaviour among wild bacteria by density in the starting patch. Weight each world equally.

| Starting patch | G20 iron only | G20 shared | G30 iron only | G30 shared |
| --- | ---: | ---: | ---: | ---: |
| Vents | 5.30% | 0.73% | 2.71% | 0.53% |
| Tide pools | 0.07% | 0.01% | 2.60% | 1.09% |
| Epipelagic, Heat off | 14.23% | 5.41% | 23.10% | 17.99% |
| Unequipped photoferrotroph | 2.34% | 2.66% | — | — |
| Equipped photoferrotroph | 11.10% | 1.57% | — | — |
| Five photoferrotrophs | 2.80% | 2.76% | — | — |

At G20 drift led 11 of 18 ordinary starts and generalists led seven. Drift led all
six five-way contests, averaging 97.2%. The equipped starter fell most on seed 104,
where seekers went from 32.4% to 1.3%. In the new runs hybrid briefly led two
five-way contests in G2. Waiting for depletion led the equipped start on seed 103
in G5 and G6. No individual seeking strategy led an ordinary start through G20.

Offshore on seed 101, waiting for depletion rose from 25.0% at G20 to 51.9% at G27
and 53.9% at G30. Its 29 clades all carried flagella. By density, 98.1% of that group
had chromatophores and less than 0.01% had a receptor. Drifters also had many
chromatophores (97.3%). The other two extended offshore starts had no seekers at G30.
Mutations, equipment, migration and competition vary together. This isolated rise
cannot establish the advantage of one behavioural change. All six offshore runs
reported blank player results at some point. The counts exclude the player.

The 30 fixed opening designs retained their division counts. Relative changes in
fitness were below 5 × 10⁻⁹. On the three seeds with live histories, the model still
predicted 66 divisions against 71 live readiness events by 540 s, with a mean absolute
error of 1.13 cycles per case. Following scored last at all 126 fixed-design censuses.
Its opening forecast was 10 divisions against 16 live events. This refactor leaves
the [division timing discrepancy](#fixed-designs-over-three-light-cycles) open.

Local archive `reports/lab/granular-uptake/resource-survey/` on
build `7f48b661b105` includes 846 censuses and 630 fixed scores. Across 81 checked
snapshots at G6, G20 and G30, 63,581 of 145,604 clade and habitat records listed
multiple donors and 7,056 used a donor in more than one route. All 4,878 patch donor
withdrawals matched summed awards. All 8,130 water entries stayed within supply.
At G6 and G20 the median reported time per phenotype budget rose from 47.8 to
66.8 µs. Median time per lab turn rose from 1.37 to 1.55 s. These are observations
from concurrent runs with different evolved populations. They only indicate cost.

## Persistent iron and energy reserves

Repeat the [encounter survey](#nutrient-encounters-in-auto-evo) with finite background
and plume iron, surface binding, glucose and ATP [carried through cell divisions](../systems/auto_evo.md#local-metabolism-and-reserves).
Keep the same Auto-Evo, niche and strategy JSON files byte for byte. Use the same six
scenarios and seeds 101–106. Run through G20 in each world and G30 for the nine ordinary
starts on seeds 101–103. Each candidate starts in the habitat's opening water. The
three-day trajectory is internal to a single evaluation. No water is debited across turns.

### Which cells share a sample?

Initially, each division left a competing sister in the sample until swimming separated
the two cells. This produced 43 divisions against 71 live opportunities through 540 s on
the three matched seeds. In the saved live runs the player returned from the editor
66 times. Every return restored the full background iron concentration and halved
intracellular iron, glucose and ATP. A normal wild division can happen without an editor
return. The live records therefore do not measure uninterrupted residence across divisions.

Vary those two assumptions independently at G0 on the same five designs and three
seeds. Use the original light cycle, thresholds, transport and competition from the
opening census in all four cases. Compare near-empty daylight fractions against
the observed fractions up to the live endpoint or 540 s. Mean absolute errors give
each of the 15 seed and design combinations equal weight.

| Water after division | Additional sisters | Divisions | Absolute miss per run | Low-iron daylight error |
| --- | --- | ---: | ---: | ---: |
| Retained | Yes | 43 | 2.00 | 33.1 percentage points |
| Retained | No | 66 | 1.13 | 10.7 percentage points |
| Fresh | Yes | 77 | 1.20 | 12.8 percentage points |
| Fresh | No | 78 | 1.13 | 16.5 percentage points |

Keep the depleted water. Estimate neighbouring uptake from the opening density alone.
This preserves the effect of local competition without assuming that each untracked
daughter remains nearby indefinitely. The three live seeds informed this choice,
so their agreement measures calibration. Seeds 104–106 lack matched live results.

### Fixed designs over three light cycles

The old model has no stored-energy trajectory. For a common time window project
its constant opening fitness over 540 s, count whole divisions and cap each history
at six, as in the live experiment. Compare the new trajectory's completed divisions
using the same cap. The last two columns average the daylight fraction spent below
1% of the initial background iron concentration, giving each seed equal weight.

| Photoferrotroph | Earlier projection | With reserves | Live by 540 s | Live full run | Low iron, model | Low iron, live |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Immediate following | 12 | 10 | 16 | 17 | 0.0% | 1.4% |
| Split drift | 18 | 16 | 16 | 16 | 0.6% | 10.4% |
| Hybrid | 15 | 12 | 14 | 14 | 1.1% | 16.1% |
| Wait for depletion | 15 | 13 | 13 | 13 | 1.1% | 15.1% |
| All-Traces drift | 18 | 15 | 12 | 12 | 27.2% | 39.3% |

The earlier total of 78 and the new 66 are both close to 71 because errors cancel.
The absolute miss stayed at 1.13 cycles per run. The new G0 mean fitness moved split
drift just ahead of all-Traces drift. Agreement with the full live ranking increased
from two to three of ten pairs. Immediate following still ranked last. By 540 s the
two leading live strategies were tied. The extra live completion for following came later.

Four of the 15 individual forecasts improved, six were unchanged and five worsened.
Even at full power the [division estimate](../../../src/auto-evo/simulation/PopulationDynamics.cs)
required 112.4 s on average for the follower, 95.6 s for waiting and 95.8 s for the
hybrid. All three live swimmers first reached readiness in 75 s on every seed. Even
if the follower paid every maintenance cost for 540 s, its opening rate allowed at
most four divisions per seed. Reserves alone cannot account for the live advantage.
Live readiness and the model's division clock differ. The forecast also omits death,
individual paths and the timing of growth and swimming relative to each other.

### Evolving populations

Measure the three seeking behaviours together as a fraction of wild bacterial density
in the starting patch. Give each occupied world equal weight. The middle column of
results includes the extra competing sisters. The final column uses only neighbours
from the opening census.

| G20 starting patch | Earlier encounters | Extra sisters | Final reserves |
| --- | ---: | ---: | ---: |
| Vents | 5.49% | 6.31% | 5.30% |
| Tide pools | 0.39% | 0.46% | 0.07% |
| Epipelagic, Heat off | 15.70% | 12.80% | 14.23% |
| Unequipped photoferrotroph | 5.54% | 0.64% | 2.34% |
| Equipped photoferrotroph | 7.83% | 10.65% | 11.10% |
| Five photoferrotrophs | 6.23% | 0.99% | 2.80% |

In the five-way contests, drift led all six patches at G20 with a mean of 96.7%.
Seeking increased in three worlds and decreased in three. The original follower
was still following in one patch, waiting in one, drifting in three and absent in
one. For the five unchanged designs, following ranked last at all 126 censuses.
Split drift led 19 times and all-Traces drift led the other 107.

Drift led ten of the 18 ordinary starts at G20 and generalists led eight. Only the
hybrid led an ordinary patch during G1–20 among the seeking strategies, offshore
on seed 103 from G4 to G12. Offshore G20 shares of 35.2% and 50.1% on seeds 101
and 103 account for almost the entire mean. The median was 0.04%. At G30 on
seeds 101–103 the mean shares were 2.71% in vents, 2.60% in tide pools and 23.10%
offshore. All six offshore runs reported missing player results at some point.
The comparisons exclude the player and use verified wild densities.

Local archives under `reports/lab/granular-uptake/` include `reserve-survey/`
(extra sisters, build `a07a4ade30bc`) and `reserve-census/` (final, `755e6a1049be`).
Each contains 36 worlds, 846 censuses and 630 fixed scores. The starting populations
and nutrient measurements match the earlier survey. All 15 final opening forecasts
on the live seeds reproduced the corresponding isolated controls.

## Nutrient encounters in Auto-Evo

**Closer on swimming cost, worse on the order of live completions.** Repeat the
[36-world survey](#foraging-across-environments) with the [encounter estimate](../systems/auto_evo.md#bacterial-foraging).
Keep the original seeds, starting cells, mutation weights, movement and recovery coefficients
and water cycle. Divide wild bacterial density by the total in each starting patch after
checking swimming ability and receptor specificity. Average those shares across the six seeds.

| G20 starting patch | Seekers before | Seekers now | Follow signal | Wait | Hybrid | Drift | Generalist |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Vents | 12.4% | 5.5% | 0.9% | 1.0% | 3.5% | 60.0% | 34.5% |
| Tide pools | 1.3% | 0.4% | <0.1% | 0.3% | <0.1% | 44.1% | 55.5% |
| Epipelagic, Heat off | 21.4% | 15.7% | 10.6% | 4.6% | 0.5% | 58.1% | 26.2% |
| Unequipped photoferrotroph | 7.8% | 5.5% | 2.3% | 3.2% | <0.1% | 70.0% | 24.5% |
| Equipped photoferrotroph | 9.7% | 7.8% | 3.0% | 3.5% | 1.4% | 59.3% | 32.9% |
| Five photoferrotrophs | 12.9% | 6.2% | 0.9% | 1.2% | 4.2% | 79.8% | 14.0% |

Sum the three seeking shares before rounding. Drift led 12 of 18 ordinary starts and
ordinary generalists led the other six. Two offshore worlds had 45.5% and 48.6% seekers.
The median across all six was 0.06%. The only individual seeking strategy to lead an
ordinary starting patch during G1–20 was the hybrid offshore on seed 103. It led from
G4 through G12 and peaked at 99.9% in G5. At G6 in the five-way contests, five original
followers were drifting and one was absent from the starting patch. Changes in policy,
equipment, metabolism and location can all affect these counts.

On seeds 101–103 by G30, seekers held 1.5% in vents, 1.5% in tide pools and 30.9%
offshore, down from 8.3%, 4.4% and 34.5% respectively. The offshore shares were
36.7%, 0% and 56.0%. Drift remained the single most common strategy in each of those
three patches. The six offshore worlds returned blank player results during the run.
The census excludes the player throughout.

### Agreement with live photoferrotrophy

Hold the five designs unchanged in separate evaluations of each contest's opening patch.
On seeds 101–103 the mean G0 estimates compare with the first live cycle as follows.

| Measurement | Previous | Revised | Live |
| --- | ---: | ---: | ---: |
| Additional ATP/s for following over waiting | 0.024 | 0.276 | 0.509 |
| Phosphate cue while following | — | 49.3% | 44.2% |
| Following gain in phosphate units/s over waiting | — | 0.59% | <0.01% |

Both swimmers carry the same equipment. The ATP estimate is the difference in net surplus.
Live movement includes turning and strain. The cue rate uses live scans while phosphate
was needed. The model reproduces the starting background and plume concentrations on
all three seeds. Its potential phosphate uptake for the follower was 0.339 units/s
against 0.290 realised in play. Storage and growth can limit uptake even in rich water.

| Fixed design | Previous G0 fitness | Revised G0 fitness | Live cycles ready out of 18 |
| --- | ---: | ---: | ---: |
| Follow phosphate | 0.010388 | 0.008895 | 17 |
| Split drift | 0.012516 | 0.012571 | 16 |
| Hybrid | 0.010446 | 0.010439 | 14 |
| Wait for depletion | 0.010428 | 0.010455 | 13 |
| All-Traces drift | 0.012660 | 0.012809 | 12 |

The revised G0 order agreed with two of ten live pairwise comparisons, down from three.
The G0–5 mean gave the same result. Across six seeds and G0–20, all-Traces drift ranked
first and following last in all 126 evaluations. Waiting beat hybrid in 117.
The [live totals](../systems/metabolism.md#photoferrotrophy-in-tide-pools) include unequal
survival times. By 300 s split drift still led following 11 to 10. The late advantage
was only one completed cycle in three runs per design.

Iron transport capped all-Traces fixation in 27 of 126 evaluations and immediate following
in 38. On the three live seeds at G0–5 neither design hit the cap. Yet the all-Traces
drifter spent 37.4% of recorded daylight in water below 1% of baseline dissolved iron,
against 11.0% for split drift and 1.5% for following, pooling seconds across seeds.
Low external iron alone does not prove starvation. The estimate lacks correlated exposure
over repeated divisions, competition for iron inside an individual water sample and the
timing of reserves and daylight. Test those mechanisms against the trajectories before
using strategy weights to compensate.

Local evidence lives in `reports/lab/granular-uptake/encounter-survey/` (build `96631b222583`).
See `paired_means.csv`, `design_comparison.csv`, `live_matched_seed.csv` and `iron_by_world.csv`.

## Foraging across environments

**Drift led 15 of 18 ordinary starting patches at G20.** All four
[foraging policies](../systems/auto_evo.md#bacterial-foraging) evolved. On `codex/granular-uptake`
at `8dc0f1321` with the pending uptake and foraging work, run the clade lab with combined
treatment, ordinary mutation and discovery, migration, and seeds 101–106. Use `Default`
for vents, `PondOrigin` for tide pools and `SunlitOrigin` for epipelagic water. The last
scenario disables Heat. Keep the game's normal water cycle throughout.

For each starting patch sum wild bacterial cells/µL by effective strategy, divide by total
wild bacterial density and average the six shares with equal seed weight. Exclude the player.
Equipment loss or low activity can turn an inherited swimming strategy into effective drift.
The generalist keeps ordinary AI. The census measures policy, not actual time in motion.

| G20 starting patch | Drift | Follow signal | Wait for depletion | Hybrid | Generalist | All three seekers |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Vents | 63.2% | 8.8% | 1.9% | 1.8% | 24.4% | 12.4% |
| Tide pools | 57.5% | 1.2% | 0.1% | 0.1% | 41.2% | 1.3% |
| Epipelagic | 52.8% | 11.3% | 4.8% | 5.3% | 25.9% | 21.4% |

Calculate totals before rounding. By G20, drift had appeared in 17 starting patches,
immediate following in 14, depletion searches in 12 and hybrids in 12. These are overlapping
counts. A policy can arrive by migration. Counting inherited seeking policies at G20 before
equipment and activity checks gives 22.5% in vents, 8.7% in tide pools and 25.6% offshore.
On tide pool seed 101, followers held 76.4% at G6. Both early following clades still followed
at G10. Clade 6, a photoferrotrophic descendant of clade 2, retained its phosphate receptor
and following policy but lost its flagellum. It drifted and held 23.17 of 28.14 wild cells/µL.
At G20 only 1.24% of tide pool cells on average could swim and sense ammonia or phosphate.
About 99% of that fraction used a seeking policy.

**Longer follow-up.** On the same three seeds as the live trials (101–103), the combined
seeker share from G20 to G30 went from 11.9% to 8.3% in vents, 2.6% to 4.4% in tide pools
and 40.6% to 34.5% offshore. In the latter case the G30 shares were 30.0%, 0% and 73.5%.
Only on epipelagic seed 103 did a seeking strategy lead at both checkpoints.
The player was absent from the starting patch in all six epipelagic runs by G20.

### Photoferrotrophy controls

Run 18 more tide pools on the same six seeds. Transfer a quarter of the starting population
to a wild photoferrotroph in place of acetogenesis, retaining glycolysis, pilus and wall.
Use the [live trial](../systems/metabolism.md#photoferrotrophy-in-tide-pools) split transporters
and start with the generalist policy. Compare no equipment with one flagellum and one phosphate
receptor. All twelve introduced lineages had adopted drift by G6. At G20 three equipped
founders followed phosphate and three drifted. One originally unequipped founder used the
hybrid and five drifted. Across the whole wild community, seekers held 9.7% versus 7.8%
respectively. Descendants can change metabolism and equipment.

In the third control divide the transferred quarter equally among the five live designs
and let them evolve. By G6 none of the original immediate followers still followed effectively.
Three drifted, two used the hybrid and one had gone extinct. All six starting patches were
drift-led at G20. Separately re-evaluate the five unchanged designs in the starting patch's
mean water at each census. These read-only scores isolate what the budget favours. The game
still selects mutable designs across all occupied habitats.

| Fixed photoferrotroph | G0 mean fitness, seeds 101–103 | Live first readiness | Live ready by 300 s | Live cycles ready out of 18 |
| --- | ---: | ---: | ---: | ---: |
| All Traces drift | 0.012660 | 68 s | 9 | 12 |
| Split drift | 0.012516 | 68 s | 11 | 16 |
| Hybrid | 0.010446 | 75 s | 9 | 14 |
| Wait for depletion | 0.010428 | 75 s | 9 | 13 |
| Follow phosphate | 0.010388 | 75 s | 10 | 17 |

That fitness order held in all 126 comparisons (six worlds × G0–20). Cheap drifting agrees
with the first live division. The budget misses the later advantage seen for immediate following
and ranks all Traces highest despite the fewest live completions. The follower's opening ATP
surplus averaged 1.085 versus 1.308 for split drift. The estimated poor phosphate encounter
fraction was only 4.3–4.5% at G0, limiting the possible benefit of movement. The model caps
collection at ambient transport and omits local peaks, diel reserves and the Other slider's
effect on iron uptake in the division waits. The live total differs by just one cycle between
immediate following and split drift. A lab turn represents many divisions. Compare the order
and mechanism, not elapsed time or absolute success rates. The next test is to measure
encounter gains and iron limitation directly against the live trajectories.

Local evidence lives in `reports/lab/granular-uptake/foraging-survey/` (build `8bb21de48a24`).
The archived lab runner adds census fields for policy, hardware and transport, plus the three
controls. See `worlds.csv`, `means.csv`, `focal.csv`, `fixed.csv` and `matched_comparison.csv`.
Use only G0–20 for comparisons across all seeds. The G30 follow-up uses ordinary starts only.

## Clade flux pilot

The [clade model](../systems/auto_evo.md#clade-flux) on `codex/clade-flux` used seeds 101–102,
10 × 50 Myr, combined treatment, fractional migration, normal phototrophy and 1× hydrogen.
Keep normal Heat settings for the vent and pond to test the game defaults. The two surface
scenarios disable Heat. Local histories under `reports/lab/clade-flux/` include `baseline`
(pre-change build on `237740d08`, fingerprint prefix `61ea25b3df20`) and `final` (`b6a30e50c25c`).
Reproduce the latter for each scenario with `./Simulate.ps1 -Scenario Default -Dynamics clade
-Seed 101 -Worlds 2 -Workers 2 -Generations 10` and separate output directories.

All four seed 101 generation-zero snapshots matched exactly. At generation five the unmodified
control ends. Densities below are the **census in the starting patch**, including the player,
in cells/µL. The clade count covers the whole world. A separate `-Dynamics both` rerun in
`control/Default` reproduced the original patch and species histories through generation five.

| Scenario, seed 101 | Original | Clade flux | Player in clade flux | World clades, original → flux |
| --- | ---: | ---: | ---: | ---: |
| Default | 2157.04 | 540.49 | 17.44 | 11 → 7 |
| PondOrigin | 5.596 | 36.835 | 1.721 | 13 → 10 |
| SunlitOrigin | 0.851 | 0.220 | 0 | 7 → 7 |
| SunlitForager | 13.701 | 0.188 | 0 | 35 → 12 |

All eight clade worlds completed. All 80 allocations converged in 1–8 passes. The lab reported
zero errors in all eight accounting categories across 2,542 patch-clade records. Scenario means
were 0.74–2.81 seconds per generation with two workers. Peak reported managed heap was 117 MiB.

| Generation ten, seeds 101 / 102 | Wild clades | Mean wild cells/µL including empty patches |
| --- | ---: | ---: |
| Default | 11 / 16 | 19.39 / 3.57 |
| PondOrigin | 42 / 24 | 46.86 / 16.58 |
| SunlitOrigin | 36 / 51 | 14.60 / 6.89 |
| SunlitForager | 37 / 37 | 273.90 / 6.50 |

**Balance risks.** The unedited player disappeared in all four surface runs at generation two
(net ATP about −1.48/s) and in pond 101 at generation nine (−0.017/s). A single deficit currently
suffices. In forager 101 the generation-ten estuary peaked at 2,746 cells/µL. Its largest clade
could support 2,476 cells/µL on energy and 1,376 on phosphate. Its ammonia share limited it to 762.
The patch used only 0.615 of 0.815 pmol/µL/day of ammonia across all clades. Other clades could
not use their whole shares. These are individual outcomes with provisional ammonia supply and
turnover assumptions. Two seeds cannot establish typical density or survival rates.

## Protein mutation comparison

On `codex/clade-flux` after `c7db3983b`, repeat the [pilot](#clade-flux-pilot) with
[protein mutations](../../auto_evo.md#protein-mutations). Both arms use clade flux. Compare
`reports/lab/clade-flux/final` with `protein` (build prefix `4016e88ca017`). The latter includes
`comparison.html` and `matched.csv`. All eight opening snapshots and all generation seeds matched.
The proposal pool changed, so later random draws can select different mutations. This comparison
combines yield, expression and repair changes.

Each pair below shows the original search → the new search at 500 Myr. Counts and equal-patch
mean densities exclude the player. Empty patches contribute zero. The last column counts living
wild clades carrying at least one yield upgrade in the new run, including inherited upgrades.

| Scenario | Seed | Wild clades | Wild cells/µL | Higher yield |
| --- | ---: | ---: | ---: | ---: |
| Default | 101 | 11 → 9 | 19.39 → 14.90 | 1 |
| Default | 102 | 16 → 21 | 3.57 → 12.63 | 11 |
| PondOrigin | 101 | 42 → 41 | 46.86 → 39.79 | 26 |
| PondOrigin | 102 | 24 → 31 | 16.58 → 12.21 | 21 |
| SunlitOrigin | 101 | 36 → 36 | 14.60 → 12.73 | 28 |
| SunlitOrigin | 102 | 51 → 36 | 6.89 → 21.39 | 27 |
| SunlitForager | 101 | 37 → 38 | 273.90 → 237.57 | 14 |
| SunlitForager | 102 | 37 → 32 | 6.50 → 13.02 | 7 |

**Uptake and yield.** At generation five, 19 of 59 wild clades had higher yield. At generation ten
this rose to 135 of 244, versus zero of 254 in the pilot. Upgrades occurred on hydrogenase (94),
acetogenesis (62) and rusticyanin (2), with some cells carrying several. Of 115 acetogenic clades,
41 had increased expression and 18 had both changes. In pond 101, clade 3 reached 120% expression
and 0.99 glucose per 12 H₂ at generation three, then 1.00 glucose at generation six. At generation ten
it received 14.8% of its local energy from hydrogen and the rest from dissolved and particulate matter.

All surviving wild clades in both arms had organic uptake. In the four open-water starts the new
generation-two wild communities still got 98.3–99.3% of their local energy from organics. The lab
does not edit the player. Its extinction timing was unchanged in every pair. The pond 101 starter
lost 0.092 ATP/s at generation nine, compared with 0.017 ATP/s previously.

**Variation.** Density rose in three pairs and fell in five. The median paired change was
−3.12 wild cells/µL. Two-seed medians went from 11.48 to 13.76 in vents, 31.72 to 26.00 in ponds,
10.75 to 17.06 in open water and 140.20 to 125.29 with a forager. Open-water seed 102 lost
15 wild clades and its last chromatophore carrier relative to the control despite higher density.
Two seeds per origin cannot establish a general effect on diversity or identify the contribution
of each mutation strategy.

All 80 allocations converged in 1–11 passes with zero reported errors across the eight accounting
categories. Of 2,285 patch-clade records, 1,897 had energy as the smallest positive support limit,
264 phosphate and 88 ammonia. The remaining 36 lacked positive fitness or energy support.
Auto-Evo averaged 1.96 seconds per generation with a peak reported managed heap of 118.2 MiB
versus 2.04 seconds and 117.0 MiB in the pilot.

## Ecological niche comparison

On `codex/clade-flux` after `e3d49a77d`, repeat the [protein runs](#protein-mutation-comparison)
with [ecological niches](../systems/auto_evo.md#ecological-niches). Local results under
`reports/lab/clade-flux/niche-verified` (build prefix `da3dd697f096`) include `comparison.html` and
`matched.csv`. The control is `protein`. All eight starting snapshots and all generation seeds
matched. Both arms used clade flux, combined treatment, normal hydrogen and phototrophy,
and 10 × 50 Myr. The surface starts disable Heat. The changed registry, trial allocation and
divergence bonus act together. Two seeds per origin cannot isolate a threshold effect.

At generation ten each pair shows previous → new wild census values, excluding the player.
World means weight patches equally, including empty patches. The final column counts distinct
wild clades earning at least 30% of local energy from oxygenic photosynthesis in at least one
patch with positive support after catches, before migration. Apply the same test to both histories.

| Scenario | Seed | Wild clades | World mean cells/µL | Starting patch cells/µL | Oxygenic clades |
| --- | ---: | ---: | ---: | ---: | ---: |
| Default | 101 | 9 → 13 | 14.90 → 18.65 | 448.74 → 567.15 | 0 → 0 |
| Default | 102 | 21 → 28 | 12.63 → 3.43 | 219.65 → 60.74 | 1 → 1 |
| PondOrigin | 101 | 41 → 43 | 39.79 → 127.18 | 109.73 → 429.97 | 1 → 6 |
| PondOrigin | 102 | 31 → 42 | 12.21 → 51.82 | 171.26 → 546.49 | 1 → 5 |
| SunlitOrigin | 101 | 36 → 53 | 12.73 → 29.50 | 0.00883 → 0.00353 | 1 → 8 |
| SunlitOrigin | 102 | 36 → 58 | 21.39 → 12.11 | 0.05687 → 0.06983 | 0 → 2 |
| SunlitForager | 101 | 38 → 68 | 237.57 → 65.65 | 0.00530 → 0.00092 | 7 → 7 |
| SunlitForager | 102 | 32 → 59 | 13.02 → 107.48 | 1.14061 → 1.45696 | 1 → 5 |

**Epipelagic transition.** Neither `SunlitOrigin` produced a founder at generation one. In the
controls, the first daughters got only 8.19% and 4.29% from dissolved organics. In the new runs
the starter got 99.996% from glucose and qualified for no role. At generation two its ATP balance
fell to −1.47 and −1.48 ATP/s. Each opening cohort donated 1 cell/µL to a daughter before the
parent died. Both daughters had 5% organic uptake. They got 94.97% and 94.51% of energy from
dissolved organics, the rest from hydrogen, and retained 0.846 and 0.646 cells/µL.

The first daughter in seed 101 got 99.98% of its local energy from oxygenic photosynthesis
by generation five. The first daughter in seed 102 qualified for photoferrotrophy and dissolved
organics at generation four, then acetogenesis and dissolved organics at generation six.
At generation ten it got 79.70% from hydrogen with acetogenesis still at baseline expression
and yield. Different local shares alone can change membership.

The seeded foragers survived without qualifying at generation one.
At generation two they earned 68.86% and 69.28% from dissolved organics and 30.48% and 30.45%
from particles. Each filled both roles in full. All four epipelagic starters died at generation
two in both arms. Player extinction timing was unchanged in the other pairs too.

**Spread and rarity.** The four epipelagic worlds rose from 142 to 238 wild clades combined.
The count reaching 1% of their own world's summed wild density fell from 29 to 21.
Oxygenic clades increased from 9 to 22. In both arms the first qualifying oxygenic allocation
appeared in generation five for seed 101 and generation eight for seed 102 in both scenarios.
The densest patch in each new world was an estuary, where oxygenic photosynthesis supplied
95.3–99.9% of wild energy. The large decline in
`SunlitForager` 101 accompanied a peak drop from 2,415 wild cells/µL on the coast to 493 in
an estuary. The starting patch remained sparse.

Across all worlds wild richness increased from 244 to 364, with a median paired gain of 14.
Mean wild density increased in five pairs and fell in three. The median paired change was
+10.26 cells/µL. The two-seed medians shifted from 13.76 to 11.04 in vents, 26.00 to 89.50
in ponds, 17.06 to 20.81 in open water and 125.29 to 86.57 with a forager.

**Checks.** Independently grouping realised awards reproduced all 2,475 local membership lists
across 80 generations. All 366 founders qualified. At generation ten 125 of 843 positive local
wild populations filled two roles and 718 filled one. Across all generations
phosphate limited 320 records, ammonia limited 156 and energy limited 1,953.
The remaining 46 lacked positive fitness or energy support. All allocations converged in 1–6
passes with zero errors in all eight accounting categories. All 88 snapshots matched the first
run before the JSON encoding fix after excluding time and memory measurements. The verified
run averaged 2.34 seconds per generation with a peak reported managed heap of 130.2 MiB,
compared with 2.09 s and 125.8 MiB for the first run and 1.96 s and 118.2 MiB for the control.

## Mutation strategy comparison

On `codex/clade-flux` after `7ca048817`, compare the [niche runs](#ecological-niche-comparison)
with [JSON mutation search](../systems/auto_evo.md#mutation-search). Local reports under
`reports/lab/clade-flux/` include `niche-verified` (control), `strategy` (first pass, build
`0953566af45b`) and `goals` (final, `7b5d32315157`, with `comparison.html` and `matched.csv`).
All eight starting snapshots and all generation seeds matched the control. Use two workers,
clade flux, combined treatment, normal hydrogen, phototrophy and 10 × 50 Myr. Both epipelagic
scenarios disable Heat. `SunlitForager` starts with 25 foragers and 75 player cells/µL.

**First pass.** Weighted single actions and sequences alone lost both seed 102 epipelagic
worlds. The seeded world went extinct at generation three with no eligible proposal among
21 generated designs. In the unseeded world the resident had negative net ATP in both
patches at generation four. None of 13 generated designs made the shortlist. All runs
completed, but the eight-world total of 8.46 s includes two empty worlds.

**Final pass.** Give residents with negative ATP a first attempt to restore a surplus with
up to three rounds of budgeted changes. All eight worlds retained wild populations. The
table uses the same generation-ten wild census and oxygenic membership measures as above.
Seconds sum Auto-Evo time over ten generations per world. Each pair shows control → final.

| Scenario | Seed | Wild clades | World mean cells/µL | Starting patch cells/µL | Oxygenic clades | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Default | 101 | 13 → 12 | 18.65 → 13.66 | 567.15 → 414.57 | 0 → 0 | 9.30 → 0.55 |
| Default | 102 | 28 → 24 | 3.43 → 7.02 | 60.74 → 41.80 | 1 → 5 | 13.30 → 1.03 |
| PondOrigin | 101 | 43 → 35 | 127.18 → 158.06 | 429.97 → 428.40 | 6 → 19 | 25.95 → 2.26 |
| PondOrigin | 102 | 42 → 14 | 51.82 → 45.64 | 546.49 → 757.08 | 5 → 5 | 19.66 → 0.75 |
| SunlitOrigin | 101 | 53 → 20 | 29.50 → 178.31 | 0.00353 → 0.06941 | 8 → 17 | 32.52 → 1.29 |
| SunlitOrigin | 102 | 58 → 22 | 12.11 → 7.01 | 0.06983 → 0.39738 | 2 → 4 | 28.84 → 0.94 |
| SunlitForager | 101 | 68 → 47 | 65.65 → 129.67 | 0.00092 → 0.00140 | 7 → 11 | 31.71 → 2.49 |
| SunlitForager | 102 | 59 → 38 | 107.48 → 9.59 | 1.45696 → 5.24195 | 5 → 2 | 26.27 → 2.06 |

**Epipelagic transition.** Player extinction timing stayed the same in every pair. The four
epipelagic player starters died at generation two. Neither unseeded start produced a first
generation daughter. At generation two the daughters retained 0.759 and 0.739 cells/µL and
earned 94.81% and 96.72% of energy from dissolved organics, the rest from hydrogen.
Both seeded foragers qualified for dissolved and particulate organics at generation two.

At generation four in unseeded 102, the original daughter failed its energy budget. Its
descendant survived at 0.082 cells/µL with a surplus of 1.20 ATP/s and earned 56.86% from
dissolved organics and 43.14% from acetogenesis. In seeded 102 a daughter persisted after
the forager died in the starting patch at generation three. Changing the search also changes
the subsequent draws. Two seeds cannot establish a general rescue rate.

The first oxygenic allocation meeting the threshold moved from generation five to seven
in unseeded 101. It stayed at five in seeded 101 and eight in both 102s. By generation ten
the four worlds together had 238 → 127 wild clades, 21 → 42 reaching 1% of their own world's
summed wild density and 22 → 34 qualifying oxygenic clades. All four starting patches gained
wild density, but both 102 world means fell. In seeded 102 the maximum fell from 1,201 cells/µL
in an estuary to 182 in a vent, despite oxygenic photosynthesis providing 99.28% of wild energy
in the starting patch.

**Across all origins.** Wild clades fell from 364 to 212 (median paired change −21).
The count reaching 1% rose from 55 to 85. World mean wild density rose in four pairs and fell
in four (median paired change −0.69 cells/µL). Two-seed medians moved from 11.04 to 10.34 in
vents, 89.50 to 101.85 in ponds, 20.81 to 92.66 in open water and 86.57 to 69.63 with a forager.

**Time and search budget.** Summing the 80 Auto-Evo timers gives 187.54 → 11.36 s overall
and 119.33 → 6.77 s for epipelagic origins. These totals exclude startup and sum concurrent
worlds. The per-generation median fell from 1.062 to 0.063 s. Mean time at generation one fell
from 199 to 109 ms, and at generation ten from 7.97 to 0.44 s. Peak reported managed heap
fell from 130.2 to 93.1 MiB. Summed search time fell from 183.54 to 2.76 s for 2,142 → 1,682
resident-patch visits (85.69 → 1.64 ms each). Habitat time, including allocation and candidate
trials, rose from 2.47 to 6.88 s and now accounts for 61% of the total.

Of 17,504 attempts, 9,306 generated designs and 6,091 reached the shortlist. Sequences produced
2,554 designs in 4,930 attempts. The energy goal evaluated 1,229 alternatives in 70 attempts
and restored a surplus in 63. These designs still face normal admission. The old search counted
partial variants at pruning, so raw candidate counts are incompatible.

**Checks.** Independent reconstruction from awards matched all 1,899 local membership lists.
All 217 founders qualified and all patches respected attempt and shortlist limits. Energy limited
1,308 records, phosphate 388 and ammonia 159. The remaining 44 lacked positive fitness or support.
All 80 allocations converged in 1–9 passes with zero errors in all eight accounting categories.
Repeating the final configuration in `goals-repeat` reproduced all 88 snapshots exactly after
excluding timing and heap measurements. The repeat took 10.53 s in Auto-Evo, including 2.55 s
of search, and peaked at 93.1 MiB of reported managed heap.

## Direct resource comparison

After `7d70947c3` on `codex/clade-flux`, compare [direct patch resources](../systems/auto_evo.md#patch-resources)
against the [mutation strategy runs](#mutation-strategy-comparison). The local experiments in
`reports/lab/clade-flux` use two workers, combined treatment, clade flux, seeds 101 and 102,
normal hydrogen, phototrophy and 10 × 50 Myr. Only the epipelagic origins disable Heat.

**Ecology.** All eight starting states and all 80 subsequent observations matched the fresh
`flat-control` (build `bba1d29abc17`), the earlier `goals` and `goals-repeat` runs, and each
other. Compare all fields except time, heap and allocation profiling. Sort independent
migration transfers by clade, source and destination. The preceding table's final clade counts,
oxygenic membership, starting patch and world densities apply unchanged. The four epipelagic
players died at generation two and all eight wild communities survived. All 1,899 local role
lists reconcile with awards. The 217 founders, 17,504 attempts and 6,091 shortlisted candidates
match. No errors occurred in any of the eight accounting categories. All generations converged
in 1–9 passes. These findings cover only the eight specified histories.

**Timing.** The earlier Stage 1 runs took 11.36 and 10.53 s. Repeating Stage 1 on the clean
commit took 8.42 s. Use that fresh control throughout. The first flat implementation
(`flat-profile`, build `b2fbb3293707`) took 6.85 s. The final version caches foraging and
hunting eligibility for the lifetime of each local design budget. `flat` (`cfaf21e12e91`)
and the formatting-only rebuild in `flat-repeat`, `flat-third` and `flat-fourth` (`5aa2e419b6c4`)
ran in alternating scenario order. The last two batches reused the same verified assembly.
See `flat/comparison.html` and `flat/matched.csv`. All times sum Auto-Evo steps, excluding
startup and generation zero. They measure work across concurrent worlds.

| Scenario | Seed | Stage 1 (s) | Stage 2 median (s) | Stage 2 range (s) | Split trials |
| --- | ---: | ---: | ---: | ---: | ---: |
| Default | 101 | 0.392 | 0.384 | 0.322–0.493 | 277 |
| Default | 102 | 0.752 | 0.656 | 0.552–0.760 | 515 |
| PondOrigin | 101 | 1.808 | 1.461 | 1.190–1.668 | 2,048 |
| PondOrigin | 102 | 0.516 | 0.530 | 0.421–0.638 | 553 |
| SunlitOrigin | 101 | 0.941 | 0.809 | 0.765–1.070 | 1,073 |
| SunlitOrigin | 102 | 0.675 | 0.574 | 0.546–0.795 | 688 |
| SunlitForager | 101 | 1.863 | 1.387 | 1.370–1.798 | 2,721 |
| SunlitForager | 102 | 1.475 | 1.120 | 1.107–1.573 | 1,521 |

Total times were 6.40, 8.80, 7.29 and 6.42 s. Their median was 6.86 s (18.6% lower).
Aggregate within a run before taking the median. One run exceeded the control. Across the
per-world medians the median paired difference was −0.117 s and pond seed 102 regressed
by 0.014 s. Two-seed median seconds per world moved from 0.572 to 0.520 in vents, 1.162 to
0.990 in ponds, 0.808 to 0.692 in open water and 1.669 to 1.252 with a forager. Epipelagic
origins combined took 4.95 → 3.88 s. The generation-ten mean fell from 373 to 277 ms. Peak
reported managed heap moved from 93.1 to 93.3 MiB at the median and reached 93.6 MiB.
The spread and the single fresh control limit the precision of the speed comparison.

**Profile.** Median habitat time fell from 5.13 to 3.85 s and mutation search from 2.01 to
1.64 s. For the [allocation profile](../../evolution_lab.md#clade-allocation-profiling), average
the four final runs. Of 4.07 s of habitat time, 2.65 s (65.2%) went to testing adaptations
across a lineage's range, 1.01 s (24.9%) to founder selection and 0.18 s (4.5%) to final
settlement. Provisional water and opening allocation took the remaining 5.4%.

Each run evaluated 37,967 community budgets and performed 11,835 local allocations, including
9,396 split trials. In the detailed timers, constructing budgets took 1.67 s and food competition
1.75 s, including 0.80 s for prey exposure and hunting. Primary allocation took 0.27 s and
membership 0.11 s. These measurements overlap the preceding phases. The next performance
question is how much work can be shared across related trials without changing exposure,
reproductive fitness or donor use.

## Migration and discovery comparison

On `codex/clade-flux`, compare Stage 2 (`d19ddbe38`) with
[clade migration and discovery](../systems/auto_evo.md#migration-and-discovery).
Repeat the same eight worlds, two workers, combined treatment, clade flux, normal hydrogen,
phototrophy and 10 × 50 Myr. Only the two epipelagic scenarios disable Heat. Under
`reports/lab/clade-flux`, see `arrival-1/comparison.html`, `matched.csv` and `dispersal.csv`.
Use seeds 101 and 102 per origin. Each matched generation zero and run seed was identical.
All batches completed. The three repetitions of each version agreed on all 88 censuses
and their ecological records, ignoring diagnostics and ordering independent transfers by
clade, source and destination. Computing first-user water only on demand also reproduced
the eager Stage 3 pilot (`arrival-pilot-1`, build `7e6946f3bf39`).

**Generation ten.** Each pair gives Stage 2 → Stage 3. Exclude the player. Average wild
density equally across all patches including empty ones. Count a patch with positive
wild density as occupied. Count a clade as oxygenic if it received at least 30% of its
realised energy from oxygenic photosynthesis in a supported patch before migration.

| Scenario | Seed | Wild clades | World mean cells/µL | Starting patch cells/µL | Occupied patches | Oxygenic clades |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Default | 101 | 12 → 34 | 13.66 → 31.94 | 414.57 → 384.40 | 3 → 22 | 0 → 0 |
| Default | 102 | 24 → 31 | 7.02 → 19.89 | 41.80 → 622.74 | 12 → 28 | 5 → 2 |
| PondOrigin | 101 | 35 → 35 | 158.06 → 187.91 | 428.40 → 587.67 | 19 → 21 | 19 → 12 |
| PondOrigin | 102 | 14 → 9 | 45.64 → 61.83 | 757.08 → 1,055.27 | 17 → 13 | 5 → 5 |
| SunlitOrigin | 101 | 20 → 21 | 178.31 → 126.53 | 0.06941 → 0.000164 | 14 → 20 | 17 → 10 |
| SunlitOrigin | 102 | 22 → 21 | 7.01 → 10.75 | 0.39738 → 4.96615 | 16 → 23 | 4 → 4 |
| SunlitForager | 101 | 47 → 58 | 129.67 → 194.64 | 0.00140 → 0.000377 | 20 → 31 | 11 → 15 |
| SunlitForager | 102 | 38 → 37 | 9.59 → 3.67 | 5.24195 → 1.05752 | 22 → 26 | 2 → 2 |

All eight wild communities survived. Summed richness rose from 212 to 246, while clades
reaching 1% of their own world's summed wild density fell from 85 to 76 and oxygenic
qualifiers from 63 to 50. Of 256 patches, 123 → 184 were occupied, 57 → 59 exceeded one
wild cell/µL and 38 → 36 exceeded ten. Most of the extra occupancy was at low density.
The median paired change was +0.5 clades and +14.53 cells/µL. Six world means increased.
Two-seed medians were 10.34 → 25.91 in vents, 101.85 → 124.87 in ponds, 92.66 → 68.64
in open water and 69.63 → 99.15 with a forager. Two seeds cannot establish a general effect.

**Separating the changes.** With only discovery changed (`arrival-discovery-1`,
`2bc0fc1dc396`), both ponds and all four epipelagic histories reproduced Stage 2.
In generation three, vent 101 awarded the slime jet to clade 2 instead of 3 and vent 102
awarded rusticyanin to 3 instead of 2. This control ended with 11 and 27 wild clades
respectively. With both changes, the eight worlds made 1,390 → 1,535 migration attempts
over ten generations and approved 755 → 792. Actual positive transfers were 745 → 792
as a source can die before dispersal. Discovery awards including player offers went from
119 to 122, contested draws from 81 to 85 and player offers stayed at 16.

**Epipelagic starts.** The first changed set of accepted migrations came in generations
3, 4, 2 and 3 in table order. In unseeded 101, clade 2 offered a delivered 0.07591 cells/µL
from patch 10 to 23. Estimated support fell from 0.25089 to 0.03285 and the arrival failed.
Both unseeded daughters had already established at generation two as before. The first
oxygenic qualifications stayed at generations 7, 8, 5 and 8. Despite fewer transfers
(485 → 452), occupied patches rose from 72 to 100, including 34 → 35 above one wild
cell/µL. Three starting patches lost density. The exception was unseeded 102, up 12.5-fold
with 99.1% of local wild energy from oxygenic photosynthesis. All four unedited epipelagic
players still died at generation two. Pond 101 lost its player one generation earlier
(8 instead of 9). The remaining three players survived.

**Accounting.** All generations converged in 1–19 passes, previously 1–9, with zero
errors across the eight accounting categories. Reconstructing local roles from awards
matched all 1,899 → 2,011 records, including 217 → 251 founders. Energy limited
1,308 → 1,409 records, ammonia 159 → 182 and phosphate 388 → 395. The remaining 44 → 25
lacked support. Resident visits increased from 1,682 to 1,760, mutation attempts from
17,504 to 20,832 and shortlisted designs from 6,091 to 7,589.

**Timing.** Sum the 80 Auto-Evo steps across concurrent workers, excluding startup.
Take the median of three totals per build, reversing scenario order on the second run.
The clean Stage 2 build (`arrival-control-1` through `-3`, `e958d5d3b13b`) took
6.420, 6.409 and 8.348 s. Adding phase timers and winner logging to Stage 2
(`arrival-timed-1` through `-3`, `28f3c0dccc6b`) gave 8.431, 7.413 and 8.622 s.
Stage 3 (`arrival-1` through `-3`, `e56141ebe895`) took 7.014, 7.111 and 6.991 s.
Its median was 9.2% above clean Stage 2 and 16.8% below instrumented Stage 2. Run
variation and changed populations preclude a firm conclusion about overall speed.

| Instrumented medians | Stage 2 | Stage 3 |
| --- | ---: | ---: |
| Migration inside Auto-Evo | 0.549 s | 0.370 s |
| Habitat | 4.608 s | 3.996 s |
| Mutation search | 2.069 s | 1.768 s |
| Auto-Evo | 8.431 s | 7.014 s |
| Discovery at application | 0.595 s | 0.393 s |
| Auto-Evo plus discovery | 9.047 s | 7.407 s |
| Peak reported managed heap | 93.5 MiB | 93.6 MiB |

Sum [discovery time](../../evolution_lab.md#migration-and-discovery-profiling) with Auto-Evo
within each repetition before taking the median. Across per-world instrumented medians,
six were faster, both vent worlds were slower and the median paired change was −0.176 s.
For the four epipelagic worlds combined, Auto-Evo took 3.874 s clean, 5.146 s with
instrumentation and 3.900 s in Stage 3. Both trial phases took about a third less time
in the instrumented comparison. These headless runs do not measure interactive latency
when migration steps share the serial trial workspace.

## Dissolved resource comparison

Compare `ccc32f7d2` to the new dissolved inputs, chemical losses, connected nitrogen budget and
perfect passive capture on `codex/clade-flux`. Use the same [food chain comparison](#food-chain-comparison)
settings and fresh controls. Histories and timings are in `reports/lab/clade-flux/plume` under
`before1`–`before3` and `after1`–`after3`. Each world ran for 10 × 50 Myr with two workers across
the two seeds. All 88 snapshots agreed within each build across repeats when comparing the
ecological state and resource ledgers without timing. The accounting checks passed.

| Start | Seed | Wild clades | Wild cells/µL | Occupied patches | Oxygenic clades | Auto-Evo (s) |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Vent | 101 | 34 → 26 | 31.94 → 24.35 | 22 → 24 | 0 → 8 | 1.156 → 0.740 |
| Vent | 102 | 31 → 36 | 19.89 → 1.86 | 28 → 27 | 2 → 2 | 0.997 → 1.012 |
| Tide pool | 101 | 35 → 36 | 187.91 → 17.44 | 21 → 19 | 12 → 16 | 1.089 → 1.105 |
| Tide pool | 102 | 9 → 21 | 61.83 → 3.63 | 13 → 16 | 5 → 5 | 0.333 → 0.694 |
| Epipelagic | 101 | 21 → 11 | 126.53 → 27.04 | 20 → 16 | 10 → 8 | 0.505 → 0.378 |
| Epipelagic | 102 | 21 → 30 | 10.75 → 1.10 | 23 → 29 | 4 → 6 | 0.677 → 0.864 |
| Epipelagic with forager | 101 | 58 → 66 | 194.64 → 20.22 | 31 → 31 | 15 → 23 | 1.652 → 2.506 |
| Epipelagic with forager | 102 | 37 → 61 | 3.67 → 2.37 | 26 → 33 | 2 → 4 | 0.925 → 1.512 |

The table shows generation ten. Density is the mean over all patches including empty ones.
Count a wild clade once per world with positive density anywhere. Oxygenic clades also need
membership in the oxygenic phototroph niche in the final allocation. Every world kept wild
clades. The player lineage persisted in four worlds instead of three, gaining tide pool 101
but remaining absent from all four epipelagic starts.

**Density and richness.** The mean across the eight worlds fell from 79.64 to 12.25 wild
cells/µL. Total wild richness rose from 246 to 287, but 175 clades never reached 1 cell/µL
in any patch at the last census, up from 139. Clades reaching 10 cells/µL somewhere fell
from 82 to 33. Both seed 101 epipelagic starting patches improved locally despite falling
world means. Without a forager the starting patch rose from 0.0002 to 1.42 wild cells/µL.
With a forager it rose from 0.0004 to 0.66. Both seed 102 starting patches declined.

**Limits.** Across the ten turns, energy constrained 1,409 → 1,786 clade–patch records,
ammonia 182 → 731 and phosphate 395 → 206. The other 25 → 14 records lacked support.
Ammonia's share rose from 9.1% to 26.7%. The vent pattern differed. There phosphate
limited 170 of 191 records, up from 80 of 206. In the seed 101 home vent the final daily
phosphate budget fell from 0.00787 to 0.0000349 µM. The new vent has no direct phosphate
source. In the ordinary seed 101 epipelagic start the home ammonia budget fell from
0.123 to 0.00101 µM/day. These runs changed multiple mechanisms together. The headless
lab uses mean concentrations and cannot establish encounter rates in the live stage.

**Cost.** The median sum of Auto-Evo seconds over 80 generations rose from 7.251 to
8.801 (+21.4%). Individual world medians in the table need not sum to that figure.
Habitat time rose from 4.466 to 5.628 s, including 2.978 → 3.903 s comparing adaptations.
Allocation count rose from 16,345 to 21,414. Habitat time per allocation fell from 0.273
to 0.263 ms. Opening water time fell from 49.6 to 40.4 ms. The maximum number of passes
fell from 19 to 6. The median peak sampled managed heap rose from 91.9 to 109.1 MiB.
The comparison includes changing ecological workloads and is limited to two map seeds.

**Moving the profiles to JSON.** Against the `2c48e41a3` chemistry, the same eight worlds
matched in all 88 ecological snapshots and resource ledgers, excluding timings. The 3,015
water accounting entries passed the withdrawal checks. See `checked1` and
`microfinal1/equivalence.csv` in the same report directory. The lab uses patch means.
Live tests check discharge placement,
drift, reloads and [abstract sources](../systems/play_area.md#configuring-dissolved-sources).

## Microbiome water budgets

**M1–M2 on `codex/microbiome-budgets` from `99e340213`.** Compare the previous
`reports/lab/clade-flux/plume/microfinal1` histories with `reports/lab/microbiome-budgets`
(build prefix `e64f64897b86`). Use the same four scenarios, seeds 101 and 102, combined
treatment, clade flux, normal hydrogen and phototrophy, two workers and 10 × 50 Myr.
Only the two epipelagic scenarios disable Heat. The [partition](../integration_contracts.md#evolutionary-habitat-budgets)
attributes the accepted patch budget. The population model still competes at patch means.

**Flushing diagnostic.** An initial Default trial (`vent-initial`, `45242f5b34f8`) added
0.000115 µM/day of vent phosphate while retaining the old vent exemption from phosphate
flushing. Seed 101 opened at 4.77 µM in the vent and 1.21 µM in surface water. With the
[final assumed input](../scientific_assumptions.md#vent-water) of 0.00115 µM/day and 1% daily
flushing, those values were 0.115 and 0.163 µM. The corresponding controls were 0.116 and
0.165 µM. The diffuse sample had 0.447 µM, with 0.105 µM elsewhere in that vent. The two
changes were made together. The trial does not isolate the effect of either parameter.

**Settlement at generation ten.** Compare mean wild cells/µL over all mapped patches
including empty ones. Each column gives control → M1–M2.

| Origin | Seed 101 | Seed 102 |
| --- | ---: | ---: |
| Default | 24.35 → 62.80 | 1.86 → 21.56 |
| PondOrigin | 17.44 → 18.54 | 3.63 → 3.63 |
| SunlitOrigin | 27.04 → 24.74 | 1.10 → 5.06 |
| SunlitForager | 20.22 → 54.10 | 2.37 → 32.59 |

The two Default starting vents rose from 3.48 to 996.49 and 11.64 to 645.24 cells/µL
including the player. In seed 101, realised phosphate use rose from 0.0000349 to 0.00987
pmol/µL/day including recycling. The similar opening stocks disguise very different renewal.
Unseeded open water 101 fell locally from 1.42 to 0.0021 cells/µL. These two seeds per origin
cannot establish typical changes. Test sensitivity to the delivered phosphate fraction and
competition for local supply before drawing conclusions about vent density.

**Checks.** All 80 allocations converged in 1–9 passes. All eight accounting error counts
were zero. The 88 snapshots covered 2,816 patch censuses and 5,060 habitat samples.
The 4,885 habitat resource entries reconciled with 3,015 patch water entries and respected
the local exposure ceilings. Summed Auto-Evo time was 7.93 s with a peak sampled managed
heap of 94.9 MiB. The automated live tests cover the shared chimney field and plume footprint.

## Microbiome competition

**M3 on `codex/microbiome-budgets` from `f25f590dce`.** Compare the [M1–M2 panel](#microbiome-water-budgets)
with `reports/lab/microbiome-m3` (build prefix `ed5e1c1347c2`). Use the same seeds, scenarios,
settings and ten generations. Change the [settlement calculation](../systems/auto_evo.md#patch-resources).
Keep the mutation shortlist, vacancy selection and migration trials at patch scale.

**Local support.** In the first Default 101 allocation, the player divided at 0.01824/s
at black smokers and 0.003446/s in each other sample. Supported cells/µL were 679.42 at
black smokers, 1,828.89 at alkaline vents, 497.01 at diffuse vents and 392.08 in surrounding
water. Weighting by area gave 412.51 cells/µL before player adjustments and migration.
The existing tolerance check combines environmental scores. An unfavourable temperature
alone need not prevent reproduction.

Of 2,675 patch and clade observations, 1,447 had multiple samples. Local fitness differed
in 263 of these. In 27 observations a clade with zero fitness and zero population in the
surrounding water received positive patch support. These are repeated observations across
generations, so a lineage can contribute more than once.

**Generation ten.** Mean wild cells/µL across all mapped patches including empty ones,
in M1–M2 → M3 order.

| Origin | Seed 101 | Seed 102 |
| --- | ---: | ---: |
| Default | 62.80 → 41.98 | 21.56 → 18.36 |
| PondOrigin | 18.54 → 20.95 | 3.63 → 3.15 |
| SunlitOrigin | 24.74 → 24.74 | 5.06 → 5.68 |
| SunlitForager | 54.10 → 54.73 | 32.59 → 33.34 |

Including the player, density in the two starting Default vents fell from 996.49 to 607.36
and from 645.24 to 550.42 cells/µL. Other origins changed in both directions. Two seeds
per scenario are insufficient to estimate a typical effect.

**Checks.** All 80 allocations converged in one to six passes. The 4,600 local observations
reconstructed patch populations within 6 × 10⁻¹⁴ cells/µL. No source overdrafts or errors in
the eight accounting categories were recorded. Summed Auto-Evo time was 8.94 s.
Repeat the two Default worlds on build `2dbdaa7c896f`, saving at generation five and
resuming to ten. All 22 observations matched the uninterrupted run with
`tools/compare_evolution_lab.py` (see `reports/lab/microbiome-m3/replay.csv`).

## Microbiome selection

**M4 on `codex/microbiome-budgets` from `f25f590dce`.** Compare the [M3 panel](#microbiome-competition)
in `reports/lab/microbiome-m3` (build prefix `ed5e1c1347c2`) with `reports/lab/microbiome-m4`
(`267672ea8129`). Both include the uncommitted M3 settlement changes. Run the combined
treatment with clade dynamics and two workers for ten 50 Myr generations per world.
Use seeds 101 and 102 for each origin. M4 also uses local samples for mutation search,
vacancies, speciation, migration and discovery trials.

**Selection.** Named microbiomes supplied 6,430 of 22,064 mutation attempts, 2,214 of
7,902 shortlisted candidates and the winning niche for 73 of 249 successful founders.
Of 1,396 migration trials, 579 targeted patches with multiple samples. Of these, 485 passed,
including two whose surrounding water alone could not support the delivered density.
The runs recorded 123 discovery awards. These counts include repeated visits to a patch.

**Generation ten.** Mean wild cells/µL across all mapped patches including empty ones,
in M3 → M4 order.

| Origin | Seed 101 | Seed 102 |
| --- | ---: | ---: |
| Default | 41.98 → 4.47 | 18.36 → 14.12 |
| PondOrigin | 20.95 → 37.32 | 3.15 → 9.44 |
| SunlitOrigin | 24.74 → 24.79 | 5.68 → 6.44 |
| SunlitForager | 54.73 → 33.92 | 33.34 → 18.88 |

The largest drop occurred in Default 101. Wild clades occupied 24 of 31 patches in M3
and only the vents and adjacent seafloor in M4. Seven of 16 migration trials from the
seafloor to the bathypelagic patch passed in M3. All nine M4 trials fell short of the
delivered density. This destination has only surrounding water. The changes combine several
selection steps and altered random draws. Two seeds per origin cannot establish a typical
balance effect.

**Subsequent migration change.** These M4 histories used the full-arrival requirement.
In Default 101 six of the nine failed crossings had zero support. The other three had
positive capacity below the delivered offer. The closest was clade 3 in generation nine
at 0.01220 supported against 0.01273 delivered cells/µL. The
[revised screen](../systems/auto_evo.md#migration-and-discovery) caps the arrival at support.
The histories above predate this change and cannot establish its effect on later occupancy.

**Checks.** All 80 allocations converged in one to seven passes. The 3,843 local observations
reconstructed 2,228 patch and clade populations within 3 × 10⁻¹⁴ cells/µL. In 23 observations
a clade had positive support despite zero fitness in surrounding water. There were no source
overdrafts or errors in the eight accounting categories. Summed Auto-Evo time was 10.82 s.
Both Default worlds saved at generation five and resumed to ten matched all 22 uninterrupted
observations (`reports/lab/microbiome-m4/replay.csv`).

## Food chain comparison

Compare Stage 3 (`547932cac`) and the [realised food chain](../systems/auto_evo.md#food-chain)
on `codex/clade-flux`. Keep the same eight worlds, seeds 101 and 102, combined treatment,
clade dynamics, normal hydrogen, phototrophy and 10 × 50 Myr. Only epipelagic scenarios
disable Heat. Use two independent workers. In `reports/lab/clade-flux`, see the interactive
diet explorer in `flow-1/comparison.html`, `matched.csv` and `energy.csv`.

**Ecology.** All 88 observations, including generation zero, agreed across three fresh
runs per stage and the previous `arrival-1` histories. Order independent migration transfers
by clade, source and destination. Exclude elapsed times, heap, profiling diagnostics and the
three changed display fields, patch `Niches`, outcome `HoldsNiche` and energy `Flows`.
Retain every clade's ecological memberships, designs, awards, resource withdrawals, dispersal
decisions and discovery winners. All worlds completed with zero errors in the eight accounting
categories. All turns converged in 1–19 passes. Reconstructing roles from realised awards
matched 2,011 records, including 251 founders. Energy constrained 1,409 records, ammonia
182 and phosphate 395. The remaining 25 lacked support.

| Origin | Seed | Wild clades | Wild cells/µL | Occupied | Food links | Stage 3 (s) | Stage 4 (s) |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Default | 101 | 34 | 31.94 | 22 | 292 | 0.873 | 1.123 |
| Default | 102 | 31 | 19.89 | 28 | 393 | 0.814 | 1.008 |
| PondOrigin | 101 | 35 | 187.91 | 21 | 1,061 | 1.147 | 1.305 |
| PondOrigin | 102 | 9 | 61.83 | 13 | 141 | 0.340 | 0.427 |
| SunlitOrigin | 101 | 21 | 126.53 | 20 | 288 | 0.527 | 0.681 |
| SunlitOrigin | 102 | 21 | 10.75 | 23 | 173 | 0.688 | 0.898 |
| SunlitForager | 101 | 58 | 194.64 | 31 | 847 | 1.719 | 1.684 |
| SunlitForager | 102 | 37 | 3.67 | 26 | 577 | 1.005 | 0.933 |

Generation ten uses equal patch weights including empty patches. Occupancy requires
positive wild density. The [previous comparison](#migration-and-discovery-comparison)
gives starting densities, oxygenic clades and player outcomes, all unchanged. All eight
wild communities survived and all four epipelagic players still died at generation two.

**Display audit.** Count links including the player. Reconcile 9,747 positive awards by
patch, consumer and source, combining chunk sizes of the same compound and light routes.
The 8,810 resulting links matched every recorded flow and the energy totals of all 1,986
funded diets. Of these, 1,853 drew on multiple sources. The links comprised 3,764 compound
inputs, 528 chunks, 1,507 dissolved organic inputs, 514 particulate organic inputs and
2,497 prey links. No host award occurred. The tree-free runs omitted 16,687 historical
leaf records. Those leaves measured potential opportunities, so their count cannot be
compared directly to the number of realised links.

**Timing.** In scenario order, reversing the second repetition, Stage 3 (`flow-control-1`
through `-3`, build `830ce05624c7`) took 8.107, 7.093 and 6.994 s. Stage 4 (`flow-1` through
`-3`, `e41708d6d045`) took 8.164, 9.049 and 6.797 s. Times sum Auto-Evo work across concurrent
workers before taking the median. They exclude startup, post-run discovery and rendering.
The median rose 15.1% from 7.093 to 8.164 s. Per-world medians rose in six pairs, with a
median paired change of +0.156 s. The two-seed means per origin at the median repetition
were 0.843 → 1.065 s in vents, 0.740 → 0.866 s in ponds, 0.607 → 0.789 s in open water
and 1.364 → 1.309 s with a forager. All four epipelagic worlds together took 3.930 → 4.301 s.
The generation-ten mean rose from 309 to 362 ms. Median peak reported managed heap fell
from 93.55 to 92.07 MiB.

The same 20,832 mutation attempts and 7,589 shortlisted designs ran in both stages.
Habitat time increased from 4.076 to 5.048 s and search time from 1.764 to 2.083 s.
Time outside habitat, search and migration fell from 0.902 to 0.536 s. This remainder
includes tree construction and other work. Adding discovery to each repetition gave
medians of 7.484 and 8.669 s.

**Interleaved control.** A separate local diagnostic build (`17bd12153548` under
`flow-diagnostic`) kept Stage 4's food links and enabled or skipped the original
`GenerateMiche` steps. Only this diagnostic assembly had a switch. For each scenario,
run the same two seeds consecutively with and without trees. Alternate which goes first
by scenario and repetition. Compare three repetitions after the final visual changes.
All 528 observations matched the corresponding Stage 4 records, including every food
link, after removing the additional patch trees and the usual timing diagnostics.

| Eight-world total | With trees | Without trees |
| --- | ---: | ---: |
| Repetition 1 | 9.244 s | 9.130 s |
| Repetition 2 | 8.815 s | 9.111 s |
| Repetition 3 | 9.351 s | 8.851 s |
| Median | 9.244 s | 9.111 s |
| Median including discovery | 9.768 s | 9.679 s |
| Median peak managed heap | 93.61 MiB | 92.08 MiB |

Removing the trees reduced the median by 1.4%. Ten of twelve paired scenario batches
were faster, with a median paired change of −0.063 s per two-world batch. Time outside
habitat, search and migration fell from 1.127 to 0.563 s. Median habitat time rose from
5.347 to 5.664 s and migration from 0.460 to 0.564 s. The four epipelagic worlds together
took 5.081 → 4.956 s. The consistent result across both comparisons is the lower peak
managed heap. The timing spread is too large to claim a reliable end-to-end speedup.
See `flow-1/tree-comparison.csv` for the interleaved observations.

A final ordinary build after the graph and species preview changes (`flow-verified`,
`70493f16f071`) matched all 88 Stage 4 observations including the food links. This separate
verification took 6.734 s and peaked at 92.16 MiB. Keep it outside the three-run medians.

## Sunlit establishment

| At 500 Myr, 48 open-water starts | U3 | Smaller founders | Allow partial support |
| --- | ---: | ---: | ---: |
| Iron phototrophy established | 39 | 39 | 47 |
| Wild density above 0.01 cells/µL | 36 | 36 | 43 |
| Median wild cells/µL | 0.160 | 0.160 | 0.237 |
| Advanced iron phototrophy | 22 | 23 | 26 |
| Advanced oxygenic photosynthesis | 13 | 13 | 15 |

**Ineffective change.** Rescoring 62 proposed transitions at five founder fractions barely moved
coverage. The median was 65.6%, with 97.3% of trial energy from organics. Food awards scaled down
with population.

**Diagnostic only.** A specific second-stage pump intermediate could decline when it had at least
50% opening support. No additional energy or protection was supplied. Actual admissions had 69–99.9%
support. Eight of nine failures recovered. Seed 51020 had no opening. Seed 51015 lost a later oxygenic
lineage and fell from 7.762 to 0.0033 cells/µL. Only ten final censuses changed. The paired median
difference was zero. The trial establishes sensitivity to immediate growth, leaving the threshold open.

## Why the tide pools bloomed

**Correction.** In seed 2404, lineage 25 had oxygenic machinery at the award and lost it before the
census. An ATP-only pump appeared to receive a carbon award when the wrong phenotype was joined.
All 1,049 traced positive sunlight awards, including 518 founders, involved glucose-producing light
pathways. In six selected extreme tide pools (104, 105, 107, 2404, 2406, 2412), withholding oxygenic
fixation only during 450–500 Myr reduced median wild density from 12,549 to 28.88 cells/µL.
Withholding all light fixation gave 28.76. This identifies a sustaining pathway. The magnitude of
the carrying capacity still needs a resource audit.

## Yield and performance

- With clostridial ATP capacity fixed at 4 amol/s, moving from 2 to 3 ATP per glucose shifted
  median carrier share across eight dark vent starts from 0% to 79.81%. Median wild densities were
  864.8 and 841 cells/µL. About 98% of vent carrier density also had carbon fixation.
- Mutation pruning took about 47.5% longer in U3 than U2. A glucose-yield cache hit 66% of requests
  yet total runtime changed by +0.13%. Predator avoidance took 46.9% of candidate scoring in the
  profiled vent case. Profile additional worlds before generalising.
- In each of the smaller-founder and decline panels, 432/480 intervals used all eight extra settling
  passes. Renewal solves succeeded. Numerical settling and ecological equilibrium remain separate questions.

## Evolution of sessility

**Measured after `f5f8f743d` with the [pilus calibration](pilus_activity.md).**
Run [the lab](../../evolution_lab.md) on seeds 101–112 in each scenario, 10 × 50 Myr,
three workers, combined treatment, clade dynamics, 1× hydrogen and phototrophy on.
Keep Heat for Default. Use `-NoHeat` for NoThermosynthesis, SunlitOrigin and
PondOrigin. Build `9729fb8d459c` produced 528 censuses including generation zero.
Local histories and tables are in `reports/lab/sessility/`.

The founder starts at activity 100. Count a positive-density wild clade as sessile
when its inherited `Species[].Activity` is below 40. For each turn, count each
previously active wild ID once, including those subsequently lost. Count a switch
when that ID persists below 40 at the next census. All 216 switches matched an
in-place mutation. Count new IDs separately. First turn is the median among
worlds with an occurrence. Final shares pool clade counts or sum current world
mean wild densities before dividing. Migration can take clades beyond their
starting biome.

| Origin | Worlds with sessility | First turn | Switches / active clade-turns | Rate | Sessile clades at turn 10 | Sessile density share | Median world share |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Default vents | 12/12 | 5 | 42/310 | 13.55% | 131/217 | 78.7% | 63.0% |
| Vents without Heat | 12/12 | 4.5 | 44/332 | 13.25% | 180/261 | 82.9% | 77.3% |
| Sunlit without Heat | 11/12 | 6 | 76/455 | 16.70% | 262/397 | 83.2% | 86.9% |
| Pond without Heat | 12/12 | 4 | 54/427 | 12.65% | 299/412 | 75.1% | 76.3% |

Sunlit seed 111 lost all wild clades before any became sessile. It contributes
no final density ratio. Across all scenarios, 50 of 707 daughters of previously
active parents, including the player, first appeared sessile. All 612 daughters
of already sessile parents inherited sessility. Comparing to the previous census
avoids relying on a surviving parent. Four parents switched in the same turn that
a daughter appeared sessile, so the daughter counts do not identify independent
origins. Of 1,468 sessile clade-turns, 1,462 remained sessile and six disappeared.

In Default, the first occurrence ranged from turn 2 to turn 10. By turn 10,
120 of 131 sessile clades had activity zero and 113 retained adhesive pili.
Across occupied patches, 86.7% of sessile density had both adhesive pili and a
ground-bearing biome. This measures eligibility. [Live attachment](pilus_activity.md)
still depends on individual circumstances.

The [mutation menu](../../../simulation_parameters/common/evolutionary_strategies.json)
can reduce activity in routine search and ATP repair. A single reduction of up to
150 can cross the threshold at no mutation point cost. Lower activity reduces
[budgeted movement](../../../src/auto-evo/simulation/CladeBudget.cs). There is
no corresponding increase in the current clade menu. No reversal was observed.
These rates describe realised outcomes under asymmetric mutation rules. They do
not isolate the effect of pili or establish an evolutionary equilibrium.

All four batches completed without reported accounting errors. Simulation wall
times in table order were 22.0, 22.3, 25.5 and 25.2 s. The largest reported
Auto-Evo heap was 101.3 MiB.

## Discovery conditions

Compared the [eight revised rules](../systems/metabolism.md#patch-requirements) together.
Local histories under `reports/lab/` compare `ex-novo-audit-c89547cca` (clean `c89547ccae`,
build `324b8433a361`) with `discovery-conditions-c89547cca` (working tree on the same
revision, build `89b1df3ff3bf`). Each origin used seeds 101–106, clade dynamics, combined
treatment, 1× hydrogen, phototrophy on, two workers and 10 × 50 Myr. Only Default enabled
heat. All 18 pairs matched on generation-zero species, patches, reservoirs, physical units
and discovery state, and on the subsequent run seeds.

Count worlds with a wild acquisition through turn 10, including reassigned offers. An
unclaimed player offer alone does not count. Retention requires a living carrier at turn 10
and includes inheritance and transfer. The denominator is 18 except for thermosynthase (6).
The comparison directory contains `matched.csv`, `nitrogenase.csv` and `worlds.csv`.

| System | Acquired before → after | Retained before → after |
| --- | ---: | ---: |
| Nitrogenase | 17 → 18 | 15 → 17 |
| Rusticyanin | 18 → 7 | 16 → 7 |
| Chemosynthesizing proteins | 18 → 18 | 17 → 18 |
| Sulfur phototrophy | 15 → 11 | 15 → 11 |
| Photoferrotrophy | 16 → 17 | 15 → 17 |
| Thermosynthase | 6 → 6 | 5 → 6 |
| Toxisome | 18 → 18 | 9 → 11 |
| Flagellum | 18 → 18 | 16 → 17 |
| Hydrogenase | 17 → 18 | 17 → 18 |
| Rhodopsin | 16 → 16 | 15 → 16 |
| Thylakoids | 14 → 15 | 14 → 15 |
| Metabolosomes | 0 → 0 | 0 → 0 |

**Award checks.** In the recipient's occupied habitats, require a positive settled
population, molecular nitrogen and `Capacity == NitrogenLimit` in the same clade flux row.
This held for 4 of 17 previous nitrogenase acquisitions and all 18 reruns. Median acquisition
moved from turn 4 to 8.5. Seven arrived on the last turn, leaving little time to test persistence.
There were no nitrogenase player offers in the reruns. The editor and player draw are covered
by tests with a controlled census.

Every previous rusticyanin recipient lived entirely in anoxic patches at acquisition.
Eight reruns reached 0.01% oxygen in occupied water, four each in PondOrigin and SunlitOrigin.
Seven acquired rusticyanin. For sulfur phototrophy, 11 of 15 previous recipients had less
than 0.01 µM sulfide in every occupied sunlit habitat. All 11 new acquisitions met the
threshold. The 1 µM iron floor excluded none of the 16 previous photoferrotrophy winners.

**Population.** Turn-10 medians across six worlds per origin. Density is the mean wild
cells/µL across all patches, including empty patches. Paired changes take the median of
the six within-seed differences.

| Origin | Wild clades before → after | Wild density before → after | Paired change in density | Player density before → after |
| --- | ---: | ---: | ---: | ---: |
| Default | 22 → 23 | 18.70 → 17.93 | +0.86 | 0.0734 → 0.0887 |
| PondOrigin | 26 → 31.5 | 16.55 → 16.89 | +5.35 | 0.0084 → 0.0060 |
| SunlitOrigin | 24 → 29.5 | 10.88 → 46.75 | +28.73 | 0 → 0 |

Wild density declined in five pairs, most in PondOrigin 102 (11.77 → 8.25).
SunlitOrigin 105 went from extinction to 40 wild clades at 14.32 cells/µL. The player
was absent in all six sunlit worlds at turn 10 on both builds. Changing eligibility also
changes later draws and competition. These paired outcomes cannot isolate the population
effect of any one condition.

All batches finished with zero errors in the eight accounting checks and zero biomass
or group discrepancies. Mean Auto-Evo seconds per generation in table order went from
0.071, 0.092 and 0.092 to 0.080, 0.127 and 0.138. Peak managed heap across batches went
from 94.8 to 97.0 MiB. The runs had different numbers of resident clades and trials.

## Placement

The earlier play-area study ran 22,148 Godot placement trials. At 500 cells/µL a solitary species
averaged 4.99 neighbours per full field. Chains of five averaged 4.77 members but occurred in only
61.33% of fields. A density of one gave a neighbour in 1% of fields. Empty controls stayed empty.
Integration 1 repeated the automated sampling tests and [representative evolutionary histories](../verification.md).
