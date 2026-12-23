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

## Placement

The earlier play-area study ran 22,148 Godot placement trials. At 500 cells/µL a solitary species
averaged 4.99 neighbours per full field. Chains of five averaged 4.77 members but occurred in only
61.33% of fields. A density of one gave a neighbour in 1% of fields. Empty controls stayed empty.
Integration 1 repeated the automated sampling tests and [representative evolutionary histories](../verification.md).
