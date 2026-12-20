using System;
using System.Collections.Generic;
using AutoEvo;
using GdUnit4;
using SharedBase.Archive;
using Xoshiro.PRNG64;
using static GdUnit4.Assertions;

/// <summary>
///   Checks that final miche occupants use the identities selected during species registration.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class RegisterNewSpeciesTests
{
    /// <summary>
    ///   Runs a selected same-stage mutation through population calculation, registration and application, checking
    ///   that the parent keeps its identity while receiving the candidate's population and phenotype. Preserves the
    ///   previous population and recorded energy and cost so applying the mutation cannot overwrite historical results.
    ///   The accepted successor advances one generation only when applied, including in the recorded species snapshot.
    /// </summary>
    [TestCase]
    public void SelectedParentMutationKeepsItsResultIdentityThroughApply()
    {
        var world = CreateWorld();
        var settings = world.WorldSettings;
        var patch = world.Map.CurrentPatch!;
        var parent = CreateParent(world);
        parent.Generation = 7;
        patch.AddSpecies(parent, 100);

        var cache = new SimulationCache(settings);
        var leaf = new Miche(new MutationPressure(1000000)) { Occupant = parent };
        Species? candidate = null;
        double candidatePopulation = 0;
        float recordedEnergy = 0;
        float recordedCost = 0;
        var run = new ControlledRun(world,
            new ActionStep(results => results.AddNewMicheForPatch(patch, leaf)),
            new ModifyExistingSpecies(patch, cache, settings, new XoShiRo256starstar(7233).NextInt64()),
            new ActionStep(results =>
            {
                candidate = leaf.Occupant;
                AssertThat(candidate).IsNotNull().IsNotSame(parent);
                AssertThat(candidate!.ID).IsEqual(parent.ID);
                AssertThat(candidate.Generation).IsEqual(7);
                candidate.ModifiableTolerances.PressureMinimum = 12345;
                AssertThat(results.GetPossibleSpeciesList().Count).IsEqual(1);
                var accepted = results.GetPossibleSpeciesList()[0];
                AssertThat(accepted.Species).IsSame(candidate);
                AssertThat(accepted.ParentSpecies).IsSame(parent);
                candidatePopulation = accepted.InitialPopulationInPatches.Value;
                AssertThat(candidatePopulation > 0).IsTrue();
            }),
            new CalculatePopulation(settings.AutoEvoConfiguration, settings, world.Map, null, true),
            new ActionStep(results =>
            {
                AssertThat(results.GetPopulationInPatch(parent, patch)).IsEqual(0L);
                var accepted = results.GetPossibleSpeciesList()[0];
                AssertThat(accepted.InitialPopulationInPatches.Value < candidatePopulation).IsTrue();
                candidatePopulation = accepted.InitialPopulationInPatches.Value;
                var energy = results.GetPatchEnergyResults(candidate!)[patch];
                var resident = results.GetPatchEnergyResults(parent)[patch];
                AssertThat(energy.TotalEnergyGathered + resident.TotalEnergyGathered).IsEqual(1000000.0f);
                recordedEnergy = energy.TotalEnergyGathered;
                recordedCost = energy.IndividualCost;
            }),
            new RegisterNewSpecies(world, [parent]));

        for (var step = 0; step < 40 && !run.Finished; ++step)
            run.OneStep();

        AssertThat(run.WasSuccessful).IsTrue();
        var final = run.Results!;
        AssertThat(final.GetSpeciesResultForInternalUse(parent).MutatedProperties).IsSame(candidate);
        AssertThat(final.SpeciesHasResults(candidate!)).IsFalse();
        AssertThat(final.GetPopulationInPatch(parent, patch)).IsEqual(candidatePopulation);
        AssertThat(parent.MembraneRigidity).IsEqual(0.0f);
        AssertThat(leaf.Occupant).IsSame(parent);
        AssertThat(final.GetReadOnlyMicheForPatch(patch).Occupant).IsSame(parent);
        AssertThat(parent.Generation).IsEqual(7);
        AssertThat(candidate!.Generation).IsEqual(8);

        run.CalculateAndApplyFinalExternalEffectSizes();
        final.RegisterNewSpeciesForSummary(world);
        final.StorePreviousPopulations(world.Map);
        AssertThat(final.MakeSummary().ToString().Contains(parent.FormattedName)).IsTrue();
        AssertThat(leaf.Occupant).IsSame(world.Species[parent.ID]);
        run.ApplyAllResults(true);

        AssertThat(leaf.Occupant).IsSame(parent);
        AssertThat(parent.Generation).IsEqual(8);
        AssertThat(parent.Tolerances.PressureMinimum).IsEqual(12345.0f);
        AssertThat(final.GetSpeciesRecords()[parent.ID].Species!.Generation).IsEqual(8);
        AssertThat(world.Species[parent.ID]).IsSame(parent);
        AssertThat(patch.GetSpeciesSimulationPopulation(parent)).IsEqual(candidatePopulation);
        AssertThat(parent.MembraneRigidity).IsEqual(((MicrobeSpecies)candidate!).MembraneRigidity);
        AssertThat(final.GetSpeciesResultForInternalUse(parent).MutatedProperties).IsSame(candidate);
        AssertThat(final.GetSpeciesResultForInternalUse(parent).OldPopulationInPatches[patch]).IsEqual(100L);
        var tracked = final.GetPatchEnergyResults(parent)[patch];
        AssertThat(tracked.TotalEnergyGathered).IsEqual(recordedEnergy);
        AssertThat(tracked.IndividualCost).IsEqual(recordedCost);

        // The share credited to the successor uses its own phenotype, even though its ID was inherited.
        var finalCost = MichePopulation.CalculateIndividualCost(parent, patch.Biome, new SimulationCache(settings));
        AssertThat(finalCost).IsEqual(tracked.IndividualCost);
    }

    /// <summary>
    ///   Checks both candidate orders so only the winning reference is rebound to its parent across nested and separate
    ///   patch miches. This protects clones with matching IDs and names, other occupants and read-only snapshots
    ///   from unintended rebinding, while preserving recorded energy and adding the winning population to the parent.
    ///   Both accepted successors receive the next generation without advancing their shared parent at registration.
    /// </summary>
    [TestCase(false)]
    [TestCase(true)]
    public void OnlyFinalSelectedReferenceIsReboundAcrossAllPatches(bool winnerFirst)
    {
        var world = CreateWorld(2);
        var patches = new List<Patch>(world.Map.Patches.Values);
        var firstPatch = patches[0];
        var secondPatch = patches[1];
        var parent = CreateParent(world);
        parent.Generation = 7;
        var selected = (MicrobeSpecies)parent.Clone();
        selected.MembraneRigidity = 0.25f;
        var split = (MicrobeSpecies)parent.Clone();
        var unrelated = world.NewMicrobeSpecies("Test", "unrelated");
        AssertThat(selected).IsNotSame(split);
        AssertThat(selected.ID).IsEqual(split.ID);
        AssertThat(selected.FormattedName).IsEqual(split.FormattedName);

        var pressure = new MutationPressure(1000);
        var root = new Miche(pressure);
        var branch = new Miche(pressure);
        var firstLeaf = new Miche(pressure) { Occupant = selected };
        var secondLeaf = new Miche(pressure) { Occupant = selected };
        var splitLeaf = new Miche(pressure) { Occupant = split };
        var unrelatedLeaf = new Miche(pressure) { Occupant = unrelated };
        var emptyLeaf = new Miche(pressure);
        branch.AddChild(firstLeaf);
        branch.AddChild(secondLeaf);
        root.AddChild(branch);
        root.AddChild(splitLeaf);
        root.AddChild(unrelatedLeaf);
        root.AddChild(emptyLeaf);
        var otherPatchLeaf = new Miche(pressure) { Occupant = selected };
        var results = new RunResults();
        results.AddNewMicheForPatch(firstPatch, root);
        results.AddNewMicheForPatch(secondPatch, otherPatchLeaf);

        // Controlled pre-registration results distinguish reference mapping from population/energy recalculation.
        results.AddPopulationResultForSpecies(parent, firstPatch, 11);
        results.AddPopulationResultForSpecies(parent, secondPatch, 17);
        results.AddTrackedEnergyForSpecies(parent, firstPatch, pressure, 2, 5, 40, 100);
        results.AddTrackedEnergyConsumptionForSpecies(parent, firstPatch, 40, 2);
        if (winnerFirst)
        {
            results.AddPossibleMutation(selected, new KeyValuePair<Patch, double>(secondPatch, 50),
                RunResults.NewSpeciesType.SplitDueToMutation, parent);
        }

        results.AddPossibleMutation(split, new KeyValuePair<Patch, double>(firstPatch, 30),
            RunResults.NewSpeciesType.SplitDueToMutation, parent);
        if (!winnerFirst)
        {
            results.AddPossibleMutation(selected, new KeyValuePair<Patch, double>(secondPatch, 50),
                RunResults.NewSpeciesType.SplitDueToMutation, parent);
        }

        AssertThat(new RegisterNewSpecies(world, [parent, unrelated]).RunStep(results)).IsTrue();

        AssertThat(firstLeaf.Occupant).IsSame(parent);
        AssertThat(secondLeaf.Occupant).IsSame(parent);
        AssertThat(otherPatchLeaf.Occupant).IsSame(parent);
        AssertThat(splitLeaf.Occupant).IsSame(split);
        AssertThat(unrelatedLeaf.Occupant).IsSame(unrelated);
        AssertThat(emptyLeaf.Occupant).IsNull();
        AssertThat(firstLeaf.Pressure).IsSame(pressure);
        AssertThat(branch.Pressure).IsSame(pressure);
        AssertThat(branch.Occupant).IsNull();
        AssertThat(selected.MembraneRigidity).IsEqual(0.25f);
        AssertThat(parent.MembraneRigidity).IsEqual(0.0f);
        AssertThat(results.GetSpeciesResultForInternalUse(parent).MutatedProperties).IsSame(selected);
        AssertThat(results.SpeciesHasResults(selected)).IsFalse();
        AssertThat(results.SpeciesHasResults(split)).IsTrue();
        AssertThat(results.GetSpeciesResultForInternalUse(split).SplitFrom).IsSame(parent);
        AssertThat(results.GetPopulationInPatch(split, firstPatch)).IsEqual(30L);
        AssertThat(results.GetPopulationInPatch(parent, firstPatch)).IsEqual(11L);
        AssertThat(results.GetPopulationInPatch(parent, secondPatch)).IsEqual(67L);
        AssertThat(results.GetPossibleSpeciesList().Count).IsEqual(2);
        AssertThat(parent.Generation).IsEqual(7);
        AssertThat(selected.Generation).IsEqual(8);
        AssertThat(split.Generation).IsEqual(8);

        var tracked = results.GetPatchEnergyResults(parent)[firstPatch];
        AssertThat(tracked.TotalEnergyGathered).IsEqual(40.0f);
        AssertThat(tracked.IndividualCost).IsEqual(2.0f);
        AssertThat(tracked.PerNicheEnergy.Count).IsEqual(1);
        foreach (var niche in tracked.PerNicheEnergy.Values)
        {
            AssertThat(niche.CurrentSpeciesFitness).IsEqual(2.0f);
            AssertThat(niche.TotalFitness).IsEqual(5.0f);
            AssertThat(niche.CurrentSpeciesEnergy).IsEqual(40.0f);
            AssertThat(niche.TotalAvailableEnergy).IsEqual(100.0f);
        }

        // These snapshots deliberately contain the selected candidate, so scanning readonly trees would fail.
        var readonlyLeaves = new List<Miche>();
        results.GetReadOnlyMicheForPatch(firstPatch).GetLeafNodes(readonlyLeaves);
        AssertThat(readonlyLeaves[0].Occupant).IsSame(selected);
        AssertThat(readonlyLeaves[1].Occupant).IsSame(selected);
        AssertThat(readonlyLeaves[2].Occupant).IsSame(split);
        AssertThat(results.GetReadOnlyMicheForPatch(secondPatch).Occupant).IsSame(selected);

        results.RegisterNewSpeciesForSummary(world);
        AssertThat(split.ID == parent.ID).IsFalse();
        AssertThat(splitLeaf.Occupant).IsSame(world.Species[split.ID]);
        AssertThat(firstLeaf.Occupant).IsSame(world.Species[parent.ID]);
    }

    /// <summary>
    ///   Keeps a candidate as a separate split species with its own population when its parent still occupies a miche
    ///   in another patch, preventing a local replacement from being mistaken for extinction of the parent.
    ///   Only the split advances a generation, preserving the unchanged parent's generation.
    /// </summary>
    [TestCase]
    public void ParentSurvivingInAnotherPatchKeepsCandidateAsNewSpecies()
    {
        var world = CreateWorld(2);
        var patches = new List<Patch>(world.Map.Patches.Values);
        var parent = CreateParent(world);
        parent.Generation = 7;
        var candidate = (MicrobeSpecies)parent.Clone();
        var candidateLeaf = new Miche(new MutationPressure(1000)) { Occupant = candidate };
        var survivingLeaf = new Miche(new MutationPressure(1000)) { Occupant = parent };
        var results = new RunResults();
        results.AddNewMicheForPatch(patches[0], candidateLeaf);
        results.AddNewMicheForPatch(patches[1], survivingLeaf);
        results.AddPopulationResultForSpecies(parent, patches[0], 0);
        results.AddPopulationResultForSpecies(parent, patches[1], 100);
        results.AddPossibleMutation(candidate, new KeyValuePair<Patch, double>(patches[0], 50),
            RunResults.NewSpeciesType.SplitDueToMutation, parent);

        AssertThat(new RegisterNewSpecies(world, [parent]).RunStep(results)).IsTrue();

        AssertThat(candidateLeaf.Occupant).IsSame(candidate);
        AssertThat(survivingLeaf.Occupant).IsSame(parent);
        AssertThat(results.GetSpeciesResultForInternalUse(parent).MutatedProperties).IsNull();
        AssertThat(results.SpeciesHasResults(candidate)).IsTrue();
        AssertThat(results.GetSpeciesResultForInternalUse(candidate).SplitFrom).IsSame(parent);
        AssertThat(results.GetPopulationInPatch(parent, patches[1])).IsEqual(100L);
        AssertThat(results.GetPopulationInPatch(candidate, patches[0])).IsEqual(50L);
        AssertThat(parent.Generation).IsEqual(7);
        AssertThat(candidate.Generation).IsEqual(8);
    }

    /// <summary>
    ///   Records the best candidate under its identity with the parent's remaining population when it changes stage,
    ///   while keeping the weaker same-stage candidate separate. This prevents either candidate from being incorrectly
    ///   rebound to the parent or applied as its mutation during registration.
    ///   Crossing a stage boundary still advances just one generation from the original parent, like the other split.
    /// </summary>
    [TestCase]
    public void BestCrossStageCandidateKeepsItsOwnIdentity()
    {
        var world = CreateWorld();
        var patch = world.Map.CurrentPatch!;
        var parent = CreateParent(world);
        parent.Generation = 7;
        parent.IsBacteria = false;
        var candidate = parent.GenerateMulticellularVersion(false, [], [], [], true);
        candidate.OnEdited();
        var sameStage = (MicrobeSpecies)parent.Clone();
        var root = new Miche(new MutationPressure(1000));
        var crossStageLeaf = new Miche(root.Pressure) { Occupant = candidate };
        var sameStageLeaf = new Miche(root.Pressure) { Occupant = sameStage };
        root.AddChild(crossStageLeaf);
        root.AddChild(sameStageLeaf);
        var results = new RunResults();
        results.AddNewMicheForPatch(patch, root);
        results.AddPopulationResultForSpecies(parent, patch, 13);
        results.AddPossibleMutation(sameStage, new KeyValuePair<Patch, double>(patch, 30),
            RunResults.NewSpeciesType.SplitDueToMutation, parent);
        results.AddPossibleMutation(candidate, new KeyValuePair<Patch, double>(patch, 50),
            RunResults.NewSpeciesType.SplitDueToMutation, parent);

        AssertThat(new RegisterNewSpecies(world, [parent]).RunStep(results)).IsTrue();

        AssertThat(crossStageLeaf.Occupant).IsSame(candidate);
        AssertThat(sameStageLeaf.Occupant).IsSame(sameStage);
        AssertThat(results.GetSpeciesResultForInternalUse(parent).MutatedProperties).IsNull();
        AssertThat(results.SpeciesHasResults(candidate)).IsTrue();
        AssertThat(results.SpeciesHasResults(sameStage)).IsTrue();
        AssertThat(results.GetPopulationInPatch(candidate, patch)).IsEqual(63L);
        AssertThat(results.GetPopulationInPatch(parent, patch)).IsEqual(0L);
        AssertThat(results.GetPopulationInPatch(sameStage, patch)).IsEqual(30L);
        AssertThat(parent.Generation).IsEqual(7);
        AssertThat(candidate.Generation).IsEqual(8);
        AssertThat(sameStage.Generation).IsEqual(8);
    }

    /// <summary>
    ///   Applies population results with or without a mutation, keeping an unchanged species at its old generation.
    ///   Skipping mutations also keeps the parent's generation unchanged despite having an accepted successor.
    /// </summary>
    [TestCase(false, 8)]
    [TestCase(true, 7)]
    public void OnlyAppliedMutationsAdvanceExistingSpecies(bool skipMutations, int expectedGeneration)
    {
        var world = CreateWorld();
        var patch = world.Map.CurrentPatch!;
        var parent = CreateParent(world);
        parent.Generation = 7;
        var unchanged = CreateParent(world);
        unchanged.Generation = 11;
        patch.AddSpecies(parent, 100);
        patch.AddSpecies(unchanged, 100);
        var candidate = (Species)parent.Clone();
        var results = new RunResults();
        results.AddPopulationResultForSpecies(parent, patch, 120);
        results.AddPopulationResultForSpecies(unchanged, patch, 80);
        results.AddMutationResultForSpecies(parent, candidate, new KeyValuePair<Patch, double>(patch, 0));
        results.AddMutationResultForSpecies(unchanged, null, new KeyValuePair<Patch, double>(patch, 0));

        results.ApplyResults(world, skipMutations);

        AssertThat(parent.Generation).IsEqual(expectedGeneration);
        AssertThat(unchanged.Generation).IsEqual(11);
        AssertThat(candidate.Generation).IsEqual(8);
    }

    /// <summary>
    ///   Removes a species from the world and patch when its last food source disappears, while retaining
    ///   its previous population in the results and its name in the summary. This keeps historical results from being
    ///   discarded when extinction is applied to the live world.
    /// </summary>
    [TestCase]
    public void ExtinctSpeciesRetainsItsHistoricalResultAfterApply()
    {
        var world = CreateWorld();
        var patch = world.Map.CurrentPatch!;
        var parent = CreateParent(world);

        // A quarter of the last trace falls below the solver resolution.
        patch.AddSpecies(parent, 2e-12);
        var emptyLeaf = new Miche(new MutationPressure(0));
        var run = new ControlledRun(world,
            new ActionStep(results => results.AddNewMicheForPatch(patch, emptyLeaf)),
            new CalculatePopulation(world.WorldSettings.AutoEvoConfiguration, world.WorldSettings, world.Map),
            new RegisterNewSpecies(world, [parent]));
        for (var step = 0; step < 40 && !run.Finished; ++step)
            run.OneStep();
        AssertThat(run.WasSuccessful).IsTrue();
        var results = run.Results!;
        AssertThat(results.GetPossibleSpeciesList()).IsEmpty();
        AssertThat(results.GetPopulationInPatch(parent, patch)).IsEqual(0L);
        run.CalculateAndApplyFinalExternalEffectSizes();
        results.RegisterNewSpeciesForSummary(world);
        results.StorePreviousPopulations(world.Map);
        run.ApplyAllResults(true);

        AssertThat(emptyLeaf.Occupant).IsNull();
        AssertThat(world.Species.ContainsKey(parent.ID)).IsFalse();
        AssertThat(patch.SpeciesInPatch.ContainsKey(parent)).IsFalse();
        AssertThat(results.SpeciesHasResults(parent)).IsTrue();
        AssertThat(results.GetSpeciesResultForInternalUse(parent).OldPopulationInPatches[patch]).IsEqual(2e-12);
        AssertThat(results.MakeSummary().ToString().Contains(parent.FormattedName)).IsTrue();
    }

#if DEBUG

    /// <summary>
    ///   Rejects unregistered miche occupants even when they have no result and their ID does not collide with a
    ///   result key. Matching IDs must resolve to the same object registered in the world.
    /// </summary>
    [TestCase(true, true)]
    [TestCase(true, false)]
    [TestCase(false, false)]
    public void ApplyRejectsUnregisteredMicheOccupant(bool matchingID, bool parentHasResults)
    {
        var world = CreateWorld();
        var patch = world.Map.CurrentPatch!;
        var parent = CreateParent(world);
        patch.AddSpecies(parent, 100);
        var occupant = matchingID ? (Species)parent.Clone() : new MicrobeSpecies(uint.MaxValue, "Test", "unregistered");
        var results = new RunResults();
        results.AddNewMicheForPatch(patch, new Miche(new MutationPressure(1000)) { Occupant = occupant });
        if (parentHasResults)
            results.AddPopulationResultForSpecies(parent, patch, 100);

        AssertThat(results.SpeciesHasResults(occupant)).IsFalse();
        AssertThrown(() => results.ApplyResults(world, false)).IsInstanceOf<InvalidOperationException>();
    }

    /// <summary>
    ///   Allows a registered species to occupy multiple patch miches and also have results without treating repeated
    ///   references as duplicate IDs. Registered occupants do not need their own result keys.
    /// </summary>
    [TestCase]
    public void ApplyAllowsRepeatedRegisteredMicheOccupants()
    {
        var world = CreateWorld(2);
        var parent = CreateParent(world);
        var results = new RunResults();
        foreach (var patch in world.Map.Patches.Values)
        {
            patch.AddSpecies(parent, 100);
            var root = new Miche(new MutationPressure(1000));
            root.AddChild(new Miche(root.Pressure) { Occupant = parent });
            root.AddChild(new Miche(root.Pressure) { Occupant = world.PlayerSpecies });
            results.AddNewMicheForPatch(patch, root);
            results.AddPopulationResultForSpecies(parent, patch, 100);
        }

        results.ApplyResults(world, false);
        AssertThat(results.SpeciesHasResults(world.PlayerSpecies)).IsFalse();
    }
#endif

    [TestCase(0)]
    [TestCase(5)]
    [TestCase(50)]
    public void FractionalMigrationDebitsDensityAndPreservesASparseDonor(int survivors)
    {
        var world = CreateWorld(2);
        var patches = new List<Patch>(world.Map.Patches.Values);
        var from = patches[0];
        var to = patches[1];
        var parent = CreateParent(world);
        from.AddSpecies(parent, 0.1);
        var results = new RunResults();
        results.AddPopulationResultForSpecies(parent, from, survivors * 0.02);
        results.AddMigrationResultForSpecies(parent, new SpeciesMigration(from, to, 0.01) { DepartureLimit = 0.01 });
        results.LimitMigrations();
        var prediction = results.GetSpeciesPopulationsByPatch(parent, true);
        results.ApplyResults(world, false);

        double sent = survivors > 0 ? 0.01 : 0;
        AssertThat(Math.Abs(from.GetSpeciesDensity(parent) - (survivors * 0.02 - sent))).IsLess(1e-12);
        AssertThat(Math.Abs(to.GetSpeciesDensity(parent) -
            sent * HabitatWater.Delivery(from.BiomeType, to.BiomeType))).IsLess(1e-12);
        AssertThat(prediction.GetValueOrDefault(from)).IsEqual(from.GetSpeciesSimulationPopulation(parent));
        AssertThat(prediction.GetValueOrDefault(to)).IsEqual(to.GetSpeciesSimulationPopulation(parent));
    }

    /// <summary>
    ///   Seed 101 had a 6073 request against 4847 survivors and a separate 34 request against zero.
    /// </summary>
    [TestCase(4847, 6073)]
    [TestCase(0, 34)]
    [TestCase(90, 30)]
    public void TransferCannotExceedSurvivors(int survivors, int requested)
    {
        var world = CreateWorld(2);
        var patches = new List<Patch>(world.Map.Patches.Values);
        var parent = CreateParent(world);
        patches[0].AddSpecies(parent, 17207);
        var results = new RunResults();
        results.AddPopulationResultForSpecies(parent, patches[0], survivors);
        results.AddMigrationResultForSpecies(parent, new SpeciesMigration(patches[0], patches[1], requested));
        results.LimitMigrations();
        results.ApplyResults(world, false);

        long moved = Math.Min(survivors, requested);
        AssertThat(patches[0].GetSpeciesSimulationPopulation(parent)).IsEqual(survivors - moved);
        double received = moved * HabitatWater.Delivery(patches[0].BiomeType, patches[1].BiomeType);
        AssertThat(patches[1].GetSpeciesSimulationPopulation(parent)).IsEqual(received);
        AssertThat(world.Map.GetSpeciesGlobalSimulationPopulation(parent))
            .IsEqual((survivors - moved + received) / world.Map.Patches.Count);
    }

    /// <summary>
    ///   A parent and two founders with identical scores share three budgets despite matching IDs.
    /// </summary>
    [TestCase]
    public void SiblingsAndParentShareEverySource()
    {
        var world = CreateWorld();
        var patch = world.Map.CurrentPatch!;
        var settings = world.WorldSettings;
        var parent = CreateParent(world);
        patch.AddSpecies(parent, 100);
        var root = new Miche(new MutationPressure(0));
        var results = new RunResults { Accounting = new PopulationAccounting() };
        foreach (var species in new[] { parent, (Species)parent.Clone(), (Species)parent.Clone() })
        {
            root.AddChild(new Miche(new MutationPressure(3000)) { Occupant = species });
            if (species != parent)
            {
                results.AddPossibleMutation(species, new KeyValuePair<Patch, double>(patch, 100000),
                    RunResults.NewSpeciesType.SplitDueToMutation, parent);
            }
        }

        results.AddNewMicheForPatch(patch, root);
        new CalculatePopulation(settings.AutoEvoConfiguration, settings, world.Map, null, true).RunStep(results);
        new RegisterNewSpecies(world, [parent]).RunStep(results);
        AssertThat(results.Accounting.Sources.Count).IsEqual(3);
        foreach (var source in results.Accounting.Sources)
            AssertThat(source.Allocated).IsEqual(source.Available);

        double initial = 0;
        foreach (var outcome in results.Accounting.Results)
        {
            var species = outcome.Species;
            var energy = results.GetPatchEnergyResults(species)[patch];

            // Identical phenotypes share in proportion to actual founding cells, regardless of
            // the admission estimates. Splitting the parent cannot amplify its combined claim.
            var density = outcome.FoundingDensity!.Value;
            AssertThat(energy.TotalEnergyGathered).IsEqual((float)(90 * density));
            AssertThat(outcome.Capacity).IsEqual(energy.UnadjustedPopulation);
            if (species == parent)
            {
                AssertThat(outcome.Opening).IsEqual(75L);
            }
            else
            {
                AssertThat(density).IsEqual(12.5);
            }

            initial += density;
            AssertThat(results.GetPopulationInPatch(species, patch))
                .IsEqual(PopulationDynamics.Advance(outcome.Opening, outcome.Capacity));
        }

        AssertThat(initial).IsEqual(100.0);
    }

    [TestCase(1, false, 0.25)]
    [TestCase(9, false, 2.25)]
    [TestCase(10, false, 2.5)]
    [TestCase(16, false, 4.0)]
    [TestCase(16, true, 4.0)]
    [TestCase(24, true, 6.0)]
    public void WildSplitsConserveConcentrationAndPlayerRetainsChoice(int opening, bool player, double expected)
    {
        var world = CreateWorld();
        var patch = world.Map.CurrentPatch!;
        var parent = player ? (MicrobeSpecies)world.PlayerSpecies : CreateParent(world);
        patch.AddSpecies(parent, opening);
        var settings = world.WorldSettings;
        var root = new Miche(new MutationPressure(0));
        var child = parent.Clone(true);
        var results = new RunResults { Accounting = new PopulationAccounting() };
        root.AddChild(new Miche(new MutationPressure(3000)) { Occupant = parent });
        root.AddChild(new Miche(new MutationPressure(3000)));
        results.AddNewMicheForPatch(patch, root);
        root.Children[1].Occupant = child;
        results.AddPossibleMutation(child, new KeyValuePair<Patch, double>(patch, 1000),
            RunResults.NewSpeciesType.FillNiche, parent);
        new CalculatePopulation(settings.AutoEvoConfiguration, settings, world.Map).RunStep(results);

        double donated = 0;
        double retained = 0;
        foreach (var outcome in results.Accounting.Results)
        {
            if (outcome.Species == child)
            {
                donated += outcome.FoundingDensity ?? outcome.Opening;
            }
            else
            {
                retained += outcome.FoundingDensity ?? outcome.Opening;
            }
        }

        AssertThat(donated).IsEqual(expected);
        AssertThat(donated + retained).IsEqual((double)opening);
    }

    [TestCase(0.125)]
    [TestCase(0.000125)]
    public void DiluteLineagesCompeteAtTheirOwnConcentration(double density)
    {
        Check(false, false);
        Check(true, false);
        Check(true, true);

        void Check(bool funded, bool replace)
        {
            var world = CreateWorld();
            var patch = world.Map.CurrentPatch!;
            var settings = world.WorldSettings;
            var parent = CreateParent(world);
            patch.AddSpecies(parent, density);
            var candidate = parent.Clone(true);
            float cost = MichePopulation.CalculateIndividualCost(candidate, patch.Biome, new SimulationCache(settings));
            var tree = new Miche(new MutationPressure(0));
            var retained = new Miche(new MutationPressure(0)) { Occupant = parent };
            var won = new Miche(new MutationPressure(cost * (funded ? 2 : 0.5f), replace ? parent : null));
            tree.AddChild(retained);
            tree.AddChild(won);
            var results = new RunResults { Accounting = new PopulationAccounting() };
            results.AddNewMicheForPatch(patch, tree);
            won.Occupant = candidate;
            results.AddPossibleMutation(candidate, new KeyValuePair<Patch, double>(patch, 1),
                RunResults.NewSpeciesType.FillNiche, parent);
            new CalculatePopulation(settings.AutoEvoConfiguration, settings, world.Map).RunStep(results);

            AssertThat(results.Accounting.Sources.Count).IsEqual(2);
            AssertThat(results.Accounting.Rejections.Count).IsEqual(funded ? 0 : 1);
            AssertThat(patch.GetSpeciesDensity(parent)).IsEqual(density);
            if (!funded)
            {
                AssertThat(results.GetPossibleSpeciesList()).IsEmpty();
                AssertThat(won.Occupant).IsNull();
                AssertThat(results.Accounting.Results[0].Opening).IsEqual(density);
                return;
            }

            var child = results.Accounting.Results.Find(r => r.Species == candidate);
            var donor = results.Accounting.Results.Find(r => r.Species == parent);
            AssertThat(child.FoundingDensity!.Value).IsEqual(replace ? density : density / 4);
            AssertThat(child.FoundingDensity.Value + donor.FoundingDensity!.Value).IsEqual(density);
            AssertThat(child.Population).IsGreater(0L);
            AssertThat(donor.Population > 0).IsEqual(!replace);
            AssertThat(child.Energy / child.Cost).IsLess(1.0f);
            new RegisterNewSpecies(world, [parent]).RunStep(results);
            if (replace)
            {
                AssertThat(won.Occupant).IsSame(parent);
                AssertThat(results.GetSpeciesResultForInternalUse(parent).MutatedProperties).IsSame(candidate);
            }
            else
            {
                AssertThat(won.Occupant).IsSame(candidate);
                AssertThat(results.GetPopulationInPatch(candidate, patch)).IsGreater(0L);
            }
        }
    }

    [TestCase(0.125)]
    [TestCase(6.0)]
    public void FoundingCompetitionUsesResidentConcentrationForIntakeAndPrey(double density)
    {
        var world = CreateWorld();
        var patch = world.Map.CurrentPatch!;
        var parent = CreateParent(world);
        var rival = CreateParent(world);
        patch.AddSpecies(parent, 6);
        patch.AddSpecies(rival, density);
        var cache = new SimulationCache(world.WorldSettings);
        var child = parent.Clone(true);
        var competition = new ResourceCompetition();
        competition.Opening.Add(parent, 4.5);
        competition.Opening.Add(child, 1.5);
        competition.Opening.Add(rival, density);
        var food = new Miche(new MutationPressure(100));
        var prey = new Miche(new PredationEffectivenessPressure(rival, 8));
        competition.Prepare([food, prey], patch, cache);
        competition.Score(food, competition.Supplies[0], patch, cache, true);
        var claim = competition.Claims.Find(c => c.Species == rival);
        AssertThat(claim.Limit).IsEqual(100 * density);
        AssertThat(competition.Supplies[1].Exposed).IsEqual(density / 4);
        AssertThat(patch.GetSpeciesSimulationPopulation(rival)).IsEqual(density);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void RareVariantCompetesWithoutTakingTheResidentNiche(bool abundant)
    {
        var world = CreateWorld();
        var settings = world.WorldSettings;
        var patch = world.Map.CurrentPatch!;
        var parent = CreateParent(world);
        patch.AddSpecies(parent, 100);
        var candidate = parent.Clone(true);
        var tree = new Miche(new MutationPressure(abundant ? 100000 : 10)) { Occupant = parent };
        var results = new RunResults { Accounting = new PopulationAccounting() };
        results.AddNewMicheForPatch(patch, tree);
        results.AddPossibleMutation(candidate, new KeyValuePair<Patch, double>(patch, 50),
            RunResults.NewSpeciesType.FillNiche, parent, true);
        new CalculatePopulation(settings.AutoEvoConfiguration, settings, world.Map).RunStep(results);

        AssertThat(tree.Occupant).IsSame(parent);
        AssertThat(results.Accounting.Sources.Count).IsEqual(1);
        AssertThat(results.Accounting.Sources[0].Awards.Count).IsEqual(abundant ? 2 : 1);
        AssertThat(results.Accounting.Rejections.Count).IsEqual(abundant ? 0 : 1);
        AssertThat(results.GetPossibleSpeciesList().Count).IsEqual(abundant ? 1 : 0);
        foreach (var row in results.Accounting.Results)
        {
            if (row.Species == parent)
            {
                AssertThat(row.Opening).IsEqual(abundant ? 99L : 100L);
            }
            else
            {
                AssertThat(row.Species).IsSame(candidate);
                AssertThat(row.FoundingDensity!.Value).IsEqual(1.0);
                AssertThat(row.Opening).IsEqual(1.0);
                AssertThat(row.HoldsNiche).IsFalse();
                AssertThat(row.Capacity).IsGreater(5L);
            }
        }
    }

    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, true)]
    public void FailedWinnerCanFreeOneOriginalAlternative(bool survivingSibling, bool abundant)
    {
        var world = CreateWorld();
        var patch = world.Map.CurrentPatch!;
        var parent = CreateParent(world);
        patch.AddSpecies(parent, 100);
        var failed = parent.Clone(true);
        var sibling = parent.Clone(true);
        var alternative = parent.Clone(true);
        var settings = world.WorldSettings;
        var root = new Miche(new MutationPressure(0));
        var restored = new Miche(new MutationPressure(abundant ? 30000 : 1, failed)) { Occupant = parent };
        var other = new Miche(new MutationPressure(0));
        root.AddChild(restored);
        root.AddChild(other);
        var results = new RunResults { Accounting = new PopulationAccounting() };
        results.AddNewMicheForPatch(patch, root);

        restored.Occupant = failed;
        var estimate = new KeyValuePair<Patch, double>(patch, 1000);
        results.AddPossibleMutation(failed, estimate, RunResults.NewSpeciesType.FillNiche, parent);
        if (survivingSibling)
        {
            other.Occupant = sibling;
            results.AddPossibleMutation(sibling, estimate, RunResults.NewSpeciesType.FillNiche, parent);
        }

        foreach (var cell in new[] { alternative, parent.Clone(true) })
        {
            results.DeferFounder(patch.ID, new RunResults.FounderAlternative(parent, cell,
                RunResults.NewSpeciesType.FillNiche, new Random(1), null));
        }

        new CalculatePopulation(settings.AutoEvoConfiguration, settings, world.Map, null, true).RunStep(results);
        AssertThat(restored.Occupant).IsSame(parent);
        AssertThat(results.TakeFounderAlternatives(patch.ID)).IsNull();
        AssertThat(results.Accounting.Rejections.Count).IsEqual(1);
        AssertThat(results.Accounting.Sources.Count).IsEqual(2);
        AssertThat(results.SpeciesHasResults(failed)).IsFalse();
        AssertThat(results.GetPossibleSpeciesList().Count).IsEqual(abundant ? 1 : 0);
        AssertThat(results.Accounting.FounderRechecks.Count).IsEqual(survivingSibling ? 0 : abundant ? 1 : 2);
        if (!abundant)
        {
            AssertThat(results.Accounting.Results[0].Opening).IsEqual(100.0);
            return;
        }

        var admitted = results.GetPossibleSpeciesList()[0];
        AssertThat(admitted.Species).IsSame(survivingSibling ? sibling : alternative);
        AssertThat(admitted.Minority).IsEqual(!survivingSibling);
        var donor = results.Accounting.Results.Find(r => r.Species == parent);
        var child = results.Accounting.Results.Find(r => r.Species == admitted.Species);
        AssertThat(child.Opening).IsEqual(survivingSibling ? 25.0 : 1.0);
        AssertThat(child.Opening + donor.Opening).IsEqual(100.0);
        AssertThat(child.Capacity).IsGreater(child.Opening);
    }

    [TestCase]
    public void FailedFounderRestoresLoneResidentAndRemovesTrialAwards()
    {
        var world = CreateWorld();
        var settings = world.WorldSettings;
        var patch = world.Map.CurrentPatch!;
        var parent = CreateParent(world);
        patch.AddSpecies(parent, 100);
        var cost = MichePopulation.CalculateIndividualCost(parent, patch.Biome, new SimulationCache(settings));

        // The displaced parent has no opening cells to compete with its successor.
        var leaf = new Miche(new MutationPressure(cost * 5.5f)) { Occupant = parent };
        var results = new RunResults { Accounting = new PopulationAccounting() };
        results.AddNewMicheForPatch(patch, leaf);
        var candidate = (Species)parent.Clone();
        leaf.Occupant = candidate;
        results.AddPossibleMutation(candidate, new KeyValuePair<Patch, double>(patch, 8),
            RunResults.NewSpeciesType.SplitDueToMutation, parent);

        new CalculatePopulation(settings.AutoEvoConfiguration, settings, world.Map, null, true).RunStep(results);
        AssertThat(results.GetPossibleSpeciesList()).IsEmpty();
        AssertThat(results.SpeciesHasResults(candidate)).IsFalse();
        AssertThat(leaf.Occupant).IsSame(parent);
        AssertThat(results.Accounting.Results[0].Opening).IsEqual(100L);
        AssertThat(results.Accounting.Results[0].Capacity).IsBetween(5.49999, 5.50001);
        AssertThat(results.GetPopulationInPatch(parent, patch)).IsBetween(29.12499, 29.12501);
        AssertThat(results.Accounting.Sources.Count).IsEqual(1);
        AssertThat(results.Accounting.Rejections.Count).IsEqual(1);
    }

    [TestCase]
    public void InheritanceKeepsDeparturesWithTheirSourcePopulation()
    {
        var world = CreateWorld(3);
        var patches = new List<Patch>(world.Map.Patches.Values);
        var parent = CreateParent(world);
        var child = (Species)parent.Clone();
        var results = new RunResults();
        results.AddPopulationResultForSpecies(parent, patches[0], 10);
        results.AddPopulationResultForSpecies(parent, patches[1], 20);
        results.AddMigrationResultForSpecies(parent, new SpeciesMigration(patches[0], patches[2], 8));
        results.AddMigrationResultForSpecies(parent, new SpeciesMigration(patches[1], patches[2], 12));
        results.AddNewSpecies(child, new KeyValuePair<Patch, double>(patches[0], 15),
            RunResults.NewSpeciesType.SplitDueToMutation, parent, true);
        results.LimitMigrations();
        AssertThat(results.GetPopulationInPatch(parent, patches[0])).IsEqual(0L);
        AssertThat(results.GetPopulationInPatch(child, patches[0])).IsEqual(25L);
        AssertThat(results.GetSpeciesResultForInternalUse(child).SpreadToPatches.Count).IsEqual(1);
        AssertThat(results.GetSpeciesResultForInternalUse(parent).SpreadToPatches.Count).IsEqual(1);
        AssertThat(results.GetSpeciesResultForInternalUse(parent).SpreadToPatches[0].Population).IsEqual(12L);
    }

    [TestCase]
    public void SmallParentCanFundBothSupportedSiblings()
    {
        var world = CreateWorld();
        var settings = world.WorldSettings;
        var patch = world.Map.CurrentPatch!;
        var parent = CreateParent(world);
        patch.AddSpecies(parent, 20);
        var root = new Miche(new MutationPressure(0));
        root.AddChild(new Miche(new MutationPressure(3000)) { Occupant = parent });
        var first = new Miche(new MutationPressure(3000));
        var second = new Miche(new MutationPressure(3000));
        root.AddChild(first);
        root.AddChild(second);
        var results = new RunResults { Accounting = new PopulationAccounting() };
        results.AddNewMicheForPatch(patch, root);
        foreach (var leaf in new[] { first, second })
        {
            leaf.Occupant = (Species)parent.Clone();
            results.AddPossibleMutation(leaf.Occupant, new KeyValuePair<Patch, double>(patch, 1000),
                RunResults.NewSpeciesType.SplitDueToMutation, parent);
        }

        new CalculatePopulation(settings.AutoEvoConfiguration, settings, world.Map, null, true).RunStep(results);
        AssertThat(results.GetPossibleSpeciesList().Count).IsEqual(2);
        AssertThat(second.Occupant).IsNotNull();
        AssertThat(results.Accounting.Rejections.Count).IsEqual(0);
        AssertThat(results.Accounting.Sources.Count).IsEqual(3);
        AssertThat(results.Accounting.Results.Count).IsEqual(3);
        foreach (var outcome in results.Accounting.Results)
            AssertThat(outcome.FoundingDensity!.Value).IsEqual(outcome.Parent.HasValue ? 2.5 : 15.0);
    }

    [TestCase]
    public void UnusableSourceLeavesDecliningPopulationAcrossSteps()
    {
        var world = CreateWorld();
        var patch = world.Map.CurrentPatch!;
        var parent = CreateParent(world);
        patch.AddSpecies(parent, 100);
        var settings = world.WorldSettings;
        var config = new SimulationConfiguration(settings.AutoEvoConfiguration, world.Map, settings, 3);
        config.Results.AddNewMicheForPatch(patch, new Miche(new MutationPressure(0)));
        MichePopulation.Simulate(config, null, new Random(1));
        AssertThat(config.Results.GetPopulationInPatch(parent, patch)).IsEqual(100.0 / 64);
        AssertThat(patch.GetSpeciesSimulationPopulation(parent)).IsEqual(100L);
    }

    private static MicrobeSpecies CreateParent(GameWorld world)
    {
        var parent = world.NewMicrobeSpecies("Test", "parent");
        parent.ApplyMutation(world.PlayerSpecies);
        parent.MembraneRigidity = 0;
        parent.OnEdited();
        return parent;
    }

    private static GameWorld CreateWorld(int patchCount = 1)
    {
        var settings = new WorldGenerationSettings
        {
            Seed = 7233,
            WorldSize = WorldGenerationSettings.WorldSizeEnum.Small,
            AutoEvoConfiguration = new AutoEvoConfiguration { MutationsPerSpecies = 1, StrictNicheCompetition = false },
        };
        var world = new GameWorld(settings);
        var patch = world.Map.CurrentPatch!;
        var patches = new List<Patch> { patch };
        foreach (var otherPatch in world.Map.Patches.Values)
        {
            if (patches.Count >= patchCount)
                break;

            if (otherPatch != patch)
                patches.Add(otherPatch);
        }

        AssertThat(patches.Count).IsEqual(patchCount);
        world.Map.Patches.Clear();
        foreach (var selected in patches)
        {
            world.Map.Patches.Add(selected.ID, selected);
            selected.SpeciesInPatch.Clear();
        }

        return world;
    }

    private sealed class ControlledRun(GameWorld world, params IRunStep[] steps)
        : AutoEvoRun(world, world.AutoEvoGlobalCache)
    {
        protected override void GatherInfo(Queue<IRunStep> destination, long seed)
        {
            foreach (var step in steps)
                destination.Enqueue(step);
        }
    }

    private sealed class ActionStep(Action<RunResults> action) : IRunStep
    {
        public int TotalSteps => 1;
        public bool CanRunConcurrently => false;

        public bool RunStep(RunResults results)
        {
            action(results);
            return true;
        }
    }

    private sealed class MutationPressure(float energy, Species? excluded = null) :
        SelectionPressure(1, [new CostlyMutation()])
    {
        public override ushort CurrentArchiveVersion => 1;
        public override ArchiveObjectType ArchiveObjectType => (ArchiveObjectType)ThriveArchiveObjectType.RootPressure;
        public override LocalizedString Name => new("TEST_MUTATION_ENERGY");

        public override float Score(Species species, Patch patch, SimulationCache cache)
        {
            if (ReferenceEquals(species, excluded))
                return 0;

            return ((MicrobeSpecies)species).MembraneRigidity > 0 ? 2 : 1;
        }

        public override float GetEnergy(Patch patch)
        {
            return energy;
        }
    }

    private sealed class CostlyMutation : IMutationStrategy<Species>
    {
        public bool Repeatable => false;

        public List<CommonMutationFunctions.Mutant>? MutationsOf(Species baseSpecies, double mp, bool lawk,
            Random random, BiomeConditions biomeToConsider, SimulationCache cache)
        {
            if (((MicrobeSpecies)baseSpecies).MembraneRigidity > 0)
                return null;

            var mutant = (MicrobeSpecies)baseSpecies.Clone();
            mutant.MembraneRigidity = 0.1f;
            for (var i = 1; i <= 20; ++i)
            {
                mutant.Organelles.Add(new OrganelleTemplate(SimulationParameters.Instance.GetOrganelleType("cytoplasm"),
                    new Hex(i * 4, 0), 0));
            }

            return [new CommonMutationFunctions.Mutant(mutant, mp)];
        }
    }
}
