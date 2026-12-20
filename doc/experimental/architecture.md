# How the systems connect

| Stage | Principal code | What crosses the boundary |
| --- | --- | --- |
| Definitions | `simulation_parameters/microbe_stage/`, `SimulationParameters` | Compound calibration, storage profiles, reaction ratios, systems, modifiers |
| Species | `MicrobeSpecies`, `BacterialGeometry`, `BacterialPhysiology`, `BacterialExpression` | Heritable shape, effective expression, biological costs and capacities |
| Editor | `CellEditorComponent`, `BacterialSystemsPanel`, `BiochemistryEditor` | Candidate phenotype, inherited limits and predicted costs |
| Auto-Evo | `src/auto-evo/steps/` and `src/auto-evo/simulation/` | Fitness, accepted food shares, population changes, sustainable support |
| World | `GameWorld`, `PatchMap`, `Patch`, `HabitatWater`, `MarineChemistry` | Confirmed densities, temporary gameplay effects, chemistry, reservoirs and history |
| Local stage | `PatchManager`, `SpawnSystem`, `Spawners`, `CompoundCloudSystem` | Samples of resident groups and water, currents, obstacles and local uptake |
| Live cell | `CompoundBag`, `ProcessSystem`, `CompoundFlowAccount` | Accepted transfers, inventory constraints and realised speeds |
| Presentation | `MicrobeHUD`, `ProcessInspection`, `ProcessFactorList`, `SpeciesSampleReport` | Live and historical readings, tooltips and explanations |
| Laboratory | `src/tools/EvolutionLab.cs`, `EvolutionTelemetry`, `tools/evolution_lab.py` | Game-world runs, reproducible histories and post-processing |

Most stage types live under `src/microbe_stage/`. See the [engine architecture](../architecture.md),
[process modifier guide](../process_modifiers.md) and [Auto-Evo algorithm](../auto_evo.md).

## Three traces worth following

1. **Change a bacterium's size.** Follow `MorphologySettings.RelativeVolume` into `BacterialGeometry`,
   volume-dependent cytoplasm, membrane area, expressed demand and storage. Compare the editor rings,
   measured bag limits and `SimulationCache`. A UI update should not reapply expression or specialisation.
2. **Follow a cell into the scene.** Start at the patch's gameplay-adjusted density. Convert cells to
   expected adult groups once in `MicrobeSpawner.ExpectedGroups`. Sampling, terrain rejection and capacity
   determine encounters. HUD species fractions still count members.
3. **Read a reaction.** Compare the resolved recipe with environmental modifiers and storage constraints.
   The player account samples accepted amounts over a short window. The inspector can explain the last
   step while paused. The lab can estimate potential at patch conditions. Their timescales differ.

## Safe places to add evidence

Use code-only tests for pure unit conversions and Godot tests for registered compounds, editor controls,
actual worlds and ECS behaviour. The lab can rerun identical worlds for numerical regressions. Compare
the biological snapshot with timing and memory noise stripped. Keep diagnostic overrides out of shared
game settings. See [integration contracts](integration_contracts.md).
