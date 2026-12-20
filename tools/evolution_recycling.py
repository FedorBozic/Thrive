"""Offline marine snow and organic-fuelled ferric reduction for archived local equilibria."""
import argparse
import copy
import math
import statistics
from collections import defaultdict
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path
from typing import NamedTuple

if __package__:
    from .evolution_calibration import FG_PER_PMOL_C, Yields, jobs, read_stocks, snapshot, write_table
    from .evolution_lab import (DOM_FRACTION, DOM_PROCESSING, PARTICLE_FRACTION, PRIVATE, RESERVOIR_RATES,
                                lower_neighbours, organic_metrics, reservoir_metrics, reservoir_rows)
    from .evolution_local import FE, P, Habitat, RATES, Trial, check_day, reconcile, solve
else:
    from evolution_calibration import FG_PER_PMOL_C, Yields, jobs, read_stocks, snapshot, write_table
    from evolution_lab import (DOM_FRACTION, DOM_PROCESSING, PARTICLE_FRACTION, PRIVATE, RESERVOIR_RATES,
                               lower_neighbours, organic_metrics, reservoir_metrics, reservoir_rows)
    from evolution_local import FE, P, Habitat, RATES, Trial, check_day, reconcile, solve


class Routing(NamedTuple):
    sinking: float = RESERVOIR_RATES["Sinking"]
    reduction: float = 0.5
    accessible: float = 0.1
    ferric_settling: bool = True
    plume: float = 0


TRIALS = {
    "Local": None,
    "Retained": Routing(sinking=0, reduction=0),
    "Snow": Routing(reduction=0),
    "Iron": Routing(sinking=0),
    "Combined": Routing(),
    "SlowSnow": Routing(sinking=0.1),
    "FastSnow": Routing(sinking=0.6),
    "LowReduction": Routing(reduction=0.1),
    "HighReduction": Routing(reduction=1),
    "LowAccess": Routing(accessible=0.02),
    "HighAccess": Routing(accessible=0.3),
    "RetainFerric": Routing(ferric_settling=False),
    "WithPlumes": Routing(plume=Trial().vent_delivery),
    "WeakPlumes": Routing(plume=Trial().vent_delivery * 0.1),
    "StrongPlumes": Routing(plume=Trial().vent_delivery * 10),
}
CARBON = Yields().carbon_fg / FG_PER_PMOL_C
FE_PER_C = 4


def reduction(ferric, captured, oxygen, fraction, accessible=Routing().accessible):
    """Return pmol Fe(II)/µL/day paid for by a subset of the existing organic harvest."""
    if oxygen > 0.01:
        return 0.0
    return min(ferric * accessible, captured * DOM_PROCESSING * fraction * CARBON * FE_PER_C)


def daily_claims(cell, state):
    """Use the same community awards, mortality and exudation as the finite replay.

    Only read fluxes from the scratch copy. The shared reservoir handles decay and closing stocks.
    """
    scratch = copy.copy(cell)
    scratch.flows = defaultdict(float)
    scratch.earned = defaultdict(float)
    scratch.live = state.density * cell.quota
    scratch.dom, scratch.pom = state.dom, state.pom
    scratch.glucose = 0
    scratch.hydrogen = state.hydrogen
    scratch.deposits = dict.fromkeys(cell.deposits, 0)
    iron, sulfur, water = state.water
    scratch.advance(water, iron, sulfur, False)
    return scratch.flows


class Recycling:
    """Couple E8D reservoir transfers and reactive ferric particles to the E9P solver."""

    def __init__(self, model, reservoir, trial):
        if not all(0 <= x <= 1 for x in (trial.sinking, trial.reduction, trial.accessible, trial.plume)):
            raise ValueError("Invalid recycling fraction")
        if reservoir["Rates"] != RESERVOIR_RATES:
            raise ValueError("Unexpected archived organic rates")
        self.trial = trial
        self.sites = reservoir["Sites"]
        by_id = {s["ID"]: s for s in self.sites}
        index = {c.id: i for i, c in enumerate(model.cells)}
        if by_id.keys() != index.keys():
            raise ValueError("Mismatched organic and mineral sites")
        self.below = [[index[j] for j in lower_neighbours(by_id[c.id], by_id)] for c in model.cells]
        self.biomes = {p["ID"]: p["Biome"] for p in model.patches}
        self.plumes = None
        if trial.plume:
            self.plumes = {r["Patch"]: dict(r["Plume"], Fraction=r["Plume"]["Fraction"] * trial.plume)
                           for r in reservoir["Changes"]}
        # Keep E9P's processing timescale and E8D's particle fate ratio. Isolate vertical routing.
        rate = RESERVOIR_RATES
        dissolve = RATES.processing * rate["Dissolution"] / (rate["ParticleLoss"] + rate["Dissolution"])
        self.rates = dict(DissolvedLoss=RATES.processing, ParticleLoss=RATES.processing - dissolve,
                          Dissolution=dissolve, Diffusion=0, Sinking=trial.sinking)
        # No repeated injection from finite opening stocks or the archived precipitate event.
        self.food = {i: (0, 0) for i in by_id}
        self.ferric = [0.0] * len(by_id)
        self.reduced = [0.0] * len(by_id)
        self.rows = {}

    def advance(self, model, states, verify=False):
        """Feed from opening stocks, route leftovers once, then add fresh production and oxidized Fe."""
        withdrawals, hydrolysis, releases, exudates = {}, {}, {}, {}
        oxidized = [0.0] * len(states)
        for i in model.active:
            cell, state = model.cells[i], states[i]
            key = cell.id
            f = daily_claims(cell, state)
            # Undo only floating point roundoff at the access caps.
            withdrawals[key] = min(f["domTaken"], DOM_FRACTION * state.dom)
            hydrolysis[key] = min(f["pomTaken"] / PRIVATE, PARTICLE_FRACTION * state.pom)
            reconcile(withdrawals[key], f["domTaken"], "organic withdrawal")
            reconcile(hydrolysis[key] * PRIVATE, f["pomTaken"], "organic capture")
            releases[key] = (0.35 * f["debris"], 0.65 * f["debris"])
            exudates[key] = f["exudate"]
            oxidized[i] = f["ironUsed"] * model.factor
        rows = reservoir_rows(self.sites, self.food, releases, self.rates, None, withdrawals, hydrolysis,
                              exudates, self.biomes if self.plumes else None, plumes=self.plumes)
        imported = [0.0] * len(states)
        for i, cell in enumerate(model.cells):
            r = rows[cell.id]
            captured = r["consumedDOM"] + r["capturedPOM"]
            oxygen = model.patches[i]["Compounds"].get("Oxygen", {}).get("Ambient", 0)
            reduced = reduction(self.ferric[i], captured, oxygen, self.trial.reduction, self.trial.accessible)
            left = self.ferric[i] - reduced
            buried = left * 0.05
            sunk = 0
            if self.trial.ferric_settling and self.below[i]:
                sunk = self.trial.sinking * (left - buried)
                for j in self.below[i]:
                    imported[j] += sunk / len(self.below[i])
            r.update(ferric=self.ferric[i], oxidized=oxidized[i], reduced=reduced, donorC=reduced / FE_PER_C,
                     buried=buried, sunk=sunk, captured=captured)

        converged = True
        for i, cell in enumerate(model.cells):
            r = rows[cell.id]
            r["settled"] = imported[i]
            ferric = r["ferric"] - r["reduced"] - r["buried"] - r["sunk"] + imported[i] + oxidized[i]
            food = r["ClosingDOM"], r["ClosingPOM"]
            next_day = (*food, ferric, r["reduced"] / model.factor)
            today = (*self.food[cell.id], self.ferric[i], self.reduced[i])
            if ferric < 0 or not math.isfinite(ferric):
                raise ValueError("Invalid ferric stock")
            if verify:
                for actual, expected in zip(next_day, today, strict=True):
                    reconcile(actual, expected, "stationary organic or iron pool")
                reconcile(states[i].dom, food[0], "stationary DOM")
                reconcile(states[i].pom, food[1], "stationary POM")
                reconcile(r["ReleaseDOM"] + r["ReleasePOM"] + r["exuded"] + r["InflowDOM"] + r["InflowPOM"],
                          r["captured"] + r["MineralisedDOM"] + r["MineralisedPOM"] +
                          r["OutflowDOM"] + r["OutflowPOM"], "net edible carbon")
                reconcile(r["oxidized"] + imported[i], r["reduced"] + r["buried"] + r["sunk"], "reactive Fe")
            else:
                if not all(math.isclose(a, b, abs_tol=1e-15, rel_tol=1e-11)
                           for a, b in zip(today, next_day, strict=True)):
                    converged = False
                self.food[cell.id] = food
                self.ferric[i], self.reduced[i] = next_day[2:]
        if verify:
            reconcile(sum(imported), sum(r["sunk"] for r in rows.values()), "settling Fe")
            self.rows = rows
        return converged


def replay(job):
    folder, group, seed = job
    opening = snapshot(folder, 0, seed)
    home, = [p["ID"] for p in opening["Patches"] if sum(p["Population"].values())]
    _, previous, _ = reservoir_metrics(opening, None, {})
    for generation in range(1, 11):
        sample = snapshot(folder, generation, seed)
        releases = {}
        metrics = organic_metrics(sample["Accounting"], releases, sample.get("Player"))
        if metrics["organicErrors"] or not metrics["organicSteps"]:
            raise ValueError(f"Invalid organic history in {folder} at generation {generation}")
        _, previous, _ = reservoir_metrics(sample, previous, releases)
    model = Habitat(sample, read_stocks(folder)[10], Trial())
    sites = {s["ID"]: s for s in sample["Reservoir"]["Sites"]}
    rows = []
    reference, steps = solve(model)
    for name, trial in TRIALS.items():
        cycle = Recycling(model, sample["Reservoir"], trial) if trial else None
        states, iterations = solve(model, cycle) if cycle else (reference, steps)
        demand = check_day(model, states, cycle)
        for i, state in enumerate(states):
            cell = model.cells[i]
            compounds = model.patches[i]["Compounds"]
            flow = cycle.rows[cell.id] if cycle else {}
            active = cell.assessed
            row = dict(group=group, seed=seed, generation=10, scenario=name, patch=cell.id,
                       origin=int(home == cell.id), biome=model.patches[i]["Biome"], census=cell.cells,
                       assessed=int(active), limiting=state.limit, iterations=iterations,
                       equilibrium=state.density if active else None, baseline=reference[i].density if active else None,
                       delta=state.density - reference[i].density if active else None,
                       dom=state.dom, pom=state.pom, iron=state.water[FE] * model.factor,
                       ironDemand=demand[i][FE] * model.factor, phosphate=state.water[P],
                       top=sites[cell.id]["Top"], light=compounds.get("Sunlight", {}).get("Ambient", 0),
                       oxygen=compounds.get("Oxygen", {}).get("Ambient", 0),
                       photoIron=int(any(s[0] == "ironLight" for s in cell.sources)),
                       domFeeder=int(any(s[0] == "dom" for s in cell.sources)),
                       pomFeeder=int(any(s[0] == "pom" for s in cell.sources)))
            for field in ("ReleaseDOM", "ReleasePOM", "exuded", "dissolution", "sharedDOM", "consumedDOM",
                          "hydrolysed", "capturedPOM", "captured", "InflowDOM", "InflowPOM", "OutflowDOM",
                          "OutflowPOM", "MineralisedDOM", "MineralisedPOM", "liftedDOM", "liftedPOM",
                          "ferric", "oxidized", "reduced", "donorC", "settled", "sunk", "buried"):
                row[field] = flow.get(field, 0 if cycle else None)
            rows.append(row)
    return rows


def summarize(rows):
    groups = {}
    for r in rows:
        groups.setdefault((r["scenario"], r["biome"]), []).append(r)
    for (scenario, biome), patches in groups.items():
        assessed = [r for r in patches if r["assessed"]]
        receiving = [r for r in patches if r["InflowPOM"]]
        summary = dict(scenario=scenario, biome=biome, patches=len(patches), assessed=len(assessed),
                       worlds=len({(r["group"], r["seed"]) for r in assessed}),
                       receiving=len(receiving) if scenario != "Local" else None,
                       assessedReceiving=sum(r["assessed"] for r in receiving) if scenario != "Local" else None)
        for field in ("baseline", "equilibrium", "delta", "captured", "ironDemand", "reduced", "phosphate"):
            values = [r[field] for r in assessed if r[field] is not None]
            summary[field] = statistics.median(values) if values else None
        yield summary


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path, help="Archived combined panels from E9N")
    parser.add_argument("--output", type=Path, required=True, help="New directory outside the archive")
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
                print(f"Verified {i}/{len(pending)} archived histories", flush=True)
    args.output.mkdir(parents=True)
    write_table(args.output / "patches.csv", rows)
    write_table(args.output / "biomes.csv", list(summarize(rows)))
    print(f"Checked {len(rows)} patch balances")


if __name__ == "__main__":
    main()
