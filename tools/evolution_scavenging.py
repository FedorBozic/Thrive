"""Check the live injector trials and export per-kill, matched and daughter budgets."""
import argparse
import csv
import json
import math
from pathlib import Path
from statistics import mean


ARMS = ("sealed", "wait", "rival", "large", "engulf", "ai", "stop", "guard")
COMPOUNDS = ("Glucose", "Ammonia", "Phosphates")
PAIRS = (("wait", "sealed"), ("rival", "wait"), ("engulf", "large"), ("stop", "ai"), ("guard", "stop"))


def records(lines):
    """Use one copy of gdUnit's output. A partial rerun must not overwrite an earlier trial."""
    samples, births = {}, {}
    for line in lines:
        _, _, message = line.partition("Godot /out: ")
        kind, _, data = message.partition(" ")
        if kind not in ("Scavenging", "Daughter"):
            continue
        row = json.loads(data)
        key = row["Treatment"], row["Seed"], row["Compound"]
        target = births if kind == "Daughter" else samples
        if target is samples:
            key += ("early" if row["Seconds"] == 15 else "end",)
        if key in target:
            raise ValueError(f"Duplicate {kind} observation {key}")
        target[key] = row
    return samples, births


def check(actual, expected, key, tolerance=0.002):
    if not math.isclose(actual, expected, abs_tol=tolerance):
        raise ValueError(f"Unbalanced {key}: {actual} versus {expected}")


def budget(row, actor, birth=None):
    cell = row[actor]
    key = row["Treatment"], row["Seed"], row["Compound"], actor
    scavenged = cell["Cloud"] + cell["Digestion"]
    recovered = cell["Jet"] + scavenged
    check(recovered, cell["Stored"] + cell["OtherUse"] + cell["Reproduction"], key)
    if birth:
        check(cell["Reproduction"], birth["Prey"], key)
        check(birth["Prior"] + birth["Prey"] + birth["Supplement"], birth["Quota"], key, 0.003)
        check(birth["Quota"], cell["Quota"], key)
    return dict(**cell, Scavenged=scavenged, Recovered=recovered,
                ReleasePercent=100 * recovered / row["Released"],
                QuotaPercent=100 * cell["Reproduction"] / cell["Quota"] if cell["Quota"] else None,
                ConfirmedAtDivision=birth["Prey"] if birth else None)


def tables(lines, seeds=range(101, 107)):
    samples, births = records(lines)
    trials, pairs, divisions = [], [], []
    for seed in seeds:
        for compound in COMPOUNDS:
            for phase in ("early", "end"):
                matched = {}
                for arm in ARMS:
                    key = arm, seed, compound
                    row = samples.pop((*key, phase), None)
                    if not row or (phase == "end" and row["Health"] > 0 and row["Seconds"] != 90):
                        raise ValueError(f"Missing full trial {key} {phase}")
                    if (row["Rival"] is not None) != (arm == "rival"):
                        raise ValueError(f"Unexpected scavenger count {key}")
                    if phase == "end" and row["Health"] > 0 and compound != "Glucose":
                        birth = births.pop(key, None)
                        if not birth:
                            raise ValueError(f"Missing division {key}")
                        divisions.append(birth)
                    else:
                        birth = None
                    check(row["Hunter"]["Jet"] + row["Fragment"] + row["Vented"] + row["Digested"],
                          row["Released"], key)
                    common = dict(Phase=phase, **{k: v for k, v in row.items() if k not in ("Hunter", "Rival")})
                    matched[arm] = dict(**common, **budget(row, "Hunter", birth), Actor="Hunter")
                    trials.append(matched[arm])
                    if row["Rival"]:
                        trials.append(dict(**common, **budget(row, "Rival"), Actor="Rival"))
                for arm, reference in PAIRS:
                    a, b = matched[arm], matched[reference]
                    check(a["Released"], b["Released"], (arm, reference, seed, compound))
                    if arm != "guard":
                        check(a["Jet"], b["Jet"], (arm, reference, seed, compound), 1e-5)
                    differences = {k: a[k] - b[k] for k in
                                   ("Seconds", "Jet", "Cloud", "Digestion", "Scavenged", "Recovered", "Reproduction")}
                    pairs.append(dict(Seed=seed, Phase=phase, Compound=compound, Treatment=arm,
                                      Reference=reference, **differences))
    if samples or births:
        raise ValueError("Unexpected trials or divisions")
    summary = []
    for phase in ("early", "end"):
        for arm in ARMS:
            for compound in COMPOUNDS:
                rows = [r for r in trials if r["Phase"] == phase and r["Actor"] == "Hunter"
                        and r["Treatment"] == arm and r["Compound"] == compound]
                values = {k: mean(r[k] for r in rows) for k in
                          ("Jet", "Cloud", "Digestion", "Scavenged", "Recovered", "ReleasePercent", "Reproduction")}
                summary.append(dict(Phase=phase, Treatment=arm, Compound=compound, Trials=len(rows),
                                    Survived=sum(r["Health"] > 0 for r in rows), **values,
                                    QuotaPercent=mean(r["QuotaPercent"] for r in rows) if rows[0]["Quota"] else None))
    return dict(summary=summary, trials=trials, pairs=pairs, divisions=divisions)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("log", type=Path)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    with args.log.open(encoding="utf-8-sig") as stream:
        results = tables(stream)
    args.output.mkdir(parents=True, exist_ok=True)
    for name, rows in results.items():
        with (args.output / f"{name}.csv").open("w", encoding="utf-8", newline="") as stream:
            if rows:
                writer = csv.DictWriter(stream, fieldnames=rows[0])
                writer.writeheader()
                writer.writerows(rows)
        print(f"{name}.csv  {len(rows)} rows")


if __name__ == "__main__":
    main()
