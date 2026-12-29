"""Diagnose saved, position-matched glucose encounters without running the simulation."""
import argparse
import math
import random
from pathlib import Path
from statistics import median

import evolution_motility as motility
from evolution_injector_pursuit import EPSILON, HEALING_DELAY, PANELS, RADIUS, first_window
from evolution_motility import CYCLE, DAY, DESIGNS, require
from evolution_replenished import write_tables


NEARBY = -math.expm1(-math.pi * RADIUS ** 2 / 95 ** 2)


def inside(row):
    return math.hypot(row["X"], row["Z"]) <= RADIUS


def continuation(model, hp, damage, seconds, difficult=None):
    """Kill chance from a guaranteed strike now, retaining the usual subsequent return probabilities."""
    remaining = hp - damage
    if remaining <= 0:
        return 1
    result = 0
    posture = "Protected" if damage == 12.5 else "Free"
    retry = model.get(posture + "Retry", 1) if difficult else 1
    late = model.get(posture + "Late", model["Delayed"])
    late *= 1 - model.get("KeepAim", 0) if difficult is False else retry
    held = model.get("Held", 0)
    quick = held + (model["Retention"] - held) * retry - late
    for gap, chance in ((CYCLE, quick), (CYCLE + model["DelaySeconds"], late)):
        healed = remaining + max(0, gap - HEALING_DELAY) * 1.5
        if chance and gap < seconds and healed < 50:
            result += chance * continuation(model, healed, damage, seconds - gap, gap > CYCLE)
    return result


def observed_window(trials, start, end):
    # Replace only the probability of having an initial neighbour. The ready search
    # clock still stops at the observed first hit, regardless of starting distance.
    def opportunity(row, model):
        if inside(row):
            return model.get("Initial", model["Opening"]) / NEARBY
        return model.get("Swept", 0) / (1 - NEARBY)

    located = [(r, m | dict(Opening=opportunity(r, m))) for r, m in trials]
    return first_window(located, start, end)


def resume(second, limit=True):
    # The delayed path in these designs crosses the five-second threshold.
    return sum(continuation(m, r["SecondHealth"], 12.5 if r["Prey"] == "crawl" else 25,
                            DAY - r["SecondShot"] if limit else DAY,
                            r["SecondShot"] - r["FirstShot"] > HEALING_DELAY + EPSILON) for r, m in second)


def breakdown(trials, currents=False):
    # The sweep is a single probability for the first 20 s. Do not assign a hit time within it.
    if currents:
        opening = observed_window(trials, 0, 20)
        timing = dict(OpeningExpected=opening["ExpectedHits"], OpeningFirst=opening["FirstHits"])
    else:
        early = observed_window(trials, 0, 10)
        middle = first_window(trials, 10, 20)
        timing = dict(EarlyExpected=early["ExpectedHits"], EarlyFirst=early["FirstHits"],
                      MiddleExpected=middle["ExpectedHits"], MiddleFirst=middle["FirstHits"])
    late = first_window(trials, 20, DAY)
    first = [(r, m) for r, m in trials if r["FirstShot"]]
    second = [(r, m) for r, m in first if r["SecondShot"]]
    chasing = sum(r["Chasing"] for r, _ in trials)

    def speed(key):
        return sum(r[key] for r, _ in trials) / chasing if chasing else None

    return dict(Trials=len(trials), Days=sum(r["Seconds"] for r, _ in trials) / DAY,
                Armed=sum(r["Pursuit"] > 0 for r, _ in trials), Reached=sum(r["Contacts"] > 0 for r, _ in trials),
                PathSpeed=speed("Path"), TowardSpeed=speed("Toward"), ClosingSpeed=speed("Closing"),
                ModelStarts=sum(m["Bouts"] * r["Seconds"] / DAY for r, m in trials),
                **timing,
                LateExpected=late["ExpectedHits"], LateFirst=late["FirstHits"],
                FirstHits=len(first), ExpectedSecond=sum(m["Retention"] for _, m in first), SecondHits=len(second),
                ModelKills=sum(m["Kills"] * r["Seconds"] / DAY for r, m in trials),
                GivenFirst=sum(m["Fatal"] for _, m in first),
                GivenSecond=sum(m["Fatal"] / m["Retention"] for _, m in second),
                GivenHealth=resume(second, limit=False), GivenHealthAndTime=resume(second),
                Kills=sum(r["Kill"] for r, _ in trials))


def follow_ups(trials):
    """Only trials reaching hit two. Later hit counts are known even when their times are unavailable."""
    def typical(values):
        return median(values) if trials else None

    survivors = [r for r, _ in trials if not r["Kill"]]
    return dict(SecondHits=len(trials), GapMedian=typical([r["SecondShot"] - r["FirstShot"] for r, _ in trials]),
                Late=sum(r["SecondShot"] - r["FirstShot"] > HEALING_DELAY + EPSILON for r, _ in trials),
                Third=sum(r["Shots"] >= 3 for r, _ in trials), Fourth=sum(r["Shots"] >= 4 for r, _ in trials),
                SurvivedFourth=sum(r["Shots"] > 4 or (r["Shots"] == 4 and not r["Kill"]) for r, _ in trials),
                Fifth=sum(r["Shots"] >= 5 for r, _ in trials), GivenHealthAndTime=resume(trials),
                Kills=len(trials) - len(survivors),
                # Outside is a whole-trial duration. Even if all time before shot two
                # was outside, any excess must have occurred after that strike.
                OutsideAfterSecondAtLeast=sum(r["Outside"] > r["SecondShot"] + EPSILON for r in survivors),
                SurvivorsWith20sLeft=sum(DAY - r["SecondShot"] >= 20 for r in survivors))


def paired(pairs):
    both = [(a, b) for a, b in pairs if a["SecondShot"] and b["SecondShot"]]
    return dict(Trials=len(pairs), Gained=sum(b["Kill"] and not a["Kill"] for a, b in pairs),
                Lost=sum(a["Kill"] and not b["Kill"] for a, b in pairs), BothSecond=len(both),
                CurrentsKillsGivenBoth=sum(a["Kill"] for a, _ in both),
                StillKillsGivenBoth=sum(b["Kill"] for _, b in both))


def sensitivity(trials):
    """Descriptive sensitivity to starting offsets. Keep prey designs sharing a seed together."""
    groups = {}
    for row, model in trials:
        days = row["Seconds"] / DAY
        error, exposure = groups.get(row["Seed"], (0, 0))
        groups[row["Seed"]] = error + row["Kill"] - model["Kills"] * days, exposure + days
    rng = random.Random(113)

    def difference(sample):
        errors, days = zip(*sample)
        return sum(errors) / sum(days)

    values = [groups[seed] for seed in sorted(groups)]
    draws = sorted(difference(rng.choices(values, k=len(values))) for _ in range(10000))
    return dict(Offsets=len(values), LiveMinusModel=difference(values), Lower=draws[249], Upper=draws[9749])


def forecasts(plans, budgets, currents, still):
    models = {}
    for prey in DESIGNS:
        key = "flagellum", prey
        override = budgets[key]["StillWater"] if currents and still else {}
        plan = motility.schedule(plans[key] | budgets[key] | override)
        require(plan["InjectorVersion"] == (5 if currents else 4) and plan["HunterAvailable"] * 1.34 >= 0.25, key)
        model = motility.factors(plan)
        require(CYCLE + model["DelaySeconds"] > HEALING_DELAY, key)
        attached = model["Protected"]
        fatal = sum(w * continuation(model, 50, d, DAY) for w, d in ((1 - attached, 25), (attached, 12.5)))
        require(math.isclose(fatal, model["Fatal"]), key)
        models[prey] = model | dict(Kills=plan["Kills"])
    return models


def analyze(root, currents=False):
    replay = "current-update" if currents else "wound-update"
    plans, budgets, _ = motility.read(root / replay / "update.log", None, forecasts_only=True)
    tables = dict(stages=[], follow_ups=[], paired=[], sensitivity=[], close=[])
    controls = {}
    for panel in ("Currents", "Still"):
        models = forecasts(plans, budgets, currents, panel == "Still")
        _, _, live = motility.read(root / PANELS[panel], False, panel == "Still")
        for key, row in live.items():
            if row["Hunter"] != "flagellum":
                continue
            other = controls.setdefault(key, row)
            require(all(other[f] == row[f] for f in ("X", "Z", "Close")), key)
            require(not row["LostHunter"] and not row["LostPrey"] and "SecondHealth" in row, key)
            if row["Prey"] == "crawl" and row["SecondShot"] and not row["Close"]:
                # The same 2.05 s of setup is recorded in every wider crawler trial.
                require(abs(row["Seconds"] - row["TargetAttached"] - 2.05) < EPSILON, key)
                require(row["SecondShot"] > 2.05, key)
        for prey in ("all", *DESIGNS):
            keys = [k for k in controls if prey == "all" or k[1] == prey]
            tag = dict(Panel=panel, Prey=prey)
            close = [live[k] for k in keys if live[k]["Close"]]
            tables["close"].append(tag | dict(Trials=len(close), FirstHits=sum(r["Shots"] > 0 for r in close),
                                               SecondHits=sum(r["Shots"] >= 2 for r in close),
                                               Kills=sum(r["Kill"] for r in close)))
            wide = [k for k in keys if not live[k]["Close"]]
            trials = [(live[k], models[k[1]]) for k in wide]
            tables["sensitivity"].append(tag | sensitivity(trials))
            for zone in ("all", "inside", "outside"):
                group = [k for k in wide if zone == "all" or inside(live[k]) == (zone == "inside")]
                label = dict(Prey=prey, InitialRange=zone)
                tables["stages"].append(tag | label | breakdown([(live[k], models[k[1]]) for k in group], currents))
                if panel == "Still":
                    tables["paired"].append(label | paired([(controls[k], live[k]) for k in group]))
            if prey != "all":
                for state in ("all", "above", "at_or_below"):
                    threshold = 37.5 if prey == "crawl" else 25
                    group = [(r, m) for r, m in trials if r["SecondShot"] and
                             (state == "all" or (r["SecondHealth"] > threshold) == (state == "above"))]
                    tables["follow_ups"].append(tag | dict(HealthBeforeSecond=state) | follow_ups(group))
    return tables


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("baseline", type=Path)
    parser.add_argument("--currents", action="store_true", help="use version 5 with distinct still-water forecasts")
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()
    write_tables(analyze(args.baseline, args.currents), args.output)
