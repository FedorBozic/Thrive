"""Compare repeated live captures with Auto-Evo's one-day allocation at the same densities."""
import argparse
import csv
import json
import math
from itertools import product
from pathlib import Path
from statistics import mean, median

from evolution_lab import depleted_fraction
from evolution_motility import require


FLAG = "Monotrichous"
DESIGNS = ((FLAG, "passive", 300), (FLAG, FLAG, 300), ("passive", "passive", 300),
           ("crawl2", "passive", 300), (FLAG, "crawl2", 300), (FLAG, "passive", 60))
GRID = tuple((*pair, h, p) for pair, h, p in product(DESIGNS, (1, 2, 4), (1, 4, 12)))
SEEDS = range(201, 205)
DAYS = range(1, 4)
DAY = 60


def read(path, *, depletion=False):
    """Read the fixture's live output once, preserving the treatment in the one-day comparison."""
    plans, days = {}, {}
    with path.open(encoding="utf-8-sig") as stream:
        for line in stream:
            # The test adapter also embeds the records in its XML report.
            tag, _, data = line.partition("Godot /out: ")[2].partition(" ")
            if tag not in ("ReplenishPlan", "ReplenishDay"):
                continue
            row = json.loads(data)
            key = tuple(row[k] for k in ("Hunter", "Prey", "Growth", "Hunters", "Targets"))
            if tag == "ReplenishPlan":
                require(key not in plans, key)
                plans[key] = row
            else:
                if depletion:
                    require(row["Day"] == 0 and row["Result"]["Trace"] is not None, key)
                    key = (*key, row["Seed"], row["Delay"])
                else:
                    require(row.get("Delay", 0) == 0, key)
                    key = (*key, row["Seed"], row["Day"])
                require(key not in days, key)
                row.update(row.pop("Result"))
                days[key] = row
    require(set(plans) == set(GRID), "incomplete forecast grid")
    if depletion:
        return plans, days

    require(set(days) == {(*k, s, d) for k, s, d in product(GRID, SEEDS, range(4))}, "incomplete arena grid")
    for key, row in days.items():
        opening = days[(*key[:-1], row["Day"] - 1)]["Closing"] if row["Day"] else 0
        require(opening == row["Opening"] and opening + row["Captures"] - row["Completed"] == row["Closing"], key)
        require(row["Recent"] <= row["Captures"] and row["Starting"] <= row["Targets"] * DAY, key)
        total = row["Blocked"] + row["Search"] + row["Focus"]
        require(math.isclose(total, row["Hunters"] * DAY, abs_tol=0.001), key)
    return plans, days


def forecast(plan):
    """One target, no weapons or effort bonus. Change only pre-hunt prey support in the diagnostic."""
    hunters = plan["PredatorDensity"]
    prey = plan["PreyDensity"]
    supported = plan["ExposedPopulation"]
    biomass = plan["PreyBiomass"]
    handling = plan["Attack"] / (plan["Attack"] + 0.5)
    size = (1 + plan["Growth"] / 100) / 2
    depleting = plan.get("PredationVersion") == 5
    require(plan["Failure"] == plan["PreyFailure"] == "None" and 0 < supported <= prey, plan)
    require(plan["UsedFraction"] == 1, plan)
    require(math.isclose(hunters / plan["Hunters"], prey / plan["Targets"]), plan)

    def calculate(stock):
        exposed = stock if depleting else stock / 4
        pool = exposed * biomass
        limit = 4.5 * size ** (2 / 3) * handling * pool / (pool + 312.5)
        demand = hunters * limit
        loss = depleted_fraction(pool, demand / pool) if depleting else demand / (pool + demand)
        return limit, exposed * loss * plan["UsedFraction"]

    limit, full = calculate(prey)
    _, actual = calculate(supported)
    require(math.isclose(limit, plan["Limit"], rel_tol=1e-5), plan)
    require(math.isclose(actual, plan["Killed"], rel_tol=1e-5), plan)
    return dict(Handling=handling, SupportFraction=supported / prey, AutoEvo=plan["Killed"] / hunters,
                FullSupport=full / hunters, ExposedPerHunter=(prey if depleting else prey / 4) / hunters,
                HandlingOnly=limit / biomass)


def summarize(rows):
    """Each row spans a day. Keep the meals at both ends of the observation window."""
    def total(field):
        return sum(r[field] for r in rows)

    hunter_days = total("Hunters")
    seconds = DAY * hunter_days
    completed = total("Completed")
    result = dict(HunterDays=hunter_days, Captures=total("Captures"), Completed=completed,
                  Live=total("Captures") / hunter_days, Digested=completed / hunter_days,
                  MeanDigestion=total("DigestSeconds") / completed if completed else None,
                  MaxMeals=max(r["Maximum"] for r in rows), MeanMeals=total("Meals") / seconds,
                  Wraps=total("Wraps"), Releases=total("Releases"), Recent=total("Recent"),
                  StartingFraction=total("Starting") / (DAY * total("Targets")))
    for field in ("Concurrent", "Storage", "Blocked", "Search", "Focus", "Low"):
        result[field + "Fraction"] = total(field) / seconds
    return result


def contrasts(summary, rates):
    """Match the seed across densities. Each seed contributes one three-day rate for each arm."""
    for key, end in summary.items():
        hunter, prey, growth, h, p = key
        for axis, start_h, start_p in (("Hunters", 1, p), ("Targets", h, 4 if p == 12 else 1)):
            if (start_h, start_p) == (h, p):
                continue
            before = (hunter, prey, growth, start_h, start_p)
            delta = [b - a for a, b in zip(rates[before], rates[key])]
            yield dict(Hunter=hunter, Prey=prey, Growth=growth, Axis=axis, StartHunters=start_h,
                       EndHunters=h, StartTargets=start_p, EndTargets=p, LiveChange=mean(delta),
                       MedianChange=median(delta), MinChange=min(delta), MaxChange=max(delta),
                       AutoEvoChange=end["AutoEvo"] - summary[before]["AutoEvo"],
                       FullSupportChange=end["FullSupport"] - summary[before]["FullSupport"])


def analyze(plans, days):
    comparison, rates, arenas = {}, {}, []
    for key in GRID:
        plan = plans[key]
        rows = []
        rates[key] = []
        for seed in SEEDS:
            sample = [days[(*key, seed, d)] for d in DAYS]
            result = summarize(sample)
            rows.extend(sample)
            rates[key].append(result["Live"])
            arenas.append(dict(zip(("Hunter", "Prey", "Growth", "Hunters", "Targets"), key),
                               Seed=seed, Opening=sample[0]["Opening"], Closing=sample[-1]["Closing"], **result))
        daily = {f"Day{d}": summarize([days[(*key, s, d)] for s in SEEDS])["Live"] for d in range(4)}
        comparison[key] = dict(**plan, **forecast(plan), **summarize(rows), MinSeed=min(rates[key]),
                               MaxSeed=max(rates[key]), **daily)
    return dict(comparison=list(comparison.values()), contrasts=list(contrasts(comparison, rates)),
                arenas=arenas, days=[days[key] for key in sorted(days)])


def write_tables(tables, output):
    output.mkdir(parents=True, exist_ok=True)
    for name, rows in tables.items():
        with (output / f"{name}.csv").open("w", encoding="utf-8", newline="") as stream:
            writer = csv.DictWriter(stream, fieldnames=rows[0].keys())
            writer.writeheader()
            writer.writerows(rows)
        print(name, len(rows))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("log", type=Path)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    write_tables(analyze(*read(args.log)), args.output)


if __name__ == "__main__":
    main()
