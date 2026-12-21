# Cellular chemistry and metabolism

**Implemented.** [Compound definitions](../../../simulation_parameters/microbe_stage/compounds.json)
record physical meaning and storage. [Reaction definitions](../../../simulation_parameters/microbe_stage/bio_processes.json)
describe net molecular ratios and turnover where supported. [Organelles](../../../simulation_parameters/microbe_stage/organelles.json)
supply the relevant processes. Inspect [modifier definitions](../../../simulation_parameters/microbe_stage/process_modifiers.json)
and the [modifier guide](../../process_modifiers.md) for the factors applied to a reaction.

## Follow a reaction

1. Resolve the recipe once. A concentration used in an environmental response can differ from
   the molecules consumed. For example, the hydrogen response of acetogenesis depends on local H₂.
2. Apply the phenotype's expression, adaptation, specialisation, protein allocation and environmental
   factors. The same pathway can have multiple contributing systems. Keep their rates distinct from
   repeated explanatory rows.
3. Check [storage](../../../src/microbe_stage/BacterialStorageProfile.cs) and the live
   [bag](../../../src/microbe_stage/CompoundBag.cs). A full output pool can throttle the process.
   A reference maximum, an unused opportunity and a successful transfer have different meanings.
4. Compare the [inspection](../../../src/microbe_stage/ProcessInspection.cs) with the
   [measured account](../../../src/microbe_stage/CompoundFlowAccount.cs). A theoretical gas exchange
   does not prove an atmospheric flux. See the [lab reference](../../evolution_lab.md#cell-chemistry-and-physical-units).

## Lineage requirements

**After Integration 1.** A `Lineage` condition in `UnlockConditions` reads completed sunlit
generations, past exposure to a donor and inherited protein families. Rhodopsin and thylakoids
each require one sunlit generation. The iron and sulfur routes still need two, past exposure to
their donor, inherited light harvesting and the matching oxidation family. Changing the preview
patch or acquiring a precursor in this editor cannot satisfy a lineage requirement.
`Innovation` identifies the phototrophic machinery. It no longer selects an unlock rule.
Player statistics remain player-specific. Wild lineages evaluate the lineage requirements
against their own history. See the [science review](../../organelle_review.md#thylakoid-access)
and [development tests](cellular_biology.md#organelle-development).

## Pending scientific work

Update the [system and modifier tracker](../../organelle_review.md) for each review. Priorities include
fermentation product costs, electron acceptors in dark sulfur reactions and oxygenic fixation limits.
Oxygen-dependent iron oxidation and light-driven iron fixation can share a donor while serving different
niches. Preserve that distinction when reviewing overlap. New families, world-dependent unlocks and
exotic pathways remain proposals. Use the [U3.1 controls](../experiments/established_findings.md)
before changing yields or discovery costs.
