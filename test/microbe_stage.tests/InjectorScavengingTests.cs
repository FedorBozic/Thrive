using System;
using System.Collections.Generic;
using System.Text.Json;
using Arch.Core;
using Arch.Core.Extensions;
using Components;
using GdUnit4;
using Godot;
using Systems;
using Test.Utils;
using static GdUnit4.Assertions;
using Environment = System.Environment;

/// <summary>
///   Follow one kill in an isolated water sample. No patch or dissolved sources are
///   installed. With empty food stores and no other food, the transfers are attributable
///   to the victim even after cloud mixing, digestion and withdrawal for reproduction.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class InjectorScavengingTests
{
    private const float Step = ContractileInjectorTests.Session.Delta;
    private const int EarlySample = (int)(15 / Step);

    private static readonly Compound[] Food = [Compound.Glucose, Compound.Ammonia, Compound.Phosphates];

    [TestCase("wait")]
    [TestCase("sealed")]
    [TestCase("large")]
    [TestCase("engulf")]
    [TestCase("rival")]
    [TestCase("ai")]
    [TestCase("stop")]
    [TestCase("guard")]
    public void FollowInjectorKill(string treatment)
    {
        // Keep real clouds, digestion and growth in the short regression test as well.
        bool full = Environment.GetEnvironmentVariable("THRIVE_SCAVENGING_FULL") == "1";
        for (int seed = 101; seed <= (full ? 106 : 101); ++seed)
            RunTrial(treatment, seed, full);
    }

    [TestCase]
    public void GlycogenLetsAnAIKeepMoreGlucoseFromTheSameLoadedVictim()
    {
        bool full = Environment.GetEnvironmentVariable("THRIVE_SCAVENGING_FULL") == "1";
        for (int seed = 101; seed <= (full ? 106 : 101); ++seed)
        {
            var basal = RunTrial("basal", seed, full);
            var reserve = RunTrial("granules", seed, full);
            AssertThat(basal.Stored).IsLessEqual(0.75001f);
            AssertThat(reserve.Stored).IsGreater(0.75f);
            AssertThat(reserve.Jet + reserve.Cloud).IsGreater(basal.Jet + basal.Cloud);
            AssertThat(reserve.OtherUse).IsGreater(0.0f);
        }
    }

    [TestCase]
    public void NearbyScavengerSeeksPublicFoodButStillFleesDanger()
    {
        using var session = new ContractileInjectorTests.Session(aiCarrier: true);
        var cell = session.Other;
        var sim = session.Simulation;
        var bag = cell.Get<CompoundStorage>().Compounds;
        bag.Compounds[Compound.Glucose] = 0;
        var here = cell.Get<WorldPosition>().Position;
        sim.CloudSystem.AddCorpseCloud(Compound.Glucose, 2, here + Vector3.Right * 6);
        var target = sim.CloudSystem.FindCorpseCloud(here, bag, 12);
        AssertThat(target.HasValue).IsTrue();
        sim.RunAI = true;
        cell.Get<MicrobeAI>().TimeUntilNextThink = 0;
        session.Step();
        AssertThat(cell.Get<MicrobeAI>().TargetPosition).IsEqual(target!.Value);
        AssertThat(cell.Get<MicrobeControl>().MovementDirection.LengthSquared()).IsGreater(0.0f);

        sim.CloudSystem.AddCorpseCloud(Compound.Glucose, 2, cell.Get<WorldPosition>().Position);
        cell.Get<MicrobeAI>().TimeUntilNextThink = 0;
        session.Step();
        AssertThat(cell.Get<CompoundAbsorber>().InCorpseCloud).IsTrue();
        AssertThat(cell.Get<MicrobeControl>().MovementDirection).IsEqual(Vector3.Zero);
        AssertThat(bag.GetCompoundAmount(Compound.Glucose)).IsGreater(0.0f);

        session.Player.Get<Engulfer>().EngulfingSize = 100;
        cell.Get<MicrobeAI>().TimeUntilNextThink = 0;
        session.Step();
        AssertThat(cell.Get<MicrobeControl>().MovementDirection.LengthSquared()).IsGreater(0.0f);
        var away = cell.Get<WorldPosition>().Position - session.Player.Get<WorldPosition>().Position;
        AssertThat((cell.Get<MicrobeAI>().TargetPosition - here).Dot(away)).IsGreater(0.0f);
    }

    private static Intake RunTrial(string treatment, int seed, bool full)
    {
        bool loaded = treatment is "basal" or "granules";
        bool ai = loaded || treatment is "ai" or "stop" or "guard";
        using var session = new ContractileInjectorTests.Session(aiCarrier: ai, transport: 10, hydrolases: 5,
            volumeChange: treatment is "engulf" or "large" ? 200 : 0, seed: seed, granules: treatment == "granules");
        var sim = session.Simulation;
        var hunter = ai ? session.Other : session.Player;
        var prey = ai ? session.Player : session.Other;
        var attacker = new Collector(hunter);
        foreach (var id in Food)
            prey.Get<CompoundStorage>().Compounds.Compounds[id] = 0;

        if (loaded)
            prey.Get<CompoundStorage>().Compounds.AddCompound(Compound.Glucose, 0.75f, true);

        sim.CloudSystem.EmptyAllClouds();
        session.Aim(Vector3.Forward);
        session.Player.Get<MicrobeControl>().LookAtPoint = Vector3.Forward * 10;
        session.Other.Get<MicrobeControl>().LookAtPoint = Vector3.Back * 10;
        prey.Get<Health>().CurrentHealth = 1;
        sim.RunAI = ai;
        if (!ai)
            hunter.Get<MicrobeControl>().InjectorArmed = true;

        var physics = sim.PhysicalWorld;
        var shooter = hunter.Get<Physics>().Body!;
        var victim = prey.Get<Physics>().Body!;
        var firing = physics.ReadBodyPosition(shooter);
        var target = physics.ReadBodyPosition(victim);
        for (int i = 0; i < 50 && prey.Get<OrganelleContainer>().Wound == null; ++i)
        {
            firing = physics.ReadBodyPosition(shooter);
            target = physics.ReadBodyPosition(victim);
            session.Step();
        }

        AssertThat(prey.Get<OrganelleContainer>().Wound?.Attacker == hunter).IsTrue();

        // The passive hunter shares one meal with the rival. Don't keep firing after the kill.
        if (!ai)
            hunter.Get<MicrobeControl>().InjectorArmed = false;

        if (treatment == "guard")
            StopSwimming();

        var release = prey.Get<OrganelleContainer>().Release!;
        var opening = new Dictionary<Compound, float>(release.Compounds);

        // An empty ancestral victim releases 90% of its structural carbon at six C per glucose.
        if (loaded)
        {
            AssertThat(opening[Compound.Glucose]).IsGreater(1.5f);
        }
        else
        {
            AssertThat(opening[Compound.Glucose]).IsEqualApprox(0.9041667f, 0.0001f);
        }

        var rival = treatment == "rival" ? new Collector(session.SpawnScavenger()) : null;
        for (int i = 0; i < 20 && prey.Get<OrganelleContainer>().Wound != null; ++i)
        {
            if (!loaded && treatment is not ("ai" or "stop"))
            {
                physics.SetBodyPositionAndRotation(shooter, firing.Position, firing.Rotation);
                physics.SetBodyPositionAndRotation(victim, target.Position, target.Rotation);
            }

            session.Step();
        }

        // "stop" and "ai" have identical steering through rupture. Only now do they diverge.
        if (treatment == "stop")
            StopSwimming();

        var chunk = sim.FindFirstEntityWithComponent<CompoundVenter>();
        var fragment = chunk.Get<CompoundStorage>().Compounds;
        var withdrawals = fragment.FlowAccount = new CompoundFlowAccount { Cumulative = true };
        if (treatment == "sealed")
            chunk.Get<CompoundVenter>().VentingPrevented = true;

        int seconds = full ? 90 : loaded ? 30 : 3;
        int ticks = 0;
        while (ticks < seconds / Step && !hunter.Get<Health>().Dead && rival?.Cell.Get<Health>().Dead != true)
        {
            session.Step();

            // Physics does not drive the scene tree's cloud diffusion and advection clock.
            sim.CloudSystem._Process(Step);
            ++ticks;

            // A new fragment needs one simulation tick for its model and collision body.
            // Keep the material vented in that tick in the same sample as later digestion.
            if (ticks == 1 && treatment is ("engulf" or "rival"))
            {
                var eater = rival?.Cell ?? hunter;
                AssertThat(chunk.Get<SpatialInstance>().GraphicalInstance != null).IsTrue();
                using var engulfing = new EngulfingSystem(sim, new DummySpawnSystem(), sim.EntitySystem);
                AssertThat(engulfing.CheckStartEngulfingOnCandidate(ref eater.Get<CellProperties>(),
                    ref eater.Get<Engulfer>(), ref eater.Get<SpeciesMember>(), eater, chunk)).IsTrue();
            }

            if (ticks == EarlySample)
                Report();
        }

        if (ticks != EarlySample)
            Report();

        var glucose = attacker.Measure(Compound.Glucose);
        if (full && !loaded && !hunter.Get<Health>().Dead)
        {
            AssertThat(ticks * Step).IsEqual(90.0f);
            attacker.CompleteDivision(session, treatment, seed);
        }

        return glucose;

        void StopSwimming()
        {
            sim.RunAI = false;
            hunter.Get<MicrobeControl>().MovementDirection = Vector3.Zero;
            hunter.Get<MicrobeControl>().Sprinting = false;
            physics.SetBodyVelocity(shooter, Vector3.Zero, Vector3.Zero);
        }

        void Report()
        {
            foreach (var id in Food)
            {
                float vent = withdrawals.Totals.GetValueOrDefault((id, "FLOW_OTHER_USE", false)).Actual;
                float eaten = withdrawals.Totals.GetValueOrDefault((id, "FLOW_DIGESTION", false)).Actual;
                float left = fragment.GetCompoundAmount(id);
                double water = Water(sim.CloudSystem, id);
                var intake = attacker.Measure(id);
                var other = rival?.Measure(id);
                AssertThat(intake.Jet + vent + eaten + left).IsEqualApprox(opening[id], 0.002f);
                if (treatment == "sealed")
                {
                    AssertThat(intake.Cloud + intake.Digestion).IsEqual(0.0f);
                    AssertThat(vent + eaten).IsEqual(0.0f);
                }
                else if (treatment is "engulf" or "rival")
                {
                    AssertThat((other ?? intake).Digestion).IsGreater(0.0f);
                    AssertThat(vent).IsEqualApprox(Step, 0.0001f);
                    if (other != null)
                    {
                        AssertThat(other.Value.Jet).IsEqual(0.0f);
                        AssertThat(intake.Digestion).IsEqual(0.0f);
                    }
                }
                else
                {
                    // The isolated water has no other source or sink. Absorption and the
                    // unclaimed stock must account for everything released to the grid.
                    AssertThat(intake.Cloud + (float)water).IsEqualApprox(vent, 0.002f);
                    AssertThat(intake.Cloud).IsGreater(0.0f);

                    if (full && ticks != EarlySample && treatment is "wait" or "ai")
                    {
                        if (id == Compound.Glucose)
                        {
                            AssertThat(intake.Jet + intake.Cloud).IsEqualApprox(opening[id], 0.002f);
                            AssertThat(intake.OtherUse).IsGreater(0.0f).IsLess(opening[id]);
                        }
                        else
                        {
                            AssertThat(intake.Reproduction).IsGreater(0.95f * opening[id]);
                        }
                    }
                }

                GD.Print(loaded ? "ReserveTrial " : "Scavenging ", JsonSerializer.Serialize(new
                {
                    Treatment = treatment,
                    Seed = seed,
                    Seconds = ticks * Step,
                    Health = hunter.Get<Health>().CurrentHealth,
                    Compound = id.ToString(),
                    Released = opening[id],
                    Vented = vent,
                    Digested = eaten,
                    Fragment = left,
                    Water = water,
                    Hunter = intake,
                    Rival = other,
                }));
            }
        }
    }

    private static double Water(CompoundCloudSystem clouds, Compound id)
    {
        double water = 0;
        foreach (var node in clouds.GetChildren())
        {
            if (node is not CompoundCloudPlane plane)
                continue;

            int index = Array.IndexOf(plane.Compounds, id);
            if (index < 0)
                continue;

            foreach (var density in plane.Density)
                water += density[index];
        }

        return water * Constants.ABSORPTION_RATIO;
    }

    private readonly record struct Intake(float Jet, float Cloud, float Digestion, float Stored,
        float OtherUse, float Reproduction, float Quota);

    private sealed class Collector
    {
        public readonly Entity Cell;
        private readonly CompoundBag bag;
        private readonly CompoundFlowAccount account = new() { Cumulative = true };
        private readonly Dictionary<Compound, float> initial = new();
        private readonly Dictionary<Compound, float> quota = new();

        public Collector(Entity cell)
        {
            Cell = cell;
            bag = cell.Get<CompoundStorage>().Compounds;
            foreach (var id in Food)
                bag.Compounds[id] = 0;

            bag.FlowAccount = account;
            var species = cell.Get<SpeciesMember>().Species;
            cell.Get<OrganelleContainer>().CalculateTotalReproductionCompounds(cell, species, quota);
            cell.Get<OrganelleContainer>().CalculateAlreadyAbsorbedCompounds(ref cell.Get<ReproductionStatus>(),
                cell, species, initial);
        }

        public Intake Measure(Compound id)
        {
            var current = new Dictionary<Compound, float>();
            Cell.Get<OrganelleContainer>().CalculateAlreadyAbsorbedCompounds(ref Cell.Get<ReproductionStatus>(),
                Cell, Cell.Get<SpeciesMember>().Species, current);
            float growth = current.GetValueOrDefault(id) - initial.GetValueOrDefault(id);
            float jet = account.Totals.GetValueOrDefault((id, "CONTRACTILE_INJECTOR", true)).Actual;
            float cloud = account.Totals.GetValueOrDefault((id, "FLOW_ABSORPTION", true)).Actual;
            float digestion = account.Totals.GetValueOrDefault((id, "FLOW_DIGESTION", true)).Actual;
            float paid = account.Totals.GetValueOrDefault((id, "REPRODUCTION", false)).Actual;
            float used = 0;
            foreach (var (key, flow) in account.Totals)
            {
                if (key.Compound == id && !key.Gain && key.Source != "REPRODUCTION")
                    used += flow.Actual;
            }

            float stored = bag.GetCompoundAmount(id);
            float total = quota.GetValueOrDefault(id);
            AssertThat(paid).IsEqualApprox(growth, 0.002f);
            AssertThat(stored + paid + used).IsEqualApprox(jet + cloud + digestion, 0.002f);
            if (id != Compound.Glucose)
                AssertThat(used).IsEqual(0.0f);

            return new Intake(jet, cloud, digestion, stored, used, paid, total);
        }

        public void CompleteDivision(ContractileInjectorTests.Session session, string treatment, int seed)
        {
            // End the isolated phase before adding unlabelled nutrients. Follow the actual
            // growth system until a daughter appears. No residual water can enter this budget.
            var sim = session.Simulation;
            sim.RunAI = false;
            Cell.Get<CompoundAbsorber>().AbsorptionRate = 0;
            Cell.Get<MicrobeControl>().MovementDirection = Vector3.Zero;
            var supply = bag.FlowAccount = new CompoundFlowAccount { Cumulative = true };
            var cells = new List<Entity>();
            var query = new QueryDescription().WithAll<MicrobeSpeciesMember>();
            var species = Cell.Get<MicrobeSpeciesMember>().Species;
            int ticks = 0;
            for (; ticks < 6000; ++ticks)
            {
                bag.AddCompound(Compound.ATP, 1);
                bag.AddCompound(Compound.Ammonia, 1);
                bag.AddCompound(Compound.Phosphates, 1);
                session.Step();
                cells.Clear();
                sim.EntitySystem.Query(query, cells.Add);
                if (cells.Exists(cell => cell != Cell && cell.Get<MicrobeSpeciesMember>().Species == species))
                    break;
            }

            AssertThat(ticks).IsLess(6000);
            foreach (var id in new[] { Compound.Ammonia, Compound.Phosphates })
            {
                float prey = account.Totals.GetValueOrDefault((id, "REPRODUCTION", false)).Actual;
                float supplement = supply.Totals.GetValueOrDefault((id, "REPRODUCTION", false)).Actual;
                float prior = initial.GetValueOrDefault(id);
                AssertThat(prior + prey + supplement).IsEqualApprox(quota[id], 0.003f);
                AssertThat(supply.Totals.GetValueOrDefault((id, "FLOW_ABSORPTION", true)).Actual).IsEqual(0.0f);
                AssertThat(supply.Totals.GetValueOrDefault((id, "FLOW_DIGESTION", true)).Actual).IsEqual(0.0f);
                GD.Print("Daughter ", JsonSerializer.Serialize(new
                {
                    Treatment = treatment,
                    Seed = seed,
                    Compound = id.ToString(),
                    Prior = prior,
                    Prey = prey,
                    Supplement = supplement,
                    Quota = quota[id],
                    Seconds = (ticks + 1) * Step,
                }));
            }
        }
    }
}
