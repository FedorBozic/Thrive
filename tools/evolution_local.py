"""Local concentration budgets for archived evolution lab communities. No planet inventory."""
import argparse
import copy
import math
import statistics
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path
from typing import NamedTuple

if __package__:
    from .evolution_calibration import MineralCost, Yields, jobs, read_stocks, snapshot, write_table
    from .evolution_planet import (Community, DAYS, ENERGY_PER_BIOMASS, Experiment, RATES, feeding_plan,
                                   reconcile, seabed)
else:
    from evolution_calibration import MineralCost, Yields, jobs, read_stocks, snapshot, write_table
    from evolution_planet import (Community, DAYS, ENERGY_PER_BIOMASS, Experiment, RATES, feeding_plan,
                                  reconcile, seabed)


class Trial(NamedTuple):
    hydrothermal: float = 1
    sedimentary: float = 1
    continental: float = 1
    ocean: float = 1
    dilution: bool = True
    vertical: float = 1
    burial: float = 0.01
    vent_delivery: float = 0.001
    bed_delivery: float = 0.1


# Change one assumption per comparison. See doc/evolution_lab.md for units and limitations.
TRIALS = {
    "Local": Trial(),
    "NoHydrothermal": Trial(hydrothermal=0),
    "NoSedimentary": Trial(sedimentary=0),
    "NoContinental": Trial(continental=0),
    "NoDilution": Trial(dilution=False),
    "LowVentDelivery": Trial(vent_delivery=0.0001),
    "HighVentDelivery": Trial(vent_delivery=0.01),
    "LowBedDelivery": Trial(bed_delivery=0.01),
    "HighBedDelivery": Trial(bed_delivery=1),
    "SlowOcean": Trial(ocean=0.2),
    "FastOcean": Trial(ocean=5),
    "WeakUpwelling": Trial(vertical=0.2),
    "StrongUpwelling": Trial(vertical=5),
    "LowDischarge": Trial(hydrothermal=0.25),
    "HighDischarge": Trial(hydrothermal=4),
    "LowSeepage": Trial(sedimentary=0.25),
    "HighSeepage": Trial(sedimentary=4),
    "LowRunoff": Trial(continental=0.25),
    "HighRunoff": Trial(continental=4),
    "LowBurial": Trial(burial=0.002),
    "HighBurial": Trial(burial=0.12),
}

OCEAN = {"Epipelagic", "IceShelf", "Mesopelagic", "Bathypelagic", "Abyssopelagic"}
SHORE = {"Coastal", "Tidepool", "Estuary"}
FE, HS, P = range(3)


def source(patch, trial):
    """Local inflow and removal coefficients. Fe and sulfide use pickup units internally."""
    biome = patch["Biome"]
    factor = patch["MicromolarPerUnit"]
    oxygen = patch["Compounds"].get("Oxygen", {}).get("Ambient", 0)
    iron = sulfur = phosphate = 0.0
    # Effective fractions of local water renewed each day, independent of starting inventories.
    if biome == "Vents":
        mineral = 0.01 * trial.hydrothermal
        iron, sulfur = 400 * mineral, 21 * mineral
    elif biome in ("Seafloor", "Cave"):
        mineral = (1e-5 if biome == "Seafloor" else 5e-6) * trial.sedimentary
        iron, phosphate = 100 * mineral, 0.10 * mineral
    elif biome in SHORE:
        mineral = {"Coastal": 0.00005, "Tidepool": 0.00025, "Estuary": 0.001}[biome] * trial.continental
        iron, phosphate = 0.2 * mineral, 0.2 * mineral
    else:
        mineral = 0.0

    # Keep the recorded inhibition of Fe(II) supply. The third loss is background P sorption.
    if oxygen > 0.01:
        iron = 0
    return ((iron / factor, sulfur / factor, phosphate),
            (mineral + 1e-5 + 0.01 * oxygen, mineral + 0.03, (0 if biome == "Vents" else mineral) + 1e-6))


def delivery(origin, destination, trial):
    """Fraction of the neighbour's concentration gradient felt at the receiving habitat."""
    if not trial.dilution or origin == destination:
        return 1
    if origin == "Vents":
        return trial.vent_delivery
    if origin in ("Cave", "Tidepool", "Estuary"):
        return 0.1
    if origin == "Seafloor" and destination in OCEAN:
        return trial.bed_delivery
    if origin == "Coastal" and destination in OCEAN:
        return 0.1
    return 1


def neighbours(patches, sites, trial):
    """Build local replacement fractions. Many neighbours share the exchange allowance."""
    index = {patch["ID"]: i for i, patch in enumerate(patches)}
    result = []
    for patch in patches:
        site = sites[patch["ID"]]
        links = []
        for j in sorted(site["Adjacent"]):
            other = patches[index[j]]
            biomes = {patch["Biome"], other["Biome"]}
            if biomes & OCEAN:
                vertical = site["Region"] == sites[j]["Region"] and site["Top"] != sites[j]["Top"]
                if vertical:
                    rate = 0.0001 * trial.vertical
                    if patch["Upwelling"] or other["Upwelling"]:
                        rate *= 0.35 / 0.08
                else:
                    rate = 0.001
                rate *= trial.ocean
            else:
                rate = 0.01 if "Vents" in biomes or biomes & SHORE else 0.001
            rate /= max(len(site["Adjacent"]), len(sites[j]["Adjacent"]))
            links.append((index[j], rate * delivery(other["Biome"], patch["Biome"], trial)))
        result.append(links)
    return result


class Habitat:
    """One frozen census. Empty neighbours transport solutes but cannot produce cells."""

    def __init__(self, sample, stocks, trial):
        self.patches = sorted(sample["Patches"], key=lambda r: r["ID"])
        sites = {s["ID"]: s for s in sample["Reservoir"]["Sites"]}
        self.links = neighbours(self.patches, sites, trial)
        self.stocks = {r["patch"]: r for r in stocks}
        if len(self.stocks) != len(stocks) or set(self.stocks) != {p["ID"] for p in self.patches}:
            raise ValueError("Inconsistent reference patches")
        prices = MineralCost(sample, Yields())
        self.factor, = set(prices.units.values())
        plans, capacity, selected = feeding_plan(sample, self.stocks, prices)
        self.cells = []
        self.inputs = []
        self.loss = []
        self.bottom = []
        self.burial = trial.burial
        for i, targets in enumerate(seabed(sites, self.patches)):
            patch = self.patches[i]
            key = patch["ID"]
            cell = Community(patch, self.stocks[key], sample["Reservoir"]["Stocks"][str(key)], plans[key],
                             capacity[key], selected[key], Experiment())
            self.cells.append(cell)
            feed, removal = source(patch, trial)
            self.inputs.append(feed)
            outgoing = sum(rate for _, rate in self.links[i])
            self.loss.append(tuple(value + outgoing for value in removal))
            # Sinking particles reach the regional bed. Dilution also applies to their local concentration.
            self.bottom.append([(j, delivery(patch["Biome"], self.patches[j]["Biome"], trial) / len(targets))
                                for j in targets])
        self.active = [i for i, cell in enumerate(self.cells) if cell.assessed]
        self.ids = list(range(len(self.cells)))

    def incoming(self, levels, i, kind):
        return self.inputs[i][kind] + sum(rate * levels[j][kind] for j, rate in self.links[i])

    def opening(self):
        return [(p["DissolvedIron"], p["DissolvedSulfide"], self.stocks[p["ID"]]["closing"]) for p in self.patches]


def available(influx, loss, draw, use):
    """Solve inflow = first-order removal + use * min(request, 18% of concentration)."""
    return max((influx - use * draw) / loss, influx / (loss + use * 0.18))


def food_stock(influx, request, access, use):
    """Old material left after harvesting decays before the next release."""
    decay = RATES.processing
    return max((influx - (1 - decay) * use * request) / decay, influx / (decay + (1 - decay) * use * access))


class State(NamedTuple):
    density: float
    water: tuple
    dom: float = 0
    pom: float = 0
    limit: str = "Empty"
    hydrogen: float = 0


def local_hydrogen(cell, use):
    """This older Fe/S/P sensitivity model keeps H₂ local. Planet and the game also mix H₂."""
    draw = next((s[2] for s in cell.sources if s[0] == "hydrogen"), 0)
    return available(cell.hydrogen_input, cell.hydrogen_loss, draw, use)


def resources(cell, incoming, loss, density, use, food=None):
    """Evaluate the existing feeding rules at stationary stocks. Finite deposits are exhausted."""
    sulfur_draw = next((s[2] for s in cell.sources if s[0] == "sulfide"), 0)
    iron = available(incoming[FE], loss[FE], cell.fe_request, use)
    sulfur = available(incoming[HS], loss[HS], sulfur_draw, use)
    deaths = density * RATES.turnover
    primary = supported = caught = dom_draw = pom_draw = dom_cap = pom_cap = 0.0
    for kind, key, draw, energy, cap, limit in cell.sources:
        if kind == "dom":
            dom_draw, dom_cap = draw, cap
            continue
        if kind == "pom":
            pom_draw, pom_cap = draw, cap
            continue
        if kind in ("deposit", "glucose"):
            continue
        if kind in ("ironLight", "iron"):
            fraction = min(1, 0.18 * iron / cell.fe_request)
        elif kind == "sulfide":
            fraction = min(1, 0.18 * sulfur / draw)
        elif kind == "hydrogen":
            fraction = min(1, 0.18 * local_hydrogen(cell, use) / draw)
        elif kind == "prey":
            fraction = min(1, deaths * limit / draw)
            caught += draw * fraction * use * key[-1] * cell.ingestion[key]
        else:
            fraction = 1
        supported += cap * fraction
        if kind in ("light", "ironLight", "sulfide", "hydrogen"):
            primary += energy * fraction * use

    if food is None:
        debris = deaths * cell.mass - caught
        pom = food_stock(0.65 * debris, pom_draw, 0.4, use)
        shared = 0.35 * use * min(pom_draw, 0.4 * pom)
        exudate = primary * 0.10 / (0.90 * ENERGY_PER_BIOMASS)
        dom = food_stock(0.35 * debris + exudate + (1 - RATES.processing) * shared, dom_draw, 0.5, use)
    else:
        dom, pom = food
    if dom_draw:
        supported += dom_cap * min(1, 0.5 * dom / dom_draw)
    if pom_draw:
        supported += pom_cap * min(1, 0.4 * pom / pom_draw)
    return supported, iron, sulfur, dom, pom


def local_balance(cell, incoming, loss, net_export, food=None):
    """Find the largest stationary community compatible with uptake, supply and earned energy."""
    mortality = RATES.turnover * cell.quota
    if mortality >= RATES.uptake:
        critical = math.inf
    else:
        critical = RATES.half * mortality / (RATES.uptake - mortality)
    p_limit = max(0, min((incoming[P] - critical * loss[P]) / net_export,
                         incoming[P] / (mortality * loss[P] + net_export)))
    # Use the actual award weights, which can differ from the rounded census ceiling.
    bound = min(sum(s[4] for s in cell.sources), p_limit)
    use = 1
    target = bound
    capacity = resources(cell, incoming, loss, bound, use, food)[0]
    if capacity < bound and food is not None and not any(s[0] == "prey" for s in cell.sources):
        # The supplied reservoir is fixed during this local solve. Only prey can still depend on density.
        target = capacity
    elif capacity < bound:
        # Food depends on the biomass of the community supplying it. Find the upper root.
        low, high = 0, bound
        for _ in range(52):
            target = (low + high) / 2
            if resources(cell, incoming, loss, target, 1, food)[0] < target:
                high = target
            else:
                low = target
        target = low
    possible = target * (1 - RATES.turnover + RATES.uptake / cell.quota)
    if capacity > possible and target == bound:
        # P-limited communities only take as much food as the current population can process.
        low, high = 0, 1
        for _ in range(52):
            use = (low + high) / 2
            if use * resources(cell, incoming, loss, target, use, food)[0] > possible:
                high = use
            else:
                low = use
        use = low
    if not target:
        use = 0
    _, iron, sulfur, dom, pom = resources(cell, incoming, loss, target, use, food)
    water = (incoming[P] - target * net_export) / loss[P]
    return State(target, (iron, sulfur, water), dom, pom, "Phosphate" if target == p_limit else "Energy",
                 local_hydrogen(cell, use))


def reduce_water(model, kind):
    """Eliminate unassessed patches from a linear balance without removing their transport paths.

    Each row equates loss times concentration to local input + neighbour contributions
    + sediment returns (linear in biomass) minus biological use. Keep rows for back substitution.
    """
    n = len(model.cells)
    rows = []
    for i in model.ids:
        row = [0.0] * (2 * n + 1)
        row[i] = model.loss[i][kind]
        for j, rate in model.links[i]:
            row[j] = -rate
        row[-1] = model.inputs[i][kind]
        rows.append(row)
    if kind == P:
        for i in model.active:
            export = RATES.turnover * RATES.export * model.cells[i].quota
            rows[i][n + i] = export
            for j, fraction in model.bottom[i]:
                rows[j][n + i] -= export * fraction * (1 - model.burial)
    passive = [i for i in model.ids if not model.cells[i].assessed]
    for i in passive:
        pivot = rows[i]
        terms = [(k, v / pivot[i]) for k, v in enumerate(pivot) if v]
        for j, row in enumerate(rows):
            if j == i or not row[i]:
                continue
            weight = row[i]
            for k, value in terms:
                row[k] -= weight * value
    return rows


def update_phosphate(model, rows, result):
    """Resolve slow P circulation directly when current densities admit nonnegative water stocks."""
    n = len(result)
    active = model.active
    system = [[rows[i][j] for j in active] +
              [rows[i][-1] - sum(rows[i][n + j] * result[j].density for j in active)] for i in active]
    for i, pivot in enumerate(system):
        for j, row in enumerate(system):
            if i != j and row[i]:
                scale = row[i] / pivot[i]
                for k in range(i, len(row)):
                    row[k] -= scale * pivot[k]
    water = [r[-1] / r[i] for i, r in enumerate(system)]
    if all(v >= 0 for v in water):
        for i, v in zip(active, water, strict=True):
            result[i] = result[i]._replace(water=(*result[i].water[:2], v))


def solve(model, cycle=None):
    """Solve coupled patch balances. Do not use the opening mineral or organic inventories."""
    n = len(model.cells)
    systems = [reduce_water(model, k) for k in (FE, HS, P)]
    result = [State(0, (0, 0, 0)) for _ in model.ids]

    def rhs(i, kind):
        row = systems[kind][i]
        return row[-1] - sum(row[j] * result[j].water[kind] + row[n + j] * result[j].density
                             for j in model.active if i != j)

    for iteration in range(5000):
        if iteration == 0 or (iteration % 25 == 0 and all(result[i].limit == "Energy" for i in model.active)):
            update_phosphate(model, systems[P], result)
        converged = True
        for i in model.active:
            previous = result[i]
            loss = [a[i][i] for a in systems]
            incoming = [rhs(i, k) for k in (FE, HS, P)]
            food = None
            if cycle is not None:
                incoming[FE] += cycle.reduced[i]
                food = cycle.food[model.cells[i].id]
            state = local_balance(model.cells[i], incoming, loss, systems[P][i][n + i], food)
            if not all(math.isclose(a, b, abs_tol=1e-14, rel_tol=1e-12)
                       for a, b in zip((previous.density, *previous.water), (state.density, *state.water))):
                converged = False
            result[i] = state
        if cycle is not None and not cycle.advance(model, result):
            converged = False
        if converged:
            break
    else:
        raise ValueError("Local equilibrium did not converge")
    for i in model.ids:
        if not model.cells[i].assessed:
            levels = tuple(rhs(i, k) / systems[k][i][i] for k in (FE, HS, P))
            food = cycle.food[model.cells[i].id] if cycle is not None else (0, 0)
            result[i] = State(0, levels, *food, limit="Pending" if model.cells[i].cells else "Empty")
    return result, iteration + 1


def check_day(model, states, cycle=None):
    """Independently replay one daily step at the solution with the original finite feeding code."""
    levels = [s.water for s in states]
    loads = [[0.0] * 3 for _ in states]
    for i in model.active:
        state = states[i]
        cell = copy.deepcopy(model.cells[i])
        cell.live = state.density * cell.quota
        cell.dom, cell.pom = state.dom, state.pom
        cell.glucose = 0
        cell.hydrogen = state.hydrogen
        cell.deposits = dict.fromkeys(cell.deposits, 0)
        iron, sulfur, water = state.water
        returned, fe, hs = cell.advance(water, iron, sulfur, False)
        reconcile(cell.live / cell.quota, state.density, "stationary cells")
        reconcile(cell.hydrogen, state.hydrogen, "stationary hydrogen")
        if cycle is None:
            reconcile(cell.dom, state.dom, "stationary DOM")
            reconcile(cell.pom, state.pom, "stationary POM")
        loads[i][FE] = iron - fe
        loads[i][HS] = sulfur - hs
        # Old detritus processed per day equals mortality at equilibrium.
        processed = state.density * cell.quota * RATES.turnover
        loads[i][P] += water - returned - processed * (1 - RATES.export)
        for j, share in model.bottom[i]:
            loads[j][P] -= processed * RATES.export * share * (1 - model.burial)
    if cycle is not None:
        cycle.advance(model, states, verify=True)
    for i, state in enumerate(states):
        for k, level in enumerate(state.water):
            if level < 0 or not math.isfinite(level):
                raise ValueError("Invalid equilibrium concentration")
            recycled = cycle.reduced[i] if cycle is not None and k == FE else 0
            reconcile(model.incoming(levels, i, k) + recycled, level * model.loss[i][k] + loads[i][k],
                      f"daily local budget {i}, solute {k}")
    return loads


def perturb(model, states, multiplier):
    """Start at stationary solute and food stocks. Perturb only living biomass and replay a year."""
    experiment = copy.deepcopy(model)
    bed = [0.0] * len(states)
    for i, cell in enumerate(experiment.cells):
        state = states[i]
        live = state.density * cell.quota
        cell.live = live * multiplier
        cell.detritus = live * RATES.turnover / RATES.processing
        cell.dom, cell.pom = state.dom, state.pom
        cell.initial_carbon = state.dom + state.pom
        cell.hydrogen = cell.initial_hydrogen = state.hydrogen
        cell.glucose = cell.initial_glucose = cell.initial_deposits = 0
        cell.deposits = dict.fromkeys(cell.deposits, 0)
        for j, fraction in model.bottom[i]:
            bed[j] += live * RATES.turnover * RATES.export * fraction * (1 - model.burial) / 0.01
    return finite_window(experiment, 1, [s.water for s in states], bed)[0]


def finite_window(model, years=10, levels=None, bed=None):
    """Compare the equilibrium with a daily replay using the same local rates."""
    if levels is None:
        levels = model.opening()
    if bed is None:
        bed = [0.0] * len(levels)
    outputs = []
    decaying = [i for i in model.ids if model.cells[i].detritus or model.cells[i].assessed]
    for year in range(1, years + 1):
        for _ in range(DAYS):
            # All transfers use the opening concentrations. New material is available tomorrow.
            processing = [model.cells[i].detritus * RATES.processing for i in decaying]
            following = []
            for i, rates in enumerate(model.links):
                iron, sulfur, water = levels[i]
                fi, si, pi = model.inputs[i]
                fl, sl, pl = model.loss[i]
                fe, hs, p = fi - fl * iron, si - sl * sulfur, pi - pl * water
                for j, rate in rates:
                    f, s, w = levels[j]
                    fe += rate * f
                    hs += rate * s
                    p += rate * w
                if model.cells[i].assessed:
                    water, iron, sulfur = model.cells[i].advance(water, iron, sulfur, False)
                following.append([iron + fe, sulfur + hs, water + p + 0.01 * bed[i]])
                bed[i] *= 0.99
            for i, processed in zip(decaying, processing, strict=True):
                cell = model.cells[i]
                cell.detritus -= processed
                following[i][P] += processed * (1 - RATES.export)
                for j, fraction in model.bottom[i]:
                    bed[j] += processed * RATES.export * fraction * (1 - model.burial)
            levels = following
            if any(min(row) < 0 for row in levels):
                raise ValueError("Negative replay concentration")
        if year in (1, years - 1, years):
            outputs.append([c.live / c.quota if c.assessed else None for c in model.cells])
    for cell in model.cells:
        cell.check()
    return outputs


def replay(job):
    folder, group, seed = job
    opening = snapshot(folder, 0, seed)
    home, = [p["ID"] for p in opening["Patches"] if sum(p["Population"].values())]
    stocks = read_stocks(folder)
    rows = []
    for generation in range(1, 11):
        sample = snapshot(folder, generation, seed)
        for name, trial in TRIALS.items():
            if generation < 10 and name != "Local":
                continue
            model = Habitat(sample, stocks[generation], trial)
            states, steps = solve(model)
            demand = check_day(model, states)
            levels = [s.water for s in states]
            if name == "Local" and generation == 10:
                low = perturb(model, states, 0.8)
                high = perturb(model, states, 1.2)
                day365, year9, year10 = finite_window(model)
            else:
                low = high = day365 = year9 = year10 = [None] * len(states)
            for i, state in enumerate(states):
                patch = model.patches[i]
                cell = model.cells[i]
                density = state.density if cell.assessed else None
                row = dict(group=group, seed=seed, generation=generation, scenario=name, patch=cell.id,
                           origin=int(cell.id == home), biome=patch["Biome"], census=cell.cells,
                           assessed=int(cell.assessed), limiting=state.limit, ceiling=cell.capacity,
                           year1=day365[i], year9=year9[i], year10=year10[i], equilibrium=density,
                           recoveryLow=low[i], recoveryHigh=high[i],
                           biomass=density * cell.mass if cell.assessed else None,
                           pUptake=state.density * cell.quota * RATES.turnover,
                           dom=state.dom, pom=state.pom, iterations=steps)
                for k, key in enumerate(("iron", "sulfide", "phosphate")):
                    factor = 1 if k == P else model.factor
                    transport = sum(rate * (levels[j][k] - state.water[k]) for j, rate in model.links[i])
                    loss = model.loss[i][k] - sum(rate for _, rate in model.links[i])
                    row[key] = factor * state.water[k]
                    row[key + "Supply"] = factor * model.inputs[i][k]
                    row[key + "Exchange"] = factor * transport
                    row[key + "Loss"] = factor * state.water[k] * loss
                    row[key + "Demand"] = factor * demand[i][k]
                rows.append(row)
    return rows


def summarize(rows):
    """Keep occupancy separate from conditional medians over assessed patch samples."""
    groups = {}
    for r in rows:
        key = (r["generation"], r["scenario"], r["biome"])
        groups.setdefault(key, []).append(r)
    for (generation, scenario, biome), patches in groups.items():
        active = [r for r in patches if r["assessed"]]
        result = dict(generation=generation, scenario=scenario, biome=biome, patches=len(patches),
                      assessed=len(active), worlds=len({(r["group"], r["seed"]) for r in active}),
                      pending=sum(r["limiting"] == "Pending" for r in patches),
                      pLimited=sum(r["limiting"] == "Phosphate" for r in patches))
        for key in ("census", "year1", "year10", "equilibrium", "biomass", "iron", "sulfide", "phosphate"):
            selected = patches if key in ("iron", "sulfide", "phosphate") else active
            values = [r[key] for r in selected if r[key] is not None]
            result[key] = statistics.median(values) if values else None
        yield result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path, help="Archived combined panels from E9N")
    parser.add_argument("--output", type=Path, required=True, help="New directory for local budgets")
    parser.add_argument("--jobs", type=int, default=4)
    args = parser.parse_args()
    if args.output.exists() or args.output.resolve().is_relative_to(args.source.resolve()):
        parser.error("Select a new output directory outside the source")
    pending = list(jobs(args.source))
    rows = []
    with ProcessPoolExecutor(max_workers=args.jobs) as pool:
        for i, result in enumerate(pool.map(replay, pending), 1):
            rows.extend(result)
            if i % 12 == 0:
                print(f"Verified {i}/{len(pending)} archived histories")
    args.output.mkdir(parents=True)
    write_table(args.output / "patches.csv", rows)
    write_table(args.output / "biomes.csv", list(summarize(rows)))
    print(f"Checked {len(rows)} local balances")


if __name__ == "__main__":
    main()
