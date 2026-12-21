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
- [x] **Installed systems** — expand a row for expression, cost, expression limit, copy
  selection, protein changes, reaction factors and upgrades where applicable.
  The red × removes the selected copy. It stays hidden for the bacterial cytoplasm
  anchor and the last remaining system.
- [x] **Uninstalled systems** — **Add New** lists direct additions with their costs and
  eligible precursor actions. Discovery requirements, nucleus acquisition and
  endosymbiosis are available here when applicable.
- [x] **Pathway requirements** — open **Biochemistry** to see the full development tree,
  including precursors that cannot currently be developed. Each checklist uses the
  conditions from the registry. A checked box marks a met condition. The palette
  and grouped tooltips show the same checklist, including alternative routes.
  Moving to a new patch updates the offer before the first acquisition.
- [x] **Organelle palette** — after acquiring a nucleus, use **Structure → Add New** for
  the original grouped palette and unlock information. Select an organelle and place
  it on the grid. For condition-gated organelles, press **Develop** to start the first placement.
  The icon then places more copies. The development button advances all copies of this type in the cell.
  Back returns to the installed list without selecting a part.
- [x] **Individual organelles** — expand a grouped row and select the hex coordinates
  to open the original action menu. The grid context menu is still available.

## What remains accessible

- [x] **Membrane** opens expanded. White marks on osmoregulation and health show the
  values on entry. Fluidity reverses the rigidity scale. Bacterial size uses relative
  cell volume, with 100% as the reference volume. Hex cells use their layout for size.
- [x] **Membrane types** and the fluidity control are inside the expanded Membrane card.
  Bacteria also have shape sliders, reset, organic transport and
  particle hydrolysis there. The separate Membrane tab is hidden in the microbe editor.
- [x] **Behaviour, growth order and tolerance** retain their existing availability rules.
  Mutation points, the cell preview, statistics, undo, redo and hex symmetry stay
  outside the accordion.

## Follow-up checks

- [ ] Membrane colour editing is intentionally omitted pending a separate design.
  Existing cell colours are retained.
- [ ] Check tutorial highlights that target palette items while Add New is closed.
- [ ] Check controller focus after opening and closing each page and removing a row.
- [ ] Check long translations and large UI scales, especially costs and copy selectors.
- [ ] Exercise late-game unlocks, endosymbiosis and multiple copies in a campaign.
