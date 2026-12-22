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
**Develop this turn** buys the system at its normal MP cost and full activity.
When another clade in the current destination carries the system, the checklist names
a [horizontal gene transfer](cellular_biology.md#horizontal-gene-transfer) donor and offers
**Develop** at the normal price. Changing destination refreshes the donors without a new draw.
See [organelle acquisition](cellular_biology.md#organelle-acquisition).

## System cards

**After `13bdeb3de`.** The membrane section starts collapsed above a two-column grid.
The name opens the existing tooltip on hover. The up arrow opens upgrades where available.
Select the main reaction to inspect it. The equation shows tracked products per reaction,
using G for glucose. Reactions without molecular quantities use their translated name.

Cards use only the [sliders in the definition](../../process_modifiers.md#organelle-sliders).
Zero leaves the icon alone. One uses a single ring starting at the bottom. Two use separate
halves rising from the bottom, in definition order from left to right. Three or more use
labelled horizontal sliders. Hover or focus a handle for the setting and level. Hover for
both MP prices. Drag to preview, release to apply, or use left and right while focused.
For [acetogenesis](metabolism.md#acetogenesis-slider-experiment), the left half changes demand
and the right half changes the displayed glucose yield. The red × removes the selected copy.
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
  size-dependent demand with the simulation. Hover cards and capacity segments in both directions.
  The cytoplasm anchor stays in place. Verify MP costs, limits and undo after changing volume.

## Integration follow-up

Keep the [editor visibility checklist](../../microbe_editor_visibility.md) current. Exercise dark
and bright water, low contrast, long translations, large UI scale, keyboard and controller focus.
Check tutorial targets inside closed pages, late unlocks, repeated copies and endosymbiosis.
Test pause, fossil buttons, reopening inspectors and closing the editor. For every new number,
name the unit, time window and data source in the [shared guide](../integration_contracts.md).
