# Auto-Evo

The laboratory runs the game's Auto-Evo. The [algorithm reference](../../auto_evo.md) covers food
sources, competition and population updates. See [the lab guide](../../evolution_lab.md) for controls,
history fields and restarts. The working question is whether plausible competitors can arise, find
resources and persist under a common set of rules.

## Clade flux

**Implemented on codex/clade-flux.** The [registry](../../../simulation_parameters/common/auto-evo_parameters.json)
enables this path for microbe worlds. The normal game, editor predictions and headless worlds
use the same [population step](../../../src/auto-evo/simulation/CladePopulation.cs).
Set `CladeFlux.Enabled` to false before startup for a miche comparison. No save setting changes.
The remaining sections describe the earlier experiments and comparison path.

1. Generate a [seeded shortlist](#mutation-search) using the opening community.
   Evaluate each [design](../../../src/auto-evo/simulation/CladeBudget.cs)
   at the local average process speeds. Subtract stationary consumption and activity-weighted movement.
   Imported organic food and prey can supply the existing catabolic machinery. Cells need a positive
   ATP surplus and at least 0.5 environmental tolerance by default.
2. Estimate division time as the mean of three waits. ATP demand is four game ATP units per unit of
   combined ammonia and phosphate growth cost. Perfect passive capture sets the nutrient waits to
   zero where dissolved stock exists. In the absence of ambient ammonia use the feasible fixation
   rate. No access to a required compound gives zero fitness. Fitness is the reciprocal of the mean.
   The [daily budget](population_and_ecology.md) still limits the number of supported cells.
3. For a small change, weight each change in reproductive rate by habitat area times the parent's
   local opening density. Sum across the parent's range. Reject loss of viability or a previously
   used primary route in any occupied sample. Apply the best improvement under the same ID.
   The player retains control of their design. A candidate may split at two divergence points.
   Changing form, membrane, system types,
   organic transport capability or hydrolase capability scores one per change. Gaining a qualifying
   ecological niche adds one point to a structural change. Colony onset or loss and bacterial status
   changes score two.
   Continuous size, expression or yield adjustments alone score zero. The
   [protein search](../../auto_evo.md#protein-mutations) tests individual editor levels and
   traces ATP supply through intermediates such as glucose when repairing a deficit.
4. Evaluate [ecological niches](#ecological-niches) for residents and potential founders within each
   habitat. Rank by local fitness times the largest local vacancy score. Allow one founder per patch
   per turn, with a 5% chance to consider already filled niches.
   The parent donates up to one cell/µL or a quarter of its
   opening density. Existing lineages can exceed the target.
5. Re-evaluate every accepted design in each physical habitat and any remaining background.
   [Allocate](../../../src/auto-evo/simulation/CladeCommunity.cs) each usable input by local reproductive rate,
   independently of opening density. A mixed clade splits its share of a shared input among its routes
   by their local process rates. Each route takes the smaller of its energy and donor limits.
   Sum independent contributions, then cap the total once by the clade's own ammonia and phosphate
   shares. Existing finite stocks, DOM, POM and prey retain their uptake and handling limits.
   Prey exposure is bounded by the opening cohort and its support before hunting. Charge only the
   realised fraction of each award. No new scavenger or weathering feedback is included.
6. [Combine](../../../src/auto-evo/simulation/CladeCensus.cs) the densities after catches by
   area before player difficulty and migration. Recheck the selected founder against its original
   habitat and role. Repeat allocation if a rejected founder returns its opening cells to the parent.
   Retain fractional populations above 1e-12 cells/µL. Dispersal still screens arrivals against
   the destination's opening community. A migrant competes for its share on the next turn.

### Editor forecast

On `codex/clade-flux`, predictions retain the edited lineage's final energy, ammonia and
phosphate limits in cells/µL. Energy includes all primary routes and food before nutrient caps.
The [chart](../../../src/microbe_stage/editor/CladePredictionChart.cs) shows the same funded
source shares as the food chain. Division time is the reciprocal of the mean fitness weighted
by supported cells. Each bar shows the area-weighted limit. Highlight every resource that
binds in a productive habitat. Combining limits can overestimate actual support when
different resources bind in different habitats.
A failed viability check replaces the bars with its cause. The headline uses the final patch
density after catches and player adjustments. The world mean uses the mapped patch count
including empty patches, independently of whether a run built miche trees.

The forecast uses average patch light for the edited phenotype. The editor's current,
day and night ATP readings can differ from that budget. A working rhodopsin pump
contributes ATP to maintenance and division. Only a light-driven process that fixes
carbon can earn a primary sunlight share. With surplus pump ATP, no primary route
and no usable food award, the forecast reports **No carbon for growth**. A cell
that cannot cover maintenance still gets the ATP warning. If it wins energy but
gets no nutrient supply, the forecast identifies the missing nutrient.

## Patch resources

**Microbiomes M3.** The [habitat partition](../integration_contracts.md#evolutionary-habitat-budgets)
precedes the final water solve. Check every resident independently in detached local conditions
even when it fails in the background. Apply the existing environmental tolerance threshold and
ATP and nutrient checks. There is no heritable pH tolerance yet. A viable local user participates
in the connected patch supply. During phosphate refinement, sum fixed local demand by area and
weight each proportional share by area times local enrichment. Publish the final allocations in
`ResourceUse.Habitats`.

**Microbiomes M4.** Use the same partition and opening densities for mutation search, in-place
adaptation, vacancy selection, splits, migration and discovery trials. The provisional water
budget includes first-user access. Rebuild affected communities and refresh provisional water
after in-place replacements. A detached habitat is never a map destination or a permanent
lineage ID. The patch owns the search limits, accepted population and withdrawals.

[PatchResources](../../../src/auto-evo/simulation/PatchResources.cs) enumerates accessible
source types directly from the opening patch and the current run's treatment switches. Resident
budgets, proposed designs, editor replacements and the isolated patch survey use this list.
The survey evaluates the other patches for water exchange even when reporting only one patch.
Normal clade turns and editor predictions skip miche generation entirely. The comparison
path and later stages retain their miche logic.

- Keep glucose, dissolved and particulate organics, iron and sulfur minerals, dissolved donors,
  radiation, light and thermal energy distinct. Respiratory iron needs oxygen. The molecular
  iron pool remains available for photoferrotrophy without oxygen. The water solver supplies
  ammonia, phosphate and donor fluxes for the active community on each pass.
- Reuse the existing source definitions, uptake and handling equations. The food checks require
  finite positive scores for survival and the relevant conversion steps. Reproductive fitness
  sets the weight. Cache design-specific foraging and hunting eligibility within a patch budget.
  Recalculate attacks against the actual split and keep exposure separate from opening density.
- Include endosymbiosis during an active host relationship. Add prey last, only when the patch
  has multiple supported species. Resolve replacement designs for predators and prey, then
  freeze exposure after other food awards so catches cannot fund further catches.
- [Pili](cellular_biology.md#inherited-bacterial-pili) never contribute an attack.
  [Encrustation](#pilus-use) reduces the damaging toxin component of an encounter.
  Predation needs a way to engulf and digest the prey or damage it with toxins.
  A [peptidoglycan wall](cellular_biology.md#peptidoglycan-wall) rules out whole prey and
  whole chunks at any thickness. Toxin attacks and uptake of leaked compounds still work.
  In a mixed body plan only unwalled cells contribute to engulfment.
- Preserve source numbering for lab comparisons. Tree-free runs report a null `HoldsNiche`
  and an empty patch `Niches` array. Use `CladeFlux.Niches` for ecological roles.

## Pilus use

**After `f5f8f743d`.** The [surface estimate](../../../src/auto-evo/simulation/SurfaceActivity.cs)
uses the owning patch type, including for local habitat views. Open water, unplaced
biome templates and adhesive strength zero give no benefit. The clade and miche paths
use the same adjusted energy balance and encounter calculations for microbe species.

- The [live AI study](../experiments/pilus_activity.md) separates the fraction of
  living time attached from the share of propulsion provided by crawling.
  Only completed attachments reduce osmoregulation and incoming toxin damage.
  Engulfment and toxin debuffs still work.
- Below the sessile activity threshold, allow 92% attachment on continuous beds
  and 70% in vents, with no routine locomotion. Foraging cells with adhesive but
  immobile pili, flagella or undulating propulsion get neither benefit. In the study,
  active swimmers left before completing setup.
- For foragers propelled by pili at locomotive strength 2, allow 90% attachment
  and 98% of movement by crawling on continuous beds. In vents use 60% and 65%.
  Each level above 2 reduces both fractions by one percentage point on continuous
  beds or three in vents. Level 1 increases them by the same amounts. Faster
  crawlers more often run into obstructions and release.
- Replace the corresponding share of propulsion costs with crawling cost. Blend
  swimming and crawling speeds for resource collection, minimum speed and pursuit.
  Only swimming gets a sprint bonus. Six speed-score units per world unit per second
  approximate the [live comparison](cellular_biology.md#pilus-encrustation).
- The universal `AdjustPili` operation proposes one affordable slider step. Open water
  allows reductions only. A grounded lineage lacking pili can buy a system with
  its first adhesive level in one proposal. These changes compete for the normal
  mutation budget and retain the parent's other settings.

In the seed 101 [vent budget test](../../../test/auto_evo.tests/CladeFluxTests.cs)
the starting design with a [thin wall](cellular_biology.md#peptidoglycan-wall) needs
about 0.000947 pmol of hydrogen per cell per day. Before adding the wall the estimate
was 0.000945, compared with 0.000949 for the earlier surface model and 0.001031
without surface use.

The measurements cover founder variants in mixed cohorts. ATP reserves, local
vent relief, predators and evolved designs can all change the result. The patch
model ignores the loss of swimming time during unsuccessful setup.

## Food chain

[RunResults](../../../src/auto-evo/RunResults.cs) records each positive, finite energy
award in the patch energy report when energy tracking is enabled. Use the realised amount
after the nutrient caps and before predation losses, player adjustments or dispersal.
Record the supplying lineage for prey and host relationships. In-place changes keep the
resident identity and new clades keep their own reference through ID assignment and saves.

The [display](../../../src/microbe_stage/editor/FoodChainDisplay.cs) groups awards by consumer
and source. Pool chunks of the same compound separately from the dissolved form. Group all
light routes under sunlight. The lab retains individual donor costs and pathway shares.
For each consumer divide a source's energy by the sum over its local diet. Include all
opening and closing residents, even when no source supported them. Arriving migrants can
therefore appear without local food until the next turn. See the
[eight-world comparison](../experiments/established_findings.md#food-chain-comparison).

## Migration and discovery

[CladeTrials](../../../src/auto-evo/simulation/CladeTrials.cs) tests one candidate at a
time against a private census. Use the local process, tolerance, fitness and food rules
above. Limit support by both nutrient shares. Include all patches in water exchange and
calculate provisional first-user flux on demand, even in an empty destination. This
estimates local support before the final coupled water solve. Each trial restores the
opening densities and leaves awards and stocks untouched. Neither trial requires a
niche vacancy or a divergence score.

- Wild [migration](../../../src/auto-evo/steps/MigrateSpecies.cs) steps share a serial
  workspace for the pre-mutation census. Screen the delivered fraction of a 10% offer.
  The arrival is initially uniform. Test it independently against each destination sample,
  including the partition of an empty patch. Admit the smaller of the delivered offer and
  the area-weighted sum of supported densities when it exceeds 1e-12 cells/µL. Unsuitable
  samples contribute zero. A large source can establish a smaller population in scarce water.
  A migrant may hunt a sole resident. Other hypothetical arrivals supply no prey and
  reserve no resources. Divide the admitted density by the delivery factor to calculate
  the departure. Charge at most 10% of the surviving donor when applying an accepted move.
- [Discovery](../../auto_evo.md#world-discoveries) uses the settled census after migration.
  For each contested draw, rebuild the trial context so earlier awards are visible.
  Check requirements separately in occupied samples. Take the smaller of one cell/µL and a
  quarter of local density from the parent in each eligible sample. Compare the same cohort
  with and without the system. Average relative support weights by eligible area within each
  patch and then equally across eligible patches. A sole eligible clade wins
  without trials. Discovery clocks, player offers and reservations are unchanged.

See the [eight-world comparison](../experiments/established_findings.md#migration-and-discovery-comparison).

**Discovery conditions after `c89547cca`.** [All independent origins](metabolism.md#patch-requirements)
use the same local sample for players and wild clades. Toxisomes require coexistence in
that sample. Use the usual uniform distribution for new arrivals without a local census.
Nitrogenase requires N₂ and a binding ammonia share for this clade in the last accepted
allocation. Use the forecast's local comparison, including ties with phosphate or energy.
Require positive density after catches. A new arrival without an allocation must wait
for the next census. Predictions, discovery trials and earlier awards in the same turn
cannot change this evidence. The miche comparison has no clade budget and cannot establish
ammonia limitation. A previously acquired system remains transferable. See the
[18-world comparison](../experiments/established_findings.md#discovery-conditions).

## Mutation search

[CladeMutationSearch](../../../src/auto-evo/simulation/CladeMutationSearch.cs) uses the initial
local allocation to identify members and opportunities. Only normal Auto-Evo runs request
mutations. Editor predictions and population surveys use their explicit designs. The legacy
miche search remains available for comparison and later stages.

- [Global settings](../../../simulation_parameters/common/evolutionary_strategies.json) limit
  attempts to 16 per clade and 64 per patch. A seeded shuffle distributes the budget across
  residents. Rotate each resident's attempts among its occupied samples in seeded order.
  Each sample uses its own opportunities, diets, gene donors, prey and ATP repair checks.
  Initial category weights are 30 each for universal improvements, specialisation
  and expansion, and 10 for exploration. Draw without replacement within a category. Empty
  categories drop out and unavailable mutations still cost an attempt.
- [Niche strategies](../../../simulation_parameters/common/ecological_niches.json) are local
  alternatives for members and potential entrants. An entrant needs an available source for
  each energy criterion. Membership is measured later. Within the expansion category multiply
  niche priority by `1 + VacancyBoost × vacant fraction`. Normalise plan weights within each
  role so adding alternatives leaves its initial share unchanged.
- An individual [operation](../../../src/auto-evo/mutation_strategy/CladeMutations.cs) can target
  a system by internal name. A `Sequence` executes its ordered `Steps` on successive descendants,
  charging each against the remaining MP. A failed required step discards the proposal.
  Optional steps can be skipped. System acquisition respects discovery, local gene donors,
  environmental prerequisites for independent acquisition, LAWK, layout and editor costs.
- The exploration operation `AdjustWallThickness` changes an existing wall by one
  affordable level. Acquisition and removal use the usual system operations.
  The [donor competition test](../../../test/auto_evo.tests/MarineChemistryTests.cs)
  compares matched cells with and without walls. In these seeded trials the walled pump
  variant wins a niche directly. In the unwalled controls a surviving sibling prevents
  a second grant when the donor returns.
- With `ATPRepairRounds` positive, a resident with negative net ATP spends its first attempt on
  an energy goal. Each round tries the alternatives in `ATPRepairs`, including all relevant
  protein sliders for untargeted expression and efficiency actions. Keep the largest net ATP
  improvement under the clade model, carry forward unspent MP and stop at a viable surplus,
  no improvement or the configured round limit. A repair has no special admission privilege.
- Compare locally viable candidates by reproductive fitness in two groups per parent and habitat, with
  and without structural change. Take the first choice in each group before second choices,
  up to 20 candidates per patch. Only structural changes can found from the player. All proposals
  still face the usual in-place improvement or split checks.

## Ecological niches

The [registry](../../../simulation_parameters/common/ecological_niches.json) defines one role per
key. Each role counts a clade once in each habitat where it qualifies, independent of abundance.
If a cell gets 65% of its energy from dissolved organics and 35% from particles it fills one slot
in each role. At 71% and 29% it fills only the dissolved slot and still uses both resources.
Losing all roles leaves the ordinary resource and survival rules in effect.

- `Criteria.EnergyShares` requires every listed test to pass. Within a test, sum the realised
  awards for its `Sources` and divide by the clade's total realised energy in that sample. Bounds
  are inclusive. All current tests use `Minimum` 0.30 and default `Maximum` 1. Glucose and
  unclassified awards contribute to the denominator. Neither has a target. Zero support earns
  no membership.
- [Pathway classification](../../../src/auto-evo/simulation/EcologicalNiche.cs) counts each award
  once. The donor distinguishes iron and sulfide phototrophy from oxygenic photosynthesis.
  Direct iron and sulfide use retain their own roles. Dissolved organics, particles and prey
  have separate roles. Predation pools catches across prey species.
- Optional filters include `MinimumVolume` and `MaximumVolume` relative to the reference cell,
  `MinimumColonySize` and `MaximumColonySize` in cells, allowed `Forms`, `RequiredSystems` and
  `ForbiddenSystems` by organelle ID, `MinimumSpeed` in base speed units and `MinimumAggression`
  as a fraction of maximum aggression.
- The target is `Minimum + PerDecade × floor(log10(max(1, opening cells/µL)))`. Score vacancies
  as `Priority × (1 − members / target)`, using the best single vacancy for a generalist. A filled
  role scores 1% of priority on an overflow turn. Counts use residents before the proposed split.
- A shortlisted design can found in the sample that generated it. Unscoped proposals can be
  tested in every occupied sample. Test the same fraction of the local parent as the patch
  split would take. For a new local donor, calculate incoming water with that patch added to
  current users. Only a qualifying role absent from the local parent can add the divergence
  bonus. Recheck positive support, the winning role and divergence in the winning sample after
  solving the accepted community. A role elsewhere cannot rescue a failed local split.
  Return unsuccessful founders to their parents and repeat the water solve before charging any stock.

## Reading a run

- Follow the ordered work in [steps](../../../src/auto-evo/steps) and
  [simulation](../../../src/auto-evo/simulation). Distinguish an offered candidate, an accepted
  allocation, an established population and a surviving census entry.
- [World discoveries](../../auto_evo.md#world-discoveries) run once after settlement. A wild
  award changes the inheritable cell for the next competition. It leaves the previous energy
  awards, population sizes and resource withdrawals intact.
- Evaluate efficiencies in the context used by [SimulationCache](../../../src/auto-evo/simulation/SimulationCache.cs).
  Compare the contributing phenotype at scoring time. A species can mutate in place before telemetry.
- `ChangeBacterialDimensions` offers [adjacent forms](cellular_biology.md#bacterial-forms)
  once per generation at the editor's base MP cost, alongside changes to the parent's own
  controls. Compact colonies retain the coccus restriction. Compare the lab's form and shape
  settings separately from relative volume. The extra candidates can change seeded winners.

**M1.** Both ten-generation `SunlitForager` runs in `reports/lab/m1-morphology/sunlit/`
retained only cocci in their censuses. Seeds 101 and 102 ended with 94 and 79 bacterial
species respectively. In separate tests against a populated patch tree, a low-activity
phototroph at relative volume 2 with maximal thylakoid and rhodopsin expression gained a
niche as a pear or, with 10% organic transport, a disc. A disc parent also produced viable
triangle and square bids. `MarineChemistryTests` isolates each bid. How often do these
changes survive competition with alternative investments and persist after settlement?
- Track dispersal and speciation separately from ecological settling. Use
  [PopulationDynamics](../../../src/auto-evo/simulation/PopulationDynamics.cs) for fractional changes
  and [HabitatWater](../../../src/auto-evo/simulation/HabitatWater.cs) for sustainable support.
  Repeated numerical refinements must not create additional renewal or organic release.
- Separate absolute density, wild density, occupied patches, functional shares and accepted innovations.
  A fully populated wild biosphere need not retain an unedited player lineage.

**Horizontal gene transfer.** In an eight-turn `SunlitForager` run with seed 101 on the
transfer changes following `b9ff8354f9`, four new carriers acquired a system absent from
their parent and already discovered in an earlier turn. Each parent shared a patch with
a carrier in the previous census. The systems were iron phototrophy, rhodopsin twice and
sulfur phototrophy. This checks the [transfer route](../../auto_evo.md#horizontal-gene-transfer)
in one run. Its effect on diversity and the rate of spread across seeds remain open.

**Next experiment.** The U3.1 decline intervention was diagnostic. Compare a short competition interval
for all partially supported variants against the existing growth gate. Count false persistence of
deliberately weak variants as well as rescues. Preserve resource conservation. See
[open hypotheses](../experiments/outstanding_hypotheses.md).

**Performance.** Profile representative seeds separately from correctness comparisons. Check the
candidate count, per-evaluation cost, predator scoring, solver limits and total wall time. Preserve
deterministic results. Previous unsuccessful optimisations are in the [findings](../experiments/established_findings.md).
