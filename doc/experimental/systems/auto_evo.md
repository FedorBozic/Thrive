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

1. Keep the seeded mutation shortlist. Evaluate each [design](../../../src/auto-evo/simulation/CladeBudget.cs)
   at the local average process speeds. Subtract stationary consumption and activity-weighted movement.
   Imported organic food and prey can supply the existing catabolic machinery. Cells need a positive
   ATP surplus and at least 0.5 environmental tolerance by default.
2. Estimate division time as the mean of three waits. ATP demand is four game ATP units per unit of
   combined ammonia and phosphate growth cost. The other two waits divide the respective growth costs by
   0.125 units/s where present, adding feasible fixation to ammonia. Fitness is the reciprocal of that mean.
   No access to a required compound gives zero fitness.
3. For a small change, compare the gain in reproductive rate weighted by the original densities across
   the parent's range. Apply the best improvement under the same ID, keeping the player's design under
   player control. A candidate may split at two divergence points. Changing form, membrane, system types,
   organic transport capability or hydrolase capability scores one per change. A new usable food route
   adds one to a structural change. Colony onset or loss and bacterial status changes score two.
   Continuous size, expression or yield adjustments alone score zero. The
   [protein search](../../auto_evo.md#protein-mutations) tests individual editor levels and
   traces ATP supply through intermediates such as glucose when repairing a deficit.
4. Each JSON niche specifies a usable source and a target of `Minimum + PerDecade × floor(log10(density))`,
   using at least 1 cell/µL inside the logarithm. A generalist can qualify for several. Rank by fitness times
   the largest relative vacancy. Allow one founder per patch per turn, with a 5% chance to consider
   already filled niches. The parent donates up to one cell/µL or a quarter of its opening density.
   A failed trial returns the cohort before final allocation. Existing lineages can exceed the target.
5. [Allocate](../../../src/auto-evo/simulation/CladeCommunity.cs) each usable input by reproductive rate,
   independently of opening density. A mixed clade splits its share of a shared input among its routes
   by their local process rates. Each route takes the smaller of its energy and donor limits.
   Sum independent contributions, then cap the total once by the clade's own ammonia and phosphate
   shares. Existing finite stocks, DOM, POM and prey retain their uptake and handling limits.
   Prey exposure is bounded by the opening cohort and its support before hunting. Charge only the
   realised fraction of each award. No new scavenger or weathering feedback is included.
6. Commit the resulting density minus catches directly before player difficulty and migration.
   Retain fractional populations above 1e-12 cells/µL. Dispersal still screens arrivals against
   the destination's opening community. A migrant competes for its share on the next turn.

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
