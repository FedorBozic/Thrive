# Cellular chemistry and metabolism

**Implemented.** [Compound definitions](../../../simulation_parameters/microbe_stage/compounds.json)
record physical meaning and storage. [Reaction definitions](../../../simulation_parameters/microbe_stage/bio_processes.json)
describe net molecular ratios and turnover where supported. [Organelles](../../../simulation_parameters/microbe_stage/organelles.json)
supply the relevant processes. Inspect [modifier definitions](../../../simulation_parameters/microbe_stage/process_modifiers.json)
and the [modifier guide](../../process_modifiers.md) for the factors applied to a reaction.

## Follow a reaction

1. Resolve the recipe once. A concentration used in an environmental response can differ from
   the molecules consumed. For example, the hydrogen response of acetogenesis depends on local H₂.
2. Apply the phenotype's expression, reaction yield, cell specialisation, protein allocation and environmental
   factors. The same pathway can have multiple contributing systems. Keep their rates distinct from
   repeated explanatory rows.
3. Check [storage](../../../src/microbe_stage/BacterialStorageProfile.cs) and the live
   [bag](../../../src/microbe_stage/CompoundBag.cs). A full output pool can throttle the process.
   A reference maximum, an unused opportunity and a successful transfer have different meanings.
4. Compare the [inspection](../../../src/microbe_stage/ProcessInspection.cs) with the
   [measured account](../../../src/microbe_stage/CompoundFlowAccount.cs). A theoretical gas exchange
   does not prove an atmospheric flux. See the [lab reference](../../evolution_lab.md#cell-chemistry-and-physical-units).

## Elemental sulfur

`bacterial_sulfidePhototrophy` consumes 12 sulfide equivalents and fixes six carbons per
glucose. Its `DepositsElementalSulfur` flag tells [ProcessSystem](../../../src/microbe_stage/systems/ProcessSystem.cs)
to retain one amol of S atoms per amol of sulfide actually withdrawn, after light, carbon,
substrate and output capacity limit turnover. Expression affects the rate through the usual
process calculation. Incoming sulfide stays in the surface buffer until used.

[CompoundBag](../../../src/microbe_stage/CompoundBag.cs) stores this solid separately from
exchangeable compounds. Cells retain it in the dark and split it equally at division.
Version 1 bags load with zero sulfur. The [granules](cellular_biology.md#sulfur-granules)
provide a visual record without changing energy, protein budgets or Auto-Evo. The dark
chemosynthesis reactions still have unresolved products and receive no deposition flag.

## Ferric iron

`bacterial_photoferrotrophy` uses 24 Fe(II) per glucose. The rusticyanin reaction
`iron_chemolithoautotrophy` uses Fe(II) and oxygen to supply ATP. Both recipes set
`DepositsFerricIron`, including their yield variants. Each amol of Fe(II) actually withdrawn
by either reaction adds one amol of Fe atoms to [the surface deposit](cellular_biology.md#iron-deposits).
Uptake, chunk breakdown and unused substrate add nothing to that deposit. The eukaryotic
ferroplast stays outside this bacterial model.

`CompoundBag` version 3 stores ferric iron separately from the exchangeable ferrous buffer
and elemental sulfur. Earlier versions start with zero ferric iron and retain any saved sulfur.
Both deposits persist when reactions stop and split equally at division. The current model
leaves reaction rates, protein costs, environmental iron supply and Auto-Evo unchanged.

## Acetogenesis slider experiment

**Expanded after `9075f7d4f`.** Both [organelle sliders](../../process_modifiers.md#organelle-sliders)
start at level 1, the unmodified rate and recipe. The cytoplasm anchor has no sliders.
[Pilus strengths](cellular_biology.md#pilus-encrustation) adjust surface and protein
demand independently of process rates. They use separate adhesion and movement rules.
All other systems with reactions have expression. Each step
adds 10% of baseline throughput and the same fraction of the system's protein, membrane
and cytoplasm demand. Levels 1–31 span one to four times the starting investment.
Steps cost 1 MP up and 0.5 MP down. Expression follows pigment and toxin upgrades and
leaves the extra glycolysis of nucleated cells alone.

Energy efficiency levels 1–6 cost 20 MP up or 15 MP down per step. Each step adds
1% of the original ATP yield to respiration, fermentation, iron oxidation, rhodopsin
and radiosynthesis. Thermosynthesis uses the same increment for its glucose output.
These are experimental yields at fixed inputs and turnover. The heat, radiation and
rhodopsin models use bag units directly.

Acetogenesis consumes 12 H₂ and six CO₂. Level 1 recovers 0.95 glucose equivalents.
Each step recovers another 0.01, up to one. Residual carbon closes the balance.
The pathway still produces no direct ATP. Yield affects the glucose available to
glycolysis. The independent patch conversion of hydrogen stock to population energy
remains a calibration assumption. Other molecular carbon fixation pathways already
recover all input carbon. They have no yield slider. Nitrogen fixation likewise
keeps the balanced ammonia yield.

The modifier and speed tests compare demand, MP, molecular balance, live production and prediction.
Compare the starting energy margin and persistence across vent and pond origins before treating the
prices or default yield as balanced.

## Patch requirements

**Discovery conditions after `c89547cca`.** Players and wild clades evaluate the same requirements
in [organelles.json](../../../simulation_parameters/microbe_stage/organelles.json). Use an object
for one condition or an array of objects for several conditions that must hold together.
Separate objects in the outer `UnlockConditions` array are alternatives. For example,
photoferrotrophy requires both light and dissolved iron in the same patch.

```json
"UnlockConditions": [
  {
    "PatchCompound": [
      { "Compound": "sunlight", "Min": 1 },
      { "Compound": "iron", "MinimumMicromolar": 1 }
    ]
  }
]
```

`Min` and `Max` include their endpoints. They use patch display amounts, including percent
of surface sunlight, gas percentages and hundredths of a degree for temperature.
`AmbientPresent` requires a positive ambient gas fraction. `MinimumMicromolar` uses the
local dissolved concentration from [marine chemistry](../../../src/general/world_effects/MarineChemistry.cs).
The older `DissolvedPresent` accepts any positive density and amount. `AllowMineralChunks`
also accepts a stocked deposit of the corresponding type used by Auto-Evo. Its runoff
is accessible even to a cell that cannot engulf. Never add chunk amounts to a concentration.

| System | Requirements for an independent origin in one occupied sample |
| --- | --- |
| Rusticyanin | At least 0.01% oxygen and either 1 µM dissolved iron or an iron deposit |
| Chemosynthesizing proteins | CO₂ present and either 0.01 µM dissolved sulfide or a sulfur deposit |
| Sulfur phototrophy | At least 1% sunlight and 0.01 µM dissolved sulfide |
| Photoferrotrophy | At least 1% sunlight and 1 µM dissolved iron |
| Nitrogenase | N₂ present and ammonia limiting the clade's [settled population](auto_evo.md#migration-and-discovery) |
| Thermosynthase | LAWK off and positive [thermal potential](../../../src/auto-evo/simulation/HydrothermalFlow.cs), requiring water above 60 °C and a colder adjacent patch |
| Toxisome | Another living microbial clade in the same habitat |
| Flagellum and hydrogenase | No additional requirement |
| Rhodopsin and thylakoids | At least 1% sunlight |
| Metabolosomes | At least 1% oxygen |

The mineral and oxygen floors are provisional gameplay settings. They exclude traces left
by exchange and allow iron oxidation before the metabolosome threshold. Flagella still
cost energy to run. Neither the player nor wild clades need a speed or ATP milestone.
The editor uses the destination's long-term conditions. Its checklist shows a qualifying
occupied sample if one exists, otherwise the first occupied sample. Time-of-day previews
leave these values unchanged. Transfer from a local donor skips these requirements.

Actual fixation still needs carbon. `Innovation` identifies the
machinery for protein and membrane costs, pigment rendering and wild mutation strategies.
Player statistics and cell measurements remain available to upgrades and later-stage prototypes. See the
[science review](../../organelle_review.md#thylakoid-access) and
[acquisition rules](cellular_biology.md#organelle-acquisition).

## Pending scientific work

Update the [system and modifier tracker](../../organelle_review.md) for each review. Priorities include
fermentation product costs, electron acceptors in dark sulfur reactions and oxygenic fixation limits.
Oxygen-dependent iron oxidation and light-driven iron fixation can share a donor while serving different
niches. Preserve that distinction when reviewing overlap. New families and exotic pathways
remain proposals. Use the [U3.1 controls](../experiments/established_findings.md)
before changing yields or discovery costs.
