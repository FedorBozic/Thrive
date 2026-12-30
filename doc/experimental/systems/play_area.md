# Microbe gameplay and the sampled water

[PatchManager](../../../src/microbe_stage/PatchManager.cs) feeds local density to
[spawners](../../../src/microbe_stage/Spawners.cs). A fully zoomed-out 16∶9 field represents
0.01 µL. The mapping attaches to world area. Zoom changes the view. See
[shared quantities](../integration_contracts.md) for examples.

## What should remain true

- [Encrustation](cellular_biology.md#pilus-encrustation) samples the vent and tide pool bed and wall
  contours in world coordinates. An attached player or AI cell still samples local water, collides
  and takes damage at the swimming plane, even when drawn on the bed. AI workers queue
  requests. The simulation resolves each anchor independently before ECS updates, then
  positions its ghost after the normal spatial update. Despawning a cell or removing its
  AI releases its anchor without disturbing the player.

- [Tide pool banks](environmental_graphics.md#tide-pool-maze) share the streamed Jolt sections
  and surface queries with vents. Spawn clearance, placement after patch changes, crawling,
  spring outlets and organic deposits use the swimming cut. Roofs leave the channel open.
  Bed attachments follow the same seeded rock elevation as the submerged mesh. The variable
  floor depth has no effect on the reference water sample or a cell's swimming plane.
  Discharge starts on the water side of a bank. The existing cloud solver still handles transport
  after release. No extra resource supply or vent heat comes from pool rock.
- Gameplay uses Wireframe Mode throughout patches with zero maximum sunlight. Q can
  toggle chemical view in lit patches, even when current sunlight falls to zero at night.
  The display mode has no effect on temperature, resident density or cloud contents.
- A sector is sampled on entry. A sampled empty area can stay empty through waiting and save/load.
  Swimming, birth, death and predation subsequently change abundance. Distant cells need a reason to
  approach the player. Swarms cluster the budgeted residents.
- On leaving the editor clear spawned residents, pending spawns, sector records and old clouds,
  including on a return to the same patch. Destruction runs before the next ECS update.
  Keep the usual player division and compound rules. The optional full reset also recreates
  the player. Only the tutorial places guaranteed phosphate clouds on starting a new game.
- [Recent visitors](../integration_contracts.md#a-reference-water-sample) can leave the
  initial dissolved supply partly or fully used. Derive the visit from patch, generation
  and tile coordinates. Sensing sees the same opening as first uptake, in any access order.
  Live openings use the patch census. Local spawning still follows the mapped habitats.
  See the [generation checks](../experiments/established_findings.md#fresh-areas-and-prior-nutrient-use).
- Split connected groups from their member count once. Keep zero and fractional densities through
  sampling. The controlled player is separate from the neighbour target.
- [Dissolved sources](../../../src/microbe_stage/SulfideSources.cs) share an outlet footprint
  between hydrogen, iron, sulfide, ammonia and phosphate. The patch mean includes both the
  [background and excess](../integration_contracts.md#a-reference-water-sample). Imported sulfide
  is background away from vents. Finite mineral runoff remains separate.
- [Membrane transport](metabolism.md#nutrient-transport) limits uptake from the shared sample
  and any overlapping clouds together. Stationary cells can use the remaining stock and subsequent
  diffuse inflow. Swimmers can reach fresh supplies and exploit short, rich encounters. The cell receives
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
- **CM2B.3.** All bacteria sample pH and ambient temperature together for
  [ion leakage](metabolism.md#cellular-maintenance), even without heat collectors.
  Keep both readings through the physics position update. A cell crossing a vent boundary
  uses the destination water on the next tick. Until the noise texture is ready, combine
  local pH with patch temperature. The thermal energy store is independent. Loading a stage rebuilds
  the bacterial tolerance range and refreshes old saves' maintenance multipliers together.
- Reuse organic particles, graveyards, DOM and the local cloud grid. Do not give decorative surfaces
  an additional material budget without a transfer out of an existing pool.

## Particulate organic matter and marine snow

### Organic background and cloud sources

[DissolvedOrganics](../../../src/microbe_stage/DissolvedOrganics.cs) splits half the opening
DOM and all the POM between a shared background and local sources. Each 42 × 42 tile stores
its remaining background mass. Chemical receptors read it alongside the cloud pixel.
Cells can exhaust this water, including in a group. The background has no visible cloud.

Each cell reports its successful DOM imports from both sources in biomass units per
second. The [teal glow](cellular_biology.md#exoenzymes-on-the-membrane) fades when
the water runs out or storage fills. Ordinary glucose uptake and the private share
of particle digestion contribute nothing to this signal. The shared fraction can
light the pores when a cell later takes it up as DOM.

The [opening concentration](../integration_contracts.md#a-reference-water-sample) already includes
local production, losses and imports. A patch with no POM has no deposits, scraps or snow,
even with a large population. An empty community can still have sinking or retained debris.

As for sulfide and iron, stronger mixing shifts more of the stock into the background.
Let `r` be biome mixing divided by the reference 0.1/day. Use `0.9 / (1 + r)` of accessible
DOM for clouds. For POM use `0.9 / (1 + 0.01r)` for clouds and snow together. This gives
78.3% and 89.9% respectively in caves, versus 22.5% and 87.4% at the open surface.

[ParticulateOrganics](../../../src/microbe_stage/ParticulateOrganics.cs) pools the local
source allocation across 5 × 5 tiles, about 0.00969 µL. For DOM, stochastically round
one site per 0.05 biomass units and share the block's allocation among up to 25 sites.
A zero draw returns it to background water. Where a selected tile also has a coarse
particle, centre its DOM plume there. DOM uses the same mixing factor for plume area
as sulfide and iron.

Each cloud site releases 60% immediately and two further 20% doses. The DOM interval
is `0.25 × (1 + r)` days. The POM interval is `0.5 × (1 + 0.01r)` days. The first delay
is between half and one and a half intervals, fixed by the sample seed. A release
outside the streamed water expires. Organic sources have no independent geological
input, so waiting cannot generate more than the opening stock.

Reserve 75% of the block's local POM allocation for aggregates. Assign one ancestral
biomass unit at a time to distinct tiles in a seeded shuffle. A remainder of 0.3 gives
a 30% chance of one more site carrying 0.3 units. Otherwise that mass joins the loose
fraction. Stochastically round
the number of loose groups at 0.1 units per group, then share the available loose mass among
them. A zero draw leaves the material dispersed. Above 25 aggregates or 250 groups, increase
mass per parcel. Exposed faces retain 64% of a deposit. The balance and material excluded by
rock stay dispersed. Graphics settings leave the allocation unchanged.

In biomes with a marine snow recipe, each coarse site has a 50% chance of becoming a physical
chunk. The other sites and the loose groups seed the suspended POM channel.
Local and upstream organelles guide the type of snow. The regular chunk spawner ignores the old
snow density, including in earlier saves. Snow uses normal spawn limits and nearby clearance.
A failed placement or a discarded spawn queue leaves its share unavailable. The saved 7 × 7
organic tile stream opens each tile once per patch and generation, even with zero DOM.
Revisiting a dissolved chunk or reloading the water gives no second chunk. Existing saved
entities retain their contents.

The following historical comparison predates the background split. Applying the old
and biomass-derived formulas to the generation-ten starting patches from the
[shared protein capacity study](../experiments/established_findings.md#shared-protein-capacity)
gives the following medians. These are expected counts per 0.01 µL before terrain, placement
and graphics limits. They include snow in the new coarse count. No new worlds were simulated.

| Scenario | Seeds | Biomass per field | Previous clumps | New coarse sites | New loose groups |
| --- | --- | ---: | ---: | ---: | ---: |
| Default | 101–106 | 3.102 | 21.33 | 2.33 | 9.71 |
| PondOrigin | 101–118 | 1.123 | 16.33 | 0.84 | 4.53 |
| SunlitRedox | 101–118 | 0.039 | 1.46 | 0.03 | 0.38 |
| SunlitForager | 101–106 | 0.066 | 2.37 | 0.05 | 0.63 |

### Marine snow appearance

[MarineSnow](../../../src/microbe_stage/MarineSnow.cs) gives each newly spawned chunk a
porous three-dimensional clump. Plastid donors give an olive tint, cilia, pili and flagella
leave longer fibres, and other sources give ochre detritus. The selected organelle remains
a source identifier in the biome recipe. A spherical collider uses the recipe radius in
place of the organelle hull. Fresh corpse fragments and already spawned chunks retain their
original models and colliders.

Each form shares a single multimesh of gel, grains and fibres. The
[shader](../../../shaders/MarineSnow.gdshader) uses the stage's ambient light response for
the shift from warm, mottled patches to soft blue-grey material at night and in deep water.
The dissolve value belongs to one chunk. Changing it erodes only that clump. These visual
details add no biomass or separate collision bodies.

### Suspended POM experiment

[ParticulateCloud](../../../src/microbe_stage/ParticulateCloud.cs) spreads each aggregate
over its seeded lobes in proportion to projected area. Loose groups divide their tile's
loose allocation equally. Each lobe or group supplies 24 equal deposits inside its radius.
The [cloud grid](../../../src/microbe_stage/CompoundCloudPlane.cs) then owns this mass.
POM moves with the ordinary current. Its diffusion rate is multiplied by
`0.04 / resolution²` to retain small clumps across graphics settings. The default
two-unit grid gives 1% of the solute diffusion rate. A slope limiter reduces blurring
during fractional pixel moves while conserving the mass sent to the four neighbours.

The [cloud shader](../../../shaders/CompoundCloudPlane.gdshader) uses local density to
shape a translucent layer of marine snow's [gel and silt](../../../shaders/SnowMatrix.gdshaderinc).
Broad folds and smaller pockets group the gel and grains into irregular clumps.
These gaps are visual only. Contact and uptake still use the underlying density grid.
In lit open water, chemical view highlights POM in amber.
[Wireframe Mode](environmental_graphics.md#wireframe-mode) draws POM density in amber
with the same trails, grains and concentration bands as other compound clouds.

The cloud itself has no individual membrane or organelle meshes. A version 6 or older
organic sample keeps its [stationary debris](../../../src/microbe_stage/OrganicFloc.cs)
and saved depletion fractions until the next generation or patch change. Version 7 records
which representation is active, including when an older sample is saved again.
Version 8 saves the two background balances and outstanding doses. Earlier samples keep
their existing release schedule until the next patch or generation, including on resave.

### Ghost membranes

When a suspended aggregate first appears, it can leave one empty
[ghost membrane](../../../src/microbe_stage/GhostMembrane.cs) at its centre.
The chance is 50% for one or more ancestral biomass units and scales down linearly
for smaller parcels. Intact and lysed forms are equally likely. Loose groups, physical
snow and subsequent cloud pulses produce no shells. A visited tile stays visited after
the shell disappears or the game is reloaded.

At that first release, [DissolvedOrganics](../../../src/microbe_stage/DissolvedOrganics.cs)
samples a cell in proportion to its current local abundance. Microbe populations already
include every colony member. Each multicellular organism contributes one instance of
each cell in its body plan. The shell copies one cell's resting shape, scale and
pigments. A [saved shell](../../../src/microbe_stage/components/GhostMembraneSource.cs)
retains its original bacterial morphology or eukaryotic hex layout even if the species
changes. Water with no eligible residents can still contain imported POM. In that case
the shell uses the generic rounded shape.

The [membrane shader](../../../shaders/GhostMembrane.gdshader) draws a translucent
film with a continuous rim or a collapsed shell with a ragged opening. Wireframe Mode
uses the live membrane's double contour at lower opacity and leaves the centre empty.
Each shell is a timed chunk with a collider based on the resting outline, subject to
ordinary spawn clearance and limits.
Current force scales with shell mass to approach the cloud's drift speed at the
reference resolution. A collision can push it away. The opening is visual only.
Shells have no stored contents, damage, venting or engulfment. All food remains in
the original POM allocation.

Forward+ previews in `reports/lab/ghost-donors/` compare live membranes (top), intact
shells (middle) and lysed shells (bottom) in daylight and Wireframe Mode. Columns show
a coccus, a tapered rod and a horseshoe over one-unit aggregates from seeds 129, 371
and 612. In [LiveOrganicTests](../../../test/microbe_stage.tests/LiveOrganicTests.cs)
both variants reached 2.625 ± 0.12 world units/s after eight seconds of steady 0.25
flow. A cell-sized collider pushed each shell more than half a unit from rest.
The frequency of visible shells in sparse water still needs playtesting.

### Contact digestion

[ParticleDigestion](../../../src/microbe_stage/ParticleDigestion.cs) checks each living
bacterium with POM digestion enabled once per fixed tick. Marine snow uses recorded
Jolt contacts, resolving colony members and excluding pili and swallowed chunks.
Otherwise the cell selects the densest POM pixel it touches. The contact test uses the
pixel square against the cell's bounding circle and a circumscribed disk against the
rotated membrane when available. After the pixel, spare enzyme capacity can digest
diffuse POM in the cell's tile. Ordinary passive uptake skips POM.

The [live split](../integration_contracts.md#a-reference-water-sample) applies to the
portion consumed during contact. The pixel loses the gross amount and the next cloud
update shows its lower density. Legacy deposits still erode by lobe or loose fragment.
Reloading or moving the camera cannot restore the consumed supply. Snow
uses its remaining compound bag and its own dissolve material. Older saves lack a
reliable snow tag, so existing unmarked chunks retain ordinary venting and engulfment.

Successful uptake from a touched pixel, snow chunk or legacy fragment records a
transient contact for the feeding cell. A nearby [hydrolase](cellular_biology.md#exoenzymes-on-the-membrane)
and surrounding membrane brighten for 0.55 seconds. Selection favours sites facing
the camera so the rim does not hide the glow. Sustained digestion can repeat
the pulse. Diffuse background uptake and failed imports produce no contact signal.
The pulse stays on that cell as it moves and has no effect on the food budget.

[OrganicGraveyardTests](../../../test/microbe_stage.tests/OrganicGraveyardTests.cs) and
[LiveOrganicTests](../../../test/microbe_stage.tests/LiveOrganicTests.cs) cover allocation,
streaming, terrain, snow, contact, storage limits, colony competition and reload.
They also compare cave and surface release timing, background depletion and the
concentration of two equal doses of POM and DOM after 12 seconds in the same current.
In the seed 101 check, POM moved away from the release point, kept its mass within
0.1% and reached a peak density over 1.5 times that of DOM. The relative frequency of
encounters in ordinary gameplay still needs playtesting.

A Forward+ render compared a single lobe and loose fragment at 100%, 50% and 0% remaining.
The surrounding lobes stayed visible. Separate Godot 4.8 .NET previews after `d5e7c1e3d`
show all three snow forms in daylight, darkness, mesopelagic light and at field scale under
`reports/lab/marine-snow/`. The cloud comparison in `reports/lab/pom-cloud/` uses
the same two one-unit parcels (seeds 129 and 371) with a physical snow chunk between
them. The flow preview follows five seconds of diffusion and five seconds with currents.
The revised clump outlines in `reports/lab/pom-clumps/` use the same seeds in daylight,
at night, in chemical view and after five seconds of diffusion in still water.
Earlier Forward+ captures in `reports/lab/pom-wireframe/` show the former violet mesh in
dark open water and at vents, with DOM added on the left and sulfide on the right
for the mixed views.

## Pilus ground alignment

**After `d28e8578eb`.** [Settling cells](../../../src/microbe_stage/EncrustationDisplay.cs)
tilt as they descend. At the end of each crawl step, depths one unit either side of the
anchor give the local slope along X and Z. At a fissure or bank only the supported side
contributes. A colony rotates as one body around its leader. Each member keeps its own
level outline on the swimming plane. Wall and particle attachments are unchanged.

Tide pools use the same rock profile and sample spacing as the bed mesh normals. Vents
add the repeating mesh heights and zoom-dependent relief used by the rendered shelf.
Only the graphics use this extra detail. Simulations without a camera use the fault
profile alone. Other continuous beds remain level.

[Godot tests](../../../test/microbe_stage.tests/EncrustationTests.cs) cover descent,
crawling, release, a fissure lip, vent zoom and a three-cell colony. In a Godot 4.8
preview with patch seed 1, a rod at tide pool XZ (11, 6) settled at 54° from level.
Its collision target stayed at Y = 0.

**Ground strokes after `2350fbe30`.** The underside of the leader's membrane meets the
bed. Each [adhesive fibre](../../../src/microbe_stage/PilusStroke.cs) reaches down during
the last part of the descent. Its tip stays on one point of the rock while the socket
moves with the membrane. Zoom on a vent changes the height of a planted tip at fixed
XZ. The shelf's depth in the renderer leaves room for the live cell above deeper rock.

[Ground traction](../../../src/microbe_stage/PilusTraction.cs) now drives the live body.
Before the ECS update, select the planted motile fibre with the most room to shorten
along the requested heading. Use the resting sockets of every colony member once.
Shorten the selected fibre's projected span and sweep the shared anchor far enough
to take up the excess. A lone tip behind its socket must reach ahead before the cell
can move. Banks and fissures shorten a reach or prevent it entirely. Only the distance
the sweep accepts costs movement ATP.

Each contraction lasts 0.1–0.2 simulation seconds. The cell pauses for the same time
while the tips release and reach ahead in staggered order. At full input each complete
stroke covers up to 1.2 world units. Higher speeds shorten the cycle. The first pull,
steering, insufficient ATP and obstacles can reduce the distance. Neither presentation
nor the number of fibres multiplies propulsion. The resting Jolt shapes stay unchanged.

Godot 4.8 captures in `reports/lab/pilus-pulls/` use seed 101 and patch 1 at 20 steps
per second. At locomotive strength 2, a six-pilus rod in both the pool and the vent
moved 0.15, 0.33, 0.33 and 0.15 units, then held for four steps with the same input.
That gives 2.4 units/s over a full cycle. The earlier `reports/lab/pilus-strokes/`
capture used continuous movement. How the pauses affect AI foraging time remains open.

## Spawning from a local census

[MicrobeSpawnHabitats](../../../src/microbe_stage/MicrobeSpawnHabitats.cs) reads the last
Auto-Evo census for the active patch. Multiply each local cells/µL value by its evolutionary
area, including surrounding water, then divide by the sum for that species. Apply these shares
to the current gameplay abundance after converting cells to groups. A specialist with zero
background support therefore starts only in its own habitat. New arrivals, older saves and
species with no positive census retain uniform sampling.

**CM2B.2.** Where water pH varies, build the map even before the first census. Each
bacterium pays [ion homeostasis](metabolism.md#cellular-maintenance) at the pH under its
centre each tick. Use the outlet's pH override where present, otherwise the surrounding
water pH. Uniform patches use the patch value directly. Spawning still requires a census
to concentrate a species in any habitat.

Map the 7 × 7 sector window at two world units per sample before running AI and spawning.
Refresh it when the player changes sectors, outlets drift or the thermal field changes.
For each habitat distribute its expected groups across the samples it occupies in the
window. Each new sector draws a Poisson count for its share. Positions are random within
those samples. Overlapping footprints use the first source covering each sample. Missing
habitats give no local spawns. Clearance, terrain and the entity limit can reduce actual
counts. Loose swarm members must start in the same habitat as their leader. Connected
colonies still count as a single encounter. Refreshing the map never rerolls a sector.

[Auto-Evo](auto_evo.md#bacterial-foraging) uses the same census shares, group conversion
and area weighting to estimate competition in the water cells draw from. It uses nominal
source areas where the stage has an actual map. The two calculations use different
sample sizes. A spawn sector is 120 × 120 and a shared water sample is 95 × 95.

Every active physical source supplies a footprint. Use the live discharge radius at its
fixed or saved drifting position, with a minimum of one grid sample per outlet.
Beyond the cloud grid, compute unvisited outlets from the same seed without seeding clouds
or changing their saved state. Abstract inputs and inactive spring alternatives have
no separate footprint. A shared chimney field also uses
the wall-adjusted mouths and the complete current-bent thermal signature, with a minimum
core of 1% of a reference field before wall clipping. Wider footprints spread the same
number of groups over more water. Chemical doses and evolutionary areas are unchanged.

## Resident movement

[Microbe AI](../../../src/microbe_stage/systems/MicrobeAISystem.cs) uses the same
area-weighted population shares as spawning. A physical habitat is primary if its share
is strictly larger than every other share, including open water. Ties, missing census
data and open-water dominance leave movement unchanged.

AI-controlled microbes remember the last outlet they visited in their primary habitat.
They can forage within it. Near the edge they check the next two grid samples along both
their thrust and their intended heading and steer inward if either would take them out.
Predator defence, flee signals, radiation avoidance and harmful sulfide take priority.
After a threat or displacement, a moving cell steers back while the outlet is still mapped.
Saving the outlet tile lets residents follow drifting sources. Cells in older saves learn
their home on the next visit. Resting cells stay still, and currents can still carry cells
out of the habitat. Colony leaders make the decision for the group.

The [resident tests](../../../test/microbe_stage.tests/SulfideSourceTests.cs) use seed 101
to check an ordinary call across a coastal outlet boundary, predator and sulfide escape,
flee signals, return after drift and save continuity. They check movement decisions.
How long fast swimmers stay in small outlets under strong currents remains unmeasured.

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
- For shared outlets, `OutletVariants` assigns visual variants to the local census. Each
  variant may occur in at most one definition. The vent shader has four variants. Black
  smokers and diffuse vents have their own communities, while white smokers and alkaline
  vents share the alkaline community. Unassigned variants use the relative `SourcesPerScreen`
  counts of untagged chimney sources. Ordinary sources use their JSON key directly.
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
