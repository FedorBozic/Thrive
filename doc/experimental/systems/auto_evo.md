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
- Track dispersal and speciation separately from ecological settling. Use
  [PopulationDynamics](../../../src/auto-evo/simulation/PopulationDynamics.cs) for fractional changes
  and [HabitatWater](../../../src/auto-evo/simulation/HabitatWater.cs) for sustainable support.
  Repeated numerical refinements must not create additional renewal or organic release.
- Separate absolute density, wild density, occupied patches, functional shares and accepted innovations.
  A fully populated wild biosphere need not retain an unedited player lineage.

**Next experiment.** The U3.1 decline intervention was diagnostic. Compare a short competition interval
for all partially supported variants against the existing growth gate. Count false persistence of
deliberately weak variants as well as rescues. Preserve resource conservation. See
[open hypotheses](../experiments/outstanding_hypotheses.md).

**Performance.** Profile representative seeds separately from correctness comparisons. Check the
candidate count, per-evaluation cost, predator scoring, solver limits and total wall time. Preserve
deterministic results. Previous unsuccessful optimisations are in the [findings](../experiments/established_findings.md).
