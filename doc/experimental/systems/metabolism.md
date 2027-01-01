# Cellular chemistry and metabolism

**Implemented.** [Compound definitions](../../../simulation_parameters/microbe_stage/compounds.json)
record physical meaning and storage. [Reaction definitions](../../../simulation_parameters/microbe_stage/bio_processes.json)
describe net molecular ratios and turnover where supported. [Organelles](../../../simulation_parameters/microbe_stage/organelles.json)
supply the relevant processes. Inspect [modifier definitions](../../../simulation_parameters/microbe_stage/process_modifiers.json)
and the [modifier guide](../../process_modifiers.md) for the factors applied to a reaction.

## Cellular maintenance

**CM2B.3.** [CellularMaintenance](../../../src/microbe_stage/CellularMaintenance.cs) reports
requested ATP per cell per gameplay second. [BacterialExpression](../../../src/microbe_stage/BacterialExpression.cs)
charges the first three costs once per bacterium through its single cytoplasm. A and V
are surface area and volume relative to the ancestral sphere. P is relative ion permeability
and E is the extra envelope upkeep per unit area.

| Base cost | Scales with | Founder ATP/s |
| --- | --- | ---: |
| Envelope upkeep | (0.30 + E) × A | 0.30 |
| Ion homeostasis | (0.15 + 0.30 × P) × A | 0.45 |
| Basal cytoplasm | 0.15 × V | 0.15 |
| Protein turnover | Sum of enzyme demand times expression, including cytoplasmic enzymes | 0.10 + 0.25 |
| **Total** | | **1.25** |

Only the leakage share of ion homeostasis responds to composition, pH and temperature. The
constitutive share stays at 0.15 per unit area. For the ancestral shape and enzymes,
in adapted water, the [three choices](../../../src/microbe_stage/MorphologySettings.cs) cost
the following amounts in ATP/s.

| Composition | P | E | Envelope | Ions | Total |
| --- | ---: | ---: | ---: | ---: | ---: |
| Standard | 100% | 0 | 0.300 | 0.450 | 1.250 |
| Reinforced | 85% | 0.050 | 0.350 | 0.405 | 1.255 |
| Highly reinforced | 70% | 0.105 | 0.405 | 0.360 | 1.265 |

Let d be the absolute difference between water pH and inherited preferred pH. Within one
pH unit and inside its temperature range, the founder spends 1.25 ATP/s. Outside the pH band,
add a separate **pH stress**
line of `0.30 × A × P × clamp((d − 1) / 2, 0, 1)` ATP/s before other modifiers. At d ≥ 3
the leak doubles. The response is symmetric and continuous at both boundaries.

| Difference in pH | Standard | Reinforced | Highly reinforced |
| ---: | ---: | ---: | ---: |
| 0–1 | 1.250 | 1.255 | 1.265 |
| 2 | 1.400 | 1.3825 | 1.370 |
| ≥ 3 | 1.550 | 1.510 | 1.475 |

**Temperature stress** multiplies the pH-adjusted leak. Use the inherited temperature
range including organelle contributions. Let H and C be degrees above its upper bound
and below its lower bound respectively, each clamped to 0–20 °C. The additional ATP/s is
`(0.30 × A × P + pH stress) × (0.025 × H + 0.0125 × C)`. This line includes the interaction
with pH. The constitutive pumps and other maintenance terms receive no temperature multiplier.

For a standard vent founder at pH 5.5 and 98 ± 10 °C, [Auto-Evo](auto_evo.md#patch-resources)
uses these samples. Values are ATP/s before membrane type, pressure, resistance and activity.

| Water | °C | pH | pH stress | Temperature stress | Total |
| --- | ---: | ---: | ---: | ---: | ---: |
| Black smoker | 98 | 5.5 | 0 | 0 | 1.25 |
| Alkaline vent | 65 | 9.5 | 0.30 | 0.15 | 1.70 |
| Diffuse vent | 30 | 7.0 | 0.075 | 0.09375 | 1.41875 |
| Surrounding water | 4 | 7.8 | 0.195 | 0.12375 | 1.56875 |

[Gameplay](play_area.md#spawning-from-a-local-census) samples pH and temperature together
at the cell centre before physics updates the position. Maintenance uses that pair for
the entire tick. Live temperature follows the heat field, so it can differ from a
habitat's representative temperature. The [editor](hud_and_editor.md) uses the destination
patch's pH and temperature for both the tolerance markers and the ATP estimate.

The 0.10 × V cytoplasmic enzyme demand enters turnover once. Changing expression
leaves basal upkeep unchanged. Passive pili and a loaded injector have no idle draw.
Physical organelle layouts retain the occupied hex count with a one-hex minimum.

Each adjustment shows the change in ATP/s from the preceding step. Add the displayed
amounts to recover the total before rounding.

1. Apply the membrane factor, the combined environmental multiplier and player
   difficulty in order. Environmental demand combines pressure with the oxygen and UV
   resistance investments. Only non-bacterial layouts retain the old whole-cell temperature
   factor. Health and process speed still use their own temperature responses.
2. For a bacterium with n other members in its colony multiply by
   `1 + 0.01n + 0.0025n²`. Other colonies use `20 / (20 + member count)`.
   Completed pilus attachment then saves 10% per adhesion level. The editor shows
   the free cell. Auto-Evo uses adult membership and weights the saving by attached time.
3. Organic transport costs another `0.01 × allocation × relative volume` ATP/s,
   even between plumes. It is independent of all the multipliers above. Live cells
   still pay this before catabolism and the rest during osmoregulation. The
   [population budget](../../auto_evo.md) prices transport by biomass after its floor.

Movement, reaction substrates, growth and repair remain separate. The live flow account
keeps requested maintenance alongside the actual ATP withdrawn over the same interval.
A starving cell can owe more than it pays. These coefficients are gameplay weights.
They do not estimate water flux, ion gradients or individual pump stoichiometry.

**CM2A checks against CM1.** The change in base demand for the same bacterium is
`0.15 × (V − A)` ATP/s for standard composition. The [vent and pond founders](../../../test/auto_evo.tests/HydrogenCycleTests.cs)
retain the four contributions above. A sphere with eight times the reference volume
has four times the surface area. With ancestral enzyme investment its cost rises from
4.65 to 5.25 ATP/s. The [shape comparison](../../../test/microbe_stage.tests/EnergyBalanceTests.cs)
checks that elongating it at fixed volume raises both area costs and leaves turnover
and basal cytoplasm unchanged. How often does the extra membrane capacity compensate
for the higher upkeep in nutrient-poor habitats?

**Live checks.** The [attachment test](../../../test/microbe_stage.tests/EncrustationTests.cs)
uses spheres with cytoplasm, pili and 10% organic uptake. At reference volume the editor
and the free cell both report 1.10 ATP/s. At adhesion level five the cell requires 0.50
for the body and 0.10 for transport. At eightfold volume CM2A gives 5.80 ATP/s free and
3.30 attached, including 0.80 for transport in both cases. High reinforcement raises
these totals to 5.86 and 3.33. The attached cell still pays 0.80 for transport.
[Energy balance tests](../../../test/microbe_stage.tests/EnergyBalanceTests.cs)
cover limited ATP, physical organelles and modifier order. [Clade tests](../../../test/auto_evo.tests/CladeFluxTests.cs)
check population pricing and patch forecasts. The two CM1 corrections to estimates can
affect selection. ATP balances now include transporter upkeep and repair candidates
pay for adult colony links. How often do these change which designs can divide in
organic-rich water or sustain long chains?

**CM2B.3 crossing check.** In the [seed 101 vent test](../../../test/microbe_stage.tests/SulfideSourceTests.cs),
physics moves the founder from background water (pH 7.8) to a black smoker (pH 5.5).
The ATP account originally combined 5.5 with the background temperature for one tick.
It now records both background readings on that tick and both vent readings on the next.

### Proposed maintenance work after CM2B.3

The current model prices ion leakage in ATP equivalents. It has no water
flux, salt balance or internal osmolyte pool. Start with bacteria and keep the shared
calculator, the adapted 1.25 ATP/s founder and the separate rules for placed organelles
as controls. Compare live demand, editor estimates and Auto-Evo for the same conditions.

| Phase | Question and first comparison |
| --- | --- |
| CM2C · Osmotic environment | Give patches and habitats an external osmolarity in mOsm/L, independent of resource cloud density and hydrostatic pressure. Compare inherited optima in dilute, marine and concentrated water. Price ongoing solute replacement separately from the cost of changing environments. |
| CM2D · Acclimation and shock | Track compatible solutes and dissolved particles per cell volume. Exclude glycogen and structural biomass. Compare gradual and abrupt transfers in both directions. Test the cost of accumulating solutes, losses through mechanosensitive channels and wall protection against excess turgor. |
| CM2E · Membrane and protein physiology | Ion permeability already evolves. Test water and solute permeability, thermal stability and specialised transport separately. Investigate protein turnover and repair under heat, pressure, oxygen and UV stress. Check existing speed, health and maintenance effects for overlapping penalties. |
| CM2F · Ecological integration | Compare the current attachment discount with measured savings on movement and holding position. Account for each colony member's membrane and enzymes separately from links and transport. Test migration and habitat specialisation under both stable and changing conditions. |

Before adding another stressor, compare matched vent and tide pool seeds with CM2A
where that baseline is available. Record early survival, time to first division, ATP
shortfalls, membrane investment by habitat, colony prevalence and population stability.
Repeat the [seed 101 armour comparison](auto_evo.md#contractile-injector) across densities and
origins to check whether local water changes which defences pay for themselves.

Longer term, investigate explicit proton and sodium gradients and their coupling to
transport and ATP production. Reconcile the existing light-driven proton pumps with
that model before crediting them for any reduction in leakage costs.

## Carbohydrate storage

The basal bacterial glucose pool retains its dissolved and polymer fractions.
[Glycogen Granules](cellular_biology.md#glycogen-granules) add only polymer
capacity. The [storage tooltip](../../../src/microbe_stage/OrganismStatisticsPanel.cs)
converts total glucose to attomoles and subtracts the dissolved limit to show
the enlarged reserve. Free glucose concentration and membrane transport limits
are unchanged. Storage and mobilisation are reversible within the existing
compound bag. There is no separate polymerisation reaction or ATP yield.
The [feeding forecast](auto_evo.md#feeding-at-a-corpse-cloud) values this
space when a hunter has time to consume stored food between kills.

### Dissolved organic carbon

Environmental glucose and dissolved organic matter (DOM) have separate sources, signals and
transporters. DOM represents mixed soluble carbon from the primordial supply, decay, leakage,
producer exudates and dispersed products of particle digestion. It carries no ATP or growth
nutrient award. Its physical unit is 12.4 fg C, about 1,033.33 amol C.

[Organic uptake](../../../src/microbe_stage/DissolvedOrganics.cs) deposits one glucose equivalent
per six carbon atoms. At the current compound scales one DOM unit fills about 1.00463 glucose
units. Use the registry conversion for both simulations. The ordinary compound bag, including
glycogen space, limits uptake. A well-powered cell can stockpile carbon with glycolysis idle.
Later ATP production depends on its actual pathways, expression, process controls and environment.
The transporter costs ATP even between plumes and while the store is full.

The [water sample](../integration_contracts.md#a-reference-water-sample) sets local inventory.
DOM transport responds to the combined concentration of the background and cloud.
Neighbours share both pools, so feeding can deplete the water between visible plumes.
With five protein points, ancestral exposed area and 60 accessible units/µL, transport supplies
1.2 amol glucose equivalents/s before local depletion. Exposure includes membrane crowding,
permeability and colony contact. Light-driven pumps improve affinity.

The optional [Exoenzymes system](hud_and_editor.md#system-cards) uses the inherited
`OrganicShare` and `HydrolaseShare` values. The DOM dial sets uptake speed for
soluble products. The POM dial sets the speed of extracellular digestion of larger
organic molecules, including high-molecular-weight DOM. Both use the response
`share / (share + 5)` with shares in protein percentage points. At 5%, 10% and 15%
the respective factors relative to the first step are 1, 1.33 and 1.5.

Digestion starts at zero. With both dials above zero, contact with a
[particle](play_area.md#particulate-organic-matter-and-marine-snow) automatically feeds
the cell. Diffuse POM in the surrounding water also needs both dials and uses spare
capacity after feeding from a cloud pixel. Its half-saturation is 60 biomass units/µL.
DOM transporters capture 65% as glucose equivalents. The other 35% enters
the local DOM cloud after uptake for this tick. The two sources share one transport
limit and a full reserve stops digestion. Raising digestion alone does not increase
uptake of ordinary dissolved material. The same enzymes also improve access to food
at an [injector wound](../../../src/microbe_stage/InjectorWound.cs) and use
[existing particle stocks](auto_evo.md#organic-import) between editor visits.

## Follow a reaction

1. Resolve the recipe once. A concentration used in an environmental response can differ from
   the molecules consumed. For example, the hydrogen response of acetogenesis depends on local H₂.
2. Apply the phenotype's expression, reaction yield, cell specialisation, crowding and environmental
   factors. The same pathway can have multiple contributing systems. Keep their rates distinct from
   repeated explanatory rows.
3. Check [storage](../../../src/microbe_stage/BacterialStorageProfile.cs) and the live
   [bag](../../../src/microbe_stage/CompoundBag.cs). A full output pool can throttle the process.
   A reference maximum, an unused opportunity and a successful transfer have different meanings.
4. Compare the [inspection](../../../src/microbe_stage/ProcessInspection.cs) with the
   [measured account](../../../src/microbe_stage/CompoundFlowAccount.cs). A theoretical gas exchange
   does not prove an atmospheric flux. See the [lab reference](../../evolution_lab.md#cell-chemistry-and-physical-units).

## Bacterial occupancy

Each system's `Occupancy` in [organelles.json](../../../simulation_parameters/microbe_stage/organelles.json)
gives its demand at default expression, in fractions of the ancestral sphere's capacity.
The three budgets are independent gameplay weights. The percentages in a row need not add
up to 100%. A protein cost can also affect [maintenance](#cellular-maintenance).

These are the 19 bacterial systems at reference size, before dial changes. The other
19 definitions retain their previous weights for use in bacterial test layouts.
Nucleated layouts bypass the bacterial limits.

| System | Cytoplasm | Membrane | Protein |
| --- | ---: | ---: | ---: |
| Cytoplasm | 20% | 4% | 10% |
| Glycogen Granules | 12% | 0% | 4% |
| Peptidoglycan wall | 0% | 0% | 0% |
| Acetogenesis, hydrogenase, nitrogenase, metabolosomes, toxisome | 30% | 6% | 25% |
| Thylakoids, rusticyanin, chemosynthesizing proteins, thermosynthase | 16% | 35% | 25% |
| Rhodopsin, sulfur phototrophy, photoferrotrophy | 12% | 28% | 20% |
| Chemoreceptor | 2% | 8% | 4% |
| Flagellum, one motor at standard length | 8% | 8% | 5% |
| Pilus, one fibre at zero strength | 8% | 2.5% | 2.5% |
| Single-site contractile injector | 8% | 5% | 5% |

[BacterialPhysiology](../../../src/microbe_stage/BacterialPhysiology.cs) sums the expressed
demands of each copy. Divide cytoplasm and protein by relative volume and membrane by
relative surface area. For cytoplasm and granules, `ScaleCytoplasmAndProteinWithVolume`
multiplies those two demands by volume first, keeping their shares constant. At eight times
the volume a sphere has four times the surface. The cytoplasm anchor then uses 20%, 1%
and 10%. The [wall](cellular_biology.md#peptidoglycan-wall) costs construction material only.

Expression scales all three costs. A yield change leaves them alone. The strength
dials on [pili](#pilus-occupancy) affect the whole system.
For [injectors](#injector-occupancy), count each collar and loaded sheath before
applying the penetration and payload upgrades to protein.

[bacterial_occupancy.json](../../../simulation_parameters/microbe_stage/bacterial_occupancy.json)
sets the surface fractions for [nutrient capture and DOM transport](#nutrient-transport)
and the protein fraction for [filament motion](cellular_biology.md#flexible-filaments-and-helices)
at full undulation (20%). The DOM and POM dials directly set their protein shares.
Above 100%, cytoplasm limits internal storage, membrane limits uptake and the largest
of the three loads limits metabolism. A 125% load gives a factor of 0.8.

At reference size the [founder](hud_and_editor.md#system-cards) can add any one other
bacterial system at its defaults without crowding. The highest resulting loads across
these additions are 88% cytoplasm, 59.2% membrane and 71.4% protein. For example,
adding a metabolosome brings cytoplasm to 88%. Adding thylakoids instead brings
membrane to 59.2%. Both bring protein to 71.4%.

**Before flagellar tuning.** The JSON migration preserved all 38 base triples from
`48d44ead83`. Paired `Default` and `SunlitRedox` worlds
on seed 101 matched in all 14 biological snapshots from generations 0–6, excluding
timing, heap use and accounting row order. Of 91 species observations, 15 exceeded
capacity, all in `SunlitRedox`. The largest protein load was 146.4%.

### Flagellar occupancy

The [flagellum](cellular_biology.md#inherited-bacterial-flagella) shares 8% cytoplasm,
6% membrane and 2% protein across the system. Each motor adds 2% membrane and 1% protein.
Each filament adds 2% protein times the length shown in the editor (0.5× to 2.5×).
Count every motor on both poles or flanks. Arrangement, spread, inclination and coil
appearance have no separate occupancy cost.

| Motors | Membrane | Protein at 0.5× | Protein at 1× | Protein at 2.5× |
| ---: | ---: | ---: | ---: | ---: |
| 1 | 8% | 4% | 5% | 8% |
| 3 | 12% | 8% | 11% | 20% |
| 6 | 18% | 14% | 20% | 38% |
| 12 | 30% | 26% | 38% | 74% |

The old flat 30% membrane reservation now applies at twelve motors. With the longest
filaments, adding those motors to the founder brings protein to 120.4% and metabolic
speed to 83.1%. Protein turnover uses the absolute protein demand once. Construction
costs and the ATP rates for running and turning retain their existing rules.

**Verification.** The Godot tests cover all seven arrangements at 0.35×, 1× and 8×
volume. Repeating the two seed 101 runs above with flagellar tuning found six matching
flagellated species observations. All six used 22 percentage points less membrane
and the same protein. Flagellated observations rose from four to seven in `Default`
and stayed at two in `SunlitRedox`. These counts include repeat observations of the same
lineage. Compare swimming and crawling at equal cell size across more seeds before
drawing conclusions about balance.

### Pilus occupancy

The shared system uses 8% cytoplasm, 2% membrane and 2% protein. Each pilus adds
0.5 percentage points to both membrane and protein. Count the total across both sides
of a paired layout. Adhesion adds 1.2 points of membrane and 4 of protein per level.
Locomotion adds 4 points of membrane and 1.2 of protein. Charge these levels once.
Spread, inclination and the inherited fibre profile leave the costs unchanged.

| Fibres | Membrane at adhesion 1, locomotion 2 | Protein at adhesion 1, locomotion 2 |
| ---: | ---: | ---: |
| 1 | 11.7% | 8.9% |
| 6 | 14.2% | 11.4% |
| 12 | 17.2% | 14.4% |

Six fibres preserve the original founder's total loads. At twelve fibres with both
strengths at level 5, the system uses 34% of each budget. [Attachment benefits](cellular_biology.md#pilus-encrustation),
crawl speed and construction costs still depend on the strength dials alone.
The [upgrade preview](hud_and_editor.md#system-cards)
divides both demands by the respective capacities of the current design.

**Verification.** The Godot tests cover every allowed fibre count in all six
arrangements at 0.35×, 1× and 8× volume. They check the two strength previews
with the installed count and confirm that adding fibres leaves construction
and idle maintenance unchanged.

Repeating the six-generation seed 101 runs preserved the founder's 58% cytoplasm,
24.2% membrane and 46.4% protein in both worlds. Of 43 matched observations of
species with pili, only species 21 in generation 6 of `SunlitRedox` changed at
two decimal places. This rod had 0.874× surface area and 0.75× volume. It saved
2.86 points of membrane and 3.33 points of protein, consistent with the 2.5-point
saving in both reference budgets for a new single pilus.

### Injector occupancy

The [contractile injector](cellular_biology.md#contractile-injector) uses 8% cytoplasm,
4% membrane and 3% protein for shared machinery at reference size. Every site adds
one percentage point of membrane and two of protein, including the first. Each level
of penetration or payload strength adds 40% of the whole layout's base protein.
Reassembly speed only affects the time and ATP needed to rebuild.

| Total sites | Membrane | Base protein | Protein at penetration 2 and payload 3 | Protein at both maxima |
| ---: | ---: | ---: | ---: | ---: |
| 1 | 5% | 5% | 15% | 17% |
| 4 | 8% | 11% | 33% | 37.4% |
| 6 | 10% | 15% | 45% | 51% |
| 10 | 14% | 23% | 69% | 78.2% |

The [upgrade preview](hud_and_editor.md#system-cards) divides membrane by relative
surface area and protein by relative volume. Adding six sites at both maxima to the
founder brings total protein to 97.4%. The seventh raises it to 104.2%, reducing
metabolic speed to 96.0% before other modifiers.

**Verification.** Godot tests cover every allowed count in the six arrangements
at 0.35×, 1× and 8× volume. They compare both protein dial previews with applied
edits and check that reassembly speed leaves both loads unchanged.

## Nutrient transport

All bacterial systems share one protein capacity equal to relative volume. Exoenzymes
use 5–15% of that capacity for [organic uptake](#dissolved-organic-carbon) and 0–10%
for digestion. Each dial moves in five-point steps. Activating each function costs 20 MP
plus one MP per protein point changed from the inherited share. Organic transporters
also use 22% of the ancestral surface per unit of relative volume at 10% expression.

Add both protein demands to those of the installed systems and undulation. Divide the
sum by relative volume for the **Proteins** ring. A cell at 46% protein load reaches
61% with 10% uptake and 5% digestion. The process speed multiplier from crowding is
`1 / max(1, cytoplasm load, membrane load, protein load)`, with loads as fractions.
The editor, live cells and Auto-Evo all use this calculation. As long as every ring
stays within capacity, adding Exoenzymes leaves metabolic speed unchanged.
See the [54 paired lab runs](../experiments/established_findings.md#shared-protein-capacity)
for the effect on density and digestion.

Basal solute uptake uses the accessible membrane without a separate reservation.
Crowding limits both solute and organic uptake. In live play, cells
use their stored compounds to grow. The growth rate limit, when enabled, depends on
body size. The protein budget adds no multiplier to that limit.

On the [Transport Systems card](hud_and_editor.md#system-cards) in Systems, ammonia
and phosphate each have four capture levels.
Level zero retains basal uptake. Each step from the inherited level costs 5 MP before
modifiers. Each level above zero occupies 1/30 of the cell's own membrane, up to 10%
for each nutrient. Both together at maximum cost 30 MP from zero and occupy 20%.
Extra capture sites leave protein demand unchanged. A crowded membrane
can still slow metabolism. Glucose, iron and hydrogen sulfide retain their
[individual neutral curves](../experiments/established_findings.md#removing-the-shared-transporter-setting).

The [fresh area trials](../experiments/established_findings.md#fresh-areas-and-prior-nutrient-use)
introduce prior use of local background water. Earlier live experiments on this page
started each generation with full background and could retain AI cells in the same patch.

[NutrientUptake](../../../src/microbe_stage/NutrientUptake.cs) uses the
[local concentration](../integration_contracts.md#a-reference-water-sample) C in µM.
Each solute has a basal rate in bag units per gameplay second,
`area × efficiency × V × C / (C + K)`. Area is relative
to the ancestral sphere. Efficiency includes membrane absorption and surface crowding.
The `Uptake` entries in
[compounds.json](../../../simulation_parameters/microbe_stage/compounds.json) supply
`MaximumRate` and `HalfSaturation` for both live and Auto-Evo transport.
The provisional reference values are shown below.

| Solute | V (units/s) | K (µM) |
| --- | ---: | ---: |
| Ammonia | 0.55 | 8 |
| Phosphate | 0.55 | 0.08 |
| Iron | 0.10 | 4 |
| Hydrogen sulfide | 0.125 | 1 |
| Glucose | 0.25 | 2 |

For ammonia and phosphate independently, multiply the basal rate by
`1 + (n / (n + 2)) / (1 + 10C/K)` at capture level n. The dilute limits are
1×, 1.33×, 1.50× and 1.60× before crowding. The editor displays this limit and
the membrane fraction. At level three, uptake increases by 30% at 0.1K, 5.45% at K
and 0.59% at 10K. The saturated rate stays fixed before crowding. This keeps
direct injector collection independent of the capture bonus. A cell can still
use extra sites to collect the diffuse remains of a cloud.

Storage and local supply can further
limit collection. Uptake preserves dilute remainders. Advection skips grid squares below
a combined density of 0.001. Unused sulfide still enters from clouds only. Hydrogen and
the organic matter pools retain their separate models.

The [capture model comparison](../experiments/established_findings.md#diminishing-returns-on-nutrient-capture)
motivated the narrow high-affinity pool. See the
[implementation trials](../experiments/established_findings.md#nutrient-capture-in-dilute-worlds)
for sustained scarcity of one or both nutrients.

### Collection and growth trials

The [Godot tests](../../../test/microbe_stage.tests/SulfideSourceTests.cs) run absorption
and reproduction on the seed 101 vent founder with empty stores and
0.05 s steps. The dilute case uses 3.2 µM ammonia and 0.07 µM phosphate. For the routes,
place paired deposits every 16 world units in otherwise empty water at grid resolution 2.
Traverse the line at 8 units/s and turn back at the ends. Each deposit contains the listed
dose of each nutrient. The current test compares basal uptake with maximum capture.
The following historical times in seconds used the former signed sliders.

| Water | Traces (−3) | Middle | Peak (+3) |
| --- | ---: | ---: | ---: |
| Stationary in dilute water | **81.45** | 121.00 | 381.45 |
| 31 rich deposits of 6 units | 157.20 | 85.45 | **79.05** |
| 11 deposits of 2 units, repeatedly revisited | 173.10 | **146.65** | 307.35 |

In separate stationary controls with the same seed, the middle setting took 70.70 s at both
the starting vent and the pond. The current vent test checks that a 0.05 s sulfide
sample at the central outlet exceeds one at (−20, 0, 0). Changing either nutrient
setting leaves sulfide collection unchanged at both positions. The origin already
overlaps the plume edge at sampling radius 3.

These comparisons isolate collection and growth. They omit steering, ATP expenditure,
competition and advection. The following trials put those effects back in.

### Live foraging trials

These archived trials predate removal of the Other setting for glucose, iron and
hydrogen sulfide. The first experiment used one shared slider. The
[independent specialisation](#independent-specialisation) trials used three. In the current
[foraging fixtures](../../../test/experimental_scenes/ForagingTrial.cs), `trace` invests fully
in both nutrients. The mixed, swimming and equipment controls invest fully in phosphate
alone. All use neutral kinetics for glucose, iron and hydrogen sulfide.

**Diagnostic on `codex/granular-uptake` from `8dc0f1321`.** The headless Godot 4.8 Microbe Stage
initialised the seed 101–103 vent and pond founders on normal difficulty with their starting
stores. Step the actual world simulation, Jolt and cloud solver at 20 Hz to the first division
callback or 160 s. The driver replaces player input. The day/night clock stays at its opening
phase. The founders use acetogenesis. Compare one run per condition and seed. The 46 runs,
driver and per-second recordings are under `reports/lab/granular-uptake/live/`.

Start with four neutral founder AI cells about 6–12 units away, leaving them free to move,
consume the shared supplies and divide. Disable additional spawns for these comparisons.
The Traces founder issues no thrust and drifts with the current. The Peak seeker adds one
standard flagellum. Every half second it steers towards the strongest nearby ammonia plus
phosphate grid signal within 40 units, discounting distance. It coasts within two units.
Target selection has direct access to the grid and checks destination clearance only.

| Normal opening with four neighbours | Traces drifting (s) | Peak seeking (s) | Peak movement ATP |
| --- | ---: | ---: | ---: |
| Vent 101 | 70.80 | 119.35 | 79.0 |
| Vent 102 | 70.80 | 91.5% ready at 160 | 89.4 |
| Vent 103 | 70.80 | 61.1% ready at 160 | 84.4 |
| Tide pool 101 | 70.80 | 74.80 | 77.8 |
| Tide pool 102 | 70.75 | 74.85 | 82.3 |
| Tide pool 103 | 70.80 | 77.40 | 75.8 |

The drifting founder spent zero movement ATP. On seed 101, middle transport without a motor
also took 70.80 s at each start. With the same Peak cell and the motor idle, times were
114.60 s at the vent and 74.95 s in the pond. Directing that cell into clouds saved only
0.15 s in the pond and cost 4.75 s at the vent. On vent 101, the opening ammonia plume
had a target of 90.50 µM against 45.26 µM outside. Phosphate was 0.115 µM in both.
At 60 s the Peak seeker had filled 73% of its ammonia quota and 56% of its phosphate quota.
Leaving the vent plume can also give access to a fresh background sample.

Two further seed 101 controls retained the same ordering. With normal spawning, Traces and
Peak took 70.80 and 136.95 s at the vent and 70.80 and 74.70 s in the pond. With no neighbours,
times were 70.80 and 115.35 s at the vent and 70.80 and 74.70 s in the pond. These controls
sample different encounters. They do not establish an average competition penalty.

**When swimming paid.** Lower only background ammonia to 0.5 µM, keeping the generated excess,
discharge and phosphate. Test a second controller with half thrust when ATP exceeds 0.3.
It seeks ammonia unless phosphate progress trails by over four percentage points, then seeks
phosphate. It coasts within three units or below a discounted cloud score of 120. Hold this
controller constant between the middle and Peak transport settings.

| Depleted vent | Traces drifting (s) | Middle swimming (s) | Middle movement ATP | Lowest sampled HP out of 50 | Peak swimming at 160 s |
| --- | ---: | ---: | ---: | ---: | ---: |
| 101 | 151.15 | 80.50 | 70.1 | 6.0 | 95.0% |
| 102 | 144.95 | 88.40 | 75.9 | 12.1 | 81.1% |
| 103 | 146.00 | 81.30 | 73.3 | 20.6 | 94.4% |

The same middle cells with idle motors reached only 77.6%, 81.8% and 84.9% by 160 s.
On the unmodified vent and pond 101, the middle swimmer took 74.30 s in each. In depleted
pond 101, Traces led at 160 s with 69.2%, followed by the middle swimmer at 54.4% and
Peak at 44.4%. No cell in that comparison finished. Report HP minima from one-second samples,
including the last step. Movement ATP sums the actual movement account through the endpoint.

The normal starts favoured coasting. In depleted vents, directed swimming saved time and
exposed cells to substantial damage. The fastest swimmer retained enough affinity for scarce
phosphate. How often do natural patch histories produce this combination, and how does the
health cost affect survival across multiple divisions?

### Independent specialisation

**Follow-up on `codex/granular-uptake` from `8dc0f1321`.** Repeat the normal openings above
with independent sliders. Leave water chemistry, regeneration, growth limits and swimming
costs unchanged. The split cell keeps Peak for ammonia and Other, and switches just phosphate
to Traces. Both seekers use one flagellum and the same steering policy. Run the split cell
again with no thrust to isolate what swimming buys. The drifting Traces founder has its
original equipment. The clock measures time until the player can enter the editor.

| Four neighbours | Traces drifting (s) | All Peak seeking (s) | Split seeking (s) | Split coasting (s) | Split movement ATP, seek / coast |
| --- | ---: | ---: | ---: | ---: | ---: |
| Vent 101 | 70.80 | 119.35 | 74.30 | 74.30 | 57.3 / 1.1 |
| Vent 102 | 70.80 | 91.5% at 160 | 74.30 | 74.30 | 48.0 / 1.4 |
| Vent 103 | 70.80 | 61.1% at 160 | 74.30 | 74.30 | 48.4 / 1.1 |
| Tide pool 101 | 70.80 | 74.80 | 74.80 | 74.95 | 77.8 / 0.7 |
| Tide pool 102 | 70.75 | 74.85 | 74.45 | 74.60 | 81.9 / 0.5 |
| Tide pool 103 | 70.80 | 77.40 | 74.75 | 74.85 | 72.9 / 0.7 |

At 60 s the vent seekers had incorporated 44–56% of their phosphate quota on all Peak
and 83% with the split. The latter matched the coasting split cell even though the swimmers
reached much richer ammonia clouds. The lowest sampled health across those three swimmers was
8.5, 19.5 and 26.2 out of 50, against 48, 46 and 48 while coasting. A flagellum can still
spend ATP on turns while coasting. The cost of swimming includes the actual debits for thrust
and turning. The extra construction demand of a flagellum applies even while coasting.

**Normal spawning.** Let the game place the competitors on the same maps. Include unedited
founders and another split with the original equipment and Other at the middle position.
Each entry is the median time in seconds for seeds 101–103. The two ATP columns show the
range of measured movement costs for seekers.

| Design | Vent coast | Vent seek | Vent ATP | Tide pool coast | Tide pool seek | Tide pool ATP |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Traces, original equipment | 70.80 | — | — | 70.80 | — | — |
| Unedited founder | 70.80 | 70.80 | 53.7–62.3 | 70.80 | 70.80 | 70.0–70.8 |
| Split, original equipment | 70.80 | 70.80 | 53.7–62.3 | 71.50 | 71.45 | 70.8–71.4 |
| Split, added flagellum | 74.30 | 74.30 | 41.6–57.9 | 74.80 | 74.30 | 74.2–81.7 |

In vents the flagellated seekers encountered about seven times the mean ammonia grid
density of their coasting controls. This measures excess at the cell centre, excluding the
background. At 60 s the two groups had identical ammonia and phosphate progress on each map.
[Normal growth](../../../src/microbe_stage/systems/MicrobeReproductionSystem.cs) caps the
amount cells can incorporate in a step. The unedited founder reached the same time on
all six maps with or without thrust. Drifting can still carry it through a cloud.
In the tide pools the flagellated seeker saved 0.00–0.80 s
over the same cell coasting and took 3.50–3.95 s longer than Traces.

The split removed the vent phosphate bottleneck. Seeking still spent ATP for little or
no gain in the first division. The tests cover one run per condition and map. Natural
encounters can differ across runs. The 66 trajectories, driver, settings and verification
are in `reports/lab/granular-uptake/split/`. Would competition after multiple divisions
deplete local supplies enough to reward leaving the starting area?

### Opportunistic foraging over six generations

**Live diagnostic on `codex/granular-uptake` from `8dc0f1321`.** Run the same six normal
starts with the day/night clock advancing, currents, Jolt, normal competitor spawning and
real movement costs. The archived runs applied the [former population bonus](../experiments/established_findings.md#live-census-checks)
at reproduction, ran seeded Auto-Evo and returned from the editor without changing the design.
Stop at death, 240 s in one
generation, or the sixth readiness callback. Local background samples start full each
generation. Uptake and renewal within a shared 95 × 95 area can leave a cell short of
phosphate during play. These trials added no depletion between turns.

The lab supplies player input. Traces drifts on the original equipment. The other cells use
the split sliders and one flagellum. The aggressive seeker retains the 40-unit search above.
The opportunist checks for a nearby cloud twice a second. It uses half thrust above 0.30 ATP
and coasts within three units of the target or when there is no target. Within 12 units, require
an excess of at least 1% of patch background and a signal over 25% stronger than here. Ignore
a nutrient more than four percentage points ahead in reproduction progress. A stricter
variant estimating gains over six seconds after travel costs never requested thrust.

| Strategy | Median first readiness (s) | Median first movement ATP | Runs ready at generations 1 / 2 / 3 / 4 / 5 / 6 |
| --- | ---: | ---: | --- |
| Traces drifting | 70.80 | 0 | 6 / 6 / 6 / 6 / 4 / 1 |
| Aggressive seeking | 74.30 | 71.2 | 6 / 5 / 1 / 0 / 0 / 0 |
| Opportunistic seeking | 74.30 | 63.9 | 6 / 5 / 5 / 3 / 2 / 1 |
| Split drifting | 74.30 | 0.9 | 6 / 6 / 5 / 2 / 1 / 1 |
| Stricter variant | 74.55 | 0.9 | 6 / 6 / 6 / 6 / 5 / 3 |

In the first generation the opportunists requested thrust for 9.4% of pooled play time
and aggressive seekers for 59.8%. Short bursts still cost substantial ATP. All aggressive
seekers died by generation four. Three opportunists died, two timed out and one reached
six. Two Traces cells died, three timed out and one reached six.

The first cumulative lead over Traces appeared in vent 101 at generation two. By generation
six the opportunist led by 91.75 s. Its only faster individual generations across 21
comparisons where both finished were generations two to four on that map. The Traces cell
spent 31.5, 34.9 and 67 s below 10% local phosphate in those generations, then returned to
70.75 s per division. Even a split cell drifting led there in generation two. Different
encounters across runs prevent attributing this lead to swimming alone.

**Replaying the same shortage.** In six more runs with normal spawn rules and a seeded
placement stream, save the first one-second sample with under 10% of local phosphate
remaining and less than 96% of the cell's phosphate quota incorporated. Restore the same
cell, competitors and stocks for each controller. Compare the flagellated split cell
coasting and seeking nearby clouds with three paired AI seeds per checkpoint. Times are
medians from the checkpoint to readiness. Report the median additional movement ATP.

| Start | Generation | Local phosphate left | AI sharing water | Coast (s) | Opportunist (s) | Extra ATP |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Vent 102 | 2 | 9.314% | 3 | 70.35 | 70.50 | 15.5 |
| Vent 101 | 3 | 9.460% | 2 | 16.45 | 27.80 | 10.5 |
| Vent 103 | 3 | 0.054% | 4 | 94.50 | 46.90 | 7.6 |
| Tide pool 102 | 3 | 0.028% | 6 | >120 | 25.55 | 22.7 |
| Tide pool 101 | 4 | 0.134% | 3 | 32.00 | 30.55 | 25.5 |
| Tide pool 103 | 4 | 9.781% | 3 | 52.60 | 50.70 | 42.0 |

The ordering held for all three AI seeds at each checkpoint. They repeat six situations.
In vent 103 the opportunist swam toward ammonia for 1.7 s. The cell recorded no phosphate
cloud at its centre, but reached water with over 30% of background phosphate left at 43 s
versus 91 s coasting. In tide pool 102 the swimmer reached such water at 20 s while no
drifter did by 120 s. In vent 101 coasting got there first, at 8 s versus 21 s.
As a separate diagnostic, letting the cell inspect nearby background stocks directly
cut the wait in vent 103 to 7.45 s on the original AI seed.

Motility paid most when it carried a phosphate-limited cell into better supplied water
well before the current would. The two large time savings occurred in generation three.
Neither a particular generation nor a fixed concentration predicts the payoff from these
samples. A faster last stretch can still cost enough ATP to hurt survival later.
The driver, settings, trajectories, checkpoint comparisons and verification scripts are in
`reports/lab/granular-uptake/generations/`. Four full runs and one replay logged a caught
collision reference to a dead entity. All reached a recorded endpoint.

### Leaving depleted water

**Live follow-up on `codex/granular-uptake` from `8dc0f1321`.** Repeat the six-generation
experiment at vents and tide pools 101–103. This time seed competitor placement from the
world seed for every strategy. Keep normal spawning, competition, currents, ATP costs and
editor returns. As before, the live samples start full each generation. Nothing carries
local consumption into the next turn.

The fourth strategy uses the same split transporters and flagellum as the cloud seekers.
Every half second it checks ammonia and phosphate at the cell centre. For each nutrient,
add cloud excess to local dissolved concentration and compare the sum with the patch's
normal background. Skip a nutrient if stores cover the remaining reproduction cost.
Leave when either needed nutrient falls below 10%. Coast again when all needed nutrients
reach 30% or the cell has enough in store. These are controller settings for this trial.

The cell keeps its direction of drift, starting along its facing when nearly stationary.
If forward progress falls below one unit in two seconds, turn 90 degrees. Swim at half
throttle above 0.30 ATP and keep the bearing during energy recovery. The cell can only
discover richer water by entering it. The earlier diagnostic could inspect nearby stocks.

**Observed reproduction.** Run each strategy and the idle motor control once per map.
Count readiness callbacks across the six maps. The first 300 s compares equal observation
windows, with no more callbacks after death. Full runs have different durations and a
maximum of 36 callbacks per strategy. Pool movement debits and recorded seconds across
all generations, including unsuccessful attempts.

| Strategy | Median first readiness (s) | Ready by 300 s | Total ready | Reached G6 readiness | Died | Timed out | Movement ATP/s |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Traces drifting | 70.80 | 17 | 20 | 0 | 3 | 3 | 0 |
| Aggressive seeking | 74.30 | 12 | 12 | 0 | 6 | 0 | 0.805 |
| Opportunistic seeking | 74.45 | 18 | 25 | 3 | 2 | 1 | 0.415 |
| Leave depleted water | 74.45 | 18 | 27 | 2 | 3 | 1 | 0.221 |
| Split coasting control | 74.45 | 15 | 28 | 2 | 2 | 2 | 0.010 |

Leaving depleted water used 47% less movement ATP per second than opportunistic seeking.
It reached readiness more often across the full runs, though one fewer cell finished all
six generations. The idle motor control had the highest total count. Carrying a flagellum
and changing transporters both distinguish the swimmers from Traces.

**When the first swim mattered.** Check the last whole-second sample before the cell first
left depleted water against the split coasting control. Recorded position, time, stores,
growth, water and AI counts matched at all three vents and at tide pool 102. Tide pools 101
and 103 had already diverged. Even with seeded placement a whole run can differ in encounters.

The new strategy first beat coasting by a large margin in generation three. At vent 103
it took 89.60 s against 162.85 s and at tide pool 102 it took 102.35 s against a 240 s
timeout. By the last division both cells reached on each vent map, it led coasting by
43.65 s over six generations on 101, 73.45 s over five on 102 and 177.20 s over six on
103. At vent 102 it then died during generation six while the coasting cell timed out.

**Local searches.** All 19 departures followed a phosphate shortage. The first occurred
in generation two at vent 102, in generation three at vents 101 and 103 and tide pool 102,
and in generation four at the other two tide pools. Sixteen searches reached the 30%
threshold in a median of 16 s including energy recovery. One ended when the cell had enough
in store. The other two were still going at death or timeout.

Those two searches lasted 141.8 s at vent 102 and 152.95 s at tide pool 102. They consumed
at least 262.8 movement ATP together, over 43% of all movement ATP spent by this strategy.
This lower bound sums debits between the first and last whole-second readings inside each
search. The controller paused for ATP but had no limit on how long it would keep looking.

**Same starting water and competitors.** Replay the six archived shortages above with the
new controller and compare against the recorded split drifter and opportunist. Check the
restored position, stores, progress, local stock, clouds and competitor counts before
continuing. The table gives median seconds from the checkpoint to readiness under the same
three AI seeds, plus median movement cost for the new strategy.

| Checkpoint | Split coasting | Opportunist | Leave depleted water | Movement ATP |
| --- | ---: | ---: | ---: | ---: |
| Vent 102, G2 | 70.35 | 70.50 | 53.75 | 26.9 |
| Vent 101, G3 | 16.45 | 27.80 | 41.00 | 38.4 |
| Vent 103, G3 | 94.50 | 46.90 | 6.25 | 1.5 |
| Tide pool 102, G3 | >120 | 25.55 | 19.95 | 15.8 |
| Tide pool 101, G4 | 32.00 | 30.55 | 26.55 | 18.1 |
| Tide pool 103, G4 | 52.60 | 50.70 | Died all three times | 13.4 |

At vent 103 just 0.4 s of thrust sufficed. At tide pool 102 the new strategy took
18.10–60.30 s. Repeating each checkpoint varies AI choices within one situation. A reload
also starts with no drift history and currents resume after initialization, so the initial
heading can differ from uninterrupted play. At vent 102 the new strategy saved time in
the replay but lost 6.25 s in generation two of the full run.

The 30 full runs cover 135 generation attempts. Three runs logged a total of seven caught
collision references to dead entities. All reached recorded endpoints. The local driver,
run lists, per-second traces and verification for these runs and the 18 additional replays
are in `reports/lab/granular-uptake/relocation/`. See the
[search limit experiment](#abandoning-a-prolonged-search) for the follow-up.

### Abandoning a prolonged search

**Live diagnostic on `codex/granular-uptake` from `8dc0f1321`.** The longest search to find
better water in the previous six runs took 41 s. Test a 45 s limit, counting ATP recovery
as part of search time. Check for arrival and sufficient stores before applying the limit.
After giving up, issue no thrust for the rest of that shortage. Resume normal monitoring
once all still-needed nutrients reach 30% of background or stores cover the requirements.
The next drop below 10% can trigger another search. Each new generation starts in drift.
This changes only the trial controller. It leaves local renewal and world turns unchanged.

Run a fresh pair on each of the same six starts. Both cells have the split transporters
and one flagellum. Keep the other steering settings and the previous stopping rules.

| Search rule | Ready by 300 s | Total ready | Reached G6 readiness | Deaths | Timeouts | Movement ATP/s |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Unlimited | 18 | 29 | 3 | 3 | 0 | 0.153 |
| Stop at 45 s | 18 | 29 | 3 | 2 | 1 | 0.132 |

Only one of the 16 searches in the limited arm reached the cutoff. The other 15 found
better water. Only tide pool 102 reached the cutoff in either arm. Differences on the
other five starts arose without any change of action from the time limit. Even at tide
pool 102 the two runs had diverged before the first cutoff. The difference in pooled
energy use cannot be credited entirely to the limit.

**Same-state controls.** Save the stage immediately before the 45 s decision in both arms.
Restore the search bearing and stall timer. Compare continuing and stopping from the same
state with three paired AI seeds. Keep the time left under the original generation's 240 s
deadline. On loading, currents resume after initialization, so both alternatives start from
a reload. Repeats vary competitor behaviour within a single recorded encounter.

| Tide pool 102, G4 | Continue swimming | Stop and drift |
| --- | --- | --- |
| 77.05 s into generation, 61.3% ready | Died in all three, 103.8–121.8 s later | All three alive at 50 HP but still only 62% ready at the deadline |
| 131.55 s into generation, 92.1% ready | Ready in all three, 65.05–94.30 s later | All three alive at 50 HP but only 94% ready at the deadline |

The two states came from separate runs. In both, local phosphate was below 0.02% of
background. Stopping protected health in one and lost an opportunity to reproduce in
the other. Progress, position, energy and competition differed too.

**Additional starts.** Screen vents and tide pools 104–106 using the unlimited controller
and the same 45 s recording trigger. All seven searches found better water within 25.5 s.
None produced an additional decision point. Across the full experiment only two distinct
states on one map reached the cutoff. A fixed time limit saved energy in those states
but offered no consistent reproductive advantage. Would a rule that also considers recent
growth and energy reserves avoid abandoning a search that is still productive?

The 12 main runs, six additional starts, 12 replay runs and controller checks are in
`reports/lab/granular-uptake/search-limit/`. The extra starts and replays are excluded
from the main comparison.

### Adaptive search abandonment

**Live diagnostic on `codex/granular-uptake` from `8dc0f1321`.** Rerun the same six starts
with unlimited searching, the 45 s cutoff and an adaptive controller. Keep the split
transporters, flagellum, local sensing, currents, movement costs, competitors, world turns
and 240 s generation deadline. All changes are confined to the lab's player input.
Background samples renew locally and start full on each generation change.

Give the adaptive cell 45 s per search, then review every five seconds, including ATP
pauses. As before, check for better water or sufficient stores first. Apply these rules
in order, with thresholds fixed before the runs.

1. Give up at 120 s, below 0.075 mean ATP over ten seconds, or if projected health at
   the next review falls below 40% of maximum. Project by subtracting half of any net
   health lost over ten seconds from current HP.
2. Otherwise, continue if at least 90% ready to divide or if the cell incorporated at
   least one percentage point of its reproduction requirement for the locally scarcest
   needed nutrient in the past ten seconds.
3. Otherwise, drift until all needed nutrients reach 30% of background or stores suffice.
   As in the fixed controller, any abandoned search must meet this condition before a
   later drop below 10% can trigger a new search.

**Six full runs per rule.** Each rule reached readiness three times by 300 s on every
map. The table covers all 100 generation attempts. Pool actual movement ATP and recorded
live seconds, including unsuccessful attempts.

| Rule | Total ready | Reached G6 readiness | Deaths | Timeouts | Movement ATP/s | Searches reaching 45 s |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Unlimited | 32 | 3 | 3 | 0 | 0.1755 | 2 of 21 |
| Fixed 45 s | 29 | 3 | 2 | 1 | 0.1652 | 2 of 20 |
| Adaptive | 31 | 4 | 2 | 0 | 0.2032 | 3 of 19 |

Only tide pool 102 and vent 102 reached 45 s. The first decision came in G4 at the tide
pool and G6 at the vent. At the tide pool the adaptive cell was 92.7% ready when it chose
to continue. It found better water after 89 s of searching and reached G6 readiness.
Unlimited died in G6 and fixed timed out in G4. At the vent all three finished. Adaptive
gave up once for slow progress at 45 s and later for falling health at 85 s. It drifted
into better water 16 s and 1 s later respectively. G6 took 211.50 s for adaptive, 118.65 s
for unlimited and 135.80 s for fixed.

The adaptive cell reached the end on one more map but used 16% more movement ATP per
second than unlimited and 23% more than fixed. Encounters differed before any cutoff
on both maps. The other four maps saw no change of action from the rule. In particular,
the two earlier deaths of adaptive cells on tide pools 101 and 103 both occurred without
a decision to abandon a search.

**Same-state replays.** Save the stage immediately before each 45 s decision. Restore
the bearing, stall timer and remaining generation time. Recover the adaptive cell's last
ten seconds of observations from the source trace. Replay each state under all three
policies with AI seeds 102, 202 and 302. Check identical recorded starting frames within
each triple. For energy, compare only through the last whole second shared by all three
in that triple. The table includes the seven fresh states, each repeated three times.

| Rule | Ready below 90% | Ready at 90% or more | Total ready | Deaths | Timeouts | Mean movement ATP over shared time |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Unlimited | 4/9 | 12/12 | 16/21 | 4 | 1 | 26.90 |
| Fixed 45 s | 1/9 | 6/12 | 7/21 | 2 | 12 | 2.36 |
| Adaptive | 5/9 | 11/12 | 16/21 | 1 | 4 | 14.70 |

At the 69.1% vent checkpoint, unlimited found better water with just 0.85 s more thrust
and reached readiness in 28.35 s every time. Adaptive abandoned, recovered and searched
again. It reached readiness after 116.15–137.60 s. Fixed timed out in all three. At the
92.7% tide pool checkpoint, unlimited succeeded three times, adaptive twice and fixed
never. Low ATP ended the unsuccessful adaptive attempt.

Keep the two tide pool G4 states that informed the rule separate. From 61.3% readiness
unlimited died three times and both cutoff rules timed out three times. From 92.1% the
new runs reached readiness once with unlimited, twice with adaptive and never with fixed.
The other attempts timed out. This differs from the previous unlimited result on the
same archive. Repeats can diverge even with the same AI seed and steering decisions.

**Interpretation.** In fresh replays adaptive matched unlimited readiness with fewer
deaths and 45% less movement ATP over shared time. That saving did not carry over to
whole runs. All extensions were granted for proximity to division. No gain in the
scarce nutrient independently justified continuing, and no search reached the adaptive
120 s limit. Only two maps provided decisions, with a gap between 69.1% and 92.7%
in the fresh states.
Could recent displacement help distinguish a stalled search from one about to succeed?

The 18 full runs and 81 replays all reached recorded endpoints. The game caught three
collision references to dead entities during full runs and 13 during replays. The driver,
manifests, traces and checks are in `reports/lab/granular-uptake/adaptive-search/`.

### What the former chemoreceptor could detect

**Diagnostic on the nine archived 45 s decisions above.** Commit `9b213b4c0`
[retired the chemoreceptor](cellular_biology.md#organelle-acquisition). Its
[cloud search](../../../src/microbe_stage/CompoundCloudSystem.cs) survives as
`FindCompoundNearPoint`. Select phosphate and query the loaded stages before advancing
them. With the former default radius of 350 and minimum grid amount of 100, the query
returned targets at all six tide pool decisions and none of the three vent decisions.
Lowering the minimum to 1 found two vent targets, both over 330 units away.

At the 69.1% vent decision, the sensitive query pointed 332.9 units towards negative X.
In all three unlimited replays the cell reached better water just 9.6 units away towards
positive X. Local phosphate background rose from 0.03% to 99.4% of normal between the
2 s and 3 s readings. The cloud grid read zero to three decimal places at both points.
The old query could miss nearby dissolved supplies. These scans measured target availability only.
The driver and results are in `reports/lab/granular-uptake/chemoreceptor-check/`.

### Compound-specific chemoreception

The [bacterial chemoreceptor](cellular_biology.md#organelle-acquisition) senses one
solute. [Chemoreception](../../../src/microbe_stage/Chemoreception.cs) adds remaining
dissolved stock and cloud excess in µM at the cell and on 16 bearings at distances
4, 8, 12 and 16. Choose the largest increase per unit distance. The increase must
reach both 5% of the local reading and 1% of full background. Where background is zero,
use the concentration of one grid unit as the second minimum. Player guidance refreshes
every 0.5 s. Foraging AI samples at its usual decision points. Sensing leaves uptake,
recharge and turn-level nutrient accounting unchanged.

**Archived decisions.** The new phosphate receptor found a gradient in four of the nine
states above. At 69.1% readiness in vent 102 the target was four units towards positive
X and Z. Dissolved phosphate rose from 0.000036 to 0.1151 µM. Both cloud readings were
zero. This checks what the cell could sense before moving.

**Fresh live trials.** Repeat the adaptive policy on vent and tide pool seeds 101–103,
once per treatment. Keep one flagellum and Peak ammonia, Traces phosphate and Peak Other
transporters. Run up to six generations with 240 s per generation, currents, live AI,
movement costs and ordinary world turns. The equipped control ignores the line. The
guided player uses it during a search when phosphate is still needed and below the 30%
settling threshold. A signal reaching that threshold can extend a stalled search if the
health, ATP and time limits allow. No extension used this rule in these runs.

| Player | Ready G1–G6 by generation | Total ready | Deaths | Timeouts | Movement ATP/s |
| --- | --- | ---: | ---: | ---: | ---: |
| No receptor | 6, 6, 6, 5, 4, 3 | 30 | 2 | 1 | 0.1688 |
| Receptor, ignore signal | 6, 6, 6, 3, 2, 1 | 24 | 2 | 3 | 0.0937 |
| Receptor, follow signal | 6, 6, 6, 5, 3, 2 | 28 | 2 | 2 | 0.1117 |

No cell used thrust in G1. Mean time to readiness rose from 74.58 to 77.96 s with the
receptor. All three groups reached 18 readiness callbacks by 300 s. Through the first
endpoint on each map, unequipped and guided cells each reached readiness 26 times,
spending about 414 and 331 movement ATP respectively. Equipped controls reached 23 and
spent 263. These movement figures exclude the extra maintenance and growth cost.

**Where guidance helped.** All 169 guided readings in vents were dominated by dissolved
phosphate. At vent 101 the two equipped players left the same position 41.55 s into G4.
The guided player found better water in 33 s and completed G6. The control gave up
after 45 s and timed out in G4. At vent 102 the guided cell finished 45.55 s before the
unequipped cell but only 2 s before the equipped control. At vent 103 the three groups
reached G6, G3 and G4 readiness respectively. In tide pools, 77 of 164 guided readings
were dominated by clouds. Both equipped groups reached the same generation on every
tide pool start. Repeated readings can describe one encounter.

These six starts show a benefit from steering on some maps and no consistent advantage
from acquiring the system. Equipping a clade also changes its AI competitors. Trajectories
can diverge before the first signal even with matching seeds. The game caught three
stale collision references at vent 102. All runs reached recorded endpoints. See
`reports/lab/granular-uptake/chemoreception/` for the driver, traces and checks.

### Swimming at the first phosphate signal

**Live comparison on `codex/granular-uptake` at `8dc0f1321` with the pending receptor.**
Run four fresh lineages on each of the same six starts, one per policy. Each gets
up to six growth cycles and 240 s per generation. Use the same world turns, live
competitors, currents, movement costs and local renewal as above.

* **Follow signal** checks every 0.5 s. Aim at any richer phosphate reading while
  stores fall short of the remaining growth cost, even in abundant water. Coast
  within three units of the target or when the signal disappears. Keep no bearing.
* **Wait for depletion** repeats the guided adaptive search above. Start below 10%
  of normal for either needed nutrient and keep searching through gaps in the signal.
  Settle at 30%, when stores suffice or when the adaptive rule ends the search.
* **Equipped drifter** carries the same equipment as both swimmers and never uses
  thrust. All three have one flagellum, one phosphate receptor, Peak ammonia,
  Traces phosphate and Peak Other. Both swimmers use half thrust above 0.30 ATP.
* **Collect traces** drifts with the original founder and all transporters at Traces.
  This comparison includes the costs of adding a motor and receptor.

| Strategy | Ready G1–G6 by generation | Total ready | Deaths | Timeouts | Movement ATP/s |
| --- | --- | ---: | ---: | ---: | ---: |
| Follow signal | 6, 6, 6, 3, 2, 1 | 24 | 3 | 2 | 0.434 |
| Wait for depletion | 6, 6, 6, 6, 3, 1 | 28 | 2 | 3 | 0.185 |
| Equipped drifter | 6, 6, 5, 3, 1, 0 | 21 | 1 | 5 | 0.033 |
| Collect traces | 6, 6, 6, 2, 0, 0 | 20 | 3 | 3 | 0 |

**When swimming helped.** The Traces founder reached first readiness in 70.79 s on
average. Following signals took 77.80 s and waiting took 77.96 s. Both swimmers reached
18 readiness callbacks by 300 s. In G4 all six cells that waited reached readiness,
alongside three signal followers and two Traces cells. Comparing only through the first
endpoint on each start gives 22 cycles for waiting and 20 for following signals over
2,255.2 simulated seconds each. They spent about 286 and 901 movement ATP respectively.
The equipped drifter reached 17 and the Traces founder reached 19 in those same windows.
Movement charges include turning and strain. Maintenance is separate.

**What triggered swimming.** The signal followers spent 122.25 of 203 thrust seconds
where all needed nutrients already met the settling threshold. In vent 101 the cell
then spent 188.45 s below 10% phosphate with no richer target in range. It timed out
in G4. Waiting reached G5 there. At vent 103 the signal follower reached G6 in
470.35 s and waiting timed out in G6. Only the vents showed a gain over collecting
traces for the signal followers, with 14 versus 9 cycles. Tide pools gave 10 versus 11.

The 24 live runs produced 115 generation records. Three caught stale collision
references occurred in the vent runs. The repeated depletion policy reached 28 cycles
in both batches, with different counts on four starts. Treat each map result as a single
observation. The driver, manifest, half-second scans and checks are in
`reports/lab/granular-uptake/signal-foraging/`. Could a minimum useful gain avoid
early swimming costs while retaining the benefit of a nearby signal during shortages?

### Combining early approaches with depletion searches

**Hybrid trial on `codex/granular-uptake` at `8dc0f1321` with the pending receptor.**
Use the guided depletion policy above. While drifting, also follow a phosphate signal
if stores cannot cover growth, local phosphate is below 50% of normal and the indicated
gain is at least 20 percentage points of normal. The gain matches the gap between the
10% departure and 30% settling thresholds. For example, 35% here and 60% at the target
qualifies. Recheck every 0.5 s. Resume drifting if the early opportunity disappears.
Below 10% of either needed nutrient, start the adaptive search even without a signal.
Its 45 s review, 120 s cap and recovery rule take priority.

Run the hybrid, immediate signal following, waiting for depletion and the original
Traces founder once each on vent and tide pool seeds 101–103. The three swimmers share
one flagellum, a phosphate receptor, Peak ammonia, Traces phosphate and Peak Other.
Use the same live currents, competing AI, movement debits and normal world turns.
Each lineage gets up to six cycles with a 240 s limit per generation.

| Strategy | Ready G1–G6 by generation | Total ready | Deaths | Timeouts | Movement ATP/s |
| --- | --- | ---: | ---: | ---: | ---: |
| Hybrid | 6, 6, 6, 5, 3, 1 | 27 | 2 | 3 | 0.109 |
| Follow signal | 6, 6, 6, 1, 1, 1 | 21 | 3 | 2 | 0.371 |
| Wait for depletion | 6, 6, 6, 6, 3, 2 | 29 | 2 | 2 | 0.113 |
| Collect traces | 6, 6, 6, 4, 0, 0 | 22 | 3 | 3 | 0 |

**When it helped.** Traces reached first readiness in 70.79 s on average, compared
with 77.96 s for both the hybrid and waiting. All three swimmers reached readiness
18 times by 300 s. Through the first endpoint on each start, the hybrid reached
22 cycles in 2,343.75 s and spent 235 movement ATP. Waiting reached 23 and spent
285. Immediate following and Traces each reached 20, spending 894 and zero.
Movement includes turning and strain. Across full runs the hybrid and waiting
had similar movement costs per second.

**Early approaches.** Six approaches used 4.5 of the hybrid's 65.9 thrust seconds.
Five ended above 50% phosphate. The sixth ended with sufficient stores. The hybrid
spent 3.1 thrust seconds with all needed nutrients at or above 30% compared with
116.75 for immediate following. Waiting matched the hybrid's cycle count on all
three tide pools and vent 102. It gained three cycles at vent 101 and lost one at
vent 103. The benefit of acting early remains uncertain. Counts changed on seven
of the 18 control reruns compared with the previous batch.

All 24 runs ended normally with 119 generation records. The game caught two stale
collision references at vent 102. The driver, manifest, checks and data are in
`reports/lab/granular-uptake/hybrid-foraging/`. Would repeated runs from identical
states just before the six early approaches show a consistent growth advantage?

### Photoferrotrophy in tide pools

**Diagnostic on `codex/granular-uptake` at `8dc0f1321` with the pending uptake work.**
Replace acetogenesis with one default photoferrotrophy system. Retain cytoplasmic
glycolysis, the pilus, peptidoglycan and the four policies above. Start with normal
stores of 0.75 glucose and zero ATP. Each lineage gets six cycles with 240 s per
cycle on normal tide pool seeds 101–103. Keep currents, Jolt, competition, movement
charges and ordinary world turns. Add no depletion between turns.

**Light correction.** The preceding hybrid driver advanced the clock but skipped
the stage's periodic update of patch sunlight within a cycle. The new driver calls
`MicrobeStage.OnLightLevelUpdate` at the stage interval. Measured light reached
zero on every start with the default 180 s day. Rerun all four acetogenesis
controls on each seed under the same lighting.

**Drift control.** In this experiment Other tuned iron uptake as well as glucose and sulfide. After
observing local iron shortage, add a drifter with the swimmers' Peak ammonia,
Traces phosphate and Peak Other. Both drifters lack the motor and receptor.
Their maintenance is 1.20 versus 1.29 for swimmers with photoferrotrophy.
Acetogenesis adds 0.05 in each case and has a different construction cost.
The trial grants all systems up front. The player's species also spawns as AI.

| Photoferrotroph | Ready on seeds 101, 102, 103 | Ready by 300 s | Total ready | Deaths | Timeouts | Movement ATP/s |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| Follow phosphate immediately | 6, 6, 5 | 10 | 17 | 1 | 0 | 0.394 |
| Drift with swimmers' transporters | 6, 6, 4 | 11 | 16 | 1 | 0 | 0 |
| Hybrid | 4, 4, 6 | 9 | 14 | 1 | 1 | 0.149 |
| Wait for depletion | 4, 4, 5 | 9 | 13 | 1 | 2 | 0.204 |
| Drift with all Traces | 6, 2, 4 | 9 | 12 | 2 | 0 | 0 |

Drifters reached G1 in 68 s and swimmers in 75 s. Immediate following first
pulled ahead of the drifter with the same transporters in G6 on 101 and G5 on 103. On 102 the
drifter finished 155.65 s earlier. Through the first endpoint of each pair, that
drifter reached 15 cycles and immediate following reached 14 in 1,365.75 s per
policy. Of 102.2 s of forward thrust for immediate following, 71.2 s followed
signals dominated by dissolved phosphate and 31 s by cloud phosphate. Movement
charges include turning and strain. The hybrid on 101 paid 101.25 movement ATP
in G5 with zero forward thrust. The recorded account does not separate the causes.

Only the hybrid completed G6 on 103. During G6 it made 0.617 glucose, burned
0.392 and spent 13.71 movement ATP. Immediate following spent 69.93 movement
ATP and burned its initial 0.204 glucose plus the 0.275 it made. The player died.
Five of the six photoferrotrophs completing G6 had no recorded glucose uptake
from the water or health loss. All six deaths had zero ATP and less than 0.0001
glucose in the last living sample. Three occurred in daylight. Each division
halves reserves, so total glucose made can exceed consumption over a run that
still ends in starvation.

**Fresh comparison.** Across the 12 original seed and policy combinations,
photoferrotrophy reached 56 cycles with five deaths, three timeouts and four
G6 completions. Acetogenesis reached 45 with ten deaths, two timeouts and no
G6 completions. The acetogens reached 9 cycles following signals, 13 with
the hybrid, 11 waiting for depletion and 12 on all Traces. Through the first
endpoint of each pair, both groups reached 44 cycles in 4,397.4 s. The advantage
appeared in sustained growth after the other lineage stopped. Over full runs
the pathways supplied 0.00543 and 0.00363 glucose units per live second,
respectively. Glycolysis consumed 0.00420 and 0.00408. These are observed rates
under different supply, construction and competition. Intrinsic yields are separate.

All 27 runs produced 138 generation records including unsuccessful attempts.
No extinction rescue occurred. The controller, manifests, energy accounts and
checks are in `reports/lab/granular-uptake/photo-foraging/`. Each treatment ran
once per seed. Does the small advantage of immediate following in total cycles
persist across more starts when both strategies share the same transporters?

[Auto-Evo](auto_evo.md#bacterial-foraging) now offers these four policies to wild bacteria.
The live AI checks its own growth requirements and can specialise its receptor in either
phosphate or ammonia. It makes foraging decisions on the ordinary AI schedule and yields
to threats and feeding. The historical trials above used a dedicated controller and granted
equipment. Auto-Evo charges for new systems, evaluates the local budget and lets a lineage
retain its current strategy if the alternative fails to improve on it.

**Historical comparison.** The dedicated controller originally left the player's inherited
policy at Generalist. Its AI relatives roamed and Auto-Evo charged ordinary activity.
The [matched rerun](../experiments/established_findings.md#matching-inherited-foraging-strategies)
assigns the tested policy to the whole founding clade, including both drifter designs.
It also uses the revised population rules without individual birth or AI death adjustments.

The [encounter survey](../experiments/established_findings.md#nutrient-encounters-in-auto-evo)
compares the same live records with estimates of transport in background water and
plumes. Over the first cycle, immediate followers and equally equipped cells waiting
for depletion both absorbed 0.290 phosphate units/s. Their movement costs differed by
0.509 ATP/s. Across all attempts on the three seeds, the all-Traces drifter spent
356 of 952 daylight seconds in water with under 1% of the background iron left.
The split drifter spent 123 of 1,121 seconds there and the follower 18 of 1,219.
Those observations concern the water outside the cell. Reserves, clouds and current
carbon demand determine when fixation actually stops.

All 66 editor returns in those live histories halved stored iron, glucose and ATP
and restored the sampled water to its full background iron concentration. The
[Auto-Evo comparison](../experiments/established_findings.md#persistent-iron-and-energy-reserves)
follows one wild daughter in the same local water. It carries the depleted sample
through divisions within the forecast, with replenishment and exchange as the cell moves.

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

Actual fixation still needs carbon. `Innovation` identifies the machinery for pigment
rendering and wild mutation strategies. [Occupancy](#bacterial-occupancy) sets its capacity costs.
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
