"""Compare paired clade runs with and without wild contractile injector acquisition."""
import argparse
import csv
import gzip
import json
from collections import Counter
from pathlib import Path

from evolution_lab import progress, ratio


def traits(cell):
    systems = {o["InternalName"]: o["Sliders"] or {} for o in cell["Systems"]}
    injector = systems.get("contractileInjector", {})
    return dict(id=cell["ID"], population=cell["Population"], armor=cell["ArmorPoints"],
                organic=cell["OrganicShare"], hydrolase=cell["HydrolaseShare"],
                adhesion=systems.get("pilus", {}).get("adhesiveStrength", 0),
                granules="glycogenGranules" in systems,
                armed="contractileInjector" in systems, penetration=injector.get("penetration", 0),
                payload=injector.get("payloadStrength", 0), speed=injector.get("reassemblySpeed", 0))


def local_diets(ledger):
    """Injector fraction in each habitat where the clade holds the all-prey predator role."""
    sites = {(c["Patch"], c["Habitat"], c["ID"]) for c in ledger["CladeFlux"] if "predator" in c["Niches"]}
    if not sites:
        return {}

    energy, injected = Counter(), Counter()
    for source in ledger["Budgets"]:
        patch, habitat = source["Patch"], source["Habitat"]
        for award in source["Awards"]:
            key = patch, habitat, award["ID"]
            if key in sites:
                energy[key] += award["Energy"]
        if source.get("Hunt"):
            for strike in source["Hunt"]["Injectors"] or []:
                key = patch, habitat, strike["ID"]
                if key in sites:
                    injected[key] += strike["Energy"]

    return {key: ratio(injected[key], energy[key]) for key in sites}


def predator_diets(ledger):
    peak = {}
    for key, share in local_diets(ledger).items():
        species = key[2]
        peak[species] = max(peak.get(species, 0), share)
    return peak


def census(sample, previous):
    """One entry per surviving ID, with diet summed across all its habitats and patches."""
    cells = {s["ID"]: traits(s) for s in sample["Species"]}
    if not sample["Generation"]:
        return cells

    ledger = sample["Accounting"]
    parents = {e["ID"]: e["Parent"] for e in sample["Events"]}
    killers, feeding, victims, energy, opening = (Counter() for _ in range(5))
    for source in ledger["Budgets"]:
        hunt = source.get("Hunt")
        if not hunt:
            continue
        victims[hunt["Prey"]] += hunt["InjectorKills"]
        for strike in hunt["Injectors"] or []:
            killers[strike["ID"]] += strike["Kills"]
            feeding[strike["ID"]] += strike["Energy"]
    for outcome in ledger["Outcomes"]:
        energy[outcome["ID"]] += outcome["Energy"]
        opening[outcome["ID"]] += outcome["Opening"]
    predators = predator_diets(ledger)

    for key, cell in cells.items():
        parent = parents.get(key) if key not in previous else None
        # A split inherits from the previous census. Its parent can also change this turn.
        old = previous[parent if parent is not None else key]
        cell.update(parent=parent, gain=cell["armed"] and not old["armed"],
                    reserveGain=cell["granules"] and not old["granules"],
                    reserveLoss=old["granules"] and not cell["granules"],
                    loss=old["armed"] and not cell["armed"], kills=killers[key], caught=victims[key],
                    lossFraction=ratio(victims[key], opening[key]), priorLossFraction=old.get("lossFraction", 0),
                    energy=energy[key], injectorEnergy=feeding[key], diet=ratio(feeding[key], energy[key]),
                    predator=key in predators, peakLocalDiet=predators.get(key, 0),
                    upgraded=cell["penetration"] + cell["payload"] + cell["speed"] > 0,
                    priorArmor=old["armor"], priorAdhesion=old["adhesion"], priorCaught=old.get("caught", 0),
                    priorOrganic=old["organic"], priorHydrolase=old["hydrolase"])
        for name, condition in (("carrying", cell["armed"]), ("reserveStreak", cell["granules"]),
                                ("killing", killers[key] > 0),
                                ("feeding", feeding[key] > 0), ("hunting", key in predators),
                                ("specialising", cell["armed"] and key in predators),
                                ("injectorSpecialist", cell["armed"] and cell["peakLocalDiet"] >= 0.30)):
            before = old.get(name, 0) if parent is None else 0
            cell[name] = before + 1 if condition else 0
    return cells


def generation_row(sample, living):
    ledger = sample["Accounting"]
    profiles = ledger["MutationProfiles"]
    wild = sum(c["population"] for c in living)
    armed = [c for c in living if c["armed"]]
    # Only within-ID changes count as a defence response. Exclude daughter differences
    # and do not treat simultaneous attacks as evidence of a previous threat.
    continuing = [c for c in living if c["parent"] is None]
    hit = [c for c in continuing if c["priorCaught"] > 0]
    heavy = [c for c in hit if c["priorLossFraction"] >= 0.01]
    thickened = [c for c in continuing if c["armor"] > c["priorArmor"]]
    victims = [c for c in hit if c["armor"] > c["priorArmor"]]
    return dict(generation=sample["Generation"], wild=len(living), population=wild,
                armed=len(armed), carrierShare=ratio(sum(c["population"] for c in armed), wild),
                gains=sum(c["gain"] for c in armed),
                inherited=sum(c["parent"] is not None and not c["gain"] for c in armed),
                losses=sum(c["loss"] and c["parent"] is None for c in living),
                killers=sum(c["kills"] > 0 for c in armed), feeders=sum(c["injectorEnergy"] > 0 for c in armed),
                predators=sum(c["predator"] for c in living), armedPredators=sum(c["predator"] for c in armed),
                upgraded=sum(c["upgraded"] for c in armed),
                injectorDiet=ratio(sum(c["injectorEnergy"] for c in armed), sum(c["energy"] for c in armed)),
                strongWalls=sum(c["armor"] >= 2 for c in living),
                strongWallShare=ratio(sum(c["population"] for c in living if c["armor"] >= 2), wild),
                continued=len(continuing), afterHit=len(hit), armorGains=len(thickened), armorAfterHit=len(victims),
                afterHeavyHit=len(heavy), armorAfterHeavyHit=sum(c["armor"] > c["priorArmor"] for c in heavy),
                adhesionGains=sum(c["adhesion"] > c["priorAdhesion"] for c in continuing),
                adhesionAfterHit=sum(c["adhesion"] > c["priorAdhesion"] for c in hit),
                **{k: sum(m[k] for m in profiles) for k in
                   ("InjectorProposals", "InjectorShortlisted", "ArmorProposals", "ArmorShortlisted")})


def world_row(turns, observations):
    """Measure uninterrupted runs. A G20 acquisition has no five-census follow-up at G20."""
    last = turns[-1]
    end = last["generation"]
    eligible = [c for c in observations if c["gain"] and c["generation"] <= end - 4]
    seen = {(c["generation"], c["id"]): c for c in observations}
    retained = sum(seen.get((c["generation"] + 4, c["id"]), {}).get("carrying", 0) >= 5 for c in eligible)
    row = dict(first=next((t["generation"] for t in turns if t["armed"]), None),
               eligible=len(eligible), retained=retained,
               armedIDs=len({c["id"] for c in observations if c["armed"]}),
               hitIDs=len({c["id"] for c in observations if c["caught"] > 0}),
               maxArmor=max((c["armor"] for c in observations), default=0),
               maxDiet=max((c["diet"] for c in observations), default=0),
               maxLocalDiet=max((c["peakLocalDiet"] for c in observations), default=0))
    for k in ("carrying", "killing", "feeding", "hunting", "specialising", "injectorSpecialist"):
        row[k + "5"] = len({c["id"] for c in observations if c[k] >= 5})
    for k in ("armed", "killers", "feeders", "predators", "armedPredators", "strongWalls", "upgraded"):
        row["ever_" + k] = any(t[k] for t in turns)
    for k in ("gains", "inherited", "losses", "continued", "afterHit", "armorGains", "armorAfterHit",
              "afterHeavyHit", "armorAfterHeavyHit",
              "adhesionGains", "adhesionAfterHit", "InjectorProposals", "InjectorShortlisted",
              "ArmorProposals", "ArmorShortlisted"):
        row[k] = sum(t[k] for t in turns)
    for k in ("wild", "armed", "carrierShare", "killers", "feeders", "armedPredators", "predators", "upgraded",
              "injectorDiet", "strongWalls", "strongWallShare"):
        row["final_" + k] = last[k]
    return row


def history(folder, config, seed, arm, observe=None):
    target = config["generations"]
    if progress(folder) != target:
        raise ValueError(f"Incomplete history in {folder}")
    turns, observations, seeds = [], [], []
    opening, cells = None, {}
    for g in range(target + 1):
        with gzip.open(folder / f"{g:06}.json.gz") as stream:
            sample = json.load(stream)
        if sample["Seed"] != seed or sample["Generation"] != g:
            raise ValueError(f"Seed or generation mismatch in {folder} at G{g}")
        seeds.append(sample["RunSeed"])
        previous = cells
        cells = census(sample, previous)
        carriers = {key for key, c in cells.items() if c["armed"]}
        if carriers and (arm == "control" or not g or sample["Player"] in carriers):
            raise ValueError(f"Unexpected starting, player or control injector in {folder} at G{g}")
        if not g:
            opening = sample["Species"], sample["Patches"]
            continue
        if observe is not None:
            observe(sample, previous, cells)
        living = [c for key, c in cells.items() if key != sample["Player"]]
        row = generation_row(sample, living)
        if arm == "control" and (row["InjectorProposals"] or row["afterHit"]):
            raise ValueError(f"Control contains injector activity in {folder} at G{g}")
        turns.append(row)
        observations.extend(dict(generation=g, **c) for c in living)
    return (opening, seeds), world_row(turns, observations), turns, observations


def paired_runs(root):
    """Each input has two standard EvolutionLab experiment directories."""
    configs = {arm: json.loads((root / arm / "experiment.json").read_text(encoding="utf-8"))
               for arm in ("control", "enabled")}
    control, enabled = configs.values()
    if not control.get("noInjectors") or enabled.get("noInjectors") or enabled["dynamics"] != "clade":
        raise ValueError(f"Expected an injector exclusion paired with ordinary clade flux in {root}")
    for key in ("schema", "scenario", "seed", "worlds", "generations", "checkpoint", "build", "treatment",
                "dynamics", "hydrogen", "noHeat", "noPhototrophy", "guaranteeInjectorRemoval", "retryFailedSplits",
                "extraSearch", "budgetedRemoval", "removalAllocation", "systemRemoval", "preyRecovery", "corpseClouds",
                "metabolicInjector", "carbohydrateReserves"):
        if control.get(key) != enabled.get(key):
            raise ValueError(f"Different {key} settings in {root}")
    for index in range(enabled["worlds"]):
        seed = enabled["seed"] + index
        match = None
        for arm, config in configs.items():
            folder = root / arm / f"world-{index + 1:04}"
            identity, world, turns, observations = history(folder, config, seed, arm)
            if match is not None and identity != match:
                raise ValueError(f"Different opening census or turn seeds in {folder}")
            match = identity
            yield dict(scenario=config["scenario"], seed=seed, arm=arm), world, turns, observations


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("pairs", nargs="+", type=Path, help="Directory containing control and enabled experiments")
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()
    tables = {"worlds": [], "generations": [], "clades": []}
    for root in args.pairs:
        for labels, world, turns, observations in paired_runs(root):
            tables["worlds"].append(dict(**labels, **world))
            tables["generations"].extend(dict(**labels, **t) for t in turns)
            tables["clades"].extend(dict(**labels, **c) for c in observations)

    args.output.mkdir(parents=True, exist_ok=True)
    for name, rows in tables.items():
        with (args.output / f"{name}.csv").open("w", encoding="utf-8", newline="") as stream:
            if rows:
                writer = csv.DictWriter(stream, fieldnames=rows[0])
                writer.writeheader()
                writer.writerows(rows)
    print(f"{len(tables['worlds']) // 2} matched pairs, {len(tables['clades'])} wild clade observations")


if __name__ == "__main__":
    main()

