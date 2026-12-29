using System;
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
///   A single larger cell with no damaging weapon and a single smaller prey. Compare the
///   stages of a live meal with the ordinary pair score and the clade allocation separately.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class EngulfmentMotilityTests
{
    private const float Step = ContractileInjectorTests.Session.Delta;
    private const int Bearings = 12;
    private const int Grid = 6;

    [TestCase("passive", "passive")]
    [TestCase("passive", "crawl2")]
    [TestCase("passive", "Monotrichous")]
    [TestCase("passive", "Lophotrichous")]
    [TestCase("crawl2", "passive")]
    [TestCase("crawl2", "crawl2")]
    [TestCase("crawl2", "Monotrichous")]
    [TestCase("crawl2", "Lophotrichous")]
    [TestCase("Monotrichous", "passive")]
    [TestCase("Monotrichous", "crawl2")]
    [TestCase("Monotrichous", "Monotrichous")]
    [TestCase("Monotrichous", "Lophotrichous")]
    [TestCase("Lophotrichous", "passive")]
    [TestCase("Lophotrichous", "crawl2")]
    [TestCase("Lophotrichous", "Monotrichous")]
    [TestCase("Lophotrichous", "Lophotrichous")]
    public void CompareEngulfment(string hunter, string prey)
    {
        var game = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 });
        var world = game.GameWorld;
        var patch = world.Map.Patches.Values.First(p => p.BiomeType == BiomeType.Seafloor);
        world.Map.CurrentPatch = patch;
        patch.Biome.ModifyLongTermCondition(Compound.Glucose, new BiomeCompoundProperties { Amount = 1, Density = 1 });
        patch.Biome.ModifyLongTermCondition(Compound.Oxygen, new BiomeCompoundProperties { Ambient = 0.2f });
        var attacker = MotilityEcologyTests.Design(world, patch, 2, hunter, "engulf");
        var target = MotilityEcologyTests.Design(world, patch, 3, prey, "prey");
        double density = 1 / SulfideSources.Volume;
        foreach (var resident in patch.SpeciesInPatch.Keys.ToList())
            patch.RemoveSpecies(resident);

        patch.AddSpecies(attacker, density);
        patch.AddSpecies(target, density);
        GD.Print("EngulfPlan ", JsonSerializer.Serialize(new
        {
            PopulationAccounting.PredationVersion, Hunter = hunter, Prey = prey, Density = density,
            Control = Forecast(new SimulationCache(world.WorldSettings) { CrawlSpeedScaleOverride = 6 }),
            Conversion = Forecast(new SimulationCache(world.WorldSettings)),
        }));

        string? panel = Environment.GetEnvironmentVariable("THRIVE_MOTILITY_TRIALS");
        if (panel is "predation-update" or "atp-update" or "wound-update" or "current-update")
            return;

        bool still = panel == "engulf-still";
        bool full = still || panel is "engulf" or "engulf-powered";

        // Optionally replay selected starts to follow the fate of meals recorded in a shorter run.
        var replay = Environment.GetEnvironmentVariable("THRIVE_ENGULF_REPLAY")?.Split(',').ToHashSet();
        int count = full ? 2 * Bearings + Grid * Grid : 1;
        for (int i = 0; i < count; ++i)
        {
            int seed = 101 + i;
            if (full && replay != null && !replay.Contains($"{hunter}/{prey}/{seed}"))
                continue;

            var random = new XoShiRo256starstar(seed);
            string start = i < Bearings ? "near" : i < 2 * Bearings ? "chase" : "grid";
            Vector3 offset;
            if (start == "grid")
            {
                int square = i - 2 * Bearings;
                do
                {
                    offset = new Vector3(square % Grid + random.NextSingle() - Grid / 2, 0,
                        square / Grid + random.NextSingle() - Grid / 2) * (SulfideSources.Pitch / (float)Grid);
                }
                while (offset.Length() < 4);
            }
            else
            {
                offset = Vector3.Forward.Rotated(Vector3.Up, MathF.Tau * (i % Bearings) / Bearings) *
                    (start == "near" ? 4 : 10);
            }

            PredationMotilityTests.RunEncounter(game, patch, attacker, target, seed, offset, random,
                still, (simulation, first, second) =>
                {
                    var result = Observe(simulation, first, second, full ? 60 : 5, panel == "engulf-powered", still);
                    GD.Print("EngulfTrial ", JsonSerializer.Serialize(new
                    {
                        Hunter = hunter, Prey = prey, Seed = seed, Start = start, X = offset.X, Z = offset.Z,
                        Panel = panel, Result = result,
                    }));
                });
        }

        object Forecast(SimulationCache cache)
        {
            var rules = CladeRules.For(world)!;
            var site = new CladeCommunity(patch, cache, rules, world.AutoEvoGlobalCache);
            foreach (var compound in HabitatResources.Compounds)
                site.Supply[compound] = 1;

            site.Add(attacker, attacker, density);
            site.Add(target, target, density);
            site.Allocate();
            var consumer = site.Cells[0];
            var victim = site.Cells[1];
            float attack = cache.GetPredationScore(attacker, target, patch.Biome);
            AssertThat(cache.GetPredationScore(target, attacker, patch.Biome)).IsEqual(0.0f);
            AssertThat(attack).IsGreater(0.0f);
            AssertThat(victim.Killed).IsGreater(0.0);
            var supply = ResourceSupply.FromPrey(target, victim.ExposedPopulation);
            double limit = supply.HuntingLimit(cache.GetBaseHexSizeForSpecies(attacker), supply.ExposedBiomass,
                attack, false) * PredationEffectivenessPressure.HandlingFactor(attacker, target, patch, cache);
            return new
            {
                HunterSpeed = cache.GetPredationSpeed(attacker, patch.Biome),
                PreySpeed = cache.GetPredationSpeed(target, patch.Biome),
                Attack = attack, Handling = attack / (attack + 0.5), Limit = limit, rules.SecondsPerDay,
                victim.ExposedPopulation, supply.Exposed, supply.PreyBiomass, victim.Killed,
                consumer.PreySupport, consumer.Capacity, consumer.SelectionRate,
            };
        }
    }

    // Mirror CheckStartEngulfing. Neither the predator's pilus nor the prey's can start ingestion.
    internal static bool BodyContact(Entity hunter, Entity prey)
    {
        int count = hunter.Get<CollisionManagement>().GetActiveCollisions(out var collisions);
        for (int i = 0; i < count; ++i)
        {
            ref var hit = ref collisions![i];
            if (hit.SecondEntity == prey &&
                !hunter.Get<MicrobePhysicsExtraData>().IsSubShapePilus(hit.FirstSubShapeData) &&
                !prey.Get<MicrobePhysicsExtraData>().IsSubShapePilus(hit.SecondSubShapeData))
            {
                return true;
            }
        }

        return false;
    }

    private static object Observe(MicrobeWorldSimulation simulation, Entity hunter, Entity prey, int seconds,
        bool powered, bool still)
    {
        AssertThat(hunter.Get<Engulfer>().CanEngulfObject(hunter.Get<SpeciesMember>().ID, prey))
            .IsEqual(EngulfCheckResult.Ok);
        var attacker = new Swimmer(hunter);
        var target = new Swimmer(prey);
        var physics = simulation.PhysicalWorld;
        int ticks = 0;
        int focused = 0;
        int mode = 0;
        int contact = 0;
        int caught = 0;
        int internalised = 0;
        int partial = 0;
        int digested = 0;
        int outside = 0;
        bool ejected = false;
        float closest = float.MaxValue;

        // First ingestion must start within the day. Follow that meal for up to two further
        // minutes from capture so a late start does not look like a failure to digest.
        while (ticks < seconds / Step || (seconds == 60 && caught > 0 && ticks - caught < 120 / Step))
        {
            ++ticks;
            attacker.Feed(powered);
            if (caught == 0)
            {
                if (still && (hunter.Get<CurrentAffected>().EffectStrength >= 0 ||
                        prey.Get<CurrentAffected>().EffectStrength >= 0))
                {
                    throw new InvalidOperationException("Current response restored during still-water pursuit");
                }

                target.Feed(powered);
                var from = physics.ReadBodyPosition(hunter.Get<Physics>().Body!).Position;
                var to = physics.ReadBodyPosition(prey.Get<Physics>().Body!).Position;
                closest = Math.Min(closest, from.DistanceTo(to));
                if (Math.Max(Math.Abs(from.X - to.X), Math.Abs(from.Z - to.Z)) > SulfideSources.Pitch * 0.5f)
                    ++outside;

                if (contact == 0 && BodyContact(hunter, prey))
                    contact = ticks;

                attacker.Sample(from);
                target.Sample(to);
            }

            PredationMotilityTests.Advance(simulation);
            AssertAlive(hunter);
            AssertAlive(prey);
            if (focused == 0 && hunter.Get<MicrobeAI>().FocusedPrey == prey)
                focused = ticks;
            if (mode == 0 && hunter.Get<MicrobeControl>().State == MicrobeState.Engulf)
                mode = ticks;

            ref var victim = ref prey.Get<Engulfable>();
            var phase = victim.PhagocytosisStep;
            if (phase != PhagocytosisPhase.None && caught == 0)
            {
                AssertThat(victim.HostileEngulfer == hunter).IsTrue();
                caught = ticks;
            }

            if (internalised == 0 && phase is PhagocytosisPhase.Ingested or PhagocytosisPhase.Digested)
                internalised = ticks;
            if (partial == 0 && victim.DigestedAmount >= Constants.PARTIALLY_DIGESTED_THRESHOLD)
                partial = ticks;
            if (phase == PhagocytosisPhase.Digested)
            {
                digested = ticks;
                break;
            }

            if (caught > 0 && phase == PhagocytosisPhase.None)
            {
                ejected = true;
                break;
            }

            if (hunter.Get<Health>().Dead || (caught == 0 && prey.Get<Health>().Dead))
                break;
        }

        return new
        {
            Seconds = ticks * Step, Focus = focused * Step, Mode = mode * Step, Contact = contact * Step,
            Caught = caught * Step, Internalised = internalised * Step, Partial = partial * Step,
            Digested = digested * Step,
            Ejected = ejected, Outside = outside * Step, Closest = closest,
            LostHunter = hunter.Get<Health>().Dead, LostPrey = caught == 0 && prey.Get<Health>().Dead,
            Attacker = attacker.Report(), Target = target.Report(),
        };

        static void AssertAlive(Entity cell)
        {
            if (!cell.IsAliveAndHas<Health>())
                throw new InvalidOperationException("Lost a participant before observing an outcome");
        }
    }

    private sealed class Swimmer(Entity cell)
    {
        private readonly CompoundBag bag = cell.Get<CompoundStorage>().Compounds;
        private Vector3 previous;
        private double path;
        private int samples;
        private int attached;
        private int low;

        public void Feed(bool powered)
        {
            bag.Compounds[Compound.Glucose] = bag.GetCapacityForCompound(Compound.Glucose);
            if (powered)
                bag.Compounds[Compound.ATP] = bag.GetCapacityForCompound(Compound.ATP);
        }

        public void Sample(Vector3 position)
        {
            if (samples > 0)
                path += previous.DistanceTo(position);
            previous = position;
            ++samples;
            if (cell.Get<Health>().IsEncrusted)
                ++attached;
            if (bag.GetCompoundAmount(Compound.ATP) < bag.GetCapacityForCompound(Compound.ATP) * 0.1f)
                ++low;
        }

        public object Report()
        {
            return new { Distance = path, Travel = (samples - 1) * Step, Low = low * Step, Attached = attached * Step };
        }
    }
}
