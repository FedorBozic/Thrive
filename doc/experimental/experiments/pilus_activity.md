# AI pilus activity

**Measured after `f5f8f743d` with AI encrustation enabled.** These are observations
of the live AI used to calibrate [Auto-Evo](../systems/auto_evo.md#pilus-use).
The diagnostic scene runs the microbe simulation and Jolt without Auto-Evo
selecting the designs.

## Trial design

Each site started with six cells of each of twelve designs. All were variants of
the peritrichous founder. The reference had adhesion 1 and locomotion 2. Other
groups changed one setting at a time to adhesion 0 or 5, locomotion 0, 1 or 5,
maximum activity, zero activity, one flagellum or undulating filament form.
Two further controls combined zero locomotion with zero activity or one flagellum.

Each world supplied a random patch of the requested type and a site within
300 units of the origin along each horizontal axis. Place the cohort within 60
units per axis of the site, excluding solid walls and overlaps but allowing
fissures. Keep the patch environment, currents, clouds and chunks. Use neutral
physiological tolerances and replace resident species with the cohort. There
was no player, imposed steering, ATP top-up or added predator population.

After one second of environmental warm-up, sample each tagged AI cell at 20 Hz
until death, loss of the AI component or the end of the trial. Exclude offspring.
Pool tick counts before dividing. The CSV files record these quantities per cell.

- A start enters setup. A landing completes setup and activates protection.
  **Ever** counts cells with at least one landing, including cells that later released.
- **Setup**, **attached** and **crawling** use living time as the denominator.
  Crawling is the subset of attached ticks with actual pilus travel. Drifting
  with a particle or pushing against an edge adds no travel.
- **Crawl share** divides those moving ticks by the sum of those ticks and
  unanchored swim-command ticks. Swim commands can include unsuccessful thrust.
  This approximates the propulsion mix used for speed and ATP cost. The study
  did not measure total ATP expenditure or revise the speed conversion.
- `distance` counts world units moved along supports. Fields beginning with
  `late` exclude the first ten seconds to check sensitivity to initial setup.

## Starter results

These 88 thirty-second trials contained 6,336 tagged cells, including 528 starters.
The table combines fitting and held-out sites for the unmodified starter.

| Biome | Starters | Ever % | Setup % | Attached % | Crawling % | Crawl share % |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Cave | 48 | 100.0 | 7.1 | 90.9 | 90.4 | 99.0 |
| Coastal | 48 | 100.0 | 7.2 | 90.7 | 90.2 | 98.9 |
| Estuary | 48 | 100.0 | 7.1 | 90.8 | 90.2 | 98.9 |
| Seafloor | 48 | 100.0 | 7.1 | 90.8 | 90.3 | 98.9 |
| Tidepool | 48 | 100.0 | 7.4 | 90.2 | 89.5 | 98.4 |
| Vents | 192 | 79.2 | 7.1 | 59.8 | 58.1 | 64.5 |
| Epipelagic | 48 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 |
| Ice shelf | 48 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 |

All 240 continuous-bed starters crawled. In vents 152 landed and 151 crawled.
The 130 that spawned over valid bed spent 83.7% of living time attached.
The other 62 spent 9.9% attached, with 22 eventually settling. A patch-wide
average cannot predict whether a particular spawn sits over a fissure.

## Calibration

Use the full 30-second period, including setup. Reserve seeds divisible by four for
validation. That leaves 30 continuous-bed and 24 vent trials for fitting. Pool
the five continuous beds, whose starter attachment rates ranged from 89.5% to
91.0% in the fitting sample. Pool the starter with its maximum-activity and
high-adhesion variants for the level 2 estimate. Both remained active foragers.

| Active pilus users | Bed attached % | Bed crawl share % | Vent attached % | Vent crawl share % |
| --- | ---: | ---: | ---: | ---: |
| Locomotion 1 | 91.1 | 99.1 | 62.1 | 66.8 |
| Locomotion 2 | 90.1 | 98.4 | 58.2 | 62.9 |
| Locomotion 5 | 87.2 | 96.2 | 50.4 | 54.5 |

Use rounded level 2 estimates and a common linear change per level within each
terrain class. The velocity and ATP rates while crawling still come from the
existing pilus rules. After the first ten seconds, pooled level 2 attachment
rose to 97.4% on continuous beds and 62.4% in vents. The corresponding crawl
shares were 98.4% and 64.0%.

The two sessile designs spent 92.1% of their time attached on continuous beds and
66.4% in vents. They crawled for 0% and 0.2% of living time respectively. Treat
them as stationary. The active founder with adhesion alone kept moving without
attaching. Neither the open-water controls nor the cells with zero adhesion
started setup.

Flagellated and undulating designs with locomotive strength 2 made 22,774
setup starts across 864 grounded cells and completed none. Setup occupied 59.6%
of their living time. Four longer trials containing 288 cells provided a separate
check. The 48 equivalent swimmers started setup 4,086 times and never finished.
The 12 unmodified seafloor starters spent 97.4% of their 90 seconds attached.

## Held-out performance

Compare mean absolute error in percentage points. Each observation pools six
replicates for one design at one held-out site. Give those groups equal weight.
Use all twelve designs for attachment and the seven active designs with adhesive,
motile pili for the propulsion mix. Exclude the open-water controls from error
scores. The earlier model allowed 80% attachment while resting on continuous
beds and 60% in vents. It used those shares for active crawling, quartered them
for swimmers and used inherited activity to mix active and resting time.

| Terrain | Measurement | Groups | Previous | Calibrated |
| --- | --- | ---: | ---: | ---: |
| Continuous | Attached time | 120 | 27.3 | 1.1 |
| Continuous | Crawl share | 70 | 19.0 | 1.5 |
| Vents | Attached time | 96 | 35.1 | 18.7 |
| Vents | Crawl share | 56 | 32.0 | 26.2 |
| All grounded | Attached time | 216 | 30.8 | 8.9 |
| All grounded | Crawl share | 126 | 24.7 | 12.5 |

Most of the vent improvement comes from excluding unsuccessful attempts by swimmers
and distinguishing sessile cells. For the five active designs without swimming
motors, vent attachment error stayed close to 33 points. Test local bed coverage,
predator pressure and evolved metabolic designs before generalising these rates.
Recheck the swimmer estimates if ATP switching or the two-second setup changes.

## Reproduction

From this checkout's root in PowerShell, use the
[study scene](../../../test/experimental_scenes/PilusActivityStudy.cs) with the
world seed, simulated seconds, copies per design and optional biome names.
For example, the following measures two sites.

```powershell
. .\reports\lab\master-integration\Use-ThriveMaster.ps1
dotnet build
godot-mono --headless --path . res://test/experimental_scenes/PilusActivityStudy.tscn -- 101 30 6 Seafloor Vents
```

Godot 4.8 .NET and SDK 11.0.101 produced the reference runs. With no biome
arguments the study requests all six grounded types, Epipelagic and IceShelf.
It writes `reports/lab/pilus-calibration/<seed>-<biome>.csv` and replaces the
same pair on rerun. Seeds constrain site selection and AI draws. Physics and
worker scheduling can vary.

- Seeds 101–108 requested every study biome. Seed 104 lacked an ice shelf,
  107 lacked a coastal patch and 108 lacked an epipelagic patch. Use 136 for
  IceShelf, 137 for Coastal and 140 for Epipelagic.
- Additional Vents trials used 109–120, 123–129 and 131–135. Seed 130 could
  not fit all 72 cells in its sampled area. Exclude it and retain the same
  spacing rule. Missing and failed trials contribute no observations.
- Seeds 121–122 used 90 seconds, six copies, Seafloor and Vents. Keep these
  checks separate from fitting and validation.
