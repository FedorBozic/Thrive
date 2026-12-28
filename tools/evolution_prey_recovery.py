"""Compare matched clade worlds varying prey nutrients or access to the public corpse cloud."""
import argparse
from collections import Counter, defaultdict
import csv
import json
import math
from pathlib import Path

from evolution_injectors import history
from evolution_lab import habitat_areas, prey_diets, ratio
from evolution_recycling import CARBON


ARMS = ("energy", "nitrogen", "phosphorus", "combined")
CLOUD_ARMS = ("legacy", "clouds")
ELEMENTS = ("Nitrogen", "Phosphorus")


def experiments(root, corpse_clouds=False):
    configs, reference = {}, None
    for arm in CLOUD_ARMS if corpse_clouds else ARMS:
        config = json.loads((root / arm / "experiment.json").read_text(encoding="utf-8"))
        fixed = config.copy()
        if corpse_clouds:
            if fixed.pop("corpseClouds", None) is not (arm == "clouds"):
                raise ValueError(f"Wrong corpse cloud setting in {root / arm}")
        if (fixed.pop("preyRecovery", None) != ("combined" if corpse_clouds else arm) or
                config.get("systemRemoval") != "species" or
                config["dynamics"] != "clade" or config["treatment"] != "combined" or not config.get("build") or
                any(config.get(k) for k in ("noInjectors", "extraSearch", "budgetedRemoval", "removalAllocation",
                                            "guaranteeInjectorRemoval", "retryFailedSplits"))):
            raise ValueError(f"Unexpected prey recovery policy in {root / arm}")
        if reference is not None and fixed != reference:
            raise ValueError(f"Unmatched experiment settings in {root}")
        reference = fixed
        configs[arm] = config
    return configs


def supported(row, diet, arm, *, nutrients=True, energy=True):
    """Hold claims, incoming attacks and costs fixed. Remove only the specified injector returns."""
    available = row["Primary"] + row["Food"] - (0 if energy else diet.get("InjectedEnergy", 0) / row["Cost"])
    if available <= 0:
        return 0
    capacity = available
    for element in ELEMENTS:
        quota = row[element]
        if not quota:
            continue
        limit = row["Water" + element + "Limit"]
        if arm in (element.lower(), "combined"):
            fixed = diet.get("Injected" + element, 0) if nutrients else 0
            residual = quota - diet.get("Ordinary" + element, 0) / available
            limit = (quota * limit + fixed) / residual if residual > 0 else math.inf
        capacity = min(capacity, limit)
    return capacity


def meals(ledger, arm, carriers):
    """Area-weight once. The material ledger includes every prey and hunter, even extinct ones."""
    if ledger["PreyRecovery"].lower() != arm:
        raise ValueError("Wrong recovery setting")
    areas = habitat_areas(ledger)
    diets, errors = prey_diets(ledger)
    if errors:
        raise ValueError("Unbalanced prey catches")
    balance = Counter(killedCarbon=0, ingestedCarbon=0, injectedKills=0, injectedCarbon=0, injectedBodyCarbon=0,
                      injectedBodyNitrogen=0, injectedBodyPhosphorus=0)
    bodies = {(r["Patch"], r["Habitat"], r["ID"]): r for r in ledger["CladeFlux"]}
    for source in ledger["Budgets"]:
        if hunt := source.get("Hunt"):
            # Hunts have already been multiplied by habitat area.
            carbon = hunt["Biomass"] * CARBON
            balance["killedCarbon"] += carbon * hunt["Killed"]
            balance["ingestedCarbon"] += (carbon * (hunt["Killed"] - hunt["Unrecovered"]) *
                                          ledger["OrganicMatter"]["Rates"]["Ingestion"])
            victim = bodies[source["Patch"], source["Habitat"], hunt["Prey"]]
            balance["injectedKills"] += hunt["InjectorKills"]
            balance["injectedBodyCarbon"] += carbon * hunt["InjectorKills"]
            injected = sum(s["Energy"] for s in hunt["Injectors"] or []) / hunt["EnergyPerKill"]
            balance["injectedCarbon"] += carbon * injected * ledger["OrganicMatter"]["Rates"]["Ingestion"]
            for element in ELEMENTS:
                balance["injectedBody" + element] += victim["Body" + element] * hunt["InjectorKills"]
    balance["debrisCarbon"] = balance["killedCarbon"] - balance["ingestedCarbon"]
    credited = math.fsum(row["Flux"]["Ingested"] * CARBON for row in ledger["OrganicMatter"]["Cohorts"])
    if not math.isclose(credited, balance["ingestedCarbon"], rel_tol=1e-6, abs_tol=1e-12):
        raise ValueError("Disagreement between carbon ingestion and corpse release")
    feeding = {key: Counter() for key in carriers}
    for row in ledger["CladeFlux"]:
        key = row["Patch"], row["Habitat"], row["ID"]
        area = areas[key[:2]]
        diet = diets.get(key, {})
        support = row["Capacity"]
        fraction = ratio(support, row["Primary"] + row["Food"])
        for element in ELEMENTS:
            killed = row["Killed"] * row["Body" + element]
            ingested = diet.get("Injected" + element, 0) + diet.get("Ordinary" + element, 0) * fraction
            balance["injected" + element] += area * diet.get("Injected" + element, 0)
            used = row["Prey" + element]
            expected = min(ingested, support * row[element]) if arm in (element.lower(), "combined") else 0
            if not math.isclose(expected, used, rel_tol=1e-6, abs_tol=1e-15):
                raise ValueError(f"Wrong {element} credit at {key}")
            balance["killed" + element] += area * killed
            balance["ingested" + element] += area * ingested
            balance["used" + element] += area * used
            balance["water" + element] += area * (support * row[element] - used)

        if row["ID"] not in carriers or not support:
            continue
        hunter = feeding[row["ID"]]
        if not math.isclose(supported(row, diet, arm), support, rel_tol=1e-6, abs_tol=1e-12):
            raise ValueError(f"Wrong hunter support at {key}")
        survivors = row["Population"]
        hunter["supported"] += area * support
        hunter["survivors"] += area * survivors
        if any(diet.get("Injected" + k) for k in ("Energy", *ELEMENTS)):
            # Withhold one element at a time from this very same meal. Switching the
            # entire world would also change conventional catches and the prey mix.
            for element in ELEMENTS:
                if arm in (element.lower(), "combined"):
                    reduced = {**diet, "Injected" + element: 0}
                    remaining = supported(row, reduced, arm)
                    hunter[element] += area * max(0, survivors - max(0, remaining - row["Killed"]))
            for name, energy in (("nutrient", True), ("all", False)):
                if energy and arm == "energy":
                    continue
                alternative = supported(row, diet, arm, nutrients=False, energy=energy)
                gain = survivors - max(0, alternative - row["Killed"])
                hunter[name] += area * max(0, gain)
        hunter["faster"] += area * support * (row["FedFitness"] > row["Fitness"] * (1 + 1e-10))
    for element in ELEMENTS:
        # These are residual material streams, never additional available water on this turn.
        balance["debris" + element] = balance["killed" + element] - balance["ingested" + element]
        balance["waste" + element] = balance["ingested" + element] - balance["used" + element]
        if min(balance["debris" + element], balance["waste" + element], balance["water" + element]) < -1e-12:
            raise ValueError(f"Overdrawn {element} ledger")
    return balance, feeding


def defense_gains(observations, end):
    """Only score changes within a surviving ID. A late gain has incomplete follow-up."""
    seen = {(c["generation"], c["id"]): c for c in observations}
    for c in observations:
        if c["parent"] is not None:
            continue
        g, key = c["generation"], c["id"]
        for trait in ("armor", "adhesion"):
            before = c["prior" + trait.title()]
            if c[trait] <= before:
                continue
            retained = None
            if g + 4 <= end:
                retained = all(seen.get((i, key), {}).get(trait, 0) > before for i in range(g, g + 5))
            yield dict(generation=g, id=key, trait=trait, before=before, after=c[trait],
                       priorLoss=c["priorLossFraction"], currentLoss=c["lossFraction"], retained5=retained)


def measure(folder, config, seed, arm):
    turns, carriers, sustained = [], [], set()
    joint = set()
    streaks = Counter()
    combined = Counter()

    def observe(sample, previous, cells):
        generation = sample["Generation"]
        armed = {key for key, c in cells.items() if key != sample["Player"] and c["armed"]}
        ledger = sample["Accounting"]
        if "corpseClouds" in config and ledger.get("CorpseClouds") != config["corpseClouds"]:
            raise ValueError(f"Wrong corpse cloud policy in {folder} at G{generation}")
        balance, feeding = meals(ledger, config["preyRecovery"], armed)
        totals = Counter()
        for key, amounts in feeding.items():
            totals.update(amounts)
            dependence = ratio(amounts["nutrient"], amounts["survivors"])
            total = ratio(amounts["all"], amounts["survivors"])
            cell = cells[key]
            for share, counts, specialists in ((dependence, streaks, sustained), (total, combined, joint)):
                counts[key] = counts[key] + 1 if share >= 0.30 else 0
                if counts[key] >= 5:
                    specialists.add(key)
            carriers.append(dict(generation=generation, id=key, survivors=amounts["survivors"],
                                 nitrogenGain=amounts["Nitrogen"], phosphorusGain=amounts["Phosphorus"],
                                 nutrientGain=amounts["nutrient"], allGain=amounts["all"],
                                 dependence=dependence, totalDependence=total, energyShare=cell["diet"],
                                 localEnergyShare=cell["peakLocalDiet"], kills=cell["kills"], upgraded=cell["upgraded"],
                                 organic=cell["organic"], hydrolase=cell["hydrolase"]))
        for key in set(streaks) - armed:
            del streaks[key]
            del combined[key]
        turns.append(dict(generation=generation, supported=totals["supported"], survivors=totals["survivors"],
                          nitrogenGain=totals["Nitrogen"], phosphorusGain=totals["Phosphorus"],
                          nutrientGain=totals["nutrient"], allGain=totals["all"], faster=totals["faster"], **balance))

    match, world, _, observations = history(folder, config, seed, arm, observe)
    world.update(nutrientSpecialist5=len(sustained), jointSpecialist5=len(joint),
                 maxTotalDependence=max((c["totalDependence"] for c in carriers), default=0),
                 adhesionAfterHeavyHit=sum(c["adhesion"] > c["priorAdhesion"] for c in observations
                                           if c["parent"] is None and c["priorLossFraction"] >= 0.01),
                 maxDependence=max((c["dependence"] for c in carriers), default=0),
                 **{"final_" + k: v for k, v in turns[-1].items() if k != "generation"})
    return match, world, turns, carriers, defense_gains(observations, config["generations"])


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("origins", nargs="+", type=Path, help="Folders each containing all treatments")
    parser.add_argument("--corpse-clouds", action="store_true", help="Pair legacy and clouds with both nutrients on")
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()
    tables = defaultdict(list)
    seen = set()
    arms = CLOUD_ARMS if args.corpse_clouds else ARMS
    for root in args.origins:
        configs = experiments(root, args.corpse_clouds)
        base = configs[arms[0]]
        for i in range(base["worlds"]):
            key = base["scenario"], base["seed"] + i
            if key in seen:
                raise ValueError(f"Duplicate pairing {key}")
            seen.add(key)
            reference, worlds = None, {}
            for arm, config in configs.items():
                folder = root / arm / f"world-{i+1:04}"
                match, world, turns, carriers, gains = measure(folder, config, key[1], arm)
                if reference is not None and match != reference:
                    raise ValueError(f"Different starting world or turn seeds in {folder}")
                reference = match
                worlds[arm] = world
                label = dict(scenario=key[0], seed=key[1], arm=arm)
                tables["worlds"].append(dict(**label, **world))
                tables["turns"].extend(dict(**label, **row) for row in turns)
                tables["carriers"].extend(dict(**label, **row) for row in carriers)
                tables["defenses"].extend(dict(**label, **row) for row in gains)
                if arm != arms[0]:
                    delta = {k: v - worlds[arms[0]][k] for k, v in world.items() if k != "first"}
                    tables["pairs"].append(dict(**label, **delta))
            print(f"{key[0]} seed {key[1]} complete", flush=True)

    args.output.mkdir(parents=True, exist_ok=True)
    for name, rows in tables.items():
        with (args.output / f"{name}.csv").open("w", encoding="utf-8", newline="") as stream:
            if rows:
                writer = csv.DictWriter(stream, fieldnames=rows[0])
                writer.writeheader()
                writer.writerows(rows)
    for arm in arms:
        group = [w for w in tables["worlds"] if w["arm"] == arm]
        print(arm, "  ".join(f"{k} {sum(w[k] for w in group)}" for k in
                            ("final_wild", "final_armed", "injectorSpecialist5", "nutrientSpecialist5",
                             "jointSpecialist5", "afterHeavyHit", "armorAfterHeavyHit", "adhesionAfterHeavyHit")))


if __name__ == "__main__":
    main()
