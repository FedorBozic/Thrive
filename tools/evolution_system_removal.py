"""Compare system loss with extra attempts, final patch draws or paired allocation within existing budgets."""
import argparse
from collections import Counter, defaultdict
import csv
from itertools import combinations
import json
import math
from pathlib import Path
from statistics import median

from evolution_injectors import history
from evolution_removal import INJECTOR, trial_rows


ARMS = ("baseline", "expanded", "removal")
PAIRED = ("baseline", "budgeted")
ALLOCATION = ("patch", "species")
DELETIONS = 8
REPLACEABLE = {"IncreaseExpression", "DecreaseExpression", "ImproveEfficiency", "ChangeForaging"}
START = 7
BUDGET = 16
PROTECTED = {"Sequence", "AcquireSystem", "HorizontalTransfer", "RepairATPDeficit", "RestoreEnergy",
             "AdjustInjector", "AdjustPili"}
MEASURES = ("attempts", "generated", "viable", "shortlisted", "replacements", "daughters", "excludedInjectors",
            "ordinaryAttempts", "injectorProposals", "openingClades", "survivors", "finalClades", "effectiveClades",
            "roles", "inventories", "systemsPerClade", "armed", "carrierShare", "openings", "covered", "losses",
            "otherLosses", "gains", "inherited", "daughterLosses", "extinctions", "injectorLosses", "injectorGains",
            "firstOrdinaryAttempts", "firstInjectorProposals", "firstLosses", "patches", "totalGenerated",
            "totalShortlisted", "seconds", "searchMs", "splitTrials", "sustainedRoles", "sustainedPredators",
            "followedLosses", "reacquired")
SYSTEM_FIELDS = ("initial", "openings", "covered", "proposals", "niche", "losses", "daughterLosses", "inherited",
                 "residentGains", "daughterGains", "extinctions", "final", "eligible", "retained",
                 "targeted", "targetShortlisted", "targetReplaced", "targetDaughters", "followedLosses", "reacquired")


def experiments(root, budgeted=False, allocation=False):
    configs = {}
    reference = None
    arms = ALLOCATION if allocation else PAIRED if budgeted else ARMS
    for arm in arms:
        config = json.loads((root / arm / "experiment.json").read_text(encoding="utf-8"))
        fixed = config.copy()
        mode = fixed.pop("extraSearch", "baseline")
        redirected = fixed.pop("budgetedRemoval", False)
        policy = fixed.pop("removalAllocation", None)
        if (fixed.pop("systemRemoval", "original") != "original" or policy != (arm if allocation else None) or
                redirected != (arm == "budgeted") or
                mode != ("baseline" if budgeted or allocation else arm) or
                config.get("schema") != 1 or not config.get("build") or
                config.get("dynamics") != "clade" or config["generations"] < START or
                any(config.get(k) for k in ("noInjectors", "guaranteeInjectorRemoval", "retryFailedSplits"))):
            raise ValueError(f"Unexpected system search configuration in {root / arm}")
        if reference is not None and fixed != reference:
            raise ValueError(f"Different build, origins or experiment settings in {root}")
        reference = fixed
        configs[arm] = config
    return configs


def inventories(sample):
    return {s["ID"]: frozenset(o["InternalName"] for o in s["Systems"]) - {"cytoplasm", "nucleus"}
            for s in sample["Species"]}


def transitions(stats, before, after, parents, player):
    """Count continuing IDs, extinctions and daughter outcomes against the preceding census."""
    gains = []
    for key, systems in before.items():
        if key == player:
            continue
        for name in systems:
            stats[name]["openings"] += 1
            if key not in after:
                stats[name]["extinctions"] += 1
            elif name not in after[key]:
                stats[name]["losses"] += 1
    for key, systems in after.items():
        if key == player:
            continue
        daughter = key not in before
        old = before[parents[key] if daughter else key]
        if daughter:
            for name in old:
                stats[name]["inherited" if name in systems else "daughterLosses"] += 1
        for name in systems - old:
            stats[name]["daughterGains" if daughter else "residentGains"] += 1
            gains.append((key, name))
    return gains


def check_budget(profiles):
    """The paired runs use 16 per resident, capped at 64, and one shared shortlist of 20."""
    for p in profiles:
        if (p["Attempts"] != min(BUDGET * p["Residents"], 64) or
                not 0 <= p["Shortlisted"] <= min(p["Generated"], 20) or p["Generated"] > p["Attempts"] or
                any(sum(h[k] for h in p["Habitats"]) != p[k] for k in ("Attempts", "Shortlisted")) or
                any(h["Shortlisted"] > h["Attempts"] for h in p["Habitats"])):
            raise ValueError(f"Unexpected mutation budget in patch {p['Patch']}")


def check_allocation(sample, arm, before, allow_unused=False):
    """Reconstruct eligibility and turn order from the paid draws, independently of the winners."""
    ledger = sample["Accounting"]
    data = ledger["ExtraSearch"]
    mode = "InjectorFirst" if arm == "injector-first" else "Per" + arm.capitalize()
    if (not data or data["Mode"] != mode or data["Budget"] != DELETIONS or
            len(data["Attempts"]) > DELETIONS or (not allow_unused and len(data["Attempts"]) != DELETIONS)):
        raise ValueError(f"Wrong budget or number of paid deletions at G{sample['Generation']}")
    profiles = {p["Patch"]: p for p in ledger["MutationProfiles"]}
    residents = {(r["Patch"], r["ID"]) for r in ledger["Outcomes"] if not r["Founder"] and r["Previous"] > 0}
    if Counter(p for p, _ in residents) != {p: row["Residents"] for p, row in profiles.items()}:
        raise ValueError("Opening ranges disagree with the patch budgets")
    free = {}
    habitats = Counter()
    for slot in data["Allocation"]["Slots"]:
        patch, draw, index, parent = slot["Patch"], slot["Draw"], slot["Habitat"], slot["Parent"]
        p = profiles.get(patch)
        habitats[patch, index] += 1
        if (not p or not 1 <= draw <= p["Attempts"] or (patch, draw) in free or
                not 0 <= index < len(p["Habitats"]) or habitats[patch, index] > p["Habitats"][index]["Attempts"] or
                (patch, parent) not in residents or parent == sample["Player"] or not before.get(parent) or
                slot["Operation"] not in REPLACEABLE):
            raise ValueError(f"Invalid eligible draw {slot}")
        free[patch, draw] = slot
    group = "Patch" if arm == "patch" else "Parent"
    turns, used = Counter(), Counter()
    for trial in data["Attempts"]:
        key = trial["Patch"], trial["Draw"]
        selection = trial[group]
        if (key not in free or free[key]["Parent"] != trial["Parent"] or
                free[key]["Habitat"] != trial["Habitat"] or free[key]["Operation"] != trial["Displaced"] or
                turns[selection] != min(turns[s[group]] for s in free.values())):
            raise ValueError(f"Unpaid, repeated or out-of-turn {arm} deletion {trial}")
        del free[key]
        turns[selection] += 1
        parent = trial["Parent"]
        if (arm == "injector-first" and not used[parent] and INJECTOR in before[parent] and
                trial["Opportunity"] != INJECTOR):
            raise ValueError("Injector did not receive the carrier's first turn")
        used[parent] += 1
        if used[parent] == len(before[parent]):
            free = {k: s for k, s in free.items() if s["Parent"] != parent}
    if free and len(data["Attempts"]) < DELETIONS:
        raise ValueError("Unspent removal budget with eligible targets")


def range_rows(sample, before, after, covered, trials):
    """One row per opening wild ID, including IDs without an eligible draw."""
    ranges, slots, targets = defaultdict(set), defaultdict(list), defaultdict(list)
    ledger = sample["Accounting"]
    for r in ledger["Outcomes"]:
        if not r["Founder"] and r["Previous"] > 0:
            ranges[r["ID"]].add(r["Patch"])
    for s in ledger["ExtraSearch"]["Allocation"]["Slots"]:
        slots[s["Parent"]].append(s)
    for t in trials:
        targets[t["Parent"]].append(t)
    for key, systems in before.items():
        if key == sample["Player"]:
            continue
        offers = targets[key]
        current = after.get(key, systems)
        yield dict(generation=sample["Generation"], parent=key, patches=len(ranges[key]),
                   eligiblePatches=len({s["Patch"] for s in slots[key]}), slots=len(slots[key]),
                   openings=len(systems), attempts=len(offers), shortlisted=sum(t["Shortlisted"] for t in offers),
                   replacements=sum(t["Replaced"] and t["alive"] for t in offers),
                   daughters=sum(t["Daughter"] is not None and t["alive"] for t in offers),
                   covered=sum((key, name) in covered for name in systems),
                   losses=len(systems - current), gains=len(current - systems), extinct=int(key not in after),
                   armed=int(INJECTOR in systems), injectorLoss=int(INJECTOR in systems - current))


def extra_rows(sample, arm, before, after, parents, from_start=False):
    g = sample["Generation"]
    data = sample["Accounting"]["ExtraSearch"]
    if arm in ("baseline", "original") or (not from_start and g < START):
        if data is not None:
            raise ValueError("Extra search ran in the control period")
        return
    if arm in ALLOCATION or arm == "injector-first":
        check_allocation(sample, arm, before, allow_unused=from_start)
    elif arm == "budgeted":
        patches = {p["Patch"]: p for p in sample["Accounting"]["MutationProfiles"]}
        if not data or data["Mode"] != "WithinBudget" or data["Budget"] != len(patches):
            raise ValueError(f"Unexpected patch budget at G{g}")
    elif (not data or data["Mode"] != arm.capitalize() or data["Budget"] != BUDGET or
          len(data["Attempts"]) != BUDGET):
        raise ValueError(f"Unequal extra budget at G{g}")
    # The world can grant a discovery after mutation settlement, even to the same ID.
    # Keep it in the census and separate it from the extra proposal being checked.
    grants = defaultdict(set)
    for award in sample["Accounting"]["DiscoveryAwards"]:
        if not award["Offer"]:
            grants[award["ID"]].add(award["System"])
    seen = set()
    for trial in data["Attempts"]:
        parent, system, child = trial["Parent"], trial["Opportunity"], trial["Daughter"]
        if (not trial["Operation"] or parent == sample["Player"] or system not in before.get(parent, ()) or
                (parent, system) in seen):
            raise ValueError(f"Invalid or repeated opportunity at G{g}: {trial}")
        seen.add((parent, system))
        if arm == "budgeted":
            profile = patches.pop(trial["Patch"], None)
            index = trial["Habitat"]
            if (not profile or not trial.get("Displaced") or trial["Displaced"] in PROTECTED or
                    not 0 <= index < len(profile["Habitats"]) or not profile["Habitats"][index]["Attempts"] or
                    (trial["Shortlisted"] and not profile["Habitats"][index]["Shortlisted"])):
                raise ValueError(f"Invalid redirected attempt at G{g}: {trial}")
        won = trial["Replaced"] or child is not None
        if ((child is not None and (trial["Replaced"] or child in before or parents.get(child) != parent)) or
                (won and not trial["Shortlisted"]) or (trial["Shortlisted"] and not trial["Viable"]) or
                (trial["Viable"] and not trial["Generated"]) or (trial["Generated"] and trial["ExcludedInjector"])):
            raise ValueError(f"Impossible proposal outcome at G{g}: {trial}")
        target = parent if trial["Replaced"] else child
        alive = target in after
        awards = grants.get(target, set())
        if arm != "expanded":
            if (not trial["Generated"] or trial["Operation"] != "RemoveSystem" or
                    (alive and after[target] != (before[parent] - {system}) | awards)):
                raise ValueError(f"Expected a pure removal at G{g}: {trial}")
        if alive and INJECTOR in after[target] - before[parent] - awards:
            raise ValueError(f"Extra draw added an injector at G{g}")
        yield dict(generation=g, **trial, alive=alive, discoveries=" ".join(sorted(awards)))


def measure(folder, config, seed, arm, budgeted=False):
    stats = defaultdict(Counter)
    counts = Counter()
    opening, snapshots, acquired, extra = [], {}, [], []
    ranges = []
    roles = {}
    first_draws = None
    player = None

    def observe(sample, previous, cells):
        nonlocal first_draws, player
        g = sample["Generation"]
        player = sample["Player"]
        ledger = sample["Accounting"]
        profiles = ledger["MutationProfiles"]
        if budgeted:
            check_budget(profiles)
        if g < START:
            opening.append((sample["Species"], sample["Patches"]))
        if g >= START - 1:
            snapshots[g] = inventories(sample)
        if g == START:
            # A redirected attempt can succeed where the original plan would fail.
            # Compare the paid draws and protected plans, not the number of valid designs.
            first_draws = [(p["Patch"], p["Attempts"], p["InjectorProposals"], p["CompositeAttempts"],
                            p["CompositeCandidates"], p["RepairAttempts"], p["RepairEvaluations"],
                            tuple((h["Name"], h["Attempts"]) for h in p["Habitats"]),
                            None if budgeted else p["Generated"]) for p in profiles]
            counts["firstOrdinaryAttempts"] = sum(p["Attempts"] for p in profiles)
            counts["firstInjectorProposals"] = sum(p["InjectorProposals"] for p in profiles)
        if g < START:
            if ledger["ExtraSearch"] is not None:
                raise ValueError("Extra search before G7")
            return

        before, after = snapshots[g - 1], snapshots[g]
        parents = {key: c["parent"] for key, c in cells.items()}
        acquired.extend((g, key, name) for key, name in transitions(stats, before, after, parents, player))
        if g == START:
            counts["firstLosses"] = sum(row["losses"] for row in stats.values())
        counts["ordinaryAttempts"] += sum(p["Attempts"] for p in profiles)
        counts["injectorProposals"] += sum(p["InjectorProposals"] for p in profiles)
        counts["patches"] += len(profiles)
        counts["totalGenerated"] += sum(p["Generated"] for p in profiles)
        counts["totalShortlisted"] += sum(p["Shortlisted"] for p in profiles)
        counts["seconds"] += sample["Seconds"]
        counts["searchMs"] += sum(p["SearchMs"] for p in profiles)
        counts["splitTrials"] += sample["AllocationProfile"]["SplitTrials"]
        roles[g] = {(c["ID"], n) for c in ledger["CladeFlux"] if c["ID"] in after and c["ID"] != player
                    and c["Population"] > 0 for n in c["Niches"]}
        covered = set()
        for t in trial_rows(sample, previous, cells, False, False):
            for name in t["lost"].split():
                stats[name]["proposals"] += 1
                stats[name]["niche"] += t["niche"]
                covered.add((t["parent"], name))
        for _, name in covered:
            stats[name]["covered"] += 1
        trials = list(extra_rows(sample, arm, before, after, parents))
        extra.extend(trials)
        if arm in ALLOCATION:
            ranges.extend(range_rows(sample, before, after, covered, trials))
            if g == START:
                first_draws = first_draws, ledger["ExtraSearch"]["Allocation"]["Slots"]
        for t in trials:
            if arm != "expanded":
                system = t["Opportunity"]
                if t["Shortlisted"] and (t["Parent"], system) not in covered:
                    raise ValueError("Missing shortlisted system removal")
                stats[system]["targeted"] += 1
                stats[system]["targetShortlisted"] += t["Shortlisted"]
                stats[system]["targetReplaced"] += t["Replaced"] and t["alive"]
                stats[system]["targetDaughters"] += t["Daughter"] is not None and t["alive"]
        if g == config["generations"]:
            # Count a wild ID once, however many habitats contribute to its map-wide density.
            densities = [c["population"] for key, c in cells.items() if key != player]
            total = sum(densities)
            if total:
                counts["effectiveClades"] = math.exp(-sum(n / total * math.log(n / total) for n in densities))
            counts["roles"] = len({name for _, name in roles[g]})

    identity, _, turns, _ = history(folder, config, seed, arm, observe)
    end = config["generations"]
    first, last = snapshots[START - 1], snapshots[end]
    sustained = set()
    for g in range(START, end - 3):
        sustained.update(set.intersection(*(roles[t] for t in range(g, g + 5))))
        for key in (snapshots[g].keys() & snapshots[g - 1].keys()) - {player}:
            for name in snapshots[g - 1][key] - snapshots[g][key]:
                stats[name]["followedLosses"] += 1
                stats[name]["reacquired"] += any(name in snapshots[t].get(key, ()) for t in range(g + 1, g + 5))
    counts["sustainedRoles"] = len(sustained)
    counts["sustainedPredators"] = sum(name == "predator" for _, name in sustained)
    for field, census in (("initial", first), ("final", last)):
        for key, systems in census.items():
            if key != player:
                for name in systems:
                    stats[name][field] += 1
    for g, key, name in acquired:
        if g + 4 <= end:
            stats[name]["eligible"] += 1
            stats[name]["retained"] += all(name in snapshots[t].get(key, ()) for t in range(g + 1, g + 5))
    for name, row in stats.items():
        if (row["initial"] + row["residentGains"] + row["daughterGains"] + row["inherited"] -
                row["losses"] - row["extinctions"] != row["final"]):
            raise ValueError(f"Unreconciled inventory for {name} in {folder}")
        for field in ("openings", "covered", "losses", "daughterLosses", "inherited", "extinctions",
                      "followedLosses", "reacquired"):
            counts[field] += row[field]
        counts["gains"] += row["residentGains"] + row["daughterGains"]

    final = turns[-1]
    wild = set(last) - {player}
    counts["openingClades"] = len(set(first) - {player})
    counts["survivors"] = len(wild.intersection(first))
    counts["finalClades"] = len(wild)
    counts["inventories"] = len({last[k] for k in wild})
    counts["systemsPerClade"] = sum(len(last[k]) for k in wild) / len(wild) if wild else 0
    counts["armed"] = final["armed"]
    counts["carrierShare"] = final["carrierShare"]
    counts["injectorLosses"] = stats[INJECTOR]["losses"]
    counts["otherLosses"] = counts["losses"] - counts["injectorLosses"]
    counts["injectorGains"] = stats[INJECTOR]["residentGains"] + stats[INJECTOR]["daughterGains"]
    counts["attempts"] = len(extra)
    for metric in ("Generated", "Viable", "Shortlisted"):
        counts[metric.lower()] = sum(t[metric] for t in extra)
    # Substitutions already appear in the profile's generated count.
    if arm in ("expanded", "removal"):
        counts["totalGenerated"] += counts["generated"]
    counts["excludedInjectors"] = sum(t["ExcludedInjector"] for t in extra)
    counts["replacements"] = sum(t["Replaced"] and t["alive"] for t in extra)
    counts["daughters"] = sum(t["Daughter"] is not None and t["alive"] for t in extra)
    opportunities = [(t["Parent"], t["Patch"], t["Habitat"], t["Opportunity"]) for t in extra
                     if t["generation"] == START]
    return (identity, opening, first_draws), opportunities, counts, stats, extra, ranges


def matched_runs(root, configs, index):
    matched, schedule = None, None
    worlds, systems, attempts, ranges = [], [], [], []
    allocation = "species" in configs
    first_targets = {}
    for arm, config in configs.items():
        seed = config["seed"] + index
        folder = root / arm / f"world-{index + 1:04}"
        identity, slots, stats, details, trials, reach = measure(folder, config, seed, arm,
                                                                 allocation or "budgeted" in configs)
        if matched is not None and identity != matched:
            raise ValueError(f"Mismatched opening, run seeds or G7 regular draws in {folder}")
        matched = identity
        if allocation:
            seen = Counter()
            for parent, _, _, target in slots:
                key = parent, seen[parent]
                if first_targets.setdefault(key, target) != target:
                    raise ValueError(f"Different initial deletion order for {parent} in {folder}")
                seen[parent] += 1
            for name in ("openings", "attempts", "covered", "losses", "injectorLosses", "replacements", "daughters"):
                if sum(r["injectorLoss" if name == "injectorLosses" else name] for r in reach) != stats[name]:
                    raise ValueError(f"Unreconciled {name} by opening range in {folder}")
        elif arm != "baseline":
            if schedule is not None and slots != schedule:
                raise ValueError(f"Different initial opportunities in {folder}")
            schedule = slots
        label = dict(scenario=config["scenario"], seed=seed, arm=arm)
        worlds.append(dict(**label, **{k: stats[k] for k in MEASURES}))
        systems.extend(dict(**label, system=k, **{f: row[f] for f in SYSTEM_FIELDS})
                       for k, row in sorted(details.items()))
        attempts.extend(dict(**label, **t) for t in trials)
        ranges.extend(dict(**label, **r) for r in reach)
    pairs = []
    for first, second in combinations(worlds, 2):
        pairs.append(dict(scenario=first["scenario"], seed=first["seed"], baseline=first["arm"],
                          treatment=second["arm"], **{k: second[k] - first[k] for k in MEASURES}))
    return worlds, systems, attempts, pairs, ranges


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("origins", nargs="+", type=Path, help="Folders containing all arms of an experiment")
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--budgeted", action="store_true", help="Compare baseline and budgeted removal (P8)")
    mode.add_argument("--allocation", action="store_true", help="Compare per-patch and per-species allocation (P9)")
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    tables = {key: [] for key in ("worlds", "systems", "attempts", "pairs")}
    if args.allocation:
        tables["ranges"] = []
    seen = set()
    for root in args.origins:
        configs = experiments(root, args.budgeted, args.allocation)
        base = next(iter(configs.values()))
        for i in range(base["worlds"]):
            key = (base["scenario"], base["seed"] + i)
            if key in seen:
                raise ValueError(f"Duplicate origin and seed {key}")
            seen.add(key)
            for table, rows in zip(tables.values(), matched_runs(root, configs, i)):
                table.extend(rows)
            print(f"{key[0]} seed {key[1]} complete", flush=True)

    args.output.mkdir(parents=True, exist_ok=True)
    for name, rows in tables.items():
        with (args.output / f"{name}.csv").open("w", encoding="utf-8", newline="") as stream:
            if not rows:
                continue
            writer = csv.DictWriter(stream, fieldnames=rows[0])
            writer.writeheader()
            writer.writerows(rows)
    label = "redirected" if args.budgeted or args.allocation else "extra"
    for arm in configs:
        group = [w for w in tables["worlds"] if w["arm"] == arm]
        print(f"{arm}   {sum(w['attempts'] for w in group)} {label} attempts   "
              f"{sum(w['losses'] for w in group)} resident losses   "
              f"{median(w['systemsPerClade'] for w in group):.2f} median systems per clade")


if __name__ == "__main__":
    main()
