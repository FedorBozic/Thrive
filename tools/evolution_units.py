"""Physical estimates for lab reports. Read the experiment's own calibration and standing census only."""
import csv
import io
import math
import os
from contextlib import contextmanager


def reference_terms(units):
    """A reference speed of one leaves environmental requirements unchanged, even in a dark patch."""
    if units["Version"] != 1:
        raise ValueError("Unsupported physical calibration version")
    for reaction, sides in units["Reactions"].items():
        for side in ("Inputs", "Outputs"):
            for term in sides[side]:
                compound = term["Compound"]
                definition = units["Compounds"][compound]
                scale = definition["AttomolesPerUnit"]
                rate = term["AttomolesPerSecond"]
                if ((scale is None) != (rate is None) or
                        scale is not None and (definition["IsEnvironmental"] or not math.isfinite(scale) or scale <= 0
                                               or not math.isclose(rate, term["Coefficient"] * scale, rel_tol=1e-6))):
                    raise ValueError(f"Inconsistent physical scale for {reaction} / {compound}")
                yield dict(reaction=reaction, side=side, compound=compound, quantity=definition["Quantity"],
                           basis=definition["Basis"], coefficient=term["Coefficient"], amolPerSecond=rate)


def molecular_terms(units):
    """Resolve gas exchange separately from ambient limits and check the archived bag rates."""
    for name, reaction in units["Reactions"].items():
        model = reaction.get("Stoichiometry")
        if not model:
            continue
        turnover = model["TurnoverAttomolesPerSecond"]
        for side in ("Inputs", "Outputs"):
            stored = {t["Compound"]: t["AttomolesPerSecond"] for t in reaction[side]
                      if t["AttomolesPerSecond"] is not None}
            for compound, ratio in model[side].items():
                definition = units["Compounds"][compound]
                rate = turnover * ratio
                if not math.isfinite(rate) or turnover <= 0 or ratio <= 0:
                    raise ValueError(f"Invalid turnover or ratio for {name} / {compound}")
                if not definition["IsEnvironmental"] and not math.isclose(
                        stored.pop(compound, 0), rate, rel_tol=1e-6):
                    raise ValueError(f"Inconsistent molecular rate for {name} / {compound}")
                yield dict(reaction=name, side=side, compound=compound, basis=definition["Basis"],
                           ratio=ratio, turnover=turnover, amolPerSecond=rate)
            if stored:
                raise ValueError(f"Missing molecular terms for {name} / {side}")
        carbon = model["ResidualCarbon"]
        if carbon:
            yield dict(reaction=name, side="Residual", compound="residualCarbon", basis="C",
                       ratio=carbon, turnover=turnover, amolPerSecond=turnover * carbon)


def compound_rows(units):
    """Keep the optional storage profile numeric and rectangular in the registry CSV."""
    profiles = any(entry.get("Storage") for entry in units["Compounds"].values())
    for name, entry in units["Compounds"].items():
        row = dict(compound=name, **entry)
        profile = row.pop("Storage", None) or {}
        if profiles:
            for key in ("DissolvedMillimolar", "ReserveAttomoles", "SurfaceBuffer", "ProductCapacity"):
                row[key] = profile.get(key)
        yield row


def storage_limits(cell, units, systems=()):
    """A full bag partitions into freely dissolved and reversibly stored material at the census size."""
    factor = cell["StorageFactor"]
    limits = cell["Capacities"]
    row = dict(storageFactor=factor)
    for name, label in (("glucose", "glucose"), ("ammonia", "N"), ("phosphates", "P")):
        definition = units["Compounds"][name]
        profile = definition["Storage"]
        free = profile["DissolvedMillimolar"] * cell["WaterFemtoliters"] * factor
        reserve = profile["ReserveAttomoles"] * cell["VolumeFemtoliters"] * factor / (
            math.pi / 6 * units["AncestralDiameterMicrometers"] ** 3)
        if name == "glucose":
            # Early granule histories recorded the system but omitted its separate capacity.
            granules = cell.get("GlycogenCapacityAttomoles")
            if granules is None:
                count = sum(s["InternalName"] == "glycogenGranules" for s in systems)
                granules = count * 1.5 * definition["AttomolesPerUnit"] * factor * cell["VolumeFemtoliters"] / (
                    math.pi / 6 * units["AncestralDiameterMicrometers"] ** 3)
            reserve += granules
        capacity = limits[name] * definition["AttomolesPerUnit"]
        if not math.isclose(free + reserve, capacity, rel_tol=1e-5) or not math.isfinite(capacity) or capacity < 0:
            raise ValueError(f"Inconsistent bacterial storage for {name}")
        row[label + "FreeCapacity_amol"] = free
        row[label + "ReserveCapacity_amol"] = reserve
    for name in ("iron", "hydrogensulfide"):
        row[name + "SurfaceBuffer_units"] = limits[name]
    for name in ("oxytoxy", "luciferase", "mucilage"):
        row[name + "ProductCapacity_units"] = limits[name]
    return row


def cell_rows(sample, minerals, units=None):
    """One row per resident bacterium type. A colony's density already counts each member."""
    by_id = {str(s["ID"]): s for s in sample["Species"] if s["IsBacteria"]}
    water = {m["patch"]: m for m in minerals}
    for patch in sample["Patches"]:
        for key, density in patch["Density"].items():
            if density <= 0 or key not in by_id:
                continue
            species = by_id[key]
            cell = species["Physical"]
            stock = water[patch["ID"]]
            row = dict(seed=sample["Seed"], generation=sample["Generation"], patch=patch["ID"], biome=patch["Biome"],
                       species=species["ID"], name=species["FormattedName"], cellsPerMicroliter=density,
                       volume_fL=cell["VolumeFemtoliters"], surfaceArea_um2=cell["SurfaceAreaSquareMicrometers"],
                       water_fL=cell["WaterFemtoliters"], atpCapacity_amol=cell["ATPCapacityAttomoles"],
                       atpCapacity_mM=cell["ATPCapacityMillimolar"], glucoseCapacity_amol=cell["GlucoseCapacityAttomoles"],
                       hydrogen_uM=patch["DissolvedHydrogen"], iron_uM=stock["dissolvedIron"],
                       sulfide_uM=stock["dissolvedSulfide"])
            if "Capacities" in cell:
                row.update(storage_limits(cell, units, species.get("Systems", ())))
            for element, nutrient, field in (("N", "Ammonia", "Nitrogen"), ("P", "Phosphate", "Phosphorus")):
                quota = cell["Growth" + field + "Attomoles"]
                concentration = stock["dissolved" + nutrient]
                row[element + "AmolPerCell"] = quota
                row[element + "Dissolved_uM"] = concentration
                # 1 µM = 1 amol/pL = 1,000,000 amol/µL. Zero supply cannot provide a finite volume.
                row[element + "Water_pL"] = quota / concentration if concentration > 0 else None
                row[element + "Doubling_uM"] = density * quota / 1e6
            yield row


def table(rows):
    stream = io.StringIO()
    writer = None
    for row in rows:
        if writer is None:
            writer = csv.DictWriter(stream, fieldnames=row, lineterminator="\n")
            writer.writeheader()
        writer.writerow(row)
    return stream.getvalue()


@contextmanager
def reaction_rates(folder, units):
    """Stream potential rates alongside the existing modifier export, once per merged reaction profile."""
    if not units:
        yield None
        return

    path = folder / "reaction_rates.csv"
    temporary = path.with_suffix(f".csv.{os.getpid()}.tmp")
    with temporary.open("w", encoding="utf-8", newline="") as stream:
        writer = csv.writer(stream, lineterminator="\n")
        writer.writerow(["seed", "generation", "patch", "species", "reactionIndex", "reaction", "speed",
                         "side", "compound", "basis", "amolPerSecond"])

        # Material rates for a calibrated reaction replace all of its raw entries. A gas can also
        # occur as an ambient requirement or patch output, which must never contribute a second flux.
        rates = {name: [] for name in units["Reactions"]}
        for row in molecular_terms(units):
            rates[row["reaction"]].append((row["side"], row["compound"], row["basis"], row["amolPerSecond"]))
        for name, reaction in units["Reactions"].items():
            if reaction.get("Stoichiometry"):
                continue
            for side in ("Inputs", "Outputs"):
                for term in reaction[side]:
                    rate = term["AttomolesPerSecond"]
                    if rate is not None:
                        compound = term["Compound"]
                        rates[name].append((side, compound, units["Compounds"][compound]["Basis"], rate))

        def record(seed, generation, resident, index, reaction):
            name, speed = reaction["InternalName"], reaction["Speed"]
            for side, compound, basis, rate in rates[name]:
                writer.writerow([seed, generation, resident["Patch"], resident["Species"], index, name, speed,
                                 side, compound, basis, rate * speed])

        yield record
    temporary.replace(path)
