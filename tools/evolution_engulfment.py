"""Compare matched one-prey AI encounters with Auto-Evo's handling and allocation stages."""
import argparse
import csv
import json
import math
from itertools import product
from pathlib import Path
from statistics import median

from evolution_lab import depleted_fraction
from evolution_motility import require


MOTORS = ("passive", "crawl2", "Monotrichous", "Lophotrichous")
PAIRS = tuple(product(MOTORS, repeat=2))
SEEDS = range(101, 161)
STARTS = {"near": range(101, 113), "chase": range(113, 125), "grid": range(125, 161)}
DAY = 60


def read(path, panel):
    plans, trials = {}, {}
    with path.open(encoding="utf-8-sig") as stream:
        for line in stream:
            # Exclude the adapter's second copy of each observation in the XML test reports.
            tag, _, data = line.partition("Godot /out: ")[2].partition(" ")
            if tag not in ("EngulfPlan", "EngulfTrial"):
                continue
            row = json.loads(data)
            pair = row["Hunter"], row["Prey"]
            if tag == "EngulfPlan":
                require(pair not in plans, pair)
                plans[pair] = row
                continue
            key = (*pair, row["Seed"])
            require(key not in trials and row["Panel"] == panel, key)
            require(row["Seed"] in STARTS[row["Start"]], key)
            row.update(row.pop("Result"))
            if not row["Caught"]:
                row.setdefault("Partial", 0)
            for side in ("Attacker", "Target"):
                row.update({side + k: v for k, v in row.pop(side).items()})
            trials[key] = row
    require(set(plans) == set(PAIRS), "incomplete forecasts")
    return plans, trials


def follow_up(plans, trials, path):
    """Extend a day-only log by replaying the original captures, without counting them twice."""
    repeated, follow = read(path, "engulf")
    require(repeated == plans and set(follow) == {k for k, r in trials.items() if r["Caught"]}, "replay grid")
    for key, later in follow.items():
        first = trials[key]
        for field in first.keys() - {"Seconds", "Digested", "Internalised", "Ejected", "LostHunter"}:
            require(first[field] == later[field], (key, field))
        for field in ("Digested", "Internalised"):
            require(first[field] == (later[field] if later[field] <= DAY else 0), (key, field))
        trials[key] = later


def decomposition(plan, name):
    """Reconstruct the single accessible prey case. There is no toxin, injector or hunting effort bonus."""
    v = plan[name]
    opening = plan["Density"]
    require(v["SecondsPerDay"] == DAY and v["Attack"] > 0, plan)
    handling = v["Attack"] / (v["Attack"] + 0.5)
    depleting = plan.get("PredationVersion") == 5
    exposed = v["ExposedPopulation"] if depleting else v["ExposedPopulation"] / 4
    biomass = exposed * v["PreyBiomass"]
    # A bacterium of volume four has a BaseHexSize of two in the handling calculation.
    limit = 4.5 * 2 ** (2 / 3) * handling * biomass / (biomass + 312.5)
    demand = opening * limit
    loss = depleted_fraction(biomass, demand / biomass) if depleting else demand / (biomass + demand)
    expected = exposed * loss
    for k, value in (("Handling", handling), ("Limit", limit), ("Exposed", exposed), ("Killed", expected)):
        require(math.isclose(v[k], value, rel_tol=1e-5), (k, value, plan))
    return dict(**v, Demand=demand, ExposedBiomass=biomass, KilledPerOpening=v["Killed"] / opening,
                KilledPerSupported=v["Killed"] / v["ExposedPopulation"], ShareOfExposed=v["Killed"] / exposed)


def summarize(rows):
    def duration(field):
        times = [r[field] - r["Caught"] for r in rows if r.get(field)]
        return median(times) if times else None

    events = ("Focus", "Mode", "Contact", "Caught", "Internalised", "Digested", "Ejected")
    counts = {k: sum(r[k] > 0 for r in rows) for k in events}
    free = sum(r["Caught"] or DAY for r in rows)
    result = dict(Starts=len(rows), **counts, CaptureFraction=counts["Caught"] / len(rows),
                  DigestedByDay=sum(0 < r["Digested"] <= DAY for r in rows),
                  IngestionDelay=duration("Internalised"), PartialDelay=duration("Partial"),
                  DigestionDelay=duration("Digested"), OutsideFraction=sum(r["Outside"] for r in rows) / free)
    for side in ("Attacker", "Target"):
        # Distance includes drift. Stop sampling both bodies at capture, before transport into the predator.
        travel = sum(r[side + "Travel"] for r in rows)
        result[side + "Speed"] = sum(r[side + "Distance"] for r in rows) / travel
        result[side + "AttachedFraction"] = sum(r[side + "Attached"] for r in rows) / free
        result[side + "LowFraction"] = sum(r[side + "Low"] for r in rows) / free
    return result


def motor_changes(trials, panel):
    """Pair by seed and opponent. Positive means an additional capture, also when changing prey."""
    for role in ("Hunter", "Prey"):
        def captured(motor, other, seed):
            key = (motor, other, seed) if role == "Hunter" else (other, motor, seed)
            return int(trials[key]["Caught"] > 0)

        for before, after in (("passive", "crawl2"), ("passive", "Monotrichous"), ("Monotrichous", "Lophotrichous")):
            for start, seeds in STARTS.items():
                delta = [captured(after, other, i) - captured(before, other, i) for other, i in product(MOTORS, seeds)]
                yield dict(Panel=panel, Role=role, Before=before, After=after, Start=start, Gained=delta.count(1),
                           Lost=delta.count(-1), Unchanged=delta.count(0))


def current_effects(still, currents):
    """Pool matched starts across opponents, separating path speed from capture success."""
    for role, side in (("Hunter", "Attacker"), ("Prey", "Target")):
        for motor, start in product(MOTORS, ("all", *STARTS)):
            keys = [k for k, r in still.items() if r[role] == motor and (start == "all" or r["Start"] == start)]
            delta = [int(bool(currents[k]["Caught"])) - int(bool(still[k]["Caught"])) for k in keys]
            result = dict(Role=role, Motor=motor, Start=start, Starts=len(keys),
                          Gained=delta.count(1), Lost=delta.count(-1))
            for label, panel in (("Still", still), ("Current", currents)):
                stats = summarize([panel[k] for k in keys])
                for event in ("Focus", "Mode", "Contact", "Caught"):
                    result[label + event] = stats[event]
                result[label + "Speed"] = stats[side + "Speed"]
                result[label + "Attached"] = stats[side + "AttachedFraction"]
            yield result


def analyze(plans, baseline, treatment, labels=("glucose", "powered")):
    expected = set(product(MOTORS, MOTORS, SEEDS))
    require(set(baseline) == set(treatment) == expected, "incomplete live grid")
    for key, first in baseline.items():
        second = treatment[key]
        reference = baseline["passive", "passive", first["Seed"]]
        require(all(first[k] == second[k] == reference[k] for k in ("X", "Z", "Start")), key)
        for row in (first, second):
            require(not row["LostHunter"] and not row["LostPrey"], key)
            require(0 <= row["Caught"] <= DAY, key)
            if row["Caught"]:
                require(0 < row["Contact"] <= row["Caught"], key)
                require(not row["Internalised"] or row["Caught"] <= row["Internalised"], key)
                require(not row["Digested"] or 0 < row["Internalised"] <= row["Digested"], key)
            else:
                require(row["Seconds"] == DAY and not (row["Internalised"] or row["Digested"]), key)

    forecasts, summaries, paired = [], [], []
    for h, p in PAIRS:
        plan = plans[h, p]
        if "crawl2" not in (h, p):
            require(plan["Conversion"] == plan["Control"], (h, p))
        for name in ("Control", "Conversion"):
            forecasts.append(dict(Hunter=h, Prey=p, Opening=plan["Density"], Model=name,
                                  **decomposition(plan, name)))
        for start, seeds in STARTS.items():
            for panel, trials in zip(labels, (baseline, treatment)):
                group = [trials[h, p, seed] for seed in seeds]
                summaries.append(dict(Hunter=h, Prey=p, Start=start, Panel=panel, **summarize(group)))
            gains = [int(bool(treatment[h, p, i]["Caught"])) - int(bool(baseline[h, p, i]["Caught"])) for i in seeds]
            paired.append(dict(Hunter=h, Prey=p, Start=start, Gained=gains.count(1), Lost=gains.count(-1),
                               Unchanged=gains.count(0)))
    return dict(forecasts=forecasts, encounters=summaries, paired=paired,
                motors=[*motor_changes(baseline, labels[0]), *motor_changes(treatment, labels[1])],
                trials=[*baseline.values(), *treatment.values()])


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("glucose", type=Path)
    parser.add_argument("comparison", type=Path, help="ATP refill log, or still-water log with --currents")
    parser.add_argument("--currents", action="store_true", help="measure gains from enabling currents on both cells")
    parser.add_argument("--follow", type=Path, help="optional capture replays for the initial day-only glucose log")
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    plans, normal = read(args.glucose, "engulf")
    repeated, other = read(args.comparison, "engulf-still" if args.currents else "engulf-powered")
    require(repeated == plans, "forecast changed across treatments")
    if args.follow:
        follow_up(plans, normal, args.follow)
    if args.currents:
        # The original glucose log ended at day one. Only compare observation windows common to both logs.
        for panel in (normal, other):
            for row in panel.values():
                require(not row["Ejected"], "unexpected ejection")
                row.pop("Partial", None)
                row["Seconds"] = min(row["Seconds"], DAY)
                for event in ("Internalised", "Digested"):
                    if row[event] > DAY:
                        row[event] = 0
        tables = analyze(plans, other, normal, ("still", "currents"))
        tables["currents"] = list(current_effects(other, normal))
    else:
        tables = analyze(plans, normal, other)
    args.output.mkdir(parents=True, exist_ok=True)
    for name, rows in tables.items():
        with (args.output / f"{name}.csv").open("w", encoding="utf-8", newline="") as stream:
            writer = csv.DictWriter(stream, fieldnames=dict.fromkeys(k for row in rows for k in row))
            writer.writeheader()
            writer.writerows(rows)
        print(name, len(rows))


if __name__ == "__main__":
    main()
