# Interface and editor

The live HUD uses curved instrument surfaces, a status cluster, cursor inspection, chemical and
species reports, compound flows, process factors and a detailed inspector. The editor has a grid of
system cards, membrane controls, protein allocation, and a Biochemistry page. The nucleated structure
palette is reserved for later-stage prototypes.

The live cell preview follows the [selected patch's lighting](environmental_graphics.md#wireframe-mode).
At zero maximum sunlight the membrane, organelles and background use Wireframe Mode. Selecting
a lit patch restores ordinary rendering, including when previewing nighttime. Placement guides,
editing controls and gallery thumbnails retain their usual materials.

Unlock checklists in **Biochemistry**, the grouped palette and selection tooltips share
the [same requirements](metabolism.md#patch-requirements). A checked box means that
condition holds for the inherited cell in the current destination. Conditions on one
route must all hold. Routes separated by “or” provide alternatives. A separate box shows
the world discovery chance or the outcome. **Add New** counts available one-turn offers.
Its gray cards show each undiscovered system's base reaction, cumulative world chance
and increase per eligible million years. Green means the inherited player cell qualifies
at the selected destination. White means only other clades qualify. When no clade qualifies,
a slash replaces both numbers until discovery resumes. The world retains prior progress.

**Develop this turn** buys the system at its normal MP cost and full activity.
When another clade in the current destination carries the system, the checklist names
a [horizontal gene transfer](cellular_biology.md#horizontal-gene-transfer) donor and offers
**Develop** at the normal price. Changing destination refreshes the donors without a new draw.
See [organelle acquisition](cellular_biology.md#organelle-acquisition).

## System cards

**After `13bdeb3de`.** The membrane section starts collapsed above a two-column grid.
The name opens the existing tooltip on hover. The up arrow opens upgrades where available.
Select the main reaction to inspect it. The card pairs each amount with the compound's icon.
Hover for full names. Molecular reactions use the selected recipe's input and output coefficients,
including the current glucose yield. Other processes use their configured gameplay amounts and
show ambient conditions as icons alone. A coefficient of one is implicit.

**After `f0345d32b`.** The optional `IconColour` in `organelles.json` tints a white icon,
its glow and the two dial shades independently of the ATP graph colours. Use a transparent
margin and mipmaps on tinted artwork. All built-in organelles specify a tint, including
systems that share artwork. Each icon uses the same 66 × 66 canvas, with the same space
reserved for a dial even when there are no sliders. With GUI light effects enabled, a
scan passes across each card icon. Hovering brightens the whole icon on cards without
dials and the corresponding side on split dials. Acetogenesis has a dedicated molecule
icon. The flame remains the hydrogen compound icon.

Cards use only the [sliders in the definition](../../process_modifiers.md#organelle-sliders).
Zero leaves the icon alone. One uses a single ring starting at the bottom. Two use separate
halves rising from the bottom, in definition order from left to right. Three or more use
labelled horizontal sliders. Dials share the capacity charts' outer guide, track and segment
highlights. Highlights fade in and out over 160 ms while the value tracks the pointer
directly. Each handle marks the end of the filled arc, with its level beside the ring.
The icon stays visible while adjusting a dial. Hover for the setting, level, effect
and both MP prices. Drag to preview and release anywhere to apply
the last preview. Left and right also adjust a focused dial.
[Pathway settings](metabolism.md#acetogenesis-slider-experiment) start at level 1.
Expression uses the full ring or its left half. When available, the right half changes
the displayed ATP or glucose yield. The red × removes the selected copy.
In the nucleated prototype, select a copy by position and use the menu button for placement actions.
Configured slider levels stay with the organelle during the transition to a nucleus.

Godot 4.8 .NET previews on seed 101 covered the starting pair, two extra systems, an adjusted
yield and keyboard focus. Temporary one- and three-setting definitions exercised the other
layouts. Check controller navigation and long translations in a full session.

## Reliable readings

- [CompoundFlowView](../../../src/microbe_stage/gui/CompoundFlowView.cs) draws reserves and
  sources in bag units. Hover for calibrated amounts and net rates where available. A recent
  average is different from the paused reaction sample. Unused production capacity is separate.
- [ProcessFactorList](../../../src/microbe_stage/gui/ProcessFactorList.cs) uses signed molecular
  rates for calibrated recipes, including theoretical gas exchanges. Light and ambient conditions
  can limit a process without being a stored molecular reserve.
- [SpeciesSampleReport](../../../src/microbe_stage/gui/SpeciesSampleReport.cs) and
  [CellStatDistribution](../../../src/microbe_stage/editor/CellStatDistribution.cs) use local
  densities. Curves compare HP or estimated speed. Percentiles are weighted by residents.
  Compare the candidate marker with the local and equal-sample global distributions.
- [BacterialSystemsPanel](../../../src/microbe_stage/editor/BacterialSystemsPanel.cs) shares
  size-dependent demand with the simulation. The cytoplasm, membrane and protein charts use
  each organelle's `IconColour` for its segments, independent of installation order. Transport
  and unused capacity retain their own colours. Hover cards and capacity segments in both directions.
  The cytoplasm anchor stays in place. Verify MP costs, limits and undo after changing volume.
- [BacterialFormSelector](../../../src/microbe_stage/editor/BacterialFormSelector.cs) sits in
  the membrane card. Only the active [form's controls](cellular_biology.md#bacterial-forms)
  appear. Check that selecting a disc from a coccus leaves triangle and square locked this
  visit, even after undo. A simple rod unlocks horseshoe, wave and filament. A horseshoe
  unlocks open spiral and a wave unlocks helix on the next visit. Check that a helix keeps
  the wave count and shows the handedness toggle. On a filament, check the moving preview,
  speed and protein ring at 0% and 100% undulation. Switching between wave and spiral in freebuild
  changes the count label and its upper limit. Branch opens One stalk from a coccus and
  Y fork from a simple rod. Only Star shows an arm count. Y fork and Dendritic show
  the fork angle. Speculative opens Cube from Square and Torus from Horseshoe.
  Check the return paths through Plate and Rod. The ring radius carries over to
  a Möbius strip, which adds thickness and a twist toggle. Check undo and redo
  after reversing the twist. The default camera backs out to fit long tubes, branches and loops.
  Manual zoom and pan take priority. Reset returns the chosen form to its
  default dimensions and volume.

## Integration follow-up

Keep the [editor visibility checklist](../../microbe_editor_visibility.md) current. Exercise dark
and bright water, low contrast, long translations, large UI scale, keyboard and controller focus.
Check tutorial targets inside closed pages, late unlocks, repeated copies and endosymbiosis.
Test pause, fossil buttons, reopening inspectors and closing the editor. For every new number,
name the unit, time window and data source in the [shared guide](../integration_contracts.md).
