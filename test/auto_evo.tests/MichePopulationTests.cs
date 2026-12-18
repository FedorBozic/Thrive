using System;
using System.Collections.Generic;
using AutoEvo;
using GdUnit4;
using SharedBase.Archive;
using static GdUnit4.Assertions;

[TestSuite]
[RequireGodotRuntime]
public class MichePopulationTests
{
    /// <summary>
    ///   A missing or zero-scoring resident leaves the two eligible species sharing the leaf equally. Each share
    ///   must appear in both its patch total and its single niche entry, while the zero-scoring species gets none.
    /// </summary>
    [TestCase(false)]
    [TestCase(true)]
    public void EarlyExitAndZeroOrMissingResidentKeepRelativeScores(bool missingResident)
    {
        var fixture = CreateFixture();
        var rootPressure = new CountingPressure(301, species => species == fixture.Species[0] ? 0 : 1);
        var leafPressure = new CountingPressure(302, species => species == fixture.Species[0] ? 0 : 1);
        var root = new Miche(rootPressure);
        root.AddChild(new Miche(leafPressure) { Occupant = missingResident ? null : fixture.Species[0] });
        var results = Simulate(fixture, root, true);

        AssertThat(rootPressure.HashCalls).IsEqual(3);
        AssertThat(leafPressure.HashCalls).IsEqual(2);
        AssertThat(leafPressure.EnergyCalls).IsEqual(1);
        AssertThat(leafPressure.DescriptionCalls).IsEqual(2);
        AssertThat(results.GetPatchEnergyResults(fixture.Species[0])[fixture.Patch].TotalEnergyGathered).IsEqual(0.0f);
        for (int i = 1; i < fixture.Species.Count; ++i)
        {
            var energy = results.GetPatchEnergyResults(fixture.Species[i])[fixture.Patch];
            AssertThat(energy.TotalEnergyGathered).IsEqual(15000.0f);
            AssertThat(energy.PerNicheEnergy.Count).IsEqual(1);
            foreach (var niche in energy.PerNicheEnergy.Values)
            {
                AssertThat(niche.TotalAvailableEnergy).IsEqual(30000.0f);
                AssertThat(niche.CurrentSpeciesEnergy).IsEqual(15000.0f);
                AssertThat(niche.CurrentSpeciesFitness).IsEqual(1000.0f);
                AssertThat(niche.TotalFitness).IsEqual(2000.0f);
            }
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void EachLeafRewardsItsSpecialistRegardlessOfOccupancy(bool strict)
    {
        var fixture = CreateFixture();
        fixture.Settings.AutoEvoConfiguration = new AutoEvoConfiguration { StrictNicheCompetition = strict };
        var rootPressure = new CountingPressure(401, _ => 1);
        var firstPressure = new CountingPressure(402, s => s == fixture.Species[0] ? 4 : 1);
        var secondPressure = new CountingPressure(403, s => s == fixture.Species[2] ? 4 : 1);
        var root = new Miche(rootPressure);
        root.AddChild(new Miche(firstPressure) { Occupant = fixture.Species[0] });
        root.AddChild(new Miche(secondPressure) { Occupant = fixture.Species[2] });
        var results = Simulate(fixture, root, true);

        // Common survival is identical, so a fourfold acquisition advantage doubles per capita
        // performance. Strict competition squares this advantage.
        float specialist = strict ? 4 : 2;
        float share = 30000 / (specialist + 2);
        foreach (var species in fixture.Species)
        {
            var energy = results.GetPatchEnergyResults(species)[fixture.Patch];
            var first = energy.PerNicheEnergy[firstPressure.GetDescription()].CurrentSpeciesEnergy;
            var second = energy.PerNicheEnergy[secondPressure.GetDescription()].CurrentSpeciesEnergy;
            AssertFloatBits(first, species == fixture.Species[0] ? share * specialist : share);
            AssertFloatBits(second, species == fixture.Species[2] ? share * specialist : share);
            AssertFloatBits(energy.TotalEnergyGathered, first + second);
            AssertThat(results.GetPopulationInPatch(species, fixture.Patch))
                .IsEqual(PopulationDynamics.Advance(1000, energy.UnadjustedPopulation));
        }

        AssertThat(firstPressure.EnergyCalls).IsEqual(1);
        AssertThat(secondPressure.EnergyCalls).IsEqual(1);
        AssertThat(rootPressure.HashCalls).IsEqual(6);

        // Swapping the winners changes the mutation search but cannot change competitive shares.
        var swapped = CopyMiche(root);
        swapped.Children[0].Occupant = fixture.Species[2];
        swapped.Children[1].Occupant = fixture.Species[0];
        AssertPatchResults(fixture, fixture.Patch, results, Simulate(fixture, swapped, true), true);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void LocalAbundanceControlsEqualCompetitorsEvenForSmallCohorts(bool strict)
    {
        var fixture = CreateFixture();
        fixture.Settings.AutoEvoConfiguration = new AutoEvoConfiguration { StrictNicheCompetition = strict };
        fixture.Patch.SpeciesInPatch[fixture.Species[0]] = 990;
        fixture.Patch.SpeciesInPatch[fixture.Species[1]] = 10;
        var leaf = new Miche(new CountingPressure(404, s => s == fixture.Species[2] ? 0 : 1))
        {
            Occupant = fixture.Species[0],
        };
        var results = Simulate(fixture, leaf, true);
        var patch = fixture.Patch;
        AssertFloatBits(results.GetPatchEnergyResults(fixture.Species[0])[patch].TotalEnergyGathered, 29700);
        AssertFloatBits(results.GetPatchEnergyResults(fixture.Species[1])[patch].TotalEnergyGathered, 300);
        AssertFloatBits(results.GetPatchEnergyResults(fixture.Species[2])[patch].TotalEnergyGathered, 0);
        AssertThat(results.GetPopulationInPatch(fixture.Species[1], patch) > 10).IsTrue();
        AssertThat(results.GetPopulationInPatch(fixture.Species[2], patch)).IsEqual(500L);
    }

    [TestCase]
    public void MigrantsCanEstablishWithoutDisplacingResidentsOnlyIfTheirShareSuffices()
    {
        var fixture = CreateFixture();
        var resident = fixture.Species[0];
        var migrant = fixture.Species[1];
        var patch = fixture.Patch;
        patch.SpeciesInPatch.Remove(migrant);
        patch.SpeciesInPatch.Remove(fixture.Species[2]);
        var tree = new Miche(new CountingPressure(405, s => s == resident ? 2 : 1)) { Occupant = resident };
        var competition = new ResourceCompetition();
        var cache = new SimulationCache(fixture.Settings);
        AssertThat(competition.CanEstablish(migrant, 10, patch, tree, cache, true)).IsTrue();
        patch.SpeciesInPatch[resident] = 100000000;
        AssertThat(competition.CanEstablish(migrant, 10, patch, tree, cache, true)).IsFalse();
        AssertThat(patch.SpeciesInPatch.ContainsKey(migrant)).IsFalse();
        AssertThat(tree.Occupant).IsSame(resident);
    }

    [TestCase]
    public void InefficientCompetitorDeclinesAcrossStepsDespitePositiveAccess()
    {
        var fixture = CreateFixture();
        fixture.Settings.AutoEvoConfiguration = new AutoEvoConfiguration { StrictNicheCompetition = false };
        var stronger = fixture.Species[0];
        var weaker = fixture.Species[1];
        var patch = fixture.Patch;
        patch.SpeciesInPatch.Remove(fixture.Species[2]);
        var leaf = new Miche(new CountingPressure(407, s => s == stronger ? 1000 : 1)) { Occupant = stronger };
        var trees = new Dictionary<Patch, Miche> { { patch, leaf } };
        var first = SimulatePatches(fixture, trees, [patch], true, 1);
        var later = SimulatePatches(fixture, trees, [patch], true, 16);
        var energy = first.GetPatchEnergyResults(weaker)[patch];
        AssertThat(energy.TotalEnergyGathered > 0).IsTrue();
        AssertThat(first.GetPopulationInPatch(weaker, patch) is >= 500 and < 1000).IsTrue();
        AssertThat(later.GetPopulationInPatch(weaker, patch)).IsEqual(0L);
        AssertThat(later.GetPopulationInPatch(stronger, patch) > 1000).IsTrue();
    }

    [TestCase]
    public void NonFiniteOrFailedScoresCannotDiluteAnotherCohort()
    {
        var fixture = CreateFixture();
        var leaf = new Miche(new CountingPressure(406, s => s.ID switch
        {
            1 => float.NaN,
            2 => float.PositiveInfinity,
            _ => 1,
        }));
        var results = Simulate(fixture, leaf, true);
        foreach (var species in fixture.Species)
        {
            AssertFloatBits(results.GetPatchEnergyResults(species)[fixture.Patch].TotalEnergyGathered,
                species.ID == 3 ? 30000 : 0);
        }
    }

    [TestCase(false, false, 1)]
    [TestCase(false, true, 1)]
    [TestCase(true, false, 1)]
    [TestCase(true, true, 1)]
    [TestCase(false, true, 2)]
    [TestCase(true, true, 2)]
    public void PatchesKeepIndependentResultsAcrossCapacityChanges(bool strict, bool trackEnergy, int steps)
    {
        var fixture = CreateFixture(9);
        fixture.Settings.AutoEvoConfiguration = new AutoEvoConfiguration { StrictNicheCompetition = strict };
        var patches = new List<Patch>(fixture.World.Map.Patches.Values);
        foreach (var patch in patches)
            patch.SpeciesInPatch.Clear();

        var trees = new Dictionary<Patch, Miche>();
        int[] speciesCounts = [9, 0, 1, 3, 9, 2];
        for (int index = 0; index < speciesCounts.Length; ++index)
        {
            var patch = patches[index];
            int speciesCount = speciesCounts[index];
            for (int speciesIndex = 0; speciesIndex < speciesCount; ++speciesIndex)
                patch.AddSpecies(fixture.Species[speciesIndex], 1000);

            var root = new Miche(new CountingPressure(500 + index * 100, _ => 1));
            for (int leafIndex = 0; leafIndex < speciesCount; ++leafIndex)
            {
                var parent = root;
                for (int depth = 0; depth <= leafIndex; ++depth)
                {
                    bool zeroScore = index == 3;
                    var node = new Miche(new CountingPressure(501 + index * 100 + leafIndex * 10 + depth,
                        species => zeroScore ? 0 : species.ID * 0.7f));
                    parent.AddChild(node);
                    parent = node;
                }

                parent.Occupant = fixture.Species[leafIndex];
            }

            trees.Add(patch, root);
        }

        var expected = new Dictionary<Patch, RunResults>();
        foreach (var patch in trees.Keys)
            expected.Add(patch, SimulatePatches(fixture, trees, new HashSet<Patch> { patch }, trackEnergy, steps));

        var actual = SimulatePatches(fixture, trees, new HashSet<Patch>(trees.Keys), trackEnergy, steps);
        var repeated = SimulatePatches(fixture, trees, new HashSet<Patch>(trees.Keys), trackEnergy, steps);
        foreach (var patch in trees.Keys)
        {
            AssertPatchResults(fixture, patch, expected[patch], actual, trackEnergy);
            AssertPatchResults(fixture, patch, expected[patch], repeated, trackEnergy);
        }
    }

    [TestCase]
    public void ColonyFormationPreservesCellBiomassAndPredationBudget()
    {
        var fixture = CreateFixture();
        var prey = fixture.Species[1];
        prey.Morphology = new MorphologySettings(80, 0, 0, 100);
        prey.OnEdited();
        var pressure = new PredationEffectivenessPressure(prey, 1);
        float expected = 1000 * prey.BiomassPerCell * Constants.AUTO_EVO_PREDATION_ENERGY_MULTIPLIER;
        AssertFloatBits(pressure.GetEnergy(fixture.Patch), expected);
        AssertThat(prey.GetGroupEquivalents(1000)).IsEqual(1000.0);

        prey.ColonySize = 7;
        prey.OnEdited();
        AssertThat(prey.GetGroupEquivalents(1000)).IsEqual(1000.0 / 7);
        AssertThat(prey.GetGroupEquivalents(3)).IsEqual(3.0 / 7);
        AssertFloatBits(pressure.GetEnergy(fixture.Patch), expected);
        AssertFloatBits(pressure.GetEnergy(fixture.Patch, new SimulationCache(fixture.Settings)), expected);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ReplacementIsUsedDuringMicheGenerationAndPredation(bool multicellular)
    {
        var fixture = CreateFixture();
        Species original = fixture.Species[0];
        if (multicellular)
        {
            var cellType = new CellType(fixture.Species[0], new List<Hex>(), new List<Hex>());
            original = SimulationCacheTestFixtures.CreateMulticellular(original.ID, "replacement", (cellType,
                new Hex(0, 0)));
            fixture.Patch.SpeciesInPatch.Remove(fixture.Species[0]);
            fixture.Patch.AddSpecies(original, 1000);
        }

        var replacement = (Species)original.Clone();
        if (replacement is MicrobeSpecies cell)
        {
            cell.Morphology = new MorphologySettings(60, 0, 0, 50);
            cell.OnEdited();
        }

        var replacements = new Dictionary<Species, Species> { { original, replacement } };
        var cache = new SimulationCache(fixture.Settings);
        cache.SetSpeciesReplacements(replacements);

        // The live editor data may be in an incomplete state. No fitness calculation may read it after replacement.
        if (original is MicrobeSpecies microbe)
        {
            microbe.MembraneType = null!;
        }
        else
        {
            ((MulticellularSpecies)original).ModifiableCellTypes[0].MembraneType = null!;
        }

        var generator = new GenerateMiche(fixture.Patch, cache, fixture.World.AutoEvoGlobalCache);
        var results = new RunResults();
        generator.RunStep(results);
        var configuration = new SimulationConfiguration(fixture.Settings.AutoEvoConfiguration,
            fixture.World.Map, fixture.Settings)
        {
            Results = results,
            ReplacedSpecies = replacements,
            CollectEnergyInformation = true,
            PatchesToRun = new HashSet<Patch> { fixture.Patch },
        };
        MichePopulation.Simulate(configuration, null, new Random(1234));

        AssertThat(fixture.Patch.SpeciesInPatch.ContainsKey(original)).IsTrue();
        AssertThat(fixture.Patch.SpeciesInPatch.ContainsKey(replacement)).IsFalse();
        AssertThat(results.SpeciesHasResults(replacement)).IsTrue();
        AssertThat(results.SpeciesHasResults(original)).IsFalse();

        var pressure = new PredationEffectivenessPressure(original, 1);
        float value = replacement is MicrobeSpecies bacterium ?
            bacterium.BiomassPerCell :
            replacement.GetPredationTargetSizeFactor();
        var expectedEnergy = 1000 * value * Constants.AUTO_EVO_PREDATION_ENERGY_MULTIPLIER;
        AssertFloatBits(pressure.GetEnergy(fixture.Patch, cache), expectedEnergy);
        AssertFloatBits(new PredationEffectivenessPressure(replacement, 1).GetEnergy(fixture.Patch), expectedEnergy);
        var expectedPredation = cache.GetPredationScore(replacement, fixture.Species[1], fixture.Patch.Biome);
        AssertFloatBits(cache.GetPredationScore(original, fixture.Species[1], fixture.Patch.Biome), expectedPredation);
    }

    [TestCase]
    public void ChangingReplacementsInvalidatesPressureScores()
    {
        var fixture = CreateFixture();
        var original = fixture.Species[0];
        var replacement = (MicrobeSpecies)original.Clone();
        var cache = new SimulationCache(fixture.Settings);
        var pressure = new CountingPressure(1301, species => ReferenceEquals(species, original) ? 1 : 2);
        AssertThat(cache.GetPressureScore(pressure, fixture.Patch, original)).IsEqual(1.0f);
        cache.SetSpeciesReplacements(new Dictionary<Species, Species> { { original, replacement } });
        AssertThat(cache.GetPressureScore(pressure, fixture.Patch, original)).IsEqual(2.0f);
        cache.SetSpeciesReplacements(new Dictionary<Species, Species>());
        AssertThat(cache.GetPressureScore(pressure, fixture.Patch, original)).IsEqual(1.0f);
    }

    private static RunResults SimulatePatches(Fixture fixture, Dictionary<Patch, Miche> trees,
        HashSet<Patch> patches, bool trackEnergy, int steps)
    {
        var results = new RunResults();
        foreach (var entry in trees)
            results.AddNewMicheForPatch(entry.Key, CopyMiche(entry.Value));

        var configuration = new SimulationConfiguration(fixture.Settings.AutoEvoConfiguration,
            fixture.World.Map, fixture.Settings, steps)
        {
            Results = results,
            CollectEnergyInformation = trackEnergy,
            PatchesToRun = patches,
        };
        MichePopulation.Simulate(configuration, new SimulationCache(fixture.Settings), new Random(1234));
        return results;
    }

    private static void AssertPatchResults(Fixture fixture, Patch patch, RunResults expected, RunResults actual,
        bool trackEnergy)
    {
        foreach (var species in fixture.Species)
        {
            AssertThat(actual.GetPopulationInPatch(species, patch))
                .IsEqual(expected.GetPopulationInPatch(species, patch));
            if (!trackEnergy)
                continue;

            bool expectedHasEnergy = expected.GetPatchEnergyResults(species).TryGetValue(patch, out var expectedEnergy);
            bool actualHasEnergy = actual.GetPatchEnergyResults(species).TryGetValue(patch, out var actualEnergy);
            AssertThat(actualHasEnergy).IsEqual(expectedHasEnergy);
            if (!expectedHasEnergy)
                continue;

            AssertFloatBits(actualEnergy!.TotalEnergyGathered, expectedEnergy!.TotalEnergyGathered);
            AssertFloatBits(actualEnergy.IndividualCost, expectedEnergy.IndividualCost);
            AssertThat(actualEnergy.PerNicheEnergy.Count).IsEqual(expectedEnergy.PerNicheEnergy.Count);
            using var actualNiches = actualEnergy.PerNicheEnergy.Values.GetEnumerator();
            foreach (var entry in expectedEnergy.PerNicheEnergy)
            {
                AssertThat(actualNiches.MoveNext()).IsTrue();
                var actualNiche = actualNiches.Current;
                AssertFloatBits(actualNiche.CurrentSpeciesFitness, entry.Value.CurrentSpeciesFitness);
                AssertFloatBits(actualNiche.CurrentSpeciesEnergy, entry.Value.CurrentSpeciesEnergy);
                AssertFloatBits(actualNiche.TotalFitness, entry.Value.TotalFitness);
                AssertFloatBits(actualNiche.TotalAvailableEnergy, entry.Value.TotalAvailableEnergy);
            }
        }
    }

    private static Miche CopyMiche(Miche source)
    {
        var copy = new Miche(source.Pressure) { Occupant = source.Occupant };
        foreach (var child in source.Children)
            copy.AddChild(CopyMiche(child));
        return copy;
    }

    private static void AssertFloatBits(float actual, float expected)
    {
        AssertThat(BitConverter.SingleToInt32Bits(actual)).IsEqual(BitConverter.SingleToInt32Bits(expected));
    }

    private static Fixture CreateFixture(int speciesCount = 3)
    {
        var settings = new WorldGenerationSettings
        {
            Seed = 0x5EED,
            WorldSize = WorldGenerationSettings.WorldSizeEnum.Small,
        };
        var species = new List<MicrobeSpecies>();
        for (uint id = 1; id <= speciesCount; ++id)
        {
            var microbe = new MicrobeSpecies(id, "Test", "species" + id)
            {
                MembraneType = SimulationParameters.Instance.GetMembrane("single"),
            };
            microbe.Organelles.Add(new OrganelleTemplate(SimulationParameters.Instance.GetOrganelleType("cytoplasm"),
                new Hex(0, 0), 0));
            microbe.OnEdited();
            species.Add(microbe);
        }

        var world = new GameWorld(settings, species[0]);
        foreach (var entry in world.Map.Patches.Values)
            entry.SpeciesInPatch.Clear();
        var patch = world.Map.CurrentPatch!;
        foreach (var microbe in species)
            patch.AddSpecies(microbe, 1000);
        return new Fixture(settings, world, patch, species);
    }

    private static RunResults Simulate(Fixture fixture, Miche root, bool trackEnergy)
    {
        var results = new RunResults();
        results.AddNewMicheForPatch(fixture.Patch, root);
        var configuration = new SimulationConfiguration(fixture.Settings.AutoEvoConfiguration,
            fixture.World.Map, fixture.Settings)
        {
            Results = results,
            CollectEnergyInformation = trackEnergy,
            PatchesToRun = new HashSet<Patch> { fixture.Patch },
        };
        MichePopulation.Simulate(configuration, new SimulationCache(fixture.Settings), new Random(1234));
        return results;
    }

    private sealed record Fixture(WorldGenerationSettings Settings, GameWorld World, Patch Patch,
        List<MicrobeSpecies> Species);

    private sealed class CountingPressure(int identity, Func<Species, float> score) : SelectionPressure(1, [])
    {
        private readonly LocalizedString description = new("TEST_MICHE_ENERGY", identity);

        public int HashCalls { get; private set; }
        public int EnergyCalls { get; private set; }
        public int DescriptionCalls { get; private set; }
        public override LocalizedString Name => new("TEST_MICHE_ENERGY");
        public override ushort CurrentArchiveVersion => 1;
        public override ArchiveObjectType ArchiveObjectType => (ArchiveObjectType)ThriveArchiveObjectType.RootPressure;

        public override float Score(Species species, Patch patch, SimulationCache cache)
        {
            return score(species);
        }

        public override float GetEnergy(Patch patch)
        {
            ++EnergyCalls;
            return 30000;
        }

        public override LocalizedString GetDescription()
        {
            ++DescriptionCalls;
            return description;
        }

        public override bool Equals(object? obj)
        {
            return ReferenceEquals(this, obj);
        }

        public override int GetHashCode()
        {
            ++HashCalls;
            return identity;
        }
    }
}
