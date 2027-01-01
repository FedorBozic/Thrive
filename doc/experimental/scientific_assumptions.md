# Scientific assumptions and calibration boundaries

These are implemented model choices and derived quantities. They are not measurements of Archean water.
The experimental branch aims to make hypotheses testable while preserving playable time and space scales.

| Assumption | Interpretation and limitation |
| --- | --- |
| [Chemoreception](systems/metabolism.md#compound-specific-chemoreception) | Sampling 16 directions out to 16 game units approximates a cell detecting a change as it moves. Range, the 5% local and 1% background thresholds and the minimum of one grid unit in the absence of background are gameplay choices. The coarse dissolved samples can produce sharp gradients at their edges. |
| Reference bacterium | The one-micrometre diameter sphere has a volume of π/6 fL. At 70% water this is about 0.367 fL. Shape, area and relative volume then vary by phenotype. |
| [Bacterial maintenance](systems/metabolism.md#cellular-maintenance) | CM2B.2 assigns one third of ancestral ion upkeep to constitutive regulation and two thirds to leakage proportional to relative permeability. Reinforcement costs extra envelope upkeep. The adapted founder retains 1.25 ATP/s. Expressed enzyme investment approximates protein turnover. |
| [External pH](systems/metabolism.md#cellular-maintenance) | A symmetric band of ±1 around inherited preferred pH represents adaptation. Leakage rises by 50% of its adapted value per further pH unit, capped at double. These are gameplay weights. Intracellular pH, ion concentrations, pump stoichiometry and turnover times remain unmodelled. |
| [Thermal permeability](systems/metabolism.md#cellular-maintenance) | CM2B.3 models loss of membrane integrity beyond the existing temperature range. Excess ion leakage rises by 2.5% per hot degree or 1.25% per cold degree for the first 20 °C outside the range. Both slopes and the stronger hot response are provisional gameplay choices. The model omits lipid transitions and acclimation over time. |
| [Peptidoglycan wall](systems/cellular_biology.md#peptidoglycan-wall) | Thickness levels represent relative investment. Ammonia tracks nitrogen cost per unit surface. Armor points (AP) measure reinforcement separately from health. The model omits polymer chemistry and explicit turgor pressure. At every thickness the wall prevents membrane wrapping for engulfment. The founder's thin wall is a starting design choice. |
| [Contractile Injector](systems/cellular_biology.md#contractile-injector) | Multiple sheaths extend the coverage of one contact weapon. Each site reserves membrane for its collar and protein for the loaded sheath and spike. Payload strength and penetration each add the same share of the layout's base protein demand. Only penetration increases construction materials. Faster reassembly increases the ATP spent per sheath in proportion to the rate. This trade-off, the per-site load, shared rebuild cycle, reach, damage, armor reduction and rejection of same-species targets are gameplay choices. |
| [Pilus encrustation](systems/cellular_biology.md#pilus-encrustation) | Setup time, strength levels, capacity costs, damage protection and crawl speed are gameplay choices. [Bed pulls](systems/play_area.md#pilus-ground-alignment) approximate retraction by shortening the projected span of one planted fibre. The stride limit and equal pull and recovery times are animation and gameplay choices. Osmoregulation savings proxy reduced effort to stay suspended. They make no claim about changes to osmotic gradients or ion transport. [Auto-Evo's](systems/auto_evo.md#pilus-use) attachment and crawling fractions come from [in-game measurements](experiments/pilus_activity.md) on founder variants before the change to short pulls. The conversion to a speed score remains provisional. |
| [Bacterial forms](systems/cellular_biology.md#bacterial-forms) | Pears and plates use convex outlines, ellipsoid-like sections and an approximate surface area at fixed volume. The family transitions, control ranges and MP prices are gameplay assumptions. |
| [Curved rods](systems/cellular_biology.md#curved-rods) | Horseshoes, waves and open spirals are rigid planar capsules with circular sections. Bending preserves volume. An equivalent straight capsule gives the membrane area. These forms omit active undulation and flow between turns. |
| [Flexible filaments and helices](systems/cellular_biology.md#flexible-filaments-and-helices) | Filament strokes consume ATP and require protein investment. A calibrated thrust bonus approximates propulsion. Helices have circular sections along a rigid 3D path. Overlapping capsules approximate the strand and preserve clade mass. Bodies still move in the stage plane. |
| [Branching cells](systems/cellular_biology.md#branching-cells) | Arms and stalks are rigid, cytoplasm-filled extensions with rounded junctions. They share the cell's protein and membrane budgets. The model assumes well-mixed contents and omits diffusion delays along individual arms. |
| [Speculative cells](systems/cellular_biology.md#speculative-cells) | Cubes, tori and Möbius strips are speculative rigid forms with the same volume and expression rules as other cells. The Möbius mid-surface has a half twist inside a closed membrane of finite thickness. Ring closure, structural support and division are assumed possible without a separate machinery cost. |
| Cellular concentration | One amol per fL gives one mM. Apply this conversion to the dissolved pool only. ATP has a reference limit of 0.75 amol. |
| Stored carbon | Glucose equivalents include dissolved and stored carbon. [Glycogen Granules](systems/cellular_biology.md#glycogen-granules) add reversible polymer storage. Their size, enzyme demand and material cost are balance assumptions. Mobilisation has no separate rate or energy charge. |
| [Particulate organics](systems/play_area.md#particulate-organic-matter-and-marine-snow) | Pooling 25 tiles, targeting 75% coarse material, one biomass unit per aggregate, 0.1 per loose group and a 50% chance of snow in eligible water are provisional gameplay choices. Snow uses the existing chunk recipe for nitrogen and phosphorus relative to calibrated carbon. The reservoir does not track the donor's actual elemental composition. |
| [Organic sources](systems/play_area.md#organic-background-and-cloud-sources) | Assume reference turnover for both organic supply per unit stock and loss in the plume split. A maximum local fraction of 90%, 1% sensitivity to mixing for particles, 0.05 biomass units per DOM site and the 60/20/20 release schedule are provisional gameplay choices. Background water is well mixed within each tile. |
| [Suspended POM](systems/play_area.md#suspended-pom-experiment) | Use the solute current and 1% of solute diffusion at the default two-unit resolution. This provisional display and encounter choice keeps clouds clumped. It omits settling and aggregation kinetics. |
| [Ghost membranes](systems/play_area.md#ghost-membranes) | Local cell abundance approximates the mix of empty shells. No individual death is inferred. The 50% retention chance per full aggregate and equal odds of rupture are visual choices. The resting outline still collides across a visible tear. Physics mass adds no organic carbon. |
| [Contact digestion](systems/play_area.md#contact-digestion) | Use projected area to apportion a floc among its lobes. The densest touching POM pixel or a snow contact replaces the statistical encounter factor in Auto-Evo. A cell can consume the whole contacted portion over time. The 40% patch access limit applies only to Auto-Evo. The 65% private and 35% shared product split is common to both. Organic nitrogen and phosphorus are unresolved. |
| [Dissolved organic uptake](systems/metabolism.md#dissolved-organic-carbon) | Treat the accessible fraction of mixed solutes as fully recoverable carbon at six C per glucose equivalent. This omits differences in oxidation state, substrate specificity, conversion costs and organic N or P. The half-saturation concentration and maximum flux are gameplay calibration choices. |
| Growth material | Ammonia and phosphates include assimilated nitrogen and phosphorus. Their compound definitions specify the elemental basis. |
| Surface processing | Iron and sulfide use effective substrate buffers. Their capacity models access and processing. It is unsafe to infer a cytosolic free-metal concentration from it. |
| Elemental sulfur | [Sulfide phototrophy](systems/metabolism.md#elemental-sulfur) retains all consumed sulfur in the cell as a first approximation. Secondary oxidation, export, crowding and mass feedback remain unmodelled. Granule size, placement and [shedding](systems/cellular_biology.md#mineral-shedding) are illustrative. |
| Ferric iron | [Bacterial iron oxidation](systems/metabolism.md#ferric-iron) keeps the full oxidised amount on the cell envelope for display. Visible flakes transfer no iron to the water. Mineral composition, actual iron loss, reduction back to Fe(II), surface obstruction and mass effects remain open. |
| Energy and light | ATP is a recycled energy carrier. A light pump can supply ATP without fixing carbon. Carbon-fixing light pathways, electron donors and their constraints must be accounted for independently. |
| Acetogenesis | [Energy efficiency](systems/metabolism.md#acetogenesis-slider-experiment) varies the recovered fraction of six fixed carbons from 95% to 100%. Remaining carbon represents untracked products. These bounds and MP prices are experimental. |
| Energy efficiency | Five optional steps each add 1% of baseline ATP output for ATP-producing systems or glucose output for thermosynthesis. These are experimental gameplay increments. They do not establish thermodynamic limits. |
| Time | The standard lab interval is 50 Myr. Gameplay seconds and a representative day of renewal are model clocks. Extrapolating a measured per-second reaction rate over a whole evolutionary interval would be invalid. |
| Origins of new systems | [Discovery rates](systems/cellular_biology.md#organelle-acquisition), one independent origin by default and the weighting of ecological advantage are gameplay assumptions. Eligible time measures opportunity at world scale. It gives no estimate of a per-cell mutation rate. |
| Horizontal gene transfer | A shared patch is enough to transfer a whole system at its usual MP cost, even across habitats within that patch. The prototype abstracts away contact frequency, genetic compatibility and the number of genes involved. |
| Geography | A patch is a representative habitat. Global density uses equal samples. A finite concentration transfer can lose material from the receiving sample through dilution. |
| Starting conditions | A hydrogen-fed vent or a geologically active tide pool can sustain an early food web. The starting pathway, spring strength, loss and renewal rates are experimental. |

## Vent water

**Microbiomes M1–M2.** The three [vent habitats](systems/population_and_ecology.md#microbiome-conditions)
represent inhabited mixing zones. The black smoker sample uses the old hot, acidic patch
conditions at the margin of a much hotter jet. [NOAA](https://pmel.noaa.gov/eoi/nemo/explorer/concepts/hydrothermal.html)
describes the cooler, mixed diffuse flow. The hydrogen-rich alkaline sample lies within
the range observed at [Lost City](https://doi.org/10.1126/science.1109849). Coexistence,
areas, the division of the previous total inputs, the seafloor background and exact
temperatures and pH values are scenario choices.

[Tsukamoto and Kakegawa (2025)](https://doi.org/10.1016/j.gca.2025.06.013) inferred phosphate
mobilisation during lower-temperature alteration of Archean basalt. Their solubility estimates
include 2.3 µM in circulating water. Use this low reference for the basalt-fed diffuse source.
Assume 10% reaches the sampled water as dissolved inorganic P after dilution and retention.
At 0.005 patch volumes/day, 2.3 × 0.10 × 0.005 gives **0.00115 µM/day** for the whole patch.
The delivered fraction is a calibration choice. It keeps the mean inflow near the previous
low-P vent stock when the combined 0.01/day throughflow removes displaced phosphate.

[Archean vent precipitates](https://pmc.ncbi.nlm.nih.gov/articles/PMC10816723/) indicate
apatite formation on mixing, and [Lost City](https://doi.org/10.1098/rsta.2018.0429)
has uncertain dissolved P supply and possible mineral retention. Assign no additional
dissolved P to smokers or alkaline outlets for this scenario. Both still receive background
phosphate. The model makes no conversion of mineral phosphate or phosphite into usable P.

## What the sulfide audit found

For the Integration 1 coefficients, one standard µL-equivalent inventory containing **1 pmol** of dissolved
sulfide maps to about 1.778 million cloud units. In the idealised limit of complete withdrawal and ample
empty storage, these units yield about 22.22 bag units, or **49,155 amol of processed sulfur equivalents**.
That is about **4.92%** of the original million amol. This is an algebraic comparison of the conversion
constants. It is not a measured cellular capture efficiency. A real cell has limited storage and the grid
also has cutoffs, advection and diffusion.

The historical calculation used `SulfideSources.UnitsPerPmol × Constants.ABSORPTION_RATIO ×
hydrogensulfide.Physical.AttomolesPerUnit`. The [dissolved source model](integration_contracts.md#a-reference-water-sample)
now converts the excess from pmol using the bag calibration and inverts the grid conversion.
The ideal conversion test measures recoverable inventory. [Membrane transport](systems/metabolism.md#nutrient-transport)
limits collection over time. Half-saturation concentrations and maximum rates are game
parameters. Growth machinery and basal solute uptake are intrinsic cell functions.
For ammonia and phosphate we use the [Berg–Purcell capture fraction](experiments/established_findings.md#diminishing-returns-on-nutrient-capture)
to model diminishing returns from additional binding sites. We assume half capture
at baseline and fixed downstream processing capacity for each nutrient. At most 1/15
of that capacity uses tenfold affinity. Extra sites occupy membrane and leave protein
shares unchanged. The scale and affinity are gameplay choices. A physical ceiling
would need a calibrated time conversion and a diffusion model for different cell shapes.
Glucose, iron and sulfide each have fixed kinetics per unit of accessible membrane. The
[live trials](systems/metabolism.md#independent-specialisation) measure the cost of reaching
fresh water in opening patches. [Auto-Evo](systems/auto_evo.md#bacterial-foraging) approximates
local encounters using the live water sample volume, receptor range and plume coverage.
It uses the spawner's population shares and nominal footprints to approximate which
residents share water. Arrivals follow a Poisson distribution with mean demand per group.
An independent previous visit uses half a representative day of net demand at the
mean density of occupied samples. This assumes one growth quota per day and mean light
for enzyme demand. It approximates recent use without simulating a generation of
prior cells. The duration and conditional demand are provisional.
It assumes a random residence time with an exponential tail and a mean of half a division
for nitrogen and phosphorus. A nearby sample boundary can offer fresh water. For carbon
and ATP production, the [reserve estimate](systems/auto_evo.md#local-metabolism-and-reserves)
follows three light cycles in one renewing sample. Competing reactions share available
substrate in proportion to demand. Neighbour competition uses the opening sample estimate
throughout the forecast. It assumes smooth exchange of water along the swimming path.
The horizon, sampling interval,
residence distribution and swimming and recovery coefficients are provisional. These
assumptions concern local exposures within a turn. They imply no loss of nutrients
between turns.

## Where the evidence lives

Use the [cell chemistry reference](../evolution_lab.md#cell-chemistry-and-physical-units),
[organelles and modifier review](../organelle_review.md), [simulation description](../auto_evo.md)
and [experiment index](experiments/experiment_index.md). Record biological sources and uncertainty
when investigating a pathway. Simulation success by itself cannot establish scientific accuracy.
