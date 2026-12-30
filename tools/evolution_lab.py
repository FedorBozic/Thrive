"""Headless Thrive experiment runner and offline analysis. Python 3.10+, standard library only."""
import argparse
from collections import Counter
import concurrent.futures
import csv
import gzip
import hashlib
import io
import json
import math
import os
from pathlib import Path
import shutil
import statistics
import struct
import subprocess
import sys
import time

if __package__:
    from . import evolution_units
    from .evolution_phosphorus import PhosphorusLedger, water_links
    from .evolution_planet import planet_metrics
    from .evolution_turnover import ecological_metrics
else:
    import evolution_units
    from evolution_phosphorus import PhosphorusLedger, water_links
    from evolution_planet import planet_metrics
    from evolution_turnover import ecological_metrics

ROOT = Path(__file__).resolve().parents[1]
SCENARIOS = ("Default", "IronRich", "SulfurRich", "SulfurAdapted", "SulfurLate", "IronAdapted", "FullSearch",
             "NoUptake", "GlucoseFade", "FadeNoUptake", "NoHydrolysis", "FadeNoHydrolysis",
             "NoPlume", "NoThermosynthesis", "PondOrigin", "SunlitOrigin", "SunlitNoIron", "SunlitForager",
             "SunlitPump", "SunlitRedox", "Calibration")


def publish(path, content):
    temp = path.with_suffix(path.suffix + f".{os.getpid()}.tmp")
    temp.write_text(content, encoding="utf-8")
    temp.replace(path)


def executable(explicit):
    local = Path.home() / "AppData/Local/Programs/ThriveGodot/Godot_v4.8-stable_mono_win64"
    for name in ([explicit] if explicit else ["godot-mono", local / (local.name + ".exe"), "godot"]):
        found = shutil.which(str(name))
        if found:
            return str(Path(found).resolve())
    raise SystemExit("Supply -Godot with the path to the Godot .NET executable.")


def fingerprint():
    digest = hashlib.sha256()
    for path in [ROOT / ".godot/mono/temp/bin/Debug/Thrive.dll", ROOT / "project.godot",
                 *sorted((ROOT / "simulation_parameters").rglob("*.json"))]:
        digest.update(path.relative_to(ROOT).as_posix().encode())
        digest.update(path.read_bytes())
    return digest.hexdigest()


def progress(folder):
    path = folder / "progress"
    return int(path.read_text()) if path.exists() else -1


def simulate(folder, seed, config, godot):
    folder.mkdir(exist_ok=True)
    target = config["generations"]
    if (folder.parent / "PAUSE").exists():
        return
    if progress(folder) >= target:
        return
    if config["scenario"] != "Calibration" and progress(folder) >= 0 and not (folder / "world.bin").exists():
        raise RuntimeError(f"Missing checkpoint in {folder}")
    if fingerprint() != config["build"]:
        raise RuntimeError("Build changed during experiment. Pausing new workers.")
    print(f"{folder.name}   seed {seed}   starting at {max(progress(folder), 0)}", flush=True)
    boundary = progress(folder)
    if boundary >= 0:
        with (folder / "resumes.txt").open("a", encoding="utf-8") as history:
            history.write(f"{boundary}\n")
    result = run_worker(folder, seed, config, godot)
    if not result.returncode and (folder.parent / "PAUSE").exists():
        print(f"{folder.name}   paused at {progress(folder)}", flush=True)
        return
    if result.returncode or progress(folder) != target:
        raise RuntimeError(f"Worker failed at {progress(folder)}. See {folder / 'worker.log'}")
    print(f"{folder.name}   finished generation {target}", flush=True)


def run_worker(folder, seed, config, godot, replay=None):
    # Godot user data (including achievements and disk cache) must be private to each worker.
    user = str(folder / "profile")
    env = dict(os.environ, APPDATA=user, XDG_DATA_HOME=user, XDG_CONFIG_HOME=user, XDG_CACHE_HOME=user)
    command = [godot, "--headless", "--language", "en", "--log-file", str(folder / "engine.log"),
               "res://src/tools/EvolutionLab.tscn", "--", str(folder), str(seed), str(config["generations"]),
               str(config["checkpoint"]), config["scenario"], config.get("treatment", "combined")]
    if "hydrogen" in config:
        command.append("--hydrogen=" + str(config["hydrogen"]))
    if config.get("noHeat"):
        command.append("--no-heat")
    if config.get("noPhototrophy"):
        command.append("--no-phototrophy")
    if config.get("noInjectors"):
        command.append("--no-injectors")
    if config.get("guaranteeInjectorRemoval"):
        command.append("--guarantee-injector-removal")
    if config.get("retryFailedSplits"):
        command.append("--retry-failed-splits")
    if config.get("extraSearch"):
        command.append("--extra-search=" + config["extraSearch"])
    if config.get("budgetedRemoval"):
        command.append("--budgeted-removal")
    if config.get("removalAllocation"):
        command.append("--removal-allocation=" + config["removalAllocation"])
    if config.get("systemRemoval") == "original":
        command.append("--original-search")
    if config.get("systemRemoval") == "injector-first":
        command.append("--injector-first")
    if "preyRecovery" in config:
        command.append("--prey-recovery=" + config["preyRecovery"])
    if config.get("corpseClouds") is False:
        command.append("--legacy-injector-recovery")
    elif config.get("corpseClouds") and not config.get("metabolicInjector"):
        command.append("--fixed-injector-energy")
    if config.get("carbohydrateReserves") is False:
        command.append("--no-carbohydrate-reserves")
    if config.get("modifiers"):
        command.append("--modifiers")
    if config["scenario"] != "Calibration":
        command.append("--dynamics=" + config.get("dynamics", "p2a"))
    if replay is not None:
        command.append("--replay-injectors=" + str(replay))
    with (folder / "worker.log").open("ab") as log:
        return subprocess.run(command, cwd=ROOT, env=env, stdout=log, stderr=subprocess.STDOUT)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--godot")
    parser.add_argument("--worlds", type=int, default=1)
    parser.add_argument("--generations", type=int)
    parser.add_argument("--seed", type=int, default=1)
    parser.add_argument("--scenario", choices=SCENARIOS, default="Default")
    parser.add_argument("--treatment", choices=("reference", "ammonia", "founders", "combined"))
    parser.add_argument("--dynamics", choices=("p2a", "migration", "settling", "both", "clade"))
    parser.add_argument("--hydrogen", type=float, help="Dissolved H2 stock and renewal multiplier (0 to 10)")
    parser.add_argument("--no-heat", action="store_true", help="Exclude thermal metabolism at every origin")
    parser.add_argument("--no-phototrophy", action="store_true", help="Exclude light metabolism including pumps")
    parser.add_argument("--no-injectors", action="store_true", help="Disable wild contractile injector acquisition")
    parser.add_argument("--guarantee-injector-removal", action="store_true",
                        help="Offer one additional pure removal per eligible wild injector carrier")
    parser.add_argument("--retry-failed-splits", action="store_true",
                        help="Let unsuccessful one-step niche splits compete for in-place replacement")
    search = parser.add_mutually_exclusive_group()
    search.add_argument("--extra-search", choices=("expanded", "removal"),
                        help="Spend one extra clade budget per world from G7 on ordinary plans or pure losses")
    search.add_argument("--budgeted-removal", action="store_true",
                        help="From G7 redirect each patch's last paid draw to pure removal if eligible")
    search.add_argument("--removal-allocation", choices=("patch", "species"),
                        help="From G7 divide eight paid deletions per world among patches or species")
    search.add_argument("--original-search", action="store_true",
                        help="Use the former mutation menu without targeted removal")
    search.add_argument("--injector-first", action="store_true",
                        help="Try the injector first when a carrier receives a normal paid removal turn")
    parser.add_argument("--prey-recovery", choices=("energy", "nitrogen", "phosphorus", "combined"),
                        help="Recover energy alone or also the chosen elements from prey (default both)")
    pricing = parser.add_mutually_exclusive_group()
    pricing.add_argument("--legacy-injector-recovery", action="store_true",
                        help="Control using the former interception and catabolism limits for all elements")
    pricing.add_argument("--fixed-injector-energy", action="store_true",
                         help="Control using the previous corpse inventory and fixed energy per catch")
    parser.add_argument("--no-carbohydrate-reserves", action="store_true",
                        help="Disable wild acquisition of glycogen granules")
    parser.add_argument("--checkpoint", type=int, default=10)
    parser.add_argument("--workers", type=int, default=1)
    parser.add_argument("--background", action="store_true")
    parser.add_argument("--modifiers", action="store_true",
                        help="Record per-resident process factors at each generation (larger reports)")
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--resume", action="store_true")
    mode.add_argument("--report-only", action="store_true")
    args = parser.parse_args()
    output = args.output.resolve()
    manifest = output / "experiment.json"
    if args.report_only or args.resume:
        config = json.loads(manifest.read_text(encoding="utf-8"))
        if args.no_carbohydrate_reserves and config.get("carbohydrateReserves") is not False:
            parser.error("Carbohydrate reserves are fixed by the original experiment")
        if args.legacy_injector_recovery and config.get("corpseClouds", True):
            parser.error("Injector recovery is fixed by the original experiment")
        if args.fixed_injector_energy and (not config.get("corpseClouds") or config.get("metabolicInjector")):
            parser.error("Injector pricing is fixed by the original experiment")
        if args.prey_recovery and args.prey_recovery != config.get("preyRecovery", "energy"):
            parser.error("Prey recovery is fixed by the original experiment")
        if args.extra_search and args.extra_search != config.get("extraSearch"):
            parser.error("Extra search is fixed by the original experiment")
        if args.budgeted_removal and not config.get("budgetedRemoval"):
            parser.error("Budgeted removal is fixed by the original experiment")
        if args.removal_allocation and args.removal_allocation != config.get("removalAllocation"):
            parser.error("Removal allocation is fixed by the original experiment")
        if ((args.original_search and config.get("systemRemoval") != "original") or
                (args.injector_first and config.get("systemRemoval") != "injector-first")):
            parser.error("System removal is fixed by the original experiment")
        if ((args.guarantee_injector_removal and not config.get("guaranteeInjectorRemoval")) or
                (args.retry_failed_splits and not config.get("retryFailedSplits"))):
            parser.error("Removal and split settings are fixed by the original experiment")
        if ((args.hydrogen is not None and args.hydrogen != config.get("hydrogen", 1)) or
                (args.no_heat and not config.get("noHeat")) or
                (args.no_phototrophy and not config.get("noPhototrophy")) or
                (args.no_injectors and not config.get("noInjectors"))):
            parser.error("Supply and system exclusions are fixed by the original experiment")
        if args.modifiers and not config.get("modifiers"):
            parser.error("Modifier recording must be enabled when starting the experiment")
        if args.treatment is not None and args.treatment != config.get("treatment", "combined"):
            parser.error("Treatment is fixed by the original experiment")
        if args.dynamics is not None and args.dynamics != config.get("dynamics", "p2a"):
            parser.error("Population dynamics are fixed by the original experiment")
        if config["schema"] != 1:
            parser.error("Unsupported experiment format")
        if args.report_only:
            report(output, config)
            return
        if config["scenario"] == "Calibration" and args.generations not in (None, config["generations"]):
            parser.error("Calibration trials have a fixed round count. Start a separate matrix to change it.")
        if args.generations is not None:
            if args.generations < config["generations"]:
                parser.error("Resume can only extend the original target")
            config["generations"] = args.generations
    else:
        if output.exists() and any(p.name not in ("batch.log", "batch.lock", ".gdignore")
                                   for p in output.iterdir()):
            parser.error("Choose an empty directory or use -Resume")
        if not -2**63 <= args.seed <= 2**63 - args.worlds:
            parser.error("Seed range exceeds signed 64 bits")
        if args.scenario == "Calibration" and (args.no_heat or args.no_phototrophy or args.no_injectors or
                                               args.hydrogen is not None):
            parser.error("Calibration uses its own fixed energy conditions")
        if args.no_phototrophy and args.scenario.startswith(("SunlitPump", "SunlitRedox")):
            parser.error("This scenario requires an initial light pump")
        if args.scenario == "Calibration" and args.treatment is not None:
            parser.error("Calibration runs a fixed matrix without mutation search")
        if args.scenario == "Calibration" and args.dynamics is not None:
            parser.error("Calibration does not run population dynamics")
        if args.modifiers and args.scenario == "Calibration":
            parser.error("Calibration has no evolving patch residents to inspect")
        config = dict(schema=1, scenario=args.scenario, treatment=args.treatment or "combined",
                      worlds=args.worlds, seed=args.seed,
                      generations=args.generations if args.generations is not None else
                      (6 if args.scenario == "Calibration" else 50), checkpoint=args.checkpoint)
        if args.hydrogen is not None:
            if not 0 <= args.hydrogen <= 10:
                parser.error("Hydrogen multiplier must be between 0 and 10")
            config["hydrogen"] = args.hydrogen
        if args.no_heat:
            config["noHeat"] = True
        if args.no_phototrophy:
            config["noPhototrophy"] = True
        if args.no_injectors:
            config["noInjectors"] = True
        if args.scenario != "Calibration" and args.dynamics in (None, "clade"):
            config["preyRecovery"] = args.prey_recovery or "combined"
            config["corpseClouds"] = not args.legacy_injector_recovery
            config["metabolicInjector"] = config["corpseClouds"] and not args.fixed_injector_energy
            config["carbohydrateReserves"] = not args.no_carbohydrate_reserves
        elif args.no_carbohydrate_reserves:
            parser.error("Carbohydrate reserves require evolving clade worlds")
        elif args.prey_recovery or args.legacy_injector_recovery or args.fixed_injector_energy:
            parser.error("Prey recovery requires evolving clade worlds")
        if (args.extra_search or args.budgeted_removal or args.removal_allocation or args.original_search or
                args.injector_first):
            if (args.no_injectors or args.scenario == "Calibration" or args.dynamics not in (None, "clade") or
                    args.guarantee_injector_removal or args.retry_failed_splits):
                parser.error("Search trials require ordinary clade rules with acquisition enabled and no split retries")
            if args.original_search or args.injector_first:
                config["systemRemoval"] = "original" if args.original_search else "injector-first"
            elif args.removal_allocation:
                config["removalAllocation"] = args.removal_allocation
            elif args.budgeted_removal:
                config["budgetedRemoval"] = True
            else:
                config["extraSearch"] = args.extra_search
        elif (args.scenario != "Calibration" and args.dynamics in (None, "clade") and
              not args.guarantee_injector_removal and not args.retry_failed_splits):
            config["systemRemoval"] = "species"
        if args.guarantee_injector_removal or args.retry_failed_splits:
            if args.no_injectors or args.scenario == "Calibration" or args.dynamics not in (None, "clade"):
                parser.error("Removal trials require evolving clade worlds with acquisition enabled")
            if args.guarantee_injector_removal:
                config["guaranteeInjectorRemoval"] = True
            if args.retry_failed_splits:
                config["retryFailedSplits"] = True
        if args.modifiers:
            config["modifiers"] = True
        if args.scenario != "Calibration":
            config["dynamics"] = args.dynamics or "clade"
    if min(args.workers, config["generations"], config["checkpoint"], config["worlds"]) < 1:
        parser.error("Worlds, generations, checkpoint and workers must be positive")
    if (output / "PAUSE").exists():
        parser.error("Remove the PAUSE marker before resuming")
    godot = executable(args.godot)
    output.mkdir(parents=True, exist_ok=True)
    print(output, flush=True)
    if args.background:
        # Re-enter with the original settings after validation. Never use a shell to launch workers.
        options = (dict(creationflags=subprocess.CREATE_NO_WINDOW | subprocess.CREATE_NEW_PROCESS_GROUP)
                   if os.name == "nt" else dict(start_new_session=True))
        command = [sys.executable, "-u", __file__, *[v for v in sys.argv[1:] if v != "--background"]]
        with (output / "batch.log").open("ab") as log:
            process = subprocess.Popen(command, stdin=subprocess.DEVNULL, stdout=log, stderr=subprocess.STDOUT,
                                       **options)
        print(f"Batch PID {process.pid}   progress in batch.log")
        return

    # Avoid duplicate launches against a live manifest. The OS releases the lock on exit or crash.
    with (output / "batch.lock").open("a+b") as lock:
        try:
            if os.name == "nt":
                import msvcrt
                lock.seek(0)
                msvcrt.locking(lock.fileno(), msvcrt.LK_NBLCK, 1)
            else:
                import fcntl
                fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except OSError:
            parser.error("This experiment already has a running batch")
        if not args.resume and manifest.exists():
            parser.error("Experiment already exists")
        (output / ".gdignore").touch()
        batch(args, output, manifest, config, godot)


def batch(args, output, manifest, config, godot):
    subprocess.run(["dotnet", "build", "Thrive.csproj", "--no-restore", "-v:q"], cwd=ROOT, check=True)
    build = fingerprint()
    if args.resume and config["build"] != build:
        raise SystemExit("Assembly or simulation data changed. Start a new experiment.")
    config["build"] = build
    config["godot"] = godot
    if not args.resume:
        config["revision"] = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
        config["dirty"] = bool(subprocess.check_output(["git", "status", "--porcelain"], cwd=ROOT))
    publish(manifest, json.dumps(config, indent=2))
    errors = []
    start = time.monotonic()
    with concurrent.futures.ThreadPoolExecutor(args.workers) as pool:
        futures = [pool.submit(simulate, output / f"world-{i+1:04}", config["seed"] + i, config, godot)
                   for i in range(config["worlds"])]
        for future in concurrent.futures.as_completed(futures):
            if error := future.exception():
                errors.append(str(error))
                print(error, file=sys.stderr)
    print(f"Simulation wall time {time.monotonic() - start:.1f}s")
    if not errors or config["scenario"] != "Calibration":
        report(output, config)
    if errors:
        raise SystemExit(1)



def ratio(part, total):
    return part / total if total else 0


def density_step(initial, capacity, killed):
    """Reconstruct selection independently, before removing numerical dust."""
    surviving = initial - killed
    if surviving <= 0:
        return 0
    if capacity <= surviving:
        return capacity + 0.25 * (surviving - capacity)
    potential, space = 2.0 * surviving, capacity - surviving
    return surviving + potential * space / (potential + space)


def selected_cells(initial, capacity, killed, continuous=False, flux=False):
    """Version 1 is retained only for replay of archived experiments."""
    if flux:
        return capacity - killed if capacity - killed > 1e-12 else 0
    if continuous:
        density = density_step(initial, capacity, killed)
        return density if density > 1e-12 else 0
    if initial <= 0:
        return 0
    if capacity > initial:
        potential, space = 2.0 * initial, capacity - initial
        expected = initial + min(space, math.ceil(potential * space / (potential + space)))
    else:
        expected = capacity + (initial - capacity) // 2
    expected -= killed
    return expected if expected >= 5 else 0


def demographic_metrics(ledger, previous, previous_density=None):
    """Verify opening cohorts against local donors, before player adjustments and migrations."""
    counts = dict(demographicSteps=0, demographicErrors=0, births=0, deaths=0, founderCells=0,
                  capacity=0, aboveCapacity=0, vacantCapacity=0, ineligibleEnergy=0, limitedFounders=0)
    if not ledger or ledger.get("DemographyVersion") not in (1, 2):
        return counts

    continuous = ledger["DemographyVersion"] == 2
    flux = ledger.get("CladeFluxVersion") == 1
    counts.update(demographicSteps=1, limitedFounders=sum(r["InsufficientFounders"] for r in ledger["Rejections"]))
    donors, openings = {}, {}
    concentrations, discrete = {}, set()
    for outcome in ledger["Outcomes"]:
        patch, parent = outcome["Patch"], outcome["Parent"]
        initial, capacity, amount = outcome["Opening"], outcome["Capacity"], outcome["Population"]
        births, deaths = outcome["Births"], outcome["Deaths"]
        if parent is None:
            key = (patch, outcome["ID"])
            donors[key] = outcome["Previous"]
        else:
            key = (patch, parent)
            counts["founderCells"] += initial
            counts["demographicErrors"] += outcome["Previous"] != 0 or (initial <= 0 if continuous else initial < 5)
        openings[key] = openings.get(key, 0) + initial
        density = outcome.get("FoundingDensity")
        if density is None:
            discrete.add(key)
        else:
            concentrations[key] = concentrations.get(key, 0.0) + density
            counts["demographicErrors"] += (
                not math.isfinite(density) or density < 0 or
                initial != (density if continuous else max(5, math.ceil(density)) if density else 0) or
                (parent is not None and (density <= 0 or amount <= 0 or
                                         (not flux and outcome["Energy"] * 1.00001 < density * outcome["Cost"]))))
        counts["births"] += births
        counts["deaths"] += deaths
        counts["capacity"] += capacity
        counts["aboveCapacity"] += max(0, amount - capacity)
        counts["vacantCapacity"] += max(0, capacity - amount)
        if not outcome["Eligible"]:
            counts["ineligibleEnergy"] += outcome["Energy"]
        killed = outcome.get("Killed", 0)
        expected = selected_cells(initial, capacity, killed, continuous, flux)
        counts["demographicErrors"] += (
            min(initial, capacity, amount, births, deaths) < 0 or not math.isclose(amount, initial + births - deaths, abs_tol=1e-12) or
            not 0 <= killed <= deaths or (births > 1e-12 and deaths > killed + 1e-12) or
            outcome["Founder"] != (parent is not None) or
            (not outcome["Eligible"] and capacity != 0) or not math.isclose(amount, expected, abs_tol=1e-12))
    # Reconcile each donor family against the independent opening, including displaced parents.
    if continuous:
        counts["demographicErrors"] += sum(
            not math.isclose(v, donors.get(k, 0), abs_tol=1e-12) for k, v in concentrations.items())
    counts["demographicErrors"] += len(concentrations.keys() & discrete)
    counts["demographicErrors"] += len(concentrations.keys() - donors.keys())
    counts["demographicErrors"] += sum(openings.get(k, 0) != donors.get(k, 0)
                                       for k in (openings.keys() | donors.keys()) - concentrations.keys())
    if previous_density is not None:
        counts["demographicErrors"] += sum(
            not math.isclose(v, previous_density.get(k, 0), rel_tol=1e-9, abs_tol=1e-12)
            for k, v in concentrations.items())
    if previous is not None:
        counts["demographicErrors"] += sum(previous.get(k, 0) != donors.get(k, 0)
                                           for k in previous.keys() | donors.keys())
    return counts


def capped_shares(available, weights, limits):
    """Independently redistribute above-limit shares until the remaining cohorts can use their awards."""
    result = {}
    pending = set(weights)
    while pending:
        scale = available / math.fsum(weights[k] for k in pending)
        saturated = {k for k in pending if limits[k] < scale * weights[k]}
        if not saturated:
            result.update((k, weights[k] * scale) for k in pending)
            break
        result.update((k, limits[k]) for k in saturated)
        available = max(0, available - math.fsum(limits[k] for k in saturated))
        pending -= saturated
    return result


def habitat_errors(habitats, pools):
    """Reconstruct one patch from local µL samples, separately for census water and allocation."""
    errors = len({h["Name"] for h in habitats}) != len(habitats)
    errors += not math.isclose(math.fsum(h["Area"] for h in habitats), 1, abs_tol=1e-12)
    for h in habitats:
        errors += (not 0 < h["Area"] <= 1 or not math.isfinite(h["Temperature"]) or
                   not 0 <= h["Ph"] <= 14 or h["Water"].keys() != pools.keys())
        for budget in h["Water"].values():
            errors += any(v is not None and (v < 0 or not math.isfinite(v)) for v in budget.values())
            if budget["Available"] is not None:
                errors += budget["Used"] > budget["Available"] * (1 + 1e-9)
    for compound, pool in pools.items():
        for field, expected in pool.items():
            total = math.fsum(h["Area"] * h["Water"][compound][field] for h in habitats)
            errors += not math.isclose(total, expected, abs_tol=1e-12)
    return errors


def resource_metrics(ledger):
    """Check physical stock changes separately from energy, event pulses, diffusion and oxidation."""
    counts = dict(resourceSteps=0, resourceErrors=0, stockChanges=0, uptakeLimited=0,
                  glucoseConsumed=0, sulfideConsumed=0, ironConsumed=0, ironRenewed=0, sulfideRenewed=0,
                  hydrogenConsumed=0, hydrogenRenewed=0, hydrogenLost=0)
    if not ledger or ledger.get("CompetitionVersion") != 2:
        return counts

    counts["resourceSteps"] = 1
    requests = {}
    if "Habitats" in ledger and ledger.get("CladeFluxVersion"):
        pools = {}
        for pool in ledger["Water"]:
            pools.setdefault(str(pool["Patch"]), {})[pool["Compound"]] = {
                k: pool[k] for k in ("Available", "Used")}
        counts["resourceErrors"] += len(pools.keys() ^ ledger["Habitats"].keys())
        for patch in pools.keys() & ledger["Habitats"].keys():
            counts["resourceErrors"] += habitat_errors(ledger["Habitats"][patch], pools[patch])
    for pool in ledger.get("Water", []):
        used, limit = pool["Used"], pool["Available"]
        counts["resourceErrors"] += not 0 <= used <= limit * (1 + 1e-9) or not math.isfinite(limit)
        if pool["Compound"] in ("Iron", "Hydrogensulfide", "Hydrogen") and used:
            requests[pool["Patch"], pool["Compound"], None] = used / pool["MicromolarPerUnit"]
    for source in ledger["Budgets"]:
        energy = math.fsum(a["Energy"] for a in source["Awards"])
        available = source["Available"]
        counts["resourceErrors"] += not 0 <= source["MaxWithdrawal"] <= source["Stock"]
        counts["resourceErrors"] += not math.isclose(energy, source["Allocated"], rel_tol=1e-5, abs_tol=1e-6)
        iron_light = 0
        for award in source["Awards"]:
            photo = award.get("IronEnergy", 0)
            # Energy is written as a single, its pathway contribution as a double.
            counts["resourceErrors"] += (not math.isfinite(photo) or photo < 0 or
                                         photo > award["Energy"] * (1 + 1e-7))
            iron_light += photo
        if iron_light and not ledger.get("CladeFluxVersion"):
            counts["resourceErrors"] += source.get("Compound") != "Sunlight"
            key = (source["Patch"], "Iron", None)
            requests[key] = requests.get(key, 0) + iron_light / 1000
        if not energy or available <= 0:
            continue
        if energy < available * 0.99999:
            counts["uptakeLimited"] += 1
        if source["MaxWithdrawal"] > 0 and source.get("Compound") not in ("DOM", "POM"):
            key = (source["Patch"], source["Compound"], source["Chunk"])
            requests[key] = requests.get(key, 0) + source["MaxWithdrawal"] * min(1, energy / available)

    seen = set()
    for change in ledger.get("ResourceChanges") or []:
        key = (change["Patch"], change["Compound"], change["Chunk"])
        counts["stockChanges"] += 1
        before, consumed, renewed, after = [change[k] for k in ("Before", "Consumed", "Replenished", "After")]
        requested = requests.pop(key, 0)
        counts["resourceErrors"] += (key in seen or not 0 <= consumed <= before or renewed < 0 or after < 0 or
                                     not math.isclose(requested, change["Requested"], rel_tol=1e-5, abs_tol=1e-12) or
                                     not math.isclose(min(before, requested), consumed, rel_tol=1e-5, abs_tol=1e-12) or
                                     not math.isclose(before - consumed + renewed, after, rel_tol=1e-5, abs_tol=1e-12))
        if change["Compound"] == "Iron" and change["Chunk"] is None:
            counts["resourceErrors"] += requested > before * 0.180001
        seen.add(key)
        compound = {"Glucose": "glucose", "Hydrogensulfide": "sulfide", "Iron": "iron"}[change["Compound"]]
        counts[compound + "Consumed"] += consumed
        if compound != "glucose":
            counts[compound + "Renewed"] += renewed
        elif renewed:
            counts["resourceErrors"] += 1
    hydrogen = ledger.get("HydrogenBalances") or []
    for change in hydrogen:
        key = (change["Patch"], "Hydrogen", None)
        opening, supply, exchange, used, lost, closing = [change[k] for k in
                                                          ("Opening", "Input", "Exchange", "Used", "Lost", "Closing")]
        expected = requests.pop(key, 0)
        counts["hydrogenConsumed"] += used
        counts["hydrogenRenewed"] += supply
        counts["hydrogenLost"] += lost
        counts["resourceErrors"] += (key in seen or not 0 <= used <= opening * 0.180001 or
                                     min(opening, supply, lost, closing) < 0 or
                                     not math.isclose(expected, used, rel_tol=1e-5, abs_tol=1e-12) or
                                     not math.isclose(opening + supply + exchange - used - lost, closing,
                                                      rel_tol=1e-7, abs_tol=1e-12))
        seen.add(key)
    counts["resourceErrors"] += abs(math.fsum(c["Exchange"] for c in hydrogen)) > 1e-10
    counts["resourceErrors"] += len(requests)
    return counts


def habitat_areas(ledger):
    if ledger.get("HabitatCompetitionVersion") != 1:
        return {}
    return {(int(patch), h["Name"]): h["Area"] for patch, habitats in ledger["Habitats"].items()
            for h in habitats}


def depleted_fraction(pool, rate):
    """Invert the integrated biomass equation by bisection, independently of the game's Newton solver."""
    low, high = 0.0, min(1.0, rate)
    effort = rate * (pool + 312.5)
    for _ in range(56):
        loss = (low + high) / 2
        if loss == 1 or pool * loss - 312.5 * math.log1p(-loss) > effort:
            high = loss
        else:
            low = loss
    return (low + high) / 2


def predation_metrics(ledger):
    """Reconcile the pooled catch against each opening cohort, its deaths and its predators' awards."""
    counts = dict(predationSteps=0, predationErrors=0, preyKilled=0, injectorKills=0, unrecoveredPrey=0,
                  biomassEaten=0, preyEnergy=0, injectorEnergy=0,
                  huntedCohorts=0, sharedCatches=0, exposedPrey=0, founderKills=0,
                  hunters=0, majorityHunters=0, supportedHunters=0, viableHunters=0)
    if not ledger or ledger.get("PredationVersion") not in (1, 2, 3, 4, 5):
        return counts

    consumers = {}
    counts["predationSteps"] = 1
    continuous = ledger["PredationVersion"] >= 3
    depleting = ledger["PredationVersion"] >= 5
    flux = ledger.get("CladeFluxVersion") == 1
    yield_per_mass = 0.96 if ledger["PredationVersion"] >= 2 else 0.32
    outcomes = {(r["Patch"], r["ID"], r["Founder"]): r for r in ledger["Outcomes"]}
    areas = habitat_areas(ledger)
    local = {(r["Patch"], r["Habitat"], r["ID"]): r for r in ledger["CladeFlux"]} if areas else {}
    catches = {}
    seen = set()
    for source in ledger["Budgets"]:
        hunt = source.get("Hunt")
        if not hunt:
            counts["predationErrors"] += bool(source.get("IsPrey"))
            continue

        key = (source["Patch"], hunt["Prey"], hunt["PreyFounder"])
        outcome = outcomes.get(key, {})
        site = source["Patch"], source.get("Habitat")
        victim = local.get((*site, hunt["Prey"]), {}) if areas else outcome
        area = areas.get(site, 1)
        killed, exposed = hunt["Killed"], hunt["Exposed"]
        injected = hunt.get("InjectorKills", 0)
        lost = hunt.get("Unrecovered", 0)
        metabolic = ledger.get("MetabolicInjector", False)
        unit, demand = hunt["EnergyPerKill"], hunt["Demand"]
        awards = source["Awards"]
        expected = 0
        if depleting and not flux and exposed > 0 and unit > 0 and demand > 0:
            expected = exposed * depleted_fraction(hunt["DepletionPool"], demand / (exposed * unit))
        elif not depleting and source["Available"] > 0 and unit > 0 and demand > 0:
            available = source["Available"] if ledger["PredationVersion"] == 1 else exposed * unit
            encounters = exposed * (demand / (available + demand))
            expected = encounters if continuous else min(math.floor(encounters + 0.5), math.floor(demand / unit))
        energy = math.fsum(a["Energy"] for a in awards)
        supply = exposed * unit
        earned = (killed - lost) * unit
        # An injector can kill without an award or take food alongside ordinary hunting.
        # Old histories only have the aggregate mortality on the victim.
        if "Injectors" in hunt:
            strikes = hunt["Injectors"] or []
            strike_energy = math.fsum(i["Energy"] for i in strikes)
            if metabolic:
                supply = (exposed - injected) * unit + math.fsum(i["Potential"] for i in strikes)
                earned = (killed - injected) * unit + strike_energy
                returned = math.fsum(i["Carbon"] for i in strikes)
            else:
                returned = strike_energy / unit if unit else 0
            counts["injectorEnergy"] += strike_energy
            counts["predationErrors"] += (
                not math.isclose(injected, math.fsum(i["Kills"] for i in strikes), rel_tol=1e-6) or
                not math.isclose(returned, injected - lost, rel_tol=1e-5, abs_tol=1e-6) or
                len(strikes) != len({(i["ID"], i["Founder"]) for i in strikes}) or
                any(i["Kills"] <= 0 or i["Energy"] < 0 or (source["Patch"], i["ID"], i["Founder"]) == key or
                    (source["Patch"], i["ID"], i["Founder"]) not in outcomes or
                    i["Energy"] > (i["Potential"] if metabolic else i["Kills"] * unit) * 1.00001 + 1e-12 or
                    i["Energy"] > math.fsum(a["Energy"] for a in awards if a["ID"] == i["ID"] and
                                            a["Founder"] == i["Founder"]) for i in strikes))
        prey = victim.get("Opening", 0)
        density = victim.get("FeedingDensity", victim.get("FoundingDensity"))
        if density is not None:
            prey = min(prey, density)
        exposure = prey if depleting else (prey / 4 if continuous else int(prey) // 4)
        # Injector fatalities can leave some or all of the biomass unclaimed.
        encounter_error = (earned > demand * 1.000001 + 1e-12 if flux else
                           not math.isclose(killed, expected, rel_tol=1e-6))
        counts["predationErrors"] += (
            not source["IsPrey"] or (site, key) in seen or not victim or
            not math.isclose(exposed, area * exposure) or
            not 0 <= killed <= exposed or encounter_error or
            not 0 <= lost <= injected <= killed or
            not math.isclose(injected, area * victim.get("InjectorKills", 0)) or
            not math.isclose(lost, area * victim.get("Unrecovered", 0)) or
            not math.isclose(killed, area * victim.get("Killed", 0)) or
            killed > outcome.get("Deaths", 0) or demand < 0 or
            not math.isclose(unit, yield_per_mass * hunt["Biomass"], rel_tol=1e-5) or
            not math.isclose(source["Available"], supply, rel_tol=1e-5, abs_tol=1e-12) or
            not math.isclose(energy, earned, rel_tol=1e-5, abs_tol=1e-6) or
            (killed > 0 and not math.isclose(demand, math.fsum(a["Limit"] for a in awards), rel_tol=1e-5)) or
            any((source["Patch"], a["ID"], a["Founder"]) == key for a in awards))
        seen.add((site, key))
        catches[key] = catches.get(key, 0) + killed
        for award in awards:
            consumer = (source["Patch"], award["ID"], award["Founder"])
            consumers[consumer] = consumers.get(consumer, 0) + award["Energy"]
        counts["exposedPrey"] += exposed
        counts["huntedCohorts"] += killed > 0
        # A single hunter can receive separate awards for injection and ordinary catches.
        counts["sharedCatches"] += len({(a["ID"], a["Founder"]) for a in awards}) > 1
        counts["preyKilled"] += killed
        counts["injectorKills"] += injected
        counts["unrecoveredPrey"] += lost
        counts["founderKills"] += killed if hunt["PreyFounder"] else 0
        counts["biomassEaten"] += (killed - lost) * hunt["Biomass"]
        counts["preyEnergy"] += energy

    for key, received in consumers.items():
        if key not in outcomes:
            counts["predationErrors"] += 1
            continue
        hunter = outcomes[key]
        counts["hunters"] += 1
        counts["majorityHunters"] += 2 * received >= hunter["Energy"]
        counts["viableHunters"] += received > 0 if continuous else received >= 5 * hunter["Cost"]
        counts["supportedHunters"] += received >= hunter["Opening"] * hunter["Cost"]

    counts["predationErrors"] += sum(not math.isclose(catches.get(k, 0), r["Killed"]) for k, r in outcomes.items())
    return counts


def habitat_selection_errors(ledger):
    """Check local origins, the shared search budget and migration against local support."""
    errors = 0
    partial = ledger.get("HabitatSelectionVersion") == 2
    origins = set()
    for row in ledger["CladeFlux"]:
        niche = row["FounderNiche"]
        if niche is None:
            continue
        key = row["Patch"], row["ID"]
        errors += key in origins or niche not in row["Niches"] or row["Population"] <= 0
        origins.add(key)
    founders = {(r["Patch"], r["ID"]) for r in ledger["Outcomes"] if r["Founder"]}
    errors += len(origins ^ founders) + len(founders) - len({p for p, _ in founders})
    # Only P7 adds attempts outside the profiles. P8 and P9 count substitutions in both
    # the attempt and shortlist totals for the patch and habitat that paid for them.
    search = ledger.get("ExtraSearch") or {}
    redirected = search.get("Mode") in ("WithinBudget", "PerPatch", "PerSpecies", "InjectorFirst")
    trials = Counter((t["Patch"], t["Habitat"]) for t in search.get("Attempts", []) if t["Shortlisted"])
    for profile in ledger["MutationProfiles"]:
        samples = profile["Habitats"]
        errors += len(samples) != len({h["Name"] for h in samples})
        for field in ("Attempts", "Shortlisted"):
            errors += sum(h[field] for h in samples) != profile[field]
        for index, h in enumerate(samples):
            offered = trials.pop((profile.get("Patch"), index), 0)
            errors += not offered <= h["Shortlisted"] <= h["Attempts"] + (0 if redirected else offered)
    errors += sum(trials.values())
    for trial in ledger["DispersalTrials"]:
        samples = trial["Habitats"]
        arrival = trial["ArrivalDensity"]
        if arrival <= 1e-12:
            errors += trial["Viable"] or trial["SupportedDensity"] != 0
            if partial:
                errors += trial["Accepted"] != 0
            continue
        errors += len(samples) != len({h["Name"] for h in samples})
        errors += not math.isclose(math.fsum(h["Area"] for h in samples), 1, abs_tol=1e-12)
        errors += any(not 0 < h["Area"] <= 1 or not 0 <= h["Capacity"] < math.inf for h in samples)
        support = math.fsum(h["Area"] * h["Capacity"] for h in samples)
        errors += not math.isclose(support, trial["SupportedDensity"], abs_tol=1e-12)
        if partial:
            # Count and Accepted are source densities. ArrivalDensity already includes dilution.
            viable = 1e-12 < trial["SupportedDensity"] < math.inf
            accepted = trial["Count"] * min(1, support / arrival) if viable else 0
            errors += trial["Viable"] != viable
            errors += not math.isclose(trial["Accepted"], accepted, abs_tol=1e-12)
        else:
            errors += trial["Viable"] != (trial["SupportedDensity"] >= arrival)
    return errors


def prey_diets(ledger):
    """Rebuild local intercepted and conventional meals in pmol/µL from prey identities and awards.

    A strike kills even if no usable carbon makes it into the hunter. Subtract its gross
    energy before pricing the ordinary catch so a hunter can use both routes on one prey.
    """
    areas = habitat_areas(ledger)
    cells = {(r["Patch"], r["Habitat"], r["ID"]): r for r in ledger["CladeFlux"]}
    ingestion = ledger["OrganicMatter"]["Rates"]["Ingestion"]
    diets, errors = {}, 0
    for source in ledger["Budgets"]:
        hunt = source.get("Hunt")
        if not hunt:
            continue
        site = source["Patch"], source["Habitat"]
        area = areas[site]
        victim = cells[(*site, hunt["Prey"])]
        unit = hunt["EnergyPerKill"]
        ordinary = Counter()
        for award in source["Awards"]:
            ordinary[award["ID"]] += award["Limit"] / unit
        for strike in hunt["Injectors"] or []:
            hunter = strike["ID"]
            row = cells[(*site, hunter)]
            intercepted = strike["Recovered"]
            fraction = ratio(row["Capacity"], row["Primary"] + row["Food"])
            if ledger.get("MetabolicInjector"):
                # Recovered is gross award / conventional unit price. It can exceed
                # the kill count. Audit actual body carbon and the ATP award separately.
                errors += not 0 <= intercepted * unit <= strike["Potential"] * (1 + 1e-10)
                used = ratio(intercepted * unit, strike["Potential"]) * fraction
                errors += not math.isclose(strike["Carbon"], used * 0.9 * strike["Kills"],
                                           rel_tol=1e-6, abs_tol=1e-14)
            else:
                errors += not 0 <= intercepted <= strike["Kills"] * (1 + 1e-10)
            errors += not math.isclose(strike["Energy"], intercepted * unit * fraction, rel_tol=1e-5, abs_tol=1e-12)
            if fraction:
                ordinary[hunter] -= intercepted
            diet = diets.setdefault((*site, hunter), Counter())
            diet["InjectedEnergy"] += intercepted * unit / area
            for element in ("Nitrogen", "Phosphorus"):
                amount = ingestion * intercepted
                if ledger.get("CorpseClouds"):
                    amount = strike[element]
                    errors += not 0 <= amount <= strike["Kills"] * 0.9 * (1 + 1e-7)
                elif element in strike:
                    errors += not math.isclose(amount, strike[element], abs_tol=1e-14)
                diet["Injected" + element] += amount * victim["Body" + element] / area
        killed = hunt["InjectorKills"]
        for hunter, count in ordinary.items():
            row = cells[(*site, hunter)]
            errors += count < -1e-12 * max(1, hunt["Killed"])
            count = max(0, count)
            killed += count * ratio(row["Capacity"], row["Primary"] + row["Food"])
            diet = diets.setdefault((*site, hunter), Counter())
            for element in ("Nitrogen", "Phosphorus"):
                diet["Ordinary" + element] += ingestion * count * victim["Body" + element] / area
        # ResourceCompetition rounds ordinary awards to float. CladeCommunity caps the
        # combined catch at the exposed stock. Only allow that cap within rounding error.
        if 0 < killed - hunt["Exposed"] <= (killed - hunt["InjectorKills"]) * 2 ** -24:
            killed = hunt["Exposed"]
        errors += not math.isclose(killed, hunt["Killed"], abs_tol=1e-12)
    return diets, errors


def prey_recovery_errors(ledger):
    """Test each hunter's diet against the element switch, residual quota and pre-catch water share."""
    diets, errors = prey_diets(ledger)
    mode = ledger["PreyRecovery"]
    errors += mode not in ("Energy", "Nitrogen", "Phosphorus", "Combined")
    for row in ledger["CladeFlux"]:
        diet = diets.get((row["Patch"], row["Habitat"], row["ID"]), {})
        support = row["Primary"] + row["Food"]
        capacity = row["Capacity"]
        fraction = ratio(capacity, support)
        for element in ("Nitrogen", "Phosphorus"):
            enabled = mode in (element, "Combined")
            ordinary = diet.get("Ordinary" + element, 0) if enabled else 0
            injected = diet.get("Injected" + element, 0) if enabled else 0
            quota = row[element]
            credited = row["Prey" + element]
            errors += not 0 <= credited <= capacity * quota
            expected = min(capacity * quota, injected + ordinary * fraction)
            errors += not math.isclose(credited, expected, rel_tol=1e-6, abs_tol=1e-15)
            # A zero-capacity conventional award is never published. No catch occurred.
            if capacity > 0 and quota > 0:
                residual = quota - ordinary / support
                water = row["Water" + element + "Limit"]
                limit = row[element + "Limit"]
                expected = (water * quota + injected) / residual if residual > 0 else math.inf
                errors += not math.isclose(math.inf if limit is None else limit, expected, rel_tol=1e-6, abs_tol=1e-12)
        rate = row["FedFitness"]
        if capacity > 0:
            rate *= (row["Population"] / capacity) * (1 + row["PreySupport"] * fraction / max(row["Opening"], capacity))
        errors += not math.isclose(row["SelectionRate"], rate, abs_tol=1e-12)
    return errors


def habitat_clade_errors(ledger):
    """Rebuild each local competition and then independently combine the supported densities."""
    areas = habitat_areas(ledger)
    outcomes = {(r["Patch"], r["ID"]): r for r in ledger["Outcomes"]}
    sites = {(int(p), h["Name"]): dict(Water=[dict(Patch=int(p), Compound=c, **pool)
                                              for c, pool in h["Water"].items()], CladeFlux=[], Budgets=[])
             for p, habitats in ledger["Habitats"].items() for h in habitats}
    fields = ("Opening", "Capacity", "Killed", "Population", "FeedingDensity")
    totals = {k: dict.fromkeys(fields, 0.0) for k in outcomes}
    errors = habitat_selection_errors(ledger) if ledger.get("HabitatSelectionVersion") in (1, 2) else 0
    if ledger.get("PreyRecovery"):
        errors += prey_recovery_errors(ledger)
    for row in ledger["CladeFlux"]:
        site, key = (row["Patch"], row["Habitat"]), (row["Patch"], row["ID"])
        if site not in sites or key not in outcomes:
            errors += 1
            continue
        sites[site]["CladeFlux"].append(row)
        errors += any(not math.isfinite(row[f]) or row[f] < 0 for f in (*fields, "Fitness"))
        errors += row["Fitness"] == 0 and row["Capacity"] > 0
        errors += not math.isclose(row["Population"], row["Capacity"] - row["Killed"], abs_tol=1e-12)
        for field in fields:
            totals[key][field] += areas[site] * row[field]
    for source in ledger["Budgets"]:
        site = source["Patch"], source["Habitat"]
        if site in sites:
            sites[site]["Budgets"].append(source)
        else:
            errors += 1
    for site, data in sites.items():
        data["Outcomes"] = data["CladeFlux"]
        errors += {r["ID"] for r in data["CladeFlux"]} != {i for p, i in outcomes if p == site[0]}
        errors += clade_competition_errors(data, areas[site])
        energy = {}
        for source in data["Budgets"]:
            for award in source["Awards"]:
                energy[award["ID"]] = energy.get(award["ID"], 0) + award["Energy"]
        for row in data["CladeFlux"]:
            expected = areas[site] * row["Capacity"] * row["Cost"]
            errors += not math.isclose(expected, energy.get(row["ID"], 0), rel_tol=1e-5, abs_tol=1e-12)
    for key, sums in totals.items():
        errors += sum(not math.isclose(value, outcomes[key][field], abs_tol=1e-12)
                      for field, value in sums.items())
    return errors


def clade_competition_errors(ledger, area=1):
    """Independently reconstruct nutrient shares, capacity, and the fraction of each award consumed."""
    if ledger.get("HabitatCompetitionVersion") == 1:
        return habitat_clade_errors(ledger)
    pools = {(r["Patch"], r["Compound"]): r for r in ledger["Water"]}
    cells = {(r["Patch"], r["ID"]): r for r in ledger["CladeFlux"]}
    outcomes = {(r["Patch"], r["ID"]): r for r in ledger["Outcomes"]}
    errors = len(cells.keys() ^ outcomes.keys()) + (len(cells) != len(ledger["CladeFlux"]))
    for (patch, compound), pool in pools.items():
        if compound not in ("Ammonia", "Phosphates"):
            draw = math.fsum(a["DonorPicomoles"] for b in ledger["Budgets"] if b["Patch"] == patch
                             for a in b["Awards"] if a["Donor"] == compound)
            errors += not math.isclose(pool["Used"], draw / area, abs_tol=1e-12)
            continue
        cost = "Nitrogen" if compound == "Ammonia" else "Phosphorus"
        residents = [r for r in cells.values() if r["Patch"] == patch]
        consumers = [r for r in residents if r.get("UsesWater" + cost, r[cost] > 0 and r["Fitness"] > 0)]
        total = math.fsum(r["Fitness"] for r in consumers)
        for r in consumers:
            expected = pool["Available"] * r["Fitness"] / total / r[cost]
            limit = r.get("Water" + cost + "Limit", r[cost + "Limit"])
            errors += limit is None or not math.isclose(expected, limit, abs_tol=1e-12)
        consumed = math.fsum(r[cost] * outcomes[patch, r["ID"]]["Capacity"] - r.get("Prey" + cost, 0)
                             for r in residents)
        errors += not math.isclose(pool["Used"], consumed, abs_tol=1e-12)
    for key, cell in cells.items():
        if "AvailableAfterStationary" in cell:
            available = max(0, cell["AvailableAfterStationary"])
            requested = cell["RequestedMovementATPPerSecond"]
            shots = cell["InjectorATPPerSecond"]
            movement = min(requested, max(0, available - shots))
            power = movement / requested if requested else 1
            errors += not 0 <= shots <= available * (1 + 1e-6)
            errors += not math.isclose(cell["MovementATPPerSecond"], movement, rel_tol=1e-6, abs_tol=1e-7)
            errors += not math.isclose(cell["MotorPower"], power, rel_tol=1e-6, abs_tol=1e-7)
            errors += cell["Fitness"] > 0 and movement < requested - 1e-6
        support = cell["Primary"] + cell["Food"]
        nitrogen = cell["NitrogenLimit"]
        phosphorus = cell["PhosphorusLimit"]
        capacity = min(support, phosphorus if phosphorus is not None else math.inf,
                       nitrogen if nitrogen is not None else math.inf)
        errors += not math.isclose(capacity, outcomes[key]["Capacity"], abs_tol=1e-12)
    for source in ledger["Budgets"]:
        for award in source["Awards"]:
            key = source["Patch"], award["ID"]
            cell = cells[key]
            fraction = ratio(outcomes[key]["Capacity"], cell["Primary"] + cell["Food"])
            errors += not math.isclose(award["Energy"], award["Limit"] * fraction, rel_tol=1e-5, abs_tol=1e-12)
    return errors


def competition_metrics(ledger):
    """Reconstruct source shares independently, keeping parents distinct from same-ID successors."""
    counts = dict(competitionSteps=0, competitionErrors=0, usedSources=0, sharedSources=0,
                  contestedEnergy=0, nonOccupantEnergy=0, nonOccupantCapacity=0,
                  runoffLimited=0, ironRunoff=0, ironEnergy=0)
    if not ledger or ledger.get("CompetitionVersion") not in (1, 2):
        return counts

    counts["competitionSteps"] = 1
    flux = ledger.get("CladeFluxVersion") == 1
    if flux:
        counts["competitionErrors"] += clade_competition_errors(ledger)
    cohorts = {}
    for outcome in ledger["Outcomes"]:
        key = (outcome["Patch"], outcome["ID"], outcome["Founder"])
        opening = outcome["Opening"]
        counts["competitionErrors"] += key in cohorts or outcome["Eligible"] != (opening > 0 and outcome["Energy"] > 0)
        cohorts[key] = opening
        # A tree-free clade run has no miche occupancy test.
        if outcome["HoldsNiche"] is False:
            counts["nonOccupantEnergy"] += outcome["Energy"]
            counts["nonOccupantCapacity"] += outcome["Capacity"]

    # The light route already used part of the same mobile Fe(II) pool. Reconstruct
    # the remaining respiratory ceiling independently of reported respiratory awards.
    photo_iron = {}
    for source in ledger["Budgets"]:
        if source.get("Compound") == "Sunlight":
            photo_iron[source["Patch"]] = math.fsum(a.get("IronEnergy", 0) for a in source["Awards"]) / 1000

    for source in ledger["Budgets"]:
        awards = source["Awards"]
        if not awards:
            continue

        counts["usedSources"] += 1
        if len(awards) > 1:
            counts["sharedSources"] += 1
            counts["contestedEnergy"] += source["Available"]
        if flux:
            continue
        weights, limits = {}, {}
        for award in awards:
            key = (source["Patch"], award["ID"], award["Founder"])
            performance = award["Performance"]
            weight = performance * cohorts.get(key, 0)
            counts["competitionErrors"] += (
                key in weights or not 0 < performance <= 1 or weight <= 0 or award["Energy"] <= 0)
            weights[key] = weight
            limit = award.get("Limit", 0) if ledger["CompetitionVersion"] == 2 else source["Available"]
            counts["competitionErrors"] += not math.isfinite(limit) or limit <= 0
            limits[key] = max(0, limit)
        if all(w > 0 and math.isfinite(w) for w in weights.values()):
            hunt = source.get("Hunt")
            budget = hunt["Killed"] * hunt["EnergyPerKill"] if hunt else source["Available"]
            share_tolerance = 1e-5
            if source.get("Compound") == "Iron" and not source.get("Chunk") and source.get("MaxWithdrawal", 0) > 0:
                reserved = photo_iron.get(source["Patch"], 0) / source["MaxWithdrawal"]
                # A capped light award can round down to a float after the donor split.
                # Propagate half a single-precision ULP through the subtraction, especially
                # when only a tiny fraction of the original budget remains for respiration.
                share_tolerance += budget * reserved * 2 ** -24
                budget *= max(0, 1 - reserved)
            expected_shares = capped_shares(budget, weights, limits)
            runoff = {(source["Patch"], a["ID"], a["Founder"]) for a in awards if a.get("RunoffOnly")}
            if source.get("Compound") == "Iron":
                counts["ironEnergy"] += math.fsum(a["Energy"] for a in awards)
                counts["ironRunoff"] += math.fsum(a["Energy"] for a in awards if a.get("RunoffOnly"))
            if runoff:
                fraction = ledger.get("RunoffFraction", 0)
                counts["competitionErrors"] += not source.get("Chunk") or not 0 < fraction <= 1
                cap = fraction * budget
                if math.fsum(expected_shares[k] for k in runoff) > cap:
                    counts["runoffLimited"] += 1
                    for keys, amount in ((runoff, cap), (weights.keys() - runoff, budget - cap)):
                        expected_shares.update(capped_shares(amount, {k: weights[k] for k in keys}, limits))
            for award in awards:
                key = (source["Patch"], award["ID"], award["Founder"])
                expected = expected_shares[key]
                counts["competitionErrors"] += not math.isclose(expected, award["Energy"], rel_tol=1e-5,
                                                                 abs_tol=share_tolerance)
    return counts


def access_metrics(ledger):
    """Distinguish inaccessible supply from an uptake or handling bottleneck."""
    totals = dict(accessSteps=0, accessErrors=0, offered=0, accessible=0, processable=0, awarded=0,
                  mineralOffer=0, mineralAccess=0, mineralProcessed=0, searchMs=0, sortingMs=0, pruningMs=0,
                  sortedVariants=0, prunedCandidates=0, skippedSelf=0, testedHunters=0, testedDefences=0,
                  preyConsidered=0, preyDeferred=0, peakResidents=0,
                  reuseSteps=0, reusedDecisions=0, strengthEvaluations=0)
    if not ledger or "MutationProfiles" not in ledger:
        return totals

    totals["accessSteps"] = 1
    for item in ledger["MutationProfiles"]:
        totals["peakResidents"] = max(totals["peakResidents"], item.get("Residents", 0))
        totals["preyConsidered"] += item.get("PreyConsidered", 0)
        totals["preyDeferred"] += item.get("PreyDeferred", 0)
        if "ReusedDecisions" in item:
            totals["reuseSteps"] = 1
            totals["reusedDecisions"] += item["ReusedDecisions"]
            totals["strengthEvaluations"] += item["StrengthEvaluations"]
        for key, field in (("searchMs", "SearchMs"), ("sortingMs", "SortingMs"), ("pruningMs", "PruningMs"),
                           ("sortedVariants", "Sorted"), ("prunedCandidates", "Candidates"),
                           ("skippedSelf", "SkippedSelf"), ("testedHunters", "HuntersTested"),
                           ("testedDefences", "DefencesTested")):
            totals[key] += item[field]
    for source in ledger["Budgets"]:
        supply, access, limit, taken = (source[k] for k in ("Available", "Accessible", "Processable", "Allocated"))
        allowed = [0, supply]
        if source.get("Chunk"):
            allowed.append(supply * ledger["RunoffFraction"])
            totals["mineralOffer"] += supply
            totals["mineralAccess"] += access
            totals["mineralProcessed"] += taken
        totals["accessErrors"] += (
            not any(math.isclose(access, x, rel_tol=1e-5) for x in allowed) or
            not 0 <= limit <= access or not 0 <= taken <= limit * 1.00001 + 1e-6)
        totals["offered"] += supply
        totals["accessible"] += access
        totals["processable"] += limit
        totals["awarded"] += taken
    return totals


# The lab estimates material released during selection only. The stock and food ledgers
# remain independent. Check the rates, local density and mass balance from raw observations.
ORGANIC_RATES = dict(Turnover=0.10, Leakage=0.02, Ingestion=0.70, Soluble=0.35)
ORGANIC_TREATMENTS = {
    "Reference": ORGANIC_RATES,
    "MortalityOnly": dict(ORGANIC_RATES, Turnover=0, Leakage=0),
    "NoTurnover": dict(ORGANIC_RATES, Turnover=0),
    "FastTurnover": dict(ORGANIC_RATES, Turnover=0.30),
    "CleanCatch": dict(ORGANIC_RATES, Ingestion=1),
    "MessyCatch": dict(ORGANIC_RATES, Ingestion=0.40),
    "MoreSoluble": dict(ORGANIC_RATES, Soluble=0.70),
}


def balanced_flux(flux, rates, opening, capacity, killed, closing, continuous=False, settled=False, unrecovered=0,
                  injected=None):
    """Reconstruct overlapping losses without counting the viability cutoff as mortality."""
    mass = flux["UnitMass"]
    if not math.isfinite(mass) or mass <= 0 or not 0 <= killed <= opening or capacity < 0:
        return False
    if not math.isclose(closing, selected_cells(opening, capacity, killed, continuous, settled), abs_tol=1e-12):
        return False
    if continuous:
        raw = closing if settled else density_step(opening, capacity, killed)
        recruits = max(0, raw - (opening - killed))
        shortfall = max(0, opening - killed - raw)
        cutoff = raw if raw <= 1e-12 else 0
        supported = min(capacity, closing, opening - killed)
    else:
        vacancies = max(0, capacity - opening)
        potential = 2.0 * opening
        recruits = math.ceil(potential * vacancies / (potential + vacancies)) if vacancies else 0
        shortfall = (max(0, opening - capacity) + 1) // 2
        cutoff = opening + recruits - shortfall - killed - closing
        if not 0 <= cutoff < 5 or (cutoff and closing):
            return False
        supported = min(capacity, closing, opening - shortfall - killed)
    turnover = supported * rates["Turnover"]
    leakage = supported * rates["Leakage"] * mass
    if not 0 <= unrecovered <= killed:
        return False
    if injected is None:
        residue = (killed - (killed - unrecovered) * rates["Ingestion"]) * mass
    else:
        if not unrecovered <= injected <= killed:
            return False
        residue = ((killed - injected) * (1 - rates["Ingestion"]) + unrecovered) * mass
    debris = (turnover + shortfall) * mass + residue
    expected = dict(Recruits=recruits, ShortfallDeaths=shortfall, BelowThreshold=cutoff,
                    Replacements=turnover, Leakage=leakage, GrazingResidue=residue,
                    Ingested=killed * mass - residue, Production=(recruits + turnover) * mass + leakage,
                    Dissolved=leakage + rates["Soluble"] * debris, Particulate=(1 - rates["Soluble"]) * debris)
    if any(flux[key] < 0 or not math.isclose(flux[key], value, rel_tol=1e-8, abs_tol=1e-9)
           for key, value in expected.items()):
        return False
    return math.isclose(opening * mass + flux["Production"],
                        (closing + cutoff) * mass + flux["Ingested"] + flux["Dissolved"] + flux["Particulate"],
                        rel_tol=1e-8, abs_tol=1e-9)


def player_protection(ledger, player):
    # Older histories only recorded the player census adjustment and deposited all provisional debris.
    return {(r["Patch"], player, False): r for r in ledger.get("Adjustments", []) if "ProtectedDeaths" in r}


def organic_metrics(ledger, patches=None, player=None):
    """Match each material observation to one accepted cohort, including rebound founder IDs."""
    totals = dict(organicSteps=0, organicErrors=0, organicCohorts=0, openingMass=0, selectedMass=0,
                  production=0, grossBirths=0, grossDeaths=0, turnoverMass=0, shortfallMass=0,
                  thresholdMass=0, ingestedMass=0, grazingResidue=0, leakage=0, dissolved=0,
                  particulate=0, organicRelease=0, protectedDeaths=0, protectedMass=0)
    if not ledger or "OrganicMatter" not in ledger:
        return totals
    material = ledger["OrganicMatter"]
    if material["Version"] != 1 or material["Rates"] != ORGANIC_RATES:
        raise ValueError("Unsupported organic matter accounting")
    totals["organicSteps"] = 1
    protection = player_protection(ledger, player)
    totals["organicErrors"] += sum("ProtectedDeaths" in r for r in ledger.get("Adjustments", [])) - len(protection)
    outcomes = {(r["Patch"], r["ID"], r["Founder"]): r for r in ledger["Outcomes"]}
    totals["organicErrors"] += len(ledger["Outcomes"]) - len(outcomes)
    unrecovered = {}
    injected = Counter()
    for source in ledger.get("Budgets", []):
        if hunt := source.get("Hunt"):
            key = source["Patch"], hunt["Prey"], hunt["PreyFounder"]
            unrecovered[key] = unrecovered.get(key, 0) + hunt.get("Unrecovered", 0)
            injected[key] += hunt.get("InjectorKills", 0)
    for record in material["Cohorts"]:
        key = record["Patch"], record["ID"], record["Founder"]
        row = outcomes.pop(key, None)
        if row is None:
            totals["organicErrors"] += 1
            continue
        flux = record["Flux"]
        opening, capacity, killed, closing = (row[k] for k in ("Opening", "Capacity", "Killed", "Population"))
        if not balanced_flux(flux, material["Rates"], opening, capacity, killed, closing,
                             ledger.get("DemographyVersion") == 2, ledger.get("CladeFluxVersion") == 1,
                             unrecovered.get(key, 0), injected[key] if ledger.get("MetabolicInjector") else None):
            totals["organicErrors"] += 1
            continue
        mass = flux["UnitMass"]
        saved = 0
        dissolved, particulate = flux["Dissolved"], flux["Particulate"]
        if change := protection.pop(key, None):
            # Check the protected share separately from the provisional award and the later settling census.
            strength = change["Strength"]
            decline = change["Previous"] - change["Selected"]
            saved = min(max(0, decline), flux["ShortfallDeaths"]) * (1 - strength)
            withheld = saved * mass * material["Rates"]["Soluble"]
            particles = saved * mass - withheld
            adjusted = change["Selected"] + saved if decline > 0 else change["Previous"] - decline * strength
            expected = dict(ProtectedDeaths=saved, WithheldDissolved=withheld,
                            WithheldParticulate=particles, Adjusted=adjusted)
            if not 0 <= strength <= 1 or any(not math.isclose(change[k], v, abs_tol=1e-12)
                                             for k, v in expected.items()):
                totals["organicErrors"] += 1
            dissolved -= withheld
            particulate -= particles
        deaths = flux["ShortfallDeaths"] - saved
        parts = dict(organicCohorts=1, openingMass=opening * mass, selectedMass=(closing + saved) * mass,
                     protectedDeaths=saved, protectedMass=saved * mass,
                     grossBirths=flux["Recruits"] + flux["Replacements"],
                     grossDeaths=killed + deaths + flux["Replacements"],
                     production=flux["Production"], turnoverMass=flux["Replacements"] * mass,
                     shortfallMass=deaths * mass, thresholdMass=flux["BelowThreshold"] * mass,
                     ingestedMass=flux["Ingested"], grazingResidue=flux["GrazingResidue"], leakage=flux["Leakage"],
                     dissolved=dissolved, particulate=particulate, organicRelease=dissolved + particulate)
        if row.get("FoundingDensity") is not None and opening:
            scale = row["FoundingDensity"] / opening
            parts = {k: v if k == "organicCohorts" else v * scale for k, v in parts.items()}
        for field, amount in parts.items():
            totals[field] += amount
        if patches is not None:
            patch = patches.setdefault(key[0], dict.fromkeys(parts, 0))
            for field, amount in parts.items():
                patch[field] += amount
    totals["organicErrors"] += len(outcomes) + len(protection)
    return totals


def valid_capacity(capacity, expected, continuous):
    if continuous:
        return math.isclose(capacity, expected, rel_tol=1e-5, abs_tol=1e-12)
    return capacity - 0.001 <= expected <= capacity + 1.001


def organic_trials(folder, recovery):
    """Reconcile material for all seven treatments against the unmodified recovery control."""
    continuous = (folder / "density.version").is_file()
    rows = json.loads((folder / "organic.json").read_text(encoding="utf-8"))
    seen = set()
    result = []
    for trial in sorted(rows, key=lambda r: r["RecoveryIndex"]):
        index, name = trial["RecoveryIndex"], trial["Treatment"]
        if (not 0 <= index < len(recovery) or (index, name) in seen or name not in ORGANIC_TREATMENTS or
                trial["Rates"] != ORGANIC_TREATMENTS[name]):
            raise ValueError(f"Invalid organic treatment in {folder}")
        seen.add((index, name))
        step = recovery[index]
        flux = trial["Flux"]
        if not balanced_flux(flux, trial["Rates"], step["Opening"], step["Capacity"],
                             step["Killed"], step["Selected"], continuous):
            raise ValueError(f"Unbalanced organic material in {folder}")
        result.append(dict(**step, Treatment=name, **flux))
    if len(seen) != len(recovery) * len(ORGANIC_TREATMENTS):
        raise ValueError(f"Incomplete organic matrix in {folder}")
    return result


# Reconstruct the stock independently of the engine, using only the previous census,
# the map and the accepted local releases. A missing old ledger is not a zero stock.
WATER_COLUMN = {"Epipelagic", "IceShelf", "Mesopelagic", "Bathypelagic", "Abyssopelagic"}
RESERVOIR_RATES = dict(DissolvedLoss=0.20, ParticleLoss=0.05, Dissolution=0.15, Diffusion=0.25, Sinking=0.30)
COLUMN_TREATMENTS = {
    "Reference": RESERVOIR_RATES,
    "Closed": dict(RESERVOIR_RATES, Diffusion=0, Sinking=0),
    "NoPrimordial": RESERVOIR_RATES,
    "NoDiffusion": dict(RESERVOIR_RATES, Diffusion=0),
    "NoSinking": dict(RESERVOIR_RATES, Sinking=0),
    "NoLoss": dict(RESERVOIR_RATES, DissolvedLoss=0, ParticleLoss=0),
    "Sterile": RESERVOIR_RATES,
    "Pulse": RESERVOIR_RATES,
}
PRIMORDIAL = (25.0, 0.0)


def stock_pair(stock):
    return stock["Dissolved"], stock["Particulate"]


def check_stock(observed, expected, context):
    if any(x < 0 or not math.isfinite(x) or not math.isclose(x, y, rel_tol=1e-9, abs_tol=1e-9)
           for x, y in zip(observed, expected, strict=True)):
        raise ValueError(f"Organic inventory mismatch at {context}: {observed} vs {expected}")


DOM_FRACTION = 0.5
DOM_YIELD = 0.72
DOM_PROCESSING = 0.25
EXUDATION = 0.10
PARTICLE_FRACTION = 0.40
PRIVATE = 0.65
PARTICLE_YIELD = PRIVATE * DOM_YIELD
PRODUCERS = {"Sunlight", "Hydrogensulfide", "Temperature", "Hydrogen"}


def check_carbon_load(ledger, areas, cells):
    """Check the gross claims before nutrient limits reduce the actual withdrawals."""
    loads = Counter()
    for source in ledger["Budgets"]:
        if source["Compound"] not in ("Glucose", "DOM", "POM"):
            continue
        cloud = source["Compound"] == "Glucose"
        for award in source["Awards"]:
            key = source["Patch"], source.get("Habitat"), award["ID"]
            cell = cells[key]
            capacity = cell["CloudThroughput" if cloud else "CarbonThroughput"]
            if cloud and not capacity:
                # Non-bacterial forecasts keep their original cloud uptake.
                continue
            if not capacity > 0 or not cell["Cost"] > 0:
                raise ValueError("Missing glucose-processing capacity")
            loads[key] += award["Limit"] / cell["Cost"] / capacity
    for key, used in loads.items():
        if not 0 <= used <= cells[key]["Opening"] * areas.get(key[:2], 1) * 1.000001:
            raise ValueError("Imported carbon exceeds shared glucose-processing capacity")


def organic_withdrawals(sample, opening, particles=False):
    """Check that a pool was awarded once, exclusively to existing bacterial importers."""
    ledger = sample["Accounting"]
    outcomes = {(o["Patch"], o["ID"], o["Founder"]): o for o in ledger["Outcomes"]}
    withdrawals = {}
    areas = habitat_areas(ledger)
    metabolic = ledger.get("OrganicImportVersion") == 1
    local = {(r["Patch"], r["Habitat"], r["ID"]): r for r in ledger["CladeFlux"]} if metabolic else {}
    if metabolic and not particles:
        check_carbon_load(ledger, areas, local)
    seen = set()
    consumers = set()
    energy = 0
    name, pressure, fraction, conversion = (("POM", "ParticulateOrganicPressure", PARTICLE_FRACTION, PARTICLE_YIELD)
                                             if particles else ("DOM", "DissolvedOrganicPressure", DOM_FRACTION,
                                                                DOM_YIELD))
    for source in ledger["Budgets"]:
        if source["Compound"] != name:
            continue
        i = source["Patch"]
        site = i, source.get("Habitat")
        if site in seen or i not in opening or source["Pressure"] != pressure or (areas and site not in areas):
            raise ValueError("Invalid or repeated organic food source")
        seen.add(site)
        pool = opening[i][1 if particles else 0] * areas.get(site, 1)
        check_stock((source["Stock"], source["MaxWithdrawal"]), (pool, pool * fraction), name + " stock")
        # The clade offer can also include consumers that received no nutrients and
        # consequently have no published award. Check each paid limit against the offer.
        available = source["Available"] if metabolic else pool * fraction * conversion
        amount = math.fsum(a["Energy"] for a in source["Awards"])
        if (not 0 < source["Available"] or not 0 <= source["Allocated"] or not math.isfinite(available) or
                (metabolic and math.fsum(a["Limit"] for a in source["Awards"]) > available * 1.000001) or
                not math.isclose(source["Available"], available, rel_tol=1e-6, abs_tol=1e-9) or
                not 0 <= amount <= available * 1.000001):
            raise ValueError("Invalid organic energy budget")
        withdrawn = 0.0
        for award in source["Awards"]:
            key = (i, award["ID"], award["Founder"])
            cohort = outcomes.get(key)
            if ((site, key) in consumers or not cohort or not cohort["Eligible"] or cohort["Opening"] <= 0 or
                    not 0 < cohort["OrganicShare"] <= 15 or (particles and not 0 < cohort["HydrolaseShare"] <= 10) or
                    not 0 < award["Energy"] <= award["Limit"] * 1.000001):
                raise ValueError("Ineligible or overpaid organic consumer")
            if metabolic:
                cell = local[(*site, award["ID"])]
                draw = award.get("OrganicWithdrawal", 0)
                glucose = draw * ledger["GlucosePerOrganicUnit"] * (PRIVATE if particles else 1)
                expected = award["Energy"] / cell["Cost"] * cell["GlucosePerDay"]
                if not 0 < draw or not math.isclose(glucose, expected, rel_tol=1e-6):
                    raise ValueError("Organic import does not fund the reported glucose use")
                withdrawn += draw
            consumers.add((site, key))
        energy += amount
        # Allocated retains the double sum of single-precision awards before JSON rounding.
        if not math.isclose(amount, source["Allocated"], rel_tol=1e-6, abs_tol=1e-9):
            raise ValueError("Organic awards do not match the withdrawal")
        if metabolic:
            if withdrawn > pool * fraction * 1.000001:
                raise ValueError("Organic import exceeds accessible inventory")
            withdrawals[i] = withdrawals.get(i, 0) + withdrawn
        elif areas:
            withdrawals[i] = withdrawals.get(i, 0) + source["Allocated"]
        else:
            withdrawals[i] = pool * fraction * min(1, source["Allocated"] / source["Available"]) if amount else 0

    if metabolic:
        for i, draw in withdrawals.items():
            withdrawals[i] = min(draw, opening[i][1 if particles else 0] * fraction)
        return withdrawals, energy, len({key for _, key in consumers})

    if not areas:
        return withdrawals, energy, len(consumers)

    # The simulation converts the uniform opening stock to single-precision energy once,
    # then settles the combined awards against that pool. Per-habitat offers have already
    # been rounded a second time for reporting and cannot recover this conversion exactly.
    for i, allocated in withdrawals.items():
        accessible = opening[i][1 if particles else 0] * fraction
        available = struct.unpack("f", struct.pack("f", accessible * conversion))[0]
        withdrawals[i] = accessible * min(1, allocated / available) if allocated else 0
    return withdrawals, energy, len({key for _, key in consumers})


def primary_release(sample):
    """Allocate carbon only from awarded net production. Reconstruct the withheld gross fraction."""
    exudates = {}
    for source in sample["Accounting"]["Budgets"]:
        i = source["Patch"]
        net = source["Allocated"] if source["Compound"] in PRODUCERS else 0
        amount = net * EXUDATION / ((1 - EXUDATION) * 0.96)
        check_stock([source["Exuded"]], [amount], f"patch {i} producer exudate")
        exudates[i] = exudates.get(i, 0) + amount
    return exudates


def lower_neighbours(site, by_id):
    """Only connected, strictly deeper layers in the same region receive sinking particles."""
    return [j for j in site["Adjacent"] if by_id[j]["Region"] == site["Region"] and
            0 <= site["Top"] < site["Bottom"] <= by_id[j]["Top"] < by_id[j]["Bottom"]]


def reservoir_rows(sites, opening, releases, rates, changes, withdrawals=None, hydrolysis=None, exudates=None,
                   biomes=None, routes=None, *, plumes=None):
    """Advance the organic reservoir. Audit against the recorded interval when supplied."""
    by_id = {s["ID"]: s for s in sites}
    audit = changes is not None
    if audit:
        records = {r["Patch"]: r for r in changes}
    else:
        records = {i: {"Plume": plumes[i]} if plumes else {} for i in by_id}
    if (len(by_id) != len(sites) or (audit and len(records) != len(changes)) or by_id.keys() != records.keys()
            or by_id.keys() != opening.keys() or not releases.keys() <= by_id.keys()):
        raise ValueError("Missing or duplicated organic inventory records")
    withdrawals = withdrawals or {}
    hydrolysis = hydrolysis or {}
    exudates = exudates or {}
    if not (withdrawals.keys() | hydrolysis.keys() | exudates.keys()) <= by_id.keys():
        raise ValueError("Organic consumption outside the patch map")
    mobile = {}
    inflow = {i: [0.0, 0.0] for i in by_id}
    outflow = {i: [0.0, 0.0] for i in by_id}
    for i, (d, p) in opening.items():
        taken = withdrawals.get(i, 0)
        if audit:
            check_stock([records[i].get("Consumed", 0)], [taken], f"patch {i} withdrawal")
        if not 0 <= taken <= DOM_FRACTION * d:
            raise ValueError("Overdrawn DOM inventory")
        digested = hydrolysis.get(i, 0)
        if not 0 <= digested <= PARTICLE_FRACTION * p:
            raise ValueError("Overdrawn particle inventory")
        if audit:
            activity = records[i].get("Activity", {})
            check_stock([activity.get(k, 0) for k in ("Hydrolysed", "Shared", "Exuded")],
                        [digested, digested * (1 - PRIVATE), exudates.get(i, 0)], f"patch {i} hydrolysis and exudate")
        p -= digested
        mobile[i] = ((d - taken) * (1 - rates["DissolvedLoss"]) + p * rates["Dissolution"],
                     p * (1 - rates["ParticleLoss"] - rates["Dissolution"]))
    for i, s in by_id.items():
        adjacent = s["Adjacent"]
        if (len(set(adjacent)) != len(adjacent) or i in adjacent or
                any(j not in by_id or i not in by_id[j]["Adjacent"] for j in adjacent)):
            raise ValueError("Invalid patch connections in organic inventory")
        below = lower_neighbours(s, by_id)
        for j in adjacent:
            if j in below:
                amount = rates["Sinking"] * mobile[i][1] / len(below)
                outflow[i][1] += amount
                inflow[j][1] += amount
                if routes is not None and amount:
                    routes.append((i, j, 1, amount))
            if j > i:
                # One signed flux per undirected edge.
                gradient = mobile[i][0] - mobile[j][0]
                amount = rates["Diffusion"] * gradient / max(len(adjacent), len(by_id[j]["Adjacent"]))
                source, target = (i, j) if amount > 0 else (j, i)
                outflow[source][0] += abs(amount)
                inflow[target][0] += abs(amount)
                if routes is not None and amount:
                    routes.append((source, target, 0, abs(amount)))
    # Plumes lift only excess remaining after ordinary exchange, before any imports or releases.
    lifts = {}
    for i, r in records.items():
        if biomes is not None and ("Plume" not in r or (audit and "Lifted" not in r)):
            raise ValueError("Missing vent plume accounting")
        if "Plume" not in r:
            continue
        target = r["Plume"]["Target"]
        fraction = r["Plume"]["Fraction"]
        lift = (0, 0)
        if not 0 <= fraction <= 1:
            raise ValueError("Invalid plume fraction")
        if fraction:
            s, dest = by_id[i], by_id.get(target)
            if (not dest or s["Region"] != dest["Region"] or
                    not 0 <= dest["Top"] < dest["Bottom"] <= s["Top"] < s["Bottom"]):
                raise ValueError("Invalid plume destination")
            if biomes is not None and (biomes[i] != "Vents" or biomes[target] not in WATER_COLUMN or not any(
                    biomes[j] == "Seafloor" and target in by_id[j]["Adjacent"] and
                    by_id[j]["Region"] == s["Region"] and by_id[j]["Top"] == dest["Bottom"]
                    for j in s["Adjacent"])):
                raise ValueError("Disconnected hydrothermal plume")
            lift = tuple(max(0, mobile[i][k] - outflow[i][k] - mobile[target][k]) * fraction for k in (0, 1))
            for k in (0, 1):
                inflow[target][k] += lift[k]
                outflow[i][k] += lift[k]
                if routes is not None and lift[k]:
                    routes.append((i, target, k, lift[k]))
        if audit:
            check_stock(stock_pair(r["Lifted"]), lift, f"patch {i} plume")
        lifts[i] = lift
    result = {}
    for i, r in records.items():
        d, p = opening[i]
        release = releases.get(i, (0, 0))
        digested = hydrolysis.get(i, 0)
        p -= digested
        shared = digested * (1 - PRIVATE)
        exuded = exudates.get(i, 0)
        mineralised = (d - withdrawals.get(i, 0)) * rates["DissolvedLoss"], p * rates["ParticleLoss"]
        closing = tuple(mobile[i][k] + inflow[i][k] - outflow[i][k] + release[k] for k in (0, 1))
        closing = closing[0] + shared + exuded, closing[1]
        dissolution = p * rates["Dissolution"]
        if audit:
            check_stock([r["Dissolution"]], [dissolution], f"patch {i} dissolution")
        row = dict(patch=i, dissolution=r["Dissolution"] if audit else dissolution,
                   consumedDOM=r.get("Consumed", 0) if audit else withdrawals.get(i, 0))
        if i in lifts:
            row.update(liftedDOM=lifts[i][0], liftedPOM=lifts[i][1], plumeFraction=r["Plume"]["Fraction"],
                       plumeTarget=r["Plume"]["Target"] if r["Plume"]["Fraction"] else None)
        if not audit or "Activity" in r:
            row.update(hydrolysed=digested, sharedDOM=shared, exuded=exuded, capturedPOM=digested * PRIVATE)
        for field, expected in (("Opening", opening[i]), ("Release", release), ("Mineralised", mineralised),
                                ("Inflow", inflow[i]), ("Outflow", outflow[i]), ("Closing", closing)):
            observed = stock_pair(r[field]) if audit else expected
            if audit:
                check_stock(observed, expected, f"patch {i} {field}")
            elif any(x < 0 or not math.isfinite(x) for x in expected):
                raise ValueError(f"Invalid projected organic stock at patch {i} {field}")
            row[field + "DOM"], row[field + "POM"] = observed
        result[i] = row
    for phase in ("DOM", "POM"):
        check_stock([math.fsum(r["Inflow" + phase] for r in result.values())],
                    [math.fsum(r["Outflow" + phase] for r in result.values())], phase + " exchange")
    return result


def renewal_metrics(sample, entries):
    """Expose the engine assessment beside the census and audit committed ferric transfers."""
    if "HabitatIterations" not in sample:
        return {}

    accounting = sample.get("Accounting") or {}
    records = accounting.get("IronBalances") or []
    by_id = {b["Patch"]: b for b in records}
    if sample["Generation"] and (len(records) != len(entries) or len(by_id) != len(entries)):
        raise ValueError("Missing or duplicate ferric balances")
    organic = {b["Patch"]: b for b in sample["Reservoir"]["Changes"] or []}
    consumed = {r["Patch"]: r["Consumed"] for r in accounting.get("ResourceChanges") or []
                if r["Compound"] == "Iron" and r["Chunk"] is None}
    for patch, row in zip(sample["Patches"], entries, strict=True):
        i = patch["ID"]
        support = patch["Support"]
        stock = patch["ReactiveFerric"]
        if (not math.isfinite(stock) or stock < 0 or not math.isfinite(support["Density"]) or
                support["Density"] < 0 or any(not 0 <= support[k] <= 1 for k in
                                              ("Iron", "Sulfide", "Dissolved", "Particulate", "Phosphate"))):
            raise ValueError("Invalid renewable support")
        row.update(supportedCellsPerMicrolitre=support["Density"] if support["Assessed"] else None,
                   reactiveFerric=stock, reducedIron=0, ferricBurial=0, ferricSettling=0)
        if not sample["Generation"]:
            continue
        b = by_id[i]
        if any(v < 0 or not math.isfinite(v) for v in b.values()):
            raise ValueError("Invalid ferric inventory")
        food = organic[i]
        captured = food["Consumed"] + food["Activity"]["Hydrolysed"] * PRIVATE
        donor_limit = captured * 0.125 * 12.4 / 12000 * 4
        if (b["Reduced"] > min(0.1 * b["Opening"], donor_limit) + 1e-10 or
                not math.isclose(b["Oxidised"], consumed.get(i, 0) * patch["MicromolarPerUnit"], abs_tol=1e-10) or
                not math.isclose(b["Opening"] + b["Oxidised"] + b["Imported"],
                                 stock + b["Reduced"] + b["Exported"] + b["Buried"], abs_tol=1e-10) or
                stock != b["Closing"]):
            raise ValueError(f"Unbalanced iron recycling in patch {i}")
        row.update(reducedIron=b["Reduced"], ferricBurial=b["Buried"], ferricSettling=b["Imported"])
    if not math.isclose(math.fsum(r["Imported"] for r in records), math.fsum(r["Exported"] for r in records),
                        abs_tol=1e-10):
        raise ValueError("Unbalanced ferric transport")
    return dict(habitatIterations=sample["HabitatIterations"], habitatMs=sample["HabitatMs"],
                assessedHabitats=sum(r["supportedCellsPerMicrolitre"] is not None for r in entries))


def mineral_metrics(sample):
    """Audit dissolved stocks in pmol/µL separately from earlier uptake, events and solid deposits."""
    patches = sample["Patches"]
    balances = (sample.get("Accounting") or {}).get("MineralBalances")
    if balances is None and not any("MicromolarPerUnit" in p for p in patches):
        return {}, []

    by_id = {b["Patch"]: b for b in balances or []}
    if sample["Generation"] == 0:
        if by_id:
            raise ValueError("Unexpected mineral flux before the first interval")
    elif len(by_id) != len(balances or []) or len(by_id) != len(patches) or by_id.keys() != {p["ID"] for p in patches}:
        raise ValueError("Missing or duplicate mineral balance")

    # Old samples only calibrated the two minerals. Do not retrofit their nutrient scores.
    solutes = [("Iron", "Iron", 1), ("Sulfide", "Hydrogensulfide", 1)]
    nutrients = "DissolvedAmmonia" in patches[0]
    if nutrients:
        solutes.extend([("Ammonia", "Ammonia", 2), ("Phosphate", "Phosphates", 750)])

    entries = []
    for p in patches:
        factor = p["MicromolarPerUnit"]
        if not math.isfinite(factor) or factor <= 0 or factor != patches[0]["MicromolarPerUnit"]:
            raise ValueError("Inconsistent dissolved mineral units")
        if "Habitats" in p:
            pools = {compound: dict(Concentration=p["Dissolved" + key] * factor,
                                    Input=p["WaterDistribution"][key]["Input"])
                     for key, compound, _ in solutes}
            pools["Hydrogen"] = dict(Concentration=p["DissolvedHydrogen"], Input=p["HydrogenInput"])
            if habitat_errors(p["Habitats"], pools):
                raise ValueError(f"Invalid habitat partition in patch {p['ID']}")
        b = by_id.get(p["ID"])
        precipitated = b["Precipitated"] if b else 0
        if not math.isfinite(precipitated) or precipitated < 0:
            raise ValueError("Invalid iron sulfide precipitation")
        row = dict(seed=sample["Seed"], generation=sample["Generation"], patch=p["ID"], biome=p["Biome"],
                   cells=sum(p["Population"].values()), upwelling=p["Upwelling"], FeS=precipitated * factor)
        if nutrients:
            supply = (b["Input"]["Ammonia"] if "Input" in b else b["AmmoniaInput"]) if b else 0
            if (not math.isfinite(supply) or supply < 0 or
                    (supply and "Input" not in b and p["Biome"] != "Vents")):
                raise ValueError("Invalid dissolved ammonia source")
            row["ventAmmonia"] = supply * factor if p["Biome"] == "Vents" else 0
            # Henry-law reference only, in water at 25 °C and one bar total pressure.
            for name, gas, coefficient in (("N2", "Nitrogen", 650), ("O2", "Oxygen", 1300),
                                           ("CO2", "Carbondioxide", 34000)):
                row["reference" + name] = p["Compounds"].get(gas, {}).get("Ambient", 0) * coefficient
        for key, compound, scale in solutes:
            cloud = p["Compounds"].get(compound, {})
            actual = p["Dissolved" + key]
            opening = b["Opening"][key] if b else actual
            exchange = b["Exchange"][key] if b else 0
            lost = b["Lost"][key] if b else 0
            closing = b["Closing"][key] if b else actual
            reaction = -precipitated if key in ("Iron", "Sulfide") else 0
            if "WaterDistribution" in p:
                row["input" + key] = 0
            if b and "Input" in b:
                source = b["Input"][key]
                if not math.isfinite(source) or source < 0:
                    raise ValueError("Invalid dissolved input")
                reaction += source
                row["input" + key] = source * factor
            elif key == "Ammonia":
                reaction = supply
            if (any(v < 0 or not math.isfinite(v) for v in (opening, lost, closing, actual)) or
                    not math.isclose(opening + exchange + reaction - lost, closing, abs_tol=1e-7) or
                    not math.isclose(actual, closing, rel_tol=1e-6, abs_tol=1e-7) or
                    not math.isclose(actual, cloud.get("Density", 0) * cloud.get("Amount", 0) / scale, rel_tol=1e-6)):
                raise ValueError(f"Invalid dissolved {key} balance in patch {p['ID']}")
            row["opening" + key] = opening * factor
            row["exchange" + key] = exchange * factor
            row["lost" + key] = lost * factor
            row["dissolved" + key] = actual * factor
        entries.append(row)

    for name, _, _ in solutes:
        key = "exchange" + name
        if not math.isclose(math.fsum(r[key] for r in entries), 0, abs_tol=1e-6):
            raise ValueError(f"Unbalanced water exchange for {key}")
    fields = ["dissolved" + name for name, _, _ in solutes] + ["FeS"]
    metrics = {k: statistics.fmean(r[k] for r in entries) for k in fields}
    metrics.update(renewal_metrics(sample, entries))
    return metrics, entries


# Modern bacterial proxies, in pmol per reference cell. See doc/evolution_lab.md.
# The water ledger uses 1 µM = 1 pmol/µL. The game also uses the P quota for renewable support.
NUTRIENT_QUOTAS = {"N": 0.00015, "P": 0.000015}


def nutrient_metrics(sample, previous_water, reservoirs):
    """Price gross cell production against local opening water without changing it."""
    accounting = sample.get("Accounting") or {}
    ledger = accounting.get("Nutrients")
    if ledger is None:
        return {}, []
    if ledger["Version"] != 1 or not previous_water or ledger["Cohorts"] is None:
        raise ValueError("Unsupported or incomplete nutrient ledger")
    interval = ledger["ReferenceGrowthInterval"]
    reference = {"N": ledger["ReferenceAmmonia"], "P": ledger["ReferencePhosphate"]}
    if any(not math.isfinite(x) or x <= 0 for x in (interval, *reference.values())):
        raise ValueError("Invalid reference growth data")

    # Water at the last census precedes uptake, world events and mixing. The opening
    # of the mineral reaction ledger is later, so using it here would count some changes twice.
    water = {m["patch"]: m for m in previous_water}
    rows = {}
    for r in reservoirs:
        patch = r["patch"]
        if patch in rows or patch not in water or water[patch]["generation"] != sample["Generation"] - 1:
            raise ValueError("Missing, duplicate or out-of-sequence nutrient inventory")
        pool = water[patch]
        row = dict(seed=sample["Seed"], generation=sample["Generation"], patch=patch, biome=r["biome"],
                   openingN=pool["dissolvedAmmonia"], openingP=pool["dissolvedPhosphate"],
                   recruits=0, replacements=0, fixationPotential=0, selfSuppliedN=0)
        for element, quota in NUTRIENT_QUOTAS.items():
            # Only old, unconsumed material mineralises. The shared portion of hydrolysis
            # returns to DOM. Neither it nor fresh debris is available for a second use.
            row["organic" + element] = quota * (r["OpeningDOM"] + r["OpeningPOM"])
            row["mineralised" + element] = quota * (r["MineralisedDOM"] + r["MineralisedPOM"])
            row["food" + element] = quota * (r["consumedDOM"] + r["capturedPOM"])
            for name in ("living", "recruit", "replacement", "selected", "cutoff", "debris", "prey", "leakage"):
                row[name + element] = 0
        rows[patch] = row
    if rows.keys() != water.keys() or len(previous_water) != len(water):
        raise ValueError("Inconsistent nutrient patch set")

    def indexed(records):
        result = {(r["Patch"], r["ID"], r["Founder"]): r for r in records}
        if len(result) != len(records):
            raise ValueError("Duplicate nutrient cohort")
        return result

    costs = indexed(ledger["Cohorts"])
    outcomes = indexed(accounting["Outcomes"])
    material = indexed(accounting["OrganicMatter"]["Cohorts"])
    protection = player_protection(accounting, sample.get("Player"))
    if costs.keys() != outcomes.keys() or costs.keys() != material.keys():
        raise ValueError("Inconsistent nutrient cohorts")
    for key, cost in costs.items():
        row, outcome, flux = rows[key[0]], outcomes[key], material[key]["Flux"]
        saved = protection.get(key, {}).get("ProtectedDeaths", 0)
        rate = cost["FeasibleAmmoniaPerSecond"]
        prices = {"N": cost["AmmoniaCost"], "P": cost["PhosphateCost"]}
        mass = flux["UnitMass"]
        if (not math.isfinite(rate) or rate < 0 or any(not math.isfinite(x) or x <= 0 for x in prices.values()) or
                not math.isclose(mass, sum(prices.values()) / sum(reference.values()), rel_tol=1e-6)):
            raise ValueError(f"Invalid nutrient costs for {key}")
        recruits, turnover = flux["Recruits"], flux["Replacements"]
        scale = 1
        if outcome.get("FoundingDensity") is not None and outcome["Opening"]:
            scale = outcome["FoundingDensity"] / outcome["Opening"]
        row["recruits"] += recruits * scale
        row["replacements"] += turnover * scale
        # One reference growth window per division. Never transfer a fixer's surplus
        # to other cells or grant nitrogen just because a lineage carries nitrogenase.
        output = rate * interval
        divisions = (recruits + turnover) * scale
        conversion = NUTRIENT_QUOTAS["N"] / reference["N"]
        row["fixationPotential"] += output * divisions * conversion
        row["selfSuppliedN"] += min(output, prices["N"]) * divisions * conversion
        for element, quota in NUTRIENT_QUOTAS.items():
            cell = quota * prices[element] / reference[element] * scale
            row["living" + element] += cell * outcome["Opening"]
            row["recruit" + element] += cell * recruits
            row["replacement" + element] += cell * turnover
            row["selected" + element] += cell * (outcome["Population"] + saved)
            row["cutoff" + element] += cell * flux["BelowThreshold"]
            row["debris" + element] += cell * (flux["ShortfallDeaths"] - saved + turnover + flux["GrazingResidue"] / mass)
            row["prey" + element] += cell * flux["Ingested"] / mass
            row["leakage" + element] += cell * flux["Leakage"] / mass

    for row in rows.values():
        births = row["recruits"] + row["replacements"]
        supported = births
        for element in NUTRIENT_QUOTAS:
            demand = row["recruit" + element] + row["replacement" + element]
            before = row["living" + element] + demand
            after = sum(row[k + element] for k in ("selected", "cutoff", "debris", "prey"))
            if not math.isclose(before, after, abs_tol=1e-12):
                raise ValueError(f"Unbalanced structural {element} in patch {row['patch']}")
            available = row["opening" + element]
            need = max(0, demand - (row["selfSuppliedN"] if element == "N" else 0))
            row["demand" + element] = demand
            row["required" + element] = need
            row["uptake" + element] = min(available, need)
            row["deficit" + element] = max(0, need - available)
            row["fraction" + element] = need / available if available else None
            if need:
                supported = min(supported, births * available / need)
        row["supportedBirths"] = supported

    entries = list(rows.values())
    metrics = dict(producingPatches=sum(r["recruits"] + r["replacements"] > 0 for r in entries),
                   shortPatches=sum(r["deficitN"] > 0 or r["deficitP"] > 0 for r in entries),
                   unsupportedBirths=math.fsum(r["recruits"] + r["replacements"] - r["supportedBirths"]
                                               for r in entries))
    for field in ("openingN", "openingP", "demandN", "demandP", "selfSuppliedN", "uptakeN", "uptakeP",
                  "mineralisedN", "mineralisedP", "deficitN", "deficitP"):
        metrics[field] = statistics.fmean(r[field] for r in entries)
    return metrics, entries


def reservoir_metrics(sample, previous, patches, routes=None):
    ledger = sample.get("Reservoir")
    if ledger is None and previous is None:
        return {}, None, []
    if not ledger or ledger["Version"] not in (1, 2, 3, 4) or ledger["Rates"] != RESERVOIR_RATES:
        raise ValueError("Missing or unsupported organic inventory")
    fixed_cost = (0 if (sample.get("Accounting") or {}).get("OrganicImportVersion") else
                  DOM_PROCESSING / (1 - DOM_PROCESSING))
    withdrawals, organic_energy, consumers = {}, 0, 0
    hydrolysis, particle_energy, decomposers, exudates = {}, 0, 0, {}
    if ledger["Version"] >= 3:
        check_stock([ledger[k] for k in ("HydrolysableFraction", "PrivateFraction", "ParticleYield",
                                         "ExudationFraction")],
                    [PARTICLE_FRACTION, PRIVATE, PARTICLE_YIELD, EXUDATION], "particle and producer rates")
    if ledger["Version"] >= 2:
        check_stock([ledger[k] for k in ("AccessibleFraction", "NetYield", "ProcessingFraction")],
                    [DOM_FRACTION, DOM_YIELD, DOM_PROCESSING], "uptake rates")
    sites = ledger["Sites"]
    stocks = {int(k): stock_pair(v) for k, v in ledger["Stocks"].items()}
    by_id = {p["ID"]: p for p in sample["Patches"]}
    if stocks.keys() != by_id.keys() or {s["ID"] for s in sites} != stocks.keys() or len(sites) != len(stocks):
        raise ValueError("Missing patch stock or site")
    changes = {}
    entries = []
    if sample["Generation"] == 0:
        if ledger["Changes"] is not None or any(v != PRIMORDIAL for v in stocks.values()):
            raise ValueError("Incorrect primordial supply")
    else:
        if previous is None or previous[0] != sites or ledger["Changes"] is None:
            raise ValueError("Missing or changed organic inventory map")
        releases = {i: (r["dissolved"], r["particulate"]) for i, r in patches.items()}
        if ledger["Version"] >= 2:
            withdrawals, organic_energy, consumers = organic_withdrawals(sample, previous[1])
        if ledger["Version"] >= 3:
            if any("Activity" not in row for row in ledger["Changes"]):
                raise ValueError("Missing particle balance")
            hydrolysis, particle_energy, decomposers = organic_withdrawals(sample, previous[1], True)
            exudates = primary_release(sample)
        biomes = {i: p["Biome"] for i, p in by_id.items()} if ledger["Version"] >= 4 else None
        changes = reservoir_rows(sites, previous[1], releases, ledger["Rates"], ledger["Changes"], withdrawals,
                                 hydrolysis, exudates, biomes, routes)
        for site in sites:
            i = site["ID"]
            row = changes[i]
            check_stock(stocks[i], (row["ClosingDOM"], row["ClosingPOM"]), f"patch {i} stored stock")
            entries.append(dict(seed=sample["Seed"], generation=sample["Generation"], biome=by_id[i]["Biome"],
                                region=site["Region"], top=site["Top"], bottom=site["Bottom"],
                                openingMass=patches.get(i, {}).get("openingMass", 0), **row))
    metrics = dict(domStock=math.fsum(v[0] for v in stocks.values()),
                   pomStock=math.fsum(v[1] for v in stocks.values()), reservoirPatches=len(stocks),
                   mineralised=math.fsum(r["MineralisedDOM"] + r["MineralisedPOM"] for r in entries),
                   dissolvedFromParticles=math.fsum(r["dissolution"] for r in entries),
                   domExchange=math.fsum(r["InflowDOM"] for r in entries),
                   pomSinking=math.fsum(r["InflowPOM"] for r in entries), reservoirMs=sample["ReservoirMs"])
    if ledger["Version"] >= 4:
        metrics.update(liftedDOM=math.fsum(r["liftedDOM"] for r in entries),
                       liftedPOM=math.fsum(r["liftedPOM"] for r in entries))
        metrics["domExchange"] = max(0, metrics["domExchange"] - metrics["liftedDOM"])
        metrics["pomSinking"] = max(0, metrics["pomSinking"] - metrics["liftedPOM"])
    if ledger["Version"] >= 2:
        importers = [s for s in sample["Species"] if s["IsBacteria"] and s["OrganicShare"] > 0]
        metrics.update(consumedDOM=math.fsum(withdrawals.values()), organicEnergy=organic_energy,
                       processingLoss=organic_energy * fixed_cost,
                       organicConsumers=consumers, importers=len(importers),
                       importerPopulation=sum(s["Population"] for s in importers))
    if ledger["Version"] >= 3:
        carriers = [s for s in sample["Species"] if s["IsBacteria"] and s["HydrolaseShare"] > 0]
        if any(not s["OrganicShare"] or s["HydrolaseShare"] > 10 for s in carriers):
            raise ValueError("Inconsistent decomposer allocation")
        processed = math.fsum(hydrolysis.values())
        metrics.update(exuded=math.fsum(exudates.values()), hydrolysed=processed, sharedDOM=processed * (1 - PRIVATE),
                       capturedPOM=processed * PRIVATE, particleEnergy=particle_energy, particleConsumers=decomposers,
                       particleProcessing=particle_energy * fixed_cost,
                       decomposers=len(carriers), decomposerPopulation=sum(s["Population"] for s in carriers))
    return metrics, (sites, stocks), entries


def column_trials(folder, recovery, organic):
    """Rebuild the three-layer column on the same focal-strain histories as the release controls."""
    sites = [dict(ID=i, Region=0, Top=i, Bottom=i+1, Adjacent=[j for j in range(3) if abs(i-j) == 1])
             for i in range(3)]
    sources = [(r["Dissolved"], r["Particulate"]) for r in organic if r["Treatment"] == "Reference"]
    trials = json.loads((folder / "columns.json").read_text(encoding="utf-8"))
    treatments = {}
    for trial in trials:
        key = trial["Treatment"], trial["RecoveryIndex"]
        if key in treatments or trial["Rates"] != COLUMN_TREATMENTS.get(key[0]):
            raise ValueError(f"Unexpected water column treatment in {folder}")
        treatments[key] = trial
    if len(treatments) != len(recovery) * len(COLUMN_TREATMENTS):
        raise ValueError(f"Incomplete water column experiment in {folder}")
    for name, rates in COLUMN_TREATMENTS.items():
        for i, step in enumerate(recovery):
            if step["Round"] == 1:
                start = (0, 0) if name in ("NoPrimordial", "Pulse") else PRIMORDIAL
                opening = dict.fromkeys(range(3), start)
            release = {} if name == "Sterile" or (name == "Pulse" and step["Round"] > 1) else {0: sources[i]}
            trial = treatments.get((name, i))
            if trial is None:
                raise ValueError(f"Missing water column treatment in {folder}")
            rows = reservoir_rows(sites, opening, release, rates, trial["Changes"])
            for layer, row in rows.items():
                opening[layer] = row["ClosingDOM"], row["ClosingPOM"]
                yield dict(Seed=step["Seed"], RecoveryIndex=i, Treatment=name, Round=step["Round"],
                           Shortage=step["Shortage"], **row)


def accounting_metrics(sample, previous=None, organic_patches=None, previous_density=None):
    """Reconcile the final scoring pass with pre-migration results and observed patch populations."""
    ledger = sample.get("Accounting")
    counts = dict(audited=0, sourcesChecked=0, overdrawn=0, energyErrors=0, populationErrors=0,
                  rejectedFounders=0, acceptedFounders=0, unusedEnergy=0, discardedEnergy=0, diluteSamples=0,
                  moves=0, limitedMoves=0, preventedOverdraft=0, migrated=0,
                  **demographic_metrics(ledger, previous, previous_density),
                  **competition_metrics(ledger), **resource_metrics(ledger), **predation_metrics(ledger),
                  **access_metrics(ledger), **organic_metrics(ledger, organic_patches, sample.get("Player")))
    if not ledger:
        return counts

    if any("DissolvedHydrogen" in p for p in sample["Patches"]):
        changes = {c["Patch"]: c for c in ledger.get("HydrogenBalances") or []}
        counts["resourceErrors"] += len(changes) != len(sample["Patches"])
        for patch in sample["Patches"]:
            c = changes.get(patch["ID"])
            counts["resourceErrors"] += (not c or c["Input"] != patch["HydrogenInput"] or
                                         not math.isclose(c["Closing"], patch["DissolvedHydrogen"], rel_tol=1e-6))
    continuous = ledger.get("DemographyVersion") == 2
    counts.update(audited=1, rejectedFounders=len(ledger["Rejections"]))
    expected, energy = {}, {}
    for source in ledger["Budgets"]:
        counts["sourcesChecked"] += 1
        allocated = sum(a["Energy"] for a in source["Awards"])
        available = source["Available"]
        if allocated > available and not math.isclose(allocated, available, rel_tol=1e-5, abs_tol=1e-5):
            counts["overdrawn"] += 1
        counts["unusedEnergy"] += source["Unused"]
        for award in source["Awards"]:
            key = (source["Patch"], award["ID"], award["Founder"])
            energy[key] = energy.get(key, 0) + award["Energy"]

    for result in ledger["Outcomes"]:
        key = (result["Patch"], result["ID"])
        amount = result["SettledDensity"] if continuous else result["Population"]
        expected[key] = expected.get(key, 0) + amount
        received = energy.pop((*key, result["Founder"]), 0)
        if not math.isclose(received, result["Energy"], rel_tol=1e-5, abs_tol=1e-5):
            counts["energyErrors"] += 1
        if not amount:
            counts["discardedEnergy"] += received
        elif result["Founder"]:
            counts["acceptedFounders"] += 1
        # Some existing cells survive above capacity for a time. Only the supported part is funded.
        supported = result.get("Capacity", amount)
        if continuous:
            capacity = received / result["Cost"] if result["Eligible"] and result["Cost"] > 0 else 0
            counts["energyErrors"] += not math.isclose(supported, capacity, rel_tol=1e-5, abs_tol=1e-12)
            continue
        # A five-member sample can stand for less than one cell/µL. Verify the exception
        # independently from the previous census, before splitting or migration.
        required = supported
        density = result.get("FoundingDensity")
        if (density is not None and supported == 5 + result.get("Killed", 0) and 0 < density < supported and
                received < supported * result["Cost"]):
            required = density
            counts["diluteSamples"] += 1
        elif (supported == 5 and not result["Founder"] and received < supported * result["Cost"] and
                previous and previous.get(key, 0) > 0 and previous_density and key in previous_density):
            scale = previous_density[key] / previous[key]
            if 0 < scale < 1 and supported * scale * result["Cost"] <= received * 1.00001:
                required = supported * scale
                counts["diluteSamples"] += 1
        if supported and (result["Cost"] <= 0 or required * result["Cost"] > received * 1.00001):
            counts["energyErrors"] += 1
        elif result.get("Eligible") and received > (supported + 1) * result["Cost"] * 1.00001:
            counts["energyErrors"] += 1
    counts["energyErrors"] += len(energy)

    for change in ledger["Adjustments"]:
        key = (change["Patch"], sample["Player"])
        counts["populationErrors"] += expected.get(key, 0) != change["Selected"]
        expected[key] = change["Adjusted"]
    fractional = {}
    departures = expected.copy()
    for move in ledger["Transfers"]:
        source, target = (move["From"], move["ID"]), (move["To"], move["ID"])
        moved = move["Moved"]
        counts["moves"] += 1
        counts["limitedMoves"] += moved < move["Requested"]
        counts["preventedOverdraft"] += move["Requested"] - moved
        counts["migrated"] += moved
        if continuous:
            available = departures.get(source, 0)
            limit = move.get("DepartureLimit", 0)
            allowed = min(limit, available * 0.1) if limit else min(move["Requested"], available)
            delivery = move["Delivery"]
            counts["populationErrors"] += (
                not 0 < delivery <= 1 or not math.isclose(available, move["Available"], abs_tol=1e-12) or
                not math.isclose(moved, allowed, abs_tol=1e-12))
            departures[source] = available - moved
            expected[source] = expected.get(source, 0) - moved
            expected[target] = expected.get(target, 0) + moved * delivery
            continue
        if move.get("DepartureLimit", 0) > 0:
            # The donor's sample is reweighted. Only an occupied source may add new representatives.
            counts["populationErrors"] += moved != (move["Requested"] if move["Available"] > 0 else 0)
            if moved:
                counts["populationErrors"] += (source in fractional or
                                               move["Available"] != expected.get(source, 0))
                fractional[source] = (target, move["DepartureLimit"])
        else:
            counts["populationErrors"] += not 0 <= moved <= min(move["Available"], move["Requested"])
            expected[source] = expected.get(source, 0) - moved
        expected[target] = expected.get(target, 0) + moved
    if continuous:
        transfers = [m for m in ledger["Transfers"] if m["Moved"]]
        actual = ledger["DensityTransfers"]
        counts["populationErrors"] += abs(len(transfers) - len(actual))
        # Reservation and application can enumerate species in different orders.
        def route(move):
            return move["ID"], move["From"], move["To"]

        for move, row in zip(sorted(transfers, key=route), sorted(actual, key=route)):
            counts["populationErrors"] += (
                any(move[k] != row[k] for k in ("From", "To", "ID", "Delivery")) or
                not math.isclose(move["Moved"], row["Departed"], abs_tol=1e-12) or
                not math.isclose(move["Moved"] * move["Delivery"], row["Arrived"], abs_tol=1e-12))
    if fractional:
        observed_density = {(p["ID"], int(k)): n for p in sample["Patches"] for k, n in p["Density"].items()}
        for row in ledger["DensityTransfers"]:
            source = (row["From"], row["ID"])
            if source not in fractional:
                continue
            target, limit = fractional.pop(source)
            sent = min(limit, row["Before"] * 0.1)
            arrived = sent * row["Delivery"]
            counts["populationErrors"] += (
                target[0] != row["To"] or not 0 < row["Delivery"] <= 1 or not sent > 0 or
                not math.isclose(row["Departed"], sent, abs_tol=1e-12) or
                not math.isclose(row["Arrived"], arrived, abs_tol=1e-12) or
                not math.isclose(observed_density.get(source, 0), row["Before"] - sent, abs_tol=1e-12) or
                not math.isclose(observed_density.get(target, 0), row["Previous"] + arrived, abs_tol=1e-12))
        counts["populationErrors"] += len(fractional)
    observed = {(p["ID"], int(k)): n for p in sample["Patches"] for k, n in p["Population"].items()}
    counts["populationErrors"] += sum(not math.isclose(expected.get(k, 0), observed.get(k, 0), abs_tol=1e-12)
                                      or expected.get(k, 0) < -1e-12
                                      for k in expected.keys() | observed.keys())
    if continuous:
        for key in ("capacity", "aboveCapacity", "vacantCapacity", "births", "deaths", "founderCells",
                    "preyKilled", "injectorKills", "unrecoveredPrey", "founderKills", "exposedPrey",
                    "nonOccupantCapacity", "migrated",
                    "preventedOverdraft"):
            counts[key] /= max(1, len(sample["Patches"]))
    return counts


def biomass_metrics(sample):
    """Check independent patch and lineage totals. Old snapshots have no structural observations."""
    if sample.get("BiomassVersion") != 1:
        return {}

    species = {str(s["ID"]): s for s in sample["Species"]}
    cells = sum(s["Population"] for s in species.values())
    biomass = sum(s["Biomass"] for s in species.values())
    groups = sum(s["Groups"] for s in species.values())
    colonial = [s for s in species.values() if s["IsBacteria"] and s["ColonySize"] > 1]
    errors = 0

    def check(record, mass, count):
        return int(not math.isclose(record["Biomass"], mass, rel_tol=1e-6) or
                   not math.isclose(record["Groups"], count, rel_tol=1e-9))

    def group_size(s):
        return s["ColonySize"] if s["IsBacteria"] and s["ColonySize"] > 1 else 1

    for s in species.values():
        errors += check(s, s["Population"] * s["BiomassPerCell"], s["Population"] / group_size(s))
    for patch in sample["Patches"]:
        local = [(species[key], n) for key, n in patch["Population"].items() if key in species]
        errors += check(patch, sum(s["BiomassPerCell"] * n for s, n in local),
                        sum(n / group_size(s) for s, n in local))
    divisor = max(1, len(sample["Patches"])) if sample.get("DensityVersion") == 2 else 1
    errors += check(dict(Biomass=biomass, Groups=groups), sum(p["Biomass"] for p in sample["Patches"]) / divisor,
                    sum(p["Groups"] for p in sample["Patches"]) / divisor)
    return dict(biomass=biomass, biomassPerCell=ratio(biomass, cells), groups=groups,
                colonyGroups=sum(s["Groups"] for s in colonial),
                colonialCells=sum(s["Population"] for s in colonial),
                colonialBiomass=sum(s["Biomass"] for s in colonial),
                biomassDominance=ratio(max((s["Biomass"] for s in species.values()), default=0), biomass),
                biomassErrors=errors)


def local_density(patch, microbes):
    """Prefer standing density when reading historical samples with a separate selection census."""
    population = patch["Population"]
    values = patch.get("Density")
    if values is None:
        return sum(n for key, n in population.items() if int(key) in microbes)
    for key, value in values.items():
        if (key not in population or not math.isfinite(value) or value < 0 or
                (value > 0) != (population[key] > 0)):
            raise ValueError("Invalid standing density")
    if any(key not in values for key in population if int(key) in microbes):
        raise ValueError("Missing standing density")
    return math.fsum(value for key, value in values.items() if int(key) in microbes)


def summarise(sample, previous, lines, last_resources, previous_local=None, organic_patches=None,
              previous_density=None):
    species = sample["Species"]
    patches = sample["Patches"]
    events = {e["ID"]: e for e in sample["Events"]}
    ids = {s["ID"] for s in species}
    generation = sample["Generation"]
    total = sum(s["Population"] for s in species)
    fractions = [ratio(s["Population"], total) for s in species]
    bacteria = [s for s in species if s["IsBacteria"]]
    leaves = [n for p in patches for n in p["Niches"]]
    occupied = [n for n in leaves if n["Occupant"] is not None]
    resources = {}
    rises, falls = {}, {}
    for name in ("Oxygen", "Carbondioxide", "Glucose", "Hydrogensulfide", "Ammonia", "Phosphates", "Iron"):
        values = {}
        for patch in patches:
            compound = patch["Compounds"].get(name, {})
            if name == "Iron":
                value = patch["Iron"]
            elif name in ("Oxygen", "Carbondioxide"):
                value = compound.get("Ambient", 0)
            else:
                value = compound.get("Amount", 0) * compound.get("Density", 0)
            values[patch["ID"]] = value
        resources[name] = statistics.fmean(values.values())
        prior = last_resources.get(name, {})
        changes = [value - prior.get(key, value) for key, value in values.items()]
        rises[name] = sum(max(change, 0) for change in changes)
        falls[name] = sum(max(-change, 0) for change in changes)
        last_resources[name] = values

    pathways = {}
    pigments = {}
    breadth = []
    adaptations = 0
    expression = []
    mismatches = 0
    energy = 0
    designs = set()
    sizes = []
    continuous = sample.get("DensityVersion") == 2
    divisor = max(1, len(patches)) if continuous else 1
    for s in species:
        key = s["ID"]
        population = s["Population"]
        if not math.isclose(sum(p["Population"].get(str(key), 0) for p in patches) / divisor, population):
            mismatches += 1
        lineage = lines.setdefault(key, dict(id=key, name=s["FormattedName"], parent=events.get(key, {}).get("Parent"),
                                             first=generation, peak=0, mutations=0))
        lineage.update(last=generation, peak=max(population, lineage["peak"]), lastPopulation=population)
        if "Biomass" in s:
            lineage.update(lastBiomass=s["Biomass"], lastGroups=s["Groups"])
        lineage["mutations"] += int(events.get(key, {}).get("Mutation") is not None)
        designs.add(tuple(sorted(system["InternalName"] for system in s["Systems"])))
        sizes.append(population)
        processes = [p for system in s["Systems"] for p in system["Pathways"] if p["Rate"] * p["SpeedMultiplier"] > 0]
        for name in {p["InternalName"] for p in processes}:
            pathways[name] = pathways.get(name, 0) + 1
        for pigment in {p["Pigment"] for p in processes} - {"None"}:
            pigments[pigment] = pigments.get(pigment, 0) + 1
        if s["IsBacteria"]:
            expression.extend(system["Expression"] for system in s["Systems"])
            adaptations += any(system.get("Sliders") or
                               any(system.get("Protein", {}).get(k) for k in ("Quality", "Bias", "Local"))
                               for system in s["Systems"])
        # Distinct sources actually awarded energy, merging prey IDs into one predation category.
        sources = set()
        for patch in s["Energy"]:
            energy += patch["TotalEnergyGathered"]
            for source in patch["Sources"]:
                if source["CurrentSpeciesEnergy"] > 0:
                    label = source["Source"]
                    sources.add("predation" if "url=species:" in label else label)
        if sources:
            breadth.append(len(sources))

    # Pool equal water samples. Skip later stages, whose individuals are not single cells.
    densities = [local_density(p, ids) for p in patches]
    inhabited = [n for n in densities if n > 0]
    if continuous:
        for patch in patches:
            for key, value in patch.get("Density", {}).items():
                mismatches += not math.isclose(value, patch["Population"][key], abs_tol=1e-12)
    counts = dict(densityVersion=sample.get("DensityVersion", 1), meanDensity=ratio(sum(densities), len(patches)),
                  occupiedPatches=len(inhabited),
                  occupiedDensity=ratio(sum(inhabited), len(inhabited)), peakDensity=max(densities, default=0),
                  richness=len(ids), population=total, dominance=max(fractions, default=0),
                  shannon=-sum(p * math.log(p) for p in fractions if p),
                  simpson=1 - sum(p*p for p in fractions) if total else 0,
                  appearances=len(ids - previous) if generation else 0, losses=len(previous - ids),
                  splits=sum(e["Parent"] is not None for e in events.values()),
                  mutations=sum(e["Mutation"] is not None for e in events.values()),
                  colonies=sum(s["ColonySize"] > 1 for s in bacteria),
                  bacteria=len(bacteria), adapted=adaptations, designs=len(designs),
                  medianPopulation=statistics.median(sizes) if sizes else 0,
                  meanColonySize=ratio(sum(s["ColonySize"] for s in bacteria), len(bacteria)),
                  shapeTypes=len({(s.get("Form"), s["Elongation"], s["Taper"], s["Curvature"],
                                   s.get("PolarAsymmetry", 0), s.get("Flattening", 0), s.get("Angularity", 0))
                                  for s in bacteria}),
                  volume=ratio(sum(s["RelativeVolume"] for s in bacteria), len(bacteria)),
                  elongation=ratio(sum(abs(s["Elongation"]) for s in bacteria), len(bacteria)),
                  expression=ratio(sum(expression), len(expression)),
                  occupied=len(occupied), niches=len(leaves),
                  predation=sum(n["Prey"] is not None for n in occupied),
                  singleSource=breadth.count(1), multiSource=len(breadth)-breadth.count(1),
                  energy=energy, mismatches=mismatches, seconds=sample["Seconds"],
                  heapMiB=sample["HeapBytes"] / 2**20, **resources)
    if "Player" in sample:
        player = sample["Player"]
        counts["playerPopulation"] = sum(p["Population"].get(str(player), 0) for p in patches) / divisor
        ledger = sample.get("Accounting") or {}
        if ledger.get("DemographyVersion") in (1, 2):
            cohorts = [r for r in ledger["Outcomes"] if r["ID"] == player]
            for field in ("Opening", "Capacity", "Births", "Deaths", "Killed", "Population"):
                key = "Selected" if field == "Population" else field
                counts["player" + key] = sum(r.get(field, 0) for r in cohorts) / divisor
            counts["playerWithoutCatch"] = sum(
                selected_cells(r["Opening"], r["Capacity"], 0, continuous, ledger.get("CladeFluxVersion") == 1)
                for r in cohorts) / divisor
    if any("HuntingEffort" in s for s in bacteria):
        counts["pursuitCells"] = sum(s["Population"] for s in bacteria if s.get("HuntingEffort", 0) >= 0.5)
    if sample.get("Accounting") and "ColonyTrials" in sample["Accounting"]:
        trials = sample["Accounting"]["ColonyTrials"]
        for name, selected in (("chain3", [t for t in trials if t["Size"] == 3]),
                               ("longer", [t for t in trials if t["Size"] > 3 and not t["Compact"]]),
                               ("rosette", [t for t in trials if t["Compact"]])):
            for step in ("Proposed", "Passed", "Tested", "Won"):
                counts[name + step] = sum(t[step] for t in selected)
    return dict(generation=generation, **counts,
                **accounting_metrics(sample, previous_local, organic_patches, previous_density),
                **biomass_metrics(sample),
                pathways=pathways, pigments=pigments, patchGains=rises, patchLosses=falls), ids


def diagnose(rows):
    findings = []
    peak = 0
    last_split = 0
    crashes = 0
    recoveries = 0
    baseline = None
    for i, row in enumerate(rows):
        peak = max(peak, row["richness"])
        if row["splits"]:
            last_split = i
        if i and baseline is None and row["population"] <= rows[i-1]["population"] / 2:
            baseline = rows[i-1]["population"]
            crashes += 1
        if baseline and row["population"] >= baseline:
            recoveries += 1
            baseline = None
    final = rows[-1]
    # The unedited starter is a control. Loss later in the arms race is expected.
    first_zero = next((r["generation"] for r in rows if r.get("playerPopulation") == 0), None)
    if first_zero is not None and first_zero <= 3:
        findings.append("Player absent by the generation 3 intervention point")
    if crashes > recoveries:
        findings.append("Population has not recovered from a single-step drop of at least 50%")
    if peak >= 5 and final["richness"] <= peak / 2:
        findings.append("Final richness at most half its peak")
    if final["richness"] >= 2 and final["dominance"] >= 0.8:
        findings.append("One species holds at least 80% of final population")
    if final["generation"] - last_split >= 25:
        findings.append("No recorded split in the last 25 generations")
    if any(row.get("biomassErrors") for row in rows):
        findings.append("Cell counts, biomass or adult group estimates disagree")
    if any(row["mismatches"] for row in rows):
        findings.append("Patch totals differ from global populations")
    for name in ("Glucose", "Iron", "Hydrogensulfide"):
        if rows[0][name] > 0 and final[name] < rows[0][name] * 0.1:
            findings.append(f"{name} availability below 10% of initial mean")
    checks = {k: sum(row[k] for row in rows) for k in accounting_metrics({})}
    checks["peakResidents"] = max(row["peakResidents"] for row in rows)
    if checks["organicErrors"]:
        findings.append("Organic matter does not balance with accepted local cohorts")
    if 0 < checks["organicSteps"] < len(rows) - 1:
        findings.append("Incomplete organic matter observations")
    if checks["predationErrors"]:
        findings.append("Predator awards and prey mortality disagree")
    if checks["accessErrors"]:
        findings.append("Food awards or processing limits exceed accessible energy")
    if checks["resourceErrors"]:
        findings.append("Energy awards and chemical withdrawals disagree")
    if checks["competitionErrors"]:
        findings.append("Resource shares disagree with cohort sizes or performance")
    if checks["demographicErrors"]:
        findings.append("Starting populations, founder transfers or population changes disagree")
    if checks["overdrawn"] or checks["energyErrors"] or checks["populationErrors"]:
        findings.append("Population or energy accounting failed")
    return dict(accounting=checks, playerFirstZero=first_zero, peakRichness=peak, crashes=crashes,
                recoveries=recoveries, flags=findings,
                appearances=sum(r["appearances"] for r in rows), losses=sum(r["losses"] for r in rows),
                splits=sum(r["splits"] for r in rows), mutations=sum(r["mutations"] for r in rows),
                runSeconds=sum(r["seconds"] for r in rows), peakMiB=max(r["heapMiB"] for r in rows))


def exposure_share(folder):
    """Calibration matrices before density version 3 exposed one quarter of the census."""
    marker = folder / "density.version"
    return 1 if marker.is_file() and marker.read_text(encoding="utf-8").strip() == "3" else 0.25


def hunt_trials(folder, seed):
    """Audit the two handling curves and two energy yields at each frozen starting census."""
    continuous = (folder / "density.version").is_file()
    rows = json.loads((folder / "hunts.json").read_text(encoding="utf-8"))
    share = exposure_share(folder)
    seen = set()
    catches = {}
    for row in rows:
        key = tuple(row[k] for k in ("Volume", "Prey", "Hunters", "Linear"))
        treatment = (*key, row["Yield"])
        if (row["Seed"] != seed or treatment in seen or row["Yield"] not in (0.32, 0.96) or
                row["Volume"] not in (2, 5, 8) or row["Prey"] not in (100, 1000, 10000, 30000) or
                row["Hunters"] not in (10, 100, 1000) or not isinstance(row["Linear"], bool) or
                row["Killed"] != catches.setdefault(key, row["Killed"]) or
                not 0 <= row["Killed"] <= row["Prey"] * share or not 0 <= row["Energy"] <= row["Limit"] * 1.00001 or
                not math.isclose(row["Energy"], row["Killed"] * row["Yield"], rel_tol=1e-5) or
                row["Cost"] <= 0 or not valid_capacity(row["Capacity"], row["Energy"] / row["Cost"], continuous)):
            raise ValueError(f"Invalid hunter trial in {folder}")
        seen.add(treatment)
    if len(seen) != 144 or len(catches) != 72:
        raise ValueError(f"Incomplete hunter matrix in {folder}")
    return rows


def specialist_trials(folder, seed):
    """Check each diet at fixed hunter density and matched pursuit levels."""
    continuous = (folder / "density.version").is_file()
    rows = json.loads((folder / "specialists.json").read_text(encoding="utf-8"))
    share = exposure_share(folder)
    seen = set()
    for row in rows:
        key = tuple(row[k] for k in ("Form", "Volume", "Prey", "Stock", "Aggression"))
        form, volume, population, stock, aggression = key
        blocked = form == "Chain" and volume == 2
        if (key in seen or row["Seed"] != seed or row["Hunters"] != 100 or volume not in (2, 5, 8) or
                stock not in (0.01, 6) or population not in (100, 1000, 10000, 30000) or
                aggression not in (100, 250, 400) or form not in ("Single", "Chain") or
                not 0 <= row["Killed"] <= (0 if blocked else population * share) or row["Glucose"] < 0 or
                not math.isclose(row["Food"], row["Biomass"] * 0.96 * row["Killed"], rel_tol=1e-5) or
                row["Cost"] <= 0 or
                not valid_capacity(row["Capacity"], (row["Glucose"] + row["Food"]) / row["Cost"], continuous)):
            raise ValueError(f"Invalid specialist trial in {folder}")
        seen.add(key)
    if len(seen) != 144:
        raise ValueError(f"Incomplete specialist matrix in {folder}")
    return rows


def withdrawal_trials(folder, seed, specialists):
    """Both arms must start from the same fed cohort. The prey supply is replenished."""
    continuous = (folder / "density.version").is_file()
    rows = json.loads((folder / "withdrawal.json").read_text(encoding="utf-8"))
    share = exposure_share(folder)
    keys = ("Volume", "Form", "Prey", "Aggression")
    fed = {tuple(t[k] for k in keys): t for t in specialists if t["Stock"] == 6}
    traces = {}
    for row in rows:
        key = tuple(row[k] for k in keys)
        trial = fed.get(key)
        if trial is None or not isinstance(row["Withdraw"], bool):
            raise ValueError(f"Unknown diet in {folder}")
        history = traces.setdefault((*key, row["Withdraw"]), [])
        opening = history[-1]["Selected"] if history else selected_cells(trial["Hunters"], trial["Capacity"], 0, continuous)
        killed, food, glucose, cost, capacity = (row[k] for k in ("Killed", "Food", "Glucose", "Cost", "Capacity"))
        blocked = row["Form"] == "Chain" and row["Volume"] == 2
        if (row["Seed"] != seed or row["Round"] != len(history) + 1 or row["Opening"] != opening or
                not 0 <= killed <= (0 if blocked or not opening else row["Prey"] * share) or
                not math.isclose(food, trial["Biomass"] * 0.96 * killed, rel_tol=1e-5) or
                glucose < 0 or (glucose and (row["Withdraw"] or not opening)) or cost <= 0 or capacity < 0 or
                not valid_capacity(capacity, (food + glucose) / cost, continuous) or
                not math.isclose(row["Selected"], selected_cells(opening, capacity, 0, continuous))):
            raise ValueError(f"Invalid withdrawal sequence in {folder}")
        history.append(row)
    if len(traces) != 144 or any(len(trace) != 8 for trace in traces.values()):
        raise ValueError(f"Incomplete withdrawal matrix in {folder}")
    return rows


def recovery_trials(folder, seed):
    """Validate the complete shortage matrix and the continuity of every local census."""
    continuous = (folder / "density.version").is_file()
    rows = json.loads((folder / "recovery.json").read_text(encoding="utf-8"))
    share = exposure_share(folder)
    traces = {}
    for row in rows:
        key = tuple(row[k] for k in ("Initial", "Size", "Competitors", "Grazers", "Shortage"))
        initial, size, competitors, grazers, shortage = key
        history = traces.setdefault(key, [])
        step = row["Round"]
        opening = history[-1]["Selected"] if history else initial
        killed, capacity, cost, energy = (row[k] for k in ("Killed", "Capacity", "Cost", "Energy"))
        if (row["Seed"] != seed or initial not in (100, 1000) or size not in (1, 3) or
                competitors not in (0, 1000) or grazers not in (0, 1000) or shortage not in (0, 2, 4, 6) or
                step != len(history) + 1 or row["Stock"] != (0.01 if step <= shortage else 1) or
                row["Opening"] != opening or
                not 0 <= killed <= ((opening * share if continuous else opening // 4) if grazers and size == 1 else 0) or
                cost <= 0 or energy < 0 or (not opening and energy) or capacity < 0 or
                not valid_capacity(capacity, energy / cost, continuous) or
                not math.isclose(row["Selected"], selected_cells(opening, capacity, killed, continuous))):
            raise ValueError(f"Invalid recovery sequence in {folder}")
        history.append(row)
    if len(traces) != 64 or any(len(trace) != key[-1] + 6 for key, trace in traces.items()):
        raise ValueError(f"Incomplete recovery matrix in {folder}")
    return rows


def invasion_trials(folder, seed, fixed_transport):
    """Check both evolving populations and the stock carried across rounds of each reciprocal invasion."""
    continuous = (folder / "density.version").is_file()
    rows = json.loads((folder / "invasions.json").read_text(encoding="utf-8"))
    # Earlier reports recorded either one fixed share or three experimental variants.
    allocations = (10, 20, 30)
    if fixed_transport:
        allocations = (20,) if rows and "Transport" in rows[0] else (None,)
    traces = {}
    for row in rows:
        key = row.get("Transport"), row["Supply"], row["Renewal"], row["Rare"]
        transport, supply, renewal, rare = key
        history = traces.setdefault(key, [])
        stock = supply
        opening, resident = (25, 1000) if rare else (1000, 25)
        if history:
            last = history[-1]
            opening, resident = last["Selected"], last["OtherSelected"]
            remaining = last["Stock"] - last["Consumed"]
            stock = remaining + (supply - remaining) * renewal / 100
        if (row["Seed"] != seed or transport not in allocations or supply not in (0.25, 1, 6) or
                renewal not in (0, 8, 100) or not isinstance(rare, bool) or row["Round"] != len(history) + 1 or
                not math.isclose(row["Stock"], stock, rel_tol=1e-5) or not 0 <= row["Consumed"] <= row["Stock"] or
                row["Opening"] != opening or row["Resident"] != resident or
                not 0 <= row["Energy"] + row["Other"] <= row["Available"] * 1.00001):
            raise ValueError(f"Invalid invasion supply or census in {folder}")
        for count, amount, cost, capacity, result in (
                (opening, row["Energy"], row["Cost"], row["Capacity"], row["Selected"]),
                (resident, row["Other"], row["OtherCost"], row["OtherCapacity"], row["OtherSelected"])):
            if (cost <= 0 or amount < 0 or (not count and amount) or capacity < 0 or
                    not valid_capacity(capacity, amount / cost, continuous) or
                    not math.isclose(result, selected_cells(count, capacity, 0, continuous))):
                raise ValueError(f"Invalid invasion selection in {folder}")
        history.append(row)
    if len(traces) != 18 * len(allocations) or any(len(trace) != 12 for trace in traces.values()):
        raise ValueError(f"Incomplete invasion matrix in {folder}")
    return rows


UPTAKE_ARMS = ("Closed", "Producer", "Shutdown", "Retained", "Gradual", "Abrupt")


DECOMPOSITION_ARMS = ("Pulse", "Snow", "SnowShutdown", "Soluble", "Exudate")


def uptake_trials(folder, seed, decomposition=False):
    """Validate closed, subsidised and glucose-dependent histories including post-extinction rounds."""
    continuous = (folder / "density.version").is_file()
    filename = "decomposition.json" if decomposition else "uptake.json"
    raw = json.loads((folder / filename).read_text(encoding="utf-8"))
    arms = DECOMPOSITION_ARMS if decomposition else UPTAKE_ARMS
    shares = (0, 5, 10) if decomposition else (0, 5, 10, 15)
    initial = {"Closed": (5000, 0), "Pulse": (0, 5000), "Snow": (0, 600), "SnowShutdown": (0, 600),
               "Exudate": (0, 0)}
    patch = raw[0]["Balance"]["Patch"] if raw else 0
    sites = [dict(ID=patch, Region=0, Top=0, Bottom=200, Adjacent=[])]
    trajectories = {}
    for row in raw:
        name, share, mixed, step = (row[k] for k in ("Treatment", "Share", "Mixed", "Round"))
        key = name, share, mixed
        last, count, rival, stock = trajectories.get(key, (0, 100, 100 if mixed else 0, initial.get(name, (600, 0))))
        if (name not in arms or share not in shares or not isinstance(mixed, bool) or
                row["Seed"] != seed or step != last + 1 or step > 24):
            raise ValueError(f"Invalid DOM history in {folder}")
        glucose = 1 if name == "Retained" or (name == "Abrupt" and step <= 4) else 0
        if name == "Gradual":
            glucose = min(1, max(0, (8 - step) / 4))
        subsidy = 0 if name == "Closed" or (name == "Shutdown" and step > 8) else 320
        snow = 320 if name == "Snow" or (name == "SnowShutdown" and step <= 8) else 0
        particles = exuded = hydrolysed = 0
        if decomposition:
            subsidy = 320 if name == "Soluble" else 0
            particles = row["ParticleFood"]
            hydrolysed = row["Balance"]["Activity"]["Hydrolysed"]
            exuded = row["Primary"] * EXUDATION / ((1 - EXUDATION) * 0.96)
            if (row["Snow"] != snow or (name == "Exudate") != (exuded > 0) or
                    (particles and (not count or not share)) or
                    not math.isclose(particles, hydrolysed * PARTICLE_YIELD, rel_tol=1e-6, abs_tol=1e-8)):
                raise ValueError(f"Incorrect particle use in {folder}")
        if row["Input"] != subsidy or row["Glucose"] != glucose:
            raise ValueError(f"Incorrect carbon supply in {folder}")
        entry = {k: v for k, v in row.items() if k not in ("Focal", "Rival", "Balance")}
        balance = row["Balance"]
        for label, expected, investment in (("Focal", count, 5 if decomposition else share), ("Rival", rival, 5)):
            cell = row[label]
            food, sugar = cell["Organic"], cell["Glucose"]
            if (cell["Opening"] != expected or not 0 <= food or not 0 <= sugar or
                    (not glucose and sugar) or (not investment and food) or (not expected and food + sugar) or
                    cell["Cost"] <= 0 or not balanced_flux(cell["Release"], ORGANIC_RATES, expected,
                                                          cell["Capacity"], 0, cell["Selected"], continuous)):
                raise ValueError(f"Invalid consumer in {folder}")
            supported = (food + sugar + (particles if label == "Focal" else 0)) / cell["Cost"]
            if not valid_capacity(cell["Capacity"], supported, continuous):
                raise ValueError(f"Invalid organic capacity in {folder}")
            entry.update({label + k: v for k, v in cell.items() if k != "Release"})
        focal, other = row["Focal"], row["Rival"]
        consumed = balance["Consumed"]
        if (not 0 <= consumed <= DOM_FRACTION * stock[0] or
                not math.isclose(consumed * DOM_YIELD, focal["Organic"] + other["Organic"],
                                 rel_tol=1e-6, abs_tol=1e-8)):
            raise ValueError(f"Invalid stock debit in {folder}")
        release = (subsidy + focal["Release"]["Dissolved"] + other["Release"]["Dissolved"],
                   snow + focal["Release"]["Particulate"] + other["Release"]["Particulate"])
        checked = reservoir_rows(sites, {patch: stock}, {patch: release}, RESERVOIR_RATES, [balance],
                                 {patch: consumed}, {patch: hydrolysed}, {patch: exuded})[patch]
        trajectories[key] = step, focal["Selected"], other["Selected"], stock_pair(balance["Closing"])
        yield dict(**entry, **checked)
    if len(trajectories) != len(arms) * len(shares) * 2 or any(t[0] != 24 for t in trajectories.values()):
        raise ValueError(f"Incomplete DOM histories in {folder}")


def calibration_report(output, config):
    """Report independent competitions. Each world has one atomic trial matrix."""
    trials = []
    hunts = []
    specialists = []
    recovery = []
    diets = []
    invasions = []
    organic = []
    uptake = []
    has_uptake = any(output.glob("world-*/uptake.json"))
    decomposition = []
    has_decomposition = any(output.glob("world-*/decomposition.json"))
    columns = []
    has_columns = any(output.glob("world-*/columns.json"))
    has_organic = has_columns or any(output.glob("world-*/organic.json"))
    reciprocal = any(output.glob("world-*/invasions.json"))
    # Older complete matrices predate both longitudinal controls. Once one is present,
    # every completed world must contain both, including after a pause or restart.
    longitudinal = any(output.glob("world-*/withdrawal.json")) or any(output.glob("world-*/recovery.json"))
    complete = 0
    for index in range(config["worlds"]):
        folder = output / f"world-{index+1:04}"
        if progress(folder) != config["generations"]:
            continue
        rows = json.loads((folder / "trials.json").read_text(encoding="utf-8"))
        share = exposure_share(folder)
        seen = set()
        for row in rows:
            key = tuple(row[k] for k in ("Axis", "Variant", "Glucose", "Iron", "Opening", "Grazer"))
            key += (row.get("Density", 0),)
            if key in seen or row["Seed"] != config["seed"] + index:
                raise ValueError(f"Invalid or duplicate trial in {folder}")
            seen.add(key)
            trial = {k: value for k, value in row.items() if k not in ("Test", "Control")}
            for side in ("Test", "Control"):
                trial.update({side + k: v for k, v in row[side].items()})
                if not 0 <= row[side]["Energy"] <= row[side]["Limit"] * 1.00001:
                    raise ValueError(f"Invalid uptake in {folder}")
            if "GrazerEnergy" in row:
                mass = 0
                for side in ("Test", "Control"):
                    lost = row[side + "Loss"]
                    opening = row.get(side + "Opening", row["Opening"])
                    if not 0 <= row[side]["Killed"] <= min(lost, opening * share):
                        raise ValueError(f"Invalid prey loss in {folder}")
                    if lost and (not row["Grazer"] or row[side]["Refuge"]):
                        raise ValueError(f"Inaccessible prey consumed in {folder}")
                    mass += lost * row[side]["Biomass"]
                if not math.isclose(row["GrazerEnergy"], mass * row.get("YieldPerBiomass", 0.32), rel_tol=1e-5):
                    raise ValueError(f"Catch energy mismatch in {folder}")
            award = row["Test"]["Energy"] + row["Control"]["Energy"]
            if not 0 <= award <= row["Available"] * 1.00001:
                raise ValueError(f"Budget exceeded in {folder}")
            if row["Axis"] == "Supply" and (row["Test"] != row["Control"] or row["Final"] != row["ControlFinal"]):
                raise ValueError(f"Identical strains diverged in {folder}")
            trial["Used"] = ratio(award, row["Available"])
            trial["Share"] = ratio(row["Final"], row["Final"] + row["ControlFinal"])
            # Compare proportional growth when the two strains start with equal total volume.
            multiplier = row.get("TestOpening", row["Opening"]) / row["Opening"]
            trial["GrowthShare"] = ratio(row["Final"], row["Final"] + row["ControlFinal"] * multiplier)
            trials.append(trial)
        if rows and "YieldPerBiomass" in rows[0]:
            hunts.extend(hunt_trials(folder, config["seed"] + index))
        if any(row["Axis"] == "Small" for row in rows):
            matrix = specialist_trials(folder, config["seed"] + index)
            specialists.extend(matrix)
            if longitudinal:
                diets.extend(withdrawal_trials(folder, config["seed"] + index, matrix))
                observed = recovery_trials(folder, config["seed"] + index)
                recovery.extend(observed)
                if has_organic:
                    material = organic_trials(folder, observed)
                    organic.extend(material)
                    if has_columns:
                        columns.extend(column_trials(folder, observed, material))
        if has_uptake:
            uptake.extend(uptake_trials(folder, config["seed"] + index))
        if has_decomposition:
            decomposition.extend(uptake_trials(folder, config["seed"] + index, True))
        if reciprocal:
            # Older calibrations varied the protein share in both competition and invasion trials.
            fixed_transport = not any(row["Axis"] == "Transport" for row in rows)
            invasions.extend(invasion_trials(folder, config["seed"] + index, fixed_transport))
        if not rows:
            raise ValueError(f"No calibration trials in {folder}")
        complete += 1

    for name, records in (("trials", trials), ("hunts", hunts), ("specialists", specialists),
                          ("recovery", recovery), ("withdrawal", diets), ("invasions", invasions),
                          ("organic", organic), ("columns", columns), ("uptake", uptake),
                          ("decomposition", decomposition)):
        if records:
            buffer = io.StringIO()
            writer = csv.DictWriter(buffer, fieldnames=records[0], lineterminator="\n")
            writer.writeheader()
            writer.writerows(records)
            publish(output / f"{name}.csv", buffer.getvalue())
    endings = [r for r in diets if r["Round"] == 8]
    finals = [r for r in recovery if r["Round"] == r["Shortage"] + 6]
    totals = dict(complete=complete, expected=config["worlds"], rounds=config["generations"], trials=len(trials),
                  hunts=len(hunts), specialists=len(specialists), trajectories=len(finals), diets=len(endings))
    text = [f"THRIVE   Calibration   {complete}/{config['worlds']} complete   {len(trials)} paired trials",
            f"{config['generations']} selection rounds per pair. All densities in cells per microlitre.",
            "Wins compare relative growth. Matched starts with equal total volume. Supply pairs are identical.",
            "Breadth uses equal total investment split evenly in the reference."]
    if trials and "GrazerEnergy" in trials[0]:
        text.append("Grazers hunt at a fixed density. Losses count all rounds.")
    else:
        text.append("Grazers affect avoidance only.")
    if specialists:
        text.append(f"{len(specialists)} trials with glucose and prey at three levels of hunting effort.")
    if endings:
        for withdraw in (False, True):
            arm = [r for r in endings if r["Withdraw"] == withdraw]
            surviving = sum(r["Selected"] > 0 for r in arm)
            stable = sum(r["Selected"] >= r["Opening"] > 0 for r in arm)
            label = "Glucose withdrawn" if withdraw else "Glucose retained"
            text.append(f"{label}   {surviving}/{len(arm)} survive   {stable} stable or growing in round eight")
    uptake_summary = []
    if uptake:
        totals["uptakeRounds"] = len(uptake)
        text.append(f"{len(uptake)} DOM uptake rounds. Mean final focal cells/µL at 0, 5, 10 and 15% allocation.")
        for name in UPTAKE_ARMS:
            for mixed in (False, True):
                arm = [r for r in uptake if r["Treatment"] == name and r["Mixed"] == mixed and r["Round"] == 24]
                final = [statistics.fmean(r["FocalSelected"] for r in arm if r["Share"] == share)
                         for share in (0, 5, 10, 15)]
                uptake_summary.append(dict(name=name, mixed=mixed, final=final))
                text.append(f"{name:10} {'mixed' if mixed else 'alone':6} " + "  ".join(f"{n:.1f}" for n in final))
    particle_summary = []
    if decomposition:
        totals["decompositionRounds"] = len(decomposition)
        text.append(f"{len(decomposition)} particle and producer rounds. Mean final cells/µL at 0, 5 and 10% enzymes.")
        for name in DECOMPOSITION_ARMS:
            for mixed in (False, True):
                arm = [r for r in decomposition if r["Treatment"] == name and r["Mixed"] == mixed and r["Round"] == 24]
                final = [statistics.fmean(r["FocalSelected"] for r in arm if r["Share"] == level)
                         for level in (0, 5, 10)]
                rivals = [statistics.fmean(r["RivalSelected"] for r in arm if r["Share"] == level)
                          for level in (0, 5, 10)]
                particle_summary.append(dict(name=name, mixed=mixed, final=final, rivals=rivals))
                text.append(f"{name:12} {'mixed' if mixed else 'alone':6} " + "  ".join(f"{n:.2f}" for n in final))
    column_summary = []
    if columns:
        totals["columnObservations"] = len(columns)
        text.append(f"{len(columns)} verified water column balances. Mean closing stock per layer follows.")
        for name in COLUMN_TREATMENTS:
            layers = [statistics.fmean(r["ClosingDOM"] + r["ClosingPOM"] for r in columns
                                       if r["Treatment"] == name and r["patch"] == layer) for layer in range(3)]
            column_summary.append(dict(name=name, layers=layers))
            text.append(f"{name:16} surface {layers[0]:.4g}   middle {layers[1]:.4g}   deep {layers[2]:.4g}")
    matter_summary = []
    if organic:
        totals["organicRounds"] = len(organic)
        text.append(f"{len(organic)} organic observations over matched recovery histories.")
        for name in ORGANIC_TREATMENTS:
            arm = [r for r in organic if r["Treatment"] == name]
            dom = statistics.fmean(r["Dissolved"] for r in arm)
            pom = statistics.fmean(r["Particulate"] for r in arm)
            text.append(f"{name:16} mean release per round   dissolved {dom:.4g}   particulate {pom:.4g}")
            matter_summary.append(dict(name=name, dissolved=dom, particulate=pom))
    if invasions:
        totals["invasions"] = len(invasions) // 12
        text.append(f"{totals['invasions']} reciprocal invasions. Both densities respond over 12 rounds.")
        for transport in dict.fromkeys(r.get("Transport") for r in invasions):
            group = [r for r in invasions if r["Round"] == 12 and r["Rare"] and r.get("Transport") == transport]
            live = sum(r["Selected"] > 0 for r in group)
            grew = sum(r["Selected"] > 25 for r in group)
            label = "Rare strain" if transport is None else f"Rare {transport}% transport"
            text.append(f"{label}   {live}/{len(group)} survive   {grew} above starting density")
    if finals:
        text.append(f"{len(finals)} recovery trials including continuous supply controls.")
        for duration in (0, 2, 4, 6):
            group = [r for r in finals if r["Shortage"] == duration]
            survivors = sum(r["Selected"] > 0 for r in group)
            restored = sum(r["Selected"] >= r["Initial"] for r in group)
            text.append(f"Shortage {duration}   {survivors}/{len(group)} survive   {restored} reach starting density")
    if hunts:
        text.append(f"{len(hunts)} one-step prey-only trials. Hunters covering the opening census")
        for linear in (True, False):
            for value in (0.32, 0.96):
                group = [t for t in hunts if t["Linear"] == linear and t["Yield"] == value]
                supported = sum(t["Capacity"] >= t["Hunters"] for t in group)
                text.append(f"{'Linear' if linear else 'Surface'}  yield {value}   {supported}/{len(group)}")
    for axis in sorted({t["Axis"] for t in trials}):
        group = [t for t in trials if t["Axis"] == axis]
        wins = sum(t["GrowthShare"] > 0.5 for t in group)
        losses = sum(t["GrowthShare"] < 0.5 and t["ControlFinal"] > 0 for t in group)
        text.append(f"{axis:12} {wins} wins   {losses} losses   {len(group)-wins-losses} ties")
    publish(output / "summary.json", json.dumps(totals, indent=2))
    publish(output / "report.txt", "\n".join(text) + "\n")
    template = Path(__file__).with_name("evolution_calibration.html").read_text(encoding="utf-8")
    data = json.dumps(dict(**totals, rows=[dict(t, Seed=str(t["Seed"])) for t in trials],
                           specialistsData=[dict(t, Seed=str(t["Seed"])) for t in specialists],
                           recovery=[dict(t, Seed=str(t["Seed"])) for t in recovery],
                           invasionData=[dict(t, Seed=str(t["Seed"])) for t in invasions],
                           matter=matter_summary, columns=column_summary, uptake=uptake_summary,
                           particles=particle_summary,
                           endings=[dict(t, Seed=str(t["Seed"])) for t in endings],
                           hunters=[dict(t, Seed=str(t["Seed"])) for t in hunts]),
                      separators=(",", ":")).replace("<", "\\u003c")
    publish(output / "dashboard.html", template.replace("/*DATA*/", data))
    print("\n".join(text))


def habitat_metrics(sample):
    """Compare equal samples with equal-area open-ocean columns, without resizing any simulated stocks."""
    reservoir = sample.get("Reservoir")
    if not reservoir:
        return {}, []
    sites = {s["ID"]: s for s in reservoir["Sites"]}
    microbes = {s["ID"] for s in sample["Species"]}
    sources = ("Temperature", "Sunlight", "Hydrogensulfide", "Hydrogen", "Iron", "Glucose", "Radiation",
               "DOM", "POM", "Prey")
    awards = {i: dict.fromkeys(sources + ("Other",), 0.0) for i in sites}
    for b in (sample.get("Accounting") or {}).get("Budgets", []):
        key = "Prey" if b["IsPrey"] else b["Compound"]
        awards[b["Patch"]][key if key in sources else "Other"] += b["Allocated"]

    departures, arrivals = dict.fromkeys(sites, 0.0), dict.fromkeys(sites, 0.0)
    for transfer in (sample.get("Accounting") or {}).get("DensityTransfers", []):
        sent, received = transfer["Departed"], transfer["Arrived"]
        if not 0 <= received <= sent or not math.isfinite(sent):
            raise ValueError("Invalid migrant density")
        departures[transfer["From"]] += sent
        arrivals[transfer["To"]] += received

    rows = []
    for patch in sample["Patches"]:
        i = patch["ID"]
        site = sites[i]
        cells = local_density(patch, microbes)
        support = patch.get("Support", {})
        target = support["Density"] if support.get("Assessed") else None
        selected = cells + departures[i] - arrivals[i] if "Density" in patch else None
        if selected is not None and selected < -1e-8:
            raise ValueError("Arrivals exceed observed density")
        # Vents and caves can overlap a water layer in depth. Only the open column has
        # a defined thickness and a plausible common footprint per horizontal region.
        thickness = 0
        if patch["Biome"] in WATER_COLUMN and site["Top"] >= 0:
            thickness = max(0, site["Bottom"] - site["Top"])
        rows.append(dict(seed=sample["Seed"], generation=sample["Generation"], patch=i, region=site["Region"],
                         biome=patch["Biome"], top=site["Top"], bottom=site["Bottom"], columnWeight=thickness,
                         cellsPerMicrolitre=cells, supportedCellsPerMicrolitre=target,
                         beforeMigration=max(0, selected) if selected is not None else None,
                         arrived=arrivals[i], departed=departures[i],
                         densityGap=cells - target if target is not None else None,
                         awarded=math.fsum(awards[i].values()), **awards[i]))
    metrics = {}
    depth = sum(r["columnWeight"] for r in rows)
    if depth:
        metrics["columnDensity"] = sum(r["cellsPerMicrolitre"] * r["columnWeight"] for r in rows) / depth
        metrics["columnEnergy"] = math.fsum(r["awarded"] * r["columnWeight"] for r in rows) / depth
    vents = [r for r in rows if r["biome"] == "Vents"]
    if vents:
        metrics["ventDensity"] = statistics.fmean(r["cellsPerMicrolitre"] for r in vents)
    metrics["heatEnergy"] = math.fsum(r["Temperature"] for r in rows)
    return metrics, rows


def phototrophy_rows(sample):
    """Keep hypothetical support, niche competition and committed founder outcomes separate."""
    for trial in (sample.get("Accounting") or {}).get("PhototrophyTrials", []):
        trace = trial.get("Competition")
        if not trace:
            continue
        pressures = trace.get("Pressures") or []
        losses = [p for p in pressures if p["Margin"] is not None and p["Margin"] < 0]
        worst = min(losses, key=lambda p: p["Margin"]) if losses else None
        margins = [p["Margin"] for p in pressures]
        compared = trace["Contest"] in ("Lost", "Displaced") and margins and None not in margins
        yield dict(seed=sample["Seed"], generation=sample["Generation"], patch=trial["Patch"],
                   parent=trial["Parent"], population=trace["ParentPopulation"],
                   parentPump=trace["ParentPump"], pump=trial["Pump"], parentRedox=trace["ParentRedox"],
                   redox=trace["CandidateRedox"], fixation=trial["Fixation"], contest=trace["Contest"],
                   competitor=trace["Competitor"], margin=math.fsum(margins) if compared else None,
                   largestPenalty=worst["Pressure"] if worst else None, target=trial["Target"], won=trial["Won"],
                   decision=trial["MinorityDecision"], retry=trial.get("RetryDecision"),
                   finalDecision=trial.get("FinalDecision"),
                   trialSize=trial["TrialSize"], supported=trial["Supported"],
                   trialEnergy=trace["Energy"], trialCost=trace["UnitCost"], trialDOM=trace["Dissolved"],
                   trialParticles=trace["Particulate"], estimate=trial["Estimate"], opening=trial["Opening"],
                   capacity=trial["Capacity"], closing=trial["Closing"])


def modifier_report(folder, seed, last, units=None):
    """Stream the full history to disk. Only the latest observations go into the interactive dashboard."""
    path = folder / "modifiers.csv"
    temporary = path.with_suffix(f".csv.{os.getpid()}.tmp")
    with (temporary.open("w", encoding="utf-8", newline="") as stream,
          evolution_units.reaction_rates(folder, units) as record):
        writer = csv.writer(stream, lineterminator="\n")
        writer.writerow(["seed", "generation", "patch", "biome", "species", "cellSpeed", "specialisation",
                         "reactionIndex", "reaction", "rate", "speed", "sourceIndex", "system", "baseRate",
                         "expressedRate", "effect", "target", "operation", "compound", "input", "reference", "value"])
        for generation in range(last + 1):
            with gzip.open(folder / "modifiers" / f"{generation:06}.json.gz") as source:
                sample = json.load(source)
            if sample["Seed"] != seed or sample["Generation"] != generation:
                raise ValueError(f"Unexpected modifier seed or generation in {folder} at {generation}")
            for resident in sample["Residents"]:
                cell = [seed, generation, resident["Patch"], resident["Biome"], resident["Species"],
                        resident["CellSpeed"], resident["Specialisation"]]

                def effects(prefix, entries):
                    for e in entries:
                        definition = sample["Definitions"][e["ID"]]
                        writer.writerow([*prefix, e["ID"], definition["Target"], definition["Operation"],
                                         e["Compound"], e["Input"], e["Requirement"], e["Value"]])

                effects(cell + [None] * 8, resident["CellEffects"])
                for i, reaction in enumerate(resident["Reactions"]):
                    if record:
                        record(seed, generation, resident, i, reaction)
                    process = cell + [i, reaction["InternalName"], reaction["Rate"], reaction["Speed"]]
                    effects(process + [None] * 4, reaction["Effects"])
                    for j, system in enumerate(reaction["Sources"]):
                        effects(process + [j, system["InternalName"], system["BaseRate"], system["Rate"]],
                                system.get("Effects", []))
    temporary.replace(path)
    return sample


def report(output, config):
    if config["scenario"] == "Calibration":
        return calibration_report(output, config)

    physical = {}
    worlds = []
    for i in range(config["worlds"]):
        folder = output / f"world-{i+1:04}"
        seed = config["seed"] + i
        rows, previous, lines, last_resources = [], set(), {}, {}
        units = None
        cell_buffer = io.StringIO()
        cell_writer = None
        previous_local = None
        previous_density = None
        habitat_buffer = io.StringIO()
        habitat_writer = None
        mineral_buffer = io.StringIO()
        mineral_writer = None
        nutrient_buffer = io.StringIO()
        nutrient_writer = None
        phosphorus = PhosphorusLedger(NUTRIENT_QUOTAS["P"])
        phosphorus_buffer = io.StringIO()
        phosphorus_writer = None
        turnover_buffer = io.StringIO()
        turnover_writer = None
        initial_water = {}
        planet_buffer = io.StringIO()
        planet_writer = None
        previous_water = None
        reservoir_buffer = io.StringIO()
        reservoir_writer = None
        previous_stock = None
        organic_buffer = io.StringIO()
        organic_writer = None
        phototrophy_buffer = io.StringIO()
        phototrophy_writer = None
        history = folder / "resumes.txt"
        resumes = [int(n) for n in history.read_text().splitlines()] if history.exists() else []
        for generation in range(progress(folder) + 1):
            with gzip.open(folder / f"{generation:06}.json.gz") as stream:
                sample = json.load(stream)
            if sample["Seed"] != seed or sample["Generation"] != generation:
                raise ValueError(f"Unexpected seed or generation in {folder} at {generation}")
            if generation and "preyRecovery" in config and (
                    sample["Accounting"].get("PreyRecovery") != config["preyRecovery"].capitalize()):
                raise ValueError(f"Unexpected prey recovery in {folder} at {generation}")
            if generation and "corpseClouds" in config and (
                    sample["Accounting"].get("CorpseClouds") != config["corpseClouds"]):
                raise ValueError(f"Unexpected corpse recovery in {folder} at {generation}")
            if generation and "metabolicInjector" in config and (
                    sample["Accounting"].get("MetabolicInjector") != config["metabolicInjector"]):
                raise ValueError(f"Unexpected injector pricing in {folder} at {generation}")
            if generation and "carbohydrateReserves" in config and (
                    sample["Accounting"].get("CarbohydrateReserves") != config["carbohydrateReserves"]):
                raise ValueError(f"Unexpected reserve treatment in {folder} at {generation}")
            if generation == 0:
                initial_water = {p["ID"]: p for p in sample["Patches"]}
                units = sample.get("PhysicalUnits")
                if units:
                    publish(folder / "reaction_units.csv", evolution_units.table(evolution_units.reference_terms(units)))
                    publish(folder / "compound_units.csv", evolution_units.table(evolution_units.compound_rows(units)))
                    molecular = evolution_units.table(evolution_units.molecular_terms(units))
                    if molecular:
                        publish(folder / "stoichiometry.csv", molecular)
            for entry in phototrophy_rows(sample):
                if phototrophy_writer is None:
                    phototrophy_writer = csv.DictWriter(phototrophy_buffer, fieldnames=entry, lineterminator="\n")
                    phototrophy_writer.writeheader()
                phototrophy_writer.writerow(entry)
            patches = {}
            row, previous = summarise(sample, previous, lines, last_resources, previous_local, patches,
                                      previous_density)
            geography, habitats = habitat_metrics(sample)
            row.update(geography)
            for entry in habitats:
                if habitat_writer is None:
                    habitat_writer = csv.DictWriter(habitat_buffer, fieldnames=entry, lineterminator="\n")
                    habitat_writer.writeheader()
                habitat_writer.writerow(entry)
            minerals, balances = mineral_metrics(sample)
            row.update(minerals)
            if units:
                residents = list(evolution_units.cell_rows(sample, balances, units))
                for entry in residents:
                    if cell_writer is None:
                        cell_writer = csv.DictWriter(cell_buffer, fieldnames=entry, lineterminator="\n")
                        cell_writer.writeheader()
                    cell_writer.writerow(entry)
            for entry in balances:
                if mineral_writer is None:
                    mineral_writer = csv.DictWriter(mineral_buffer, fieldnames=entry, lineterminator="\n")
                    mineral_writer.writeheader()
                mineral_writer.writerow(entry)
            routes = []
            inventory, previous_stock, entries = reservoir_metrics(sample, previous_stock, patches, routes)
            row.update(inventory)
            nutrients, budgets = nutrient_metrics(sample, previous_water, entries)
            previous_water = balances
            row.update(nutrients)
            persistent, stocks = phosphorus.advance(sample, budgets, balances, entries, routes)
            row.update(persistent)
            if stocks:
                links = water_links({s["ID"]: s for s in sample["Reservoir"]["Sites"]},
                                    {m["patch"]: m for m in balances})
                ecology, windows = ecological_metrics(sample, stocks, links)
                row.update(ecology)
                planetary, histories = planet_metrics(sample, initial_water, stocks, links,
                                                     generation == config["generations"])
                row.update(planetary)
                for entry in histories:
                    if planet_writer is None:
                        planet_writer = csv.DictWriter(planet_buffer, fieldnames=entry, lineterminator="\n")
                        planet_writer.writeheader()
                    planet_writer.writerow(entry)
                for entry in windows:
                    if turnover_writer is None:
                        turnover_writer = csv.DictWriter(turnover_buffer, fieldnames=entry, lineterminator="\n")
                        turnover_writer.writeheader()
                    turnover_writer.writerow(entry)
            for entry in stocks:
                if phosphorus_writer is None:
                    phosphorus_writer = csv.DictWriter(phosphorus_buffer, fieldnames=entry, lineterminator="\n")
                    phosphorus_writer.writeheader()
                phosphorus_writer.writerow(entry)
            for entry in budgets:
                if nutrient_writer is None:
                    nutrient_writer = csv.DictWriter(nutrient_buffer, fieldnames=entry, lineterminator="\n")
                    nutrient_writer.writeheader()
                nutrient_writer.writerow(entry)
            for entry in entries:
                if reservoir_writer is None:
                    reservoir_writer = csv.DictWriter(reservoir_buffer, fieldnames=entry, lineterminator="\n")
                    reservoir_writer.writeheader()
                reservoir_writer.writerow(entry)
            if patches:
                biomes = {p["ID"]: p["Biome"] for p in sample["Patches"]}
                for patch, flux in sorted(patches.items()):
                    entry = dict(seed=seed, generation=generation, patch=patch, biome=biomes[patch], **flux)
                    if organic_writer is None:
                        organic_writer = csv.DictWriter(organic_buffer, fieldnames=entry, lineterminator="\n")
                        organic_writer.writeheader()
                    organic_writer.writerow(entry)
            previous_local = {(p["ID"], int(k)): n for p in sample["Patches"] for k, n in p["Population"].items()}
            # A founding family or a new arrival can precede the first renewable assessment.
            previous_density = {(p["ID"], int(k)): n for p in sample["Patches"]
                                for k, n in p.get("Density", {}).items()}
            rows.append(row)
        if not rows:
            continue
        if units:
            publish(folder / "cell_units.csv", cell_buffer.getvalue())
            physical[i+1] = dict(units=units, residents=residents)
        publish(folder / "generations.jsonl", "".join(json.dumps(r) + "\n" for r in rows))
        publish(folder / "lineages.json", json.dumps(list(lines.values())))
        if habitat_writer is not None:
            publish(folder / "habitats.csv", habitat_buffer.getvalue())
        if mineral_writer is not None:
            publish(folder / "minerals.csv", mineral_buffer.getvalue())
        if nutrient_writer is not None:
            publish(folder / "nutrients.csv", nutrient_buffer.getvalue())
        if phosphorus_writer is not None:
            publish(folder / "phosphorus.csv", phosphorus_buffer.getvalue())
        if turnover_writer is not None:
            publish(folder / "turnover.csv", turnover_buffer.getvalue())
        if planet_writer is not None:
            publish(folder / "planet.csv", planet_buffer.getvalue())
        if reservoir_writer is not None:
            publish(folder / "reservoirs.csv", reservoir_buffer.getvalue())
        if organic_writer is not None:
            publish(folder / "organic.csv", organic_buffer.getvalue())
        if phototrophy_writer is not None:
            publish(folder / "phototrophy_trials.csv", phototrophy_buffer.getvalue())
        living = [lines[key] for key in previous]
        ages = [rows[-1]["generation"] - line["first"] + 1 for line in living]
        stats = diagnose(rows)
        stats["resumes"] = resumes
        if resumes:
            stats["flags"].append("Checkpoint reload requested after generation " + ", ".join(map(str, resumes)))
        worlds.append(dict(world=i+1, seed=str(seed), **stats, medianAge=statistics.median(ages) if ages else 0,
                           final=rows[-1], rows=rows, leaders=sorted(living, key=lambda l: -l["lastPopulation"])[:10]))

    complete = sum(w["final"]["generation"] == config["generations"] for w in worlds)
    steps = sum(w["final"]["generation"] for w in worlds)
    totals = dict(complete=complete, generations=steps, expected=config["worlds"])
    text = [f"THRIVE   {config['scenario']}   {complete}/{config['worlds']} complete   {steps} generations",
            f"First seed {config['seed']}   target {config['generations']}   build {config['build'][:12]}"]
    if worlds:
        continuous = all(w["final"].get("densityVersion") == 2 for w in worlds)
        text.append("Latest checkpoints (including partial worlds)")
        if continuous:
            text.append("Densities in cells/µL. The world mean includes empty patches.")
        for key in ("richness", "population", "meanDensity", "occupiedDensity", "peakDensity", "occupiedPatches",
                    "biomass", "biomassPerCell", "groups", "colonyGroups",
                    "colonialCells", "colonialBiomass", "shannon", "dominance", "volume", "colonies", "designs",
                    "shapeTypes", "predation", "adapted",
                    "singleSource", "multiSource", "Oxygen", "Glucose", "Iron",
                    "dissolvedIron", "dissolvedSulfide", "dissolvedAmmonia", "dissolvedPhosphate", "FeS",
                    "demandN", "demandP", "selfSuppliedN", "shortPatches", "unsupportedBirths",
                    "pClosing", "pUptake", "pRecovered", "pShortReference", "pShortNoRecycling",
                    "pShortAccess10", "pShortAccess5", "pShortTurnover30", "pShortTurnover100",
                    "ecoPatches", "ecoBelow", "ecoEnergy", "ecoSteadyCells", "ecoEndCells", "ecoUptake", "ecoRecycled",
                    "planetOpening", "planetEndCells", "planetMeanCells", "planetBuried", "planetWeathered",
                    "planetSupported",
                    "columnDensity", "ventDensity", "heatEnergy",
                    "columnEnergy", "liftedDOM", "liftedPOM"):
            if (continuous and key == "population") or not all(key in w["final"] for w in worlds):
                continue
            values = [w["final"][key] for w in worlds]
            text.append(f"{key:16} median {statistics.median(values):.4g}   range {min(values):.4g} to {max(values):.4g}")
        text.append(f"Median surviving lineage age {statistics.median(w['medianAge'] for w in worlds):.1f} "
                    "(median of world medians, in samples)")
        if all("playerPopulation" in w["final"] for w in worlds):
            losses = [w["playerFirstZero"] for w in worlds if w["playerFirstZero"] is not None]
            text.append(f"First zero player census observed in {len(losses)}/{len(worlds)} worlds" +
                        (f" at generations {min(losses)} to {max(losses)}" if losses else ""))
        for group in ("pathways", "pigments"):
            counts = {}
            for w in worlds:
                for key, value in w["final"][group].items():
                    counts[key] = counts.get(key, 0) + value
            top = sorted(counts, key=counts.get, reverse=True)[:6]
            text.append(f"Most prevalent {group} (species counts)   " +
                        (", ".join(f"{key} {counts[key]}" for key in top) or "none"))
        checks = {k: sum(w["accounting"][k] for w in worlds) for k in accounting_metrics({})}
        checks["peakResidents"] = max(w["accounting"]["peakResidents"] for w in worlds)
        if checks["audited"]:
            text.append("Accounting totals across audited generations")
            text.extend(f"{key:20} {value:,.5g}" for key, value in checks.items()
                        if (checks["demographicSteps"] or key not in demographic_metrics(None, None))
                        and (checks["competitionSteps"] or key not in competition_metrics(None))
                        and (checks["resourceSteps"] or key not in resource_metrics(None))
                        and (checks["predationSteps"] or key not in predation_metrics(None))
                        and (checks["accessSteps"] or key not in access_metrics(None))
                        and (checks["organicSteps"] or key not in organic_metrics(None)))
            if checks["organicSteps"]:
                text.append("Organic release is estimated newborn biomass per selection step, before migration.")
                text.append("Totals pool patch samples across steps. Fresh releases enter after selection.")
        measured = [r for w in worlds for r in w["rows"] if "biomassErrors" in r]
        if measured:
            text.append(f"Biomass and groups   {len(measured)} samples   "
                        f"{sum(r['biomassErrors'] for r in measured)} discrepancies")
        stocks = [r for w in worlds for r in w["rows"] if r.get("reservoirPatches") and r["generation"]]
        if stocks:
            text.append(f"Balanced organic stocks in {sum(r['reservoirPatches'] for r in stocks)} patch steps.")
            text.append(f"Mean reservoir update {statistics.fmean(r['reservoirMs'] for r in stocks):.3f} ms.")
        feeding = [r for r in stocks if "consumedDOM" in r]
        if feeding:
            text.append(f"DOM withdrawn {sum(r['consumedDOM'] for r in feeding):.5g}   "
                        f"net energy {sum(r['organicEnergy'] for r in feeding):.5g}   "
                        f"processing cost {sum(r['processingLoss'] for r in feeding):.5g}")
        recycling = [r for r in stocks if "hydrolysed" in r]
        if recycling:
            text.append(f"Primary exudate {sum(r['exuded'] for r in recycling):.5g}   "
                        f"particles hydrolysed {sum(r['hydrolysed'] for r in recycling):.5g}   "
                        f"public DOM {sum(r['sharedDOM'] for r in recycling):.5g}   "
                        f"net particle energy {sum(r['particleEnergy'] for r in recycling):.5g}")
        seconds = sum(w["runSeconds"] for w in worlds)
        text.append(f"Auto-Evo {ratio(seconds, steps):.3f} s/generation   peak managed heap "
                    f"{max(w['peakMiB'] for w in worlds):.1f} MiB")
        for key in ("appearances", "losses", "splits", "mutations", "crashes", "recoveries"):
            text.append(f"{key:16} {sum(w[key] for w in worlds)}")
        for flag in sorted({flag for w in worlds for flag in w["flags"]}):
            hits = [w["seed"] for w in worlds if flag in w["flags"]]
            text.append(f"{len(hits)}/{len(worlds)}  {flag}  (first seeds {', '.join(hits[:5])})")
    text.append("Source counts describe awarded energy. Resources are patch means. Player density can reach zero.")
    summary = dict(config=config, **totals, worlds=[{k: v for k, v in w.items() if k != "rows"} for w in worlds])
    publish(output / "summary.json", json.dumps(summary, indent=2))
    publish(output / "report.txt", "\n".join(text) + "\n")
    template = Path(__file__).with_name("evolution_lab.html").read_text(encoding="utf-8")
    for world in worlds:
        if world["world"] in physical:
            world.update(physical[world["world"]])
        if config.get("modifiers"):
            folder = output / f"world-{world['world']:04}"
            world["modifiers"] = modifier_report(folder, int(world["seed"]), world["final"]["generation"],
                                                 world.get("units"))
    data = json.dumps(dict(**totals, scenario=config["scenario"], target=config["generations"], worlds=worlds),
                      separators=(",", ":")).replace("<", "\\u003c")
    publish(output / "dashboard.html", template.replace("/*DATA*/", data))
    print("\n".join(text))


if __name__ == "__main__":
    main()
