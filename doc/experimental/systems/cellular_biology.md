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

## Groups

Wild bacterial chains, segmented filaments and compact rosettes use living members joined by flexible
physics. Individual damage, whole-group engulfment, nutrient-dependent growth, fission, fragmentation
and regrowth all affect encounters. Check collisions and birth sizes as well as adult group size.
A long single bacterium, a chain and a multicellular organism represent different things.

**Open.** Stress-induced separation of surviving cells, player control of bacterial colonies and new
topologies need separate designs. Preserve the existing costs of motility, adhesion and metabolism.
For future attachment distinguish living lineages from the [scenic mats](environmental_graphics.md).
Revisit the physical reference size in [scientific assumptions](../scientific_assumptions.md).
