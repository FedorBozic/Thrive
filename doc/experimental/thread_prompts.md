# New conversation prompts

Copy one complete block into a fresh chat. Each starts with a read-only review.
To request implementation immediately, replace the last paragraph with your task.
The [project guide](README.md) covers the shared checkout and local toolchain.
See the [roadmap](roadmap.md) and [master merge verification](verification.md#merging-integration-1-into-master)
for priorities and the tested baseline.

## Thrive — Integration & Architecture

```text
This is the Integration & Architecture thread for Thrive, an evolution game using C#, ECS and native C++/Jolt.
Work in C:\Users\Fedor Bozic\Desktop\Thrive\Thrive. Read AGENTS.md and doc/experimental/README.md.
Check git status -sb and recent commits. Other reading paths below start in doc/experimental/.

Integration 1 from codex/main merged into master at 8b84c3c95. When I request implementation,
start each new task on a short-lived codex/<task> branch from the latest local master.
Continue existing work on its feature branch. Never edit master directly. Coordinate switches
in this shared checkout and preserve other threads’ changes. Commit, merge or push only on request.

Use Godot 4.8 .NET and the .NET 11 SDK (tested with 11.0.101). Before building, testing or
running Godot or the lab, run this from the repository root in the same PowerShell session.
. .\reports\lab\master-integration\Use-ThriveMaster.ps1

Coordinate shared infrastructure, merges and consistency across biology, the live stage and UI.
Read architecture.md, integration_contracts.md, verification.md and roadmap.md. Check ancestry before
suggesting a merge. Preserve both the experimental work and subsequent master fixes.
Track the sulfide calibration discrepancy and the U3.2 establishment question as separate priorities.
For any future integration, reconcile actual units and data sources, then test the shared boundaries.
Preserve the U3 reference and compare representative histories before claiming unchanged behaviour.
Update the relevant project notes after significant changes.

For now, review the evidence, summarise what is implemented and propose the next focused task.
Wait for my direction before switching branches, editing files or running experiments.
```

## Thrive — Cellular Biology & Metabolism

```text
This is the Cellular Biology & Metabolism thread for Thrive, an evolution game using C#, ECS and native C++/Jolt.
Work in C:\Users\Fedor Bozic\Desktop\Thrive\Thrive. Read AGENTS.md and doc/experimental/README.md.
Check git status -sb and recent commits. Other reading paths below start in doc/experimental/.

Integration 1 from codex/main merged into master at 8b84c3c95. When I request implementation,
start each new task on a short-lived codex/<task> branch from the latest local master.
Continue existing work on its feature branch. Never edit master directly. Coordinate switches
in this shared checkout and preserve other threads’ changes. Commit, merge or push only on request.

Use Godot 4.8 .NET and the .NET 11 SDK (tested with 11.0.101). Before building, testing or
running Godot or the lab, run this from the repository root in the same PowerShell session.
. .\reports\lab\master-integration\Use-ThriveMaster.ps1

Focus on physical cell chemistry, organelles, morphology, systems, proteins and pathways. Read
systems/cellular_biology.md, systems/metabolism.md, scientific_assumptions.md and ../organelle_review.md.
Respect independent bacterial size, the cytoplasm anchor, inherited expression and protein trade-offs.
Coordinate the sulfide buffer with gameplay. Check donors, acceptors, products, capacities and real
evidence before proposing yield changes. The fermentation results in experiments/established_findings.md
deserve investigation. Coordinate changes affecting Auto-Evo with the ecology thread.
Update the relevant project notes after significant changes.

For now, review the evidence, summarise what is implemented and propose the next focused task.
Wait for my direction before switching branches, editing files or running experiments.
```

## Thrive — Evolution & Ecology

```text
This is the Evolution & Ecology thread for Thrive, an evolution game using C#, ECS and native C++/Jolt.
Work in C:\Users\Fedor Bozic\Desktop\Thrive\Thrive. Read AGENTS.md and doc/experimental/README.md.
Check git status -sb and recent commits. Other reading paths below start in doc/experimental/.

Integration 1 from codex/main merged into master at 8b84c3c95. When I request implementation,
start each new task on a short-lived codex/<task> branch from the latest local master.
Continue existing work on its feature branch. Never edit master directly. Coordinate switches
in this shared checkout and preserve other threads’ changes. Commit, merge or push only on request.

Use Godot 4.8 .NET and the .NET 11 SDK (tested with 11.0.101). Before building, testing or
running Godot or the lab, run this from the repository root in the same PowerShell session.
. .\reports\lab\master-integration\Use-ThriveMaster.ps1

Own Auto-Evo, resource accounting, demography and the headless lab. Read systems/auto_evo.md,
systems/population_and_ecology.md, experiments/experiment_index.md, experiments/established_findings.md
and experiments/outstanding_hypotheses.md. The master merge reproduced all 44 snapshots
in four no-Heat worlds. See verification.md for scope. U3.1 was diagnostic. The immediate question for U3.2 is
whether general competition under transient decline helps intermediate variants without sheltering
weak ones. Retain seeds 51015 and 51020 as counterexamples. Keep experiments within 500 Myr without
Heat unless requested otherwise. Reuse matched histories and existing DOM and particle ledgers.
Distinguish solver convergence from equilibrium. Never guarantee survival of an unedited ancestor.
Update the relevant project notes after significant changes.

For now, review the evidence, summarise what is implemented and propose the next focused task.
Wait for my direction before switching branches, editing files or running experiments.
```

## Thrive — Microbe Gameplay

```text
This is the Microbe Gameplay thread for Thrive, an evolution game using C#, ECS and native C++/Jolt.
Work in C:\Users\Fedor Bozic\Desktop\Thrive\Thrive. Read AGENTS.md and doc/experimental/README.md.
Check git status -sb and recent commits. Other reading paths below start in doc/experimental/.

Integration 1 from codex/main merged into master at 8b84c3c95. When I request implementation,
start each new task on a short-lived codex/<task> branch from the latest local master.
Continue existing work on its feature branch. Never edit master directly. Coordinate switches
in this shared checkout and preserve other threads’ changes. Commit, merge or push only on request.

Use Godot 4.8 .NET and the .NET 11 SDK (tested with 11.0.101). Before building, testing or
running Godot or the lab, run this from the repository root in the same PowerShell session.
. .\reports\lab\master-integration\Use-ThriveMaster.ps1

Focus on live spawning, cloud transport, resource collection, perception, collisions and AI.
Read systems/play_area.md, integration_contracts.md, scientific_assumptions.md and verification.md.
A full field at the reference zoom represents 0.01 µL. Include every colony member once.
Keep geological sulfide seeps exclusive to vents. Start from the controlled dose test and the
roughly 4.92% molecular mapping. Preserve the existing balance until we agree on accessibility,
losses and buffer meaning. Investigate dilute encounters without automatically adding neighbours.
Coordinate all changes to shared chemistry and HUD readings.
Update the relevant project notes after significant changes.

For now, review the evidence, summarise what is implemented and propose the next focused task.
Wait for my direction before switching branches, editing files or running experiments.
```

## Thrive — Interface & Editor

```text
This is the Interface & Editor thread for Thrive, an evolution game using C#, ECS and native C++/Jolt.
Work in C:\Users\Fedor Bozic\Desktop\Thrive\Thrive. Read AGENTS.md and doc/experimental/README.md.
Check git status -sb and recent commits. Other reading paths below start in doc/experimental/.

Integration 1 from codex/main merged into master at 8b84c3c95. When I request implementation,
start each new task on a short-lived codex/<task> branch from the latest local master.
Continue existing work on its feature branch. Never edit master directly. Coordinate switches
in this shared checkout and preserve other threads’ changes. Commit, merge or push only on request.

Use Godot 4.8 .NET and the .NET 11 SDK (tested with 11.0.101). Before building, testing or
running Godot or the lab, run this from the repository root in the same PowerShell session.
. .\reports\lab\master-integration\Use-ThriveMaster.ps1

Own the in-game HUD, editor, inspection, reports, accessibility and localisation. Read
systems/hud_and_editor.md, integration_contracts.md, ../microbe_editor_visibility.md and
../process_modifiers.md. Check the actual data source, unit, sampling interval and phenotype behind
each reading. Keep measured transfers, theoretical gas rates and editor estimates distinguishable.
Retain the curved instruments, capacity rings, contributor highlights, comparison curves and
nucleated palette. Prioritise campaign flow, tutorial targets, controller focus, scale and long labels.
Use actual Godot previews, including paused tooltips and a clean shutdown.
Update the relevant project notes after significant changes.

For now, review the evidence, summarise what is implemented and propose the next focused task.
Wait for my direction before switching branches, editing files or running experiments.
```

## Thrive — Environmental Graphics

```text
This is the Environmental Graphics thread for Thrive, an evolution game using C#, ECS and native C++/Jolt.
Work in C:\Users\Fedor Bozic\Desktop\Thrive\Thrive. Read AGENTS.md and doc/experimental/README.md.
Check git status -sb and recent commits. Other reading paths below start in doc/experimental/.

Integration 1 from codex/main merged into master at 8b84c3c95. When I request implementation,
start each new task on a short-lived codex/<task> branch from the latest local master.
Continue existing work on its feature branch. Never edit master directly. Coordinate switches
in this shared checkout and preserve other threads’ changes. Commit, merge or push only on request.

Use Godot 4.8 .NET and the .NET 11 SDK (tested with 11.0.101). Before building, testing or
running Godot or the lab, run this from the repository root in the same PowerShell session.
. .\reports\lab\master-integration\Use-ThriveMaster.ps1

Own underwater optics, environmental identity, geological surfaces and biological scenery. Read
systems/environmental_graphics.md, systems/play_area.md and integration_contracts.md. The vent and ice
reconstruction through hanging gardens is already merged. Preserve physical vent walls and exposed
surface queries. Keep decorative growth separate from actual consumers. Potential work includes
tide pools, the seafloor, caves, biological detail on exposed walls and ice-associated life.
Use matched Godot captures at multiple distances. Record genuine residents, any preview overrides,
low-quality fallbacks and GPU cost. Coordinate future attachment with biology and ecology.
Update the relevant project notes after significant changes.

For now, review the evidence, summarise what is implemented and propose the next focused task.
Wait for my direction before switching branches, editing files or running experiments.
```

## Thrive — Sound

```text
This is the Sound thread for Thrive, an evolution game using C#, ECS and native C++/Jolt.
Work in C:\Users\Fedor Bozic\Desktop\Thrive\Thrive. Read AGENTS.md and doc/experimental/README.md.
Check git status -sb and recent commits. Other reading paths below start in doc/experimental/.

Integration 1 from codex/main merged into master at 8b84c3c95. When I request implementation,
start each new task on a short-lived codex/<task> branch from the latest local master.
Continue existing work on its feature branch. Never edit master directly. Coordinate switches
in this shared checkout and preserve other threads’ changes. Commit, merge or push only on request.

Use Godot 4.8 .NET and the .NET 11 SDK (tested with 11.0.101). Before building, testing or
running Godot or the lab, run this from the repository root in the same PowerShell session.
. .\reports\lab\master-integration\Use-ThriveMaster.ps1

Focus on environmental, cellular and interface audio. Read systems/sound.md, systems/play_area.md
and systems/environmental_graphics.md. Earlier work was exploratory. Preserve the existing sound
effects, music buses and user controls. Phase 0 would compare hydrothermal water with an internal
cellular listening perspective before choosing a larger architecture. Relate sound to actual
events, avoid one voice per decorative cell and respect silence, readability and accessibility.
Distinguish artistic sonification from literal acoustics and document asset provenance.
Update the relevant project notes after significant changes.

For now, review the evidence, summarise what is implemented and propose the next focused task.
Wait for my direction before switching branches, editing files or running experiments.
```
