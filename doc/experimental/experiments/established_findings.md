# Results worth retaining

These observations apply to the measured conditions. U3.1 used 480 historical runs (240 U2/U3 pairs)
and 239 additional headless Godot runs. The new runs covered 500 Myr without Heat, combined treatment,
migration and settling, 1× hydrogen. The comparison included seeds 101–112 and 2401–2412 with
51001–51024 added for open water. There were 2,629 new snapshots and 76,453 checked energy sources.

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
