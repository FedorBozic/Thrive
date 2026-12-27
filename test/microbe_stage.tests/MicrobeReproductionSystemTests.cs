using System;
using System.Collections.Generic;
using System.Linq;
using Arch.Core;
using Arch.Core.Extensions;
using Components;
using GdUnit4;
using Godot;
using Systems;
using Test.Utils;

[TestSuite]
[RequireGodotRuntime]
public class MicrobeReproductionSystemTests
{
    private const float SimulationStep = 0.1f;
    private const float GrowthCompoundAmountPerStep = 10;
    private const int MaximumReproductionSteps = 1000;

    [TestCase(true)]
    [TestCase(false)]
    public void AIDivisionAndDeathStayLocalToTheLiveSimulation(bool playerSpecies)
    {
        using var simulation = new TestWorldSimulation();
        var game = new GameWorld(new WorldGenerationSettings { Seed = 101 });
        var patch = game.Map.CurrentPatch!;
        var species = (MicrobeSpecies)game.PlayerSpecies;
        if (!playerSpecies)
        {
            species = game.NewMicrobeSpecies("Test", "wild");
            GameWorld.SetInitialSpeciesProperties(species, new(), new());
            patch.AddSpecies(species, 10);
        }

        double opening = patch.GetSpeciesDensity(species);
        Assertions.AssertThat(opening).IsGreater(0.0);

        var environment = new DummyMicrobeSpawnEnvironment();
        bool spawned = false;
        var spawner = new DummySpawnSystem((in _) => spawned = true) { AllowReproduction = true };
        using var reproduction = new MicrobeReproductionSystem(simulation, environment, spawner,
            simulation.EntitySystem);
        reproduction.SetWorld(game);
        using var death = new MicrobeDeathSystem(simulation, spawner, simulation.EntitySystem);
        death.SetWorld(game);

        var parent = SpawnAIMicrobe(simulation, environment, species);
        RunReproductionUntilSpawnReported(parent, reproduction, simulation, () => spawned);
        var daughter = FindOffspring(simulation, parent);
        Assertions.AssertThat(daughter).IsNotEqual(Entity.Null);
        Assertions.AssertThat(game.CurrentExternalEffects!.Count).IsEqual(0);
        Assertions.AssertThat(patch.GetSpeciesGameplayPopulation(species)).IsEqual(opening);

        daughter.Get<Health>().CurrentHealth = 0;
        death.BeforeUpdate(SimulationStep);
        death.Update(SimulationStep);
        simulation.ProcessAll(SimulationStep);

        Assertions.AssertThat(daughter.Get<Health>().DeathProcessed).IsTrue();
        Assertions.AssertThat(game.CurrentExternalEffects!.Count).IsEqual(0);
        Assertions.AssertThat(patch.GetSpeciesGameplayPopulation(species)).IsEqual(opening);
        Assertions.AssertThat(patch.GetSpeciesDensity(species)).IsEqual(opening);
    }

    [TestCase]
    public void TestReproductionRefreshesRuntimeStateAfterInPlaceSpeciesMutation()
    {
        using var worldSimulation = new TestWorldSimulation();
        var gameWorld = new GameWorld(new WorldGenerationSettings());
        var spawnEnvironment = new DummyMicrobeSpawnEnvironment();
        bool offspringSpawnReported = false;

        void ReportOffspringSpawned(in Entity entity)
        {
            offspringSpawnReported = true;
        }

        var spawnSystem = new DummySpawnSystem(ReportOffspringSpawned)
        {
            AllowReproduction = true,
        };

        var reproductionSystem = new MicrobeReproductionSystem(worldSimulation, spawnEnvironment, spawnSystem,
            worldSimulation.EntitySystem);
        reproductionSystem.SetWorld(gameWorld);

        var simulationParameters = SimulationParameters.Instance;
        var bacterialSpecies = CreateBacterialSpecies(simulationParameters);
        var parentMicrobe = SpawnAIMicrobe(worldSimulation, spawnEnvironment, bacterialSpecies);

        AssertInitialBacterialRuntimeState(parentMicrobe);

        var eukaryoticMutation = CreateEukaryoticMutation(simulationParameters, bacterialSpecies);
        bacterialSpecies.ApplyMutation(eukaryoticMutation);

        AssertParentStillHasStaleBacterialState(parentMicrobe);

        RunReproductionUntilSpawnReported(parentMicrobe, reproductionSystem, worldSimulation,
            () => offspringSpawnReported);

        Assertions.AssertThat(offspringSpawnReported).IsTrue();

        var offspringMicrobe = FindOffspring(worldSimulation, parentMicrobe);

        Assertions.AssertThat(offspringMicrobe).IsNotEqual(Entity.Null);
        AssertEukaryoticRuntimeState(parentMicrobe);
        AssertEukaryoticRuntimeState(offspringMicrobe);
    }

    [TestCase]
    public void DivisionSplitsMineralDepositsEquallyEvenAboveVisualSaturation()
    {
        using var simulation = new TestWorldSimulation();
        var environment = new DummyMicrobeSpawnEnvironment();
        var species = CreateBacterialSpecies(SimulationParameters.Instance);
        var parent = SpawnAIMicrobe(simulation, environment, species);
        var bag = parent.Get<CompoundStorage>().Compounds;
        bag.ElementalSulfurAttomoles = 825;
        bag.FerricIronAttomoles = 741;

        parent.Get<CellProperties>().Divide(ref parent.Get<OrganelleContainer>(), parent, species, simulation,
            environment, new DummySpawnSystem(), null);
        simulation.ProcessAll(SimulationStep);
        var daughter = FindOffspring(simulation, parent);
        var offspringBag = daughter.Get<CompoundStorage>().Compounds;
        Assertions.AssertThat(bag.ElementalSulfurAttomoles).IsEqual(412.5);
        Assertions.AssertThat(offspringBag.ElementalSulfurAttomoles).IsEqual(412.5);
        Assertions.AssertThat(bag.FerricIronAttomoles).IsEqual(370.5);
        Assertions.AssertThat(offspringBag.FerricIronAttomoles).IsEqual(370.5);
    }

    [TestCase(3, false)]
    [TestCase(7, true)]
    [TestCase(8, false)]
    [TestCase(17, false)]
    public void BacterialDivisionFillsSitesAndPartitionsLivingCells(int size, bool compact)
    {
        using var simulation = new TestWorldSimulation();
        var environment = new DummyMicrobeSpawnEnvironment();
        var species = CreateBacterialSpecies(SimulationParameters.Instance);
        species.ColonySize = size;
        species.CompactColony = compact;
        int births = 0;
        var spawner = new DummySpawnSystem((in _) => ++births) { AllowReproduction = true };
        using var reproduction = new MicrobeReproductionSystem(simulation, environment, spawner,
            simulation.EntitySystem);
        reproduction.SetWorld(new GameWorld(new WorldGenerationSettings()));
        using var attachment = new DelayedColonyOperationSystem(simulation, environment, spawner,
            simulation.EntitySystem);
        var leader = SpawnAIMicrobe(simulation, environment, species);

        void Grow(Entity parent)
        {
            int before = births;
            RunReproductionUntilSpawnReported(parent, reproduction, simulation, () => births > before);
            Assertions.AssertThat(births).IsGreater(before);
            attachment.BeforeUpdate(SimulationStep);
            attachment.Update(SimulationStep);
            attachment.AfterUpdate(SimulationStep);
            simulation.ProcessAll(SimulationStep);
        }

        for (int i = 2; i <= size; ++i)
        {
            Grow(leader);
            Assertions.AssertThat(leader.Has<MicrobeColony>()).IsTrue();
            var members = leader.Get<MicrobeColony>().ColonyMembers;
            Assertions.AssertThat(members.Length).IsEqual(i);
            Assertions.AssertThat(members[^1].Get<Physics>().BodyDisabled).IsTrue();
            Assertions.AssertThat(members[^1].Has<CellDivisionCollisionDisabler>()).IsFalse();
            Assertions.AssertThat(members.Skip(1).Select(c => c.Get<AttachedToEntity>().RelativePosition)
                .Distinct().Count()).IsEqual(i - 1);
        }

        var original = leader.Get<MicrobeColony>().ColonyMembers;
        spawner.AllowReproduction = false;
        for (int i = 0; i < 130; ++i)
        {
            reproduction.BeforeUpdate(SimulationStep);
            reproduction.Update(SimulationStep);
            reproduction.AfterUpdate(SimulationStep);
            simulation.ProcessAll(SimulationStep);
        }

        Assertions.AssertThat(births).IsEqual(size - 1);
        var daughter = original.Single(c => c != leader && !c.Has<AttachedToEntity>());
        Assertions.AssertThat(daughter.Get<Physics>().BodyDisabled).IsFalse();
        var retained = leader.Get<MicrobeColony>().ColonyMembers;
        var released = daughter.Has<MicrobeColony>() ? daughter.Get<MicrobeColony>().ColonyMembers : [daughter];
        Assertions.AssertThat(retained.Length).IsEqual(size - size / 2);
        Assertions.AssertThat(released.Length).IsEqual(size / 2);
        Assertions.AssertThat(original.ToHashSet().SetEquals(retained.Concat(released))).IsTrue();
        foreach (var cell in released.Skip(1))
        {
            Assertions.AssertThat(cell.Get<AttachedToEntity>().AttachedTo).IsEqual(daughter);
            Assertions.AssertThat(cell.Get<MicrobeColonyMember>().ColonyLeader).IsEqual(daughter);
        }

        spawner.AllowReproduction = true;
        Grow(daughter);
        Assertions.AssertThat(daughter.Get<MicrobeColony>().ColonyMembers.Length).IsEqual(released.Length + 1);
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(7)]
    public void ChainSurvivorsRegrowAfterLosingCentreInnerOrTipCell(int lost)
    {
        using var simulation = new TestWorldSimulation();
        var environment = new DummyMicrobeSpawnEnvironment();
        var species = CreateBacterialSpecies(SimulationParameters.Instance);
        species.ColonySize = 9;
        int spawned = 0;
        var spawner = new DummySpawnSystem((in _) => ++spawned) { AllowReproduction = true };
        using var reproduction = new MicrobeReproductionSystem(simulation, environment, spawner,
            simulation.EntitySystem);
        reproduction.SetWorld(new GameWorld(new WorldGenerationSettings()));
        using var attachment = new DelayedColonyOperationSystem(simulation, environment, spawner,
            simulation.EntitySystem);
        using var queue = new MicrobeSpawner(species, environment).Spawn(simulation, Vector3.Zero, spawner);
        var (commands, _) = queue.SpawnNext(out _);
        simulation.FinishRecordingEntityCommands(commands);
        simulation.ProcessAll(SimulationStep);

        void Attach()
        {
            attachment.BeforeUpdate(SimulationStep);
            attachment.Update(SimulationStep);
            attachment.AfterUpdate(SimulationStep);
            simulation.ProcessAll(SimulationStep);
        }

        Attach();
        Attach();
        var leader = new FirstEntityGrabber(new QueryDescription().WithAll<MicrobeColony>(),
            simulation.EntitySystem).Found;
        var cells = leader.Get<MicrobeColony>().ColonyMembers;
        cells[lost].Get<Health>().Kill();
        var removal = simulation.StartRecordingEntityCommands();
        Assertions.AssertThat(MicrobeColonyHelpers.UnbindAll(cells[lost], removal, true)).IsTrue();
        simulation.FinishRecordingEntityCommands(removal);
        simulation.ProcessAll(SimulationStep);

        var survivors = cells.Where(c => c.Has<MicrobeColony>()).ToList();
        Assertions.AssertThat(survivors.Count).IsEqual(lost == 7 ? 1 : 2);
        Assertions.AssertThat(survivors.Sum(c => c.Get<MicrobeColony>().ColonyMembers.Length)).IsEqual(8);
        foreach (var parent in survivors)
        {
            var members = parent.Get<MicrobeColony>().ColonyMembers;
            Assertions.AssertThat(members.Contains(cells[lost])).IsFalse();
            Assertions.AssertThat(parent.Get<Physics>().BodyDisabled).IsFalse();
            foreach (var member in members.Skip(1))
            {
                Assertions.AssertThat(member.Get<MicrobeColonyMember>().ColonyLeader).IsEqual(parent);
                Assertions.AssertThat(member.Get<AttachedToEntity>().AttachedTo).IsEqual(parent);
            }
        }

        var fragment = survivors[0];
        int before = fragment.Get<MicrobeColony>().ColonyMembers.Length;
        RunReproductionUntilSpawnReported(fragment, reproduction, simulation, () => spawned > 8);
        Attach();
        var repaired = fragment.Get<MicrobeColony>().ColonyMembers;
        Assertions.AssertThat(repaired.Length).IsEqual(before + 1);
        Assertions.AssertThat(repaired.Skip(1).Select(c => c.Get<AttachedToEntity>().RelativePosition)
            .Distinct().Count()).IsEqual(before);
    }

    [TestCase(5, false, false)]
    [TestCase(7, false, false)]
    [TestCase(7, false, true)]
    [TestCase(8, true, true)]
    [TestCase(17, false, true)]
    public void WildBacterialColonyDefendsMembersUntilBrokenOrSwallowed(int count, bool rods, bool swallow)
    {
        using var simulation = new TestWorldSimulation();
        var environment = new DummyMicrobeSpawnEnvironment();
        var species = CreateBacterialSpecies(SimulationParameters.Instance);
        if (rods)
        {
            species.Morphology = new MorphologySettings(45, 0, 0);
            species.Organelles.Add(new OrganelleTemplate(SimulationParameters.Instance.GetOrganelleType("cytoplasm"),
                new Hex(0, 1), 0));
            species.OnEdited();
        }

        species.ColonySize = count;
        species.CompactColony = count == 7 && !swallow;

        int registered = 0;
        var spawner = new DummySpawnSystem((in _) => ++registered);
        using var system = new DelayedColonyOperationSystem(simulation, environment, spawner,
            simulation.EntitySystem);
        using var queue = new MicrobeSpawner(species, environment).Spawn(simulation, Vector3.Zero, spawner);
        var (spawnCommands, _) = queue.SpawnNext(out _);
        simulation.FinishRecordingEntityCommands(spawnCommands);
        simulation.ProcessAll(SimulationStep);
        var leader = new FirstEntityGrabber(new QueryDescription().WithAll<MicrobeAI>(),
            simulation.EntitySystem).Found;
        Assertions.AssertThat(leader.Has<DelayedMicrobeColony>()).IsTrue();

        // First spawn the members, then attach them once they have stable entity IDs.
        for (int i = 0; i < 2; ++i)
        {
            system.BeforeUpdate(SimulationStep);
            system.Update(SimulationStep);
            system.AfterUpdate(SimulationStep);
            simulation.ProcessAll(SimulationStep);
        }

        Assertions.AssertThat(registered).IsEqual(count - 1);
        ref var colony = ref leader.Get<MicrobeColony>();
        var cells = colony.ColonyMembers;
        Assertions.AssertThat(cells.Length).IsEqual(count);
        var shape = MembraneComputationHelpers.GetOrComputeMembraneShape(species.Organelles.Organelles,
            species.MembraneType, true, species.Morphology);
        var vertices = shape.Vertices2D.Take(shape.VertexCount).ToList();
        var positions = new List<Vector3> { Vector3.Zero };
        foreach (var member in cells.Skip(1))
        {
            Assertions.AssertThat(member.Get<Health>().Dead).IsFalse();
            Assertions.AssertThat(member.Get<MicrobeColonyMember>().ColonyLeader).IsEqual(leader);
            Assertions.AssertThat(member.Get<Physics>().BodyDisabled).IsTrue();
            var offset = member.Get<AttachedToEntity>().RelativePosition;
            var step = offset - positions.MinBy(p => p.DistanceTo(offset));
            var direction = new Vector2(step.X, step.Z).Normalized();
            float diameter = (vertices.Max(v => v.Dot(direction)) - vertices.Min(v => v.Dot(direction))) *
                Constants.BACTERIA_CELL_SCALE;
            Assertions.AssertThat(step.Length() / diameter).IsBetween(0.87f, 1.0f);
            positions.Add(offset);
        }

        Assertions.AssertThat(colony.GetCompounds().GetCompoundAmount(Compound.Glucose))
            .IsGreater(leader.Get<CompoundStorage>().Compounds.GetCompoundAmount(Compound.Glucose));

        // Contacting the tip must be equivalent to contacting the leader.
        using var engulfing = new EngulfingSystem(simulation, spawner, simulation.EntitySystem);
        var predatorSpecies = new MicrobeSpecies(2, "Test", "predator") { MembraneType = species.MembraneType };
        var membrane = new Membrane { MembraneData = shape };
        try
        {
            var predator = simulation.EntitySystem.Create(new CellProperties
                {
                    MembraneType = species.MembraneType,
                    CreatedMembrane = membrane,
                    ShapeCreated = true,
                },
                new Engulfer { EngulfingSize = 20, EngulfStorageSize = 20 },
                new SpeciesMember(predatorSpecies), new WorldPosition(Vector3.Zero), default(RenderPriorityOverride),
                default(MicrobeEventCallbacks));
            foreach (var cell in cells)
                cell.Get<CellProperties>().CreatedMembrane = membrane;

            ref var hunter = ref predator.Get<Engulfer>();
            var size = cells.Sum(cell => cell.Get<Engulfable>().AdjustedEngulfSize);
            hunter.EngulfingSize = MathF.BitDecrement(size * Constants.ENGULF_SIZE_RATIO_REQ);
            Assertions.AssertThat(hunter.CanEngulfObject(2, leader)).IsEqual(EngulfCheckResult.TargetTooBig);
            Assertions.AssertThat(hunter.CanEngulfObject(2, cells[^1])).IsEqual(EngulfCheckResult.TargetTooBig);
            hunter.EngulfingSize = size * Constants.ENGULF_SIZE_RATIO_REQ;
            hunter.EngulfStorageSize = size;
            Assertions.AssertThat(engulfing.CheckStartEngulfingOnCandidate(ref predator.Get<CellProperties>(),
                ref hunter, ref predator.Get<SpeciesMember>(), predator, cells[1])).IsFalse();
            Assertions.AssertThat(hunter.UsedEngulfingCapacity).IsEqual(0.0f);
            Assertions.AssertThat(leader.Get<MicrobeColony>().ColonyMembers.Length).IsEqual(count);
            hunter.EngulfStorageSize = size + 1;
            if (swallow)
            {
                Assertions.AssertThat(engulfing.CheckStartEngulfingOnCandidate(ref predator.Get<CellProperties>(),
                    ref hunter, ref predator.Get<SpeciesMember>(), predator, rods ? leader : cells[^1])).IsTrue();
                Assertions.AssertThat(hunter.UsedEngulfingCapacity).IsEqual(size);
                Assertions.AssertThat(hunter.EngulfedObjects!.Count).IsEqual(count);
                simulation.ProcessAll(SimulationStep);
                foreach (var cell in cells)
                {
                    Assertions.AssertThat(cell.Get<AttachedToEntity>().AttachedTo).IsEqual(predator);
                    Assertions.AssertThat(cell.Has<MicrobeColonyMember>()).IsFalse();
                    Assertions.AssertThat(cell.Get<Physics>().BodyDisabled).IsTrue();
                }

                Assertions.AssertThat(leader.Has<MicrobeColony>()).IsFalse();
                return;
            }

            // Simulate loss to damage. The separated members are individually edible again.
            var commands = simulation.StartRecordingEntityCommands();
            MicrobeColonyHelpers.RemoveFromColony(cells[1], commands, true);
            simulation.FinishRecordingEntityCommands(commands);
            simulation.ProcessAll(SimulationStep);
            predator.Get<Engulfer>().EngulfingSize = size;
            Assertions.AssertThat(predator.Get<Engulfer>().CanEngulfObject(2, cells[1])).IsEqual(EngulfCheckResult.Ok);
        }
        finally
        {
            membrane.Free();
        }

        bool cluster = species.CompactColony;
        Assertions.AssertThat(cells[3].Has<AttachedToEntity>()).IsEqual(cluster);
        Assertions.AssertThat(cells[3].Get<Physics>().BodyDisabled).IsEqual(cluster);
        Assertions.AssertThat(cells[3].Has<MicrobeAI>()).IsTrue();
        Assertions.AssertThat(cells[2].Has<MicrobeColonyMember>()).IsTrue();
        Assertions.AssertThat(leader.Get<MicrobeColony>().ColonyMembers.Length)
            .IsEqual(cluster ? 6 : 1 + (count - 1) / 2);
    }

    private static MicrobeSpecies CreateBacterialSpecies(SimulationParameters simulationParameters)
    {
        var bacterialSpecies = new MicrobeSpecies(1, "Test", "bacteria")
        {
            IsBacteria = true,
            MembraneType = simulationParameters.GetMembrane("single"),
        };

        bacterialSpecies.Organelles.Add(new OrganelleTemplate(simulationParameters.GetOrganelleType("cytoplasm"),
            new Hex(0, 0), 0));
        bacterialSpecies.OnEdited();

        return bacterialSpecies;
    }

    private static MicrobeSpecies CreateEukaryoticMutation(SimulationParameters simulationParameters,
        MicrobeSpecies bacterialSpecies)
    {
        var eukaryoticMutation = new MicrobeSpecies(2, "Test", "eukaryote")
        {
            IsBacteria = false,
            MembraneType = bacterialSpecies.MembraneType,
        };

        var organellePlacementWorkMemory1 = new List<Hex>();
        var organellePlacementWorkMemory2 = new List<Hex>();
        eukaryoticMutation.Organelles.AddFast(
            new OrganelleTemplate(simulationParameters.GetOrganelleType("nucleus"), new Hex(0, 0), 0),
            organellePlacementWorkMemory1, organellePlacementWorkMemory2);
        eukaryoticMutation.Organelles.AddFast(
            new OrganelleTemplate(simulationParameters.GetOrganelleType("cytoplasm"), new Hex(3, 0), 0),
            organellePlacementWorkMemory1, organellePlacementWorkMemory2);
        eukaryoticMutation.OnEdited();

        return eukaryoticMutation;
    }

    private static Entity SpawnAIMicrobe(TestWorldSimulation worldSimulation,
        DummyMicrobeSpawnEnvironment spawnEnvironment, MicrobeSpecies species)
    {
        SpawnHelpers.SpawnMicrobe(worldSimulation, spawnEnvironment, species, Vector3.Zero, true, GameteType.All);
        worldSimulation.ProcessAll(SimulationStep);

        return new FirstEntityGrabber(new QueryDescription().WithAll<MicrobeAI>(),
            worldSimulation.EntitySystem).Found;
    }

    private static void RunReproductionUntilSpawnReported(Entity parentMicrobe,
        MicrobeReproductionSystem reproductionSystem, TestWorldSimulation worldSimulation,
        Func<bool> spawnWasReported)
    {
        ref var storage = ref parentMicrobe.Get<CompoundStorage>();

        for (int i = 0; i < MaximumReproductionSteps && !spawnWasReported(); ++i)
        {
            storage.Compounds.AddCompound(Compound.Ammonia, GrowthCompoundAmountPerStep);
            storage.Compounds.AddCompound(Compound.Phosphates, GrowthCompoundAmountPerStep);

            reproductionSystem.BeforeUpdate(SimulationStep);
            reproductionSystem.Update(SimulationStep);
            reproductionSystem.AfterUpdate(SimulationStep);
            worldSimulation.ProcessAll(SimulationStep);
        }
    }

    private static Entity FindOffspring(TestWorldSimulation worldSimulation, Entity parentMicrobe)
    {
        var offspringMicrobe = Entity.Null;
        worldSimulation.EntitySystem.Query(new QueryDescription().WithAll<MicrobeAI>(), entity =>
        {
            if (entity != parentMicrobe)
                offspringMicrobe = entity;
        });

        return offspringMicrobe;
    }

    private static void AssertInitialBacterialRuntimeState(Entity microbe)
    {
        Assertions.AssertThat(microbe.Get<CellProperties>().IsBacteria).IsTrue();
        Assertions.AssertThat(microbe.Get<SpatialInstance>().VisualScale)
            .IsEqual(Vector3.One * Constants.BACTERIA_CELL_SCALE);
        Assertions.AssertThat(microbe.Get<SpatialInstance>().ApplyVisualScale).IsTrue();
    }

    private static void AssertParentStillHasStaleBacterialState(Entity parentMicrobe)
    {
        // Applying auto-evo results mutates the species object in place, leaving existing entities with stale state.
        Assertions.AssertThat(parentMicrobe.Get<CellProperties>().IsBacteria).IsTrue();
        Assertions.AssertThat(parentMicrobe.Get<SpatialInstance>().VisualScale)
            .IsEqual(Vector3.One * Constants.BACTERIA_CELL_SCALE);
    }

    private static void AssertEukaryoticRuntimeState(Entity microbe)
    {
        Assertions.AssertThat(microbe.Get<CellProperties>().IsBacteria).IsFalse();
        Assertions.AssertThat(microbe.Get<SpatialInstance>().VisualScale).IsEqual(Vector3.One);
        Assertions.AssertThat(microbe.Get<SpatialInstance>().ApplyVisualScale).IsTrue();
        Assertions.AssertThat(HasOrganelle(microbe, "nucleus")).IsTrue();
    }

    private static bool HasOrganelle(Entity microbe, string internalName)
    {
        return microbe.Get<OrganelleContainer>().Organelles!.Any(organelle =>
            organelle.Definition.InternalName == internalName);
    }
}
