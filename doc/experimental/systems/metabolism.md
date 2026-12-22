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

## Acetogenesis slider experiment

**Implemented after `9c260d810`.** Find the acetogenesis card in Systems. The
[organelle settings](../../process_modifiers.md#organelle-sliders) replace the four shared
expression and enzyme modifiers. The standard expression of 10 gives one unit of machinery.
Levels 1–40 change throughput and all three capacity demands by 0.1 baseline units per step.
Increasing costs 1 MP and decreasing costs 0.5 MP. The JSON range replaces the previous per-generation ceiling.
Only systems with an explicit expression slider can vary investment.

Energy efficiency levels 0–10 cost 20 MP up or 15 MP down per step. Each reaction consumes
12 H₂ and six CO₂. Level 5 recovers 0.95 glucose equivalents, 5% below the earlier recipe.
Each step recovers another 0.01, up to one. Residual carbon closes the balance. The pathway
still produces no direct ATP. Yield affects the glucose available to glycolysis. The independent
patch conversion of hydrogen stock to population energy remains a calibration assumption.

The modifier and speed tests compare demand, MP, molecular balance, live production and prediction.
Compare the starting energy margin and persistence across vent and pond origins before treating the
prices or default yield as balanced.

## Patch requirements

**After Integration 1.** Players and wild mutations evaluate the same `PatchCompound` entries
in [organelles.json](../../../simulation_parameters/microbe_stage/organelles.json). Use an object
for one condition or an array of objects for several conditions that must hold together.
Separate objects in the outer `UnlockConditions` array are alternatives. For example,
photoferrotrophy requires both light and dissolved iron in the same patch.

```json
"UnlockConditions": [
  {
    "PatchCompound": [
      { "Compound": "sunlight", "Min": 1 },
      { "Compound": "iron", "DissolvedPresent": true }
    ]
  }
]
```

`Min` and `Max` include their endpoints. They use patch display amounts, including percent
of surface sunlight, gas percentages and hundredths of a degree for temperature.
`DissolvedPresent` instead requires positive cloud density and amount, excluding chunks.
The editor uses the current destination's long-term biome values. Previewing a different
time of day or inspecting another patch leaves those values unchanged.

Discovery of rhodopsin and thylakoids requires 1% sunlight. The iron and sulfur pathways
also need their matching dissolved donor. Actual fixation still needs carbon. `Innovation` identifies the
machinery for protein and membrane costs, pigment rendering and wild mutation strategies.
Player statistics and cell measurements remain player-specific. See the
[science review](../../organelle_review.md#thylakoid-access) and
[acquisition rules](cellular_biology.md#organelle-acquisition).

## Pending scientific work

Update the [system and modifier tracker](../../organelle_review.md) for each review. Priorities include
fermentation product costs, electron acceptors in dark sulfur reactions and oxygenic fixation limits.
Oxygen-dependent iron oxidation and light-driven iron fixation can share a donor while serving different
niches. Preserve that distinction when reviewing overlap. New families and exotic pathways
remain proposals. Use the [U3.1 controls](../experiments/established_findings.md)
before changing yields or discovery costs.
