# Cellular biology

**Implemented.** A prokaryote has heritable form, size, membrane, expressed systems,
allocations and [pathway settings](metabolism.md#acetogenesis-slider-experiment). The editor manages a collection
of systems. Some infrastructure still uses organelle templates and coordinates. Adding a protein
system must not enlarge the cell as a side effect.

- Start in [BacterialMorphology](../../../src/microbe_stage/BacterialMorphology.cs) and
  [BacterialPhysiology](../../../src/microbe_stage/BacterialPhysiology.cs). Size denotes relative volume.
  Each form has its own geometry controls. Check drag, turning, currents, transport, contact,
  attachment sites, membrane rendering and the editor together after a shape change.
- [Expression](../../../src/microbe_stage/BacterialExpression.cs) controls investment only where a
  system defines that slider. Other systems use fixed baseline machinery. Cytoplasmic,
  membrane and protein demand constrain allocation. The cytoplasm anchors basal metabolism.
  Nucleated cells in later-stage prototypes still use placed structures.
- Check the living interiors, organelle shadows, bacterial nucleoids and dark-water effects in motion.
  Rupture leaves a fading husk, escaping material and physical organelles that can be scavenged.
  Account for this material alongside [organic recycling](population_and_ecology.md).

## Exoenzymes

An organic uptake share above zero means a bacterium has the
[Exoenzymes system](metabolism.md#dissolved-organic-carbon). This also applies to species
evolved by Auto-Evo. A single [card](hud_and_editor.md#system-cards) controls both shares.
Both dials contribute directly to the Proteins ring. DOM uptake also uses membrane
space. The two shares scale with volume, like the enzymes in Glycogen Granules.
Installation adds no physical hex, cell volume or separate construction recipe.

## Glycogen Granules

**Implemented on codex/contractile-injector.** A bacterium can install one
[Glycogen Granules](../../../simulation_parameters/microbe_stage/organelles.json)
system from the first editor visit. The 20 MP purchase adds no volume. Its base
construction recipe is 0.5 ammonia and 0.5 phosphate. Granules use 12% of the
cytoplasm and enzymes equivalent to 4% of the reference protein budget, both
scaled by cell volume. The enzymes contribute to ordinary maintenance.

Granules add 1.5 glucose units at ancestral volume, bringing capacity to 2.25
before crowding and specialisation. The extra space starts empty, including
at night. Glucose from any source can fill it. [Metabolism](metabolism.md#carbohydrate-storage),
division and rupture all draw from the same bag. Copying the bacterial system
in preparation for division adds no capacity.

## Membranes and engulfment

The simulation and Auto-Evo retain two
[membranes](../../../simulation_parameters/microbe_stage/membranes.json). Normal (single)
and double membranes retain their movement, uptake, health and toxin resistance values.
The [microbe editor](hud_and_editor.md#system-cards) no longer offers a membrane type picker.
Cellulose, chitin, calcium carbonate and silica are no longer membrane choices.
The [peptidoglycan wall](#peptidoglycan-wall) is a separate system.

**CM2B.2.** Bacteria inherit [ion permeability](metabolism.md#cellular-maintenance)
independently of membrane type, fluidity, wall thickness and nutrient uptake. Standard,
reinforced and highly reinforced compositions give 100%, 85% and 70% relative permeability.
Each step costs 5 MP in either direction. Restoring a body plan preserves composition.
Older saves and new founders use standard composition. The setting travels with the
species, live cell, editor and undo history. It has no effect on mesh or collision geometry.

Bacteria inherit preferred external pH through their environmental tolerances.
The slider spans 0 to 14. Each tenth costs 1 MP.
New founders match their starting patch. Earlier saves default to 7.5. A body plan change
keeps the preference. Water more than one pH unit away raises the ATP cost of ion leakage.
The preference neither changes the water nor shifts the pH used by chemical reactions.

**CM2B.3.** The existing temperature preference and tolerance width also protect membrane
integrity. Water outside the effective band increases [ion leakage](metabolism.md#cellular-maintenance).
Reinforcement reduces the extra pumping required under both pH and thermal stress.
See the [proposed maintenance work](metabolism.md#proposed-maintenance-work-after-cm2b3)
for osmotic adaptation, turgor and transport.

Either membrane permits engulfment in a wall-free cell. Each predator cell needs room for the target and
at least 1.5 times its biological size. A bacterial colony must fit as a whole.
Basal lipase digests both membrane types. Lysosomes still boost digestion in nucleated
prototypes. Cellulase and chitinase have left the enzyme registry. The separate enzyme
requirement on iron chunks and the visual ferric deposits are unchanged.

The [specialist trials](../../evolution_lab.md) compare solitary prey with three-cell chains.

### Peptidoglycan wall

**After `a303b1fd4f`.** The original ancestor inherits one thin wall with either origin.
The [wall card](hud_and_editor.md#system-cards) controls thickness from 1 to 5.
Removing the organelle removes the wall. A lost wall stays absent until reacquired.
At every thickness the wall blocks engulfment of cells and chunks. Removing it restores
engulfment without changing membrane type. Walled cells can still be swallowed. In mixed
colonies only the unwalled members can enter engulf mode.

Each level grants 1 armor point (AP). The founder has 1 AP, the thickest wall has
5 AP and removing the wall leaves 0 AP. Armor is independent of cell area and environmental
tolerances. Wall thickness no longer changes HP in gameplay, the editor or Auto-Evo.
Each AP left after [injector penetration](#contractile-injector) prevents 20% of the
strike's original damage. Armor persists after a hit. Other damage sources ignore AP.

The
[construction cost](../../../src/microbe_stage/BacterialExpression.cs) in ammonia is
0.25 × thickness × surface area relative to the ancestral sphere. Reproduction, scavenging
and Auto-Evo use that same material budget. The external layer leaves bacterial volume,
collision geometry, internal capacity and basal ATP demand unchanged. The levels are
provisional game units.

**After `706e1512d9`.** The [wall shader](../../../shaders/Membrane.gdshader) darkens
the membrane pigment in daylight and its wireframe equivalent in the dark. The rim widens
inward with thickness. Helices use the local tube tangent. Rings project each section
across the viewing direction, including the changing width and twist of a Möbius strip.
Cubes use the projected edges of the same rounded box as the mesh. This keeps sloping
faces clear of the wall. Planar tubes and branches follow their local texture coordinates.

Godot 4.8 comparisons in `reports/lab/wall-contours/` use seed 101. They cover levels
1 and 5 on the four 3D forms, level 3 with different pigments and the opposite twist,
and levels 0 (absent), 1, 3 and 5 on single-membrane cocci and double-membrane rods.
Check the inner and outer contours together when changing the mesh or camera.

[MicrobeSpeciesTests](../../../test/microbe_stage.tests/MicrobeSpeciesTests.cs) checks
all five AP values on both membranes, removal, preview and the fourfold material cost at double radius.
[HydrogenCycleTests](../../../test/auto_evo.tests/HydrogenCycleTests.cs) checks vent
and pond founders. Godot 4.8 captures under `reports/lab/peptidoglycan/` compare no wall
with levels 1, 3 and 5 in daylight and vent wireframe mode. Their HP captions predate
the change to AP.

## Bacterial forms

**M1.** [MorphologySettings](../../../src/microbe_stage/MorphologySettings.cs) stores a single
inherited form. Disc, triangle and square belong to the plate family. A change costs 15 MP
before modifiers. Use at most one edge per generation in either direction, starting from
the inherited form. A coccus connects to rod, pear and disc. A disc also connects to triangle
and square. Freebuild bypasses these restrictions. Each point of deviation from the inherited
settings or the new form's baseline costs 0.2 MP. These costs are provisional.

| Family | Controls and starting values |
| --- | --- |
| Coccus | Spherical at any volume |
| Rod | Elongation 25 along either axis, taper 0, curvature 0 |
| Pear | Polar asymmetry 70% widens one pole and narrows the other |
| Plate | Flattening 40% carries between variants. Triangle and square add angularity at 80%. |

The new controls range from 20% to 100% of their shaping scale. Volume, cytoplasm, allocation
and expression survive a form change. Surface area sets the membrane budget and the
envelope and ion shares of [maintenance](metabolism.md#cellular-maintenance). Projected
area sets the base swimming cost.

Pear and plate profiles use the measured perimeter and area of a convex polygon. Model
horizontal sections as scaled copies of the equator, with volume equal to four thirds of
footprint area times half-height. A plate's equivalent radius divided by half-height ranges
from 1.8 to 5. Surface area is an ellipsoid approximation with a perimeter correction.
Jolt extrudes the footprint to a fixed thickness, so the collision density compensates for
the extra footprint from flattening. Rods retain their capsule model.

The membrane, nucleoid, thylakoids, rhodopsin and mineral deposits share the resting outline.
The Godot 4.8 captures in `reports/lab/m1-morphology/` compare the four new forms at relative
volume 2 in daylight and vent wireframe mode. The last row maximises each new control.
At equal density the sampled collision masses differed by less than 0.04%. External structures
remain separate work. How often does extra membrane capacity repay a plate's swimming and
maintenance costs in a growing wild population?

### Curved rods

**M2.** A simple rod can become a horseshoe or a wave. A horseshoe can also become an
open spiral. Each step is reversible and uses the same 15 MP and ancestry rules as M1.
The editor charges 0.1 MP per degree, 0.2 MP per percentage point and 3 MP per quarter
turn or quarter wave. The defaults apply when switching to a new variant.

| Variant | Controls | Centreline in units of tube radius |
| --- | --- | --- |
| Horseshoe | Bend angle 150–300°, initially 245° | Circular arc of radius 3.2 |
| Wave | Amplitude 20–100%, initially 75%. Choose 1–2.25 waves, initially 1.5. | Sine with wavelength 12 and amplitude 0.5 + 0.018 per percentage point |
| Open spiral | Coil spacing 20–100%, initially 55%. Choose 1–2 turns, initially 1.5. | Archimedean spiral from radius 2, growing by 2.7 + 0.018 per percentage point each turn |

[BacterialTube](../../../src/microbe_stage/BacterialTube.cs) measures the sampled centreline
length `L` in tube radii. For a sphere of equal volume and radius `R`, the tube radius is
`r = R / cbrt(1 + 0.75 L)`. The projected area is `(π + 2 L) r²` and the surface area is
`(4π + 2π L) r²` in the same length units. The footprint is centred on its area centroid,
which may lie in water. Each segment and end cap contributes one convex part to the same
Jolt body. Density compensates for the extruded area. The membrane mesh follows the same
sections, with unbent coordinates for the nucleoid, pigments and deposits. These are
fixed planar bends. The straight filament solver is disabled for these variants.

The geometry test checks all 218 editor settings for crossings, area and volume. Godot
raycasts sample tissue and open water with and without individual size variation.
The nine equal-volume cells in `reports/lab/m2-morphology/` differ in collision mass by
less than 0.001% at equal density. Cloud uptake still uses the coarse elliptical footprint.
How much does this approximation affect feeding between the turns of a spiral?

### Branching cells

**M3.** Branches are parts of a single cell. They share the cytoplasm anchor, inherited
expression, protein allocation and compound pools. Changing form preserves relative volume.
The extra membrane affects capacity and maintenance. Projected area affects swimming costs.
Symmetric stars can turn more slowly without having a preferred swimming axis.

The editor permits one reversible step per generation for 15 MP before modifiers.
The two routes meet at the dendritic form.

- Coccus ↔ One stalk ↔ Two stalks ↔ Star ↔ Dendritic
- Simple rod ↔ Y fork ↔ Dendritic. The Y fork also connects to the T fork.

Arm length and width each start at 60% of their shaping scale and range from 20% to
100%. They carry between branching forms. The Y fork and dendritic form share a fork
angle of 80–120°, initially 90°. A star has 3–8 arms, initially five. Charge 0.2 MP
per percentage point, 0.1 MP per degree and 3 MP per change of one arm.

[BacterialBranches](../../../src/microbe_stage/BacterialBranches.cs) cuts circular
openings in a spherical core. Rounded shoulders meet the core and shafts tangentially.
Crowded arms narrow the shoulders to keep the openings separate. A dendritic cell
has three primary arms, each splitting into two narrower tips. Integrate the exposed
sphere, frusta and hemispherical tips once, then scale all dimensions by the cube
root of the desired volume divided by the model volume. The clockwise outline
defines the projected area, centre of mass and convex regions of one Jolt body.
The nucleoid and sulfur granules stay with the core. Membrane patches follow the arms.

The geometry sweep covers all 7,803 branching settings in the editor. The daylight and
vent captures in `reports/lab/m3-morphology/` use relative volume 2 and founder seed 101.
At equal density the six default shapes differed in collision mass by less than 0.001%.
The editor study went from two stalks to a five-armed star and then to eight arms for
15 and 9 MP. Undo restored both the original shape and its mutation budget. The cloud
grid still samples an elliptical footprint. How much would local uptake along separate
arms change the benefit of branching in a patchy nutrient field?

### Flexible filaments and helices

**M4.** Two more reversible rod transitions cost 15 MP each. A simple rod can become
a filament. A wave can become a helix and carries its amplitude and number of turns
in either direction. Both forms use the same cytoplasm, expression and volume rules
as other bacteria. Each percentage point costs 0.2 MP.

- **Filament.** Length and flexibility range from 20% to 100%, initially 60% and 75%.
  A capped filament spans 5 to 10 diameters. Undulation ranges from 0% (passive)
  to 100%, initially 65%. The editor shows a forward stroke at full input.
- **Helix.** Coil radius ranges from 20% to 100%, initially 75%. In strand radii,
  the helix radius is 0.5 + 0.018 per percentage point and pitch is 10. Choose
  1–2.25 turns, initially 1.5, at 3 MP per quarter turn. Handedness costs 5 MP
  to reverse. The helix is rigid and has no motor.

[FilamentMotion](../../../src/microbe_stage/FilamentMotion.cs) and
[FilamentPhysics](../../../src/microbe_stage/FilamentPhysics.cs) already gave long
rods a swimming wave and articulated collisions. Ordinary rods keep that speed
response. For a filament, movement input along the long axis drives the same wave
and activates the joint springs. Backing up reverses the stroke. Cross-flow, contact
and turning can still bend the cell without a stroke. Colonies use their own joints.

Let U and F be undulation and flexibility as fractions. The motors claim
`0.2 × U × relative volume` units of protein even at rest. A full axial stroke adds
`0.75 × U` times base swimming ATP demand and `0.8 × U × F` times base thrust.
Both scale with axial input. Take ATP after ordinary swimming and reduce the stroke
and extra thrust together when supplies run short. The movement account includes
the cost. Sideways swimming uses no stroke. These are provisional gameplay factors.

[BacterialTube](../../../src/microbe_stage/BacterialTube.cs) tilts each circular helix
section to follow its 3D tangent. Use the full length for volume and membrane area,
and the horizontal length for the projected footprint and collision density.
The Godot captures in `reports/lab/m4-morphology/` show filaments at 0%, 65% and
100% undulation alongside a wave and both helix orientations. At equal volume and
density the sampled hull masses differed by less than 0.001%.

**3D contacts.** A helix uses one rigid Jolt body with 20 capsules per turn. Each
capsule joins every second mesh ring. The centreline error at maximum coil radius
is below 0.029 strand radii. Divide shaft mass between the capsules and add the
two projected end caps' masses to the outermost pieces. This compensates for
overlapping hemispheres. Individual width scales the strand radius and the coil
radius together. Length scales pitch. Cache the two windings separately even
when their projected outlines agree. Motion remains confined to the stage plane.

**Helix passage.** In `reports/lab/m4-helix/helix-passage.webp` a 35% coccus
approaches an anchored 800% helix with two turns and maximum coil radius. The
mesh test bounds the clear radius from below at 0.807 stage units. The coccus
radius is 0.671. Drive it at 3 stage units per second with 60 physics steps per
second. Previously the extruded footprint deflected it around the outside, as
shown in `reports/lab/m4-morphology/helix-passage.webp`. It now brushes the inside
and clears the far pole with at most 0.035 lateral drift in the recorded run.
From the side it enters the space between turns and stops against the strand.
At a raised crossing a sphere of radius 0.25 passes underneath. The second view
looks down the axis at the same poses.

**Collision benchmark.** Local Godot 4.8 headless debug build, 16 logical CPUs.
Compare the original projected prisms with capsules at two settings. The default
helix uses 100% volume, 75% coil radius and 1.5 turns. The wide helix uses the
passage settings. Each value is a median over 11 paired runs after two warm-ups,
alternating run order. Times are milliseconds per uncached shape construction
and disposal (batches of 48), or per `PhysicalWorld.ProcessPhysics` step (240
steps at 60 Hz). The physics cases reuse shapes, prescribe velocities outside
the timed section and record contacts. There is no rendering or metabolic work.

| Workload | Default, prisms | Default, capsules | Wide, prisms | Wide, capsules |
| --- | ---: | ---: | ---: | ---: |
| Build one collider | 2.954 | 0.034 | 3.790 | 0.050 |
| 128 freely moving helices | 0.496 | 0.493 | 0.493 | 0.494 |
| 64 helices and 64 small cocci | 3.133 | 2.559 | 3.308 | 2.505 |
| 64 colliding helix pairs | 0.934 | 0.898 | 2.261 | 3.103 |

The mixed scene alternates axial and side approaches. Passage reduces the number
of contacts, especially for wide coils. Wide helix pairs cost 37% more per step.
Using every mesh ring in the first trial cost 67% more even for default pairs.
The final sampled masses agree within 0.001%. The Y-axis torque response changed
by 6.4% for the default and 1.6% for the wide helix. See `bench20.log` and
`Benchmark.cs.txt` in the capture directory. How frequent are sustained contacts
between wide coils in ordinary gameplay?

### Speculative cells

**M5.** The Speculative family has two reversible routes. Start a generation as
a square to grow a cube, or as a horseshoe to close a torus. Start as a torus
to twist a Möbius strip. The editor charges 15 MP per step, 0.2 MP per shaping
percentage point and 5 MP to reverse a twist. Only one step from the inherited
form is available per visit outside freebuild. These are speculative body plans.

| Form | Controls | Geometry |
| --- | --- | --- |
| Cube | Angularity 20–100%, shared with the square, initially 80% | Six rounded faces. The inner cube spans 0.95 times the angularity fraction of the total width. Three faces are visible from above. |
| Torus | Ring radius 20–100%, initially 60% | Circular section. Centreline radius in section radii is 1.75 + 0.025 per percentage point. |
| Möbius strip | Inherits ring radius. Band thickness 20–100%, initially 45%. Choose either twist direction. | Elliptical section. The minor to major radius ratio is 0.08 + 0.0035 per thickness point. Rotate the section half a turn around the ring. |

[BacterialShell](../../../src/microbe_stage/BacterialShell.cs) integrates signed
volume and area from closed triangles. Scale the shell to the inherited volume.
The Möbius strip's **middle surface** has one side. Its membrane encloses a
finite thickness, with opposite points of the last and first sections joined.
Both loops share one cytoplasm and retain the same expression and protein rules.
Project the inner and outer contours with opposite winding so swimming cost and
point tests exclude the central water. The uptake halo remains elliptical.
The chromosome and internal sheets follow the unrolled ring. Mesh-based organelles
occupy the broad section. Sample moving cytoplasm, vesicles and pigment noise in
continuous cell coordinates. Using the unrolled angle for those fields left a
visible seam at ±π. Pigment belts complete a whole number of repeats per loop.
The daylight and wireframe close-ups in `reports/lab/m5-seam/` compare the join
before and after this correction, including the Möbius strip.

Jolt uses one convex hull for a cube and 24 convex sectors in one rigid body for
either loop. Correct density for the measured hull volume and individual scale.
The two twists have different heights at the same horizontal position and need
separate collision cache entries. The editor and the stage share the same mesh.

The geometry sweep covers 17 cubes, 17 tori and 289 combinations of radius and
thickness. Tests check closed edges, volume, water in the aperture, contact on
opposite sides of the stage plane for the two twists, editor controls and saves.
In the Godot 4.8 captures under `reports/lab/m5-morphology/`, the three default
shapes at relative volume 2 differ in collision mass by less than 0.001% at
equal density. The lower row rotates for inspection only. Starting from a torus,
the editor charged 15 MP for the strip, then 17 MP for 85% radius, 80% thickness
and reversing the twist. Undo restored the torus and the original MP balance.
How should local uptake change when nutrient-rich water occupies the opening?

## Cell appearance

**After `401e01f0c9`.** [CellAppearance](../../../src/microbe_stage/CellAppearance.cs) mixes colours by
the cytoplasmic space each installed system demands, including inherited expression. Most systems
use the colour on their card. Light harvesters use the reflected bands of their selected pigment,
normalised to the strongest band. Pigment upgrades therefore change the mixture even in darkness.
The palette and optical weights are visual choices. Changing yield, available substrates or
illumination does not change the amount of installed machinery.

The pale blue cytoplasm anchor contributes one quarter as much tint per unit as other systems.
Its basal 20% of volume is clear. The cloudy texture fills the remaining space in proportion to
demand, saturating at 100% total load. At reference volume, acetogenesis raises total use to 50%
and doubling its expression raises it to 80%. Increasing cell volume dilutes the same investment.
Placed structures in nucleated prototypes use expressed hex area instead. Temporary copies during
division contribute neither tint nor cloudiness.

The editor previews expression during a drag. Saved manual colours and old colour actions no longer
override the layout. Auto-Evo skips the former RGB draws to preserve seeded outcomes. Wild individuals
retain [small hue shifts](population_and_ecology.md#visible-variation-within-a-clade). Wireframe Mode
keeps the cool outline, DNA and organelle contours visible through the same moving clusters.

The Godot 4.8 comparison in `reports/lab/cell-pigmentation/` shows eight equal-volume cells in
epipelagic daylight and dark vent water. The three-pathway cell combines acetogenesis, nitrogenase
and rusticyanin at 96% total load. The three thylakoid cells differ only in pigment at 68% load.
Wireframe Mode makes warm mixtures harder to distinguish. `PhotosynthesisTests` covers the mixture
and dilution. `WaterOpticsTests` checks the expression preview and restoration in both views.

All 44 biological snapshots matched the pre-change build over ten 50 Myr intervals, including
generation zero. The [comparison](../verification.md#biological-comparison) used NoThermosynthesis
101 with phototrophy disabled, PondOrigin 2404 and SunlitOrigin 101 and 51015 with phototrophy enabled.
How well can players distinguish closely related mixtures when zoomed out in a crowded vent patch?

### Dispersed bacterial proteins

**After `5ee0da4127`.** The twelve protein systems in
[the registry](../../../simulation_parameters/microbe_stage/organelles.json) contribute pigmentation
and packing without a separate model or a flow obstacle. This includes
thylakoids and rhodopsin. External appendages and distinct organelles such as chloroplasts retain
their models. The same eight cells appear in both views under `reports/lab/dispersed-proteins/`.

Rupture includes the proteins' construction costs in the shared food budget. A bacterium with only
dispersed systems leaves ordinary cytoplasmic fragments according to its volume. Older saves with a
protein queued for release give that portion to a fragment once. [Marine snow](play_area.md#marine-snow-appearance)
uses the fragment mesh to identify a donor and displays the material as detritus.
Basal cytoplasm and thermosynthase stay excluded as sources, preserving the previous 25 eligible
definitions. `MicrobeDeathSystemTests` checks the fragments, remaining food and eligibility.
`WaterOpticsTests` checks that acetogenesis leaves the flow map clear in both views.

The four seeded comparisons above matched the pigmentation build at all 44 biological snapshots.
The lab checks population history. It does not measure which sizes of scavenger reach each fragment.

### Membrane pigmentation

**After `1db49f16de`.** [CellAppearance](../../../src/microbe_stage/CellAppearance.cs) accumulates
each system's tint twice using the expressed interior and surface demands from
[BacterialPhysiology](../../../src/microbe_stage/BacterialPhysiology.cs). Copies add their individual
investments. The cytoplasmic colour still represents the species in single-colour displays.
The membrane uses its own mixture, with the same individual hue shift. Neither depends on current
turnover. Nucleated cells retain their area-based mixture.

The basal membrane and nutrient capture sites count towards surface occupancy. They contribute
a weak blue background at the same quarter strength as the cytoplasm anchor. Organic transport
sites contribute [teal and amber pigment](#exoenzymes-on-the-membrane). The membrane's coverage
sets the width and intensity of the tinted edge. Both coverage and interior packing saturate at full
capacity. Each mixture uses all the demand even above capacity so a late addition still has a share.

At reference volume, one unit of acetogenesis and one of rhodopsin occupy 30% and 12% of the
interior and 6% and 28% of the surface. Including the anchor gives
62% cytoplasm and 38% membrane use. Acetogenesis contributes 71% of the two systems' interior
pigment and rhodopsin contributes 82% of their surface pigment.

Earlier captures that specify a nutrient transport share predate removal of the general
membrane reservation. The two Godot 4.8 captures in `reports/lab/membrane-pigmentation/`
compare the same cells in daylight and dark vents. The lower row uses volume 8,
elongation −15, nutrient transport share 5% and half
display scale. Eleven systems at baseline expression fit without overbooking. Ten green thylakoids
and one purple pump give thylakoids 93.0% of the two pigments' interior weight and 92.6% of their
surface weight. `PhotosynthesisTests` also checks both extremes under overload. `WaterOpticsTests`
checks expression previews and restoration of both colours. The shared membrane calculation
preserved all 44 biological snapshots in the four worlds above against the dispersed protein build.

How much of that contrast remains visible in a crowded field at maximum camera height?

### Procedural thylakoids

**After `c5bfb9942f`.** The [membrane shader](../../../shaders/Membrane.gdshader) draws
[paired sheets](../../../shaders/Cytoplasm.gdshaderinc) inside bacteria with thylakoids
(`chromatophore`). The sheets follow the resting capsule's axis, width, taper and curvature.
They flex with the envelope while fluid moves past them. They add no collision geometry,
flow obstacles or debris. Wireframe Mode draws the same contours in the dark.

Each copy contributes its expressed interior demand and its own green, red or purple pigment.
The sheets occupy a share of the space left after basal cytoplasm. Above capacity they retain
their fraction of total non-basal demand. Other systems still colour the body and outer membrane.
In the original concentric arrangement, increasing expression extends short arcs and adds
layers towards the centre. The limit of six concentric layers and the fade at small screen
sizes are rendering choices. See [inherited arrangements](#inherited-thylakoid-arrangements)
for other ways the sheets fill the cell.

The Godot 4.8 captures under `reports/lab/thylakoids/` compare spheres and rods (elongation −40)
at relative volume 2 and nutrient transport share 10%. At 1×, 2× and 4× expression, thylakoids
use 10%, 20% and 40% of available interior space. Total cytoplasm use including the anchor is
28%, 36% and 52%. The `shapes-` captures compare the three pigments at 4× with taper 80 or
curvature 80. Both sets use epipelagic daylight and dark vents.

`PhotosynthesisTests` covers mixed pigments, volume, overbooking and division duplicates.
`WaterOpticsTests` checks the expression slider, restoration and changes to the cell's shape.
All 44 biological snapshots matched the membrane pigmentation build in the four worlds above.

### Rhodopsin patches

**After `757f62ce22`.** [CellAppearance](../../../src/microbe_stage/CellAppearance.cs) uses the
expressed surface demand of all rhodopsin pumps divided by the cell's membrane capacity. If
the surface is overbooked, each system gets its proportional share of the total demand,
including the basal membrane and organic transport sites. The pump pigment comes from the pathway.
Purple thylakoids alone produce sheets without patches.

The [membrane shader](../../../shaders/Membrane.gdshader) places the patches on the resting
surface so they move with the cell. Higher expression expands and joins patches. The pattern
approximates the area fraction, with stronger colour at the rim and translucent patches across
the upper surface. Fine detail fades with distance, leaving the existing membrane mixture.
The pump's [inherited pattern](#inherited-rhodopsin-patches) now determines where patches form.

The Godot 4.8 captures in `reports/lab/rhodopsin/` use epipelagic daylight and dark vents.
At relative volume 2.5 and nutrient transport share 10%, pumps at 1×, 2× and 4× expression
take 15%, 30% and 61% of the spherical membrane. Rods with elongation −40 have more surface
at the same volume. The same pumps take 13%, 27% and 54% alongside 2× green thylakoids.
The `pigments-` captures hold volume at 2 and compare 2× green, red and purple thylakoids
with and without 2× rhodopsin.

`PhotosynthesisTests` covers demand, dilution with surface area, competing systems and overbooking.
`WaterOpticsTests` checks the editor preview and restoration in both views. All 44 biological
snapshots matched the thylakoid build in the same four seeded worlds. How well do the two
purple structures remain distinguishable at the normal swimming distance?

### Exoenzymes on the membrane

**After `1c4c54e6e`.** Teal pores mark dissolved organic uptake. Amber heads with a
central cleft mark extracellular digestion. [CellAppearance](../../../src/microbe_stage/CellAppearance.cs)
splits the organic transporters' existing pigment weight in proportion to the two
protein shares. The hydrolases add no extra membrane cost. Cytoplasm colour, molecular
rates and the surface area occupied by rhodopsin are unchanged.

[ExoenzymeSurface](../../../src/microbe_stage/ExoenzymeSurface.cs) samples the resting
mesh by triangle area and spaces the sites apart. Each percentage point on either
dial adds 20 sites of that type on the ancestral sphere. Other shapes scale that
count by relative membrane area, rounded to the nearest whole site per point.
At 15% DOM and 10% POM the sphere carries 300 pores and 200 hydrolases over its
entire surface. The [shader](../../../shaders/Exoenzymes.gdshader) reveals each
type independently on one shared mesh per shape. Existing sites stay in place
when either dial changes. They follow membrane motion and filament bending.

In both views the sites look like translucent teal and amber dots up to four pixels across.
During [DOM uptake](play_area.md#organic-background-and-cloud-sources) a soft teal halo
surrounds each pore. Brightness follows the square root of soluble import per unit
surface area, reaching its limit at the fully exposed 15% transport rate. Smoothing
over about 80 ms keeps the fixed simulation ticks from showing through.
The [digestion pulse](play_area.md#contact-digestion) briefly restores opacity near
the active hydrolase and dims nearby teal halos. At higher magnification, Wireframe
Mode resolves the dots into rings and forks. At field scale the dots fade into the membrane pigment.
Site counts and colours are illustrative. The models have no collisions and do
not restrict where the cell can feed.

[WaterOpticsTests](../../../test/microbe_stage.tests/WaterOpticsTests.cs) counts
the sites at each threshold on a small rod and two sizes of sphere. Godot 4.8
comparisons in `reports/lab/enzyme-translucency/` use the editor preview at 5/0, 10/5
and 15/10 percent DOM/POM expression. Separate views hold each dial steady in turn
and show curved cells and contact feedback. The `reports/lab/dom-uptake/` previews
hold expression at 10/5 and compare 0%, 16% and 100% of that cell's maximum DOM rate
in daylight and Wireframe Mode. The combined view adds a POM contact on the right.

### Sulfur granules

**After `ba35754d8`.** A fresh sulfide phototroph has its inherited pigment. Pale yellow
granules appear as it [retains elemental sulfur](metabolism.md#elemental-sulfur).
[MicrobeShaderSystem](../../../src/microbe_stage/systems/MicrobeShaderSystem.cs) reads the
amount on each living cell. At 300 amol of S atoms per reference cell volume the visual effect
saturates. This is a display choice, roughly one full reference sulfide buffer. The full
amount remains available for partitioning at division.

The original [cytoplasm shader](../../../shaders/Cytoplasm.gdshaderinc) arrangement uses
an off-centre pocket, a smaller pocket that appears later and a few isolated grains in the
bacterial rest shape. Each grain grows from its own onset and magnifies the detail beneath
it. Bending the pocket anchors with the cell keeps the grains round. The [inherited sulfur
pattern](#inherited-sulfur-deposits) now determines where the grains appear.

The Godot 4.8 captures in `reports/lab/sulfur-granules/` compare reference-volume spheres
and rods with elongation −40, all with 2× sulfide phototrophy. The columns use 0, 75 and 300
amol of sulfur produced by the live reaction under controlled light and donor supply.
The same six cells appear in daylight and dark vent wireframe mode.

`ProcessSpeedTests` checks deposition against sulfide withdrawal. `MicrobeSavingTests`,
`MicrobeReproductionSystemTests` and `WaterOpticsTests` cover older saves, partitioning
and dilution with cell volume. All 44 biological snapshots in the four seeded worlds above
matched the rhodopsin build.

### Iron deposits

**After `42248166f`.** [Iron oxidation](metabolism.md#ferric-iron) leaves a rust-coloured
crust on the bacterial membrane. [Membrane](../../../src/microbe_stage/Membrane.cs) scales
retained iron by the same relative area used for substrate buffers. The display saturates at
260 amol of Fe per reference surface area, close to one full ferrous buffer. A rod presents
more area than a sphere of the same volume, so an equal amount gives a lighter coating.

The [shader](../../../shaders/Membrane.gdshader) anchors irregular patches to the resting
envelope. The [inherited pattern](#inherited-iron-deposits) fixes the growth sites.
Angular flakes grow together as the cell oxidises iron. The facets fade with
distance. Yellow sulfur granules remain inside and still scale with volume.

The Godot 4.8 captures in `reports/lab/iron-deposits/` show reference-volume spheres and rods
with elongation −40 in epipelagic daylight and dark vent wireframe mode. All have 1×
photoferrotrophy. The columns compare 65 and 260 amol of Fe, then 260 amol of Fe alongside
225 amol of S from 1× sulfide phototrophy. The study used the live reactions with controlled
donor and light supply, then displayed the retained amounts on the same cells in both views.

`ProcessSpeedTests` covers both iron pathways and simultaneous sulfur deposition.
`MicrobeSavingTests`, `MicrobeReproductionSystemTests` and `WaterOpticsTests` cover earlier
archives, partitioning and the different effects of area and volume. The four seeded worlds
above matched the sulfur build at all 44 biological snapshots. How much oxidised iron
should remain attached to the envelope over the lifetime of a cell?

### Mineral shedding

**After `75bee6f61`.** In the live stage, [mineral shedding](../../../src/microbe_stage/MineralShedding.cs)
shows the retained amounts even after the visible deposits saturate. Ferric iron flakes
break away near the main growth site. Amber sulfur beads emerge from the first granule.
Each mineral has its own clock. A cell with 260 amol of Fe or 300 amol of S releases one
burst per second of that mineral. Twice the amount gives twice the rate. Above that, the
rate approaches three bursts per second. These are visual tuning values.

Particles follow the moving envelope until release. A brief outward impulse decays as the
[local water current](../../../src/microbe_stage/systems/FluidCurrentsSystem.cs) carries each
particle away. The stage draws up to 768 flakes and 192 beads, which fade after about
three to five seconds. Turning off background particles clears both batches. The effect
leaves the cell's stores and surrounding chemistry unchanged.

The Godot 4.8 capture in `reports/lab/live-shedding/` shows an iron-coated sphere,
a sulfur-bearing sphere and a rod with both deposits in epipelagic daylight and dark
vent wireframe mode. All three retained their starting amounts throughout both views.
`WaterOpticsTests` checks emission rates, persistence after detachment and drift in the
active current field. All 44 biological snapshots from the four seeded worlds above
matched the iron deposit build.

### Conserved visual traits

**After `f256a2081`.** [ConservedVisualTraits](../../../src/microbe_stage/ConservedVisualTraits.cs)
records the ancestry of visual patterns separately from the cell's physical traits, expression
and pigments. The first renderer to use these seeds is the [nucleoid](#nucleoid-folding).

The nucleoid, envelope and cytoplasm inherit the founder's patterns from the start.
Every ex novo discovery immediately establishes a conserved pattern for the acquired
system. Its seed comes from the world seed, time, recipient ID and system name, so
independent discoveries can differ even in the same clade.

When a new clade receives its permanent world ID, each pattern inherited from its
parent has an independent 1 in 24 chance of changing. A changed pattern passes to
descendants under the same rule and can change again at a later split. All copies
of a system with the same origin share one outcome regardless of expression or copy
count. The frequency is a visual convention. Mutation trials, replacement in place
and individual births leave the patterns alone.

A horizontal transfer copies the donor's current system pattern intact. Only later
splits can change that pattern in the recipient lineage. The recipient's cellular
patterns follow their usual inheritance rules. Expression and protein upgrades still
start at their normal defaults. The editor records the origin on placement, so a
change of destination before committing cannot change the source. A player who
removes and later reinstalls a known system retains its pattern. A completed
endosymbiosis takes the origin of the donor system that unlocked the organelle.

The patterns use 16 bytes per clade or cell type and four per template. The player's
unlock history also remembers origins for developed systems. Earlier archives cannot
recover individual discovery events and use a common starting pattern per definition.
Only visual cache keys include these seeds. No simulation random stream, per-cell state
or ancestry traversal is needed.

`OrganelleDiscoveryTests` covers inheritance, independent origins, transfers and save
round trips. `MicrobeEditorTests` checks placement, duplication and undo. Compared with
`f256a2081`, all 44 biological snapshots from the four seeded worlds above matched.
At generation ten, `world.bin` grew by 0.15% to 0.75% across those worlds. A copy of the
old SunlitOrigin 101 checkpoint advanced to generation eleven and, after another reload,
to twelve. The local results are in `reports/lab/conserved-traits/`.

With the chance moved to inherited patterns, the same 44 snapshots matched the
initial trait implementation. Its generation ten checkpoint also advanced through
two reloads to generation twelve. See `reports/lab/conserved-changes/`.

### Nucleoid folding

**After `866dbec79`.** [MicrobeVisualsSystem](../../../src/microbe_stage/systems/MicrobeVisualsSystem.cs)
uses the inherited nucleoid seed when setting up a bacterial membrane. Two bits select
an axial coil, open ring, rosette or paired folds. The other bits vary the phase, spread
and skew of the turns. These shapes are visual conventions. Paired folds do not indicate
replication, and changing the pattern has no effect on the cell's metabolism or growth.

[The cytoplasm shader](../../../shaders/Cytoplasm.gdshaderinc) projects the folds into
the same capsule coordinates as thylakoids and iron deposits. They follow elongation,
taper and curvature. Individual motion shifts the strands slightly. It leaves the
inherited geometry recognizable across cells, daylight and Wireframe Mode. The pattern
replaces the previous axis uniform and needs no extra save data. Background vent mat
cells have no species ancestry and use the default coil.

Godot 4.8 captures in `reports/lab/nucleoid-variants/` pair each sphere with an
equal-volume rod in epipelagic daylight and dark vents. World seed 101 uses founders
7, 2, 1 and 5 with acetogenesis and rod elongation −32. The `curved-` set uses seed 102,
founders 3, 1, 9 and 2 with rhodopsin and thylakoids, elongation −60, taper 35 and
curvature 78. `WaterOpticsTests` checks the material across shapes, lineages, views
and reuse of a preview. All 44 biological snapshots from the four seeded worlds
above matched `866dbec79`. Readability at ordinary play zoom remains to be assessed.

### Inherited thylakoid arrangements

**After `c4c5e415d`.** The `chromatophore` template's `VisualOrigin` selects concentric
sheets, two parallel banks, radial fans or paired spiral whorls. The remaining bits vary
phase, spacing and skew within each arrangement. Independent discoveries can look different.
A horizontal transfer carries the donor's sheets while the host keeps its own nucleoid.
The usual 1 in 24 chance of a change at a later clade split applies to each pattern.

All copies share one arrangement. Each contributes its own expressed demand and pigment.
`CellAppearance.ThylakoidPacking` controls how far the sheets grow. Parallel banks extend
along the cell and add layers inwards, fans reach in from the perimeter and whorls gain
turns around two centres. The shader follows the resting capsule's elongation, taper and
curvature. These arrangements illustrate the same system and have identical gameplay costs.
The material receives one extra vector at setup. The shader evaluates only the nearest
sheet at each pixel. This needs no additional save data or per-frame CPU work.

Godot 4.8 captures in `reports/lab/thylakoid-variants/` use world seed 101 and founder 1's
nucleoid throughout. The four system origins use time 250000000 and recipient IDs 5, 1, 6
and 8 respectively. Each cell has the cytoplasm anchor and green thylakoids. Spheres and
rods (elongation −40) have relative volume 2 and nutrient transport share 10%. Slider values
1, 11 and 31 give 1×, 2× and 4× expression. The sheets use 10%, 20% and 40% of the available
cytoplasm, bringing total use to 28%, 36% and 52% with the anchor. Both shapes appear in
epipelagic daylight and in dark hydrothermal vents with Wireframe Mode enabled.

`WaterOpticsTests` checks that system and host patterns remain independent across changes
in morphology, expression, view and preview species. All 44 biological snapshots from
the four seeded worlds above matched `c4c5e415d`. How well can the four arrangements be
distinguished at ordinary play zoom?

### Flagellum and pilus colours

**After `55bc227dbc`.** Each clade carries two hues. Founders start with teal flagella
(160°) and amber pili (30°). At each split, [ConservedVisualTraits](../../../src/microbe_stage/ConservedVisualTraits.cs)
shifts each hue from its immediate parent's value by 1–24° in either direction, wrapping
at 360°. Each draw uses the world seed, permanent child ID and a separate key for the
appendage. The cap is a visual choice. Ordinary births and edits within a clade keep both hues.

The two offsets occupy four bytes per clade or cell type. They drift even when a system
is absent. A transferred coil or shaft keeps the donor's profile and uses the recipient's
colour. All motors share one tint and all fibres share the other. Body pigments, individual
variation, expression and upgrades leave the tints alone. The editor, photos and live cells
use the same colours, including in Wireframe Mode.

The Godot 4.8 captures in `reports/lab/appendage-colours/` compare two lines from founder 3
in world seed 101. The first children use IDs 6 and 7, followed by alternating IDs through
28 and 29. After 12 splits, the flagellum and pilus hues are 187° and 12° in line A and
218° and 334° in line B. `OrganelleDiscoveryTests` checks 64 consecutive splits and
replays. `WaterOpticsTests` and `OrganelleUpgradeTreeTests` check the material colours
when switching cells or editing either system. How well do small shifts distinguish
neighbouring clades at normal swimming distance?

### Inherited bacterial flagella

The [bacterial model](../../../src/microbe_stage/BacterialFlagellum.cs) uses the flagellum
template's `VisualOrigin`. Its low two bits select an open coil, tight coil, tapered coil
or flared coil. The remaining bits vary pitch, coil radius and filament thickness.
Horizontal transfer and clade splits follow the same visual inheritance rules as thylakoids.

The [shader](../../../shaders/BacterialFlagellum.gdshader) shapes a shared mesh into a motor,
bent hook and rotating helical filament. The existing upgrade range of −1 to 3 gives an axial
filament length of 0.5× to 2.5×. Longer filaments gain turns at a fixed pitch. The motor and
hook keep their dimensions. These are visual proportions. Nucleated cells retain their
original animated model and individual flagella.

**F1.** A bacterium can inherit one flagellar system. Its arrangement and length travel
together in `FlagellumUpgrades`. All its motors share the coil profile and swimming speed
with a different rotation phase at each site. The system has one protein investment and
originally had a single length-dependent forward thrust and ATP cost.

**F2.** [FlagellarDistribution](../../../src/microbe_stage/FlagellarDistribution.cs)
stores the arrangement, total motor count, spread and inclination. The F1 counts are the
defaults. These controls initially changed the rendering only.

| Arrangement | Motor sites | Default | Allowed total |
| --- | --- | --- | --- |
| Monotrichous | Rear pole | 1 | 1 |
| Lophotrichous | Rear tuft | 3 | 2–6 |
| Amphitrichous | One at each pole | 2 | 2 |
| Amphilophotrichous | Equal tufts at both poles | 6 | 4–12, even |
| Lateral | Pairs along the flanks | 4 | 4–10, even |
| Peritrichous | Above and below the midplane | 6 | 4–12 |
| Equatorial | Around the midplane | 6 | 4–12 |

Spread runs from 0 to 100%. It opens a tuft, separates lateral rows along the body,
widens the latitude range of dispersed sites or distributes a rear cluster around the
equator. Inclination adds −45° to +45° of elevation relative to each resting shaft.
Local clearance can limit or redirect a tilt. Crowded sites on a narrow tip move to
nearby free mesh vertices. The cache key includes distribution and excludes length.

**F3.** [FlagellarDrive](../../../src/microbe_stage/FlagellarDrive.cs) uses the
`flagellum.Components.Movement.Propulsion` profiles in
[organelles.json](../../../simulation_parameters/microbe_stage/organelles.json).
The coefficients are game balance assumptions. Each bundle has axial, reverse and
transverse thrust and a signed steering moment. The local longitudinal axis follows
the placement convention, including transverse rods. A rear tuft favours forward
swimming, opposing tufts can reverse, flank rows can strafe, dispersed motors provide
all-round propulsion and a belt gives the strongest steering at the reference settings.

At neutral length, unit thrust is the original single motor and unit running cost is
6 ATP/s. Relative to the pattern's default count, thrust grows with the square root
of abundance and ATP draw grows linearly. Inclination projects thrust onto the swimming
plane. Wider spacing trades axial thrust for lateral thrust and a longer effective
steering arm. The torque model approximates coordinated motors with an effective
couple scaled by body radius. It does not resolve each filament's flow or mesh contacts.
The native controller sets angular velocity each step, so the moment augments the
commanded turn rate before body drag. An aligned run has no steering demand.

Running load uses the magnitude of supported movement input. Turning adds a separate
load proportional to yaw demand, including when stationary. A single ATP withdrawal
scales both outputs by the funded fraction. Passive movement and turning remain
available when the motor stalls. F3 kept the original protein allocation, inherited
coil variants and Auto-Evo strategies.

**Flagellar occupancy.** The [capacity calculation](metabolism.md#flagellar-occupancy)
now counts the actual motors and their filaments on top of the shared machinery.
Length uses the same multiple of the standard filament in the model and in protein
demand. Only the drive normalises count by the arrangement's default abundance.

In `reports/lab/f3-flagella/`, `poses.csv` records eight live Microbe Stage rods at
60 frames/s, volume 2.6, default length and counts. Each trial starts at rest with
currents off and ATP replenished. The Godot replay uses recorded positions and headings.
Over 0.90 s the rear tuft travelled 2.59 times as far forward as the unflagellated rod,
paired tufts 2.38 times as far in reverse and lateral rows 2.23 times as far sideways.
The belt crossed 90° in 6 frames, compared with 15 for the reference rod.

The [layout](../../../src/microbe_stage/BacterialAppendageLayout.cs) caches roots and
directions on the resting 3D membrane. Tube ends supply poles even inside a spiral.
For other forms the long axis or the cell's forward axis defines the poles. A belt on a
ring starts its searches within the band. On concave cells the motor tests inclinations
for clearance past nearby tissue. The shaft and coil have no individual collision bodies.
Each root follows the local bend and the same [surface motion](../../../shaders/MembraneMotion.gdshaderinc)
as the membrane. Scaling the cell also scales the attached assembly.

The [placement tests](../../../test/microbe_stage.tests/FlagellarLayoutTests.cs) cover
20 forms at 0.35×, 1× and 8× volume. Across 420 layouts, all 1,680 roots touched the
rendered triangles, occupied distinct sites within their layout and had an unobstructed
resting shaft axis. The Godot 4.8 comparisons in `reports/lab/f1-flagella/` use a
1.5× volume rod and an open coil at 1× length. The Microbe Stage swimming capture uses
a 2.6× volume rod with two tufts and 1.225× length.

The F2 sweep adds maximum abundance at all four combinations of spread and inclination
limits for each size and form. All 14,880 roots across 2,100 layouts passed the same
attachment, separation and shaft checks. These checks do not simulate contact between
rotating filaments. The Godot comparisons in `reports/lab/f2-flagella/` hold the coil
and length constant. The Microbe Stage capture shows eight lateral motors at 85% spread,
+20° inclination and 1.275× length.

Godot 4.8 captures in `reports/lab/bacterial-flagellum/` use world seed 101, founder 3 and
system origins acquired at time 250000000 by recipients 8, 3, 2 and 1 respectively. The four
cells have the same cytoplasm anchor and thylakoids. The daylight and vent comparisons use
1.75× length and the same full swimming animation speed. The tight coil also appears at
0.5×, 1×, 1.75× and 2.5× length. In the Microbe Stage, a rod at 2.6× volume with
the open coil accelerated from 0.25 to 2.3 animation speed on forward input. The
motor slowed again as the cell depleted its ATP.

### Inherited bacterial pili

**After `9b213b4c0a`.** Each ordinary bacterial [pilus](../../../src/microbe_stage/BacterialPilus.cs)
has a membrane collar, a fine ribbed shaft and a rounded contact tip. The low two bits of
the system's `VisualOrigin` select a straight, bowed, S-shaped or hooked shaft. The other bits
vary the direction and extent of the bend, fibre thickness and spacing of the ribs. Copies
share one profile. Horizontal transfer carries the donor's profile and descendants retain it
subject to the usual 1 in 24 chance of a new origin at a clade split.

The [shader](../../../shaders/BacterialPilus.gdshader) shapes one shared mesh per attachment.
Pili and flagella sample the same membrane displacement at their respective roots.

`WaterOpticsTests` covers copies, preview reuse, wireframe mode and attachment on flexible
cells carrying both pili and flagella. Godot 4.8 captures in `reports/lab/pilus-model/` use
world seed 101, founder 3 and origins acquired at time 250000000 by recipients 6, 3, 1 and 2
respectively. The comparisons show spheres in daylight and vent wireframe mode, curved rods
and rods with the same open-coil flagellum.

**Distribution after `779f76d02`.** A bacterium expresses one pilus system. Its
[PilusUpgrades](../../../src/microbe_stage/PilusUpgrades.cs) store the arrangement, total
number of fibres, spread and inclination independently of the shaft profile. New systems
start with one front pilus. Either pole can carry 1–6 fibres. Bipolar tufts split 2–12
evenly between the ends. Lateral rows split 4–10 evenly between the sides. Peritrichous
and equatorial patterns place 4–12 fibres around the body. Spread (0–100%) changes tuft
width, lateral extent, separation above and below the midplane or coverage of the belt.
Inclination (−45° to +45°) yields to membrane clearance.

The [surface sampler](../../../src/microbe_stage/BacterialAppendageLayout.cs) uses the
resting mesh. Dispersed pili sample along the length of rods and follow curved centrelines.
Each root and axis also position a Jolt contact cylinder. The cylinders divide the mass
of one system equally. [Occupancy](metabolism.md#pilus-occupancy) counts each fibre
and applies the two strength settings once per system.

**Contact after `e8f1ef9e6`.** Pili on bacteria and nucleated cells make physical contact
without dealing damage. A collision with a fibre alone cannot trigger engulfment or a toxin
hit. Nucleated cells retain individual attachments. The injectisome upgrade has been removed.
Pili alone provide no attack or defence. Protection requires a completed attachment.

Godot 4.8 captures in `reports/lab/pilus-distribution/` hold the bowed profile constant
(seed 101, recipient 3, time 250000000). Rods (−42, 15, 5) and spheres show front, rear,
bipolar, lateral, peritrichous and equatorial patterns with 5, 5, 8, 8, 10 and 10 fibres
respectively at 70% spread. The editor sequence changes four front pili to ten peritrichous
pili at 65% spread and +20° inclination, then undoes, redoes and reopens the edit.

**Pili alongside flagella.** At rest the longest tip reaches 1.65 membrane units, down from 3.3.
The default flagellum reaches 4.2 units. Pilus radii span 0.040–0.052 model units, down
from 0.072–0.096. Narrower collars, shorter bends and rounded ends retain the four
inherited profiles. Contact cylinders now run from collar to tip, with a 40% smaller
radius and the same total system mass. These dimensions are visual and gameplay choices.

Flagellar motors keep their sites. For each pilus the sampler checks the hook and rotating
coil along the shaft. When necessary it searches nearby mesh vertices for a clear site.
It favours the requested cap or flank and a clear gap in the overhead view. A cell seen
from another angle can still show one fibre passing in front of another. The layout
cache distinguishes a missing flagellum from the default single rear motor.

In `reports/lab/pilus-pairs/` the six pilus arrangements above share a cell with 1, 3,
2, 4, 6 and 6 open-coil flagella respectively (origin `0x8A4BCAB0`, default length,
70% spread where adjustable). Godot 4.8 renders show rods and spheres in daylight
and rods in vent wireframe mode. A separate sweep covered all 42 arrangement pairs
at maximum counts on 20 forms. At 0.35×, 1× and 8× volume the respective spread and
inclination settings were 0%/+45°, 50%/0° and 100%/−45°. In 2,520 layouts no resting
pilus axis crossed the membrane, and 17 samples per shaft cleared the motor and coil
envelope. Bending during motion and projection from every view were outside that sweep.

### Pilus encrustation

**After `7ad0b8711`.** The ancestor starts with six straight peritrichous pili, adhesive
strength 1 and locomotive strength 2. New pilus systems start at 0 on both dials.
A step up costs 5 MP and a step down costs 2 MP. Shared machinery occupies 2% of each
reference membrane and protein budget. Each fibre adds 0.5 percentage points to both.
Adhesion adds 4% protein and 1.2% membrane per step. Locomotion reverses the two costs.
Construction materials scale with the two strength settings independently of fibre
count. Passive fibres need no extra ATP at rest.

Adhesive strength 1 unlocks **R** and the pilus button. Press to stop swimming and
attach over two simulation seconds. Press again to cancel or detach. Once attached,
levels 1–5 reduce incoming HP damage by 50–90% and [cell maintenance](metabolism.md#cellular-maintenance)
by 10–50%, each increasing by ten percentage points per level. Organic transport still
costs the full amount. Colonies use the strongest adhesive
system, breaking ties by locomotion. Protection applies once per member and ends on
release. Fibre abundance and placement do not multiply either bonus.

Use the movement controls to crawl once attached. Level 0 holds position. On the bed,
the cell takes [short pulls](play_area.md#pilus-ground-alignment) and stops while its
pili reach ahead. Each locomotive level adds 1.2 world units per second and 0.1 times
the ordinary base swimming ATP rate averaged over complete strokes at full input.
The first pull can be shorter. Insufficient ATP limits distance. Crawling follows
a wall or a moving particle, or tracks the bed relief. Short steps check for solid
rock and missing ground before moving the anchor. Reaching a fissure stops motion
without releasing the cell. Detach to swim across.

In open water pili provide no thrust. Without a flagellar motor or an undulating
body a cell retains 10% of the usual base thrust. The editor and Auto-Evo use the
same reduction. [Auto-Evo](auto_evo.md#pilus-use) estimates the share of time on a substrate.

[Attachment](../../../src/microbe_stage/PilusAttachment.cs) requires a solid bed at the
cell's position. Vents use the shared triangular height samples. The fissure lip at a
normalised fault height of −0.13 bounds the usable shelf. Seafloor, tide pools, coasts,
estuaries and caves currently have continuous beds. Open water and ice shelves do not.

Streamed vent walls, terrain rocks and floating chunks within reach take precedence
over settling on the bed. A chunk carries its passenger as it moves and turns. Losing
the support, entering engulfment, changing patches or changing colony membership breaks
the attachment. Colonies use one anchor. Retraction moves the live target along the
swimming plane. A translucent membrane marks it while the cell appears on the bed.
The reference shelf lies ten world units below the plane. The large-scale fault sets the vent anchor
depth. The [visible cell and its pilus tips](play_area.md#pilus-ground-alignment) also
follow the fine relief of the rock. The animated shafts extend and retract during a
crawl while each contact cylinder keeps its resting length on the swimming plane.

[Godot tests](../../../test/microbe_stage.tests/EncrustationTests.cs) exercise the two
support types, interruption, HP and ATP costs. Before the change to short pulls, a
one-second Godot 4.8 run with full forward input measured 0.52 world units for the
bare reference cell. A cell with both motors attached to the bed travelled 2.40
at locomotive strength 2. A single
flagellum in open water covered 14.35. The earlier vent capture in
`reports/lab/encrustation/` follows the player from swimming to settlement and release
with both pili and flagella.

**After `f5f8f743d`.** [AI decisions](../../../src/microbe_stage/systems/MicrobeAISystem.cs)
request the same two-second attachment when resting, or when foraging with adhesive,
motile pili and no swimming motor. Flagellated and undulating cells can switch to
crawling below 30% ATP and resume swimming at 60%. Threats interrupt setup. A settled
crawler without another motor can flee under protection. After one second pushing
against an obstacle it releases and swims for at least three seconds before trying again.
In the [live AI trials](../experiments/pilus_activity.md) active swimming variants
repeatedly left during setup. Their ATP switching thresholds and the cost of those
interruptions remain open questions.

### Contractile Injector

A bacterium can carry one [Contractile Injector](../../../src/microbe_stage/ContractileInjector.cs)
system. The default is a single front site. The [distribution](../../../src/microbe_stage/InjectorUpgrades.cs)
is inherited independently of penetration. Changing it costs no additional MP. Each
collar occupies membrane space. Each loaded sheath and spike reserves protein, even
while another site is rebuilding.

| Arrangement | Default count | Allowed total | Spread |
| --- | --- | --- | --- |
| Front or rear polar | 1 | 1–5 | Open a fan at one end |
| Bipolar | 2 | 2–8, even | Open equal fans at both ends |
| Lateral | 4 | 2–8, even | Separate the pairs along the body |
| Peritrichous | 6 | 4–10 | Stagger sites above and below the midplane |
| Equatorial | 6 | 4–10 | Expand a forward cluster into a full belt |

Spread runs from 0 to 100%. Rotation turns the desired distribution by up to 45° in
either direction in the swimming plane. The [surface sampler](../../../src/microbe_stage/BacterialAppendageLayout.cs)
places motors first, then pili, then injector collars. It searches nearby points on the
resting mesh when a collar or spike would overlap another attachment. The local surface
normal sets the direction of the spike and the inward sheath. On a rounded pole the
collar can sit between vertices. At a fork, the front injector can point along one
branch. The placement search also favours a visible gap between each sheath and nearby
pilus bases and motors in the overhead view. Opposing sheaths leave
room at the centre. Their length is limited by the first exit through the membrane,
including the inside edge of a ring. A flexible filament carries each collar as it bends.

The [injector model](../../../shaders/ContractileInjector.gdshader) uses a darker shade of the
individual's membrane pigment, including in Wireframe Mode and during expression previews.
Its coral card colour stays out of both pigment mixtures. The system still counts towards
cytoplasmic packing and membrane coverage.

In the [editor preview](hud_and_editor.md#system-cards), nine ribs bunch up against the
collar and a slender tube projects beyond the membrane. The tube disappears, the spent
sheath comes apart from its free end and a new sheath grows from the collar. The
[animation](../../../assets/models/organelles/ContractileInjector.tscn) takes 2.5 seconds at default speed.
Photographs show the loaded system.

**Contact combat.** Press **T** or the injector button to arm or disarm. While armed,
the [system](../../../src/microbe_stage/InjectorCombat.cs) checks each site in layout order
from the moving collar to its fully extended tip. A pilus can cross this line without
triggering a shot. The first cell body must belong to another species. The first eligible
site fires and rebuilds. All other sites stay visibly loaded but must wait for the same
cooldown. A colony shares its leader's toggle and each cell has its own cycle.

Payload strength levels 0–3 deal 25, 30, 35 and 40 HP damage to an unprotected cell.
Each level costs 5 MP to add or 2 MP to remove. Strength increases damage and protein
demand. The layout, penetration, construction cost and rebuild cycle stay the same.

Use the struck cell's AP even in a colony. Subtract penetration from its AP and clamp
the result to 0–5. Each remaining point stops one fifth of the original damage, before
the usual cell and encrustation reductions. A level 5 wall stops every strength at zero
penetration. The tip buckles with an amber flash. With penetration 2 the same wall
lets through 10 damage at strength 0 and 16 at strength 3.

Every shot spends the sheath, including a block. Firing and shedding take 1.16 seconds
at every speed and use no ATP. Each level of **Reassembly speed** adds 20% of the base
rebuild rate and 20% of the base ATP cost per sheath. A level costs 5 MP to add or
2 MP to remove. The table assumes enough ATP and the default world energy cost.

| Level | Rebuild time | Time between shots | ATP per rebuild |
| --- | ---: | ---: | ---: |
| 0 | 1.34 s | 2.50 s | 0.25 |
| 1 | 1.12 s | 2.28 s | 0.30 |
| 2 | 0.96 s | 2.12 s | 0.35 |
| 3 | 0.84 s | 2.00 s | 0.40 |

Multiply the ATP cost by the world's energy cost multiplier. The cell pays as the sheath
grows. A shortfall slows or stalls both the animation and the cooldown. Disarming lets the
current rebuild finish. The loaded system uses no idle ATP. Speed leaves damage, armor
penetration, protein demand and construction materials unchanged.

Installation costs 30 MP, one ammonia and one phosphate. The shared machinery uses
8% cytoplasm, 4% membrane and 3% protein at reference size. Each site adds one
percentage point of membrane and two of protein before upgrades. Arrangement, spread
and rotation leave [occupancy](metabolism.md#injector-occupancy) unchanged at a fixed count.

Each level of penetration or payload strength adds 40% of the layout's base protein
demand. The increases add together. Six sites use 15% of reference protein capacity
with both protein settings at zero, 27% at penetration 2 and 33% at penetration 2 with strength 1.
Only penetration raises the construction cost, by 20% of base materials per level
regardless of site count. It costs 5 MP per level to increase and 2 MP to decrease.
The founder lacks the system. AI carriers pursue prey they can pierce.
[Wild bacteria](auto_evo.md#contractile-injector) can acquire it by mutation or local
transfer and tune penetration, payload strength and reassembly speed.

**Feeding after a kill.** Bacterial digestion and corpse release now include the
body and envelope as well as expressed machinery. The base uses the same 75% volume
and 25% surface weighting as growth. Divide the ammonia plus phosphate recipe by
the ancestral recipe (34 bag units) to get biomass. Each unit contains 12.4 / 12000
pmol of carbon. Divide its attomoles by six and convert with the physical glucose
calibration. An ancestral cell contains 1.005 structural glucose and releases
0.904 at rupture, plus 90% of any actual glucose in storage. A bite can draw on both stores and
structure but spends its amount once. A lethally digested, ejected cell releases
only the remaining inventory at the usual corpse fraction.

The [lethal strike](../../../src/microbe_stage/InjectorCombat.cs) puts the tear at the
puncture. Only the firing cell gets [first access](../../../src/microbe_stage/InjectorWound.cs)
to the jet. Keep the firing collar within one stroke of the wound, including while
the victim turns. Losing contact, dying or getting engulfed ends access for good.
The jet opens 0.30 seconds into dissolution. At 0.63 seconds the first fragment
leaves the tear and all remaining material is public.

A hunter able to engulf and digest a victim-sized portion can sample the whole jet.
Otherwise organic transporters intercept soluble material and hydrolases expose more
of the debris. Apply the [same fraction as Auto-Evo](auto_evo.md#contractile-injector)
to each compound's saturated uptake rate and available portion. The cell's usable
storage sets the final limit. Only glucose, ammonia and phosphate actually accepted
by the cell leave the corpse budget. The compound flow view credits these amounts
to the Contractile Injector. The fragments share the rest once, including any
compounds the hunter cannot use. See the [first deposits](../experiments/established_findings.md#injector-feeding-at-rupture).

**Feeding on a corpse.** Stop over the spill where the cell broke open.
The solid pieces move on, but each deposits up to one bag unit of each compound
per second at the release site. This applies to deaths from all causes. Engulfing
a fragment stops its leak and reserves the remaining contents for digestion.
An expelled fragment can vent again. The public food already in the water stays
available to everyone, including cells with walls.

The [cloud grid](../../../src/microbe_stage/CompoundCloudPlane.cs) keeps fresh
cytoplasm concentrated for 90 seconds after the last deposit in that square.
Then currents and diffusion spread the leftovers normally. The viscous patch
shelters overlapping cells from current impulses. Cells can swim out and
collisions can still push them out. Storage and membrane uptake limits still apply.

An AI injector carrier stops charging on a lethal strike and waits for rupture.
Mobile AI cells seek nearby spills within four absorption radii if they have
room for a useful compound. They slow on approach and stop to feed. Danger
and direct movement commands take precedence. [Scavenging trials](../experiments/established_findings.md#scavenging-after-an-injector-kill)
track accepted food and spending on the cell body and organelles through division.

[Placement tests](../../../test/microbe_stage.tests/FlagellarLayoutTests.cs) check 2,760
sites in 360 maximum-count layouts with six motors and six pili. They check collar
position, alignment to the interpolated surface normal and clearance along the sheath
and spike on all 20 resting meshes at 35%, 100% and 800% volume.
[Preview tests](../../../test/microbe_stage.tests/WaterOpticsTests.cs) check the cycle and
isolation between cells. [Combat tests](../../../test/microbe_stage.tests/ContractileInjectorTests.cs)
cover all 96 combinations of strength, penetration and AP, aiming, AI, all four rebuild
speeds, partial ATP payments and blocked strikes.
Godot 4.8 captures in `reports/lab/contractile-injector/` cover
daylight, vent wireframe mode and editor addition, undo, redo and removal. The `slim/`
captures compare the 30% narrower model on green, blue, orange and purple membranes
with the original length and stroke. The `distribution/` captures compare all six
patterns on spheres and rods. The editor run with seed 101 applies six lateral sites
at 65% spread and +15° rotation, undoes the change and restores it with redo.
The `protein/` repeat on the same seed raised total protein load from 56.4% to 66.4%.
In the `payload/` run, raising strength from 0 to 3 changed the tooltip from 25 to
40 HP. Undo and redo preserved penetration 1 and restored the corresponding damage.
The `payload-protein/` run used six lateral sites at penetration 2. Raising strength
from 0 to 1 increased whole-cell protein load from 73.4% to 79.4% during the drag.
Release, undo and redo reproduced the corresponding readings.
The `speed/` run on seed 101 kept six sites, penetration 2 and strength 1. Raising speed
from 0 to 3 changed the card from 2.50 s and 0.25 ATP to 2.00 s and 0.40 ATP. Undo
and redo restored both readings while protein load stayed at 79.4%.
The `ring/` run on the same seed used pointer clicks on the left, right and top arcs
to set penetration 2, strength 1 and speed 3. Undo and redo changed only speed.
Clicking the centre opened the lateral distribution with all six sites intact.
Compare the value of the extra coverage in encounters before finalising the per-site cost.

### Inherited rhodopsin patches

**After `ef80823c1`.** The `rhodopsin` template's `VisualOrigin` selects scattered islands,
polar caps, oblique belts or a lace pattern. The other bits vary orientation, spacing and
skew. This pattern follows the pump through horizontal transfer. The host's nucleoid and
thylakoids keep their own patterns. The existing 1 in 24 chance of change at a later split
applies independently to each. These are visual conventions with no extra save data.

The [membrane shader](../../../shaders/Membrane.gdshader) ranks sites on the resting
surface, including the curved sides. Spheres use an inherited orientation. On rods the
pattern aligns with the long axis and follows taper and curvature. Increasing expression
fills more sites in the same order. All copies contribute their expressed surface demand
to `CellAppearance.RhodopsinCoverage`. Only material setup needs the additional pattern
vector. There is no per-frame CPU work to place patches.

The Godot 4.8 captures in `reports/lab/rhodopsin-variants/` compare the same cells in
epipelagic daylight and dark hydrothermal vents with Wireframe Mode enabled. World seed
101, time 250000000 and recipient IDs 2, 6, 1 and 4 give the four patterns in column order.
All cells use founder 1's nucleoid, the cytoplasm anchor and rhodopsin, relative volume
2.5 and nutrient transport share 10%. Slider values 1, 11 and 31 give 1×, 2× and 4×
expression. Pumps occupy 15%, 30% and 61% of membrane capacity on spheres. Rods
(elongation −40) have more surface, so the same investment occupies 13%, 27% and 54%.

The rendered area is approximate. A diagnostic sampled 65,536 points by triangle area on
each resting mesh (sampling seed 101) and evaluated the shader's coverage threshold at
full detail before edge smoothing. Using the first 16 recipient IDs for each arrangement,
the mean absolute difference from the budget was 1.24 percentage points on spheres and
0.77 on rods. The largest difference across all 384 cases was 4.83 points.

`WaterOpticsTests` checks that changing the origin of one system leaves the other intact
on cells with both pumps and sheets. It also checks preview reuse, expression changes,
morphology and both views. All 44 biological snapshots from the four seeded worlds above
matched `ef80823c1`. How much does strong taper or curvature affect the agreement
between rendered patch area and membrane demand?

### Inherited sulfur deposits

**After `1e02944e7`.** The `sulfidePhototrophy` template's `VisualOrigin` selects uneven
pockets, two polar globules, a chain along one flank or one large pearl with a fringe
of smaller grains. Independent discoveries can differ. Horizontal transfer carries the
donor's pattern, with the usual 1 in 24 chance of change at a later clade split.

The pattern fixes the sites before the cell stores any sulfur. Only [retained sulfur
per cell volume](metabolism.md#elemental-sulfur) controls when each grain appears and
how far it grows. A cell with none has no visible deposit. The chain curves around the
nucleoid in a sphere and extends along a rod. The granule sizes and positions are visual
choices. The layouts add no save data and do not affect production, storage or division.

[MicrobeVisualsSystem](../../../src/microbe_stage/systems/MicrobeVisualsSystem.cs) sets
one material vector with the arrangement, phase and first grain's position as fractions
of half-length and half-width. [MineralShedding](../../../src/microbe_stage/MineralShedding.cs)
uses that same site in the resting cell, including taper and curvature. Small individual
motions still move the grains slightly. The full store still determines the shedding rate.

The Godot 4.8 captures in `reports/lab/sulfur-variants/` use world seed 101, time 250000000,
recipient IDs 1, 10, 2 and 3 in column order and founder 1's nucleoid throughout. Spheres
and rods (elongation −40) have reference volume, the cytoplasm anchor and 2× sulfide
phototrophy. Under controlled light and donor supply the live reaction produced 60, 150
and 300 amol of S atoms, or 20%, 50% and 100% of the display range. The same 24 cells
appear in epipelagic daylight and dark vent Wireframe Mode. In a separate check after
capture, the first bead in each of the 24 rendered particle batches started at its
expected resting site.

`WaterOpticsTests` checks system inheritance across hosts and shapes, accumulation after
material setup and the release direction on a tapered, curved rod. All 44 biological
snapshots from the four seeded worlds above matched `1e02944e7`. How easy is it to
recognise the different patterns at low sulfur loads at ordinary gameplay zoom?

### Inherited iron deposits

**After `faec662e3`.** The `VisualOrigin` of `photoferrotrophy` or `rusticyanin` selects
two unequal polar caps, a crescent along one flank, fans of inward-pointing flakes or
two winding seams. Independent discoveries can differ. Horizontal transfer carries
the donor's origin. Each inherited system retains its 1 in 24 chance of changing at
a later split.

Both systems feed [one ferric iron store](metabolism.md#ferric-iron). When both are
present, [MicrobeVisualsSystem](../../../src/microbe_stage/systems/MicrobeVisualsSystem.cs)
combines their origins in a fixed order. Copy count, expression and the last reaction
to run have no bearing on the layout. One material vector supplies the arrangement,
direction, spread and skew. There is no extra save data.

The [shader](../../../shaders/Membrane.gdshader) grows the crust over fixed facets
as retained iron per surface area increases. Each layout leaves different gaps in
the coating. With no retained iron the crust disappears. Flakes start near the same
inherited direction and spread as they cross the rim. Their rate still follows the
full store and the water current still carries them away.

The Godot 4.8 captures in `reports/lab/iron-variants/` use world seed 101, time 250000000,
recipient IDs 5, 3, 1 and 10 in column order and founder 1's nucleoid. All cells have
reference volume, the cytoplasm anchor and 1× photoferrotrophy. With controlled light
and donor supply the live reaction produced 52, 130 and 260 amol of Fe. This gives
20%, 50% and 100% of the display range on spheres and about 18%, 44% and 88% on
rods (elongation −40). Each column showed increasing rust-coloured area in both
epipelagic daylight and dark vent Wireframe Mode. The first flake in each of the
24 particle batches started at its expected position inside the rim.

`WaterOpticsTests` checks inheritance, both iron systems together, independence from
sulfur, accumulation after material setup and flake release on a curved rod.
All 44 biological snapshots from the four seeded worlds above matched `faec662e3`.
How distinct are the two seams at ordinary gameplay zoom?

## Organelle acquisition

**After `8b8e4ed3d2`.** The registry lost slime jets and the former long-range receptor.
The jet supplied mucilage synthesis, propulsion, slowing, the mucocyst shield and a UV bonus.
Mucilage remains a defined compound. No current reaction produces it.

**Chemoreception.** One bacterial cell system can now sense a local increase in one
compound. It costs 45 MP to install, has a discovery chance of 0.003 per million years
and can spread by horizontal transfer. It requires one unit each of ammonia and phosphate
to build and adds 0.02 cytoplasm, 0.08 membrane and 0.04 protein load at normal expression.
Select the installed icon in **Cell Systems** to change the inherited target. Phosphate
is the default. The alternatives are ammonia, iron, hydrogen sulfide, glucose and dissolved
organic matter. The last two use the cloud grid alone. Species tracking remains retired.

The player sees a line in the compound's colour pointing toward richer water. The player
chooses whether to swim. Foraging AI can follow the same gradient when it can use the
solute, falling back to uptake-guided run and tumble. See the
[phosphate trials](metabolism.md#compound-specific-chemoreception) for costs and limits.
`OrganelleDiscoveryTests` checks the registry, Thriveopedia, transfer and marine snow.
Changing the candidate pool can change seeded mutation and discovery draws.

**IMPORTANT TODO — Revisit eukaryotic organelles as a whole, including the nucleus.**
Normal play stays bacterial for now. [DisabledForGameplay](../../../src/microbe_stage/OrganelleDefinition.cs)
excludes the nucleus and every nucleus-dependent organelle from acquisition, including freebuild,
Auto-Evo and endosymbiosis. Keep the definitions available for later-stage prototypes. Review
the transition, placement, unlocks, symbiosis and tutorials together before enabling them.

[organelles.json](../../../simulation_parameters/microbe_stage/organelles.json) marks cytoplasm,
acetogenesis, pili, peptidoglycan and the [Contractile Injector](#contractile-injector)
with `AvailableFromStart`. Every other enabled system can originate through
world discovery, even when it has no `UnlockConditions`. Each entry gives one route. All requirements
within an entry must hold in one occupied habitat. The player and wild clades use the same
[discovery conditions](metabolism.md#patch-requirements).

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
For fixed-thickness hulls, dividing density by the footprint area multiplier preserves
mass. Helices preserve clade mass across their 3D capsules. Compound bodies use each member's
scale. Flexible rods retain the existing overlapping
discs, sized and spaced along the scaled outline.

Contact distance, clearance after division and placement during engulfment can change.
For unwalled cells, engulfment eligibility and capacity use the clade's biological size. Membrane ripples,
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
