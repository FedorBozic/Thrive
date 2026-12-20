# Integration 1 verification

Use `codex/integration-1` to identify this consolidated local checkpoint. The [history](development_history.md)
lists the recovery points. The build used .NET and Godot 4.7.2 .NET on Windows.
Raw results are local under `reports/lab/integration1/`. Large artifacts are excluded from Git.

## Checks

| Scope | Outcome |
| --- | --- |
| Play-area merge `4ab33375d` | Clean build and 14 focused Godot cases |
| UI merge `94828ac88` | Clean build, 319 code tests, 641 Godot tests and 128 Python lab tests passed |
| HUD cleanup and absorption coverage `5ecac5015` | Build with zero warnings or errors. 319 code tests passed on the runtime and 644 Godot tests passed including three new dose cases. |
| Repository checks | Changed-file compilation, files and localisation. A test brace issue was corrected. Git whitespace and documentation links checked separately. |

Reproduce with `dotnet build`, `dotnet run --no-build --project Scripts -- test --godot false`,
the same command with `--godot true` and `python -B tools/test_evolution_lab.py`.
Use `dotnet run --no-build --project Scripts -- check --diff-only compile files localization`
before committing while the files are still pending.

## Cross-system checks

- [Spawning](../../test/microbe_stage.tests/DensitySpawningTests.cs) exercises fractional groups,
  independent species, no accumulation while waiting, clearance checks and empty-sector persistence.
- [Sulfide](../../test/microbe_stage.tests/SulfideSourceTests.cs) covers vent discharge, accessible
  outlets, non-vent stock, reload and uptake. A 0.001 pmol grid dose with ample space was removed
  in a one-second test. The amount received corresponds to about 49.16 amol of processed sulfur
  equivalents. At 99.9% fill the withdrawal was partial. At full capacity there was none.
  Accepted amounts matched the flow account. [Why the molecular scales differ](scientific_assumptions.md).
- [Storage](../../test/microbe_stage.tests/BacterialStorageTests.cs) checks editor, cellular and
  Auto-Evo limits, volume-sensitive ring contributions, shrinking, partial transfers and shortfalls.
- [Inspection](../../test/microbe_stage.tests/ProcessInspectionTests.cs) checks the last measured step,
  modifiers, environment and stoichiometry. At respiration speed two the signed rates are about
  −4.667 glucose and +140 ATP in amol/s, with theoretical −28 oxygen and +28 carbon dioxide.

## Biological comparison

Run the merged `94828ac88` assembly against the U3 reference with combined treatment, both migration
and settling, no Heat, ten 50 Myr intervals and generation-zero capture. The later UI cleanup and
dose tests have no Auto-Evo changes. The local harness is `matched.py`. Configuration and comparison
records are in `matched/manifest.json` and `matched/analysis.json`.

| Worlds | Origin and seeds | Phototrophy and hydrogen |
| ---: | --- | --- |
| 18 | `NoThermosynthesis`, `PondOrigin`, `SunlitOrigin` × 101, 108, 2404 | Enabled and disabled, 1× H₂ |
| 3 | `SunlitOrigin` × 51001, 51015, 51020 | Enabled, 1× H₂ |
| 3 | `PondOrigin` × 101 | Disabled, 0×, 0.1× and 4× H₂ |

All **264 of 264** biological snapshots matched at full recorded precision. The comparison omits
timing and heap counters, canonicalises unordered accounting rows and normalises missing optional
empty fields. The selected worlds showed no biological divergence, so the full 240-world panel was
not repeated. This comparison does not test FPS, prove equilibrium or validate every seed.

## Godot preview record

The 25 PNGs in the local Integration1 gallery are actual 1600 × 900 game renders. A temporary
observer loaded three light-enabled 500 Myr checkpoints at 1× H₂. It took control of a resident,
suppressed introductory prompts and used freebuild for the editor. The observer and screenshots
are outside the repository. Patch values below precede the player substitution.

| World and patch | Controlled resident | Resident cells/µL | Patch cells/µL | Expected cells per reference field |
| --- | --- | ---: | ---: | ---: |
| Vent 101 · 5 | Moniix zoynula | 360.008 | 590.583 | 5.906 |
| Epipelagic 101 · 10 | Chalitor unteppian | 0.23448 | 0.28561 | 0.00286 |
| Tide pool 2404 · 8 | Cytus ceniolera | 12,393.96 | 12,404.18 | 124.04 |

These are arithmetic expectations before terrain, grouping, simulation limits and movement.
Use camera height 80 for full fields and 18 for close views. The intermediate camera height was
33 in vents and open water and 52 in the bloom. The editor and paused flow views cover the vent
and epipelagic residents. Repeated captures verified that the fossil buttons sit behind the reading
and the chart point pool is released at shutdown. No warning or error appeared in the final five
capture logs. The selected specimens and camera positions illustrate the UI and environment.
They do not describe a standard player's evolutionary trajectory.

## Merging Integration 1 into master

Local master at `66e906cec` and Integration 1 at `a9910f8c6` were combined on a temporary branch.
Master supplied Godot 4.8 .NET, .NET 11, updated submodules, reusable reproduction cost storage,
the common species speed overload, shared upgrade checks and other fixes. The integration retains
morphology, expression and the experimental default-upgrade behaviour. The existing Integration 1
sky texture was retained. The experimental branch and its tag still point to the original checkpoint.

The merged build passed with zero warnings using SDK 11.0.101 and Godot 4.8 .NET on Windows.
All 319 code, 657 Godot and 128 laboratory tests passed. Translation regeneration retained the
experimental English text in three overlapping wiki entries. The comparison against Integration 1
covered the dark vent 101, light-enabled pond 2404 and light-enabled sunlit starts 101 and 51015.
Conditions were 1× hydrogen, no Heat, combined treatment, both dynamics and ten 50 Myr steps.
All 44 biological snapshots including generation zero matched using the comparison rules above.
The local record is `reports/lab/master-integration/matched/audit.json`.
