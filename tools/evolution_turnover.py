"""Local, fixed-environment turnover experiments on completed evolution lab censuses."""
import math
import statistics
from typing import NamedTuple


DAYS = 365
ENERGY_PER_BIOMASS = 0.96


class Rates(NamedTuple):
    # Daily fractions. Uptake is pmol per cell per day and half saturation is pmol per µL.
    turnover: float = 0.10
    processing: float = 0.10
    export: float = 0.10
    exchange: float = 0.01
    uptake: float = 0.000006
    half: float = 0.04
    energy: float = 1.0


# See doc/evolution_lab.md for the modern analogues and the assumed daily rates.
TRIALS = {"Reference": Rates(), "SlowMixing": Rates(exchange=0.002), "FastMixing": Rates(exchange=0.05),
          "SlowReturn": Rates(processing=0.025), "FastReturn": Rates(processing=0.4),
          "NoReturn": Rates(export=1), "ClosedCycle": Rates(exchange=0, export=0),
          "SlowUptake": Rates(uptake=0.000003), "FastUptake": Rates(uptake=0.000012),
          "LowTurnover": Rates(turnover=0.05), "HighTurnover": Rates(turnover=0.20),
          "HalfEnergy": Rates(energy=0.5)}


def supported_cells(cohorts, baseline, rates):
    """Keep each award with its recipient. The game cost already covers baseline turnover."""
    cells = 0
    for capacity, energy, cost, mass in cohorts:
        if rates.turnover == baseline and rates.energy == 1:
            # Preserve the actual rounding in PopulationDynamics.Capacity.
            cells += capacity
        else:
            adjusted = cost + (rates.turnover - baseline) * mass * ENERGY_PER_BIOMASS
            if adjusted <= 0 or not math.isfinite(adjusted):
                raise ValueError("Invalid energy cost for ecological turnover")
            cells += math.floor(energy * rates.energy / adjusted)
    return cells


def equilibrium(total, quota, incoming, capacity, rates):
    """Solve the daily balances for a positive stationary population at fixed supply."""
    mortality = rates.turnover
    exchange = rates.exchange
    # Each surviving population has to replace the P lost to death per cell per day.
    replacement = mortality * quota
    if rates.uptake <= replacement:
        return 0.0, None, "Uptake" if capacity else "Energy"
    critical = rates.half * replacement / (rates.uptake - replacement)

    if not exchange:
        # Recycling keeps the closed inventory finite. Any permanent loss eventually drains it.
        if rates.export:
            return 0.0, critical, "Export" if capacity else "Energy"
        # At equilibrium the organic pool contains mortality / processing times the living P.
        locked = quota + replacement / rates.processing
        stock_limit = (total - critical) / locked
        daily_limit = total / (locked + replacement)
    else:
        # Net inflow replaces exported P. Outstanding organic P affects the transient,
        # but its processing rate cancels from the stationary open-water balance.
        if incoming <= critical:
            return 0.0, critical, "Uptake" if capacity else "Energy"
        loss = rates.export * replacement / exchange
        stock_limit = (incoming - critical) / loss if loss else math.inf
        daily_limit = incoming / (loss + replacement / (1 - exchange))

    target = max(0.0, min(capacity, stock_limit, daily_limit))
    return target, critical, "Energy" if target == capacity else "Inventory" if not exchange else "Supply"


def window(water, live, organic, cells, incoming, capacity, rates, days=DAYS):
    """Replay daily replacement and growth. All new inputs arrive after the day's uptake."""
    if (days < 1 or cells <= 0 or live <= 0 or min(water, organic, incoming, capacity) < 0 or
            not all(math.isfinite(v) for v in (water, live, organic, cells, incoming, capacity, *rates)) or
            not 0 < rates.turnover <= 1 or not 0 < rates.processing <= 1 or not 0 <= rates.export <= 1 or
            not 0 <= rates.exchange < 1 or rates.uptake < 0 or rates.half <= 0):
        raise ValueError("Invalid ecological window")
    quota = live / cells
    initial = water + live + organic
    target, critical, limit = equilibrium(initial, quota, incoming, capacity, rates)
    ceiling = capacity * quota
    uptake = deaths = returned = exported = outflow = 0.0
    daily_input = rates.exchange * incoming
    minimum = water
    for day in range(1, days + 1):
        flushed = rates.exchange * water
        processed = rates.processing * organic
        lost = rates.export * processed
        dead = rates.turnover * live
        # Only the energy-supported cells can import. Above capacity, survivors
        # persist until mortality brings them back below the energy ceiling.
        potential = min(live, ceiling) / quota * rates.uptake * water / (rates.half + water)
        paid = min(water - flushed, potential, max(0, ceiling - (live - dead)))
        live = live - dead + paid
        organic = organic - processed + dead
        water = water - flushed - paid + daily_input + (processed - lost)
        minimum = min(minimum, water)
        uptake += paid
        deaths += dead
        returned += processed - lost
        exported += lost
        outflow += flushed
        if day == 30:
            month = live / quota
    residual = initial + days * daily_input - outflow - exported - (water + live + organic)
    if min(minimum, live, organic) < 0 or not math.isclose(residual, 0, abs_tol=1e-10, rel_tol=0):
        raise ValueError(f"Ecological phosphorus imbalance: {residual}")
    return dict(days=days, openingCells=cells, quota=quota, energyCells=capacity, criticalP=critical,
                steadyCells=target, limiting=limit, day30=month if days >= 30 else None,
                endCells=live / quota, minimumP=minimum, endWater=water, endLive=live, endOrganic=organic,
                uptake=uptake, mortality=deaths, recycled=returned, exported=exported, imported=days * daily_input,
                flushed=outflow, residual=residual)


def ecological_metrics(sample, stocks, links):
    """Start independent experiments from the E9L reference stocks in inhabited patches."""
    if not stocks:
        return {}, []
    reference = {r["patch"]: r for r in stocks if r["scenario"] == "Reference"}
    accounting = sample["Accounting"]
    material = accounting["OrganicMatter"]
    mass = {(r["Patch"], r["ID"], r["Founder"]): r["Flux"]["UnitMass"] for r in material["Cohorts"]}
    # Mix against the current neighbouring water, including empty patches. The lab
    # uses the relative connection weights only. Daily renewal is a separate assumption.
    neighbours = {i: [] for i in reference}
    for a, b, fraction in links:
        neighbours[a].append((b, fraction))
        neighbours[b].append((a, fraction))
    cohorts = {i: [] for i in reference}
    residents = {p["ID"]: {int(k): v for k, v in p["Population"].items() if v} for p in sample["Patches"]}
    for r in accounting["Outcomes"]:
        i = r["Patch"]
        if r.get("SettledDensity", r["Population"]) > 0 and r["ID"] in residents[i]:
            cohorts[i].append((r["Capacity"], r["Energy"], r["Cost"], mass[i, r["ID"], r["Founder"]]))

    entries = []
    pending = 0
    for i, stock in reference.items():
        cells = sum(residents[i].values())
        if not cells:
            continue
        # Colonisation occurs after energy allocation. An entirely new community
        # has no local observation yet, unlike a selected cohort with a zero award.
        if not cohorts[i]:
            pending += 1
            continue
        if not stock["live"]:
            raise ValueError(f"Missing living P for inhabited patch {i}")
        edges = neighbours[i]
        incoming = (math.fsum(reference[j]["closing"] * f for j, f in edges) / math.fsum(f for _, f in edges)
                    if edges else 0.0)
        water = stock["closing"]
        organic = stock["dom"] + stock["pom"] + stock["food"]
        for name, rates in TRIALS.items():
            if not edges:
                rates = rates._replace(exchange=0)
            capacity = supported_cells(cohorts[i], material["Rates"]["Turnover"], rates)
            result = window(water, stock["live"], organic, cells, incoming, capacity, rates)
            entries.append(dict(seed=sample["Seed"], generation=sample["Generation"], patch=i,
                                biome=stock["biome"], scenario=name, openingWater=water, openingLive=stock["live"],
                                openingOrganic=organic, neighbourP=incoming, **result))
    baseline = [r for r in entries if r["scenario"] == "Reference"]
    metrics = dict(ecoPatches=len(baseline), ecoPending=pending,
                   ecoBelow=sum(r["steadyCells"] < r["openingCells"] for r in baseline),
                   ecoEnergy=sum(r["limiting"] == "Energy" for r in baseline))
    for field in ("openingCells", "energyCells", "steadyCells", "endCells", "uptake", "recycled", "exported"):
        metrics["eco" + field[0].upper() + field[1:]] = statistics.fmean(r[field] for r in baseline) if baseline else 0
    return metrics, entries
