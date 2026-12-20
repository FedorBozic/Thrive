# Environmental graphics

The microscopic-depth work through `2d9350d27` is already part of the consolidated branch. Preserve
the shared optics, day/night transitions, chemistry-driven pigmentation, iron precipitation,
particle layers, current motion, depth of field, zoom and quality settings when extending a biome.

## What is physical

- [Vent geology](../../../src/microbe_stage/VentGeology.cs) supplies height and exposed surfaces.
  [Walls](../../../src/microbe_stage/VentWalls.cs) stream collision geometry around the player.
  Verify channels, contact normals, camera motion and terrain transitions together. Deep fissures,
  thermal refraction and mineral plumes are visual cues. A visible plume alone gives no chemical credit.
- Ice uses fractured 3D formations, brine and bubble inclusions, internal optical effects, filtered
  illumination and open channels. Check both direct view and light projected through the water.
- [Mats](../../../src/microbe_stage/VentMicrobialMats.cs) and [hanging gardens](../../../src/microbe_stage/VentGardens.cs)
  draw on eligible patch residents. Cell colours and shapes, EPS, towers, turf, flexible streamers
  and curtains are scenery. Exclude those instances from simulated individuals, consumption, AI and
  secondary population counts. An empty community can be correct. Record any forced eligibility in previews.

## Priorities

Test sparse and dense scenes, uneven cellular distribution, damaged EPS, occasional heavy crystal
growth and biologically meaningful attachment. Coordinate real encrusters with biology and ecology.
Next large biome opportunities are shallow tide pools, sedimentary seafloor, caves, coasts, estuaries
and life associated with ice. The [Integration 1 sample](../verification.md) includes a dense tide pool.

Use matched Godot captures with recorded patch, phenotype, camera, quality and lighting. Check GPU cost
and the fallback presets. Separate rendering cost from physics contacts and the number of living cells.
