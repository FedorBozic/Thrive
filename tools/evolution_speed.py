"""Validate the movement lanes and compare paired Auto-Evo allocations from the conversion panel."""
import argparse
import csv
import json
import math
from itertools import product
from pathlib import Path
from statistics import mean, median

from evolution_motility import require


REFERENCE = 0.016910714
HABITATS = ("Seafloor", "Vents", "Epipelagic")
CRAWL = ("crawl1", "crawl2", "crawl5")
MOTORS = ("passive", *CRAWL, "Monotrichous", "mixed")
SWIM = ("passive", "Monotrichous", "Lophotrichous", "Amphitrichous", "Amphilophotrichous",
        "Equatorial", "Peritrichous", "Lateral", "dense", "tilted", "mixed")
DIETS = ("glucose", "rusticyanin", "chemoSynthesizingProteins", "depletion")
WEAPONS = ("engulf", "cytotoxin", "both", "macrolide", "bold", "defended", "injector")


def read(path):
    lanes, food, attacks = {}, {}, {}
    with path.open(encoding="utf-8-sig") as stream:
        for line in stream:
            # Ignore the test adapter's XML copies.
            kind, _, data = line.partition("Godot /out: ")[2].partition(" ")
            if kind not in ("MotilityShape", "MotilityFood", "MotilityAttack"):
                continue
            row = json.loads(data)
            if kind == "MotilityShape":
                table = lanes
                key = row["Shape"], row["Hunter"], row["ExtraATP"]
            else:
                table = food if kind == "MotilityFood" else attacks
                key = row["Habitat"], row["Motor"], row["Role"], row["Prey"]
            require(key not in table, key)
            table[key] = row
    require(set(food) == set(product(HABITATS, MOTORS, DIETS, (None,))), "food grid")
    require(set(attacks) == set(product(HABITATS, MOTORS, WEAPONS, MOTORS)), "attack grid")
    return lanes, food, attacks


def movement(lanes):
    shapes = {shape for shape, _, _ in lanes}
    require(len(shapes) == 25 and "Coccus" in shapes, "morphologies")
    expected = set(product(shapes, SWIM, (False, True))) | set(product(shapes, CRAWL, (False,)))
    for shape, motor, extra in list(expected):
        if not extra and lanes[shape, motor, extra]["AxisZ"] != -1:
            expected.add((shape, motor + "-forward", False))
    require(set(lanes) == expected, "lane grid")
    for key, row in sorted(lanes.items()):
        shape, motor, extra = key
        travel = row["Forward"]
        require(len(travel) == 6 and all(map(math.isfinite, travel)), key)
        late = mean(travel[-2:])
        require(late > 0 and (not extra or row["Unpaid"] < 1e-5), key)
        detail = {k: v for k, v in row.items() if k != "Forward"}
        detail.update({f"Second{i}": v for i, v in enumerate(travel, 1)})
        detail["Late"] = late
        share = row["Crawling"]
        raw = row["Swimming"]
        crawl = row["CrawlSpeed"]
        require(math.isclose(row["Score"], (1 - share) * raw + share * crawl * 6, rel_tol=1e-5), key)
        detail["Trial"] = (1 - share) * raw + share * crawl * REFERENCE
        if motor in CRAWL:
            require(math.isclose(late, crawl, rel_tol=1e-4), key)
        elif motor.endswith("-forward"):
            best = lanes[shape, motor.removesuffix("-forward"), False]
            detail["ForwardFraction"] = late / mean(best["Forward"][-2:])
        else:
            # Only the motor's best input matches the thrust used for the species speed estimate.
            projected = (row["Body"] + row["Motors"]) * row["Projection"] / row["ShapeMass"]
            detail.update(RawScale=raw / late, ShapeScale=row["ExactSwimming"] / late,
                          ProjectedScale=projected / late)
            if shape == "Coccus" and motor in ("passive", "Monotrichous"):
                require(math.isclose(raw / late, REFERENCE, rel_tol=1e-4), key)
        yield detail


def ecology(table):
    for key, row in sorted(table.items()):
        habitat, motor, role, prey = key
        affected = habitat != "Epipelagic" and (motor in CRAWL or prey in CRAWL)
        fields = dict(Habitat=habitat, Motor=motor, Role=role, Prey=prey, Affected=affected)
        for name in ("Control", "Trial", "Lower", "Upper"):
            case = row[name]
            require(case and case["Failure"] == case.get("PreyFailure", "None") == "None", key)
            require(case["Capacity"] > 0 and case.get("Killed", 1) > 0, key)
            require(all(math.isfinite(v) for v in case.values() if not isinstance(v, str)), key)
            if name != "Control":
                require((case != row["Control"]) == affected, (key, name))
            fields.update({name + k: v for k, v in case.items()})
        yield fields


def changes(rows, roles, metrics):
    for role, metric, treatment in product(roles, metrics, ("Trial", "Lower", "Upper")):
        selected = [r for r in rows if r["Role"] == role and r["Affected"] and r["Control" + metric] > 0]
        if not selected:
            continue
        delta = [100 * (r[treatment + metric] / r["Control" + metric] - 1) for r in selected]
        yield dict(Role=role, Metric=metric, Treatment=treatment, Pairs=len(delta),
                   Lower=sum(x < 0 for x in delta), Higher=sum(x > 0 for x in delta),
                   MinPercent=min(delta), MedianPercent=median(delta), MaxPercent=max(delta))


def rankings(travel, hunt):
    """Compare each crawler with both swimming alternatives for the same body or prey."""
    controls = {(r["Shape"], r["Hunter"]): r for r in travel if not r["ExtraATP"]}
    crawlers = [r for r in travel if r["Crawling"] > 0]
    for motor in ("passive", "Monotrichous"):
        pairs = [(r, controls[r["Shape"], motor]) for r in crawlers]
        for field in ("Score", "Trial"):
            agree = sum((r[field] > other[field]) == (r["Late"] > other["Late"]) for r, other in pairs)
            print(field, "agrees with lane order vs", motor, agree, "/", len(pairs))
    injectors = {(r["Habitat"], r["Motor"], r["Prey"]): r for r in hunt if r["Role"] == "injector"}
    for name in ("Control", "Trial", "Lower", "Upper"):
        field = name + "Killed"
        gaps = [r[field] - injectors[h, "Monotrichous", p][field]
                for (h, m, p), r in injectors.items() if m in CRAWL and h != "Epipelagic"]
        print(name, "injector wins/losses vs single flagellum", sum(x > 0 for x in gaps), sum(x < 0 for x in gaps))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("log", type=Path)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    lanes, food, attacks = read(args.log)
    travel, forage, hunt = list(movement(lanes)), list(ecology(food)), list(ecology(attacks))
    rankings(travel, hunt)
    swimming = [r for r in travel if r["ExtraATP"]]
    for field in ("RawScale", "ShapeScale", "ProjectedScale"):
        values = [r[field] for r in swimming]
        errors = [abs(v / REFERENCE - 1) for v in values]
        print(field, "min/median/max", min(values), median(values), max(values),
              "within 0.1% / 10%", sum(e <= 0.001 for e in errors), sum(e <= 0.1 for e in errors))
    scores = ("Glucose", "Nitrogen", "Phosphorus", "Chunk", "GlucoseSupport", "ChunkSupport",
              "Ammonia", "Phosphate", "Capacity", "SelectionRate")
    results = ("Attack", "Killed", "PreySupport", "Capacity", "SelectionRate")
    summary = [*changes(forage, DIETS, scores), *changes(hunt, WEAPONS, results)]
    args.output.mkdir(parents=True, exist_ok=True)
    for name, rows in dict(travel=travel, forage=forage, hunt=hunt, changes=summary).items():
        with (args.output / f"{name}.csv").open("w", encoding="utf-8", newline="") as stream:
            writer = csv.DictWriter(stream, fieldnames=dict.fromkeys(k for row in rows for k in row))
            writer.writeheader()
            writer.writerows(rows)
        print(name, len(rows))


if __name__ == "__main__":
    main()
