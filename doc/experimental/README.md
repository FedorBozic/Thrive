# Experimental microbe stage

**Start new work from the latest `master`.** Merge `8b84c3c95` brought Integration 1 from
`codex/main` into `master`, combining the experimental microbe stage with Godot 4.8 .NET
and the .NET 11 SDK. See [merge verification](verification.md#merging-integration-1-into-master)
for the tested versions and results.

## Start a new conversation

[Copy a thread prompt](thread_prompts.md). The seven threads share one checkout. Check the branch,
working tree and recent commits first. A read-only review can stay on the current branch.
For a new implementation, create a short-lived `codex/<task>` branch from the current local `master`.
Continue an existing task on its feature branch. Coordinate before switching branches or editing
shared files. See the [project overview](project_overview.md) and [roadmap](roadmap.md).

## Local toolchain

On this Windows installation, run the following from the repository root in each PowerShell session
used for builds, tests, Godot previews or the evolution lab.

```powershell
. .\reports\lab\master-integration\Use-ThriveMaster.ps1
dotnet --version
Get-Command godot-mono
```

The first line selects the local SDK and engine for that session. The merge was verified with
SDK 11.0.101 and Godot 4.8 .NET. The helper lives in the ignored `reports/` directory.
For another installation, follow the [setup instructions](../setup_instructions.md#godot-net-version)
and check the submodule revisions pinned by the branch.

## Choose a reading route

| Working on | Read next |
| --- | --- |
| Integration or a feature spanning systems | [Architecture](architecture.md) and [shared quantities](integration_contracts.md) |
| Morphology, colonies, structure and reproduction | [Cellular biology](systems/cellular_biology.md) |
| Reactions, proteins, storage and science review | [Metabolism](systems/metabolism.md) and [assumptions](scientific_assumptions.md) |
| Cellular maintenance and osmoregulation | [Current costs](systems/metabolism.md#cellular-maintenance) and [proposed work after CM2B.3](systems/metabolism.md#proposed-maintenance-work-after-cm2b3) |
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
