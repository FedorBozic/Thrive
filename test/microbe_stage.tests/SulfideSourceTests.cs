using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Arch.Core;
using Arch.Core.Extensions;
using Components;
using GdUnit4;
using Godot;
using Saving.Serializers;
using SharedBase.Archive;
using Systems;
using Test.Utils;
using ThriveScriptsShared;
using Xoshiro.PRNG64;
using static GdUnit4.Assertions;

[TestSuite]
[RequireGodotRuntime]
public class SulfideSourceTests
{
    private const Compound Sulfide = Compound.Hydrogensulfide;

    [TestCase]
    public void AnInheritedSignalFollowerStartsAndStopsItsMotorInTheLiveSimulation()
    {
        var root = new Node3D();
        ((SceneTree)Engine.GetMainLoop()).Root.AddChild(root);
        var clouds = new CompoundCloudSystem();
        root.AddChild(clouds);
        var environment = new DummyMicrobeSpawnEnvironment();
        environment.WorldSettings.Seed = 101;
        using var simulation = new MicrobeWorldSimulation { RunAI = true };
        simulation.Init(root, clouds, environment);
        try
        {
            var game = GameProperties.StartNewMicrobeGame(environment.WorldSettings);
            simulation.InitForCurrentGame(game);
            simulation.SetSimulationBiome(environment.CurrentBiome);
            simulation.OverrideMicrobeAIRandomSeed(101);
            var species = game.GameWorld.NewMicrobeSpecies("Test", "follower");
            species.ApplyMutation(game.GameWorld.PlayerSpecies);
            foreach (string name in new[] { "flagellum", "chemoreceptor" })
            {
                var system = new OrganelleTemplate(SimulationParameters.Instance.GetOrganelleType(name), default, 0);
                AssertThat(BacterialSystemLayout.FindSpace(species.Organelles, system)).IsTrue();
                species.Organelles.Add(system);
            }

            species.Foraging = ForagingStrategy.FollowSignal;
            species.OnEdited();
            SpawnHelpers.SpawnMicrobe(simulation, environment, species, Vector3.Zero, true, GameteType.All);
            simulation.ProcessDelaySpawnedEntitiesImmediately();
            var cell = simulation.FindFirstEntityWithComponent<MicrobeAI>();
            var bag = cell.Get<CompoundStorage>().Compounds;
            bag.ClearCompounds();
            AssertThat(clouds.AddCloud(Compound.Phosphates, 500, Vector3.Right * 8)).IsTrue();
            Think();
            AssertThat(cell.Get<MicrobeAI>().Foraging?.Swimming == true).IsTrue();
            AssertThat(cell.Get<MicrobeControl>().LookAtPoint.X).IsGreater(0.0f);
            AssertThat(cell.Get<MicrobeControl>().MovementDirection.Length()).IsGreater(0.0f);

            clouds.EmptyAllClouds();
            Think();
            AssertThat(cell.Get<MicrobeAI>().Foraging?.Swimming == false).IsTrue();
            AssertThat(cell.Get<MicrobeControl>().MovementDirection).IsEqual(Vector3.Zero);

            void Think()
            {
                bag.Compounds[Compound.ATP] = 5;
                cell.Get<MicrobeAI>().TimeUntilNextThink = 0;
                simulation.ProcessAll(0.05f);
                simulation.PhysicalWorld.WaitUntilPhysicsRunEnds();
            }
        }
        finally
        {
            simulation.FreeNodeResources();
            root.Free();
        }
    }

    [TestCase]
    public void EvolvedForagersUseOnlyNeededSignalsAndWaitForGenuineShortages()
    {
        var world = NewWorld();
        using var water = new Water();
        water.Start(world.Map.Patches.Values.First(p => p.BiomeType == BiomeType.Epipelagic), world);
        var rules = AutoEvo.CladeRules.For(world)!.Foraging;
        var here = new Vector3(-6, 0, 40);
        var normal = water.Sources.Channels[water.Sources.ChannelIndex(Compound.Phosphates)].Background;
        var bag = new CompoundBag(100000);
        bag.SetUseful(Compound.Phosphates);
        var growth = new BacterialForaging.Growth(new(false, 1), new(true, 0), 1, 50, 50);
        var memory = new BacterialForaging.Memory(rules, here);
        AssertThat(Decide(ForagingStrategy.FollowSignal) == here).IsTrue();
        water.Clouds.AbsorbCompounds(here, 2, bag, null, 100000, 1);
        int index = water.Sources.ChannelIndex(Compound.Phosphates);
        AssertThat(water.Sources.BackgroundAt(here, index)).IsEqualApprox(0, 0.00001);
        AssertThat(Decide(ForagingStrategy.Drift) == here).IsTrue();
        AssertThat(Decide(ForagingStrategy.FollowSignal).X).IsGreaterEqual(0.0f);
        AssertThat(Decide(ForagingStrategy.FollowSignal, Compound.Ammonia) == here).IsTrue();
        AssertThat(Decide(ForagingStrategy.Depletion).X).IsGreaterEqual(0.0f);
        AssertThat(memory.Searching).IsTrue();
        growth = growth with { Phosphate = new(false, 1) };
        AssertThat(Decide(ForagingStrategy.Hybrid) == here).IsTrue();
        AssertThat(memory.Searching).IsFalse();
        AssertThat(Decide(ForagingStrategy.FollowSignal) == here).IsTrue();

        // Restore 35% of the local concentration using only a cloud, leaving the adjacent
        // dissolved sample untouched. This qualifies for the hybrid's early approach.
        float amount = (float)(0.35 * normal * water.Clouds.Resolution * water.Clouds.Resolution *
            MicrobeSpawner.MicrolitresPerArea / (SulfideSources.Volume * Constants.ABSORPTION_RATIO));
        AssertThat(water.Clouds.AddCloud(Compound.Phosphates, amount, here)).IsTrue();
        growth = growth with { Phosphate = new(true, 0) };
        AssertThat(Decide(ForagingStrategy.Depletion) == here).IsTrue();
        AssertThat(Decide(ForagingStrategy.Hybrid).X).IsGreaterEqual(0.0f);
        AssertThat(memory.Searching).IsFalse();
        AssertThat(water.Sources.BackgroundAt(here, index)).IsEqualApprox(0, 0.00001);

        Vector3 Decide(ForagingStrategy strategy, Compound receptor = Compound.Phosphates)
        {
            return BacterialForaging.Decide(memory, strategy, water.Clouds, receptor, here, Vector3.Forward, growth);
        }
    }

    [TestCase]
    public void DepletionSearchReviewsRecentProgressAndLocksUntilRecovery()
    {
        var world = NewWorld();
        using var water = new Water();
        water.Start(world.Map.Patches.Values.First(p => p.BiomeType == BiomeType.Epipelagic), world);
        var rules = AutoEvo.CladeRules.For(world)!.Foraging;
        var here = new Vector3(-40, 0, 40);
        var bag = new CompoundBag(100000);
        bag.SetUseful(Compound.Phosphates);
        water.Clouds.AbsorbCompounds(here, 2, bag, null, 100000, 1);
        var memory = new BacterialForaging.Memory(rules, here);
        for (int second = 0; second < 50; ++second)
            AssertThat(Step(second, here) != here).IsTrue();

        AssertThat(Step(50, here) == here).IsTrue();
        AssertThat(memory.Recovering).IsTrue();
        var edge = new Vector3(-6, 0, 40);
        AssertThat(Step(55, edge) == edge).IsTrue();
        AssertThat(Step(56, Vector3.Right) == Vector3.Right).IsTrue();
        AssertThat(memory.Recovering).IsFalse();
        AssertThat(Step(57, edge).X).IsGreaterEqual(0.0f);

        Vector3 Step(int second, Vector3 position)
        {
            memory.Clock = second;
            var growth = new BacterialForaging.Growth(new(false, 1), new(true, second >= 38 ? 0.2f : 0), 1, 50, 50);
            return BacterialForaging.Decide(memory, ForagingStrategy.Hybrid, water.Clouds, Compound.Phosphates,
                position, Vector3.Forward, growth);
        }
    }

    [TestCase]
    public void ChemoreceptionReadsRenewedBackgroundWithoutWithdrawingIt()
    {
        var game = NewWorld();
        var patch = game.Map.Patches.Values.First(p => p.BiomeType == BiomeType.Epipelagic);
        using var water = new Water();
        water.Start(patch, game);
        var here = new Vector3(-6, 0, 40);
        const Compound Target = Compound.Phosphates;
        int index = water.Sources.ChannelIndex(Target);
        var channel = water.Sources.Channels[index];
        AssertThat(Chemoreception.Sense(water.Clouds, here, Target).HasValue).IsFalse();

        var bag = new CompoundBag(100000);
        bag.SetUseful(Target);
        water.Clouds.AbsorbCompounds(here, 2, bag, null, 100000, 1);
        AssertThat(water.Sources.BackgroundAt(here, index)).IsEqualApprox(0, 0.00001);
        water.Tick(1);
        double renewed = Math.Min(channel.Renewal, channel.Background);
        for (int i = 0; i < 3; ++i)
        {
            var signal = Chemoreception.Sense(water.Clouds, here, Target);
            AssertThat(signal.HasValue).IsTrue();
            var reading = signal!.Value;
            AssertThat(reading.Position.X).IsGreaterEqual(0.0f);
            AssertThat(reading.Position.DistanceTo(here)).IsLessEqual(Chemoreception.Range);
            AssertThat(reading.There.Background).IsGreater(reading.Here.Background);
            AssertThat(reading.There.Cloud).IsEqual(0.0);
            AssertThat(water.Sources.BackgroundAt(here, index)).IsEqualApprox(renewed, 0.00001);
        }

        // Still in the exhausted tile, but too far from its edge to sense the next sample.
        AssertThat(Chemoreception.Sense(water.Clouds, new Vector3(-40, 0, 40), Target).HasValue).IsFalse();
        var second = new CompoundBag(100000);
        second.SetUseful(Target);
        water.Clouds.AbsorbCompounds(here, 2, second, null, 100000, 1);
        AssertThat(second.GetCompoundAmount(Target)).IsEqualApprox((float)renewed, 0.00001f);
    }

    [TestCase]
    public void ChemoreceptionCombinesOnlyTheSelectedSoluteAndLeavesCloudsIntact()
    {
        var game = NewWorld();
        using var water = new Water();
        water.Start(game.Map.Patches.Values.First(p => p.BiomeType == BiomeType.Epipelagic), game);
        water.Clouds.EmptyAllClouds();
        var here = new Vector3(40, 0, 40);
        var source = here + Vector3.Right * 8;
        const Compound Target = Compound.Phosphates;
        const float Amount = 10000;
        AssertThat(water.Clouds.AddCloud(Target, Amount, source)).IsTrue();
        AssertThat(Chemoreception.Sense(water.Clouds, here, Compound.Invalid).HasValue).IsFalse();
        AssertThat(Chemoreception.Sense(water.Clouds, here, Compound.Ammonia).HasValue).IsFalse();
        var signal = Chemoreception.Sense(water.Clouds, here, Target);
        AssertThat(signal.HasValue).IsTrue();
        var reading = signal!.Value;
        AssertThat(reading.Position.X).IsGreater(here.X);
        AssertThat(reading.There.Background).IsEqual(reading.Here.Background).IsGreater(0.0);
        double resolution = water.Clouds.Resolution;
        double expected = SimulationParameters.GetCompound(Target).Physical.ToAttomoles(
            Amount * Constants.ABSORPTION_RATIO) / (1e6 * resolution * resolution * MicrobeSpawner.MicrolitresPerArea);
        AssertThat(reading.There.Total - reading.Here.Total).IsEqualApprox(expected, 0.00001);
        AssertThat(water.Clouds.AmountAvailable(Target, source, 1)).IsEqual(Amount);
        AssertThat(Chemoreception.Sense(water.Clouds, here - Vector3.Right * 30, Target).HasValue).IsFalse();
    }

    [TestCase]
    public void ChemoreceptionSelectsTheSteepestDetectableCloudForEachTarget()
    {
        var game = NewWorld();
        using var water = new Water();
        water.Start(game.Map.Patches.Values.First(p => p.BiomeType == BiomeType.Epipelagic), game);
        var here = new Vector3(40, 0, 40);
        var near = here + Vector3.Right * 4;
        var far = here - Vector3.Right * 16;
        Compound[] targets =
        [
            Compound.Phosphates, Compound.Ammonia, Compound.Iron, Compound.Hydrogensulfide,
            Compound.Glucose, Compound.DissolvedOrganicMatter,
        ];

        foreach (var target in targets)
        {
            water.Clouds.EmptyAllClouds();
            if (target is Compound.Glucose or Compound.DissolvedOrganicMatter)
            {
                AssertThat(water.Clouds.AddCloud(target, 0.5f, far)).IsTrue();
                AssertThat(Chemoreception.Sense(water.Clouds, here, target).HasValue).IsFalse();
            }

            AssertThat(water.Clouds.AddCloud(target, 20000, far)).IsTrue();
            AssertThat(Chemoreception.Sense(water.Clouds, here, target)!.Value.Position.X).IsLess(here.X);

            // Half the concentration gain a quarter of the distance away gives twice the slope.
            AssertThat(water.Clouds.AddCloud(target, 10000, near)).IsTrue();
            var signal = Chemoreception.Sense(water.Clouds, here, target)!.Value;
            AssertThat(signal.Position.X).IsGreater(here.X);
            if (target is Compound.Glucose or Compound.DissolvedOrganicMatter)
                AssertThat(signal.There.Background).IsEqual(0.0);
        }
    }

    [TestCase]
    public void OpeningStockSharesOneVolumeBetweenBackgroundAndExcess()
    {
        var game = NewWorld();
        var patch = game.Map.CurrentPatch!;
        var distribution = MarineChemistry.Distribute(game, patch);
        var plume = distribution.Sulfide;
        AssertThat(plume.Coverage).IsEqualApprox(0.10, 1e-8);
        AssertThat(plume.Background).IsBetween(0.53, 0.54);
        AssertThat(plume.Inside).IsBetween(8.7, 8.9);
        AssertThat(distribution.Phosphate.Coverage).IsEqual(0.0);
        using var water = new Water();
        water.Start(patch, game);
        var outlet = water.Sources.Nearby.Single(s => s.Tile == Vector2I.Zero).Outlet;
        AssertThat(water.Sources.HydrogenAt(outlet)!.Value).IsEqual((float)distribution.Hydrogen.Inside);
        AssertThat(water.Sources.HydrogenAt(Vector3.Zero)!.Value).IsEqual((float)distribution.Hydrogen.Background);
        var channel = water.Sources.Channels[1];
        double screen = MicrobeSpawner.ReferenceArea / (SulfideSources.Pitch * SulfideSources.Pitch);
        double dose = channel.Background + channel.Excess * Constants.ABSORPTION_RATIO;
        double actual = SimulationParameters.GetCompound(Sulfide).Physical.ToAttomoles(dose) * screen / 1e6;
        AssertThat(actual).IsEqualApprox((plume.Background + plume.Excess) * 0.01, 1e-7);
        AssertThat(channel.Discharge).IsGreater(0.0f);

        double runoff = SulfideSources.MineralRunoff(Sample("aavolcanic_vent", BiomeType.Vents), 1);
        AssertThat(runoff * MicrobeSpawner.SectorVolume / SulfideSources.Volume).IsEqualApprox(152400.0, 0.1);
    }

    [TestCase]
    public void AmmoniaAndPhosphateTuningLeaveSulfideUptakeUnchangedAtTheVent()
    {
        var game = NewWorld();
        var trace = SampleVent(-3);
        var neutral = SampleVent(0);
        var peak = SampleVent(3);
        AssertThat(neutral.Open).IsGreater(0.0f);
        AssertThat(neutral.Outlet).IsGreater(neutral.Open);
        AssertThat(trace.Open).IsEqual(neutral.Open);
        AssertThat(peak.Open).IsEqual(neutral.Open);
        AssertThat(trace.Outlet).IsEqual(neutral.Outlet);
        AssertThat(peak.Outlet).IsEqual(neutral.Outlet);

        (float Open, float Outlet) SampleVent(int bias)
        {
            using var water = new Water();
            water.Start(game.Map.CurrentPatch!, game);
            var geometry = new BacterialGeometry(new MorphologySettings { AmmoniaBias = bias, PhosphateBias = bias });
            var outlet = water.Sources.Nearby.Single(s => s.Tile == Vector2I.Zero).Outlet;

            // At the origin the edge of the cell already overlaps the seeded plume.
            var open = Vector3.Left * 20;
            AssertThat(water.Clouds.AmountAvailable(Sulfide, open, 1)).IsEqual(0.0f);
            return (SampleAt(open), SampleAt(outlet));

            float SampleAt(Vector3 position)
            {
                var bag = new CompoundBag(1);
                bag.SetUseful(Sulfide);
                water.Clouds.AbsorbCompounds(position, 3, bag, null, 0.05f, 1, geometry: geometry);
                return bag.GetCompoundAmount(Sulfide);
            }
        }
    }

    [TestCase]
    public void RecentVisitorsAffectSensingAndUptakeWithoutChangingThePatch()
    {
        var game = NewWorld();
        var patch = Sample("default", BiomeType.Epipelagic);
        const Compound Nutrient = Compound.Phosphates;
        MarineChemistry.SetStock(patch, Nutrient, 1 / MarineChemistry.MicromolarPerUnit);
        double stock = MarineChemistry.Stock(patch, Nutrient);
        using var water = new Water();
        water.Start(patch, game);
        int index = water.Sources.ChannelIndex(Nutrient);
        double full = water.Sources.Channels[index].Background;
        AssertThat(water.Sources.BackgroundAt(Vector3.Zero, index)).IsEqual(full);

        // Half the samples have at least one previous visitor. The player has no extra claim.
        patch.AddSpecies(game.PlayerSpecies, Math.Log(2) / SulfideSources.Volume);
        ++game.PlayerSpecies.Generation;
        water.Start(patch, game);
        var field = AutoEvo.NutrientField.Read(patch, MarineChemistry.Distribute(game, patch));
        AutoEvo.NutrientField.ApplyResidents(field, patch.Biome, patch.SpeciesInPatch,
            new AutoEvo.SimulationCache(game.WorldSettings), AutoEvo.CladeRules.For(game)!.SecondsPerDay);
        var prior = field[Nutrient].Prior;
        AssertThat(prior.Chance).IsEqualApprox(0.5, 1e-9);
        AssertThat(prior.Used).IsGreater(0.0).IsLess(field[Nutrient].Background);

        var positions = Enumerable.Range(-512, 1024).Select(x => new Vector3(x * SulfideSources.Pitch, 0, 0))
            .ToArray();
        var readings = positions.Select(p => water.Sources.BackgroundAt(p, index)).ToArray();
        AssertThat(readings.Average() / full).IsEqualApprox(1 - prior.Mean / field[Nutrient].Background, 0.005);
        AssertThat(readings.Count(v => v < full)).IsBetween(440, 584);
        int used = Array.FindIndex(readings, v => v < full);
        var location = positions[used];
        var bag = new CompoundBag(100000);
        bag.SetUseful(Nutrient);
        var taken = water.Sources.TakeBackground(location, SimulationParameters.GetCompound(Nutrient),
            new NutrientUptake(1, null), 0, 100000, 100000, bag, out _);
        AssertThat((double)taken).IsEqualApprox(readings[used], 1e-5);
        AssertThat(water.Sources.BackgroundAt(location, index)).IsEqualApprox(0.0, 1e-5);

        using var loaded = new Water(water.Clouds);
        loaded.Start(patch, game);
        for (int i = positions.Length - 1; i >= 0; --i)
        {
            AssertThat(loaded.Sources.BackgroundAt(positions[i], index))
                .IsEqualApprox(i == used ? 0 : readings[i], 1e-5);
        }

        ++game.PlayerSpecies.Generation;
        loaded.Start(patch, game);
        AssertThat(loaded.Sources.BackgroundAt(location, index)).IsGreater(0.0);
        AssertThat(positions.Where((p, i) => loaded.Sources.BackgroundAt(p, index) != readings[i]).Count())
            .IsGreater(300);
        AssertThat(MarineChemistry.Stock(patch, Nutrient)).IsEqual(stock);
    }

    [TestCase]
    public void StationaryCellsNeedTransportAndShareTheRemainingAndRenewedBackground()
    {
        var game = NewWorld();
        var patch = game.Map.Patches.Values.First(p => p.BiomeType == BiomeType.Epipelagic);
        using var water = new Water();
        water.Start(patch, game);
        var bag = new CompoundBag(100000);
        foreach (var channel in water.Sources.Channels)
            bag.SetUseful(channel.Compound);

        water.Clouds.AbsorbCompounds(Vector3.Zero, 2, bag, null, 1, 0);
        water.Clouds.AbsorbCompounds(Vector3.Zero, 2, bag, null, 0, 1);
        AssertThat(bag.GetCompoundAmount(Compound.Ammonia)).IsEqual(0.0f);
        water.Clouds.AbsorbCompounds(Vector3.Zero, 2, bag, null, 1, 1);
        float first = bag.GetCompoundAmount(Compound.Ammonia);
        AssertThat(first).IsGreater(0.0f).IsLess(water.Sources.Channels[2].Background);

        // Exhaust the finite sample without advancing its renewal clock.
        water.Clouds.AbsorbCompounds(Vector3.Zero, 2, bag, null, 100000, 1);
        foreach (var channel in water.Sources.Channels)
        {
            AssertThat(channel.Excess).IsEqual(0.0f);
            AssertThat(bag.GetCompoundAmount(channel.Compound)).IsEqualApprox(channel.Background, 0.0001f);
        }

        water.Tick(1);
        var second = new CompoundBag(100000);
        foreach (var channel in water.Sources.Channels)
            second.SetUseful(channel.Compound);

        water.Clouds.AbsorbCompounds(Vector3.Zero, 2, second, null, 100000, 1);
        foreach (var channel in water.Sources.Channels)
        {
            AssertThat(second.GetCompoundAmount(channel.Compound))
                .IsEqualApprox(Math.Min(channel.Background, channel.Renewal), 0.00001f);
        }
    }

    [TestCase]
    public void BackgroundAndCloudShareOneTransportLimit()
    {
        const Compound nutrient = Compound.Ammonia;
        const float delta = 0.05f;
        using var water = new Water();
        var patch = Sample("default", BiomeType.Epipelagic);
        MarineChemistry.SetStock(patch, nutrient, 8 / MarineChemistry.MicromolarPerUnit);
        water.Start(patch, NewWorld());

        // Each of the five covered squares holds the same concentration as the background.
        int radius = water.Clouds.Resolution;
        double volume = radius * radius * MicrobeSpawner.MicrolitresPerArea;
        var calibration = SimulationParameters.GetCompound(nutrient).Physical;
        float dose = (float)(calibration.FromAttomoles(8e6 * volume) / Constants.ABSORPTION_RATIO);
        var offsets = new[] { Vector3.Zero, Vector3.Left, Vector3.Right, Vector3.Forward, Vector3.Back };
        foreach (var offset in offsets)
            AssertThat(water.Clouds.AddCloud(nutrient, dose, offset * radius)).IsTrue();

        var bag = new CompoundBag(1);
        bag.SetUseful(nutrient);
        var totals = new Dictionary<Compound, float>();
        water.Clouds.AbsorbCompounds(Vector3.Zero, radius, bag, totals, delta, 1);
        float expected = (float)(new NutrientUptake(1, null).Rate(nutrient, 16) * delta);
        AssertThat(bag.GetCompoundAmount(nutrient)).IsEqualApprox(expected, 1e-6f);
        AssertThat(totals[nutrient]).IsEqual(bag.GetCompoundAmount(nutrient));
        foreach (var offset in offsets)
        {
            float remaining = water.Clouds.AmountAvailable(nutrient, offset * radius, 1);
            AssertThat((dose - remaining) * Constants.ABSORPTION_RATIO).IsEqualApprox(expected / 10, 1e-7f);
        }
    }

    [TestCase]
    public void ACellCanCollectPeakAmmoniaAndTracePhosphateTogether()
    {
        var patch = Sample("default", BiomeType.Epipelagic);
        MarineChemistry.SetStock(patch, Compound.Ammonia, 100 / MarineChemistry.MicromolarPerUnit);
        MarineChemistry.SetStock(patch, Compound.Phosphates, 0.004 / MarineChemistry.MicromolarPerUnit);
        var peak = Collect(3, 3);
        var trace = Collect(-3, -3);
        var mixed = Collect(3, -3);
        AssertThat(mixed.Ammonia).IsEqual(peak.Ammonia).IsGreater(trace.Ammonia);
        AssertThat(mixed.Phosphate).IsEqual(trace.Phosphate).IsGreater(peak.Phosphate);

        (float Ammonia, float Phosphate) Collect(int ammonia, int phosphate)
        {
            using var water = new Water();
            water.Start(patch, NewWorld());
            var bag = new CompoundBag(1);
            bag.SetUseful(Compound.Ammonia);
            bag.SetUseful(Compound.Phosphates);
            var shape = new MorphologySettings { AmmoniaBias = ammonia, PhosphateBias = phosphate };
            water.Clouds.AbsorbCompounds(Vector3.Zero, 2, bag, null, 0.05f, 1, geometry: new BacterialGeometry(shape));
            return (bag.GetCompoundAmount(Compound.Ammonia), bag.GetCompoundAmount(Compound.Phosphates));
        }
    }

    [TestCase]
    public void ATraceCanDisperseAndBeCollectedInParts()
    {
        using var water = new Water();
        water.CurrentAt(NewWorld(), Vector3.Zero);
        AssertThat(water.Clouds.AddCloud(Sulfide, 0.05f, Vector3.Zero)).IsTrue();
        water.Clouds._Process(0.5);
        double before = water.Total();
        AssertThat(before).IsGreater(0.0);
        var bag = new CompoundBag(1);
        bag.SetUseful(Sulfide);
        water.Clouds.AbsorbCompounds(Vector3.Zero, water.Clouds.Resolution, bag, null, 0.05f, 0.001f);
        double after = water.Total();
        AssertThat(after).IsGreater(0.0).IsLess(before);
        AssertThat((double)bag.GetCompoundAmount(Sulfide))
            .IsEqualApprox((before - after) * Constants.ABSORPTION_RATIO, 1e-12);
    }

    [TestCase]
    public void DiluteWaterAndRepeatedCloudCrossingsFavourDifferentTransporters()
    {
        // Run the actual absorption and growth systems. Prescribe the route to isolate collection
        // from steering, energy supply and advection. All comparisons start with empty stores.
        int resolution = Settings.Instance.CloudResolution.Value;
        try
        {
            Settings.Instance.CloudResolution.Value = 2;
            var dilute = Compare(0, 0);
            AssertThat(dilute.Trace).IsLess(dilute.Neutral);
            AssertThat(dilute.Neutral).IsLess(dilute.Peak);

            var rich = Compare(31, 6);
            AssertThat(rich.Peak).IsLess(rich.Neutral);
            AssertThat(rich.Neutral).IsLess(rich.Trace);

            // Repeated visits to depleted clouds reward collecting dilute tails even while swimming.
            var depleted = Compare(11, 2);
            AssertThat(depleted.Neutral).IsLess(depleted.Trace);
            AssertThat(depleted.Trace).IsLess(depleted.Peak);
        }
        finally
        {
            Settings.Instance.CloudResolution.Value = resolution;
        }

        static (float Trace, float Neutral, float Peak) Compare(int sites, float dose)
        {
            return (TimeToDivide(-3, sites, dose), TimeToDivide(0, sites, dose), TimeToDivide(3, sites, dose));
        }

        static float TimeToDivide(int bias, int sites, float dose)
        {
            const float delta = 0.05f;
            bool swim = sites > 0;
            var game = NewWorld();
            var species = (MicrobeSpecies)game.PlayerSpecies;
            species.Morphology = species.Morphology with { AmmoniaBias = bias, PhosphateBias = bias };
            species.OnEdited();
            using var water = new Water();
            if (swim)
            {
                for (int x = -(sites - 1) * 8; x <= (sites - 1) * 8; x += 16)
                {
                    foreach (var compound in new[] { Compound.Ammonia, Compound.Phosphates })
                        water.Clouds.AddCloud(compound, dose / Constants.ABSORPTION_RATIO, Vector3.Right * x);
                }
            }
            else
            {
                var patch = Sample("default", BiomeType.Epipelagic);
                MarineChemistry.SetStock(patch, Compound.Ammonia, 3.2 / MarineChemistry.MicromolarPerUnit);
                MarineChemistry.SetStock(patch, Compound.Phosphates, 0.07 / MarineChemistry.MicromolarPerUnit);
                water.Start(patch, game);
            }

            using var world = new TestWorldSimulation();
            var environment = new DummyMicrobeSpawnEnvironment();
            using var absorption = new CompoundAbsorptionSystem(water.Clouds, world.EntitySystem);
            using var growth = new MicrobeReproductionSystem(world, environment, new DummySpawnSystem(),
                world.EntitySystem);
            growth.SetWorld(game);
            SpawnHelpers.SpawnMicrobe(world, environment, species, Vector3.Zero, false, GameteType.All);
            world.ProcessAll(0);
            var cell = new FirstEntityGrabber(new QueryDescription().WithAll<PlayerMarker>(), world.EntitySystem).Found;
            bool ready = false;
            cell.Add(new MicrobeEventCallbacks { OnReproductionStatus = (_, complete) => ready = complete });
            var bag = cell.Get<CompoundStorage>().Compounds;
            bag.ClearCompounds();
            bag.SetUseful(Compound.Ammonia);
            bag.SetUseful(Compound.Phosphates);
            for (int step = 1; step <= 12000; ++step)
            {
                if (swim)
                {
                    float width = 16 * sites;
                    cell.Get<WorldPosition>().Position = Vector3.Right *
                        (Math.Abs(step * delta * 8 % (2 * width) - width) - width / 2);
                }

                water.Tick(delta);
                absorption.Update(delta);
                growth.BeforeUpdate(delta);
                growth.Update(delta);
                growth.AfterUpdate(delta);
                world.ProcessAll(delta);
                if (ready)
                    return step * delta;
            }

            throw new InvalidOperationException($"No division within 600 seconds at bias {bias} with {sites} sites");
        }
    }

    [TestCase]
    public void AbstractSourcesSupplyBackgroundWithoutEverPlacingOutlets()
    {
        var game = NewWorld();
        var patch = game.Map.Patches.Values.First(p => p.BiomeType == BiomeType.Epipelagic);
        using var water = new Water();
        water.Start(patch, game);
        water.Tick(60);
        AssertThat(water.Sources.Groups.Count).IsEqual(0);
        var ammonia = water.Sources.Channels[2];
        AssertThat(ammonia.Renewal).IsGreater(0.0f);
        AssertThat(ammonia.Discharge).IsEqual(0.0f);
        AssertThat(water.Sources.HydrogenAt(Vector3.Zero)!.Value).IsEqual((float)AutoEvo.HydrogenCycle.Stock(patch));
    }

    [TestCase]
    public void AbstractVentKeepsItsBudgetAndOnlyTheSolidDepositsWeather()
    {
        var game = NewWorld();
        var vent = game.Map.CurrentPatch!;
        var profileWithChimneys = MarineChemistry.Sources(vent);
        var source = profileWithChimneys.Sites.Single().Value;
        var patch = Sample("aavolcanic_vent", BiomeType.Vents, new()
        {
            ["abstractVent"] = new()
            {
                AbstractOnly = true,
                AtChimneys = true,
                FixedInPlace = false,
                SourcesPerScreen = source.SourcesPerScreen,
                RenewalPerDay = source.RenewalPerDay,
                FocusedFraction = source.FocusedFraction,
                InputsPerDay = AutoEvo.HabitatResources.Compounds.ToDictionary(c => c,
                    c => c == Compound.Hydrogen ? profileWithChimneys.Hydrogen : profileWithChimneys.Input.Amount(c)),
            },
        });
        MarineChemistry.SetStock(patch, Sulfide, 1);
        var profile = MarineChemistry.Sources(patch);
        AssertThat(profile.Input == MarineChemistry.Sources(vent).Input).IsTrue();
        AssertThat(profile.Renewal).IsEqual(source.RenewalPerDay);
        var plume = MarineChemistry.Distribute(game, patch).Sulfide;
        AssertThat(plume.Background).IsEqualApprox(MarineChemistry.MicromolarPerUnit, 1e-6);
        AssertThat(plume.Coverage).IsEqual(0.0);
        AssertThat(plume.FocusedInput).IsEqual(0.0);
        using var water = new Water();
        water.Start(patch, game);
        AssertThat(water.Sources.Groups.Count).IsEqual(0);
        AssertThat(water.Total()).IsGreater(0.0);
        using var loaded = new Water(water.Clouds);
        loaded.Start(patch, game);
        AssertThat(loaded.Total()).IsEqual(water.Total());
        loaded.Tick(60);
        double mineral = loaded.Sources.Nearby.Count * SulfideSources.MineralRunoff(patch, 1);
        AssertThat(loaded.Total()).IsEqualApprox(mineral, 1.0);
    }

    [TestCase]
    public void SourceValidationRejectsMissingPlacementAndInvalidInputs()
    {
        var physical = new Microbiome { InputsPerDay = new() { [Sulfide] = 0.5 } };
        AssertThrown(() => physical.Check("default", "seep")).IsInstanceOf<InvalidRegistryDataException>();
        var source = new Microbiome { AbstractOnly = true, InputsPerDay = new() { [Sulfide] = -1 } };
        AssertThrown(() => source.Check("default", "background")).IsInstanceOf<InvalidRegistryDataException>();
        source.InputsPerDay.Clear();
        source.InputsPerDay.Add(Compound.Glucose, 1);
        AssertThrown(() => source.Check("default", "background")).IsInstanceOf<InvalidRegistryDataException>();
    }

    [TestCase]
    public void HabitatCoverageAndConditionsAreValidatedBeforeWorldGeneration()
    {
        var first = new Microbiome
        {
            SourcesPerScreen = 60, RenewalPerDay = 0.001, FocusedFraction = 0.5,
            InputsPerDay = new() { [Sulfide] = 0.2 },
        };
        AssertThrown(() => Sample("default", BiomeType.Epipelagic, new() { ["a"] = first, ["b"] = first }))
            .IsInstanceOf<InvalidRegistryDataException>();
        AssertThrown(() => Microbiome.CheckConditions("default", "seep", float.NaN, null))
            .IsInstanceOf<InvalidRegistryDataException>();
        AssertThrown(() => Microbiome.CheckConditions("default", "seep", 15, 15))
            .IsInstanceOf<InvalidRegistryDataException>();
    }

    [TestCase]
    public void MobileOutletsFollowTheCurrentAndKeepTheirPositionAcrossReload()
    {
        var game = NewWorld();
        var patch = game.Map.Patches.Values.First(p => p.BiomeType == BiomeType.Coastal);
        using var water = new Water();
        water.Start(patch, game);
        var field = water.Sources.Groups.Single();
        AssertThat(field.FixedInPlace).IsFalse();
        var point = field.Active.Single(s => s.Tile == Vector2I.Zero).Outlet;
        var flow = water.CurrentAt(game, point);
        water.Tick(1);
        var moved = field.Active.Single(s => s.Tile == Vector2I.Zero).Outlet;
        AssertThat(moved).IsNotEqual(point);
        AssertThat(moved).IsEqual(point + new Vector3(flow.X, 0, flow.Y));

        using var loaded = new Water(water.Clouds);
        loaded.Start(patch, game);
        loaded.Tick(0, Vector3.Right * 240);
        loaded.Tick(0);
        var active = loaded.Sources.Groups.Single().Active;
        AssertThat(active.Single(s => s.Tile == Vector2I.Zero).Outlet).IsEqual(moved);

        // The same current moves the plume but leaves a fixed outlet in place.
        ++game.PlayerSpecies.Generation;
        var spring = game.Map.Patches.Values.Single(p => p.CurrentSnapshot.HasSpring);
        water.Start(spring, game);
        var fixedField = water.Sources.Groups.Single();
        AssertThat(fixedField.FixedInPlace).IsTrue();
        var fixedPoint = fixedField.Active.Single(s => s.Tile == Vector2I.Zero).Outlet;
        water.Tick(1);
        AssertThat(fixedField.Active.Single(s => s.Tile == Vector2I.Zero).Outlet).IsEqual(fixedPoint);
    }

    [TestCase]
    public void SpawnSharesFollowPhysicalSourcesAndConserveTheAdjustedCensus()
    {
        var game = NewWorld();
        var patch = Sample("default", BiomeType.Epipelagic, new()
        {
            ["background"] = new() { AbstractOnly = true, InputsPerDay = new() { [Sulfide] = 0.1 } },
            ["pocket"] = new()
            {
                SourcesPerScreen = 2, RenewalPerDay = 0.01, FocusedFraction = 1,
                InputsPerDay = new() { [Sulfide] = 0.1 },
            },
            ["drifting"] = new()
            {
                SourcesPerScreen = 8, RenewalPerDay = 0.01, FocusedFraction = 0.5, FixedInPlace = false,
                InputsPerDay = new() { [Sulfide] = 0.2 },
            },
        });
        using var water = new Water();
        water.Start(patch, game);
        var resident = (MicrobeSpecies)game.PlayerSpecies;
        patch.AddSpecies(resident, 10);
        patch.UpdateSpeciesGameplayPopulation(resident, 500);
        AssertThat(MicrobeSpawnHabitats.Create(patch, water.Sources, water.Walls)).IsNull();
        var densities = patch.CurrentSnapshot.HabitatDensities;
        densities[(resident.ID, null)] = 0;
        densities[(resident.ID, "pocket")] = 100;
        densities[(resident.ID, "drifting")] = 100;
        var habitats = MicrobeSpawnHabitats.Create(patch, water.Sources, water.Walls)!;
        AssertThat(habitats.Count).IsEqual(3);
        AssertThat(habitats.HasCensus(resident.ID + 1)).IsFalse();
        habitats.Prepare(Vector2I.Zero, null);
        var random = new Random(101);
        var totals = new double[habitats.Count];
        double expected = MicrobeSpawner.ExpectedGroups(patch, resident);
        const int reach = SpawnSystem.WaterReach;
        for (int z = -reach; z <= reach; ++z)
        {
            for (int x = -reach; x <= reach; ++x)
            {
                habitats.SelectSector(new Vector3(x, 0, z) * Constants.SPAWN_SECTOR_SIZE);
                for (int i = 0; i < habitats.Count; ++i)
                {
                    double mean = habitats.ExpectedGroups(resident.ID, expected, i);
                    totals[i] += mean;
                    if (mean > 0)
                        AssertThat(habitats.HabitatAt(habitats.Pick(i, random))).IsEqual(i);
                }
            }
        }

        double groups = expected * (2 * reach + 1) * (2 * reach + 1);
        AssertThat(totals[0]).IsEqual(0.0);
        AssertThat(totals[1]).IsEqualApprox(groups * 0.2, 1e-9);
        AssertThat(totals[2]).IsEqualApprox(groups * 0.8, 1e-9);
    }

    [TestCase]
    public void LiveSpawnsRespectACustomHabitatAndItsSurroundingWater()
    {
        var game = NewWorld();
        var patch = Sample("default", BiomeType.Epipelagic, new()
        {
            ["phosphatePocket"] = new()
            {
                SourcesPerScreen = 5, RenewalPerDay = 0.01, FocusedFraction = 1,
                InputsPerDay = new() { [Compound.Phosphates] = 0.1 },
            },
        });
        using var water = new Water();
        water.Start(patch, game);
        var specialist = game.NewMicrobeSpecies("Test", "specialist");
        var pelagic = game.NewMicrobeSpecies("Test", "pelagic");
        foreach (var species in new[] { specialist, pelagic })
        {
            GameWorld.SetInitialSpeciesProperties(species, new(), new());
            patch.AddSpecies(species, 500);
        }

        patch.CurrentSnapshot.HabitatDensities[(specialist.ID, "phosphatePocket")] = 10000;
        patch.CurrentSnapshot.HabitatDensities[(pelagic.ID, null)] = 500 / 0.95;
        var habitats = MicrobeSpawnHabitats.Create(patch, water.Sources, water.Walls)!;
        using var world = new TestWorldSimulation();
        using var system = new SpawnSystem(world, world.EntitySystem, (_, _) => false, new XoShiRo256starstar(101))
        {
            Habitats = habitats,
        };
        system.PrepareHabitats(null);
        var environment = new DummyMicrobeSpawnEnvironment();
        foreach (var species in new[] { specialist, pelagic })
        {
            system.AddSpawnType(new MicrobeSpawner(species, environment), MicrobeSpawner.ExpectedGroups(patch, species),
                Constants.MICROBE_SPAWN_RADIUS);
        }

        for (int i = 0; i < 100; ++i)
        {
            system.Update(0.05f);
            world.ProcessAll(0.05f);
        }

        var cells = new List<Entity>();
        world.EntitySystem.Query(new QueryDescription().WithAll<Spawned, WorldPosition, SpeciesMember>(), cells.Add);
        int inside = 0;
        foreach (var cell in cells)
        {
            bool local = cell.Get<SpeciesMember>().ID == specialist.ID;
            int habitat = habitats.HabitatAt(cell.Get<WorldPosition>().Position);
            AssertThat(habitat).IsEqual(local ? 1 : 0);
            if (local)
                ++inside;
        }

        AssertThat(inside).IsGreater(0);
        AssertThat(cells.Count - inside).IsGreater(0);
    }

    [TestCase]
    public void ResidentsTurnAtTheEdgeButCanFleeAndReturnToTheSameOutlet()
    {
        var game = NewWorld();
        var patch = game.Map.Patches.Values.First(p => p.BiomeType == BiomeType.Coastal);
        using var water = new Water();
        water.Start(patch, game);
        var field = water.Sources.Groups.Single();
        var site = field.Active.Single(s => s.Tile == Vector2I.Zero);
        var resident = game.NewMicrobeSpecies("Test", "resident");
        GameWorld.SetInitialSpeciesProperties(resident, new(), new());
        resident.ModifiableBehaviour.Fear = Constants.MAX_SPECIES_FEAR;
        resident.ModifiableBehaviour.Aggression = 0;
        resident.ModifiableBehaviour.Focus = 0;
        patch.AddSpecies(resident, 10);
        patch.CurrentSnapshot.HabitatDensities[(resident.ID, field.Name)] = 200;
        var habitats = MicrobeSpawnHabitats.Create(patch, water.Sources, water.Walls)!;
        using var world = new TestWorldSimulation();
        using var spawning = new SpawnSystem(world, world.EntitySystem, (_, _) => false) { Habitats = habitats };
        spawning.PrepareHabitats(null);
        var environment = new DummyMicrobeSpawnEnvironment();
        using var brain = new MicrobeAISystem(environment.DaylightInfo, world, environment, spawning,
            world.EntitySystem);
        brain.SetWorld(game);
        brain.OverrideAIRandomSeed(101);

        var edge = site.Outlet;
        while (habitats.HabitatAt(edge + Vector3.Forward) == 1)
            edge += Vector3.Forward;

        AssertThat(habitats.HabitatAt(edge)).IsEqual(1);
        SpawnHelpers.SpawnMicrobe(world, environment, resident, edge, true, GameteType.All);
        SpawnHelpers.SpawnMicrobe(world, environment, game.PlayerSpecies, edge + Vector3.Back * 12, false,
            GameteType.All);
        world.ProcessAll(0);
        var cells = new List<Entity>();
        world.EntitySystem.Query(new QueryDescription().WithAll<SpeciesMember>(), cells.Add);
        var cell = cells.Single(c => c.Has<MicrobeAI>());
        var other = cells.Single(c => !c.Has<MicrobeAI>());
        cell.Get<Engulfer>().EngulfingSize = 1;
        cell.Get<OrganelleContainer>().HasSignalingAgent = true;
        cell.Get<CommandSignaler>().ReceivedCommandFromEntity = other;
        ref var control = ref cell.Get<MicrobeControl>();
        ref var memory = ref cell.Get<MicrobeAI>();

        void Think(MicrobeSignalCommand signal)
        {
            cell.Get<CommandSignaler>().ReceivedCommand = signal;
            cell.Get<MicrobeAI>().TimeUntilNextThink = 0;
            brain.BeforeUpdate(0.3f);
            brain.Update(0.3f);
            brain.AfterUpdate(0.3f);
        }

        // Even if the first action is fleeing, the resident remembers the outlet.
        other.Get<Engulfer>().EngulfingSize = 10;
        Think(MicrobeSignalCommand.None);
        AssertThat(control.LookAtPoint.Z).IsLess(edge.Z);
        AssertThat(memory.HomeOutlet == site.Tile).IsTrue();

        other.Get<Engulfer>().EngulfingSize = 0;
        Think(MicrobeSignalCommand.FleeFromMe);
        AssertThat(control.LookAtPoint.Z).IsLess(edge.Z);

        // Keep the escape heading while sulfide exposure is dangerous.
        cell.Get<OrganelleContainer>().HydrogenSulfideProtection = false;
        var bag = cell.Get<CompoundStorage>().Compounds;
        bag.AddCompound(Sulfide, 1, true);
        AssertThat(bag.GetCompoundAmount(Sulfide)).IsGreater(Constants.HYDROGEN_SULFIDE_DAMAGE_THESHOLD);
        Think(MicrobeSignalCommand.None);
        AssertThat(control.LookAtPoint.Z).IsLess(edge.Z);
        bag.TakeCompound(Sulfide, bag.GetCompoundAmount(Sulfide));

        // A routine signal beyond the edge cannot pull a resident out of the habitat.
        other.Get<WorldPosition>().Position = edge + Vector3.Forward * 20;
        Think(MicrobeSignalCommand.MoveToMe);
        AssertThat(control.LookAtPoint).IsEqual(site.Outlet);
        AssertThat(control.MovementDirection.Z).IsGreater(0.0f);

        // A displaced cell follows the outlet as it drifts, even without the player moving.
        cell.Get<WorldPosition>().Position = edge + Vector3.Forward * 6;
        var flow = water.CurrentAt(game, site.Outlet);
        water.Tick(1);
        spawning.PrepareHabitats(null);
        var moved = site.Outlet + new Vector3(flow.X, 0, flow.Y);
        AssertThat(moved).IsNotEqual(site.Outlet);
        Think(MicrobeSignalCommand.MoveToMe);
        AssertThat(control.LookAtPoint).IsEqual(moved);
        AssertThat(control.MovementDirection.Z).IsGreater(0.0f);
    }

    [TestCase]
    public void HomePreferenceUsesPopulationSharesAndRequiresAnActualVisit()
    {
        var game = NewWorld();
        var patch = game.Map.CurrentPatch!;
        var species = game.PlayerSpecies;
        using var water = new Water();
        water.Start(patch, game);
        var heat = new VentHeatField();
        heat.Update(Vector3.Zero, water.Walls, null, 0);
        var densities = patch.CurrentSnapshot.HabitatDensities;
        densities[(species.ID, null)] = 5;
        densities[(species.ID, "blackSmoker")] = 100;
        var habitats = MicrobeSpawnHabitats.Create(patch, water.Sources, water.Walls)!;
        habitats.Prepare(Vector2I.Zero, heat);
        var position = new WorldPosition(VentGeology.Chimney(Vector2I.Zero));
        var ai = default(MicrobeAI);
        var control = new MicrobeControl(position.Position);
        control.SetMoveSpeed(1);

        // 100 in 1% of patch water is still less than 5 in the general environment.
        MicrobeAISystem.StayNearHome(habitats, species.ID, ref ai, ref position, ref control, false);
        AssertThat(ai.HomeOutlet.HasValue).IsFalse();

        densities[(species.ID, "blackSmoker")] = 1000;
        habitats = MicrobeSpawnHabitats.Create(patch, water.Sources, water.Walls)!;
        habitats.Prepare(Vector2I.Zero, heat);
        var outside = new WorldPosition(Vector3.Zero);
        MicrobeAISystem.StayNearHome(habitats, species.ID, ref ai, ref outside, ref control, false);
        AssertThat(ai.HomeOutlet.HasValue).IsFalse();

        // In the interior the cell continues foraging normally.
        var forage = position.Position + Vector3.Forward * 30;
        control.LookAtPoint = forage;
        MicrobeAISystem.StayNearHome(habitats, species.ID, ref ai, ref position, ref control, false);
        AssertThat(ai.HomeOutlet == Vector2I.Zero).IsTrue();
        AssertThat(control.LookAtPoint).IsEqual(forage);
        control.SetMoveSpeed(0);
        MicrobeAISystem.StayNearHome(habitats, species.ID, ref ai, ref outside, ref control, false);
        AssertThat(control.MovementDirection).IsEqual(Vector3.Zero);
        AssertThat(control.LookAtPoint).IsEqual(forage);
    }

    [TestCase]
    public void ResidentsRememberTheirOutletAcrossSaves()
    {
        using var world = new MicrobeWorldSimulation();
        world.ResolveNodeReferences();
        var tile = new Vector2I(-7, 3);
        world.EntitySystem.Create(new MicrobeAI
        {
            HomeOutlet = tile,
            FocusedPrey = Entity.Null,
            RespondingToMateCallFrom = Entity.Null,
        });

        var manager = new ThriveArchiveManager();
        using var data = new MemoryStream();
        using var writer = new SArchiveMemoryWriter(data, manager, false);
        manager.OnStartNewWrite(writer);
        writer.WriteObject(world);
        manager.OnFinishWrite(writer);

        data.Position = 0;
        using var reader = new SArchiveMemoryReader(data, manager);
        manager.OnStartNewRead(reader);
        using var loaded = ((ISArchiveReader)reader).ReadObject<MicrobeWorldSimulation>();
        manager.OnFinishRead(reader);
        var cells = new List<Entity>();
        loaded.EntitySystem.Query(new QueryDescription().WithAll<MicrobeAI>(), cells.Add);
        AssertThat(cells.Single().Get<MicrobeAI>().HomeOutlet == tile).IsTrue();
    }

    [TestCase]
    public void ADriftingSpawnSiteUsesTheSavedPositionOnlyOnce()
    {
        var game = NewWorld();
        var patch = game.Map.Patches.Values.First(p => p.BiomeType == BiomeType.Coastal);
        using var water = new Water();
        water.Start(patch, game);
        var field = water.Sources.Groups.Single();
        var site = field.Active.Single(s => s.Tile == Vector2I.Zero);
        var moved = site.Outlet + Vector3.Right * (2 * field.Radius + 4);
        field.Seen[site.Tile].Position = moved;
        var positions = new List<(Vector2I Tile, Vector2 Point)>();
        field.CollectPositions(Vector2.Zero, 400, positions);
        AssertThat(positions.Single(p => p.Tile == site.Tile).Point).IsEqual(new Vector2(moved.X, moved.Z));
        AssertThat(positions.Any(p => p.Point == new Vector2(site.Outlet.X, site.Outlet.Z))).IsFalse();
    }

    [TestCase]
    public async Task MaintenanceSamplesOnePositionWhenPhysicsMovesACellIntoAVent()
    {
        var tree = (SceneTree)Engine.GetMainLoop();
        var root = new Node3D();
        tree.Root.AddChild(root);
        using var simulation = new MicrobeWorldSimulation { RunAI = false };
        try
        {
            var game = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 });
            var patch = game.GameWorld.Map.CurrentPatch!;
            var environment = PredationMotilityTests.SetUpSeafloor(game, patch, simulation, root);
            var sources = simulation.CloudSystem.Sulfide;
            sources.SetPatch(simulation.CloudSystem, patch, game.GameWorld);
            var habitats = MicrobeSpawnHabitats.Create(patch, sources, simulation.MicrobeTerrainSystem.Walls)!;
            simulation.SpawnSystem.Habitats = habitats;
            SpawnHelpers.SpawnMicrobe(simulation, environment, game.GameWorld.PlayerSpecies, Vector3.Zero, false,
                GameteType.All);
            simulation.ProcessDelaySpawnedEntitiesImmediately();
            var cell = simulation.FindFirstEntityWithComponent<PlayerMarker>();
            var tolerances = MicrobeEnvironmentalToleranceCalculations.CalculateTolerances(
                (MicrobeSpecies)game.GameWorld.PlayerSpecies, patch.Biome);
            cell.Get<MicrobeEnvironmentalEffects>().ApplyMaintenance(
                MicrobeEnvironmentalToleranceCalculations.ResolveToleranceValues(tolerances));
            for (int i = 0; i < 120; ++i)
            {
                await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
                PredationMotilityTests.Advance(simulation);
                if (cell.Get<Physics>().Body != null && float.IsFinite(simulation.SampleTemperatureAt(Vector3.Zero)))
                    break;
            }

            var start = cell.Get<WorldPosition>().Position;
            var mouth = VentGeology.Chimney(Vector2I.Zero);
            AssertThat(habitats.PhAt(start)).IsEqual(7.8f);
            AssertThat(habitats.PhAt(mouth)).IsEqual(5.5f);

            // Physics publishes the new position between heat collection and ATP withdrawal.
            var body = cell.Get<Physics>().Body ?? throw new InvalidOperationException("Missing player body");
            simulation.PhysicalWorld.SetBodyPositionAndRotation(body, mouth, Quaternion.Identity);
            PredationMotilityTests.Advance(simulation);
            var account = cell.Get<CompoundStorage>().Compounds.FlowAccount!;
            AssertThat(cell.Get<WorldPosition>().Position).IsEqual(mouth);
            AssertThat(account.LastPh!.Value.Water).IsEqual(7.8f);
            AssertThat(account.LastTemperature!.Value.Water).IsEqual(simulation.SampleTemperatureAt(start));

            PredationMotilityTests.Advance(simulation);
            AssertThat(account.LastPh!.Value.Water).IsEqual(5.5f);
            AssertThat(account.LastTemperature!.Value.Water).IsEqual(simulation.SampleTemperatureAt(mouth));
        }
        finally
        {
            simulation.FreeNodeResources();
            root.Free();
        }
    }

    [TestCase]
    public void MaintenanceFollowsTheCellsWaterBeforeTheFirstCensus()
    {
        var game = NewWorld();
        var patch = game.Map.CurrentPatch!;
        using var water = new Water();
        water.Start(patch, game);
        var heat = new VentHeatField();
        heat.Update(Vector3.Zero, water.Walls, null, 0);
        var habitats = MicrobeSpawnHabitats.Create(patch, water.Sources, water.Walls)!;
        habitats.Prepare(Vector2I.Zero, heat);
        AssertThat(habitats.HasCensus(game.PlayerSpecies.ID)).IsFalse();
        AssertThat(habitats.PhAt(VentGeology.Chimney(Vector2I.Zero))).IsEqual(5.5f);
        var samples = new Dictionary<float, Vector3>();
        for (int z = -256; z < 256; z += 2)
        {
            for (int x = -256; x < 256; x += 2)
            {
                var point = new Vector3(x + 1, 0, z + 1);
                samples.TryAdd(habitats.PhAt(point), point);
            }
        }

        using var world = new TestWorldSimulation();
        SpawnHelpers.SpawnMicrobe(world, new DummyMicrobeSpawnEnvironment(), game.PlayerSpecies, Vector3.Zero, false,
            GameteType.All);
        world.ProcessAll(0);
        var cells = new List<Entity>();
        world.EntitySystem.Query(new QueryDescription().WithAll<SpeciesMember>(), cells.Add);
        var cell = cells.Single();
        var bag = cell.Get<CompoundStorage>().Compounds;
        bag.FlowAccount = new CompoundFlowAccount();
        using var sampler = new MicrobeHeatAccumulationSystem(world.EntitySystem);
        sampler.SetWater(habitats, patch.Biome.Ph);
        using var system = new OsmoregulationAndHealingSystem(world.EntitySystem);
        system.SetWorld(game);
        AssertThat(SpendAt(5.5f)).IsEqualApprox(1.25f, 0.00001f);
        AssertThat(SpendAt(7.0f)).IsEqualApprox(1.325f, 0.00001f);
        AssertThat(SpendAt(7.8f)).IsEqualApprox(1.445f, 0.00001f);
        AssertThat(SpendAt(9.5f)).IsEqualApprox(1.55f, 0.00001f);
        AssertThat(SpendAt(5.5f)).IsEqualApprox(1.25f, 0.00001f);

        // Use the same cell and cache while the water warms. A thermoplast is unnecessary.
        var tolerances = MicrobeEnvironmentalToleranceCalculations.ResolveToleranceValues(
            MicrobeEnvironmentalToleranceCalculations.CalculateTolerances((MicrobeSpecies)game.PlayerSpecies,
                patch.Biome));
        cell.Get<MicrobeEnvironmentalEffects>().ApplyMaintenance(tolerances);
        AssertThat(SpendAt(5.5f, 118)).IsEqualApprox(1.325f, 0.00001f);
        AssertThat(SpendAt(9.5f, 118)).IsEqualApprox(1.7f, 0.00001f);
        AssertThat(bag.FlowAccount.LastTemperature!.Value.Water).IsEqual(118.0f);
        AssertThat(SpendAt(5.5f, 98)).IsEqualApprox(1.25f, 0.00001f);

        float SpendAt(float ph, float? temperature = null)
        {
            cell.Get<WorldPosition>().Position = samples[ph];
            sampler.Update(0.25f);
            if (temperature.HasValue)
                cell.Get<CellProperties>().WaterTemperature = temperature;

            bag.Compounds[Compound.ATP] = 5;
            cell.Get<Health>().HealthRegenCooldown = 1;
            system.Update(0.25f);
            AssertThat(bag.FlowAccount.LastPh == (ph, 5.5f)).IsTrue();
            return 4 * (5 - bag.GetCompoundAmount(Compound.ATP));
        }
    }

    [TestCase]
    public void ThermalSpawnAreasIncludeTheVisibleTailAndKeepDistinctCommunities()
    {
        var game = NewWorld();
        var patch = game.Map.CurrentPatch!;
        var species = game.PlayerSpecies;
        patch.CurrentSnapshot.HabitatDensities[(species.ID, "blackSmoker")] = 1000;
        using var water = new Water();
        water.Start(patch, game);
        var heat = new VentHeatField();
        heat.Update(Vector3.Zero, water.Walls, null, 0);
        var habitats = MicrobeSpawnHabitats.Create(patch, water.Sources, water.Walls)!;
        habitats.Prepare(Vector2I.Zero, heat);
        var mouth = VentGeology.Chimney(Vector2I.Zero);
        int hot = habitats.HabitatAt(mouth);
        AssertThat(hot).IsGreater(0);
        habitats.SelectSector(Vector3.Zero);
        AssertThat(habitats.ExpectedGroups(species.ID, 1, hot)).IsGreater(0.0);
        for (int i = 0; i < habitats.Count; ++i)
        {
            if (i != hot)
                AssertThat(habitats.ExpectedGroups(species.ID, 1, i)).IsEqual(0.0);
        }

        bool beyondCore = false;
        var found = new HashSet<int>();
        for (int z = -256; z < 256; z += 2)
        {
            for (int x = -256; x < 256; x += 2)
            {
                var point = new Vector3(x + 1, 0, z + 1);
                if (heat.Sample(point) <= 0)
                    continue;

                int index = habitats.HabitatAt(point);
                found.Add(index);
                if (point.DistanceTo(mouth) is > 13 and < 23 && index == hot)
                    beyondCore = true;
            }
        }

        AssertThat(found.Contains(0)).IsFalse();
        AssertThat(found.Count).IsEqual(3);
        AssertThat(beyondCore).IsTrue();
    }

    [TestCase]
    public void MixedSourcesPartitionTheSameStockRegardlessOfOutletCount()
    {
        var game = NewWorld();
        var patch = Sample("default", BiomeType.Epipelagic, new()
        {
            ["diffuse"] = new()
            {
                AbstractOnly = true, InputsPerDay = new() { [Sulfide] = 0.5 },
            },
            ["first"] = new()
            {
                SourcesPerScreen = 2, RenewalPerDay = 0.01, FocusedFraction = 1,
                InputsPerDay = new() { [Sulfide] = 0.1 },
            },
            ["second"] = new()
            {
                SourcesPerScreen = 8, RenewalPerDay = 0.01, FocusedFraction = 0.5,
                InputsPerDay = new() { [Sulfide] = 0.2 },
            },
        });
        MarineChemistry.SetStock(patch, Sulfide, 1);
        var plume = MarineChemistry.Distribute(game, patch).Sulfide;
        AssertThat(MarineChemistry.Sources(patch).Input.Sulfide).IsEqualApprox(0.8, 1e-12);
        AssertThat(plume.FocusedInput).IsEqualApprox(0.2, 1e-12);
        var habitats = AutoEvo.HabitatResources.Partition(game, patch);
        var first = habitats.Single(h => h.Name == "first");
        var second = habitats.Single(h => h.Name == "second");
        var background = habitats.Single(h => h.Name == null);
        AssertThat(background.Area).IsEqualApprox(0.9, 1e-12);
        AssertThat(background.Water[Sulfide].Input).IsEqualApprox(0.6, 1e-12);
        AssertThat(first.Water[Sulfide].Concentration - plume.Background)
            .IsEqualApprox(4 * (second.Water[Sulfide].Concentration - plume.Background), 1e-10);
        using var water = new Water();
        water.Start(patch, game);
        var fields = water.Sources.Groups;
        AssertThat(fields.Count).IsEqual(2);
        AssertThat(fields[0].Spacing).IsEqual(2 * fields[1].Spacing);
        AssertThat(fields[0].Doses[1].Discharge).IsEqual(4 * fields[1].Doses[1].Discharge);
        double grid = fields[0].Doses[1].Excess * 2 + fields[1].Doses[1].Excess * 8;
        var calibration = SimulationParameters.GetCompound(Sulfide).Physical;
        AssertThat(calibration.ToAttomoles(grid * Constants.ABSORPTION_RATIO) / 1e6)
            .IsEqualApprox(plume.Excess * 0.01, 1e-7);
    }

    [TestCase(0.0f)]
    [TestCase(0.999f)]
    [TestCase(1.0f)]
    public void SulfideWithdrawalMatchesStoredAndReportedMaterial(float initial)
    {
        using var water = new Water();
        var position = Vector3.Right * water.Clouds.Resolution;
        const double doseInPmol = 0.001;
        float gridDose = (float)(SimulationParameters.GetCompound(Sulfide).Physical.FromAttomoles(
            doseInPmol * 1e6) / Constants.ABSORPTION_RATIO);
        AssertThat(water.Clouds.AddCloud(Sulfide, gridDose, position)).IsTrue();

        var bag = new CompoundBag(1);
        bag.SetUseful(Sulfide);
        bag.AddCompound(Sulfide, initial);
        var account = new CompoundFlowAccount();
        bag.FlowAccount = account;
        account.BeginTick(bag, 1);
        water.Clouds.AbsorbCompounds(position, 3, bag, null, 1, 1);
        account.BeginTick(bag, 1);

        double removed = gridDose - water.Total();
        float stored = bag.GetCompoundAmount(Sulfide) - initial;
        if (initial >= 1)
        {
            AssertThat(removed).IsEqual(0.0);
            AssertThat(stored).IsEqual(0.0f);
            AssertThat(account.Rates.Count).IsEqual(0);
            return;
        }

        AssertThat(stored).IsGreater(0.0f);
        AssertThat(stored).IsLessEqual(1 - initial);
        AssertThat(account.Rates[(Sulfide, "FLOW_ABSORPTION", true)].Actual).IsEqualApprox(stored, 0.0000001f);
        AssertThat(account.Net[Sulfide]).IsEqualApprox(stored, 0.0000001f);

        // The excess deposited into the grid has the same molecular scale as the absorbing bag.
        var calibration = SimulationParameters.GetCompound(Sulfide).Physical;
        double expected = calibration.ToAttomoles(removed * Constants.ABSORPTION_RATIO);
        AssertThat(Math.Abs(calibration.ToAttomoles(stored) - expected)).IsLess(0.0002);
        AssertThat(removed).IsLessEqual((double)gridDose);
    }

    [TestCase]
    public void ImportedSulfideIsFiniteAndReseedsOnlyAfterAnEditorJump()
    {
        using var water = new Water();
        var patch = Sample("default", BiomeType.Epipelagic);
        var game = NewWorld();
        MarineChemistry.SetStock(patch, Sulfide, 0.4);
        double stock = MarineChemistry.Stock(patch, Sulfide);
        water.Start(patch, game);
        AssertThat(water.Total()).IsEqual(0.0);
        AssertThat(water.Sources.Nearby.Count).IsEqual(0);
        var bag = new CompoundBag(100);
        bag.SetUseful(Sulfide);
        var totals = new Dictionary<Compound, float>();
        water.Clouds.AbsorbCompounds(Vector3.Zero, 2, bag, totals, 100, 1);
        float expected = bag.GetCompoundAmount(Sulfide);
        AssertThat(expected).IsGreater(0.0f);
        AssertThat(expected).IsEqual(totals[Sulfide]);

        // A second absorber cannot use an exhausted sample. Empty bags and a reload do not refill it.
        bag.ClearCompounds();
        bag.SetUseful(Sulfide);
        using var loaded = new Water(water.Clouds);
        loaded.Start(patch, game);
        loaded.Clouds.AbsorbCompounds(Vector3.Zero, 2, bag, null, 1, 1);
        AssertThat(bag.GetCompoundAmount(Sulfide)).IsEqual(0.0f);
        ++game.PlayerSpecies.Generation;
        loaded.Start(patch, game);
        loaded.Clouds.AbsorbCompounds(Vector3.Zero, 2, bag, null, 100, 1);
        AssertThat(bag.GetCompoundAmount(Sulfide)).IsEqual(expected);
        AssertThat(MarineChemistry.Stock(patch, Sulfide)).IsEqual(stock);
    }

    [TestCase]
    public void NonVentMineralsNeverCreateSeepsAndImportedSulfideIsBackground()
    {
        using var water = new Water();
        var game = NewWorld();
        var patches = new[]
        {
            Sample("seafloor", BiomeType.Seafloor),
            Sample("underwater_cave", BiomeType.Cave),
            Sample("estuary", BiomeType.Estuary),
        };

        foreach (var patch in patches)
        {
            // Keep the template's sulfur deposits, even when there is no dissolved sulfide.
            MarineChemistry.SetStock(patch, Sulfide, 0);
            ++game.PlayerSpecies.Generation;
            water.Start(patch, game);
            water.Tick(60);
            AssertThat(water.Total()).IsEqual(0.0);
            AssertThat(water.Sources.Nearby.Count).IsEqual(0);

            MarineChemistry.SetStock(patch, Sulfide, 1);
            ++game.PlayerSpecies.Generation;
            water.Start(patch, game);
            float initial = water.Sources.Channels[1].Background;
            AssertThat(initial).IsGreater(0.0f);
            AssertThat(water.Sources.Nearby.Count).IsEqual(0);
            water.Tick(60);
            AssertThat(water.Total()).IsEqual(0.0);

            MarineChemistry.SetStock(patch, Sulfide, 8);
            ++game.PlayerSpecies.Generation;
            water.Start(patch, game);
            var channel = water.Sources.Channels[1];
            AssertThat(channel.Background).IsEqual(initial * 8);
            AssertThat(channel.Excess).IsEqual(0.0f);
            AssertThat(channel.Discharge).IsEqual(0.0f);
        }
    }

    [TestCase]
    public void VentMineralRunoffSurvivesReloadWithoutDuplicatingOpeningOrRefillingOnReturn()
    {
        using var water = new Water();
        var patch = Sample("aavolcanic_vent", BiomeType.Vents);
        MarineChemistry.SetStock(patch, Sulfide, 0);
        var game = NewWorld();
        water.Start(patch, game);
        water.Tick(13.25f);
        double before = water.Total();
        double total = water.Sources.Nearby.Count * SulfideSources.MineralRunoff(patch, 1);
        AssertThat(before).IsGreater(0.0);
        AssertThat(before).IsLess(total);
        using var loaded = new Water(water.Clouds);
        loaded.Start(patch, game);
        AssertThat(loaded.Total()).IsEqual(before);
        water.Tick(0.25f);
        loaded.Tick(0.25f);
        AssertThat(loaded.Total()).IsEqual(water.Total());
        loaded.Tick(100);
        AssertThat(Math.Abs(loaded.Total() - total)).IsLess(1.0);

        var site = loaded.Sources.Nearby.First(s => s.Tile == Vector2I.Zero);
        loaded.Tick(1, Vector3.Right * 240);
        loaded.Clouds.EmptyAllClouds();
        loaded.Tick(10);
        AssertThat(loaded.Sources.Remaining(site)).IsEqual(0.0f);
        AssertThat(loaded.Clouds.AmountAvailable(Sulfide, site.Seep, 1)).IsEqual(0.0f);

        game.WorldSettings.HydrogenSulfideLevel = WorldGenerationSettings.CompoundLevel.None;
        ++game.PlayerSpecies.Generation;
        loaded.Start(patch, game);
        loaded.Tick(60);
        AssertThat(loaded.Total()).IsEqual(0.0);
    }

    [TestCase]
    public void VentDischargeReturnsToAccessibleChimneysAndFeedsTheActualCloudChannel()
    {
        using var simulation = new MicrobeWorldSimulation();
        simulation.ResolveNodeReferences();
        var game = NewWorld();
        var patch = game.Map.CurrentPatch!;
        patch.Biome.ModifyChunksDensitiesByCompound(Sulfide, 0);
        var terrain = simulation.MicrobeTerrainSystem;
        terrain.SetPatch(patch);
        terrain.PrepareWalls(simulation, Vector3.Zero);
        using var water = new Water();
        water.Walls = terrain.Walls;
        water.Start(patch, game);
        var sites = water.Sources.Nearby;
        var outlet = sites.Single(s => s.Tile == Vector2I.Zero).Outlet;
        AssertThat(outlet).IsEqual(new Vector3(17, 0, -10));
        AssertThat(sites.All(s => !VentGeology.IsSolid(s.Outlet) && !VentGeology.IsSolid(s.Seep))).IsTrue();
        water.Clouds.EmptyAllClouds();
        water.Tick(3);
        double maximum = sites.Count * water.Sources.Channels[1].Discharge * 3;
        AssertThat(Math.Abs(water.Total() - maximum)).IsLess(0.1);
        float core = water.Clouds.AmountAvailable(Sulfide, outlet, 1);
        AssertThat(core).IsGreater(water.Clouds.AmountAvailable(Sulfide, outlet + Vector3.Right * 8, 1));
        water.Clouds.ToggleChemicalView();
        var bag = new CompoundBag(100);
        bag.SetUseful(Sulfide);
        water.Clouds.AbsorbCompounds(outlet, 2, bag, null, 1, 1);
        AssertThat(bag.GetCompoundAmount(Sulfide)).IsGreater(0.0f);
        AssertThat(water.Clouds.AmountAvailable(Sulfide, outlet, 1)).IsLess(core);
    }

    private static Patch Sample(string name, BiomeType type, Dictionary<string, Microbiome>? sources = null)
    {
        var template = SimulationParameters.Instance.GetBiome(name);
        if (sources != null)
        {
            template = new Biome
            {
                Name = template.Name,
                Panorama = template.Panorama,
                Icon = template.Icon,
                Background = template.Background,
                Conditions = (BiomeConditions)template.Conditions.Clone(),
                MixingPerDay = template.MixingPerDay,
                Microbiomes = sources,
            };
            template.Check(name);
        }

        return new Patch(new LocalizedString("Test"), 1, template, type,
            new PatchSnapshot((BiomeConditions)template.Conditions.Clone(), template.Background), 101);
    }

    private static GameWorld NewWorld()
    {
        return GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 }).GameWorld;
    }

    private sealed class Water : IDisposable
    {
        private readonly Arch.Core.World world = ThriveWorld.Create();
        private readonly FluidCurrentsSystem currents;

        public Water(CompoundCloudSystem? saved = null)
        {
            currents = new FluidCurrentsSystem(world, 0);
            Clouds._Ready();
            if (saved != null)
            {
                var manager = new ThriveArchiveManager();
                using var data = new MemoryStream();
                using var writer = new SArchiveMemoryWriter(data, manager, false);
                manager.OnStartNewWrite(writer);
                saved.WritePropertiesToArchive(writer);
                manager.OnFinishWrite(writer);
                data.Position = 0;
                using var reader = new SArchiveMemoryReader(data, manager);
                manager.OnStartNewRead(reader);
                Clouds.ReadPropertiesFromArchive(reader, saved.CurrentArchiveVersion);
                manager.OnFinishRead(reader);
            }

            Clouds.Init(currents);
            foreach (var plane in Clouds.GetChildren().Cast<CompoundCloudPlane>())
                plane._Ready();
        }

        public VentWalls Walls { get; set; } = new();
        public CompoundCloudSystem Clouds { get; } = new();
        public SulfideSources Sources => Clouds.Sulfide;

        public void Start(Patch patch, GameWorld game)
        {
            Sources.SetPatch(Clouds, patch, game);
            Tick(0);
        }

        public Vector2 CurrentAt(GameWorld game, Vector3 position)
        {
            currents.SetWorld(game);
            currents.BeforeUpdate(1);
            return currents.VelocityAt(new Vector2(position.X, position.Z));
        }

        public void Tick(float delta, Vector3 position = default)
        {
            Clouds.ReportPlayerPosition(position);
            Sources.Update(Clouds, position, Walls, currents, delta);
        }

        public double Total()
        {
            var plane = Clouds.GetChildren().Cast<CompoundCloudPlane>().Single(c => c.HandlesCompound(Sulfide));
            int slot = Array.IndexOf(plane.Compounds, Sulfide);
            return plane.Density.Sum(d => (double)d[slot]);
        }

        public void Dispose()
        {
            currents.Dispose();
            Clouds.Free();
            world.Dispose();
        }
    }
}
