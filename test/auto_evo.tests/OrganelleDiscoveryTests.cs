using System;
using System.IO;
using System.Linq;
using AutoEvo;
using GdUnit4;
using UnlockConstraints;
using static GdUnit4.Assertions;
using static OrganelleDiscoveries;

[TestSuite]
[RequireGodotRuntime]
public class OrganelleDiscoveryTests
{
    private readonly OrganelleDefinition hydrogenase = SimulationParameters.Instance.GetOrganelleType("hydrogenase");

    [TestCase]
    public void OnlyStartingEquipmentIsFreelyAvailable()
    {
        var game = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 });
        var progress = game.GameWorld.UnlockProgress;
        foreach (var definition in SimulationParameters.Instance.GetAllOrganelles())
        {
            if (definition.DisabledForGameplay || definition.Unimplemented)
                continue;

            bool starting = definition.InternalName is "acetogenesis" or "cytoplasm";
            AssertThat(definition.AvailableFromStart).IsEqual(starting);
            AssertThat(progress.RequiresUnlock(definition, game)).IsEqual(!starting);
        }
    }

    [TestCase]
    public void OnlyEligibleTimeAccumulatesOnceAcrossHabitatsAndReloads()
    {
        var world = CreateWorld();
        var wild = AddCompetitor(world);
        var other = world.Map.Patches.Values.First(p => p != world.Map.CurrentPatch);
        other.AddSpecies(wild, 0.25);
        var photosystem = SimulationParameters.Instance.GetOrganelleType("chromatophore");
        SetSunlight(world, 0);
        PassMillionYears(world, 50);
        AssertThat(world.UnlockProgress.Discoveries.GetChance(photosystem)).IsEqual(0.0);

        SetSunlight(world, 0.5f);
        PassMillionYears(world, 12.5);
        AssertThat(world.UnlockProgress.Discoveries.GetChance(photosystem)).IsEqual(0.0125);
        world = Reload(world);
        var draws = world.UnlockProgress.Discoveries;
        draws.Advance(world, world.AutoEvoGlobalCache, null);
        AssertThat(draws.GetChance(photosystem)).IsEqual(0.0125);
        SetSunlight(world, 0);
        PassMillionYears(world, 20);
        AssertThat(draws.GetChance(photosystem)).IsEqual(0.0125);
        SetSunlight(world, 0.5f);
        PassMillionYears(world, 87.5);
        AssertThat(draws.GetChance(photosystem)).IsEqual(0.1);
    }

    [TestCase]
    public void SkippedPlayerOfferWaitsForWildCladeAndStaysClosedAfterExtinction()
    {
        var world = CreateWorld();
        PassMillionYears(world, 250);
        var draws = world.UnlockProgress.Discoveries;
        AssertThat(draws.IsOffered(hydrogenase)).IsTrue();
        draws.Advance(world, world.AutoEvoGlobalCache, null);
        AssertThat(draws.IsOffered(hydrogenase)).IsTrue();
        PassMillionYears(world, 1);
        AssertThat(draws.GetStatus(hydrogenase) == Status.ReservedForAI).IsTrue();

        world = Reload(world);
        draws = world.UnlockProgress.Discoveries;
        PassMillionYears(world, 1);
        AssertThat(draws.GetStatus(hydrogenase) == Status.ReservedForAI).IsTrue();
        var wild = AddCompetitor(world);
        var patch = world.Map.CurrentPatch!;
        var results = new RunResults();
        world.OnTimePassed(0.001, results);
        AssertThat(CommonMutationFunctions.FindSystem(wild, hydrogenase)).IsEqual(-1);
        draws.Advance(world, world.AutoEvoGlobalCache, results);
        AssertThat(CommonMutationFunctions.FindSystem(wild, hydrogenase) >= 0).IsTrue();
        AssertThat(results.GetSpeciesResultForInternalUse(wild).MutatedProperties).IsNotNull();
        AssertThat(patch.GetSpeciesDensity(wild)).IsEqual(1.25);
        AssertThat(draws.GetStatus(hydrogenase) == Status.Acquired).IsTrue();

        patch.UpdateSpeciesSimulationPopulation(wild, 0);
        var late = AddCompetitor(world);
        PassMillionYears(world, 1000);
        AssertThat(CommonMutationFunctions.FindSystem(late, hydrogenase)).IsEqual(-1);
        AssertThat(draws.GetStatus(hydrogenase) == Status.Acquired).IsTrue();
    }

    [TestCase]
    public void SkippedOfferGoesToExactlyOneWildCladeOnTheNextTurn()
    {
        var world = CreateWorld();
        PassMillionYears(world, 250);
        var first = AddCompetitor(world);
        var second = AddCompetitor(world);
        PassMillionYears(world, 0.01);

        var carriers = new[] { first, second }.Where(c => CommonMutationFunctions.FindSystem(c, hydrogenase) >= 0);
        var winner = carriers.Single();
        var other = first == winner ? second : first;
        var strategy = new AddOrganelleAnywhere(o => o == hydrogenase);
        var cache = new SimulationCache(world.WorldSettings);
        var biome = world.Map.CurrentPatch!.Biome;

        // Only the carrier can adjust expression. This does not grant a second copy or a new origin.
        AssertThat(strategy.MutationsOf(other, 100, true, new Random(1), biome, cache)!).IsEmpty();
        var mutation = strategy.MutationsOf(winner, 100, true, new Random(1), biome, cache)!.Single();
        var child = (MicrobeSpecies)mutation.Species;
        var inherited = winner.Organelles.Single(o => o.Definition == hydrogenase);
        var changed = child.Organelles.Single(o => o.Definition == hydrogenase);
        var expression = hydrogenase.ExpressionSlider!;
        AssertThat(expression.Level(inherited.Upgrades)).IsEqual(1);
        AssertThat(expression.Level(changed.Upgrades)).IsGreater(1);
        AssertThat(mutation.MP).IsEqual(100 - BacterialExpression.SliderCost(hydrogenase,
            inherited.Upgrades, changed.Upgrades));
    }

    [TestCase]
    public void LocalDonorReplacesDiscoveryRequirementsUntilDevelopmentIsCommitted()
    {
        var game = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 });
        var world = game.GameWorld;
        var player = (MicrobeSpecies)world.PlayerSpecies;
        var progress = world.UnlockProgress;
        var here = world.Map.CurrentPatch!;
        var away = world.Map.Patches.Values.First(p => p != here);
        EvolutionCalibration.SeedForager(world, "SunlitPump");
        var carrier = here.SpeciesInPatch.Keys.Single(s => !s.PlayerSpecies);
        var pump = SimulationParameters.Instance.GetOrganelleType("rhodopsin");
        PassMillionYears(world, 1);

        // The pump was already discovered elsewhere. Light is needed for a new origin only.
        here.Biome.ModifyLongTermCondition(Compound.Sunlight, default);
        here.UpdateSpeciesSimulationPopulation(carrier, 0);
        away.AddSpecies(carrier, 0.125);
        AssertThat(progress.Discoveries.GetStatus(pump) == Status.Acquired).IsTrue();
        AssertThat(progress.CanDevelop(pump, Source(here), game)).IsFalse();
        AssertThat(progress.UnlockOrganelle(pump, game)).IsFalse();
        AssertThat(progress.CanDevelop(pump, Source(away), game)).IsTrue();
        var missing = new LocalizedStringBuilder();
        progress.Discoveries.AppendRequirements(missing, pump, Source(here));
        AssertThat(missing.ToString().Contains("CheckA.svg")).IsTrue();

        here.UpdateSpeciesSimulationPopulation(carrier, 0.125);
        var local = Source(here);
        AssertThat(pump.MeetsUnlockConditions(local)).IsFalse();
        AssertThat(progress.CanDevelop(pump, local, game)).IsTrue();
        AssertThat(progress.RequiresUnlock(pump, game)).IsTrue();
        AssertThat(progress.Discoveries.IsOffered(pump)).IsFalse();
        var available = new LocalizedStringBuilder();
        progress.Discoveries.AppendRequirements(available, pump, local);
        AssertThat(available.ToString().Contains("CheckB.svg")).IsTrue();
        AssertThat(available.ToString().Contains(carrier.GetDisplayName())).IsTrue();
        AssertThat(available.ToString().Contains("CheckA.svg")).IsFalse();

        AssertThat(progress.UnlockOrganelle(pump, game)).IsTrue();
        here.RemoveSpecies(carrier);
        AssertThat(progress.CanDevelop(pump, Source(here), game)).IsTrue();
        AssertThat(Reload(world).UnlockProgress.PlayerKnows(pump)).IsTrue();

        WorldAndPlayerDataSource Source(Patch patch)
        {
            return WorldAndPlayerDataSource.ForMicrobe(world, patch, player, new());
        }
    }

    [TestCase("hydrogenase")]
    [TestCase("rhodopsin")]
    [TestCase("photoferrotrophy")]
    [TestCase("sulfidePhototrophy")]
    [TestCase("chromatophore")]
    [TestCase("flagellum")]
    public void WildTransferUsesOneLocalDefinitionAtNormalCostWithoutCopyingDonorTraits(string name)
    {
        var world = CreateWorld();
        var patch = world.Map.CurrentPatch!;
        var definition = SimulationParameters.Instance.GetOrganelleType(name);
        var recipient = AddCompetitor(world);
        var player = (MicrobeSpecies)world.PlayerSpecies;
        var original = Search();
        GiveSystem(player);
        AssertThat(original.HorizontalTransfers(recipient, 100)).IsEmpty();
        AssertThat(patch.GetGeneDonors(player).ContainsKey(definition)).IsFalse();
        var search = Search();
        AssertThat(search.HorizontalTransfers(player, 100)).IsEmpty();
        AssertThat(search.HorizontalTransfers(recipient, definition.MPCost - 1)).IsEmpty();
        var child = search.HorizontalTransfers(recipient, definition.MPCost).Single();
        AssertThat(child.Organelles.Count).IsEqual(recipient.Organelles.Count + 1);
        AssertThat(child.Organelles[^1].Definition == definition).IsTrue();
        AssertThat(child.Organelles[^1].Upgrades).IsNull();
        AssertThat(child.Morphology.RelativeVolume).IsEqual(recipient.Morphology.RelativeVolume);
        AssertThat(player.Organelles[^1].Upgrades!.UnlockedFeatures).Contains("donor");
        AssertThat(CommonMutationFunctions.FindSystem(recipient, definition)).IsEqual(-1);

        var duplicate = AddCompetitor(world);
        patch.UpdateSpeciesSimulationPopulation(duplicate, 0.25);
        AssertThat(Search().HorizontalTransfers(recipient, 100).Count()).IsEqual(1);
        patch.UpdateSpeciesSimulationPopulation(player, 0);
        AssertThat(Search().HorizontalTransfers(recipient, 100).Count()).IsEqual(1);
        duplicate.Obsolete = true;
        AssertThat(Search().HorizontalTransfers(recipient, 100)).IsEmpty();

        ModifyExistingSpecies Search()
        {
            return new ModifyExistingSpecies(patch, new SimulationCache(world.WorldSettings), world.WorldSettings, 1);
        }

        void GiveSystem(MicrobeSpecies cell)
        {
            var addition = new OrganelleTemplate(definition, default, 0)
            {
                ModifiableUpgrades = new OrganelleUpgrades { ModifiableUnlockedFeatures = ["donor"] },
            };
            AssertThat(BacterialSystemLayout.FindSpace(cell.Organelles, addition)).IsTrue();
            cell.Organelles.Add(addition);
            cell.OnEdited();
        }
    }

    [TestCase]
    public void FounderEquipmentCountsEvenIfItDisappearsDuringSettlement()
    {
        var world = CreateWorld();
        EvolutionCalibration.SeedForager(world, "SunlitPump");
        var patch = world.Map.CurrentPatch!;
        var founder = patch.SpeciesInPatch.Keys.Single(s => !s.PlayerSpecies);
        var pump = SimulationParameters.Instance.GetOrganelleType("rhodopsin");
        var results = new RunResults();
        world.OnTimePassed(1, results);
        patch.UpdateSpeciesSimulationPopulation(founder, 0);
        world.UnlockProgress.Discoveries.Advance(world, world.AutoEvoGlobalCache, results);
        AssertThat(world.UnlockProgress.Discoveries.GetStatus(pump) == Status.Acquired).IsTrue();
    }

    [TestCase]
    public void ReplacementCladeGetsOnlyItsOwnEquipmentAndNoOldOffers()
    {
        var game = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 });
        var world = game.GameWorld;
        SetSunlight(world, 0.5f);
        PassMillionYears(world, 1000);
        var progress = world.UnlockProgress;
        AssertThat(progress.UnlockOrganelle(hydrogenase, game)).IsTrue();
        var pump = SimulationParameters.Instance.GetOrganelleType("rhodopsin");
        AssertThat(progress.Discoveries.IsOffered(pump)).IsTrue();
        world.ReplacePlayerSpeciesWith(AddCompetitor(world));
        AssertThat(progress.RequiresUnlock(hydrogenase, game)).IsTrue();
        AssertThat(progress.Discoveries.GetStatus(hydrogenase) == Status.Acquired).IsTrue();
        AssertThat(progress.Discoveries.GetStatus(pump) == Status.ReservedForAI).IsTrue();
    }

    [TestCase]
    public void EachCladeGetsOneWeightedChanceRegardlessOfRange()
    {
        var world = CreateWorld();
        var wild = AddCompetitor(world);
        world.Map.Patches.Values.First(p => p != world.Map.CurrentPatch).AddSpecies(wild, 0.25);
        var selection = new OrganelleDiscoverySelection(world, world.AutoEvoGlobalCache);
        AssertThat(selection.FindEligibleClades(hydrogenase, false)).IsTrue();
        AssertThat(selection.Count).IsEqual(2);
        AssertThat(OrganelleDiscoverySelection.Weight(1, 2) > OrganelleDiscoverySelection.Weight(1, 1)).IsTrue();
        AssertThat(OrganelleDiscoverySelection.Weight(1, 0) > 0).IsTrue();
        AssertThat(selection.Choose(hydrogenase, new FixedRandom(0)).Cell == world.PlayerSpecies).IsTrue();
        AssertThat(selection.Choose(hydrogenase, new FixedRandom(0.999)).Cell == wild).IsTrue();
        AssertThat(CommonMutationFunctions.FindSystem(wild, hydrogenase)).IsEqual(-1);
        AssertThat(selection.FindEligibleClades(hydrogenase, true)).IsTrue();
        AssertThat(selection.Count).IsEqual(1);
    }

    [TestCase]
    public void OnlyExplicitlyRepeatableDiscoveriesReopen()
    {
        var draws = new OrganelleDiscoveries();
        var repeatable = new OrganelleDefinition { InternalName = "test", AllowRepeatedExNovoDiscovery = true };
        draws.Acquired(repeatable);
        draws.Acquired(hydrogenase);
        AssertThat(draws.GetStatus(repeatable) == Status.Undiscovered).IsTrue();
        AssertThat(draws.GetStatus(hydrogenase) == Status.Acquired).IsTrue();
    }

    private static GameWorld CreateWorld()
    {
        return GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 }).GameWorld;
    }

    private static void PassMillionYears(GameWorld world, double years)
    {
        world.OnTimePassed(years / Constants.EDITOR_TIME_JUMP_MILLION_YEARS);
    }

    private static void SetSunlight(GameWorld world, float light)
    {
        foreach (var patch in world.Map.Patches.Values.Where(p => p.SpeciesInPatch.Count != 0))
            patch.Biome.StartingSunlightValue = light;
    }

    private static MicrobeSpecies AddCompetitor(GameWorld world)
    {
        var wild = world.NewMicrobeSpecies("Test", "competitor");
        wild.ApplyMutation(world.PlayerSpecies);
        wild.OnEdited();
        world.Map.CurrentPatch!.AddSpecies(wild, 1.25);
        return wild;
    }

    private static GameWorld Reload(GameWorld world)
    {
        var file = Path.GetTempFileName();
        try
        {
            EvolutionLab.SaveWorld(world, file);
            return EvolutionLab.LoadWorld(file);
        }
        finally
        {
            File.Delete(file);
        }
    }

    private sealed class FixedRandom(double draw) : Random
    {
        public override double NextDouble() => draw;
    }
}
