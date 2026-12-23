using System;
using System.Collections.Generic;
using System.Linq;
using AutoEvo;
using GdUnit4;
using static GdUnit4.Assertions;
using Source = AutoEvo.EcologicalNiche.Source;

/// <summary>
///   Reconcile the resource shares and founding decisions with the actual cell and patch definitions.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class CladeFluxTests
{
    [TestCase]
    public void AncestralHydrogenBudgetPaysUpkeepAndTurnoverOnce()
    {
        var world = Vent();
        var patch = world.Map.CurrentPatch!;
        var cell = (MicrobeSpecies)world.PlayerSpecies;
        var community = Community(world);
        community.Add(cell, cell, 100);
        var budget = community.Cells.Single();
        var route = budget.Routes.Single(r => r.Source == Compound.Hydrogen);
        AssertThat(budget.Fitness).IsGreater(0.0);
        AssertThat(route.Need).IsBetween(0.00099, 0.00101);
        AssertThat(budget.Phosphorus).IsBetween(8.20e-6, 8.21e-6);
        double before = HydrogenCycle.Stock(patch);
        var result = Predict(world);
        AssertThat(result.GetPopulationInPatch(cell, patch)).IsBetween(100.0, 104.0);
        AssertThat(HydrogenCycle.Stock(patch)).IsEqual(before);
        world.OnTimePassed(1, result);
        var debit = result.ResourceUse.HydrogenBalances!.Single(r => r.Patch == patch.ID);
        AssertThat(Math.Abs(debit.Used - route.Need * result.GetPopulationInPatch(cell, patch))).IsLess(1e-10);
    }

    [TestCase]
    public void RareAndCommonCladesSharePhosphorusRegardlessOfOpeningCounts()
    {
        var world = Vent();
        var community = Community(world);
        var common = (MicrobeSpecies)world.PlayerSpecies;
        var rare = world.NewMicrobeSpecies("Test", "rare");
        rare.ApplyMutation(common);
        rare.OnEdited();
        community.Add(common, common, 100);
        community.Add(rare, rare, 0.000001);
        var first = community.Cells[0];
        var second = community.Cells[1];
        community.Supply[Compound.Phosphates] = 10 * first.Phosphorus;
        community.Allocate();
        AssertThat(second.Capacity).IsGreater(0.0);
        AssertThat(Math.Abs(first.Capacity + second.Capacity - 10)).IsLess(1e-8);
        AssertThat(Math.Abs(first.Capacity / second.Capacity - first.Fitness / second.Fitness)).IsLess(1e-8);
    }

    [TestCase]
    public void IndependentEnergyRoutesSumBeforeTheSingleNutrientCeiling()
    {
        var world = Vent();
        var cell = (MicrobeSpecies)world.PlayerSpecies;
        var community = Community(world);
        community.Add(cell, cell, 1);
        var budget = community.Cells.Single();
        var route = budget.Routes.Single(r => r.Source == Compound.Hydrogen);

        // Isolate the allocation algebra from the expression search. Two identical enzymes
        // draw one hydrogen pool, alongside a separate sulfide route.
        budget.Routes.Add(route);
        budget.Routes.Add(new CladeBudget.Route(Compound.Hydrogensulfide, Compound.Hydrogensulfide, 0.001, 1));
        community.Supply[Compound.Hydrogen] = route.Need * 99;
        community.Supply[Compound.Hydrogensulfide] = 0.003;
        community.Supply[Compound.Phosphates] = 10 * budget.Phosphorus;
        community.Allocate();
        AssertThat(Math.Abs(budget.Primary - 102)).IsLess(1e-8);
        AssertThat(Math.Abs(budget.Capacity - 10)).IsLess(1e-8);
    }

    [TestCase]
    public void GlucoseDilutesMembershipAndThreeRolesCanEachCountInFull()
    {
        var world = Vent();
        var cell = (MicrobeSpecies)world.PlayerSpecies;
        var niches = CladeRules.For(world)!.Niches;
        var diet = new Dictionary<Source, double>
        {
            [Source.Acetogenesis] = 30,
            [Source.DissolvedOrganics] = 30,
            [Source.ParticulateOrganics] = 30,
            [Source.Glucose] = 10,
        };

        var matches = niches.Where(n => n.Value.Criteria.Matches(cell, diet, diet.Values.Sum())).ToArray();
        AssertThat(matches.Length).IsEqual(3);
        AssertThat(matches.All(n => n.Key is "acetogen" or "dissolvedOrganicConsumer" or
            "particulateOrganicConsumer")).IsTrue();
        diet[Source.Glucose] += 0.001;
        AssertThat(niches.Any(n => n.Value.Criteria.Matches(cell, diet, diet.Values.Sum()))).IsFalse();
        AssertThat(niches.Any(n => n.Value.Criteria.Matches(cell, new Dictionary<Source, double>
            { [Source.Glucose] = 1 }, 1))).IsFalse();
    }

    [TestCase]
    public void CombinedSourcesAndIndependentRequirementsMustBothMatch()
    {
        var cell = (MicrobeSpecies)Vent().PlayerSpecies;
        var criteria = new EcologicalNiche.Conditions
        {
            EnergyShares =
            [
                new() { Sources = [Source.DissolvedOrganics, Source.ParticulateOrganics], Minimum = 0.3 },
                new() { Sources = [Source.Prey], Minimum = 0.3, Maximum = 0.6 },
            ],
            Forms = [cell.Morphology.Form],
            RequiredSystems = [cell.Organelles.First().Definition.InternalName],
        };
        var energy = new Dictionary<Source, double>
        {
            [Source.DissolvedOrganics] = 1,
            [Source.ParticulateOrganics] = 2,
            [Source.Prey] = 6,
            [Source.Other] = 1,
        };

        AssertThat(criteria.Valid()).IsTrue();
        AssertThat(criteria.Matches(cell, energy, 10)).IsTrue();
        energy[Source.Prey] = 7;
        energy[Source.Other] = 0;
        AssertThat(criteria.Matches(cell, energy, 10)).IsFalse();
        AssertThat(new EcologicalNiche.EnergyShare
            { Sources = [Source.Prey, Source.Prey], Minimum = 0.3 }.Valid()).IsFalse();
        AssertThat(new EcologicalNiche.EnergyShare { Sources = [Source.Prey], Minimum = 1.1 }.Valid()).IsFalse();
    }

    [TestCase]
    public void MinorOrganicUptakeDoesNotCreateASecondDivergencePoint()
    {
        var world = Vent();
        var parent = (MicrobeSpecies)world.PlayerSpecies;
        var community = Community(world);
        community.Add(parent, parent, 20);
        var donor = community.Cells.Single();
        var child = parent.Clone(true);
        child.Morphology = child.Morphology with { OrganicShare = 5 };
        child.OnEdited();
        var candidate = community.Evaluate(child, child);
        community.Allocate();
        AssertThat(CladeRules.Divergence(parent, child)).IsEqual(1);
        AssertThat(community.TrialSplit(donor, candidate)).IsFalse();
        AssertThat(candidate.Energy[Source.DissolvedOrganics]).IsGreater(0.0);
        AssertThat(candidate.Niches.SetEquals(["acetogen"])).IsTrue();
        AssertThat(donor.Opening).IsEqual(20.0);

        community.Supply[Compound.Hydrogen] = 0;
        community.Allocate();
        AssertThat(community.TrialSplit(donor, candidate)).IsTrue();
        AssertThat(candidate.Niches.SetEquals(["dissolvedOrganicConsumer"])).IsTrue();
        AssertThat(donor.Niches).IsEmpty();
        AssertThat(community.Cells.Count).IsEqual(1);
    }

    [TestCase]
    public void FormAndFlagellumSplitWhileSizeAndExpressionStayWithinClade()
    {
        var world = Vent();
        var ancestor = (MicrobeSpecies)world.PlayerSpecies;
        var child = ancestor.Clone(true);
        child.Morphology = child.Morphology with { VolumeChange = 5 };
        AssertThat(CladeRules.Divergence(ancestor, child)).IsEqual(0);
        child.Morphology = child.Morphology.ChangeForm(BacterialForm.Rod);
        var flagellum = new OrganelleTemplate(SimulationParameters.Instance.GetOrganelleType("flagellum"), default, 0);
        AssertThat(BacterialSystemLayout.FindSpace(child.Organelles, flagellum)).IsTrue();
        child.Organelles.Add(flagellum);
        var rules = CladeRules.For(world)!;
        AssertThat(CladeRules.Divergence(ancestor, child) >= rules.DivergenceThreshold).IsTrue();
        var niche = rules.Niches["acetogen"];
        AssertThat(niche.Target(1000)).IsGreater(niche.Target(10));
        AssertThat(niche.Target(0)).IsEqual(niche.Minimum);
    }

    [TestCase]
    public void FasterMinorVariantKeepsTheResidentIdentityAndThePlayerIsUntouched()
    {
        var world = Vent();
        var patch = world.Map.CurrentPatch!;
        var parent = world.NewMicrobeSpecies("Test", "parent");
        parent.ApplyMutation(world.PlayerSpecies);
        parent.ModifiableBehaviour.Activity = Constants.MAX_SPECIES_ACTIVITY;
        parent.OnEdited();
        patch.AddSpecies(parent, 25);
        var faster = parent.Clone(true);
        faster.ModifiableBehaviour.Activity = 0;
        faster.OnEdited();
        var results = new RunResults { Accounting = new PopulationAccounting() };
        results.AddPossibleMutation(faster, new(patch, 0), RunResults.NewSpeciesType.FillNiche, parent);
        var player = (MicrobeSpecies)world.PlayerSpecies;
        results.AddPossibleMutation(faster.Clone(true), new(patch, 0), RunResults.NewSpeciesType.FillNiche, player);
        Predict(world, results);
        AssertThat(results.GetPossibleSpeciesList()).IsEmpty();
        AssertThat(results.GetSpeciesResultForInternalUse(parent).MutatedProperties).IsSame(faster);
        AssertThat(results.GetSpeciesResultForInternalUse(player).MutatedProperties).IsNull();
        AssertThat(results.GetPopulationInPatch(parent, patch)).IsGreater(0.0);
        AssertThat(results.SpeciesHasResults(faster)).IsFalse();
    }

    [TestCase]
    public void DependentLightCannotSpendTheSameIronTwice()
    {
        var world = Vent();
        var patch = world.Map.CurrentPatch!;
        patch.Biome.ModifyLongTermCondition(Compound.Sunlight, new BiomeCompoundProperties { Ambient = 1 });
        var community = Community(world);
        var cell = (MicrobeSpecies)world.PlayerSpecies;
        community.Add(cell, cell, 1);
        var budget = community.Cells.Single();
        budget.Routes.Clear();
        budget.Routes.Add(new CladeBudget.Route(Compound.Sunlight, Compound.Iron, 0.001, 1));
        budget.Routes.Add(new CladeBudget.Route(Compound.Sunlight, Compound.Iron, 0.001, 1));
        community.Supply[Compound.Iron] = 0.003;
        community.Allocate();
        AssertThat(Math.Abs(budget.Primary - 3)).IsLess(1e-8);
        AssertThat(budget.Niches.SetEquals(["photoferrotroph"])).IsTrue();
        budget.Routes.Add(new CladeBudget.Route(Compound.Sunlight, Compound.Invalid, 0, 1));
        community.Supply[Compound.Iron] = 0;
        community.Allocate();
        AssertThat(budget.Primary).IsGreater(3.0);
        AssertThat(budget.Niches.SetEquals(["oxygenicPhototroph"])).IsTrue();
        budget.Routes.Clear();
        budget.Routes.Add(new CladeBudget.Route(Compound.Sunlight, Compound.Hydrogensulfide, 0.001, 1));
        community.Allocate();
        AssertThat(budget.Niches.SetEquals(["sulfidePhototroph"])).IsTrue();
    }

    [TestCase]
    public void FailedFounderRestoresDonorBeforeSelection()
    {
        var world = Vent();
        var patch = world.Map.CurrentPatch!;
        var parent = (MicrobeSpecies)world.PlayerSpecies;
        var community = Community(world);
        community.Add(parent, parent, 10);
        var child = parent.Clone(true);
        child.Morphology = child.Morphology.ChangeForm(BacterialForm.Rod) with { OrganicShare = 5 };
        child.OnEdited();
        community.SelectFounder([new(child, new(patch, 0), RunResults.NewSpeciesType.FillNiche, parent)],
            new Random(11));
        AssertThat(community.Cells.Count).IsEqual(2);
        community.Supply[Compound.Phosphates] = 0;
        community.Allocate();
        AssertThat(community.RejectUnsupportedFounder()).IsTrue();
        AssertThat(community.Cells.Single().Opening).IsEqual(10.0);
    }

    [TestCase]
    public void AbsentPhosphatePreventsLocalReproduction()
    {
        var world = Vent();
        var patch = world.Map.CurrentPatch!;
        MarineChemistry.SetStock(patch, Compound.Phosphates, 0);
        var results = Predict(world);
        AssertThat(results.GetPopulationInPatch(world.PlayerSpecies, patch)).IsEqual(0.0);
    }

    private static GameWorld Vent()
    {
        var world = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 }).GameWorld;
        var patch = world.Map.CurrentPatch!;
        patch.Biome.ModifyLongTermCondition(Compound.Glucose, default);
        return world;
    }

    private static CladeCommunity Community(GameWorld world)
    {
        var patch = world.Map.CurrentPatch!;
        var cache = new SimulationCache(world.WorldSettings);
        var community = new CladeCommunity(patch, cache, CladeRules.For(world)!);
        var generator = new GenerateMiche(patch, cache, world.AutoEvoGlobalCache);
        generator.GenerateMicheTree(world.AutoEvoGlobalCache).GetLeafNodes(community.Leaves);
        Compound[] compounds =
        [
            Compound.Ammonia, Compound.Phosphates, Compound.Hydrogen, Compound.Hydrogensulfide, Compound.Iron,
        ];
        foreach (var compound in compounds)
        {
            community.Supply.Add(compound, 1);
        }

        return community;
    }

    private static RunResults Predict(GameWorld world, RunResults? results = null)
    {
        results ??= new RunResults { Accounting = new PopulationAccounting() };
        var settings = world.WorldSettings;
        var cache = new SimulationCache(settings);
        foreach (var patch in world.Map.Patches.Values)
            new GenerateMiche(patch, cache, world.AutoEvoGlobalCache).RunStep(results);

        new CalculatePopulation(settings.AutoEvoConfiguration, settings, world.Map, null, true)
            { CladeWorld = world }.RunStep(results);
        results.ResourceUse.ResolveDensities(world, results);
        return results;
    }
}
