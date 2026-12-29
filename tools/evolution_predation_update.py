"""Rescore existing motility trials without replaying the live encounters."""
import argparse
import math
from pathlib import Path
from statistics import mean

import evolution_depletion as depletion
import evolution_engulfment as engulfment
import evolution_injector_currents as biomes
import evolution_motility as motility
import evolution_replenished as sustained
import evolution_speed as speed
from evolution_motility import require


def ecology(root, update, previous, depleting, injectors=False, movement=False, wounds=False, currents=False,
            recovery=False, habitat_update=False, search_update=False):
    _, food, attacks = speed.read(previous or root / "conversion/comparison.log")
    _, new_food, new_attacks = speed.read(update)
    for key, row in food.items():
        require(row["Trial" if previous else "Control"] == new_food[key]["Trial"], ("foraging changed", key))

    results = []
    for key, row in attacks.items():
        habitat, hunter, role, prey = key
        after = new_attacks[key]["Trial"]
        before = row["Trial" if previous else "Control"]
        require(after["Failure"] == after["PreyFailure"] == "None", key)
        require(all(math.isfinite(v) for v in after.values() if not isinstance(v, str)), key)
        for field in ("HunterSpeed", "PreySpeed"):
            require(after[field] == row["Trial"][field], key)
        version = new_attacks[key].get("InjectorVersion", 1)
        if movement:
            require(row["InjectorVersion"] == 2 and new_attacks[key]["InjectorVersion"] == 3, key)
            require(after == before, ("funded attack changed", key))
        elif injectors:
            require(version == 2 and row.get("InjectorVersion", 1) == 1, key)
        elif wounds:
            require(version == 4 and row["InjectorVersion"] == 3, key)
        elif search_update:
            require(version == 8 and row["InjectorVersion"] == 7, key)
            # No tidepool banks or persistent excess drift in this allocation panel.
            require(after == before, ("unexpected allocation change", key))
        elif habitat_update:
            require(version == 7 and row["InjectorVersion"] == 6, key)
            if prey not in speed.CRAWL or habitat == "Epipelagic":
                require(after == before, ("unexpected allocation change", key))
        elif recovery:
            require(version == 6 and row["InjectorVersion"] == 5, key)
            # The community panel funds all motors, and its strong-current habitat
            # has no ground. Neither new effect should change these allocations.
            require(after == before, ("funded allocation changed", key))
        elif currents:
            require(version == 5 and row["InjectorVersion"] == 4, key)
        if (injectors or wounds or currents) and role != "injector":
            require(after == before, ("ordinary predation changed", key))
        elif version in (2, 4, 5, 6, 7, 8) and role == "injector":
            # Changed firing frequency can change total ATP spent with the same price per shot.
            require(after["Attack"] == before["Attack"] == 0, key)
            require(0 < after["InjectorKills"] == after["Killed"] <= 100, key)
        elif previous or (depleting and role in ("injector", "cytotoxin")):
            # The same pursuit and attack can now remove more of the supported stock.
            for field in ("Attack", "NetATP", "Fitness"):
                require(after[field] == row["Trial"][field], (key, field))
        elif role in ("injector", "cytotoxin"):
            require(after == row["Trial"], (role, key))
        results.append(dict(Habitat=habitat, Hunter=hunter, Role=role, Prey=prey,
                            OldAttack=before["Attack"], Attack=after["Attack"],
                            OldKilled=before["Killed"], Killed=after["Killed"]))

    pairs = [(r, new_attacks[h, sustained.FLAG, role, p]["Trial"])
             for (h, m, role, p), r in new_attacks.items()
             if role == "injector" and m in speed.CRAWL and h != "Epipelagic"]
    print("Unchanged food cases", len(food))
    print("Injector wins for single flagellum over crawl",
          sum(swim["Killed"] > row["Trial"]["Killed"] for row, swim in pairs), "/", len(pairs))
    return results


def injector_forecasts(root, previous, update, movement=False, wounds=False, currents=False, recovery=False,
                       habitat_update=False, search_update=False):
    """Rescore the same wider starts. The isolated pair has no population allocation or replacement."""
    old, old_fuel, _ = motility.read(previous, None, forecasts_only=True)
    new, new_fuel, _ = motility.read(update, None, forecasts_only=True)
    expected = (8 if search_update else 7 if habitat_update else 6 if recovery else 5 if currents else
                4 if wounds else 3 if movement else 2)
    results = []
    for label, log, powered, still in (("Glucose", "pursuit/glucose.log", False, False),
                                       ("Powered", "powered.log", True, False),
                                       ("Still", "pursuit/still.log", False, True)):
        _, _, live = motility.read(root / log, powered, still)
        for key in old:
            before, after = old[key], new[key]
            versions = before.get("InjectorVersion", 1), after["InjectorVersion"]
            require(versions == (expected - 1, expected), key)
            for field in ("HunterSpeed", "PreySpeed", "HunterMovement", "PreyMovement", "Density"):
                require(before[field] == after[field], (key, field))
            if not powered:
                still_control = old_fuel[key]["StillWater"] if expected >= 6 and still else {}
                before = motility.schedule(before | old_fuel[key] | still_control)
                after = motility.schedule(after | new_fuel[key] |
                                          (new_fuel[key]["StillWater"] if currents and still else {}))
                for field in ("Surplus", "TotalProduction"):
                    require(math.isclose(before[field], after[field], abs_tol=1e-6), (key, field))
                if wounds or currents:
                    for field in ("HunterAvailable", "PreyAvailable", "PreyPaid"):
                        require(before[field] == after[field], (key, field))
            if (search_update or (movement and (powered or "flagellum" not in key)) or
                    (recovery and (powered or key[1] != "flagellum")) or
                    (habitat_update and key[1] != "crawl")):
                for field in ("Shots", "Kills", "Reassembly"):
                    # Version 7 groups equal wounds before accumulating lethal hits.
                    # Allow only double precision summation noise in unaffected cases.
                    tolerance = 2e-15 if habitat_update else 0
                    require(math.isclose(before[field], after[field], rel_tol=tolerance), (key, field))
            detail = motility.factors(after)
            rows = [live[(*key, seed)] for seed in range(113, 149)]
            observed = motility.summarize(rows, after)
            results.append(dict(Panel=label, Hunter=key[0], Prey=key[1], Starts=len(rows),
                                Seconds=observed["Seconds"], Kills=observed["Kills"],
                                Live=observed["KillsPerDay"], Before=before["Kills"], After=after["Kills"],
                                LiveShots=observed["ShotsPerDay"], OldShots=before["Shots"], Shots=after["Shots"],
                                Bouts=after["Bouts"], Held=detail.get("Held"), Returned=detail.get("Returned"),
                                FollowUp=after["Retention"], LiveSecondHits=observed["SecondHits"],
                                LiveReturns=observed["Reacquired"]))
            if wounds or currents:
                results[-1].update(OldBouts=before["Bouts"], LiveFirst=observed["Hit"] * motility.DAY /
                                   observed["Seconds"])
                for field in ("Opening", "Sustained", "Interception", "Delayed", "Waiting"):
                    results[-1][field] = detail[field]
            if currents:
                require(after["CurrentSpeed"] == (0 if still else 1.5), key)
                # Hold funded speed constant when checking the sustained search formula.
                # Additional shots can change how much ATP is left to drive the motors.
                control = motility.factors(after | dict(InjectorVersion=expected - 1))
                for field in ("Search", "Alignment", "Closing", "Interception", "ReadySearch"):
                    require(detail[field] == control[field], (key, field))
                results[-1].update(CurrentSpeed=after["CurrentSpeed"], Initial=detail["Initial"],
                                   Swept=detail["Swept"], ReadySearch=detail["ReadySearch"],
                                   OldFatal=motility.factors(before)["Fatal"], Fatal=detail["Fatal"])
            if movement or wounds or currents:
                for role in ("Hunter", "Prey"):
                    results[-1].update({role + "Live": observed[role + "Movement"],
                                        role + "Requested": after[role + "Movement"],
                                        role + "Paid": after.get(role + "Paid", after[role + "Movement"])})
                results[-1].update(Reassembly=after["Reassembly"], LiveReassembly=observed["Reassembly"])
        group = [r for r in results if r["Panel"] == label]
        print(label, "mean absolute error per pair per hunter-day",
              *(round(mean(abs(r[k] - r["Live"]) for r in group), 4) for k in ("Before", "After")))
        if movement or wounds or currents:
            swimmers = [r for r in group if r["Hunter"] == "flagellum"]
            seconds = sum(r["Seconds"] for r in swimmers)
            print("Single flagellum, per observed day",
                  {k: round(sum(r[k] * r["Seconds"] for r in swimmers) / seconds, 4)
                   for k in ("Live", "Before", "After", "HunterLive", "HunterPaid", "Reassembly")})
    return results


def encounters(root, update, previous):
    old, live = engulfment.read(root / "engulfment/engulf.log", "engulf")
    still_plans, still = engulfment.read(root / "currents/engulf-still.log", "engulf-still")
    current, trials = engulfment.read(update, "predation-update")
    require(old == still_plans and not trials, "unexpected encounter control or live replay")
    rows = engulfment.analyze(old, still, live, ("Still", "Currents"))["encounters"]
    if previous:
        old, _ = engulfment.read(previous, "predation-update")
    for row in rows:
        key = row["Hunter"], row["Prey"]
        before = engulfment.decomposition(old[key], "Conversion" if previous else "Control")
        after = engulfment.decomposition(current[key], "Conversion")
        require(current[key]["Density"] == old[key]["Density"], key)
        if previous:
            for field in ("Attack", "ExposedPopulation", "Handling", "PreyBiomass"):
                require(before[field] == after[field], (key, field))
        row.update(OldHandling=before["Handling"], Handling=after["Handling"],
                   OldLoss=before["KilledPerOpening"], Loss=after["KilledPerOpening"])
    return rows


def densities(root, plans, baseline):
    old, days = sustained.read(root / "depletion/depletion.log", depletion=True)
    previous, replenished = sustained.read(root / "replenished/replenish.log")
    require(old == previous, "unexpected density control")
    if baseline:
        old, trials = sustained.read(baseline, depletion=True)
        require(not trials and all(p.get("PredationVersion", 4) == 4 for p in old.values()),
                "expected the motility forecast before continuous depletion")
    finite = depletion.analyze(old, days)["comparison"]
    repeated = sustained.analyze(previous, replenished)["comparison"]
    for row, other in zip(finite, repeated, strict=True):
        key = tuple(row[k] for k in depletion.FIELDS)
        require(key == tuple(other[k] for k in depletion.FIELDS), key)
        plan = plans[key]
        for k in ("PredatorDensity", "PreyDensity", "ExposedPopulation", "PreyBiomass"):
            require(plan[k] == row[k], (key, k))
        if baseline:
            require(plan["Attack"] == row["Attack"], key)
        new = sustained.forecast(plan)
        row.update(Updated=new["AutoEvo"], UpdatedHandling=new["Handling"], UpdatedFullSupport=new["FullSupport"],
                   Sustained=other["Live"])

    # Only unreplaced prey measure deaths from the opening stock. Weight by the
    # number of hunters in each arena and by the number of matched seeds.
    for design in sustained.DESIGNS:
        group = [r for r in finite if (r["Hunter"], r["Prey"], r["Growth"]) == design]
        totals = [sum(r[k] * r["Hunters"] * len(depletion.SEEDS) for r in group)
                  for k in ("NoReplacement", "AutoEvo", "Updated")]
        print(*design, "live, old, updated", *(round(x, 3) for x in totals))
    for model in ("AutoEvo", "Updated"):
        error = sum(abs(r[model] - r["NoReplacement"]) * r["Hunters"] for r in finite)
        print(model, "mean absolute error per arena", round(error / len(finite), 4))
    return finite


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("baseline", type=Path, help="directory containing the original experiment logs")
    parser.add_argument("update", type=Path, help="forecast-only predation-update test log")
    parser.add_argument("--previous", type=Path, help="forecast log immediately before the change")
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--injectors", action="store_true", help="compare injector schedules after depletion")
    mode.add_argument("--movement", action="store_true", help="compare ATP budgets after injector calibration")
    mode.add_argument("--wounds", action="store_true", help="compare encounters after ATP budgeting")
    mode.add_argument("--currents", action="store_true", help="compare initial passes and current-dependent returns")
    mode.add_argument("--recovery", action="store_true", help="replay strong currents, returns and ATP-limited healing")
    mode.add_argument("--habitat", action="store_true", help="replay broad currents, banks and changing protection")
    mode.add_argument("--search", action="store_true", help="replay sustained search in broad currents and pools")
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    previous = args.previous
    if args.movement or args.wounds or args.currents or args.recovery or args.habitat or args.search:
        if not previous:
            parser.error("supply the preceding injector forecast in --previous")
        control = args.baseline / "continuous-depletion/update.log" if args.movement else previous
        for read in (lambda path: engulfment.read(path, "predation-update"),
                     lambda path: sustained.read(path, depletion=True)):
            old, _ = read(control)
            new, live = read(args.update)
            require(old == new and not live, "funded engulfment forecasts changed")
            print("Unchanged engulfment forecasts", len(new))
        options = dict(movement=args.movement, wounds=args.wounds,
                       currents=args.currents or args.recovery or args.habitat or args.search,
                       recovery=args.recovery, habitat_update=args.habitat, search_update=args.search)
        tables = dict(injectors=injector_forecasts(args.baseline, previous, args.update, **options),
                      attacks=ecology(args.baseline, args.update, previous, True, **options))
        if args.search:
            tables.update(biomes.replay(args.baseline / "biome-currents/run.log", args.update,
                                        args.baseline / "recovery-update/update.log", previous))
        elif args.recovery or args.habitat:
            tables.update(biomes.replay(args.baseline / "biome-currents/run.log", args.update,
                                        previous if args.habitat else None))
        sustained.write_tables(tables, args.output)
        return
    if args.injectors:
        if not previous:
            parser.error("--injectors requires the continuous depletion forecast in --previous")
        tables = dict(injectors=injector_forecasts(args.baseline, previous, args.update),
                      attacks=ecology(args.baseline, args.update, previous, True, injectors=True))
        sustained.write_tables(tables, args.output)
        return
    plans, trials = sustained.read(args.update, depletion=True)
    versions = {p.get("PredationVersion", 4) for p in plans.values()}
    require(not trials and versions in ({4}, {5}), "unexpected density forecasts or live replay")
    if previous:
        require(versions == {5}, "missing continuous depletion")
    tables = dict(attacks=ecology(args.baseline, args.update, previous, versions == {5}),
                  encounters=encounters(args.baseline, args.update, previous),
                  densities=densities(args.baseline, plans, previous))
    sustained.write_tables(tables, args.output)


if __name__ == "__main__":
    main()
