"""Offline, paired mineral and phosphorus sensitivity experiments on archived evolution lab worlds."""
import argparse
import csv
import gzip
import json
import math
import statistics
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path
from typing import NamedTuple

if __package__:
    from .evolution_lab import mineral_metrics
    from .evolution_phosphorus import water_links
    from .evolution_planet import Experiment, Planet, RATES, reconcile, replacement_density
else:
    from evolution_lab import mineral_metrics
    from evolution_phosphorus import water_links
    from evolution_planet import Experiment, Planet, RATES, reconcile, replacement_density


# Modern analogues, not measurements of Archean cells. See doc/evolution_lab.md.
OCEAN_LITRES = 1.332e21
FG_PER_PMOL_C = 12000
RETAINED = 0.90


class Yields(NamedTuple):
    carbon_fg: float = 12.4
    carbon_per_sulfide: float = 0.465
    carbohydrate_g_per_mol_iron: float = 0.70
    iron_per_photo_carbon: float = 4
    deposit_scale: float = 1

    def demand(self, pathway):
        """pmol donor per reference cell-day of replacement production at constant biomass."""
        carbon = self.carbon_fg / FG_PER_PMOL_C * RATES.turnover
        if pathway == "hydrogen":
            return carbon * 6 / RETAINED
        if pathway == "sulfide":
            return carbon / (RETAINED * self.carbon_per_sulfide)
        if pathway == "ironLight":
            return carbon * self.iron_per_photo_carbon / RETAINED
        if pathway == "iron":
            # 30 g CH2O contains one mole of carbon. Direct iron awards do not exude carbon in Thrive.
            return carbon * 30 / self.carbohydrate_g_per_mol_iron
        raise ValueError(f"Unknown pathway {pathway}")


class MineralCost:
    """Price the mineral share of each award before pooling recipients of different sizes."""

    def __init__(self, sample, yields):
        self.yields = yields
        self.mass = {(r["Patch"], r["ID"], r["Founder"]): r["Flux"]["UnitMass"]
                     for r in sample["Accounting"]["OrganicMatter"]["Cohorts"]}
        self.units = {p["ID"]: p["MicromolarPerUnit"] for p in sample["Patches"]}
        self.requests = {}

    def __call__(self, cohort, pathway, solid, cells, previous):
        patch = cohort["Patch"]
        mass = self.mass[patch, cohort["ID"], cohort["Founder"]]
        factor = self.units[patch] * (self.yields.deposit_scale if solid else 1)
        if pathway == "hydrogen":
            factor = 1  # The game already stores dissolved H₂ in pmol/µL.
        requested = self.yields.demand(pathway) * cells * mass
        if not math.isfinite(requested) or requested <= 0 or not math.isfinite(factor) or factor <= 0:
            raise ValueError("Invalid mineral conversion")
        entry = self.requests.setdefault((patch, pathway, solid), [0.0] * 4)
        entry[0] += cells
        entry[1] += cells * mass
        entry[2] += previous
        entry[3] += requested
        return requested / factor


def inputs(tmol):
    """Tmol per year across one ocean to mean pmol per microlitre per year."""
    return tmol * 1e12 / OCEAN_LITRES * 1e6


def scenarios():
    base = Yields()
    control = Experiment()
    yield_trials = {
        "SmallQuota": base._replace(carbon_fg=6.1),
        "LargeQuota": base._replace(carbon_fg=18.7),
        "LowSulfideYield": base._replace(carbon_per_sulfide=0.35),
        "HighSulfideYield": base._replace(carbon_per_sulfide=0.58),
        "LowIronYield": base._replace(carbohydrate_g_per_mol_iron=0.21),
        "HighIronYield": base._replace(carbohydrate_g_per_mol_iron=3.5),
        "DoublePhotoIron": base._replace(iron_per_photo_carbon=8),
        "SparseChunks": base._replace(deposit_scale=0.01),
        "RichChunks": base._replace(deposit_scale=100),
    }
    yield "Reference", base, control
    yield "E9N", None, control
    for name, yields in yield_trials.items():
        yield name, yields, control
    yield "SlowIron", base, Experiment(iron_mixing=0.2)
    yield "SlowPhosphate", base, Experiment(phosphate_mixing=0.2)
    yield "IsolateIron", base, Experiment(iron_mixing=0)
    yield "IsolatePhosphate", base, Experiment(phosphate_mixing=0)
    yield "NoMineralInput", base, Experiment(recovery=0)
    # Compare external delivery at an optimistic late Archean scale. No microbial Fe recycling.
    capped = Experiment(annual_iron=inputs(45))
    yield "IronBudget", base, capped
    yield "IronBudgetSlowIron", base, capped._replace(iron_mixing=0.2)
    yield "IronBudgetSlowPhosphate", base, capped._replace(phosphate_mixing=0.2)
    yield "IronBudgetLowP", base, capped._replace(annual_p=inputs(0.0015))
    # The low early supply is a stress test at a tenth of the late lower DIP estimate.
    for label, tmol in (("Zero", 0), ("Low", 0.0015), ("LateLow", 0.015), ("LateHigh", 0.30)):
        for burial in (0.002, 0.01, 0.12):
            yield f"{label}P_{burial:g}", base, Experiment(annual_p=inputs(tmol), burial=burial)


def snapshot(folder, generation, seed):
    with gzip.open(folder / f"{generation:06}.json.gz") as stream:
        sample = json.load(stream)
    if (sample["Generation"], sample["Seed"], sample["TotalPassedTime"]) != (generation, seed, generation * 50000000):
        raise ValueError(f"Inconsistent census in {folder}, generation {generation}")
    if generation and any(b["Compound"] == "Temperature" for b in sample["Accounting"]["Budgets"]):
        raise ValueError(f"Heat budget found in {folder}")
    return sample


def read_stocks(folder):
    stocks = {}
    with (folder / "phosphorus.csv").open(encoding="utf-8", newline="") as stream:
        for r in csv.DictReader(stream):
            if r["scenario"] == "Reference":
                values = {k: float(r[k]) for k in ("closing", "live", "dom", "pom", "food")}
                stocks.setdefault(int(r["generation"]), []).append(dict(values, patch=int(r["patch"]),
                                                                        scenario="Reference"))
    return stocks


def check_control(folder, results):
    """Match every saved closing stock and flow of the original ten-year coupled replay."""
    expected = {}
    with (folder / "planet.csv").open(encoding="utf-8", newline="") as stream:
        for r in csv.DictReader(stream):
            if r["scenario"] == "Coupled" and r["generation"] == "10":
                expected[int(r["year"]), int(r["patch"])] = r
    for row in results:
        old = expected.pop((row["year"], row["patch"]))
        for key, value in row.items():
            if key not in ("scenario", "biome"):
                reconcile(value, float(old[key]), f"E9N {key}")
    if expected:
        raise ValueError(f"Missing control rows in {folder}")


def summary(rows, home, scale):
    """Return world means including empty patches, and the separately sampled starting patch."""
    last = [r for r in rows if r["year"] == 10]
    prior = [r for r in rows if r["year"] == 9]
    first = [r for r in rows if r["year"] == 1]
    n = len(last)

    def mean(group, key):
        return math.fsum(r[key] for r in group) / n

    def annual(key):
        return mean(last, key) - mean(prior, key)

    def origin(group):
        return next(r for r in group if r["patch"] == home)

    start, end = origin(prior), origin(last)
    iron_import = end["ironStock"] - start["ironStock"] + end["ironUsed"] - start["ironUsed"]
    iron_import -= end["ironInput"] - start["ironInput"]
    # No abiotic sinks inside the replay. Net iron transport must cancel across the map.
    reconcile(mean(last, "ironStock") - mean(prior, "ironStock") + annual("ironUsed"), annual("ironInput"),
              "last year iron")
    reconcile(mean(last, "sulfideStock") - mean(prior, "sulfideStock") + annual("sulfideUsed"),
              annual("sulfideInput"), "last year sulfide")
    reconcile(annual("exchange"), 0, "last year phosphate")
    reconcile(annual("sinking"), annual("deposited"), "last year settling")
    reconcile(sum(mean(last, k) - mean(prior, k) for k in ("live", "water", "organic", "sediment", "buried")),
              annual("weathered"), "last year P")
    support = replacement_density(rows)
    return dict(census=mean(first, "startingCells"), day365=mean(first, "endCells"),
                year9=mean(prior, "endCells"), year10=mean(last, "endCells"),
                yearMean=support["mean"], supported=support["supported"],
                energyCover=support["energy"], pCover=support["phosphorus"],
                supply=annual("weathered"), burial=annual("buried"), netP=annual("weathered") - annual("buried"),
                feInput=scale * annual("ironInput"), feUse=scale * annual("ironUsed"),
                sulfideInput=scale * annual("sulfideInput"), sulfideUse=scale * annual("sulfideUsed"),
                homeCensus=origin(first)["startingCells"], homeYear1=origin(first)["endCells"],
                homeYear10=end["endCells"], homeCeiling=end["energyCeiling"],
                homeFe=end["ironStock"] * scale, homeFeNetImport=iron_import * scale,
                homeP=end["water"], homePNetImport=end["exchange"] - start["exchange"],
                maxPError=max(abs(r["residual"]) for r in rows))


def replay(job):
    folder, group, seed = job
    opening = snapshot(folder, 0, seed)
    initial = {p["ID"]: p for p in opening["Patches"]}
    home, = [i for i, p in initial.items() if sum(p["Population"].values())]
    meta = dict(group=group, seed=seed, origin=initial[home]["Biome"], home=home)
    stocks = read_stocks(folder)
    records, requests, history = [], [], []
    for g in range(1, 11):
        sample = snapshot(folder, g, seed)
        _, minerals = mineral_metrics(sample)
        if len(stocks[g]) != len(initial) or {r["patch"] for r in stocks[g]} != initial.keys():
            raise ValueError(f"Missing reference phosphorus in {folder} at {g}")
        links = water_links({p["ID"]: p for p in sample["Reservoir"]["Sites"]}, {r["patch"]: r for r in minerals})
        alive = int(any(r["cells"] for r in minerals))
        for name, yields, settings in scenarios():
            if g < 10 and name != "Reference":
                continue
            price = MineralCost(sample, yields) if yields else None
            world = Planet(sample, initial, stocks[g], links, price)
            rows = world.run(name, settings, 10 if g == 10 else 1)
            if name == "Reference":
                first = [r for r in rows if r["year"] == 1]
                local = next(r for r in first if r["patch"] == home)
                history.append(dict(meta, generation=g, alive=alive, patches=len(first),
                                    assessed=sum(r["assessed"] for r in first), homeCensus=local["cells"],
                                    homeDay365=local["endCells"], census=statistics.mean(r["cells"] for r in first),
                                    assessedCensus=statistics.mean(r["startingCells"] for r in first),
                                    day365=statistics.mean(r["endCells"] for r in first)))
                for (patch, pathway, solid), (cells, mass, previous, pmol) in price.requests.items():
                    requests.append(dict(meta, generation=g, patch=patch, route=pathway, solid=int(solid),
                                         cellDays=cells, massDays=mass, legacyDraw=previous, pmol=pmol,
                                         stockUnits=pmol / price.units[patch]))
            if g == 10:
                if name == "E9N":
                    check_control(folder, rows)
                records.append(dict(meta, alive=alive, scenario=name, burialFraction=settings.burial,
                                    **summary(rows, home, initial[home]["MicromolarPerUnit"])))
    return records, requests, history


def jobs(source):
    """Require complete matched panels. Never create, resume or modify a world."""
    groups = (("after", "Normal"), ("after", "Primitive"), ("surface", "IronLight"), ("surface", "Mixed"))
    for panel, seed in (("original", 101), ("fresh", 2401)):
        for condition, group in groups:
            folder = source / panel / condition / group
            info = json.loads((folder / "experiment.json").read_text(encoding="utf-8-sig"))
            expected = "NoThermosynthesis" if condition == "after" else "SunlitOrigin"
            if (info["seed"], info["worlds"], info["generations"], info["experimentalArm"], info["scenario"],
                    info["treatment"]) != (seed, 12, 10, group, expected, "combined"):
                raise ValueError(f"Wrong experiment in {folder}")
            for i in range(12):
                world = folder / f"world-{i+1:04}"
                if int((world / "progress").read_text()) != 10:
                    raise ValueError(f"Incomplete history in {world}")
                yield world, group, seed + i


def write_table(path, rows):
    with path.open("x", encoding="utf-8", newline="") as stream:
        writer = csv.DictWriter(stream, fieldnames=rows[0], lineterminator="\n")
        writer.writeheader()
        writer.writerows(rows)


def aggregate(records):
    summaries = []
    for group in sorted({r["group"] for r in records}):
        living = [r for r in records if r["group"] == group and r["alive"]]
        for name, _, _ in scenarios():
            selected = [r for r in living if r["scenario"] == name]
            if not selected:
                continue
            fields = ("census", "year10", "supported", "homeCensus", "homeYear10", "homeFe", "homeP",
                      "homeFeNetImport", "homePNetImport", "supply", "burial", "netP", "energyCover")
            summaries.append(dict(group=group, scenario=name, survivors=len(selected),
                                  pDeficits=sum(r["netP"] < -1e-12 for r in selected),
                                  **{key: statistics.median(r[key] for r in selected) for key in fields}))
    return summaries


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path, help="Combined history directory with original and fresh panels")
    parser.add_argument("--output", type=Path, required=True, help="New report directory outside the source")
    parser.add_argument("--jobs", type=int, default=4)
    args = parser.parse_args()
    if args.output.resolve().is_relative_to(args.source.resolve()) or args.output.exists():
        parser.error("Choose a new output directory outside the source")
    pending = list(jobs(args.source))
    records, requests, history = [], [], []
    with ProcessPoolExecutor(max_workers=args.jobs) as pool:
        for i, (results, costs, traces) in enumerate(pool.map(replay, pending), 1):
            records.extend(results)
            requests.extend(costs)
            history.extend(traces)
            if i % 12 == 0:
                print(f"Verified and calibrated {i}/{len(pending)} histories", flush=True)
    args.output.mkdir(parents=True)
    for name, rows in (("worlds", records), ("demand", requests), ("history", history),
                       ("summary", aggregate(records))):
        write_table(args.output / f"{name}.csv", rows)
    print(f"Checked {len(history)} intervals and {len(records)} endpoint replays")


if __name__ == "__main__":
    main()
