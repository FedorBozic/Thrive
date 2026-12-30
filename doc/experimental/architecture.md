# How the systems connect

| Stage | Principal code | What crosses the boundary |
| --- | --- | --- |
| Definitions | `simulation_parameters/microbe_stage/`, `SimulationParameters` | Compound calibration, storage profiles, reaction ratios, systems, modifiers |
| Species | `MicrobeSpecies`, `BacterialGeometry`, `BacterialPhysiology`, `BacterialExpression` | Heritable shape, effective expression, biological costs and capacities |
| Editor | `CellEditorComponent`, `BacterialSystemsPanel`, `MembraneCard` | Candidate phenotype, inherited limits and predicted costs |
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

## Physics and threaded updates

The previous Jolt step can overlap frame logic. Before the next fixed update plays commands or removes
entities, `WorldSimulation` waits for that step. Immediate entity creation, spawn playback and bulk
destruction use the same wait. Queuing a deletion alone does not block. Collision callbacks can read
entities until the step finishes, and destroying a body releases its collision buffer.

`PhysicalWorld` tracks background runs, including those started directly. The simulation owner waits
before changing bodies or collision buffers. A repeated wait returns the last result without drawing or
solving joints again. Collision callbacks must never wait for their own step. Disposing a world drains
outstanding native work and disconnects both debug drawing events.

The generated microbe simulation registers a cancellation callback when it creates the barrier. A failure
advances the phase and wakes the waiting threads. The main thread joins all the workers it queued, even
if cleanup also fails, and reports the first exception. The failed world stops updating and rejects
immediate entity changes so partial command buffers cannot be played back.

The regression cases cover [update order](../../test/code_tests/Engine/WorldSimulationTests.cs),
[worker failures](../../test/code_tests/Engine/SimulationThreadGroupTests.cs),
[joint updates and collision buffers](../../test/microbe_stage.tests/FilamentPhysicsTests.cs) and
[world disposal and generated runs](../../test/microbe_stage.tests/ThreadedSimulationTests.cs).
They check ordering and failure handling. The frequency of overlaps in long live sessions remains unmeasured.

## Safe places to add evidence

Use code-only tests for pure unit conversions and Godot tests for registered compounds, editor controls,
actual worlds and ECS behaviour. The lab can rerun identical worlds for numerical regressions. Compare
the biological snapshot with timing and memory noise stripped. Keep diagnostic overrides out of shared
game settings. See [integration contracts](integration_contracts.md).
