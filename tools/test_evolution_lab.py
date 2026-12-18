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
from evolution_lab import accounting_metrics, calibration_report, capped_shares, diagnose, resource_metrics, summarise


def sample(generation, populations, glucose):
    species = []
    for key, count in enumerate(populations, 1):
        species.append(dict(ID=key, Population=count, FormattedName=str(key), IsBacteria=True, ColonySize=1,
                            Systems=[], RelativeVolume=1, Elongation=0, Taper=0, Curvature=0, Energy=[]))
    patches = [dict(ID=i, Niches=[], Population={}, Iron=0, Compounds={"Glucose": dict(Amount=n, Density=1)})
               for i, n in enumerate(glucose)]
    patches[0]["Population"] = {str(s["ID"]): s["Population"] for s in species}
    return dict(Species=species, Generation=generation, Patches=patches, Events=[], Seconds=0, HeapBytes=0)


class CalibrationTests(unittest.TestCase):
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
        self.assertIn("Player lineage has zero sampled cells", diagnose([row])["flags"])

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

    def test_consumers_release_unused_shares_up_to_their_limits(self):
        weights = {1: 5, 2: 2, 3: 1}
        limits = {1: 2, 2: 4, 3: 20}
        self.assertEqual(capped_shares(15, weights, limits), {1: 2, 2: 4, 3: 9})
        self.assertEqual(capped_shares(100, weights, limits), limits)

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
