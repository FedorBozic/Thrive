"""Run with python -B tools/test_evolution_lab.py."""
import contextlib
import csv
import gzip
import io
import json
import math
from pathlib import Path
import tempfile
import unittest
from collections import Counter, defaultdict

from compare_evolution_lab import compare
from evolution_calibration import MineralCost, Yields, inputs, scenarios, snapshot
from evolution_injectors import census, generation_row, paired_runs, world_row
from evolution_injector_currents import errors as current_errors, paired as current_pairs
from evolution_injector_habitats import outside_before_hit, protection, pairs as habitat_pairs
from evolution_injector_pursuit import first_window, stages
from evolution_injector_residuals import NEARBY, continuation, follow_ups, observed_window
from evolution_injector_search import late_pair, phases, rescore, restart, window as search_window
from evolution_motility import factors
from evolution_injector_replay import check_local, compare as compare_carrier
from evolution_persistence import (ARMS as POLICIES, experiments as persistence_experiments, first_difference,
                                   lineages, outcome)
from evolution_removal import ARMS, experiments as removal_experiments, trial_rows
from evolution_system_removal import (BUDGET, DELETIONS, check_allocation, check_budget, experiments as search_experiments,
                                      extra_rows, range_rows, transitions)
from evolution_local import Habitat, Trial, available, check_day, delivery, finite_window, perturb, solve, source, summarize
from evolution_phosphorus import PhosphorusLedger, Stock, move_cells, route_organics, settle, water_links
from evolution_prey_recovery import (ARMS as RECOVERY, defense_gains, experiments as recovery_experiments,
                                     specialist_sites, specialist_windows, supported)
from evolution_scavenging import budget as scavenging_budget, records as scavenging_records, tables as scavenging_tables
from evolution_planet import Community, Experiment, Planet, mix, replacement_density
from evolution_recycling import CARBON, Recycling, Routing, reduction
from evolution_turnover import Rates, ecological_metrics, supported_cells, window
from evolution_units import cell_rows, compound_rows, molecular_terms, reaction_rates, reference_terms, storage_limits
from evolution_lab import (ORGANIC_RATES, ORGANIC_TREATMENTS, RESERVOIR_RATES, access_metrics, accounting_metrics,
                           balanced_flux, column_trials, organic_withdrawals, primary_release, reservoir_metrics, reservoir_rows,
                           calibration_report, capped_shares, clade_competition_errors, competition_metrics, diagnose,
                           exposure_share, habitat_selection_errors, hunt_trials,
                           habitat_metrics, invasion_trials, mineral_metrics, organic_metrics, organic_trials, recovery_trials, resource_metrics,
                           modifier_report, nutrient_metrics, phototrophy_rows, specialist_trials, summarise, uptake_trials,
                           predation_metrics, prey_diets, selected_cells, withdrawal_trials)


def sample(generation, populations, glucose):
    species = []
    for key, count in enumerate(populations, 1):
        species.append(dict(ID=key, Population=count, FormattedName=str(key), IsBacteria=True, ColonySize=1,
                            Systems=[], RelativeVolume=1, Elongation=0, Taper=0, Curvature=0, Energy=[]))
    patches = [dict(ID=i, Niches=[], Population={}, Iron=0, Compounds={"Glucose": dict(Amount=n, Density=1)})
               for i, n in enumerate(glucose)]
    patches[0]["Population"] = {str(s["ID"]): s["Population"] for s in species}
    return dict(Species=species, Generation=generation, Patches=patches, Events=[], Seconds=0, HeapBytes=0)


class InjectorPursuitTests(unittest.TestCase):
    def test_search_in_broad_flow_only_changes_sustained_contacts_at_equal_power(self):
        plan = dict(InjectorVersion=8, Hunter="flagellum", HunterSpeed=0.71, Prey="crawl", PreySpeed=0.04,
                    Habitat="Coastal", CurrentSpeed=4, InverseScale=0.2, Chaoticness=6,
                    HunterMovement=105, PreyMovement=3.2)
        old = phases(plan | dict(InjectorVersion=7))
        current = phases(plan)
        for field in ("Opening", "OpeningKills", "OpeningSeconds", "Held", "ProtectedLate", "FreeLate"):
            self.assertEqual(current[field], old[field])
        self.assertLess(current["ReadySearch"], old["ReadySearch"])
        self.assertLess(current["Kills"], old["Kills"])
        self.assertAlmostEqual(restart(current, 60), current["Kills"])
        for change in (dict(CurrentSpeed=1.5), dict(CurrentSpeed=0), dict(InverseScale=0.5)):
            self.assertEqual(factors(plan | change), factors(plan | change | dict(InjectorVersion=7)))

    def test_bank_search_retries_exclude_tidepool_crawlers_in_both_postures(self):
        plan = dict(InjectorVersion=8, Hunter="flagellum", HunterSpeed=0.71, Prey="flagellum", PreySpeed=0.71,
                    Habitat="Tidepool", CurrentSpeed=0.8, HunterMovement=105, PreyMovement=105)
        for speed in (0, 0.8):
            pool = plan | dict(CurrentSpeed=speed)
            old = phases(pool | dict(InjectorVersion=7))
            current = phases(pool)
            self.assertGreater(current["ReadySearch"], old["ReadySearch"])
            self.assertGreater(current["Kills"], old["Kills"])
            for field in ("Opening", "OpeningKills", "OpeningSeconds", "Deaths"):
                self.assertEqual(current[field], old[field])
            for change in (dict(Prey="crawl", PreySpeed=0.04), dict(Prey="passive", PreySpeed=0.03),
                           dict(Hunter="crawl", HunterSpeed=0.04), dict(PreySpeed=0)):
                self.assertEqual(factors(pool | change), factors(pool | change | dict(InjectorVersion=7)))

    def test_late_search_excludes_previous_hits_and_stops_at_the_first_strike(self):
        model = dict(ReadySearch=0.6, Opening=0.25, Deaths={3: 0.4})
        rows = [(dict(FirstShot=t, Seconds=60, Kill=False, Outside=0), model) for t in (0, 10, 20, 25)]
        result = search_window(rows, 20)
        self.assertEqual((result["AtRisk"], result["Seconds"], result["Late"]), (2, 45, 1))
        self.assertAlmostEqual(result["Expected"], 0.45)
        self.assertAlmostEqual(result["FirstByDeadline"], 2 * (1 - math.exp(-0.4)))
        self.assertAlmostEqual(result["KillsByDeadline"], 0.8 * (1 - math.exp(-0.37)))
        self.assertAlmostEqual(result["GivenTime"], 0.4)

    def test_late_search_bounds_outside_overlap_and_truncates_lethal_paths(self):
        model = dict(ReadySearch=0.6, Deaths={2.5: 0.35, 6: 0.25})
        row = dict(FirstShot=56, Seconds=60, Kill=False, Outside=30)
        result = late_pair(row, model, 20)
        self.assertAlmostEqual(result["LocalLower"], 0.06)
        self.assertAlmostEqual(result["LocalUpper"], 0.3)
        self.assertAlmostEqual(result["GivenTime"], 0.35)
        self.assertEqual(late_pair(dict(row, FirstShot=59), model, 20)["GivenTime"], 0)

    def test_search_scaling_keeps_opening_and_shares_the_remaining_clock(self):
        model = dict(OpeningKills=0.2, Kills=0.7, SearchLoad=0.5)
        self.assertAlmostEqual(rescore(model, 0), 0.2)
        self.assertAlmostEqual(rescore(model, 1), 0.7)
        self.assertAlmostEqual(rescore(model, 2), 0.95)

    def test_search_uses_its_own_posture_weights_and_whole_strike_times(self):
        plan = dict(InjectorVersion=7, Hunter="flagellum", HunterSpeed=0.71, Prey="crawl", PreySpeed=0.04,
                    Habitat="Coastal", CurrentSpeed=4, InverseScale=0.2, HunterMovement=105, PreyMovement=3.2)
        model = phases(plan)
        self.assertAlmostEqual(model["Kills"], factors(plan)["Kills"])
        self.assertAlmostEqual(restart(model, 60), model["Kills"])
        self.assertAlmostEqual(restart(model, model["OpeningSeconds"]), model["OpeningKills"])
        fatal = sum(model["Deaths"].values())
        self.assertAlmostEqual(model["Kills"], model["OpeningKills"] + model["Sustained"] * fatal)
        self.assertNotAlmostEqual(model["OpeningKills"] / model["Opening"], fatal)
        self.assertGreaterEqual(min(model["Deaths"]), 5)

    def test_broad_current_reduces_opening_on_protected_prey_only(self):
        plan = dict(InjectorVersion=7, Hunter="flagellum", HunterSpeed=0.71, Prey="crawl", PreySpeed=0.04,
                    CurrentSpeed=4, HunterMovement=105, PreyMovement=3.2)
        local = factors(plan)
        broad = factors(plan | dict(InverseScale=0.2))
        self.assertLess(broad["Opening"], local["Opening"])
        self.assertEqual(broad["ReadySearch"], local["ReadySearch"])
        self.assertEqual(factors(plan | dict(Attached=0)), factors(plan | dict(Attached=0, InverseScale=0.2)))
        self.assertEqual(factors(plan | dict(CurrentSpeed=1)), factors(plan | dict(CurrentSpeed=1, InverseScale=0.2)))

    def test_banks_change_opening_and_late_returns_without_new_ready_search(self):
        plan = dict(InjectorVersion=7, Hunter="flagellum", HunterSpeed=0.71, Prey="flagellum", PreySpeed=0.71,
                    CurrentSpeed=0, HunterMovement=105, PreyMovement=105)
        open_water = factors(plan)
        pool = factors(plan | dict(Habitat="Tidepool"))
        self.assertGreater(pool["Opening"], open_water["Opening"])
        self.assertLess(pool["Opening"], 1)
        self.assertEqual(pool["ReadySearch"], open_water["ReadySearch"])
        self.assertEqual(pool["Held"], open_water["Held"])
        self.assertGreater(pool["Delayed"], open_water["Delayed"])
        self.assertGreater(pool["Fatal"], open_water["Fatal"])

    def test_dynamic_crawler_protection_changes_follow_ups_across_substrates(self):
        plan = dict(InjectorVersion=7, Hunter="flagellum", HunterSpeed=0.71, Prey="crawl", PreySpeed=0.04,
                    CurrentSpeed=1.5, HunterMovement=105, PreyMovement=3.2)
        old = factors(plan | dict(InjectorVersion=6))
        bed = factors(plan)
        vents = factors(plan | dict(Habitat="Vents"))
        self.assertLess(bed["Fatal"], old["Fatal"])
        self.assertGreater(vents["Fatal"], bed["Fatal"])
        self.assertEqual(vents["Opening"], bed["Opening"])
        self.assertEqual(bed["ReadySearch"], old["ReadySearch"])

    def test_whole_trial_outside_time_bounds_only_the_wait_to_first_hit(self):
        row = dict(Seconds=60, Outside=35, FirstShot=30)
        self.assertEqual(outside_before_hit(row), (5, 30))
        self.assertEqual(outside_before_hit(dict(row, FirstShot=0)), (35, 35))
        self.assertEqual(outside_before_hit(dict(row, Outside=10)), (0, 10))

    def test_second_health_bounds_changes_of_protection_without_assigning_unknown_strikes(self):
        row = dict(FirstShot=2, SecondShot=6, SecondHealth=37.5, Kill=True, Shots=3)
        self.assertEqual(protection(row), ("protected", True))
        self.assertEqual(protection(dict(row, Shots=4)), ("protected", False))
        self.assertEqual(protection(dict(row, SecondHealth=25)), ("free", False))
        self.assertEqual(protection(dict(row, SecondShot=18, Kill=False)), ("unknown", False))

    def test_pair_by_offset_even_if_walls_required_moving_the_cells(self):
        hit = dict(CentreX=0, CentreZ=1, Pursuit=2, Contacts=2, FirstShot=5, Kill=False)
        miss = dict(hit, FirstShot=0)
        kill = dict(hit, CentreZ=3, Kill=True)
        result = habitat_pairs({1: hit, 2: miss, 3: kill}, {3: miss, 2: kill, 1: kill})
        self.assertEqual((result["KillGained"], result["KillLost"], result["SameCentre"]), (2, 1, 0))
        self.assertEqual((result["NewKillsAfterBothHit"], result["LostKillsAfterBothHit"]), (1, 0))

    def test_strong_flow_changes_only_the_anchored_part_of_encounters(self):
        plan = dict(InjectorVersion=6, Hunter="flagellum", HunterSpeed=0.71, Prey="crawl", PreySpeed=0.04,
                    CurrentSpeed=4, HunterMovement=105, PreyMovement=3.2)
        old = factors(plan | dict(InjectorVersion=5))
        strong = factors(plan)
        self.assertLess(strong["Initial"], old["Initial"])
        self.assertLess(strong["ReadySearch"], old["ReadySearch"])
        self.assertEqual(strong["Search"], old["Search"])
        self.assertLess(strong["Protected"], old["Protected"])
        self.assertEqual(factors(plan | dict(Attached=0))["ApproachExposure"], 1)
        self.assertEqual(factors(plan | dict(CurrentSpeed=1.5))["ApproachExposure"], 1)

    def test_depleted_swimmer_can_be_intercepted_again_without_healing(self):
        plan = dict(InjectorVersion=6, Hunter="flagellum", HunterSpeed=0.71, Prey="flagellum", PreySpeed=0.71,
                    CurrentSpeed=1.5, HunterMovement=105, PreyMovement=105, HunterAvailable=1.35, HunterPaid=80.5,
                    PreyAvailable=1.35, PreyPaid=81, Reassembly=0.5, PreyCapacity=0.75)
        old = factors(plan | dict(InjectorVersion=5))
        limited = factors(plan)
        reserve = factors(plan | dict(PreyCapacity=30))
        self.assertEqual(limited["HealingFraction"], 0)
        self.assertEqual(reserve["HealingFraction"], 1)
        self.assertEqual(limited["Retention"], reserve["Retention"])
        self.assertGreater(limited["Retention"], old["Retention"])
        self.assertAlmostEqual(limited["Fatal"], limited["Retention"])
        self.assertLess(reserve["Fatal"], limited["Fatal"])
        self.assertGreater(limited["Waiting"], old["Waiting"])

    def test_current_contrast_pairs_offsets_and_uses_actual_seconds_in_each_arm(self):
        kill = dict(Kill=True, Seconds=30)
        miss = dict(Kill=False, Seconds=60)
        still = {1: kill, 2: miss}
        current = {2: dict(kill, Seconds=15), 1: miss}
        result = current_pairs(still, current)
        self.assertEqual((result["Gained"], result["Lost"]), (1, 1))
        self.assertAlmostEqual(result["LiveChange"], 60 / 75 - 60 / 90)
        with self.assertRaisesRegex(ValueError, "unmatched seeds"):
            current_pairs(still, {2: miss, 3: kill})

    def test_current_scaling_gain_is_reduction_in_absolute_error_across_habitats(self):
        self.assertEqual(current_errors([0, 1], [0.25, 1], [0.5, 0.5]), (0.125, 0.5, 0.375))

    def test_vent_forecast_uses_its_own_fraction_of_protected_targets(self):
        plan = dict(InjectorVersion=5, Hunter="flagellum", HunterSpeed=0.71, Prey="crawl", PreySpeed=0.04,
                    CurrentSpeed=0.8, HunterMovement=105, PreyMovement=3.2)
        default = factors(plan)
        self.assertEqual(default, factors(plan | dict(Attached=0.9)))
        vents = factors(plan | dict(Attached=0.6))
        self.assertGreater(vents["Kills"], default["Kills"])
        self.assertEqual(vents["ReadySearch"], default["ReadySearch"])

    def test_sweep_is_conditional_on_starting_beyond_the_selection_disc(self):
        plan = dict(Opening=0.5, Initial=0.8 * NEARBY, Swept=0.2 * (1 - NEARBY), ReadySearch=0)
        row = dict(X=25, Z=0, FirstShot=12, Seconds=60)
        self.assertAlmostEqual(observed_window([(row, plan)], 0, 20)["ExpectedHits"], 0.8)
        self.assertAlmostEqual(observed_window([(dict(row, X=26), plan)], 0, 20)["ExpectedHits"], 0.2)
        self.assertEqual(observed_window([(row, plan)], 20, 60)["ExpectedHits"], 0)

    def test_delayed_pass_changes_the_next_return_but_does_not_discount_held_contact(self):
        plan = dict(Retention=1, Held=0.25, Delayed=0.5, DelaySeconds=3.5, KeepAim=1, ProtectedRetry=0)
        self.assertEqual(continuation(plan, 25, 12.5, 10, difficult=True), 0.25)
        self.assertEqual(continuation(plan, 25, 12.5, 10, difficult=False), 1)

    def test_currents_affect_the_first_pass_and_returns_while_ready_search_stays_fixed(self):
        plan = dict(InjectorVersion=5, Hunter="flagellum", HunterSpeed=0.71, Prey="crawl", PreySpeed=0.04,
                    HunterMovement=105, PreyMovement=3.2, HunterAvailable=1.35, HunterPaid=80.5, PreyAvailable=1.4,
                    PreyPaid=3.2, Reassembly=0.5)
        calm = factors(plan | dict(CurrentSpeed=0))
        current = factors(plan | dict(CurrentSpeed=1.5))
        self.assertGreater(calm["Swept"], current["Swept"])
        self.assertEqual(calm["ReadySearch"], current["ReadySearch"])
        self.assertEqual(current["FreeRetry"], 1)
        self.assertLess(current["ProtectedRetry"], calm["ProtectedRetry"])
        self.assertLess(current["Fatal"], calm["Fatal"])

    def test_known_range_replaces_only_the_opening_probability(self):
        plan = dict(Opening=NEARBY * 0.8, ReadySearch=0.6)
        trials = [(dict(X=x, Z=0, FirstShot=15, Seconds=60), plan) for x in (25, 26)]
        self.assertAlmostEqual(observed_window(trials, 0, 10)["ExpectedHits"], 1.0)
        self.assertAlmostEqual(observed_window(trials, 10, 60)["ExpectedHits"], 0.1)

    def test_resume_uses_hp_before_the_second_hit_and_time_left(self):
        plan = dict(Retention=0.8, Delayed=0, DelaySeconds=0)
        self.assertEqual(continuation(plan, 25, 25, 0), 1)
        self.assertAlmostEqual(continuation(plan, 37.5, 12.5, 6), 0.8 ** 2)
        self.assertEqual(continuation(plan, 37.6, 12.5, 6), 0)
        self.assertAlmostEqual(continuation(plan, 37.6, 12.5, 8), 0.8 ** 3)

    def test_fourth_hit_can_be_lethal_and_outside_time_is_only_a_lower_bound(self):
        plan = dict(Retention=0.8, Delayed=0, DelaySeconds=0)
        kill = dict(Prey="crawl", FirstShot=5, SecondShot=10, SecondHealth=37.5, Shots=4, Kill=True, Outside=0)
        miss = dict(kill, Kill=False, Outside=9)
        result = follow_ups([(r, plan) for r in (kill, miss, dict(miss, Shots=5, Outside=11))])
        self.assertEqual((result["Fourth"], result["SurvivedFourth"], result["Fifth"]), (3, 2, 1))
        self.assertEqual(result["OutsideAfterSecondAtLeast"], 1)

    def test_opening_counts_once_and_search_stops_at_first_hit(self):
        plan = dict(Opening=0.2, ReadySearch=0.6)
        trials = [(dict(FirstShot=t, Seconds=60), plan) for t in (10, 12, 0)]
        early = first_window(trials, 0, 10)
        late = first_window(trials, 10, 60)
        self.assertAlmostEqual(early["OpeningHits"], 0.6)
        self.assertAlmostEqual(early["ExpectedHits"], 0.9)
        self.assertEqual(late["OpeningHits"], 0)
        self.assertAlmostEqual(late["ExpectedHits"], 0.52)

    def test_delayed_follow_up_can_require_an_extra_shot(self):
        plan = dict(InjectorVersion=4, Hunter="flagellum", HunterSpeed=0.7, Prey="rest", PreySpeed=0.04,
                    HunterMovement=105, PreyMovement=0)
        full = factors(plan)
        limited = factors(plan | dict(HunterAvailable=1.35, HunterPaid=80.75, PreyAvailable=1.4, PreyPaid=0,
                                      Reassembly=0.25))
        self.assertAlmostEqual(full["Shots"], full["Bouts"] + full["Kills"])
        self.assertGreater(limited["Shots"], limited["Bouts"] * (1 + limited["Retention"]))
        self.assertGreater(limited["Waiting"], 0)
        self.assertAlmostEqual(limited["Bouts"], limited["Opening"] + limited["Sustained"])

    def test_first_contact_clock_ends_at_first_shot_and_uses_ready_rate(self):
        plan = dict(Bouts=0.5, Available=0.5)
        trials = [(dict(FirstShot=t, Seconds=60), plan) for t in (10, 12, 0)]
        early = first_window(trials, 0, 10)
        late = first_window(trials, 10, 60)
        self.assertEqual((early["FirstHits"], late["FirstHits"]), (1, 1))
        self.assertEqual(early["WaitingSeconds"], 30)
        self.assertAlmostEqual(late["ConstantRateHits"], 52 / 60)

    def test_return_is_not_another_first_hit_and_censored_trial_stays_in_exposure(self):
        plan = dict(Bouts=0.5, Held=0.1, Returned=0.7, Shots=0.9, Fatal=0.8, Kills=0.4)
        hit = dict(Seconds=30, FirstShot=10, Hold=1, Left=True, SecondShot=16, Kill=True,
                   Pursuit=10, Contacts=3, Shots=3, Outside=0)
        late = dict(hit, Seconds=60, FirstShot=59, SecondShot=0, Shots=1, Kill=False)
        result = stages([(hit, plan), (late, plan)])
        self.assertEqual(result["FirstHits"], 2)
        self.assertEqual(result["LateReturns"], 1)
        self.assertEqual(result["CensoredAtFive"], 1)
        self.assertAlmostEqual(result["ModelKills"], 0.6)
        self.assertAlmostEqual(result["KillsGivenStarts"], 1.6)


class DensityTests(unittest.TestCase):
    def test_founder_must_retain_its_local_role_and_old_trials_require_full_support(self):
        hot = dict(Patch=0, ID=1, FounderNiche="acetogen", Niches=["acetogen"], Population=5)
        cold = dict(Patch=0, ID=1, FounderNiche=None, Niches=["acetogen"], Population=10)
        trial = dict(ArrivalDensity=1, SupportedDensity=0.05, Viable=False,
                     Habitats=[dict(Name="hot", Area=0.01, Capacity=5), dict(Name=None, Area=0.99, Capacity=0)])
        ledger = dict(HabitatSelectionVersion=1, CladeFlux=[hot, cold], Outcomes=[dict(Patch=0, ID=1, Founder=True)],
                      MutationProfiles=[], DispersalTrials=[trial])
        self.assertEqual(habitat_selection_errors(ledger), 0)
        trial["Viable"] = True
        self.assertEqual(habitat_selection_errors(ledger), 1)
        hot["Niches"] = []
        self.assertEqual(habitat_selection_errors(ledger), 2)

    def test_migration_caps_the_departure_at_diluted_habitat_support(self):
        trial = dict(Count=10, ArrivalDensity=1, SupportedDensity=0.05, Accepted=0.5, Viable=True,
                     Habitats=[dict(Name="hot", Area=0.01, Capacity=5), dict(Name=None, Area=0.99, Capacity=0)])
        ledger = dict(HabitatSelectionVersion=2, CladeFlux=[], Outcomes=[], MutationProfiles=[],
                      DispersalTrials=[trial])
        self.assertEqual(habitat_selection_errors(ledger), 0)
        trial["Accepted"] = 10
        self.assertGreater(habitat_selection_errors(ledger), 0)
        trial.update(Accepted=0, Viable=False)
        self.assertGreater(habitat_selection_errors(ledger), 0)
        trial["Habitats"][0]["Capacity"] = trial["SupportedDensity"] = 0
        self.assertEqual(habitat_selection_errors(ledger), 0)
        trial["Habitats"][0]["Capacity"] = 200
        trial.update(SupportedDensity=2, Accepted=10, Viable=True)
        self.assertEqual(habitat_selection_errors(ledger), 0)

    def test_habitat_competition_checks_local_limits_and_unconditional_patch_mean(self):
        def habitat(name, area, used):
            return dict(Name=name, Area=area, Water=dict(Phosphates=dict(Available=4, Used=used)))

        def local(name, fitness, support):
            return dict(Patch=0, Habitat=name, ID=1, Fitness=fitness, Opening=2, FeedingDensity=0, Cost=1,
                        Capacity=support, Population=support, Killed=0, NitrogenLimit=None, Phosphorus=1,
                        PhosphorusLimit=support, Primary=10 if fitness else 0, Food=0)

        outcome = dict(Patch=0, ID=1, Opening=2, FeedingDensity=0, Capacity=0.04, Population=0.04, Killed=0)
        source = dict(Patch=0, Habitat="hot", Awards=[dict(ID=1, Energy=0.04, Limit=0.1)])
        ledger = dict(HabitatCompetitionVersion=1, Outcomes=[outcome], Budgets=[source],
                      CladeFlux=[local("hot", 1, 4), local(None, 0, 0)],
                      Habitats={"0": [habitat("hot", 0.01, 4), habitat(None, 0.99, 0)]})
        self.assertEqual(clade_competition_errors(ledger), 0)
        outcome["Population"] = 4
        self.assertGreater(clade_competition_errors(ledger), 0)
        outcome["Population"] = 0.04
        ledger["CladeFlux"][0]["PhosphorusLimit"] = 5
        self.assertGreater(clade_competition_errors(ledger), 0)

    def test_movement_and_reassembly_share_stationary_surplus(self):
        cell = dict(Patch=0, ID=1, Fitness=0, Primary=0, Food=0, NitrogenLimit=0, PhosphorusLimit=0,
                    AvailableAfterStationary=1.35, RequestedMovementATPPerSecond=1.75,
                    InjectorATPPerSecond=0.01, MovementATPPerSecond=1.34, MotorPower=1.34 / 1.75)
        ledger = dict(CladeFlux=[cell], Outcomes=[dict(Patch=0, ID=1, Capacity=0)], Water=[], Budgets=[])
        self.assertEqual(clade_competition_errors(ledger), 0)
        for field, value in (("MovementATPPerSecond", 1.35), ("InjectorATPPerSecond", 1.5),
                             ("MotorPower", 1), ("Fitness", 1)):
            self.assertGreater(clade_competition_errors(dict(ledger, CladeFlux=[cell | {field: value}])), 0)

    def test_shapes_distinguish_plate_variants_and_controls_independently_of_volume(self):
        state = sample(0, [1] * 6, [1])
        for cell, form, flattening, angularity, volume in zip(
                state["Species"], ["Disc", "Disc", "Triangle", "Square", "Square", "Square"],
                [40, 60, 40, 40, 40, 40], [0, 0, 80, 80, 80, 95], [1, 1, 1, 1, 2, 1]):
            cell.update(Form=form, Flattening=flattening, Angularity=angularity, RelativeVolume=volume)
        row, _ = summarise(state, set(), {}, {})
        self.assertEqual(row["shapeTypes"], 5)

    def test_equal_patch_weight_includes_empty_water(self):
        state = sample(0, [0.125], [1, 1, 1, 1])
        state.update(DensityVersion=2, Player=1)
        state["Patches"][0]["Population"]["1"] = 0.5
        row, _ = summarise(state, set(), {}, {})
        self.assertEqual(row["mismatches"], 0)
        self.assertEqual(row["playerPopulation"], 0.125)
        self.assertEqual(row["meanDensity"], 0.125)
        self.assertEqual(row["occupiedDensity"], 0.5)

    def test_fractional_growth_uses_survivors_after_the_catch(self):
        self.assertAlmostEqual(selected_cells(0.5, 1.125, 0.125, True), 0.75)
        self.assertAlmostEqual(selected_cells(0.5, 0, 0.125, True), 0.09375)
        self.assertEqual(selected_cells(1e-12, 0, 0, True), 0)

    def test_predation_preserves_sub_cell_exposure_and_energy(self):
        hunt = dict(Prey=1, PreyFounder=False, Biomass=1, EnergyPerKill=0.96, Demand=0.12,
                    Killed=0.0625, Exposed=0.125)
        source = dict(Available=0.12, Patch=0, IsPrey=True, Hunt=hunt,
                      Awards=[dict(ID=2, Founder=False, Energy=0.06, Limit=0.12)])
        prey = dict(Patch=0, ID=1, Founder=False, Opening=0.5, Deaths=0.0625, Killed=0.0625)
        hunter = dict(Patch=0, ID=2, Founder=False, Opening=0.05, Killed=0, Energy=0.06, Cost=1)
        ledger = dict(PredationVersion=3, Outcomes=[prey, hunter], Budgets=[source])
        self.assertEqual(predation_metrics(ledger)["predationErrors"], 0)
        hunt["Exposed"] = 0
        self.assertGreater(predation_metrics(ledger)["predationErrors"], 0)

    def test_continuous_depletion_reconstructs_the_catch_from_opening_demand(self):
        demand = 0.96 * 312.5 * (0.5 + math.log(2)) / 2
        hunt = dict(Prey=1, PreyFounder=False, Biomass=1, EnergyPerKill=0.96, Demand=demand,
                    Killed=156.25, Exposed=312.5, DepletionPool=312.5)
        source = dict(Available=300, Patch=0, IsPrey=True, Hunt=hunt,
                      Awards=[dict(ID=2, Founder=False, Energy=150, Limit=demand)])
        prey = dict(Patch=0, ID=1, Founder=False, Opening=312.5, Deaths=156.25, Killed=156.25)
        hunter = dict(Patch=0, ID=2, Founder=False, Opening=100, Killed=0, Energy=150, Cost=1)
        ledger = dict(PredationVersion=5, Outcomes=[prey, hunter], Budgets=[source])
        self.assertEqual(predation_metrics(ledger)["predationErrors"], 0)
        hunt["DepletionPool"] *= 2
        self.assertGreater(predation_metrics(ledger)["predationErrors"], 0)

    def test_calibration_exposure_depends_on_the_recorded_model(self):
        with tempfile.TemporaryDirectory() as directory:
            folder = Path(directory)
            self.assertEqual(exposure_share(folder), 0.25)
            for version, share in (("2", 0.25), ("3", 1)):
                (folder / "density.version").write_text(version, encoding="utf-8")
                self.assertEqual(exposure_share(folder), share)

    def test_unrecovered_injector_kill_releases_the_whole_victim(self):
        prey = dict(Patch=0, ID=1, Founder=False, Opening=4, Deaths=1, Killed=1,
                    InjectorKills=1, Unrecovered=1)
        hunt = dict(Prey=1, PreyFounder=False, Biomass=1, EnergyPerKill=0.96, Demand=0,
                    Killed=1, Exposed=1, InjectorKills=1, Unrecovered=1)
        source = dict(Available=0.96, Patch=0, IsPrey=True, Hunt=hunt, Awards=[])
        ledger = dict(PredationVersion=4, CladeFluxVersion=1, Outcomes=[prey], Budgets=[source])
        metrics = predation_metrics(ledger)
        self.assertEqual(metrics["predationErrors"], 0)
        self.assertEqual(metrics["injectorKills"], 1)
        self.assertEqual(metrics["unrecoveredPrey"], 1)
        self.assertEqual(metrics["biomassEaten"], 0)
        flux = dict(UnitMass=1, Recruits=0, ShortfallDeaths=0, BelowThreshold=0, Replacements=0.3,
                    Leakage=0.06, GrazingResidue=1, Ingested=0, Production=0.36, Dissolved=0.515, Particulate=0.845)
        self.assertTrue(balanced_flux(flux, ORGANIC_RATES, 4, 4, 1, 3, True, True, 1))
        self.assertFalse(balanced_flux(flux, ORGANIC_RATES, 4, 4, 1, 3, True, True, 0))
        ledger["PredationVersion"] = 5
        self.assertGreater(predation_metrics(ledger)["predationErrors"], 0)
        prey["FeedingDensity"] = 1
        self.assertEqual(predation_metrics(ledger)["predationErrors"], 0)
        hunt["Unrecovered"] = 0
        self.assertGreater(predation_metrics(ledger)["predationErrors"], 0)

    def test_dilution_charges_phosphorus_once(self):
        rows = {i: dict(selected=1 if i == 1 else 0, removed=0, movement=0) for i in (1, 2)}
        move = {"From": 1, "To": 2, "ID": 7, "Moved": 0.025, "DepartureLimit": 0.025, "Delivery": 0.001}
        move_cells(rows, {(1, 7): (0.25, 1)}, [], [move], 1)
        self.assertAlmostEqual(rows[1]["live"], 0.9)
        self.assertAlmostEqual(rows[2]["live"], 0.0001)
        self.assertAlmostEqual(rows[1]["removed"], 0.0999)


class InjectorTests(unittest.TestCase):
    def test_non_vent_streak_survives_a_stronger_vent_and_distinguishes_the_patch(self):
        sample = dict(Generation=7, Patches=[dict(ID=1, Biome="Vents"), dict(ID=2, Biome="Coastal")])
        sites = {(1, "alkalineVent", 8): (100,) * 5, (1, "diffuseVent", 8): (2,) * 5, (1, None, 8): (1,) * 5,
                 (2, "spring", 8): (2, 3, 0.001, 4, 5), (2, None, 8): (2,) * 4}
        cells = {8: dict(granules=True, reserveStreak=4)}
        streaks = list(specialist_windows(sample, cells, sites))
        self.assertEqual([(s["vent"], s["biome"], s["minimum"]) for s in streaks],
                         [(True, "Vents", 100), (True, "Vents", 2), (False, "Vents", 1), (False, "Coastal", 0.001)])
        self.assertFalse(any(s["granulesThroughout"] for s in streaks))
        cells[8]["reserveStreak"] = 5
        self.assertTrue(all(s["granulesThroughout"] for s in specialist_windows(sample, cells, sites)))

    def test_local_specialisation_is_separate_from_conventional_catches_and_map_diet(self):
        species = [dict(ID=1, Population=5, ArmorPoints=1, OrganicShare=5, HydrolaseShare=0,
                        Systems=[dict(InternalName="contractileInjector", Sliders=None)])]
        cells = census(dict(Generation=0, Species=species), {})
        ledger = dict(CladeFlux=[dict(ID=1, Patch=2, Habitat="vent", Niches=["predator"])],
                      Budgets=[dict(Patch=2, Habitat="vent", Awards=[dict(ID=1, Energy=5)],
                                    Hunt=dict(Prey=2, InjectorKills=3, Injectors=[dict(ID=1, Kills=3, Energy=3)])),
                               dict(Patch=2, Habitat="vent", Awards=[dict(ID=1, Energy=5)]),
                               dict(Patch=2, Habitat=None, Awards=[dict(ID=1, Energy=40)]),
                               dict(Patch=1, Habitat="vent", Awards=[dict(ID=1, Energy=50)])],
                      Outcomes=[dict(ID=1, Opening=5, Energy=100)])
        for g in range(1, 6):
            cells = census(dict(Generation=g, Species=species, Events=[], Accounting=ledger), cells)
        self.assertEqual(cells[1]["diet"], 0.03)
        self.assertEqual(cells[1]["peakLocalDiet"], 0.30)
        self.assertEqual(cells[1]["injectorSpecialist"], 5)
        ledger["CladeFlux"][0]["Population"] = 7
        sites = {(1, "vent", 1): (3,) * 4, (2, "vent", 1): (1, 2, 3, 4, 5)}
        sites = specialist_sites(ledger, {1}, sites)
        self.assertEqual(sites, {(2, "vent", 1): (2, 3, 4, 5, 7)})
        ledger["Budgets"][0]["Hunt"]["Injectors"][0]["Energy"] = 2
        self.assertEqual(specialist_sites(ledger, {1}, sites), {})
        cells = census(dict(Generation=6, Species=species, Events=[], Accounting=ledger), cells)
        self.assertEqual(cells[1]["specialising"], 6)
        self.assertEqual(cells[1]["injectorSpecialist"], 0)

    def test_attackers_include_kills_without_food_and_exclude_other_catches(self):
        hunters = [dict(Patch=0, ID=k, Founder=False, Opening=1, Killed=0, Energy=1, Cost=1) for k in (2, 3)]
        prey = dict(Patch=0, ID=1, Founder=False, Opening=8, Deaths=1, Killed=1, InjectorKills=0.75,
                    Unrecovered=0.5)
        strikes = [dict(ID=2, Founder=False, Kills=0.5, Energy=0), dict(ID=3, Founder=False, Kills=0.25, Energy=0.24)]
        hunt = dict(Prey=1, PreyFounder=False, Biomass=1, EnergyPerKill=0.96, Demand=0.48, Killed=1,
                    Exposed=2, InjectorKills=0.75, Unrecovered=0.5, Injectors=strikes)
        source = dict(Available=1.92, Patch=0, IsPrey=True, Hunt=hunt,
                      Awards=[dict(ID=3, Founder=False, Energy=0.24, Limit=0.24) for _ in range(2)])
        ledger = dict(PredationVersion=4, CladeFluxVersion=1, Outcomes=[prey, *hunters], Budgets=[source])
        result = predation_metrics(ledger)
        self.assertEqual(result["predationErrors"], 0)
        self.assertEqual(result["injectorEnergy"], 0.24)
        self.assertEqual(result["preyEnergy"], 0.48)
        self.assertEqual(result["sharedCatches"], 0)
        source["Awards"][0]["ID"] = 2
        self.assertEqual(predation_metrics(ledger)["sharedCatches"], 1)
        strikes[0]["ID"] = 1
        self.assertGreater(predation_metrics(ledger)["predationErrors"], 0)
        strikes.pop(0)
        self.assertGreater(predation_metrics(ledger)["predationErrors"], 0)

    def test_inheritance_exposure_and_right_censored_acquisitions(self):
        def strain(key, armed=False, armor=1):
            systems = [dict(InternalName="contractileInjector", Sliders=None)] if armed else []
            return dict(ID=key, Population=1, ArmorPoints=armor, Systems=systems,
                        OrganicShare=5 if armed else 0, HydrolaseShare=0)

        cells = census(dict(Generation=0, Species=[strain(1), strain(2)]), {})
        turns, rows = [], []
        for g in range(1, 6):
            species = [strain(1, True), strain(2, armor=1 if g == 1 else 2)]
            if g >= 2:
                species.append(strain(3, True))
            if g == 5:
                species.append(strain(4, True))
            hunt = dict(Prey=2, InjectorKills=0.1, Injectors=[dict(ID=1, Kills=0.1, Energy=0.01 if g > 1 else 0)])
            ledger = dict(Budgets=[dict(Hunt=hunt)], Outcomes=[dict(ID=1, Energy=1, Opening=1),
                                                              dict(ID=2, Energy=1, Opening=10)],
                          MutationProfiles=[], CladeFlux=[])
            state = dict(Generation=g, Species=species, Accounting=ledger,
                         Events=[dict(ID=3, Parent=1), dict(ID=4, Parent=2)])
            cells = census(state, cells)
            turns.append(generation_row(state, list(cells.values())))
            rows.extend(dict(generation=g, **c) for c in cells.values())

        result = world_row(turns, rows)
        self.assertEqual((result["gains"], result["inherited"]), (2, 1))
        self.assertEqual((result["eligible"], result["retained"]), (1, 1))
        self.assertEqual((result["killing5"], result["feeding5"]), (1, 0))
        self.assertEqual((result["armorGains"], result["armorAfterHit"]), (1, 1))
        self.assertEqual((result["afterHeavyHit"], result["armorAfterHeavyHit"]), (4, 1))
        self.assertEqual(result["maxDiet"], 0.01)
        self.assertEqual(cells[3]["priorOrganic"], 5)
        self.assertEqual((cells[4]["priorOrganic"], cells[4]["organic"]), (0, 5))

    def test_replay_weights_habitats_and_checks_firing_and_recovery(self):
        silent = dict(Capacity=5, Survivors=4, Killed=1, InjectorKills=0.5, Mass=2, Energy=10,
                      Shots=0, Reassembly=0, Fitness=1, SelectionRate=1, PreyEnergy=0, NutrientLimited=False)
        active = dict(silent, Capacity=6, Survivors=5, Energy=12, Shots=1, Reassembly=0.25, PreyEnergy=2)
        removed = dict(silent, Capacity=7, Survivors=6, Mass=1, Energy=14)
        recovery = dict(Kills=4, Potential=6, Accessible=4, Processed=3, Realised=2,
                        Dissolved=1, Particulate=0, SupportFromRecovery=1, FullRecoveryGain=2)
        local = dict(Area=0.25, Opening=8, Active=active, Silent=silent, Removed=removed, Recovery=recovery)
        other = dict(local, Area=0.75, Opening=0, Active=silent, Removed=silent,
                     Recovery={k: 0 for k in recovery})
        check_local(local)
        row = compare_carrier(dict(ID=1, Population=1), [local, other], 2)
        self.assertEqual((row["FiringGain"], row["CarryingGain"]), (0.125, -0.125))
        self.assertEqual(row["ActiveReassembly"], 0.25)
        self.assertAlmostEqual(row["RecoveryFraction"], 1 / 3)
        self.assertEqual(row["FullRecoveryResult"], "higher")
        self.assertEqual(row["CarryingResult"], "lower")
        with self.assertRaisesRegex(ValueError, "Opening mismatch"):
            compare_carrier(dict(ID=1, Population=2), [local, other], 2)
        with self.assertRaisesRegex(ValueError, "Silent"):
            check_local(dict(local, Silent=active))
        with self.assertRaisesRegex(ValueError, "Recovery"):
            check_local(dict(local, Recovery=dict(recovery, Processed=5)))

    def test_removal_quartet_requires_all_four_settings_and_the_same_build(self):
        with tempfile.TemporaryDirectory() as name:
            root = Path(name)
            config = dict(schema=1, dynamics="clade", seed=3, build="same")
            for arm, (guarantee, retry) in ARMS.items():
                (root / arm).mkdir()
                manifest = root / arm / "experiment.json"
                settings = dict(config, guaranteeInjectorRemoval=guarantee, retryFailedSplits=retry)
                manifest.write_text(json.dumps(settings), encoding="utf-8")
            self.assertEqual(len(removal_experiments(root)), 4)
            manifest.write_text(json.dumps(dict(settings, build="different")), encoding="utf-8")
            with self.assertRaisesRegex(ValueError, "build"):
                removal_experiments(root)
            manifest.write_text(json.dumps(dict(settings, noInjectors=True)), encoding="utf-8")
            with self.assertRaisesRegex(ValueError, "settings"):
                removal_experiments(root)

    def test_guaranteed_proposal_must_cover_each_carrier_once_and_have_one_outcome(self):
        previous = {2: dict(armed=True)}
        cells = {2: dict(parent=None), 3: dict(parent=2)}
        trial = dict(Parent=2, Patch=1, GuaranteedRemoval=True, Lost=["contractileInjector"], Acquired=False,
                     NewNiche=True, PositiveGain=True, Attempted=True, Daughter=3, Replaced=False)
        sample = dict(Generation=1, Player=1, Species=[dict(ID=key, Systems=[]) for key in cells],
                      Accounting=dict(AdaptationTrials=[trial]))
        row, = trial_rows(sample, previous, cells, True, True)
        self.assertTrue(row["established"])
        self.assertFalse(row["retainedID"])
        trial["Replaced"] = True
        with self.assertRaisesRegex(ValueError, "replacement"):
            list(trial_rows(sample, previous, cells, True, True))
        trial["Daughter"] = None
        with self.assertRaisesRegex(ValueError, "replacement"):
            list(trial_rows(sample, previous, cells, True, False))
        row, = trial_rows(sample, previous, cells, True, True)
        self.assertTrue(row["fallback"] and row["retainedID"])
        row, = trial_rows(sample, previous, {}, True, True)
        self.assertFalse(row["retainedID"])
        sample["Accounting"]["AdaptationTrials"].append(trial)
        with self.assertRaisesRegex(ValueError, "one removal"):
            list(trial_rows(sample, previous, cells, True, True))

    def test_pair_requires_same_build_and_explicit_control(self):
        with tempfile.TemporaryDirectory() as name:
            root = Path(name)
            config = dict(scenario="Default", seed=1, generations=1, worlds=1, checkpoint=1, schema=1,
                          build="same", dynamics="clade", treatment="combined")
            for arm in ("enabled", "control"):
                (root / arm).mkdir()
                (root / arm / "experiment.json").write_text(json.dumps(config), encoding="utf-8")
            with self.assertRaisesRegex(ValueError, "exclusion"):
                list(paired_runs(root))
            config.update(noInjectors=True, build="different")
            (root / "control/experiment.json").write_text(json.dumps(config), encoding="utf-8")
            with self.assertRaisesRegex(ValueError, "build"):
                list(paired_runs(root))


class ScavengingTests(unittest.TestCase):
    def test_count_late_feeding_separately_and_confirm_only_completed_growth(self):
        row = dict(Treatment="engulf", Seed=101, Compound="Ammonia", Released=10,
                   Hunter=dict(Jet=1, Cloud=2, Digestion=3, Reproduction=4, Stored=2, OtherUse=0, Quota=20))
        meal = scavenging_budget(row, "Hunter")
        self.assertEqual(meal["Scavenged"], 5)
        self.assertEqual(meal["ReleasePercent"], 60)
        self.assertEqual(meal["QuotaPercent"], 20)
        self.assertIsNone(meal["ConfirmedAtDivision"])
        birth = dict(Prior=0, Prey=4, Supplement=16, Quota=20)
        self.assertEqual(scavenging_budget(row, "Hunter", birth)["ConfirmedAtDivision"], 4)
        with self.assertRaises(ValueError):
            scavenging_budget(row, "Hunter", dict(birth, Supplement=18))
        row["Hunter"]["Stored"] = 0
        with self.assertRaises(ValueError):
            scavenging_budget(row, "Hunter")

    def test_use_one_godot_copy_and_reject_duplicate_or_partial_runs(self):
        line = 'Scavenging {"Treatment":"wait","Seed":101,"Compound":"Ammonia","Seconds":15}'
        record = "[Thrive] Godot /out: " + line
        samples, births = scavenging_records([record, line])
        self.assertEqual(len(samples), 1)
        self.assertFalse(births)
        with self.assertRaises(ValueError):
            scavenging_records([record, record])
        with self.assertRaises(ValueError):
            scavenging_tables([record])


class PreyRecoveryTests(unittest.TestCase):
    def test_defense_follow_up_excludes_splits_and_requires_uninterrupted_retention(self):
        cell = dict(id=3, parent=None, armor=2, priorArmor=2, adhesion=0, priorAdhesion=0,
                    priorLossFraction=0.1, lossFraction=0)
        observations = [dict(cell, generation=g) for g in range(1, 6)]
        observations[0].update(priorArmor=1)
        observations[4].update(adhesion=1)
        observations.append(dict(cell, generation=1, id=4, parent=3, priorArmor=0))
        early, late = defense_gains(observations, 5)
        self.assertEqual(early["priorLoss"], 0.1)
        self.assertTrue(early["retained5"])
        self.assertIsNone(late["retained5"])
        observations[2].update(armor=1)
        self.assertFalse(next(defense_gains(observations, 5))["retained5"])

    def test_paired_recovery_permits_only_the_element_switch(self):
        with tempfile.TemporaryDirectory() as name:
            root = Path(name)
            for arm in RECOVERY:
                (root / arm).mkdir()
                manifest = root / arm / "experiment.json"
                config = dict(systemRemoval="species", preyRecovery=arm, build="same", seed=101,
                              dynamics="clade", treatment="combined")
                manifest.write_text(json.dumps(config), encoding="utf-8")
            self.assertEqual(tuple(recovery_experiments(root)), RECOVERY)
            for change in (dict(systemRemoval="original"), dict(noInjectors=True), dict(seed=102),
                           dict(retryFailedSplits=True), dict(preyRecovery="energy"), dict(build="other")):
                manifest.write_text(json.dumps({**config, **change}), encoding="utf-8")
                with self.assertRaises(ValueError):
                    recovery_experiments(root)

    def test_cloud_pair_isolates_only_the_recovery_model(self):
        with tempfile.TemporaryDirectory() as name:
            root = Path(name)
            for arm in ("legacy", "clouds"):
                (root / arm).mkdir()
                manifest = root / arm / "experiment.json"
                config = dict(systemRemoval="species", preyRecovery="combined", corpseClouds=arm == "clouds",
                              dynamics="clade", treatment="combined", seed=101, build="same")
                manifest.write_text(json.dumps(config), encoding="utf-8")
            self.assertEqual(tuple(recovery_experiments(root, True)), ("legacy", "clouds"))
            for change in (dict(corpseClouds=False), dict(preyRecovery="energy"), dict(retryFailedSplits=True),
                           dict(noInjectors=True), dict(seed=102), dict(build="other")):
                manifest.write_text(json.dumps({**config, **change}), encoding="utf-8")
                with self.assertRaises(ValueError):
                    recovery_experiments(root, True)

    def test_metabolic_comparison_holds_clouds_nutrients_and_search_fixed(self):
        with tempfile.TemporaryDirectory() as name:
            root = Path(name)
            for arm in ("fixed", "metabolic"):
                (root / arm).mkdir()
                manifest = root / arm / "experiment.json"
                config = dict(systemRemoval="species", preyRecovery="combined", corpseClouds=True,
                              metabolicInjector=arm == "metabolic", dynamics="clade", treatment="combined",
                              seed=101, build="same")
                manifest.write_text(json.dumps(config), encoding="utf-8")
            self.assertEqual(tuple(recovery_experiments(root, metabolic_injector=True)), ("fixed", "metabolic"))
            for change in (dict(corpseClouds=False), dict(metabolicInjector=False), dict(preyRecovery="energy"),
                           dict(retryFailedSplits=True), dict(seed=102), dict(build="other")):
                manifest.write_text(json.dumps({**config, **change}), encoding="utf-8")
                with self.assertRaises(ValueError):
                    recovery_experiments(root, metabolic_injector=True)

    def test_reserve_comparison_requires_matched_metabolic_worlds(self):
        with tempfile.TemporaryDirectory() as name:
            root = Path(name)
            for arm in ("baseline", "reserves"):
                (root / arm).mkdir()
                manifest = root / arm / "experiment.json"
                config = dict(systemRemoval="species", preyRecovery="combined", corpseClouds=True,
                              metabolicInjector=True, carbohydrateReserves=arm == "reserves", dynamics="clade",
                              treatment="combined", seed=101, build="same")
                manifest.write_text(json.dumps(config), encoding="utf-8")
            self.assertEqual(tuple(recovery_experiments(root, carbohydrate_reserves=True)), ("baseline", "reserves"))
            for change in (dict(carbohydrateReserves=False), dict(metabolicInjector=False), dict(corpseClouds=False),
                           dict(preyRecovery="energy"), dict(retryFailedSplits=True), dict(noInjectors=True),
                           dict(systemRemoval="original"), dict(seed=102), dict(build="other")):
                manifest.write_text(json.dumps({**config, **change}), encoding="utf-8")
                with self.assertRaises(ValueError):
                    recovery_experiments(root, carbohydrate_reserves=True)

    def test_intercepted_and_ordinary_meals_get_one_area_correction(self):
        victim = dict(Patch=1, ID=2, Habitat="edge", BodyNitrogen=20, BodyPhosphorus=2)
        hunter = dict(Patch=1, ID=1, Habitat="edge", Primary=5, Food=5, Capacity=5)
        strike = dict(ID=1, Kills=2, Recovered=1, Energy=1)
        hunt = dict(Prey=2, Exposed=3, Killed=3, EnergyPerKill=2, InjectorKills=2, Injectors=[strike])
        source = dict(Patch=1, Habitat="edge", Hunt=hunt, Awards=[dict(ID=1, Limit=2), dict(ID=1, Limit=4)])
        ledger = dict(HabitatCompetitionVersion=1, Habitats={"1": [dict(Name="edge", Area=0.5)]},
                      OrganicMatter=dict(Rates=dict(Ingestion=0.7)), CladeFlux=[victim, hunter], Budgets=[source])
        diets, errors = prey_diets(ledger)
        self.assertEqual(errors, 0)
        diet = diets[1, "edge", 1]
        self.assertAlmostEqual(diet["InjectedNitrogen"], 28)
        self.assertAlmostEqual(diet["OrdinaryNitrogen"], 56)
        self.assertAlmostEqual(diet["InjectedPhosphorus"], 2.8)
        # A saturated catch can exceed the stock by rounding in its ordinary share only.
        source["Awards"][1]["Limit"] = 4 + 1e-7
        self.assertEqual(prey_diets(ledger)[1], 0)
        hunt["Exposed"] = 4
        self.assertGreater(prey_diets(ledger)[1], 0)
        hunt["Exposed"] = 3
        source["Awards"][1]["Limit"] = 4 + 1e-6
        self.assertGreater(prey_diets(ledger)[1], 0)
        source["Awards"][1]["Limit"] = 4
        strike["Recovered"] = 3
        self.assertGreater(prey_diets(ledger)[1], 0)
        ledger["CorpseClouds"] = True
        strike.update(Recovered=1, Nitrogen=1.8, Phosphorus=1.5)
        diets, errors = prey_diets(ledger)
        self.assertEqual(errors, 0)
        diet = diets[1, "edge", 1]
        self.assertAlmostEqual(diet["InjectedNitrogen"], 72)
        self.assertAlmostEqual(diet["InjectedPhosphorus"], 6)
        self.assertAlmostEqual(diet["OrdinaryNitrogen"], 56)
        strike["Nitrogen"] = 1.81
        self.assertGreater(prey_diets(ledger)[1], 0)

        # Same two kills. Six units of potential energy priced at the hunter's yield
        # can exceed their conventional value of four without overdrawn carbon.
        ledger["MetabolicInjector"] = True
        strike.update(Nitrogen=1.8, Potential=6, Recovered=3, Energy=3, Carbon=0.9)
        source["Awards"][0]["Limit"] = 6
        diets, errors = prey_diets(ledger)
        self.assertEqual(errors, 0)
        self.assertAlmostEqual(diets[1, "edge", 1]["OrdinaryNitrogen"], 56)
        self.assertAlmostEqual(diets[1, "edge", 1]["InjectedEnergy"], 12)
        strike["Carbon"] = 1.8
        self.assertGreater(prey_diets(ledger)[1], 0)

    def test_fixed_contact_comparison_keeps_other_food_and_limits(self):
        row = dict(Primary=6, Food=4, Cost=2, Nitrogen=2, Phosphorus=1,
                   WaterNitrogenLimit=2, WaterPhosphorusLimit=3)
        diet = dict(InjectedEnergy=4, InjectedNitrogen=6, InjectedPhosphorus=4, OrdinaryNitrogen=4)
        self.assertEqual(supported(row, diet, "energy"), 2)
        self.assertEqual(supported(row, diet, "nitrogen"), 3)
        self.assertEqual(supported(row, diet, "phosphorus"), 2)
        self.assertEqual(supported(row, diet, "combined"), 6.25)
        self.assertEqual(supported(row, diet, "combined", nutrients=False), 2.5)
        self.assertAlmostEqual(supported(row, diet, "combined", energy=False), 10 / 1.5)
        self.assertAlmostEqual(supported(row, diet, "combined", nutrients=False, energy=False), 4 / 1.5)
        row.update(Nitrogen=0, WaterNitrogenLimit=None)
        self.assertEqual(supported(row, diet, "combined"), 7)


class PersistenceTests(unittest.TestCase):
    def test_matched_runs_require_explicit_whole_history_policies(self):
        with tempfile.TemporaryDirectory() as name:
            root = Path(name)
            for arm in POLICIES:
                (root / arm).mkdir()
                manifest = root / arm / "experiment.json"
                config = dict(schema=1, systemRemoval=arm, build="same", generations=15,
                              dynamics="clade", treatment="combined")
                manifest.write_text(json.dumps(config), encoding="utf-8")
            self.assertEqual(tuple(persistence_experiments(root)), POLICIES)
            for change in (dict(systemRemoval="species"), dict(removalAllocation="species"), dict(noInjectors=True),
                           dict(retryFailedSplits=True), dict(guaranteeInjectorRemoval=True), dict(build="other")):
                manifest.write_text(json.dumps({**config, **change}), encoding="utf-8")
                with self.assertRaises(ValueError):
                    persistence_experiments(root)

    def test_split_inherits_original_gain_even_as_parent_sheds_and_reacquires(self):
        parent = dict(parent=None, armed=False, gain=False)
        daughter = dict(parent=2, armed=True, gain=False)
        roots = lineages(5, {2: parent, 3: daughter}, {2: (1, 2)})
        self.assertEqual(roots, {3: (1, 2)})
        cells = {2: dict(parent, armed=True, gain=True), 3: dict(daughter, parent=None)}
        self.assertEqual(lineages(6, cells, roots), {2: (6, 2), 3: (1, 2)})

    def test_opening_carrier_counted_once_at_furthest_stage(self):
        viable = dict(Viable=True)
        niche = dict(Replaced=False, PositiveGain=None, Barrier="NewNiche")
        gain = dict(Replaced=False, PositiveGain=True, Barrier=None)
        self.assertEqual(outcome([], []), "noProposal")
        self.assertEqual(outcome([dict(Viable=False)], []), "localFailure")
        self.assertEqual(outcome([viable], []), "offShortlist")
        self.assertEqual(outcome([viable], [niche]), "NewNiche")
        self.assertEqual(outcome([viable] * 2, [gain, niche]), "outcompeted")
        self.assertEqual(outcome([viable] * 2, [gain, dict(gain, Replaced=True)]), "replaced")
        with self.assertRaisesRegex(ValueError, "viable"):
            outcome([dict(Viable=False)], [gain])

    def test_priority_must_change_the_target_before_any_other_difference(self):
        normal = ([16], [2], [1], ["pilus"], [], [])
        priority = ([16], [2], [1], ["contractileInjector"], [3], [])
        self.assertIsNone(first_difference([normal], [normal], True))
        self.assertEqual(first_difference([normal, normal], [normal, priority], True), 2)
        with self.assertRaisesRegex(ValueError, "paid draws"):
            first_difference([normal], [([17], *priority[1:])], True)
        with self.assertRaisesRegex(ValueError, "target"):
            first_difference([priority], [normal], True)


class SystemSearchTests(unittest.TestCase):
    def test_only_extra_shortlist_wins_in_the_same_habitat_can_exceed_ordinary_attempts(self):
        attempt = dict(Patch=24, Habitat=1, Shortlisted=True)
        habitats = [dict(Name="hot", Attempts=1, Shortlisted=0), dict(Name=None, Attempts=4, Shortlisted=5)]
        profile = dict(Patch=24, Habitats=habitats, Attempts=5, Shortlisted=5)
        ledger = dict(CladeFlux=[], Outcomes=[], DispersalTrials=[], MutationProfiles=[profile],
                      ExtraSearch=dict(Attempts=[attempt]))
        self.assertEqual(habitat_selection_errors(ledger), 0)
        for mode in ("WithinBudget", "PerPatch", "PerSpecies", "InjectorFirst"):
            ledger["ExtraSearch"]["Mode"] = mode
            self.assertGreater(habitat_selection_errors(ledger), 0)
        ledger["ExtraSearch"]["Mode"] = "Removal"
        attempt["Habitat"] = 0
        self.assertGreater(habitat_selection_errors(ledger), 0)
        attempt["Habitat"] = 1
        attempt["Patch"] = 23
        self.assertGreater(habitat_selection_errors(ledger), 0)
        attempt.update(Patch=24, Shortlisted=False)
        self.assertGreater(habitat_selection_errors(ledger), 0)

    def test_search_requires_matched_arms_and_excludes_p6(self):
        with tempfile.TemporaryDirectory() as name:
            root = Path(name)
            base = dict(schema=1, dynamics="clade", generations=15, seed=101, build="same")
            for arm in ("baseline", "expanded", "removal"):
                (root / arm).mkdir()
                manifest = root / arm / "experiment.json"
                settings = base if arm == "baseline" else dict(base, extraSearch=arm)
                manifest.write_text(json.dumps(settings), encoding="utf-8")
            self.assertEqual(len(search_experiments(root)), 3)
            for flag in ("retryFailedSplits", "guaranteeInjectorRemoval", "noInjectors", "budgetedRemoval"):
                manifest.write_text(json.dumps(dict(settings, **{flag: True})), encoding="utf-8")
                with self.assertRaisesRegex(ValueError, "configuration"):
                    search_experiments(root)
            manifest.write_text(json.dumps(dict(settings, seed=102)), encoding="utf-8")
            with self.assertRaisesRegex(ValueError, "Different build"):
                search_experiments(root)
            (root / "budgeted").mkdir()
            manifest = root / "budgeted/experiment.json"
            settings = dict(base, budgetedRemoval=True)
            manifest.write_text(json.dumps(settings), encoding="utf-8")
            self.assertEqual(len(search_experiments(root, True)), 2)
            for change in (dict(extraSearch="removal"), dict(retryFailedSplits=True), dict(budgetedRemoval=False)):
                manifest.write_text(json.dumps({**settings, **change}), encoding="utf-8")
                with self.assertRaisesRegex(ValueError, "configuration"):
                    search_experiments(root, True)

    def test_allocation_pair_requires_explicit_policies_no_extra_draws_and_no_retries(self):
        with tempfile.TemporaryDirectory() as name:
            root = Path(name)
            base = dict(schema=1, dynamics="clade", generations=15, seed=101, build="same")
            for arm in ("patch", "species"):
                (root / arm).mkdir()
                manifest = root / arm / "experiment.json"
                settings = dict(base, removalAllocation=arm)
                manifest.write_text(json.dumps(settings), encoding="utf-8")
            self.assertEqual(len(search_experiments(root, allocation=True)), 2)
            for change in (dict(removalAllocation="patch"), dict(budgetedRemoval=True), dict(noInjectors=True),
                           dict(extraSearch="removal"), dict(retryFailedSplits=True), dict(guaranteeInjectorRemoval=True)):
                manifest.write_text(json.dumps({**settings, **change}), encoding="utf-8")
                with self.assertRaisesRegex(ValueError, "configuration"):
                    search_experiments(root, allocation=True)

    def test_rotation_uses_distinct_paid_draws_and_gives_eligible_groups_a_turn(self):
        slots = [dict(Parent=2 + i % 2, Patch=5, Draw=i + 1, Habitat=0, Operation="IncreaseExpression")
                 for i in range(DELETIONS)]
        trials = [dict(s, Displaced=s["Operation"], Operation="RemoveSystem") for s in slots]
        data = dict(Mode="PerSpecies", Budget=DELETIONS, Attempts=trials, Allocation=dict(Slots=slots))
        residents = [dict(ID=i, Patch=5, Founder=False, Previous=1) for i in (2, 3)]
        profiles = [dict(Patch=5, Residents=2, Attempts=32, Habitats=[dict(Attempts=32)])]
        ledger = dict(ExtraSearch=data, MutationProfiles=profiles, Outcomes=residents)
        sample = dict(Generation=7, Player=1, Accounting=ledger)
        before = {2: set(range(6)), 3: set(range(6))}
        check_allocation(sample, "species", before)
        trials[1], trials[2] = trials[2], trials[1]
        with self.assertRaisesRegex(ValueError, "out-of-turn"):
            check_allocation(sample, "species", before)
        data["Mode"] = "PerPatch"
        check_allocation(sample, "patch", before)
        trials[1] = trials[0]
        with self.assertRaisesRegex(ValueError, "repeated"):
            check_allocation(sample, "patch", before)
        trials.pop()
        with self.assertRaisesRegex(ValueError, "paid deletions"):
            check_allocation(sample, "patch", before)

    def test_partial_early_budget_requires_exhaustion_and_priority_checks_first_turn(self):
        slot = dict(Parent=2, Patch=1, Draw=1, Habitat=0, Operation="ImproveEfficiency")
        data = dict(Mode="InjectorFirst", Budget=DELETIONS, Attempts=[], Allocation=dict(Slots=[slot]))
        profile = dict(Patch=1, Residents=1, Attempts=16, Habitats=[dict(Attempts=16)])
        ledger = dict(ExtraSearch=data, MutationProfiles=[profile], Outcomes=[dict(
            ID=2, Patch=1, Previous=1, Founder=False)])
        sample = dict(Generation=2, Player=1, Accounting=ledger)
        before = {2: {"pilus", "contractileInjector"}}
        with self.assertRaisesRegex(ValueError, "Unspent"):
            check_allocation(sample, "injector-first", before, allow_unused=True)
        trial = dict(slot, Displaced=slot["Operation"], Opportunity="pilus")
        data["Attempts"].append(trial)
        with self.assertRaisesRegex(ValueError, "first turn"):
            check_allocation(sample, "injector-first", before, allow_unused=True)
        trial["Opportunity"] = "contractileInjector"
        check_allocation(sample, "injector-first", before, allow_unused=True)

    def test_range_uses_opening_residents_including_those_with_no_draw(self):
        residents = [dict(ID=i, Patch=p, Founder=False, Previous=1) for i, p in [(2, 1), (2, 3), (3, 1)]]
        residents.append(dict(ID=4, Patch=2, Founder=True, Previous=0))
        ledger = dict(ExtraSearch=dict(Allocation=dict(Slots=[dict(Parent=2, Patch=1)])), Outcomes=residents)
        sample = dict(Generation=7, Player=1, Accounting=ledger)
        before = {1: set(), 2: {"pilus"}, 3: {"wall"}}
        rows = list(range_rows(sample, before, {2: set(), 4: {"wall"}}, {(2, "pilus")}, []))
        self.assertEqual([(r["parent"], r["patches"], r["slots"], r["losses"], r["extinct"]) for r in rows],
                         [(2, 2, 1, 1, 0), (3, 1, 0, 0, 1)])

    def test_redirects_use_one_paid_slot_in_their_own_patch_and_preserve_acquisition(self):
        profile = dict(Patch=3, Residents=5, Attempts=64, Generated=24, Shortlisted=20,
                       Habitats=[dict(Attempts=64, Shortlisted=20)])
        check_budget([profile])
        for change in (dict(Attempts=65), dict(Residents=3), dict(Shortlisted=21), dict(Generated=19)):
            with self.assertRaisesRegex(ValueError, "budget"):
                check_budget([{**profile, **change}])
        data = dict(Mode="WithinBudget", Budget=1, Attempts=[])
        sample = dict(Generation=7, Player=1, Accounting=dict(ExtraSearch=data, MutationProfiles=[profile],
                                                             DiscoveryAwards=[]))
        opening = {2: {"pilus", "wall"}}

        def validate():
            return list(extra_rows(sample, "budgeted", opening, opening, {}))

        self.assertEqual(validate(), [])
        trial = dict(Parent=2, Patch=3, Habitat=0, Opportunity="wall", Operation="RemoveSystem",
                     Displaced="AdjustActivity", Generated=True, Viable=False, Shortlisted=False,
                     Replaced=False, Daughter=None, ExcludedInjector=False)
        data["Attempts"].append(trial)
        self.assertEqual(len(validate()), 1)
        data["Attempts"].append(dict(trial, Opportunity="pilus"))
        with self.assertRaisesRegex(ValueError, "redirected"):
            validate()
        data["Attempts"].pop()
        for change in (dict(Displaced="HorizontalTransfer"), dict(Displaced="AcquireSystem"),
                       dict(Displaced="Sequence"), dict(Habitat=1), dict(Patch=4)):
            data["Attempts"] = [{**trial, **change}]
            with self.assertRaisesRegex(ValueError, "redirected"):
                validate()

    def test_system_counts_use_previous_parent_for_daughters_and_exclude_deaths_from_losses(self):
        stats = defaultdict(Counter)
        before = {1: {"wall"}, 2: {"wall", "pilus"}, 3: {"pilus"}}
        after = {2: {"wall", "pump"}, 4: {"pilus", "pump"}}
        gains = transitions(stats, before, after, {4: 2}, 1)
        self.assertEqual(gains, [(2, "pump"), (4, "pump")])
        self.assertEqual(stats["wall"], dict(openings=1, daughterLosses=1))
        self.assertEqual(stats["pilus"], dict(openings=2, inherited=1, extinctions=1, losses=1))
        self.assertEqual(stats["pump"], dict(residentGains=1, daughterGains=1))

    def test_system_removal_requires_exact_budget_unique_targets_and_logged_discoveries(self):
        before = {i + 2: {"pilus"} for i in range(BUDGET)}
        attempts = [dict(Parent=k, Opportunity="pilus", Operation="RemoveSystem", Generated=True,
                         Viable=True, Shortlisted=True, Replaced=True, Daughter=None, ExcludedInjector=False)
                    for k in before]
        data = dict(Mode="Removal", Budget=BUDGET, Attempts=attempts)
        grants = [dict(ID=2, System="pump", Offer=False)]
        sample = dict(Generation=7, Player=1, Accounting=dict(ExtraSearch=data, DiscoveryAwards=grants))
        after = {k: set() for k in before}
        after[2].add("pump")
        self.assertEqual(len(list(extra_rows(sample, "removal", before, after, {}))), BUDGET)
        grants[0]["Offer"] = True
        with self.assertRaisesRegex(ValueError, "pure removal"):
            list(extra_rows(sample, "removal", before, after, {}))
        grants[0]["Offer"] = False
        attempts[-1] = attempts[0]
        with self.assertRaisesRegex(ValueError, "repeated"):
            list(extra_rows(sample, "removal", before, after, {}))
        attempts.pop()
        with self.assertRaisesRegex(ValueError, "budget"):
            list(extra_rows(sample, "removal", before, after, {}))


class PhysicalUnitTests(unittest.TestCase):
    def test_per_cell_quota_uses_standing_density_and_unscaled_hydrogen(self):
        cell = dict(VolumeFemtoliters=1, SurfaceAreaSquareMicrometers=4, WaterFemtoliters=0.7,
                    ATPCapacityAttomoles=1, ATPCapacityMillimolar=1 / 0.7, GlucoseCapacityAttomoles=100,
                    GrowthNitrogenAttomoles=2000, GrowthPhosphorusAttomoles=80)
        bacterium = dict(ID=1, FormattedName="Test", IsBacteria=True, Physical=cell, ColonySize=7)
        patch = dict(ID=5, Biome="Coastal", Population={"1": 100}, Density={"1": 0.5, "2": 3}, DissolvedHydrogen=2)
        snapshot = dict(Seed=8, Generation=2, Species=[bacterium, dict(ID=2, IsBacteria=False)], Patches=[patch])
        water = dict(patch=5, dissolvedAmmonia=40, dissolvedPhosphate=0, dissolvedIron=20, dissolvedSulfide=0)
        row, = cell_rows(snapshot, [water])
        self.assertEqual(row["hydrogen_uM"], 2)
        self.assertEqual(row["NWater_pL"], 50)
        self.assertEqual(row["NDoubling_uM"], 0.001)
        self.assertEqual(row["PDoubling_uM"], 0.00004)
        self.assertIsNone(row["PWater_pL"])
        patch["Density"]["1"] = 0
        self.assertEqual(list(cell_rows(snapshot, [water])), [])

    def test_storage_uses_archived_geometry_and_does_not_convert_surface_units_to_free_solutes(self):
        limits = dict(glucose=1.5, ammonia=1.5, phosphates=1.5, iron=0.1, hydrogensulfide=0.125,
                      oxytoxy=1, luciferase=0.5, mucilage=0.5)
        cell = dict(Capacities=limits, StorageFactor=0.5, WaterFemtoliters=1, VolumeFemtoliters=math.pi / 3)
        compounds = {name: dict(AttomolesPerUnit=2, Storage=dict(DissolvedMillimolar=2, ReserveAttomoles=2))
                     for name in ("glucose", "ammonia", "phosphates")}
        compounds["hydrogen"] = dict(AttomolesPerUnit=None, Storage=None)
        units = dict(Compounds=compounds, AncestralDiameterMicrometers=1)
        row = storage_limits(cell, units)
        self.assertEqual(row["glucoseFreeCapacity_amol"], 1)
        self.assertEqual(row["NReserveCapacity_amol"], 2)
        self.assertEqual(row["ironSurfaceBuffer_units"], 0.1)
        self.assertNotIn("ironFreeCapacity_amol", row)
        registry = list(compound_rows(units))
        self.assertEqual(registry[0]["ReserveAttomoles"], 2)
        self.assertIsNone(registry[-1]["ReserveAttomoles"])
        limits["glucose"] += 1.5
        granules = [dict(InternalName="glycogenGranules")]
        self.assertEqual(storage_limits(cell, units, granules)["glucoseReserveCapacity_amol"], 5)
        cell["GlycogenCapacityAttomoles"] = 3
        self.assertEqual(storage_limits(cell, units, granules)["glucoseFreeCapacity_amol"], 1)
        limits["ammonia"] = 2
        with self.assertRaises(ValueError):
            storage_limits(cell, units)

    def test_reference_rates_reject_converted_environmental_inputs(self):
        units = dict(Version=1, Compounds={"hydrogen": dict(AttomolesPerUnit=None, IsEnvironmental=True,
                                                          Quantity="Micromolar", Basis="H2")},
                     Reactions={"acetogenesis": dict(Inputs=[dict(Compound="hydrogen", Coefficient=0.025,
                                                                  AttomolesPerSecond=None)], Outputs=[])})
        term, = reference_terms(units)
        self.assertIsNone(term["amolPerSecond"])
        self.assertEqual(term["coefficient"], 0.025)
        units["Compounds"]["hydrogen"]["AttomolesPerUnit"] = 1
        units["Reactions"]["acetogenesis"]["Inputs"][0]["AttomolesPerSecond"] = 0.025
        with self.assertRaises(ValueError):
            list(reference_terms(units))

    def test_molecular_rates_separate_exchange_from_ambient_conditions(self):
        model = dict(Inputs=dict(hydrogen=12), Outputs=dict(glucose=1), TurnoverAttomolesPerSecond=2,
                     ResidualCarbon=4)
        raw = dict(Inputs=[dict(Compound="hydrogen", Coefficient=0.025, AttomolesPerSecond=None)],
                   Outputs=[dict(Compound="glucose", Coefficient=0.01, AttomolesPerSecond=2)], Stoichiometry=model)
        units = dict(Compounds=dict(hydrogen=dict(Basis="H2", IsEnvironmental=True),
                                    glucose=dict(Basis="sugar", IsEnvironmental=False)), Reactions=dict(test=raw))
        self.assertEqual([r["amolPerSecond"] for r in molecular_terms(units)], [24, 2, 8])
        with tempfile.TemporaryDirectory() as path:
            folder = Path(path)
            with reaction_rates(folder, units) as record:
                record(123, 0, dict(Patch=3, Species=6), 0, dict(InternalName="test", Speed=0.5))
            with (folder / "reaction_rates.csv").open(encoding="utf-8") as stream:
                rows = list(csv.DictReader(stream))
            self.assertEqual([(r["compound"], float(r["amolPerSecond"])) for r in rows],
                             [("hydrogen", 12), ("glucose", 1), ("residualCarbon", 4)])
        model["Outputs"]["glucose"] = 2
        with self.assertRaises(ValueError):
            list(molecular_terms(units))

    def test_rates_use_effective_speed_once_per_profile(self):
        with tempfile.TemporaryDirectory() as path:
            folder = Path(path)
            (folder / "modifiers").mkdir()
            units = dict(Compounds=dict(atp=dict(Basis="ATP")), Reactions=dict(test=dict(
                Inputs=[dict(Compound="oxygen", AttomolesPerSecond=None)],
                Outputs=[dict(Compound="atp", AttomolesPerSecond=3)])))
            profiles = [dict(InternalName="test", Rate=9, Speed=s, Effects=[], Sources=[]) for s in (0, 0.5)]
            cell = dict(Patch=3, Biome="Vents", Species=6, CellSpeed=2, Specialisation=1,
                        CellEffects=[], Reactions=profiles)
            with gzip.open(folder / "modifiers" / "000000.json.gz", "wt") as stream:
                json.dump(dict(Seed=123, Generation=0, Residents=[cell]), stream)
            modifier_report(folder, 123, 0, units)
            with (folder / "reaction_rates.csv").open(encoding="utf-8") as stream:
                rows = list(csv.DictReader(stream))
            self.assertEqual([(r["reactionIndex"], r["compound"], float(r["amolPerSecond"])) for r in rows],
                             [("0", "atp", 0), ("1", "atp", 1.5)])


class ModifierTests(unittest.TestCase):
    def test_export_keeps_scopes_and_separate_sources(self):
        with tempfile.TemporaryDirectory() as path:
            folder = Path(path)
            (folder / "modifiers").mkdir()
            effect = dict(ID="quality", Input=1, Requirement=0, Compound=None, Value=1.2)
            source = dict(InternalName="system", BaseRate=1, Rate=1.2, Effects=[effect])
            reaction = dict(InternalName="reaction", Rate=2.4, Speed=1, Effects=[effect], Sources=[source, source])
            cell = dict(Patch=3, Biome="Coastal", Species=1, CellSpeed=0.75, Specialisation=1,
                        CellEffects=[effect], Reactions=[reaction])
            for g in range(2):
                data = dict(Generation=g, Seed=7, Residents=[cell],
                            Definitions=dict(quality=dict(Operation="Multiply", Target="ProcessSpeed")))
                with gzip.open(folder / "modifiers" / f"{g:06}.json.gz", "wt") as f:
                    json.dump(data, f)
            self.assertEqual(data, modifier_report(folder, 7, 1))
            self.assertFalse((folder / "reaction_rates.csv").exists())
            with (folder / "modifiers.csv").open(encoding="utf-8") as f:
                rows = list(csv.DictReader(f))
            self.assertEqual(8, len(rows))
            self.assertEqual(["", "0", "0", "0"], [r["reactionIndex"] for r in rows[:4]])
            self.assertEqual(["", "", "0", "1"], [r["sourceIndex"] for r in rows[4:]])
            self.assertTrue(all(r["value"] == "1.2" for r in rows))
            with self.assertRaises(ValueError):
                modifier_report(folder, 8, 1)


class PhototrophyTests(unittest.TestCase):
    def test_older_censuses_have_no_replay(self):
        self.assertEqual([], list(phototrophy_rows({"Accounting": None})))
        self.assertEqual([], list(phototrophy_rows({"Accounting": {"PhototrophyTrials": [{"Pump": True}]}})))

    def test_support_does_not_imply_establishment(self):
        trace = dict(ParentPopulation=18, ParentPump=True, ParentRedox=False, CandidateRedox=True,
                     UnitCost=2, Energy=14, Dissolved=10, Particulate=4, Contest="Displaced", Competitor="Sibling",
                     Pressures=[dict(Pressure="Transport", Margin=1), dict(Pressure="Maintenance", Margin=-2)])
        trial = dict(Competition=trace, Patch=1, Parent=4, Pump=True, Fixation=False,
                     Target="Competition", Won=False, MinorityDecision="SiblingWon", TrialSize=5, Supported=7,
                     Estimate=None, Opening=None, Capacity=0, Closing=0)
        census = dict(Seed=101, Generation=2, Accounting=dict(PhototrophyTrials=[trial]))
        row, = phototrophy_rows(census)
        self.assertEqual("Maintenance", row["largestPenalty"])
        self.assertEqual(-1, row["margin"])
        self.assertEqual(7, row["supported"])
        self.assertIsNone(row["opening"])
        self.assertEqual(0, row["closing"])
        self.assertIsNone(row["retry"])
        trial.update(MinorityDecision="ParentDisplaced", RetryDecision="Admitted", Opening=5)
        retried, = phototrophy_rows(census)
        self.assertEqual("ParentDisplaced", retried["decision"])
        self.assertEqual("Admitted", retried["retry"])
        self.assertEqual(0, retried["closing"])
        trace.update(Contest="Blocked")
        self.assertIsNone(next(phototrophy_rows(census))["margin"])


class NutrientTests(unittest.TestCase):
    def setUp(self):
        self.water = [dict(patch=i, generation=0, dissolvedAmmonia=i, dissolvedPhosphate=i or 0.000015)
                      for i in (0, 1)]
        self.pools = [dict(patch=i, biome="Vents", OpeningDOM=10, OpeningPOM=5, MineralisedDOM=1,
                           MineralisedPOM=1, consumedDOM=2, capturedPOM=0.5, sharedDOM=1, ReleaseDOM=7)
                      for i in (0, 1)]
        key = dict(Patch=0, ID=1, Founder=False)
        self.cost = dict(key, AmmoniaCost=17, PhosphateCost=17, FeasibleAmmoniaPerSecond=0)
        flux = dict(UnitMass=1, Recruits=1, Replacements=1, ShortfallDeaths=0, BelowThreshold=0,
                    GrazingResidue=0.3, Ingested=0.7, Leakage=0.2)
        self.ledger = dict(Nutrients=dict(Version=1, ReferenceGrowthInterval=128, ReferenceAmmonia=17,
                                         ReferencePhosphate=17, Cohorts=[self.cost]),
                           Outcomes=[dict(key, Opening=11, Population=11)],
                           OrganicMatter=dict(Cohorts=[dict(key, Flux=flux)]))
        self.census = dict(Seed=101, Generation=1, Accounting=self.ledger)

    def test_local_shortfall_despite_other_patches_and_recycling(self):
        summary, (row, empty) = nutrient_metrics(self.census, self.water, self.pools)
        self.assertEqual(1, summary["shortPatches"])
        self.assertEqual(2, summary["unsupportedBirths"])
        self.assertEqual(0, empty["demandN"])
        self.assertIsNone(row["fractionN"])
        self.assertAlmostEqual(0.0003, row["deficitN"])
        self.assertAlmostEqual(0.000015, row["deficitP"])
        self.assertAlmostEqual(0.000015, row["uptakeP"])
        self.assertAlmostEqual(0.0003, row["mineralisedN"])
        self.assertAlmostEqual(0.000375, row["foodN"])
        self.assertAlmostEqual(0.000105, row["preyN"])
        self.assertAlmostEqual(0.000195, row["debrisN"])

    def test_protected_survivors_keep_their_nitrogen_and_phosphorus(self):
        self.census["Player"] = 1
        self.ledger["Adjustments"] = [dict(Patch=0, ProtectedDeaths=1)]
        self.ledger["Outcomes"][0]["Population"] = 9
        self.ledger["OrganicMatter"]["Cohorts"][0]["Flux"]["ShortfallDeaths"] = 2
        _, (row, _) = nutrient_metrics(self.census, self.water, self.pools)
        self.assertAlmostEqual(10 * 0.00015, row["selectedN"])
        self.assertAlmostEqual(2.3 * 0.00015, row["debrisN"])
        self.assertAlmostEqual(10 * 0.000015, row["selectedP"])
        self.assertAlmostEqual(2.3 * 0.000015, row["debrisP"])

    def test_fixation_is_private_and_capped_at_division_cost(self):
        self.cost["FeasibleAmmoniaPerSecond"] = 1
        for group in (self.ledger["Nutrients"]["Cohorts"], self.ledger["OrganicMatter"]["Cohorts"],
                      self.ledger["Outcomes"]):
            group.append(dict(group[0], Founder=True))
        self.ledger["Nutrients"]["Cohorts"][1].update(FeasibleAmmoniaPerSecond=0, AmmoniaCost=25, PhosphateCost=9)
        self.ledger["Outcomes"].reverse()
        _, (row, _) = nutrient_metrics(self.census, self.water, self.pools)
        self.assertAlmostEqual(0.0003, row["selfSuppliedN"])
        self.assertGreater(row["fixationPotential"], row["selfSuppliedN"])
        self.assertAlmostEqual(0.0003 * 25 / 17, row["deficitN"])
        self.assertAlmostEqual(0.00003 * (1 + 9 / 17), row["demandP"])

    def test_most_limiting_element_bounds_the_same_births(self):
        self.water[0]["dissolvedAmmonia"] = 0.000225
        summary, (row, _) = nutrient_metrics(self.census, self.water, self.pools)
        self.assertAlmostEqual(1, row["supportedBirths"])
        self.assertAlmostEqual(1, summary["unsupportedBirths"])

    def test_cutoff_is_neither_recycling_nor_negative_growth(self):
        self.ledger["Outcomes"][0].update(Opening=3, Population=0)
        self.ledger["OrganicMatter"]["Cohorts"][0]["Flux"].update(BelowThreshold=3, Replacements=0)
        _, (row, _) = nutrient_metrics(self.census, self.water, self.pools)
        self.assertAlmostEqual(0.00045, row["cutoffN"])
        self.assertAlmostEqual(0.000045, row["debrisN"])
        self.assertAlmostEqual(0.00015, row["demandN"])

    def test_legacy_and_invalid_inputs(self):
        self.assertEqual(({}, []), nutrient_metrics({}, None, []))
        for change in (dict(FeasibleAmmoniaPerSecond=math.nan), dict(AmmoniaCost=-1),
                       dict(PhosphateCost=18), dict(Founder=True)):
            self.ledger["Nutrients"]["Cohorts"] = [dict(self.cost, **change)]
            with self.assertRaises(ValueError):
                nutrient_metrics(self.census, self.water, self.pools)
        self.ledger["Nutrients"]["Cohorts"] = [self.cost, self.cost]
        with self.assertRaises(ValueError):
            nutrient_metrics(self.census, self.water, self.pools)


class PhosphorusTests(unittest.TestCase):
    def setUp(self):
        self.ledger = PhosphorusLedger(1)
        self.sites = [dict(ID=0, Region=0, Top=0, Adjacent=[])]
        self.accounting = dict(OrganicMatter=dict(Rates=ORGANIC_RATES), Adjustments=[], Transfers=[],
                               Nutrients=dict(ReferencePhosphate=1, Cohorts=[]), Outcomes=[])
        self.data = dict(Seed=17, Player=1, Accounting=self.accounting,
                         Reservoir=dict(Sites=self.sites, Rates=RESERVOIR_RATES))
        self.reservoir = dict(patch=0, OpeningDOM=0, OpeningPOM=0, consumedDOM=0, hydrolysed=0, sharedDOM=0)

    def step(self, generation, start, births, deaths=0, water=10, event=0, loss=0, replacement=0, initial=None):
        if generation == 1:
            census = dict(Generation=0, Species=[dict(ID=1, PhosphateCost=1)],
                          Patches=[dict(ID=0, Population={"1": start if initial is None else initial})])
            self.ledger.advance(census, [], [], [], [])
        self.data["Generation"] = generation
        mineral = dict(patch=0, openingPhosphate=water + event, dissolvedPhosphate=water + event - loss,
                       exchangePhosphate=0, lostPhosphate=loss, upwelling=False)
        n = dict(patch=0, biome="Vents", openingP=water, livingP=start, demandP=births + replacement,
                 selectedP=start + births - deaths, replacementP=replacement, debrisP=deaths + replacement,
                 preyP=0, cutoffP=0)
        self.accounting["Nutrients"]["Cohorts"] = [dict(Patch=0, ID=1, Founder=False, PhosphateCost=1)]
        self.accounting["Outcomes"] = [dict(Patch=0, ID=1, Founder=False, Population=n["selectedP"])]
        metrics, rows = self.ledger.advance(self.data, [n], [mineral], [self.reservoir], [])
        self.assertTrue(all(abs(r["residual"]) < 1e-12 for r in rows))
        return {r["scenario"]: r for r in rows}

    def test_first_mutation_does_not_reprice_the_starting_stock(self):
        row = self.step(1, 5, 2, initial=4)["Reference"]
        self.assertEqual(4, row["living"])
        self.assertEqual(6, row["live"])

    def test_unused_water_persists_and_events_scale_after_uptake(self):
        self.step(1, 1, 2)
        r = self.step(2, 3, 1, event=-2, loss=2)["Reference"]
        self.assertEqual(8, r["opening"])
        self.assertAlmostEqual(1.4, r["flushed"])
        self.assertAlmostEqual(1.4, r["sorbed"])
        self.assertAlmostEqual(4.2, r["closing"])
        self.assertAlmostEqual(5.2, self.step(3, 4, 0, water=6, event=1)["Reference"]["closing"])

    def test_recovery_only_after_decomposition_and_never_on_same_step(self):
        first = self.step(1, 1, 0, deaths=1, water=0)
        self.assertEqual(0, first["Reference"]["recovered"])
        self.reservoir.update(OpeningDOM=0.35, OpeningPOM=0.65)
        second = self.step(2, 0, 1, water=0)
        released = 0.35 * 0.20 + 0.65 * 0.05
        self.assertAlmostEqual(released, second["Reference"]["closing"])
        self.assertEqual(1, second["Reference"]["shortfall"])
        self.assertEqual(0, second["Reference"]["live"])
        self.assertEqual(0, second["NoRecycling"]["closing"])
        self.assertAlmostEqual(released, second["NoRecycling"]["withheld"])
        third = self.step(3, 1, 0, deaths=1, water=0)
        self.assertAlmostEqual(released, third["Reference"]["opening"])
        self.assertEqual(0, third["Reference"]["debris"])

    def test_no_free_phosphorus_from_food_or_shared_hydrolysate(self):
        self.step(1, 10, 0, deaths=10)
        self.reservoir.update(OpeningDOM=3.5, OpeningPOM=6.5, consumedDOM=1, hydrolysed=2, sharedDOM=0.7)
        row = self.step(2, 0, 0)["Reference"]
        self.assertAlmostEqual(2.3, row["food"])
        self.assertAlmostEqual(2.5 * 0.20 + 4.5 * 0.05, row["recovered"])
        self.assertAlmostEqual(2.5 * 0.80 + 4.5 * 0.15 + 0.7, row["dom"])
        self.reservoir.update(consumedDOM=0, hydrolysed=0, sharedDOM=0)
        after = self.step(3, 0, 0)["Reference"]
        self.assertAlmostEqual(2.3, after["recovered"] - after["mineralised"])

    def test_turnover_and_access_are_independent(self):
        rows = self.step(1, 10, 2, replacement=1)
        self.assertEqual(3, rows["Reference"]["demand"])
        self.assertEqual(5, rows["Turnover30"]["demand"])
        self.assertEqual(12, rows["Turnover100"]["demand"])
        self.assertEqual(2, rows["Access10"]["shortfall"])
        self.assertEqual(9, rows["Access10"]["closing"])
        self.assertAlmostEqual(11, rows["Access10"]["live"] + rows["Access10"]["debris"])

    def test_player_loss_does_not_enter_recycling(self):
        self.accounting["Adjustments"] = [dict(Patch=0, Selected=5, Adjusted=3)]
        row = self.step(1, 5, 0)["Reference"]
        self.assertEqual(2, row["removed"])
        self.assertEqual(3, row["live"])
        self.assertEqual(0, row["dom"] + row["pom"])

    def test_dilute_migrants_carry_only_the_delivered_share_of_their_donors_phosphorus(self):
        rows = {i: dict(selected=20 if i == 0 else 0, movement=0, removed=0) for i in (0, 1)}
        move_cells(rows, {(0, 1): (5, 1)}, [], [dict(From=0, To=1, ID=1, Moved=5, DepartureLimit=0.01)], 1,
                   [dict(From=0, To=1, ID=1, Before=0.1, Departed=0.01, Delivery=0.001)])
        self.assertAlmostEqual(18, rows[0]["live"])
        self.assertAlmostEqual(0.002, rows[1]["live"])
        self.assertAlmostEqual(1.998, rows[0]["removed"])
        self.assertAlmostEqual(0, rows[0]["movement"] + rows[1]["movement"])

    def test_moves_carry_the_selected_species_quota(self):
        rows = {i: dict(selected=20 if i == 0 else 0, movement=0) for i in (0, 1)}
        move_cells(rows, {(0, 1): (5, 0.75), (0, 2): (5, 0.25)}, [],
                   [dict(From=0, To=1, ID=1, Moved=2)], 1)
        self.assertEqual(14, rows[0]["live"])
        self.assertEqual(6, rows[1]["live"])
        self.assertEqual(-6, rows[0]["movement"])

    def test_exchange_uses_remaining_water_and_donor_composition(self):
        sites = {i: dict(Region=1, Top=i, Adjacent=[1 - i]) for i in (0, 1)}
        minerals = {i: dict(openingPhosphate=10, exchangePhosphate=0, lostPhosphate=0, upwelling=i == 0,
                            dissolvedPhosphate=10) for i in sites}
        links = water_links(sites, minerals)
        stocks = {0: Stock(2, 0, dom=2), 1: Stock(10, 0)}
        rows = {i: dict(beforeMix=stocks[i].water, live=0, food=0, dom=0, pom=0, exchange=0, movement=0,
                        recovered=0, load=0, flushed=0, organicExchange=0, removed=0, cutoff=0, withheld=0)
                for i in sites}
        paths = route_organics({0: dict(OpeningDOM=10, consumedDOM=0, OpeningPOM=0, hydrolysed=0)},
                               [(0, 1, 0, 2)], RESERVOIR_RATES)
        end = settle(rows, stocks, {0: (2, 0), 1: (0, 0)}, links, paths, minerals)
        self.assertAlmostEqual(4.8, end[0].water)
        self.assertAlmostEqual(7.2, end[1].water)
        self.assertAlmostEqual(0.5, end[1].dom)
        self.assertAlmostEqual(1.5, end[0].dom)
        minerals[0]["exchangePhosphate"] = 1
        with self.assertRaises(ValueError):
            water_links(sites, minerals)

    def test_legacy_data_and_missing_intervals(self):
        self.assertEqual(({}, []), self.ledger.advance({}, [], [], [], []))
        self.step(1, 1, 1)
        with self.assertRaises(ValueError):
            self.step(3, 2, 0)
        with self.assertRaises(ValueError):
            self.ledger.advance({}, [], [], [], [])


class TurnoverTests(unittest.TestCase):
    def test_no_same_day_reuse_of_deaths_or_imports(self):
        r = window(0, 0.015, 0.01, 1000, 0.1, 1000, Rates(), days=1)
        self.assertEqual(0, r["uptake"])
        self.assertAlmostEqual(900, r["endCells"])
        self.assertAlmostEqual(0.0009, r["recycled"])
        self.assertAlmostEqual(0.0019, r["endWater"])
        self.assertAlmostEqual(0.0105, r["endOrganic"])
        self.assertIsNone(r["day30"])

    def test_saturating_uptake_and_units(self):
        r = window(0.04, 0.015, 0, 1000, 0, 2000, Rates(exchange=0), days=1)
        self.assertAlmostEqual(0.003, r["uptake"])
        self.assertAlmostEqual(1100, r["endCells"])
        self.assertAlmostEqual(0.037, r["endWater"])

    def test_turnover_energy_adjustment_does_not_double_charge(self):
        cohorts = [(10, 10, 1, 2), (5, 10, 2, 1)]
        self.assertEqual(15, supported_cells(cohorts, 0.1, Rates()))
        self.assertEqual(12, supported_cells(cohorts, 0.1, Rates(turnover=0.2)))
        self.assertEqual(7, supported_cells(cohorts, 0.1, Rates(energy=0.5)))

    def test_open_equilibrium_and_long_run_agree(self):
        for supply in (0.012, 0.05, 0.12):
            r = window(0.07, 0.015, 0.02, 1000, supply, 4000, Rates(), days=10000)
            self.assertAlmostEqual(r["endCells"], r["steadyCells"], places=5)
            self.assertAlmostEqual(0, r["residual"])
        r = window(0.07, 0.015, 0, 1000, 0.05, 4000, Rates())
        self.assertAlmostEqual(0.04 / 3, r["criticalP"])
        self.assertEqual("Supply", r["limiting"])
        self.assertAlmostEqual((0.05 - 0.04 / 3) / 0.000015, r["steadyCells"])

    def test_organic_delay_and_finite_inventory(self):
        fast = Rates(exchange=0, export=0, processing=0.4)
        for speed in (fast, fast._replace(processing=0.025)):
            r = window(0.06, 0.015, 0.005, 1000, 0, 10000, speed, days=10000)
            self.assertAlmostEqual(0.08, r["endWater"] + r["endLive"] + r["endOrganic"])
            self.assertAlmostEqual(r["endCells"], r["steadyCells"], places=5)
            self.assertEqual("Inventory", r["limiting"])
        self.assertLess(r["steadyCells"], 1000)

    def test_turnover_can_exceed_maximum_transport(self):
        r = window(1, 0.015, 0, 1000, 1, 2000, Rates(uptake=0.000001))
        self.assertIsNone(r["criticalP"])
        self.assertEqual("Uptake", r["limiting"])
        self.assertEqual(0, r["steadyCells"])

    def test_zero_energy_prevents_production(self):
        r = window(0.3, 0.015, 0, 1000, 0.1, 0, Rates())
        self.assertEqual(0, r["uptake"])
        self.assertAlmostEqual(0, r["endCells"])
        self.assertEqual("Energy", r["limiting"])

    def test_negative_stock_and_impossible_rates_fail(self):
        for rates in (Rates(export=1.1), Rates(turnover=0), Rates(half=math.nan)):
            with self.assertRaises(ValueError):
                window(0.1, 1, 0, 1, 0.1, 1, rates)
        with self.assertRaises(ValueError):
            window(-1, 1, 0, 1, 0, 1, Rates())

    def test_new_arrivals_are_pending_until_selection(self):
        data = dict(Generation=1, Seed=101, Patches=[dict(ID=1, Population={"8": 100}), dict(ID=2, Population={})],
                    Accounting=dict(OrganicMatter=dict(Rates=ORGANIC_RATES, Cohorts=[]), Outcomes=[]))
        stock = dict(scenario="Reference", patch=1, biome="Vents", closing=0.1, live=0.0015, dom=0, pom=0, food=0)
        costs = [stock, dict(stock, patch=2, live=0, closing=0.03)]
        metrics, entries = ecological_metrics(data, costs, [(1, 2, 0.08)])
        self.assertEqual(0, metrics["ecoPatches"])
        self.assertEqual(1, metrics["ecoPending"])
        self.assertEqual([], entries)
        cohort = dict(Patch=1, ID=8, Founder=False)
        data["Accounting"]["Outcomes"].append(dict(cohort, Population=100, Capacity=0, Energy=0, Cost=1))
        data["Accounting"]["OrganicMatter"]["Cohorts"].append(dict(cohort, Flux=dict(UnitMass=1)))
        metrics, entries = ecological_metrics(data, costs, [(1, 2, 0.08)])
        self.assertEqual(0, metrics["ecoPending"])
        self.assertEqual(1, metrics["ecoPatches"])
        self.assertEqual(1, metrics["ecoBelow"])
        self.assertEqual(0, metrics["ecoEnergyCells"])
        self.assertAlmostEqual(0.03, entries[0]["neighbourP"])
        self.assertEqual(({}, []), ecological_metrics({}, [], []))


class PlanetTests(unittest.TestCase):
    def setUp(self):
        self.patch = dict(ID=5, Biome="Coastal", DissolvedIron=3, DissolvedSulfide=0, DissolvedPhosphate=0.02,
                          MicromolarPerUnit=5, Population={"7": 100}, Biomass=100, Compounds={})
        self.stock = dict(scenario="Reference", patch=5, closing=0.1, live=0.0015, dom=0, pom=0, food=0)
        self.carbon = dict(Dissolved=10, Particulate=5)
        self.award = dict(ID=7, Founder=False, Energy=100)
        self.budget = dict(Compound="Sunlight", Chunk=None, Patch=5, Allocated=100, Awards=[self.award],
                           IsPrey=False)
        cohort = dict(self.award, Population=100, Capacity=100, Patch=5)
        self.data = dict(Seed=1, Generation=1,
                         Patches=[self.patch, dict(self.patch, ID=9, Population={}, Biomass=0, Biome="Seafloor")],
                         Accounting=dict(Outcomes=[cohort], Budgets=[self.budget], ResourceChanges=[]),
                         Reservoir=dict(Sites=[dict(ID=5, Region=0), dict(ID=9, Region=0)],
                                        Stocks={"5": self.carbon, "9": self.carbon}))
        self.stocks = [self.stock, dict(self.stock, patch=9, live=0, closing=0.01)]

    def planet(self):
        return Planet(self.data, {p["ID"]: p for p in self.data["Patches"]}, self.stocks, [(5, 9, 0.08)])

    def habitat(self, trial=Trial()):
        self.data["Accounting"]["OrganicMatter"] = dict(
            Cohorts=[dict(ID=7, Patch=5, Founder=False, Flux=dict(UnitMass=1))])
        for s in self.data["Reservoir"]["Sites"]:
            s.setdefault("Top", 0)
            s.update(Adjacent=[9 if s["ID"] == 5 else 5])
        return Habitat(self.data, self.stocks, trial)

    def test_hydrogen_replay_limits_awards_and_accounts_for_exchange(self):
        self.patch.update(DissolvedHydrogen=1, HydrogenInput=0.01)
        self.budget.update(Compound="Hydrogen", MaxWithdrawal=0.18, Available=100)
        habitat = self.habitat()
        coast, bed = self.planet().run("Hydrogen", Experiment(), 1)
        self.assertGreater(coast["hydrogenUsed"], 0)
        self.assertGreater(coast["exudate"], 0)
        self.assertGreater(bed["hydrogenStock"], 0)
        self.assertAlmostEqual(coast["hydrogenExchange"], -bed["hydrogenExchange"])
        self.assertAlmostEqual(1 + 365 * 0.01, sum(row["hydrogenStock"] + row["hydrogenUsed"] +
                                                  row["hydrogenLost"] for row in (coast, bed)))
        states, _ = solve(habitat)
        check_day(habitat, states)
        self.assertGreater(states[0].density, 0)
        self.patch.update(DissolvedHydrogen=0, HydrogenInput=0)
        coast, bed = self.planet().run("Dry", Experiment(), 1)
        self.assertEqual(coast["hydrogen"], 0)
        self.assertEqual(coast["exudate"], 0)
        self.assertEqual(solve(self.habitat())[0][0].density, 0)

    def test_local_supplies_are_independent_of_opening_concentrations(self):
        self.patch["Biome"] = "Vents"
        expected = source(self.patch, Trial())
        self.patch.update(DissolvedIron=100, DissolvedSulfide=1)
        self.assertEqual(expected, source(self.patch, Trial(continental=0, sedimentary=0)))
        self.assertEqual(0, source(self.patch, Trial(hydrothermal=0))[0][1])
        self.assertGreater(expected[0][1], 0)
        self.patch["Biome"] = "Epipelagic"
        self.assertEqual((0, 0, 0), source(self.patch, Trial())[0])

    def test_exchange_dilutes_vent_water_and_preserves_uniform_concentrations(self):
        self.patch["Biome"] = "Vents"
        m = self.habitat()
        control = self.habitat(Trial(dilution=False))
        self.assertAlmostEqual(m.links[1][0][1], 0.001 * control.links[1][0][1])
        self.assertEqual(m.links[0], control.links[0])
        self.assertEqual(1, delivery("Epipelagic", "Epipelagic", Trial()))
        self.assertAlmostEqual(m.incoming([(1, 0, 0)] * 2, 1, 0) - m.inputs[1][0], m.links[1][0][1])

    def test_local_supply_and_exposure_limits(self):
        for request in (0, 0.0001, 100):
            for use in (0, 0.25, 1):
                concentration = available(0.03, 0.005, request, use)
                self.assertAlmostEqual(0.03, concentration * 0.005 + use * min(request, 0.18 * concentration))

    def test_independent_dilution_controls(self):
        trial = Trial(bed_delivery=0.01, vent_delivery=0.0001)
        self.assertEqual(0.01, delivery("Seafloor", "Mesopelagic", trial))
        self.assertEqual(0.0001, delivery("Vents", "Seafloor", trial))
        self.assertEqual(0.1, delivery("Coastal", "Epipelagic", trial))
        self.assertEqual(1, delivery("Seafloor", "Vents", trial))

    def test_local_stationary_solution_replays_daily_budget(self):
        m = self.habitat()
        result, _ = solve(m)
        check_day(m, result)
        self.assertGreater(result[0].density, 0)
        self.assertLessEqual(result[0].density, 100)
        self.assertEqual("Empty", result[1].limit)
        self.assertAlmostEqual(result[0].density, perturb(m, result, 1)[0])
        self.assertIsNone(perturb(m, result, 0.8)[1])
        self.assertEqual(100, m.cells[0].cells)
        self.assertAlmostEqual(0.0015, m.cells[0].live)

    def test_depleting_stock_cannot_fund_a_stationary_community(self):
        self.patch["Biome"] = "Epipelagic"
        self.patch["DissolvedSulfide"] = 5
        self.budget.update(Compound="Hydrogensulfide", MaxWithdrawal=1, Available=100)
        m = self.habitat()
        result, _ = solve(m)
        check_day(m, result)
        self.assertEqual(0, result[0].density)
        self.assertGreater(finite_window(m, 1)[0][0], 0)

    def column(self, trial, consumer=False):
        self.data["Reservoir"]["Rates"] = RESERVOIR_RATES
        self.data["Reservoir"]["Sites"][0].update(Bottom=10)
        self.data["Reservoir"]["Sites"][1].update(Top=10, Bottom=20)
        if consumer:
            self.data["Patches"][1].update(Population={"8": 10}, Biomass=10)
            self.stocks[1]["live"] = 0.00015
            self.data["Accounting"]["Outcomes"].append(dict(self.award, ID=8, Patch=9, Population=10, Capacity=100))
            self.data["Accounting"]["Budgets"].append(
                dict(self.budget, Compound="POM", Patch=9, Awards=[dict(self.award, ID=8)]))
        model = self.habitat()
        cycle = Recycling(model, self.data["Reservoir"], trial)
        states, _ = solve(model, cycle)
        check_day(model, states, cycle)
        return states, cycle.rows

    def test_snow_reaches_an_empty_bed_without_creating_consumers(self):
        states, rows = self.column(Routing())
        self.assertEqual("Empty", states[1].limit)
        self.assertGreater(states[1].pom, 0)
        self.assertGreater(states[1].dom, 0)
        self.assertEqual(0, rows[9]["captured"])
        self.assertEqual(rows[5]["OutflowPOM"], rows[9]["InflowPOM"])
        self.assertEqual(0, rows[9]["reduced"])

    def test_snow_can_support_a_recorded_particle_consumer(self):
        states, rows = self.column(Routing(), True)
        self.assertGreater(states[1].density, 0)
        self.assertAlmostEqual(states[1].density, rows[9]["capturedPOM"] * 0.72)
        self.assertEqual(0, rows[9]["consumedDOM"])
        self.assertGreater(rows[9]["sharedDOM"], 0)

    def test_finite_archived_food_cannot_sustain_an_isolated_decomposer(self):
        states, rows = self.column(Routing(sinking=0), True)
        self.assertEqual(0, states[1].density)
        self.assertEqual(0, rows[9]["InflowPOM"])

    def test_returned_iron_needs_oxidation_and_a_paid_meal(self):
        self.budget["Awards"][0]["IronEnergy"] = 100
        self.data["Accounting"]["Budgets"].append(
            dict(self.budget, Compound="DOM", Awards=[dict(self.award, IronEnergy=0)]))
        states, rows = self.column(Routing())
        r = rows[5]
        self.assertGreater(r["reduced"], 0)
        self.assertAlmostEqual(r["oxidized"], r["reduced"] + r["buried"] + r["sunk"])
        self.assertAlmostEqual(r["donorC"] * 4, r["reduced"])
        self.assertLessEqual(r["donorC"], 0.125 * CARBON * r["captured"])
        self.assertGreater(rows[9]["settled"], 0)
        self.assertEqual(0, rows[9]["reduced"])
        self.assertGreater(states[0].density, 0)

    def test_iron_reduction_gates_and_caps(self):
        self.assertEqual(0, reduction(1, 0, 0, 1))
        self.assertEqual(0, reduction(0, 100, 0, 1))
        self.assertEqual(0, reduction(1, 100, 0.02, 1))
        self.assertEqual(0, reduction(1, 100, 0, 0))
        self.assertAlmostEqual(0.1, reduction(1, 1000, 0, 1))
        self.assertAlmostEqual(0.02, reduction(1, 1000, 0, 1, 0.02))
        self.assertAlmostEqual(CARBON * 0.5, reduction(1, 1, 0, 0.5))

    def test_stationary_phosphate_limit_honours_return_and_burial(self):
        self.patch["Biome"] = "Seafloor"
        values = []
        for burial in (0.01, 0.5):
            m = self.habitat(Trial(burial=burial))
            result, _ = solve(m)
            check_day(m, result)
            self.assertAlmostEqual(result[0].density, perturb(m, result, 1)[0], places=6)
            values.append(result[0].density)
        self.assertGreater(values[0], values[1])

    def test_unassessed_biomes_have_no_invented_equilibrium(self):
        row = dict(generation=10, scenario="Local", biome="Cave", assessed=0, limiting="Pending",
                   iron=1, sulfide=0, phosphate=0.1)
        result, = summarize([row])
        self.assertIsNone(result["equilibrium"])
        self.assertEqual(1, result["pending"])
        self.assertEqual(1, result["iron"])

    def community(self, plan, settings=Experiment()):
        return Community(self.patch, self.stock, self.carbon, plan, 100, True, settings)

    def test_edges_move_material_once_and_do_not_relay_in_one_day(self):
        levels = [1.0, 0.0, 0.0]
        for v in mix(levels, levels, levels, [(0, 1, 0.2), (1, 2, 0.2)]):
            self.assertEqual([0.8, 0.2, 0.0], v)
        self.assertEqual([1.0, 0.0, 0.0], levels)

    def test_closed_budget_with_export_to_seabed_and_delayed_release(self):
        coast, bed = self.planet().run("Test", Experiment(weathering=False), 1)
        self.assertGreater(coast["sinking"], 0)
        self.assertEqual(0, coast["deposited"])
        self.assertAlmostEqual(coast["sinking"], bed["deposited"])
        self.assertGreater(bed["released"], 0)
        self.assertGreater(bed["buried"], 0)
        self.assertAlmostEqual(bed["deposited"], bed["released"] + bed["buried"] + bed["sediment"])
        self.assertAlmostEqual(coast["exchange"], -bed["exchange"])
        self.assertAlmostEqual(0.1115, sum(r[k] for r in (coast, bed)
                                         for k in ("water", "live", "sediment", "buried", "organic")))

    def test_external_load_and_no_burial(self):
        coast, bed = self.planet().run("Test", Experiment(burial=0), 1)
        self.assertAlmostEqual(0.2 / 20000, coast["weathered"])
        self.assertEqual(0, bed["weathered"])
        self.assertEqual(0, bed["buried"])

    def test_annual_weathering_is_a_map_average(self):
        coast, bed = self.planet().run("Test", Experiment(annual_p=0.0002), 1)
        self.assertAlmostEqual(0.0004, coast["weathered"])
        self.assertEqual(0, bed["weathered"])
        self.assertEqual(0, self.planet().run("Test", Experiment(annual_p=0), 1)[0]["weathered"])

    def test_shared_iron_pool_and_light_split(self):
        self.award["IronEnergy"] = 80
        site = self.planet()
        self.assertAlmostEqual(0.08, site.plans[5]["ironLight"][0])
        self.assertEqual(20, site.plans[5]["light"][1])
        plan = dict(iron=[1, 10, 10, 0], ironLight=[1, 1000, 10, 0], light=[0, 5, 5, 0])
        a = self.community(plan)
        support, fe, _, _, _ = a.feed(100, 1, 0)
        self.assertAlmostEqual(0.18, fe)
        self.assertAlmostEqual(6.8, support)
        self.assertEqual(5, a.feed(100, 0, 0)[0])
        b = self.community(plan, Experiment(mineral_days=30))
        self.assertAlmostEqual(2 / 30, b.feed(100, 1, 0)[1])

    def test_deposits_and_organics_cannot_be_reused(self):
        c = self.community({("deposit", "ore"): [1, 10, 10, 1],
                            "dom": [10, 7.2, 5, 0], "pom": [5, 2.34, 2, 0]})
        for _ in range(200):
            c.feed(100, 0, 0)
        c.check()
        self.assertAlmostEqual(1, c.flows["depositUsed"])
        self.assertAlmostEqual(10, c.earned["deposit"])
        self.assertAlmostEqual(15, c.flows["domTaken"] + c.flows["pomTaken"])
        self.assertAlmostEqual(15 * 0.72, c.earned["dom"] + c.earned["pom"])

    def test_catches_come_from_fresh_losses(self):
        self.budget.update(IsPrey=True, Hunt=dict(Prey=7, PreyFounder=False, EnergyPerKill=1, Biomass=1))
        c = self.community(self.planet().plans[5])
        c.advance(0.1, 0, 0, False)
        c.check()
        self.assertAlmostEqual(10, c.flows["preyTaken"])
        self.assertAlmostEqual(7, c.earned["prey"])
        self.assertAlmostEqual(3, c.flows["debris"])
        self.assertEqual(0, c.feed(0, 0, 0)[-1])

    def test_metabolic_and_ordinary_catches_share_mortality_but_keep_distinct_yields(self):
        self.data["Accounting"]["MetabolicInjector"] = True
        strike = dict(ID=7, Founder=False, Kills=2, Energy=8, Carbon=0.5)
        self.budget.update(IsPrey=True, Allocated=12,
                           Awards=[dict(self.award, Energy=4), dict(self.award, Energy=8)],
                           Hunt=dict(Prey=7, PreyFounder=False, EnergyPerKill=1, Biomass=1, Injectors=[strike]))
        c = self.community(self.planet().plans[5])
        c.advance(0.1, 0, 0, False)
        c.check()
        self.assertAlmostEqual(6, c.flows["preyTaken"])
        self.assertAlmostEqual(8 + 4 * 0.7, c.earned["prey"])
        self.assertAlmostEqual(10 - 0.5 - 4 * 0.7, c.flows["debris"])

    def test_capture_limited_by_both_prey_count_and_dead_mass(self):
        for mass, count in ((0.5, 10), (2, 5)):
            plan = {("prey", 8, False, mass): [20, 10, 10, 1]}
            c = self.community(plan)
            c.advance(0.1, 0, 0, False)
            c.check()
            self.assertEqual(count, c.flows["preyTaken"])
            self.assertEqual(count * mass, c.flows["preyMass"])
            self.assertAlmostEqual(10 - 0.70 * count * mass, c.flows["debris"])

    def test_only_carbon_fixing_chunks_release_exudate(self):
        for compound in ("Iron", "Hydrogensulfide"):
            c = self.community({("deposit", "chunk", compound): [1, 10, 10, 10]})
            c.advance(0.1, 0, 0, False)
            c.check()
            self.assertEqual(compound == "Hydrogensulfide", c.flows["exudate"] > 0)

    def test_arrivals_are_held_and_replays_independent(self):
        self.data["Accounting"]["Outcomes"].clear()
        p = self.planet()
        first = p.run("Test", Experiment(), 1)
        self.assertEqual(first, p.run("Test", Experiment(), 1))
        self.assertFalse(first[0]["assessed"])
        self.assertEqual(self.stock["live"], first[0]["live"])
        self.assertEqual(0, first[0]["uptake"])

    def test_mineral_recovery_is_explicit_and_only_at_sources(self):
        self.data["Patches"][1]["DissolvedIron"] = 1
        initial = {p["ID"]: dict(p, DissolvedIron=8) for p in self.data["Patches"]}
        planet = Planet(self.data, initial, self.stocks, [])
        coast, bed = planet.run("Test", Experiment(), 1)
        self.assertEqual(0, coast["ironInput"])
        self.assertGreater(bed["ironInput"], 0)
        self.assertAlmostEqual(bed["ironStock"], 1 + bed["ironInput"])
        self.assertEqual(1, planet.run("Test", Experiment(recovery=0), 1)[1]["ironStock"])

    def test_new_iron_is_shared_in_proportion_to_deficits(self):
        self.patch["Biome"] = "Vents"
        initial = {5: dict(self.patch, DissolvedIron=4), 9: dict(self.data["Patches"][1], DissolvedIron=6)}
        planet = Planet(self.data, initial, self.stocks, [])
        a, b = planet.run("Test", Experiment(annual_iron=0.01), 1)
        self.assertAlmostEqual(0.02, 5 * (a["ironInput"] + b["ironInput"]))
        self.assertAlmostEqual(3 * a["ironInput"], b["ironInput"])
        self.assertEqual(0, planet.run("Test", Experiment(annual_iron=0), 1)[0]["ironInput"])
        unrestricted = planet.run("Test", Experiment(), 1)
        self.assertEqual(unrestricted, planet.run("Test", Experiment(annual_iron=1000), 1))

    def test_replacement_excludes_finite_energy_and_counts_only_last_year(self):
        before = dict(year=9, iron=0, ironLight=30, light=0, ambient=0, deposit=10, glucose=0,
                      sulfide=0, sulfideInput=0, sulfideUsed=0, ironInput=1, ironUsed=1, weathered=1, buried=2)
        last = dict(before, year=10, meanCells=120, ironLight=50, light=10, deposit=20,
                    ironInput=2, ironUsed=3, weathered=3, buried=4)
        # Half the iron award plus all sunlight covers 20 of 40 primary energy units.
        self.assertEqual(60, replacement_density([before, last])["supported"])
        last["weathered"] = 1.5
        self.assertEqual(30, replacement_density([before, last])["supported"])
        self.assertEqual(0, replacement_density([before, dict(before, year=10, meanCells=10)])["supported"])


class MineralCalibrationTests(unittest.TestCase):
    def setUp(self):
        self.cohort = dict(Patch=3, ID=7, Founder=False)
        other = dict(self.cohort, Founder=True)
        self.sample = dict(Patches=[dict(ID=3, MicromolarPerUnit=5)], Accounting=dict(OrganicMatter=dict(
            Cohorts=[dict(self.cohort, Flux=dict(UnitMass=1)), dict(other, Flux=dict(UnitMass=2))])))

    def test_cell_day_units_and_yields(self):
        yields = Yields(carbon_fg=12, carbon_per_sulfide=0.5, carbohydrate_g_per_mol_iron=1)
        self.assertAlmostEqual(0.0002 / 0.9, yields.demand("sulfide"))
        self.assertAlmostEqual(0.0004 / 0.9, yields.demand("ironLight"))
        self.assertAlmostEqual(0.003, yields.demand("iron"))
        self.assertAlmostEqual(0.0001, inputs(0.1332))

    def test_cohort_mass_and_partial_day_before_pooling(self):
        price = MineralCost(self.sample, Yields())
        amount = price(self.cohort, "ironLight", False, 0.25, 1)
        other = price(dict(self.cohort, Founder=True), "ironLight", False, 0.75, 2)
        self.assertAlmostEqual(6 * amount, other)
        cells, mass, previous, pmol = price.requests[3, "ironLight", False]
        self.assertEqual((1, 1.75, 3), (cells, mass, previous))
        self.assertAlmostEqual(5 * (amount + other), pmol)

    def test_chunk_uncertainty_does_not_change_dissolved_cost(self):
        price = MineralCost(self.sample, Yields(deposit_scale=100))
        dissolved = price(self.cohort, "iron", False, 1, 1)
        solid = price(self.cohort, "iron", True, 1, 1)
        self.assertAlmostEqual(dissolved, 100 * solid)
        self.assertAlmostEqual(dissolved * 5, Yields().demand("iron"))

    def test_transport_controls_are_independent(self):
        pools = [1, 0]
        changed = [0.75, 0.25]
        self.assertEqual((changed, pools, changed), mix(pools, pools, pools, [(0, 1, 0.25)], iron_mixing=0))
        self.assertEqual((pools, changed, changed), mix(pools, pools, pools, [(0, 1, 0.25)], phosphate_mixing=0))

    def test_phosphorus_grid_changes_one_input_at_a_time(self):
        runs = list(scenarios())
        self.assertEqual(len(runs), len(set(name for name, _, _ in runs)))
        grid = {(s.annual_p, s.burial) for _, _, s in runs if s.annual_p is not None}
        self.assertEqual({(inputs(p), b) for p in (0, 0.0015, 0.015, 0.3) for b in (0.002, 0.01, 0.12)}, grid)

    def test_reject_heat_and_unmatched_histories(self):
        with tempfile.TemporaryDirectory() as d:
            path = Path(d)
            data = dict(Generation=1, TotalPassedTime=50000000, Seed=42,
                        Accounting=dict(Budgets=[dict(Compound="Temperature")]))
            with gzip.open(path / "000001.json.gz", "wt") as stream:
                json.dump(data, stream)
            with self.assertRaisesRegex(ValueError, "Heat"):
                snapshot(path, 1, 42)
            with self.assertRaisesRegex(ValueError, "census"):
                snapshot(path, 1, 41)


class MineralTests(unittest.TestCase):
    def setUp(self):
        self.data = sample(1, [12], [1, 0])
        self.balances = []
        self.data.update(Seed=101, Accounting=dict(MineralBalances=self.balances))
        for i, patch in enumerate(self.data["Patches"]):
            patch.update(Biome="Vents", MicromolarPerUnit=5, DissolvedIron=3, DissolvedSulfide=1, Upwelling=False)
            patch["Compounds"].update(Iron=dict(Density=0.5, Amount=6), Hydrogensulfide=dict(Density=1, Amount=1))
            self.balances.append(dict(Patch=i, Opening=dict(Iron=5-2*i, Sulfide=3),
                                      Exchange=dict(Iron=2*i-1, Sulfide=0), Precipitated=1,
                                      Lost=dict(Iron=0, Sulfide=1), Closing=dict(Iron=3, Sulfide=1)))

    def test_cloud_concentrations_and_equimolar_sink(self):
        means, rows = mineral_metrics(self.data)
        self.assertEqual(dict(dissolvedIron=15, dissolvedSulfide=5, FeS=5), means)
        self.assertEqual(-5, rows[0]["exchangeIron"])
        self.assertEqual(0, rows[1]["cells"])
        self.balances[1]["Precipitated"] = 0
        with self.assertRaises(ValueError):
            mineral_metrics(self.data)

    def test_live_support_and_ferric_balances_are_separate_from_the_census(self):
        self.data.update(HabitatIterations=12, HabitatMs=3, Reservoir=dict(Changes=[]))
        balances = self.data["Accounting"]["IronBalances"] = []
        for patch in self.data["Patches"]:
            patch.update(ReactiveFerric=0.95, Support=dict(Assessed=patch["ID"] == 0, Density=0.04,
                         Iron=1, Sulfide=1, Dissolved=1, Particulate=1, Phosphate=1))
            self.data["Reservoir"]["Changes"].append(dict(Patch=patch["ID"], Consumed=0,
                                                          Activity=dict(Hydrolysed=0)))
            balances.append(dict(Patch=patch["ID"], Opening=1, Imported=0, Exported=0, Buried=0.05,
                                 Closing=0.95, Oxidised=0, Reduced=0))
        metrics, rows = mineral_metrics(self.data)
        self.assertEqual(1, metrics["assessedHabitats"])
        self.assertEqual(0.04, rows[0]["supportedCellsPerMicrolitre"])
        self.assertIsNone(rows[1]["supportedCellsPerMicrolitre"])
        balances[0].update(Buried=0, Reduced=0.05)
        with self.assertRaises(ValueError):
            mineral_metrics(self.data)

    def test_nutrients_use_separate_scales_and_distinguish_legacy_vent_supply(self):
        for p, b in zip(self.data["Patches"], self.balances):
            p.update(DissolvedAmmonia=6, DissolvedPhosphate=0.02)
            p["Compounds"].update(Ammonia=dict(Density=0.00006, Amount=200000),
                                  Phosphates=dict(Density=0.00006, Amount=250000), Nitrogen=dict(Ambient=0.6))
            b.update(AmmoniaInput=1)
            b["Opening"].update(Ammonia=5, Phosphate=0.025)
            b["Exchange"].update(Ammonia=0, Phosphate=0)
            b["Lost"].update(Ammonia=0, Phosphate=0.005)
            b["Closing"].update(Ammonia=6, Phosphate=0.02)
        means, rows = mineral_metrics(self.data)
        self.assertEqual(30, means["dissolvedAmmonia"])
        self.assertEqual(0.1, means["dissolvedPhosphate"])
        self.assertEqual(390, rows[0]["referenceN2"])
        self.data["Patches"][0]["Biome"] = "Epipelagic"
        with self.assertRaises(ValueError):
            mineral_metrics(self.data)
        self.balances[0]["AmmoniaInput"] = 0
        with self.assertRaises(ValueError):
            mineral_metrics(self.data)

        for b in self.balances:
            del b["AmmoniaInput"]
            b["Input"] = dict(Ammonia=1, Iron=0, Sulfide=0, Phosphate=0.001)
            b["Opening"]["Phosphate"] -= 0.001
        _, rows = mineral_metrics(self.data)
        self.assertEqual(0, rows[0]["ventAmmonia"])
        self.assertEqual(5, rows[0]["inputAmmonia"])
        self.assertEqual(0.005, rows[0]["inputPhosphate"])
        self.balances[0]["Input"]["Phosphate"] = 0
        with self.assertRaises(ValueError):
            mineral_metrics(self.data)

    def test_missing_duplicate_or_invented_material(self):
        b = self.balances.pop()
        with self.assertRaises(ValueError):
            mineral_metrics(self.data)
        self.balances.extend([b, b])
        with self.assertRaises(ValueError):
            mineral_metrics(self.data)
        self.balances.pop()
        b["Opening"]["Iron"] -= 1
        b["Exchange"]["Iron"] += 1
        with self.assertRaises(ValueError):
            mineral_metrics(self.data)

    def test_initial_and_legacy_samples(self):
        self.data.update(Generation=0, Accounting=None)
        self.assertEqual(0, mineral_metrics(self.data)[0]["FeS"])
        self.assertEqual(({}, []), mineral_metrics(sample(1, [15], [0])))


class HabitatTests(unittest.TestCase):
    def test_column_weights_empty_layers_without_counting_overlapping_vent(self):
        data = sample(1, [100], [0, 0, 0])
        data.update(Seed=1, Reservoir=dict(Sites=[
            dict(ID=0, Region=1, Top=0, Bottom=200),
            dict(ID=1, Region=1, Top=200, Bottom=1000),
            dict(ID=2, Region=1, Top=200, Bottom=1000)]))
        for site, name in zip(data["Patches"], ("IceShelf", "Mesopelagic", "Vents")):
            site["Biome"] = name
        data["Patches"][2]["Population"] = {"1": 500}
        data["Accounting"] = dict(Budgets=[dict(IsPrey=False, Compound="Temperature", Patch=2, Allocated=50),
                                           dict(IsPrey=True, Compound="Invalid", Patch=0, Allocated=10)])
        metrics, rows = habitat_metrics(data)
        self.assertEqual(20, metrics["columnDensity"])
        self.assertEqual(2, metrics["columnEnergy"])
        self.assertEqual(500, metrics["ventDensity"])
        self.assertEqual(50, metrics["heatEnergy"])
        self.assertEqual(10, rows[0]["Prey"])
        self.assertEqual(0, rows[2]["columnWeight"])
        self.assertEqual(({}, []), habitat_metrics(sample(0, [1], [0])))

    def test_plume_debits_source_and_requires_connected_bed(self):
        sites = [dict(ID=0, Region=0, Top=0, Bottom=100, Adjacent=[1]),
                 dict(ID=1, Region=0, Top=100, Bottom=110, Adjacent=[0, 2]),
                 dict(ID=2, Region=0, Top=100, Bottom=110, Adjacent=[1])]
        biomes = {0: "Epipelagic", 1: "Seafloor", 2: "Vents"}
        opening = {0: (0, 0), 1: (0, 0), 2: (100, 0)}
        rows = []
        for i in range(3):
            record = dict(Patch=i, Dissolution=0, Plume=dict(Target=0, Fraction=0.5 if i == 2 else 0))
            for key, value in dict(Opening=opening[i][0], Release=0, Mineralised=[0, 0, 20][i],
                                   Inflow=[35, 10, 0][i], Outflow=[0, 0, 45][i], Closing=[35, 10, 35][i],
                                   Lifted=[0, 0, 35][i]).items():
                record[key] = dict(Dissolved=value, Particulate=0)
            rows.append(record)

        def audit():
            return reservoir_rows(sites, opening, {}, RESERVOIR_RATES, rows, biomes=biomes)

        self.assertEqual(35, audit()[2]["liftedDOM"])
        biomes[1] = "Cave"
        with self.assertRaises(ValueError):
            audit()
        biomes[1] = "Seafloor"
        rows[2]["Lifted"]["Dissolved"] += 1
        with self.assertRaises(ValueError):
            audit()


class ReservoirTests(unittest.TestCase):
    def setUp(self):
        self.sites = [dict(ID=i, Region=1, Top=i, Bottom=i+1, Adjacent=[1-i]) for i in (0, 1)]
        self.opening = {0: (100, 100), 1: (0, 0)}
        self.releases = {1: (5, 5)}

        def pair(d, p):
            return dict(Dissolved=d, Particulate=p)

        self.rows = [
            dict(Patch=0, Opening=pair(100, 100), Release=pair(0, 0), Mineralised=pair(20, 5), Dissolution=15,
                 Inflow=pair(0, 0), Outflow=pair(23.75, 24), Closing=pair(71.25, 56)),
            dict(Patch=1, Opening=pair(0, 0), Release=pair(5, 5), Mineralised=pair(0, 0), Dissolution=0,
                 Inflow=pair(23.75, 24), Outflow=pair(0, 0), Closing=pair(28.75, 29)),
        ]

    def audit(self):
        return reservoir_rows(self.sites, self.opening, self.releases, RESERVOIR_RATES, self.rows)

    def test_local_balance_and_delayed_release(self):
        self.assertEqual(29, self.audit()[1]["ClosingPOM"])
        self.rows[1]["Inflow"]["Particulate"] = 23
        self.rows[1]["Closing"]["Particulate"] = 28
        with self.assertRaises(ValueError):
            self.audit()

    def test_projection_matches_archived_organic_audit(self):
        projected = reservoir_rows(self.sites, self.opening, self.releases, RESERVOIR_RATES, None)
        for i, record in self.audit().items():
            for key, amount in record.items():
                self.assertEqual(amount, projected[i][key])

    def test_projection_moves_one_layer_and_excludes_public_products_from_capture(self):
        self.sites[1]["Adjacent"].append(2)
        self.sites.append(dict(ID=2, Region=1, Top=2, Bottom=3, Adjacent=[1]))
        self.opening[2] = (0, 0)
        rows = reservoir_rows(self.sites, self.opening, {}, RESERVOIR_RATES, None, hydrolysis={0: 40})
        self.assertEqual(26, rows[0]["capturedPOM"])
        self.assertEqual(14, rows[0]["sharedDOM"])
        self.assertAlmostEqual(14.4, rows[1]["InflowPOM"])
        self.assertEqual(0, rows[2]["InflowPOM"])
        with self.assertRaises(ValueError):
            reservoir_rows(self.sites, self.opening, {}, RESERVOIR_RATES, None, hydrolysis={0: 41})

    def test_rejects_horizontal_particle_transport(self):
        self.sites[1]["Region"] = 2
        with self.assertRaises(ValueError):
            self.audit()

    def test_rejects_nonfinite_and_duplicate_entries(self):
        self.rows[1]["Closing"]["Dissolved"] = math.nan
        with self.assertRaises(ValueError):
            self.audit()
        self.rows[1] = self.rows[0]
        with self.assertRaises(ValueError):
            self.audit()

    def test_initial_legacy_and_missing_stock(self):
        self.assertEqual(({}, None, []), reservoir_metrics({}, None, {}))
        stock = dict(Dissolved=25, Particulate=0)
        ledger = dict(Version=1, Sites=self.sites, Stocks={"0": stock, "1": stock},
                      Changes=None, Rates=RESERVOIR_RATES)
        sample = dict(Generation=0, Reservoir=ledger, ReservoirMs=0, Patches=[dict(ID=i) for i in (0, 1)])
        metrics, before, entries = reservoir_metrics(sample, None, {})
        self.assertEqual(50, metrics["domStock"])
        self.assertEqual([], entries)
        with self.assertRaises(ValueError):
            reservoir_metrics({}, before, {})
        sample["Reservoir"]["Stocks"]["0"] = dict(Dissolved=0, Particulate=0)
        with self.assertRaises(ValueError):
            reservoir_metrics(sample, None, {})

    def test_only_awarded_opening_stock_can_feed_cells(self):
        source = dict(Pressure="DissolvedOrganicPressure", Compound="DOM", Patch=0, Stock=100, MaxWithdrawal=50,
                      Available=36, Allocated=18, Awards=[dict(ID=7, Founder=False, Limit=19, Energy=18)])
        outcome = dict(Patch=0, ID=7, Founder=False, OrganicShare=5, Opening=10, Eligible=True)
        sample = dict(Accounting=dict(Budgets=[source], Outcomes=[outcome]))
        self.assertEqual(({0: 25}, 18, 1), organic_withdrawals(sample, self.opening))
        with self.assertRaises(ValueError):
            reservoir_rows(self.sites, self.opening, self.releases, RESERVOIR_RATES, self.rows, {0: 25})
        for key, value in (("OrganicShare", 0), ("Opening", 0), ("Eligible", False), ("ID", 8)):
            with self.subTest(key=key), self.assertRaises(ValueError):
                organic_withdrawals(dict(Accounting=dict(Budgets=[source], Outcomes=[{**outcome, key: value}])),
                                    self.opening)
        for key, value in (("MaxWithdrawal", 55), ("Stock", 105), ("Allocated", 17), ("Patch", 1)):
            with self.subTest(key=key), self.assertRaises(ValueError):
                organic_withdrawals(dict(Accounting=dict(Budgets=[{**source, key: value}], Outcomes=[outcome])),
                                    self.opening)
        sample["Accounting"]["Budgets"].append(source)
        with self.assertRaises(ValueError):
            organic_withdrawals(sample, self.opening)

    def test_organic_import_charges_carbon_at_the_consumers_glucose_cost(self):
        award = dict(ID=7, Founder=False, Limit=30, Energy=20, OrganicWithdrawal=5)
        source = dict(Pressure="DissolvedOrganicPressure", Compound="DOM", Patch=0, Stock=100, MaxWithdrawal=50,
                      Available=30, Allocated=20, Awards=[award])
        cell = dict(Patch=0, Habitat=None, ID=7, Founder=False, OrganicShare=5, Opening=10, Eligible=True,
                    Cost=2, GlucosePerDay=0.5, CarbonThroughput=2, CloudThroughput=5)
        sample = dict(Accounting=dict(OrganicImportVersion=1, GlucosePerOrganicUnit=1, Budgets=[source],
                                      Outcomes=[cell], CladeFlux=[cell]))
        self.assertEqual(({0: 5}, 20, 1), organic_withdrawals(sample, self.opening))
        cloud = dict(Compound="Glucose", Patch=0, Awards=[dict(ID=7, Limit=30)])
        sample["Accounting"]["Budgets"].append(cloud)
        with self.assertRaisesRegex(ValueError, "shared glucose"):
            organic_withdrawals(sample, self.opening)
        sample["Accounting"]["Budgets"].pop()
        award["OrganicWithdrawal"] = 6
        with self.assertRaises(ValueError):
            organic_withdrawals(sample, self.opening)
        cell["GlucosePerDay"] = 6
        award["OrganicWithdrawal"] = 60
        with self.assertRaises(ValueError):
            organic_withdrawals(sample, self.opening)

    def test_habitat_organic_withdrawals_settle_once_per_patch(self):
        def source(name, area, available):
            return dict(Pressure="DissolvedOrganicPressure", Compound="DOM", Patch=0, Habitat=name,
                        Stock=100 * area, MaxWithdrawal=50 * area, Available=available, Allocated=18 * area,
                        Awards=[dict(ID=7, Founder=False, Limit=19 * area, Energy=18 * area)])

        outcome = dict(Patch=0, ID=7, Founder=False, OrganicShare=5, Opening=10, Eligible=True)
        ledger = dict(HabitatCompetitionVersion=1, Outcomes=[outcome],
                      Habitats={"0": [dict(Name="a", Area=0.01), dict(Name=None, Area=0.99)]},
                      Budgets=[source("a", 0.01, 0.3600000143), source(None, 0.99, 35.63999939)])
        self.assertEqual(({0: 25}, 18, 1), organic_withdrawals(dict(Accounting=ledger), self.opening))
        ledger["Budgets"].append(ledger["Budgets"][0])
        with self.assertRaises(ValueError):
            organic_withdrawals(dict(Accounting=ledger), self.opening)

    def test_only_primary_awards_generate_exudate(self):
        sources = [dict(Patch=0, Compound=k, Allocated=8.64, Exuded=1)
                   for k in ("Sunlight", "Hydrogensulfide", "Temperature")]
        sources.extend(dict(Patch=0, Compound=k, Allocated=8.64, Exuded=0)
                       for k in ("Glucose", "Iron", "Radiation", "DOM", "POM", "Invalid"))
        sample = dict(Accounting=dict(Budgets=sources))
        self.assertAlmostEqual(primary_release(sample)[0], 3)
        sources[-1]["Exuded"] = 1
        with self.assertRaises(ValueError):
            primary_release(sample)
        sources[-1]["Exuded"] = 0
        sources[1]["Allocated"] = 0
        with self.assertRaises(ValueError):
            primary_release(sample)

    def test_particle_awards_require_both_traits(self):
        source = dict(Pressure="ParticulateOrganicPressure", Compound="POM", Patch=0, Stock=100, MaxWithdrawal=40,
                      Available=18.72, Allocated=9.36, Awards=[dict(ID=7, Founder=True, Limit=10, Energy=9.36)])
        cell = dict(Patch=0, ID=7, Founder=True, OrganicShare=5, HydrolaseShare=5, Opening=10, Eligible=True)
        sample = dict(Accounting=dict(Budgets=[source], Outcomes=[cell]))
        self.assertEqual(({0: 20}, 9.36, 1), organic_withdrawals(sample, self.opening, True))
        for key in ("HydrolaseShare", "OrganicShare"):
            with self.subTest(key=key), self.assertRaises(ValueError):
                organic_withdrawals(dict(Accounting=dict(Budgets=[source], Outcomes=[{**cell, key: 0}])),
                                    self.opening, True)

    def test_particle_products_cannot_move_in_the_release_round(self):
        row = self.rows[0]
        row["Activity"] = dict(Hydrolysed=40, Shared=14, Exuded=12)
        row["Dissolution"] = 9
        row["Mineralised"]["Particulate"] = 3
        row["Outflow"] = dict(Dissolved=22.25, Particulate=14.4)
        row["Closing"] = dict(Dissolved=92.75, Particulate=33.6)
        self.rows[1]["Inflow"] = row["Outflow"].copy()
        self.rows[1]["Closing"] = dict(Dissolved=27.25, Particulate=19.4)

        def audit():
            return reservoir_rows(self.sites, self.opening, self.releases, RESERVOIR_RATES, self.rows,
                                  hydrolysis={0: 40}, exudates={0: 12})

        self.assertEqual(26, audit()[0]["capturedPOM"])
        self.rows[1]["Inflow"]["Dissolved"] += 1
        row["Outflow"]["Dissolved"] += 1
        with self.assertRaises(ValueError):
            audit()

    def test_incomplete_uptake_experiment(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = Path(tmp)
            (folder / "uptake.json").write_text("[]", encoding="utf-8")
            with self.assertRaises(ValueError):
                list(uptake_trials(folder, 101))
            (folder / "decomposition.json").write_text("[]", encoding="utf-8")
            with self.assertRaises(ValueError):
                list(uptake_trials(folder, 101, True))

    def test_partial_column_matrix_is_not_a_complete_experiment(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = Path(tmp)
            (folder / "columns.json").write_text("[]", encoding="utf-8")
            with self.assertRaises(ValueError):
                list(column_trials(folder, [dict(Round=1)], []))


class OrganicMatterTests(unittest.TestCase):
    def setUp(self):
        self.flux = dict(UnitMass=2, Recruits=0, ShortfallDeaths=0, BelowThreshold=0, Replacements=10,
                         Ingested=0, GrazingResidue=0, Leakage=4, Dissolved=11, Particulate=13, Production=24)
        self.row = dict(Patch=6, ID=1, Founder=False, Opening=100, Capacity=100, Killed=0, Population=100)
        self.cohort = dict(Patch=6, ID=1, Founder=False, Flux=self.flux)
        self.ledger = dict(Outcomes=[self.row], OrganicMatter=dict(Version=1, Rates=ORGANIC_RATES,
                                                                 Cohorts=[self.cohort]))

    def test_stable_population_has_two_balanced_flows(self):
        self.assertEqual(organic_metrics({})["organicSteps"], 0)
        result = organic_metrics(self.ledger)
        self.assertEqual(result["organicRelease"], 24)
        self.assertEqual(result["grossBirths"], result["grossDeaths"])
        self.assertEqual(result["organicErrors"], 0)
        for field in self.flux:
            bad = dict(self.flux, **{field: self.flux[field] + 0.1})
            self.assertFalse(balanced_flux(bad, ORGANIC_RATES, 100, 100, 0, 100), field)

    def test_protected_cells_are_excluded_from_deaths_and_both_debris_pools(self):
        self.row.update(Capacity=0, Population=25)
        self.flux.update(ShortfallDeaths=75, Replacements=0, Leakage=0, Production=0, Dissolved=52.5, Particulate=97.5)
        change = dict(Patch=6, Strength=0.8, Previous=100, Selected=25, Adjusted=40,
                      ProtectedDeaths=15, WithheldDissolved=10.5, WithheldParticulate=19.5)
        self.ledger.update(Adjustments=[change], DemographyVersion=2)
        patches = {}
        result = organic_metrics(self.ledger, patches, 1)
        self.assertEqual(result["organicErrors"], 0)
        self.assertAlmostEqual(result["grossDeaths"], 60)
        self.assertAlmostEqual(result["selectedMass"], 80)
        self.assertAlmostEqual(patches[6]["dissolved"], 42)
        self.assertAlmostEqual(patches[6]["particulate"], 78)
        self.assertGreater(organic_metrics(self.ledger, player=2)["organicErrors"], 0)
        for key in ("ProtectedDeaths", "WithheldDissolved", "WithheldParticulate", "Adjusted"):
            change[key] += 0.5
            self.assertGreater(organic_metrics(self.ledger, player=1)["organicErrors"], 0)
            change[key] -= 0.5

    def test_rebound_ids_and_patch_totals(self):
        cohorts = self.ledger["OrganicMatter"]["Cohorts"]
        self.ledger["Outcomes"].append(dict(self.row, Founder=True))
        cohorts.append(dict(self.cohort, Founder=True))
        patches = {}
        totals = organic_metrics(self.ledger, patches)
        self.assertEqual(totals["organicErrors"], 0)
        self.assertEqual(patches[6]["organicRelease"], 48)
        cohorts.pop()
        self.assertGreater(organic_metrics(self.ledger)["organicErrors"], 0)
        cohorts.append(self.cohort)
        self.assertGreater(organic_metrics(self.ledger)["organicErrors"], 0)

    def test_cutoff_and_predation_cannot_be_recycled_twice(self):
        flux = dict(UnitMass=1, Recruits=0, ShortfallDeaths=5, BelowThreshold=4, Replacements=0, Ingested=0.7,
                    GrazingResidue=0.3, Leakage=0, Dissolved=1.855, Particulate=3.445, Production=0)
        self.assertTrue(balanced_flux(flux, ORGANIC_RATES, 10, 0, 1, 0))
        for amount in (4, 0.7):
            bad = dict(flux, Particulate=flux["Particulate"] + amount)
            self.assertFalse(balanced_flux(bad, ORGANIC_RATES, 10, 0, 1, 0))

    def test_calibration_requires_complete_matched_treatments(self):
        recovery = [dict(Opening=0, Selected=0, Capacity=0, Killed=0)]
        flux = {key: int(key == "UnitMass") for key in self.flux}
        rows = [dict(Treatment=name, RecoveryIndex=0, Rates=rates, Flux=flux)
                for name, rates in ORGANIC_TREATMENTS.items()]
        with tempfile.TemporaryDirectory() as temp:
            folder = Path(temp)
            path = folder / "organic.json"
            path.write_text(json.dumps(rows))
            self.assertEqual(len(organic_trials(folder, recovery)), 7)
            for bad in (rows[:-1], rows + rows[:1], [dict(rows[0], Rates={})] + rows[1:]):
                path.write_text(json.dumps(bad))
                with self.assertRaises(ValueError):
                    organic_trials(folder, recovery)


class CalibrationTests(unittest.TestCase):
    def test_invasion_requires_both_censuses_and_balanced_feed(self):
        rows = []
        for transport in (10, 20, 30):
            for supply in (0.25, 1, 6):
                for renewal in (0, 8, 100):
                    for rare in (True, False):
                        a, b = (25, 1000) if rare else (1000, 25)
                        for step in range(1, 13):
                            rows.append(dict(Seed=3, Transport=transport, Supply=supply, Renewal=renewal,
                                             Rare=rare, Round=step, Stock=supply, Consumed=0, Available=a + b,
                                             Opening=a, Resident=b, Energy=a, Other=b, Cost=1, OtherCost=1,
                                             Capacity=a, OtherCapacity=b, Selected=a, OtherSelected=b))
        with tempfile.TemporaryDirectory() as temp:
            folder = Path(temp)
            path = folder / "invasions.json"
            path.write_text(json.dumps(rows))
            self.assertEqual(invasion_trials(folder, 3, fixed_transport=False), rows)
            with self.assertRaises(ValueError):
                invasion_trials(folder, 3, fixed_transport=True)
            rows = [r for r in rows if r["Transport"] == 20]
            path.write_text(json.dumps(rows))
            self.assertEqual(invasion_trials(folder, 3, fixed_transport=True), rows)
            with self.assertRaises(ValueError):
                invasion_trials(folder, 3, fixed_transport=False)
            for row in rows:
                del row["Transport"]
            path.write_text(json.dumps(rows))
            self.assertEqual(invasion_trials(folder, 3, fixed_transport=True), rows)
            with self.assertRaises(ValueError):
                invasion_trials(folder, 3, fixed_transport=False)
            for field in ("Stock", "Resident", "OtherSelected", "Energy", "Round"):
                path.write_text(json.dumps([rows[0], dict(rows[1], **{field: 0}), *rows[2:]]))
                with self.assertRaises(ValueError):
                    invasion_trials(folder, 3, fixed_transport=True)
            path.write_text(json.dumps(rows[:-1]))
            with self.assertRaises(ValueError):
                invasion_trials(folder, 3, fixed_transport=True)

    def test_density_keeps_empty_patches_separate_and_counts_members_once(self):
        observation = sample(1, [100, 30], [1, 1, 1])
        observation["Species"][1]["ColonySize"] = 5
        observation["Patches"][0]["Population"]["2"] = 10
        observation["Patches"][1]["Population"]["2"] = 20
        row, _ = summarise(observation, set(), {}, {})
        self.assertEqual(row["population"], 130)
        self.assertEqual(row["occupiedPatches"], 2)
        self.assertAlmostEqual(row["meanDensity"], 130 / 3)
        self.assertEqual(row["occupiedDensity"], 65)
        self.assertEqual(row["peakDensity"], 110)

    def test_standing_density_does_not_round_or_replace_integer_selection_counts(self):
        observation = sample(1, [100], [1, 1])
        for patch in observation["Patches"]:
            patch["Density"] = {key: 0.005 * count for key, count in patch["Population"].items()}
        row, _ = summarise(observation, set(), {}, {})
        self.assertEqual(row["population"], 100)
        self.assertEqual(row["meanDensity"], 0.25)
        self.assertEqual(row["occupiedDensity"], 0.5)
        observation["Patches"][0]["Density"]["1"] = -0.1
        with self.assertRaises(ValueError):
            summarise(observation, set(), {}, {})

    def test_player_can_reach_zero_while_the_world_remains_populated(self):
        observation = sample(1, [50], [1])
        observation["Player"] = 2
        row, _ = summarise(observation, set(), {}, {})
        self.assertEqual(row["playerPopulation"], 0)
        self.assertEqual(row["population"], 50)
        self.assertEqual(diagnose([row])["playerFirstZero"], 1)
        self.assertIn("Player absent by the generation 3 intervention point", diagnose([row])["flags"])
        rows = [dict(row, generation=3, playerPopulation=50), dict(row, generation=15)]
        self.assertEqual(diagnose(rows)["playerFirstZero"], 15)
        self.assertFalse(diagnose(rows)["flags"])

    def test_recovery_requires_complete_traces_and_no_reseeding(self):
        rows = []
        for initial in (100, 1000):
            for size in (1, 3):
                for competitors in (0, 1000):
                    for grazers in (0, 1000):
                        for shortage in (0, 2, 4, 6):
                            for step in range(1, shortage + 7):
                                rows.append(dict(Seed=101, Initial=initial, Size=size, Competitors=competitors,
                                                 Grazers=grazers, Shortage=shortage, Round=step, Killed=0,
                                                 Stock=0.01 if step <= shortage else 1, Opening=initial,
                                                 Cost=1, Energy=initial, Capacity=initial, Selected=initial))
        with tempfile.TemporaryDirectory() as directory:
            folder = Path(directory)
            path = folder / "recovery.json"
            path.write_text(json.dumps(rows))
            self.assertEqual(len(recovery_trials(folder, 101)), 576)
            path.write_text(json.dumps(rows[:-1]))
            with self.assertRaisesRegex(ValueError, "Incomplete recovery"):
                recovery_trials(folder, 101)
            rows[2]["Opening"] += 1
            path.write_text(json.dumps(rows))
            with self.assertRaisesRegex(ValueError, "Invalid recovery"):
                recovery_trials(folder, 101)

    def test_withdrawal_checks_paired_openings_and_absence_of_glucose(self):
        fed = [dict(Seed=101, Form=f, Volume=v, Hunters=100, Stock=6, Aggression=a, Prey=p, Capacity=100, Biomass=1)
               for f in ("Chain", "Single") for v in (2, 5, 8)
               for a in (100, 250, 400) for p in (100, 1000, 10000, 30000)]
        rows = []
        for trial in fed:
            for withdraw in (True, False):
                opening = 100
                for step in range(1, 9):
                    closing = opening // 2 if withdraw else opening
                    if closing < 5:
                        closing = 0
                    rows.append(dict(trial, Round=step, Opening=opening, Selected=closing, Withdraw=withdraw,
                                     Food=0, Cost=1, Killed=0, Glucose=0 if withdraw else 100,
                                     Capacity=0 if withdraw else 100))
                    opening = closing
        with tempfile.TemporaryDirectory() as directory:
            folder = Path(directory)
            path = folder / "withdrawal.json"
            path.write_text(json.dumps(rows))
            self.assertEqual(len(withdrawal_trials(folder, 101, fed)), 1152)
            for field in ("Opening", "Glucose"):
                path.write_text(json.dumps([dict(rows[0], **{field: 1}), *rows[1:]]))
                with self.assertRaisesRegex(ValueError, "Invalid withdrawal"):
                    withdrawal_trials(folder, 101, fed)

    def test_calibration_rejects_asymmetric_controls_and_overdraft(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            folder = root / "world-0001"
            folder.mkdir()
            (folder / "progress").write_text("6")
            config = dict(worlds=1, generations=6, seed=42)
            row = dict(Seed=42, Axis="Supply", Variant="Identical", Opening=100, Glucose=1, Iron=-1, Grazer=0,
                       Available=100, Test=dict(Energy=50, Limit=55), Control=dict(Energy=50, Limit=55),
                       Final=10, ControlFinal=10)

            def render():
                (folder / "trials.json").write_text(json.dumps([row]))
                with contextlib.redirect_stdout(io.StringIO()):
                    calibration_report(root, config)

            render()
            self.assertIn("TestEnergy", (root / "trials.csv").read_text())
            self.assertIn('"Share":0.5', (root / "dashboard.html").read_text(encoding="utf-8"))
            row["ControlFinal"] = 11
            with self.assertRaisesRegex(ValueError, "diverged"):
                render()
            row["Available"] = 99
            with self.assertRaisesRegex(ValueError, "Budget"):
                render()
            row["Test"]["Limit"] = 43
            with self.assertRaisesRegex(ValueError, "uptake"):
                render()


class ComparisonTests(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.roots = [Path(temporary.name) / name for name in ("reference", "candidate")]
        for index, root in enumerate(self.roots):
            folder = root / "world-0001"
            folder.mkdir(parents=True)
            config = dict(schema=1, seed=42, worlds=1, scenario="Default", generations=1, checkpoint=1, build=index)
            (root / "experiment.json").write_text(json.dumps(config), encoding="utf-8")
            (folder / "progress").write_text("1", encoding="utf-8")
            for generation in range(2):
                row = sample(generation, [20], [1])
                moves = [dict(ID=1, From=3, To=n, Moved=n) for n in (1, 2)]
                row.update(Seed=42, Seconds=2 + index, HeapBytes=100 + index,
                           Accounting=dict(Transfers=list(reversed(moves)) if index else moves))
                self.write_sample(folder, row)

    @staticmethod
    def write_sample(folder, row):
        with gzip.open(folder / f"{row['Generation']:06}.json.gz", "wt", encoding="utf-8") as stream:
            json.dump(row, stream)

    def test_timings_and_independent_transfer_order_do_not_change_evolution(self):
        rows = list(compare(*self.roots))
        self.assertEqual([r["changed"] for r in rows], ["", ""])
        self.assertEqual(rows[1]["candidateHeapBytes"], 101)
        self.assertEqual(rows[1]["referenceSeconds"], 2)

    def test_optional_allocation_profile_is_ignored_but_solver_iterations_are_compared(self):
        folder = self.roots[1] / "world-0001"
        with gzip.open(folder / "000001.json.gz") as stream:
            row = json.load(stream)
        row.update(HabitatMs=5, MigrationMs=2, DiscoveryMs=1, AllocationProfile=dict(FoodMs=2, SplitTrials=8))
        self.write_sample(folder, row)
        self.assertEqual(list(compare(*self.roots, first=1))[0]["changed"], "")
        row["HabitatIterations"] = 99
        self.write_sample(folder, row)
        self.assertEqual(list(compare(*self.roots, first=1))[0]["changed"], "HabitatIterations")

    def test_stock_timing_is_ignored_but_inventory_changes_are_compared(self):
        for index, root in enumerate(self.roots):
            folder = root / "world-0001"
            with gzip.open(folder / "000001.json.gz") as stream:
                row = json.load(stream)
            row.update(ReservoirMs=0.1 + index, Reservoir=dict(Stocks={"0": dict(Dissolved=1, Particulate=0)}))
            self.write_sample(folder, row)
        self.assertEqual(list(compare(*self.roots, first=1))[0]["changed"], "")
        row["Reservoir"]["Stocks"]["0"]["Particulate"] = 1
        self.write_sample(folder, row)
        self.assertEqual(list(compare(*self.roots, first=1))[0]["changed"], "Reservoir")

    def test_profile_timings_are_ignored_but_candidate_counts_are_compared(self):
        for index, root in enumerate(self.roots):
            folder = root / "world-0001"
            with gzip.open(folder / "000001.json.gz") as stream:
                row = json.load(stream)
            row["Accounting"]["MutationProfiles"] = [
                dict(Patch=2, Candidates=40, SearchMs=10 + index, PruningMs=5 + index, SortingMs=2 + index)]
            self.write_sample(folder, row)
        self.assertEqual(list(compare(*self.roots, first=1))[0]["changed"], "")
        row["Accounting"]["MutationProfiles"][0].update(ReusedDecisions=18, StrengthEvaluations=19)
        self.write_sample(folder, row)
        self.assertEqual(list(compare(*self.roots, first=1))[0]["changed"], "")
        row["Accounting"]["MutationProfiles"][0]["Candidates"] += 1
        self.write_sample(folder, row)
        self.assertEqual(list(compare(*self.roots, first=1))[0]["changed"], "Accounting")

    def test_detects_ids_and_accounting_even_at_equal_population(self):
        folder = self.roots[1] / "world-0001"
        with gzip.open(folder / "000001.json.gz") as stream:
            row = json.load(stream)
        row["Species"][0]["ID"] = 9
        row["Accounting"]["Transfers"][0]["Moved"] += 1
        self.write_sample(folder, row)
        rows = list(compare(*self.roots, first=1))
        self.assertEqual(len(rows), 1)
        self.assertEqual(rows[0]["changed"], "Accounting Species")

    def test_rejects_incomplete_checkpoint(self):
        (self.roots[1] / "world-0001" / "progress").write_text("0", encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "Incomplete"):
            list(compare(*self.roots))


class LabTests(unittest.TestCase):
    def test_structural_mass_and_fractional_groups(self):
        observation = sample(0, [10, 5], [1, 1])
        row, _ = summarise(observation, set(), {}, {})
        self.assertNotIn("biomass", row)
        observation["BiomassVersion"] = 1
        observation["Species"][0].update(BiomassPerCell=1, Biomass=10, Groups=10)
        observation["Species"][1].update(ColonySize=4, BiomassPerCell=3, Biomass=15, Groups=1.25)
        observation["Patches"][0].update(Population={"1": 10, "2": 3}, Biomass=19, Groups=10.75)
        observation["Patches"][1].update(Population={"2": 2}, Biomass=6, Groups=0.5)
        row, _ = summarise(observation, set(), {}, {})
        self.assertEqual(row["population"], 15)
        self.assertEqual(row["groups"], 11.25)
        self.assertEqual(row["colonyGroups"], 1.25)
        self.assertEqual(row["colonialCells"], 5)
        self.assertEqual(row["colonialBiomass"], 15)
        self.assertEqual(row["biomass"], 25)
        self.assertEqual(row["biomassPerCell"], 25 / 15)
        self.assertEqual(row["biomassDominance"], 0.6)
        self.assertEqual(row["biomassErrors"], 0)

        # Exchanging patch totals would pass a global-only audit.
        observation["Patches"][0]["Biomass"] -= 1
        observation["Patches"][1]["Biomass"] += 1
        row, _ = summarise(observation, set(), {}, {})
        self.assertEqual(row["biomassErrors"], 2)

        # An incorrect species estimate also causes a failed world reconciliation.
        observation["Species"][1]["Groups"] = 5
        row, _ = summarise(observation, set(), {}, {})
        self.assertEqual(row["biomassErrors"], 4)
        self.assertTrue(diagnose([row])["flags"])

    def test_empty_microbe_population(self):
        observation = sample(0, [], [1])
        observation["BiomassVersion"] = 1
        observation["Patches"][0].update(Biomass=0, Groups=0)
        row, _ = summarise(observation, set(), {}, {})
        self.assertEqual(row["biomassPerCell"], 0)
        self.assertEqual(row["biomassDominance"], 0)
        self.assertEqual(row["biomassErrors"], 0)

    def test_fractional_dispersal_preserves_source_sample_and_checks_both_densities(self):
        observation = sample(1, [10], [1, 1])
        source, target = observation["Patches"]
        source.update(Population={"1": 5}, Density={"1": 0.09})
        target.update(Population={"1": 5}, Density={"1": 0.00001})
        observation["Accounting"] = dict(
            Budgets=[dict(Patch=0, Leaf=0, Available=5, Unused=0, Awards=[dict(ID=1, Energy=5, Founder=False)])],
            Outcomes=[dict(Patch=0, ID=1, Founder=False, Energy=5, Cost=1, Population=5)],
            Adjustments=[], Rejections=[],
            Transfers=[dict(ID=1, From=0, To=1, Requested=5, Available=5, Moved=5, DepartureLimit=0.02)],
            DensityTransfers=[dict(ID=1, From=0, To=1, Before=0.1, Previous=0, Departed=0.01, Arrived=0.00001,
                                   Delivery=0.001)])
        self.assertEqual(accounting_metrics(observation)["populationErrors"], 0)
        source["Density"]["1"] = 0.1
        self.assertGreater(accounting_metrics(observation)["populationErrors"], 0)
        source["Density"]["1"] = 0.09
        target["Density"]["1"] = 0.01
        self.assertGreater(accounting_metrics(observation)["populationErrors"], 0)

    def test_player_adjustment_and_capped_transfer(self):
        observation = sample(1, [80], [1, 1])
        observation["Player"] = 1
        observation["Patches"][0]["Population"].clear()
        observation["Patches"][1]["Population"]["1"] = 80
        ledger = observation["Accounting"] = dict(
            Budgets=[dict(Patch=0, Leaf=0, Available=100, Unused=0,
                          Awards=[dict(ID=1, Energy=100, Founder=False)])],
            Outcomes=[dict(Patch=0, ID=1, Founder=False, Energy=100, Cost=1, Population=100)],
            Adjustments=[dict(Patch=0, Previous=60, Selected=100, Adjusted=80)],
            Transfers=[dict(ID=1, From=0, To=1, Requested=140, Available=80, Moved=80)], Rejections=[])
        row = accounting_metrics(observation)
        self.assertEqual(row["preventedOverdraft"], 60)
        self.assertEqual(row["populationErrors"] + row["overdrawn"] + row["energyErrors"], 0)
        ledger["Transfers"][0]["Moved"] = 140
        ledger["Budgets"][0]["Awards"][0]["Energy"] = 200
        row = accounting_metrics(observation)
        self.assertGreater(row["populationErrors"], 0)
        self.assertEqual(row["overdrawn"], 1)
        self.assertGreater(row["energyErrors"], 0)

    def test_dilute_sample_must_pay_for_its_actual_concentration(self):
        observation = sample(1, [5], [1])
        outcome = dict(Patch=0, ID=1, Founder=False, Energy=0.5, Cost=1, Capacity=5, Population=5)
        award = dict(ID=1, Founder=False, Energy=0.5)
        observation["Accounting"] = dict(Outcomes=[outcome], Adjustments=[], Rejections=[], Transfers=[],
                                         Budgets=[dict(Available=1, Patch=0, Unused=0.5, Awards=[award])])
        previous = {(0, 1): 5}
        density = {(0, 1): 0.5}
        row = accounting_metrics(observation, previous, previous_density=density)
        self.assertEqual((row["energyErrors"], row["diluteSamples"]), (0, 1))
        self.assertEqual(accounting_metrics(observation, previous)["energyErrors"], 1)
        density[0, 1] = 0.51
        self.assertEqual(accounting_metrics(observation, previous, previous_density=density)["energyErrors"], 1)

    def test_fractional_split_conserves_density_and_requires_real_energy(self):
        observation = sample(1, [5, 5], [1])
        parent = dict(Patch=0, ID=1, Founder=False, Parent=None, Previous=6, Opening=5, Capacity=5,
                      Eligible=True, Births=0, Deaths=0, Population=5, Energy=0.1, Cost=1, FoundingDensity=0.075)
        child = dict(parent, ID=2, Parent=1, Founder=True, Previous=0, FoundingDensity=0.025, Energy=0.03)
        awards = [dict(ID=r["ID"], Founder=r["Founder"], Energy=r["Energy"]) for r in (parent, child)]
        observation["Accounting"] = dict(
            DemographyVersion=1, Outcomes=[parent, child], Adjustments=[], Rejections=[], Transfers=[],
            Budgets=[dict(Available=1, Patch=0, Unused=0.87, Awards=awards)])

        def audit():
            return accounting_metrics(observation, {(0, 1): 6}, previous_density={(0, 1): 0.1})

        row = audit()
        self.assertEqual(row["demographicErrors"] + row["energyErrors"] + row["populationErrors"], 0)
        self.assertEqual(row["diluteSamples"], 2)
        child["FoundingDensity"] = 0.04
        self.assertGreater(audit()["energyErrors"], 0)
        child["FoundingDensity"] = 0.02
        self.assertGreater(audit()["demographicErrors"], 0)
        del child["FoundingDensity"]
        self.assertGreater(audit()["demographicErrors"], 0)

    def test_founding_and_survival_share_one_local_history(self):
        observation = sample(1, [30, 25], [1])
        parent = dict(Patch=0, ID=1, Founder=False, Parent=None, Energy=0, Cost=1, Previous=80,
                      Opening=60, Eligible=False, Capacity=0, Births=0, Deaths=30, Population=30)
        child = dict(Patch=0, ID=2, Founder=True, Parent=1, Energy=25, Cost=1, Previous=0,
                     Opening=20, Eligible=True, Capacity=25, Births=5, Deaths=0, Population=25)
        observation["Accounting"] = dict(
            DemographyVersion=1, Outcomes=[parent, child], Adjustments=[], Rejections=[], Transfers=[],
            Budgets=[dict(Available=25, Patch=0, Unused=0, Awards=[dict(ID=2, Founder=True, Energy=25)])])
        row = accounting_metrics(observation, {(0, 1): 80})
        self.assertEqual(row["demographicErrors"] + row["energyErrors"] + row["populationErrors"], 0)
        self.assertEqual((row["births"], row["deaths"], row["aboveCapacity"]), (5, 30, 30))
        self.assertEqual(row["founderCells"], 20)
        self.assertGreater(accounting_metrics(observation, {(0, 1): 81})["demographicErrors"], 0)
        child["Parent"] = 3
        self.assertGreater(accounting_metrics(observation)["demographicErrors"], 0)
        child["Parent"] = 1
        child["Births"] = 10
        self.assertGreater(accounting_metrics(observation)["demographicErrors"], 0)
        child["Births"] = 5
        child["Capacity"] = 35
        self.assertGreater(accounting_metrics(observation)["energyErrors"], 0)
        child["Capacity"] = 15
        self.assertGreater(accounting_metrics(observation)["energyErrors"], 0)

    def test_competition_uses_actual_cohorts_and_per_capita_performance(self):
        observation = sample(1, [100, 20], [1])
        awards = [dict(ID=1, Founder=False, Energy=100, Performance=0.5),
                  dict(ID=2, Founder=False, Energy=20, Performance=1)]
        outcomes = [dict(Patch=0, ID=i, Founder=False, Parent=None, Energy=n, Cost=n / opening, Previous=opening,
                         Opening=opening, Eligible=True, Capacity=opening, Births=0, Deaths=0, Population=opening,
                         HoldsNiche=i == 1) for i, n, opening in [(1, 100, 100), (2, 20, 10)]]
        observation["Patches"][0]["Population"]["2"] = 10
        observation["Accounting"] = dict(
            DemographyVersion=1, CompetitionVersion=1, Outcomes=outcomes, Adjustments=[], Rejections=[], Transfers=[],
            Budgets=[dict(Available=120, Patch=0, Unused=0, Awards=awards)])
        row = accounting_metrics(observation)
        self.assertEqual(row["competitionErrors"] + row["energyErrors"] + row["populationErrors"], 0)
        self.assertEqual((row["sharedSources"], row["nonOccupantEnergy"], row["nonOccupantCapacity"]), (1, 20, 10))

        # Tree-free runs have no historical occupant flag. Their entire energy must not be counted as displaced.
        outcomes[1]["HoldsNiche"] = None
        row = accounting_metrics(observation)
        self.assertEqual((row["nonOccupantEnergy"], row["nonOccupantCapacity"]), (0, 0))
        outcomes[1]["HoldsNiche"] = False

        # The awards still sum to exactly the budget, but the recorded performance cannot justify them.
        awards[1]["Performance"] = 0.5
        self.assertGreater(accounting_metrics(observation)["competitionErrors"], 0)
        awards[1]["Performance"] = 1
        outcomes[1]["Opening"] = 0
        self.assertGreater(accounting_metrics(observation)["competitionErrors"], 0)

    def test_predation_reconciles_deaths_even_when_the_prey_grow(self):
        observation = sample(1, [105, 10], [1])
        hunt = dict(Prey=1, PreyFounder=False, Biomass=1, EnergyPerKill=0.32, Demand=2, Killed=5, Exposed=25)
        source = dict(Available=8, Patch=0, IsPrey=True, Hunt=hunt, Unused=6.4, Allocated=1.6,
                      MaxWithdrawal=0, Stock=0, Awards=[dict(ID=2, Founder=False, Energy=1.6, Performance=1, Limit=2)])
        food = dict(Available=110, Patch=0, IsPrey=False, Unused=0, Allocated=110, MaxWithdrawal=0, Stock=0,
                    Awards=[dict(ID=1, Founder=False, Energy=110, Performance=1, Limit=120)])
        prey = dict(Patch=0, ID=1, Founder=False, Parent=None, Energy=110, Cost=1, Previous=100,
                    Opening=100, Eligible=True, Capacity=110, Births=10, Deaths=5, Killed=5,
                    Population=105, HoldsNiche=True)
        hunter = dict(Patch=0, ID=2, Founder=False, Parent=None, Energy=1.6, Cost=0.16, Previous=10,
                      Opening=10, Eligible=True, Capacity=10, Births=0, Deaths=0, Killed=0,
                      Population=10, HoldsNiche=True)
        ledger = observation["Accounting"] = dict(
            DemographyVersion=1, CompetitionVersion=2, PredationVersion=1, Outcomes=[prey, hunter],
            Adjustments=[], Rejections=[], Transfers=[], Budgets=[source, food])
        row = accounting_metrics(observation)
        self.assertEqual(row["preyKilled"], 5)
        self.assertEqual(sum(v for k, v in row.items() if k.endswith("Errors")), 0)
        prey["Killed"] = 4
        self.assertGreater(accounting_metrics(observation)["predationErrors"], 0)
        prey["Killed"] = 5
        hunt["Biomass"] = 2
        self.assertGreater(accounting_metrics(observation)["predationErrors"], 0)
        hunt["Biomass"] = 1
        source["Awards"][0]["Energy"] = 2
        self.assertGreater(accounting_metrics(observation)["predationErrors"], 0)
        source["Awards"][0]["Energy"] = 1.6
        ledger["Budgets"].append(source)
        self.assertGreater(accounting_metrics(observation)["predationErrors"], 0)

    def test_runoff_cap_is_shared_and_surplus_needs_a_direct_consumer(self):
        cohorts = [dict(Patch=1, ID=k, Founder=False, Opening=n, Eligible=True, Energy=1, HoldsNiche=True)
                   for k, n in [(1, 100), (2, 100), (3, 1)]]
        awards = [dict(ID=k, Founder=False, Performance=1, Limit=limit, Energy=a, RunoffOnly=k != 3)
                  for k, limit, a in [(1, 100, 15), (2, 5, 5), (3, 55, 55)]]
        budget = dict(Patch=1, Chunk="ironSmallChunk", Compound="Iron", Available=100, Awards=awards)
        ledger = dict(CompetitionVersion=2, RunoffFraction=0.2, Outcomes=cohorts, Budgets=[budget])
        result = competition_metrics(ledger)
        self.assertEqual((result["ironEnergy"], result["ironRunoff"], result["runoffLimited"]), (75, 20, 1))
        self.assertEqual(result["competitionErrors"], 0)
        awards[0]["Energy"] = 20
        self.assertGreater(competition_metrics(ledger)["competitionErrors"], 0)

    def test_access_limits_separate_no_consumer_and_underused_supply(self):
        source = dict(Available=100, Accessible=20, Processable=15, Allocated=12, Chunk="ironSmallChunk")
        ledger = dict(MutationProfiles=[], RunoffFraction=0.2, Budgets=[source])
        result = access_metrics(ledger)
        self.assertEqual((result["mineralOffer"], result["mineralAccess"], result["awarded"]), (100, 20, 12))
        self.assertEqual(result["accessErrors"], 0)
        for field, value in [("Accessible", 21), ("Processable", 22), ("Allocated", 16)]:
            ledger["Budgets"] = [{**source, field: value}]
            self.assertEqual(access_metrics(ledger)["accessErrors"], 1)
        self.assertEqual(access_metrics(dict(Budgets=[source]))["accessSteps"], 0)

    def test_diet_report_rejects_impossible_digestion_and_missing_treatments(self):
        rows = [dict(Seed=101, Form=f, Volume=v, Hunters=100, Stock=g, Aggression=a, Prey=p, Glucose=10,
                     Killed=0, Food=0, Cost=1, Capacity=10, Biomass=1)
                for f in ("Chain", "Single") for v in (2, 5, 8) for g in (0.01, 6)
                for a in (100, 250, 400) for p in (100, 1000, 10000, 30000)]
        with tempfile.TemporaryDirectory() as directory:
            folder = Path(directory)
            path = folder / "specialists.json"
            path.write_text(json.dumps(rows))
            self.assertEqual(len(specialist_trials(folder, 101)), 144)
            # The first hunter has volume 2 and cannot engulf a three-cell chain.
            rows[0].update(Killed=1, Food=0.96, Capacity=10)
            path.write_text(json.dumps(rows))
            with self.assertRaisesRegex(ValueError, "Invalid specialist"):
                specialist_trials(folder, 101)
            path.write_text(json.dumps(rows[1:]))
            with self.assertRaisesRegex(ValueError, "Incomplete specialist"):
                specialist_trials(folder, 101)

    def test_hunt_matrix_rejects_yield_dependent_catch_and_missing_rows(self):
        rows = [dict(Volume=v, Prey=p, Hunters=n, Linear=linear, Yield=y, Killed=10, Limit=20,
                     Energy=y * 10, Capacity=int(y * 10), Cost=1, Seed=101)
                for v in (2, 5, 8) for p in (100, 1000, 10000, 30000) for n in (10, 100, 1000)
                for linear in (False, True) for y in (0.32, 0.96)]
        with tempfile.TemporaryDirectory() as directory:
            folder = Path(directory)
            path = folder / "hunts.json"
            path.write_text(json.dumps(rows))
            self.assertEqual(len(hunt_trials(folder, 101)), 144)
            path.write_text(json.dumps([dict(row, Volume=9) for row in rows[:2]] + rows[2:]))
            with self.assertRaisesRegex(ValueError, "Invalid hunter"):
                hunt_trials(folder, 101)
            rows[0].update(Killed=5, Energy=1.6, Capacity=1)
            path.write_text(json.dumps(rows))
            with self.assertRaisesRegex(ValueError, "Invalid hunter"):
                hunt_trials(folder, 101)
            path.write_text(json.dumps(rows[2:]))
            with self.assertRaisesRegex(ValueError, "Incomplete hunter"):
                hunt_trials(folder, 101)

    def test_consumers_release_unused_shares_up_to_their_limits(self):
        weights = {1: 5, 2: 2, 3: 1}
        limits = {1: 2, 2: 4, 3: 20}
        self.assertEqual(capped_shares(15, weights, limits), {1: 2, 2: 4, 3: 9})
        self.assertEqual(capped_shares(100, weights, limits), limits)

    def test_respiratory_shares_use_remaining_mobile_iron(self):
        cohorts = [dict(Patch=1, ID=k, Founder=False, Opening=10, Eligible=True, Energy=1, HoldsNiche=True)
                   for k in (1, 2)]
        awards = [dict(ID=k, Founder=False, Performance=1, Limit=100, Energy=40, RunoffOnly=False)
                  for k in (1, 2)]
        light = dict(Patch=1, Compound="Sunlight", Available=100, Chunk=None, Awards=[
            dict(ID=1, Founder=False, Performance=1, Limit=100, Energy=100, IronEnergy=100, RunoffOnly=False)])
        iron = dict(Patch=1, Compound="Iron", Available=180, Chunk=None, MaxWithdrawal=0.18, Awards=awards)
        ledger = dict(CompetitionVersion=2, Outcomes=cohorts, Budgets=[iron, light])
        self.assertEqual(competition_metrics(ledger)["competitionErrors"], 0)
        awards[0]["Energy"] = 90
        self.assertGreater(competition_metrics(ledger)["competitionErrors"], 0)

        # Rounding a nearly fully spent light cap must not swallow the much smaller
        # respiratory allocation or mask a genuine overdraw.
        iron.update(Available=4000, MaxWithdrawal=1)
        light.update(Available=999.89996)
        light["Awards"][0].update(Limit=999.9, Energy=999.89996, IronEnergy=999.89996)
        for award in awards:
            award["Energy"] = 0.2
        self.assertEqual(competition_metrics(ledger)["competitionErrors"], 0)
        awards[0]["Energy"] = 0.21
        self.assertGreater(competition_metrics(ledger)["competitionErrors"], 0)

    def test_iron_light_competes_for_the_same_dissolved_stock(self):
        light = dict(Patch=1, Compound="Sunlight", Chunk=None, Available=300, Stock=0, MaxWithdrawal=0,
                     Allocated=200, Awards=[dict(Energy=200, IronEnergy=100)])
        cloud = dict(Patch=1, Compound="Iron", Chunk=None, Available=180, Stock=1,
                     MaxWithdrawal=0.18, Allocated=80, Awards=[dict(Energy=80)])
        change = dict(Patch=1, Compound="Iron", Chunk=None, Before=1, Requested=0.18,
                      Consumed=0.18, Replenished=0, After=0.82)
        ledger = dict(CompetitionVersion=2, Budgets=[light, cloud], ResourceChanges=[change])
        self.assertEqual(resource_metrics(ledger)["resourceErrors"], 0)
        light["Awards"][0]["IronEnergy"] = 120
        change.update(Requested=0.2, Consumed=0.2, After=0.8)
        self.assertGreater(resource_metrics(ledger)["resourceErrors"], 0)
        ledger["ResourceChanges"] = []
        self.assertGreater(resource_metrics(ledger)["resourceErrors"], 0)

    def test_hydrogen_awards_exchange_and_losses(self):
        source = dict(Patch=1, Compound="Hydrogen", Chunk=None, Available=100, Stock=1,
                      MaxWithdrawal=0.18, Allocated=50, Awards=[dict(Energy=50)])
        one = dict(Patch=1, Opening=1, Input=0.01, Used=0.09, Lost=0.08, Exchange=-0.01, Closing=0.83)
        two = dict(Patch=2, Opening=0, Input=0, Used=0, Lost=0, Exchange=0.01, Closing=0.01)
        ledger = dict(CompetitionVersion=2, Budgets=[source], HydrogenBalances=[one, two])
        row = resource_metrics(ledger)
        self.assertEqual((row["resourceErrors"], row["hydrogenConsumed"], row["hydrogenLost"]), (0, 0.09, 0.08))
        two.update(Exchange=0, Closing=0)
        self.assertGreater(resource_metrics(ledger)["resourceErrors"], 0)
        two.update(Exchange=0.01, Closing=0.01)
        one.update(Used=0, Closing=0.92)
        self.assertGreater(resource_metrics(ledger)["resourceErrors"], 0)
        one.update(Used=0.09, Closing=0.92)
        self.assertGreater(resource_metrics(ledger)["resourceErrors"], 0)
        ledger["HydrogenBalances"] = []
        self.assertGreater(resource_metrics(ledger)["resourceErrors"], 0)

    def test_resource_accounting_links_awards_to_physical_stock(self):
        source = dict(Patch=1, Compound="Iron", Chunk="ironBigChunk", Available=100, Stock=12,
                      MaxWithdrawal=2, Allocated=50, Awards=[dict(Energy=50)])
        change = dict(Patch=1, Compound="Iron", Chunk="ironBigChunk", Before=12, Requested=1,
                      Consumed=1, Replenished=0.25, After=11.25)
        ledger = dict(CompetitionVersion=2, Budgets=[source], ResourceChanges=[change])
        row = resource_metrics(ledger)
        self.assertEqual((row["resourceErrors"], row["uptakeLimited"], row["ironConsumed"]), (0, 1, 1))
        change["After"] = 12
        self.assertGreater(resource_metrics(ledger)["resourceErrors"], 0)
        change["After"] = 11.25
        source["MaxWithdrawal"] = 1
        self.assertGreater(resource_metrics(ledger)["resourceErrors"], 0)
        ledger["ResourceChanges"] = []
        self.assertGreater(resource_metrics(ledger)["resourceErrors"], 0)

    def test_unfunded_recruitment_is_detected(self):
        observation = sample(1, [130], [1])
        observation["Accounting"] = dict(
            DemographyVersion=1, Adjustments=[], Rejections=[], Transfers=[],
            Outcomes=[dict(Patch=0, ID=1, Founder=False, Parent=None, Energy=100, Cost=1, Previous=40,
                           Opening=40, Eligible=True, Capacity=100, Births=90, Deaths=0, Population=130)],
            Budgets=[dict(Available=100, Patch=0, Unused=0, Awards=[dict(ID=1, Founder=False, Energy=100)])])
        self.assertGreater(accounting_metrics(observation)["demographicErrors"], 0)

    def test_turnover_diversity_and_patch_deltas(self):
        lines, resources = {}, {}
        initial, ids = summarise(sample(0, [50, 50], [1, 2]), set(), lines, resources)
        self.assertAlmostEqual(initial["shannon"], math.log(2))
        self.assertEqual(initial["simpson"], 0.5)
        self.assertEqual(initial["appearances"], 0)
        final, _ = summarise(sample(1, [30], [2, 1]), ids, lines, resources)
        self.assertEqual(final["losses"], 1)
        self.assertEqual(final["Glucose"], initial["Glucose"])
        self.assertEqual(final["patchGains"]["Glucose"], 1)
        self.assertEqual(final["patchLosses"]["Glucose"], 1)
        self.assertEqual(lines[2]["last"], 0)
        self.assertEqual(final["mismatches"], 0)

    def test_crash_and_recovery(self):
        rows, ids, lines, resources = [], set(), {}, {}
        for i, count in enumerate([100, 50, 20, 99, 100]):
            row, ids = summarise(sample(i, [count], [1]), ids, lines, resources)
            rows.append(row)
        self.assertEqual(diagnose(rows[:-1])["recoveries"], 0)
        self.assertEqual(diagnose(rows)["crashes"], 1)
        self.assertEqual(diagnose(rows)["recoveries"], 1)

    def test_unawarded_species_and_prey_grouping(self):
        observation = sample(1, [50, 50], [1])
        observation["Species"][0]["Energy"] = [
            dict(TotalEnergyGathered=2, Sources=[dict(Source=f"[url=species:{n}]", CurrentSpeciesEnergy=1)
                                                 for n in (4, 5)])]
        observation["Patches"][0]["Population"]["2"] = 49
        row, _ = summarise(observation, {1, 2}, {}, {})
        self.assertEqual(row["singleSource"], 1)
        self.assertEqual(row["multiSource"], 0)
        self.assertEqual(row["mismatches"], 1)


if __name__ == "__main__":
    unittest.main()
