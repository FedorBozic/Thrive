"""Follow injector inheritance, loss proposals and replacement in matched clade experiments."""
import argparse
from collections import Counter, defaultdict
import csv
import gzip
from itertools import combinations
import json
from pathlib import Path

from evolution_injectors import history
from evolution_removal import INJECTOR, trial_rows
from evolution_system_removal import check_budget, extra_rows, inventories


ARMS = ("original", "species", "injector-first")


def experiments(root):
    configs = {}
    reference = None
    for arm in ARMS:
        config = json.loads((root / arm / "experiment.json").read_text(encoding="utf-8"))
        fixed = config.copy()
        if (fixed.pop("systemRemoval", None) != arm or config["schema"] != 1 or not config.get("build") or
                config["generations"] < 1 or config["dynamics"] != "clade" or config["treatment"] != "combined" or
                any(config.get(k) for k in ("noInjectors", "extraSearch", "budgetedRemoval", "removalAllocation",
                                            "guaranteeInjectorRemoval", "retryFailedSplits"))):
            raise ValueError(f"Unexpected search policy in {root / arm}")
        if reference is not None and fixed != reference:
            raise ValueError(f"Unmatched experiment settings in {root}")
        reference = fixed
        configs[arm] = config
    return configs


def lineages(generation, cells, roots):
    """Keep the original acquisition through splits. The parent may itself lose the system this turn."""
    following = {}
    for key, cell in cells.items():
        if cell["armed"]:
            parent = cell["parent"] if cell["parent"] is not None else key
            following[key] = (generation, key) if cell["gain"] else roots[parent]
    return following


def outcome(attempts, trials):
    """Furthest stage reached by any deletion of this carrier's injector in one turn."""
    viable = sum(a["Viable"] for a in attempts)
    if len(trials) > viable:
        raise ValueError("More shortlisted removals than locally viable attempts")
    if not attempts:
        return "noProposal"
    if not viable:
        return "localFailure"
    if not trials:
        return "offShortlist"
    if any(t["Replaced"] for t in trials):
        return "replaced"
    if any(t["PositiveGain"] for t in trials):
        return "outcompeted"
    barriers = {t["Barrier"] for t in trials}
    if len(barriers) > 1:
        return "mixed"
    return barriers.pop() or "noGain"


def trace(sample, previous, cells, targets):
    """One row for each opening carrier, including deaths and carriers with no eligible draws."""
    ledger = sample["Accounting"]
    slots = Counter(s["Parent"] for s in (ledger["ExtraSearch"] or {}).get("Allocation", {}).get("Slots", []))
    turns = Counter(t["Parent"] for t in targets)
    targeted = Counter((t["Parent"], t["Viable"]) for t in targets if t["Opportunity"] == INJECTOR)
    attempts, trials = defaultdict(list), defaultdict(list)
    for profile in ledger["MutationProfiles"]:
        for a in profile["InjectorRemovals"]:
            attempts[a["Parent"]].append(a)
    if targeted != Counter((p, a["Viable"]) for p, group in attempts.items() for a in group if a["Targeted"]):
        raise ValueError("Targeted injector losses disagree with the local search")
    for t in ledger["AdaptationTrials"]:
        if INJECTOR in t["Lost"]:
            trials[t["Parent"]].append(t)
    opening = {k for k, c in previous.items() if c["armed"]}
    if (attempts.keys() | trials.keys()) - opening:
        raise ValueError("Removal for a non-carrier")
    for key in sorted(opening):
        offers, choices = attempts[key], trials[key]
        stage = outcome(offers, choices)
        extinct = key not in cells
        lost = not extinct and not cells[key]["armed"]
        if not extinct and lost != (stage == "replaced"):
            raise ValueError("Selection and observed injector loss disagree")
        yield dict(generation=sample["Generation"], parent=key, population=previous[key]["population"],
                   slots=slots[key], turns=turns[key], targeted=sum(a["Targeted"] for a in offers),
                   proposed=len(offers), viable=sum(a["Viable"] for a in offers), shortlisted=len(choices),
                   positive=sum(bool(t["PositiveGain"]) for t in choices), split=sum(t["NewNiche"] for t in choices),
                   daughter=sum(t["Daughter"] is not None for t in choices), stage=stage,
                   lost=int(lost), extinct=int(extinct))


def measure(folder, config, seed, arm):
    with gzip.open(folder / "000000.json.gz") as stream:
        before = inventories(json.load(stream))
    roots, schedules, rows = {}, [], []
    totals = Counter()

    def observe(sample, previous, cells):
        nonlocal before, roots
        ledger = sample["Accounting"]
        profiles = ledger["MutationProfiles"]
        check_budget(profiles)
        after = inventories(sample)
        parents = {key: c["parent"] for key, c in cells.items()}
        targets = list(extra_rows(sample, arm, before, after, parents, from_start=True))
        # Also verify founder identities and the ban on fallbacks for failed splits.
        list(trial_rows(sample, previous, cells, False, False))
        rows.extend(trace(sample, previous, cells, targets))
        roots = lineages(sample["Generation"], cells, roots)
        before = after
        totals["attempts"] += sum(p["Attempts"] for p in profiles)
        totals["redirected"] += len(targets)
        paid = [(p["Patch"], p["Attempts"], p["InjectorProposals"], p["CompositeAttempts"], p["CompositeCandidates"],
                 p["RepairAttempts"], p["RepairEvaluations"], [(h["Name"], h["Attempts"]) for h in p["Habitats"]])
                for p in profiles]
        slots = (ledger["ExtraSearch"] or {}).get("Allocation", {}).get("Slots", [])
        draws = [(t["Parent"], t["Patch"], t["Habitat"], t["Draw"], t["Displaced"]) for t in targets]
        schedules.append((paid, slots, draws, [t["Opportunity"] for t in targets], sample["Species"], sample["Patches"]))

    match, world, _, observations = history(folder, config, seed, arm, observe)
    end = config["generations"]
    final = [c for c in observations if c["generation"] == end and c["armed"]]
    carriers = []
    for c in final:
        # Count opportunities only after this ID acquired or inherited its current injector.
        # The acquisition census itself has no opening carrier of that spell.
        first = end - c["carrying"] + 1
        spell = [r for r in rows if r["parent"] == c["id"] and r["generation"] > first]
        if len(spell) != c["carrying"] - 1:
            raise ValueError("Missing opening during continuous carriage")
        acquired, ancestor = roots[c["id"]]
        carriers.append(dict(id=c["id"], population=c["population"], carrying=c["carrying"],
                             acquired=acquired, ancestor=ancestor, diet=c["diet"],
                             turns=sum(r["turns"] for r in spell), targeted=sum(r["targeted"] for r in spell),
                             proposed=sum(r["proposed"] for r in spell),
                             shortlisted=sum(r["shortlisted"] for r in spell)))
    world.update(attempts=totals["attempts"], redirected=totals["redirected"], openings=len(rows),
                 eligibleSlots=sum(r["slots"] > 0 for r in rows), allocated=sum(r["turns"] > 0 for r in rows),
                 targeted=sum(r["targeted"] for r in rows), proposed=sum(r["proposed"] > 0 for r in rows),
                 shortlisted=sum(r["shortlisted"] > 0 for r in rows),
                 extinctions=sum(r["extinct"] for r in rows), origins=len(set(roots.values())),
                 inheritedFinal=sum(r["id"] != r["ancestor"] for r in carriers),
                 recent=sum(r["acquired"] > end - 2 for r in carriers),
                 old=sum(r["acquired"] <= end - 4 for r in carriers))
    if (world["gains"] + world["inherited"] - world["losses"] - world["extinctions"] != len(final) or
            sum(r["lost"] for r in rows) != world["losses"]):
        raise ValueError(f"Unbalanced carrier count in {folder}")
    return match, schedules, world, rows, carriers


def first_difference(left, right, priority):
    """Compare the common history up to and including the first changed draw."""
    for g, (a, b) in enumerate(zip(left, right, strict=True), 1):
        if a[0] != b[0] or (priority and a[1:3] != b[1:3]):
            raise ValueError(f"Different paid draws before treatment at G{g}")
        if a[3] != b[3]:
            if priority and next(y for x, y in zip(a[3], b[3], strict=True) if x != y) != INJECTOR:
                raise ValueError("First changed target was not an injector")
            return g
        if a[4:] != b[4:]:
            raise ValueError(f"Censuses differ before treatment at G{g}")
    return None


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("origins", nargs="+", type=Path, help="Folders containing the three matched search policies")
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    tables = dict(worlds=[], openings=[], carriers=[], pairs=[])
    seen = set()
    for root in args.origins:
        configs = experiments(root)
        base = configs["species"]
        for i in range(base["worlds"]):
            key = base["scenario"], base["seed"] + i
            if key in seen:
                raise ValueError(f"Duplicate world {key}")
            seen.add(key)
            label = dict(scenario=key[0], seed=key[1])
            reference, schedules, worlds = None, {}, {}
            for arm, config in configs.items():
                folder = root / arm / f"world-{i+1:04}"
                match, schedules[arm], world, rows, carriers = measure(folder, config, key[1], arm)
                if reference is not None and match != reference:
                    raise ValueError(f"Different opening census or seed stream in {folder}")
                reference = match
                worlds[arm] = world
                tables["worlds"].append(dict(**label, arm=arm, **world))
                tables["openings"].extend(dict(**label, arm=arm, **row) for row in rows)
                tables["carriers"].extend(dict(**label, arm=arm, **row) for row in carriers)
            for a, b in combinations(ARMS, 2):
                first = first_difference(schedules[a], schedules[b], a == "species")
                deltas = {k: worlds[b][k] - worlds[a][k] for k in worlds[a] if k != "first"}
                tables["pairs"].append(dict(**label, baseline=a, treatment=b, firstDifference=first, **deltas))
            print(f"{key[0]} seed {key[1]} complete", flush=True)

    args.output.mkdir(parents=True, exist_ok=True)
    for name, rows in tables.items():
        with (args.output / f"{name}.csv").open("w", encoding="utf-8", newline="") as stream:
            if rows:
                writer = csv.DictWriter(stream, fieldnames=rows[0])
                writer.writeheader()
                writer.writerows(rows)
    for arm in ARMS:
        group = [w for w in tables["worlds"] if w["arm"] == arm]
        print(arm, "  ".join(f"{k} {sum(w[k] for w in group)}" for k in
                            ("gains", "inherited", "losses", "extinctions", "final_armed", "origins")))


if __name__ == "__main__":
    main()
