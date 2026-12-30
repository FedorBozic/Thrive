# Environmental graphics

The microscopic-depth work through `2d9350d27` is already part of the consolidated branch. Preserve
the shared optics, day/night transitions, chemistry-driven pigmentation, iron precipitation,
particle layers, current motion, depth of field, zoom and quality settings when extending a biome.

## What is physical

- [Vent geology](../../../src/microbe_stage/VentGeology.cs) supplies height and exposed surfaces.
  [Walls](../../../src/microbe_stage/VentWalls.cs) stream collision geometry around the player.
  Verify channels, contact normals, camera motion and terrain transitions together. Deep fissures,
  refraction and mineral clouds are visual cues. Chimneys also heat the swimming layer in both
  views. A visible plume alone gives no chemical credit.
- Ice uses fractured 3D formations, brine and bubble inclusions, internal optical effects, filtered
  illumination and open channels. Check both direct view and light projected through the water.
- [Tide pools](#tide-pool-maze) have solid banks at swimming depth. A second layer of rock arches
  over open channels. The roof fades above the camera target and leaves the collision cut unchanged.
- [Mats](../../../src/microbe_stage/VentMicrobialMats.cs) and [hanging gardens](../../../src/microbe_stage/VentGardens.cs)
  draw on eligible patch residents. Cell colours and shapes, EPS, towers, turf, flexible streamers
  and curtains are scenery. Exclude those instances from simulated individuals, consumption, AI and
  secondary population counts. An empty community can be correct. Record any forced eligibility in previews.

## Tide pool maze

[TidePoolGeology](../../../src/microbe_stage/TidePoolGeology.cs) uses the patch's dynamic data seed.
Ordinary basins lie on a rotated drainage grid with 100-unit spacing. Each centre can move by
about 14 units on each axis before the banks warp. Oriented bowls with radii of 7–36 units
overlap asymmetric hollows. The starting bowl stays between 18 and 23. Every group of nine
has a spanning tree and a crossing to each neighbouring group. The main channels bend twice.
Their nominal throats are 29–36 units wide, up from 11–17. Optional shortcuts narrow to
20–24.5 units. Blind fissures taper from 18 to 8 units and can end in a pocket. Local warping,
erosion and the clipped triangles change the actual clearance, especially on tight bends.

Each 900 × 600 region expands one existing basin into a lagoon. The largest carve spans
about 427 × 240 units, 1.5 times the width and height of a fully zoomed-out 16∶9 view.
Inlets and overlapping pools can extend the water beyond those axes. The same patch has
the same banks at every zoom, resolution and quality. The player camera limit is unchanged.

[TidePoolRocks](../../../src/microbe_stage/TidePoolRocks.cs) subdivides the same four-unit triangles
used for Jolt into one-unit facets. The wet mineral line follows the swimming cut. A continuous
rock bed slopes down into each pool. A second layer of triangles roofs selected channels. An arch
casts a shadow and fades in the centre as the camera approaches. Swimming remains on the existing
XZ plane. Exposed edges and outward normals come from the clipped banks only. Equal clipped
profiles share Jolt hulls within a simulation. No change to vent heights, heat or chimneys.

### Clearance for larger swimmers

Widening the channels at the old 76-unit spacing merged neighbouring pools. Rock covered
27–31% of the sampled area on three seeds. Increasing the spacing retained more dividers
and lengthened the bends. The same seed now places banks and lagoons at different positions.
Dead ends can still exclude large cells.

Use a radius-eight disc as a provisional large-cell footprint. The Godot test floods a
four-unit grid using distances to the streamed exposed edges. It reserves clearance between
successive points and reaches the nearest grid point to each of 36 basin centres on terrain
seeds 1, 101 and 7600486686816729012. A separate two-unit survey of the clipped contours
added seeds 1000–1020. It reached all 864 sampled centres and measured 41–47% rock in
the 1,000-unit square around the origin. Other seeds and routes may have tighter bends.

On world seed 2404 a radius-ten Jolt cylinder travelled 221 units from the origin through a
covered bend and on to (5, 140). A radius-eight cylinder travelled 111 units along a shortcut
from (−13, −141) to (59, −75). The smallest recorded gaps from the body to the bank were
1.20 and 0.21 units respectively. The test steers each body directly. Check turning and AI
navigation again with actual eukaryotic shapes and colonies. A ray along a section seam can
miss the leading face of a Jolt hull. Tests compare the exposed contour with rays just to either
side and push a finite cylinder into the bank along the seam.

Local `reports/lab/tidepool-passages/compare.html` replays both trajectories and compares
19 pairs of Godot views against `d5919100a`. The observer paused the stage, moved the camera
and aligned the water clock. Sasrogon patch 8 starts with *Primum thrivium* #1 at 100 cells/µL.
The 500 Myr preview switched control to *Conium eralonea* #34 among 20 genuine residents
totalling 10,199.87 cells/µL. No changes to eligibility, density or pigment. Low keeps the same
layout at 75% scale without blur, distortion, background particles or bloom post-processing.

Whole-view GPU ms before → after, fresh start at 1600 × 900, Godot 4.8 .NET Forward+,
RX 7800 XT. Each value is the median of four 41-frame medians after 13 warm-up frames.
High includes both blur viewports. Separate runs at the same coordinates now see different
amounts of rock and water. The former pinch at (−80.25, 26) is now on land.

| Height and view | High | Low |
| --- | --- | --- |
| 12 · Former pinch | 0.920 → 0.949 | 0.292 → 0.356 |
| 17 · Covered bend | 1.007 → 1.059 | 0.339 → 0.412 |
| 33 · Starting pool | 1.146 → 1.119 | 0.477 → 0.485 |
| 80 · Starting maze | 1.251 → 1.285 | 0.632 → 0.631 |

### Foam around receding breakers

Starting with the [heavier breakers](#heavier-breakers-and-whitewater), the
[backwash](../../../shaders/TidePoolSurf.gdshaderinc) now follows the banks on all
presets. Four samples of the swimming cut give the local bank direction. Foam draws
away from the ledge and turns along it, curling into eddies that drift with the wash.
Rotating the finest bubbles with the larger patches stretched them into smooth
streaks. They now drift separately as the dense foam breaks into thin strands.

Open water clears first. The last strands at a bank fade out by ten seconds after
local impact, up from 6.8. The bed keeps the previous wave for three extra seconds
before selecting the next one. The crest and spray still use the original clock so
the next wave can enter a wide view on time. Swimming currents, collision and the
timing and strength of the impact are unchanged.

Local `reports/lab/tidepool-eddies/compare.html` has 165 matched pairs with the same
seed, scenes and presets as the heavy surf comparison below. `eddies.mp4` follows
three waves for 13 seconds each. `pair.mp4` shows the previous wash on the left and
the new one on the right. Check the exposed rock tips on the right of the starting
pool and the shallow pocket along the south bank. Gameplay was paused for capture.

In the first shot, bright pixels covered 4.01% → 9.25% of the frame at +4 s and
0.29% → 3.91% at +5.5 s. These half-second averages use the brightness threshold
below and include reflections. Check visibility of moving cells near the ledges.

Whole-view GPU ms, heavy surf → longer backwash. Same hardware, viewports and
sampling method as below. Times are relative to nominal arrival at the camera.

| Preset and view | Backwash +2.36 s | Late foam +6.45 s |
| --- | --- | --- |
| High · Starting pool 33 | 1.185 → 1.194 | 1.128 → 1.140 |
| High · Maze 80 | 1.468 → 1.506 | 1.398 → 1.423 |
| High · Lagoon 80 | 1.021 → 1.021 | 0.951 → 0.971 |
| Low · Starting pool 33 | 0.501 → 0.506 | 0.464 → 0.472 |
| Low · Maze 80 | 0.740 → 0.747 | 0.678 → 0.704 |
| Low · Lagoon 80 | 0.463 → 0.464 | 0.435 → 0.454 |

### Heavier breakers and whitewater

The comparison starts at `2c2858a723`. In the [overhead reference at 4:50–5:10](https://www.youtube.com/watch?v=osbLac3to2g&t=290s),
water surges around the outcrop, pours back down the faces and leaves webs of foam
between clear pockets. [TidePoolSurf](../../../shaders/TidePoolSurf.gdshaderinc) now
varies arrival and strength along the front and between waves. The stronger sections
overtop more stone and drive clusters of [spray](../../../shaders/TidePoolSpray.gdshader).
The [3D crest](../../../shaders/TidePoolBreaker.gdshader) on High and Very High rises
higher, broadens and pitches further forward. It becomes more transparent near the
player. Other presets retain the flat crest and share the new wash, spray and runoff.

The first pass used local impact time for both foam motion and coverage. Small
differences in arrival stretched the foam into streaks across the ledges. The wash
now moves on the surface clock, slows down and draws back near the shore. Local
impact controls when the foam appears and clears. In this pass foam lingered around
banks for nearly seven seconds. The quiet palette and reflections, nominal wave speed and
interval, swimming plane, currents, collision and resource budgets are unchanged.

Local `reports/lab/tidepool-whitewater/compare.html` has 165 matched pairs. The
observer used seed 2404, Sasrogon patch 8, with the fresh start, midnight and
500 Myr community described under [Overcast tide pool palette](#overcast-tide-pool-palette).
It repeated the daytime comparison on Low. The stage was paused and the bed, crest
and spray clocks aligned. Other layers could drift. `whitewater.mp4` shows three
waves at heights 33, 16 and 80 on High. Each cut resets the clock to a different
breaker. `pair.mp4` puts the previous surf on the left and the experiment on the right.

In the first shot the peak share of bright pixels rose from 6.2% to 23.8%. It stayed
above 10% for 3.1 seconds. This counts highlights as well as foam, using luma of at
least 180 out of 255 after area averaging each frame to 320 × 180. Check whether the
longer wash makes approaching cells hard to follow during active play at close zoom.

Whole-view GPU ms, previous → heavy surf at 1600 × 900, Godot 4.8 .NET Forward+,
RX 7800 XT. Each entry is the median of four interleaved 41-frame medians after
13 warm-up frames. Samples are relative to nominal arrival at the camera. High includes
both blur viewports. Low runs at 75% scale. Timings exclude tile generation.

| Preset and view | Calm −5 s | Crest +0.15 s | Backwash +2.36 s |
| --- | --- | --- | --- |
| High · Starting pool 33 | 1.029 → 1.029 | 1.140 → 1.172 | 1.128 → 1.149 |
| High · Maze 80 | 1.342 → 1.342 | 1.449 → 1.501 | 1.449 → 1.490 |
| High · Lagoon 80 | 0.899 → 0.903 | 0.981 → 1.038 | 0.956 → 1.010 |
| Low · Starting pool 33 | 0.394 → 0.396 | 0.444 → 0.454 | 0.460 → 0.472 |
| Low · Maze 80 | 0.563 → 0.564 | 0.627 → 0.652 | 0.651 → 0.678 |
| Low · Lagoon 80 | 0.380 → 0.380 | 0.411 → 0.438 | 0.406 → 0.445 |

### Reflections on the ripples

Starting from the overcast palette at `9429063bfd`, [TidePoolRock](../../../shaders/TidePoolRock.gdshader)
uses ripple slope and viewing angle to reflect more of the sky and the dark bank on
tilted water. Flatter patches still show the mineral colours. Raising the reflection
across the whole surface dulled the ochre shallows. The selected version keeps glare
low around the player and under arches. It reuses the existing surface samples and
leaves the bed, wet rock, breaker and foam colours unchanged.

Local `reports/lab/tidepool-reflections/compare.html` compares the previous palette,
Ripple highlights (selected) and Broad sheen in 60 matched views. The observer used
the fresh start, midnight and 500 Myr cases below on High and repeated daytime on Low.
It paused gameplay and aligned the water clocks. Other background layers could drift.
`pair.mp4` shows the previous version on the left and the new one on the right.
`ripples.mp4` shows the new version at heights 33, 16 and 80 on High.

Repeating the GPU comparison below, the starting pool at height 33 on High took
1.027 → 1.026 ms in calm water and 1.134 → 1.134 ms at the crest. On Low the same
views took 0.404 → 0.406 ms and 0.452 → 0.452 ms. The close view on Low varied
between runs. Check for distracting flashes during longer swims with the camera
following a moving player.

### Overcast tide pool palette

The colour experiment starts from the 3D breaker at `903b17c00c`.
[TidePoolRock](../../../shaders/TidePoolRock.gdshader) uses the existing grain and seams
to colour the exposed crowns ash grey, the wet band dark plum and the shallows ochre
and olive. The colours fade towards slate with depth and distance from the bank. The
first pass left yellow and green patches equally strong across the open lagoon, which
made the bed compete with the surface when zoomed out. No algae or scenery were added.

Clear water shows 2.5–9.5% of the moving backdrop in daylight outside arch shadows.
At night this rises to 8.5–20.5% and the amber rim cools to keep the channels visible.
Blooms and precipitated iron still obscure the bed. The [surf](../../../shaders/TidePoolSurf.gdshaderinc),
[raised crest](../../../shaders/TidePoolBreaker.gdshader) and [spray](../../../shaders/TidePoolSpray.gdshader)
share the same grey-blue reflections, dark wash and ivory foam. Wave timing, geometry,
the swimming cut and other biomes are unchanged.

Local `reports/lab/tidepool-palette/compare.html` compares the original, Overcast
(selected) and Brighter shallows in 60 matched views. The observer paused gameplay
and aligned the bed, breaker and spray clocks for calm, crest, wash and runoff.
Other layers could still drift. `palette.mp4` shows High at heights 33, 16 and 80.
Each cut restarts the wave. The middle shot follows the south bank.

Seed 2404, Sasrogon patch 8, started with *Primum thrivium* #1 at 100 cells/µL.
The midnight view set the day fraction to zero. The 500 Myr view controlled
*Conium eralonea* #34 among 20 residents totalling 10,199.87 cells/µL. The pink
bloom comes from the saved community with no changes to eligibility, pigment or density.

Whole-view GPU ms, original → Overcast, fresh start at 1600 × 900 on an RX 7800 XT
with Godot 4.8 .NET Forward+. The observer swapped shaders in the same scene. Each
value is the median of four interleaved 41-frame medians after 13 warm-up frames.
Calm samples −5 s and crest +0.15 s from nominal arrival. High includes both blur
viewports. Low runs at 75% scale with the flat breaker. Timings exclude tile generation.

| Camera | High calm | High crest | Low calm | Low crest |
| --- | --- | --- | --- | --- |
| 14 · Starting pool | 0.842 → 0.849 | 0.961 → 0.975 | 0.267 → 0.270 | 0.294 → 0.302 |
| 33 · Starting pool | 1.051 → 1.063 | 1.167 → 1.177 | 0.422 → 0.430 | 0.472 → 0.478 |
| 80 · Starting maze | 1.245 → 1.261 | 1.363 → 1.381 | 0.583 → 0.593 | 0.650 → 0.665 |
| 80 · Lagoon centre | 0.890 → 0.898 | 0.968 → 0.975 | 0.406 → 0.410 | 0.436 → 0.440 |

Check whether the darker covered bends remain easy to navigate at night during a
longer swim. Static views show the rim but give little sense of speed or reaction time.

### Clearer water and reflected sky

[TidePoolRock](../../../shaders/TidePoolRock.gdshader) shows the bed through flatter
water and reflects blue sky or the bank on steeper ripples. The bed draws over the ocean
backdrop. In this earlier version the backdrop contributed 6–17% in clear water depending on
depth, down from 24–41%. The remaining blue scatter follows the light lost along the
path to the bed. Blooms and precipitated iron bring the suspended layer back into view.
The swimming cut, bed elevations, surface queries and wave timing are unchanged.

Local `reports/lab/tidepool-sheen/compare.html` has 54 matched trios across calm water,
the crest and runoff. The original includes the larger breaker and spray. Blue sheen was
the selected version. Near-clear is a preview with even less tint, which made some
shallow routes harder to distinguish from exposed stone at full zoom. Check readability
while swimming through unfamiliar narrow passages. `sheen.mp4` shows the selected
version at heights 15, 33 and 80. The observer paused gameplay, moved the camera and
set the bed and spray clocks together. Other background layers continued to drift.

The fresh start used seed 2404, Sasrogon patch 8, *Primum thrivium* #1 at 100 cells/µL.
The 500 Myr view controlled *Conium eralonea* #34 among 20 genuine residents totalling
10,199.87 cells/µL. The midnight run set the day fraction to zero. No changes to
eligibility, density or pigment. Low uses the same shader at 75% scale without blur,
distortion, background particles or bloom post-processing.

Whole-view GPU ms, original → blue sheen, fresh start at 1600 × 900 on an RX 7800 XT,
Godot 4.8 .NET Forward+. Each value is the median of four interleaved 41-frame medians
after 13 warm-up frames, including both blur viewports on High. Calm samples −5 s
and crest +0.52 s from nominal arrival at the camera. Differences were small relative
to run-to-run variation.

| Camera | High calm | High crest | Low calm | Low crest |
| --- | --- | --- | --- | --- |
| 14 · Starting pool | 0.844 → 0.847 | 0.894 → 0.898 | 0.263 → 0.263 | 0.294 → 0.297 |
| 33 · Starting pool | 1.092 → 1.096 | 1.198 → 1.197 | 0.447 → 0.449 | 0.514 → 0.515 |
| 80 · Starting maze | 1.246 → 1.252 | 1.360 → 1.344 | 0.574 → 0.573 | 0.648 → 0.652 |
| 80 · Lagoon centre | 0.945 → 0.943 | 0.981 → 0.976 | 0.425 → 0.426 | 0.457 → 0.458 |

### Curling breaker on High and Very High

The experiment on `codex/tidepool-3d-breakers` (base `6de1175ccf`) gives the incoming wave a
[moving mesh](../../../shaders/TidePoolBreaker.gdshader). The vertex shader bends one strip
across the view. Four cubic curves describe the back, overhanging lip, hollow and trough.
The lip pitches forward as it approaches a bank. The sheet writes depth behind the cells
and ahead of the bed, with the spray above it. The bed still draws the shadow, wash and
runoff. The bank texture now carries the roof in its second channel so the crest fades
in covered passages. Other presets, including Custom, retain the previous surf and spray.

The first pass used the fine arrival noise to displace the mesh and produced sharp spikes.
Filtering arrival over seven world units and letting the foam break up at a finer scale
keeps the crest together. The spray still uses the local impact time, so some droplets
can lead or trail the visible edge. The water clock, swimming cut, Jolt, currents and
resource budgets are unchanged. This is a visual surface with no fluid simulation.
The Godot tests check live preset changes, camera movement, lighting, draw order,
unloading on a biome change and both channels of the streamed mask.

Local `reports/lab/tidepool-3d/compare.html` pairs 144 Godot captures at nine wave phases.
It includes `breakers.mp4` at normal speed and an oblique inspection of the same vertex
displacement with grid shading and a cut through the crest. The observer paused gameplay,
moved the camera and aligned the bed, crest and spray clocks. The video resets the clock
at each cut. The middle shot pans along the south bank. The fresh start used seed 2404,
Sasrogon patch 8, *Primum thrivium* #1 at 100 cells/µL. The midnight diagnostic set the day
fraction to zero. The 500 Myr view controlled *Conium eralonea* #34 among 20 residents
totalling 10,199.87 cells/µL. No changes to population, eligibility or pigment.

Whole-view GPU ms, previous → experiment, fresh start at 1600 × 900 on the RX 7800 XT,
Godot 4.8 .NET Forward+. The observer alternated the previous bed shader with the mesh
hidden and the new rendering in the same scene. Each entry is the median of four 41-frame
medians after 13 warm-up frames. Calm samples −5 s and crest +0.15 s relative to nominal
arrival at the camera. High includes both blur viewports. Low runs at 75% scale without
blur, distortion, background particles or bloom. Timings exclude tile generation.

| Height and view | High calm | High crest | Low calm | Low crest |
| --- | --- | --- | --- | --- |
| 14 · Starting pool | 0.825 → 0.829 | 0.871 → 0.957 | 0.268 → 0.267 | 0.295 → 0.294 |
| 33 · Starting pool | 1.012 → 1.014 | 1.081 → 1.121 | 0.394 → 0.394 | 0.444 → 0.441 |
| 80 · Starting maze | 1.200 → 1.207 | 1.299 → 1.324 | 0.560 → 0.556 | 0.628 → 0.629 |
| 80 · Lagoon centre | 0.845 → 0.849 | 0.889 → 0.918 | 0.350 → 0.349 | 0.380 → 0.382 |

Check whether the crest obscures approaching cells during longer swims, especially at
close zoom where the moving sheet covers the most pixels. Measure on slower GPUs too.

### Occasional breakers, spray and runoff

[TidePoolSurf](../../../shaders/TidePoolSurf.gdshaderinc) carries a crest towards the
southeast at 36 units per second. A fixed spot sees one roughly every 16–24 seconds at
the default background speed. Arrival follows world position across tiles and zoom levels.
The bank mask upstream weakens the wave behind ridges. Local height and slope determine
which faces it overtops. As the crest passes, the upper stone clears first. Highlights run
towards lower elevations and the edge, where the remaining water spreads into a broken
arc of foam. The wash usually clears within five seconds.

The larger breaker raises the nominal run-up from 6.8 to 8.5 units, widens the lip
and deepens the trough. [TidePoolSpray](../../../shaders/TidePoolSpray.gdshader) shares
the local arrival time with the bed shader. Spray bursts on the exposed side of a bank.
Fine droplets disperse into mist. Heavier drops follow parabolic arcs and turn into
expanding rings on landing. The rings use the water plane's depth to stop at rock.

Each streamed shore tile builds one batch of quads from intersections with the swimming
cut. The tile checks the roof at launch and checks the bank and roof halfway along each
flight and at its endpoint. These are discrete samples. A drop can clear a sliver of
rock between samples. The Godot test checks shoreline launch positions, water landings
and repeatability after streaming. The GPU animates the batch without per-drop entities.

The bed shader estimates drainage from height and distance to the swimming cut. It
stores no fluid. The physical shore, attachment queries, Jolt, currents and dissolved
resources are unchanged. Surf fades under the tunnel roof and glare eases around the
camera target. Low retains spray and rings at 75% render scale without blur, distortion,
background particles or bloom.

Local `reports/lab/tidepool-spray/compare.html` compares the previous breaker and the
larger crest at the same instant, with eight more phases per camera. `spray.mp4` shows
the starting pool, the south ridge and full zoom at normal speed. The observer froze
the stage and set the camera and shader clock for matched views. The clock resets
between angles. A separate run sampled the ordinary shader clock.

The fresh run used seed 2404, Sasrogon patch 8, *Primum thrivium* #1 at 100 cells/µL.
For the 500 Myr view the observer switched control to *Conium eralonea* #34, the most
abundant of 20 genuine residents totalling 10,199.87 cells/µL. The midnight view set
the day fraction to zero. Neither run changed eligibility, populations or pigment.

Whole-view GPU ms at 1600 × 900 on the RX 7800 XT with Godot 4.8 .NET Forward+.
Each entry is the median of four interleaved 41-frame medians after 13 warm-up frames,
including both blur viewports on High. Previous and larger crests both sample +0.52 s
relative to nominal arrival at the camera. The previous material hides the spray batch.
Quiet samples −4 s and returning drops sample +1.54 s. A wide view spans several phases.
The comparison measures rendering and excludes tile construction.

| Camera height and position | Quality | Previous crest | Quiet | Larger crest | Returning drops |
| --- | --- | --- | --- | --- | --- |
| 14 · Starting pool | High | 0.891 | 0.856 | 0.906 | 0.921 |
| 14 · Starting pool | Low | 0.289 | 0.265 | 0.297 | 0.310 |
| 33 · Starting pool | High | 1.158 | 1.092 | 1.201 | 1.231 |
| 33 · Starting pool | Low | 0.483 | 0.446 | 0.517 | 0.538 |
| 80 · Starting maze | High | 1.303 | 1.239 | 1.341 | 1.363 |
| 80 · Starting maze | Low | 0.601 | 0.572 | 0.646 | 0.661 |
| 22 · South ridge | High | 1.029 | 0.988 | 1.067 | 1.084 |
| 22 · South ridge | Low | 0.368 | 0.335 | 0.384 | 0.399 |

#### Earlier breaker without spray

Local `reports/lab/tidepool-breakers/compare.html` compares 34 sets of views against
`40b586a5c`. Each set has a prior frame and nine phases of the same breaker. The observer
paused the stage, moved the camera and controlled the shader clock to align the phases.
`breakers.mp4` replays the wave at normal speed from heights 33, 16 and 80. The three
views reset the clock between cuts. A separate run sampled the ordinary shader clock.
At seed 2404, patch 8, *Primum thrivium* #1 starts at 100 cells/µL. The 500 Myr preview
controlled *Conium eralonea* #34 among 20 genuine residents totalling 10,199.87 cells/µL.
The night preview set the clock to midnight. No eligibility, population or pigment overrides.

Median whole-view GPU ms at 1600 × 900, Godot 4.8 .NET Forward+, RX 7800 XT, fresh start.
High includes both blur viewports. At each camera the observer interleaved four runs of
each material or phase. Each entry is the median of four 41-frame medians after 13 warm-up
frames. Crest and runoff sample 0.45 s and 2.15 s after nominal arrival at the view centre.
A wide view can contain both. Individual frames can take longer.

| Camera height and position | Quality | Before | Quiet | Crest | Runoff |
| --- | --- | --- | --- | --- | --- |
| 14 · Starting pool | High | 0.831 | 0.837 | 0.877 | 0.871 |
| 14 · Starting pool | Low | 0.262 | 0.264 | 0.290 | 0.287 |
| 33 · Starting pool | High | 1.059 | 1.075 | 1.146 | 1.162 |
| 33 · Starting pool | Low | 0.392 | 0.423 | 0.470 | 0.483 |
| 80 · Starting maze | High | 1.281 | 1.301 | 1.364 | 1.381 |
| 80 · Starting maze | Low | 0.586 | 0.597 | 0.648 | 0.662 |
| 22 · South ridge | High | 0.963 | 0.976 | 1.023 | 1.049 |
| 22 · South ridge | Low | 0.324 | 0.330 | 0.364 | 0.382 |

Check whether the cadence suits longer swims and whether the briefly washed ledges can
be mistaken for new routes, especially in narrow crevices.

### Moving water surface

[TidePoolRock](../../../shaders/TidePoolRock.gdshader) projects ripples onto the swimming
plane along the camera ray. The shafts and softer caustics still follow the uneven floor.
Crossing wave fronts reflect an approximate sky and sun. Two samples of the streamed bank
mask along the reflected ray stand in for the lip and higher ridge. These are silhouettes.
There is no second scene render or reflection of individual cells. Glare eases towards the
camera target and under arches. The material draws behind the microbes, so surface motion
leaves their outlines and contents in focus.

Foam follows the wet side of the same cut as the banks. Four samples around a ledge estimate
how much room waves have to build. This limits the wash in narrow passages.
The Godot focus test checks that the reflection map and its origin follow a camera move across
tiles after disabling blur. No change to Jolt, attachments, currents or the water budget.

Local `reports/lab/tidepool-surface/compare.html` has 87 pairs against the wet stone phase
at `d958bdc23`. The 15-second `tide-pool.mp4` shows animated water over a paused stage at
heights 15, 9 and 33. Seed 2404, Sasrogon patch 8, starts with *Primum thrivium* #1 at
100 cells/µL. The 500 Myr preview controls *Conium eralonea* #34 among 20 resident species
totalling 10,199.87 cells/µL. The preview moved the camera, set the clock for midnight and
used height 165 for a survey. Eligibility, density and pigment stayed intact. Low retains
ripples, reflections and foam at 75% scale with background particles, distortion, blur and
bloom post-processing off.

Median whole-view GPU ms on the fresh start, Godot 4.8 .NET Forward+, RX 7800 XT, 1600 × 900.
At each camera position the observer switched between the previous and new shaders in the
same scene, twice in order A, B, B, A. Each entry takes the median of four 41-frame medians
after 18 warm-up frames per switch. High includes the two blur viewports.

| Camera height and position | High before | High surface | Low before | Low surface |
| --- | --- | --- | --- | --- |
| 14 · Starting pool | 0.823 | 0.861 | 0.246 | 0.329 |
| 33 · Starting pool | 1.061 | 1.122 | 0.409 | 0.523 |
| 80 · Starting maze | 1.173 | 1.286 | 0.533 | 0.674 |
| 80 · Lagoon centre | 0.852 | 0.922 | 0.356 | 0.485 |
| 9 · Waterline | 0.797 | 0.822 | 0.227 | 0.302 |

Low varied more between runs. At height 80 the new shader's four Low medians ranged from
0.555 to 0.783 ms. A separate 500 Myr run at the same position took 1.905 ms on High and
0.911 ms on Low. The fresh debug stage still spent 38 ms updating the background for an
instant jump from height 33 to 80. Check the cost and stability of highlights on slower GPUs.

### Wet rock surfaces

[TidePoolRock](../../../shaders/TidePoolRock.gdshader) samples the existing
`Terrain_02_Normals.png` on three axes at two scales. The rock's diffuse light follows the
fine pits. A smoother film reflects a bright patch of sky and a dimmer band of water at the
horizon. The shader estimates both from the viewing angle, light direction and surface normal.
These are local lighting approximations. They do not reflect individual cells or other meshes.
Water darkens low ledges and collects on upward faces. Fissures, shelter from neighbouring
crests and the cutaway over a swimmer reduce the reflection. Distant highlights broaden as
the pits become smaller than a pixel.

Large slabs now have a curved shoulder between the cap and the chipped edge. At the origin
at height 80, the streamed outcrops including the margin had 113,322 vertices and 194,828
triangles. The tallest reached 15.10 units above the water. All vertices and triangle centres
sampled on the solid side of the swimming cut, including the projected centres for this
camera. Neither the Jolt shapes nor the exposed edges and bed attachment queries changed.

Local `reports/lab/tidepool-wet/compare.html` compares 82 pairs of Godot captures against
the first outcrops, including the south ridge at height 22 and a close view at XZ (39, 2)
at height 8. Four separate oblique views inspect the mesh with an opaque bed. The matched
views use the frozen stage, seed 2404, patch 8. The fresh start has *Primum thrivium* #1 at
100 cells/µL. The 500 Myr preview controls resident *Conium eralonea* #34 among 20 species
at 10,199.87 cells/µL. The observer moved the camera, set midnight for the night diagnostic
and exceeded the gameplay limit for the survey at 165. It left eligibility, population,
stocks and pigment unchanged. Low keeps the same geometry and normal maps at 75% scale,
without background particles, distortion, blur or bloom post-processing.

Median whole-view GPU ms over 41 frozen frames including the active blur viewports, Godot
4.8 .NET Forward+, RX 7800 XT, 1600 × 900. The left column of timings is the preceding run.

| Height | Fresh previous High / Low | Fresh wet High / Low | 500 Myr wet High / Low |
| --- | --- | --- | --- |
| 7 | 0.728 / 0.286 | 0.807 / 0.316 | 0.939 / 0.364 |
| 14 | 0.746 / 0.308 | 0.826 / 0.351 | 1.121 / 0.464 |
| 33 | 0.916 / 0.438 | 1.119 / 0.610 | 1.402 / 0.716 |
| 80 | 1.008 / 0.403 | 1.302 / 0.680 | 1.914 / 0.828 |

At the south ridge the fresh view took 0.961 / 0.455 ms, up from 0.801 / 0.352 ms.
The fresh lagoon centre at 80 took 0.852 / 0.422 ms. The fresh debug background update
took about 39 ms for a single jump from height 33 to 80. Timings vary between runs.
Check moving highlights and frame pacing on slower GPUs.

### Raised outcrops

The exposed rock has a second draw surface on each occupied 64-unit tile. The patch seed
locates tilted slabs and smaller chips along the same folded strata. Their feet sink into the
bank. Each large slab has an inclined cap, broken bevel, recessed seam, projecting lip and
steep walls. A small chip omits the seam and lip. The tile containing the centre owns the
whole model. Neighbouring crests contribute to the bed's short shadows across tile boundaries.
The shader projects mineral grain along all three axes. It shows a little of the southern faces
from the overhead camera, limiting the displacement as the shoreline approaches. The existing
triangle samples also mask suspended debris over dry rock, including when blur is enabled.

These meshes are scenery. Swimming collisions, exposed edges, attachment queries, the water
level and the playable camera are unchanged. In the first outcrop pass at the origin at
height 80 the loaded tiles, including the streaming margin, held 102,654 outcrop vertices
and 173,492 triangles. The highest point was 15.43 units above the water. All vertices and
triangle centres sampled as solid, as did the projected centres in this view. The Godot tests unload and
regenerate a tile and compare its vertices. The projection check covers this camera and seed.

Local `reports/lab/tidepool-outcrops/compare.html` pairs 74 Godot views with the previous
banks. The two additional fresh views show the east slabs at XZ (31, 0) at height 19 and
the south ridge at (0, 26) at 22. Four separate oblique inspections show the same meshes
with ordinary orthographic projection, an opaque bed and no stage overlays. They are excluded
from the timings. Matched gameplay captures use seed 2404, patch 8, with *Primum thrivium* #1
at 100 cells/µL or the 500 Myr community of 20 species at 10,199.87 cells/µL. The observer
controlled resident *Conium eralonea* #34 in that community. It changed no population, stocks,
pigment or eligibility. Cameras moved over a frozen stage. The survey uses height 165 and
the night view sets the clock to midnight. Low retains all meshes, wet highlights, short
shadows and the roof cutaway at 75% scale without background particles, distortion, blur
or bloom post-processing.

Whole-view GPU medians in ms over 41 frozen frames including active blur viewports,
Godot 4.8 .NET Forward+, RX 7800 XT, 1600 × 900.

| Height | Fresh High / Low | 500 Myr High / Low |
| --- | --- | --- |
| 7 | 0.728 / 0.286 | 0.987 / 0.334 |
| 14 | 0.746 / 0.308 | 1.273 / 0.391 |
| 33 | 0.916 / 0.438 | 1.306 / 0.565 |
| 80 | 1.008 / 0.403 | 1.761 / 0.734 |

The fresh lagoon centre at height 80 cost 0.768 / 0.374 ms on High / Low. A single jump
from height 33 to 80 took 44–45 ms in the fresh debug background update, including new mesh
generation. Splitting coarse sampling across workers brought that to 35–40 ms in a repeat,
versus 26–28 ms before outcrops. Rapid zoom can still hitch. The repeat also checked the
uploaded debris mask against the CPU image. All eight camera positions on both presets
matched byte for byte. GPU timings varied between runs, reaching 1.016 / 0.637 ms at 80.

### Submerged bed and dry banks

The swimming cut still supplies the shoreline. `TidePoolGeology.RockElevation` gives the mesh
and bed attachments a common seeded height profile. Three scales of rock relief continue across
the saturated interior of a lagoon. Away from shore the floor is 3.2–10 units below swimming
level. The base ledges can rise 7.9 units above it before outcrops. The shader limits projected relief near
contact to keep narrow routes readable. This leaves XZ controls and wall attachment unchanged.

Lighting each triangle separately exposed a square grid in close views. Each tile samples
extra rows of coarse cells on every side and derives smooth normals, local shading and
short shadows from the same neighbouring heights. Godot tests compare shared vertices on
opposite sides of a tile boundary and check attachment depths across the bed. The material
adds fine grain to the interpolated normals. Caustics follow the floor and fade under arches.
Dry rock takes direct sun and skylight above a dark wet band. The backdrop still supplies
water colour and suspended pigment behind the submerged mesh.

Local `reports/lab/tidepool-rock-bed/compare.html` has 64 matched before/after pairs for
seed 2404, including XZ (21, −2) at height 9 for the waterline and (0, −2) at 10 for the floor.
The earlier maze's camera and resident setup below applies. Fresh views use *Primum thrivium*.
The 500 Myr bloom uses *Conium eralonea* #34 and the other residents of patch 8. No forced
population or pigment. The survey overrides camera height and the night view sets midnight.
Low retains the relief, shadows, caustics and waterline at 75% render scale without the blur
passes, background particles, background distortion or bloom post-processing.

New whole-view GPU medians in ms, Godot 4.8 .NET Forward+, RX 7800 XT, 1600 × 900,
41 frozen frames per view including active blur viewports.

| Height | Fresh High / Low | 500 Myr High / Low |
| --- | --- | --- |
| 7 | 0.700 / 0.267 | 1.159 / 0.326 |
| 14 | 0.737 / 0.290 | 1.178 / 0.402 |
| 33 | 0.800 / 0.319 | 1.226 / 0.445 |
| 80 | 0.843 / 0.370 | 1.371 / 0.586 |

The fresh lagoon centre at height 80 took 0.710 / 0.322 ms. The previous surface measured
1.141 / 0.339 ms at the starting pool at height 80 in the comparison run, versus 0.793 / 0.335
in the earlier run below. Timings vary between runs. A single jump from height 33 to 80
spent 26–28 ms in the background update in debug builds, including new mesh generation.
Test frame pacing during sustained travel and zoom on slower hardware.

### First maze and irregular maze captures

Local `reports/lab/tidepool-inlets/compare.html` compares the first maze with the irregular
version at four matched camera heights over the origin. The adjacent `maze-map.png` shows
the swimming cut and maximum zoom frames. The earlier water comparison remains in
`reports/lab/tidepool-maze`. The overlays show 4,887 exposed edges from the physics sections
and 656 positions from the cylinder crossing. The pocket is at XZ (50, 44), the lagoon at
(288.43, 227.01). The survey alone raises the camera to 165 and marks the gameplay view at 80.

The observer moved the camera over the frozen stage, leaving the residents around the player.
The fresh start uses *Primum thrivium* #1 at 100 cells/µL. The 500 Myr view controls resident
*Conium eralonea* #34 among 20 species, as in the baseline below. No population, stock or
eligibility changes. Only the night diagnostic overrides the clock. Low keeps geometry,
caustics and the roof cutaway at 75% render scale with no background particles, distortion,
blur or bloom post-processing.

Median whole-view GPU ms on the RX 7800 XT at 1600 × 900, 41 frozen frames per camera,
including active blur viewports. The first two columns compare the same fresh start.

| Height | High first / irregular | Low first / irregular | 500 Myr irregular High / Low |
| --- | --- | --- | --- |
| 7 | 0.656 / 0.637 | 0.252 / 0.249 | 0.754 / 0.314 |
| 14 | 0.710 / 0.677 | 0.268 / 0.274 | 0.858 / 0.409 |
| 33 | 0.755 / 0.725 | 0.301 / 0.302 | 0.951 / 0.438 |
| 80 | 0.800 / 0.793 | 0.328 / 0.335 | 1.195 / 0.581 |

At height 80 the fresh lagoon centre cost 0.585 / 0.245 ms on High / Low and its northern
shore cost 0.644 / 0.300 ms. Geometry and background dominate these distant camera views.
In a separate debug simulation the initial wall build took 138 ms. Six 128-unit shifts along
X took 7.8–14.1 ms each. The executor samples independent rows before the simulation thread
builds Jolt bodies. These CPU times exclude mesh uploads and live simulation. The 101 × 101
sample lattice centred on the origin had 5,203 solid points (51%).

## Tide pool baseline

Tide pools now use the four epipelagic background layers, water colour, sunlight, ambient light
and cloud brightness. The shorter optical path (28% of the equivalent open water path), reduced
mineral tint and shallower debris keep the bottom in focus. Crossing ripples concentrate sunlight
into moving caustics. The background projects them onto the existing flat attachment plane ten
units below the cells, including when background blur changes. Broad eddies break up visible
repetition in dense blooms. Pigment and density still come from the residents.

The old clay and quartz clusters and their collisions, painted ledges, extra particle scene
and rare googly eye model are gone. Seed 2404 went from 171 loaded terrain entities to zero.
These counts predate the maze. Saves that reference the removed terrain have no migration.

### Godot captures and cost

The matched pond starts used seed 2404, patch 8, Sasrogon Tidepool, with *Primum thrivium* #1
at 100 cells/µL. The separate epipelagic reference used seed 101, patch 10, Imesastasic
Epipelagic, with the same starter and density. A fresh 500 Myr PondOrigin run (2404, ten steps,
combined, `--dynamics=both --hydrogen=1 --no-heat`) gave a pink bloom with 20 resident species
at 10,199.87 cells/µL. The preview controlled *Conium eralonea* #34 at 10,193.80 cells/µL.
No population, stock or eligibility overrides.

Local captures in `reports/lab/tidepool-optics` used Godot 4.8 .NET Forward+, RX 7800 XT,
1600 × 900, XZ (0, 0) near noon. The stage was frozen with shaders advancing at 60 fps,
prompts, HUD and guidance hidden. Low retained caustics at 75% render scale with blur,
distortion, background particles and bloom post-processing off. Separate diagnostics set
the clock to midnight (no caustics) or added four temporary ellipsoids to check illumination
on curved surfaces. Neither diagnostic contributed to the timings.

Median GPU time in ms over 41 frames per view, summing the root and active background
viewports per frame. These measure the whole scene including changes in visible geometry.

| Height | High old / new | Low old / new | 500 Myr High / Low |
| --- | --- | --- | --- |
| 7 | 0.643 / 0.585 | 0.237 / 0.227 | 0.751 / 0.294 |
| 14 | 0.627 / 0.634 | 0.247 / 0.229 | 0.773 / 0.346 |
| 33 | 0.675 / 0.613 | 0.262 / 0.244 | 1.013 / 0.410 |
| 80 | 0.713 / 0.622 | 0.309 / 0.263 | 1.366 / 0.536 |

## Wireframe Mode

On `codex/vent-wireframe` (base `ce500d085a`), patches with zero maximum sunlight always use
Wireframe Mode. Q has no effect there. Returning to water with a positive maximum restores
the player's previous chemical view preference for this stage. Night and rounded HUD readings
do not change the mode. The editor background and live cell preview follow the selected patch.
Editor vent contours use the mean discharge without live currents or streamed wall collisions.
The editing grid and placement tools stay visible. Gallery previews retain their original lighting.

`WireframeMode` on the camera reports the active view. `WireframeModeLocked` records whether the
patch forces it. Shared shaders use `wireframeMode` for the effect and `wireframeModeLocked`
where chemical view and the sunlight rule need to be distinguished. The dedicated shader files
use the `WireframeMode` prefix. Vent geology and local heat remain specific to vent patches.

Godot 4.8 editor captures at heights 10 and 21 used separate fresh vent starts with the starter
cell and no population or attachment overrides. Median root GPU times across 31 frames on the
RX 7800 XT at 1600 × 900 were 2.85 and 3.02 ms on high, 1.63 and 1.68 ms at 75% scale on low.
Low kept the baked mats and animated contours with particles off. The low capture reported four
leaked objects and two retained resources at shutdown.

Dark water shows holographic cells, fragmentary husks, virus dots, hazard warnings and chemical
trails. Each hazard warning spans its patch's collision diameter. Caves and sediment banks use
their own relief for the wire pattern. Open deep water stays black behind the suspended life
and chemistry. The existing rock meshes receive a temporary material override. Only vents get
the displaced vent bed, refined mineral meshes, gardens and hot discharge. The brightest cyan
contour traces the swimming-plane intersection with the physical vent walls.

### Moving plume contours

The tint follows the sampled heat fraction. Travelling folds carry bright tracers along the
jet, stretching and breaking up farther downstream. These animated lines illustrate motion.
The HUD, collector uptake and the dedicated heat overlay still use the underlying field.

The 500 Myr NoThermosynthesis101 preview used the same patch 5 residents, player and camera
placement as the [temperature measurements](#vent-discharge-and-local-temperature). The vent
opened in Wireframe Mode and stayed there after Q, with 129.93 °C at the black smoker both
times. The same world had no resident species in cave 14 and mesopelagic patch 2. The preview
placed the world's player there without adding residents. Q left the dark cave unchanged and
toggled chemical view normally in the 1% sunlight patch. The seafloor in patch 4 also stayed
dark. It held 21 resident species at 3.24 cells/µL and the preview controlled resident
*Melomceae ramenan* #6. There were no forced mats or eligibility changes.

Godot 4.8 .NET, RX 7800 XT, Forward+, 1600 × 900. Median GPU time in ms over 41 frames of
the same frozen scene at XZ (16, −9), swapping only the plume and contour shaders. Low used
75% scale with background particles, bloom, distortion and blur disabled. Both showed the flow.
The low run reported eight leaked objects and four retained resources on shutdown. The
differences, especially at height 80 on low, can include timing noise.

| Height | High previous / moving | Low previous / moving |
| --- | --- | --- |
| 7 | 3.68 / 3.44 | 2.28 / 2.26 |
| 14 | 3.58 / 3.51 | 2.32 / 2.32 |
| 33 | 4.00 / 3.99 | 2.70 / 2.64 |
| 80 | 3.62 / 3.62 | 3.18 / 2.65 |

### Vent cloud contrast after 90 seconds

Starting from `b923cb6f08`, the [cloud shader](../../../shaders/CompoundCloudPlane.gdshader)
compares each vent channel with the mean of four samples ten world units away. Mixed water
fades to a faint trace. Local peaks and dense cores keep bright strands. The contours keep
their concentration levels. Gold returns between the two sulfide bands even in a broad plume,
and mucilage keeps its original intensity. This applies only to vents in Wireframe Mode.
Dark water can still contain accessible or harmful concentrations. Use the HUD for amounts.

The [initial plume footprint](play_area.md#configuring-dissolved-sources) describes seeding.
Currents and diffusion spread the excess beyond it. In a fresh vent start the first pass
made dispersed sulfide hard to see, so the selected version restores the warning earlier.
No changes to the cloud grid, transport, supply, absorption or damage.

Local `reports/lab/vent-cloud-contrast/compare.html` pairs Godot 4.8 .NET captures at 90
simulation seconds, 20 steps/s, normal difficulty, no steering. Both starts used patch 5
with *Primum thrivium* at 100 cells/µL. High used Cagotic, seed 3778002781023824527.
Low used Tavetesian, seed 101, at 75% render scale. Compare within each run. The observer
froze gameplay and shader time, swapped shaders and checked that the raw grids and uploaded
textures stayed identical. Restoring the old shader reproduced the player image pixel for
pixel. The isolated profile had autosave and tutorials off.

Share of pixels differing from a capture with the cloud planes hidden by more than 24/255
in any RGB channel, HUD hidden. This measures how visibly the clouds changed the image.
Times are median root viewport GPU ms over 41 frames at 1600 × 900 on an RX 7800 XT, Forward+.

| View | Before | After | GPU ms before → after |
| --- | ---: | ---: | ---: |
| High · Player at height 30 | 96.4% | 14.2% | 2.240 → 2.256 |
| High · Origin at height 80 | 88.7% | 16.6% | 2.440 → 2.526 |
| Low · Player at height 30 | 95.5% | 18.9% | 1.652 → 1.668 |
| Low · Origin at height 80 | 87.0% | 19.0% | 1.814 → 1.823 |

Check how well players can follow dilute resources and recognise sulfide exposure on longer
swims, particularly where several solutes have mixed to similar concentrations.

## Earlier Wireframe Mode experiments

The comparisons below predate automatic darkness. They used Q to switch Wireframe Mode
on and off. The direct render path skips defocus, refraction, painted mineral deposits and
sediment shading. Leaving the dark patch reuses the textures and respects the blur setting.

### Terrain baseline

Godot 4.8 .NET, Forward+, RX 7800 XT, 1600 × 900. Both starts had only the original *Primum thrivium*
lineage, zero sunlight and no forced residents. The high-quality run used Mameclenian Volcanic Vent
(seed 4174184578992569222). The fallback used Taszermolean Volcanic Vent (seed 5162358849711308057),
75% render scale, no blur, distortion or background particles. Compare modes within each run.

| Camera height at XZ (16, 3) | High normal / Q (ms) | Fallback normal / Q (ms) |
| --- | --- | --- |
| 13 | 2.72 / 2.16 | 2.26 / 2.01 |
| 30 | 3.00 / 2.48 | 2.52 / 2.25 |
| 80 | 3.10 / 2.38 | 2.55 / 2.17 |

These are indicative GPU times for the frozen stage with the HUD hidden and clouds shown, using
41 frames per view. They sum the median main viewport time and median combined active background
viewport time. They include the Q cloud shader and exclude simulation cost. Separate terrain
captures hid cloud planes, and a separate mineral check placed a pyrite instance after switching.
The live HUD captures used the Q input. Dense clouds can obscure ridges and low resolution softens
the fine lines.

### Cells in Wireframe Mode

The stage passes `WireframeMode` to `MicrobeVisualsSystem` each fixed update. It switches the
existing membrane and organelle materials on a view change and applies the mode to new visuals.
The editor passes its own camera state. Cool contours follow the membrane, moving
nucleoid, granules and organelle silhouettes. Flashes and dissolution still use the cell's normal
signals. High and Very High draw dimmer mat cells, gel, streamers and hanging gardens. Lower presets
and distant shelves use the baked mat, which loses individual strand and DNA detail.

Tested with the same renderer and resolution as above in Tavetesian Volcanic Vent, patch 5 of the
500 Myr `microbial-clades/matched/NoThermosynthesis101` checkpoint. The preview selected resident
*Soceae veleus* (#2) as player. Of 31 living resident microbe species, 10 qualified naturally,
dominated by *Prux chuster* (#9). No attachment or population overrides. The High mat batch held
7,929 instances including gel, plus 2,198 streamers. These counts describe scenery only.
The Q key worked at both settings. Live membrane material counts switched from 0 to 29 of 29
and back on High, and from 0 to 37 of 37 and back on Low.

| Camera height at XZ (8.2, 1.1) | High normal / Q (ms) | Low normal / Q (ms) |
| --- | --- | --- |
| 4 | 3.82 / 3.08 | 2.42 / 2.06 |
| 14 | 4.02 / 3.27 | 2.40 / 2.13 |
| 33 | 4.39 / 3.82 | 2.63 / 2.39 |
| 80 | 3.98 / 3.28 | 2.73 / 2.48 |

Same 41-frame GPU method, with a few simulation frames between modes. Low rendered at 75% scale
without raised mats or blur. These numbers cover the entire view change, including the skipped
passes on High. The close inspections also hid clouds and guidance lines. These measurements
precede the cloud change below.

### Chemical trails

In Wireframe Mode, [the cloud shader](../../../shaders/CompoundCloudPlane.gdshader) draws each channel
separately. Grains get more numerous and brighter with the fourth-root display density. The original
compound colours set the direction and tint of each bundle, with a warmer gold core for sulfide.
Glints mark the existing contour levels, including the two extra sulfide bands. Dissolved organic
matter keeps its adjusted contour levels but uses the same particle intensity scale as other solutes.
Particulate organic matter uses the standard trails and contour levels in its own amber colour.
The grid sets the extent and movement of each deposit. Local curls are illustrative and give no
information about current direction. Use the HUD for numerical readings, especially in mixtures.

Matched Godot captures used the same Tavetesian checkpoint, resident player and unmodified
populations as the cell test. The comparison switched cloud shaders on a frozen stage with Q
active, the HUD and guidance lines hidden and the live cloud textures retained. Each entry is
the median main viewport GPU time over 41 frames on the RX 7800 XT at 1600 × 900. Low used 75%
render scale and the baked mat. Differences are small enough to be sensitive to frame variation.

| Camera height at XZ (8.2, 1.1) | High previous / trails (ms) | Low previous / trails (ms) |
| --- | --- | --- |
| 5 | 3.11 / 3.13 | 2.01 / 2.03 |
| 14 | 3.29 / 3.31 | 2.05 / 2.08 |
| 33 | 3.86 / 3.87 | 2.38 / 2.36 |
| 80 | 3.35 / 3.33 | 2.43 / 2.35 |

Separate shader checks substituted synthetic textures on the two cloud planes. For all seven
compounds, mean peak RGB rose at every step from 10 through 75, 325, 1,500, 10,000, 65,000 and
230,000 grid units on High and Low, averaging over seven column positions. These are arbitrary
grid units. Grain placement still varies locally. Overlapping gradients retained distinct colours.
With shader time fixed, the previous and new renders of that mixture matched pixel for pixel
for normal vents, epipelagic Q and ice shelf Q. Only Wireframe Mode differed.

### Ambient viruses

Wireframe Mode reuses the suspended and foreground debris emitters for amber points. Each point briefly
dims, jitters and leaves an offset echo. These are decorative cues only. They create no entities,
infections, food or chemical signals. The local gameplay census counts cells per µL, including
individual members of multicellular organisms. The displayed fraction is
`sqrt(min(cells / 10000, 1))`, refreshed on patch and view changes and about once per second.
This keeps sparse communities visible. Empty patches have no points.

At full density, each drifting husk near swimming depth has a 35% chance of a swarm. The same
fraction scales both that chance and the number of points around a selected husk. Its existing
random phase fixes the selection across Q toggles and zoom changes. The swarm shares the husk's
motion and fade. Disabling background particles hides both effects and keeps the central husks.

The same Tavetesian checkpoint and resident player gave 526.76 cells/µL, 31 resident species
and 10 natural mat candidates. Of 106 eligible husks in the loaded High batches, 5 qualified
naturally and 30 at the cap. No attachment or organic stock overrides. After live Q captures,
the frozen stage used temporary gameplay census totals of 0, 2,500, 10,000 and 16,000 cells/µL.
All three materials reached the same maximum at both upper values and reset on leaving Q.
Matched close stills held the husk shader time fixed. Motion captures retained shader animation.

Median main viewport GPU time in ms over 41 frames per height, RX 7800 XT at 1600 × 900,
with the HUD and guidance lines hidden. The High comparison selected ordinary debris in Q
on the same batches. Low used 75% render scale with background particles off and no swarm
geometry. Differences on High were within 0.05 ms of ordinary debris.

| Height at XZ (8.2, 1.1) | High debris / natural / capped | Low natural / capped |
| --- | --- | --- |
| 14 | 3.31 / 3.27 / 3.28 | 2.12 / 2.16 |
| 33 | 3.85 / 3.82 / 3.81 | 2.54 / 2.52 |
| 80 | 3.31 / 3.30 / 3.29 | 2.49 / 2.48 |

### Husk fragments and floating hazards

Wireframe Mode draws torn membranes and shreds in [OrganicFloc](../../../shaders/OrganicFloc.gdshader)
as broken violet triangles.
The existing folds, tear boundary, depth attenuation and drift remain.
Facets fade independently and short bands slip out of alignment. Fine lines fade at distance to
leave the torn contour legible. The effect applies to both drifting and deposited remains.

[Ghost membranes](play_area.md#ghost-membranes) instead share the live cell's
[double contour and pigment colours](../../../shaders/WireframeModeCell.gdshaderinc).
The thinner film lets the POM trails show through the empty interior and the torn edges.

Each [floating toxin](../../../src/microbe_stage/ToxinCloud.tscn) shows one crimson point.
[Digital interference](../../../shaders/WireframeModeHazard.gdshader) shifts horizontal strips and
breaks them into short blocks. The strongest displacement occurs in the core. Weaker streaks
reach through the glow. A steady signal underneath keeps the centre visible at a distance.
The full effect spans three world units across, down from five in the first preview.
It tracks the chunk centre and disappears when emission stops. Its normal particle draw layers
return outside Wireframe Mode. The warning is independent of ambient virus density and background
particle settings.

The vent floating toxin now uses a 1.5-unit sphere in both views. Its diameter matches the full
marker, including the fading interference. The cell's own shape also contributes to contact.
Spawn clearance uses the same radius. Other biomes retain their original two-unit radius.
Patch changes replace a cached chunk spawner if the radius differs. On entering an older vent
patch the stage updates its saved two-unit default and existing toxin shapes from the biome
template. Damage, spawn density and deletion on contact are unchanged.

`WaterOpticsTests.VentHazardContactMatchesTheWarning` measures the spawned Jolt shape by
raycast for fresh and legacy radii. A separate live check loaded the Tavetesian checkpoint
with radius 2 and confirmed 1.5 after patch setup. It spawned one extra physical toxin near the
player and checked Jolt debug shapes at camera heights 9 and 14. This was a contact diagnostic
and is separate from the rendering measurements below.

The same Tavetesian resident sample and player as above ran with no stock, population or
attachment overrides. The captures checked the Q switch on naturally spawned hazards. For a
close comparison, one extra hazard visual was placed at XZ (2, 4.4) beside a naturally swarming husk.
High showed amber points, Low retained the warning and violet husks with background particles
off. The animation used a frozen stage with shader time advancing.

Median main viewport GPU time in ms over 41 frames, RX 7800 XT, Godot 4.8, 1600 × 900.
The comparison kept Q active, hid the HUD and guidance lines, and switched the husks and
hazards back to their previous rendering on the same scene. Low used 75% render scale.
The largest difference was +0.37 ms at height 33 on Low. These whole-view timings
include animated effects and do not isolate the cost of the warning shader.

| Height at XZ (-0.6, 4.6) | High previous / new | Low previous / new |
| --- | --- | --- |
| 7 | 3.31 / 3.29 | 2.29 / 2.25 |
| 14 | 3.44 / 3.41 | 2.35 / 2.29 |
| 33 | 3.88 / 3.89 | 2.52 / 2.88 |
| 80 | 3.41 / 3.42 | 2.62 / 2.63 |

### Vent discharge and local temperature

Wireframe Mode picks out hot fractures in the bed and traces seven slices of turbulent water up to swimming
depth. The moving folds use the same jet and noise as ordinary refraction. The thin contours at
cell depth show the local fraction of heated water, from pink edges to an amber core. The
temperature overlay uses the combined background and plume. The cyan cut still marks collision.
Pale gold satellite seams are mineral deposits and have no separate heat budget.
[VentGeology](../../../src/microbe_stage/VentGeology.cs) sets the `ventChimneySpacing` shader
uniform from the combined [vent sources](play_area.md#configuring-dissolved-sources) marked `AtChimneys`.
With no such physical source the bed and heat field retain their original 95-unit spacing.

The live model is a local mixing approximation. It reconstructs a 512 × 512 grid at two world
units per sample from geology and current. The relative source strengths for black, white,
diffuse and alkaline outlets are 1, 0.85, 0.52 and 0.38. Water cools over 24 units downstream.
Overlaps use the strongest contribution. Solid mouths use the nearby exposed outlet when one
exists, and sampled paths crossing a wall are blocked. The projected bed follows the original
formation even where the accessible outlet is offset. See [play area](play_area.md) for uptake.

Godot 4.8 .NET, Forward+, RX 7800 XT, 1600 × 900. The matched NoThermosynthesis101 world
at 500 Myr had 526.76 cells/µL in patch 5, Tavetesian Volcanic Vent. Of 31 living resident
species, ten qualified for mats, including *Prux chuster* and *Melomceae ramenan*. The preview
controlled resident *Soceae veleus* #2 and moved it to XZ (18, −11) for the HUD comparison.
No eligibility, stock or temperature overrides. In a frozen Q toggle, the black smoker at
(17, −10) read 129.85 °C, downstream (25, −16) read 106.57 °C and upstream (9, −4) read
85.51 °C in both modes. The moving cell's readings vary as it drifts.

Median root viewport GPU time in ms over 41 frames per view. Each run used the same frozen
scene at XZ (16, −9) with and without thermal rendering. Low used 75% render scale with blur,
distortion, background particles and bloom off. Both retained cracks, discharge and contours.
Separately, 160 refreshes of the field at a fixed sector averaged 1.67 ms CPU per refresh in
the debug build with cached wall crossings. This excludes streaming into a new sector.

| Height | High previous / thermal Q | Low previous / thermal Q |
| --- | --- | --- |
| 7 | 3.34 / 3.54 | 2.14 / 2.28 |
| 14 | 3.51 / 3.63 | 2.19 / 2.32 |
| 33 | 3.94 / 4.12 | 2.60 / 2.72 |
| 80 | 3.44 / 3.72 | 2.65 / 2.77 |

## Priorities

Test sparse and dense scenes, uneven cellular distribution, damaged EPS, occasional heavy crystal
growth and biologically meaningful attachment. Coordinate real encrusters with biology and ecology.
Test larger cells and colonies in narrow tide pool channels. Coordinate any resident growth
on exposed faces with biology and ecology. Other opportunities include seafloor, caves, coasts, estuaries
and life associated with ice. The [Integration 1 sample](../verification.md) includes a dense tide pool.

Use matched Godot captures with recorded patch, phenotype, camera, quality and lighting. Check GPU cost
and the fallback presets. Separate rendering cost from physics contacts and the number of living cells.
