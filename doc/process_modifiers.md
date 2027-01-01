# Biological process modifiers

[Process modifiers](../simulation_parameters/microbe_stage/process_modifiers.json) describe
how cell tolerances, environmental inputs and available storage affect
biological processes. Each definition has a stable ID, translated text, display settings,
a source, a target, an operation and a response function with its coefficients.

The [organelle and modifier review tracker](organelle_review.md) records shared reactions,
scientific support, Auto-Evo comparisons and outstanding balance questions.

## Reading the inspector in game

Open **Cell Processes** and select **Factors** on a reaction. The panel averages
all contributors over time. The inspector shows the most recent simulation step
for one contributor, including its own stores, free space and ATP controls. When
several cells or reaction yields contribute, use the reaction selector to switch
between them. While paused, newly inspected reactions use the last completed simulation
step. A cell that has yet to run its first step has no sample.

In the cell editor, open **Factors** in the process list or choose **Inspect metabolism**
on a bacterial system. These estimates follow
the editor's light, resource and ATP demand settings. A living cell can run out
of a substrate even when the editor predicts a high rate.

On a microbe species page in Thriveopedia, **Inspect metabolism** compares the
same species across discovered patches at average light. The
[evolution lab](evolution_lab.md#inspecting-metabolic-reactions) records this
same estimate for patch residents.

The reaction rate and any blocking factor appear first, followed by inputs and
outputs. Stored compounds show the amount consumed or produced per second.
Ambient inputs such as light and oxygen affect reaction speed. Environmental
outputs show the theoretical rate because live cells do not deposit them in the water.
Each source shows its base rate and its contribution to expressed capacity.
Whole-cell speed applies to the combined capacity. Health, osmoregulation, patch
production and organic uptake have their own sections because they affect different
quantities. Hover over a factor to read its definition and select **Show unchanged
factors** to include neutral responses.

## Editing occupancy

Set `Occupancy` on each definition in [organelles.json](../simulation_parameters/microbe_stage/organelles.json).
Include `Cytoplasm`, `Membrane` and `Protein` even when a cost is zero. Use fractions
from 0 to 1 at default expression. For example, `"Membrane": 0.06` reserves 6% of
the reference sphere's surface. Set `ScaleCytoplasmAndProteinWithVolume` to true for
costs that grow with volume. Membrane demand stays fixed as the cell grows.

For flagella, the three base values cover shared machinery. Add `MembranePerMotor`
and `ProteinPerMotor` for each motor including the first. Add `ProteinPerStandardFilament`
times the displayed length for each filament. These three increments are absolute
fractions of reference capacity. See the [worked examples](experimental/systems/metabolism.md#flagellar-occupancy).

For pili, add `MembranePerPilus` and `ProteinPerPilus` for every fibre including the first.
Each adhesion level adds `PilusPrimaryPerLevel` to protein and `PilusSecondaryPerLevel` to
membrane. Locomotion swaps the two. These are absolute shares of the reference budgets
and apply once per system. `PilusAdhesionInvestmentPerLevel` and
`PilusLocomotionInvestmentPerLevel` control the relative investment used for construction.
See the [pilus examples](experimental/systems/metabolism.md#pilus-occupancy).

For injectors, add `MembranePerInjectorSite` and `ProteinPerInjectorSite` for every site,
including the first. Each penetration level adds `ProteinFractionPerPenetrationLevel`
of the layout's base protein demand. Each payload level adds `ProteinFractionPerPayloadLevel`
of that same base. The sliders' own `PerLevel` values control construction, damage and
reassembly independently. See the [injector examples](experimental/systems/metabolism.md#injector-occupancy).

The three coefficients for nutrient capture, organic import and undulation live in
[bacterial_occupancy.json](../simulation_parameters/microbe_stage/bacterial_occupancy.json).
See the [reference values and worked examples](experimental/systems/metabolism.md#bacterial-occupancy).

## Organelle sliders

Add a `Sliders` dictionary alongside `Processes` in [organelles.json](../simulation_parameters/microbe_stage/organelles.json).
Each key identifies an inherited setting. Use acetogenesis as a working example.
All sliders use the same inherited level storage.

| Field | Meaning |
| --- | --- |
| `Name`, `Description` | Translation keys for the label and tooltip. In the tooltip, `{0}` is the default level, `{1}` is the per-level change and `{2}` is the product name for yield. |
| `Min`, `Max`, `Default` | Inclusive integer levels and the starting level. The default selects the original recipe. |
| `IncreaseCost`, `DecreaseCost` | Non-negative MP per step in each direction, charged on the net change from the inherited level |
| `Process` | A reaction ID in this organelle's `Processes` for reaction sliders |
| `Effect`, `PerLevel` | One of the effects below and its signed change per level for reaction sliders |
| `AlternateProcesses` | Optional for `Expression`. Lists replacement reactions supplied by upgrades, such as pigment variants. |
| `Output` | Required only for `Yield`. Names a stored product. |

* `Expression` sets relative investment to 1 plus the difference from `Default` times `PerLevel`.
  It scales the named reaction's rate and the system's protein, membrane and cytoplasm use.
  A system can have one expression slider. Use a positive increment and keep the factor
  positive across the full range. Only the configured range and available MP constrain edits.
  Systems with no expression slider keep the baseline reaction rate.
* `Rate` uses the same factor on just the named process without changing investment.
* `Yield` adds the level difference times `PerLevel` to the product's molecular coefficient
  or, for a process without stoichiometry, its output in bag units. Inputs and turnover stay fixed.
  The remaining carbon goes to untracked products. Each molecular variant must pass the
  recipe balance checks. Use at most one yield control per reaction.
* `WallThickness` controls a [unique wall](experimental/systems/cellular_biology.md#peptidoglycan-wall).
  Start at 1 and omit `Process`. `PerLevel` gives a positive integer number of armor points per level.
  The tooltip uses `{0}` for the total armor points and `{1}` for the wall's ammonia cost at the current area.
* `Adhesion` and `Locomotion` are specific to [pili](experimental/systems/cellular_biology.md#pilus-encrustation).
  Use `adhesiveStrength` and `locomotiveStrength` with range 0–5, default 0 and no
  `Process` or `PerLevel`. The adhesion tooltip uses `{0}` and `{1}` for damage and
  osmoregulation savings at the previewed level. The locomotion tooltip uses the same
  placeholders for crawl speed and the fraction of base swimming ATP used per second.

`ProcessSystem.GetOrganelleProcesses` selects the recipe and rate before merging. Different
yields stay separate through storage limits, self-supply and Auto-Evo. The inspector shows the
resulting molecular transfers. Do not multiply an expressed rate by investment a second time.

## Including the environment

Use `SimulationParameters.Instance.ProcessModifiers.Definitions` to look up shared definitions
by stable ID. For a prediction, reuse a list and choose the same time of day as the prediction.

```csharp
var effects = new List<ProcessModifierEffect>(24);
var modifiers = SimulationParameters.Instance.ProcessModifiers;
var result = modifiers.GetBreakdown(process.Process, biome, scores, CompoundAmountType.Current, effects);
```

Each `GetBreakdown` call replaces the list contents. A row gives the definition, source
value (`Input`) and result (`Value`). For substrates, `Compound` identifies the resource
or product and `Requirement` gives the demand or reference level when applicable.
`Visible` honours `Display.ShowWhenNeutral`. Read the definition's `Name` and
`Description` on refresh so a change of language is reflected.

Group rows by `Definition.Target`. For percentage display use `Multiplier - 1` on
multiplicative effects and `Addend` on additive effects. For multiplier display use
the factor itself. The neutral values are one for multiplication and zero for addition.

* `result.Cell` contains the separate speed, health and osmoregulation factors.
  The oxygen and UV resistance investments add to `SliderOsmoregulationAdditionalModifier`.
  Bacterial cells use `temperaturePermeability` in place of `temperatureOsmoregulation`.
  Its input is signed degrees outside the effective temperature range, negative for cold
  and positive for heat. The `IonLeakage` row shows the multiplier. The maintenance ledger
  uses `ExcessPermeability` to charge only the increase over the pH-adjusted leak.
  The existing whole-cell temperature multiplier remains active on physical organelle layouts.
  Compute cell totals once even if the same cell contributes several processes.
  The tolerance ranges, organelle contributions and patch conditions still determine
  the raw scores in `MicrobeEnvironmentalToleranceCalculations`.
* `result.Ambient` combines pigment yield and environmental inputs. Spectrum uses
  unfiltered biome daylight. Available light uses the requested time of day.
  Pigment absorption also determines the colour reflected by photosynthetic systems.

For a merged process, pass a separate list to `ProcessSystem.CalculateProcessMaximumSpeed`
to inspect the prediction including biome availability or `SelfSupplyLimits`. The
self-supply limit replaces the biome availability check. This call appends rows for
the factors it computes, including ambient effects. The caller supplies
the whole-cell speed factor. Avoid concatenating these rows with the unmerged
breakdown, which would duplicate several effects. Lower-level methods such as
`ResolveToleranceValues` and `CalculateEnvironmentalSpeedFactor` also append rows.

## Inspecting actual throughput

To inspect a running process, attach a reusable list to
`SingleProcessStatistics.ModifierEffects`. Lock that statistics instance while
attaching the list, copying the results or detaching it by assigning null. Each
simulation step clears the list and records the pigment and environmental
responses. If inventory or storage constrains the reaction, the list includes only
the tightest bound. For example, enough glucose for half a step and ATP space for
a quarter step give a single storage multiplier of 0.25.

Read `LatestStepSpeed` under the same lock for the actual speed corresponding to
those rows. It includes regulation and ATP production controls. `CurrentSpeed`
averages multiple snapshots. Leave the list detached when the inspector is closed.

## Editing the data

Validate changes against the [JSON schema](process_modifiers.schema.json). The game
also checks the supported source, target, operation and function combinations, rejects
duplicate and unused parameters, and checks curve constraints at load time. Restart
the game after changing definitions.

* Tolerance score floors cap the penalty. A temperature score above one earns
  a speed bonus and a pressure score above one earns a health bonus. A score
  exactly equal to one earns neither bonus. Each resistance investment has its
  own cap before the costs are added.
* Solar band fractions must sum to one. The green pigment in unfiltered sunlight
  sets the reference yield. Thermosynthesis peaks at the configured optimum and
  falls to zero at twice that temperature.

### Process-specific links

The optional `Modifiers` list in [bio_processes.json](../simulation_parameters/microbe_stage/bio_processes.json)
selects special responses by ID. Common responses follow from the inputs and
`Pigment` automatically. Duplicate, unknown and incompatible links fail at startup.

| Link | Required reaction | Application |
| --- | --- | --- |
| `lightAntenna` | Uses sunlight | Replaces the linear light response with a saturating curve normalised at full light. |
| `hydrogenSupply` | Uses hydrogen | Applies a saturating response to dissolved hydrogen. |
| `oxygenInhibition` | Any linked reaction | Reduces the rate as ambient oxygen increases. |
| `ferrousIronSupply` | Uses sunlight and iron to produce glucose | `Environment.PatchProductionFactor` limits Auto-Evo production using dissolved iron stock. Live cells already consume stored iron. |
| `pumpTransport` | Uses sunlight to produce ATP | `Environment.PumpTransport` increases uptake of dissolved organic matter once for the combined activity of all linked pumps. |

The patch and transport calculations can append rows when given a list. Their targets
are separate from process speed. Neither changes the available photon or carbon budget.

To introduce a new input or mathematical function, extend the typed bindings in
`ProcessModifierRegistry` and `ProcessModifierFunctions` and update the schema and
tests together. The simulation uses the resolved curves directly. Avoid doing string
lookups or collecting effect lists in per-cell updates.
