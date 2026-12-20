# Development history

This index identifies the experimental decisions worth preserving across conversations. Use the revisions
with `git show` for implementation details. Historical estimates in individual chats can predate the
[current model](integration_contracts.md) and [corrected findings](experiments/established_findings.md).

| Milestone | Relevant revisions | Result carried forward |
| --- | --- | --- |
| Cells and water | `fdd8617cc`, `7a3d782df`, `fc7636423` | Optical membranes, living interiors, remodelled organelles, nucleoids, pigments, iron precipitation, rupture and scavenging |
| Wild bacterial groups | `573460451`, `d794d0665`, `e7678c6ee`, `5aead180c` | Physical colonies, inheritable adhesion, division, fragmentation and regeneration |
| Prokaryotes 1–6B | `7aeee76a0`, `9737823c4`, `448507d3f`, `8fd8e4bca`, `e490d3573` | Size independent of placed systems, geometry, allocation, continuous expression, protein traits, precursors and pathways |
| Evolution lab and E2–E7 | `4ec701926`, `1b64c4bc1`, `47ccf37bc`, `f67ff70ee`, `4f0480501`, `99f36f557` | Headless histories, resource accounting, density and biomass, competition, predation |
| E8A–D | `f0fd9ca64`, `fc479b014`, `2ad121bcb` | Organic matter production, reservoirs and use by decomposers |
| Environmental graphics | `0a28bda9b` through `2d9350d27` | Underwater optics, relief, vent collisions, ice, materials, biological scenery, streamers and hanging growth |
| Live chemistry | `8e1a516c6`, `f30ea4acb`, `caf0d1814`, `a48ef03cc` | Clouds, perception, debris and bacterial DOM uptake |
| E9 and density | `e39d8645a`, `ebfe52355`, `7a138966c`, `92842597a`, `7912ff83b`, `735cedae5`, `d92c3ff91` | Biome-specific sources, sugar withdrawal, light pathways, nutrients, sustainable support and fractional densities |
| M1–5 and G1 | `a1168aa3e`, `b3c15fedf`, `c53dceda9`, `1b6f42fd5` | Data-driven reaction modifiers, inspection, systematic review and cytoplasmic bacterial glycolysis |
| P and H | `c5e207b09`, `0886ed94d`, `352a6914d` | Founding, migration, settling and hydrogen-fed early ecosystems |
| U1–3 | `406d39323` | Physical equivalents, bacterial storage profiles, molecular ratios and turnover |
| Play area | `5fa471312`, `056f423d4`, `0124e7269` | Stable water sampling, density-based encounters, gradients and vent-only geological sulfide seeps |
| Interface | `131c3157e` through `87e5acc1d` on `codex/ui-rework` | HUD, hover reports, flows, process inspection, systems editor, capacity rings and distributions |

## Integration 1

1. **I1A.** The U-series checkpoint was already committed. All 100 files matched the prior preservation
   manifest. Local recovery tags `codex/i1-base`, `codex/i1-play-area` and `codex/i1-ui` retain
   `406d39323`, `0124e7269` and `87e5acc1d`. The graphics branch was already an ancestor.
2. **I1B.** `4ab33375d` merged gameplay, retaining fractional densities, group sampling, resource
   constraints, vent-only seeps and the multicellular probability calculation.
3. **I1C.** `94828ac88` merged the interface, retaining the calibrated bag, measured flow account,
   size-dependent demand, hydrogen conditions, shared process rates and protected cytoplasm.
4. **I1D.** Cross-system checks covered chemistry, HUD readings, physical storage, population and
   habitat sampling. The [sulfide discrepancy](scientific_assumptions.md) remains open.
5. **I1E.** [Tests, live captures and U3 comparisons](verification.md) established the
   `codex/integration-1` checkpoint on `codex/main`. The original source branches remain available.

U3.1 was diagnostic. Its experimental admission rule, yield variations and profiling probes have no
production role in Integration 1.
