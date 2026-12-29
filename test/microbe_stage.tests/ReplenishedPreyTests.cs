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
///   Compare sustained feeding at constant density with repeated hunts that deplete free prey.
///   The prey already inside a hunter stays there and occupies storage as digestion proceeds.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class ReplenishedPreyTests
{
    private const float Step = ContractileInjectorTests.Session.Delta;
    private const int Day = 60;
    private const int Width = 2 * SulfideSources.Pitch;
    private const double Volume = Width * Width * MicrobeSpawner.MicrolitresPerArea;

    [TestCase("Monotrichous", "passive", 300, 1)]
    [TestCase("Monotrichous", "passive", 300, 4)]
    [TestCase("Monotrichous", "passive", 300, 12)]
    [TestCase("Monotrichous", "Monotrichous", 300, 1)]
    [TestCase("Monotrichous", "Monotrichous", 300, 4)]
    [TestCase("Monotrichous", "Monotrichous", 300, 12)]
    [TestCase("passive", "passive", 300, 1)]
    [TestCase("passive", "passive", 300, 4)]
    [TestCase("passive", "passive", 300, 12)]
    [TestCase("crawl2", "passive", 300, 1)]
    [TestCase("crawl2", "passive", 300, 4)]
    [TestCase("crawl2", "passive", 300, 12)]
    [TestCase("Monotrichous", "crawl2", 300, 1)]
    [TestCase("Monotrichous", "crawl2", 300, 4)]
    [TestCase("Monotrichous", "crawl2", 300, 12)]
    [TestCase("Monotrichous", "passive", 60, 1)]
    [TestCase("Monotrichous", "passive", 60, 4)]
    [TestCase("Monotrichous", "passive", 60, 12)]
    public void SustainedEngulfment(string hunter, string prey, int growth, int preyCount)
    {
        var game = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 });
        var world = game.GameWorld;
        var patch = world.Map.Patches.Values.First(p => p.BiomeType == BiomeType.Seafloor);
        world.Map.CurrentPatch = patch;
        patch.Biome.ModifyLongTermCondition(Compound.Glucose, new BiomeCompoundProperties { Amount = 1, Density = 1 });
        patch.Biome.ModifyLongTermCondition(Compound.Oxygen, new BiomeCompoundProperties { Ambient = 0.2f });
        var attacker = MotilityEcologyTests.Design(world, patch, 2, hunter, "engulf");
        attacker.Morphology = attacker.Morphology with { VolumeChange = growth };
        attacker.OnEdited();
        attacker.UpdateInitialCompounds();
        var target = MotilityEcologyTests.Design(world, patch, 3, prey, "prey");
        string? panel = Environment.GetEnvironmentVariable("THRIVE_MOTILITY_TRIALS");
        bool full = panel == "replenish";
        bool depletion = panel == "depletion";
        int days = full || panel == "replenish-pilot" ? 4 : 1;
        int seconds = depletion || days > 1 ? Day : 3;
        int lastSeed = depletion ? 208 : full ? 204 : 201;
        bool forecastOnly = panel is "predation-update" or "atp-update" or "wound-update" or "current-update";
        int[] counts = full || depletion || forecastOnly ? [1, 2, 4] : [2];
        int[] delays = depletion ? [0, 15, -1] : [0];
        foreach (int hunters in counts)
        {
            double predatorDensity = hunters / Volume;
            double preyDensity = preyCount / Volume;
            foreach (var resident in patch.SpeciesInPatch.Keys.ToList())
                patch.RemoveSpecies(resident);

            patch.AddSpecies(attacker, predatorDensity);
            patch.AddSpecies(target, preyDensity);
            var cache = new SimulationCache(world.WorldSettings);
            var rules = CladeRules.For(world)!;
            var site = new CladeCommunity(patch, cache, rules, world.AutoEvoGlobalCache);
            foreach (var compound in HabitatResources.Compounds)
                site.Supply[compound] = 1;

            site.Add(attacker, attacker, predatorDensity);
            site.Add(target, target, preyDensity);
            site.Allocate();
            var consumer = site.Cells[0];
            var victim = site.Cells[1];
            float attack = cache.GetPredationScore(attacker, target, patch.Biome);
            var supply = ResourceSupply.FromPrey(target, preyDensity);
            double limit = supply.HuntingLimit(cache.GetBaseHexSizeForSpecies(attacker), supply.ExposedBiomass,
                attack, false) * PredationEffectivenessPressure.HandlingFactor(attacker, target, patch, cache);
            AssertThat(attack).IsGreater(0.0f);
            AssertThat(cache.GetPredationScore(target, attacker, patch.Biome)).IsEqual(0.0f);
            AssertThat(victim.ExposedPopulation).IsEqual(Math.Min(preyDensity, victim.Capacity));
            AssertThat(victim.Killed).IsGreater(0.0).IsLessEqual(victim.ExposedPopulation);
            if (hunter == "Monotrichous" && prey == "passive" && growth == 300 && preyCount == 1)
                AssertThat(victim.Killed).IsGreater(victim.ExposedPopulation / 4);

            AssertThat(rules.SecondsPerDay == Day).IsTrue();
            GD.Print("ReplenishPlan ", JsonSerializer.Serialize(new
            {
                PopulationAccounting.PredationVersion, Hunter = hunter, Prey = prey, Growth = growth, Hunters = hunters,
                Targets = preyCount,
                PredatorDensity = predatorDensity, PreyDensity = preyDensity, Attack = attack,
                supply.PreyBiomass, Limit = limit, consumer.Capacity, consumer.UsedFraction, consumer.PreySupport,
                victim.ExposedPopulation, victim.Killed, Failure = consumer.Failure.ToString(),
                PreyFailure = victim.Failure.ToString(),
            }));

            if (forecastOnly)
                continue;

            for (int seed = 201; seed <= lastSeed; ++seed)
            {
                foreach (int delay in delays)
                    Run(seed, delay);
            }

            void Run(int seed, int delay)
            {
                var root = new Node3D();
                ((SceneTree)Engine.GetMainLoop()).Root.AddChild(root);
                using var simulation = new MicrobeWorldSimulation { RunAI = false };
                try
                {
                    var environment = PredationMotilityTests.SetUpSeafloor(game, patch, simulation, root);
                    simulation.ReportPlayerPosition(Vector3.Up);
                    simulation.OverrideMicrobeAIRandomSeed(seed);
                    var arena = new Arena(simulation, environment, target, seed);
                    arena.Populate(attacker, hunters, preyCount);
                    for (int day = 0; day < days; ++day)
                    {
                        var result = arena.Observe(seconds, delay, depletion);
                        GD.Print("ReplenishDay ", JsonSerializer.Serialize(new
                        {
                            Hunter = hunter, Prey = prey, Growth = growth, Hunters = hunters, Targets = preyCount,
                            Seed = seed, Day = day, Delay = delay, Result = result,
                        }));
                    }
                }
                finally
                {
                    simulation.FreeNodeResources();
                    root.Free();
                }
            }
        }
    }

    private sealed class Arena(MicrobeWorldSimulation simulation, DummyMicrobeSpawnEnvironment environment,
        MicrobeSpecies target, int seed)
    {
        private readonly List<Entity> hunters = new();
        private readonly List<Entity> free = new();
        private readonly List<(Entity Prey, Entity Hunter, int Tick)> meals = new();
        private readonly Dictionary<Entity, int> entered = new();
        private readonly HashSet<Entity> initializing = new();
        private readonly XoShiRo256starstar replacements = new(seed + 20000);
        private int tick;
        private int wraps;
        private int releases;

        public void Populate(MicrobeSpecies attacker, int hunterCount, int preyCount)
        {
            // Keep initial draws common across motor treatments, with separate streams for each role.
            var predators = new XoShiRo256starstar(seed);
            var targets = new XoShiRo256starstar(seed + 10000);
            for (int i = 0; i < hunterCount; ++i)
                hunters.Add(Spawn(attacker, predators));
            for (int i = 0; i < preyCount; ++i)
                free.Add(Spawn(target, targets));

            for (int i = 0; i < 5; ++i)
                PredationMotilityTests.Advance(simulation);
            foreach (var hunter in hunters)
            {
                AssertThat(hunter.Get<Engulfer>().CanEngulfObject(attacker.ID, free[0]))
                    .IsEqual(EngulfCheckResult.Ok);
            }

            simulation.RunAI = true;
        }

        public object Observe(int seconds, int delay, bool depletion)
        {
            // Only the one-day depletion comparison starts with known original prey and empty guts.
            var trace = depletion ? new Depletion(hunters, free, simulation) : null;
            var returns = new Queue<int>();
            int openingPrey = free.Count;
            int opening = meals.Count;
            int captures = 0;
            int completed = 0;
            int maximum = 0;
            int occupied = 0;
            int blocked = 0;
            int searching = 0;
            int pursuing = 0;
            int concurrent = 0;
            int low = 0;
            int starting = 0;
            int recent = 0;
            double storage = 0;
            double digestion = 0;
            wraps = 0;
            releases = 0;
            for (int i = 0; i < seconds / Step; ++i)
            {
                ++tick;
                if (trace != null)
                    ++trace.FreeTicks[free.Count];

                foreach (var hunter in hunters)
                {
                    Prepare(hunter);
                    ref var gut = ref hunter.Get<Engulfer>();
                    storage += gut.UsedEngulfingCapacity / gut.EngulfStorageSize;
                    int count = 0;
                    foreach (var meal in meals)
                    {
                        if (meal.Hunter == hunter)
                            ++count;
                    }

                    occupied += count;
                    maximum = Math.Max(maximum, count);
                    if (count > 1)
                        ++concurrent;

                    // The live storage check rejects an exact fit. Every free prey has volume one.
                    bool full = gut.UsedEngulfingCapacity + 1 >= gut.EngulfStorageSize;
                    if (full)
                    {
                        ++blocked;
                    }
                    else if (free.Contains(hunter.Get<MicrobeAI>().FocusedPrey))
                    {
                        ++pursuing;
                    }
                    else
                    {
                        ++searching;
                    }

                    if (!full && trace != null)
                        trace.ObserveHunter(hunter, free);

                    var bag = hunter.Get<CompoundStorage>().Compounds;
                    if (bag.GetCompoundAmount(Compound.ATP) < bag.GetCapacityForCompound(Compound.ATP) * 0.1f)
                        ++low;
                }

                foreach (var prey in free)
                {
                    Prepare(prey);
                    if (!prey.Get<Physics>().IsBodyEffectivelyEnabled())
                        ++starting;
                }

                PredationMotilityTests.Advance(simulation);

                for (int j = meals.Count - 1; j >= 0; --j)
                {
                    var meal = meals[j];
                    var phase = meal.Prey.Get<Engulfable>().PhagocytosisStep;
                    if (phase == PhagocytosisPhase.Digested)
                    {
                        ++completed;
                        digestion += (tick - meal.Tick) * Step;
                        meals.RemoveAt(j);
                    }
                    else if (phase is not (PhagocytosisPhase.Ingestion or PhagocytosisPhase.Ingested))
                    {
                        throw new InvalidOperationException($"Unexpected meal phase {phase}");
                    }
                }

                for (int j = 0; j < free.Count; ++j)
                {
                    var prey = free[j];
                    var state = prey.Get<Engulfable>();
                    if (state.PhagocytosisStep == PhagocytosisPhase.None)
                        continue;

                    AssertThat(hunters.Contains(state.HostileEngulfer)).IsTrue();
                    int entry = Math.Max(entered[prey], entered[state.HostileEngulfer]);
                    bool nearEntry = entry > 0 && tick - entry <= 1 / Step;
                    if (nearEntry)
                        ++recent;

                    trace?.Capture(tick, prey, hunters.IndexOf(state.HostileEngulfer), nearEntry);
                    entered.Remove(prey);
                    initializing.Remove(prey);
                    meals.Add((prey, state.HostileEngulfer, tick));
                    ++captures;
                    if (delay == 0)
                    {
                        free[j] = Spawn(target, replacements);
                    }
                    else
                    {
                        free.RemoveAt(j);
                        --j;
                        if (delay > 0)
                            returns.Enqueue(tick + (int)Math.Round(delay / Step));
                    }
                }

                // A capture at tick t removes the prey from the next delay / Step full updates.
                while (returns.TryPeek(out int due) && due == tick)
                {
                    returns.Dequeue();
                    free.Add(Spawn(target, replacements));
                }
            }

            int census = 0;
            simulation.EntitySystem.Query(new QueryDescription().WithAll<SpeciesMember, Engulfable>(), entity =>
            {
                if (entity.Get<Engulfable>().PhagocytosisStep != PhagocytosisPhase.None)
                    return;

                AssertThat(hunters.Contains(entity) || free.Contains(entity)).IsTrue();
                ++census;
            });
            AssertThat(census).IsEqual(hunters.Count + free.Count);
            AssertThat(free.Count + (delay < 0 ? captures : returns.Count)).IsEqual(openingPrey);
            AssertThat(opening + captures - completed).IsEqual(meals.Count);
            return new
            {
                Opening = opening, Captures = captures, Completed = completed, Closing = meals.Count,
                DigestSeconds = digestion, Maximum = maximum, Meals = occupied * Step, Concurrent = concurrent * Step,
                Storage = storage * Step, Blocked = blocked * Step, Search = searching * Step, Focus = pursuing * Step,
                Low = low * Step, Wraps = wraps, Releases = releases, Recent = recent, Starting = starting * Step,
                Remaining = free.Count, Trace = trace,
            };
        }

        private Entity Spawn(MicrobeSpecies species, Random random)
        {
            Vector3 point;
            do
            {
                point = new Vector3(random.NextSingle() - 0.5f, 0, random.NextSingle() - 0.5f) * Width;
            }
            while (hunters.Any(TooClose) || free.Any(TooClose));

            var (commands, _) = SpawnHelpers.SpawnMicrobeWithoutFinalizing(simulation, environment, species,
                point, true, (null, 0), GameteType.All, out _, random: random);
            SpawnHelpers.FinalizeEntitySpawn(commands, simulation);
            simulation.ProcessDelaySpawnedEntitiesImmediately();
            var spawned = Entity.Null;
            simulation.EntitySystem.Query(new QueryDescription().WithAll<WorldPosition, MicrobeAI>(), entity =>
            {
                if (entity.Get<WorldPosition>().Position == point)
                    spawned = entity;
            });
            spawned.Get<SoundEffectPlayer>().AbsoluteMaxDistanceSquared = 0.25f;
            spawned.Get<WorldPosition>().Rotation = new Quaternion(Vector3.Up, random.NextSingle() * MathF.Tau);
            spawned.Get<OrganelleContainer>().AllOrganellesDivided = true;
            var bag = spawned.Get<CompoundStorage>().Compounds;
            bag.Compounds[Compound.ATP] = bag.GetCapacityForCompound(Compound.ATP);
            bag.Compounds[Compound.Ammonia] = 0;
            bag.Compounds[Compound.Phosphates] = 0;
            entered.Add(spawned, tick);
            initializing.Add(spawned);
            return spawned;

            bool TooClose(Entity other) => other.Get<WorldPosition>().Position.DistanceSquaredTo(point) < 36;
        }

        private void Prepare(Entity cell)
        {
            if (cell.Get<Health>().Dead)
                throw new InvalidOperationException("Unexpected death in fixed census");

            // Suppress reproduction without changing movement, digestion or the size of the existing body.
            cell.Get<OrganelleContainer>().AllOrganellesDivided = true;
            var bag = cell.Get<CompoundStorage>().Compounds;
            bag.Compounds[Compound.Glucose] = bag.GetCapacityForCompound(Compound.Glucose);
            ref var body = ref cell.Get<Physics>();
            if (!body.IsBodyEffectivelyEnabled())
                return;

            // Current forces on opposite sides of this artificial seam can point toward each
            // other and trap drifting prey. Body creation resets the strength on new spawns.
            cell.Get<CurrentAffected>().EffectStrength = -1;
            if (initializing.Remove(cell))
                simulation.PhysicalWorld.SetBodyVelocity(body.Body!, Vector3.Zero, Vector3.Zero);

            var point = simulation.PhysicalWorld.ReadBodyPosition(body.Body!).Position;
            var shift = new Vector3(-MathF.Round(point.X / Width), 0, -MathF.Round(point.Z / Width)) * Width;
            if (shift == Vector3.Zero)
                return;

            // Free cells enter at the opposite edge. Jolt and the AI still see ordinary local
            // distances. A planted pilus cannot remain attached to the old point across the seam.
            ++wraps;
            entered[cell] = tick;
            foreach (var anchor in simulation.AIAttachments.Active)
            {
                if (anchor.Owner != cell)
                    continue;
                anchor.Clear();
                ++releases;
            }

            body.TeleportTo(ref cell.Get<WorldPosition>(), point + shift, simulation);
            cell.Get<MicrobeControl>().LookAtPoint += shift;
            cell.Get<MicrobeAI>().TargetPosition += shift;
        }
    }

    private sealed class Depletion
    {
        private readonly Dictionary<Entity, int> originals = new();

        public Depletion(List<Entity> hunters, List<Entity> prey, MicrobeWorldSimulation simulation)
        {
            for (int i = 0; i < prey.Count; ++i)
                originals.Add(prey[i], i);

            FreeTicks = new int[prey.Count + 1];
            RoomTicks = new int[prey.Count + 1];
            Start = hunters.Concat(prey).Select(cell =>
            {
                var (point, rotation) = simulation.PhysicalWorld.ReadBodyPosition(cell.Get<Physics>().Body!);
                return new[] { point.X, point.Z, rotation.Y, rotation.W };
            }).ToArray();
        }

        public float[][] Start { get; }
        public int[] FreeTicks { get; }
        public int[] RoomTicks { get; }
        public int ModeTicks { get; private set; }
        public int ContactTicks { get; private set; }
        public List<object> Events { get; } = new();

        public void ObserveHunter(Entity hunter, List<Entity> free)
        {
            ++RoomTicks[free.Count];
            var focus = hunter.Get<MicrobeAI>().FocusedPrey;
            if (!free.Contains(focus))
                return;

            if (hunter.Get<MicrobeControl>().State == MicrobeState.Engulf)
                ++ModeTicks;
            if (EngulfmentMotilityTests.BodyContact(hunter, focus))
                ++ContactTicks;
        }

        public void Capture(int tick, Entity prey, int hunter, bool recent)
        {
            // Remove the original before the ECS can recycle its entity index.
            int original = originals.Remove(prey, out int index) ? index : -1;
            Events.Add(new { Tick = tick, Hunter = hunter, Original = original, Recent = recent });
        }
    }
}
