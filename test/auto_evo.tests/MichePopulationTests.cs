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
    [TestCase]
    public void PreySamplingIsBoundedRepeatableAndIncludesRareResidents()
    {
        var fixture = CreateFixture(15);
        var patch = fixture.Patch;
        var parent = fixture.Species[0];
        var rare = fixture.Species[1];
        patch.SpeciesInPatch[rare] = 5;
        var selected = new HashSet<uint>();
        var ranks = new List<(uint Id, double Rank)>();
        var seen = new HashSet<uint>();
        for (long seed = 0; seed < 128; ++seed)
        {
            ModifyExistingSpecies.SamplePrey(patch, parent.ID, seed, ranks, selected);
            AssertThat(selected.Count).IsEqual(ModifyExistingSpecies.PreySearchLimit);
            AssertThat(selected.Contains(parent.ID)).IsFalse();
            seen.UnionWith(selected);
            var repeated = new HashSet<uint>();
            ModifyExistingSpecies.SamplePrey(patch, parent.ID, seed, ranks, repeated);
            AssertThat(repeated.SetEquals(selected)).IsTrue();
        }

        AssertThat(seen.Count).IsEqual(fixture.Species.Count - 1);
        for (int i = fixture.Species.Count - 1; i > ModifyExistingSpecies.PreySearchLimit; --i)
            patch.RemoveSpecies(fixture.Species[i]);

        ModifyExistingSpecies.SamplePrey(patch, parent.ID, 1, ranks, selected);
        AssertThat(selected.Count).IsEqual(0);
    }

    [TestCase]
    public void OnlyNaturalSourcesReplenishFromZero()
    {
        var world = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 }).GameWorld;
        var patch = world.Map.CurrentPatch!;
        var use = new ResourceUse();
        use.Begin(world, true);
        var empty = new BiomeCompoundProperties { Amount = 1024 };
        AssertThat(use.ApplyCloud(patch, Compound.Glucose, empty)).IsEqual(0.0f);

        // Cloud consumption cannot renew the dissolved inventory. Only the water input can.
        AssertThat(use.ApplyCloud(patch, Compound.Hydrogensulfide, empty)).IsEqual(0.0f);
        MarineChemistry.SetStock(patch, Compound.Hydrogensulfide, 0);
        MarineChemistry.Advance(world);
        AssertThat(MarineChemistry.Stock(patch, Compound.Hydrogensulfide)).IsGreater(0.0);
        AssertThat(use.ApplyCloud(patch, Compound.Hydrogensulfide, default)).IsEqual(0.0f);
        var disabled = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings
        {
            Seed = 101,
            HydrogenSulfideLevel = WorldGenerationSettings.CompoundLevel.None,
        }).GameWorld;
        use = new ResourceUse();
        use.Begin(disabled, true);
        AssertThat(use.ApplyCloud(disabled.Map.CurrentPatch!, Compound.Hydrogensulfide, empty)).IsEqual(0.0f);
        MarineChemistry.Advance(disabled);
        AssertThat(MarineChemistry.Stock(disabled.Map.CurrentPatch!, Compound.Hydrogensulfide)).IsEqual(0.0);
    }

    [TestCase]
    public void MembraneCrowdingPenaltyDeclinesWithSupplyAndDoesNotApplyToChunks()
    {
        var fixture = CreateFixture();
        var cell = fixture.Species[0];
        cell.IsBacteria = true;
        var rusticyanin = SimulationParameters.Instance.GetOrganelleType("rusticyanin");
        for (int i = 1; i <= 3; ++i)
            cell.Organelles.Add(new OrganelleTemplate(rusticyanin, new Hex(i, 0), 0));

        cell.OnEdited();
        var cache = new SimulationCache(fixture.Settings);
        var supply = new ResourceSupply(Compound.Hydrogensulfide, null, 100, 1, 0.18);
        double dilute = supply.CaptureFactor(cell, cache, 100);
        double rich = supply.CaptureFactor(cell, cache, 100000);
        AssertThat(dilute < rich && rich < 1 && rich > 0.99).IsTrue();
        AssertThat((supply with { Chunk = "sulfurSmallChunk" }).CaptureFactor(cell, cache, 100)).IsEqual(1.0);
    }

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
        AssertThat(results.GetPopulationInPatch(fixture.Species[2], patch)).IsEqual(250.0);
    }

    [TestCase]
    public void SaturatedConsumersReleaseEnergyToOthersAndLeaveExcessUnclaimed()
    {
        var species = CreateFixture().Species;
        var claims = new List<ResourceCompetition.Claim>
        {
            new(species[0], 1, 100, 15),
            new(species[1], 1, 10, 75),
            new(species[2], 1, 10, 25),
        };

        ResourceCompetition.Distribute(claims, 100, 120);
        AssertThat(claims.Find(c => c.Species == species[0]).Energy).IsEqual(15.0f);
        AssertThat(claims.Find(c => c.Species == species[1]).Energy).IsEqual(60.0f);
        AssertThat(claims.Find(c => c.Species == species[2]).Energy).IsEqual(25.0f);

        ResourceCompetition.Distribute(claims, 1000, 120);
        foreach (var claim in claims)
            AssertThat(claim.Energy).IsEqual((float)claim.Limit);
    }

    [TestCase]
    public void UptakeSaturatesAndMultipleSourcesShareOneTransportBudget()
    {
        var fixture = CreateFixture();
        var cache = new SimulationCache(fixture.Settings);
        var cell = fixture.Species[0];
        var patch = fixture.Patch;
        var glucose = new ResourceSupply(Compound.Glucose, null, 1200, 1, 0.2);
        double uptake = glucose.Uptake(cell, patch, cache, 1200);
        AssertThat(uptake).IsGreater(0.0);
        var twice = glucose with { Available = 2400 };
        double more = twice.Uptake(cell, patch, cache, 2400);
        AssertThat(more).IsGreater(uptake).IsLess(2 * uptake);
        AssertThat(2 * glucose.Uptake(cell, patch, cache, 2400)).IsEqual(more);

        // A large cell with a double membrane is limited by exposed surface when it forms a colony.
        // At equal cell counts a compact colony exposes less surface than a chain.
        cell.MembraneType = SimulationParameters.Instance.GetMembrane("double");
        cell.Morphology = new MorphologySettings(0, 0, 0, 700, GrowthChange: -15);
        cell.OnAttemptedInAutoEvo(true, false);
        cache.Clear();
        double solitary = glucose.Uptake(cell, patch, cache, 1200);
        cell.ColonySize = 5;
        double chain = glucose.Uptake(cell, patch, cache, 1200);
        cell.CompactColony = true;
        AssertThat(chain).IsLess(solitary);
        AssertThat(glucose.Uptake(cell, patch, cache, 1200)).IsLess(chain);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void GlycolysisIsIndependentOfWhichStrainIsScoredFirst(bool specialistFirst)
    {
        var fixture = CreateFixture(2);
        var normal = fixture.Species[0];
        var enhanced = fixture.Species[1];
        enhanced.Morphology = new MorphologySettings(0, 0, 0, 30);
        enhanced.OnEdited();

        var cache = new SimulationCache(fixture.Settings);
        var glucose = SimulationParameters.GetCompound(Compound.Glucose);
        var atp = SimulationParameters.GetCompound(Compound.ATP);
        var biome = fixture.Patch.Biome;
        cache.GetCompoundGeneratedFrom(glucose, atp, specialistFirst ? enhanced : normal, biome);
        float baseline = cache.GetCompoundGeneratedFrom(glucose, atp, normal, biome);
        float adapted = cache.GetCompoundGeneratedFrom(glucose, atp, enhanced, biome);
        AssertThat(baseline).IsGreater(0.0f);
        AssertThat(adapted / baseline).IsGreater(1.299f).IsLess(1.301f);
    }

    [TestCase]
    public void LargerBacteriaPayForBiomassEvenWithTheSameSystems()
    {
        var fixture = CreateFixture();
        var cache = new SimulationCache(fixture.Settings);
        var small = fixture.Species[0];
        var large = fixture.Species[2];
        small.Morphology = new MorphologySettings(0, 0, 0, -50);
        large.Morphology = new MorphologySettings(0, 0, 0, 100);
        small.OnEdited();
        large.OnEdited();

        var biome = fixture.Patch.Biome;
        float reference = MichePopulation.CalculateIndividualCost(fixture.Species[1], biome, cache);
        AssertThat(MichePopulation.CalculateIndividualCost(small, biome, cache)).IsLess(reference);
        AssertThat(MichePopulation.CalculateIndividualCost(large, biome, cache)).IsGreater(reference);
    }

    [TestCase]
    public void PredictionDoesNotWithdrawGlucoseAndConsumptionDependsOnActualAwards()
    {
        var fixture = CreateFixture(1);
        var species = fixture.Species[0];
        var patch = fixture.Patch;
        var glucose = patch.Biome.ChangeableCompounds[Compound.Glucose];
        glucose.Amount = 100000;
        glucose.Density = 0.001f;
        patch.Biome.ModifyLongTermCondition(Compound.Glucose, glucose);
        var leaf = new Miche(new CompoundCloudPressure(Compound.Glucose, Compound.ATP, false, 1))
        {
            Occupant = species,
        };

        patch.SpeciesInPatch[species] = 10;
        var small = Simulate(fixture, leaf, true);
        patch.SpeciesInPatch[species] = 100;
        var large = Simulate(fixture, new Miche(leaf.Pressure) { Occupant = species }, false);
        AssertThat(patch.Biome.ChangeableCompounds[Compound.Glucose].Density).IsEqual(glucose.Density);
        var smaller = small.ResourceUse.ApplyCloud(patch, Compound.Glucose, glucose);
        var larger = large.ResourceUse.ApplyCloud(patch, Compound.Glucose, glucose);
        AssertThat(smaller).IsLess(glucose.Density);
        AssertThat(larger).IsLess(smaller).IsGreater(glucose.Density * fixture.Settings.GlucoseDecay);
        AssertThat(new ResourceUse().ApplyCloud(patch, Compound.Glucose, glucose)).IsEqual(glucose.Density);
    }

    [TestCase]
    public void SettleBothCloudsAgainstTheOpeningStockBeforeWorldEvents()
    {
        var fixture = CreateFixture();
        var patch = fixture.Patch;
        var results = new RunResults { Accounting = new PopulationAccounting() };
        foreach (var compound in new[] { Compound.Glucose, Compound.Hydrogensulfide })
        {
            var cloud = patch.Biome.ChangeableCompounds[compound];
            cloud.Density = 1.0f / 1024;
            cloud.Amount = 1024;
            patch.Biome.ModifyLongTermCondition(compound, cloud);
            results.ResourceUse.Record(patch, new ResourceSupply(compound, null, 200, 1, 0.25), 100);
        }

        fixture.World.OnTimePassed(1, results);
        var changes = results.ResourceUse.Changes!.FindAll(c => c.Patch == patch.ID && c.Chunk == null);
        AssertThat(changes.Count).IsEqual(2);
        foreach (var change in changes)
        {
            AssertThat(change.Before).IsEqual(1.0);
            AssertThat(change.Consumed).IsEqual(0.125);
        }

        AssertThat(fixture.World.ActiveResourceUse).IsNull();
    }

    [TestCase]
    public void MineralsReplenishPartOfDeficitAndCannotBeDebitedTwice()
    {
        var fixture = CreateFixture();
        var patch = fixture.Patch;
        const string name = "ironSmallChunk";
        var chunk = patch.BiomeTemplate.Conditions.Chunks[name];
        AssertThat(chunk.Density).IsGreater(0.0f);
        patch.Biome.Chunks[name] = chunk;
        var oxygen = patch.Biome.ChangeableCompounds[Compound.Oxygen];
        oxygen.Ambient = 0;
        patch.Biome.ModifyLongTermCondition(Compound.Oxygen, oxygen);
        double stock = (double)chunk.Density * chunk.Compounds![Compound.Iron].Amount;
        var use = new ResourceUse();
        use.Record(patch, new ResourceSupply(Compound.Iron, name, 100, stock, stock * 0.2), 50);
        use.Begin(fixture.World, false);
        var remaining = patch.Biome.Chunks[name].Density;
        AssertThat(remaining).IsGreater(chunk.Density * 0.9f).IsLess(chunk.Density);
        AssertThrown(() => use.Begin(fixture.World, false)).IsInstanceOf<InvalidOperationException>();
        new ResourceUse().Begin(fixture.World, false);
        AssertThat(patch.Biome.Chunks[name].Density).IsGreater(remaining).IsLess(chunk.Density);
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
    public void FractionalDispersalRespondsToResidentDensity()
    {
        var fixture = CreateFixture();
        var resident = fixture.Species[0];
        var migrant = fixture.Species[1];
        var patch = fixture.Patch;
        patch.SpeciesInPatch.Clear();
        var tree = new Miche(new CountingPressure(406, _ => 1)) { Occupant = resident };
        var competition = new ResourceCompetition();
        var cache = new SimulationCache(fixture.Settings);
        patch.AddSpecies(resident, 1);
        double first = competition.ArrivalSupport(migrant, 0.01, patch, tree, cache, true);
        patch.SpeciesInPatch[resident] = 100;
        double second = competition.ArrivalSupport(migrant, 0.01, patch, tree, cache, true);
        AssertThat(first).IsGreater(0.01);
        AssertThat(second).IsLess(first);
        AssertThat(competition.ArrivalSupport(migrant, 0, patch, tree, cache, true)).IsEqual(0.0);
        AssertThat(patch.SpeciesInPatch.ContainsKey(migrant)).IsFalse();
        AssertThat(tree.Occupant).IsSame(resident);
    }

    [TestCase]
    public void DispersalCanShrinkButMustStillCoverTheEntireArrivingCohort()
    {
        var fixture = CreateFixture();
        var migrant = fixture.Species[1];
        var patch = fixture.Patch;
        patch.SpeciesInPatch.Clear();
        var tree = new Miche(new CountingPressure(406, _ => 1));
        var competition = new ResourceCompetition();
        var cache = new SimulationCache(fixture.Settings);
        double accepted = competition.SizeMigration(migrant, 1000000, patch, tree, cache, true, out double supported);
        AssertThat(accepted).IsEqual(supported).IsBetween(5L, 999999L);
        AssertThat(competition.CanEstablish(migrant, accepted, patch, tree, cache, true)).IsTrue();
        AssertThat(competition.SizeMigration(migrant, 0.004, patch, tree, cache, true, out _)).IsEqual(0.004);

        // An oversized pulse temporarily wins a large share. A smaller group loses
        // that advantage and cannot persist, even at the minimum viable size.
        patch.AddSpecies(fixture.Species[0], 1000000);
        AssertThat(competition.SizeMigration(migrant, 1000000, patch, tree, cache, true, out supported)).IsEqual(0L);
        AssertThat(supported).IsGreater(5L);
        AssertThat(patch.SpeciesInPatch.Count).IsEqual(1);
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
        var later = SimulatePatches(fixture, trees, [patch], true, 32);
        var energy = first.GetPatchEnergyResults(weaker)[patch];
        AssertThat(energy.TotalEnergyGathered > 0).IsTrue();
        AssertThat(first.GetPopulationInPatch(weaker, patch) is >= 250 and < 1000).IsTrue();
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
    public void RunoffConsumersShareASingleCapAndOnlyWholeChunkConsumersGetTheRemainder()
    {
        var cells = CreateFixture().Species;
        var competition = new ResourceCompetition();
        var claims = competition.Claims;
        claims.Add(new ResourceCompetition.Claim(cells[0], 1, 100, 100, RunoffOnly: true));
        claims.Add(new ResourceCompetition.Claim(cells[1], 1, 100, 5, RunoffOnly: true));
        claims.Add(new ResourceCompetition.Claim(cells[2], 1, 1, 55));
        ResourceCompetition.Distribute(claims, 100, 201);
        competition.LimitRunoff(100);
        AssertThat(claims.Find(c => c.Species == cells[0]).Energy).IsEqual(15.0f);
        AssertThat(claims.Find(c => c.Species == cells[1]).Energy).IsEqual(5.0f);
        AssertThat(claims.Find(c => c.Species == cells[2]).Energy).IsEqual(55.0f);
    }

    [TestCase]
    public void AccessAndProcessingAreDistinctEvenWithoutAnAward()
    {
        var cells = CreateFixture().Species;
        var supply = new ResourceSupply(Compound.Iron, "ironSmallChunk", 100, 1, 1);
        var source = new PopulationAccounting.Source(1, 0, "test", supply);
        var competition = new ResourceCompetition();
        source.RecordAccess(competition.Claims);
        AssertThat(source.Accessible).IsEqual(0.0);
        competition.Claims.Add(new ResourceCompetition.Claim(cells[0], 1, 1, 45, RunoffOnly: true));
        source.RecordAccess(competition.Claims);
        AssertThat(source.Accessible).IsBetween(19.99, 20.01);
        AssertThat(source.Processable).IsBetween(19.99, 20.01);
        competition.Claims.Add(new ResourceCompetition.Claim(cells[1], 1, 1, 30));
        source.RecordAccess(competition.Claims);
        AssertThat(source.Accessible).IsEqual(100.0);
        AssertThat(source.Processable).IsBetween(49.99, 50.01);
        AssertThat(source.Allocated).IsEqual(0.0);
    }

    [TestCase]
    public void RankingNewNichesUsesFiniteScores()
    {
        var pressure = new CountingPressure(501, _ => 1);
        AssertThat(pressure.WeightedComparedScores(0, 0)).IsEqual(0.0f);
        float gain = pressure.WeightedComparedScores(3, 0);
        AssertThat(gain).IsGreater(pressure.WeightedComparedScores(1, 0));
        AssertThat(gain).IsLess(1.0f);
        AssertThat(pressure.WeightedComparedScores(0, 3)).IsEqual(-gain);
        AssertThat(pressure.WeightedComparedScores(3, 2)).IsEqualApprox(0.5849625f, 0.000001f);
    }

    [TestCase]
    public void FitnessDifferencesAreProportionalNearTiesAndSymmetricAcrossScales()
    {
        var pressure = new CountingPressure(502, _ => 1, 1.5f);
        AssertThat(pressure.WeightedComparedScores(1, 1)).IsEqual(0.0f);
        AssertThat(pressure.WeightedComparedScores(MathF.BitIncrement(1), 1)).IsBetween(1e-8f, 1e-6f);
        AssertThat(pressure.WeightedComparedScores(101, 100)).IsBetween(0.021f, 0.022f);
        AssertThat(pressure.WeightedComparedScores(2, 1)).IsEqual(1.5f);
        AssertThat(pressure.WeightedComparedScores(5, 10)).IsEqual(-1.5f);
        float extreme = pressure.WeightedComparedScores(float.MaxValue, float.Epsilon);
        AssertThat(float.IsFinite(extreme)).IsTrue();
        AssertThat(pressure.WeightedComparedScores(float.Epsilon, float.MaxValue)).IsEqual(-extreme);
    }

    [TestCase]
    public void PruningRankingAndInsertionAgreeOnTradeOffs()
    {
        var fixture = CreateFixture(4);
        var parent = fixture.Species[0];
        var uneven = fixture.Species[1];
        var better = fixture.Species[2];
        var tied = fixture.Species[3];
        var cache = new SimulationCache(fixture.Settings);
        var first = new CountingPressure(503, s => s == uneven ? 4 : s == parent ? 1 : 2);
        var second = new CountingPressure(504, s => s == uneven ? 0.3f : s == tied ? 0.5f : 1);
        var sorter = new ModifyExistingSpecies.MutationSorter(fixture.Patch, cache);
        sorter.Setup(parent, new Stack<SelectionPressure>([first, second]), null);

        // 4 * 0.3 beats the parent, but loses to 2 * 1 even with more spare MP.
        AssertThat(sorter.Passes(parent, uneven)).IsTrue();
        AssertThat(sorter.Passes(parent, tied)).IsTrue();
        AssertThat(sorter.Passes(better, uneven)).IsFalse();
        AssertThat(sorter.Compare(new CommonMutationFunctions.Mutant(uneven, 50),
            new CommonMutationFunctions.Mutant(better, 0))).IsGreater(0);

        var root = new Miche(first);
        var leaf = new Miche(second) { Occupant = parent };
        root.AddChild(leaf);
        var memory = new Miche.InsertWorkingMemory();
        AssertThat(root.InsertSpecies(tied, fixture.Patch, null, cache, false, memory)).IsFalse();
        AssertThat(root.InsertSpecies(uneven, fixture.Patch, null, cache, false, memory)).IsTrue();
        AssertThat(root.InsertSpecies(better, fixture.Patch, null, cache, false, memory)).IsTrue();
        AssertThat(leaf.Occupant == better).IsTrue();
    }

    [TestCase]
    public void MissingOrInvalidAccessCannotBeOffsetByOtherAdvantages()
    {
        var fixture = CreateFixture();
        var parent = fixture.Species[0];
        var blocked = fixture.Species[1];
        var cache = new SimulationCache(fixture.Settings);
        var first = new CountingPressure(505, s => s == parent ? 1 : 1000);
        foreach (float score in new[] { 0.0f, -1, float.NaN, float.PositiveInfinity })
        {
            var second = new CountingPressure(506, s => s == blocked ? score : 1);
            var sorter = new ModifyExistingSpecies.MutationSorter(fixture.Patch, cache);
            sorter.Setup(parent, new Stack<SelectionPressure>([first, second]), null);
            AssertThat(sorter.Passes(parent, blocked)).IsFalse();
            AssertThat(sorter.Passes(blocked, parent)).IsTrue();
            var root = new Miche(first);
            root.AddChild(new Miche(second) { Occupant = parent });
            AssertThat(root.InsertSpecies(blocked, fixture.Patch, null, cache, false,
                new Miche.InsertWorkingMemory())).IsFalse();
        }
    }

    [TestCase]
    public void GrazerGrowthRespectsTheWholeGroupAndOneDoubling()
    {
        var cells = CreateFixture().Species;
        var parent = cells[0];
        var prey = cells[1];
        parent.IsBacteria = true;
        prey.IsBacteria = true;
        parent.Morphology = default;
        prey.Morphology = default;
        AssertThat(ModifyExistingSpecies.HuntingVolume(parent, prey)).IsEqual(150);
        prey.ColonySize = 3;
        AssertThat(ModifyExistingSpecies.HuntingVolume(parent, prey)).IsEqual(0);
        parent.Morphology = new MorphologySettings(0, 0, 0, 150);
        AssertThat(ModifyExistingSpecies.HuntingVolume(parent, prey)).IsEqual(450);
    }

    [TestCase]
    public void FoundingChainCanJustClearALocalFeedingThreshold()
    {
        var fixture = CreateFixture();
        var cell = fixture.Species[1];
        var hunter = fixture.Species[2];
        cell.IsBacteria = true;
        hunter.IsBacteria = true;
        hunter.Morphology = new MorphologySettings(0, 0, 0, 400);
        hunter.OnEdited();
        cell.OnEdited();
        var mutation = new GeneralAvoidPredationSelectionPressure.ChangeColonySize();
        var limited = mutation.Propose(cell, 69, fixture.Patch)!;
        AssertThat(limited.Exists(m => ((MicrobeSpecies)m.Species).ColonySize == 4)).IsFalse();
        var offered = mutation.Propose(cell, 70, fixture.Patch)!;
        var chains = offered.FindAll(m => m.Species is MicrobeSpecies { ColonySize: 4, CompactColony: false });
        AssertThat(chains.Count).IsEqual(1);
        AssertThat(chains[0].MP).IsEqual(0.0);
        AssertThat(cell.ColonySize).IsEqual(1);
    }

    [TestCase]
    public void TargetedHunterMustCoverItsCostsAgainstResidentsWithoutSpendingPrey()
    {
        var fixture = CreateFixture();
        var prey = fixture.Species[0];
        var parent = fixture.Species[1];
        var rival = fixture.Species[2];
        var patch = fixture.Patch;
        patch.SpeciesInPatch[prey] = 30000;
        patch.SpeciesInPatch[rival] = 0;
        foreach (var cell in fixture.Species)
        {
            cell.IsBacteria = true;
            cell.Morphology = new MorphologySettings(0, 0, 0, cell == rival ? 100 : 0);
            cell.OnEdited();
        }

        var hunter = parent.Clone(true);
        hunter.Morphology = rival.Morphology;
        hunter.OnAttemptedInAutoEvo(true, false);
        var leaves = new List<Miche> { new(new PredationEffectivenessPressure(prey, 8)) };
        var cache = new SimulationCache(fixture.Settings);
        var competition = new ResourceCompetition();

        // Size alone opens the feeding window, but incidental captures cannot pay for growth.
        AssertThat(competition.HuntingReturn(parent, hunter, prey, patch, leaves, cache, false))
            .IsGreater(0.0).IsLess(1.0);
        SimulationCacheTestFixtures.ConfigureSwimmingGrazer(hunter);
        SimulationCacheTestFixtures.ConfigureSwimmingGrazer(rival);
        hunter.OnAttemptedInAutoEvo(true, false);
        cache.Clear();
        AssertThat(competition.HuntingReturn(parent, hunter, prey, patch, leaves, cache, false)).IsGreater(1.0);
        AssertThat(competition.Opening[parent] + competition.Opening[hunter]).IsEqual(1000L);
        patch.SpeciesInPatch[rival] = 1000000;
        cache.Clear();
        AssertThat(competition.HuntingReturn(parent, hunter, prey, patch, leaves, cache, false)).IsLess(1.0);
        AssertThat(patch.SpeciesInPatch[prey]).IsEqual(30000L);
        AssertThat(patch.SpeciesInPatch[parent]).IsEqual(1000L);
    }

    [TestCase]
    public void HuntersShareOneCatchAndPreyLoseThoseCells()
    {
        var fixture = CreateFixture();
        var prey = fixture.Species[0];
        foreach (var cell in fixture.Species)
        {
            cell.IsBacteria = true;
            cell.Morphology = new MorphologySettings(0, 0, 0, cell == prey ? 0 : 200);
            cell.OnEdited();
        }

        var root = new Miche(new CountingPressure(1200, _ => 1));
        root.AddChild(new Miche(new PredationEffectivenessPressure(prey, 8)));
        root.AddChild(new Miche(new PredationEffectivenessPressure(prey, 8)));
        var results = Simulate(fixture, root, true);
        var patch = fixture.Patch;
        var first = results.GetPatchEnergyResults(fixture.Species[1])[patch].TotalEnergyGathered;
        var second = results.GetPatchEnergyResults(fixture.Species[2])[patch].TotalEnergyGathered;
        AssertThat(first).IsGreater(0.0f).IsEqual(second);
        AssertThat(results.GetPatchEnergyResults(prey)[patch].TotalEnergyGathered).IsEqual(0.0f);

        // A quarter of the uneaten density survives starvation. Duplicate leaves cannot double the catch.
        double killed = 1000 - 4 * results.GetPopulationInPatch(prey, patch);
        AssertThat(killed).IsGreater(0L).IsLessEqual(1000L);
        double captured = killed * ResourceSupply.EnergyPerBiomass * prey.BiomassPerCell;
        AssertThat(Math.Abs(first + second - captured)).IsLess(0.001);
        AssertThat(patch.SpeciesInPatch[prey]).IsEqual(1000L);
    }

    [TestCase]
    public void FounderDefencesAndOpeningReplaceTheOriginalPreyBudget()
    {
        var fixture = CreateFixture();
        var parent = fixture.Species[0];
        var child = fixture.Species[1];
        var hunter = fixture.Species[2];
        foreach (var cell in fixture.Species)
        {
            cell.IsBacteria = true;
            cell.Morphology = new MorphologySettings(0, 0, 0, cell == hunter ? 200 : 0);
            cell.ColonySize = cell == child ? 5 : 1;
            cell.OnEdited();
        }

        var leaves = new List<Miche> { new(new PredationEffectivenessPressure(parent, 8)) };
        var competition = new ResourceCompetition();
        var cache = new SimulationCache(fixture.Settings);
        competition.Opening[parent] = 400;
        competition.Opening[child] = 600;
        competition.Opening[hunter] = 100;
        competition.Prepare(leaves, fixture.Patch, cache, new Dictionary<Species, Species> { { child, parent } });
        AssertThat(competition.Supplies.Count).IsEqual(2);
        AssertThat(competition.Supplies[0].Exposed).IsEqual(400.0);
        AssertThat(competition.Supplies[1].Exposed).IsEqual(600.0);
        foreach (var supply in competition.Supplies)
            competition.Score(leaves[0], supply, fixture.Patch, cache, false);

        AssertThat(competition.Kills[parent]).IsGreater(0L).IsLessEqual(400L);
        AssertThat(competition.Kills[child]).IsEqual(0L);

        // A retry without this prey must ignore both earlier kills and the original patch census.
        competition.Opening.Remove(parent);
        competition.Prepare(leaves, fixture.Patch, cache);
        AssertThat(competition.Kills.Count).IsEqual(0);
        AssertThat(competition.Supplies[0].Available).IsEqual(0.0f);
    }

    [TestCase]
    public void ColonyFormationPreservesCellBiomassAndPredationBudget()
    {
        var fixture = CreateFixture();
        var prey = fixture.Species[1];
        prey.Morphology = new MorphologySettings(80, 0, 0, 100);
        prey.OnEdited();
        var pressure = new PredationEffectivenessPressure(prey, 1);
        float expected = 1000 * prey.BiomassPerCell * 0.24f;
        AssertFloatBits(pressure.GetEnergy(fixture.Patch), expected);
        var cache = new SimulationCache(fixture.Settings);
        var supply = ResourceSupply.Read(pressure, fixture.Patch, cache);
        AssertFloatBits(supply.AccessibleEnergy(fixture.Species[0], fixture.Patch, cache), expected);
        AssertThat(supply.Exposed).IsEqual(1000.0);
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

    [TestCase]
    public void PruningMatchesFullPredationAfterChangingTheHunter()
    {
        var fixture = CreateFixture();
        var hunter = fixture.Species[0];
        var prey = fixture.Species[1];
        var cache = new SimulationCache(fixture.Settings);
        var biome = fixture.Patch.Biome;
        hunter.IsBacteria = true;
        prey.IsBacteria = true;
        prey.OnEdited();
        hunter.OnEdited();
        AssertThat(cache.GetPredationScore(hunter, prey, biome, false)).IsEqual(0.0f);
        hunter.Morphology = new MorphologySettings(0, 0, 0, 100);
        hunter.OnEdited();
        cache.Clear();
        AssertThat(cache.GetPredationScore(hunter, prey, biome, false)).IsGreater(0.0f);
        AssertFloatBits(cache.GetPredationScore(hunter, prey, biome, false),
            cache.GetPredationScore(hunter, prey, biome));

        prey.ColonySize = 3;
        prey.OnEdited();
        cache.Clear();
        AssertThat(cache.GetPredationScore(hunter, prey, biome, false)).IsEqual(0.0f);
        hunter.Organelles.Add(new OrganelleTemplate(SimulationParameters.Instance.GetOrganelleType("pilus"),
            new Hex(1, 0), 0));
        hunter.OnEdited();
        cache.Clear();
        AssertThat(cache.GetPredationScore(hunter, prey, biome, false)).IsEqual(0.0f);
        AssertFloatBits(cache.GetPredationScore(hunter, prey, biome, false),
            cache.GetPredationScore(hunter, prey, biome));
    }

    [TestCase]
    public void MutationDecisionsRespectPrecursorAndPressurePath()
    {
        var fixture = CreateFixture();
        var parent = fixture.Species[0];
        var child = (MicrobeSpecies)parent.Clone();
        var precursor = (MicrobeSpecies)parent.Clone();
        child.OnAttemptedInAutoEvo(true, false);
        precursor.OnAttemptedInAutoEvo(true, false);
        var sorter = new ModifyExistingSpecies.MutationSorter(fixture.Patch, new SimulationCache(fixture.Settings));
        var profile = new PopulationAccounting.MutationProfile(1, 3);
        var path = new Stack<SelectionPressure>();
        path.Push(new CountingPressure(1401, s =>
            ReferenceEquals(s, child) ? 2 : ReferenceEquals(s, precursor) ? 3 : 1));
        sorter.Setup(parent, path, profile);
        AssertThat(sorter.Passes(parent, child)).IsTrue();
        AssertThat(sorter.Passes(precursor, child)).IsFalse();
        AssertThat(sorter.Passes(parent, child)).IsTrue();
        AssertThat(profile.ReusedDecisions).IsEqual(1L);

        var expensive = new CommonMutationFunctions.Mutant(child, 5);
        var cheap = new CommonMutationFunctions.Mutant(child, 10);
        AssertThat(sorter.Compare(expensive, cheap)).IsGreater(0);
        AssertThat(profile.StrengthEvaluations).IsEqual(1L);

        path.Push(new CountingPressure(1402, s => ReferenceEquals(s, child) ? 0 : 1));
        sorter.Setup(parent, path, profile);
        AssertThat(sorter.Passes(parent, child)).IsFalse();
        AssertThat(sorter.Passes(parent, child)).IsFalse();
        AssertThat(profile.ReusedDecisions).IsEqual(2L);
        AssertThat(sorter.Compare(cheap, expensive)).IsLess(0);
        AssertThat(profile.StrengthEvaluations).IsEqual(2L);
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

    private sealed class CountingPressure(int identity, Func<Species, float> score, float weight = 1) :
        SelectionPressure(weight, [])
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
