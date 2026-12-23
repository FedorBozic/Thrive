"""Offline phosphorus tracer for the Thrive evolution lab. No state is written to a game world."""
import math
import statistics
from typing import NamedTuple


class Scenario(NamedTuple):
    access: float = 1.0
    replacements: float = 1.0
    recovery: float = 1.0


# Change just one assumption in each comparison. Only replacement births scale with turnover.
SCENARIOS = {"Reference": Scenario(), "NoRecycling": Scenario(recovery=0),
             "Access10": Scenario(access=0.10), "Access5": Scenario(access=0.05),
             "Turnover30": Scenario(replacements=3), "Turnover100": Scenario(replacements=10)}


class Stock(NamedTuple):
    water: float
    live: float
    dom: float = 0
    pom: float = 0
    food: float = 0


def portion(amount, total):
    if not 0 <= amount <= total + 1e-12:
        raise ValueError("Invalid transfer fraction in phosphorus ledger")
    return min(1, amount / total) if total else 0


def check_balance(left, right, context):
    if not math.isclose(left, right, rel_tol=1e-9, abs_tol=1e-12):
        raise ValueError(f"Phosphorus imbalance at {context}: {left} vs {right}")


def water_links(sites, minerals):
    """Rebuild MarineChemistry's simultaneous exchanges using the diagnostic gradients."""
    observed = dict.fromkeys(sites, 0.0)
    links = []
    for i, site in sites.items():
        for j in site["Adjacent"]:
            if j <= i:
                continue
            other = sites[j]
            vertical = site["Region"] == other["Region"] and site["Top"] != other["Top"]
            raised = vertical and (minerals[i]["upwelling"] or minerals[j]["upwelling"])
            rate = 0.35 if raised else 0.08
            if "inputPhosphate" in minerals[i]:
                pair = {minerals[i]["biome"], minerals[j]["biome"]}
                rate = 0.001
                if pair.intersection(("Epipelagic", "Mesopelagic", "Bathypelagic", "Abyssopelagic", "IceShelf")):
                    if vertical:
                        rate = 0.0004375 if raised else 0.0001
                elif pair.intersection(("Tidepool", "Estuary")):
                    rate = 0.01
            fraction = rate / max(len(site["Adjacent"]), len(other["Adjacent"]))
            links.append((i, j, fraction))
            delta = fraction * (minerals[j]["openingPhosphate"] - minerals[i]["openingPhosphate"])
            observed[i] += delta
            observed[j] -= delta
    for i, delta in observed.items():
        check_balance(delta, minerals[i]["exchangePhosphate"], f"water exchange in patch {i}")
    return links


def organic_fate(stock, r, rates):
    """Apply the measured carbon flows to the phosphorus carried by each organic pool."""
    taken = stock.dom * portion(r["consumedDOM"], r["OpeningDOM"])
    digested = stock.pom * portion(r["hydrolysed"], r["OpeningPOM"])
    shared = digested * portion(r["sharedDOM"], r["hydrolysed"])
    dom = stock.dom - taken
    pom = stock.pom - digested
    mineralised = dom * rates["DissolvedLoss"] + pom * rates["ParticleLoss"]
    mobile = (dom * (1 - rates["DissolvedLoss"]) + pom * rates["Dissolution"],
              pom * (1 - rates["ParticleLoss"] - rates["Dissolution"]))
    return mobile, mineralised, shared, taken + digested - shared


def route_organics(reservoirs, routes, rates):
    """Convert each carbon export to a share of its donor's pre-transport pool."""
    fractions = []
    for source, target, phase, amount in routes:
        donor = reservoirs[source]
        particles = donor["OpeningPOM"] - donor["hydrolysed"]
        if phase == 0:
            available = ((donor["OpeningDOM"] - donor["consumedDOM"]) * (1 - rates["DissolvedLoss"]) +
                         particles * rates["Dissolution"])
        else:
            available = particles * (1 - rates["ParticleLoss"] - rates["Dissolution"])
        fractions.append((source, target, phase, portion(amount, available)))
    return fractions


def local_budget(stock, nutrient, mineral, reservoir, rates, soluble, scenario):
    """Only opening water is accessible. Unpaid demand never creates recyclable material."""
    extra = nutrient["replacementP"] * (scenario.replacements - 1)
    demand = nutrient["demandP"] + extra
    accessible = stock.water * scenario.access
    uptake = min(demand, accessible)

    # The observed cohort mix is fixed. Redistribute actual atoms across that mix rather
    # than minting P when phenotype costs change or cells divide with a shortfall.
    structure = nutrient["livingP"] + demand
    factor = (stock.live + uptake) / structure if structure else 0
    live = nutrient["selectedP"] * factor
    cutoff = nutrient["cutoffP"] * factor
    debris = (nutrient["debrisP"] + extra) * factor
    prey = nutrient["preyP"] * factor
    check_balance(stock.live + uptake, live + debris + prey + cutoff, "cell production")

    # Replay net negative events as fractional flushing and positive ones as loads.
    # Mineral opening is after those events. It must never reset the carried stock.
    previous = nutrient["openingP"]
    change = mineral["openingPhosphate"] - previous
    flush = (stock.water - uptake) * portion(max(0, -change), previous)
    load = max(0, change)
    mobile, mineralised, shared, eaten = organic_fate(stock, reservoir, rates)
    release = mineralised + stock.food
    return dict(opening=stock.water, living=stock.live, openingDOM=stock.dom, openingPOM=stock.pom,
                openingFood=stock.food, accessible=accessible, demand=demand, uptake=uptake,
                shortfall=demand - uptake, selected=live, debris=debris, cutoff=cutoff, prey=prey,
                consumed=eaten, food=eaten + prey, mineralised=mineralised, recovered=release * scenario.recovery,
                withheld=release * (1 - scenario.recovery), load=load, flushed=flush,
                beforeMix=stock.water - uptake - flush + load, exchange=0.0, organicExchange=0.0,
                dom=shared + debris * soluble, pom=debris * (1 - soluble),
                movement=0.0, removed=0.0), mobile


def move_cells(rows, cohorts, adjustments, transfers, player, density_transfers=()):
    """Carry a species' share of selected biomass through adjustments and migration."""
    cells = {}
    for (patch, species), (count, weight) in cohorts.items():
        cells[patch, species] = [count, rows[patch]["selected"] * weight]
    for change in adjustments:
        patch = change["Patch"]
        count, held = cells.get((patch, player), (0, 0))
        if count != change["Selected"] or change["Adjusted"] < 0:
            raise ValueError("Inconsistent player adjustment in phosphorus ledger")
        # Added cells have no external supply. Keep losses distinct from mortality.
        removed = held * portion(max(0, count - change["Adjusted"]), count)
        cells[patch, player] = [change["Adjusted"], held - removed]
        rows[patch]["removed"] += removed
    concentrations = {(m["From"], m["To"], m["ID"]): m for m in density_transfers}
    for move in transfers:
        src, dst, species = move["From"], move["To"], move["ID"]
        count, held = cells.get((src, species), (0, 0))
        moved = move["Moved"]
        if "Delivery" in move:
            departed = held * portion(moved, count)
            amount = departed * move["Delivery"]
            rows[src]["removed"] += departed - amount
            cells[src, species] = [count - moved, held - departed]
            moved *= move["Delivery"]
        elif move.get("DepartureLimit", 0) > 0:
            if not moved:
                continue
            # A new sample can have as many representatives as its donor. Tag only
            # the departing share and remove the undelivered part from the sampled water.
            route = concentrations[src, dst, species]
            departed = held * portion(route["Departed"], route["Before"])
            amount = departed * route["Delivery"]
            rows[src]["removed"] += departed - amount
            cells[src, species] = [count, held - departed]
        else:
            amount = held * portion(moved, count)
            cells[src, species] = [count - moved, held - amount]
        target = cells.setdefault((dst, species), [0, 0])
        target[0] += moved
        target[1] += amount
        rows[src]["movement"] -= amount
        rows[dst]["movement"] += amount
    for row in rows.values():
        row["live"] = 0.0
    for (patch, _), (_, held) in cells.items():
        rows[patch]["live"] += held


def cohort_weights(accounting):
    prices = {(r["Patch"], r["ID"], r["Founder"]): r["PhosphateCost"]
              for r in accounting["Nutrients"]["Cohorts"]}
    totals, selected = {}, {}
    for r in accounting["Outcomes"]:
        i, species, count = r["Patch"], r["ID"], r["Population"]
        weight = prices[i, species, r["Founder"]] * count
        if r.get("FoundingDensity") is not None and r["Opening"]:
            weight *= r["FoundingDensity"] / r["Opening"]
        totals[i] = totals.get(i, 0) + weight
        cohort = selected.setdefault((i, species), [0, 0])
        cohort[0] += r.get("SettledDensity", count)
        cohort[1] += weight
    return {key: (count, portion(weight, totals[key[0]])) for key, (count, weight) in selected.items()}


def settle(rows, stocks, mobile, links, routes, minerals):
    """Transport from a frozen snapshot, then add new debris and recovered phosphate."""
    for src, dst, fraction in links:
        amount = (rows[src]["beforeMix"] - rows[dst]["beforeMix"]) * fraction
        rows[src]["exchange"] -= amount
        rows[dst]["exchange"] += amount
    exports = {i: [0.0, 0.0] for i in rows}
    for src, dst, phase, fraction in routes:
        amount = mobile[src][phase] * fraction
        exports[src][phase] += amount
        rows[dst][("dom", "pom")[phase]] += amount
        rows[src]["organicExchange"] -= amount
        rows[dst]["organicExchange"] += amount

    closing = {}
    for i, row in rows.items():
        mineral = minerals[i]
        # Fresh input arrives after exchange. Keep the old zero-source ledger readable.
        supply = mineral.get("inputPhosphate", 0)
        row["load"] += supply
        mixed = row["beforeMix"] + row["exchange"] + supply
        # Preserve the observed partition fraction under the same iron oxidation.
        fraction = portion(mineral["lostPhosphate"],
                           mineral["openingPhosphate"] + mineral["exchangePhosphate"] + supply)
        row["sorbed"] = mixed * fraction
        row["closing"] = mixed - row["sorbed"] + row["recovered"]
        row["observed"] = mineral["dissolvedPhosphate"]
        for phase, name in enumerate(("dom", "pom")):
            held = mobile[i][phase] - exports[i][phase]
            if held < -1e-12:
                raise ValueError("Phosphorus export exceeds donor inventory")
            row[name] += max(0, held)
        end = Stock(row["closing"], row["live"], row["dom"], row["pom"], row["food"])
        if any(not math.isfinite(x) or x < 0 for x in end):
            raise ValueError(f"Invalid phosphorus stock in patch {i}")
        inputs = sum(stocks[i]) + row["load"] + row["exchange"] + row["organicExchange"] + row["movement"]
        losses = row["flushed"] + row["sorbed"] + row["removed"] + row["cutoff"] + row["withheld"]
        check_balance(inputs, sum(end) + losses, f"patch {i}")
        row["residual"] = inputs - (sum(end) + losses)
        closing[i] = end
    for field in ("exchange", "organicExchange", "movement"):
        check_balance(math.fsum(r[field] for r in rows.values()), 0, field)
    return closing


class PhosphorusLedger:
    """One per world, reconstructed from the beginning on resume and report-only runs."""

    def __init__(self, reference_quota):
        self.reference_quota = reference_quota
        self.initial_costs = {}
        self.stocks = {}
        self.generation = 0

    def advance(self, sample, budgets, balances, entries, routes):
        if not budgets:
            if self.generation:
                raise ValueError("Missing phosphorus interval")
            if sample.get("Generation") == 0 and all("PhosphateCost" in s for s in sample["Species"]):
                # Even the first split can change quotas. Value the existing cells before mutation.
                costs = {s["ID"]: s["PhosphateCost"] for s in sample["Species"]}
                self.initial_costs = {
                    p["ID"]: math.fsum(count * costs[int(species)] for species, count in p["Population"].items()
                                       if count) for p in sample["Patches"]}
            return {}, []
        if sample["Generation"] != self.generation + 1:
            raise ValueError("Non-consecutive phosphorus intervals")
        nutrients = {n["patch"]: n for n in budgets}
        minerals = {m["patch"]: m for m in balances}
        reservoirs = {r["patch"]: r for r in entries}
        sites = {s["ID"]: s for s in sample["Reservoir"]["Sites"]}
        if any(rows.keys() != sites.keys() for rows in (nutrients, minerals, reservoirs)):
            raise ValueError("Inconsistent phosphorus patch set")

        accounting = sample["Accounting"]
        rates = sample["Reservoir"]["Rates"]
        soluble = accounting["OrganicMatter"]["Rates"]["Soluble"]
        links = water_links(sites, minerals)
        fractions = route_organics(reservoirs, routes, rates)
        cohorts = cohort_weights(accounting)
        if not self.generation:
            if self.initial_costs.keys() != sites.keys():
                raise ValueError("Missing initial phosphorus census")
            scale = self.reference_quota / accounting["Nutrients"]["ReferencePhosphate"]
            # The starting cells already exist. Primordial organic carbon has no confirmed P.
            initial = {i: Stock(n["openingP"], self.initial_costs[i] * scale) for i, n in nutrients.items()}
        metrics, records, next_stocks = {}, [], {}
        for name, scenario in SCENARIOS.items():
            opening = self.stocks[name] if self.generation else initial
            rows, mobile = {}, {}
            for i, n in nutrients.items():
                rows[i], mobile[i] = local_budget(opening[i], n, minerals[i], reservoirs[i], rates, soluble, scenario)
            move_cells(rows, cohorts, accounting["Adjustments"], accounting["Transfers"], sample["Player"],
                       accounting.get("DensityTransfers", ()))
            next_stocks[name] = settle(rows, opening, mobile, links, fractions, minerals)
            for i, row in rows.items():
                records.append(dict(seed=sample["Seed"], generation=sample["Generation"], patch=i,
                                    biome=nutrients[i]["biome"], scenario=name, **row))
            metrics["pShort" + name] = sum(r["shortfall"] > 0 for r in rows.values())
            if name == "Reference":
                for field in ("closing", "recovered", "live", "dom", "pom", "food", "uptake", "shortfall"):
                    metrics["p" + field.capitalize()] = statistics.fmean(r[field] for r in rows.values())
        self.generation += 1
        self.stocks = next_stocks
        return metrics, records
