# Auto-Evo

The laboratory runs the game's Auto-Evo. The [algorithm reference](../../auto_evo.md) covers food
sources, competition and population updates. See [the lab guide](../../evolution_lab.md) for controls,
history fields and restarts. The working question is whether plausible competitors can arise, find
resources and persist under a common set of rules.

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
