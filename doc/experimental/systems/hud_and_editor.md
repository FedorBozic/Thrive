# Interface and editor

The live HUD uses curved instrument surfaces, a status cluster, cursor inspection, chemical and
species reports, compound flows, process factors and a detailed inspector. The editor has a grid of
system cards, membrane controls, cell statistics and an **Add New** page. The nucleated structure
palette is reserved for later-stage prototypes.

The HUD, editor and menus share [Thrive's tooltip manager](../../making_guis.md#tooltips).
Use `metadata/thrive_tooltip` for scene hints, `control.ThriveTooltip` for live
text and a registered panel for formatted checklists or previews. The manager
checks the live pointer and the hovered control before and during display.
The projected HUD forwards its inner hover while the manager positions the
tooltip in the main viewport.

The live cell preview follows the [selected patch's lighting](environmental_graphics.md#wireframe-mode).
At zero maximum sunlight the membrane, organelles and background use Wireframe Mode. Selecting
a lit patch restores ordinary rendering, including when previewing nighttime. Placement guides,
editing controls and gallery thumbnails retain their usual materials.

Unlock checklists in **Add New**, the grouped palette and selection tooltips share
the [same requirements](metabolism.md#patch-requirements). A checked box means that
condition holds for the inherited cell in the current destination. The checklist shows
one occupied habitat where a whole route succeeds, or the first occupied habitat if none
qualifies. Nitrogenase uses the clade's last settled ammonia limit. Routes separated
by “or” provide alternatives. A separate box shows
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

**Membrane** is the first card in the two-column grid. The bacterial dial sets relative
volume on the left, ion permeability at the top and fluidity on the right. The centre
opens the form tree. The microbe editor has no membrane type picker.
Hover an arc to see its name. Permeability steps between 100%, 85% and 70% at 5 MP per step.
Each setting
changes both envelope upkeep and ion homeostasis. Cytoplasm stays in the cell without
occupying a card. Hover the ATP consumption segment for the per-cell demand.
The clade prediction includes colony membership and estimated attachment in its patch figures.

**Transport Systems** is the permanent bacterial card beside Membrane. The left half
of the dial adjusts ammonia capture and the right half adjusts phosphate capture.
Both start at basal uptake and offer [three extra levels](metabolism.md#nutrient-transport).
The multipliers show uptake in very dilute water before crowding. Hover a dial for
its MP cost and share of membrane. The membrane chart links each nutrient to its own
dial. The card stays in place at zero and has no entry in Add New or the hex layout.

**Exoenzymes** is available from Add New in the bacterial editor. Installing it costs
25 MP and starts [DOM uptake](metabolism.md#dissolved-organic-carbon) at 5% protein
on the left. POM digestion starts at 0% on the right. The multipliers compare each
speed with the same process at 5% protein. Both halves share the DOM transporters.
The Proteins ring links each contribution to its dial. The Membrane ring links
the cost of transport to DOM uptake.
Remove the card to stop both processes. Adding it back restores inherited settings.

The teal and amber dials control the [surface proteins](cellular_biology.md#exoenzymes-on-the-membrane)
in both editor views. During each four-second preview the teal pores brighten and
fade as if crossing a DOM plume. With POM digestion enabled, a separate amber flash
shows contact with a particle. Neither demonstration changes food or storage.

In a seed 101 Godot 4.8 editor preview, moving from a fresh installation to 10% DOM
and 5% POM left 45 MP and raised total protein load from 46% before installation to 61%.
Removing the card restored 46%. Undo restored both slices and 61% total load.
In a separate cell that inherited both settings, removing and reinstalling restored
both shares, ammonia level 2 and all 100 MP.

**Preferred pH** appears below Temperature in Tolerance. The slider changes the inherited
preference at 1 MP per tenth. The marker shows the selected patch's pH. The band spans
one pH unit on either side of the preference. The range highlights the exceeded limit,
and the tooltip reports the extra ion leakage. The editor uses that patch for its ATP
estimate. Auto-Evo uses the actual habitat mix. The live ATP tooltip pairs the latest
local and preferred pH readings with the demand averaged over the sampling interval.

In the seed 101 vent editor at 1280 × 720, the patch marker stayed at pH 5.5.
Moving the preference to 7.5 and then 8.5 raised maintenance from 1.25 to 1.40 and
1.55 ATP/s. One undo restored the initial pH and all 100 MP. Redo restored 8.5 and 70 MP.

**CM2B.3.** The inherited temperature sliders in Tolerance control the range used for
membrane leakage. The temperature tooltip and process inspector report the percentage
change in leakage. The maintenance breakdown shows the resulting ATP/s as Temperature
stress. The live ATP tooltip includes the most recent water temperature and effective
range.

**CM2B.3 check.** In the seed 101 vent editor at 1280 × 720, moving the preferred
temperature from 98 to 78 °C left a 10 °C gap above the upper limit. The temperature
tooltip showed 25% extra leakage. With matching pH this added 0.075 ATP/s. A pH difference of four units raised
this to 0.15 ATP/s on top of 0.30 ATP/s from pH, for a total of 1.70. Undo and redo restored
the respective costs and MP. The health and process speed penalties each remained 20%.

**CM2B.1 check.** At 1280 × 720 in the seed 101 founder editor, selecting 85% and
then 70% left 95 and 90 MP. Undo restored 85% and 1.255 ATP/s. Redo restored 70%
and 1.265 ATP/s. Selecting 100% again restored 100 MP and 1.25 ATP/s.

In **Cell statistics**, the ATP bars are followed by the [cell maintenance](metabolism.md#cellular-maintenance)
total and its costs in ATP/s. The white marks on the maintenance gauge and the gauge
under HP show the values on entering the editor. A capacity ring turns orange beyond 100%.

The central membrane icon opens a tree rooted in the inherited form. Choose a neighbour or return
to the inherited form. The tree stays open for adjusting the selected form's dimensions.
Prices show the net change in MP, including refunds. Later branches remain dimmed.
Freebuild allows every form. Closing the tree keeps edits in the editor's undo history.

[UpgradeTree](../../../src/gui_common/UpgradeTree.cs) takes a set of choices, a transition
predicate, a description for each choice and a selection callback. It shows each reachable
choice once at its shortest distance from the root and keeps connections between branches
that meet again. Callers supply the icons, captions and eligibility rules.

Godot 4.8 previews at 1280 × 720 covered all 20 inherited forms. Each tree contained
20 connections. The captures in `reports/lab/morphology-ui/` also show the rod's three
controls and a change to a horseshoe at 1920 × 1080.

For an installed organelle, select its icon or **Modify** in the hex menu
to open the same tree. By default the root shows the installed option and each alternative
is a direct change. A custom graph can mark an inherited root and supply reversible
neighbours and distinct icons. The tree shows net MP costs and disables unaffordable choices. **Apply** records
the selected option and its settings as one edit, retaining expression and other sliders.
Closing the tree discards the preview.

[OrganelleUpgradeGUI](../../../src/microbe_stage/editor/upgrades/OrganelleUpgradeGUI.cs)
builds the choices from `AvailableUpgrades`, including the return to the default. A custom
`UpgradeGUI` can implement `IOrganelleUpgradeChoices` to supply choices from simulation data
such as hydrolytic enzymes or eligible storage compounds. `IOrganelleUpgrader` supplies
additional controls in the details panel. Continuous upgrades such as flagellum length
in nucleated cells use a single node.

The [chemoreceptor](cellular_biology.md#organelle-acquisition) offers six mutually exclusive
compound choices. Selecting phosphate restores the original target. In the stage a separate
line in the compound's colour points towards richer water and disappears when the local
gradient falls below the detection threshold.

**F2.** The [bacterial flagellum](cellular_biology.md#inherited-bacterial-flagella) tree shows all seven arrangements.
The single rear motor connects to a rear tuft, one motor at each pole and lateral rows.
Both polar variants connect to paired tufts. Lateral, dispersed and equatorial patterns
each connect to the other two. The inherited arrangement stays at the root across edits.
A newly acquired system starts at the single rear motor. Normal play allows the root and
its immediate neighbours. Freebuild bypasses ancestry. There is no additional MP charge.

The oblique preview fits the edited body and its rotating filaments. Length and inclination
are always available. Variable-count arrangements also expose abundance and spread.
Each node remembers its draft while the tree is open. Applying records all settings in
one action. Closing without applying discards the drafts. Godot 4.8 captures in
`reports/lab/f2-flagella/` show a lateral parent, a ten-motor dispersed edit and its undo and redo.
The default editor camera respects manual zoom and pan.

The [bacterial pilus](cellular_biology.md#inherited-bacterial-pili) tree offers front polar,
rear polar, bipolar, lateral, peritrichous and equatorial arrangements directly. Abundance
counts the whole cell. Paired patterns step by two. The preview shows the inherited fibre
profile on the edited body. Spread appears when there is more than one fibre per tuft or
row. Each arrangement keeps its own draft until the tree closes. Applying the distribution
and inclination together records one edit at no extra MP cost. Nucleated cells have no pilus
upgrade. If the cell has both flagella and pili, either preview shows both systems with
this generation's edits. Moving flagellar motors also updates nearby pilus sites in the
preview. The companion system keeps its inherited settings.

All three appendage previews share the **Membrane** and **Proteins** readings.
The [pilus shares](metabolism.md#pilus-occupancy) use the edited cell's surface area,
volume and strength dials. Changing the total fibre count shows installed → proposed
percentages. An unchanged share appears once. Spread and inclination change the model
without changing either reading.

At 1280×720, changing the founder's six dispersed pili to twelve bipolar pili showed
14.2% → 17.2% membrane and 11.4% → 14.4% protein above the sliders. Apply, Undo and
Redo reproduced both readings and kept adhesion at 1 and locomotion at 2.

**Add New** offers [Glycogen Granules](cellular_biology.md#glycogen-granules)
as a unique structural system with the glucose icon. Check the glucose row of
the storage tooltip for the increased total and polymer capacity.

**Add New** offers one [Contractile Injector](cellular_biology.md#contractile-injector)
from the first bacterial editor visit. Select the centre of the card to choose a front
or rear fan, both poles, lateral rows, staggered sites or an equatorial belt. Adjust
abundance, spread and rotation, then apply the distribution as one edit. All three
appendage inspectors show the current motors, pili and injectors together. The translucent
body exposes the sheaths inside. Each arrangement remembers its draft until closing.
Changing the site count compares installed and proposed [injector shares](metabolism.md#injector-occupancy)
of the edited cell's membrane and protein capacities. Both poles or flanks count
towards the total. Protein includes penetration and payload strength. Changing spread
or rotation alone leaves both readings unchanged.

At 1280×720, changing a single front site to six lateral sites at penetration 2,
payload 3 and speed 3 showed 5% → 10% membrane and 15% → 45% protein. Apply, Undo
and Redo reproduced both values and preserved all three settings. The founder with
the six-site system used 34.2% membrane and 91.4% protein in total.

Three equal 120° arcs surround the injector icon. Each shows its level from 0 to 3.
The left arc sets penetration. Each level ignores 1 AP. The right arc sets payload
strength and shows damage before protection, from 25 to 40 HP. Both tooltips show
the combined protein demand relative to the base layout. Dragging either arc previews
the new load on the protein ring.

The blue top arc sets **Reassembly speed**. The readout above it shows the time between
shots and ATP per rebuild, including the world's energy cost multiplier. It assumes
enough ATP to finish on time. The tooltip also shows how long the rebuild itself takes.
Use the red × to remove the system.

After a one-second pause the full cell preview demonstrates one site every four seconds,
in turn, at the selected rebuild speed and without dealing damage. In the stage, **T**
and the injector hotbar button arm all sites. The first one with an enemy in reach fires.
The button stays highlighted through the shared rebuild. The progress indicator follows
assembly and stalls when the cell runs out of ATP. A brief amber flash at the tip marks
a fully blocked strike.

The [peptidoglycan wall](cellular_biology.md#peptidoglycan-wall) has one thickness dial.
Drag it to preview the darker rim in the membrane's colour and the shield row below
the health graph on the right.
That row shows armor points (AP) as a number without a graph. Each level adds 1 AP.
The tooltip shows AP and the ammonia needed for the wall at the current cell size and
shape. The founder starts at level 1.
Each step up costs 5 MP and each step down costs 2 MP. The card shows **Cannot engulf**.
The editor hides digestion statistics while the wall is present. Use the red × to remove
the wall and restore engulfment. The stage shows the engulf action when at least one
cell can use it.

The pilus card uses the same split dial as acetogenesis. Adhesive strength on the left
enables [encrustation](cellular_biology.md#pilus-encrustation) at level 1. Locomotive
strength on the right enables crawling once attached. Both dials preview protein and
membrane usage. Changing arrangement preserves both levels.

The encrustation hotbar button appears with
pili. Its rebindable shortcut defaults to **R**. The bar shows setup progress. Press
again to cancel or detach. Once attached, use the usual movement controls to crawl.
The translucent outline marks the target at swimming height.

**F3.** [Bacterial form transitions](../../../simulation_parameters/microbe_stage/bacterial_forms.json)
and the `UpgradeRules` of an [organelle definition](../../../simulation_parameters/microbe_stage/organelles.json)
use reversible edges. List each edge once. Keep every option in the tree, including
unaffordable choices and later generations. Hovering a dimmed node explains the missing
parent, required form, conflicting installed upgrade, discovery condition or MP cost.
The flagellum preview reports directional thrust, steering assistance and separate
ATP rates for running and turning at full power. Below them, **Membrane** and
**Proteins** show the [flagellar share](metabolism.md#flagellar-occupancy) of each
capacity on the edited body. An arrow runs from the installed share to the proposed
share when they differ. More motors increase both readings. Longer filaments increase
only the protein reading. Closing without applying leaves the original shares intact.

At 1280×720, a seed 101 rod with four standard lateral motors previewed ten dispersed
motors at 1.45× length. Membrane changed from 13.2% to 24.6% and protein from 14% to
41%. The readings and all four sliders fit without scrolling. Apply, undo and redo
reproduced both shares in the editor. The capture is in
`reports/lab/bacterial-occupancy/flagellum-preview.png`.

Use the choice ID as the key, including for custom upgrades. `Neighbours` defines
adjacency. Without a graph all choices are alternatives. Optional `UnlockConditions`
use the organelle discovery syntax, with alternatives between sets and all requirements
within a set. They gate acquisition. Use either `AllowedForms` or `ExcludedForms` for
ongoing compatibility. These constraints apply in both directions, including in
freebuild and when restoring an inherited system. Lateral rows require a rod or
one of its elongated derivatives. Two-pole patterns exclude the torus and Möbius strip.
Change the arrangement or remove the system before adopting a conflicting body.
The editor reads the draft body and installed upgrades, keeping the cytoplasm anchor
and cell volume independent of the upgrade graph.

Upgrade and body form choices reuse the discovery checklist panel and checkbox
colours. The graph supplies the neighbouring choices. The selected copy supplies
the draft body form. Upgrade `UnlockConditions` use the same condition evaluator
and inherited player and destination data as **Add New**. The checklist shows
successful and unsuccessful routes together. Discovery rolls and donors apply
only to acquiring a system. Freebuild skips the parent and acquisition gates
but keeps body compatibility checks. A seed 101 Godot 4.8 .NET preview at
1280 × 720 covered checked and unchecked form requirements and a paused handoff
between forecast and speed. Check long translated checklists in a campaign.

The Godot 4.8 previews in `reports/lab/organelle-upgrade-ui/` cover all 11 upgradeable
organelles. Switching thylakoids to purple pigment, undoing and redoing kept expression at
level 6 and changed the MP balance from 100 to 90, back to 100 and then to 90.

Hover over a system name for its tooltip.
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
dials and the corresponding part of the icon on split dials. Acetogenesis has a dedicated molecule
icon. The flame remains the hydrogen compound icon.

Organelle cards use only the [sliders in the definition](../../process_modifiers.md#organelle-sliders).
Zero leaves the icon alone. One uses a single ring starting at the bottom. Two use separate
halves rising from the bottom, in definition order from left to right. The injector uses
three sectors. Other cards with three or more settings use labelled horizontal sliders.
Dials share the capacity charts' outer guide, track and segment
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

## Hover links

[EditorHoverLinks](../../../src/microbe_stage/editor/EditorHoverLinks.cs) connects the installed
cards and visible statistics in both directions. Hover a reading, a comparison curve or an ATP
segment to find its contributors. A chevron points towards a card outside the scroll area.
Hover a card or focus a control on it to see its readings. On the membrane card, the volume
and fluidity dials narrow the selection. The capacity rings keep their individual segments,
percentages and contributor highlights.

**Directional links after `10489abb0`.** Arrows point towards a reading when a system
increases it and towards the system when it decreases it. Hovering the other end keeps
the direction. Blue shows a benefit to the cell and red shows a drawback. For example,
a wall adds to both armor (blue) and ammonia cost (red). Using ATP raises the consumption
bar, while using glucose lowers its net balance. Both are red and their arrows run in
opposite directions. With GUI light effects disabled, the arrows stand still.

Larger contributions give thicker, brighter lines. For compound estimates, divide each
amount by total production plus consumption before filtering by hover or visibility.
Opposing flows on one card take separate curves. ATP uses the common bar scale, with
maintenance divided by system upkeep. Capacity uses the occupied fraction of the ring,
and construction uses each copy's cost before rounding. Speed uses the body and motor
thrusts before mass and drag apply. Use a fixed stroke for effects without an additive
breakdown, including motor types when several definitions share the combined thrust.

Use the same data as the reading when adding a link. The editor groups installed copies by
definition. Components, wall thickness and `InitialComposition` supply the links for movement,
digestion, armor and construction. Bacterial size and storage depend on cell volume. In the
nucleated layout, specialised storage does not count towards the nominal storage reading.

The two ATP bars use their own contributor keys. Compound rows use nonzero production and
consumption from the editor's resolved processes, including upgrades and the selected balance
mode. A zero net balance can have contributors on both sides. A blocked process contributes
nothing. Storage duration uses the night drain or the same fallback balance as the displayed
time. The volume dial represents the cardless cytoplasm's `ScalesWithCytoplasm` reaction.
These links show estimated contributions for the edited cell. They do not measure transfers or
imply that environmental products enter storage.

Godot 4.8 .NET previews on seed 101 covered the starter cell at 1280 × 720 in German and an
expanded cell at 1600 × 900. Removing the wall cleared the armor link and undo restored it.
The HP curve kept its tooltip while paused. Moving from a focused dial to a blocked reaction
cleared the previous link. With directional links the expanded cell's glucose row traced
two producers and one consumer. The card and row agreed on direction with GUI light effects
on and the same arrows remained visible with effects off. Check the nucleated layout and
controller navigation in a campaign.

## Reliable readings

- The [clade forecast](../../../src/microbe_stage/editor/CladePredictionChart.cs) in the cell editor
  compares the edited clade's predicted density in the selected patch with the opening census.
  A new destination has no percentage change until it has a baseline. The gold bar marks the
  lowest resource limit. All three bars use one linear scale, with a chevron for a value beyond
  three times the binding limit. Hatching marks ammonia supplied entirely by fixation.
  Hover for the local budget. The question mark opens the world mean, patch breakdowns,
  food chain and organelle suggestion. See [the allocation rules](auto_evo.md#clade-flux).
  Godot 4.8 .NET previews at 2560 × 1440 on `codex/clade-flux` covered a seed 101 freebuild
  vent, a mixed design with added chemosynthesizing proteins and the same design without
  phosphate. The 275 × 236 panel fit without scrolling. Check long translations and large
  prey lists in a full session.
- The [food chain](auto_evo.md#food-chain) in the report, patch map and clade prediction
  shows each consumer's local energy shares. Arrows point to the consumer and grow thicker
  with its share. Green links show resources, coral links show prey and gold links show
  hosts. A diamond marks chunk sources. Hover or focus a lineage on a crowded graph to
  reveal percentages. Check patch changes, empty patches, selection and a saved editor.
  Prediction uses the edited design against the original resident's opening density.
- [CompoundFlowView](../../../src/microbe_stage/gui/CompoundFlowView.cs) draws reserves and
  sources in bag units. Hover for calibrated amounts and net rates where available. A recent
  average is different from the paused reaction sample. Hover the ATP maintenance row to
  compare requested costs with the amount paid. Unused production capacity is separate.
- The [teal ring](../../../assets/textures/gui/bevel/DissolvedOrganicMatter.svg) marks DOM in
  compound displays and the chemoreceptor choices. The
  [linked amber rings](../../../assets/textures/gui/bevel/ParticulateOrganicMatter.svg)
  mark POM. Both symbols represent mixtures. The Godot 4.8 comparison in
  `reports/lab/compound-icons/` includes the 20-pixel compound row size.
- [ProcessFactorList](../../../src/microbe_stage/gui/ProcessFactorList.cs) uses signed molecular
  rates for calibrated recipes, including theoretical gas exchanges. Light and ambient conditions
  can limit a process without being a stored molecular reserve.
- [SpeciesSampleReport](../../../src/microbe_stage/gui/SpeciesSampleReport.cs) and
  [CellStatDistribution](../../../src/microbe_stage/editor/CellStatDistribution.cs) use local
  densities. The inspection energy mix reads funded sources from the last Auto-Evo run or
  a labelled patch estimate. Compound names come from the translated
  [compound definitions](../../../simulation_parameters/microbe_stage/compounds.json).
  Hunting combines prey shares. The HP and speed curves weight resident microbes by
  gameplay density, with equal volumes from each patch in the world sample. When the
  destination has no resident microbes, the gold caption ranks the edit against the
  world curve and the tooltip explains why there is no local curve.
- [Species previews](../../../src/microbe_stage/CellHexesPreview.cs) show the cell alone
  for bacteria. System coordinates are inventory addresses. Only nucleated cells and
  multicellular species have a physical layout to draw alongside the portrait.
- [BacterialSystemsPanel](../../../src/microbe_stage/editor/BacterialSystemsPanel.cs) shares
  [occupancy](metabolism.md#bacterial-occupancy) with the simulation. The founder with
  adhesion 1 and locomotion 2 uses 58% cytoplasm, 24.2% membrane and 46.4% protein.
  The centres round to whole percentages. Hover a segment for its share of the cell's
  capacity, even when a full circle represents more than 100%. The three charts use
  each organelle's `IconColour` for its segments, independent of installation order. Transport
  and unused capacity retain their own colours. Hover cards and capacity segments in both directions.
  The cytoplasm anchor stays in place. Verify MP costs, limits and undo after changing volume.
- [BacterialFormSelector](../../../src/microbe_stage/editor/BacterialFormSelector.cs) shows
  up to three colour-matched arcs in the [form](cellular_biology.md#bacterial-forms) tree.
  Each arc uses the same drag and keyboard controls as the organelle dials. A coccus has no
  shape controls. Check that selecting a disc from a coccus leaves triangle and square locked this
  visit, even after undo. A simple rod unlocks horseshoe, wave and filament. A horseshoe
  unlocks open spiral and a wave unlocks helix on the next visit. Check that a helix keeps
  the wave count and shows the handedness toggle. On a filament, check the moving preview,
  speed and protein ring at 0% and 100% undulation. Switching between wave and spiral in freebuild
  changes the count label and its upper limit. One stalk branches from a coccus and
  Y fork from a rod. Only Star shows an arm count. Y fork and Dendritic show
  the fork angle. Cube branches from Square and Torus from Horseshoe.
  Check the reverse transitions too. The ring radius carries over to
  a Möbius strip, which adds thickness and a twist toggle. Check undo and redo
  after reversing the twist. The default camera backs out to fit long tubes, branches and loops.
  Manual zoom and pan take priority.

## Integration follow-up

Keep the [editor visibility checklist](../../microbe_editor_visibility.md) current. Exercise dark
and bright water, low contrast, long translations, large UI scale, keyboard and controller focus.
Check tutorial targets inside closed pages, late unlocks, repeated copies and endosymbiosis.
Test pause, fossil buttons, reopening inspectors and closing the editor. For every new number,
name the unit, time window and data source in the [shared guide](../integration_contracts.md).
