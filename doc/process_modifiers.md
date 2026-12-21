# Biological process modifiers

[Process modifiers](../simulation_parameters/microbe_stage/process_modifiers.json) describe
how expression, protein adaptations, cell tolerances and environmental inputs affect
biological processes. Each definition has a stable ID, translated text, display settings,
a source, a target, an operation and a response function with its coefficients.

The [organelle and modifier review tracker](organelle_review.md) records shared reactions,
scientific support, Auto-Evo comparisons and outstanding balance questions.

## Reading the inspector in game

Open **Cell Processes** and select **Factors** on a reaction. The panel averages
all contributors over time. The inspector shows the most recent simulation step
for one contributor, including its own stores, free space and ATP controls. When
several cells or protein profiles contribute, use the reaction selector to switch
between them. While paused, newly inspected reactions use the last completed simulation
step. A cell that has yet to run its first step has no sample.

In the cell editor, open **Factors** in the process list or choose **Evolve**
on a bacterial system and then **Inspect metabolism**. These estimates follow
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

## Inspecting a system

Use `SimulationParameters.Instance.ProcessModifiers.Definitions` to look up definitions
by stable ID. For the actual effect of an upgrade, request a breakdown for each process
on the original system, before rates from several systems are merged.

```csharp
// Keep the list on the inspector and reuse it on refresh.
var effects = new List<ProcessModifierEffect>(5);
var modifiers = SimulationParameters.Instance.ProcessModifiers;
var breakdown = modifiers.GetBreakdown(system.Upgrades, process.Process, biome, effects);
```

Each `GetBreakdown` call replaces the list contents. A row gives the definition, source
value (`Input`) and result (`Value`). For substrates, `Compound` identifies the resource
or product and `Requirement` gives the demand or reference level when applicable.
`Visible` honours `Display.ShowWhenNeutral`. Read the definition's `Name` and
`Description` on refresh so a change of language is reflected.

Group rows by `Definition.Target`. For percentage display use `Multiplier - 1` on
multiplicative effects and `Addend` on additive effects. For multiplier display use
the factor itself. The neutral values are one for multiplication and zero for addition.

| Stage | Effects | Where it applies |
| --- | --- | --- |
| `breakdown.Capacity` | System expression | Multiplies the source rate before merging. Already included in `TweakedProcess.Rate`. |
| `breakdown.Speed` | Catalysis, substrate specialisation and local temperature/pH specialisation | Multiplies the expressed rate. Systems can share a merged rate only if their protein profiles match. |

Multiplying an expressed rate by capacity again would count expression twice.

## Including the environment

For a full prediction with the cell's tolerance scores, reuse a list with room for
the additional effects and choose the same time of day as the prediction.

```csharp
var effects = new List<ProcessModifierEffect>(24);
var modifiers = SimulationParameters.Instance.ProcessModifiers;
var result = modifiers.GetBreakdown(system.Upgrades, process.Process, biome, scores,
    CompoundAmountType.Current, effects);
```

* `result.System` contains the two factors above.
* `result.Cell` contains the separate speed, health and osmoregulation factors.
  The oxygen and UV resistance investments add to `SliderOsmoregulationAdditionalModifier`.
  Compute cell totals once even if the same cell contributes several processes.
  The tolerance ranges, organelle contributions and patch conditions still determine
  the raw scores in `MicrobeEnvironmentalToleranceCalculations`.
* `result.Ambient` combines pigment yield and environmental inputs. Spectrum uses
  unfiltered biome daylight. Available light uses the requested time of day.
  Pigment absorption also determines the colour reflected by photosynthetic systems.

For a merged process, pass a separate list to `ProcessSystem.CalculateProcessMaximumSpeed`
to inspect the prediction including biome availability or `SelfSupplyLimits`. The
self-supply limit replaces the biome availability check. This call appends rows for
the factors it computes, including protein and ambient effects. The caller supplies
the whole-cell speed factor. Avoid concatenating these rows with the unmerged
breakdown, which would duplicate several effects. Lower-level methods such as
`ResolveToleranceValues` and `CalculateEnvironmentalSpeedFactor` also append rows.

## Inspecting actual throughput

To inspect a running process, attach a reusable list to
`SingleProcessStatistics.ModifierEffects`. Lock that statistics instance while
attaching the list, copying the results or detaching it by assigning null. Each
simulation step clears the list and records the protein, pigment and environmental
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

* Expression is normalised to one at a level of one. A newly acquired system starts at that level.
* For substrate specialisation, turnover must be smaller than binding, and binding
  below one. If no external input can be sampled, the response uses the supply where
  the two strategies cross.
* For temperature and pH, the optimum bonus must exceed the specialist cost.
  The cost must be below one.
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
