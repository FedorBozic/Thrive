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
- [Dissolved sources](../../../src/microbe_stage/SulfideSources.cs) share an outlet footprint
  between hydrogen, iron, sulfide, ammonia and phosphate. The patch mean includes both the
  [background and excess](../integration_contracts.md#a-reference-water-sample). Imported sulfide
  is background away from vents. Finite mineral runoff remains separate.
- Absorbers immediately take useful material up to free storage from a shared water sample.
  Stationary cells can use the remaining stock and subsequent diffuse inflow. The cell receives
  no additional free reproduction compounds in the single-cell stage. Multicellular growth retains
  its earlier allowance. A generation or patch change starts a new sample. Revisiting and reloading
  retain depletion. Current and diffusion transport the cloud excess after seeding. Hydrogen acts
  as local ambient substrate at the cell position, with no second pickup.
- [Vent heat](../../../src/microbe_stage/VentHeatField.cs) mixes local water toward the hot end
  of the patch range. The field refreshes every quarter simulation second and on sector changes.
  It follows the geological outlets and local current, including when the patch has no sulfide.
  A ridge cuts off direct flow. The HUD samples water at the cell centre. Thermoplasts capture
  energy while the cell warms within its existing 20–120 °C operating range. A stationary cell
  in equilibrium gains nothing from a high reading alone.
- Reuse organic particles, graveyards, DOM and the local cloud grid. Do not give decorative surfaces
  an additional material budget without a transfer out of an existing pool.

## Configuring dissolved sources

In [biomes.json](../../../simulation_parameters/microbe_stage/biomes.json), set `MixingPerDay`
once per biome. Give each entry under `Microbiomes` a stable name. Saved outlet positions use
these names. A minimal example for diffuse supply is

```json
{
  "MixingPerDay": 0.3,
  "Microbiomes": {
    "surfaceWater": {
      "AbstractOnly": true,
      "InputsPerDay": { "hydrogen": 0.00001, "ammonia": 0.0001 }
    }
  }
}
```

- `InputsPerDay` gives the increase in patch concentration in µM per representative day.
  Supported keys are `hydrogen`, `iron`, `hydrogensulfide`, `ammonia` and `phosphates`.
  Add independent sources together. `RenewalPerDay` gives the fraction of water replaced.
- `AbstractOnly` sends the whole input to background water. It preserves any renewal and
  overrides placement and focus. An abstract source creates no outlet or cloud excess.
- For a physical source set positive `RenewalPerDay`, `FocusedFraction` and `SourcesPerScreen`.
  The last value is the expected number of outlets in the fully zoomed-out reference field.
  `FixedInPlace` defaults to true. False lets the outlet move with local currents. Material
  already discharged travels in the cloud grid in either case.
- Physical sources with `AtChimneys` share the bed. Multiple sources use the original
  `hydrothermalVent` save key and must agree on focus and movement. Add their source counts
  and renewals before computing live spacing and coverage. The three vent habitats retain the
  original grid and 10% plume footprint. Compounds listed in `PlayAreaBackground` enter the
  diffuse supply in the stage. This keeps phosphate off the grid while the
  [evolutionary budget](../integration_contracts.md#evolutionary-habitat-budgets) assigns its
  input to diffuse vents. Solid deposits can still weather when water inputs are abstract.
- In tide pools, use `WhenSpring` true for the geological spring
  and false for other pools. Omit the field for a source present in both.
- The remaining solute `Amount` entries in `Conditions.Compounds` scale stored patch stocks.
  The water balance supplies their densities. Glucose still uses ordinary cloud settings.

## Next measurements

1. Trace known dissolved sulfide through a sector, grid removal, accepted storage and waste.
   Compare full, nearly full and empty bags. Separate accessibility and loss from the
   [historical calibration discrepancy](../scientific_assumptions.md).
2. Compare waiting, travelling and revisiting across dilute open water, vents and a severe bloom.
   Measure neighbour counts, rejected placements and frame times. Test longer-range perception
   before considering any density override.
3. Check alignment of seeps with [vent walls](../../../src/microbe_stage/VentWalls.cs),
   depletion and replenishment. Keep visible source frequency independent of total resource mass.
