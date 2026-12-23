using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
    public void StationaryCellsShareOnlyTheRenewedBackgroundEvenAtZeroCloudEfficiency()
    {
        var game = NewWorld();
        var patch = game.Map.Patches.Values.First(p => p.BiomeType == BiomeType.Epipelagic);
        using var water = new Water();
        water.Start(patch, game);
        var bag = new CompoundBag(100000);
        foreach (var channel in water.Sources.Channels)
            bag.SetUseful(channel.Compound);

        water.Clouds.AbsorbCompounds(Vector3.Zero, 2, bag, null, 1, 0);
        foreach (var channel in water.Sources.Channels)
        {
            AssertThat(channel.Excess).IsEqual(0.0f);
            AssertThat(bag.GetCompoundAmount(channel.Compound)).IsEqual(channel.Background);
        }

        water.Tick(1);
        var second = new CompoundBag(100000);
        foreach (var channel in water.Sources.Channels)
            second.SetUseful(channel.Compound);

        water.Clouds.AbsorbCompounds(Vector3.Zero, 2, second, null, 1, 0);
        foreach (var channel in water.Sources.Channels)
        {
            AssertThat(second.GetCompoundAmount(channel.Compound))
                .IsEqual(Math.Min(channel.Background, channel.Renewal));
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
        using var brain = new MicrobeAISystem(water.Clouds, environment.DaylightInfo, world, environment, spawning,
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
        water.Clouds.AbsorbCompounds(Vector3.Zero, 2, bag, totals, 1, 0);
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
        loaded.Clouds.AbsorbCompounds(Vector3.Zero, 2, bag, null, 1, 1);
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
        terrain.PrepareVentWalls(simulation, Vector3.Zero);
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
