# Auto-Evo

The laboratory runs the game's Auto-Evo. The [algorithm reference](../../auto_evo.md) covers food
sources, competition and population updates. See [the lab guide](../../evolution_lab.md) for controls,
history fields and restarts. The working question is whether plausible competitors can arise, find
resources and persist under a common set of rules.

## Clade flux

**Implemented on codex/clade-flux.** The [registry](../../../simulation_parameters/common/auto-evo_parameters.json)
enables this path for microbe worlds. The normal game, editor predictions and headless worlds
use the same [population step](../../../src/auto-evo/simulation/CladePopulation.cs).
Set `CladeFlux.Enabled` to false before startup for a miche comparison. No save setting changes.
The remaining sections describe the earlier experiments and comparison path.

1. Generate a [seeded shortlist](#mutation-search) using the opening community.
   Evaluate each [design](../../../src/auto-evo/simulation/CladeBudget.cs)
   at the local average process speeds. Subtract stationary consumption and movement weighted
   by activity or the [inherited foraging strategy](#bacterial-foraging).
   Imported organic food and prey can supply the existing catabolic machinery. Cells need a positive
   ATP surplus and at least 0.5 environmental tolerance by default.
2. Estimate division time as the mean of three waits. ATP demand is four game ATP units per unit of
   combined ammonia and phosphate growth cost. Divide each nutrient cost by its
   [transport rate](metabolism.md#nutrient-transport) at the habitat concentration, adding feasible
   fixation to the ammonia rate. Clade mutations can tune ammonia or phosphate independently
   or try a transporter combination. Glucose, iron and sulfide retain their own uptake curves.
   This estimates sustained exposure within the habitat. Individual
   trips between clouds are a live-stage effect. No access to a required compound gives zero
   fitness. The reciprocal of the mean sets the potential growth rate. For bacterial
   primary producers, scale it by the time [reserves](#local-metabolism-and-reserves) can
   fund maintenance.
   The [daily budget](population_and_ecology.md) still limits the number of supported cells.
3. For a small change, weight each change in [selection rate](#predation-and-selection)
   by habitat area times the parent's local opening density. Sum across the parent's range.
   Reject loss of viability or a previously
   used primary route in any occupied sample. Apply the best improvement under the same ID.
   The player retains control of their design. A candidate may split at two divergence points.
   Changing form, membrane, system types,
   organic transport capability or hydrolase capability scores one per change. Gaining a qualifying
   ecological niche adds one point to a structural change. Colony onset or loss and bacterial status
   changes score two.
   Continuous size, expression or yield adjustments alone score zero. The
   [protein search](../../auto_evo.md#protein-mutations) tests individual editor levels and
   traces ATP supply through intermediates such as glucose when repairing a deficit.
4. Evaluate [ecological niches](#ecological-niches) for residents and potential founders within each
   habitat. Rank by local selection rate times the largest local vacancy score. Allow one founder per patch
   per turn, with a 5% chance to consider already filled niches.
   The parent donates up to one cell/µL or a quarter of its
   opening density. Existing lineages can exceed the target.
5. Re-evaluate every accepted design in each physical habitat and any remaining background.
   [Allocate](../../../src/auto-evo/simulation/CladeCommunity.cs) each usable input by local reproductive rate,
   independently of opening density. A mixed clade splits its share of a shared input among its routes
   by their local process rates. Each route takes the smaller of its energy and donor limits.
   Sum independent contributions, then cap the total once by the clade's own ammonia and phosphate
   shares. Existing finite stocks, DOM, POM and prey retain their uptake and handling limits.
   Prey exposure is bounded by the opening cohort and its support before hunting. Charge only the
   realised fraction of each award. A lethal strike can leave [unclaimed debris](#contractile-injector).
6. [Combine](../../../src/auto-evo/simulation/CladeCensus.cs) the densities after catches by
   area before player difficulty and migration. Recheck the selected founder against its original
   habitat and role. Repeat allocation if a rejected founder returns its opening cells to the parent.
   Retain fractional populations above 1e-12 cells/µL. Dispersal still screens arrivals against
   the destination's opening community. A migrant competes for its share on the next turn.

### Bacterial foraging

The clade search can specialise [nutrient transport](metabolism.md#nutrient-transport)
for ammonia and phosphate independently. Division depends on energy and nutrient
supply. Organic uptake and hydrolases compete with all installed systems for
[protein capacity](metabolism.md#nutrient-transport). Crowding reduces metabolic
throughput only above capacity. Neither growth nor general uptake has a separate
allocation or mutation.

[Mutation plans](../../../simulation_parameters/common/evolutionary_strategies.json) offer the
policies from the [tide pool trials](metabolism.md#photoferrotrophy-in-tide-pools) across diets.
`ChangeForaging` changes behaviour or adjusts a single nutrient by one level.
`AmmoniaCaptureStep` and `PhosphateCaptureStep` each have a +1 and a −1 proposal at
weight 0.75. Each costs 5 MP and leaves the inherited behaviour and activity unchanged.
Reject steps outside 0–3. The morphology search can also offer these steps in clade
dynamics. Both use the same membrane cost and concentration response as the editor
and live cells. Apply the rate to each background or plume encounter before averaging.
The [photoferrotroph niche](../../../simulation_parameters/common/ecological_niches.json)
can propose drifting together with acquisition of the pathway, retaining the parent's capture levels.
Swimming proposals can acquire a flagellum and, for directed swimming, a chemoreceptor under
the normal discovery and MP rules. An existing stroke can also propel a cell.
An explicit `FollowSignal`, `Depletion` or `Hybrid` proposal raises activity to the
swimming threshold of 40 if needed, even when reactivating the same inherited policy.
It costs no extra MP. The complete candidate must be able to use the requested policy
and compete under the usual fitness rules. Drift, generalist and transporter-only
proposals preserve activity. See the [paired trials](../experiments/established_findings.md#swimming-and-activity)
and [proposed tests](../experiments/outstanding_hypotheses.md#swimming-and-activity).
`TuneReceptor` uses the receptor's upgrade keys and prices in
[organelles.json](../../../simulation_parameters/microbe_stage/organelles.json).
`none` restores phosphate sensing. Behaviour alone adds no divergence points.

The universal `AdjustActivity` proposal can raise or lower activity by up to 150 in
one draw, with equal probability in the interior and only inward moves at 0 or 400.
The shared behaviour mutation clamps the result and ignores changes smaller than one.
The separate `ReduceActivity` steps in ATP repairs and niche plans still only lower it.
Below 40, specialised swimmers drift. With propulsion and the required receptor, a
lineage can resume its inherited policy by crossing back to 40 or above. The same
fitness comparison applies in either direction.

| Inherited policy | Routine behaviour in the live stage |
| --- | --- |
| Generalist | Keep ordinary AI roaming and receptor steering. This is the starting policy. |
| Drift | Coast with the water. This can also repair an ATP deficit. |
| FollowSignal | Swim towards a richer reading while the sensed nutrient is still needed. |
| Depletion | Leave when a required nutrient falls below 10% of background. Use a receptor if available. Settle at 30%. |
| Hybrid | Also approach before depletion below 50% if the gain is at least 20% of background. |

The [live controller](../../../src/microbe_stage/BacterialForaging.cs) checks division costs,
storage and ATP. After 45 seconds of relocation, review recent growth, health, ATP and useful cues
every five seconds. Stop at 120 seconds or on a failed review. Wait for recovery before restarting.
Threats, commands, hunting and the usual habitat boundaries retain priority.

The [population estimate](../../../src/auto-evo/simulation/ForagingEstimate.cs) applies the
same saturating membrane rates to two parts of each habitat. The [water sample](../../../src/auto-evo/simulation/NutrientField.cs)
splits the opening inventory between diffuse water and live discharge sites. The excess
is concentrated into the area covered by each plume, preserving the habitat mean. A
receptor can reach beyond that area by its live range. The estimate caps this extra area
at the portion of habitat outside plumes.

Estimate competing cells from the [spawning census](play_area.md#spawning-from-a-local-census).
Use the confirmed opening density for each design and the same population shares and group
sizes as live spawning. A split inherits its parent's distribution. A lineage without
local observations starts uniformly. Settlement and mutation opportunities still use
the evolutionary area of each habitat.

For uptake, a 95 × 95 water sample can straddle several habitats. In the absence of
a live map, [estimate the overlap](../../../src/auto-evo/simulation/HabitatResources.cs)
from nominal outlet footprints. For habitat i with mapped fraction aᵢ, reserve a fraction
rᵢ of its sample equal to one outlet's area divided by the sample area, capped at one.
Open water reserves zero. Mix the rest in proportion to aⱼ × (1 − rⱼ) across all habitats.
Split a shared chimney field by source counts. Averaging this exposure over mapped area
recovers the patch census. It omits terrain, clearance, entity limits and subsequent
movement or births. A whole-patch reference score uses the uniform patch mean.

For the [opening state](../integration_contracts.md#a-reference-water-sample), use the
same local census as for current competition. Model a previous visit independently of
current arrivals. Exclude the focal cell's extra demand from that earlier period.

For ammonia and phosphate, sum one division cost per resident times its estimated density
in cells/µL. A focal cell also draws on one live sample even if it has no neighbours.
Average uptake, shortages and cues over Poisson arrivals at the expected group count.
Each group carries the mean demand per group across residents, including colony members.
Evaluate counts 0–11 separately and the remaining tail at its conditional mean demand.
This bounds scoring time without a population cap or extra random draws.
Reduce the focal cell's external nitrogen requirement by feasible fixation. Use µM for both stock and
combined demand. Approximate residence time by an exponential distribution with mean
half a division. Evaluate visited and untouched samples separately. For opening
concentration `B`, full background `C` and positive draw `D`, the chance of reaching
fraction `f` or less of the full supply is `exp(-2 max(0, B − f C) / D)`. Empty
samples give no transport. Estimate uptake elsewhere at the mean remaining concentration
of nonempty samples. Plumes are continuously supplied.

Drifters sample both parts in proportion to area. A follower can detect a plume nearby
or a rise across a water sample boundary. Weight the latter by the area within sensing
range of an edge and the chance that the rise clears both live receptor thresholds.
Compare each possible destination before averaging. A rare fresh neighbour can give
a large signal even when the average difference is small. For immediate signal
following, weight the uptake gain at each reachable concentration by the chance
of detecting that destination once. Incidental uptake of the other solute uses
the average incoming water.

Search frequency depends on the worse local shortage. For each required solute,
value a depletion search against uptake **while that solute is low**. The exponential
residence model lets us reuse the same uptake calculation starting at the departure
threshold, or at the opening stock if already lower. Compare this with expected
uptake in incoming water, including the possibility of a previous visit. Weight the
difference by the shortage probability once. Earlier hybrid moves and searches for
the other solute can recover the remaining loss. Only the receptor target gets directed
access to a plume. Ordinary roaming depends on activity.

This calculation uses patch chemistry, the opening census and the cell design.
It requires no live spawns, elapsed play time or recorded searches.

[CladeFlux.Foraging](../../../simulation_parameters/common/auto-evo_parameters.json) holds
the live thresholds and provisional duty and recovery coefficients. Charge movement ATP
according to the frequency of the relevant cue or shortage, retaining a minimum for
active hunting. For ammonia and phosphate, estimate the growth wait from one encounter.
Follow the dissolved inputs to energy and carbon production through consecutive intervals.

The calculation never supplies a missing nutrient or withdraws stock between turns.
The population step still compares viable designs across occupied habitats and applies
shared limits.

The [paired lab comparison](../experiments/established_findings.md#nutrient-encounters-in-auto-evo)
tracks strategy changes, equipment and density through G20 in 36 worlds, with nine
ordinary starts through G30.

For live comparisons, [ForagingTrial](../../../test/experimental_scenes/ForagingTrial.cs)
configures the player and the contest references before the first spawn or forecast.
Use its inherited strategy for scripted movement and check the effective strategy after
each editor return. The two equipment controls retain Generalist. Wild descendants
can change strategy, equipment and activity through the usual mutations. See the
[matched trials](../experiments/established_findings.md#matching-inherited-foraging-strategies).

### Local metabolism and reserves

For bacteria with primary energy routes, [local metabolism](../../../src/auto-evo/simulation/LocalMetabolism.cs)
follows one daughter for three light cycles, starting at noon. Sample each cycle at
24 midpoints. Use the world's day length and the live sunlight curve relative to its
average. Constant illumination stays constant with the cycle disabled.

[CladeBudget.Route](../../../src/auto-evo/simulation/CladeBudget.cs) reads the active
[recipes](../../../simulation_parameters/microbe_stage/bio_processes.json) once for both
the forecast and the allocation. Use the expressed speed, environmental modifiers and
yield variant. A route makes glucose or supplies ATP directly. Its molecular input from
[habitat water](../../../src/auto-evo/simulation/HabitatResources.cs) identifies its donor.
The current ledger supports one dissolved donor per reaction and multiple routes per cell.
Light, heat and radiation are identified by the physical quantity in the compound registry.
A light pump alone cannot supply biomass.

All reactions using the same donor share one finite background and plume sample, one
uptake limit and one intracellular store. For absorbable substrates convert the reaction
demand to bag units and apply the same [transport curve](metabolism.md#nutrient-transport)
and storage capacity as in play. For a dissolved environmental requirement such as
hydrogen, use the molecular demand in amol directly. Ambient gases such as oxygen and
CO₂ remain environmental speed controls. Growth quotas enter through the existing
ammonia and phosphate waits. Glucose clouds, deposits, organic food and prey keep
their separate community awards.

Apply the same estimated neighbouring cells to each donor's mean demand. Recharge with diffuse
inputs, imports and focused inflow using `CladeFlux.SecondsPerDay`. Swimming exchanges
a fraction of the water based on speed, thrust, duty and sample width. Initial and
incoming water use the mean remaining background after earlier visits, retaining
the plume excess. Renewal can refill the sample to its full supply.
A cue for one compound gives no direction to another.

Start with the bacterial glucose reserve, empty substrate buffers and no ATP. Direct
ATP and glucose production share the cell's available storage. Burn enough glucose
to meet outstanding maintenance and refill ATP at the expressed catabolic yield.
Advance the existing division clock by the fraction of maintenance paid. It already
prices construction. Halve all stores at division and retain the local water. Limit
each donor's competing routes by the shared supply and transport fraction.

Each candidate and habitat starts afresh. The forecast never stores reserves on a species
or debits a patch. It approximates swimming and competition without individual paths,
advection or lethal damage. The [earlier division controls](../experiments/established_findings.md#persistent-iron-and-energy-reserves)
explain why neighbour density stays fixed during the forecast.

### Organic import

The clade model divides accessible biomass among eligible consumers by local reproductive
rate, capped by opening density and [transporter flux](metabolism.md#dissolved-organic-carbon).
Hydrolases and dissolved food share transporter capacity. At most half of opening DOM and
40% of opening particles can be used. Only 65% of a hydrolysis award enters the cell.
The remainder joins public DOM next step.

Use the [same daily glucose requirement as injector feeding](#feeding-at-a-corpse-cloud).
For each consumer calculate glucose for maintenance, movement, reassembly and replacement
plus replacement structural carbon. Divide captured glucose by this cost to get support.
The projection can support more than one cell per opening cell if catabolic throughput and
storage permit it. Limit the day's total to glucose burn plus storage, including glycogen.

Free glucose retains its existing cloud energy and depletion scale. For mixed diets,
divide cloud support by its maximum support per population step and organic support by
its maximum per day. If their combined demand exceeds the opening cohort's catabolic
capacity, scale all three claims proportionally before exposing prey. Metabolic injector
meals use the remaining capacity. Only the nutrient-funded fraction of each organic
claim reaches the patch ledger. Sum gross mass across habitats and charge each stock once.

### Editor forecast

On `codex/clade-flux`, predictions retain the edited lineage's final energy, ammonia and
phosphate limits in cells/µL. Energy includes all primary routes and food before nutrient caps.
The [chart](../../../src/microbe_stage/editor/CladePredictionChart.cs) shows the same funded
source shares as the food chain. Division time is the reciprocal of the mean fitness weighted
by supported cells. Each bar shows the area-weighted limit. Highlight every resource that
binds in a productive habitat. Combining limits can overestimate actual support when
different resources bind in different habitats.
A failed viability check replaces the bars with its cause. The headline uses the final patch
density after catches and player adjustments. The world mean uses the mapped patch count
including empty patches, independently of whether a run built miche trees.

The forecast uses average patch light for the edited phenotype. The editor's current,
day and night ATP readings can differ from that budget. A working rhodopsin pump
contributes ATP to maintenance and division. Only a light-driven process that fixes
carbon can earn a primary sunlight share. With surplus pump ATP, no primary route
and no usable food award, the forecast reports **No carbon for growth**. A cell
that cannot cover maintenance still gets the ATP warning. If it wins energy but
gets no nutrient supply, the forecast identifies the missing nutrient.

## Patch resources

**Microbiomes M3.** The [habitat partition](../integration_contracts.md#evolutionary-habitat-budgets)
precedes the final water solve. Check every resident independently in detached local conditions
even when it fails in the background. Apply the existing environmental tolerance threshold and
ATP and nutrient checks. Each sample's pH contributes to ion leakage through the bacterium's
[inherited pH preference](metabolism.md#cellular-maintenance). In CM2B.3 the sample's
temperature modifies that leak according to the effective temperature range. The same
calculation prices both the resident and candidate, including tolerance and membrane
mutations. Temperature retains its independent effects on process speed and health.
A viable local user participates
in the connected patch supply. During phosphate refinement, sum fixed local demand by area and
weight each proportional share by area times local enrichment. Publish the final allocations in
`ResourceUse.Habitats`.

**Microbiomes M4.** Use the same partition and opening densities for mutation search, in-place
adaptation, vacancy selection, splits, migration and discovery trials. The provisional water
budget includes first-user access. Rebuild affected communities and refresh provisional water
after in-place replacements. A detached habitat is never a map destination or a permanent
lineage ID. The patch owns the search limits, accepted population and withdrawals.

[PatchResources](../../../src/auto-evo/simulation/PatchResources.cs) enumerates accessible
source types directly from the opening patch and the current run's treatment switches. Resident
budgets, proposed designs, editor replacements and the isolated patch survey use this list.
The survey evaluates the other patches for water exchange even when reporting only one patch.
Normal clade turns and editor predictions skip miche generation entirely. The comparison
path and later stages retain their miche logic.

- Keep glucose, dissolved and particulate organics, iron and sulfur minerals, dissolved donors,
  radiation, light and thermal energy distinct. Respiratory iron needs oxygen. The molecular
  iron pool remains available for photoferrotrophy without oxygen. The water solver supplies
  ammonia, phosphate and donor fluxes for the active community on each pass.
- Reuse the existing source definitions, uptake and handling equations. The food checks require
  finite positive scores for survival and the relevant conversion steps. Reproductive fitness
  sets the weight. Cache design-specific foraging and hunting eligibility within a patch budget.
  Recalculate attacks against the actual split and keep exposure separate from opening density.
- Include endosymbiosis during an active host relationship. Add prey last, only when the patch
  has multiple supported species. Resolve replacement designs for predators and prey, then
  freeze exposure after other food awards so catches cannot fund further catches.
- [Pili](cellular_biology.md#inherited-bacterial-pili) never contribute an attack.
  [Encrustation](#pilus-use) protects against damaging toxins and injector strikes.
  A hunter can engulf and digest prey, use toxins or strike with an injector.
  A [peptidoglycan wall](cellular_biology.md#peptidoglycan-wall) rules out whole prey and
  whole chunks at any thickness. Toxin attacks and uptake of leaked compounds still work.
  In a mixed body plan only unwalled cells contribute to engulfment.
- Preserve source numbering for lab comparisons. Tree-free runs report a null `HoldsNiche`
  and an empty patch `Niches` array. Use `CladeFlux.Niches` for ecological roles.

## Predation and selection

Clade flux freezes each target at the smaller of its local opening density and
support from sources other than prey. Include trial cohorts and founders, preserving
the split of the parent. Use this entire stock for both handling and depletion.
Exclude same-ID attacks. Both directions of a pair can attack. The older miche
comparison uses post-split opening density and keeps its one-way preference.

For each target of biomass A, sum ordinary opening handling demand and the
biomass of expected lethal strikes into D. The initial fractional loss rate
is `r = D / A`. With a single ordinary target, integrate the handling response
over a day as biomass declines. The removed fraction f satisfies
`P f − 312.5 ln(1 − f) = (P + 312.5) r`, where P is the opening accessible
biomass. For one target P equals A. Zero demand gives zero catch.

For mixed diets, keep the opening allocation of effort between targets.
Approximate P by the mean accessible biomass of the hunters, weighted
by their opening demands on this target. Each lethal injection contributes
its demand with a pool of zero because shots already share a firing cycle.
For injectors alone this gives `f = 1 − exp(−r)`. This approximation avoids
reassigning time according to which prey happens to be visited first.
See the [forecast replay](../experiments/established_findings.md#continuous-prey-depletion).

Scale every demand by `f / r`. Share the ordinary portion using the usual
capped competition. A lethal strike belongs to the attacker that made it.
Apply nutrient limits once across each diet. The ordinary catch shrinks to the
amount used. All lethal injections count towards deaths, including unrecovered kills.
The [lab](../../evolution_lab.md#predation-accounting) reports both quantities.

For ordinary attacks the handling limit contains `attack / (attack + 0.5)`
before the shared exposure calculation. In the [original comparison](../experiments/established_findings.md#engulfment-encounters-and-handling)
even incidental catches retained 98.15% of maximum handling. The
[revised score](../experiments/established_findings.md#predation-after-motility-calibration)
changes the engulfment contribution before combining it with damaging toxins.
Selection and resource allocation use the same formula with the
[movement budget](#movement-during-predation) available in each sample.

1. Estimate swimming speed on each side using the existing thrust and mass.
   Allow a sprint fraction of `surplus / (surplus + strain)` for positive ATP
   surplus, zero otherwise. Blend this with [crawl speed](#pilus-use).
   Let S be the hunter's search speed. For the final approach H multiply
   swimming thrust by the live engulf-mode factor 0.588 before blending.
   Pilus movement receives neither a sprint bonus nor this penalty. Scale
   search, approach and escape by each participant's funded share of thrust.
2. For prey movement P multiply the blended speed by `a + (1 − a) f`.
   Here a is the square root of relative activity and f is relative fear
   times one minus relative aggression. A wandering cell can leave the
   path even before it decides to flee.
3. Directed pursuit uses `S⁴ / (S⁴ + 0.25⁴)` for search and
   `(H / (H + P))⁴` for contact. Zero approach gives zero directed contact.
   Average contact with and without slowing by the fraction of affected prey.
   Keep the turning, cilia, activity, focus and prey behaviour modifiers.
4. Add incidental contact at 0.00002 times hunter size and the existing
   cilia, turning and behaviour factors. Scale the sum by 8 and apply
   digestion and prey defences. These coefficients and powers are provisional
   choices to reproduce the steep contrast in the seafloor observations.
   The subsequent depletion change retains this score and the handling capacity.

With [replenished prey](../experiments/established_findings.md#replenished-prey)
the same locomotion differences persisted over repeated meals. Storage
blocked the smaller swimming hunters at lower prey densities than the
larger ones. The live arena replaced prey at ingestion. The historical
Auto-Evo comparison shared a quarter of supported prey among all hunters.
Its deaths per hunter fell faster with hunter density.

In [one-day depletion trials](../experiments/established_findings.md#prey-depletion)
sharing a finite prey population strengthened the live effect of hunter
density. Without replacement, large single-flagellum hunters still took
more than a quarter of the original passive prey at every tested density
combination. Other motor pairs could fall well below the forecast. These
are controlled arena measurements. Applying a single multiplier to all
hunters would miss the dependence on pursuit and escape.

Water currents affect [colony foraging costs](../../../src/auto-evo/selection_pressure/GeneralAvoidPredationSelectionPressure.cs)
through shear. For solitary hunters the accidental engulfment term and
the injector's baseline encounter rate allow incidental contact. Neither
reads local flow. The [current comparison](../experiments/established_findings.md#currents-and-engulfment)
distinguishes path length from progress toward a target.

For shortlisting and in-place adaptation, compare the proposed design at the parent's
opening density against the same opponents. In a supported habitat multiply its division
rate by the fraction of supported cells surviving predation and by
`1 + realised prey support / max(opening, capacity)`. This bounds the food benefit
and discounts a prey-only diet that fails to sustain the opening cohort. A trial with
no survivors cannot replace a supported resident. Skip the extra allocation when the
changed pairs have no attacks or hunting returns. Founders use their minority cohort.
Discovery and migration trials return support after losses. Trial deaths and awards
stay private. Resource shares use the pre-catch reproductive rate. The final
division clock uses the realised diet.

### Nutrients from prey

Use the [same growth recipe](population_and_ecology.md#resource-flow) for both
ordinary prey and lethal injections. Freeze all claims before applying nutrients.
For one element let E be the density supported by all energy awards, W the
water share in pmol/µL/day, q the daily quota per cell after fixation, I the
collected injector yield, and O the ordinary yield at full use.
For density C, feeding supplies `I + O × C / E`. The ordinary term shrinks along
with actual kills. For E above zero and q above O/E the limit is
`(W + I) / (q − O/E)`. Otherwise the element cannot limit a positive E.
Take the minimum of E and both element limits. Cap intake at q × C and charge
the rest to water. Phosphate refinement uses this residual demand too.

For each element convert the used material back to game units per second and
divide it across the larger of the opening and supported populations. Add this
rate to the corresponding uptake for division. Keep the powered fraction and
the existing prey energy multiplier. A potential hunter lacking an ambient
route can bid at daily turnover for that missing element. It has zero water
share there and must obtain the material in the actual allocation. The predator
role still uses the energy threshold. The [lab](../../evolution_lab.md#matched-prey-recovery)
measures dependence on prey nutrients separately.

### Movement during predation

The [movement budget](../../../src/auto-evo/simulation/PredationMovement.cs)
uses ATP per cell per second. Subtract stationary costs from local production
first. The desired movement bill is the surface-adjusted propulsion cost
times the [foraging duty](#bacterial-foraging), which already includes
hunting effort. Pair scores outside a community use relative activity
when there is no local nutrient sample.

After paying for expected injector reassembly, spend up to the requested
movement bill from what remains. Multiply the existing pursuit and escape
speeds independently by paid divided by requested movement, following
the proportional thrust in `MovementComponent.PowerMotors`. Zero movement
cost needs no extra multiplier. Keep the existing activity, attachment,
engulf-mode and sprint terms. The movement limit applies to crawling as
well as swimming. The food search score and nutrient collection policy
stay unchanged.

The [injector schedule](#contractile-injector) first estimates contacts
using all ATP left after stationary costs. If shots displace movement,
recalculate at the lower motor power until the two costs fit together.
When each side has an injector, use the target's opening movement budget
before its own shots so the census order cannot decide the outcome.
The forecast averages over a day and does not repeatedly spend the
starting ATP store. See the [paired replay](../experiments/established_findings.md#atp-limited-pursuit-and-escape).

An opening carrier that can pay for strikes from local production can
remove supported prey even if throttling leaves no ATP for growth. In
that case count the deaths as unrecovered. The carrier gets no share
of food, nutrients or reproductive support. A potential meal alone cannot
fund such a strike. Keep the deficit at *requested* duty in `NetATP` so
ATP repair mutations can still distinguish two unaffordable designs.
All cells with a positive surplus pay their full movement and reassembly
costs in support, reserves and donor demand.

## Contractile Injector

**P4.** Wild bacteria can acquire the [injector](cellular_biology.md#contractile-injector)
as starting equipment through an ordinary system proposal or local transfer.
`AutoEvoCanDevelop` enables these bacterial proposals. Unrestricted organelle placement
stays off. A new carrier pays 30 MP and starts with one front site and zero upgrades.
The ancestral cell still starts without an injector.

The [predator strategies](../../../simulation_parameters/common/ecological_niches.json)
include installation alone, installation with one paid increase in organic transport,
and `AdjustInjector`. Each has weight one within the role. The two-step plan requires
both changes to fit in the same MP budget. It can meet the ordinary split threshold
when both capabilities are new. A carrier can tune penetration, payload or reassembly
by one editor level, trying the opposite direction if the first fails. Tuning
preserves the inherited arrangement. The usual shortlist, competition, niche
and split rules still apply. There is no reserved founder or guaranteed prey award.
Wall thickness and pilus proposals retain their existing weights. In the
[paired wild starts](../experiments/established_findings.md#wild-injectors),
carriers were common and sustained predator diets were rare.

**P5 diagnostic.** The [frozen checkpoint replay](../../evolution_lab.md#frozen-injector-replays)
compares a working system, a silent system and removal under identical opponents.
It also tests whether ordinary search offers removal and whether the adaptation
rules would accept it. The [results](../experiments/established_findings.md#injector-recovery-and-persistence)
leave acquisition, damage, recovery and selection rules unchanged.

**P6 lab controls.** [Matched removal and split trials](../../evolution_lab.md#matched-removal-and-split-trials)
can append one pure injector removal per wild carrier and independently let
unsuccessful niche candidates compete in place. [CladeAdaptations](../../../src/auto-evo/simulation/CladeAdaptations.cs)
holds the opening scores until founder settlement. A retry must beat the best
ordinary improvement and preserve every viable habitat and resource route.
Structural divergence alone still excludes replacement. Recheck the joint
allocation after a late change and publish once. Neither switch is on in normal play.
See the [paired results](../experiments/established_findings.md#injector-removal-and-failed-splits).

[InjectorHunt](../../../src/auto-evo/simulation/InjectorHunt.cs)
uses the live damage, penetration and reassembly rules. The AI passes over impenetrable
targets. The forecast has no player input and uses this same policy for the player.
Count whole strikes against one member's structural HP before averaging attached and
free encounters. Count arrivals as groups and casualties as cells.

**CM2B.3 diagnostic.** In the seed 101 vent armour comparison, both contestants prefer
pH 8.5 and inherit the founder's temperature range. With 500 prey and 500 armed neighbours
spread over the patch, the thicker wall lost the replacement trial. The accepted prey
lost about 0.3 cells/µL. The wall won when both cohorts concentrated at alkaline vents
or the armed neighbour reached 1,000 in mixed water. These are controlled comparisons.
The density at which protection pays across other patches and seeds remains open.

The [search replay](../experiments/established_findings.md#injector-search-after-separation-and-bank-turns)
uses the following provisional model. Multiply [predation speeds](#pilus-use)
by the square root of relative activity and the [funded fraction](#movement-during-predation)
of propulsion. Behaviour values below are fractions of their maxima.
Use the same `WaterCurrents.Speed` as the [live current system](../../../src/microbe_stage/systems/FluidCurrentsSystem.cs).
Divide by the seafloor reference of 1.5 for flow F. Auto-Evo has no local
current vectors. The [six-biome comparison](../experiments/established_findings.md#injector-current-strength-across-biomes)
found that scaling helps with crawlers but the previous forecast
overestimated first hits in strong currents and missed many returns
to wounded swimmers.

1. For hunter speed H, pursuit is `aggression × H² / (H² + 0.25²)`.
   Front alignment is `0.2 + 0.5 × pursuit + 0.2 × focus`. Reduce this
   by 75% while attached because the anchor fixes the direction of the port.
   Then include the coverage of additional sites. Use drift D of six
   world units/s in swimming score units. Escape E is prey speed times
   `0.75 + fear`.
2. Allow one opening opportunity per day, shared in proportion to eligible
   group abundance. Start with the AI's search radius R of
   `sqrt(2500 × aggression)` and a 95 × 95 sample. The chance of at least
   one eligible group is `1 − exp(−λ)` for the expected number λ inside
   the disc, assuming random positions. Multiply by approach probability
   B of `H² / (H² + D²)` with the same attachment penalty as alignment.
   Include new water covered during the first 20 seconds or the day length
   if shorter. Advance at H times the square root of focus for this time,
   converting to world units. Limit distance to 95, multiply by
   `min(1, 0.25 / H)²` for time to detect and turn, then divide by
   `1 + 0.2 × F` for reduced closing progress. No movement gives zero advance.
3. For sustained search, use `(0.15 + 1.5 × pursuit) × coverage / 10`
   per group per second. Above the reference speed of 0.25 shorten time in
   range by multiplying by `0.25 / H`, retaining the incidental floor of
   `0.15 × coverage / 10`. To avoid double counting, subtract this rate
   times the opening seconds divided by B from the newly swept fraction
   `2 × R × advance / 95²`. Only positive excess adds to λ, scaled by the
   expected number of groups in the sample. If just one cell is anchored,
   multiply the extra opening probability by `R / (R + drift distance)`
   using six world units/s times F over those seconds.
   For both phases, multiply by the chance to close `c = (H + D) / (H + D + E)`
   and then to intercept `a = A / (A + E²)`. Here
   `A = (H² + D²) × (1 + extra)`, using the same additional site weight
   as for port coverage. A second port can help aim at crossing prey.
   When a free hunter approaches an anchored target above the seafloor
   reference (F > 1), multiply both initial and ongoing contacts by
   `(H² × focus + D²) / (H² × focus + D² × F²)`. This estimates the
   chance to close after detection under extra drift. Apply it to the
   attached fraction before averaging kills, shots and time. Search
   effort itself stays the same.

   On the opening approach of a free hunter to an anchor, a broad
   current can keep pushing in the same direction. Estimate persistent
   drift as `V = D × max(0, F − 1) × clamp(1 − InverseScale / 0.5, 0, 1)`.
   For positive V retain fraction `u / (u + V)`, where `u = H × sqrt(focus)`.
   The [seafloor amplitude series](../experiments/established_findings.md#crawler-pursuit-in-strong-currents-and-tidepools)
   supplies the reference spatial scale of 0.5. This is a proxy for
   persistence. The forecast has no positions or local flow history.

   When [tidepool banks](environmental_graphics.md#tide-pool-maze) are
   active, use a typical channel width of 32 world units. Estimate
   confinement as `b = (1 − 32 / 95) × min(1, distance / 32)`, using
   the opening travel distance at u in world units. A missed approach
   can lead to another opportunity with probability b. For each prey
   posture, replace opening probability p by `p / (1 − b × (1 − p))`
   before weighting by group and posture share. This bounds the total
   at one selection. A replacement background removes the banks.

   [Late first hits](../experiments/established_findings.md#sustained-injector-search)
   suggest two corrections to ordinary encounters. Apply them after the
   opening calculation, preserving its overlap deduction. Weight kills,
   shots and occupied seconds together on the shared clock.

   - Outside tidepools, convert V to world units/s and multiply by the
     opening window to estimate relative displacement x. If exactly one
     cell is anchored, retain `47.5 / (47.5 + x)` of ordinary encounters,
     using the distance from sample centre to edge. Two anchors retain
     all encounters. For two free cells multiply x by `s / (1 + s)`
     first. Use the [colony shear estimate](../../../src/auto-evo/selection_pressure/GeneralAvoidPredationSelectionPressure.cs)
     `s = clamp(Speed × InverseScale × sqrt(Chaoticness), 0, 3)`.
     Average over hunter attachment separately for each prey posture.
   - In a tidepool with banks, two free swimmers can meet again after a
     missed pass. Require swimming motors or a propulsive body stroke
     on each side. Use the smaller of the two confinement estimates,
     taking the prey's funded travel distance before the fear adjustment.
     For this shared confinement b and single-pass success probability
     `p = coverage × c × a`, multiply ordinary encounters by
     `1 / (1 − b × (1 − p))`. This bounds successful encounters by the
     number of opportunities before alignment and pursuit. A crawler
     gets no extra passes even during a temporary release.
4. Fast approaches shorten uninterrupted contact. Use mean duration
   `t = (2 + 6 × focus + 4 × pursuit) × c / (1 + H / 0.25)` seconds.
   For firing interval d and funded fraction P, assume the chance to hold
   is `exp(−d / (t × P²))`. Following and turning both require power.
   After separation use the distance L gained at positive speed advantage
   times the square root of focus in one standard 2.5 s cycle. For a
   [typical gap](../experiments/established_findings.md#following-a-wounded-target)
   of 2.6 world units, use `L / (L + U)` for the chance to return.
   The model splits uncertainty equally between steering and flow,
   giving `U = 2.6 × (1 + F) / 2`. Allow
   another chance on the remaining fraction if the prey slows during a
   crossing, weighted by its unfunded fraction, interception a and
   `min(1, E / max(H, D))`. Call this crossing probability q.
   Returning requires movement and focus.
5. [InjectorEncounter](../../../src/auto-evo/simulation/InjectorEncounter.cs)
   divides returns into prompt and delayed. For time T to cover the gap
   at H times the square root of focus, the prompt fraction is
   `P² × min(1, d / T) / (1 + X × (1 − P))`. Here X is F times
   the probability of just one cell being anchored, evaluated separately
   for free and attached prey. A delayed return adds `T + 2.5 / P` seconds.
   After a prompt follow-up, including a held contact, move fraction P
   of the next delayed returns to prompt returns. After a delayed hit,
   discount only the next reacquisition by `(L + 2.6) / (L + 2.6 + drift)`,
   where drift is six world units/s times X times the extra delay.
   Continuous contact needs no reacquisition. Keep separate probabilities
   for these two histories even if their remaining wounds are identical.
   If both are free and prey propulsion is underfunded, allow more chances
   to intercept on paths that missed the first return. Estimate the number
   of additional round trips across the gap as `n = max(0, 2.5 / (2T) − 1)`.
   The chance of a return on those passes is `1 − (1 − q)ⁿ`. Count these
   as delayed even when the hunter kept its aim. In a confined pool
   allow a delayed return on fraction `b × a × min(1, 2.5 / (2T))`
   of the remaining losses. Turning back still requires interception.

   Start with the ordinary [attachment fraction](#pilus-use). For
   active crawlers on continuous ground allow setup to finish after
   two seconds, then retain protection. At vents or active tidepool
   banks use the interrupted vent duty f (0.60 at locomotion two).
   A blocked crawler swims clear for three seconds before two seconds
   of setup. With this mean downtime, two constant transition rates
   imply a protected chance of `f + (previous − f) × exp(−gap / (5f))`
   after a gap in seconds. Here previous is one for protected and zero
   for free. Disallow gaining protection in less than setup time.
   Track whole protected and free strikes and the resulting wounds.
   Each posture determines damage at impact and drift for the next
   return. Sessile cells keep their opening posture.
6. [Live regeneration](../../../src/microbe_stage/systems/OsmoregulationAndHealingSystem.cs)
   restores 1.5 HP/s after five seconds without damage if ATP is at least
   0.9 units or 90% of capacity. Use the prey's pre-shot ATP budget. If
   supply covers stationary costs and requested movement, assume recovery.
   Otherwise estimate when a full bag falls below both thresholds by
   dividing the reserve above the lower threshold by the deficit per
   second. For wound times uniformly distributed over the day up to
   five seconds before its end, take the fraction whose cooldown ends
   before this reserve runs out. Resolve attacks with and without healing
   separately and average by that fraction. This approximation adds no
   spending or motor power. Carry the wound to the next hit. End at death,
   complete recovery, loss of the target or the day limit. No HP state
   persists between population steps.
7. The weapon starts ready. Subtract time occupied by opening attacks,
   then fit sustained search and attacks into the remaining time. Count
   one shared cycle per strike plus any delayed return time. Only shots
   incur reassembly ATP. Lengthen reassembly only if stationary needs
   leave too little ATP even with the motors off. Charge the resulting
   ATP per second in maintenance, including local reserves and donor demand.
   Only supported prey can contribute kills.

### Feeding at a corpse cloud

After allocating actual kills, estimate the attacker's share of each released compound.
Use 90% of the victim's structural ammonia, phosphate and carbon. Convert carbon
to glucose with the [same calibration as rupture](cellular_biology.md#contractile-injector).
Auto-Evo has no individual bags, so it forecasts structure alone.

1. The [first jet](cellular_biology.md#contractile-injector) lasts one third of a second.
   Limit it to the membrane's maximum intake over that interval. A hunter able to engulf
   a victim-sized fragment has full access. Otherwise use
   `T / (T + 5) × (0.35 + 0.65 × H / (H + 5))` for organic transport share T and
   hydrolase share H in percentage points.
2. Any membrane can scavenge the public remainder. Estimate the killer's share as
   `1 / (1 + expected other groups)` using the habitat's opening densities in a disc
   of four absorption radii, including relatives and armoured species. This is a
   provisional competition model. Unclaimed material goes to the residual ledger.
3. Cap the combined catch by one day (60 seconds) of membrane throughput and by free
   space assuming initially empty stores plus use during that day. Estimate growth
   consumption at the volume-dependent rate in recipe proportions. Divide each
   budget by the larger of one and total actual kills per opening hunter. A rare
   kill has at most one day of collection. Frequent kills share the same day.
4. Price the glucose needed to support a hunter for one day in that habitat.
   For ATP production A and glucose burn B per second from active catabolic
   processes, the local yield is A/B. Daily demand D is 60 seconds of maintenance,
   movement and reassembly plus 10% of division ATP. A supported cell needs
   `D × B / A` glucose for ATP and 10% of its structural glucose for replacement.
   Without both A and B it earns no energy. The processing ceiling in days is
   `min(1, 60 × A / D)`. Include only this much use when estimating free space.
5. Let C be the daily glucose requirement times the processing ceiling and k
   the total lethal injections per opening hunter per day across all victims.
   At k ≥ 1 each kill can pay for at most C/k glucose. At 0 < k < 1 use
   `min(C + G, C/k)`, where G is the effective extra capacity of
   [Glycogen Granules](cellular_biology.md#glycogen-granules), zero without
   the system. The interval 1/k estimates time to the next kill. This is a
   steady-state estimate of later consumption. It gives no extra collection
   time and caps mean daily use at C. It assumes the granules are available
   when prey arrives, even in a mixotroph.
6. Use the smaller of that limit and glucose actually collected. Divide by
   the daily requirement and multiply by the hunter's individual cost to
   express the award in the same units as other foods. Clip the awards to
   the final nutrient limits. No stock carries into the next census. N and P
   collection remains independent. The [organic balance](population_and_ecology.md#resource-flow)
   returns unused carbon to debris.

**Wild acquisition.** Granules can arise by a general system proposal or local
transfer. Keep the original injector draw in both cases. If another system
wins, divide that probability equally between the eligible alternatives and
granules. If granules alone are available, offer them. Targeted proposals and
the number of attempts are unchanged. The usual costs, local and range-wide
selection, inheritance and system loss apply. The [paired control](../../evolution_lab.md#paired-carbohydrate-reserves)
excludes granules from proposals.

[Controlled communities](../../../test/auto_evo.tests/InjectorEcologyTests.cs) test
isolated and crowded kills. Time spent feeding, initial free space and losses to
wild competitors still need measurement. The [fixed control](../../evolution_lab.md#paired-injector-energy)
retains the previous large glucose inventory and conventional catch price. The
[older control](../../evolution_lab.md#paired-corpse-clouds) applies the first
interception and processing fraction to the entire kill.

## Pilus use

**After `f5f8f743d`.** The [surface estimate](../../../src/auto-evo/simulation/SurfaceActivity.cs)
uses the owning patch type, including for local habitat views. Open water, unplaced
biome templates and adhesive strength zero give no benefit. The clade and miche paths
use the same adjusted energy balance and encounter calculations for microbe species.

- The [live AI study](../experiments/pilus_activity.md) separates the fraction of
  living time attached from the share of propulsion provided by crawling.
  Only completed attachments reduce [cell maintenance](metabolism.md#cellular-maintenance)
  and incoming toxin damage. Adult colony costs also apply to ATP repair candidates
  in open water. The editor's patch forecast weights maintenance by supported cells,
  falling back to the largest habitat when no cells are supported.
  Engulfment and toxin debuffs still work.
- Below the sessile activity threshold, allow 92% attachment on continuous beds
  and 70% in vents, with no routine locomotion. Foraging cells with adhesive but
  immobile pili, flagella or undulating propulsion get neither benefit. In the study,
  active swimmers left before completing setup.
- For foragers propelled by pili at locomotive strength 2, allow 90% attachment
  and 98% of movement by crawling on continuous beds. In vents use 60% and 65%.
  Each level above 2 reduces both fractions by one percentage point on continuous
  beds or three in vents. Level 1 increases them by the same amounts. Faster
  crawlers more often run into obstructions and release.
- Replace the corresponding share of propulsion costs with crawling cost. Blend
  swimming and crawling speeds for resource collection, minimum speed and pursuit.
  Injector movement and engulfment use 0.016910714 swimming score units per
  world unit/s on both sides. This matches the round reference cells and
  the median in the [speed panel](../experiments/established_findings.md#speed-conversion-and-ecological-effects).
  The estimate varies with body shape and motor direction. Collection pressures,
  relocation and the optional niche speed gate retain their original scale of 6.
  Only the lab can override the scales together in a dedicated simulation cache.
- The universal `AdjustPili` operation proposes one affordable slider step. Open water
  allows reductions only. A grounded lineage lacking pili can buy a system with
  its first adhesive level in one proposal. These changes compete for the normal
  mutation budget and retain the parent's other settings.

In the seed 101 [vent budget test](../../../test/auto_evo.tests/CladeFluxTests.cs)
the starting design with a [thin wall](cellular_biology.md#peptidoglycan-wall) needs
about 0.000947 pmol of hydrogen per cell per day. Before adding the wall the estimate
was 0.000945, compared with 0.000949 for the earlier surface model and 0.001031
without surface use.

The measurements cover founder variants in mixed cohorts. ATP reserves, local
vent relief, predators and evolved designs can all change the result. The patch
model ignores the loss of swimming time during unsuccessful setup.

## Food chain

[RunResults](../../../src/auto-evo/RunResults.cs) records each positive, finite energy
award in the patch energy report when energy tracking is enabled. Use the realised amount
after the nutrient caps and before predation losses, player adjustments or dispersal.
Record the supplying lineage for prey and host relationships. In-place changes keep the
resident identity and new clades keep their own reference through ID assignment and saves.

The [display](../../../src/microbe_stage/editor/FoodChainDisplay.cs) groups awards by consumer
and source. Pool chunks of the same compound separately from the dissolved form. Group all
light routes under sunlight. The lab retains individual donor costs and pathway shares.
For each consumer divide a source's energy by the sum over its local diet. Include all
opening and closing residents, even when no source supported them. Arriving migrants can
therefore appear without local food until the next turn. See the
[eight-world comparison](../experiments/established_findings.md#food-chain-comparison).

## Migration and discovery

[CladeTrials](../../../src/auto-evo/simulation/CladeTrials.cs) tests one candidate at a
time against a private census. Use the local process, tolerance, fitness and food rules
above. Limit support by both nutrient shares. Include all patches in water exchange and
calculate provisional first-user flux on demand, even in an empty destination. This
estimates local support before the final coupled water solve. Each trial restores the
opening densities and leaves awards and stocks untouched. Neither trial requires a
niche vacancy or a divergence score.

- Wild [migration](../../../src/auto-evo/steps/MigrateSpecies.cs) steps share a serial
  workspace for the pre-mutation census. Screen the delivered fraction of a 10% offer.
  The arrival is initially uniform. Test it independently against each destination sample,
  including the partition of an empty patch. Admit the smaller of the delivered offer and
  the area-weighted sum of supported densities when it exceeds 1e-12 cells/µL. Unsuitable
  samples contribute zero. A large source can establish a smaller population in scarce water.
  A migrant may hunt a sole resident. Other hypothetical arrivals supply no prey and
  reserve no resources. Divide the admitted density by the delivery factor to calculate
  the departure. Charge at most 10% of the surviving donor when applying an accepted move.
- [Discovery](../../auto_evo.md#world-discoveries) uses the settled census after migration.
  For each contested draw, rebuild the trial context so earlier awards are visible.
  Check requirements separately in occupied samples. Take the smaller of one cell/µL and a
  quarter of local density from the parent in each eligible sample. Compare the same cohort
  with and without the system. Average relative support weights by eligible area within each
  patch and then equally across eligible patches. A sole eligible clade wins
  without trials. Discovery clocks, player offers and reservations are unchanged.

See the [eight-world comparison](../experiments/established_findings.md#migration-and-discovery-comparison).

**Discovery conditions after `c89547cca`.** [All independent origins](metabolism.md#patch-requirements)
use the same local sample for players and wild clades. Toxisomes require coexistence in
that sample. Use the usual uniform distribution for new arrivals without a local census.
Nitrogenase requires N₂ and a binding ammonia share for this clade in the last accepted
allocation. Use the forecast's local comparison, including ties with phosphate or energy.
Require positive density after catches. A new arrival without an allocation must wait
for the next census. Predictions, discovery trials and earlier awards in the same turn
cannot change this evidence. The miche comparison has no clade budget and cannot establish
ammonia limitation. A previously acquired system remains transferable. See the
[18-world comparison](../experiments/established_findings.md#discovery-conditions).

## Mutation search

[CladeMutationSearch](../../../src/auto-evo/simulation/CladeMutationSearch.cs) uses the initial
local allocation to identify members and opportunities. Only normal Auto-Evo runs request
mutations. Editor predictions and population surveys use their explicit designs. The legacy
miche search remains available for comparison and later stages.

- [Global settings](../../../simulation_parameters/common/evolutionary_strategies.json) limit
  attempts to 16 per clade and 64 per patch. A seeded shuffle distributes the budget across
  residents. Rotate each resident's attempts among its occupied samples in seeded order.
  Each sample uses its own opportunities, diets, gene donors, prey and ATP repair checks.
  Initial category weights are 30 each for universal improvements, specialisation
  and expansion, and 10 for exploration. Draw without replacement within a category. Empty
  categories drop out and unavailable mutations still cost an attempt.
- [Niche strategies](../../../simulation_parameters/common/ecological_niches.json) are local
  alternatives for members and potential entrants. An entrant needs an available source for
  each energy criterion. Membership is measured later. Within the expansion category multiply
  niche priority by `1 + VacancyBoost × vacant fraction`. Normalise plan weights within each
  role so adding alternatives leaves its initial share unchanged.
- An individual [operation](../../../src/auto-evo/mutation_strategy/CladeMutations.cs) can target
  a system by internal name. A `Sequence` executes its ordered `Steps` on successive descendants,
  charging each against the remaining MP. A failed required step discards the proposal.
  Optional steps can be skipped. System acquisition respects discovery, local gene donors,
  environmental prerequisites for independent acquisition, LAWK, layout and editor costs.
- **CM2B.2.** `AdjustPermeability` explores one adjacent [membrane composition](metabolism.md#cellular-maintenance)
  for 5 MP. ATP repair compares both affordable neighbours under local pH conditions.
  `AdjustPhPreference` moves toward the nearest edge of the one-unit comfort band at 1 MP
  per tenth, stopping at the available budget. Adapted cells skip this proposal. Both
  traits score zero structural divergence. The lab reports composition, relative ion
  permeability and preferred pH. Synthetic calibration cells start adapted to their test water.
- The exploration operation `AdjustWallThickness` changes an existing wall by one
  affordable level. Acquisition and removal use the usual system operations.
  The [donor competition test](../../../test/auto_evo.tests/MarineChemistryTests.cs)
  compares matched cells with and without walls. In these seeded trials the walled pump
  variant wins a niche directly. In the unwalled controls a surviving sibling prevents
  a second grant when the donor returns.
- With `ATPRepairRounds` positive, a resident with negative net ATP spends its first attempt on
  an energy goal. Each round tries the alternatives in `ATPRepairs`, including all relevant
  protein sliders for untargeted expression and efficiency actions. Keep the largest net ATP
  improvement under the clade model, carry forward unspent MP and stop at a viable surplus,
  no improvement or the configured round limit. A repair has no special admission privilege.
- Compare locally viable candidates by selection rate in two groups per parent and habitat, with
  and without structural change. Take the first choice in each group before second choices,
  up to 20 candidates per patch. Only structural changes can found from the player. All proposals
  still face the usual in-place improvement or split checks.

**Default system removal.** From the first eligible turn, wild bacterial species
take turns sharing up to eight existing mutation attempts worldwide. Choose an
eligible species among those with the fewest turns so far, then one eligible patch
in its range, then one of its standalone expression, efficiency or foraging draws.
Break ties uniformly at each step. This prevents a large range from giving a
species more votes. The player, nucleus and cytoplasm are excluded.
Try an affordable, removable single-copy system from a separately shuffled list.
Use each draw and each species/system combination at most once per turn.

[RemovalAllocation](../../../src/auto-evo/simulation/RemovalAllocation.cs)
reserves the random slider start when drawing the plan. After all patches have
offered their draws, execute each deferred plan or its substitute exactly once.
Restore draw order for shortlist ties. Keep acquisition, transfer, repair, tuning
and composite draws in place. A deletion faces ordinary local competition and
range-wide selection. A candidate reserved for a split cannot replace its
parent if that split fails. See [injector persistence](../experiments/established_findings.md#injector-persistence-under-species-removal).

**P7 lab controls.** [ExtraMutationSearch](../../../src/auto-evo/simulation/ExtraMutationSearch.cs)
can allocate one additional clade budget across the entire world from G7.
The [matched arms](../../evolution_lab.md#matched-system-removal-trials) use the
same scheduling rule to continue normal menus or sample distinct legal system
deletions. Both use the existing shortlist and settlement rules. Only ordinary
attempts may add injectors. The controls exclude P6 split retries and guaranteed
injector removal. Normal play keeps its existing budget.
See the [P7 results](../experiments/established_findings.md#system-loss-and-search-budget).

**P8 lab control.** [Budgeted removal](../../evolution_lab.md#system-removal-within-the-existing-budget)
can redirect the final paid draw of a patch from G7, keeping its parent and
habitat. This leaves all preceding random draws intact. Protect repairs,
acquisition, transfers, sequences, pilus changes and injector tuning. Choose
one affordable single-copy deletion on a separate random stream, with no
repeat of a clade/system pair during the turn. If ineligible, execute the
original plan. A failed deletion gets no second attempt. A wider range can
provide a clade more opportunities. Both attempt and shortlist limits apply.
See the [P8 results](../experiments/established_findings.md#system-loss-within-the-existing-budget).

**Removal by patch or species (P9 lab comparison).** Both explicit controls
delay removal until G7. The patch rule rotates across eligible patches before
choosing a species. The species rule then uses the same allocation as normal
play. See the [paired protocol](../../evolution_lab.md#dividing-paid-removals-among-patches-or-species)
and [findings](../experiments/established_findings.md#removal-by-patch-or-species).

**Injector persistence (P10 lab comparison).** The [matched histories](../../evolution_lab.md#tracking-injector-persistence)
compare the former search without targeted deletions, the default and a diagnostic
that tries the injector first on an armed species' existing removal turn. Only
the diagnostic prioritises a particular system.

## Ecological niches

The [registry](../../../simulation_parameters/common/ecological_niches.json) defines one role per
key. Each role counts a clade once in each habitat where it qualifies, independent of abundance.
If a cell gets 65% of its energy from dissolved organics and 35% from particles it fills one slot
in each role. At 71% and 29% it fills only the dissolved slot and still uses both resources.
Losing all roles leaves the ordinary resource and survival rules in effect.

- `Criteria.EnergyShares` requires every listed test to pass. Within a test, sum the realised
  awards for its `Sources` and divide by the clade's total realised energy in that sample. Bounds
  are inclusive. All current tests use `Minimum` 0.30 and default `Maximum` 1. Glucose and
  unclassified awards contribute to the denominator. Neither has a target. Zero support earns
  no membership.
- [Pathway classification](../../../src/auto-evo/simulation/EcologicalNiche.cs) counts each award
  once. The donor distinguishes iron and sulfide phototrophy from oxygenic photosynthesis.
  Direct iron and sulfide use retain their own roles. Dissolved organics, particles and prey
  have separate roles. Predation pools catches across prey species.
- Optional filters include `MinimumVolume` and `MaximumVolume` relative to the reference cell,
  `MinimumColonySize` and `MaximumColonySize` in cells, allowed `Forms`, `RequiredSystems` and
  `ForbiddenSystems` by organelle ID, `MinimumSpeed` in base speed units and `MinimumAggression`
  as a fraction of maximum aggression.
- The target is `Minimum + PerDecade × floor(log10(max(1, opening cells/µL)))`. Score vacancies
  as `Priority × (1 − members / target)`, using the best single vacancy for a generalist. A filled
  role scores 1% of priority on an overflow turn. Counts use residents before the proposed split.
- A shortlisted design can found in the sample that generated it. Unscoped proposals can be
  tested in every occupied sample. Test the same fraction of the local parent as the patch
  split would take. For a new local donor, calculate incoming water with that patch added to
  current users. Only a qualifying role absent from the local parent can add the divergence
  bonus. Recheck positive support, the winning role and divergence in the winning sample after
  solving the accepted community. A role elsewhere cannot rescue a failed local split.
  Return unsuccessful founders to their parents and repeat the water solve before charging any stock.

## Reading a run

- Follow the ordered work in [steps](../../../src/auto-evo/steps) and
  [simulation](../../../src/auto-evo/simulation). Distinguish an offered candidate, an accepted
  allocation, an established population and a surviving census entry.
- [World discoveries](../../auto_evo.md#world-discoveries) run once after settlement. A wild
  award changes the inheritable cell for the next competition. It leaves the previous energy
  awards, population sizes and resource withdrawals intact.
- Evaluate efficiencies in the context used by [SimulationCache](../../../src/auto-evo/simulation/SimulationCache.cs).
  Compare the contributing phenotype at scoring time. A species can mutate in place before telemetry.
- `ChangeBacterialDimensions` offers [adjacent forms](cellular_biology.md#bacterial-forms)
  once per generation at the editor's base MP cost, alongside changes to the parent's own
  controls. Compact colonies retain the coccus restriction. Compare the lab's form and shape
  settings separately from relative volume. The extra candidates can change seeded winners.

**M1.** Both ten-generation `SunlitForager` runs in `reports/lab/m1-morphology/sunlit/`
retained only cocci in their censuses. Seeds 101 and 102 ended with 94 and 79 bacterial
species respectively. In separate tests against a populated patch tree, a low-activity
phototroph at relative volume 2 with maximal thylakoid and rhodopsin expression gained a
niche as a pear or, with 10% organic transport, a disc. A disc parent also produced viable
triangle and square bids. `MarineChemistryTests` isolates each bid. How often do these
changes survive competition with alternative investments and persist after settlement?
- Track dispersal and speciation separately from ecological settling. Use
  [PopulationDynamics](../../../src/auto-evo/simulation/PopulationDynamics.cs) for fractional changes
  and [HabitatWater](../../../src/auto-evo/simulation/HabitatWater.cs) for sustainable support.
  Repeated numerical refinements must not create additional renewal or organic release.
- Separate absolute density, wild density, occupied patches, functional shares and accepted innovations.
  A fully populated wild biosphere need not retain an unedited player lineage.

**Horizontal gene transfer.** In an eight-turn `SunlitForager` run with seed 101 on the
transfer changes following `b9ff8354f9`, four new carriers acquired a system absent from
their parent and already discovered in an earlier turn. Each parent shared a patch with
a carrier in the previous census. The systems were iron phototrophy, rhodopsin twice and
sulfur phototrophy. This checks the [transfer route](../../auto_evo.md#horizontal-gene-transfer)
in one run. Its effect on diversity and the rate of spread across seeds remain open.

**Next experiment.** The U3.1 decline intervention was diagnostic. Compare a short competition interval
for all partially supported variants against the existing growth gate. Count false persistence of
deliberately weak variants as well as rescues. Preserve resource conservation. See
[open hypotheses](../experiments/outstanding_hypotheses.md).

**Performance.** Profile representative seeds separately from correctness comparisons. Check the
candidate count, per-evaluation cost, predator scoring, solver limits and total wall time. Preserve
deterministic results. Previous unsuccessful optimisations are in the [findings](../experiments/established_findings.md).
