using System;
using System.Collections.Generic;
using Arch.Core;
using Arch.Core.Extensions;
using Components;
using GdUnit4;
using Godot;
using Systems;
using Test.Utils;
using static GdUnit4.Assertions;

[TestSuite]
[RequireGodotRuntime]
public class ContractileInjectorTests
{
    [TestCase]
    public void ReinforcementOnlyBypassesArmorAndIncreasesProteinAndConstructionCosts()
    {
        var definition = SimulationParameters.Instance.GetOrganelleType("contractileInjector");
        AssertThat(definition.AutoEvoCanPlace).IsFalse();
        var slider = definition.PenetrationSlider!;
        for (int level = 0; level <= 3; ++level)
        {
            var upgrades = new OrganelleUpgrades();
            upgrades.SetSlider(slider, level);
            var injector = new PlacedOrganelle(definition, new Hex(0, 0), 0, upgrades);
            var demand = BacterialPhysiology.SystemDemand(injector, 1, null, 1);
            AssertThat(demand.Interior).IsEqualApprox(0.08f, 0.0001f);
            AssertThat(demand.Surface).IsEqualApprox(0.05f, 0.0001f);
            AssertThat(demand.Enzymes).IsEqualApprox(0.05f + 0.02f * level, 0.0001f);
            AssertThat(BacterialExpression.Construction(injector)).IsEqualApprox(1 + 0.2f * level, 0.0001f);
            AssertThat(slider.Cost(0, level)).IsEqual(5.0 * level);
            AssertThat(InjectorCombat.Damage(injector, 0)).IsEqual(25.0f);
            AssertThat(InjectorCombat.Damage(injector, 1)).IsEqual(level == 0 ? 20.0f : 25.0f);
            AssertThat(InjectorCombat.Damage(injector, 5)).IsEqual(5.0f * level);
        }
    }

    [TestCase]
    public void PayloadStrengthScalesDeliveredDamageWithoutBypassingArmor()
    {
        var definition = SimulationParameters.Instance.GetOrganelleType("contractileInjector");
        var strength = definition.PayloadStrengthSlider!;
        var penetration = definition.PenetrationSlider!;
        AssertThat(strength.Level(null)).IsEqual(0);
        AssertThat(strength.Cost(0, 3)).IsEqual(15.0);
        AssertThat(strength.Cost(3, 0)).IsEqual(6.0);
        for (int level = 0; level <= 3; ++level)
        {
            for (int pierce = 0; pierce <= 3; ++pierce)
            {
                var upgrades = new OrganelleUpgrades();
                upgrades.SetSlider(penetration, pierce);
                upgrades.SetSlider(strength, level);
                var injector = new PlacedOrganelle(definition, default, 0, upgrades);
                for (int armor = 0; armor <= 5; ++armor)
                {
                    float expected = (25 + 5 * level) * (1 - 0.2f * Math.Max(0, armor - pierce));
                    AssertThat(InjectorCombat.Damage(injector, armor)).IsEqualApprox(expected, 0.0001f);
                }

                var demand = BacterialPhysiology.SystemDemand(injector, 1, null, 1);
                AssertThat(demand.Enzymes).IsEqualApprox(0.05f + 0.02f * (pierce + level), 0.0001f);
                AssertThat(demand.Interior).IsEqual(0.08f);
                AssertThat(demand.Surface).IsEqualApprox(0.05f, 0.000001f);
                AssertThat(BacterialExpression.Construction(injector)).IsEqualApprox(1 + 0.2f * pierce, 0.0001f);
                AssertThat(BacterialExpression.SliderCost(definition, null, upgrades)).IsEqual(5.0 * (pierce + level));
            }
        }
    }

    [TestCase(-65)]
    [TestCase(0)]
    [TestCase(700)]
    public void EachAdditionalSiteReservesMembraneAndProteinAcrossAllArrangements(int volumeChange)
    {
        var cell = SimulationCacheTestFixtures.CreateMicrobe(1, "carrier", "single", "cytoplasm",
            "contractileInjector");
        cell.Morphology = cell.Morphology with { VolumeChange = volumeChange };
        var body = new BacterialGeometry(cell.Morphology);
        var system = cell.Organelles[1];
        var penetration = system.Definition.PenetrationSlider!;
        var strength = system.Definition.PayloadStrengthSlider!;
        var speed = system.Definition.ReassemblySpeedSlider!;
        var baseline = BacterialPhysiology.Calculate([cell.Organelles[0]], cell.Morphology);
        foreach (var pattern in Enum.GetValues<InjectorArrangement>())
        {
            var (minimum, maximum, step, _) = InjectorUpgrades.Range(pattern);
            for (int count = minimum; count <= maximum; count += step)
            {
                var upgrades = system.ModifiableUpgrades = new OrganelleUpgrades
                {
                    CustomUpgradeData = new InjectorUpgrades(pattern, count, 80, -15),
                };

                var budget = cell.Physiology;
                float protein = 0.03f + 0.02f * count;
                float membrane = 0.04f + 0.01f * count;
                AssertThat(budget.ProteinLoad).IsEqualApprox(baseline.ProteinLoad + protein / body.Volume, 0.00001f);
                AssertThat(budget.MembraneLoad).IsEqualApprox(baseline.MembraneLoad + membrane / body.Area, 0.00001f);
                AssertThat(budget.CytoplasmLoad).IsEqualApprox(baseline.CytoplasmLoad + 0.08f / body.Volume, 0.00001f);
                AssertThat(BacterialExpression.Construction(system)).IsEqual(1.0f);
                AssertThat(BacterialExpression.Maintenance(system)).IsEqual(0.0f);

                CheckEdit(strength, 1, 1.4f);
                CheckEdit(penetration, 2, 2.2f);
                CheckEdit(strength, 3, 3.0f);
                CheckEdit(penetration, 3, 3.4f);
                CheckEdit(penetration, 2, 3.0f);
                CheckEdit(strength, 0, 1.8f);
                CheckEdit(strength, 1, 2.2f);
                var beforeSpeed = cell.Physiology;
                upgrades.SetSlider(speed, 3);
                AssertThat(cell.Physiology == beforeSpeed).IsTrue();
                var placed = new PlacedOrganelle(system.Definition, system.Position, 0, upgrades);
                var live = BacterialPhysiology.SystemDemand(placed, body.Volume, null, 1);
                AssertThat(live.Surface).IsEqualApprox(membrane, 0.000001f);
                AssertThat(live.Enzymes).IsEqualApprox(protein * 2.2f, 0.0001f);
                AssertThat(BacterialExpression.Construction(placed)).IsEqualApprox(1.4f, 0.0001f);

                void CheckEdit(OrganelleSlider dial, int level, float expected)
                {
                    float factor = BacterialExpression.InjectorInvestment(system.Definition, upgrades, dial, level);
                    var preview = BacterialPhysiology.Calculate(cell.Organelles.Organelles, cell.Morphology, system,
                        factor, dial);
                    float expectedLoad = baseline.ProteinLoad + protein * expected / body.Volume;
                    AssertThat(preview.ProteinLoad).IsEqualApprox(expectedLoad, 0.00001f);
                    AssertThat(preview.MembraneLoad).IsEqual(budget.MembraneLoad);
                    AssertThat(preview.CytoplasmLoad).IsEqual(budget.CytoplasmLoad);
                    upgrades.SetSlider(dial, level);
                    AssertThat(cell.Physiology == preview).IsTrue();
                }
            }
        }
    }

    [TestCase(0, 1.34f, 0.25f)]
    [TestCase(1, 1.116667f, 0.30f)]
    [TestCase(2, 0.957143f, 0.35f)]
    [TestCase(3, 0.8375f, 0.40f)]
    public void ReassemblySpeedTradesTimeForATPPerShot(int level, float seconds, float atp)
    {
        using var session = new Session(speed: level);
        var injector = session.Player.Get<OrganelleContainer>().Injector!;
        var speed = injector.Definition.ReassemblySpeedSlider!;
        AssertThat(speed.Level(null)).IsEqual(0);
        AssertThat(speed.Cost(0, level)).IsEqual(5.0 * level);
        AssertThat(speed.Cost(level, 0)).IsEqual(2.0 * level);
        AssertThat(BacterialExpression.Investment(injector.Definition, injector.Upgrades)).IsEqual(1.0f);
        AssertThat(BacterialExpression.Construction(injector)).IsEqual(1.0f);

        var bag = session.Player.Get<CompoundStorage>().Compounds;
        ref var control = ref session.Player.Get<MicrobeControl>();
        float before = session.Other.Get<Health>().CurrentHealth;
        control.InjectorArmed = true;
        session.Aim(Vector3.Forward);
        session.Tick();
        AssertThat(session.Other.Get<Health>().CurrentHealth).IsEqual(before - 25);
        AssertThat(session.Other.Get<OrganelleContainer>().Wound == null).IsTrue();
        AssertThat(control.InjectorCooldown).IsEqualApprox(1.16f + seconds, 0.0001f);
        AssertThat(InjectorCombat.TryGetCooldown(session.Player, out float fraction)).IsTrue();
        AssertThat(fraction).IsEqual(1.0f);

        session.Tick(1);
        AssertThat(injector.OrganelleAnimation!.CurrentAnimationPosition).IsEqualApprox(1.0, 0.0001);
        AssertThat(bag.GetCompoundAmount(Compound.ATP)).IsEqual(5.0f);

        // Cross into the rebuild in a single tick. Half the new sheath costs half the total ATP.
        session.Tick(0.16f + seconds / 2);
        AssertThat(injector.OrganelleAnimation.CurrentAnimationPosition).IsEqualApprox(1.83, 0.0001);
        AssertThat(control.InjectorCooldown).IsEqualApprox(seconds / 2, 0.0001f);
        AssertThat(bag.GetCompoundAmount(Compound.ATP)).IsEqualApprox(5 - atp / 2, 0.0001f);
        session.Tick(seconds / 2 + 0.001f);
        AssertThat(session.Other.Get<Health>().CurrentHealth).IsEqual(before - 50);
        AssertThat(bag.GetCompoundAmount(Compound.ATP)).IsEqualApprox(5 - atp, 0.0001f);
        control.InjectorArmed = false;
        session.Tick(3);
        session.Tick(3);
        AssertThat(control.InjectorCooldown).IsEqual(0.0f);
        AssertThat(bag.GetCompoundAmount(Compound.ATP)).IsEqualApprox(5 - 2 * atp, 0.0001f);
    }

    [TestCase(1.0f, 1.34f, 0.25f)]
    [TestCase(1.6f, 0.8375f, 0.4f)]
    public void OnlyReassemblyNeedsEnergyAndPartialPaymentPreservesProgress(float rate, float seconds, float atp)
    {
        var combat = new InjectorCombat { EnergyCostMultiplier = 2 };
        var cycle = new InjectorCombat.Cycle(rate);
        var bag = new CompoundBag(10);
        float stalled = combat.AdvanceCycle(cycle.Duration, 3, bag, cycle);
        AssertThat(stalled).IsEqualApprox(seconds, 0.0001f);
        bag.Compounds[Compound.ATP] = atp;
        float halfway = combat.AdvanceCycle(stalled, 2, bag, cycle);
        AssertThat(halfway).IsEqualApprox(stalled / 2, 0.0001f);
        AssertThat(combat.AdvanceCycle(halfway, 2, bag, cycle)).IsEqual(halfway);
        bag.Compounds[Compound.ATP] = 1;
        AssertThat(combat.AdvanceCycle(halfway, 2, bag, cycle)).IsEqual(0.0f);
        AssertThat(bag.GetCompoundAmount(Compound.ATP)).IsEqualApprox(1 - atp, 0.0001f);
    }

    [TestCase]
    public void ArmedInjectorOnlyHitsEnemiesInFrontAndKeepsRebuildingWhenDisarmed()
    {
        using var session = new Session();
        var player = session.Player;
        var other = session.Other;
        ref var control = ref player.Get<MicrobeControl>();
        ref var health = ref other.Get<Health>();
        float before = health.CurrentHealth;
        session.Aim(Vector3.Forward);
        session.Tick();
        AssertThat(control.InjectorCooldown).IsEqual(0.0f);
        control.InjectorArmed = true;
        session.Aim(Vector3.Back);
        session.Tick();
        session.Aim(Vector3.Forward * 3);
        session.Tick();
        AssertThat(control.InjectorCooldown).IsEqual(0.0f);

        session.Aim(Vector3.Forward);
        uint enemy = other.Get<SpeciesMember>().ID;
        other.Get<SpeciesMember>().ID = player.Get<SpeciesMember>().ID;
        session.Tick();
        AssertThat(control.InjectorCooldown).IsEqual(0.0f);
        AssertThat(health.CurrentHealth).IsEqual(before);
        other.Get<SpeciesMember>().ID = enemy;
        session.Tick();
        AssertThat(health.CurrentHealth).IsEqual(before - 25);
        AssertThat(control.InjectorCooldown).IsEqual(InjectorCombat.Cycle.BaseDuration);
        session.Tick();
        AssertThat(health.CurrentHealth).IsEqual(before - 25);
        control.InjectorArmed = false;
        session.Tick(3);
        AssertThat(control.InjectorCooldown).IsEqual(0.0f);
        AssertThat(health.CurrentHealth).IsEqual(before - 25);
    }

    [TestCase(0, 25)]
    [TestCase(3, 40)]
    public void OverlappingForwardFanDeliversOneHit(int strength, int damage)
    {
        using var session = new Session(layout: new InjectorUpgrades(InjectorArrangement.Polar, 3, 0),
            strength: strength);
        ref var control = ref session.Player.Get<MicrobeControl>();
        control.InjectorArmed = true;
        float before = session.Other.Get<Health>().CurrentHealth;
        session.Aim(Vector3.Forward);
        session.Tick();
        AssertThat(control.InjectorFiringSite).IsEqual(0);
        AssertThat(session.Other.Get<Health>().CurrentHealth).IsEqual(before - damage);
    }

    [TestCase(0, 2.5f, 0.25f)]
    [TestCase(3, 1.9975f, 0.40f)]
    public void RearBlockConsumesTheFrontShotUntilTheSharedCycleFinishes(int speed, float duration, float cost)
    {
        using var session = new Session(5, layout: new InjectorUpgrades(InjectorArrangement.Bipolar), speed: speed);
        var injector = session.Player.Get<OrganelleContainer>().Injector!;
        var model = (ContractileInjector)injector.OrganelleGraphics!;
        AssertThat(model.Attachments.Count).IsEqual(2);
        var material = (ShaderMaterial)model.Attachments[0].MaterialOverride;
        AssertThat(model.Attachments[1].GetInstanceShaderParameter("site").AsSingle()).IsEqual(1.0f);
        ref var control = ref session.Player.Get<MicrobeControl>();
        control.InjectorArmed = true;
        session.Aim(Vector3.Back);
        session.Tick();
        AssertThat(control.InjectorFiringSite).IsEqual(1);
        AssertThat(control.InjectorBlockFraction).IsGreater(0.0f);
        AssertThat(material.GetShaderParameter("firingSite").AsSingle()).IsEqual(1.0f);
        session.Aim(Vector3.Forward);
        session.Tick(duration - 0.5f);
        AssertThat(control.InjectorFiringSite).IsEqual(1);
        AssertThat(control.InjectorCooldown).IsEqualApprox(0.5f, 0.0001f);
        session.Tick(0.51f);
        AssertThat(control.InjectorCooldown).IsEqualApprox(duration, 0.0001f);
        AssertThat(control.InjectorFiringSite).IsEqual(0);
        AssertThat(material.GetShaderParameter("firingSite").AsSingle()).IsEqual(0.0f);
        var bag = session.Player.Get<CompoundStorage>().Compounds;
        AssertThat(bag.GetCompoundAmount(Compound.ATP)).IsEqualApprox(5 - cost, 0.0001f);
    }

    [TestCase]
    public void LateralPortsCoverBothFlanksWithoutShootingAhead()
    {
        using var session = new Session(layout: new InjectorUpgrades(InjectorArrangement.Lateral, 2));
        ref var control = ref session.Player.Get<MicrobeControl>();
        control.InjectorArmed = true;
        float before = session.Other.Get<Health>().CurrentHealth;
        session.Aim(Vector3.Forward);
        session.Tick();
        AssertThat(control.InjectorCooldown).IsEqual(0.0f);
        session.Aim(Vector3.Left);
        session.Tick();
        AssertThat(control.InjectorCooldown).IsEqual(InjectorCombat.Cycle.BaseDuration);
        session.Aim(Vector3.Right);
        session.Tick(1);
        AssertThat(session.Other.Get<Health>().CurrentHealth).IsEqual(before - 25);
        session.Tick(2);
        AssertThat(session.Other.Get<Health>().CurrentHealth).IsEqual(before - 50);
    }

    [TestCase(InjectorArrangement.Polar, 50)]
    [TestCase(InjectorArrangement.Peritrichous, 100)]
    [TestCase(InjectorArrangement.Equatorial, 100)]
    public void RotatedSitesCanHitPreyInTheSwimmingPlane(InjectorArrangement arrangement, int spread)
    {
        using var session = new Session(layout: new InjectorUpgrades(arrangement, spread: spread, rotation: 30));
        ref var control = ref session.Player.Get<MicrobeControl>();
        control.InjectorArmed = true;
        float angle = session.Player.Get<OrganelleContainer>().InjectorAimOffset;
        AssertThat(Math.Abs(angle)).IsGreater(0.1f);
        session.Aim(Vector3.Forward.Rotated(Vector3.Up, -angle));
        session.Tick();
        AssertThat(control.InjectorCooldown).IsEqual(InjectorCombat.Cycle.BaseDuration);
        AssertThat(control.InjectorFiringSite).IsEqual(0);
    }

    [TestCase(0)]
    [TestCase(3)]
    public void BlockedStrikeShowsImpactAndConsumesTheWholeCycleWithoutDamagingTheWall(int strength)
    {
        using var session = new Session(5, strength: strength);
        ref var control = ref session.Player.Get<MicrobeControl>();
        ref var target = ref session.Other.Get<Health>();
        float before = target.CurrentHealth;
        control.InjectorArmed = true;
        session.Aim(Vector3.Forward);
        session.Tick();
        AssertThat(control.InjectorCooldown).IsEqual(InjectorCombat.Cycle.BaseDuration);
        AssertThat(control.InjectorBlockFraction).IsGreater(0.0f);
        session.Tick(0.1f);
        var injector = session.Player.Get<OrganelleContainer>().Injector!;
        var model = (ContractileInjector)injector.OrganelleGraphics!;
        var material = (ShaderMaterial)model.Attachments[0].MaterialOverride;
        AssertThat(material.GetShaderParameter("block").AsVector2().X).IsEqual(control.InjectorBlockFraction);
        AssertThat(material.GetShaderParameter("stroke").AsVector3().X).IsEqualApprox(1, 0.001f);
        session.Tick(2.3f);
        AssertThat(control.InjectorCooldown).IsEqualApprox(0.1f, 0.001f);
        session.Tick(0.2f);
        AssertThat(control.InjectorCooldown).IsEqual(InjectorCombat.Cycle.BaseDuration);
        AssertThat(session.Other.Get<OrganelleContainer>().ArmorPoints).IsEqual(5);
        AssertThat(target.CurrentHealth).IsEqual(before);
    }

    [TestCase(0, 10)]
    [TestCase(3, 16)]
    public void ArmorAndEncrustationEachReduceDamageOnce(int strength, int damage)
    {
        using var session = new Session(5, 2, strength: strength);
        ref var control = ref session.Player.Get<MicrobeControl>();
        ref var target = ref session.Other.Get<Health>();
        float before = target.CurrentHealth;
        target.EncrustationLevel = 1;
        control.InjectorArmed = true;
        session.Aim(Vector3.Forward);
        session.Tick();
        float expected = before - damage * (1 - PilusStrength.DamageReduction(1));
        AssertThat(target.CurrentHealth).IsEqualApprox(expected, 0.001f);
        AssertThat(control.InjectorBlockFraction).IsEqual(0.0f);
    }

    [TestCase(0, 0, "stay")]
    [TestCase(5, 0, "stay")]
    [TestCase(10, 0, "stay")]
    [TestCase(10, 5, "stay")]
    [TestCase(10, 5, "leave")]
    [TestCase(10, 5, "partial")]
    [TestCase(10, 5, "full")]
    [TestCase(10, 5, "stocked")]
    [TestCase(10, 5, "drift")]
    [TestCase(10, 5, "turn")]
    [TestCase(0, 0, "large")]
    public void MeasureInjectorMeal(int transport, int hydrolases, string treatment)
    {
        using var session = new Session(transport: transport, hydrolases: hydrolases,
            volumeChange: treatment == "large" ? 200 : 0);
        var predator = session.Player;
        var prey = session.Other;
        var bag = predator.Get<CompoundStorage>().Compounds;
        var food = new[] { Compound.Glucose, Compound.Ammonia, Compound.Phosphates };
        foreach (var compound in food)
        {
            bag.SetUseful(compound);
            bag.Compounds[compound] = treatment == "full" ? bag.GetCapacityForCompound(compound) : 0;
            prey.Get<CompoundStorage>().Compounds.Compounds[compound] = treatment == "stocked" ? 0.5f : 0;
        }

        session.Aim(Vector3.Forward);
        predator.Get<MicrobeControl>().LookAtPoint = Vector3.Forward * 10;
        prey.Get<MicrobeControl>().LookAtPoint = Vector3.Back * 10;
        var physics = session.Simulation.PhysicalWorld;
        physics.SetBodyVelocity(predator.Get<Physics>().Body!, Vector3.Zero, Vector3.Zero);
        physics.SetBodyVelocity(prey.Get<Physics>().Body!, Vector3.Zero, Vector3.Zero);
        predator.Get<MicrobeControl>().InjectorArmed = true;
        prey.Get<Health>().CurrentHealth = 1;
        session.Tick();
        AssertThat(prey.Get<Health>().CurrentHealth).IsEqual(0.0f);
        AssertThat(prey.Get<OrganelleContainer>().Wound?.Attacker == predator).IsTrue();
        session.Step();
        if (treatment == "turn")
            physics.SetBodyVelocity(prey.Get<Physics>().Body!, Vector3.Zero, Vector3.Up * 4);

        var release = prey.Get<OrganelleContainer>().Release!;
        var opening = new Dictionary<Compound, float>(release.Compounds);
        var account = bag.FlowAccount = new CompoundFlowAccount { Cumulative = true };
        var scavenger = transport == 10 && hydrolases == 5 && treatment is ("stay" or "leave") ?
            session.SpawnScavenger() :
            Entity.Null;
        var query = new QueryDescription().WithAll<CompoundStorage, CompoundVenter>();
        var debris = new List<Entity>();
        for (int step = 0; step < 20 && prey.Get<OrganelleContainer>().Wound != null; ++step)
        {
            if (treatment is not ("drift" or "turn"))
            {
                bool leave = (treatment == "leave" && step < 5) || (treatment == "partial" && step >= 9);
                session.Aim(Vector3.Forward);
                if (leave)
                {
                    physics.SetBodyPositionAndRotation(predator.Get<Physics>().Body!, Vector3.Back * 6,
                        Quaternion.Identity);
                }
            }

            session.Simulation.EntitySystem.Query(query, debris.Add);
            AssertThat(debris.Count).IsEqual(0);
            session.Step();
        }

        session.Simulation.EntitySystem.Query(query, debris.Add);
        AssertThat(debris.Count).IsEqual(1);
        foreach (var compound in food)
        {
            float gain = account.Totals.GetValueOrDefault((compound, "CONTRACTILE_INJECTOR", true)).Actual;
            float remains = debris[0].Get<CompoundStorage>().Compounds.GetCompoundAmount(compound);
            GD.Print(FormattableString.Invariant(
                $"Injector meal {transport} {hydrolases} {treatment} {compound} {opening[compound]} {gain} {remains}"));
            AssertThat(opening[compound]).IsEqualApprox(gain + remains, 0.0001f);
            AssertThat(remains).IsGreater(0.0f);
            if (treatment is "leave" or "turn" || (transport == 0 && treatment != "large"))
            {
                AssertThat(gain).IsEqual(0.0f);
            }
            else if (treatment is "stay" or "partial" or "large" or "stocked")
            {
                AssertThat(gain).IsGreater(0.0f);
            }
        }

        if (scavenger != Entity.Null)
        {
            // Let the fragment's model load before starting the engulfment animation.
            session.Step();
            using var engulfing = new EngulfingSystem(session.Simulation, new DummySpawnSystem(),
                session.Simulation.EntitySystem);
            AssertThat(engulfing.CheckStartEngulfingOnCandidate(ref scavenger.Get<CellProperties>(),
                ref scavenger.Get<Engulfer>(), ref scavenger.Get<SpeciesMember>(), scavenger, debris[0])).IsTrue();
            session.Step();
            AssertThat(debris[0].Get<AttachedToEntity>().AttachedTo).IsEqual(scavenger);
        }
    }

    [TestCase(101, false)]
    [TestCase(101, true)]
    [TestCase(102, false)]
    [TestCase(102, true)]
    [TestCase(103, false)]
    [TestCase(103, true)]
    [TestCase(104, false)]
    [TestCase(104, true)]
    [TestCase(105, false)]
    [TestCase(105, true)]
    [TestCase(106, false)]
    [TestCase(106, true)]
    public void MeasureInjectorMealWithAISteering(int seed, bool hold)
    {
        using var session = new Session(aiCarrier: true, transport: 10, hydrolases: 5, seed: seed);
        var prey = session.Player;
        var hunter = session.Other;
        var food = new[] { Compound.Glucose, Compound.Ammonia, Compound.Phosphates };
        foreach (var compound in food)
        {
            hunter.Get<CompoundStorage>().Compounds.Compounds[compound] = 0;
            prey.Get<CompoundStorage>().Compounds.Compounds[compound] = 0;
        }

        prey.Get<Health>().CurrentHealth = 1;
        prey.Get<MicrobeControl>().LookAtPoint = Vector3.Forward * 10;
        session.Simulation.RunAI = true;
        session.Aim(Vector3.Forward);
        var world = session.Simulation.PhysicalWorld;
        var hunterBody = hunter.Get<Physics>().Body!;
        var preyBody = prey.Get<Physics>().Body!;
        var firing = world.ReadBodyPosition(hunterBody);
        var target = world.ReadBodyPosition(preyBody);
        for (int i = 0; i < 50 && prey.Get<OrganelleContainer>().Wound == null; ++i)
        {
            firing = world.ReadBodyPosition(hunterBody);
            target = world.ReadBodyPosition(preyBody);
            session.Step();
        }

        AssertThat(prey.Get<OrganelleContainer>().Wound?.Attacker == hunter).IsTrue();
        var release = prey.Get<OrganelleContainer>().Release!;
        var opening = new Dictionary<Compound, float>(release.Compounds);
        for (int i = 0; i < 20 && prey.Get<OrganelleContainer>().Wound != null; ++i)
        {
            if (hold)
            {
                world.SetBodyPositionAndRotation(hunterBody, firing.Position, firing.Rotation);
                world.SetBodyPositionAndRotation(preyBody, target.Position, target.Rotation);
            }

            session.Step();
        }

        AssertThat(prey.Get<OrganelleContainer>().Wound == null).IsTrue();

        // AI bags have no HUD account. Only successful deposits debit the private release.
        foreach (var compound in food)
        {
            float taken = opening[compound] - release.Compounds[compound];
            GD.Print(FormattableString.Invariant($"Injector AI {seed} {hold} {compound} {opening[compound]} {taken}"));
            AssertThat(taken).IsGreaterEqual(0.0f);
            AssertThat(taken).IsLess(opening[compound]);
            if (hold)
                AssertThat(taken).IsGreater(0.0f);
        }
    }

    [TestCase(1)]
    [TestCase(25)]
    public void InjectorSpillRespectsSmallPortionsAndRoomPerCompound(int ticks)
    {
        using var session = new Session(transport: 10, hydrolases: 5);
        var bag = session.Player.Get<CompoundStorage>().Compounds;
        var wound = new InjectorWound(session.Player, Vector3.Zero, Vector3.Zero, 20);
        var release = new OrganelleRelease
        {
            Compounds = new Dictionary<Compound, float>
            {
                [Compound.Glucose] = 0.01f,
                [Compound.Ammonia] = 1,
                [Compound.Phosphates] = 1,
            },
        };

        foreach (var id in release.Compounds.Keys)
            bag.SetUseful(id);

        bag.Compounds[Compound.Glucose] = 0;
        bag.Compounds[Compound.Ammonia] = bag.GetCapacityForCompound(Compound.Ammonia);
        bag.Compounds[Compound.Phosphates] = bag.GetCapacityForCompound(Compound.Phosphates) - 0.002f;

        // Span both edges of the jet. Only 45% of this tiny glucose portion is accessible.
        for (int i = 1; i <= ticks; ++i)
        {
            float previous = release.Progress;
            release.Progress = 0.25f * i / ticks;
            wound.Feed(session.Other, release, previous);
        }

        AssertThat(bag.GetCompoundAmount(Compound.Glucose)).IsEqualApprox(0.0045f, 0.00001f);
        AssertThat(release.Compounds[Compound.Glucose]).IsEqualApprox(0.0055f, 0.00001f);
        AssertThat(release.Compounds[Compound.Ammonia]).IsEqual(1.0f);
        AssertThat(release.Compounds[Compound.Phosphates]).IsEqualApprox(0.998f, 0.00001f);
    }

    [TestCase]
    public void StrikeHitsOnlyTheColonyMemberUnderTheTip()
    {
        using var session = new Session(2);
        var leader = session.Other;
        leader.Get<MicrobeSpeciesMember>().Species.ColonySize = 2;
        leader.Add(new DelayedMicrobeColony(1, false));
        for (int i = 0; i < 8; ++i)
            session.Step();

        var member = leader.Get<MicrobeColony>().ColonyMembers[1];
        var offset = member.Get<AttachedToEntity>().RelativePosition;
        float separation = member.Get<CellProperties>().Radius + session.Player.Get<CellProperties>().Radius;
        var world = session.Simulation.PhysicalWorld;
        world.SetBodyPositionAndRotation(leader.Get<Physics>().Body!, Vector3.Zero, Quaternion.Identity);
        world.SetBodyPositionAndRotation(session.Player.Get<Physics>().Body!, offset + offset.Normalized() * separation,
            new Quaternion(Vector3.Up, MathF.Atan2(offset.X, offset.Z)));
        float before = member.Get<Health>().CurrentHealth;
        float leaderBefore = leader.Get<Health>().CurrentHealth;
        session.Player.Get<MicrobeControl>().InjectorArmed = true;
        session.Tick();
        AssertThat(member.Get<Health>().CurrentHealth).IsEqualApprox(before - 15, 0.001f);
        AssertThat(leader.Get<Health>().CurrentHealth).IsEqual(leaderBefore);
    }

    [TestCase]
    public void AICarrierIgnoresPreyItCannotPierce()
    {
        using var session = new Session(5, aiCarrier: true, strength: 3);
        session.Simulation.RunAI = true;
        session.Aim(Vector3.Forward);
        for (int i = 0; i < 30; ++i)
            session.Step();

        AssertThat(session.Other.Get<MicrobeAI>().FocusedPrey == session.Player).IsFalse();
        AssertThat(session.Other.Get<MicrobeControl>().InjectorCooldown).IsEqual(0.0f);
    }

    [TestCase(InjectorArrangement.Polar)]
    [TestCase(InjectorArrangement.RearPolar)]
    public void ExistingAICarrierHuntsAndStrikesWithoutEngulfment(InjectorArrangement arrangement)
    {
        using var session = new Session(aiCarrier: true, layout: new InjectorUpgrades(arrangement));
        session.Simulation.RunAI = true;
        bool rear = arrangement == InjectorArrangement.RearPolar;
        session.Aim(rear ? Vector3.Back : Vector3.Forward);
        ref var control = ref session.Other.Get<MicrobeControl>();
        for (int i = 0; i < 50 && control.InjectorCooldown == 0; ++i)
            session.Step();

        AssertThat(control.InjectorArmed).IsTrue();
        AssertThat(control.InjectorCooldown).IsGreater(0.0f);
        var origin = session.Other.Get<WorldPosition>().Position;
        var prey = session.Player.Get<WorldPosition>().Position;
        AssertThat((control.LookAtPoint - origin).Dot(prey - origin) < 0).IsEqual(rear);
    }

    internal sealed class Session : IDisposable
    {
        public const float Delta = 0.05f;

#pragma warning disable CA2213 // The root and its children are freed in Dispose.
        private readonly Node3D root = new();
#pragma warning restore CA2213

        private readonly InjectorCombat combat = new();

        public Session(int armor = 0, int penetration = 0, bool aiCarrier = false, InjectorUpgrades? layout = null,
            int strength = 0, int speed = 0, int transport = 0, int hydrolases = 0, int volumeChange = 0,
            int seed = 101, bool granules = false)
        {
            ((SceneTree)Engine.GetMainLoop()).Root.AddChild(root);
            var clouds = new CompoundCloudSystem();
            root.AddChild(clouds);
            var environment = new DummyMicrobeSpawnEnvironment("seafloor");
            environment.WorldSettings.Seed = seed;
            var game = GameProperties.StartNewMicrobeGame(environment.WorldSettings);
            Simulation.Init(root, clouds, environment);
            Simulation.InitForCurrentGame(game);
            Simulation.SetSimulationBiome(environment.CurrentBiome);
            Simulation.MicrobeTerrainSystem.SetDensityModifier(0);
            Simulation.OverrideMicrobeAIRandomSeed(seed);

            var carrier = SimulationCacheTestFixtures.CreateMicrobe(2, "carrier", "single", "cytoplasm",
                "contractileInjector");
            carrier.Morphology = carrier.Morphology with
            {
                OrganicShare = transport, HydrolaseShare = hydrolases, VolumeChange = volumeChange,
            };
            var injector = carrier.Organelles[1];
            injector.ModifiableUpgrades = new OrganelleUpgrades { CustomUpgradeData = layout };
            injector.ModifiableUpgrades.SetSlider(injector.Definition.PenetrationSlider!, penetration);
            injector.ModifiableUpgrades.SetSlider(injector.Definition.PayloadStrengthSlider!, strength);
            injector.ModifiableUpgrades.SetSlider(injector.Definition.ReassemblySpeedSlider!, speed);
            if (aiCarrier)
            {
                // Rule out the usual engulfment hunting path.
                var wall = SimulationParameters.Instance.GetOrganelleType("peptidoglycan");
                carrier.Organelles.Add(new OrganelleTemplate(wall, new Hex(0, 4), 0));
            }

            if (granules)
            {
                var reserve = SimulationParameters.Instance.GetOrganelleType("glycogenGranules");
                carrier.Organelles.Add(new OrganelleTemplate(reserve, new Hex(0, -4), 0));
            }

            carrier.OnEdited();
            var prey = armor == 0 ?
                SimulationCacheTestFixtures.CreateMicrobe(3, "prey", "single", "cytoplasm") :
                SimulationCacheTestFixtures.CreateMicrobe(3, "prey", "single", "cytoplasm", "peptidoglycan");
            if (armor > 0)
            {
                var wall = prey.Organelles[1];
                wall.ModifiableUpgrades = new OrganelleUpgrades();
                wall.ModifiableUpgrades.SetSlider(wall.Definition.WallThicknessSlider!, armor);
                prey.OnEdited();
            }

            SpawnHelpers.SpawnMicrobe(Simulation, environment, aiCarrier ? prey : carrier, Vector3.Zero,
                false, GameteType.All);
            SpawnHelpers.SpawnMicrobe(Simulation, environment, aiCarrier ? carrier : prey, Vector3.Forward * 10,
                true, GameteType.All);
            Simulation.ProcessDelaySpawnedEntitiesImmediately();
            Player = Simulation.FindFirstEntityWithComponent<PlayerMarker>();
            Other = Simulation.FindFirstEntityWithComponent<MicrobeAI>();
            for (int i = 0; i < 5; ++i)
                Step();

            Player.Get<CompoundStorage>().Compounds.Compounds[Compound.ATP] = 5;
            Other.Get<CompoundStorage>().Compounds.Compounds[Compound.ATP] = 5;
        }

        public MicrobeWorldSimulation Simulation { get; } = new() { RunAI = false };
        public Entity Player { get; }
        public Entity Other { get; }

        public Entity SpawnScavenger()
        {
            var scavenger = SimulationCacheTestFixtures.CreateMicrobe(4, "scavenger", "single", "cytoplasm");
            scavenger.Morphology = scavenger.Morphology with { VolumeChange = 300 };
            scavenger.OnEdited();
            SpawnHelpers.SpawnMicrobe(Simulation, new DummyMicrobeSpawnEnvironment("seafloor"), scavenger,
                Vector3.Right * 4, true, GameteType.All);
            Simulation.ProcessDelaySpawnedEntitiesImmediately();
            var cells = new List<Entity>();
            Simulation.EntitySystem.Query(new QueryDescription().WithAll<SpeciesMember>(), cells.Add);
            return cells.Find(cell => cell.Get<SpeciesMember>().ID == scavenger.ID);
        }

        public void Aim(Vector3 direction)
        {
            var world = Simulation.PhysicalWorld;
            var player = Player.Get<Physics>().Body!;
            var other = Other.Get<Physics>().Body!;
            float distance = Player.Get<CellProperties>().Radius + Other.Get<CellProperties>().Radius;
            world.SetBodyPositionAndRotation(player, Vector3.Zero, Quaternion.Identity);
            world.SetBodyPositionAndRotation(other, direction * distance, new Quaternion(Vector3.Up, MathF.PI));
        }

        public void Tick(float delta = Delta)
        {
            combat.Update(Simulation, delta);
        }

        public void Step()
        {
            Simulation.ProcessAll(Delta);
            Simulation.PhysicalWorld.WaitUntilPhysicsRunEnds();
        }

        public void Dispose()
        {
            Simulation.FreeNodeResources();
            root.Free();
            Simulation.Dispose();
        }
    }
}
