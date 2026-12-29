"""Locate missed swimming hunter kills using saved injector encounters and ATP-aware plans."""
import argparse
import math
from pathlib import Path

import evolution_motility as motility
from evolution_motility import DAY, DESIGNS, require
from evolution_replenished import write_tables


PANELS = {"Currents": "pursuit/glucose.log", "Still": "pursuit/still.log", "Powered": "powered.log"}
# GetNearestPreyItem checks squared distance against 2500 times relative aggression.
RADIUS = math.sqrt(2500 * 100 / 400)
HEALING_DELAY = 5
EPSILON = 1e-4


def first_window(trials, start, end):
    """Compare first strikes only while still waiting for the first shot, with the port ready."""
    observed = expected = opening = seconds = 0
    for row, model in trials:
        first = row["FirstShot"]
        wait = max(0, min(end, first or row["Seconds"]) - start)
        seconds += wait
        observed += start < first <= end
        # The port starts ready. Count one opening opportunity in the first window
        # only, then integrate the uninterrupted search rate up to the first hit.
        if "Opening" in model:
            if start == 0:
                opening += model["Opening"]
            expected += wait / DAY * model["ReadySearch"]
        else:
            expected += wait / DAY * model["Bouts"] / model["Available"]
    return dict(Start=start, End=end, WaitingSeconds=seconds, FirstHits=observed, ConstantRateHits=expected,
                OpeningHits=opening, ExpectedHits=opening + expected)


def stages(trials):
    """A trial contains one target. Never count re-entry into reach as a fresh prey arrival."""
    rows = [r for r, _ in trials]
    hits = [(r, model) for r, model in trials if r["Shots"]]
    days = sum(r["Seconds"] for r in rows) / DAY

    def expected(field):
        return sum(r["Seconds"] / DAY * model[field] for r, model in trials)

    # Hold ends on the first exit after shot one. The ATP-refill log has Hold and Left
    # but lacks the detailed focus, chase geometry and pre-strike health observations.
    second_hits = [r for r, _ in hits if r["SecondShot"]]
    returns = [r for r in second_hits if r["Left"] and r["SecondShot"] - r["FirstShot"] > r["Hold"] + EPSILON]
    late = [r for r in returns if r["SecondShot"] - r["FirstShot"] > HEALING_DELAY + EPSILON]
    censored = sum(not r["SecondShot"] and r["Seconds"] - r["FirstShot"] < HEALING_DELAY for r, _ in hits)
    chase = motility.pursuit(rows) if "Chasing" in rows[0] else {}
    if chase:
        require(chase["Returned"] == len(returns), "exit and separation traces disagree")

    # Replace only the number of successful starts, preserving prey-specific fatality
    # and expected shots per sequence. This is bookkeeping, not a refitted schedule.
    conditional = sum(model["Fatal"] for _, model in hits)
    kills = sum(r["Kill"] for r in rows)
    return dict(Trials=len(rows), Days=days, Outside=sum(r["Outside"] for r in rows) / (days * DAY),
                Armed=sum(r["Pursuit"] > 0 for r in rows), Reached=sum(r["Contacts"] > 0 for r in rows),
                FirstHits=len(hits), ModelStarts=expected("Bouts"), SecondHits=len(second_hits),
                CensoredAtFive=censored, HeldCycle=sum(r["Hold"] >= motility.CYCLE for r, _ in hits),
                HeldHits=len(second_hits) - len(returns), ReturnHits=len(returns),
                LateReturns=len(late), LateKills=sum(r["Kill"] for r in late),
                LateWounded=sum(r["SecondHealth"] < 50 for r in late) if chase else None,
                ExtraShotsAfterLateReturn=sum(r["Shots"] - 2 for r in late),
                FocusLost=chase.get("FocusLost"), PathSpeed=chase.get("PathSpeed"),
                ClosingSpeed=chase.get("ClosingSpeed"), TowardSpeed=chase.get("TowardSpeed"),
                Kills=kills, ModelKills=expected("Kills"), KillsGivenStarts=conditional,
                ModelHeldGivenStarts=sum(model["Held"] for _, model in hits),
                ModelReturnsGivenStarts=sum(model["Returned"] for _, model in hits),
                ModelLateGivenStarts=sum(model.get("Delayed", 0) for _, model in hits),
                Shots=sum(r["Shots"] for r in rows), ModelShots=expected("Shots"),
                ShotsGivenStarts=sum(model["Shots"] / model["Bouts"] for _, model in hits),
                LivePerDay=kills / days, ModelPerDay=expected("Kills") / days, GivenStartsPerDay=conditional / days)


def missed_stage(row):
    for field in ("Pursuit", "Contacts", "Shots", "SecondShot", "Kill"):
        if not row[field]:
            return field
    return None


def analyze(root, wounds=False):
    replay = "wound-update" if wounds else "atp-update"
    plans, budgets, _ = motility.read(root / replay / "update.log", None, forecasts_only=True)
    stages_by_prey, windows, paired = [], [], []
    controls = {}
    for panel, log in PANELS.items():
        powered = panel == "Powered"
        _, _, live = motility.read(root / log, powered, panel == "Still")
        trials = []
        for prey in DESIGNS:
            pair = "flagellum", prey
            plan = plans[pair] if powered else plans[pair] | budgets[pair]
            require(plan["InjectorVersion"] == (4 if wounds else 3), pair)
            # Check the reconstruction, then keep the C# totals at their original precision.
            model = motility.factors(motility.schedule(plan))
            model.update(Shots=plan["Shots"], Kills=plan["Kills"])
            for seed in range(113, 149):
                key = (*pair, seed)
                row = live[key]
                require(not row["LostHunter"] and not row["LostPrey"] and not row["Close"], key)
                require(not row["Contacts"] or row["Pursuit"] > 0, key)
                control = controls.setdefault(key, row)
                require(all(row[k] == control[k] for k in ("X", "Z")), key)
                if panel == "Still" and row["Kill"] != control["Kill"]:
                    # Classify the losing trial by the first milestone it did not reach.
                    loser = control if row["Kill"] else row
                    paired.append(dict(Prey=prey, Seed=seed, StillMinusCurrent=1 if row["Kill"] else -1,
                                       FirstMissed=missed_stage(loser)))
                trials.append((row, model))

        for prey in ("all", *DESIGNS):
            group = [(r, b) for r, b in trials if prey == "all" or r["Prey"] == prey]
            for location in ("all", "inside", "outside"):
                subset = [(r, b) for r, b in group if location == "all" or
                          (math.hypot(r["X"], r["Z"]) <= RADIUS) == (location == "inside")]
                tag = dict(Panel=panel, Prey=prey, InitialRange=location)
                stages_by_prey.append(tag | stages(subset))
                for start, end in ((0, 10), (10, 20), (20, DAY)):
                    windows.append(tag | first_window(subset, start, end))
    return dict(stages=stages_by_prey, timing=windows, changed_kills=paired)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("baseline", type=Path, help="motility log directory with the ATP replay")
    parser.add_argument("--wounds", action="store_true", help="use the revised opening and follow-up schedule")
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()
    write_tables(analyze(args.baseline, args.wounds), args.output)


if __name__ == "__main__":
    main()
