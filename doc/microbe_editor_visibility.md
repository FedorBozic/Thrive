# Microbe editor left panel

Checked items have a destination in the new layout. Open items need a follow-up review.

## Controls moved off the main list

- [x] **Bacterial systems** — the Systems tab serves as the heading. The system grid
  explains how to adjust dials and what happens when a capacity is exceeded.
- [x] **Cytoplasm, membrane and protein loads** — the three rings appear above Cell statistics.
  Hover a segment to see the contributor or unused capacity. Orange totals indicate overload.
- [x] **Contributor links** — hover an installed card or focus its controls to trace its
  visible readings. Hover a statistic, HP or speed curve, ATP segment, compound balance or
  storage time to trace the contributing cards. Arrows point towards readings that increase
  and away from those that decrease. Blue indicates a benefit and red a drawback.
  Larger shares draw thicker, brighter lines. The two membrane dials narrow the links.
- [x] **Transport Systems** controls ammonia and phosphate uptake. **Exoenzymes** controls
  DOM uptake and POM digestion. The Proteins ring shows each Exoenzymes dial's contribution.
  The ATP bars in Cell statistics sit above the maintenance breakdown.
- [x] **Installed systems** — select the organelle icon to preview available upgrades for
  the selected copy. **Apply** confirms the change. Select the reaction to inspect it. Hover a dial for
  level and cost, or focus it and use the arrow keys. Use the copy selector for repeated systems.
  Hover a body form or upgrade choice to see the same checked and unchecked rows as
  **Add New**. The [upgrade rules](experimental/systems/hud_and_editor.md#system-cards)
  supply the valid neighbours, compatible forms and alternative acquisition routes.
  The red × removes the selected copy and stays hidden for the last remaining system.
  The cytoplasm anchor remains in the cell without a card.
- [x] **Uninstalled systems** — **Add New** lists direct additions with their costs and
  **Develop** for eligible systems. One purchase supplies full activity immediately.
- [x] **Pathway requirements** — open **Add New** to see the gated systems,
  including those with unmet requirements. Each checklist uses the
  conditions from the registry. A checked box marks a met condition. The palette
  and grouped tooltips show the same checklist, including alternative routes.
  The checklist names a local gene donor when available. Otherwise it shows the
  current discovery chance, an offer or a previous discovery.
  **Add New** counts one-turn offers. Gray cards show the base reaction, world chance
  and increase per million years. Green means the player qualifies, white means only wild
  clades qualify and a slash means discovery is paused. Moving to a new patch can change
  which conditions are met. The winner stays fixed.
- [x] **Organelle palette** — the nucleus and its dependent structures are
  [temporarily disabled](experimental/systems/cellular_biology.md#organelle-acquisition).
  For placed parts in prototypes, **Develop** selects the first copy for placement.
  The icon then places additional copies.
- [x] **Individual organelles** — select the hex coordinates on the card and use the menu
  button for the original action menu. The grid context menu is still available.

## What remains accessible

- [x] **Membrane** has the same footprint as other cards. Cell volume and fluidity flank
  the bacterial shape icon. Select the icon to see neighbouring forms, their MP costs
  and the current form's settings. Volume uses 100% as the reference. Hex cells use
  their layout for size. Fluidity reverses the rigidity scale.
- [x] **Membrane details** open from the card heading and include membrane
  choices, organic transport and particle hydrolysis. White marks on osmoregulation and
  health show the values on entry.
- [x] **Behaviour, growth order and tolerance** retain their existing availability rules.
  Mutation points, the cell preview, statistics, undo, redo and hex symmetry stay
  outside the card grid.

## Follow-up checks

- [ ] Membrane colour editing is intentionally omitted pending a separate design.
  Existing cell colours are retained.
- [ ] Check tutorial highlights that target palette items while Add New is closed.
- [ ] Check controller focus after opening and closing each page and removing a row.
- [ ] Check long translations and large UI scales, especially costs and copy selectors.
- [ ] Exercise late-game unlocks, endosymbiosis and multiple copies in a campaign.
