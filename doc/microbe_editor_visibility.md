# Microbe editor left panel

Checked items have a destination in the new layout. Open items need a follow-up review.

## Controls moved off the main list

- [x] **Bacterial systems** — the Systems tab now serves as the heading. The introductory
  help and budget explanation are under **Protein allocation**.
- [x] **Cytoplasm, membrane and protein loads** — the three rings above Cell Statistics
  replace the Membrane readings and Protein allocation meters. Hover a segment to see
  the contributor or unused capacity. Orange totals indicate overload.
- [x] **Growth and transport allocations** and the remaining metabolic share are also
  under **Protein allocation**.
- [x] **Installed systems** — the name, upgrade button where applicable, main reaction and
  icon are always visible on the card. Select the icon or up arrow to preview upgrades for
  the selected copy. **Apply** confirms the change. Select the reaction to inspect it. Hover a dial for
  level and cost, or focus it and use the arrow keys. Use the copy selector for repeated systems.
  The red × removes the selected copy. It stays hidden for the bacterial cytoplasm
  anchor and the last remaining system.
- [x] **Uninstalled systems** — **Add New** lists direct additions with their costs and
  **Develop** for eligible systems. One purchase supplies full activity immediately.
- [x] **Pathway requirements** — open **Biochemistry** to see the gated systems,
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

- [x] **Morphology & Membrane** keeps the shape icon, arc controls, reset and volume bar
  visible for bacteria. Select the icon to see neighbouring forms and their MP costs.
  Volume uses 100% as the reference. Hex cells use their layout for size.
- [x] **Membrane details** start collapsed. Expand the header for membrane types, fluidity,
  organic transport and particle hydrolysis. White marks on osmoregulation and health show
  the values on entry. Fluidity reverses the rigidity scale. The separate Membrane tab
  is hidden in the microbe editor.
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
