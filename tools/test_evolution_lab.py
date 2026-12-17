"""Run with python -B tools/test_evolution_lab.py."""
import math
import unittest

from evolution_lab import diagnose, summarise


def sample(generation, populations, glucose):
    species = []
    for key, count in enumerate(populations, 1):
        species.append(dict(ID=key, Population=count, FormattedName=str(key), IsBacteria=True, ColonySize=1,
                            Systems=[], RelativeVolume=1, Elongation=0, Taper=0, Curvature=0, Energy=[]))
    patches = [dict(ID=i, Niches=[], Population={}, Iron=0, Compounds={"Glucose": dict(Amount=n, Density=1)})
               for i, n in enumerate(glucose)]
    patches[0]["Population"] = {str(s["ID"]): s["Population"] for s in species}
    return dict(Species=species, Generation=generation, Patches=patches, Events=[], Seconds=0, HeapBytes=0)


class LabTests(unittest.TestCase):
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
