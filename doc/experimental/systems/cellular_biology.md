# Cellular biology

**Implemented.** A prokaryote has heritable form, size, membrane, expressed systems,
allocations and [pathway settings](metabolism.md#acetogenesis-slider-experiment). The editor manages a collection
of systems. Some infrastructure still uses organelle templates and coordinates. Adding a protein
system must not enlarge the cell as a side effect.

- Start in [BacterialMorphology](../../../src/microbe_stage/BacterialMorphology.cs) and
  [BacterialPhysiology](../../../src/microbe_stage/BacterialPhysiology.cs). Size denotes relative volume.
  Elongation, taper and curvature affect geometry. Check drag, turning, currents, transport, contact,
  attachment sites, membrane rendering and the editor together after a shape change.
- [Expression](../../../src/microbe_stage/BacterialExpression.cs) controls investment only where a
  system defines that slider. Other systems use fixed baseline machinery. Cytoplasmic,
  membrane and protein demand constrain allocation. The cytoplasm anchors basal metabolism.
  Nucleated cells in later-stage prototypes still use placed structures.
- Check the living interiors, organelle shadows, bacterial nucleoids and dark-water effects in motion.
  Rupture leaves a fading husk, escaping material and physical organelles that can be scavenged.
  Account for this material alongside [organic recycling](population_and_ecology.md).

## Organelle acquisition

**IMPORTANT TODO — Revisit eukaryotic organelles as a whole, including the nucleus.**
Normal play stays bacterial for now. [DisabledForGameplay](../../../src/microbe_stage/OrganelleDefinition.cs)
excludes the nucleus and every nucleus-dependent organelle from acquisition, including freebuild,
Auto-Evo and endosymbiosis. Keep the definitions available for later-stage prototypes. Review
the transition, placement, unlocks, symbiosis and tutorials together before enabling them.

[organelles.json](../../../simulation_parameters/microbe_stage/organelles.json) marks cytoplasm
and acetogenesis with `AvailableFromStart`. Every other enabled system can originate through
world discovery, even when it has no `UnlockConditions`. Each entry gives one route. All requirements
within an entry must hold. See [patch requirements](metabolism.md#patch-requirements).

[World discoveries](../../../src/microbe_stage/organelle_unlocks/OrganelleDiscoveries.cs) track
eligible time separately for each system. Each completed turn with at least one eligible clade
adds the actual elapsed million years once. Without one the clock pauses and there is no draw.
Multiply the accumulated time by `ExNovoDiscoveryChancePerMillionYears` and cap at 1 for one
world roll that turn. For thylakoids, `0.001` gives 10% at 100 eligible million years.
The initial rates of 0.001 to 0.004 are balance choices. A successful draw picks
[one clade by local advantage](../../auto_evo.md#world-discoveries).

Wild winners acquire the system immediately. A player winner can press **Develop** during this
editor visit at the normal MP price and full activity. For placed structures this selects the
first copy for placement. Keeping the addition through the end of editing makes it permanent.
Skipping or undoing it reserves the next award for an eligible wild clade. The reservation
waits through any number of turns without a candidate and never needs a second discovery roll.

Acquisition closes the world draw even if the system is subsequently lost or its carriers die out.
Set `AllowRepeatedExNovoDiscovery` to `true` to reset the clock after each acquisition instead.
Descendants can inherit the equipment. Expression and pathway settings remain subject to the usual
maintenance, material and allocation costs. Disabling organelle unlocks bypasses the world draw.

### Horizontal gene transfer

A bacterial clade can also acquire any compatible system carried by another living clade in
the same patch. Any positive census density counts. Presence alone makes the system available
without a new world roll or the conditions for an independent origin. The player can press
**Develop** at the usual MP price. Wild clades try the transfer in ordinary Auto-Evo competition.
The new system starts at normal expression with default traits. The donor keeps its own copy.
Production still depends on local chemistry. If all carriers disappear, transfer is unavailable.

## Individual contact shapes

For [variation within a clade](population_and_ecology.md#visible-variation-within-a-clade),
rendering and Jolt share the cell's adult scale. Apply it to a private copy of the collision
vertices in [shape creation](../../../src/microbe_stage/systems/MicrobePhysicsCreationAndSizeSystem.cs).
Keep the cached membrane, absorption radius, hydrodynamics and resource costs at clade scale.
The hull has fixed thickness, so dividing density by the footprint area multiplier preserves
mass. Compound bodies use each member's scale. Flexible rods retain the existing overlapping
discs, sized and spaced along the scaled outline.

Contact distance, clearance after division and placement during engulfment can change.
Engulfment eligibility and capacity use the clade's biological size. Membrane ripples,
growth animations and the temporary shrinking of an ingested cell are visual effects.

## Groups

Wild bacterial chains, segmented filaments and compact rosettes use living members joined by flexible
physics. Individual damage, whole-group engulfment, nutrient-dependent growth, fission, fragmentation
and regrowth all affect encounters. Check collisions and birth sizes as well as adult group size.
A long single bacterium, a chain and a multicellular organism represent different things.

**Open.** Stress-induced separation of surviving cells, player control of bacterial colonies and new
topologies need separate designs. Preserve the existing costs of motility, adhesion and metabolism.
For future attachment distinguish living lineages from the [scenic mats](environmental_graphics.md).
Revisit the physical reference size in [scientific assumptions](../scientific_assumptions.md).
