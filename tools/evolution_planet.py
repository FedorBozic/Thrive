"""World-wide resource accounting on frozen evolution lab censuses. Standard library only."""
import math
from collections import defaultdict
from typing import NamedTuple

if __package__:
    from .evolution_turnover import DAYS, ENERGY_PER_BIOMASS, Rates
else:
    from evolution_turnover import DAYS, ENERGY_PER_BIOMASS, Rates


class Experiment(NamedTuple):
    mixing: float = 1.0
    recovery: float = 1 - 0.92 ** (1 / 30)
    burial: float = 0.01
    weathering: bool = True
    food: bool = True
    fixed: bool = False
    mineral_days: int = 1
    iron_mixing: float = 1.0
    phosphate_mixing: float = 1.0
    annual_p: float | None = None
    annual_iron: float | None = None


# The reference runs at every census. Compare assumptions at the requested endpoint.
TRIALS = {"Coupled": Experiment(), "FixedAwards": Experiment(fixed=True),
          "NoGeology": Experiment(recovery=0, weathering=False),
          "FastGeology": Experiment(recovery=0.08), "SlowMixing": Experiment(mixing=0.2),
          "NoBurial": Experiment(burial=0), "NoFood": Experiment(food=False),
          "MonthlyDraw": Experiment(mineral_days=30), "AnnualDraw": Experiment(mineral_days=365)}
RATES = Rates()
ENERGY_SOURCES = ("light", "ironLight", "iron", "sulfide", "deposit", "glucose", "ambient", "dom", "pom", "prey")
# Modern residence time used only to set the order of magnitude of external P input.
WEATHERING_YEARS = 20000


def reconcile(actual, expected, name):
    if not math.isclose(actual, expected, rel_tol=1e-9, abs_tol=1e-10):
        raise ValueError(f"Unbalanced {name}: {actual} vs {expected}")


def feeding_plan(sample, reference, mineral_cost=None):
    """Keep awards with their selected recipients. Convert energy to equivalent supported cells."""
    accounting = sample["Accounting"]
    residents = {p["ID"]: {int(k): v for k, v in p["Population"].items() if v} for p in sample["Patches"]}
    cohorts = {(r["Patch"], r["ID"], r["Founder"]): r for r in accounting["Outcomes"]
               if r.get("SettledDensity", r["Population"]) and r["ID"] in residents[r["Patch"]]}
    plans = {i: {} for i in reference}
    capacity = defaultdict(int)
    size = defaultdict(int)
    for (i, _, _), row in cohorts.items():
        capacity[i] += row["Capacity"]
        size[i] += row.get("SettledDensity", row["Population"])
    changes = {(r["Patch"], r["Compound"], r["Chunk"]): r for r in accounting["ResourceChanges"]}
    scales = {(r["Patch"], r["Compound"]): r["MicromolarPerUnit"] for r in accounting.get("Water", [])}
    # One shared Fe(II) draw for direct metabolism and iron-dependent sunlight.
    # Each entry contains requested stock, usable energy, and supported cells.
    for b in accounting["Budgets"]:
        i = b["Patch"]
        if not b["Allocated"] or not size[i]:
            continue
        compound, chunk = b["Compound"], b["Chunk"]
        # Each strike has its own award even when the same hunter also feeds conventionally.
        # Match that exact published float once. Identical awards are interchangeable.
        strikes = {}
        if b["IsPrey"] and accounting.get("MetabolicInjector"):
            strikes = {(s["ID"], s["Founder"], s["Energy"]): s for s in b["Hunt"]["Injectors"] or []}
        for a in b["Awards"]:
            cohort = cohorts.get((i, a["ID"], a["Founder"]))
            if not cohort or not cohort["Capacity"] or not a["Energy"]:
                continue
            conversion = cohort["Capacity"] / cohort["Energy"]
            if a.get("DonorPicomoles", 0) > 0:
                donor = a["Donor"]
                draw = a["DonorPicomoles"] / scales[i, donor]
                key = {"Iron": "iron", "Hydrogensulfide": "sulfide", "Hydrogen": "hydrogen"}[donor]
                if donor == "Iron" and compound == "Sunlight":
                    key = "ironLight"
                if mineral_cost is not None:
                    draw = mineral_cost(cohort, key, False, a["Energy"] * conversion, draw)
                add_source(plans[i], key, draw, a["Energy"], conversion)
                continue
            iron = min(a["Energy"], a.get("IronEnergy", 0))
            # The award uses single precision. Avoid inventing a renewable solar
            # component from rounding an entirely iron-dependent award.
            if math.isclose(iron, a["Energy"], rel_tol=1e-7):
                iron = a["Energy"]
            energy = a["Energy"] - iron
            if iron:
                draw = iron / 1000
                if mineral_cost is not None:
                    draw = mineral_cost(cohort, "ironLight", False, iron * conversion, draw)
                add_source(plans[i], "ironLight", draw, iron, conversion)
            if not energy:
                continue
            if b["IsPrey"]:
                hunt = b["Hunt"]
                prey = cohorts.get((i, hunt["Prey"], hunt["PreyFounder"]))
                if prey:
                    key = ("prey", hunt["Prey"], hunt["PreyFounder"], hunt["Biomass"])
                    limit = prey.get("SettledDensity", prey["Population"]) / size[i]
                    strike = strikes.pop((a["ID"], a["Founder"], a["Energy"]), None)
                    if strike:
                        # A metabolic award already pays for the glucose used. Neither deaths
                        # nor ingestion can be reconstructed from the ordinary catch price.
                        draw, used = strike["Kills"], strike["Carbon"]
                    else:
                        draw = energy / hunt["EnergyPerKill"]
                        used = 0.70 * draw
                        energy *= 0.70
                    add_source(plans[i], key, draw, energy, conversion, limit)
                    if accounting.get("MetabolicInjector"):
                        totals = plans[i][key]
                        if len(totals) == 4:
                            totals.append(0.0)
                        totals[4] += used
            elif compound in ("DOM", "POM"):
                draw = (a["OrganicWithdrawal"] if accounting.get("OrganicImportVersion") else
                        energy / (0.72 if compound == "DOM" else 0.468))
                add_source(plans[i], compound.lower(), draw, energy, conversion)
            elif compound in ("Sunlight", "Temperature", "Radiation"):
                key = "light" if compound == "Sunlight" else ("ambient", compound)
                add_source(plans[i], key, 0, energy, conversion)
            elif b["MaxWithdrawal"] > 0:
                draw = b["MaxWithdrawal"] * energy / b["Available"]
                if mineral_cost is not None and compound in ("Iron", "Hydrogensulfide", "Hydrogen"):
                    pathway = {"Iron": "iron", "Hydrogensulfide": "sulfide", "Hydrogen": "hydrogen"}[compound]
                    draw = mineral_cost(cohort, pathway, bool(chunk), energy * conversion, draw)
                if chunk:
                    key = ("deposit", chunk, compound)
                    add_source(plans[i], key, draw, energy, conversion, changes[i, compound, chunk]["After"])
                else:
                    key = {"Iron": "iron", "Hydrogensulfide": "sulfide",
                           "Hydrogen": "hydrogen", "Glucose": "glucose"}[compound]
                    add_source(plans[i], key, draw, energy, conversion)
            else:
                raise ValueError(f"Unclassified ecological energy source {compound}")
    return plans, capacity, size


def add_source(plan, key, draw, energy, conversion, limit=0):
    totals = plan.setdefault(key, [0.0, 0.0, 0.0, limit])
    totals[0] += draw
    totals[1] += energy
    totals[2] += energy * conversion


class Community:
    """A local mixture of the recorded feeding strategies. All stores belong to this replay."""

    def __init__(self, patch, stock, carbon, plan, capacity, assessed, settings):
        self.id = patch["ID"]
        self.cells = sum(patch["Population"].values())
        self.assessed = bool(assessed)
        self.capacity = capacity
        self.quota = stock["live"] / self.cells if self.cells else 0
        self.live = stock["live"]
        self.detritus = stock["dom"] + stock["pom"] + stock["food"]
        self.dom = carbon["Dissolved"]
        self.pom = carbon["Particulate"]
        self.initial_carbon = self.dom + self.pom
        self.mass = patch["Biomass"] / self.cells if self.cells else 0
        cloud = patch["Compounds"].get("Glucose", {})
        self.glucose = cloud.get("Amount", 0) * cloud.get("Density", 0)
        self.initial_glucose = self.glucose
        # H₂ is already in pmol/µL. Keep it separate from the Fe and sulfide pickup units.
        self.hydrogen = self.initial_hydrogen = patch.get("DissolvedHydrogen", 0)
        self.hydrogen_input = patch.get("HydrogenInput", 0)
        exposed = patch["Biome"] in ("Tidepool", "Coastal", "Estuary", "Epipelagic")
        oxygen = patch["Compounds"].get("Oxygen", {}).get("Ambient", 0)
        self.hydrogen_loss = (0.08 if exposed else 0.04) + 0.4 * min(1, max(0, oxygen))
        self.sources = []
        self.ingestion = {}
        self.deposits = {}
        self.fe_request = 0
        self.earned = defaultdict(float)
        self.flows = defaultdict(float)
        # The post-migration census may have a different average mass from the
        # selected population. Respect both the cohort counts and total dead mass.
        prey_mass = sum(key[-1] * values[3] for key, values in plan.items()
                        if isinstance(key, tuple) and key[0] == "prey")
        for key, values in plan.items():
            draw, energy, supported, limit = values[:4]
            kind = key[0] if isinstance(key, tuple) else key
            if not settings.food and kind in ("dom", "pom", "prey"):
                continue
            # Vary only the draw needed to fund one day of the same mineral award.
            if kind in ("iron", "ironLight", "sulfide", "deposit"):
                draw /= settings.mineral_days
            if kind in ("iron", "ironLight"):
                self.fe_request += draw
            if kind == "deposit":
                self.deposits[key] = limit
            if kind == "prey":
                if prey_mass > self.mass:
                    limit *= self.mass / prey_mass
                self.ingestion[key] = values[4] / draw if len(values) > 4 else 0.70
            self.sources.append((kind, key, draw, energy, supported, limit))
        self.initial_deposits = sum(self.deposits.values())
        if self.cells and (self.quota <= 0 or self.mass <= 0):
            raise ValueError("Missing biomass for resident cells")

    def feed(self, cells, iron, sulfur):
        """Limit all claims before settlement. Each donor pays at most its available stock."""
        fractions = []
        supported = 0.0
        for kind, key, draw, energy, cap, limit in self.sources:
            if kind in ("ironLight", "iron"):
                fraction = min(1, 0.18 * iron / self.fe_request)
            elif kind == "sulfide":
                fraction = min(1, 0.18 * sulfur / draw)
            elif kind == "hydrogen":
                fraction = min(1, 0.18 * self.hydrogen / draw)
            elif kind == "deposit":
                fraction = min(1, 0.12 * self.deposits[key] / draw)
            elif kind == "glucose":
                fraction = min(1, self.glucose / draw)
            elif kind == "dom":
                fraction = min(1, 0.5 * self.dom / draw)
            elif kind == "pom":
                fraction = min(1, 0.4 * self.pom / draw)
            elif kind == "prey":
                fraction = min(1, RATES.turnover * cells * limit / draw)
            else:
                fraction = 1.0
            fractions.append(fraction)
            supported += fraction * cap

        # Do not harvest enough for thousands of cells if only a handful can use it.
        possible = cells * (1 - RATES.turnover + RATES.uptake / self.quota)
        use = min(1, possible / supported) if supported else 0
        fe = hs = primary = ingested = shared = 0.0
        for (kind, key, draw, energy, _, _), fraction in zip(self.sources, fractions, strict=True):
            amount = draw * fraction * use
            award = energy * fraction * use
            if kind in ("ironLight", "iron"):
                fe += amount
            elif kind == "sulfide":
                hs += amount
            elif kind == "hydrogen":
                self.hydrogen -= amount
                self.flows["hydrogenUsed"] += amount
            elif kind == "deposit":
                self.deposits[key] -= amount
                self.flows["depositUsed"] += amount
            elif kind == "glucose":
                self.glucose -= amount
                self.flows["glucoseUsed"] += amount
            elif kind == "dom":
                self.dom -= amount
                self.flows["domTaken"] += amount
            elif kind == "pom":
                self.pom -= amount
                shared += amount * 0.35
                self.flows["pomTaken"] += amount * 0.65
            elif kind == "prey":
                self.flows["preyTaken"] += amount
                self.flows["preyMass"] += amount * key[-1]
                ingested += amount * key[-1] * self.ingestion[key]
            if kind in ("light", "ironLight", "sulfide", "hydrogen") or (
                    kind in ("deposit", "ambient") and key[-1] in ("Hydrogensulfide", "Temperature")):
                primary += award
            self.earned[kind] += award
        self.dom += shared
        self.flows["ironUsed"] += fe
        self.flows["sulfideUsed"] += hs
        self.flows["ingested"] += ingested
        return supported * use, fe, hs, primary, ingested

    def renew_hydrogen(self, opening):
        lost = opening * self.hydrogen_loss
        self.hydrogen += self.hydrogen_input - lost
        self.flows["hydrogenLost"] += lost
        self.flows["hydrogenInput"] += self.hydrogen_input

    def advance(self, water, iron, sulfur, fixed):
        """Run one day. P follows structural biomass independently of edible carbon."""
        opening = self.hydrogen
        if not self.assessed:
            self.renew_hydrogen(opening)
            return water, iron, sulfur
        cells = self.live / self.quota
        deaths = cells * RATES.turnover
        if fixed:
            # Matched upper comparison only. Supply energy externally, without inventing food.
            capacity, fe, hs, primary, eaten = self.capacity, 0, 0, 0, 0
        else:
            capacity, fe, hs, primary, eaten = self.feed(cells, iron, sulfur)
        production = min(water / self.quota, max(0, capacity - (cells - deaths)),
                         min(cells, capacity) * RATES.uptake / self.quota * water / (RATES.half + water))
        paid = production * self.quota
        dead = deaths * self.quota
        self.live = self.live - dead + paid
        self.detritus += dead
        self.flows["uptake"] += paid
        self.flows["deaths"] += deaths

        # Only unconsumed material decays. New exudate and debris arrive after feeding.
        decay = (self.dom + self.pom) * RATES.processing
        self.dom *= 1 - RATES.processing
        self.pom *= 1 - RATES.processing
        residue = deaths * self.mass - eaten
        exudate = primary * 0.10 / (0.90 * ENERGY_PER_BIOMASS)
        self.dom += 0.35 * residue + exudate
        self.pom += 0.65 * residue
        self.flows["decay"] += decay
        self.flows["debris"] += residue
        self.flows["exudate"] += exudate
        self.renew_hydrogen(opening)
        return water - paid, iron - fe, sulfur - hs

    def check(self):
        f = self.flows
        reconcile(self.initial_glucose, self.glucose + f["glucoseUsed"], "glucose")
        reconcile(self.initial_hydrogen + f["hydrogenInput"] + f["hydrogenExchange"],
                  self.hydrogen + f["hydrogenUsed"] + f["hydrogenLost"], "hydrogen")
        reconcile(self.initial_deposits, sum(self.deposits.values()) + f["depositUsed"], "deposits")
        reconcile(self.initial_carbon + f["debris"] + f["exudate"],
                  self.dom + self.pom + f["domTaken"] + f["pomTaken"] + f["decay"], "organic food")
        reconcile(f["deaths"] * self.mass, f["debris"] + f["ingested"], "prey")
        for kind, _, draw, energy, _, _ in self.sources:
            if kind in ("dom", "pom"):
                captured = draw * (0.65 if kind == "pom" else 1)
                reconcile(self.earned[kind], energy / captured * f[kind + "Taken"], kind + " energy")
        if min(self.live, self.dom, self.pom, self.glucose, self.hydrogen, *self.deposits.values()) < -1e-12:
            raise ValueError("Negative food or biomass inventory")


def mix(water, iron, sulfur, links, iron_mixing=1.0, phosphate_mixing=1.0):
    """One signed transfer per edge, read from an immutable opening inventory."""
    p, fe, hs = water.copy(), iron.copy(), sulfur.copy()
    for i, j, f in links:
        amount = f * phosphate_mixing * (water[i] - water[j])
        p[i] -= amount
        p[j] += amount
        amount = f * iron_mixing * (iron[i] - iron[j])
        fe[i] -= amount
        fe[j] += amount
        amount = f * (sulfur[i] - sulfur[j])
        hs[i] -= amount
        hs[j] += amount
    return p, fe, hs


def seabed(sites, patches):
    """Settle exported P within its own region. Isolated habitats have local sediment."""
    targets = []
    for patch in patches:
        site = sites[patch["ID"]]
        candidates = [j for j, other in enumerate(patches) if other["Biome"] == "Seafloor" and
                      sites[other["ID"]]["Region"] == site["Region"]]
        targets.append(candidates or [len(targets)])
    return targets


class Planet:
    """A diagnostic, equal-volume sample per patch. All inputs are detached census data."""

    def __init__(self, sample, initial, stocks, links, mineral_cost=None):
        self.sample = sample
        self.patches = sorted(sample["Patches"], key=lambda p: p["ID"])
        index = {p["ID"]: j for j, p in enumerate(self.patches)}
        self.reference = {r["patch"]: r for r in stocks if r["scenario"] == "Reference"}
        self.plans, self.capacities, self.selected = feeding_plan(sample, self.reference, mineral_cost)
        self.bottom = seabed({s["ID"]: s for s in sample["Reservoir"]["Sites"]}, self.patches)
        self.links = [(index[i], index[j], fraction / 8) for i, j, fraction in links]
        self.hydrogen = any("DissolvedHydrogen" in p for p in self.patches)
        self.hydrogen_links = []
        if self.hydrogen:
            sites = {s["ID"]: s["Adjacent"] for s in sample["Reservoir"]["Sites"]}
            self.hydrogen_links = [(index[i], index[j], 0.01 / max(len(adjacent), len(sites[j])))
                                   for i, adjacent in sites.items() for j in adjacent if i < j]
        self.targets = []
        self.inlets = []
        for j, p in enumerate(self.patches):
            start = initial[p["ID"]]
            anoxic = p["Compounds"].get("Oxygen", {}).get("Ambient", 0) <= 0.01
            iron = start["DissolvedIron"] if anoxic and p["Biome"] in ("Vents", "Seafloor", "Cave") else 0
            sulfur = start["DissolvedSulfide"]
            if iron or sulfur:
                self.targets.append((j, iron, sulfur))
            if p["Biome"] in ("Tidepool", "Coastal", "Estuary"):
                self.inlets.append(j)
        self.weathering = math.fsum(p["DissolvedPhosphate"] * p["MicromolarPerUnit"]
                                    for p in initial.values()) / (DAYS * WEATHERING_YEARS)

    def run(self, name, settings, years):
        sites = []
        for p in self.patches:
            i = p["ID"]
            sites.append(Community(p, self.reference[i], self.sample["Reservoir"]["Stocks"][str(i)],
                                   self.plans[i], self.capacities[i], self.selected[i], settings))
        active = [(i, s) for i, s in enumerate(sites) if s.assessed]
        n = len(sites)
        water = [self.reference[s.id]["closing"] for s in sites]
        iron = [p["DissolvedIron"] for p in self.patches]
        sulfur = [p["DissolvedSulfide"] for p in self.patches]
        links = [(i, j, f * settings.mixing) for i, j, f in self.links]
        # An explicit input is an annual concentration averaged across equal patch volumes.
        supply = self.weathering if settings.annual_p is None else settings.annual_p * n / DAYS
        weather = supply if settings.weathering and self.inlets else 0
        # A geological ceiling limits only newly supplied iron. Existing stocks still mix freely.
        iron_budget = None
        if settings.annual_iron is not None:
            iron_budget = settings.annual_iron * n / (DAYS * self.patches[0]["MicromolarPerUnit"])
        sediment = [0.0] * n
        buried = [0.0] * n
        deposited = [0.0] * n
        released = [0.0] * n
        recycled = [0.0] * n
        imported = [0.0] * n
        exchange = [0.0] * n
        initial_p = [w + s.live + s.detritus for w, s in zip(water, sites, strict=True)]
        start_fe, start_hs = math.fsum(iron), math.fsum(sulfur)
        supplied_fe, supplied_hs = [0.0] * n, [0.0] * n
        rows = []
        # Empty patches can contain material from recently lost populations.
        decaying = [i for i, s in enumerate(sites) if s.detritus or s.assessed]
        bottoms = set(j for i in decaying for j in self.bottom[i])
        for year in range(1, years + 1):
            day_start = [s.live / s.quota if s.assessed else 0 for s in sites]
            days = [0.0] * n
            for _ in range(DAYS):
                # Apply only old material today. New deaths enter tomorrow's processing pool.
                old = [sites[i].detritus * RATES.processing for i in decaying]
                if self.hydrogen:
                    opening = [s.hydrogen for s in sites]
                    for s in sites:
                        if not s.assessed:
                            s.renew_hydrogen(s.hydrogen)
                for i, s in active:
                    water[i], iron[i], sulfur[i] = s.advance(water[i], iron[i], sulfur[i], settings.fixed)
                    days[i] += s.live / s.quota
                for i, j, rate in self.hydrogen_links:
                    delta = rate * settings.mixing * (opening[j] - opening[i])
                    sites[i].hydrogen += delta
                    sites[j].hydrogen -= delta
                    sites[i].flows["hydrogenExchange"] += delta
                    sites[j].flows["hydrogenExchange"] -= delta
                previous = water
                water, iron, sulfur = mix(previous, iron, sulfur, links, settings.iron_mixing,
                                         settings.phosphate_mixing)
                for i in range(n):
                    exchange[i] += water[i] - previous[i]
                for i in self.inlets:
                    water[i] += weather / len(self.inlets)
                    imported[i] += weather / len(self.inlets)
                iron_recovery = settings.recovery
                if iron_budget is not None:
                    deficit = math.fsum(max(0, target - iron[i]) for i, target, _ in self.targets)
                    if deficit > 0:
                        iron_recovery = min(iron_recovery, iron_budget / deficit)
                for i, target_fe, target_hs in self.targets:
                    fe = iron_recovery * max(0, target_fe - iron[i])
                    hs = settings.recovery * max(0, target_hs - sulfur[i])
                    iron[i] += fe
                    sulfur[i] += hs
                    supplied_fe[i] += fe
                    supplied_hs[i] += hs
                # Return 1% of labile sediment daily. Newly settled particles must wait.
                for i in bottoms:
                    amount = sediment[i] * 0.01
                    sediment[i] -= amount
                    released[i] += amount
                    water[i] += amount
                for i, amount in zip(decaying, old, strict=True):
                    sites[i].detritus -= amount
                    sinking = amount * RATES.export
                    recycled[i] += amount - sinking
                    water[i] += amount - sinking
                    targets = self.bottom[i]
                    for j in targets:
                        part = sinking / len(targets)
                        deposited[j] += part
                        buried[j] += part * settings.burial
                        sediment[j] += part * (1 - settings.burial)
            if min(*water, *iron, *sulfur, *sediment) < -1e-12:
                raise ValueError("Overdrawn planetary stock")
            reconcile(math.fsum(exchange), 0, "net exchange")
            reconcile(math.fsum(s.flows["hydrogenExchange"] for s in sites), 0, "hydrogen exchange")
            reconcile(math.fsum(deposited), sum(recycled) * RATES.export / (1 - RATES.export), "settling")
            reconcile(start_fe + sum(supplied_fe), math.fsum(iron) + sum(s.flows["ironUsed"] for s in sites), "iron")
            reconcile(start_hs + sum(supplied_hs), math.fsum(sulfur) + sum(s.flows["sulfideUsed"] for s in sites), "sulfide")
            for i, s in enumerate(sites):
                s.check()
                sinking = recycled[i] * RATES.export / (1 - RATES.export)
                end = water[i] + s.live + s.detritus + sediment[i] + buried[i]
                expected = initial_p[i] + imported[i] + exchange[i] + deposited[i] - sinking
                reconcile(expected, end, "patch P")
                if year not in (1, years - 1, years):
                    continue
                rows.append(dict(seed=self.sample["Seed"], generation=self.sample["Generation"], scenario=name,
                                 year=year, patch=s.id, biome=self.patches[i]["Biome"], assessed=int(s.assessed),
                                 initialFe=self.patches[i]["DissolvedIron"], initialS=self.patches[i]["DissolvedSulfide"],
                                 initialDeposit=s.initial_deposits, initialGlucose=s.initial_glucose,
                                 initialCarbon=s.initial_carbon, decay=s.flows["decay"],
                                 debris=s.flows["debris"], exudate=s.flows["exudate"],
                                 cells=s.cells, startingCells=day_start[i], meanCells=days[i] / DAYS,
                                 endCells=s.live / s.quota if s.assessed else 0, energyCeiling=s.capacity,
                                 initialP=initial_p[i], water=water[i], live=s.live, organic=s.detritus,
                                 exchange=exchange[i], weathered=imported[i], recycled=recycled[i], sinking=sinking,
                                 deposited=deposited[i], sediment=sediment[i], released=released[i], buried=buried[i],
                                 residual=expected - end, ironStock=iron[i], sulfideStock=sulfur[i],
                                 ironInput=supplied_fe[i], sulfideInput=supplied_hs[i],
                                 depositStock=sum(s.deposits.values()), glucoseStock=s.glucose,
                                 domStock=s.dom, pomStock=s.pom, depositUsed=s.flows["depositUsed"],
                                 glucoseUsed=s.flows["glucoseUsed"],
                                 **{k: s.flows[k] for k in ("uptake", "deaths", "ironUsed", "sulfideUsed",
                                                           "domTaken", "pomTaken", "preyTaken", "preyMass")},
                                 **{k: s.earned[k] for k in ENERGY_SOURCES}))
                if self.hydrogen:
                    rows[-1].update(hydrogen=s.earned["hydrogen"], hydrogenStock=s.hydrogen,
                                    hydrogenInput=s.flows["hydrogenInput"], hydrogenUsed=s.flows["hydrogenUsed"],
                                    hydrogenLost=s.flows["hydrogenLost"], hydrogenExchange=s.flows["hydrogenExchange"])
        return rows


def replacement_density(rows):
    """Scale the last year's mean to recurring inputs at the observed mix and yield."""
    last = [r for r in rows if r["year"] == 10]
    prior = [r for r in rows if r["year"] == 9]

    def annual(key):
        return max(0, math.fsum(r[key] for r in last) - math.fsum(r[key] for r in prior))

    def coverage(source, use):
        cost = annual(use)
        return min(1, annual(source) / cost) if cost else 1

    # Count external production once. Secondary feeding is supported by that production,
    # and neither organic stores nor finite mineral deposits are recurring inputs.
    light = annual("light") + annual("ambient")
    iron = annual("iron") + annual("ironLight")
    sulfide = annual("sulfide")
    total = light + iron + sulfide + annual("deposit") + annual("glucose")
    replenished = light + iron * coverage("ironInput", "ironUsed") + sulfide * coverage("sulfideInput", "sulfideUsed")
    if last and "hydrogen" in last[0]:
        total += annual("hydrogen")
        if used := annual("hydrogenUsed"):
            renewal = max(0, annual("hydrogenInput") - annual("hydrogenLost"))
            replenished += annual("hydrogen") * min(1, renewal / used)
    energy = replenished / total if total else 0
    phosphorus = coverage("weathered", "buried")
    density = math.fsum(r["meanCells"] for r in last) / len(last)
    return dict(mean=density, energy=energy, phosphorus=phosphorus, supported=density * min(energy, phosphorus))


def planet_metrics(sample, initial, stocks, links, endpoint):
    """Average over equal-volume patches, including empty water. Hold pending arrivals separately."""
    planet = Planet(sample, initial, stocks, links)
    rows = planet.run("Coupled", TRIALS["Coupled"], 10 if endpoint else 1)
    if endpoint:
        for name, settings in TRIALS.items():
            if name != "Coupled":
                rows.extend(planet.run(name, settings, 10))
    reference = [r for r in rows if r["scenario"] == "Coupled" and r["year"] == 1]
    n = len(reference)
    metrics = dict(planetOpening=sum(r["cells"] for r in reference if r["assessed"]) / n,
                   planetPending=sum(r["cells"] > 0 and not r["assessed"] for r in reference))
    for key in ("endCells", "meanCells", "buried", "weathered", "recycled", "sediment", "water"):
        metrics["planet" + key[0].upper() + key[1:]] = math.fsum(r[key] for r in reference) / n
    if endpoint:
        estimates = {name: replacement_density([r for r in rows if r["scenario"] == name])
                     for name, settings in TRIALS.items() if not settings.fixed}
        metrics["planetScenarios"] = estimates
        metrics["planetSupported"] = estimates["Coupled"]["supported"]
    return metrics, rows
