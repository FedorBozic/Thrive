# Scientific assumptions and calibration boundaries

These are implemented model choices and derived quantities. They are not measurements of Archean water.
The experimental branch aims to make hypotheses testable while preserving playable time and space scales.

| Assumption | Interpretation and limitation |
| --- | --- |
| Reference bacterium | The one-micrometre diameter sphere has a volume of π/6 fL. At 70% water this is about 0.367 fL. Shape, area and relative volume then vary by phenotype. |
| [Bacterial forms](systems/cellular_biology.md#bacterial-forms) | Pears and plates use convex outlines, ellipsoid-like sections and an approximate surface area at fixed volume. The family transitions, control ranges and MP prices are gameplay assumptions. |
| [Curved rods](systems/cellular_biology.md#curved-rods) | Horseshoes, waves and open spirals are rigid planar capsules with circular sections. Bending preserves volume. An equivalent straight capsule gives the membrane area. These forms omit active undulation and flow between turns. |
| [Flexible filaments and helices](systems/cellular_biology.md#flexible-filaments-and-helices) | Filament strokes consume ATP and require protein investment. A calibrated thrust bonus approximates propulsion. Helices have circular sections along a rigid 3D path. Overlapping capsules approximate the strand and preserve clade mass. Bodies still move in the stage plane. |
| [Branching cells](systems/cellular_biology.md#branching-cells) | Arms and stalks are rigid, cytoplasm-filled extensions with rounded junctions. They share the cell's protein and membrane budgets. The model assumes well-mixed contents and omits diffusion delays along individual arms. |
| [Speculative cells](systems/cellular_biology.md#speculative-cells) | Cubes, tori and Möbius strips are speculative rigid forms with the same volume and expression rules as other cells. The Möbius mid-surface has a half twist inside a closed membrane of finite thickness. Ring closure, structural support and division are assumed possible without a separate machinery cost. |
| Cellular concentration | One amol per fL gives one mM. Apply this conversion to the dissolved pool only. ATP has a reference limit of 0.75 amol. |
| Stored carbon | Glucose equivalents represent several kinds of fixed or stored carbon. A polymer reserve contributes to capacity without all of it being freely dissolved. |
| Growth material | Ammonia and phosphates include assimilated nitrogen and phosphorus. Their compound definitions specify the elemental basis. |
| Surface processing | Iron and sulfide use effective substrate buffers. Their capacity models access and processing. It is unsafe to infer a cytosolic free-metal concentration from it. |
| Elemental sulfur | [Sulfide phototrophy](systems/metabolism.md#elemental-sulfur) retains all consumed sulfur in the cell as a first approximation. Secondary oxidation, export, crowding and mass feedback remain unmodelled. Granule size, placement and [shedding](systems/cellular_biology.md#mineral-shedding) are illustrative. |
| Ferric iron | [Bacterial iron oxidation](systems/metabolism.md#ferric-iron) keeps the full oxidised amount on the cell envelope for display. Visible flakes transfer no iron to the water. Mineral composition, actual iron loss, reduction back to Fe(II), surface obstruction and mass effects remain open. |
| Energy and light | ATP is a recycled energy carrier. A light pump can supply ATP without fixing carbon. Carbon-fixing light pathways, electron donors and their constraints must be accounted for independently. |
| Acetogenesis | [Energy efficiency](systems/metabolism.md#acetogenesis-slider-experiment) varies the recovered fraction of six fixed carbons from 95% to 100%. Remaining carbon represents untracked products. These bounds and MP prices are experimental. |
| Energy efficiency | Five optional steps each add 1% of baseline ATP output for ATP-producing systems or glucose output for thermosynthesis. These are experimental gameplay increments. They do not establish thermodynamic limits. |
| Time | The standard lab interval is 50 Myr. Gameplay seconds and a representative day of renewal are model clocks. Extrapolating a measured per-second reaction rate over a whole evolutionary interval would be invalid. |
| Origins of new systems | [Discovery rates](systems/cellular_biology.md#organelle-acquisition), one independent origin by default and the weighting of ecological advantage are gameplay assumptions. Eligible time measures opportunity at world scale. It gives no estimate of a per-cell mutation rate. |
| Horizontal gene transfer | A shared habitat is enough to transfer a whole system at its usual MP cost. The prototype abstracts away contact frequency, genetic compatibility and the number of genes involved. |
| Geography | A patch is a representative habitat. Global density uses equal samples. A finite concentration transfer can lose material from the receiving sample through dilution. |
| Starting conditions | A hydrogen-fed vent or a geologically active tide pool can sustain an early food web. The starting pathway, spring strength, loss and renewal rates are experimental. |

## What the sulfide audit found

For the Integration 1 coefficients, one standard µL-equivalent inventory containing **1 pmol** of dissolved
sulfide maps to about 1.778 million cloud units. In the idealised limit of complete withdrawal and ample
empty storage, these units yield about 22.22 bag units, or **49,155 amol of processed sulfur equivalents**.
That is about **4.92%** of the original million amol. This is an algebraic comparison of the conversion
constants. It is not a measured cellular capture efficiency. A real cell has limited storage and the grid
also has cutoffs, advection and diffusion.

The calculation uses `SulfideSources.UnitsPerPmol × Constants.ABSORPTION_RATIO ×
hydrogensulfide.Physical.AttomolesPerUnit`. The first factor preserves historical cloud encounter strength.
The last comes from the U-series substrate calibration. Neither the gross withdrawal nor the difference is
a second debit against the patch. Integration 1 keeps those scales to preserve the existing balance.
A future change should test whether the discrepancy should represent accessibility, explicit loss or a
different grid conversion. Equating the two scales by multiplying all uptake by about twenty would
substantially change gameplay and would require controlled tests.

## Where the evidence lives

Use the [cell chemistry reference](../evolution_lab.md#cell-chemistry-and-physical-units),
[organelles and modifier review](../organelle_review.md), [simulation description](../auto_evo.md)
and [experiment index](experiments/experiment_index.md). Record biological sources and uncertainty
when investigating a pathway. Simulation success by itself cannot establish scientific accuracy.
