# Cellular biology

**Implemented through Integration 1.** A prokaryote has heritable form, size, membrane, expressed systems,
allocations and protein traits. The editor manages a collection of systems. Some infrastructure still uses
organelle templates and coordinates. Adding a protein system must not enlarge the cell as a side effect.

- Start in [BacterialMorphology](../../../src/microbe_stage/BacterialMorphology.cs) and
  [BacterialPhysiology](../../../src/microbe_stage/BacterialPhysiology.cs). Size denotes relative volume.
  Elongation, taper and curvature affect geometry. Check drag, turning, currents, transport, contact,
  attachment sites, membrane rendering and the editor together after a shape change.
- [Expression](../../../src/microbe_stage/BacterialExpression.cs) controls investment. Cytoplasmic,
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

In [organelles.json](../../../simulation_parameters/microbe_stage/organelles.json), omit
`UnlockConditions` for a direct addition. Each array entry offers one route. All requirements
within that entry must hold. The editor checks the inherited cell and current destination.
See [patch requirements](metabolism.md#patch-requirements) for the shared light rule.

Press **Develop** once to add an eligible system at its normal MP price and full activity.
For placed structures, the button selects the first copy for placement. Keeping the addition
through the end of editing makes the unlock permanent. Expression and protein traits are
available immediately under their ordinary limits. The cell still pays maintenance, material
and allocation costs. The competition between oxygenic and anoxygenic pathways needs
fresh measurements with these costs.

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
