"""Separate ordinary search, the opening pass and kill timing in the recorded injector encounters."""
import argparse
import math
from pathlib import Path
from statistics import median

import evolution_motility as motility
from evolution_injector_currents import PREY, replay_inputs, sensitivity
from evolution_injector_pursuit import EPSILON, PANELS, first_window
from evolution_injector_residuals import observed_window
from evolution_motility import DAY, require
from evolution_replenished import write_tables


OPENING = 20


def phases(plan):
    """Extract the ordinary encounter mix separately from the opening mix at the saved motor power."""
    paths = []
    model = motility.factors(plan, histories=paths)
    for path in paths:
        path["SearchWeight"] = path["Weight"] * path["SearchFactor"]
    weight = sum(p["SearchWeight"] for p in paths)
    require(plan["InjectorVersion"] in (7, 8) and weight > 0, "expected the habitat or search schedule")
    opening = sum(p["Weight"] * p["Opening"] for p in paths)
    require(math.isclose(model["Opening"], opening), "opening already occupied the entire day")
    kills = sum(p["Weight"] * p["Opening"] * p["Kills"] for p in paths)
    opening_time = sum(p["Weight"] * p["Opening"] * p["Occupied"] for p in paths)
    occupied = sum(p["SearchWeight"] * p["Occupied"] for p in paths) / weight
    deaths = {}
    for path in paths:
        for delay, chance in path["Deaths"].items():
            deaths[delay] = deaths.get(delay, 0) + chance * path["SearchWeight"] / weight
    require(math.isclose(kills + model["Sustained"] * sum(deaths.values()), model["Kills"]), "phase totals")
    return dict(model, OpeningKills=kills, OpeningSeconds=opening_time,
                SearchLoad=model["ReadySearch"] * occupied / DAY, Deaths=deaths)


def rescore(model, multiplier):
    """Scale ordinary encounters throughout the day, retaining the shared time budget."""
    opening = model["OpeningKills"]
    load = model["SearchLoad"]
    return opening + (model["Kills"] - opening) * multiplier * (1 + load) / (1 + multiplier * load)


def restart(model, seconds):
    """Give a fresh pair one opening even if death ends its trial before the full day."""
    free = seconds - model["OpeningSeconds"]
    require(free >= 0, "opening would use more than the entire trial")
    rate = model["ReadySearch"] * sum(model["Deaths"].values()) / (DAY * (1 + model["SearchLoad"]))
    return model["OpeningKills"] + free * rate


def late_pair(row, model, start):
    """Follow one previously unstruck prey. Only its first hit can end the search clock."""
    first = row["FirstShot"]
    wait = max(0, (first or row["Seconds"]) - start)
    rate = model["ReadySearch"] / DAY
    # Total outside time has no timestamps. Bound its intersection with this wait.
    minimum = max(0, wait - row["Outside"])
    maximum = min(wait, row["Seconds"] - row["Outside"])

    # As a check independent of observed waiting times, give each pair still at risk
    # a constant hazard until the deadline. Allow time for each lethal return sequence.
    def arrival(delay):
        return -math.expm1(-rate * max(0, DAY - start - delay)) if wait else 0

    deaths = model["Deaths"]
    predicted = sum(prob * arrival(delay) for delay, prob in deaths.items())
    given = sum(prob for delay, prob in deaths.items() if first > start and first + delay <= DAY + EPSILON)
    return dict(AtRisk=int(wait > 0), Seconds=wait, Late=int(first > start), Expected=rate * wait,
                LocalLower=rate * minimum, LocalUpper=rate * maximum, FirstByDeadline=arrival(0),
                LateKills=int(first > start and row["Kill"]), KillsByDeadline=predicted, GivenTime=given)


def window(trials, start):
    observations = [late_pair(r, model, start) for r, model in trials]
    totals = {k: sum(row[k] for row in observations) for k in observations[0]}
    check = first_window(trials, start, DAY)
    require(totals["Late"] == check["FirstHits"] and math.isclose(totals["Expected"], check["ExpectedHits"]),
            "late first hits")
    return dict(Start=start, **totals)


def accounts(trials, late):
    early = observed_window(trials, 0, OPENING)
    require(late["Expected"] > 0, "no exposure after the opening")
    ratio = late["Late"] / late["Expected"]

    def daily(field):
        return sum(r["Seconds"] * model[field] / DAY for r, model in trials)

    # This is a sensitivity to one term, keeping the opening overlap deduction
    # and funded speeds fixed. Never treat an isolated return as a new arrival.
    misses = [r["Outside"] for r, _ in trials if not r["FirstShot"]]
    hits = [r for r, _ in trials if r["FirstShot"] > OPENING]
    return dict(Trials=len(trials), Early=early["FirstHits"], Opening=early["OpeningHits"],
                EarlySearch=early["ConstantRateHits"], EarlyExpected=early["ExpectedHits"],
                ScaledEarly=early["OpeningHits"] + ratio * early["ConstantRateHits"],
                **late, Ratio=ratio, Kills=sum(r["Kill"] for r, _ in trials),
                EarlyKills=sum(r["Kill"] and r["FirstShot"] <= OPENING for r, _ in trials),
                GivenFirst=sum(model["Fatal"] for r, model in trials if r["FirstShot"]),
                DailyStarts=daily("Bouts"), Forecast=daily("Kills"), OpeningOnly=daily("OpeningKills"),
                RestartForecast=sum(restart(model, r["Seconds"]) for r, model in trials),
                ScaledForecast=scaled_kills(trials, ratio), Misses=len(misses),
                MissOutsideMedian=median(misses) if misses else None,
                LateNeverOutside=sum(r["Outside"] == 0 for r in hits),
                LateOutsideBeforeHit=sum(r["Outside"] > r["Seconds"] - r["FirstShot"] + EPSILON for r in hits))


def scaled_kills(trials, ratio):
    return sum(r["Seconds"] * rescore(model, ratio) / DAY for r, model in trials)


def transfer(label, source, target):
    """Check whether a search multiplier estimated on one set also works on related encounters."""
    late = window(source, OPENING)
    ratio = late["Late"] / late["Expected"]
    return dict(Comparison=label, Ratio=ratio, Kills=sum(r["Kill"] for r, _ in target),
                Forecast=scaled_kills(target, 1), ScaledForecast=scaled_kills(target, ratio))


def residuals(trials):
    """Keep the same offset together even when pooling different current strengths."""
    by_seed = {}
    for row, model in trials:
        late = late_pair(row, model, OPENING)
        seed = row["Seed"]
        by_seed[seed] = by_seed.get(seed, 0) + late["Late"] - late["Expected"]
    return by_seed


def uncertainty(trials, control=None):
    errors = residuals(trials)
    if control is not None:
        other = residuals(control)
        require(errors.keys() == other.keys(), "unmatched search offsets")
        errors = {s: value - other[s] for s, value in errors.items()}

    def total(seeds):
        return sum(errors[s] for s in seeds)

    low, high = sensitivity(errors, total)
    return dict(Residual=total(errors), Lower=low, Upper=high)


def seafloor_controls(root, update):
    """Use only the wider starts from the older pursuit panels, with their own seeds and ATP supplies."""
    plans, fuel, _ = motility.read(update, None, forecasts_only=True)
    for panel, path in PANELS.items():
        _, _, live = motility.read(root / path, panel == "Powered", panel == "Still")
        for prey in PREY:
            pair = "flagellum", prey
            plan = plans[pair]
            if panel != "Powered":
                plan = motility.schedule(plan | fuel[pair] | (fuel[pair]["StillWater"] if panel == "Still" else {}))
            model = phases(plan)
            trials = [(live[(*pair, seed)], model) for seed in range(113, 149)]
            yield dict(Panel=panel, Habitat="Seafloor", Prey=prey, Speed=plan["CurrentSpeed"]), trials


def analyze(root, update, habitat=None):
    _, live, plans = replay_inputs(root / "biome-currents/run.log", update, root / "recovery-update/update.log",
                                   habitat)
    cases = {}
    tables = dict(cases=[], windows=[], contrasts=[], transfer=[])
    for key, plan in sorted(plans.items()):
        model = phases(plan)
        cases[key] = [(r, model) for r in live[key].values()]

    def record(label, trials):
        require(all(not r["LostHunter"] and not r["LostPrey"] and (r["Kill"] or r["Seconds"] == DAY)
                    for r, _ in trials), label)
        for start in (OPENING, 25, 30, 40):
            late = window(trials, start)
            tables["windows"].append(label | late)
            if start == OPENING:
                tables["cases"].append(label | accounts(trials, late))

    for (habitat, prey, speed), trials in cases.items():
        record(dict(Panel="Biome", Habitat=habitat, Prey=prey, Speed=speed), trials)
    for label, trials in seafloor_controls(root, update):
        record(label, trials)

    for prey in PREY:
        strong = cases["Estuary", prey, 3] + cases["Coastal", prey, 4]
        matched = cases["Seafloor", prey, 3] + cases["Seafloor", prey, 4]
        tables["transfer"].append(transfer(f"Estuary and coast to seafloor at 3 and 4, {prey}", strong, matched))
        for habitat, trials in (("Estuary+Coastal", strong), ("Seafloor", matched)):
            record(dict(Panel="Paired", Habitat=habitat, Prey=prey, Speed="3+4"), trials)
        contrasts = [("Estuary+Coastal", "3+4", strong, matched)]
        for speed in (0.8, 0):
            contrasts.append(("Tidepool", speed, cases["Tidepool", prey, speed], cases["Seafloor", prey, speed]))
        for habitat, strength, trials, control in contrasts:
            for comparison, values in (("Observed minus expected", uncertainty(trials)),
                                       ("Difference from seafloor", uncertainty(trials, control))):
                tables["contrasts"].append(dict(Habitat=habitat, Prey=prey, Speed=strength,
                                                Comparison=comparison, **values))
    pool = cases["Tidepool", "flagellum", 0.8]
    tables["transfer"].append(transfer("Tidepool swimmers to crawlers", pool, cases["Tidepool", "crawl", 0.8]))
    tables["transfer"].append(transfer("Tidepool swimmers to still water", pool, cases["Tidepool", "flagellum", 0]))
    return tables


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("baseline", type=Path)
    parser.add_argument("update", type=Path, help="version 7 or 8 forecast log")
    parser.add_argument("--previous", type=Path, help="version 7 forecast log when checking version 8")
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()
    write_tables(analyze(args.baseline, args.update, args.previous), args.output)
