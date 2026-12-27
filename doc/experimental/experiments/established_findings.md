# Results worth retaining

These observations apply to the measured conditions. U3.1 used 480 historical runs (240 U2/U3 pairs)
and 239 additional headless Godot runs. The new runs covered 500 Myr without Heat, combined treatment,
migration and settling, 1× hydrogen. The comparison included seeds 101–112 and 2401–2412 with
51001–51024 added for open water. There were 2,629 new snapshots and 76,453 checked energy sources.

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
