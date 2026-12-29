using System;
using System.Collections.Generic;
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
    public void AppendageColoursDriftIndependentlyFromTheImmediateParent()
    {
        var world = CreateWorld();
        var parent = (MicrobeSpecies)world.PlayerSpecies;
        var directions = new HashSet<(int Flagellum, int Pilus)>();
        for (int i = 0; i < 64; ++i)
        {
            var inherited = parent.VisualTraits;
            var child = parent.Clone(true);
            AssertThat(child.VisualTraits == inherited).IsTrue();
            world.RegisterAutoEvoCreatedSpecies(child, parent);
            AssertThat(parent.VisualTraits == inherited).IsTrue();

            var traits = child.VisualTraits;
            int motor = Shift(inherited.FlagellumHueOffset, traits.FlagellumHueOffset);
            int fibre = Shift(inherited.PilusHueOffset, traits.PilusHueOffset);
            directions.Add((Math.Sign(motor), Math.Sign(fibre)));

            // A repeated draw for the same seed and permanent ID must give the same two colours.
            var replay = parent.Clone(true);
            replay.OnBecomePartOfWorld(child.ID);
            ConservedVisualTraits.Branch(world.WorldSettings.Seed, parent, replay);
            AssertThat(replay.VisualTraits == traits).IsTrue();
            parent = child;
        }

        AssertThat(directions.Count).IsEqual(4);

        static int Shift(ushort before, ushort after)
        {
            AssertThat((int)after).IsBetween(0, 359);
            int degrees = (after - before + 540) % 360 - 180;
            AssertThat(Math.Abs(degrees)).IsBetween(1, ConservedVisualTraits.MaximumHueShiftDegrees);
            return degrees;
        }
    }

    [TestCase]
    public void RegisteredBranchesCanChangeAnAlreadyConservedPatternAgain()
    {
        var world = CreateWorld();
        PassMillionYears(world, 250);
        var founder = AddCompetitor(world);
        PassMillionYears(world, 0.01);
        var original = founder.VisualTraits;
        AssertThat(original == ConservedVisualTraits.ForFounder(101, world.PlayerSpecies.ID)).IsTrue();
        AssertThat(original == ConservedVisualTraits.ForFounder(102, world.PlayerSpecies.ID)).IsFalse();

        int index = CommonMutationFunctions.FindSystem(founder, hydrogenase);
        var discovery = founder.Organelles[index];
        uint first = discovery.VisualOrigin;
        AssertThat(first).IsEqual(ConservedVisualTraits.SystemOrigin(101, world.TotalPassedTime, founder.ID,
            hydrogenase));

        var copy = discovery.Clone();
        AssertThat(BacterialSystemLayout.FindSpace(founder.Organelles, copy)).IsTrue();
        founder.Organelles.Add(copy);

        int nucleoidChanges = 0;
        int envelopeChanges = 0;
        int cytoplasmChanges = 0;
        int systemChanges = 0;
        var parent = founder;
        for (int i = 0; i < 256; ++i)
        {
            var inherited = parent.VisualTraits;
            var origin = parent.Organelles[index].VisualOrigin;
            var child = parent.Clone(true);
            AssertThat(child.GetVisualHashCode()).IsEqual(parent.GetVisualHashCode());

            var results = new RunResults();
            results.AddNewSpecies(child, new(world.Map.CurrentPatch!, 1.0),
                RunResults.NewSpeciesType.SplitDueToMutation, parent, false);
            results.RegisterNewSpeciesForSummary(world);
            var branched = child.VisualTraits;
            AssertThat(parent.VisualTraits == inherited).IsTrue();
            AssertThat(parent.Organelles[index].VisualOrigin).IsEqual(origin);
            AssertThat(child.Organelles[index].VisualOrigin).IsNotEqual(0U);
            AssertThat(child.Organelles[^1].VisualOrigin).IsEqual(child.Organelles[index].VisualOrigin);

            if (branched.NucleoidSeed != inherited.NucleoidSeed)
                ++nucleoidChanges;
            if (branched.EnvelopeSeed != inherited.EnvelopeSeed)
                ++envelopeChanges;
            if (branched.CytoplasmSeed != inherited.CytoplasmSeed)
                ++cytoplasmChanges;
            if (child.Organelles[index].VisualOrigin != origin)
                ++systemChanges;

            var hash = child.GetVisualHashCode();
            results.RegisterNewSpeciesForSummary(world);
            AssertThat(child.GetVisualHashCode()).IsEqual(hash);
            parent = child;
        }

        AssertThat(nucleoidChanges).IsGreater(1);
        AssertThat(envelopeChanges).IsGreater(1);
        AssertThat(cytoplasmChanges).IsGreater(1);
        AssertThat(systemChanges).IsGreater(1);
        AssertThat(founder.VisualTraits == original).IsTrue();
        AssertThat(discovery.VisualOrigin).IsEqual(first);
        var loaded = Reload(world);
        AssertThat(loaded.TryGetSpecies(parent.ID, out var saved)).IsTrue();
        AssertThat(((MicrobeSpecies)saved!).VisualTraits == parent.VisualTraits).IsTrue();
        AssertThat(saved.GetVisualHashCode()).IsEqual(parent.GetVisualHashCode());
    }

    [TestCase]
    public void OnlyInheritedPatternsCanChangeOnTheTransferBranch()
    {
        var world = CreateWorld();
        var recipient = AddCompetitor(world);
        var donor = (MicrobeSpecies)world.PlayerSpecies;
        var system = new OrganelleTemplate(hydrogenase, default, 0);
        AssertThat(BacterialSystemLayout.FindSpace(donor.Organelles, system)).IsTrue();
        donor.Organelles.Add(system);
        donor.OnEdited();
        var search = new ModifyExistingSpecies(world.Map.CurrentPatch!, new SimulationCache(world.WorldSettings),
            world.WorldSettings, 1);
        var transfer = search.HorizontalTransfers(recipient, hydrogenase.MPCost).Single();
        var inherited = donor.Clone(true);

        // Compare the same pattern and branch ID with and without prior ownership. The fixed sample
        // should produce about 1,000 changes in the inherited pattern and none on arrival.
        int changes = 0;
        for (uint id = 1; id <= 24000; ++id)
        {
            inherited.OnBecomePartOfWorld(id);
            inherited.Organelles[^1].VisualOrigin = system.VisualOrigin;
            ConservedVisualTraits.Branch(101, donor, inherited);
            if (inherited.Organelles[^1].VisualOrigin == system.VisualOrigin)
                continue;

            ++changes;
            transfer.OnBecomePartOfWorld(id);
            ConservedVisualTraits.Branch(101, recipient, transfer);
            AssertThat(transfer.Organelles[^1].VisualOrigin).IsEqual(system.VisualOrigin);
        }

        AssertThat(changes).IsBetween(850, 1150);
    }

    [TestCase]
    public void ConservedPatternsSurviveCellTypeConversionAndEditorCopies()
    {
        var world = CreateWorld();
        var founder = (MicrobeSpecies)world.PlayerSpecies;
        var originalHash = founder.GetVisualHashCode();
        founder.VisualTraits = founder.VisualTraits with { FlagellumHueOffset = 45 };

        // The founder only has pili. Its latent flagellum colour travels with it without changing its photo.
        AssertThat(founder.GetVisualHashCode()).IsEqual(originalHash);
        founder.VisualTraits = founder.VisualTraits with { PilusHueOffset = 90 };
        AssertThat(founder.GetVisualHashCode()).IsNotEqual(originalHash);
        var type = new CellType(founder, new(), new());
        var copy = (CellType)type.Clone();
        var preview = new MicrobeSpecies(founder, copy, new(), new());
        AssertThat(preview.VisualTraits == founder.VisualTraits).IsTrue();
        AssertThat(preview.Organelles[0].VisualOrigin).IsEqual(founder.Organelles[0].VisualOrigin);
        AssertThat(preview.Organelles[0].VisualOrigin).IsNotEqual(0U);
        var original = founder.Organelles[0];
        var other = original.Clone();
        other.VisualOrigin ^= 1;
        AssertThat(other.Equals(original)).IsTrue();
        AssertThat(other.GetHashCode()).IsEqual(original.GetHashCode());
        AssertThat(other.GetVisualHashCode()).IsNotEqual(original.GetVisualHashCode());
    }

    [TestCase]
    public void EndosymbiosisKeepsTheVisualOriginOfTheDonorSystem()
    {
        var world = CreateWorld();
        var donor = AddCompetitor(world);
        var photosystem = SimulationParameters.Instance.GetOrganelleType("chromatophore");
        var system = new OrganelleTemplate(photosystem, default, 0) { VisualOrigin = 456 };
        AssertThat(BacterialSystemLayout.FindSpace(donor.Organelles, system)).IsTrue();
        donor.Organelles.Add(system);
        var target = SimulationParameters.Instance.GetOrganelleType("chloroplast");
        var action = new EndosymbiontPlaceActionData(new EndosymbiosisData.InProgressEndosymbiosis(donor, 1, target));
        AssertThat(action.PlacedOrganelle.Definition == target).IsTrue();
        AssertThat(action.PlacedOrganelle.VisualOrigin).IsEqual(system.VisualOrigin);
    }

    [TestCase]
    public void IndependentOriginsAreStableWithinAnOfferAndDifferentAcrossAcquisitions()
    {
        var game = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 });
        var world = game.GameWorld;
        var player = (MicrobeSpecies)world.PlayerSpecies;
        PassMillionYears(world, 250);
        var progress = world.UnlockProgress;
        AssertThat(progress.Discoveries.IsOffered(hydrogenase)).IsTrue();
        var first = progress.VisualOriginFor(world, world.Map.CurrentPatch!, player, hydrogenase);
        AssertThat(first).IsNotEqual(0U);
        AssertThat(progress.PlayerKnows(hydrogenase)).IsFalse();
        var reload = Reload(world);
        AssertThat(reload.UnlockProgress.VisualOriginFor(reload, reload.Map.CurrentPatch!,
            (MicrobeSpecies)reload.PlayerSpecies, hydrogenase)).IsEqual(first);
        AssertThat(ConservedVisualTraits.SystemOrigin(102, world.TotalPassedTime, player.ID, hydrogenase))
            .IsNotEqual(first);
        AssertThat(ConservedVisualTraits.SystemOrigin(101, world.TotalPassedTime, player.ID + 1, hydrogenase))
            .IsNotEqual(first);
        AssertThat(ConservedVisualTraits.SystemOrigin(101, world.TotalPassedTime + 1, player.ID, hydrogenase))
            .IsNotEqual(first);

        AssertThat(progress.UnlockOrganelle(hydrogenase, game, visualOrigin: first)).IsTrue();
        PassMillionYears(world, 1);
        var known = Reload(world);
        AssertThat(known.UnlockProgress.VisualOriginFor(known, known.Map.CurrentPatch!,
            (MicrobeSpecies)known.PlayerSpecies, hydrogenase)).IsEqual(first);
    }

    [TestCase]
    public void ChemoreceptorsReturnAsCellSystemsWithoutRestoringSlimeJetsOrDebris()
    {
        var parameters = SimulationParameters.Instance;
        AssertThat(parameters.GetAllOrganelles().Any(o => o.InternalName == "slimeJet")).IsFalse();
        var receptor = parameters.GetOrganelleType("chemoreceptor");
        AssertThat(receptor.DisabledForGameplay).IsFalse();
        AssertThat(receptor.Unique).IsTrue();
        AssertThat(receptor.ExNovoDiscoveryChancePerMillionYears).IsGreater(0.0);
        AssertThat(parameters.GetWiki().Organelles.Any(o => o.InternalName == "slimeJet")).IsFalse();
        AssertThat(parameters.GetWiki().Organelles.Any(o => o.InternalName == receptor.InternalName)).IsTrue();
        AssertThat(parameters.GetAllBioProcesses().Any(p => p.InternalName == "mucilage_synthesis")).IsFalse();

        var snow = parameters.GetBiome("mesopelagic").Conditions.Chunks["marineSnow"];
        AssertThat(snow.Meshes.Any(m => m.ScenePath.EndsWith("/SlimeJet.tscn", StringComparison.Ordinal) ||
            m.ScenePath.EndsWith("/Chemoreceptor.tscn", StringComparison.Ordinal))).IsFalse();
    }

    [TestCase]
    public void OnlyStartingEquipmentIsFreelyAvailable()
    {
        var game = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 });
        var progress = game.GameWorld.UnlockProgress;
        foreach (var definition in SimulationParameters.Instance.GetAllOrganelles())
        {
            if (definition.DisabledForGameplay || definition.Unimplemented)
                continue;

            bool starting = definition.InternalName is "acetogenesis" or "cytoplasm" or "pilus" or "peptidoglycan"
                or "contractileInjector" or "glycogenGranules";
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

        // Only the carrier can adjust expression or yield. Neither grants a second copy or a new origin.
        AssertThat(strategy.MutationsOf(other, 100, true, new Random(1), biome, cache)!).IsEmpty();
        var mutations = strategy.MutationsOf(winner, 100, true, new Random(1), biome, cache)!;
        AssertThat(mutations.Count).IsEqual(2);
        var inherited = winner.Organelles.Single(o => o.Definition == hydrogenase);
        AssertThat(inherited.VisualOrigin).IsEqual(ConservedVisualTraits.SystemOrigin(world.WorldSettings.Seed,
            world.TotalPassedTime, winner.ID, hydrogenase));
        foreach (var slider in hydrogenase.Sliders.Values)
        {
            AssertThat(slider.Level(inherited.Upgrades)).IsEqual(1);
            var mutation = mutations.Single(m => slider.Level(((MicrobeSpecies)m.Species).Organelles
                .Single(o => o.Definition == hydrogenase).Upgrades) == 2);
            var child = (MicrobeSpecies)mutation.Species;
            var changed = child.Organelles.Single(o => o.Definition == hydrogenase);
            AssertThat(changed.VisualOrigin).IsEqual(inherited.VisualOrigin);
            AssertThat(mutation.MP).IsEqual(100 - BacterialExpression.SliderCost(hydrogenase,
                inherited.Upgrades, changed.Upgrades));
        }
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

        var origin = progress.VisualOriginFor(world, here, player, pump);
        AssertThat(origin).IsNotEqual(0U);
        AssertThat(origin).IsEqual(OrganelleTemplate.FindVisualOrigin(((MicrobeSpecies)carrier).Organelles, pump));
        AssertThat(progress.PlayerKnows(pump)).IsFalse();

        // The player can move away after placing the transferred system and before committing the editor.
        here.RemoveSpecies(carrier);
        var addition = new OrganelleTemplate(pump, default, 0) { VisualOrigin = origin };
        AssertThat(BacterialSystemLayout.FindSpace(player.Organelles, addition)).IsTrue();
        player.Organelles.Add(addition);
        AssertThat(progress.UnlockOrganelle(pump, game, visualOrigin: addition.VisualOrigin)).IsTrue();
        player.Organelles.Remove(addition);
        AssertThat(progress.CanDevelop(pump, Source(here), game)).IsTrue();
        var reloaded = Reload(world);
        AssertThat(reloaded.UnlockProgress.PlayerKnows(pump)).IsTrue();
        AssertThat(reloaded.UnlockProgress.VisualOriginFor(reloaded, reloaded.Map.CurrentPatch!,
            (MicrobeSpecies)reloaded.PlayerSpecies, pump)).IsEqual(origin);

        WorldAndPlayerDataSource Source(Patch patch)
        {
            return WorldAndPlayerDataSource.ForMicrobe(world, patch, player, new());
        }
    }

    [TestCase("hydrogenase")]
    [TestCase("nitrogenase")]
    [TestCase("rusticyanin")]
    [TestCase("rhodopsin")]
    [TestCase("photoferrotrophy")]
    [TestCase("sulfidePhototrophy")]
    [TestCase("chromatophore")]
    [TestCase("flagellum")]
    [TestCase("chemoreceptor")]
    public void WildTransferKeepsTheSystemOriginWithoutCopyingDonorUpgrades(string name)
    {
        var world = CreateWorld();
        var patch = world.Map.CurrentPatch!;
        var definition = SimulationParameters.Instance.GetOrganelleType(name);
        var recipient = AddCompetitor(world);
        recipient.VisualTraits = recipient.VisualTraits with { NucleoidOrigin = 417 };
        var player = (MicrobeSpecies)world.PlayerSpecies;
        var original = Search();
        GiveSystem(player);
        AssertThat(original.HorizontalTransfers(recipient, 100)).IsEmpty();
        AssertThat(patch.GetGeneDonors(player).ContainsKey(definition)).IsFalse();
        var search = Search();
        var transferredOrigin = player.Organelles[^1].VisualOrigin;

        // A search uses its original donor snapshot even if the source changes before candidate evaluation.
        player.Organelles[^1].VisualOrigin ^= 1;
        AssertThat(search.HorizontalTransfers(player, 100)).IsEmpty();
        AssertThat(search.HorizontalTransfers(recipient, definition.MPCost - 1)).IsEmpty();
        var child = search.HorizontalTransfers(recipient, definition.MPCost).Single();
        AssertThat(child.Organelles.Count).IsEqual(recipient.Organelles.Count + 1);
        AssertThat(child.Organelles[^1].Definition == definition).IsTrue();
        AssertThat(child.Organelles[^1].Upgrades).IsNull();
        AssertThat(child.VisualTraits == recipient.VisualTraits).IsTrue();
        AssertThat(child.Organelles[^1].VisualOrigin).IsNotEqual(0U);
        AssertThat(child.Organelles[^1].VisualOrigin).IsEqual(transferredOrigin);
        var successor = recipient.Clone(true);
        successor.ApplyMutation(child);
        AssertThat(successor.VisualTraits == recipient.VisualTraits).IsTrue();
        AssertThat(successor.Organelles[^1].VisualOrigin).IsEqual(transferredOrigin);
        AssertThat(child.Morphology.RelativeVolume).IsEqual(recipient.Morphology.RelativeVolume);
        AssertThat(player.Organelles[^1].Upgrades!.UnlockedFeatures).Contains("donor");
        AssertThat(CommonMutationFunctions.FindSystem(recipient, definition)).IsEqual(-1);

        var duplicate = AddCompetitor(world);
        patch.UpdateSpeciesSimulationPopulation(duplicate, 0.25);
        AssertThat(Search().HorizontalTransfers(recipient, 100).Count()).IsEqual(1);
        patch.UpdateSpeciesSimulationPopulation(player, 0);
        var nextTransfer = Search().HorizontalTransfers(recipient, 100).Single();
        AssertThat(nextTransfer.Organelles[^1].VisualOrigin).IsEqual(duplicate.Organelles[^1].VisualOrigin);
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
    public void ToxisomesRequireLocalCompetitorsWhileFlagellaNeedNoMilestones()
    {
        var world = CreateWorld();
        var patch = world.Map.CurrentPatch!;
        var player = (MicrobeSpecies)world.PlayerSpecies;
        var toxin = SimulationParameters.Instance.GetOrganelleType("oxytoxyProteins");
        var flagellum = SimulationParameters.Instance.GetOrganelleType("flagellum");
        world.StatisticsTracker.TotalPlayerDeaths.Increment(3);
        world.StatisticsTracker.TotalEngulfedByPlayer.Increment(5);
        var wild = AddCompetitor(world);
        var densities = patch.CurrentSnapshot.HabitatDensities;
        densities[(player.ID, null)] = 1;
        densities[(wild.ID, "diffuseVent")] = 1;
        var selection = new OrganelleDiscoverySelection(world, world.AutoEvoGlobalCache);
        AssertThat(selection.FindEligibleClades(toxin, false)).IsFalse();
        AssertThat(selection.FindEligibleClades(flagellum, false)).IsTrue();
        AssertThat(selection.Count).IsEqual(2);
        AssertThat(flagellum.UnlockConditions).IsNull();

        densities[(player.ID, "diffuseVent")] = 0.1;
        selection = new OrganelleDiscoverySelection(world, world.AutoEvoGlobalCache);
        AssertThat(selection.FindEligibleClades(toxin, false)).IsTrue();
        AssertThat(selection.Count).IsEqual(2);
        var source = WorldAndPlayerDataSource.ForMicrobe(world, patch, player, new());
        AssertThat(toxin.MeetsUnlockConditions(source)).IsTrue();
        patch.UpdateSpeciesSimulationPopulation(wild, 0);
        AssertThat(toxin.MeetsUnlockConditions(source)).IsFalse();
    }

    [TestCase]
    public void NitrogenaseNeedsTheRecipientsOwnBindingLimitAndNitrogenInTheSameHabitat()
    {
        var world = CreateWorld();
        var patch = world.Map.CurrentPatch!;
        var player = (MicrobeSpecies)world.PlayerSpecies;
        var wild = AddCompetitor(world);
        var system = SimulationParameters.Instance.GetOrganelleType("nitrogenase");
        var census = patch.CurrentSnapshot;
        census.HabitatDensities[(player.ID, null)] = 1;
        census.HabitatDensities[(wild.ID, "blackSmoker")] = 1;
        MarineChemistry.SetStock(patch, Compound.Ammonia, 0);
        Check(OrganelleDiscoverySelection.Eligibility.None);

        // Ample standing stock can coexist with a binding share of the day's nitrogen supply.
        MarineChemistry.SetStock(patch, Compound.Ammonia, 100);
        census.AmmoniaLimited.Add((player.ID, "blackSmoker"));
        census.AmmoniaLimited.Add((wild.ID, "blackSmoker"));
        Check(OrganelleDiscoverySelection.Eligibility.WildOnly);
        census.AmmoniaLimited.Add((player.ID, null));
        Check(OrganelleDiscoverySelection.Eligibility.Player);
        var copy = (PatchSnapshot)census.Clone();
        copy.AmmoniaLimited.Clear();
        AssertThat(census.AmmoniaLimited.Count).IsEqual(3);
        world = Reload(world);
        patch = world.Map.CurrentPatch!;
        Check(OrganelleDiscoverySelection.Eligibility.Player);
        patch.Biome.ModifyLongTermCondition(Compound.Nitrogen, default);
        Check(OrganelleDiscoverySelection.Eligibility.None);

        void Check(OrganelleDiscoverySelection.Eligibility expected)
        {
            var selection = new OrganelleDiscoverySelection(world, world.AutoEvoGlobalCache);
            AssertThat(selection.PreviewEligibility(system) == expected).IsTrue();
            var source = WorldAndPlayerDataSource.ForMicrobe(world, patch, (MicrobeSpecies)world.PlayerSpecies, new());
            bool eligible = expected == OrganelleDiscoverySelection.Eligibility.Player;
            AssertThat(system.MeetsUnlockConditions(source)).IsEqual(eligible);
        }
    }

    [TestCase("rusticyanin", "photoferrotrophy", Compound.Iron, Compound.Oxygen)]
    [TestCase("chemoSynthesizingProteins", "sulfidePhototrophy", Compound.Hydrogensulfide, Compound.Carbondioxide)]
    public void DarkMineralPathwaysCanUseDepositsButPhotosystemsNeedDissolvedDonors(string dark, string light,
        Compound donor, Compound gas)
    {
        var world = CreateWorld();
        var patch = world.Map.CurrentPatch!;
        AddCompetitor(world);
        var protein = SimulationParameters.Instance.GetOrganelleType(dark);
        var photosystem = SimulationParameters.Instance.GetOrganelleType(light);
        patch.Biome.ModifyLongTermCondition(Compound.Sunlight, new BiomeCompoundProperties { Ambient = 1 });
        MarineChemistry.SetStock(patch, donor, 1e-12);
        patch.Biome.ModifyLongTermCondition(gas, default);
        Check(0, 0);
        patch.Biome.ModifyLongTermCondition(gas, new BiomeCompoundProperties { Ambient = 0.0001f });
        Check(2, 0);
        patch.Biome.Chunks.Clear();
        Check(0, 0);
        MarineChemistry.SetStock(patch, donor, 1);
        Check(2, 2);

        void Check(int darkCount, int lightCount)
        {
            var selection = new OrganelleDiscoverySelection(world, world.AutoEvoGlobalCache);
            selection.FindEligibleClades(protein, false);
            AssertThat(selection.Count).IsEqual(darkCount);
            selection.FindEligibleClades(photosystem, false);
            AssertThat(selection.Count).IsEqual(lightCount);
        }
    }

    [TestCase]
    public void DiscoveryChecksConditionsWhereTheLineageActuallyLives()
    {
        var world = CreateWorld();
        var patch = world.Map.CurrentPatch!;
        var player = (MicrobeSpecies)world.PlayerSpecies;
        var wild = AddCompetitor(world);
        var system = SimulationParameters.Instance.GetOrganelleType("thermosynthase");
        var source = WorldAndPlayerDataSource.ForMicrobe(world, patch, player, new());
        var densities = patch.CurrentSnapshot.HabitatDensities;
        densities[(player.ID, null)] = 10;
        densities[(wild.ID, "diffuseVent")] = 10;
        AssertThat(HydrothermalFlow.Potential(patch)).IsGreater(0.0f);
        var selection = new OrganelleDiscoverySelection(world, world.AutoEvoGlobalCache);
        AssertThat(selection.FindEligibleClades(system, false)).IsFalse();
        AssertThat(OrganelleDiscoverySelection.CanUseOffer(source, system)).IsFalse();

        densities[(wild.ID, "alkalineVent")] = 5;
        densities[(player.ID, "blackSmoker")] = 2;
        selection = new OrganelleDiscoverySelection(world, world.AutoEvoGlobalCache);
        AssertThat(selection.FindEligibleClades(system, false)).IsTrue();
        AssertThat(selection.Count).IsEqual(2);
        AssertThat(OrganelleDiscoverySelection.CanUseOffer(source, system)).IsTrue();
        AssertThat(selection.Choose(system, new FixedRandom(0.999)).Cell).IsSame(wild);

        foreach (var neighbour in patch.Adjacent)
            neighbour.Biome.ModifyLongTermCondition(Compound.Temperature, new BiomeCompoundProperties { Ambient = 98 });

        selection = new OrganelleDiscoverySelection(world, world.AutoEvoGlobalCache);
        AssertThat(selection.FindEligibleClades(system, false)).IsFalse();
        AssertThat(OrganelleDiscoverySelection.CanUseOffer(source, system)).IsFalse();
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
