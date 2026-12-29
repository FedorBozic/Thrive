using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Arch.Core;
using Arch.Core.Extensions;
using AutoEvo;
using Components;
using GdUnit4;
using Godot;
using Systems;
using Xoshiro.PRNG64;
using static GdUnit4.Assertions;
using Environment = System.Environment;

/// <summary>
///   One AI hunter and one AI target in an otherwise empty water sample. Compare the injector's
///   opening schedule before prey allocation with live encounters up to the first death.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class PredationMotilityTests
{
    internal const int InjectorVersion = 8;

    private const float Step = ContractileInjectorTests.Session.Delta;
    private const int Grid = 6;
    private const int CloseTrials = 12;

    [TestCase("passive")]
    [TestCase("flagellum")]
    [TestCase("crawl")]
    public void MeasureStraightTravel(string mode)
    {
        MeasureLane(Design(mode, true), mode, mode == "crawl", Vector3.Forward);
    }

    [TestCase("rest", "rest")]
    [TestCase("rest", "passive")]
    [TestCase("rest", "flagellum")]
    [TestCase("rest", "crawl")]
    [TestCase("passive", "rest")]
    [TestCase("passive", "passive")]
    [TestCase("passive", "flagellum")]
    [TestCase("passive", "crawl")]
    [TestCase("flagellum", "rest")]
    [TestCase("flagellum", "passive")]
    [TestCase("flagellum", "flagellum")]
    [TestCase("flagellum", "crawl")]
    [TestCase("crawl", "rest")]
    [TestCase("crawl", "passive")]
    [TestCase("crawl", "flagellum")]
    [TestCase("crawl", "crawl")]
    public void MeasureInjectorPursuit(string hunter, string prey)
    {
        var game = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 });
        var world = game.GameWorld;
        var patch = world.Map.Patches.Values.First(p => p.BiomeType == BiomeType.Seafloor);
        world.Map.CurrentPatch = patch;
        foreach (var resident in patch.SpeciesInPatch.Keys.ToList())
            patch.RemoveSpecies(resident);

        var attacker = Design(hunter, true);
        var target = Design(prey, false);
        double density = 1 / SulfideSources.Volume;
        patch.AddSpecies(attacker, density);
        patch.AddSpecies(target, density);
        Forecast(world, patch, attacker, target, hunter, prey);

        // A short close encounter exercises the entire live setup in the regular test suite.
        var panel = Environment.GetEnvironmentVariable("THRIVE_MOTILITY_TRIALS");
        if (panel is "injector-update" or "atp-update" or "wound-update" or "current-update")
            return;

        bool full = panel is "glucose" or "powered" or "still";
        int trials = full ? Grid * Grid + CloseTrials : 1;
        for (int i = 0; i < trials; ++i)
        {
            int seed = 101 + i;
            var random = new XoShiRo256starstar(seed);
            bool close = i < CloseTrials;
            Vector3 offset;
            if (close)
            {
                offset = Vector3.Forward.Rotated(Vector3.Up, MathF.Tau * i / CloseTrials) * 6;
            }
            else
            {
                // One jittered location per square. Keep the same bearing, position and AI seed
                // across all sixteen treatments. Never start in striking range.
                offset = GridOffset(i - CloseTrials, random);
            }

            RunEncounter(game, patch, attacker, target, seed, offset, random, panel == "still",
                (simulation, shooter, victim) => Observe(simulation, shooter, victim, hunter, prey, seed, close,
                    offset, full ? 60 : 5, panel == "powered", panel == "still"));
        }
    }

    [TestCase("Cave", "flagellum")]
    [TestCase("Cave", "crawl")]
    [TestCase("Vents", "flagellum")]
    [TestCase("Vents", "crawl")]
    [TestCase("Tidepool", "flagellum")]
    [TestCase("Tidepool", "crawl")]
    [TestCase("Seafloor", "flagellum")]
    [TestCase("Seafloor", "crawl")]
    [TestCase("Estuary", "flagellum")]
    [TestCase("Estuary", "crawl")]
    [TestCase("Coastal", "flagellum")]
    [TestCase("Coastal", "crawl")]
    public void MeasureBiomeCurrents(string habitat, string prey)
    {
        const string hunter = "flagellum";
        var panel = Environment.GetEnvironmentVariable("THRIVE_MOTILITY_TRIALS");
        if (panel is not ("biome-currents" or "biome-smoke" or "current-update"))
            return;

        var game = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 });
        var world = game.GameWorld;
        var type = Enum.Parse<BiomeType>(habitat);
        var patch = world.Map.Patches.Values.First(p => p.BiomeType == type);
        world.Map.CurrentPatch = patch;
        foreach (var resident in patch.SpeciesInPatch.Keys.ToList())
            patch.RemoveSpecies(resident);

        var attacker = Design(hunter, true);
        var target = Design(prey, false);
        patch.AddSpecies(attacker, 1 / SulfideSources.Volume);
        patch.AddSpecies(target, 1 / SulfideSources.Volume);

        // Every habitat gets a paired still control. Repeat the full range of strengths
        // on one bed to isolate impulse amplitude from the current pattern and terrain.
        float native = patch.BiomeTemplate.WaterCurrents.Speed;
        float[] speeds = type == BiomeType.Seafloor ? [0, 0.5f, 0.8f, native, 3, 4] : [0, native];
        int samples = panel switch
        {
            "biome-currents" => Grid * Grid,
            "biome-smoke" => 1,
            _ => 0,
        };
        foreach (float speed in speeds)
        {
            Forecast(world, patch, attacker, target, hunter, prey, speed);
            for (int square = 0; square < samples; ++square)
            {
                int seed = 213 + square;
                var random = new XoShiRo256starstar(seed);
                var offset = GridOffset(square, random);
                RunEncounter(game, patch, attacker, target, seed, offset, random, speed == 0,
                    (simulation, shooter, victim) => Observe(simulation, shooter, victim, hunter, prey, seed,
                        false, offset, 60, false, speed == 0, speed), speed);
            }
        }
    }

    internal static void RunEncounter(GameProperties game, Patch patch, MicrobeSpecies attacker, MicrobeSpecies target,
        int seed, Vector3 offset, XoShiRo256starstar random, bool still,
        Action<MicrobeWorldSimulation, Entity, Entity> observe, float? currentSpeed = null)
    {
        var centre = new Vector3(random.Next(-100, 101), 0, random.Next(-100, 101));
        var root = new Node3D();
        ((SceneTree)Engine.GetMainLoop()).Root.AddChild(root);
        using var simulation = new MicrobeWorldSimulation { RunAI = false };
        try
        {
            var environment = SetUpSeafloor(game, patch, simulation, root);
            var terrain = simulation.MicrobeTerrainSystem;
            if (terrain.HasWalls)
            {
                // Move the pair together, retaining its distance, headings and AI seed.
                var placement = new XoShiRo256starstar(seed);
                for (int attempt = 0; ; ++attempt)
                {
                    terrain.PrepareWalls(simulation, centre);
                    if (!terrain.IsPositionBlocked(centre, 3) && !terrain.IsPositionBlocked(centre + offset, 3))
                        break;

                    if (attempt >= 256)
                        throw new InvalidOperationException($"No free starting positions in {patch.BiomeType}: {seed}");

                    centre = new Vector3(placement.Next(-180, 181), 0, placement.Next(-180, 181));
                }
            }

            simulation.ReportPlayerPosition(centre + Vector3.Up);
            simulation.OverrideMicrobeAIRandomSeed(seed);
            Spawn(attacker, centre);
            Spawn(target, centre + offset);
            simulation.ProcessDelaySpawnedEntitiesImmediately();
            var cells = new List<Entity>();
            simulation.EntitySystem.Query(new QueryDescription().WithAll<MicrobeAI, SpeciesMember>(), cells.Add);
            AssertThat(cells.Count).IsEqual(2);

            // Keep the observer one unit above the plane and outside both sound radii even
            // during setup. Reloading audio across short-lived worlds can race Godot's GC.
            foreach (var cell in cells)
                cell.Get<SoundEffectPlayer>().AbsoluteMaxDistanceSquared = 0.25f;

            for (int tick = 0; tick < 5; ++tick)
                Advance(simulation);

            var shooter = cells.Single(c => c.Get<SpeciesMember>().ID == attacker.ID);
            var victim = cells.Single(c => c.Get<SpeciesMember>().ID == target.ID);
            Prepare(shooter, centre);
            Prepare(victim, centre + offset);
            simulation.RunAI = true;
            observe(simulation, shooter, victim);

            void Spawn(MicrobeSpecies species, Vector3 point)
            {
                var (commands, _) = SpawnHelpers.SpawnMicrobeWithoutFinalizing(simulation, environment, species,
                    point, true, (null, 0), GameteType.All, out _, random: random);
                SpawnHelpers.FinalizeEntitySpawn(commands, simulation);
            }

            void Prepare(Entity cell, Vector3 point)
            {
                var body = cell.Get<Physics>().Body!;
                var physics = simulation.PhysicalWorld;
                physics.SetBodyPositionAndRotation(body, point, new Quaternion(Vector3.Up, random.NextSingle() *
                    MathF.Tau));
                physics.SetBodyVelocity(body, Vector3.Zero, Vector3.Zero);
                if (still)
                {
                    cell.Get<CurrentAffected>().EffectStrength = -1;
                }
                else if (currentSpeed is { } speed)
                {
                    cell.Get<CurrentAffected>().EffectStrength *= speed / simulation.FluidCurrentsSystem.GetSpeed();
                }

                var bag = cell.Get<CompoundStorage>().Compounds;
                bag.Compounds[Compound.ATP] = bag.GetCapacityForCompound(Compound.ATP);
                bag.Compounds[Compound.Ammonia] = 0;
                bag.Compounds[Compound.Phosphates] = 0;

                cell.Get<MicrobeAI>().TimeUntilNextThink = 0;
                AssertThat(cell.Get<Health>().CurrentHealth).IsEqual(cell.Get<Health>().MaxHealth);
            }
        }
        finally
        {
            simulation.FreeNodeResources();
            root.Free();
        }
    }

    internal static void MeasureLane(MicrobeSpecies design, string mode, bool attach, Vector3 input,
        string? shape = null, bool extraATP = false)
    {
        var game = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 });
        var world = game.GameWorld;
        var patch = world.Map.Patches.Values.First(p => p.BiomeType == BiomeType.Seafloor);
        world.Map.CurrentPatch = patch;
        var cache = new SimulationCache(world.WorldSettings);
        var root = new Node3D();
        ((SceneTree)Engine.GetMainLoop()).Root.AddChild(root);
        using var simulation = new MicrobeWorldSimulation { RunAI = false };
        try
        {
            var environment = SetUpSeafloor(game, patch, simulation, root);
            SpawnHelpers.SpawnMicrobe(simulation, environment, design, Vector3.Zero, false, GameteType.All);
            simulation.ProcessDelaySpawnedEntitiesImmediately();
            var cell = simulation.FindFirstEntityWithComponent<PlayerMarker>();
            for (int i = 0; i < 5; ++i)
                Advance(simulation);

            // Body creation sets the initial current strength from the cell radius.
            cell.Get<CurrentAffected>().EffectStrength = -1;
            var physics = simulation.PhysicalWorld;
            var body = cell.Get<Physics>().Body!;
            physics.SetBodyPositionAndRotation(body, Vector3.Zero, Quaternion.Identity);
            physics.SetBodyVelocity(body, Vector3.Zero, Vector3.Zero);
            cell.Get<MicrobeControl>().LookAtPoint = Vector3.Forward * 1000;
            if (attach)
                simulation.Encrustation.Toggle(cell);

            for (int i = 0; i < 45; ++i)
                Advance(simulation);

            AssertThat(cell.Get<Health>().IsEncrusted).IsEqual(attach);

            // Refilling a small bag each tick can still leave less than one tick of motor demand.
            // Add reserve capacity in the paired control without changing the physical body.
            var bag = cell.Get<CompoundStorage>().Compounds;
            if (extraATP)
                bag.AddSpecificCapacityForCompound(Compound.ATP, 100);

            // Separate acceleration from sustained travel. Hold full input without sprint,
            // strain from earlier pursuits, turns, prey, external current impulses or AI.
            var driver = new Participant(cell);
            var forward = new float[6];
            var startPoint = physics.ReadBodyPosition(body).Position;
            for (int second = 0; second < forward.Length; ++second)
            {
                var start = physics.ReadBodyPosition(body).Position;
                for (int i = 0; i < 1 / Step; ++i)
                {
                    driver.Refill(true);
                    ref var control = ref cell.Get<MicrobeControl>();
                    control.MovementDirection = input;
                    control.LookAtPoint = cell.Get<WorldPosition>().Position + Vector3.Forward * 1000;
                    Advance(simulation);
                }

                forward[second] = (physics.ReadBodyPosition(body).Position - start).Dot(input);
            }

            AssertThat(forward[^1] + forward[^2]).IsGreater(0.0f);
            AssertThat(cell.Get<CurrentAffected>().EffectStrength).IsEqual(-1.0f);
            AssertThat(cell.Get<Health>().IsEncrusted).IsEqual(attach);
            var swimming = MicrobeInternalCalculations.CalculateSpeed(design.Organelles.Organelles,
                design.MembraneType, design.MembraneRigidity, true, design.CellTypeSpecializationBonus,
                out var thrust, true, design.Morphology);
            var surface = SurfaceActivity.Estimate(design, patch.Biome);
            var pili = PilusStrength.Best(design.Organelles.Organelles);
            var end = physics.ReadBodyPosition(body);
            var response = cell.Get<CellProperties>().CreatedMembrane?.MembraneData?.Hydrodynamics;
            float projection = response == null ? 1 : response.Swim(input, response.Axis).Dot(input);

            // The shape panel uses the historical food speed as its conversion control.
            float score = shape == null ? cache.GetPredationSpeed(design, patch.Biome) :
                cache.GetSpeedForSpecies(design, patch.Biome);
            GD.Print(shape == null ? "MotilityLane " : "MotilityShape ", JsonSerializer.Serialize(new
            {
                Hunter = mode, Shape = shape, AxisX = input.X, AxisZ = input.Z,
                ExtraATP = extraATP, Reserve = bag.GetCapacityForCompound(Compound.ATP),
                driver.Unpaid, Projection = projection, Links = body.Filament?.Bodies.Length ?? 1,
                Sideways = (end.Position - startPoint).Dot(input.Cross(Vector3.Up)),
                Heading = (end.Rotation * Vector3.Forward).AngleTo(Vector3.Forward),
                thrust.Body, thrust.Motors, Swimming = swimming,
                EstimatedMass = (thrust.Body + thrust.Motors) / swimming,
                ShapeMass = cell.Get<PhysicsShapeHolder>().Shape!.GetMass(),
                ExactSwimming = design.BaseSpeed, surface.Crawling,
                CrawlSpeed = PilusStrength.CrawlSpeed(pili.Locomotion),
                Score = score, Forward = forward,
            }));
        }
        finally
        {
            simulation.FreeNodeResources();
            root.Free();
        }
    }

    internal static MicrobeSpecies Design(string mode, bool hunter)
    {
        var systems = new List<string> { "cytoplasm" };
        if (hunter)
        {
            systems.Add("contractileInjector");
            systems.Add("peptidoglycan");
        }

        if (mode == "flagellum")
            systems.Add("flagellum");
        if (mode == "crawl")
            systems.Add("pilus");

        var cell = SimulationCacheTestFixtures.CreateMicrobe(hunter ? 2u : 3u, mode, "single", systems.ToArray());
        if (mode == "rest")
            cell.ModifiableBehaviour.Activity = 0;
        if (mode == "crawl")
        {
            var pili = cell.Organelles.Single(o => o.Definition.HasPilusComponent);
            pili.ModifiableUpgrades = new OrganelleUpgrades();
            pili.ModifiableUpgrades.SetSlider(pili.Definition.Sliders[PilusStrength.AdhesionId], 1);
            pili.ModifiableUpgrades.SetSlider(pili.Definition.Sliders[PilusStrength.LocomotionId], 2);
        }

        cell.OnEdited();
        cell.UpdateInitialCompounds();
        return cell;
    }

    internal static void Advance(MicrobeWorldSimulation simulation)
    {
        if (!simulation.ProcessAll(Step))
            throw new InvalidOperationException("Expected one fixed update per sample");

        simulation.PhysicalWorld.WaitUntilPhysicsRunEnds();
    }

    internal static DummyMicrobeSpawnEnvironment SetUpSeafloor(GameProperties game, Patch patch,
        MicrobeWorldSimulation simulation, Node3D root)
    {
        var clouds = new CompoundCloudSystem();
        root.AddChild(clouds);
        var environment = new DummyMicrobeSpawnEnvironment
        {
            WorldSettings = game.GameWorld.WorldSettings,
            CurrentBiome = patch.Biome,
        };
        simulation.Init(root, clouds, environment);
        simulation.InitForCurrentGame(game);
        simulation.SetSimulationBiome(patch.Biome);
        simulation.MicrobeTerrainSystem.SetPatch(patch);
        simulation.MicrobeTerrainSystem.SetDensityModifier(0);
        return environment;
    }

    private static Vector3 GridOffset(int square, XoShiRo256starstar random)
    {
        Vector3 offset;
        do
        {
            offset = new Vector3(square % Grid + random.NextSingle() - Grid / 2, 0,
                square / Grid + random.NextSingle() - Grid / 2) * (SulfideSources.Pitch / (float)Grid);
        }
        while (offset.Length() < 3);

        return offset;
    }

    private static void Forecast(GameWorld world, Patch patch, MicrobeSpecies attacker, MicrobeSpecies target,
        string hunter, string prey, float? currentSpeed = null)
    {
        var cache = new SimulationCache(world.WorldSettings);
        var rules = CladeRules.For(world)!;
        var resources = new PatchResources(patch, cache, world.AutoEvoGlobalCache);

        // Isolate the encounter schedule with enough ATP for normal reassembly. Food, competition
        // and the population exposure cap do not operate on the two live participants.
        var preyBalance = cache.GetEnergyBalanceForSpecies(target, patch.Biome);
        if (currentSpeed == null)
        {
            preyBalance.TotalProduction = preyBalance.TotalConsumptionStationary + preyBalance.TotalMovement + 1;
            var hunt = InjectorHunt.Plan(attacker, patch, cache, rules, null, new(1, 0), resources,
                cache.GetCatabolicCapacity(attacker, patch.Biome))!;
            double kills = hunt.Against(target).Kills;
            double shots = hunt.ShotsPerSecond * rules.SecondsPerDay;
            AssertThat(kills).IsGreater(0.0).IsLess(shots);
            GD.Print("MotilityPlan ", JsonSerializer.Serialize(new
            {
                InjectorVersion, Hunter = hunter, Prey = prey, Kills = kills, Shots = shots,
                CurrentSpeed = patch.BiomeTemplate.WaterCurrents.Speed,
                Reassembly = hunt.ATPPerSecond * rules.SecondsPerDay,
                HunterSpeed = cache.GetPredationSpeed(attacker, patch.Biome),
                PreySpeed = cache.GetPredationSpeed(target, patch.Biome),
                HunterMovement = Movement(attacker), PreyMovement = Movement(target),
                Density = 1 / SulfideSources.Volume, rules.SecondsPerDay,
            }));
        }

        // Repeat with each cell's glucose-fed budget, using the same neutral environmental
        // modifiers as spawning. Cytoplasmic glycolysis is the only ATP source in these designs.
        var balance = Neutral(attacker);
        var targetBalance = Neutral(target);
        preyBalance.TotalProduction = targetBalance.TotalProduction;
        preyBalance.TotalConsumptionStationary = targetBalance.TotalConsumptionStationary;
        preyBalance.TotalMovement = targetBalance.TotalMovement;
        var hunterBudget = PredationMovement.For(attacker, balance);
        var preyBudget = PredationMovement.For(target, preyBalance);
        float preyCapacity = cache.GetStorageCapacity(target, Compound.ATP);
        double day = rules.SecondsPerDay;
        if (currentSpeed is { } speed)
        {
            // Use the native forecast without overriding the biome for the primary comparison.
            var water = patch.BiomeTemplate.WaterCurrents;
            var surface = SurfaceActivity.Estimate(target, patch.Biome);
            var prediction = Predict(speed == water.Speed ? null : speed);
            GD.Print("CurrentPlan ", JsonSerializer.Serialize(new
            {
                InjectorVersion, Habitat = patch.BiomeType.ToString(), Hunter = hunter, Prey = prey,
                Native = water.Speed, water.Chaoticness, water.InverseScale, CurrentSpeed = speed,
                HunterSpeed = cache.GetPredationSpeed(attacker, patch.Biome),
                PreySpeed = cache.GetPredationSpeed(target, patch.Biome),
                HunterMovement = hunterBudget.Requested * day, PreyMovement = preyBudget.Requested * day,
                HunterAvailable = hunterBudget.Available, PreyAvailable = preyBudget.Available,
                PreyCapacity = preyCapacity,
                HunterPaid = hunterBudget.Paid(prediction.ATPPerSecond) * day, PreyPaid = preyBudget.Paid() * day,
                Kills = prediction.Against(target).Kills, Shots = prediction.ShotsPerSecond * day,
                Reassembly = prediction.ATPPerSecond * day, ReferenceKills = Predict(1.5f).Against(target).Kills,
                surface.Attached, surface.Crawling, rules.SecondsPerDay, Density = 1 / SulfideSources.Volume,
            }));
            return;

            InjectorHunt Predict(float? flow) => InjectorHunt.Plan(attacker, patch, cache, rules, null,
                hunterBudget, resources, balance.TotalProduction, stationary: balance.TotalConsumptionStationary,
                currentSpeed: flow)!;
        }

        AssertThat(hunterBudget.Requested * day).IsEqualApprox(Movement(attacker), 1e-5);
        AssertThat(preyBudget.Requested * day).IsEqualApprox(Movement(target), 1e-5);
        var fed = InjectorHunt.Plan(attacker, patch, cache, rules, null, hunterBudget, resources,
            balance.TotalProduction, stationary: balance.TotalConsumptionStationary)!;

        // Match the saved control that suppresses current impulses on both cells.
        // Keep the same biome template, budgets and placement for the two forecasts.
        var calm = InjectorHunt.Plan(attacker, patch, cache, rules, null, hunterBudget, resources,
            balance.TotalProduction, stationary: balance.TotalConsumptionStationary, currentSpeed: 0)!;
        double calmPaid = hunterBudget.Paid(calm.ATPPerSecond);
        AssertThat(calmPaid + calm.ATPPerSecond).IsLessEqual(hunterBudget.Available + 1e-7);
        double paid = hunterBudget.Paid(fed.ATPPerSecond);
        AssertThat(paid + fed.ATPPerSecond).IsLessEqual(hunterBudget.Available + 1e-7);
        AssertThat(fed.Against(target).Kills).IsGreater(0.0);
        if (hunter == "flagellum")
        {
            AssertThat(paid).IsLess((double)hunterBudget.Requested);
            AssertThat(paid + fed.ATPPerSecond).IsEqualApprox(hunterBudget.Available, 1e-7);
        }

        if (prey == "flagellum")
            AssertThat(preyBudget.Power()).IsLess(1.0f);

        GD.Print("MotilityFuel ", JsonSerializer.Serialize(new
        {
            Hunter = hunter, Prey = prey, Surplus = hunterBudget.Available - hunterBudget.Requested,
            balance.TotalProduction, HunterAvailable = hunterBudget.Available, PreyAvailable = preyBudget.Available,
            PreyCapacity = preyCapacity,
            HunterPaid = paid * day, PreyPaid = preyBudget.Paid() * day,
            Kills = fed.Against(target).Kills, Shots = fed.ShotsPerSecond * rules.SecondsPerDay,
            Reassembly = fed.ATPPerSecond * rules.SecondsPerDay,
            StillWater = new
            {
                CurrentSpeed = 0, HunterPaid = calmPaid * day, Kills = calm.Against(target).Kills,
                Shots = calm.ShotsPerSecond * day, Reassembly = calm.ATPPerSecond * day,
            },
        }));

        EnergyBalanceInfoSimple Neutral(MicrobeSpecies cell)
        {
            var energy = new EnergyBalanceInfoSimple();
            var neutral = new ResolvedMicrobeTolerances
            {
                ProcessSpeedModifier = cell.Physiology.MetabolismFactor,
                OsmoregulationModifier = 1,
                HealthModifier = 1,
            };
            ProcessSystem.ComputeEnergyBalanceSimple(cell.Organelles, patch.Biome, neutral,
                cell.CellTypeSpecializationBonus, cell.MembraneType,
                MicrobeInternalCalculations.MaximumSpeedDirection(cell.Organelles), true, false, world.WorldSettings,
                CompoundAmountType.Average, null, cache, energy);
            SurfaceActivity.Estimate(cell, patch.Biome).Apply(energy, cell);
            return energy;
        }

        double Movement(MicrobeSpecies cell)
        {
            var energy = cache.GetEnergyBalanceForSpecies(cell, patch.Biome);
            var transport = new NutrientUptake(cell.MembraneType.ResourceAbsorptionFactor *
                cache.GetPhysiology(cell).UptakeFactor, cell.Organelles.BacterialGeometry);
            var costs = cache.GetTotalReproductionCost(cell);
            var foraging = ForagingEstimate.For(cell, rules.Foraging, resources, transport, costs[Compound.Ammonia],
                costs[Compound.Phosphates]);
            return energy.TotalMovement * foraging.Movement * rules.SecondsPerDay;
        }
    }

    private static void Observe(MicrobeWorldSimulation simulation, Entity shooter, Entity victim, string hunter,
        string prey, int seed, bool close, Vector3 offset, int seconds, bool powered, bool still,
        float? currentSpeed = null)
    {
        var attacker = new Participant(shooter);
        var target = new Participant(victim);
        var trace = new PursuitTrace(shooter, victim);
        int pursuit = 0;
        int contacts = 0;
        int touching = 0;
        int shots = 0;
        int bouts = 0;
        int firstShot = 0;
        int firstExit = 0;
        int secondShot = 0;
        int ticks = 0;
        int outside = 0;
        bool near = false;
        bool struck = false;
        bool killed = false;
        var centre = simulation.PhysicalWorld.ReadBodyPosition(shooter.Get<Physics>().Body!).Position;
        float hunterStrength = shooter.Get<CurrentAffected>().EffectStrength;
        float preyStrength = victim.Get<CurrentAffected>().EffectStrength;
        double flowSquared = 0;
        double differenceSquared = 0;
        float reach = shooter.Get<CellProperties>().Radius + victim.Get<CellProperties>().Radius + 0.588f;
        while (ticks < seconds / Step)
        {
            attacker.Refill(powered);
            target.Refill(powered);
            float before = shooter.Get<MicrobeControl>().InjectorCooldown;
            var physics = simulation.PhysicalWorld;
            var pose = physics.ReadBodyPosition(shooter.Get<Physics>().Body!);
            var from = pose.Position;
            var to = physics.ReadBodyPosition(victim.Get<Physics>().Body!).Position;
            float health = victim.Get<Health>().CurrentHealth;
            if (currentSpeed is { } speed && speed > 0)
            {
                // Sample the field at both bodies before the step. An anchored cell
                // cancels drift, even before it finishes acquiring damage protection.
                var currents = simulation.FluidCurrentsSystem;
                float scale = speed / currents.GetSpeed();
                var local = currents.VelocityAt(new Vector2(from.X, from.Z)) * scale;
                var other = victim.Get<Health>().HasPilusAnchor ? Vector2.Zero :
                    currents.VelocityAt(new Vector2(to.X, to.Z)) * scale;
                flowSquared += local.LengthSquared();
                differenceSquared += (local - other).LengthSquared();
            }

            if (shots == 0)
                trace.CheckAim(physics, pose.Position, pose.Rotation, to, reach);

            Advance(simulation);
            ++ticks;
            attacker.Record(simulation, from);
            target.Record(simulation, to);
            if (Math.Max(Math.Abs(from.X - to.X), Math.Abs(from.Z - to.Z)) > SulfideSources.Pitch * 0.5f)
                ++outside;

            ref var control = ref shooter.Get<MicrobeControl>();
            if (control.InjectorArmed)
                ++pursuit;

            // Use the same pre-step poses as combat. Proximity is a geometric opportunity,
            // even if the front port faces away. Cooldown resets identify actual strikes.
            bool shot = control.InjectorCooldown > before;
            bool inReach = from.DistanceSquaredTo(to) <= reach * reach || shot;
            trace.Record(physics, from, to, reach, shots, shot, inReach, health);
            if (inReach)
            {
                ++touching;
                if (!near)
                    ++contacts;
            }
            else if (firstShot > 0 && firstExit == 0)
            {
                firstExit = ticks;
            }

            near = inReach;
            if (!near)
                struck = false;

            if (shot)
            {
                if (!struck)
                    ++bouts;

                struck = true;
                ++shots;
                if (shots == 1)
                    firstShot = ticks;
                if (shots == 2)
                    secondShot = ticks;
            }

            if (victim.Get<OrganelleContainer>().Wound?.Attacker == shooter)
            {
                killed = true;
                break;
            }

            if (shooter.Get<Health>().Dead || victim.Get<Health>().Dead)
                break;
        }

        AssertThat(killed && shots == 0).IsFalse();
        AssertThat(shots > 0 && pursuit == 0).IsFalse();
        AssertThat(shooter.IsAliveAndHas<MicrobeAI>()).IsTrue();
        AssertThat(victim.Get<Health>().Dead || victim.IsAliveAndHas<MicrobeAI>()).IsTrue();
        if (still)
        {
            AssertThat(shooter.Get<CurrentAffected>().EffectStrength).IsEqual(-1.0f);
            AssertThat(victim.Get<CurrentAffected>().EffectStrength).IsEqual(-1.0f);
        }

        if (currentSpeed != null)
        {
            AssertThat(shooter.Get<CurrentAffected>().EffectStrength).IsEqual(hunterStrength);
            AssertThat(victim.Get<CurrentAffected>().EffectStrength).IsEqual(preyStrength);
            AssertThat(simulation.FluidCurrentsSystem.GetSpeed()).IsEqual(
                simulation.MicrobeTerrainSystem.CurrentPatch!.BiomeTemplate.WaterCurrents.Speed);
        }

        GD.Print(currentSpeed == null ? "MotilityTrial " : "CurrentTrial ", JsonSerializer.Serialize(new
        {
            Hunter = hunter, Prey = prey, Seed = seed, Close = close, X = offset.X, Z = offset.Z,
            Habitat = simulation.MicrobeTerrainSystem.CurrentPatch!.BiomeType.ToString(),
            CurrentSpeed = currentSpeed, CentreX = centre.X, CentreZ = centre.Z,
            HunterStrength = hunterStrength, PreyStrength = preyStrength,
            FlowSquared = flowSquared / ticks, DifferenceSquared = differenceSquared / ticks,
            Powered = powered, LostHunter = shooter.Get<Health>().Dead,
            LostPrey = !killed && victim.Get<Health>().Dead,
            Seconds = ticks * Step, Pursuit = pursuit * Step, Contacts = contacts, Near = touching * Step,
            Shots = shots, Kill = killed, FirstShot = firstShot * Step, SecondShot = secondShot * Step,
            Bouts = bouts, Outside = outside * Step,
            Hold = firstShot > 0 ? ((firstExit > 0 ? firstExit : ticks) - firstShot) * Step : 0,
            Left = firstExit > 0, Attacker = attacker.Report(), Target = target.Report(),
            Still = still, Trace = trace.Report(),
        }));
    }

    private sealed class PursuitTrace(Entity hunter, Entity prey)
    {
        private readonly PhysicsRayWithUserData[] hits = new PhysicsRayWithUserData[32];
        private int chasing;
        private double path;
        private double toward;
        private double closing;
        private bool aimed;
        private bool facing;
        private bool armedFacing;
        private int separated;
        private int longest;
        private float beyond;
        private bool droppedFocus;
        private bool disarmed;
        private float secondHealth;
        private int lastBoutShots;

        // Sample before the fixed update. A pilus pull can still move the body before combat.
        // Recast the same fitted port facing the prey without moving either body or firing.
        public void CheckAim(PhysicalWorld physics, Vector3 from, Quaternion rotation, Vector3 to, float reach)
        {
            var delta = to - from;
            if (delta.LengthSquared() > reach * reach || delta.LengthSquared() < MathUtils.EPSILON)
                return;

            ref var organelles = ref hunter.Get<OrganelleContainer>();
            var model = (ContractileInjector)organelles.Injector!.OrganelleGraphics!;
            var port = model.Attachments[0].Transform;
            var scale = hunter.Get<CellProperties>().GetVisualScale();
            aimed |= Intersects(rotation);
            float angle = Vector3.Forward.SignedAngleTo(delta, Vector3.Up) + organelles.InjectorAimOffset;
            if (Intersects(new Quaternion(Vector3.Up, angle)))
            {
                facing = true;
                armedFacing |= hunter.Get<MicrobeControl>().InjectorArmed;
            }

            bool Intersects(Quaternion orientation)
            {
                var start = from + orientation * (scale * port.Origin);
                var stroke = orientation * (scale * port.Basis.Z * -0.588f);
                int count = physics.CastRayGetAllHits(start, stroke, hits);
                for (int i = 0; i < count; ++i)
                {
                    if (hits[i].BodyEntity != prey)
                        continue;

                    ref var extra = ref prey.Get<MicrobePhysicsExtraData>();
                    if (extra.TotalShapeCount <= 1 || !extra.IsSubShapePilus(prey.Get<PhysicsShapeHolder>()
                            .Shape!.GetSubShapeIndexFromData(hits[i].SubShapeData)))
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        public void Record(PhysicalWorld physics, Vector3 from, Vector3 to, float reach, int previousShots,
            bool shot, bool near, float health)
        {
            bool armed = hunter.Get<MicrobeControl>().InjectorArmed;
            if (previousShots == 0 && armed && !near)
            {
                ++chasing;
                var next = physics.ReadBodyPosition(hunter.Get<Physics>().Body!).Position;
                var target = physics.ReadBodyPosition(prey.Get<Physics>().Body!).Position;
                path += from.DistanceTo(next);
                toward += (next - from).Dot((to - from).Normalized());
                closing += from.DistanceTo(to) - next.DistanceTo(target);
            }

            if (previousShots == 1)
            {
                if (shot)
                    secondHealth = health;
                if (!near)
                {
                    longest = Math.Max(longest, ++separated);
                    beyond = Math.Max(beyond, from.DistanceTo(to) - reach);
                    droppedFocus |= hunter.Get<MicrobeAI>().FocusedPrey != prey;
                    disarmed |= !armed;
                }
                else
                {
                    separated = 0;
                }
            }

            if (!near)
                lastBoutShots = 0;
            if (shot)
                ++lastBoutShots;
        }

        public object Report()
        {
            return new
            {
                Chasing = chasing * Step, Path = path, Toward = toward, Closing = closing,
                Aimed = aimed, Facing = facing, ArmedFacing = armedFacing,
                Longest = longest * Step, Beyond = beyond, DroppedFocus = droppedFocus,
                Disarmed = disarmed, SecondHealth = secondHealth, LastBoutShots = lastBoutShots,
            };
        }
    }

    private sealed class Participant
    {
        private readonly Entity cell;
        private readonly CompoundBag bag;
        private readonly CompoundFlowAccount account = new() { Cumulative = true };
        private int attached;
        private int starving;
        private double distance;

        public Participant(Entity entity)
        {
            cell = entity;
            bag = entity.Get<CompoundStorage>().Compounds;
            bag.FlowAccount = account;
        }

        public float Unpaid
        {
            get
            {
                var movement = account.Totals.GetValueOrDefault((Compound.ATP, "MOVEMENT", false));
                return movement.Extra - movement.UnusedInput;
            }
        }

        // In the powered control isolate steering and contact from ATP supply and recovery pauses.
        public void Refill(bool powered)
        {
            bag.Compounds[Compound.Glucose] = bag.GetCapacityForCompound(Compound.Glucose);
            if (powered)
                bag.Compounds[Compound.ATP] = bag.GetCapacityForCompound(Compound.ATP);
        }

        public void Record(MicrobeWorldSimulation simulation, Vector3 before)
        {
            var pose = simulation.PhysicalWorld.ReadBodyPosition(cell.Get<Physics>().Body!);
            distance += before.DistanceTo(pose.Position);
            if (cell.Get<Health>().IsEncrusted)
                ++attached;
            if (bag.GetCompoundAmount(Compound.ATP) < 0.1f * bag.GetCapacityForCompound(Compound.ATP))
                ++starving;
        }

        public object Report()
        {
            return new
            {
                Movement = account.Totals.GetValueOrDefault((Compound.ATP, "MOVEMENT", false)).Actual,
                Reassembly = account.Totals.GetValueOrDefault((Compound.ATP, "CONTRACTILE_INJECTOR", false)).Actual,
                Attached = attached * Step, LowATP = starving * Step, Distance = distance,
            };
        }
    }
}
