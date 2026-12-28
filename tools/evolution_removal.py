"""Compare matched ordinary, guaranteed removal, failed split retry and combined clade histories."""
import argparse
from collections import Counter
import csv
import json
from pathlib import Path
from statistics import median

from evolution_injectors import history


ARMS = {"ordinary": (False, False), "guaranteed": (True, False), "retry": (False, True), "combined": (True, True)}
INJECTOR = "contractileInjector"


def experiments(root):
    """Allow only the two experimental switches to vary within each quartet."""
    configs = {}
    reference = None
    for arm, flags in ARMS.items():
        config = json.loads((root / arm / "experiment.json").read_text(encoding="utf-8"))
        settings = config.copy()
        actual = settings.pop("guaranteeInjectorRemoval", False), settings.pop("retryFailedSplits", False)
        if (actual != flags or settings.pop("systemRemoval", "original") != "original" or
                settings.get("noInjectors") or settings.get("extraSearch") or
                settings.get("budgetedRemoval") or settings.get("removalAllocation") or
                settings.get("dynamics") != "clade" or
                settings.get("schema") != 1 or not settings.get("build")):
            raise ValueError(f"Unexpected removal settings in {root / arm}")
        if reference is not None and settings != reference:
            raise ValueError(f"Different world, build or search settings in {root / arm}")
        configs[arm] = config
        reference = settings
    return configs


def trial_rows(sample, previous, cells, guarantee, retry):
    """Match shortlisted proposals to living IDs, independently of the decision to admit a founder."""
    trials = sample["Accounting"]["AdaptationTrials"]
    opening = {key for key, cell in previous.items() if cell["armed"] and key != sample["Player"]}
    offered = [t["Parent"] for t in trials if t["GuaranteedRemoval"]]
    if Counter(offered) != Counter(opening if guarantee else ()):
        raise ValueError(f"Expected one removal per opening carrier at G{sample['Generation']}")

    systems = {s["ID"]: {o["InternalName"] for o in s["Systems"]} for s in sample["Species"]}
    replacements, daughters = set(), set()
    for trial in trials:
        parent, child = trial["Parent"], trial["Daughter"]
        loss = INJECTOR in trial["Lost"]
        replaced, niche = trial["Replaced"], trial["NewNiche"]
        if (parent == sample["Player"] or parent not in previous or
                (trial["GuaranteedRemoval"] and trial["Lost"] != [INJECTOR]) or
                (loss and parent not in opening) or (trial["Acquired"] and parent in opening)):
            raise ValueError(f"Inconsistent parent or system in {trial}")
        if replaced:
            if (child is not None or parent in replacements or not trial["PositiveGain"] or (niche and not retry)):
                raise ValueError(f"Invalid replacement in {trial}")
            replacements.add(parent)
        if child is not None:
            if not trial["Attempted"] or child in previous or child in daughters:
                raise ValueError(f"Invalid daughter in {trial}")
            daughters.add(child)
        target = parent if replaced else child
        alive = target in cells
        if alive and (systems[target].intersection(trial["Lost"]) or
                      (trial["Acquired"] and INJECTOR not in systems[target]) or
                      (child is not None and cells[child]["parent"] != parent)):
            raise ValueError(f"Inconsistent census for {trial}")
        kind = ("injector" if loss else "other" if trial["Lost"] else
                "acquisition" if trial["Acquired"] else "otherChange")
        yield dict(generation=sample["Generation"], parent=parent, patch=trial["Patch"], kind=kind,
                   lost=" ".join(trial["Lost"]), acquired=trial["Acquired"], guaranteed=trial["GuaranteedRemoval"],
                   niche=niche, positive=trial["PositiveGain"], attempted=trial["Attempted"], daughter=child,
                   established=child is not None and alive, replaced=replaced, retainedID=replaced and alive,
                   fallback=niche and replaced, parentAlive=parent in cells)


def quartet(root, configs, index):
    reference = None
    for arm, config in configs.items():
        folder = root / arm / f"world-{index + 1:04}"
        seed = config["seed"] + index
        labels = dict(scenario=config["scenario"], seed=seed, arm=arm)
        rows = []
        counts = Counter()

        def observe(sample, previous, cells):
            rows.extend(trial_rows(sample, previous, cells, *ARMS[arm]))
            counts["attempts"] += sum(p["Attempts"] for p in sample["Accounting"]["MutationProfiles"])
            counts["seconds"] += sample["Seconds"]
            counts["heap"] = max(counts["heap"], sample["HeapBytes"])
            for key, old in previous.items():
                if old["armed"]:
                    counts["openings"] += 1
                    counts["extinctions"] += key not in cells

        identity, world, turns, observations = history(folder, config, seed, arm, observe)
        if reference is not None and identity != reference:
            raise ValueError(f"Different opening census or turn seeds in {folder}")
        reference = identity
        losses = [t for t in rows if t["kind"] == "injector"]
        daughters = sum(c["loss"] and c["parent"] is not None for c in observations)
        if (sum(t["retainedID"] for t in losses) != world["losses"] or
                sum(t["established"] for t in losses) != daughters or
                world["gains"] + world["inherited"] - world["losses"] - counts["extinctions"] != world["final_armed"]):
            raise ValueError(f"Unreconciled carrier census in {folder}")
        world.update(openings=counts["openings"], extinctions=counts["extinctions"], daughters=daughters,
                     offers=len(losses), forced=sum(t["guaranteed"] for t in losses),
                     niche=sum(t["niche"] for t in losses), retriedWins=sum(t["fallback"] for t in losses),
                     otherWins=sum(t["fallback"] and t["kind"] == "other" for t in rows),
                     allWins=sum(t["fallback"] for t in rows), attempts=counts["attempts"],
                     seconds=counts["seconds"], heap=counts["heap"], final_population=turns[-1]["population"])
        yield dict(**labels, **world), [dict(**labels, **t) for t in rows]


def contrasts(worlds):
    """Use a world as the unit of comparison, including worlds with no remaining carriers."""
    groups = {}
    for w in worlds:
        group = groups.setdefault((w["scenario"], w["seed"]), {})
        if w["arm"] in group:
            raise ValueError("Duplicate world")
        group[w["arm"]] = w
    for (scenario, seed), group in groups.items():
        for baseline, treatment in (("ordinary", "guaranteed"), ("ordinary", "retry"),
                                    ("guaranteed", "combined"), ("retry", "combined"), ("ordinary", "combined")):
            differences = {key: group[treatment][key] - group[baseline][key] for key in
                           ("final_armed", "final_carrierShare", "final_wild", "final_population",
                            "gains", "inherited", "losses", "daughters", "extinctions", "retained", "feeding5")}
            yield dict(scenario=scenario, seed=seed, baseline=baseline, treatment=treatment, **differences)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("origins", nargs="+", type=Path, help="Each contains the four standard lab experiments")
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    worlds, trials = [], []
    for root in args.origins:
        configs = experiments(root)
        for index in range(configs["ordinary"]["worlds"]):
            for world, rows in quartet(root, configs, index):
                worlds.append(world)
                trials.extend(rows)
            print(f"{root.name} seed {world['seed']} complete", flush=True)
    pairs = list(contrasts(worlds))
    args.output.mkdir(parents=True, exist_ok=True)
    for name, rows in (("worlds", worlds), ("trials", trials), ("pairs", pairs)):
        with (args.output / f"{name}.csv").open("w", encoding="utf-8", newline="") as stream:
            if rows:
                writer = csv.DictWriter(stream, fieldnames=rows[0])
                writer.writeheader()
                writer.writerows(rows)
    for arm in ARMS:
        group = [w for w in worlds if w["arm"] == arm]
        print(f"{arm}: {sum(w['final_armed'] for w in group)} carriers, "
              f"{median(w['final_carrierShare'] for w in group):.3%} median wild density share, "
              f"{sum(w['losses'] for w in group)} in-place losses, {sum(w['daughters'] for w in group)} daughters")


if __name__ == "__main__":
    main()
