"""Locate losses during approach and follow-up in the saved injector biome trials."""
import argparse
from pathlib import Path
from statistics import median

import evolution_motility as motility
from evolution_injector_currents import replay_inputs, sensitivity
from evolution_injector_pursuit import EPSILON, HEALING_DELAY, first_window
from evolution_injector_residuals import continuation, inside, observed_window
from evolution_motility import DAY, require
from evolution_replenished import write_tables


def outside_before_hit(row):
    """Only total time outside the moving sample was logged. Bound its overlap with the first-hit clock."""
    wait = row["FirstShot"] or row["Seconds"]
    after = row["Seconds"] - wait
    return max(0, row["Outside"] - after), min(wait, row["Outside"])


def protection(row):
    """Classify hit one and bound later exposure assuming only injector damage in these 50 HP trials."""
    gap = row["SecondShot"] - row["FirstShot"]
    hp = row["SecondHealth"]
    # Allow an extra physics tick of healing before ruling out a 25 HP first strike.
    ceiling = 25 + max(0, gap + 0.05 - HEALING_DELAY) * 1.5
    if hp < 37.5 - EPSILON:
        first = "free"
    elif hp > ceiling + EPSILON:
        first = "protected"
    else:
        first = "unknown"
    # Even without further healing, the remaining shots could not kill at 12.5 each.
    later_free = row["Kill"] and hp > 12.5 * (row["Shots"] - 1) + EPSILON
    return first, later_free


def stages(rows, model):
    trials = [(r, model) for r in rows]
    early = observed_window(trials, 0, 20)
    late = first_window(trials, 20, DAY)
    wait = early["WaitingSeconds"] + late["WaitingSeconds"]
    lower, upper = map(sum, zip(*(outside_before_hit(r) for r in rows)))
    expected = early["ExpectedHits"] + late["ExpectedHits"]
    hazard = model["ReadySearch"] / DAY
    hits = [r for r in rows if r["FirstShot"]]
    failed = [r for r in rows if r["Pursuit"] and not r["Contacts"]]
    missed = [r for r in rows if r["Contacts"] and not r["Shots"]]
    seconds = sum(r["Seconds"] for r in rows)

    def speed(group, key):
        time = sum(r["Chasing"] for r in group)
        return sum(r[key] for r in group) / time if time else None

    return dict(Trials=len(rows), Days=seconds / DAY, Armed=sum(r["Pursuit"] > 0 for r in rows),
                Reached=sum(r["Contacts"] > 0 for r in rows), First=len(hits),
                Second=sum(r["Shots"] >= 2 for r in rows), Kills=sum(r["Kill"] for r in rows),
                DidNotClose=len(failed), MissedPort=len(missed),
                MissedArmedFacing=sum(r["ArmedFacing"] for r in missed),
                Closing=speed(rows, "Closing"), Path=speed(rows, "Path"),
                FailedClosing=speed(failed, "Closing"), FailedPath=speed(failed, "Path"),
                FailedChaseMedian=median(r["Chasing"] for r in failed) if failed else None,
                FailedOutsideMedian=median(r["Outside"] for r in failed) if failed else None,
                FirstMedian=median(r["FirstShot"] for r in hits) if hits else None,
                Early=early["FirstHits"], ExpectedEarly=early["ExpectedHits"],
                Late=late["FirstHits"], ExpectedLate=late["ExpectedHits"],
                Wait=wait, OutsideLower=lower, OutsideUpper=upper,
                # Sensitivity only. Keep the opening opportunity and discount only the ready search clock.
                LocalFirstLower=expected - upper * hazard, LocalFirstUpper=expected - lower * hazard,
                FirstExpected=expected, GivenFirst=len(hits) * model["Fatal"])


def follow_up(plan, model, rows):
    require(model["HealingFraction"] == 1 and not any(r["TargetLowATP"] for r in rows), "crawler ATP")
    seconds = sum(r["Seconds"] for r in rows)
    duty = sum(r["TargetAttached"] for r in rows) / seconds
    # Substitute only the posture weight, keeping observed inputs and paid movement fixed.
    measured = motility.factors(plan | dict(Attached=duty))
    second = [r for r in rows if r["SecondShot"]]
    changes = [protection(r) for r in second]

    def resume(damage, limit=True):
        return sum(continuation(model, r["SecondHealth"], damage, DAY - r["SecondShot"] if limit else DAY,
                                r["SecondShot"] - r["FirstShot"] > HEALING_DELAY + EPSILON) for r in second)

    return dict(ProtectedTime=duty, AssumedTime=plan["Attached"], ProtectedStarts=model["Protected"],
                ExpectedKills=plan["Kills"] * seconds / DAY, MeasuredDutyKills=measured["Kills"] * seconds / DAY,
                SecondExpected=sum(r["Shots"] > 0 for r in rows) * model["Retention"],
                ProtectedFirst=sum(first == "protected" for first, _ in changes),
                FreeFirst=sum(first == "free" for first, _ in changes),
                LaterFree=sum(free for _, free in changes),
                LostProtection=sum(first == "protected" and free for first, free in changes),
                GapMedian=median(r["SecondShot"] - r["FirstShot"] for r in second) if second else None,
                FromSecondProtected=resume(12.5), FromSecondFree=resume(25),
                ProtectedFullTime=resume(12.5, False),
                OutsideAfterSecond=sum(not r["Kill"] and r["Outside"] > r["SecondShot"] + EPSILON for r in second))


def pairs(control, trial):
    require(control.keys() == trial.keys(), "unmatched positions")
    both = [(control[seed], trial[seed]) for seed in sorted(control)]
    result = dict(SameCentre=sum((a["CentreX"], a["CentreZ"]) == (b["CentreX"], b["CentreZ"]) for a, b in both))
    for field in ("Pursuit", "Contacts", "FirstShot", "Kill"):
        result[field + "Gained"] = sum(not a[field] and bool(b[field]) for a, b in both)
        result[field + "Lost"] = sum(bool(a[field]) and not b[field] for a, b in both)
        result[field + "Both"] = sum(bool(a[field]) and bool(b[field]) for a, b in both)
    result["NewKillsAfterBothHit"] = sum(bool(a["FirstShot"]) and not a["Kill"] and b["Kill"] for a, b in both)
    result["LostKillsAfterBothHit"] = sum(bool(b["FirstShot"]) and a["Kill"] and not b["Kill"] for a, b in both)
    for field in ("FirstShot", "Kill"):
        changes = [int(bool(b[field])) - int(bool(a[field])) for a, b in both]
        low, high = sensitivity(range(len(both)), lambda seeds: sum(changes[i] for i in seeds))
        result[field + "ChangeLower"] = low
        result[field + "ChangeUpper"] = high
    return result


def analyze(root):
    _, live, plans = replay_inputs(root / "biome-currents/run.log", root / "recovery-update/update.log")
    tables = dict(stages=[], ranges=[], crawlers=[], paired=[])
    for key in sorted(plans):
        habitat, prey, speed = key
        plan = plans[key]
        model = motility.factors(plan)
        rows = list(live[key].values())
        require(not any(r["LostHunter"] or r["LostPrey"] for r in rows), key)
        tag = dict(Habitat=habitat, Prey=prey, Speed=speed)
        data = stages(rows, model)
        tables["stages"].append(tag | data)
        for near in (True, False):
            group = [r for r in rows if inside(r) == near]
            tables["ranges"].append(tag | dict(Inside=near) | stages(group, model))
        if prey == "crawl":
            tables["crawlers"].append(tag | data | follow_up(plan, model, rows))
        controls = []
        if speed:
            controls.append((habitat, prey, 0))
        if habitat != "Seafloor":
            controls.append(("Seafloor", prey, speed))
        for other in controls:
            label = dict(Control=other[0], ControlSpeed=other[2])
            tables["paired"].append(tag | label | pairs(live[other], live[key]))
    return tables


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("baseline", type=Path)
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()
    write_tables(analyze(args.baseline), args.output)
