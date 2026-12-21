# Microbe gameplay and the sampled water

[PatchManager](../../../src/microbe_stage/PatchManager.cs) feeds local density to
[spawners](../../../src/microbe_stage/Spawners.cs). A fully zoomed-out 16∶9 field represents
0.01 µL. The mapping attaches to world area. Zoom changes the view. See
[shared quantities](../integration_contracts.md) for examples.

## What should remain true

- Gameplay uses Wireframe Mode throughout patches with zero maximum sunlight. Q can
  toggle chemical view in lit patches, even when current sunlight falls to zero at night.
  The display mode has no effect on temperature, resident density or cloud contents.
- A sector is sampled on entry. A sampled empty area can stay empty through waiting and save/load.
  Swimming, birth, death and predation subsequently change abundance. Distant cells need a reason to
  approach the player. Swarms cluster the budgeted residents.
- Split connected groups from their member count once. Keep zero and fractional densities through
  sampling. The controlled player is separate from the neighbour target.
- [Sulfide sources](../../../src/microbe_stage/SulfideSources.cs) restrict geological seeps to vents.
  Elsewhere dissolved sulfide supplies mobile clouds. Zero stock gives no initial sulfide.
  Minerals alone do not establish a vent. Local current transport, gradients, chemical perception
  and collection still operate. Hydrogen is an ambient input to metabolism.
- [Vent heat](../../../src/microbe_stage/VentHeatField.cs) mixes local water toward the hot end
  of the patch range. The field refreshes every quarter simulation second and on sector changes.
  It follows the geological outlets and local current, including when the patch has no sulfide.
  A ridge cuts off direct flow. The HUD samples water at the cell centre. Thermoplasts capture
  energy while the cell warms within its existing 20–120 °C operating range. A stationary cell
  in equilibrium gains nothing from a high reading alone.
- Reuse organic particles, graveyards, DOM and the local cloud grid. Do not give decorative surfaces
  an additional material budget without a transfer out of an existing pool.

## Next measurements

1. Trace known dissolved sulfide through a sector, grid removal, accepted storage and waste.
   Compare full, nearly full and empty bags. Separate accessibility and loss from the
   [calibration discrepancy](../scientific_assumptions.md).
2. Compare waiting, travelling and revisiting across dilute open water, vents and a severe bloom.
   Measure neighbour counts, rejected placements and frame times. Test longer-range perception
   before considering any density override.
3. Check alignment of seeps with [vent walls](../../../src/microbe_stage/VentWalls.cs),
   depletion and replenishment. Keep visible source frequency independent of total resource mass.
