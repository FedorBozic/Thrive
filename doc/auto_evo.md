# Auto-Evo

Auto-Evo is not a single algorithm, but a longstanding problem at the center of
thrive. The goal of Auto-Evo is for Thrive to be able to generate new creatures
to populate the world through the evolutionary process in real time. This
problem comes with a few constraints. As already mentioned, Auto-Evo must be
able to run in real time on all of our player's PCs. Additionally, Auto-Evo must
generate creatures that have sufficient variety to provide an interesting
experience for the player, while still sticking to expectations of a viable
creature.

## Clade populations

Microbe worlds use [clade flux](experimental/systems/auto_evo.md#clade-flux) by default.
[JSON mutation strategies](experimental/systems/auto_evo.md#mutation-search) generate proposals from
opening diets and local opportunities. Bacteria can inherit a
[foraging strategy](experimental/systems/auto_evo.md#bacterial-foraging) that affects nutrient
access and movement costs in each habitat and controls routine swimming in play.
The [local metabolism forecast](experimental/systems/auto_evo.md#local-metabolism-and-reserves)
uses the same primary routes as allocation to estimate substrate depletion and energy reserves.
[Patch resources](experimental/systems/auto_evo.md#patch-resources)
supply mutation search, population allocation and
[migration and discovery trials](experimental/systems/auto_evo.md#migration-and-discovery)
directly. The editor [food chain](experimental/systems/auto_evo.md#food-chain) reads
realised energy awards. Final competition runs separately in each physical microbiome and
in surrounding water. The [patch census](experimental/integration_contracts.md#evolutionary-habitat-budgets)
weights their surviving densities by area. Normal clade runs and predictions skip tree generation.
The [ecological niches](experimental/systems/auto_evo.md#ecological-niches) used for clade
formation measure each diet after competition in each sample. A clade can count fully towards
several local targets while drawing a single share of each resource. Search and split trials
use those local memberships. The winning founder must retain its role in that same sample.
[Predation and selection](experimental/systems/auto_evo.md#predation-and-selection)
include reciprocal attacks, injector operating costs, recovery of prey material and
the survival benefit of defence. [Injector pursuit](experimental/systems/auto_evo.md#contractile-injector)
includes initially visible prey and the area covered on the first pass before
continued search. Broad, strong currents can carry a swimmer away from an
anchor and reduce later encounters. Two free cells can drift together.
Tidepool banks can turn prey back into reach and give swimming pairs
more chances to meet. Crawlers can release and reattach between hits.
A mobile hunter can intercept a wounded swimmer again when its
propulsion falters. The previous approach and relative drift affect
the next return. Healing between strikes depends on the prey's ATP
budget and storage.
The [movement budget](experimental/systems/auto_evo.md#movement-during-predation)
limits pursuit and escape separately after stationary costs. Rebuilding the
injector can interrupt propulsion. Division still requires an ATP surplus.
The clade census can record a kill without a food award.
Even hunters without organic transporters can feed at the
[public corpse cloud](experimental/systems/auto_evo.md#feeding-at-a-corpse-cloud).
Injector energy uses the local glucose-to-ATP yield and daily cost of supporting
a hunter, including weapon reassembly and replacement biomass.
[Glycogen Granules](experimental/systems/cellular_biology.md#glycogen-granules)
let hunters keep surplus glucose from infrequent kills up to their additional
storage and expected consumption before the next kill.
Hunters use recovered nitrogen and phosphorus towards replacement and division
independently of how much glucose they can store or burn.
Only unmet nutrient demand draws on the water. The [paired lab controls](evolution_lab.md#matched-prey-recovery)
can withhold either element or both from the diet.
Wild bacteria can acquire and tune the
[contractile injector](experimental/systems/auto_evo.md#contractile-injector) through
ordinary mutation search. The predator role still requires a realised prey diet.
Wild bacterial species take turns trying to shed systems, including injectors.
Up to eight existing mutation attempts worldwide can test a deletion each turn.
The [allocation rule](experimental/systems/auto_evo.md#mutation-search) preserves
acquisition and repair draws. A failed split gets no second chance at replacement.
The clade model replaces the exclusive admission test, population step, settling and succession
rules below. Later stages and the comparison configuration with `CladeFlux.Enabled` off
retain the original algorithm. See [the laboratory guide](evolution_lab.md#clade-flux-accounting)
for recorded quantities.

## The Miche Algorithm

### Miche
The term Miche comes from a shortening of Multi-Niche (and a nod to computer
science professor Dr. Meesh.) Each Miche is a node in a tree structure called
the Miche Tree. Each of these Miches contains a list of child Miches,
recursively creating the tree. If a node does not contain any child nodes it is
known as a Leaf Miche, and instead contains a Species known as the Occupant.
Every Miche additionally contains a Selection Pressure further explained below.

### Selection Pressure
A Selection Pressure is a function that provides a fitness score to a species.
Selection Pressures measure fitness in a specific attribute, eg, being able to
osmoregulate or the ability to find food. Fitness Scores are arbitrary and
specific to each pressure. A species needs a positive, finite score to pass.
For two passing scores, `WeightedComparedScores` returns
`weight × log2(candidate / opponent)`. A doubling contributes one weight,
a halving subtracts one weight and a tie contributes zero. A 1% advantage
contributes about 0.0144 times the weight. This same comparison is used for
mutation pruning, ranking and niche contests. It does not award resources.
Each selection pressure contains a list of
Mutation Strategies that are applied to try and increase the Pressure's score in
the mutations.

### Mutation Strategies
A Mutation Strategy is a function that creates new mutated species from a parent
species. Strategies are often very specific, eg add an organelle that produces
ATP from iron or remove an organelle that consumes glucose. These allow Auto-Evo
to only attempt to generate and try a specific subset of the possible mutations
that are each much more likely to be an improvement on the parent. Each Mutation
Strategy also has an MP cost to limit the amount of mutations per generation.

### Steps
Each time Auto-Evo is run it goes through a series of steps.

#### Generate Miche Step
At the start of each Auto-Evo run the Miche Tree is dynamically generated for
each Patch. Currently each Miche Tree is generated by adding branches for each
energy source present in the Patch (Including the species themselves to support
predation.) This should be expanded to be much more dynamic in the future.

#### Insert Step
After the Miche Tree is generated, all of the species present in the patch are
inserted one by one into the top of the tree. First the species gets a score
from the Root Miche's Selection Pressure. If it fails the pressure,
it is pruned and does not continue down that branch. Otherwise it continues down
the tree recursively, going to each child of the Miche and repeating the
process. If a species reaches a leaf node without being pruned its scores on
each Selection Pressure are compared relative to the Leaf Miche's current
occupant. A positive sum of weighted log ratios along the path displaces the
occupant. An exact tie leaves the occupant in place. The first species to pass
all pressures on an empty path occupies its leaf.

#### Mutate Step
After all of the species are inserted into the tree, a list of occupants from
the leaf nodes in the tree is generated. For each occupant the transversal (list
of Miches) between the occupant's Leaf Miche and the Root Miche is gone through,
creating a list of all those Miche's Selection Pressures. All of the Mutation
Strategy from the Each Mutation Strategy is repeatably applied (until the
species runs out of MP) to generate a set of new mutated creatures. After all
occupants have been mutated, a set of the best performing creatures from all of
the occupants are inserted into the Miche Tree as in the Insert Step. A mutant
holding a leaf must pass both the initial viability screen and competition with
the residents and other candidates. Failed candidates give up their leaves and
the patch is scored again.

Pruning accepts ties. As before, the first change of access along the path
accepts a gain or rejects a loss immediately. Ranking compares candidates
with their parent. For a pressure the parent cannot pass, rank new access by
`weight × score / (1 + score)`. Losing access gives the opposite margin
and two failures tie. A lineage cannot hunt itself, so skip that target's
mutation search.

Light yield is glucose per unit of incident sunlight. Accumulate inputs and
outputs adjusted for pigment efficiency in double precision before dividing.
For a single photosystem, changing its rate changes throughput but leaves
yield unchanged. For a mixture, each pigment still
contributes in proportion to its incident light.

In crowded patches each parent explores up to six other prey branches per
generation. One target is drawn uniformly. The remaining draws are without
replacement, weighted by the square root of opening biomass with a floor at
the demographic resolution. A separate stream derived from the patch step seed and parent ID makes
the sample repeatable. This limits proposal diversity in exchange for less
search work. Every prey remains in the tree for scoring, hunter and defence
trials, and population accounting. Other food sources are never sampled.

Registration uses patch ID and seeded proposal order to break ties before
assigning world IDs. Apply populations in ID order and compact local resident
lists after extinction so that resuming a save preserves future insert order.

The mutation search reuses decisions only inside one node, with one patch,
one original parent and the same pressure stack. An attempted mutation has a
unique attempt number even when its species ID matches its parent. Testing
a second mutation against its immediate precursor still requires a separate
comparison. Ranking reuses a variant's score while breaking ties by remaining
MP. Reuse leaves the shortlist, duplicates and random draws intact.

When screening a temporary microbe against resident predators, the cache
records which residents rely on engulfment alone. The whole group must fit
for those hunters. Armed predators still undergo normal damage scoring, and
multicellular feeding uses the cell-specific checks. Population scoring
continues to resolve actual catches separately.

Up to five of the twenty patch trials can test local opportunities for wild
bacteria. The other slots still use the shuffled shortlist. An existing
adhesion proposal can take a chain or rosette slot if it reduces attacks by
a resident grazer that can engulf the parent. Rank the benefit by grazer
abundance and reduction in capture, discounted by physical costs. A hunter
slot tests increased aggression and, where needed, enough volume for a
locally abundant, digestible prey type. This proposal rounds growth up to a
quarter of ancestral volume, allows at most one doubling and charges normal
size MP. Aggression can increase by 100 up to the existing behaviour limit.
To reserve this slot, a trial cohort at a quarter of the parent's density
must cover its cost on the selected prey after competing with the actual
residents. The trial shares handling across prey without debiting the patch.
The ordinary search can still produce mixed-diet hunters. All trials still
require admission and must compete for food.

##### World discoveries

With organelle unlocks enabled, the [world draw](experimental/systems/cellular_biology.md#organelle-acquisition)
controls independent origins. Ordinary mutation searches can use starting equipment and modify
inherited systems. After migrations, [selection](../src/auto-evo/OrganelleDiscoverySelection.cs)
considers each living clade once, including fractional residents. Wild clades need an eligible
patch and a system enabled by `AutoEvoCanPlace` or `AutoEvoCanDevelop`. Wild eligibility uses
the same [habitat requirements](experimental/systems/metabolism.md#patch-requirements) as the editor.
The player competes in the current patch. Clade runs check all requirements together in each
occupied habitat, including when using a player offer. A shared patch alone still suffices
for horizontal transfer.

When several clades qualify on a successful draw, compare a minority cohort with and without
the new system against the same residents. Clade flux uses `CladeTrials.DiscoverySupport`.
The miche comparison uses `ResourceCompetition.TrialCapacity`. The weight for a sample is
`1 + 0.9 * (after - before) / (after + before)`, or 1 if both capacities are zero.
For clades, average by eligible habitat area within each patch. Average over qualifying
patches, then sample in proportion to these weights. This keeps
a positive chance even at a disadvantage and limits the influence of tiny denominators.
A wild winner acquires the system in place. The trials leave the settled census and withdrawals
intact. The next competition measures the cost of the equipment.

##### Horizontal gene transfer

[Patch residents](../src/microbe_stage/Patch.cs) with positive density supply one entry per
system at the start of a mutation search. This includes the player. Clade search can sample
a donor through `HorizontalTransfer` or target a specific missing system with `AcquireSystem`.
Only the system and its visual origin transfer. For each wild recipient in a miche run,
[ModifyExistingSpecies](../src/auto-evo/steps/ModifyExistingSpecies.cs) proposes each missing,
compatible system within its MP budget once, including specialised phototrophic systems.
These proposals compete for the same shortlist and niches as other mutations. A proposal
can supply other clades only after it establishes a population. The discovery clock is unchanged.

##### Iron phototrophy in wild lineages

Independent discovery of rhodopsin and thylakoids requires at least 1% sunlight in the current patch.
Iron and sulfur phototrophy also need at least 1 µM dissolved iron or 0.01 µM dissolved
sulfide respectively. See
[thylakoid access](organelle_review.md#thylakoid-access) for the evidence and limits of the light rule.

With unlocks disabled, clade search can acquire compatible proteins directly where their patch
requirements are met. In the miche comparison, the dedicated pump and iron proposals and the separate
chromatophore search can still introduce a first copy. Unspent MP can fund organic transport,
hydrolases and local tolerance changes. A fixation trial can redirect up to five points each
from organic transport and hydrolases, keeping basal import if present. The largest eligible
parent cohort gets the reserved proposal. Its descendants compete for resources and founders.

Chromatophore acquisition now adds one complete system. The trial evaluates a quarter of the
parent's local density, capped at one cell/µL, without settling withdrawals. The proposal with
greatest support gets one slot in the existing shortlist.

#### Protein mutations

For a system already present in a bacterium, the addition strategy offers one more level of
expression and one more level of yield as separate alternatives wherever the protein defines those
[sliders](process_modifiers.md#organelle-sliders). The removal strategy can reduce expression by
one level. Each change starts from the inherited setting, respects the configured bounds and pays
the editor price. Repeated mutations can combine these choices within the remaining MP.

[ATP repair](../src/auto-evo/mutation_strategy/RepairAtpDeficit.cs) traces the parent's reactions
backwards from ATP through stored inputs. Glycolysis, for example, makes glucose producers such as
acetogenesis eligible. Repair evaluates expression and yield separately, one level at a time,
recomputing self-supply, crowding and maintenance at local conditions. Each search stops at a
positive balance, a non-improving step, the level limit or the MP budget. It can offer a partial
improvement to the normal mutation search. Cells with physical organelles still try additional copies.

[Cell maintenance](experimental/systems/metabolism.md#cellular-maintenance) in bacteria combines
envelope upkeep, ion homeostasis, basal cytoplasm, protein turnover and organic transport.
An `AdjustPermeability` proposal trades envelope upkeep against ion leakage. Charge the net
effect in the energy budget once. Local water pH raises leakage outside the inherited
comfort band. ATP repair can test either adjacent composition or use `AdjustPhPreference`
to move the band toward the current habitat. There is no second pH fitness penalty.
For bacteria, resolve temperature against each habitat's temperature and the effective
inherited range. `temperaturePermeability` scales the pH-adjusted leakage term. The
whole-cell temperature maintenance factor applies only to other layouts. The existing
temperature effects on process speed, health and tolerance scores remain in force.
Physical organelles contribute their full hex count. The stage and metabolic estimates use the same rule.
Following observations of
[light-assisted nutrient uptake](https://pmc.ncbi.nlm.nih.gov/articles/PMC10284914/),
the stage and Auto-Evo multiply the effective DOM concentration in the
uptake response by 1 + A / (A + 0.25), where A is pump activity in local
light. This can improve affinity in dilute water. The actual stock,
maximum transport rate and processing ceiling stay fixed.
The pump has no carbon fixation award. Import requires food, transport
allocation and glucose space. Earning ATP requires active catabolism.

#### Nitrogen fixation in reproduction scoring

The ammonia collection score includes the amount the cell could produce
over a reference growth interval, capped at its ammonia cost for one division.
Use the active process rates at local concentrations and tolerances, including
expression and protein effects. Reserve stationary and activity-weighted movement
costs, excluding the fixation reactions themselves. Scale all ammonia-producing
reactions together to fit the remaining ATP. For organic importers use the higher
of the metabolic ATP estimate and the throughput supported by organic uptake
to avoid counting the same catabolic capacity twice.

The reference interval divides the base ammonia and phosphate costs by the
free growth rate, currently (16 + 16) / 0.25 = 128 simulation seconds. This
is a scoring assumption. It neither changes the generation length nor deposits
ammonia, awards energy or alters the cost of the reaction.

#### Population step

The winning occupant guides mutation and normally determines which offspring
can found a population. Every local cohort that can use a resource competes for it, including
residents without a winning leaf. Only the final pass after founder rejection
contributes energy and population to the results.

Each accepted lineage needs a founding cohort from its parent in that patch.
Admission for an organic specialist estimates the combined accessible
dissolved and particulate diet when it wins either organic niche. Actual
support still depends on uptake limits and competing claims.
Wild microbe families divide the parent's standing concentration in cells/µL.
Each winner's accessible diet must first cover a quarter of the parent's
density divided by the number of provisional winners in its family.
This inexpensive screen can restore a displaced occupant before competition.
Admission, ranking and the final transfer use the same units. Player
parents retain at least three quarters of their density.

A parent retaining a niche contributes a quarter of its local concentration.
A wild parent that lost every local niche contributes its entire concentration.
Siblings divide the donation equally. Each must earn more energy than the
cost of its actual share in competition with the other cohorts. Reject
unfunded winners, restore the original occupants and repeat the allocation.
When a retained parent cannot cover its own share, try transferring its
entire concentration to the winning offspring once. Revert to the split if
any successor fails the larger test. Only the final pass withdraws resources.
This tests support for one selection interval. Neither outcome guarantees
long-term coexistence.

With organelle unlocks disabled, one locally novel light-dependent variant per patch may found a population
without winning a niche. Try the first chromatophore proposal before the
reserved pump or first iron fixation proposal. The wild
parent must retain a niche and no sibling can have won one. The variant
takes a quarter of the parent's density up to one cell/µL. It must
cover that concentration with a surplus in both a trial against residents and the final
competition pass. A failed trial leaves no resource claim. The niche
occupant keeps its position.

If the preliminary screen restores the parent, recheck the blocked
proposal with the original priority and eligibility tests. A surviving
sibling blocks the split. There is one minority slot per patch.

The full competition can also eliminate the last winner in a family or
restore a displaced donor. If the slot was unused, retain blocked proposals
from the same reserved shortlist, including colony defences, hunters and
locally novel light-dependent variants. Exclude candidates that won a
niche and failed their own funding test. Once competition has settled,
check the original proposals in shortlist order. A wild donor must now
hold a niche with no remaining winning sibling. The first proposal with
surplus support against residents enters full competition once, paying
the usual split. Discard the previous awards and rescore all competitors.
If the new founder fails, return its cells and finish without another
reconsideration. This draws no new mutations and grants no extra MP.

The best same-stage successor of a globally displaced non-player parent can retain
the parent ID as before. It retains the winning microbe's environmental
tolerances along with its other traits.

##### Sharing each resource

An empty cohort makes no claim. A species needs a positive finite score on
every pressure along the path. For each viable competitor, take a weighted
geometric mean of the acquisition and conversion scores (the leaf pressure
and any compound conversion pressures). Calculate a second weighted geometric
mean for the other pressures, which include metabolic stability and environmental
tolerance. Give these two means equal weight in a final geometric mean, using
the available mean alone on paths with only one group. This keeps numerous
shared pressures from overwhelming differences in resource use.

On dissolved glucose and sulfide, multiply bacterial performance by the
relative capture response `(P + K) / (P + K / U)`. P is the pooled energy
budget for this compound, K its half-saturation constant, and U the fraction
of membrane demand that fits. This is the same response used for the uptake
limit, relative to an uncrowded reference with U = 1. Crowding reduces capture
even when neither strain reaches its processing limit. The penalty fades as P rises.
It gives no special weight to rarity, ancestry or player status.

Normalise per capita performance against the best competitor on that source.
Strict competition squares the relative performance. Multiply by the opening
local population to get the cohort's weight. Divide each weight by the total
to obtain its initial fraction of the source budget. If that award exceeds
the cohort's uptake limit, give it only what it can use and redistribute the
remainder proportionally among the other consumers. Repeat until every remaining
award fits. The unused balance stays unallocated when all consumers saturate.
Identical cells collectively win the same share even if divided among several
lineages. A rare specialist can still increase on an underused source.

The sum of awards divided by individual cost gives supported density K. For bacteria, multiply the activity-weighted cost of a mature cell
by `1 + 0.15 × (relative structural biomass - 1)`.
This represents replacement over an interval. A reference cell retains its cost.
A larger cell needs to earn back the extra expense through its capabilities.
Adhesion adds a fraction of the osmoregulation cost per cell. With n other cells
in the group, that fraction is 0.01 n + 0.0025 n² in both Auto-Evo and live play.

A species can decline gradually under competition even with
positive support. Capacity describes potential support this interval. Vacant
capacity does not carry over or move to other sources.

##### Uptake and stock changes

The following are experimental balance parameters. Each patch represents an equal
one-microlitre sample for microbes. Every colony member contributes one cell.
Population K and the current local population therefore use the same density
scale. One step represents a long evolutionary interval.

| Source | Fraction of gross energy offered | Maximum draw from opening stock |
| --- | ---: | ---: |
| Glucose cloud | 0.65 | 1 minus the difficulty's glucose retention |
| Hydrogen sulfide or ferrous iron cloud | 0.30 | 0.18 |
| Iron and sulfur chunks | 0.55 | 0.12 |
| Sunlight | 1.20 | Renewed each interval |
| Thermal work | 1.00 | Limited by discharge and thermal contrast |
| Radiation | 1.00 | Renewed each interval |
| Dissolved organics | Local glucose budget (legacy miche 0.72 per unit) | 0.50 |
| Particulate organics | Local glucose budget on 65% captured (legacy miche 0.468 per unit) | 0.40 |
| Prey | 0.96 per unit of biomass caught conventionally | Continuous depletion of available opening prey |

For glucose-producing pathways, the gross offer above is measured before
deducting extracellular release. See [producer exudation](#producer-exudation).

For clouds and chunks the per-cell limit starts at the smaller of four times
the ATP production rate and a transport rate. For bacteria the transport rate
is 14 times relative membrane area, membrane absorption and the physiology
uptake factor. Colony contacts remove a fraction of exposed membrane, estimated
as 0.10 for chains or 0.22 for compact groups times one minus the reciprocal of
group size. Colony abundance already counts every cell. Other cells and
multicellular organisms use a two-thirds power approximation from their size.

Divide the source budget by the summed budget for the same compound plus a
half-saturation constant (1,000 for glucose and 800 for other chemicals).
For bacteria, divide that constant by the physiology uptake factor. Crowding the membrane lowers both
maximum uptake and capture in dilute patches. Enzyme quality and affinity
affect process throughput even when two competitors express the same quantity
of the same enzyme. The process speed cache includes this environmental response.
Multiply the resulting supply fraction by the per-cell limit and opening abundance. Multiple
chunk sizes and dissolved forms therefore share one processing capacity.
Light, heat and radiation use effective process rates directly. For pathways
producing glucose, the ability to convert it to ATP also limits throughput.

##### Joint light and dissolved iron allocation

The photic zone extends down to 1% of surface daylight, including the
mesopelagic template. For iron phototrophy the effective per-cell light
response is 1.12 L / (0.12 + L), normalised at full light L = 1.
All phototrophs compete for the same unmodified photon budget. The
low-light advantage follows the mechanism explored by
[Ozaki et al. (2019)](https://www.nature.com/articles/s41467-019-10872-z).
The curve and game energy conversion are experimental balance choices.

For the anaerobic pathway, multiply potential carbon fixation in Auto-Evo
by F / (F + 2) for dissolved Fe(II) stock F. In the live stage the reaction
instead draws iron from the cell's compound bag. Only the iron-dependent
share of a mixed producer's glucose flux draws Fe(II) from the patch.
Potential production from this share is worth 1,000 net population energy
units per stock unit. Insoluble chunks cannot fund this reaction.

1. Estimate feasible awards from light and dissolved iron respiration.
   When the combined demand exceeds 18% of opening dissolved iron, divide
   that mobile pool in proportion to the two demands.
2. Cap the iron-dependent part of each light claim and share the remaining
   photons again, allowing mixed cells to use their independent machinery.
   Chunks have separate limits. Predictions and rejected founders withdraw
   nothing.
3. Record only the final awards. Combine both dissolved withdrawals before
   recovery, transport and FeS formation. The light-driven portion deposits
   an equal amount of iron equivalents as insoluble ferric precipitate.
   This flux neither releases oxygen nor supplies edible mineral chunks.
   Snapshot version 4 records the latest interval for the water haze and
   lab diagnostics. Earlier snapshots start with zero precipitate.

##### Local renewal and sustainable density

When the world accepts a census, `HabitatBalance` uses the final food awards,
surviving cohorts and their structural phosphorus quotas to estimate how many
cells per microlitre the current community can sustain. It samples the diets
before migration. The patch panel and population tooltip show the estimate
for all species together. External effects and player-directed migration also use local density.
A density below one cell per microlitre can represent a viable lineage.

`HabitatWater` balances daily iron, sulfide and phosphorus inputs against
flushing, exchange, chemical losses and uptake. Sediment return from a vent
to the bed is diluted by a factor of 1,000. Empty habitats still transport material.
Turnover replaces 10% of the community per day. Most structural phosphorus
returns locally and the rest settles towards regional beds, with some burial.
Hunters share each prey cohort's turnover. The existing organic reservoir
handles debris, exudation, consumption, sinking and plume transport. These
iterations spend no live stocks. Glucose and consumable deposits can support
the current census but provide no perpetual yield.

In the following competition, renewable uptake gets a provisional multiplier
of `0.5 + 0.5 × resource fraction × phosphorus fraction`. This gives equal
weight to present conditions and sustained supply. It applies to residents,
trials and migrants. Mixed photosystems retain separate iron-dependent and
independent components. Prey, glucose and mineral chunks keep their existing
budgets. An unassessed patch starts at full uptake. If the calculation fails
to converge, the game retains the previous assessment.

The live iron cycle advances once per committed interval. Actual consumption
of dissolved Fe(II) produces reactive Fe(III). Under low oxygen, carbon already
processed by dissolved and particulate organic consumers can reduce up to
10% of the opening stock without earning extra energy. Of the remainder,
5% is buried and particles can sink along the marine snow routes. Fresh
particles and imports become eligible next interval. Snapshot version 5
persists the assessment and reactive stock. Earlier saves start unassessed
with an empty reactive pool.

##### Dissolved hydrogen and acetogenesis

New LUCA cells inherit a removable acetogenesis system alongside cytoplasmic glycolysis.
The process uses H₂ and CO₂. Glucose represents assimilated carbon that can fuel glycolysis.
This is a simplified Wood–Ljungdahl pathway. It produces no free ATP award in addition to the
glycolysis budget. The existing hydrogenase system still ferments sugar. Neither system
requires the other. The two process modifiers use a half-saturation of 0.025 µM H₂ and
half-inhibition at an oxygen fraction of 0.005. Excess CO₂ cannot replace a missing donor.

`HydrogenCycle` stores H₂ as dissolved µM (pmol/µL) in the patch, separate from atmospheric
fractions, sulfide and the Heat niche. The geological input in pmol/µL per representative
day starts at 0.12 for vents, 0.006 for one spring-fed tide pool, 0.00012 for other pools
and 0.00001 for epipelagic water. Geological activity and a deterministic local factor
modify these values. The map has the same spring regardless of where life starts.
Escape, oxidation and conservative neighbour exchange affect both the stock ledger and
the habitat calculation. Initial stock includes exchange with neighbouring patches.
The live cell samples the local background or plume concentration. Auto-Evo uses the patch mean.

All consumers share the same mobile 18% of the opening stock. Only awarded production
withdraws H₂. The ordinary producer fraction (10%) enters the existing dissolved organic
reservoir as a proxy for released carbon including acetate. It has no second food award.
The local renewal solver uses six H₂ per retained carbon equivalent before correcting
for exudation. Its resource share limits both primary production and the associated
organic release. The game commits actual withdrawals once per population interval.
Daily supply, yield, response curves and the conversion of 2400 energy units per µM
are model assumptions. A representative day estimates support within an interval.
It does not integrate every day in 50 million years.

##### Hydrothermal energy

Thermosynthesis remains a speculative, non-LAWK pathway. The existing cell
process limits how much a cell can use. Auto-Evo additionally limits how
much all residents together can extract from the thermal gradient.
Above 60 °C take the positive difference D between the source and the
coldest adjacent water with a known temperature. Without a cooler neighbour
there is no work available. Let T be the source temperature in kelvin.

The gross offer is 100 × min(100, D) × D / T, scaled by geological activity
(0.8 dormant, 1 average, 1.2 active). The first factor models finite discharge.
The second represents the ideal upper bound on conversion. Use this single
offer for admission, competition and accounting, including the ordinary
producer exudation cost. Flux renews each step and leaves water temperatures
unchanged. Temperature cycling has been [proposed as a mechanism](https://pubmed.ncbi.nlm.nih.gov/3162066/).
The work budget is an experimental balance choice.

##### Mineral access

The mineral budget includes both whole chunks and runoff. All consumers that
cannot engulf a given chunk share a ceiling of 20% of that budget, the existing
leak factor. First allocate normally. If the combined indirect award exceeds the
ceiling, repeat capped sharing within the indirect group at 20% and within the
whole-chunk group at 80%. An unused share stays in the patch. This applies to
iron and sulphur chunks, independently of dissolved clouds. A lone small collector
can no longer access the whole chunk just because it has no competitors. Founder
screening also respects this ceiling. Withdrawals still use the full source budget.

##### Predation and mortality

Each predation leaf identifies a prey species in the patch. The population step
uses the opening census after the split between a parent and its founders.
A founder uses the parent's path through the tree with its own capture score,
biomass and separate census. A failed trial discards both the catch and its
energy awards. Endosymbiosis keeps its separate host budget.

For microbe species, [pilus use](experimental/systems/auto_evo.md#pilus-use) depends
on patch terrain, swimming motors and inherited activity. Both population paths apply
the same adjustments to osmoregulation, propulsion, resource collection and pursuit.
Protection reduces the damaging toxin terms in both directions. A pilus alone cannot
attack prey or prevent an otherwise valid engulfment.

After splitting, the clade model limits each prey stock to the smaller of opening
density and support from non-prey sources. Freeze all stocks before hunting.
The older miche calculation uses the post-split opening density directly.
An ordinary catch yields 0.96 energy units per unit of structural biomass.
For non-bacterial targets the predation size factor estimates biomass.
Mutation search and admission retain their separate gross estimate of 0.24
per unit of standing biomass. This estimate sets no limit on deaths.

The pair score includes relative size, pursuit, digestion efficiency, defensive
tools and weapons. Both [membranes](experimental/systems/cellular_biology.md#membranes-and-engulfment)
allow engulfment when the predator cell has no peptidoglycan wall. Basal lipase digests either.
Engulfment tests the entire colony, while weapons
can attack individual members. Deaths measure changes in the sampled density
of cells across the patch. They do not count encounters or entire colonies.

For [engulfment](experimental/systems/auto_evo.md#predation-and-selection),
the hunter's travel speed determines how much ground it can search. Its speed
in engulf mode relative to the prey's movement determines the chance of
contact. A small size-dependent contribution allows incidental catches. Both
engulfment and injector pursuit convert crawling to swimming score units at
0.016910714 per world unit/s. Food collection retains its separate scale of 6.

Mutation search retains the relative defence score. Starting at one, add
three minus the attack score for each other cellular species scoring at most
one, or the reciprocal of the attack score otherwise. For colonies multiply
by one plus 0.65 times the abundance of grazers blocked by grouping divided
by total local abundance plus 100. Physical costs from crowding, cell size
and shear reduce this score. Only those costs affect food allocation.
The actual catch accounts for mortality. The adhesion mutation also tests the
shortest affordable chain and compact group that can cross each local microbial
grazer's size threshold. A blocked mouth can still leave the group vulnerable
to weapons. Existing shape restrictions and mutation point costs apply.

1. Each hunter handles up to 4.5 times its size in hex equivalents (minimum 0.1)
   raised to the power two thirds. This approximates a surface limit. Multiply by
   the opening number of hunters and by the capture score divided by that score
   plus 0.5. Multiply by the target's exposed biomass divided by the total exposed
   biomass accessible to that hunter plus 312.5. This half-saturation point equals
   100 energy units under the former 0.32 yield.
   For bacteria, hunting effort increases linearly from zero at the ancestral
   aggression of 100 to one at 400. For intact prey within size and enzyme
   limits, multiply handling by one plus effort times the fraction of glucose
   ATP production left after stationary maintenance. Negative spare production
   gives no bonus. Independent food uptake limits fall by 65% times effort,
   even in an empty hunting ground. This leaves the endosymbiosis budget intact.
2. Sum opening demands D for each target of biomass A. Include lethal injections
   in biomass units. With a single ordinary prey, remaining biomass B declines
   as `dB/dt = −C B / (312.5 + B)` over one day. Choose C so the initial loss
   rate equals D. This reduces the encounter rate as prey disappear while
   preserving the handling limit. The [shared calculation](experimental/systems/auto_evo.md#predation-and-selection)
   also covers different diets and injectors. Fractional catches count towards
   energy and mortality.
3. Split the energy from that catch once, using the same capped competition as
   for other foods. All cohorts feed simultaneously. A predator can itself be
   eaten in this interval. No additional chemical stock is created by a death.

A stock is the local amount times spawn density. Only the accepted population
pass records withdrawals. Each source spends its maximum draw times the
fraction of energy actually awarded. The world applies these requests once
during time advancement, bounded by the stock then present. Light capture
never depletes the next interval's sunlight.

##### Primordial sugars

Free glucose clouds represent a short-lived initial food source. Settle
consumption against the initial stock before withdrawing the remainder.
At the first editor time jump, normal and hard worlds lose all background
glucose, including in unoccupied patches. Retention above 80% grants one
extra interval with fraction (retention − 0.8) / 0.2 of the remainder.
For example, easy retains half. At the second jump this supply ends.
An explicit no-decay setting of 1 retains the previous unlimited behaviour.

The same rule applies to both fluid buffers on return from the editor.
A nearby starter cloud requires the difficulty option and positive patch
stock. Glucose meteor events stop when the primordial supply ends.
The cutoff leaves cell stores, metabolic production, chunks and the DOM
and POM reservoirs alone. It uses elapsed world time, including in older saves.

An exhausted cloud has zero density and zero size. Ignore Easter egg
chunks in nutrient estimates. Genuine food such as marine snow can
remain. Catabolic capacity for organic uptake and predation still depends
on expressed enzymes and local conditions. Consumers may pass the
metabolic stability test on that capacity when food is present. They
must still compete for an actual allocation from the food budget.

[Wolfenden and Yuan](https://doi.org/10.1021/ja802206s) estimate a glucose
decomposition half-life of 96 years in water at 25 °C. Even without
consumption, a single 50-million-year step far exceeds that timescale.
Opening clouds and the optional grace interval are gameplay allowances.
The model makes no estimate of primordial seawater glucose concentration.

##### Dissolved iron and sulfide

The experimental early ocean is ferruginous. Cloud stock represents dissolved
ferrous iron or the total dissolved reduced sulfide pool, including HS⁻.
One dissolved stock unit represents roughly 5 µmol/L, or 5 pmol/µL. Iron
and sulfur in chunks are separate deposits and never enter the dissolved ratio.
New worlds solve the connected abiotic equilibrium before the first census.
Each [biome](../simulation_parameters/microbe_stage/biomes.json) defines mixing and
named `Microbiomes`. Add their gross loads in µM/day and their throughflow rates.
[Global chemistry](../simulation_parameters/microbe_stage/marine_chemistry.json)
defines baseline losses, escape, oxidation, FeS formation and phosphate capture.
[MarineChemistry](../src/general/world_effects/MarineChemistry.cs) uses the same
patch budget for fixed, drifting and abstract sources. The [live distribution](experimental/systems/play_area.md#configuring-dissolved-sources)
uses outlet placement. The [evolutionary partition](experimental/integration_contracts.md#evolutionary-habitat-budgets)
uses the source count to set area. Seed 101 at default
settings opens with 49.68 µM iron in surface water and 382.75 µM iron and
1.36 µM sulfide at the starting vent.

These values are scenario choices. [Johnson et al. (2024)](https://doi.org/10.1073/pnas.2318692121)
modelled plausible Archean seawater with 40–3,000 µmol/L Fe(II) and an upper
bound near 30 µmol/L total sulfide at pH 7. [Kump and Seyfried (2005)](https://www.sciencedirect.com/science/article/pii/S0012821X05002918)
predict iron-rich hydrothermal discharge at low seawater sulfate. These constraints
do not specify a unique ratio or the composition of every water parcel.

1. Settle uptake against opening stocks. Iron respiration requires ambient
   oxygen both for Auto-Evo and in the stage. Light-driven iron metabolism is
   a separate pathway. Gross inputs enter once per representative day.
   Disabling a mineral turns off its source. Chunks keep their separate recovery.
2. Exchange each pair from the same snapshot. Divide the difference by the
   larger neighbour count. Multiply by 0.001 normally, 0.01 on non-ocean
   connections involving estuaries or tide pools, and 0.0001 on vertical
   ocean links within a region (0.0004375 during upwelling).
3. Remove equal amounts of Fe(II) and sulfide as FeS. Multiply the smaller pool
   by Fe(II) / (Fe(II) + 4) in stock units and a contact fraction of 0.12 in
   vents and caves or 0.9 elsewhere. Partial mixing allows fresh plumes to
   coexist with the surrounding water.
4. For oxygen fraction x, oxidation removes a daily fraction
   0.5 × x³ / (x³ + 0.02³). Add throughflow and background loss
   (0.00001/day for iron, 0.03/day for sulfide). Cap losses by the
   stock remaining after FeS. Keep traces for subsequent transport.

World events can add further material. [Mineral balances](evolution_lab.md#dissolved-mineral-accounting)
start after prior uptake and event changes. The [live stage](experimental/integration_contracts.md#a-reference-water-sample)
splits this stock between background water and excess around stable outlets.

Updated densities are part of existing biome saves. Mutation trials, migration
estimates and editor predictions do not modify those densities.

##### Dissolved nitrogen and phosphorus

Use the same dissolved stock unit for total ammonia (NH₃ plus NH₄⁺) and
inorganic phosphate, expressed as P. The conversion from pickup units is
compound-specific. Divide cloud amount times density by 2 for ammonia or
750 for phosphate before comparing dissolved stocks. These factors encode
patch saves. Actual pickup doses use the calibration of each compound.
[Clade flux](experimental/systems/auto_evo.md#clade-flux) caps support by
both daily nutrient budgets. The division estimate also includes the time to
[collect each nutrient](experimental/systems/metabolism.md#nutrient-transport)
at the local concentration, including any feasible ammonia fixation.
Seed 101 starts with 8.24 µM ammonia and 0.163 µM phosphate in surface
water and 49.78 µM and 0.115 µM at the vent.

- [Galloway et al.](https://doi.org/10.1098/rstb.2024.0288) discuss a
  10–100 µM ammonium scenario at pH 6–7 with substantial fixed nitrogen
  inputs. Higher pH favours NH₃ escape. Rock weathering alone can give
  [far lower levels](https://www.geochemicalperspectivesletters.org/article2517/).
  The model includes a 0.5 µM/day vent input and smaller loads from
  coastal runoff, sediments and diffuse sources. [Hydrothermal reduction](https://www.nature.com/articles/s41467-025-65711-1)
  is one plausible mechanism.
- Ammonia loses throughflow plus 0.00001/day. In open surface, coastal,
  estuary and tidepool patches add 0.005 / (1 + 10^(9.45 − pH)) per day. The
  apparent pKa approximates [seawater near 25 °C](https://www.canada.ca/en/health-canada/services/environmental-workplace-health/reports-publications/environmental-contaminants/canadian-environmental-protection-act-1999-priority-substances-list-assessment-report-ammonia-aquatic-environment.html).
  This is a sensitivity to the existing biome pH, which can be more
  alkaline than [early ocean models](https://arxiv.org/abs/1804.00763).
  Neither the exchange frequency nor the vent recovery rate is measured.
- The low-P scenario follows [Archean iron formation estimates](https://academic.oup.com/pnasnexus/article/2/3/pgad025/7031409).
  [Mineral solubility models](https://www.nature.com/articles/s41467-022-32815-x)
  permit much richer waters. [Diffuse vents](experimental/scientific_assumptions.md#vent-water)
  supply 0.00115 µM/day. Phosphate loses 0.000001/day plus throughflow in all
  patches. For fresh ferric production R in µM/day, add a daily
  capture coefficient of 0.0001 × R / (0.005 + R). FeS does not contribute.
- Exchange both nutrients with the same donor limits as iron, including
  during upwelling. Current dilution removes 15% of an affected stock.
  A selected runoff pulse adds a nominal 0.05 µM ammonia or 0.02 µM
  phosphate with event and world modifiers. These are assumed loads
  in receiving water. Solid phosphate deposits remain separate.

##### Fractional population density

Each patch has one standing density per species. Microbes use cells/µL,
counting every colony member. Multicellular populations use organisms/µL.
A local value of 0.02 cells/µL corresponds to one expected cell in 50 µL.
The population stored on a species and in global history is the arithmetic
mean across **all** patches, including unoccupied ones. This gives each
habitat equal weight without estimating ocean volume. Only local densities
enter competition, environmental effects and spawn rates. Spawning uses
group density for colonies because a spawn creates all the members.

The confirmed patch snapshot stays fixed during Auto-Evo. AI births and deaths
change the live community only. Reaching the editor grants no reproduction bonus.
The controlled player's death and patch extinction penalties use a gameplay copy
in the same units. The game reconciles these effects in order against the selected
density before reserving migrants. If the player reaches the editor with no surviving
population anywhere, `RunResults.EnsureIsNotExtinct` retains a small founding population.

Each family splits its opening density before competition. Multiply the
per-cell competitive score by that density once, outside the fitness
exponent. Use the same abundance for uptake, available prey and material
release. The lab records the split as `FoundingDensity` on both parent and
offspring. A zero share denotes complete displacement.

When the renewal calculation converges, allocate its support back to each
lineage according to its own accepted food awards, including partial
iron dependence, phosphorus limitation and shared prey turnover. Use
unrounded energy divided by individual cost. Awarded glucose can add
temporary capacity for that interval. Mineral deposits slow decline
without adding permanent support.

For surviving concentration N and target K, an empty cohort stays empty.
If K exceeds N, add `2N × (K − N) / (2N + K − N)`. If K is smaller,
retain `K + (N − K) × (1 + deposit share) / 4`. The numerical resolution
for local selection and renewal is 10⁻¹² cells/µL. At or below that value
the remaining density is set to zero.

##### Ecological settling

After selection and before registering successors, `HabitatBalance.Refine`
can run up to eight additional rounds of competition. Each round solves the
coupled renewal calculation on temporary stocks. The surviving species then
compete for the same food sources at the new densities, using the provisional
throughput fractions. The first estimate uses the ordinary demographic
step. Later rounds take the midpoint between the old and proposed densities
to damp oscillations. The last diet determines densities before successor
registration. World advancement publishes the support estimate.

Skip extra rounds in patches with a surviving glucose consumer drawing on
the finite pulse or with renewable support at or below the solver's absolute
tolerance of 10⁻¹² cells/µL. They still participate in water transport. This
keeps a one-time food pulse and the initial period of unsupported decline
on the ordinary clock. Stop early after two successive passes with at most
1% change in both support and local composition in every eligible patch.
Composition change is the sum of absolute changes in lineage density divided
by the larger community total. Reaching the pass limit leaves an approximation.

Extra rounds change diet shares and concentration only. The original
food awards determine the provisional recruitment, deaths, withdrawals
and releases. Mutation, catch settlement, organic stocks, chemistry,
migration and geological events each retain their original interval.
An editor prediction without world advancement still uses a single census.

##### Concentration transfers

Wild microbes offer 10% of local density. The destination tests the delivered concentration against its
pre-mutation residents. Require an arrival above 10⁻¹² cells/µL. In clade flux test tolerance,
ATP, energy and nutrient competition separately in each habitat. Any area-weighted support
above numerical resolution allows establishment. Cap the delivered density at that support
and divide by the delivery factor to determine the accepted departure. The fractional miche
comparison still requires support for the entire arrival. On application the donor pays the
smaller of the accepted departure and 10% of its surviving concentration. An extinct source
cannot send anything. The source loses the actual departure, including
any fraction that disperses beyond the receiving habitat. Transfers in
the same interval cannot borrow arrivals to fund another departure.

Natural dispersal uses the directed water delivery factor on arrival. For
example, vent discharge spreads through a much larger area and only 0.001
of the outgoing concentration reaches a neighbouring non-vent sample.
Player-directed transfers deliver the entire outgoing concentration. The
receiving species mixes residents and arrivals. Arrivals compete next turn.

Player-directed migration selects a percentage of the source density.
The current player habitat retains at least 1% when sending a manual migration.
If the destination is still empty after that transfer, moving there takes 10%
of the home density, using another occupied patch if the home population has
died out. When the player has reached the editor despite a predicted global
extinction, the survival safeguard uses the same small founding share as a
minority variant, with a lower bound just above numerical resolution.

Later stages and the variable migration control test a proposed concentration
against the destination's residents. If the full transfer cannot persist,
try the supported concentration again against the same residents. Smaller
groups can lose their competitive share. Only an accepted transfer leaves.

These rates describe net changes during an Auto-Evo interval. The model does
not simulate individual divisions. World advancement applies withdrawals once.

##### Organic matter production

The accepted local selection step estimates material flows even outside
the laboratory. It captures structural mass before registration can
change a parent in place. Use newborn biomass per microbe, counting each member
of a colony once. For multicellular species the predation size factor is a proxy.
Only the last successful competition pass contributes. Split founders enter
with their own assigned cells and unit mass. Migration and mass differences
between parent and offspring designs fall outside this boundary. The lab
records individual contributions before player protection. The world receives
the net release after protection, ready for the next step.

Let N denote opening density after splitting, K food-supported capacity and
H the catch. Apply recruitment or decline to N minus H using the same
formula as above with a zero deposit share. This provisional food balance
determines production and release once, before any renewal refinements.
Track any residue at the numerical resolution separately. Losing a patch
or transferring a founder does not create a corpse.

The supported density is the smallest of K, the provisional closing
density and N minus H. The following fractions are provisional scenarios per
selection step. They are independent of the elapsed geological time.

- Replace 10% of supported cells. Count equal births and deaths even when
  density is stable. Use fractional expectations, with no extra random draws.
- Estimate release from living cells at 2% of supported biomass. Include it in
  gross synthesis required. This is an assumed cost, not a measurement of
  carbon fixation, photosynthetic overflow or energy expenditure.
- Reserve 70% of killed biomass for the predators. Only the remaining 30%
  joins the debris from shortfall and replacement deaths. This split is
  independent of the existing prey energy yield and never pays it again.
- Dissolve 35% of that debris and add the live release. The rest of the debris
  is particulate. Neither fraction says how much is immediately digestible.

When a surviving player population declines, the difficulty setting can
prevent a fraction of its deaths. Use the smaller of the census decline
after settling and the provisional deaths from food shortage. Multiply
by one minus the player Auto-Evo strength. Restore those cells to the
player and subtract their mass from the patch release in the same
35% dissolved and 65% particulate proportions. Never refund a catch,
a founder transfer or a loss due solely to settling. Local extinction
remains final. The separate damping of positive population changes does
not add debris.

For each cohort, opening biomass plus required synthesis equals selected
biomass including protected survivors plus material below threshold,
ingested biomass, net dissolved release and net particulate release. Synthesis includes recruitment, replacement and
live release. This is a structural material balance within one cohort.
The ledger uses relative biomass. Its energy yield is a tuning parameter.
It gives no conversion to glucose concentration or elemental carbon.

##### Persistent organic stocks

Each patch snapshot stores dissolved (DOM) and particulate (POM) organic
material per equal one-microlitre sample. A new patch starts with a finite
25 units of dissolved material and no particles. Older snapshots (versions
1 and 2) have no recorded inventory and load empty. Snapshot version 3
saves both pools, including zeros. Neither pool has a replenishment target.

`ResourceUse.Begin` advances the entire map once per committed population
step. Predictions record releases only in their own results. Empty patches
still exchange and lose material. Perform these operations in order.

1. Debit consumed DOM and hydrolysed POM once using final allocation after
   founder rejection. Mineralise 20% of remaining DOM and 5% of remaining
   POM. Passively dissolve another 15% of remaining POM into DOM.
   Mineralisation represents a terminal sink outside the organic ledger.
   It does not credit ambient compounds or ATP.
2. Exchange dissolved material across each connection. Transfer 25% of
   the positive difference in remaining DOM, divided by the larger of the
   two neighbour counts. Equal concentrations produce no net exchange.
3. Move 30% of the remaining particles to adjacent, deeper layers, split
   equally. A destination must be in the same region and start at or below
   the source layer's bottom. Ignore unknown or zero-depth intervals.
   With no deeper neighbour the particles stay in place.
4. A vent plume can carry both dissolved material and entrained particles
   directly into the water layer immediately above its connected bed. Both
   connections must lie in one region. For each pool, subtract the amount
   already exported from mobile stock, then subtract the receiver's mobile
   concentration. Lift 35% of any positive excess scaled by min(1, D / 100)
   and geological activity. The plume moves material even in a world without
   thermosynthesis. It adds no new migration edge. Observations of
   [microbial production in hydrothermal plumes](https://www.nature.com/articles/s41467-021-26877-6)
   motivate this route. Its transport rate is a modelling assumption.
5. Apply all incoming and outgoing transfers simultaneously. Deposit the
   current local release, producer exudate and shared digestion products
   last. No transferred material moves twice during this step and a cell's
   death cannot support the same selection round.

These percentages are provisional step fractions, independent of real
elapsed time. Sinking POM represents marine snow in Auto-Evo. The
[live stage](experimental/systems/play_area.md#particulate-organic-matter-and-marine-snow)
allocates snow chunks from the same sampled particulate inventory as other
debris. Source populations influence available meshes. Auto-Evo never
counts the chunks as an extra carbon source.

##### Producer exudation

The three existing routes from sunlight, hydrogen sulfide and heat through
glucose retain 90% of captured production. Both the available energy and
the per-cell limit reflect this cost. Substrate saturation still uses
gross concentrations. Following final competition, a net award E from
one of these routes adds E / (9 × 0.96) biomass to this patch's DOM at
the end of the interval. This includes sulfur chunks and clouds. Only
awards count. Aerobic iron oxidation and radiation generate ATP directly in the
current process definitions. They create no exudate. Imported food,
predation, unused flux and failed founders also create none.

Producer exudation is a separate flux from the turnover and leakage estimated
for each cohort. The energy-equivalent yield is a game parameter. No
elemental carbon or atmospheric gas inventory is inferred from it.
[The ocean's labile DOC supply chain](https://aslopubs.onlinelibrary.wiley.com/doi/10.1002/lno.12053)
reviews extracellular release by phytoplankton and its variability.
The fixed release fraction and its application to other energy sources
are modelling assumptions.

##### Bacterial uptake of dissolved organics

Bacteria can allocate 0, 5, 10 or 15 percentage points of their protein
budget to organic transporters. The ancestor and older saves start at zero.
The first step costs 25 MP including 20 MP to acquire transport. Each
further step costs 5 MP. Transporters use membrane space and add their share
to total protein load. A wild lineage can acquire them through the DOM niche
or reduce expression as part of general mutation. Players can set this
allocation in the bacterial editor. The clade model and live stage share
[transporter kinetics and a carbon conversion](experimental/systems/metabolism.md#dissolved-organic-carbon).

Each patch offers half its opening DOM once to all eligible competitors.
For allocation A, transport per second is capped at 28.8 amol C times
exposed area relative to the ancestor times A / (A + 5). Membrane crowding,
absorption and colony contacts modify that area. Multiply by C / (C + 60)
for accessible concentration C in biomass units per µL, adjusted for
light-assisted transport. Convert each six carbon equivalents to one
glucose equivalent. [Clade competition](experimental/systems/auto_evo.md#organic-import)
prices that glucose from local metabolism and shares processing capacity
with imported glucose and private hydrolysate. Historical miche runs
retain their fixed price and 25% processing allowance.

All lineages pay for balanced turnover and leakage at the gross yield
per unit of biomass. For population support, replace the cell's volume-based
transport expense with 0.01 per allocation point per unit of biomass.
The pre-surcharge cost of carriers has a floor of 0.96 per
biomass unit. These prices apply to population energy accounting. For
organic mass use the consumer's glucose per day. Unused substrate stays in the inventory
and is subject to mineralisation and exchange as usual.

In the microbe stage each 42 by 42 water sample represents the patch at
the start of a generation. Half the dissolved inventory is available
locally. A graveyard concentrates 68% of that supply around the deposit,
compared with 32% around a random focus in open water. A delayed pulse
releases the last 35% of the focused share after 9 to 34 seconds. The
rest starts dispersed. Solid vent rock excludes sources. The ordinary
cloud solver moves and dilutes the resulting green chemical signal.
Particle placement concentrates the opening DOM without increasing its total.
[Live contact digestion](experimental/systems/play_area.md#contact-digestion) can
then transfer carbon from individual particles into the cell and the DOM grid.

Each unit/µL contributes 1600 density times area to the cloud grid.
The [sample volume](experimental/integration_contracts.md#a-reference-water-sample)
sets the actual available mass. Live bacteria sample at their centre,
spend 0.01 ATP per second per allocation point per unit of relative volume
on upkeep and store imported carbon as glucose. Full stores stop uptake.
Ordinary reactions use this reserve according to current enzyme activity,
environment and process controls. Cells following gradients use their own
uptake history. A depleted sample cannot be refreshed by swimming back or
reloading. Water that leaves the simulated grid is lost. These local
withdrawals never debit the patch a second time.

##### Extracellular digestion of particles

Bacteria with organic transporters can allocate 5 or 10 percentage points of
protein to extracellular hydrolases. Acquisition costs 20 MP plus 1 MP per
point. Hydrolases add their share to total protein load and cost 0.015 energy
per point per unit of biomass even without particles. Losing all organic transport
also removes the hydrolases. Older genomes begin without hydrolases.

A particle leaf offers at most 40% of the patch's opening POM to competing
decomposers. Each unit hydrolysed returns 65% to the secreting cell for
conversion on the same carbon basis as DOM. The other 35% becomes public DOM
next step. Food from particles and dissolved material shares a single
transport and catabolism limit. For D dissolved units, P particle units
and H percentage points of enzymes, the respective demand factors are
D / (D + 120) and P / (P + 160) × H / (H + 5). Divide each by their sum
when it exceeds one. The score for each source uses its share of the
common throughput. Ordinary competition and handling limits still apply.

[Observations of particle-associated and free-living bacteria](https://pmc.ncbi.nlm.nih.gov/articles/PMC4992077/)
motivate the distinction between extracellular hydrolysis and uptake.
The fractions for access and local capture are experimental balance choices.

Adding both inventories cancels dissolution and the shared fraction of
digestion. World closing mass equals opening mass plus local releases
and producer exudate minus mineralisation, DOM consumption and privately
captured POM. Exchange and sinking cancel across the whole map.
