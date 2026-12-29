"""Compare matched live pursuits with the opening Auto-Evo injector schedule."""
import argparse
import csv
import json
import math
from itertools import product
from pathlib import Path
from statistics import mean, median


DESIGNS = ("rest", "passive", "flagellum", "crawl")
DAY = 60
CYCLE = 2.5


def require(condition, key):
    if not condition:
        raise ValueError(f"Invalid motility observation {key}")


def wounded_target(plan, h, p, duration, interval, closing, search, alignment, scale, histories=None):
    """Independently follow the HP of a 50 HP target down each possible path in the single-site trials."""
    def power(role):
        requested = plan[role + "Movement"]
        return plan.get(role + "Paid", requested) / requested if requested else 1

    aim = (h ** 2 + (6 * scale) ** 2) / (h ** 2 + (6 * scale) ** 2 + p ** 2)
    revised = plan["InjectorVersion"] >= 5
    recovery = plan["InjectorVersion"] >= 6
    habitat = plan["InjectorVersion"] >= 7
    banks = habitat and plan.get("Habitat") == "Tidepool"
    confinement = (1 - 32 / 95) * min(1, 20 * h * 0.5 / scale / 32) if banks else 0
    flow = plan["CurrentSpeed"] / 1.5 if revised else 1
    broad = max(0, min(1, 1 - plan.get("InverseScale", 0.5) / 0.5))
    drift = 6 * scale * max(0, flow - 1) * broad if habitat else 0
    pursuit = (0.5 * h) / (0.5 * h + drift) if drift else 1
    anchored = 1
    if recovery and flow > 1:
        anchored = ((0.5 * h) ** 2 + (6 * scale) ** 2) / ((0.5 * h) ** 2 + (6 * scale * flow) ** 2)
    healing = 1
    if recovery and "PreyAvailable" in plan:
        capacity = plan["PreyCapacity"]
        deficit = plan["PreyMovement"] / DAY - plan["PreyAvailable"]
        if capacity <= 0:
            healing = 0
        elif deficit > 0:
            seconds = (capacity - min(0.9, 0.9 * capacity)) / deficit
            healing = min(1, max(0, (seconds - 5) / (DAY - 5)))
    hunter_attached = 0.9 if plan["Hunter"] == "crawl" else 0
    approach = h ** 2 / (h ** 2 + (6 * scale) ** 2) * (1 - 0.75 * hunter_attached)
    nearby = -math.expm1(-math.pi * 625 / 95 ** 2)
    initial = nearby * approach * closing * aim
    swept = 0
    if revised and approach:
        distance = min(95, 20 * h * 0.5 / scale) * min(1, 0.25 / h) ** 2 / (1 + 0.2 * flow)
        additional = max(0, 50 * distance / 95 ** 2 - 2 * search * alignment / approach)
        swept = (1 - nearby) * -math.expm1(-additional) * approach * closing * aim
    ongoing = DAY * search * alignment * closing * aim / 10
    ready = power("Hunter") ** 2
    held = math.exp(-interval / (duration * ready)) if ready else 0
    delay = distance = 0
    if h > 0:
        distance = max(0, h - p) * 0.5 * CYCLE / scale
        uncertainty = 2.6 * (1 + flow) / 2
        trip = 2.6 * scale / (h * 0.5)
        delay = trip + CYCLE / power("Hunter")

    attached = plan.get("Attached", 0.9) if plan["Prey"] == "crawl" else 0
    interrupted = banks or plan.get("Habitat") == "Vents"
    returns = {}

    def protected(damage, gap):
        if not habitat or not attached:
            return float(damage == 12.5)
        if damage == 25 and gap < 2:
            return 0
        if not interrupted:
            return 1
        # Level two in both interrupted habitats. Recovery takes 3 + 2 seconds.
        return 0.6 + (float(damage == 12.5) - 0.6) * math.exp(-gap / (5 * 0.6))

    def strike(hp, damage, time, chance, difficult=None):
        nonlocal shots, kills, waiting
        shots += chance
        hp -= damage
        if hp <= 0:
            kills += chance
            if histories is not None:
                deaths[time] = deaths.get(time, 0) + chance
            return
        returned, late, retry_factor, keep_aim = returns[damage]
        retry = retry_factor if difficult else 1
        delayed = late * (1 - keep_aim if difficult is False else retry)
        for gap, probability in ((interval, held + returned * retry - delayed), (interval + delay, delayed)):
            healed = hp + max(0, gap - 5) * regeneration
            if probability and healed < 50 and time + gap < DAY:
                waiting += chance * probability * (gap - interval)
                defended = protected(damage, gap)
                for hit, part in ((25, 1 - defended), (12.5, defended)):
                    if part:
                        strike(healed, hit, time + gap, chance * probability * part, gap > interval)

    paths = []
    details = {}
    postures = ((1 - attached, 25, hunter_attached), (attached, 12.5, 1 - hunter_attached))
    for fraction, hit, difference in postures:
        if not fraction and not (habitat and attached):
            continue
        relative = flow * difference if revised else 0
        returned = quick = later = 0
        keep_aim = power("Hunter") if revised else 0
        if h > 0:
            crossing = (1 - power("Prey")) * aim * min(1, p / max(h, 6 * scale))
            returned = (1 - held) * (distance + uncertainty * crossing) / (distance + uncertainty)
            quick = returned * ready * min(1, interval / trip) / (1 + relative * (1 - power("Hunter")))
            if recovery and crossing and hit == 25:
                trips = max(0, CYCLE / (2 * trip) - 1)
                later = (1 - held - returned) * (1 - difference) * (1 - (1 - crossing) ** trips)
            later += (1 - held - returned - later) * confinement * aim * min(1, CYCLE / (2 * trip))
        if later > 0:
            keep_aim *= (returned - quick) / (returned - quick + later)
            returned += later
        late = returned - quick
        retry_factor = (distance + 2.6) / (distance + 2.6 + relative * 6 * delay)
        returns[hit] = returned, late, retry_factor, keep_aim

    def search_factor(hit):
        if plan["InjectorVersion"] < 8:
            return 1
        if banks:
            if plan["Hunter"] != "flagellum" or plan["Prey"] != "flagellum":
                return 1
            turns = min(confinement, (1 - 32 / 95) * min(1, 20 * p / scale / 32))
            return 1 / (1 - turns * (1 - alignment * closing * aim))
        if not drift:
            return 1
        displacement = 20 * drift / scale / 47.5
        fixed = 1 / (1 + displacement)
        if hit == 12.5:
            return hunter_attached + (1 - hunter_attached) * fixed
        shear = min(3, plan["CurrentSpeed"] * plan["InverseScale"] * math.sqrt(plan["Chaoticness"]))
        shared = (1 + shear) / (1 + shear + displacement * shear)
        return hunter_attached * fixed + (1 - hunter_attached) * shared

    direct = 0
    for fraction, hit, difference in postures:
        if not fraction:
            continue
        returned, late, retry_factor, keep_aim = returns[hit]
        shots = kills = waiting = 0
        if histories is not None:
            deaths = {}
        for chance, regeneration in ((healing, 1.5), (1 - healing, 0)):
            if chance:
                strike(50, hit, 0, chance)
        approach_factor = 1 - difference * (1 - anchored) if hit == 12.5 else 1
        kept = 1 - difference * (1 - pursuit) if hit == 12.5 else 1
        extra = swept * (1 - difference * (1 - 25 / (25 + 120 * flow)))
        direct += fraction * approach_factor * initial * kept
        chance = (initial + extra) * kept
        chance /= 1 - confinement * (1 - chance * approach_factor)
        weight = fraction * approach_factor
        paths.append(dict(Weight=weight, SearchFactor=search_factor(hit), Opening=chance,
                          Occupied=shots * interval + waiting, Shots=shots, Kills=kills, Waiting=waiting,
                          Late=late, Returned=returned))
        if histories is not None:
            # Time is relative to the first hit. Preserve its posture for weighting
            # the opening and ordinary search separately in the saved-pair diagnostic.
            histories.append(dict(paths[-1], Deaths=deaths))
        if hit == 12.5:
            details.update(ProtectedLate=late, ProtectedRetry=retry_factor)
        else:
            details.update(FreeLate=late, FreeRetry=retry_factor)

    used = sum(r["Weight"] * r["Opening"] * r["Occupied"] for r in paths)
    scale_opening = DAY / max(DAY, used)
    busy = sum(r["Weight"] * r["SearchFactor"] * r["Occupied"] for r in paths)
    available = max(0, DAY - used) / (DAY + ongoing * busy)
    opening = sum(r["Weight"] * r["Opening"] * scale_opening for r in paths)
    exposure = sum(r["Weight"] for r in paths)
    ready_search = ongoing * sum(r["Weight"] * r["SearchFactor"] for r in paths)
    starts = opening + ready_search * available

    def attacks(path):
        return path["Weight"] * (path["Opening"] * scale_opening + path["SearchFactor"] * ongoing * available)

    def daily(field):
        return sum(attacks(r) * r[field] for r in paths)

    protected = 0
    if attached:
        protected = attacks(paths[-1]) / starts
    returned = daily("Returned") / starts
    initial = direct
    return dict(Opening=opening, Sustained=ready_search * available, ReadySearch=ready_search,
                Interception=aim, HealingFraction=healing, ApproachExposure=exposure,
                Available=available, Bouts=starts, Duration=duration, Retention=held + returned,
                Initial=initial * scale_opening, Swept=opening - initial * scale_opening, Held=held,
                Returned=returned, Delayed=daily("Late") / starts, DelaySeconds=delay, Waiting=daily("Waiting"),
                Fatal=daily("Kills") / starts, Shots=daily("Shots"), Kills=daily("Kills"),
                KeepAim=keep_aim, Protected=protected, **details)


def factors(plan, *, histories=None):
    """Decompose the default single front site, optionally recording each lethal delay."""
    def speed(role):
        desired = plan[role + "Speed"] * (0 if plan[role] == "rest" else 0.5)
        if "HunterAvailable" not in plan:
            return desired
        requested = plan[role + "Movement"]
        reassembly = plan["Reassembly"] if role == "Hunter" else 0
        available = plan[role + "Available"] * DAY
        paid = min(requested, max(0, available - reassembly))
        require(math.isclose(paid, plan[role + "Paid"], abs_tol=1e-5), (role, plan))
        require(reassembly <= max(0, available) + 1e-5, plan)
        return desired * paid / requested if requested else desired

    h, p = speed("Hunter"), speed("Prey")
    surplus = plan.get("HunterAvailable", plan.get("Surplus", 1))
    version = plan.get("InjectorVersion", 1)
    require(version in (1, 2, 3, 4, 5, 6, 7, 8), plan)
    if version >= 2:
        scale = 0.016910714
        pursuit = 0.25 * h ** 2 / (h ** 2 + 0.25 ** 2)
        closing = (h + 6 * scale) / (h + 6 * scale + p)
        duration = (3.5 + 4 * pursuit) * closing / (1 + h / 0.25)
        search = 0.15 + 1.5 * pursuit
        alignment = (0.25 + 0.5 * pursuit) * (1 - 0.75 * 0.9 if plan["Hunter"] == "crawl" else 1)
        encounters = search * alignment * closing ** 3 / 10
    else:
        pursuit = 0.25 * h / (h + 6)
        closing = (h + 6) / (h + 6 + 0.25 * p)
        duration = (3.5 + 4 * pursuit) * closing
        search = 0.1 + p / (p + 6) + 2 * pursuit
        alignment = 0.25 + 0.5 * pursuit
        encounters = search * alignment * closing / 10
    if surplus <= 0:
        return dict(Bouts=0, Duration=duration, Retention=None, Shots=0, Kills=0)
    interval = CYCLE + max(0, 0.25 / surplus - 1.34)
    if version >= 4:
        search = max(0.15, search * 0.25 / max(0.25, h))
        result = wounded_target(plan, h, p, duration, interval, closing, search, alignment, scale, histories)
        return dict(result, ActivitySpeed=h, Pursuit=pursuit, Search=search, Alignment=alignment, Closing=closing)

    held = math.exp(-interval / duration)
    returned = 0
    if version >= 2:
        distance = 0.5 * max(h - p, 0) * max(5 - interval, 0) / scale
        returned = (1 - held) * distance / (distance + 2.6)
    retention = held + returned

    # A level-one adhesive crawler is protected for 90% of seafloor encounters.
    attached = 0.9 if plan["Prey"] == "crawl" else 0
    fatal = (1 - attached) * retention + attached * retention ** 3
    shots = 1 + retention + attached * (retention ** 2 + retention ** 3)
    available = 1 / (1 + encounters * shots * interval)
    starts = DAY * encounters * available
    return dict(ActivitySpeed=h, Pursuit=pursuit, Search=search, Alignment=alignment, Closing=closing,
                Available=available, Bouts=starts, Duration=duration, Retention=retention,
                Held=held, Returned=returned, Fatal=fatal, Shots=starts * shots, Kills=starts * fatal)


def schedule(plan):
    """Check the decomposition against production before using it for any sensitivity estimates."""
    detail = factors(plan)
    for value, expected in ((detail["Shots"], plan["Shots"]), (detail["Kills"], plan["Kills"]),
                            (0.25 * plan["Shots"], plan["Reassembly"])):
        require(math.isclose(value, expected, rel_tol=1e-5), (plan, value, expected))
    return dict(plan, Bouts=detail["Bouts"], Duration=detail["Duration"], Retention=detail["Retention"])


def validate_trial(row, key):
    """Check a live encounter and flatten its participant and pursuit records in place."""
    require(0 < row["Seconds"] <= DAY and 0 <= row["Near"] <= row["Seconds"], key)
    require(0 <= row["Pursuit"] <= row["Seconds"] and 0 <= row["Outside"] <= row["Seconds"], key)
    require(row["Seconds"] == DAY or row["Kill"] or row["LostPrey"] or row["LostHunter"], key)
    require(0 <= row["Bouts"] <= min(row["Shots"], row["Contacts"]), key)
    require((row["FirstShot"] > 0) == (row["Shots"] > 0), key)
    require((row["SecondShot"] > 0) == (row["Shots"] >= 2), key)
    require(not row["Kill"] or row["Shots"] > 0, key)
    for actor in ("Attacker", "Target"):
        for name, value in row.pop(actor).items():
            require(value >= 0 and math.isfinite(value), (key, actor, name))
            row[actor + name] = value
    require(row["TargetReassembly"] == 0, key)
    # End at the lethal hit or the time limit. The last cycle can be partly unpaid.
    require(-0.001 <= 0.25 * row["Shots"] - row["AttackerReassembly"] <= 0.251, key)
    if trace := row.pop("Trace", None):
        require(0 <= trace["Chasing"] <= row["Pursuit"], key)
        require((trace["SecondHealth"] > 0) == (row["Shots"] >= 2), key)
        require(not trace["ArmedFacing"] or trace["Facing"], key)
        require(not row["Kill"] or 1 <= trace["LastBoutShots"] <= row["Shots"], key)
        require(not set(trace).intersection(row), key)
        row.update(trace)


def read(path, powered, still=False, forecasts_only=False):
    plans, fuel, trials = {}, {}, {}
    with path.open(encoding="utf-8-sig") as stream:
        for line in stream:
            # gdUnit may also echo console text in the individual test reports.
            kind, _, data = line.partition("Godot /out: ")[2].partition(" ")
            if kind not in ("MotilityPlan", "MotilityFuel", "MotilityTrial"):
                continue
            if forecasts_only and kind == "MotilityTrial":
                continue
            row = json.loads(data)
            pair = row["Hunter"], row["Prey"]
            if kind == "MotilityFuel":
                require(pair not in fuel, pair)
                fuel[pair] = row
                continue
            if kind == "MotilityPlan":
                require(pair not in plans and row["SecondsPerDay"] == DAY, pair)
                plans[pair] = schedule(row)
                continue
            seed = row["Seed"]
            key = (*pair, seed)
            require(key not in trials and row["Powered"] == powered and row["Close"] == (seed <= 112), key)
            require(row.get("Still", False) == still, key)
            validate_trial(row, key)
            trials[key] = row

    require(plans.keys() == set(product(DESIGNS, repeat=2)), path)
    require(fuel.keys() == plans.keys(), path)
    if not forecasts_only:
        require(trials.keys() == set(product(DESIGNS, DESIGNS, range(101, 149))), path)
    return plans, fuel, trials


def summarize(rows, plan):
    def total(field):
        return sum(r[field] for r in rows)

    def count(field):
        return sum(r[field] > 0 for r in rows)

    seconds = total("Seconds")
    hit = [r for r in rows if r["FirstShot"]]
    # Right-censor a first contact still ongoing at the time limit before the next shot is due.
    known = [r for r in hit if r["Left"] or r["Hold"] >= CYCLE - 1e-5]
    retained = sum(r["Hold"] >= CYCLE - 1e-5 for r in known)
    gaps = [r["SecondShot"] - r["FirstShot"] for r in hit if r["SecondShot"]]
    reacquired = sum(r["Left"] and r["SecondShot"] > r["FirstShot"] + r["Hold"] + 1e-4 for r in hit)
    inside = seconds - total("Outside")
    return dict(Hunter=plan["Hunter"], Prey=plan["Prey"], Powered=rows[0]["Powered"], Close=rows[0]["Close"],
                Trials=len(rows), Seconds=seconds, Pursued=count("Pursuit"), Reached=count("Contacts"),
                Hit=len(hit), Kills=total("Kill"), OtherPreyDeaths=total("LostPrey"), HunterDeaths=total("LostHunter"),
                Survival=1 - (total("Kill") + total("LostPrey")) / len(rows), Shots=total("Shots"),
                Bouts=total("Bouts"), FirstHitMedian=median(r["FirstShot"] for r in hit) if hit else None,
                HoldMedian=median(r["Hold"] for r in hit) if hit else None,
                SecondHits=len(gaps), Reacquired=reacquired, GapMedian=median(gaps) if gaps else None,
                RetentionKnown=len(known), Retained=retained, NearFraction=total("Near") / seconds,
                OutsideFraction=total("Outside") / seconds, HunterAttached=total("AttackerAttached") / seconds,
                PreyAttached=total("TargetAttached") / seconds, HunterLowATP=total("AttackerLowATP") / seconds,
                PreyLowATP=total("TargetLowATP") / seconds, HunterTravel=total("AttackerDistance") / seconds,
                PreyTravel=total("TargetDistance") / seconds, HunterMovement=DAY * total("AttackerMovement") / seconds,
                PreyMovement=DAY * total("TargetMovement") / seconds,
                Reassembly=DAY * total("AttackerReassembly") / seconds,
                ShotsPerDay=DAY * total("Shots") / seconds, KillsPerDay=DAY * total("Kill") / seconds,
                KillsPerDayInside=DAY * total("Kill") / inside if inside else None,
                BoutsPerDay=DAY * total("Bouts") / seconds,
                **{"Plan" + k: v for k, v in plan.items() if k not in ("Hunter", "Prey") and not rows[0]["Close"]})


def compare(glucose, powered):
    plans, fuel, normal = read(glucose, False)
    other, companion, control = read(powered, True)
    require(plans == other, "different schedules across energy controls")
    require(fuel == companion, "different glucose budgets across energy controls")
    positions = {}
    trials, summary, paired, changes = [], [], [], []
    for h, p, close in product(DESIGNS, DESIGNS, (False, True)):
        seeds = range(101, 113) if close else range(113, 149)
        for panel in (normal, control):
            rows = [panel[h, p, seed] for seed in seeds]
            for row in rows:
                point = row["X"], row["Z"]
                require(positions.setdefault(row["Seed"], point) == point, row["Seed"])
            trials.extend(rows)
            plan = plans[h, p]
            if panel is normal:
                plan = schedule(plan | fuel[h, p])
            summary.append(summarize(rows, plan))
        for field in ("Kill", "Shots", "AttackerMovement", "TargetMovement"):
            delta = [control[h, p, s][field] - normal[h, p, s][field] for s in seeds]
            paired.append(dict(Hunter=h, Prey=p, Close=close, Field=field, MeanChange=mean(delta),
                               Increased=sum(x > 0 for x in delta), Decreased=sum(x < 0 for x in delta),
                               Tied=delta.count(0)))
        for panel in (normal, control):
            for role, reference in (("Hunter", ("passive", p)), ("Prey", (h, "passive"))):
                if reference == (h, p):
                    continue
                delta = [panel[h, p, s]["Kill"] - panel[reference + (s,)]["Kill"] for s in seeds]
                changes.append(dict(Hunter=h, Prey=p, Powered=panel is control, Close=close, ChangedRole=role,
                                    KillsGained=delta.count(1), KillsLost=delta.count(-1), Tied=delta.count(0)))
    # Weight each forecast by the same live time at risk as its corresponding pair.
    hunters = []
    for h, powered_arm, close in product(DESIGNS, (False, True), (False, True)):
        def matches(row):
            return row["Hunter"] == h and row["Powered"] == powered_arm and row["Close"] == close

        rows = list(filter(matches, trials))
        plan = dict(Hunter=h, Prey="all")
        if not close:
            pairs = list(filter(matches, summary))
            seconds = sum(r["Seconds"] for r in pairs)
            for field in ("Bouts", "Shots", "Kills", "Reassembly", "HunterMovement", "PreyMovement"):
                plan[field] = sum(r["Plan" + field] * r["Seconds"] for r in pairs) / seconds
        hunters.append(summarize(rows, plan))
    return {"trials": trials, "summary": summary, "hunters": hunters, "pairs": paired, "versus_passive": changes}


def speed_diagnostics(path, plans):
    lanes = {}
    for line in path.read_text(encoding="utf-8-sig").splitlines():
        if "Godot /out: MotilityLane " in line:
            row = json.loads(line.partition("MotilityLane ")[2])
            h = row["Hunter"]
            require(h not in lanes and len(row["Forward"]) == 6, h)
            require(math.isclose(row["Score"], plans[h, "passive"]["HunterSpeed"], rel_tol=1e-5), h)
            travel = row.pop("Forward")
            row.update({f"Second{i}": v for i, v in enumerate(travel, 1)})
            row["LateSpeed"] = mean(travel[-2:])
            row["ScorePerSpeed"] = row["Score"] / row["LateSpeed"]
            lanes[h] = row
    require(set(lanes) == set(DESIGNS[1:]), "missing straight runs")
    crawl = lanes["crawl"]

    # Keep the same prey, budget, escape term inputs and weapon. Both empirical unit conversions
    # are illustrations for this body at full sustained input, not proposed coefficients.
    scores = {h: row["Score"] for h, row in lanes.items()}
    for anchor in ("passive", "flagellum", "unscaled"):
        scale = 1 if anchor == "unscaled" else lanes[anchor]["ScorePerSpeed"]
        scores["crawl_" + anchor] = ((1 - crawl["Crawling"]) * crawl["Swimming"] +
                                     crawl["Crawling"] * crawl["CrawlSpeed"] * scale)
    rows = []
    for p in DESIGNS:
        for label, speed in scores.items():
            plan = plans[label.split("_")[0], p]
            rows.append(dict(Hunter=label, Prey=p, Speed=speed, **factors(plan | {"HunterSpeed": speed})))
    return list(lanes.values()), rows


def pursuit(rows):
    def total(name):
        return sum(r[name] for r in rows)

    def rate(name):
        return total(name) / total("Chasing") if total("Chasing") else None

    def typical(name):
        return median(r[name] for r in returns) if returns else None

    returns = [r for r in rows if r["Shots"] >= 2 and r["Longest"] > 0]
    misses = [r for r in rows if r["Contacts"] and not r["Shots"]]
    return dict(Trials=len(rows), Reached=sum(r["Contacts"] > 0 for r in rows), Hit=sum(r["Shots"] > 0 for r in rows),
                Missed=len(misses), AimedMisses=sum(r["Aimed"] for r in misses),
                FacingMisses=sum(r["ArmedFacing"] for r in misses), ChaseSeconds=total("Chasing"),
                PathSpeed=rate("Path"), TowardSpeed=rate("Toward"), ClosingSpeed=rate("Closing"),
                SecondHits=sum(r["Shots"] >= 2 for r in rows), Returned=len(returns),
                FocusLost=sum(r["DroppedFocus"] for r in returns), Disarmed=sum(r["Disarmed"] for r in returns),
                LongestMedian=typical("Longest"), BeyondMedian=typical("Beyond"),
                HalfSecondAway=sum(r["Longest"] >= 0.5 for r in returns),
                OneUnitAway=sum(r["Beyond"] >= 1 for r in returns),
                StillInjured=sum(r["SecondHealth"] < 50 for r in returns), ReturnKills=sum(r["Kill"] for r in returns),
                Kills=total("Kill"), SingleFinalHit=sum(r["Kill"] and r["LastBoutShots"] == 1 for r in rows))


def investigate(glucose, still):
    plans, fuel, live = read(glucose, False)
    other, budget, calm = read(still, False, True)
    require(plans == other and fuel == budget, "forecasts changed between current treatments")
    lanes, scores = speed_diagnostics(still, plans)
    for key, row in live.items():
        require(all(row[f] == calm[key][f] for f in ("X", "Z", "Close")), key)
        for entry in (row, calm[key]):
            require("Longest" in entry and not entry["LostHunter"] and not entry["LostPrey"], key)
    groups, paired = [], []
    for h, p, close in product(DESIGNS, (*DESIGNS, "all"), (False, True)):
        keys = [k for k, r in live.items() if k[0] == h and (p == "all" or k[1] == p) and r["Close"] == close]
        for panel in (live, calm):
            groups.append(dict(Hunter=h, Prey=p, Still=panel is calm, Close=close,
                               **pursuit([panel[k] for k in keys])))
        for field in ("Contacts", "Shots", "Kill"):
            delta = [int(calm[k][field] > 0) - int(live[k][field] > 0) for k in keys]
            paired.append(dict(Hunter=h, Prey=p, Close=close, Field=field, Gained=delta.count(1),
                               Lost=delta.count(-1), Tied=delta.count(0)))
    return dict(lanes=lanes, scores=scores, pursuits=groups, currents=paired, traces=[*live.values(), *calm.values()])


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("glucose", type=Path)
    parser.add_argument("control", type=Path, help="powered log, or the still-water log with --still")
    parser.add_argument("--still", action="store_true", help="analyse movement, aim and target returns")
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    tables = (investigate if args.still else compare)(args.glucose, args.control)
    args.output.mkdir(parents=True, exist_ok=True)
    for name, rows in tables.items():
        with (args.output / f"{name}.csv").open("w", newline="", encoding="utf-8") as stream:
            writer = csv.DictWriter(stream, fieldnames=dict.fromkeys(k for row in rows for k in row))
            writer.writeheader()
            writer.writerows(rows)
        print(name, len(rows))


if __name__ == "__main__":
    main()
