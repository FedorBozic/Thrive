# Population and ecology

**Implemented.** Use the [density and sampling rules](../integration_contracts.md) everywhere.
A confirmed patch census describes the simulated community. Temporary gameplay changes can change the
value available to the HUD or spawner before the next census. Do not round a small living population
to zero on its way to another system. Empty patches count towards an equal-sample world mean.

## Microbial clades

The first presentation pass after Integration 1 treats each `MicrobeSpecies` as a clade of
related microbes. One cell design represents the group. **Clade Primum** has the editable
name **Primum** and retains **Primum thrivium** as its internal representative. Its cells/µL
already cover the whole clade. A count of clades in a vent says nothing about the number of
species within each one. There is no extra abundance multiplier or simulated variation.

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
