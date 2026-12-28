"""Replay one frozen census per completed clade checkpoint. The input histories are read-only."""
import argparse
import concurrent.futures
import csv
import gzip
import json
import math
from pathlib import Path
import statistics
import subprocess

from evolution_lab import ROOT, executable, fingerprint, progress, publish, ratio, run_worker


ARMS = ("Active", "Silent", "Removed")
RECOVERY = ("Kills", "Potential", "Accessible", "Processed", "Realised", "Dissolved", "Particulate",
            "SupportFromRecovery", "FullRecoveryGain")


def check_local(site):
    """Reconcile the energy waterfall and three independent prey ledgers before aggregation."""
    recovery = site["Recovery"]
    active = site["Active"]
    if not (0 < site["Area"] <= 1 and site["Opening"] >= 0):
        raise ValueError("Invalid area or opening density")
    if any(not math.isfinite(recovery[k]) or recovery[k] < 0 for k in RECOVERY):
        raise ValueError("Invalid recovery budget")
    for name in ARMS:
        cell = site[name]
        if (any(not math.isfinite(v) or v < 0 for v in cell.values()) or
                not math.isclose(cell["Capacity"], cell["Survivors"] + cell["Killed"], abs_tol=1e-12) or
                cell["InjectorKills"] > cell["Killed"] + 1e-10 or
                cell["PreyEnergy"] > cell["Energy"] * 1.000001 + 1e-12 or
                (name != "Active" and (cell["Shots"] or cell["Reassembly"]))):
            raise ValueError(f"Invalid {name} budget")
    if active["Mass"] != site["Silent"]["Mass"]:
        raise ValueError("Disabling fire changed construction")
    stages = [recovery[k] for k in ("Potential", "Accessible", "Processed", "Realised")]
    for budget, use in zip(stages, stages[1:]):
        if use > budget * 1.000001 + 1e-12:
            raise ValueError("Recovery exceeds available energy")
    if (recovery["Realised"] > active["PreyEnergy"] * 1.000001 + 1e-12 or
            recovery["SupportFromRecovery"] > active["Capacity"] + 1e-10 or
            recovery["Dissolved"] + recovery["Particulate"] + active["PreyEnergy"] >
            active["Energy"] * 1.000001 + 1e-12):
        raise ValueError("Award exceeds the active diet")


def compare(carrier, sites, patches):
    # Habitat densities are local. Apply area once and average over all patches, including empty ones.
    weights = [s["Area"] / patches for s in sites]

    def mean(value):
        return math.fsum(w * value(s) for s, w in zip(sites, weights))

    opening = mean(lambda s: s["Opening"])
    if not sites or not math.isclose(opening, carrier["Population"], rel_tol=1e-6, abs_tol=1e-12):
        raise ValueError(f"Opening mismatch for ID {carrier['ID']}: {opening} vs {carrier['Population']}")
    row = dict(**carrier, Sites=len(sites))
    for name in ARMS:
        for key in ("Capacity", "Killed", "InjectorKills", "Survivors", "Energy", "PreyEnergy"):
            row[name + key] = mean(lambda s: s[name][key])
        # Enzyme cost and rates are per cell. Weight them by the opening population.
        for key in ("Reassembly", "Shots", "Fitness", "SelectionRate", "NutrientLimited"):
            row[name + key] = ratio(mean(lambda s: s["Opening"] * s[name][key]), opening)
        capacity = row[name + "Capacity"]
        row[name + "Survival"] = row[name + "Survivors"] / capacity if capacity else None
    for key in RECOVERY:
        row[key] = mean(lambda s: s["Recovery"][key])

    row["RecoveryFraction"] = ratio(row["Realised"], row["Potential"])
    row["InjectorDiet"] = ratio(row["Realised"], row["ActiveEnergy"])
    row["OrganicDiet"] = ratio(row["Dissolved"] + row["Particulate"], row["ActiveEnergy"])
    row["FiringGain"] = row["ActiveSurvivors"] - row["SilentSurvivors"]
    row["CarryingGain"] = row["ActiveSurvivors"] - row["RemovedSurvivors"]
    row["StructureGain"] = row["SilentSurvivors"] - row["RemovedSurvivors"]
    row["FiringResult"] = direction(row["ActiveSurvivors"], row["SilentSurvivors"])
    row["CarryingResult"] = direction(row["ActiveSurvivors"], row["RemovedSurvivors"])
    row["FullRecoveryResult"] = direction(row["ActiveSurvivors"] + row["FullRecoveryGain"], row["RemovedSurvivors"])
    return row


def direction(density, reference):
    """Exclude differences within the solver resolution or one part per million of the larger value."""
    if math.isclose(density, reference, rel_tol=1e-6, abs_tol=1e-12):
        return "similar"
    return "higher" if density > reference else "lower"


def summarize(replay, sample):
    """Match the checkpoint to its saved clade census, including phenotypes and geographic openings."""
    if sample["Seed"] != replay["Seed"] or sample["Generation"] != replay["Generation"]:
        raise ValueError("Checkpoint identity mismatch")
    if replay["Passes"] <= 0 or replay["Patches"] != len(sample["Patches"]):
        raise ValueError("Missing patches or unconverged water")
    carriers = {c["ID"]: c for c in replay["Carriers"]}
    expected = {c["ID"]: c for c in sample["Species"] if c["ID"] != sample["Player"] and
                any(o["InternalName"] == "contractileInjector" for o in c["Systems"])}
    if carriers.keys() != expected.keys() or len(carriers) != len(replay["Carriers"]):
        raise ValueError("Carrier list differs from checkpoint")
    observations = {key: [] for key in carriers}
    seen = set()
    for site in replay["Observations"]:
        index = site["ID"], site["Patch"], site["Habitat"]
        if index in seen:
            raise ValueError("Duplicate local observation")
        seen.add(index)
        check_local(site)
        observations[site["ID"]].append(site)
    rows = []
    for key, cell in carriers.items():
        if any(cell[k] != expected[key][k] for k in ("Population", "OrganicShare", "HydrolaseShare")):
            raise ValueError(f"Carrier {key} differs from snapshot")
        with_offer = cell.get("RemovalWithOffer", cell["RemovalSelected"])
        if ((cell["RemovalWinsAlone"] == bool(cell["RemovalBarrier"])) or
                (cell["RemovalShortlisted"] and not cell["RemovalProposals"]) or
                (cell["RemovalSelected"] and not (cell["RemovalShortlisted"] and with_offer)) or
                (with_offer and not (cell["RemovalSelected"] or cell["RemovalWinsAlone"]))):
            raise ValueError(f"Inconsistent removal screen for carrier {key}")
        local = observations[key]
        for patch in sample["Patches"]:
            opening = math.fsum(s["Area"] * s["Opening"] for s in local if s["Patch"] == patch["ID"])
            if not math.isclose(opening, patch["Population"].get(str(key), 0), rel_tol=1e-6, abs_tol=1e-12):
                raise ValueError(f"Opening mismatch for carrier {key} in patch {patch['ID']}")
        rows.append(compare(cell, local, replay["Patches"]))
    return rows


def world_row(replay, rows):
    def total(key):
        return math.fsum(r[key] for r in rows)

    row = dict(Clades=len(rows), Sites=len(replay["Observations"]), Passes=replay["Passes"],
               Seconds=replay["Seconds"], PeakBytes=replay["PeakBytes"], Opening=total("Population"),
               FiringHelps=sum(r["FiringResult"] == "higher" for r in rows),
               CarryingHelps=sum(r["CarryingResult"] == "higher" for r in rows),
               RecoveryFraction=ratio(total("Realised"), total("Potential")),
               InjectorDiet=ratio(total("Realised"), total("ActiveEnergy")),
               OrganicDiet=ratio(total("Dissolved") + total("Particulate"), total("ActiveEnergy")))
    for name in ARMS:
        for key in ("Capacity", "Survivors", "Killed", "PreyEnergy", "Energy"):
            row[name + key] = total(name + key)
    for key in RECOVERY:
        row[key] = total(key)
    for key in ("RemovalWinsAlone", "RemovalProposals", "RemovalShortlisted", "RemovalSelected"):
        row[key] = sum(r[key] for r in rows)
    row["RemovalWithOffer"] = sum(r["RemovalWithOffer"] for r in rows) if all(
        "RemovalWithOffer" in r for r in rows) else None
    row["RemovalConsidered"] = sum(r["RemovalProposals"] > 0 for r in rows)
    row["NewNiche"] = sum(r["RemovalBarrier"] == "NewNiche" for r in rows)
    return row


def jobs(sources, output):
    for source in sources:
        config = json.loads((source / "experiment.json").read_text(encoding="utf-8"))
        if (config["schema"] != 1 or config["scenario"] not in ("Default", "PondOrigin", "SunlitOrigin") or
                config.get("dynamics") != "clade" or config.get("treatment") != "combined" or
                config.get("noInjectors") or config.get("guaranteeInjectorRemoval") or config.get("retryFailedSplits") or
                config.get("extraSearch") or config.get("budgetedRemoval") or config.get("removalAllocation") or
                config.get("systemRemoval", "species") != "species"):
            raise ValueError(f"Expected an ordinary injector-enabled clade run in {source}")
        for i in range(config["worlds"]):
            folder = source / f"world-{i+1:04}"
            seed = config["seed"] + i
            target = output / config["scenario"] / str(seed)
            if progress(folder) != config["generations"] or not (folder / "world.bin").is_file():
                raise ValueError(f"Missing complete checkpoint in {folder}")
            yield folder, seed, config, target


def run(job, build, godot):
    folder, seed, config, target = job
    if fingerprint() != build:
        raise RuntimeError("Lab build changed while replaying")
    target.mkdir(parents=True, exist_ok=False)
    result = run_worker(target, seed, config, godot, folder / "world.bin")
    if result.returncode or not (target / "replay.json").is_file():
        raise RuntimeError(f"Replay failed, see {target / 'worker.log'}")
    print(f"{config['scenario']} {seed} complete", flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("sources", type=Path, nargs="+", help="Completed enabled experiment folders")
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--workers", type=int, default=1)
    parser.add_argument("--godot")
    parser.add_argument("--report-only", action="store_true")
    args = parser.parse_args()
    output = args.output.resolve()
    tasks = list(jobs([p.resolve() for p in args.sources], output))
    if len({t[-1] for t in tasks}) != len(tasks) or len({t[2]["build"] for t in tasks}) != 1:
        parser.error("Duplicate world or mixed checkpoint builds")
    if args.workers < 1:
        parser.error("At least one worker is required")

    manifest = output / "experiment.json"
    sources = [dict(path=str(path), seed=seed, config=config) for path, seed, config, _ in tasks]
    if args.report_only:
        settings = json.loads(manifest.read_text(encoding="utf-8"))
        if settings["sources"] != sources:
            parser.error("Report sources differ from the replay manifest")
    else:
        if output.exists() and any(output.iterdir()):
            parser.error("Choose an empty output directory or use --report-only")
        godot = executable(args.godot)
        subprocess.run(["dotnet", "build", "Thrive.csproj", "--no-restore", "-v:q"], cwd=ROOT, check=True)
        build = fingerprint()
        output.mkdir(parents=True, exist_ok=True)
        (output / ".gdignore").touch()
        publish(manifest, json.dumps(dict(build=build, sources=sources), indent=2))
        with concurrent.futures.ThreadPoolExecutor(args.workers) as pool:
            results = [pool.submit(run, task, build, godot) for task in tasks]
            for result in results:
                result.result()

    clades, worlds = [], []
    for folder, seed, config, target in tasks:
        with gzip.open(folder / f"{config['generations']:06}.json.gz") as stream:
            sample = json.load(stream)
        replay = json.loads((target / "replay.json").read_text(encoding="utf-8"))
        if replay["Seed"] != seed or replay["Generation"] != config["generations"]:
            raise ValueError(f"Unexpected replay for {target}")
        rows = summarize(replay, sample)
        labels = dict(Scenario=config["scenario"], Seed=seed, Generation=replay["Generation"])
        clades.extend(dict(**labels, **r) for r in rows)
        worlds.append(dict(**labels, **world_row(replay, rows)))

    for name, table in (("clades", clades), ("worlds", worlds)):
        with (output / f"{name}.csv").open("w", encoding="utf-8", newline="") as stream:
            if table:
                writer = csv.DictWriter(stream, fieldnames=table[0])
                writer.writeheader()
                writer.writerows(table)
    print(f"{len(worlds)} worlds, {len(clades)} carriers, {sum(w['Sites'] for w in worlds)} matched local trials")
    for key in ("CarryingHelps", "FiringHelps", "RemovalWinsAlone", "RemovalProposals", "RemovalConsidered",
                "RemovalShortlisted", "RemovalSelected"):
        print(key, sum(w[key] for w in worlds))
    if clades:
        for key in ("RecoveryFraction", "InjectorDiet", "OrganicDiet"):
            print(key, "median", statistics.median(w[key] for w in worlds if w["Clades"]))


if __name__ == "__main__":
    main()
