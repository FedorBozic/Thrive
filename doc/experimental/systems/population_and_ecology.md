# Population and ecology

**Implemented.** Use the [density and sampling rules](../integration_contracts.md) everywhere.
A confirmed patch census describes the simulated community. Temporary gameplay changes can change the
value available to the HUD or spawner before the next census. Do not round a small living population
to zero on its way to another system. Empty patches count towards an equal-sample world mean.

**Implemented on `codex/granular-uptake` from `8dc0f1321`.** Division, budding, gamete production,
fusion and AI deaths affect the organisms in play. They no longer queue patch population changes.
The controlled player retains the death and local extinction penalties. Reaching the editor gives
no density bonus. If the player would go globally extinct, the editor retains at most one cell/µL
or a quarter of the last local density, whichever is smaller, subject to the numerical floor.
See the [live census checks](../experiments/established_findings.md#live-census-checks).

## Microbial clades

The first presentation pass after Integration 1 treats each `MicrobeSpecies` as a clade of
related microbes. One cell design represents the group. **Clade Primum** has the editable
name **Primum** and retains **Primum thrivium** as its internal representative. Its cells/µL
already cover the whole clade. A count of clades in a vent says nothing about the number of
species within each one. There is no extra abundance multiplier.

Use `Species.GetDisplayName` for player-facing clade labels. Keep the representative name
for identity, fossil lookup, and lab records, including links in predation source descriptions.
The editor and fossils accept a single word. Explicit names use the founder epithet internally.
For other representatives, combine the genus prefix and epithet stem with a stable ending,
usually in -a. This distinguishes relatives sharing a genus without advancing any simulation
random stream. Later stages retain species names. Shared screens can refer to both as lineages.

The four [master comparison worlds](../verification.md#merging-integration-1-into-master)
matched all 44 biological snapshots after the naming change. An offline check of their
157 distinct binomials found 157 distinct clade names, including the founder. Of the other
156 names, 142 ended in -a. Other worlds can have duplicate names, so use IDs for selection.

### Visible variation within a clade

Each AI microbe born in the play area, including a daughter cell, has an independent
82/256 chance (about 32%) of looking different from the reference cell. This threshold
illustrates the fraction outside one standard deviation of a normal distribution. It is a
visual tuning choice. Actual variability depends on the organism and growth conditions.
[Bacterial size measurements](https://jun.ucsd.edu/files/publications/Sizecontrol_CurrBiol.pdf#page=14)
motivate allowing rods more variation in length than in width.

[CellProperties](../../../src/microbe_stage/components/CellProperties.cs) scales variants
10–35% larger or smaller, then increases their length-to-width ratio by up to 30%.
Stretching one axis and compressing the other by reciprocal factors keeps the projected
area fixed during the shape change. The combined effects can make a cell look up to 54%
longer than the clade reference. Bacterial colonies stay within 3% to keep joints aligned.
Half of the variants shift the [system-derived hue](cellular_biology.md#cell-appearance) by 3–12 degrees
while keeping saturation and brightness.
The controlled cell, editor previews and multicellular cell types keep their reference form.

The world seed and a separate birth counter determine the sample. Saves retain the counter
and each cell's appearance. Cells from older saves keep the reference form. Individual
variation affects [physical contact](cellular_biology.md#individual-contact-shapes) in the
play area. Inheritance, uptake, metabolism, population accounting and Auto-Evo continue
to use the clade design.

## Microbiome conditions

**M1–M2.** [Biome definitions](../../../simulation_parameters/microbe_stage/biomes.json)
describe disjoint samples for evolution. Use the current patch temperature in °C and pH
unless the template sets `EvolutionBackgroundTemperature` or `EvolutionBackgroundPh`.
Each physical microbiome may override either with `Temperature` and `Ph`. Missing dissolved
inputs inherit surrounding water, which excludes the excess assigned to other sources.
See [accounting](../integration_contracts.md#evolutionary-habitat-budgets) and the
[vent calibration](../scientific_assumptions.md#vent-water).

| Vent sample | Area | °C | pH | Focused inputs |
| --- | ---: | ---: | ---: | --- |
| Surrounding water | 94.9572176% | 4 | 7.8 | None |
| Black smoker margin | 1% | 98 | 5.5 | Iron, sulfide, hydrogen and ammonia |
| Alkaline vent | 1% | 65 | 9.5 | Hydrogen and ammonia |
| Diffuse vent | 3.0427824% | 30 | 7 | Iron, sulfide, hydrogen, ammonia and phosphate |

**M3.** [Clade competition](auto_evo.md#patch-resources) uses each sample's exposure and
dissolved concentrations. Thermal work still requires a temperature contrast. The stage
retains the original temperature, pH and plume coverage. The patch census is the area-weighted
sum of local densities after catches. Ineligible samples contribute zero. The next opening
uses the [saved local distribution](../integration_contracts.md#evolutionary-habitat-budgets).

**M4.** Use this distribution for [mutation search](auto_evo.md#mutation-search) and
[niche vacancies](auto_evo.md#ecological-niches). For [migration and discovery](auto_evo.md#migration-and-discovery)
keep each hypothetical cohort isolated. Only an accepted move changes patch density.

## Resource flow

**Carbon.** [Contact predation](auto_evo.md#predation-and-selection) can remove cells
without feeding the attacker. For K total deaths from predation, I injector kills
and U unused injected body equivalents, ingested mass is
`(0.70 × (K − I) + I − U) × unit mass`. The injector term already accounts for
release, uptake, metabolic use and nutrient limits. Metabolic use includes the
estimated draw on [glycogen between kills](auto_evo.md#feeding-at-a-corpse-cloud).
That glucose leaves the victim's budget once. The fixed-price controls
retain their original `0.70 × (K − U) × unit mass` convention. The remainder
of K times unit mass enters debris alongside replacement and shortfall deaths.
The same 35% soluble fraction applies to this debris. Apply the area weight once.
The realised energy award already accounts for feeding. Never credit that energy
again when releasing dissolved or particulate material.

For N and P, take the victim's whole growth quota before fixation and turnover.
Apply 70% ingestion to actual ordinary kills. For lethal injections use the
[compound-specific collection estimate](auto_evo.md#feeding-at-a-corpse-cloud)
for each nutrient, up to 90% of the body even when little carbon is usable.
Charge each hunter at most its remaining daily requirement.
For each element, killed tissue equals uncollected debris plus ingested surplus plus
the amount used. Debris and surplus remain outside this turn's usable nutrient supply.
There is no extra mineral pulse. The stationary water model recycles only residual
water withdrawals. The [lab comparison](../../evolution_lab.md#matched-prey-recovery)
reports the unused material separately from the existing organic carbon reservoirs.
The [live rupture measurements](../experiments/established_findings.md#injector-feeding-at-rupture)
count immediate deposits in the hunter's bag. [Subsequent scavenging](../experiments/established_findings.md#scavenging-after-an-injector-kill)
adds cloud and digestion deposits. The fraction of a victim recovered and the
fraction of a hunter's division cost paid have different denominators. In the
triple-volume capture trial these were about 59% and 19% for each nutrient.
Waiting at the uncontested spill instead recovered nearly all released nutrients,
paying 32% of the larger hunter's division costs for each.
The clade estimate allows one day of collection per hunter across all such kills.

For [clade flux](auto_evo.md#clade-flux), one representative day is provisionally 60 gameplay seconds.
Replace 10% of cell mass per day. Molecular N and P costs use the actual reproduction recipe converted
through `CompoundCalibration`. Credit only the cell's own feasible fixed nitrogen before prey. Daily ATP demand
includes upkeep and replacement synthesis. For glucose-producing routes, convert ATP through the
rate-weighted glucose catabolism yield, add replacement carbon divided by six and allow 10% exudation.
Use the reaction's donor-to-product ratio. A direct iron-to-ATP reaction pays its own ATP yield.
Light, heat and radiation retain their existing game energy budgets.

The daily water balance uses pmol/µL/day, equal numerically to µM/day. Hydrogen, dissolved iron and
sulfide share connected supply, exchange and losses at 18% daily exposure, bounded by mobile stock.
Phosphate retains 90% local return with existing sediment delivery and burial. Only the part a
clade can use given its energy and ammonia shares goes into the transport balance. Ammonia uses the same
connected inputs, exchange and losses as the initial equilibrium. An occupied patch can turn over
one dissolved inventory each day, with 90% local recycling. This provisional full-demand calculation
can underestimate downstream ammonia when another resource limits growth upstream. These nutrient
limits are support estimates. They do not debit the live water a second time. Direct donor withdrawals
advance through the live chemistry once. Solid deposits and transient glucose retain existing game units.

- [Marine chemistry](../../../src/general/world_effects/MarineChemistry.cs) supplies local abiotic
  conditions. Distinguish concentration, solid deposits, fresh supply, retained material and loss.
  [Biome inputs and sinks](../../auto_evo.md#dissolved-iron-and-sulfide) establish the initial
  equilibrium on the whole map. Each world step then advances one representative day after uptake
  and events. A large standing stock alone cannot justify perpetual production.
- [Habitat water](../../../src/auto-evo/simulation/HabitatWater.cs) couples food support to
  renewal, donor use, structural phosphorus, prey turnover and recycling. A diagnostic estimate of
  nutrient demand does not imply an additional birth constraint. Check which equation uses a field.
- Hydrogen metabolism gives the starter a route to renewed energy. Vent fluids and spring-fed
  tide pools have different supplies. Free glucose is transient under normal decay. Dissolved
  organic matter (DOM) and particles (POM) support heterotrophy after the initial stock fades.
  Reuse exudation, deaths, hydrolysis, scavenging and other existing transfers. Count each source once.
- Solar energy and fixed carbon are distinct. Use the phenotype at the award when determining
  which organisms used light. Oxygenic fixation can sustain very dense tide pools.

**Open.** Measure late density trends, renewal residuals, convergence and the response to limiting
nutrients before claiming equilibrium. Keep carbon, energy, N and P units explicit. Compare all starts
against matched controls and address the abundance of dilute patches in [gameplay](play_area.md)
without inventing a planetary water volume. See [recorded evidence](../experiments/established_findings.md).
