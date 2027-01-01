# Shared quantities and integration checks

Read this before changing a conversion, rate, census or gameplay display.
The quickest way to find a double conversion is to follow one cell and one compound through these boundaries.

| Quantity | Authoritative value | Consumers and checks |
| --- | --- | --- |
| [Bacterial form](systems/cellular_biology.md#bacterial-forms) | `MorphologySettings` at generation entry | Editor and Auto-Evo charge MP for one adjacent change. Polar asymmetry, flattening, angularity, amplitude and coil spacing are percentages of their shaping scales. Keep relative volume independent of outline, surface area and projected area. |
| [Curved rod](systems/cellular_biology.md#curved-rods) | `SweepDegrees` in degrees and `QuarterTurns` in quarters of a wave or turn | Divide the count by four for display. Use measured centreline length for capsule dimensions and the swept outline for inertia and collisions. Keep the water between turns open. |
| [Filament and helix](systems/cellular_biology.md#flexible-filaments-and-helices) | `Undulation` and `Flexibility` are inherited percentages. The live stroke is signed and ATP-limited. | Keep the stroke out of shared meshes. Charge motor protein once and add ATP draw to movement. Use the 3D helix for membrane area, volume and contacts. Keep swimming cost and target mass on the projected footprint. Cache each handedness separately. |
| [Bacterial flagella](systems/cellular_biology.md#inherited-bacterial-flagella) | One inherited system with coil origin, arrangement, length, total motor count, spread (%) and inclination (degrees) | Count shared [occupancy](systems/metabolism.md#flagellar-occupancy) once, each motor's membrane and protein once and each filament's protein at its displayed length. Use the same drive for directional thrust, steering torque and ATP estimates. Charge the combined motor load once per step. Keep placement, animation and deformation local to each cell. |
| [Bacterial pili](systems/cellular_biology.md#inherited-bacterial-pili) | One inherited system with fibre origin, arrangement, total fibre count, spread (%) and inclination (degrees) | Charge [membrane and protein](systems/metabolism.md#pilus-occupancy) per fibre, shared machinery and strength levels once per system. Reserve the flagellar sweep first. Use the same resting sites for rendering and Jolt contacts. Divide the system mass across the fibres. Contact deals no damage and gives no predation score. |
| [Appendage colours](systems/cellular_biology.md#flagellum-and-pilus-colours) | Separate flagellum and pilus hue offsets in whole degrees | Shift each by 1–24° in either direction when a new clade receives its permanent ID. Use the clade's colours for live cells, previews and photos. Keep the draws separate from simulation randomness and pattern transfer. |
| [Peptidoglycan wall](systems/cellular_biology.md#peptidoglycan-wall) | One optional system with thickness 1–5 | Multiply construction by relative cell surface area and thickness once. Grant 1 armor point (AP) per level. Track AP independently of HP and environmental tolerances. Any wall blocks engulfment by that cell. Membrane identity and biological size as prey stay unchanged. |
| [Contractile Injector](systems/cellular_biology.md#contractile-injector) | One system with 1–10 sites. Penetration, payload strength and reassembly speed each range from 0 to 3. [Membrane demand](systems/metabolism.md#injector-occupancy) is `0.04 + 0.01 × sites`. Protein demand is `(0.03 + 0.02 × sites) × (1 + 0.4 × (penetration + strength))`. | Fit sites to the membrane after motors and pili. Only the first eligible site fires. All sites share one cycle per cell. With `rate = 1 + 0.2 × speed`, the cycle takes `1.16 + 1.34 / rate` seconds with sufficient ATP and costs `0.25 × rate × world energy cost multiplier` ATP per shot. From `25 + 5 × strength` damage, remove 20% of the original amount per AP left after penetration, down to zero. Apply normal damage reductions once. A block spends the full cycle. The struck cell retains its AP. |
| [Pilus encrustation](systems/cellular_biology.md#pilus-encrustation) | Adhesion 1–5, two seconds to attach, 50–90% damage reduction and 10–50% osmoregulation savings. Locomotion 0–5 sets sustained crawl speed. | Apply once per attached cell after setup. On the bed, one planted fibre drives each pull of the shared anchor. Debit ATP only for distance travelled. Keep collisions, exposure and uptake on the swimming plane for player and AI. [Auto-Evo](systems/auto_evo.md#pilus-use) weights protection by attached time and propulsion by the observed share of movement spent crawling. The ghost is purely visual. |
| [Branching cell](systems/cellular_biology.md#branching-cells) | `ArmLength` and `ArmWidth` in shaping percentages, `ForkAngle` in degrees, `ArmCount` in whole arms | Scale the entire form to the inherited volume. `HalfWidth` is the core radius. Apply the projected area correction once for Jolt. Use the same convex partition for individual variation and the clade. |
| [Speculative cell](systems/cellular_biology.md#speculative-cells) | `Angularity`, `RingRadius` and `BandThickness` are shaping percentages. `HalfWidth` is half the cube side or the major section radius. | Derive membrane area and volume from the closed mesh. Subtract the hole from projected area. Use the full 3D hulls for contact, correcting density once for projected area and once for hull volume. |
| Eligible discovery time | Change in `GameWorld.TotalPassedTime` in years divided by 1,000,000 | Add once per system on a completed turn with at least one eligible clade. Multiple patches and clades share one clock. |
| [Visual ancestry](systems/cellular_biology.md#conserved-visual-traits) | `MicrobeSpecies.VisualTraits` and `OrganelleTemplate.VisualOrigin` | Every independent discovery establishes a pattern. Transfer copies the donor's current pattern intact. Only inherited patterns can change at a split. Keep seeds out of gameplay comparisons, costs and random streams. |
| Confirmed local density | `Patch.GetSpeciesSimulationPopulation` or snapshot | Auto-Evo and census comparisons. Microbes count cells/µL, multicellular lineages count organisms/µL. |
| Immediate local density | `Patch.GetSpeciesGameplayPopulation` | Stage spawning, population HUD, species inspection and editor comparison curves. Includes controlled player death and extinction penalties. Individual AI events and successful reproduction never adjust the census. |
| Global density | Mean over all patches including empty patches | Global summaries. Equal samples avoid an unknown planetary volume. A pooled trait distribution weights residents by their densities. |
| Group encounters | `MicrobeSpecies.GetGroupEquivalents` × sampled µL | Divide by adult colony size once when a spawn creates a connected wild bacterial group. Colony members still count individually in the census. |
| Biomass | Density × the appropriate per-individual mass proxy | A second way to compare communities. A large species contributes more mass per cell. |
| Community support | `Patch.CurrentSnapshot.Support` | Clade flux reports the share supported by renewable primary inputs before catches, player protection and dispersal. The miche comparison reports its habitat assessment. |
| Clade flux | `Accounting.Water` in pmol/µL/day and `CladeFlux` costs in pmol/cell/day | Sum realised donor use across all routes. Apply N and P limits once to the combined cell density. See [population accounting](systems/population_and_ecology.md#resource-flow). |
| Evolutionary habitats | [HabitatResources](../../src/auto-evo/simulation/HabitatResources.cs) | Area is a fraction of patch water. Weight each local concentration, input, available flux and draw by area exactly once. A null name denotes surrounding water. |
| [Cell maintenance](systems/metabolism.md#cellular-maintenance) | `CellularMaintenance`, requested ATP per cell per gameplay second | In bacteria, charge envelope and ion costs by surface area, basal cytoplasm by volume and turnover by invested enzymes. Include organic transport once, outside the modifiers. Compare live expenditure with demand over the same window. Use adult colony size and attached time in forecasts. |
| [Membrane composition](systems/cellular_biology.md#membranes-and-engulfment) | `MorphologySettings.Composition`, 5 MP per step | Charge reinforcement to envelope upkeep and scale only the leakage share of ion homeostasis. Standard is the default. Preserve nutrient uptake, fluidity and wall properties. Exclude composition from geometry cache keys. |
| [Preferred pH](systems/metabolism.md#cellular-maintenance) | `EnvironmentalTolerances.PreferredPh`, 0–14 in tenths, 1 MP per step | New founders match the starting patch. Old genomes default to 7.5. Use the local outlet or background pH in live and evolutionary budgets. The editor uses the selected patch's pH. Apply excess leakage once, before membrane and environmental multipliers. Exclude pH from geometry cache keys. |
| [Thermal permeability](systems/metabolism.md#cellular-maintenance) | `MembraneTemperature`, ambient water and effective tolerance limits in °C | Sample pH and temperature at the same cell centre before physics updates positions. Use the HUD heat field in play, the selected patch in the editor and the local habitat in Auto-Evo. Multiply the pH-adjusted leak once. Omit the whole-cell temperature upkeep multiplier in bacteria. Keep speed, health, pressure and heat collection independent. |
| Reaction speed | `ProcessSystem`, effective per gameplay second | The rate includes expression where the system defines a slider. Keep the system, cell, environmental and inventory factors separate. |
| [Bacterial occupancy](systems/metabolism.md#bacterial-occupancy) | `BacterialPhysiology` for the current design or preview. Each load is a fraction of that cell's capacity. | Sum the demands in `organelles.json` and `bacterial_occupancy.json` with the two exoenzyme shares. Divide by relative volume for cytoplasm and protein, relative area for membrane. Apply the strongest crowding penalty once to metabolism. |
| Molecular exchange | Selected recipe ratio × turnover in amol/s × effective speed | The inspector and lab use `ReactionStoichiometry`. Include slider-dependent residual carbon. Use the recipe even when gas pressure is a separate speed constraint. |
| Stored amount | `CompoundBag` and the compound's specific limit | Convert an amount once with `CompoundCalibration`. Use `BacterialStorageProfile` for the pool, reserve or surface buffer. |
| Retained sulfur | `CompoundBag.ElementalSulfurAttomoles` in amol of S atoms | Convert sulfide withdrawn by [sulfide phototrophy](systems/metabolism.md#elemental-sulfur) once. Save and divide the full amount. Only the display divides by relative volume and saturates. |
| Retained iron | `CompoundBag.FerricIronAttomoles` in amol of Fe atoms | [Bacterial iron oxidation](systems/metabolism.md#ferric-iron) credits only Fe(II) withdrawn by the active reaction. Save and divide the full deposit. Scale the visual crust by relative surface area. |
| Measured transfer | Accepted amount in `CompoundFlowAccount` over the sampled duration | Net change comes from successive inventories. Losses, unmet requests and production headroom have separate meanings. |
| Environment | Marine stock, dissolved hydrogen, gas fraction, heat, light or a cloud channel | Respect the quantity type. Only calibrated molecular equivalents have an amol conversion. |

## Evolutionary habitat budgets

**Glucose capacity.** Add [glycogen](systems/cellular_biology.md#glycogen-granules)
once per bacterial cell. Multiply the additional capacity by relative volume
and the same storage and specialisation factors as the basal glucose pool.
Use the enlarged limit in live cells, the editor and Auto-Evo. Seed only the
basal pool. Only the machinery adds structural biomass. Empty storage adds no
glucose, dissolved concentration, uptake rate or second death inventory.

**Prey depletion.** In each habitat freeze `ExposedPopulation` at the smaller
of opening density and pre-hunt support in cells/µL. The ledger reports this
as `FeedingDensity`. Ordinary attacks and lethal injections share the
[declining stock](systems/auto_evo.md#predation-and-selection) for one day.
Feeding cannot expose additional victims in the same day.

**Contact predation P1–P3.** Estimate shots per cell per gameplay second and charge
reassembly ATP in the [local budget](systems/auto_evo.md#contractile-injector).
The initial sight disc and first pass share one opening opportunity across
all eligible prey. Opening attacks and continued search share one clock.
Use the biome's water current speed relative to the seafloor reference
for pursuit. The configured speed is a multiplier on current impulses.
Use `InverseScale` for persistence of excess drift during the opening
approach to an anchor and subsequent search. Use `Chaoticness` to
estimate how much drift two free cells share. Count confinement only
with active tidepool banks. Extra passes during ordinary search require
two swimmers. Apply search weights to kills, shots and occupied time
together, after computing the opening.
Resolve crawler protection per hit within the attack. Keep the ordinary
substrate estimates for propulsion, upkeep and the starting posture.
Delayed returns occupy time. Only actual strikes incur reassembly costs.
Carry lost HP within a sequence, clearing it between population steps.
Estimate regeneration from the prey's opening ATP budget, requested
movement and ATP capacity. Apply the live recovery thresholds without
adding an ATP charge or spending the estimated reserve on propulsion.
Pay stationary costs first. Share the remainder between reassembly and
[propulsion](systems/auto_evo.md#movement-during-predation). A carrier
limited to maintenance can cause unrecovered deaths from its own production
but receives no food award or reproductive support.
Use the clade day for lethal contacts. In each habitat, `Killed`, `InjectorKills` and
`Unrecovered` are densities in cells/µL, with the last two nested inside the first.
In the metabolic forecast `InjectorKills − Unrecovered` is used carbon in
whole-victim equivalents. Its energy value depends on the hunter's daily
glucose requirement. All deaths reduce survival. See the
[mass balance](systems/population_and_ecology.md#resource-flow).

**Prey nutrients.** Use the victim's full growth recipe in pmol per cell for body N and P.
The hunter's daily demand is a replacement fraction, net of its own fixation for N.
Include only the used dietary amount in division and subtract it from water uptake once.
An injector's processed energy equivalents precede the final carbon limit.
Its [collected N and P](systems/auto_evo.md#feeding-at-a-corpse-cloud) each have
their own victim equivalents, already including release and uptake. Multiply by the
respective whole-cell quota once. Ordinary victims contribute 70% of each quota
only as they are killed. Keep all three elements separate in the
[paired lab accounting](../evolution_lab.md#matched-prey-recovery).

**Live injector feeding.** Use the ordinary corpse inventory in compound bag units.
For bacteria, convert structural biomass to glucose at six C per molecule using
the habitat carbon budget. Add actual stores separately. Apply the respective
release fractions once. The forecast sees only structural material.
Only the cell that delivered the lethal hit has [first access](systems/cellular_biology.md#contractile-injector).
For each compound, initial release equals direct deposits plus the sum of the public
portions at spawn. Exclude later venting and scavenging from this comparison. Keep
these deposits separate from the forecast's daily incorporated nitrogen and phosphorus.

**Subsequent scavenging.** After release, fragment debits for venting and
digestion plus the remaining contents equal the opening public portion.
Pause corpse venting throughout engulfment. For corpse material, divide the
vented bag amount by `ABSORPTION_RATIO` on deposit and multiply on collection.
The corpse release fraction has already been applied. The retained concentration
is a cap on part of the normal grid density and adds no second stock. Ordinary
environmental chunks still use `CHUNK_VENT_COMPOUND_MULTIPLIER` on deposit.
For [isolated trials](../evolution_lab.md#scavenging-through-division) count
accepted deposits once by route. Growth spends those deposits and cannot
also count as income. Exclude later supplements from the prey contribution.

**M1–M2.** Use one sample per active physical microbiome. Each unit of `SourcesPerScreen`
represents 1% of the patch, assuming equal sampling depth. Reject totals above 100% after
spring selection. Assign the remainder to surrounding water. Abstract inputs take no area.
This partition is independent of the live footprint below.

For each of the five dissolved resources, calculate background B and excess E as below using
the evolutionary inputs. For a source with area a, let s be its fraction of the total focused
input F for this compound. Use s = 0 in surrounding water and anywhere without that input.
Local concentration is B + E × s / a. Local external input is J − F + F × s / a, where J
is the gross patch input after world and event adjustments. Imports are already in the stock
and connected supply. Never add them a second time.

Divide the final [connected budget](systems/population_and_ecology.md#resource-flow) by
patch mean concentration to obtain the daily fraction of the stock available. Multiply that
fraction by each local concentration. A depleted stock supplies nothing even when fresh inputs
are due. M1–M2 histories apportioned the patch draw by the same fraction.

**M3.** [Local competition](systems/auto_evo.md#patch-resources) determines actual withdrawals.
Within each sample use local fitness to share each supply. Apply the nutrient ceilings, then
subtract catches. Multiply the resulting cells/µL by sample area and sum over the entire patch.
Failed habitats contribute zero and keep their area. Use the same weights for support, energy,
withdrawals and catches. No stock moves between samples during allocation. Only the patch
commits the combined withdrawals. Light, organics and deposits have the same concentration
in each sample. Heat depends on local temperature contrast. Prey depend on local opening
density. No extra migration edges are introduced.

`PatchSnapshot.HabitatDensities` stores the last ecological census by permanent ID and
habitat name before player protection and migration. The next solve rescales that distribution
to reproduce the actual opening density, including a proportional split between parent and
founder. Start uniformly for new arrivals, missing history or zero previous support.
Snapshot version 11 reads versions 8 and 9 with an empty local census. Single-environment
patches need only the ordinary patch density. In every patch, `PatchSnapshot.AmmoniaLimited`
records surviving clade IDs and habitat names where ammonia capped support, including ties.
Apply both records after assigning founder IDs. Replace them each settlement. Predictions leave
them untouched. Versions 8–10 lack the limitation record and start with it empty.

**M4.** Mutation, vacancy and discovery opportunities use the occupied samples. A clade's
in-place adaptation score uses local opening density times area as its weight. One patch
split takes the same fraction of each local parent cohort. Check its founding niche in the
sample that nominated it. Migration tests uniform delivery in the destination and sums
support over the whole patch by area. Cap arrivals at that support, accepting any density
above numerical resolution. Apply dilution once to the corresponding source debit.
Discovery compares the relative benefit in each eligible sample. Normalise by eligible
area for that comparison only. Each patch then has
equal weight and each clade still has one entry in the draw.

## A reference water sample

One fully zoomed-out 16∶9 microbe field represents 0.01 µL. The reference is fixed in world space.
At 500 cells/µL a clear field has an expectation of five neighbours in addition to the controlled cell.
If those residents form five-member chains, the expectation is one group. One cell/µL gives only
0.01 expected neighbours. Scarcity is a real gameplay problem even when the arithmetic is correct.
Never add free residents to satisfy an encounter target without a separate design decision.

For [particulate organics](systems/play_area.md#particulate-organic-matter-and-marine-snow), multiply
opening POM in ancestral biomass units/µL by `(5 × 42)² × MicrobeSpawner.MicrolitresPerArea`.
Within that block, flocs + snow + loose fragments + background equal this mass before
placement losses. A 0.01 µL view samples 0.01 times the concentration on average. Its edges can
cross several blocks. Do not add residents, colony size or sinking imports again. The patch
reservoir belongs to Auto-Evo. For a snow parcel of mass M, set the glucose payload to
`MicrobeSpecies.StructuralGlucose(M)` in bag units and scale the recipe's other compounds and
vent rate by the same ratio to its original glucose. The template is shared. Leave it unchanged.
Apply neither a generic chunk density roll nor another difficulty multiplier.

For new live samples, use the [organic source split](systems/play_area.md#organic-background-and-cloud-sources)
before allocating either compound. Count scheduled doses as part of each source's allocation.
Non-snow flocs and loose groups enter the particulate cloud channel in three doses.
Dispersed material joins the finite background. Use the same biomass per density and pixel
volume as DOM below. The two channels are separate inventories. Marine snow keeps its own
compound bag and never seeds the POM channel.

An opening floc can also leave a [ghost membrane](systems/play_area.md#ghost-membranes).
Use the patch's gameplay population directly for microbes, counting each colony member
once. Weight each placed cell in a multicellular body plan by the organism density.
Shells carry no food and change neither population nor organic inventory.

For live contact, cap private import by the exposed DOM transport rate times
`HydrolaseShare / (HydrolaseShare + 5)`, elapsed seconds and glucose headroom.
Divide the allowed private biomass by `ParticulateOrganicPressure.PrivateFraction`
to get the gross limit. Debit at most the remaining touched mass. After pixel contact
apply the remaining limit to background POM at its local saturation. Capture 65% via
`DissolvedOrganics.GlucosePerUnit` and deduct this private uptake from the cell's
transport capacity for the tick. Release the other 35% into the local DOM pixel
after soluble imports, converting mass back to density using the pixel volume below.
For snow remove the same fraction of every remaining compound. The glucose debit
alone measures carbon. Venting and engulfment can only use what remains.

For [dissolved organics](systems/metabolism.md#dissolved-organic-carbon), multiply half the
opening patch concentration by the same block volume. At the primordial 25 units/µL the mean
accessible stock is about 0.00485 units per 42 × 42 tile, including delayed releases.
Apply saturation once to the sum of local background and pixel concentrations. Split uptake
in proportion to those concentrations, capped by each remaining mass. A tile holds about
0.000388 µL of background water. A cloud pixel represents
density × 42² / 1600 units/µL. Multiply by pixel area and `MicrobeSpawner.MicrolitresPerArea`
once when removing mass. This preserves the saved concentration scale across resolutions.
Only Auto-Evo settles the patch reservoir. Local plumes draw from the live sample alone.

[Live spawning](systems/play_area.md#spawning-from-a-local-census) uses each species' saved
area-weighted habitat shares to divide its gameplay abundance. If a habitat contains a
fraction f of a species and covers a fraction a of the mapped live water, multiply its
mean group density by f / a inside that habitat. Skip absent habitats. This keeps plume
geometry independent of evolutionary coverage and avoids counting the patch mean twice.
For [Auto-Evo uptake](systems/auto_evo.md#bacterial-foraging), apply the same shares to
the simulation opening. Weight by the overlap of each nominal footprint with a shared
water sample. Count arrivals as groups and demand as cells. Only exposure uses this
mixture. Keep habitat support, settlement and committed withdrawals on evolutionary areas.

Each generation samples a new local community, even in the same patch. For the four
transported dissolved backgrounds, [prior use](../../src/auto-evo/simulation/NutrientField.cs)
estimates the effect of recent visitors from the opening census. The chance of a visit
is `p = 1 − exp(−expected groups)` in a 95 × 95 sample. With p > 0, reduce background
in visited water by half of `max(0, demand / p − diffuse inflow)`, capped at the
background. Both rates are µM per representative day. Use one division quota for
growth and the existing reaction inputs for energy substrates. Live water uses
one draw across compounds per tile. Auto-Evo averages over the two possible starts.
The patch inventory, plume excess and daily allocation remain unchanged.

One µM in one µL is one pmol. A 40 µM non-vent sulfide inventory therefore represents 0.4 pmol per
reference field at standard difficulty. [MarineChemistry](../../src/general/world_effects/MarineChemistry.cs)
splits each compound's mean C into background B and patch-average excess E. For each
[active source](systems/play_area.md#configuring-dissolved-sources) use input J, focused fraction
p and renewal Q. Mixing m and losses L including outward exchange apply to the whole sample.
Rates are per representative day.

- E = min(C, Σ(pJ) / (m + L)). B = C − E. Imports and abstract inputs join the background.
- A physical source has nominal coverage √(pQ) × (0.5 + m / (m + 0.1)) at default settings.
  Scale all footprints together if the total exceeds 0.25. For a compound with positive E,
  sum the areas of its contributing sources to get a. The mean target inside is B + E / a.
  Realised concentrations can differ between outlets, near walls and where currents mix plumes.
- Divide E between sources in proportion to their pJ. Each site represents an area of
  `MicrobeSpawner.ReferenceArea / SourcesPerScreen` and receives that area's share of its
  source's excess. Neither the number of outlets nor their movement multiplies J.
- Convert pmol to bag units through the compound's physical calibration. Divide only the grid
  portion by `ABSORPTION_RATIO` to undo the conversion on collection. Count B once, even inside
  a plume. Apply the existing squared cloud difficulty multiplier to the live dose.
- For [membrane uptake](systems/metabolism.md#nutrient-transport), convert the remaining
  background in a 95 × 95 sample and the footprint-weighted grid excess back to µM using
  their respective water volumes. Sum the concentrations before applying the per-solute rate
  limit. Ammonia and phosphate have independent capture levels from 0 to 3.
  Charge 1/30 of the cell's own area per level in the membrane budget and 5 MP
  per step. Apply crowding once. Extra sites improve dilute uptake while leaving
  the saturated limit for prey collection intact. Glucose, iron and sulfide
  keep basal kinetics. The [Exoenzymes card](systems/hud_and_editor.md#system-cards)
  reads organic uptake and hydrolase shares directly from the cell. For each dial,
  add `relative volume × share / 100` to the common protein demand. Organic uptake
  also requires surface area proportional to cell volume. Apply the tightest of
  the three capacity limits once to metabolic speed.
  Split demand in proportion to the two concentrations and record actual bag gains.
- [Chemoreception](systems/metabolism.md#compound-specific-chemoreception) compares the
  same two concentrations at points, using one pixel for grid excess. Include pending
  local renewal without allocating samples, advancing withdrawal times or taking material.
  Transporter affinity, bag space and the membrane footprint do not alter the reading.
- [Bacterial foraging](systems/auto_evo.md#bacterial-foraging) partitions each habitat mean
  into background and live plume exposure before applying membrane kinetics. Add the focal
  cell's draw in one live sample to neighbouring demand in pmol/µL. Estimate ammonia and
  phosphate collection time before adding fixation. For bacterial primary production,
  carry the [sample and stores](systems/auto_evo.md#local-metabolism-and-reserves) across
  local divisions. Share each donor among all its consuming routes. Use bag units for
  stored substrates and amol for dissolved environmental reactants. Split intracellular
  stores equally and retain the sample. Use the light cycle for production and the
  clade day for inflows.
  Use the same paid movement for maintenance and daily donor demand.
  Report any deficit at requested duty in `NetATP` for repair searches.
  No extra withdrawal occurs.
- Local recharge uses the clade day length. Only diffuse inputs and imports renew sampled
  background. Focused input feeds the grid. The lab models patch means and shared daily budgets.
  Neither live uptake nor lab allocation trials debit the committed world ledger again.

## What to check together

- In live vents, compare the HUD and a thermoplast at the same world position. Both use the
  patch temperature range and the local heated water fraction. Contour animation and Q input
  must preserve that sample. Keep the heat field separate from sulfide mass and patch-level
  Auto-Evo inputs.
- Resize a bacterium, change acetogenesis expression, undo, and compare component demand, ring contributions,
  transport sites and maximum storage. Keep the cytoplasm anchor.
- Check a fractional resident, a colony, temporary gameplay losses, an empty sector and a save/reload.
- Compare the same reaction in the expanded flow view and inspector while running and paused.
  A recent mean can differ from the last step. Both should have a clear time basis.
- Check ammonia and phosphorus reserves separately from dissolved material. Never infer a
  free concentration by dividing a growth quota or a processed substrate by cell water.
- Match the phenotype that actually received an energy allocation. A species ID can persist across
  mutation. The post-selection census can already describe a different design.
- For an intended presentation-only change, compare the histories in [verification](verification.md).
  Compare numerical values before judging differences from screenshots.
