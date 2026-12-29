"""Validate current strength on fresh, paired injector trials across ground-bearing biomes."""
import argparse
import json
import math
import random
from pathlib import Path
from statistics import mean

import evolution_motility as motility
from evolution_injector_pursuit import EPSILON, HEALING_DELAY, first_window
from evolution_injector_residuals import observed_window
from evolution_motility import DAY, require
from evolution_replenished import write_tables


HABITATS = ("Cave", "Vents", "Tidepool", "Seafloor", "Estuary", "Coastal")
PREY = ("flagellum", "crawl")
SEEDS = range(213, 249)
REFERENCE = 1.5


def read(path):
    plans, live, speeds = {}, {}, {}
    offsets, centres, strengths = {}, {}, {}
    with path.open(encoding="utf-8-sig") as stream:
        for line in stream:
            kind, _, data = line.partition("Godot /out: ")[2].partition(" ")
            if kind not in ("CurrentPlan", "CurrentTrial"):
                continue
            row = json.loads(data)
            habitat, prey, speed = key = row["Habitat"], row["Prey"], row["CurrentSpeed"]
            require(row["Hunter"] == "flagellum" and habitat in HABITATS and prey in PREY, key)
            if kind == "CurrentPlan":
                require(key not in plans and row["InjectorVersion"] in (5, 6, 7, 8), key)
                require(row["SecondsPerDay"] == DAY, key)
                require(speeds.setdefault(habitat, row["Native"]) == row["Native"] > 0, key)
                require((row["Attached"] > 0) == (prey == "crawl"), key)
                plans[key] = motility.schedule(row)
                continue

            seed = row["Seed"]
            require(not row["Close"] and not row["Powered"] and row["Still"] == (speed == 0), key)
            require(key in plans and seed in SEEDS and seed not in live.setdefault(key, {}), (key, seed))
            require(offsets.setdefault(seed, (row["X"], row["Z"])) == (row["X"], row["Z"]), seed)
            centre = row["CentreX"], row["CentreZ"]
            require(centres.setdefault((habitat, seed), centre) == centre, (key, seed))
            require(math.hypot(row["X"], row["Z"]) >= 3, seed)
            motility.validate_trial(row, (key, seed))
            require(row["AttackerAttached"] == 0 and (prey == "crawl" or row["TargetAttached"] == 0), key)
            for role in ("Hunter", "Prey"):
                strength = row[role + "Strength"]
                if speed == 0:
                    require(strength == -1 and row["FlowSquared"] == row["DifferenceSquared"] == 0, key)
                else:
                    # Scale only the two bodies in the seafloor ladder. The current field keeps its phase.
                    scaled = strength * plans[key]["Native"] / speed
                    require(strength > 0 and row["FlowSquared"] > 0, key)
                    require(math.isclose(strengths.setdefault((habitat, prey, role), scaled), scaled,
                                         rel_tol=1e-5), (key, seed, role))
            live[key][seed] = row

    require(set(speeds) == set(HABITATS) and speeds["Seafloor"] == REFERENCE, "missing habitat or reference")
    expected = {(h, p, s) for h in HABITATS for p in PREY for s in (0, speeds[h])}
    expected.update(("Seafloor", p, s) for p in PREY for s in speeds.values())
    require(plans.keys() == live.keys() == expected, ("incomplete design", expected ^ live.keys()))
    require(len({p["InjectorVersion"] for p in plans.values()}) == 1, "mixed schedules")
    for key, plan in plans.items():
        require(live[key].keys() == set(SEEDS), ("missing seeds", key))
        still = plans[key[0], key[1], 0]
        for field in ("HunterSpeed", "PreySpeed", "HunterAvailable", "PreyAvailable", "HunterMovement",
                      "PreyMovement", "Attached", "Density", "ReferenceKills", "Chaoticness", "InverseScale"):
            require(still[field] == plan[field], (key, field))
        if key[2] == REFERENCE:
            require(plan["Kills"] == plan["ReferenceKills"], key)
    return plans, live


def rate(rows):
    return DAY * sum(r["Kill"] for r in rows) / sum(r["Seconds"] for r in rows)


def sensitivity(keys, measure):
    # Keep each offset together across both arms and all applicable biomes.
    rng = random.Random(213)
    keys = sorted(keys)
    values = sorted(measure(rng.choices(keys, k=len(keys))) for _ in range(5000))
    return values[124], values[4874]


def paired(still, current):
    require(still.keys() == current.keys(), "unmatched seeds")
    gained = sum(r["Kill"] and not still[s]["Kill"] for s, r in current.items())
    lost = sum(still[s]["Kill"] and not r["Kill"] for s, r in current.items())
    change = rate(current.values()) - rate(still.values())

    def difference(seeds):
        return rate([current[s] for s in seeds]) - rate([still[s] for s in seeds])

    low, high = sensitivity(still, difference) if current is not still else (0, 0)
    return dict(Gained=gained, Lost=lost, LiveChange=change, ChangeLower=low, ChangeUpper=high)


def describe(key, plans, live):
    habitat, prey, speed = key
    plan = plans[key]
    control = habitat, prey, 0
    rows = list(live[key].values())
    counts = motility.summarize(rows, plan)
    chase = motility.pursuit(rows)
    model = motility.factors(plan)
    trials = [(r, model) for r in rows]
    early = observed_window(trials, 0, 20)
    late = first_window(trials, 20, DAY)
    delayed = [r for r in rows if r["SecondShot"] - r["FirstShot"] > HEALING_DELAY + EPSILON]
    days = counts["Seconds"] / DAY
    observed = rate(rows)

    def rms(field):
        return math.sqrt(sum(r["Seconds"] * r[field] for r in rows) / counts["Seconds"])

    return dict(Habitat=habitat, Prey=prey, Speed=speed, Native=speed == plan["Native"],
                Chaoticness=plan["Chaoticness"], InverseScale=plan["InverseScale"],
                Trials=len(rows), Days=days, Kills=counts["Kills"], Live=observed, Model=plan["Kills"],
                Reference=plan["ReferenceKills"], ExpectedKills=days * plan["Kills"],
                ModelChange=plan["Kills"] - plans[control]["Kills"], **paired(live[control], live[key]),
                Armed=counts["Pursued"], Reached=counts["Reached"], First=counts["Hit"],
                Second=counts["SecondHits"], SecondExpected=counts["Hit"] * model["Retention"],
                Reacquired=counts["Reacquired"], LateSecond=len(delayed),
                LateAt25HP=sum(r["SecondHealth"] == 25 for r in delayed) if prey == "flagellum" else None,
                Early=early["FirstHits"], EarlyExpected=early["ExpectedHits"],
                FirstExpected=early["ExpectedHits"] + late["ExpectedHits"], GivenFirst=counts["Hit"] * model["Fatal"],
                Starts=plan["Bouts"] * days, FollowUp=plan["Retention"], Fatal=model["Fatal"],
                Exposure=model["ApproachExposure"], HealingFraction=model["HealingFraction"],
                LiveShots=counts["ShotsPerDay"], ModelShots=plan["Shots"], Closing=chase["ClosingSpeed"],
                Path=chase["PathSpeed"], Attached=counts["PreyAttached"], ModelAttached=plan["Attached"],
                Movement=counts["HunterMovement"], Paid=plan["HunterPaid"], Outside=counts["OutsideFraction"],
                PreyLowATP=counts["PreyLowATP"],
                FieldRMS=rms("FlowSquared"), DifferenceRMS=rms("DifferenceSquared"),
                OtherPreyDeaths=counts["OtherPreyDeaths"], HunterDeaths=counts["HunterDeaths"])


def errors(actual, forecast, reference):
    model = mean(abs(x - y) for x, y in zip(actual, forecast))
    flat = mean(abs(x - y) for x, y in zip(actual, reference))
    return model, flat, flat - model


def compare(cases, plans, live, prey, previous=None):
    forecasts = [plans[k]["Kills"] for k in cases]
    reference = [previous[k]["Kills"] if previous else plans[k]["ReferenceKills"] for k in cases]
    actual = [rate(live[k].values()) for k in cases]
    model, flat, gain = errors(actual, forecasts, reference)

    def improvement(seeds):
        rates = [rate([live[k][s] for s in seeds]) for k in cases]
        return errors(rates, forecasts, reference)[2]

    low, high = sensitivity(SEEDS, improvement)
    label = "PreviousMAE" if previous else "FixedMAE"
    return dict(Prey=prey, Cases=len(cases), MAE=model, Improvement=gain, Lower=low, Upper=high,
                **{label: flat})


def replay_inputs(path, update, recovery=None, habitat=None):
    if habitat:
        _, live, previous = replay_inputs(path, habitat, recovery)
    elif recovery:
        _, live, previous = replay_inputs(path, recovery)
    else:
        previous, live = read(path)
    plans = {}
    with update.open(encoding="utf-8-sig") as stream:
        for line in stream:
            kind, _, data = line.partition("Godot /out: ")[2].partition(" ")
            require(kind != "CurrentTrial", "expected forecasts only")
            if kind != "CurrentPlan":
                continue
            row = json.loads(data)
            key = row["Habitat"], row["Prey"], row["CurrentSpeed"]
            require(key in previous and key not in plans, key)
            old = previous[key]
            versions = (7, 8) if habitat else (6, 7) if recovery else (5, 6)
            require((old["InjectorVersion"], row["InjectorVersion"]) == versions, key)
            for field in ("Hunter", "Native", "Chaoticness", "InverseScale", "Attached", "Crawling",
                          "HunterAvailable", "PreyAvailable", "HunterMovement", "PreyMovement",
                          "HunterSpeed", "PreySpeed", "PreyPaid", "Density", "SecondsPerDay"):
                require(row[field] == old[field], (key, field))
            plans[key] = motility.schedule(row)
            if recovery:
                require(old["PreyCapacity"] == row["PreyCapacity"], key)
                control = motility.factors(row | dict(InjectorVersion=old["InjectorVersion"]))
                revised = motility.factors(row)
                fixed = ("Search", "Alignment", "Closing", "Interception", "HealingFraction")
                if habitat:
                    # Hold funded speed fixed while checking the opening and returns.
                    # A change of prey posture mix can move the aggregate fatality.
                    fixed += ("Initial", "Swept", "Opening", "Held", "FreeLate", "FreeRetry", "DelaySeconds")
                    if key[1] == "crawl":
                        fixed += ("ProtectedLate", "ProtectedRetry")
                    if key[0] in ("Estuary", "Coastal") and key[2] > REFERENCE:
                        require(revised["ReadySearch"] < control["ReadySearch"], key)
                    elif key[0] == "Tidepool" and key[1] == "flagellum":
                        require(revised["ReadySearch"] > control["ReadySearch"], key)
                    else:
                        require(all(value == old[f] for f, value in row.items() if f != "InjectorVersion"),
                                ("control changed", key))
                else:
                    fixed += ("ReadySearch",)
                for field in fixed:
                    require(revised[field] == control[field], (key, field))
            if ((not recovery and key[1] == "crawl" and key[2] <= REFERENCE) or
                    (recovery and not habitat and key[1] == "flagellum" and key[0] != "Tidepool")):
                require(all(old[f] == row[f] for f in ("Kills", "Shots", "Reassembly")), key)

    require(plans.keys() == previous.keys(), "incomplete biome replay")
    return previous, live, plans


def replay(path, update, recovery=None, habitat=None):
    previous, live, plans = replay_inputs(path, update, recovery, habitat)
    cases = []
    for key in sorted(plans):
        result = describe(key, plans, live)
        old = previous[key]
        model = motility.factors(old)
        trials = [(r, model) for r in live[key].values()]
        # Hold the new movement and return schedule fixed. A reserve covering even
        # the entire day's requested movement lets every wounded target regenerate.
        plan = plans[key]
        funded = motility.factors(plan | dict(PreyCapacity=plan["PreyMovement"] + 1))
        require(funded["HealingFraction"] == 1, key)
        result.update(Previous=old["Kills"], PreviousKills=old["Kills"] * result["Days"],
                      PreviousSecond=old["Retention"] * result["First"],
                      PreviousGivenFirst=model["Fatal"] * result["First"],
                      GivenFirstWithHealing=funded["Fatal"] * result["First"],
                      PreviousEarly=observed_window(trials, 0, 20)["ExpectedHits"])
        if recovery:
            current = motility.factors(plan)
            result.update(PreviousFirst=result["PreviousEarly"] + first_window(trials, 20, DAY)["ExpectedHits"],
                          PreviousOpening=model["Opening"], Opening=current["Opening"],
                          PreviousReady=model["ReadySearch"], Ready=current["ReadySearch"])
            if habitat:
                result.update(Late=result["First"] - result["Early"],
                              PreviousLate=result["PreviousFirst"] - result["PreviousEarly"],
                              LateExpected=result["FirstExpected"] - result["EarlyExpected"],
                              PreviousATP=old["Reassembly"], ATP=plan["Reassembly"])
        cases.append(result)
    scores = []
    for prey in PREY:
        native = [k for k, p in plans.items() if k[1] == prey and k[2] == p["Native"]]
        scores.append(compare(native, plans, live, prey, previous))
    return dict(biomes=cases, native_errors=scores)


def analyze(plans, live):
    rows = [describe(key, plans, live) for key in sorted(plans)]
    native = [r for r in rows if r["Native"]]
    ladder = [r for r in rows if r["Habitat"] == "Seafloor"]
    comparisons = []
    for prey in PREY:
        cases = [k for k, p in plans.items() if k[1] == prey and k[0] != "Seafloor" and k[2] == p["Native"]]
        comparisons.append(compare(cases, plans, live, prey))
    trials = [row for key in sorted(live) for row in live[key].values()]
    return dict(native=native, ladder=ladder, all_cases=rows, comparison=comparisons, trials=trials)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("log", type=Path)
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()
    write_tables(analyze(*read(args.log)), args.output)
