# Organelle and process modifier review tracker

Baseline `b3c15fedf` on `codex/main`. This is a development record. No balance decision is implied by a shared recipe.
[Systems](#organelles-and-systems) · [Modifiers](#process-modifiers) · [Organelle bonuses](#organelle-tolerance-effects) · [Evidence](#evidence-key) · [Updating](#updating-this-tracker)

| Inventory | Prior focused science | Focused Auto-Evo trial | Both on record |
| --- | ---: | ---: | ---: |
| 36 organelles and systems | 5 | 8 | 5 |
| 29 process modifiers | 3 | 4 | 0 |
| 21 individual tolerance changes on 19 systems | 0 | 0 | 0 |

The third row tracks inputs to the modifiers. It adds no new systems or modifier IDs.
Only named comparisons and documented scientific rationales count. **Every fit decision remains open.**
The records span multiple builds, including periods before fractional population density.
A historical win does not establish present balance.

## How to read the tables

**Science** reports the investigation on record *before this inventory*. **Focused** means a source was
used to justify this particular mechanism or a parameter. **Context** means the evidence addresses a related
pathway, resource or hypothesis. **Open** means no focused investigation was located in the checked material.
The papers linked in the overlap notes below are additional leads from this review. They do not change these ratings.

**Auto-Evo** records the strongest applicable evidence, with its scope in the evidence column.

| Mark | What it establishes |
| --- | --- |
| Trial | A recorded comparison varied the entry, its initial state or its specific selection rule and measured an outcome. A preset strain can qualify even when wild acquisition is missing. |
| Shared | An experiment covers the family, a related carrier or a package of changes. The contribution of this particular entry is unresolved. |
| Check | A focused Auto-Evo test exercises a rule, prediction or mutation. A successful assertion says little about long-term competitive fit. |
| Open | No targeted Auto-Evo evidence located. A general run, a fixture, an editor test or a formula test alone does not qualify. |
| Blocked | A missing route appears to prevent the intended comparison. Confirm reachability first. |
| Live | A per-step constraint on an individual cell. Compare with predictions using the stage. |
| Later | Outside ordinary microbe-stage placement. Review in its own stage. |

## Overlap findings

Compared [all organelle definitions](../simulation_parameters/microbe_stage/organelles.json) with
[reaction inputs and outputs](../simulation_parameters/microbe_stage/bio_processes.json), including all 12
`OverrideProcesses` choices. **23** entries have default reactions. The other **12** use components or tags.
All **36** reactions have an owner. No two nonempty default process maps match. Three groups have identical
input and output quantities under different reaction IDs. The products alone miss several important overlaps.

### Thylakoid access

**After Integration 1.** The [reaction centre review](https://nph.onlinelibrary.wiley.com/doi/full/10.1111/nph.16249)
describes the ancestry of the chlorophyll-based photosystems. [Rhodopsin pumps](https://onlinelibrary.wiley.com/doi/10.1111/pala.12211)
use a different mechanism. Neither a stage-three pump nor a specific iron or sulfur pathway is
established as a necessary ancestor. The [low-light observations for Prochlorococcus](https://www.uco.es/organiza/departamentos/bioquimica-biol-mol/gjdiez/Sitio%20web/Publications_files/El%20Alaoui%20et%20al%202001.pdf)
also give no basis for treating 20% of surface light as a universal minimum. Modern growth data
cannot identify the illumination at which oxygenic photosynthesis first evolved.

For both player and wild microbes, use one recorded lit generation as an opportunity to develop
thylakoids. The exposure threshold of 0.01 ambient light and the four stages are game parameters.
Actual production depends on local conditions. The older E9 trials below used different access rules.
Revisit the opportunity cost after comparing early oxygenic establishment and the persistence of
anoxygenic routes in matched low-light and iron-rich worlds.

### U3 follow-up on molecular yields

The inventory ratings and numerical tables below record the earlier builds. For the current
recipes see [molecular accounting and sources](evolution_lab.md#molecular-accounting).
Read the `Stoichiometry` block in addition to the outer conditions and patch gas outputs.
The two glycolysis reactions yield 2 ATP per glucose. The provisional fermentation yields
are 3 and 4, and the aerobic yields are 20 and 30. Nitrogen fixation requires 16 ATP per N₂.
The fermentation gas products are diagnostic. Their availability to other cells remains open.

**Shared evidence.** On `352a6914d` with the local U3 changes, 240 no-Heat histories were
paired with U2 for ten 50 Myr intervals each. See `reports/lab/u3/results.md` and
`reports/lab/u3/run/manifest.json` for settings, build fingerprint and the hydrogen controls.
In the 168 standard worlds, wild fermentation appeared at a census in 162 versus 59 before.
Its median share of wild cells in the starting patch at 500 Myr reached 93% in light-enabled
vent starts and 3% in light-enabled tide pools. Neither build recorded wild nitrogen fixation
or oxygen-dependent glucose respiration in these histories. Compare supplied strains before
drawing conclusions about their fitness. The mixed glucose yield test covers local oxygen
availability. The matched panel changed multiple pathways together, so individual fit decisions
remain open.

### Highest priorities

1. **Glucose and ATP.** Five system definitions and six pigment or toxin overrides contain `glycolysis`.
   G1 retains this reaction for nucleated cells. Bacteria pay for one volume-dependent cytoplasmic pathway.
   See [bacterial glycolysis](#bacterial-glycolysis-proposal) for the historical rationale, costs and tests.
2. **Sulfur.** Both dark routes use sulfide and CO₂ without an explicit electron acceptor. Sulfur phototrophy
   also requires light. The dark route's assumed energy source needs review in anoxic water, particularly
   given its vent contribution in E9D. The [sulfur literature](https://pmc.ncbi.nlm.nih.gov/articles/PMC11123123/)
   distinguishes light-driven pathways from chemical oxidation coupled to acceptors such as nitrate.
   Establish wild access and test shared donor accounting before interpreting absence as poor fitness.
3. **Iron.** Keep the two energy pathways distinct. Review the shared mineral abilities and inherited access
   separately. Compare iron-poor and iron-rich water, darkness and light, and low and high oxygen.
4. **Nitrogen.** Revisit nitrogenase after E9J and G1. Separately track the value of fixation
   and the fitness of the eukaryotic version with its different energy budget. A
   [documented nitroplast](https://pubmed.ncbi.nlm.nih.gov/38603509/) supports an organellar counterpart.
   Its costs and habitat limits still need a Thrive-specific review.
5. **Very low expression.** Test whether a trace of a system retains a full tolerance or mineral-handling benefit.
   Do this before adjusting expression curves or removing systems that appear redundant.

### Iron

| System | Inputs before U3 | Output per base reaction | Additional iron machinery |
| --- | --- | --- | --- |
| Rusticyanin | 0.055 iron + 0.21 oxygen | 5.5 ATP | Enzyme `rusticyanin` 1, breakdown 1 |
| Ferroplast | 0.048 iron + 0.21 oxygen | 14 ATP | Enzyme `rusticyanin` 1, breakdown 2 |
| Photoferrotrophy | 0.035 iron + 1 sunlight + 0.081 CO₂ | 0.022 glucose | Enzyme `rusticyanin` 1, breakdown 1 |

Rusticyanin and photoferrotrophy share the same enzyme and breakdown value. The closer metabolic counterpart
of rusticyanin is the ferroplast. [Iron deposits](../simulation_parameters/microbe_stage/biomes.json) specify a
dissolving enzyme. [OrganelleContainer](../src/microbe_stage/components/OrganelleContainer.cs) sums breakdown
efficiency, which also affects [siderophore emission](../src/microbe_stage/systems/MicrobeEmissionSystem.cs).
Auto-Evo separately constrains the light-driven pathway with **dissolved** iron. Compare a carrier of each
system alone and a dual carrier, particularly with only solid deposits present.

In biology, rusticyanin is one component of an [aerobic iron respiratory chain](https://pmc.ncbi.nlm.nih.gov/articles/PMC4513090/).
[Phototrophic iron oxidation](https://journals.asm.org/doi/10.1128/jb.00776-06) can use different machinery
to support carbon fixation. The game's inherited iron family is a hypothesis about access. The named protein
should not be assumed to be a universal prerequisite.

### ATP

| Reaction before U3 | Glucose consumed | ATP produced | ATP per glucose in game units |
| --- | ---: | ---: | ---: |
| `glycolysis` | 0.006 | 2 | 333.3 |
| `glycolysis_cytoplasm` | 0.007 | 2.4 | 342.9 |
| `clostridial_fermentation` | 0.013 | 4 | 307.7 |
| `hydrogenosome_fermentation` | 0.020 | 8.5 | 425.0 |
| `protein_respiration` | 0.090 | 30 | 333.3 |
| `respiration` | 0.100 | 70 | 700.0 |

In the earlier recipes the first four used exactly the same compound types. The fermentation
products were implicit. [Hydrogenosome biology](https://pmc.ncbi.nlm.nih.gov/articles/PMC3372258/) gives a reason
to investigate a distinct role. The last two consume oxygen and release CO₂. Metabolosomes and bundled glycolysis
had the same nominal ATP per glucose but very different maximum rates. Compare carbon-limited and rate-limited
conditions separately. These ratios exclude modifiers, maintenance, storage and synthesis costs.

### Bacterial glycolysis proposal

**G1 implemented.** The table below preserves the original comparison. The bundled reaction still
exists in the registry for nucleated cells, where organelles occupy physical space.

#### Why the extra glycolysis exists

Commit `798e031dede6eee52947043410ae2c84ca2e2a50` (14 October 2018) records that some single-hex
bacteria died immediately. It added glycolysis to several bacterial proteins in
`scripts/microbe_stage/organelle_table.as`. A protein could occupy the cell's only hex.
Thermosynthase gained the same reaction later in `b773aaacaa`. The five systems are listed
[above](#highest-priorities). Six toxin and pigment overrides also carry the reaction.

Before G1, [bacterial geometry](../src/microbe_stage/MorphologySettings.cs) already had independent volume.
Hidden placement still required connected hexes. Movement and osmoregulation each charged one ATP/s
per full unit of expressed machinery under neutral conditions.

| Ancestral volume, in darkness | Maximum glycolytic ATP/s | Base movement + osmoregulation ATP/s | Margin |
| --- | ---: | ---: | ---: |
| Cytoplasm alone before and after G1 | 2.4 | 2.0 | +0.4 |
| Cytoplasm and thylakoids before G1 | 4.4 | 4.0 | +0.4 |
| Same cell after deleting only the extra glycolysis | 2.4 | 4.0 | −1.6 |
| Cytoplasm and thylakoids with G1 | 2.4 | 2.25 | +0.15 |

These are calculations from [the recipes](../simulation_parameters/microbe_stage/bio_processes.json)
and [base costs](../simulation_parameters/Constants.cs), with full expression, plentiful glucose,
neutral modifiers, a single membrane and base movement enabled. They exclude other work and ATP regulation.
The numerical cancellation illustrates the coupling. It does not establish the original tuning rationale.

#### Implemented model

1. **One cytoplasm per bacterium.** The systems editor and Auto-Evo can alter its enzyme concentration
   and protein profile. Removing the cytoplasm is disabled. [Recipes](../simulation_parameters/microbe_stage/bio_processes.json)
   mark bundled `glycolysis` as eukaryotic only, including after pigment and toxin overrides.
   Respiration and fermentation remain distinct.
2. **Capacity and synthesis.** Relative volume `V` approximates active cytoplasm. At expression `e`,
   `glycolysis_cytoplasm` runs at `V × systemExpression(e)` before environmental and protein effects.
   Its enzyme demand is `0.10 × V × e`. The existing crowding, transport and self-supply limits still apply.
   ATP per glucose stays constant. Cytoplasm supplies storage proportional to V, independent of e.
   Cytoplasmic construction costs scale as `V × (1 + e) / 2`. Division pays for daughter machinery
   without activating another copy in the mother.
3. **Maintenance and movement.** Relative envelope area A sets UV exposure and the envelope share
   of stationary maintenance. The existing maintenance bill uses `0.90 × A + expressed enzyme demand`
   in ancestral units before membrane and environmental modifiers. Base swimming cost follows projected
   area relative to the ancestor. Both area approximations and the 90/10 split are gameplay hypotheses.
   See [physiology](../src/microbe_stage/BacterialPhysiology.cs) and [costs](../src/microbe_stage/BacterialExpression.cs).
4. **System identity.** [Bacterial systems](../src/microbe_stage/editor/BacterialSystemLayout.cs)
   use the shared organelle records for upgrades, history, rendering and saves. Internal addresses can
   have gaps and give no specialisation bonus. External structures retain attachment points. On acquiring
   a nucleus, the editor and Auto-Evo connect the physical layout and normalise expression and protein
   adaptations. The editor includes this in the reversible nucleus action.
5. **Defer new cytoplasmic upgrades.** A future comparison could trade ATP yield against protein cost.
   [Glycolytic pathway economics](https://pmc.ncbi.nlm.nih.gov/articles/PMC3683749/) supports that trade-off.
   [Bacterial resource allocation](https://pmc.ncbi.nlm.nih.gov/articles/PMC9016100/) motivates coupling
   investment to growth. Linear volume scaling is an initial gameplay hypothesis.

#### G1 checks and ongoing balance questions

- At fixed volume and glycolytic investment, adding thylakoids in darkness or switching a toxin payload
  must add no glycolysis. Crowding can reduce the rate. Preserve the same-system expression limits.
- Compare small, ancestral and large cells in scarce and abundant food. At equal volume, change shape
  to isolate surface access. Check stationary survival, swimming margin, division and glucose depletion.
- Use the same capacity in live cells, the editor, the inspector and Auto-Evo. Check self-supply,
  [organic uptake](auto_evo.md#bacterial-uptake-of-dissolved-organics), predation and the existing
  [phototrophy precursor proposal](../src/auto-evo/steps/ModifyExistingSpecies.cs) that raises cytoplasm
  expression. Avoid granting ATP twice for the same carbon.
- **Matched G1 trial.** At 500 Myr the median of density-weighted mean bacterial volumes fell from
  1.000 to 0.913 in vent starts. Relative volume stayed at 1 in occupied sunlit starts. All 24 vent
  starts survived. The unchanged player lineage had disappeared from every starting patch by 400 Myr.
  Every sampled G1 bacterium had one cytoplasmic pathway with the expected volume and expression scaling.
- **Investigate sunlit establishment before tuning.** Six G1 worlds went extinct without a sunlight
  award. Four of those tested and inserted a first-stage iron phototroph without establishing a resident.
  In the 18 survivors, 13 had only stage-one iron phototrophy at 500 Myr. This stage already works at
  reduced capacity. Compare the first two development steps at fixed volume, including competition
  with the parent, uptake of organics and the cost of extra glycolytic enzymes.
- **G1.2 separated two remaining problems.** Seven sunlit worlds produced a first-stage iron
  phototroph that won sunlight but received no founders. Test replacement when a small parent
  cannot split. Separately, in 69 of 75 stage-two contests both competitors reached the ceilings
  for glucose maintenance and sunlight coverage. Compare usable energy after costs at equal
  founding density before revising those pressures.

### Intentional pairs and variants

All eight rows agree in both `EndosymbiosisUnlocks` and `EquivalentInSpecializationTo`.
These are designed relationships. Review the return on transition and the value of retaining both.

| Bacterial source | Counterpart | Shared purpose and distinction |
| --- | --- | --- |
| Rusticyanin | Ferroplast | Aerobic iron oxidation. Different efficiency and mineral access. |
| Nitrogenase | Nitroplast | N₂ to ammonia. Different ATP cost, output and oxygen penalties. |
| Chemosynthesizing Proteins | Chemoplast | Sulfide fixation and sulfide protection. Different yields. |
| Toxisome | Toxin Vacuole | Five toxin modes. Production cost, storage and yields differ. |
| Thylakoids | Chloroplast | Three pigment choices each. Different output and tolerance effects. |
| Metabolosomes | Mitochondrion | Aerobic respiration with different glucose efficiency. |
| Hydrogenase | Hydrogenosome | Same displayed fermentation name. Compare sugar efficiency and oxygen sensitivity. |
| Thermosynthase | Thermoplast | Both speculative, both marked `LAWK: false`. Different yield and temperature range. |

**Exact recipe groups.** Each green, red and purple trio has identical quantities within its carrier.
The `photosynthesis` trio and the `chromatophore_photosynthesis` trio are two distinct groups.
[Pigment response](../src/microbe_stage/ProcessEnvironmentModifiers.cs) and
[spectral niches](https://www.nature.com/articles/s41559-020-01330-x) give a reason to keep variants.
The third group is `oxytoxySynthesis` and `oxygenInhibitorSynthesis` on the toxin vacuole.
Both use 8 ATP and 1 oxygen to produce 1.2 units of the same stored agent. Their toxin effects differ.
The bacterial versions have different costs or yields. Compare combat outcomes before consolidating definitions.

**Other functional overlaps.** Cytotoxin, macrolide and channel-inhibitor recipes share ATP-only
input and the same stored agent across carriers. Injectisomes overlap in delivery. Flagella, cilia and
slime jets overlap in mobility. Vacuoles compete with incidental storage on many systems.
Lysosomal digestion, extracellular particle hydrolysis and dissolved organic transport operate on different
pools or steps. Binding agents and bacterial colony adhesion use separate mechanisms. Communication and
resource sensing are different behaviours. Contractility and axon coordination converge on body movement
in later stages. The tables below give the distinguishing comparison for each.

## Organelles and systems

| Registry ID | In game | Science | Auto-Evo | Evidence | Next decision |
| --- | --- | --- | --- | --- | --- |
| `rusticyanin` | Rusticyanin | Focused | Trial | E5.1, E9I, E9O, Marine | Oxygen-dependent iron → ATP. Separate the value of iron respiration from precursor eligibility and mineral access. |
| `photoferrotrophy` | Photoferrotrophy | Focused | Trial | E9F–J, E9O, G1.2, Marine | Light + Fe + CO₂ → glucose. Test dissolved Fe versus chunks and compare carriers with and without retained rusticyanin. |
| `ferroplast` | Ferroplast | Context | Shared | E9O, Iron | Same aerobic route. Compare with retained rusticyanin at equal investment, including storage and chunk access. |
| `chemoSynthesizingProteins` | Chemosynthesizing Proteins | Focused | Trial | E5.1, E6C, E9O | Dark sulfide fixation. G1 removed bacterial bundled ATP. Separate the benefits of sulfide protection and the assumed oxidant. |
| `sulfidePhototrophy` | Sulfur phototrophy | Open | Blocked | Access, Live | Light + sulfide + CO₂ → glucose. Confirm wild access and whether one finite donor pool constrains both light and dark claims. |
| `chemoplast` | Chemoplast | Context | Shared | E9O, Sulfur | Shares dark fixation and sulfide protection. Compare its yield to the bacterial route after pricing glucose conversion to ATP. |
| `rhodopsin` | Rhodopsin pump | Focused | Trial | E9G–I, Marine | Light → ATP and improved organic uptake. Separate the two benefits under poor and rich food supplies. |
| `chromatophore` | Thylakoids | Focused | Trial | E9G–J, Pigment | Oxygenic photosynthesis. Distinguish first acquisition, persistence, pigment choice and actual light share. |
| `chloroplast` | Chloroplast | Context | Check | Pigment, Supply | Oxygenic photosynthesis. Test replacement of thylakoids per unit space, including mixed pigments and nights. |
| `nitrogenase` | Nitrogenase | Context | Trial | E9J, N, Marine | N₂ + ATP → ammonia. Recheck selection across ammonia and oxygen gradients after the scoring change. |
| `nitrogenfixingplastid` | Nitroplast | Open | Shared | N, Nitrogen | Same reaction class as nitrogenase. Compare host ATP costs and fixation under oxygen exposure after endosymbiosis. |
| `cytoplasm` | Cytoplasm | Open | Trial | E5.1, E6C, E7, G1 | Volume-dependent glucose → ATP and storage. Compare enzyme investment, cell volume and persistence after glucose withdrawal. |
| `acetogenesis` | Acetogenesis | Open | Trial | H1, H2 | Uses H₂ and CO₂. Compare the inherited pathway across origins and donor supplies. Test independent reacquisition after loss. |
| `hydrogenase` | Hydrogenase | Open | Open | ATP | Glucose → ATP. Test for a viable niche against ordinary glycolysis at fixed sugar and protein budgets. |
| `hydrogenosome` | Hydrogenosome | Open | Open | ATP | Same displayed fermentation as hydrogenase. Compare with both glycolysis and mitochondria across oxygen regimes. |
| `metabolosome` | Metabolosomes | Open | Open | ATP | Aerobic glucose → ATP. Check whether oxygen availability, protein cost and throughput allow coexistence with fermentation. |
| `mitochondrion` | Mitochondrion | Open | Open | ATP | Aerobic glucose → ATP. Test the transition from metabolosomes with equal maintenance budgets and variable oxygen. |
| `thermosynthase` | Thermosynthase | Context | Shared | E9D, Heat | Speculative heat → glucose. Check stored heat, temperature tolerance and the heat budget separately. |
| `thermoplast` | Thermoplast | Context | Shared | E9D, Heat | Speculative heat → glucose. Compare with thermosynthase only in a separate Heat-enabled panel. |
| `melanosome` | Melanosome | Open | Open | Radiation | Radiation → ATP plus shielding and UV tolerance. Isolate protection from the assumed energy return. |
| `bioluminescentVacuole` | Bioluminescent Vacuole | Open | Open | Traits | Consumes ATP and oxygen to make luciferase. Test whether a large oxygen bonus alone drives retention. |
| `oxytoxyProteins` | Toxisome | Open | Shared | Toxin, ATP | Bacterial toxin production. Compare all five payloads at equal expression after G1. |
| `oxytoxy` | Toxin Vacuole | Open | Check | Toxin | Toxin production and storage. Test whether different effects justify the identical oxygenated recipes. |
| `pilus` | Perforator Pilus | Open | Check | Toxin | Contact attack or injectisome. Compare contact delivery with free projectiles, controlling for toxin production. |
| `slimeJet` | Slime Jet | Open | Check | Toxin | Mucilage for escape or mucocyst defence. Compare both modes against ordinary swimming at matched carbon cost. |
| `flagellum` | Flagellum | Open | Open | Motion | Sustained propulsion. Compare with the slime jet and cilia across currents, including ATP use and prey encounters. |
| `cilia` | Cilia | Open | Check | Toxin, Motion | Turning and pulling prey. Isolate the pulling upgrade from ordinary turning and translation. |
| `chemoreceptor` | Chemoreceptor | Open | Check | Sensing | Detect resources. Compare matching and mismatched targets on actual patchy food, then compare with the collection score. |
| `signalingAgent` | Signaling Agent | Open | Open | Sensing | Communication. Compare predator and prey signalling benefits with the value of individual detection. |
| `vacuole` | Vacuole | Open | Check | Storage | Bulk and specialised storage. Separate reserve value from the pressure bonus under pulsed feeding. |
| `lysosome` | Lysosome | Open | Check | Digestion | Intracellular digestion. Vary prey membranes and compare digestion benefits with the cost of enzyme specialisation. |
| `bindingAgent` | Binding Agent | Open | Check | Groups | Binding between cells. Test group formation costs separately from inherited bacterial adhesion. |
| `nucleus` | Nucleus | Open | Check | Groups | Unlocks nucleated designs and contributes storage. Track access, establishment and sustained benefit of descendants separately. |
| `actomyosin` | Actomyosin | Open | Later | Motion | Multicellular contractility and turning. Compare with axon coordination at matched body plans. |
| `axon` | Axon | Open | Later | Motion | Multicellular coordination. Isolate the rotation benefit from actomyosin and the UV penalty. |
| `myofibril` | Myofibril | Open | Later | Motion | Macroscopic muscle. Compare with actomyosin in its own stage before deciding whether any role is redundant. |

## Modifier overlap and reachability

[The modifier registry](../simulation_parameters/microbe_stage/process_modifiers.json) contains **27** entries.
No two have the same source, target, operation, function and parameters together. Four groups share the
same target, operation, function and parameters while reading different inputs.

| Shared calculation | Where the distinction matters |
| --- | --- |
| `pressureSpeed`, `oxygenSpeed`, `uvSpeed` | Same 0.8 speed floor for three independent stress scores. Temperature has an additional bonus branch. |
| `oxygenHealth`, `uvHealth` | Same 0.5 floor. Pressure can grant a bonus and temperature has a different floor. |
| `oxygenResistanceCost`, `uvResistanceCost` | Same cost curve. Each investment is capped at 0.3 separately, then the costs add. |
| `biomeSupply`, `selfSupply`, `storedInput`, `outputSpace` | Same availability operation. Predictions select one supply model. Live cells apply the tightest inventory or storage bound. |

**Source and response.** Expression and development alter capacity before merging. Catalysis, substrate
preference and local adaptation affect the resulting rate. Whole-cell temperature tolerance and local
enzyme adaptation can both reward the same habitat. They act at different levels. A cold specialist may
also be a cold-tolerant cell. Test the two effects independently and together.

**Light.** Pigment yield uses spectrum. The ordinary ambient term uses available light.
`lightAntenna` replaces the ordinary sunlight response only for photoferrotrophy.
`ferrousIronSupply` constrains its patch production. `pumpTransport` applies once to combined rhodopsin
activity for organic uptake. Those three are the complete explicit `Modifiers` links on two reactions.
Other environmental factors follow the input flags and pigment. The [implementation](../src/microbe_stage/ProcessEnvironmentModifiers.cs)
keeps these targets separate. Never multiply the patch production and organic uptake rows into live ATP.

**Heat.** The [compound registry](../simulation_parameters/microbe_stage/compounds.json) marks temperature
and radiation as non-environmental. [Heat accumulation](../src/microbe_stage/systems/MicrobeHeatAccumulationSystem.cs)
adds temperature to storage. Both the prediction and live loops in [ProcessSystem](../src/microbe_stage/systems/ProcessSystem.cs)
call the thermal branch of `InputRate` only for environmental inputs. The shipped heat recipes therefore appear
to bypass `thermalResponse`. A direct formula test and a patch heat award cannot demonstrate a runtime curve effect.
Trace both carriers with a deliberately varied optimum before deciding whether to retire or reconnect it.

**Wild evolution.** [SimulationCache](../src/auto-evo/simulation/SimulationCache.cs) reads the protein factor.
[Calibration](../src/tools/EvolutionCalibration.cs) supplies preset quality and bias. No ordinary mutation writing
quality, bias or local protein optimum was found under `src/auto-evo`. Expression changes, staged innovations
and pigment switching have separate routes. Confirm that the trait can arise before interpreting selection on a preset.

## Process modifiers

| Registry ID | In game and target | Science | Auto-Evo | Evidence | Next decision |
| --- | --- | --- | --- | --- | --- |
| `systemExpression` | System expression · `SystemOutput` | Open | Trial | E5.1, E9H, Rates | Source capacity before merging. Compare low expression with removal while keeping tolerance bonuses and basal costs visible. |
| `pathwayDevelopment` | Pathway development · `SystemOutput` | Context | Trial | E9G–I, Access | Stage multiplier on each innovation. Separate stage, expression and investment, especially the jump from stage one to two. |
| `proteinCatalysis` | Catalytic efficiency · `ProcessSpeed` | Open | Trial | E5.1, Protein | Reaction speed. Recheck whether preset quality remains dominant after acquisition, protein cost and alternative uses of MP. |
| `substrateSpecialisation` | Substrate specialisation · `ProcessSpeed` | Open | Trial | E5.1, Protein | Affinity versus turnover. Repeat the glucose crossover for iron and sulfide with actual donor limits. |
| `environmentalSpecialisation` | Temperature and pH specialisation · `ProcessSpeed` | Open | Open | Protein | Local protein optimum. Compare residents and migrants with identical whole-cell tolerance across temperature and pH. |
| `pigmentEfficiency` | Pigment efficiency · `ProcessSpeed` | Context | Check | Pigment | Spectral yield for every pigmented reaction. Compare coexistence across water colours at equal photon supply. |
| `ambientSupply` | Ambient supply · `ProcessSpeed` | Context | Shared | E9F, Marine, Rates | Ordinary environmental input ratio. Vary light, CO₂, N₂ and oxygen separately, including excess above the reference. |
| `thermalResponse` | Thermosynthesis · `ProcessSpeed` | Context | Blocked | Heat, Rates | Heat optimum. Trace a real reaction through the modifier before tuning its curve. Test separately from the patch heat budget. |
| `lightAntenna` | Low-light capture · `ProcessSpeed` | Focused | Shared | E9F, Marine | Iron phototrophy only. Compare the saturating and ordinary light responses with identical photons and donor stock. |
| `hydrogenSupply` | Dissolved hydrogen · `ProcessSpeed` | Open | Shared | H1, H2 | Donor stock and input varied together. Isolate the half-saturation curve from the resource ceiling. |
| `oxygenInhibition` | Oxygen inhibition · `ProcessSpeed` | Open | Check | H1 | Compare sensitivity separately from cell-level tolerance and oxidation of the dissolved stock. |
| `ferrousIronSupply` | Dissolved iron supply · `PatchProduction` | Focused | Shared | E9F, E9O, Marine | Patch iron-dependent production. Vary the saturation point separately from the finite withdrawal limit. |
| `pumpTransport` | Light-assisted transport · `OrganicUptake` | Focused | Shared | E9G, Organic | Combined pump activity improves organic uptake. Hold light-driven ATP fixed and remove only the uptake benefit. |
| `biomeSupply` | External substrate · `ProcessSpeed` | Open | Open | Supply | Prediction without a self-supply solution. Trace which Auto-Evo calls use this fallback, especially when substrate is absent. |
| `selfSupply` | Internal production · `ProcessSpeed` | Open | Check | Supply | Solved internal supply replaces the fallback. Test a mixed producer through day and night without external glucose. |
| `storedInput` | Stored substrate · `ProcessSpeed` | Open | Live | Live | Inventory limit. Compare time spent substrate-starved with predicted throughput using the same cell. |
| `outputSpace` | Free storage space · `ProcessSpeed` | Open | Live | Live | Free storage limit. Compare product saturation under equal inputs with and without specialised storage. |
| `temperatureSpeed` | Temperature tolerance · `ProcessSpeed` | Open | Open | Tolerance | Whole-cell rate. Separate optimal temperature benefits from protein adaptation and thermal work. |
| `temperatureHealth` | Temperature and health · `Health` | Open | Open | Tolerance | Health penalty. Establish whether the health change independently affects selection or only live survival. |
| `temperatureOsmoregulation` | Temperature and osmoregulation · `Osmoregulation` | Open | Open | Tolerance | Maintenance cost. Measure the added burden with speed and health held fixed. |
| `pressureSpeed` | Pressure tolerance · `ProcessSpeed` | Open | Open | Tolerance | Whole-cell rate. Test changes across depth with equivalent resources and light. |
| `pressureHealth` | Pressure and health · `Health` | Open | Open | Tolerance | Health including the pressure bonus. Track a distinct survival effect alongside the general tolerance score. |
| `pressureOsmoregulation` | Pressure and osmoregulation · `Osmoregulation` | Open | Open | Tolerance | Maintenance cost. Check whether vacuole pressure protection overwhelms dedicated adaptation. |
| `oxygenSpeed` | Oxygen tolerance · `ProcessSpeed` | Open | Open | Tolerance | Oxygen stress. Separate toxicity from oxygen as a reactant for respiration and toxin production. |
| `oxygenHealth` | Oxygen and health · `Health` | Open | Open | Tolerance | Health under oxygen stress. Compare equal-speed cells with different resistance. |
| `oxygenResistanceCost` | Oxygen resistance upkeep · `ResistanceUpkeep` | Open | Open | Tolerance | Upkeep from invested resistance. Compare slider investment with resistance granted by systems. |
| `uvSpeed` | UV tolerance · `ProcessSpeed` | Open | Open | Tolerance | UV rate penalty. Control for the per-hex penalty when comparing differently expressed bacterial systems. |
| `uvHealth` | UV and health · `Health` | Open | Open | Tolerance | UV health penalty. Separate the health effect from reduced metabolism and radiation shielding. |
| `uvResistanceCost` | UV resistance upkeep · `ResistanceUpkeep` | Open | Open | Tolerance | Upkeep from invested UV resistance. Test the cap separately and together with oxygen resistance. |

## Organelle tolerance effects

These 21 numeric `ToleranceEffects` across 19 definitions feed tolerance scores. They are distinct from
the twelve named responses to those scores and investments. Each value needs its own evidence. A study
of the main reaction does not automatically justify the organelle's bonus or penalty.

| Carrier | Input | Raw change | Science | Auto-Evo | First comparison |
| --- | --- | ---: | --- | --- | --- |
| `nitrogenase` | `Oxygen` | -0.01 | Open | Open | Compare the penalty with the benefit of producing ammonia in low oxygen. |
| `oxytoxyProteins` | `Oxygen` | +0.005 | Open | Open | Is the bonus useful without an oxygen-consuming toxin? |
| `chromatophore` | `Oxygen` | +0.015 | Open | Open | Separate oxygen tolerance from oxygen production and UV protection. |
| `metabolosome` | `Oxygen` | +0.035 | Open | Open | Compare resistance investment with and without respiration. |
| `hydrogenase` | `Oxygen` | -0.04 | Open | Open | Does the penalty exclude fermentation before respiration is viable? |
| `hydrogenosome` | `Oxygen` | -0.07 | Open | Open | Compare with hydrogenase at equal carbon conversion. |
| `nitrogenfixingplastid` | `Oxygen` | -0.02 | Open | Open | Does the host pay a penalty twice when it also carries nitrogenase? |
| `mitochondrion` | `Oxygen` | +0.08 | Open | Open | Does this bonus dominate the transition from metabolosomes? |
| `oxytoxy` | `Oxygen` | +0.02 | Open | Open | Compare with the toxisome on an identical toxin mode. |
| `chloroplast` | `Oxygen` | +0.035 | Open | Open | Check combined resistance with mitochondria and thylakoids. |
| `bioluminescentVacuole` | `Oxygen` | +0.15 | Open | Open | Compare with the smaller mitochondrial bonus while controlling oxygen use. |
| `chromatophore` | `UV` | +0.05 | Open | Open | Separate direct protection from pigment choice and the UV cost of envelope area. |
| `chloroplast` | `UV` | +0.25 | Open | Open | Compare with thylakoids at equal useful light capture. |
| `cytoplasm` | `UV` | +0.025 | Open | Open | Measure basal UV protection across envelope areas. |
| `slimeJet` | `UV` | +0.06 | Open | Open | Check whether UV alone selects for jets without predation. |
| `melanosome` | `UV` | +0.35 | Open | Open | Separate UV tolerance, radiation shielding and energy gain. |
| `axon` | `UV` | -0.1 | Open | Open | Compare body plans with equal coordination in low and high UV. |
| `thermosynthase` | `TemperatureRange` | +2 | Open | Open | Test range gains when no thermal work is available. |
| `thermoplast` | `TemperatureRange` | +5 | Open | Open | Compare with thermosynthase at equal stored heat. |
| `vacuole` | `PressureTolerance` | +400000 | Open | Open | Separate pressure benefits from storage at fixed food supply. |
| `actomyosin` | `PressureTolerance` | +1000 | Open | Open | Compare rotation and pressure effects in a multicellular body plan. |

[Traits](../src/microbe_stage/MicrobeEnvironmentalToleranceCalculations.cs) currently sum contributions
per installed definition and apply a UV cost per hex. These loops do not weight each contribution by expression.
[Capacity and cost](../src/microbe_stage/BacterialPhysiology.cs) do depend on expression.
Compare absent, minimum and full expression at fixed morphology. Track tolerance scores, whole-cell speed,
survival, upkeep and competition. This is a possible incentive to keep traces of many systems.

The oxygen and UV upkeep rows use the resistance investment. The score rows also respond to organelle effects.
[Auto-Evo's tolerance pressure](../src/auto-evo/selection_pressure/EnvironmentalTolerancePressure.cs)
uses a general tolerance score. A health penalty in the inspector does not by itself prove an additional
mortality penalty in Auto-Evo.

## Evidence key

Experiment names below refer to local, untracked reports. Paths are relative to `reports/lab/`.
The linked protocols and the observations below remain useful in checkouts without those reports.
Results from different eras are not directly comparable. The [lab guide](evolution_lab.md) defines the scenarios.

| Record | What it tested and what remains uncertain |
| --- | --- |
| H1, H2 | `h1/results.md` and [hydrogen comparisons](evolution_lab.md#hydrogen-comparisons). Heat excluded, with and without light pathways. Zero supply preserves the enzyme burden. The original pre-H1 comparison also changes the niche and mutation pool. |
| E5.1 | `e51/findings.md` and [controlled competitions](evolution_lab.md#controlled-competitions). On glucose, high affinity won 16/16 low-stock trials, fast turnover 16/16 high-stock trials and preset quality 4 won 32/32. Mixed mineral investment won 16/16 mixed trials at that time. The later runoff cap changed the mineral result (`e6a1-final/findings.md`). |
| E6C, E7 | `e6c-verified/findings.md` compared an unchanged starter with a single sulfide system addition. `e7/findings.md` followed [reciprocal invasions](evolution_lab.md#reciprocal-invasions). Neither isolated the bundled glycolysis contribution. |
| E9D | `e9d/findings.md` compared normal and disabled [thermal work](auto_evo.md#hydrothermal-energy) with plume transport retained. Sulfide took 89.3% of awards in the no-Heat comparison. Heat remains speculative. |
| E9F | `e9f/findings.md` compared inherited access, immediate access and no initial iron. The [low-light and dissolved iron model](auto_evo.md#joint-light-and-dissolved-iron-allocation) cites a mechanism. Changes bundled in the experiment leave the separate response curves unresolved. |
| E9G, E9H | `e9g/findings.md` and `e9h/findings.md` compare pump stages, redox investment and access to oxygenic photosynthesis. The [rationale](auto_evo.md#iron-phototrophy-in-wild-lineages) covers light-assisted uptake and photosystem complexity. The game's ordered stages and thresholds are assumptions. |
| E9I | `e9i/findings.md` separated the protein from inherited eligibility. In 24 iron-only surface starts per arm, a stage-two pump alone led to 4 establishments, adding weak rusticyanin without history to 23 and history alone with the pump to 24. This tests access, not the necessity of the physical protein after acquisition. |
| E9J | `e9j/findings.md` compared [ammonia scoring](auto_evo.md#nitrogen-fixation-in-reproduction-scoring) and founder retries. Nitrogenase was present in 393/400 surviving reference worlds versus 17/490 with both changes. Ordinary mixed surface starts retained iron phototrophy in 20/24 worlds with both changes. Conditions reuse seeds. The counts are historical and the nitrogenase decline remains unresolved. |
| E9O | `e9o/findings.md` repriced donor demand using [published conversion estimates](evolution_lab.md#cost-per-cell-day) on 96 archived histories. The exercise examined mineral demand, with no new mutation search or carrier-specific comparison of bacterial and eukaryotic forms. |
| G1 | `g1/results.md` compares `c53dceda9` with G1 on seeds 101–112 and 2401–2412, ten 50 Myr steps per start. Both builds disabled Heat awards and placement of both thermal systems, retaining plumes. Starting-patch median cells/µL including extinctions went from 561 to 684 at vents and 0.897 to 0.416 in sunlit starts (21 epipelagic, 3 ice shelf). Stage-two or better iron phototrophy fell from 21 to 5 sunlit starts out of 24. The comparison covers the whole change to bacterial costs and capacity. |
| G1.2 | `g12/results.md` compares continuous [fitness comparisons](auto_evo.md#insert-step) with G1 on the same 48 no-Heat starts per build. All 24 vent starts survived in both. Sunlit survival fell from 18 to 16 of 24 and stage-two iron phototrophy from five to two. The identical-recipe yield discrepancy disappeared in all 75 stage-two contests. |
| N | [Abiotic nitrogen](auto_evo.md#dissolved-nitrogen-and-phosphorus) and [nutrient accounting](evolution_lab.md#nitrogen-and-phosphorus-demand) constrain the context. The ATP cost and oxygen sensitivity of each fixer still need separate review. |
| Organic | [Dissolved uptake](auto_evo.md#bacterial-uptake-of-dissolved-organics) and [particle digestion](auto_evo.md#extracellular-digestion-of-particles) have distinct E8C and E8D controls. Those predate the pump bonus and cannot validate its size. |

### Code and test references

The test names describe coverage in the checkout. The G1 results above refer to a separate matched run.

- **Access** — [BiochemicalHistory](../src/microbe_stage/BiochemicalHistory.cs) grants an inherited family
  from rusticyanin or chemosynthesizing proteins. [Normal placement](../src/auto-evo/mutations/CommonMutationFunctions.cs)
  excludes all three specialised pathways. [DevelopPhototrophy](../src/auto-evo/steps/ModifyExistingSpecies.cs)
  has special pump and iron proposals. [Thylakoids](../src/auto-evo/mutation_strategy/AddOrganelleAnywhere.cs)
  have an independent light requirement. No corresponding wild sulfur acquisition proposal was found.
- **Marine** — [MarineChemistryTests](../test/auto_evo.tests/MarineChemistryTests.cs) cover iron and oxygen,
  dim light, shared iron, inheritance, partial expression, surplus ATP and nitrogen fixation.
- **Rates, Protein** — [Registry tests](../test/code_tests/MicrobeStage.Tests/ProcessModifierRegistryTests.cs),
  [modifier tests](../test/microbe_stage.tests/ProcessModifierTests.cs) and
  [competition tests](../test/auto_evo.tests/MichePopulationTests.cs) check curves and calculation order.
  `m34/comparison.md` records 118,692 equal numerical results during migration. That is regression evidence only.
- **Live, Supply** — [Live process tests](../test/microbe_stage.tests/ProcessSpeedTests.cs) exercise all three
  innovations and storage. [Self-supply tests](../test/auto_evo.tests/SimulationCacheSelfSupplyTests.cs)
  exercise internal production. [Inspector tests](../test/microbe_stage.tests/ProcessInspectionTests.cs)
  cover profiles, live capture and patch estimates.
- **Pigment** — [PhotosynthesisTests](../test/microbe_stage.tests/PhotosynthesisTests.cs) compare spectra
  and mutation back to green. [Mutation choices](../src/auto-evo/selection_pressure/CompoundConversionEfficiencyPressure.cs)
  include red, purple and the default. A pigment choice is different from a new carbon-fixation pathway.
- **Toxin** — [Predation roles](../test/auto_evo.tests/SimulationCachePredationRoleTests.cs) distinguish
  perforation, injection, toxin payloads, slime, mucocysts and pulling cilia. [Tool scores](../test/auto_evo.tests/SimulationCachePredationToolsRawScoresTests.cs)
  check specialised effects. The five modes are cytotoxin, oxytoxy, macrolide, channel inhibitor and oxygen inhibitor.
- **Storage, Sensing, Digestion** — [Chunk pressure](../test/auto_evo.tests/ChunkCompoundPressureTests.cs)
  covers receptors and generic storage. [Initial compounds](../test/auto_evo.tests/InitialCompoundsFinalizationTests.cs)
  covers specialised vacuoles. [Predation scoring](../test/auto_evo.tests/SimulationCachePredationScoreTests.cs)
  checks digestive compatibility. Signalling enters [predator and prey scores](../src/auto-evo/simulation/SimulationCache.cs).
- **Groups, Motion** — [Removal tests](../test/auto_evo.tests/RandomOrganelleRemovalTests.cs) check which
  nuclei and binding agents can be removed. [Body-plan calculations](../src/multicellular_stage/CellBodyPlanInternalCalculations.cs)
  distinguish actomyosin and axons. The [rotation test](../test/multicellular_stage.tests/MulticellularRotationTests.cs)
  checks movement. Bacterial adhesion trials provide no evidence for the binding agent's evolutionary cost.
- **Tolerance, Traits** — [Tolerance effects](#organelle-tolerance-effects) and
  [response calculations](../src/microbe_stage/ToleranceModifiers.cs) are tracked separately.
- **Radiation** — [Irradiation](../src/microbe_stage/systems/IrradiationSystem.cs) supplies a stored input.
  A [study of ATP in melanised yeast](https://pubmed.ncbi.nlm.nih.gov/21944206/) cautions against inferring
  an ATP yield from a radiation response. Test the positive yield assumption explicitly.
- **Iron, Sulfur, ATP, Nitrogen, Heat** — see [iron](#iron), [priorities](#highest-priorities),
  [ATP](#atp) and [modifier reachability](#modifier-overlap-and-reachability).

## Updating this tracker

1. Use the exact registry ID. Check every default and upgrade reaction. Keep systems without reactions
   and later-stage definitions in the inventory. A new pigment or toxin can change overlap without changing
   the number of organelles.
2. Record the source, organism or environment, proposed mechanism, supported range and any unmeasured
   assumptions. Update **Science** independently of the simulation result.
3. Separate a wild acquisition test from a controlled competition with the trait supplied. For early-ocean
   comparisons, favour matched seeds, no Heat and at most ten 50 Myr steps. Give speculative thermal work
   its own explicit control. Record the revision, treatment, starting state, denominators and report path.
4. Compare establishment and persistence, actual resource awards, occupied-patch cells/µL and costs.
   The [modifier export](evolution_lab.md#inspecting-metabolic-reactions) gives post-selection potential.
   Use the resource ledger for actual awards. A living carrier may be fed by another system.
5. Record a decision in the last column when justified, with a link to the evidence and a condition that
   should reopen the question. Recount the summary after changing a status. Preserve earlier findings
   when the underlying rules change.
