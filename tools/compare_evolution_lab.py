"""Compare two completed Thrive lab experiments. Run python tools/compare_evolution_lab.py --help."""
import argparse
import csv
import gzip
import json
from pathlib import Path
import statistics
import sys

from evolution_lab import progress


def observation(path, seed, generation):
    with gzip.open(path) as stream:
        sample = json.load(stream)
    if sample["Seed"] != seed or sample["Generation"] != generation:
        raise ValueError(f"Unexpected seed or generation in {path}")

    # Migration records are independent. Their enumeration order can differ on an otherwise
    # identical replay. Preserve order everywhere else, including IDs, events and niche lists.
    ledger = sample["Accounting"]
    if ledger:
        ledger["Transfers"].sort(key=lambda t: (t["ID"], t["From"], t["To"]))
        for profile in ledger.get("MutationProfiles", []):
            # Implementation costs vary with caching. Keep all candidate, ranking and trial counts.
            for key in ("SearchMs", "PruningMs", "SortingMs", "ReusedDecisions", "StrengthEvaluations"):
                profile.pop(key, None)
    sample.pop("ReservoirMs", None)
    sample.pop("HabitatMs", None)
    sample.pop("MigrationMs", None)
    sample.pop("DiscoveryMs", None)
    sample.pop("AllocationProfile", None)
    seconds = sample.pop("Seconds")
    heap = sample.pop("HeapBytes")
    return sample, seconds, heap


def compare(reference, candidate, first=0):
    """Yield paired observations, rejecting mismatched experiments and unfinished checkpoints."""
    left, right = [json.loads((root / "experiment.json").read_text(encoding="utf-8"))
                   for root in (reference, candidate)]
    for key in ("schema", "scenario", "seed", "worlds", "generations", "checkpoint"):
        if left[key] != right[key]:
            raise ValueError(f"Different {key} settings ({left[key]} vs {right[key]})")

    target = left["generations"]
    if not 0 <= first <= target or left["worlds"] < 1:
        raise ValueError("No observations in the selected range")

    for index in range(left["worlds"]):
        seed = left["seed"] + index
        folders = [root / f"world-{index+1:04}" for root in (reference, candidate)]
        for folder in folders:
            if progress(folder) != target:
                raise ValueError(f"Incomplete experiment in {folder}")

        for generation in range(first, target + 1):
            filename = f"{generation:06}.json.gz"
            before, old_time, old_heap = observation(folders[0] / filename, seed, generation)
            after, new_time, new_heap = observation(folders[1] / filename, seed, generation)
            changed = sorted(key for key in before.keys() | after.keys()
                             if key not in before or key not in after or before[key] != after[key])
            yield dict(scenario=left["scenario"], seed=seed, generation=generation, changed=" ".join(changed),
                       referenceSeconds=old_time, candidateSeconds=new_time,
                       referenceHeapBytes=old_heap, candidateHeapBytes=new_heap)


def main():
    parser = argparse.ArgumentParser(
        description="Compare all recorded evolutionary fields and report Auto-Evo costs. "
                    "Exit 0 on agreement, 1 on divergence, 2 for incompatible or incomplete input.")
    parser.add_argument("reference", type=Path)
    parser.add_argument("candidate", type=Path)
    parser.add_argument("--first", type=int, default=0, help="First generation to include, e.g. 13 after resuming 12")
    parser.add_argument("--csv", type=Path, help="Write timings and changed sections for every paired observation")
    args = parser.parse_args()
    try:
        rows = list(compare(args.reference, args.candidate, args.first))
        if args.csv:
            with args.csv.open("w", encoding="utf-8", newline="") as stream:
                writer = csv.DictWriter(stream, fieldnames=rows[0].keys())
                writer.writeheader()
                writer.writerows(rows)
    except (OSError, EOFError, KeyError, ValueError) as error:
        parser.error(str(error))

    differences = [r for r in rows if r["changed"]]
    print(f"{len(rows) - len(differences)}/{len(rows)} observations match")
    if differences:
        first = min(differences, key=lambda r: (r["generation"], r["seed"]))
        print(f"First difference at generation {first['generation']}, seed {first['seed']} in {first['changed']}")

    steps = [r for r in rows if r["generation"]]
    if steps:
        for label in ("reference", "candidate"):
            times = [r[label + "Seconds"] for r in steps]
            heap = max(r[label + "HeapBytes"] for r in steps) / 2**20
            print(f"{label:10} {statistics.mean(times):.3f} s/step   worst {max(times):.3f} s   "
                  f"peak managed heap {heap:.1f} MiB")
    return int(bool(differences))


if __name__ == "__main__":
    sys.exit(main())
