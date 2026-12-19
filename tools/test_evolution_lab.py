"""Run with python -B tools/test_evolution_lab.py."""
import contextlib
import gzip
import io
import json
import math
from pathlib import Path
import tempfile
import unittest

from compare_evolution_lab import compare
from evolution_lab import (ORGANIC_RATES, ORGANIC_TREATMENTS, RESERVOIR_RATES, access_metrics, accounting_metrics,
                           balanced_flux, column_trials, organic_withdrawals, primary_release, reservoir_metrics, reservoir_rows,
                           calibration_report, capped_shares, competition_metrics, diagnose, hunt_trials,
                           habitat_metrics, invasion_trials, mineral_metrics, organic_metrics, organic_trials, recovery_trials, resource_metrics,
                           precursor_rows, specialist_trials, summarise, uptake_trials, withdrawal_trials)


def sample(generation, populations, glucose):
    species = []
    for key, count in enumerate(populations, 1):
        species.append(dict(ID=key, Population=count, FormattedName=str(key), IsBacteria=True, ColonySize=1,
                            Systems=[], RelativeVolume=1, Elongation=0, Taper=0, Curvature=0, Energy=[]))
    patches = [dict(ID=i, Niches=[], Population={}, Iron=0, Compounds={"Glucose": dict(Amount=n, Density=1)})
               for i, n in enumerate(glucose)]
    patches[0]["Population"] = {str(s["ID"]): s["Population"] for s in species}
    return dict(Species=species, Generation=generation, Patches=patches, Events=[], Seconds=0, HeapBytes=0)


class PrecursorTests(unittest.TestCase):
    def test_older_censuses_have_no_replay(self):
        self.assertEqual([], list(precursor_rows({"Accounting": None})))
        self.assertEqual([], list(precursor_rows({"Accounting": {"PhototrophyTrials": [{"Pump": 1}]}})))

    def test_support_does_not_imply_establishment(self):
        trace = dict(ParentPopulation=18, ParentPump=2, ParentRedox=False, CandidateRedox=True,
                     UnitCost=2, Energy=14, Dissolved=10, Particulate=4, Contest="Displaced", Competitor="Sibling",
                     Pressures=[dict(Pressure="Transport", Margin=1), dict(Pressure="Maintenance", Margin=-2)])
        trial = dict(Precursor=trace, Patch=1, Parent=4, History=dict(Families=1), Pump=2, Development=0,
                     Target="Competition", Won=False, MinorityDecision="SiblingWon", TrialSize=5, Supported=7,
                     Estimate=None, Opening=None, Capacity=0, Closing=0)
        census = dict(Seed=101, Generation=2, Accounting=dict(PhototrophyTrials=[trial]))
        row, = precursor_rows(census)
        self.assertEqual("Maintenance", row["largestPenalty"])
        self.assertEqual(-1, row["margin"])
        self.assertEqual(7, row["supported"])
        self.assertIsNone(row["opening"])
        self.assertEqual(0, row["closing"])
        self.assertIsNone(row["retry"])
        trial.update(MinorityDecision="ParentDisplaced", RetryDecision="Admitted", Opening=5)
        retried, = precursor_rows(census)
        self.assertEqual("ParentDisplaced", retried["decision"])
        self.assertEqual("Admitted", retried["retry"])
        self.assertEqual(0, retried["closing"])
        trace.update(Contest="Blocked")
        self.assertIsNone(next(precursor_rows(census))["margin"])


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

    def test_nutrients_use_separate_scales_and_only_vents_supply_ammonia(self):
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
            self.assertEqual(invasion_trials(folder, 3), rows)
            for field in ("Stock", "Resident", "OtherSelected", "Energy", "Round"):
                path.write_text(json.dumps([rows[0], dict(rows[1], **{field: 0}), *rows[2:]]))
                with self.assertRaises(ValueError):
                    invasion_trials(folder, 3)
            path.write_text(json.dumps(rows[:-1]))
            with self.assertRaises(ValueError):
                invasion_trials(folder, 3)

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
               for f in ("Cellulose", "Chain", "Single") for v in (2, 5, 8)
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
            self.assertEqual(len(withdrawal_trials(folder, 101, fed)), 1728)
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
                for f in ("Cellulose", "Chain", "Single") for v in (2, 5, 8) for g in (0.01, 6)
                for a in (100, 250, 400) for p in (100, 1000, 10000, 30000)]
        with tempfile.TemporaryDirectory() as directory:
            folder = Path(directory)
            path = folder / "specialists.json"
            path.write_text(json.dumps(rows))
            self.assertEqual(len(specialist_trials(folder, 101)), 216)
            rows[0].update(Killed=1, Food=0.96)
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
