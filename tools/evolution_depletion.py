"""Compare one-day engulfment with immediate, delayed and absent replacement at matched starts."""
import argparse
import math
from collections import Counter
from itertools import product
from pathlib import Path
from statistics import mean, median

from evolution_motility import require
from evolution_replenished import DAY, GRID, forecast, read, write_tables


SEEDS = range(201, 209)
SCHEDULES = {0: "Immediate", 15: "Delayed", -1: "NoReplacement"}
TICKS = 20
FIELDS = ("Hunter", "Prey", "Growth", "Hunters", "Targets")


def exposure(key, row):
    """Replay removals and arrivals at the end of each step, checking the recorded risk set."""
    trace = row["Trace"]
    events = trace["Events"]
    hunters, prey, _, delay = key[-4:]
    duration = DAY * TICKS
    require(row["Opening"] == 0 and row["Captures"] == len(events) == row["Closing"] + row["Completed"], key)
    require(row["Recent"] == sum(e["Recent"] for e in events), key)
    require(len(trace["Start"]) == hunters + prey and len(trace["RoomTicks"]) == prey + 1, key)
    require(all(0 <= e["Hunter"] < hunters and -1 <= e["Original"] < prey for e in events), key)
    originals = [e["Original"] for e in events if e["Original"] >= 0]
    require(len(set(originals)) == len(originals), key)
    ticks = [e["Tick"] for e in events]
    require(ticks == sorted(ticks) and all(1 <= t <= duration for t in ticks), key)
    removals = Counter(ticks)
    original_losses = Counter(e["Tick"] for e in events if e["Original"] >= 0)
    free, old = prey, prey
    time = [0] * (prey + 1)
    catches = [0] * (prey + 1)
    for tick in range(1, duration + 1):
        time[free] += 1
        catches[free] += removals[tick]
        free -= removals[tick]
        old -= original_losses[tick]
        require(0 <= old <= free, (key, tick))
        if delay >= 0:
            free += removals[tick - delay * TICKS]
        require(free <= prey, (key, tick))

    require(time == trace["FreeTicks"] and free == row["Remaining"], key)
    room = trace["RoomTicks"]
    require(all(0 <= r <= hunters * t for r, t in zip(room, time)), key)
    require(math.isclose(sum(room) / TICKS + row["Blocked"], hunters * DAY, abs_tol=0.001), key)
    require(math.isclose(sum(room) / TICKS, row["Focus"] + row["Search"], abs_tol=0.001), key)
    require(max(trace["ModeTicks"], trace["ContactTicks"]) <= round(row["Focus"] * TICKS), key)
    return [dict(Free=n, Seconds=time[n] / TICKS, RoomSeconds=room[n] / TICKS, Captures=catches[n])
            for n in range(prey + 1)]


def check_starts(key, arms):
    """Replacement cannot affect the first capture, or either finite arm before its first refill."""
    immediate, delayed, closed = [r["Trace"] for r in arms]
    require(immediate["Start"] == delayed["Start"] == closed["Start"], (key, "start"))
    first = closed["Events"][:1]
    require(immediate["Events"][:1] == delayed["Events"][:1] == first, (key, "first capture"))
    until = (first[0]["Tick"] + 15 * TICKS) if first else DAY * TICKS
    require([e for e in delayed["Events"] if e["Tick"] <= until] ==
            [e for e in closed["Events"] if e["Tick"] <= until], (key, "before refill"))


def describe(row, bins):
    trace = row["Trace"]
    events = trace["Events"]
    original = sum(e["Original"] >= 0 for e in events)
    return dict(Captures=len(events), Original=original, Replacements=len(events) - original,
                Completed=row["Completed"], MealsAtEnd=row["Closing"], Remaining=row["Remaining"],
                First=events[0]["Tick"] / TICKS if events else None,
                Live=len(events) / row["Hunters"], OriginalLoss=original / row["Targets"],
                PreySeconds=sum(b["Free"] * b["Seconds"] for b in bins), EmptySeconds=bins[0]["Seconds"],
                RoomWithPrey=sum(b["RoomSeconds"] for b in bins[1:]), Blocked=row["Blocked"],
                Focus=row["Focus"], FocusInMode=trace["ModeTicks"] / TICKS,
                FocusInContact=trace["ContactTicks"] / TICKS, Low=row["Low"], Recent=row["Recent"],
                Starting=row["Starting"], Wraps=row["Wraps"], Releases=row["Releases"])


def summarize(rows):
    def total(field):
        return sum(r[field] for r in rows)

    hunters = total("Hunters")
    rate = [r["Live"] for r in rows]
    room = total("RoomWithPrey")
    return dict(HunterDays=hunters, Captures=total("Captures"), Originals=total("Original"),
                Replacements=total("Replacements"), Recent=total("Recent"), Live=total("Captures") / hunters,
                MedianSeed=median(rate), MinSeed=min(rate), MaxSeed=max(rate),
                OriginalLoss=total("Original") / total("Targets"),
                MeanFree=mean(r["PreySeconds"] for r in rows) / DAY,
                EmptyFraction=mean(r["EmptySeconds"] for r in rows) / DAY,
                BlockedFraction=total("Blocked") / (hunters * DAY), RoomWithPreyFraction=room / (hunters * DAY),
                PerRoomDay=total("Captures") * DAY / room if room else None,
                FocusSeconds=total("Focus"), FocusInMode=total("FocusInMode"), FocusInContact=total("FocusInContact"))


def analyze(plans, days):
    require(set(days) == {(*k, s, t) for k, s, t in product(GRID, SEEDS, SCHEDULES)}, "incomplete depletion grid")
    comparison, schedules, arenas, availability, events = [], [], [], [], []
    for key in GRID:
        design = dict(zip(FIELDS, key))
        plan = plans[key]
        model = forecast(plan)
        summary = dict(**plan, **model, AutoEvoLoss=plan["Killed"] / plan["PreyDensity"],
                       FullSupportLoss=model["FullSupport"] * plan["Hunters"] / plan["Targets"])
        for seed in SEEDS:
            check_starts((*key, seed), [days[(*key, seed, t)] for t in SCHEDULES])

        matched = {}
        for delay, name in SCHEDULES.items():
            group = []
            for seed in SEEDS:
                arm = (*key, seed, delay)
                result = days[arm]
                info = dict(**design, Schedule=name, Seed=seed)
                bins = exposure(arm, result)
                group.append(dict(**info, **describe(result, bins)))
                availability.extend(dict(**info, **b) for b in bins)
                for event in result["Trace"]["Events"]:
                    events.append(dict(**info, Tick=event["Tick"], HunterIndex=event["Hunter"],
                                       OriginalIndex=event["Original"], Recent=event["Recent"]))

            arenas.extend(group)
            stats = summarize(group)
            schedules.append(dict(**design, Schedule=name, **stats))
            matched[name] = [r["Live"] for r in group]
            summary[name] = stats["Live"]
            summary[name + "OriginalLoss"] = stats["OriginalLoss"]

        for name in ("Immediate", "Delayed"):
            diff = [a - b for a, b in zip(matched[name], matched["NoReplacement"])]
            summary[name + "Gain"] = mean(diff)
            summary[name + "MedianGain"] = median(diff)
            summary[name + "Higher"] = sum(x > 0 for x in diff)
            summary[name + "Lower"] = sum(x < 0 for x in diff)
        comparison.append(summary)
    return dict(comparison=comparison, schedules=schedules, arenas=arenas, availability=availability, events=events)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("log", type=Path)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    write_tables(analyze(*read(args.log, depletion=True)), args.output)


if __name__ == "__main__":
    main()
