# Population and ecology

**Implemented.** Use the [density and sampling rules](../integration_contracts.md) everywhere.
A confirmed patch census describes the simulated community. Temporary gameplay changes can change the
value available to the HUD or spawner before the next census. Do not round a small living population
to zero on its way to another system. Empty patches count towards an equal-sample world mean.

## Resource flow

- [Marine chemistry](../../../src/general/world_effects/MarineChemistry.cs) supplies local abiotic
  conditions. Distinguish concentration, solid deposits, fresh supply, retained material and loss.
  A large standing stock alone cannot justify perpetual production.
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
