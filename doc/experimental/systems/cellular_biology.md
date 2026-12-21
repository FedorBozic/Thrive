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
  A nucleated cell still uses placed structures. Keep the distinction through nucleus acquisition.
- Check the living interiors, organelle shadows, bacterial nucleoids and dark-water effects in motion.
  Rupture leaves a fading husk, escaping material and physical organelles that can be scavenged.
  Account for this material alongside [organic recycling](population_and_ecology.md).

## Organelle development

**After Integration 1.** In [organelles.json](../../../simulation_parameters/microbe_stage/organelles.json)
omit `UnlockConditions` for a direct addition. Each array entry offers one route. All requirements
within that entry must hold. The editor checks eligibility at entry. A player has to press **Develop**
and keep the new system through the end of editing to acquire it permanently. Endosymbiosis remains
a separate means of acquiring functional machinery.

For a bacterial system, the first press adds a precursor. For a placed structure it selects the
precursor for placement. Successful placement pays the normal MP price. Each further stage costs
15 base MP per design in a cell, regardless of copy count. Development advances by at most one
stage per generation outside freebuild. Removing and replacing a system restores its inherited
stage. Switching cell types does not start a new generation. A present copy with no development
data is fully functional.

Stages one through four supply 20%, 45%, 75% and 100% of process activity at normal expression.
The precursor uses half the machinery and cannot independently evolve expression or protein traits.
The same activity curve scales flagellar thrust and pilus damage in microbes. Binary features
such as the ability to bind remain discrete. The cytoplasm anchor and heritable size are unchanged.
See [lineage requirements](metabolism.md#lineage-requirements) for the shared light rule.

**Verification on the organelle unlock branch based on `77830fbbc4`.** The 322 code and 684
Godot tests passed. Coverage includes MP across copies, the Develop controls, current-save
unlock persistence and the two light acquisition routes. In the seed 113 founder test at
100 cells/µL, the eligible thylakoid sibling won a niche. With the same supplied stage-two
pump and no light history, the restored donor admitted a precursor instead. This one-step
result leaves the longer-term effect on anoxygenic competitors open.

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
