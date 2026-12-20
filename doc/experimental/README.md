# Experimental microbe stage

**Integration 1 · codex/main** brings cellular chemistry, the simulated water sample and the interface into one checkout.
Start with the [project overview](project_overview.md) and [open work](roadmap.md).
The [verification record](verification.md) identifies the tested revisions, scope and limitations.

The local `master` merge combines this checkpoint with `66e906cec` and uses Godot 4.8 .NET
and the .NET 11 SDK. The original `codex/main` checkpoint still uses Godot 4.7.2 and .NET 10.
Check the current branch and its pinned submodules before building. See the
[master merge verification](verification.md#merging-integration-1-into-master).

## Start a new conversation

[Copy a thread prompt](thread_prompts.md). All seven work areas share this checkout.
Check the current branch, status and recent commits before editing. Old branches and chat summaries
describe earlier checkpoints. Newer code or recorded decisions can supersede them.

| Working on | Read next |
| --- | --- |
| Integration or a feature spanning systems | [Architecture](architecture.md) and [shared quantities](integration_contracts.md) |
| Morphology, colonies, structure and reproduction | [Cellular biology](systems/cellular_biology.md) |
| Reactions, proteins, storage and science review | [Metabolism](systems/metabolism.md) and [assumptions](scientific_assumptions.md) |
| Auto-Evo, demography and nutrient budgets | [Evolution and ecology](systems/auto_evo.md) and [population](systems/population_and_ecology.md) |
| Live spawning, uptake and currents | [Play area](systems/play_area.md) |
| HUD and editor | [Interface](systems/hud_and_editor.md) |
| Environment, geology and scenery | [Environmental graphics](systems/environmental_graphics.md) |
| Audio prototypes | [Sound](systems/sound.md) |
| Experiment design and results | [Evidence index](experiments/experiment_index.md), [findings](experiments/established_findings.md) and [hypotheses](experiments/outstanding_hypotheses.md) |
| Recovering past decisions | [History](development_history.md) and [known issues](known_issues.md) |

## Keep the record useful

For a material change, update the affected page and any changed agreement about quantities.
Record the revision or phase, what changed, how it was tested, and the next unresolved question.
Keep large captures and experimental histories outside Git. Put the important results, seeds and
comparators here so another checkout can understand them without the local files.

* **Verified** means the stated check ran on the named revision. Read its scope.
* **Implemented** means code is present. Performance, balance and scientific validity can still be open.
* **Diagnostic** means a lab intervention or offline calculation. Keep it separate from ordinary gameplay.
* **Proposed** means design work or a next experiment. A suggestion in a prompt grants no permission to implement it.
* **Superseded** records a replaced interpretation or an approach that failed its test.
