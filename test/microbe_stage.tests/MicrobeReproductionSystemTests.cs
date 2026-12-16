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

    [TestCase(5, false)]
    [TestCase(7, false)]
    [TestCase(8, true)]
    public void WildBacterialColonyAttachesLivingCellsAndBreaksAtMissingSegments(int count, bool rods)
    {
        using var simulation = new TestWorldSimulation();
        var environment = new DummyMicrobeSpawnEnvironment();
        var species = CreateBacterialSpecies(SimulationParameters.Instance);
        if (rods)
        {
            species.Organelles.Add(new OrganelleTemplate(SimulationParameters.Instance.GetOrganelleType("cytoplasm"),
                new Hex(0, 1), 0));
            species.OnEdited();
        }

        int registered = 0;
        var spawner = new DummySpawnSystem((in _) => ++registered);
        using var system = new DelayedColonyOperationSystem(simulation, environment, spawner, simulation.EntitySystem);
        var leader = SpawnAIMicrobe(simulation, environment, species);
        leader.Add(new DelayedMicrobeColony(count - 1, false));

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
            species.MembraneType, true);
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

        // Take an inner segment through the same engulfing path used on contact in the stage.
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
            cells[1].Get<CellProperties>().CreatedMembrane = membrane;

            Assertions.AssertThat(engulfing.CheckStartEngulfingOnCandidate(ref predator.Get<CellProperties>(),
                ref predator.Get<Engulfer>(), ref predator.Get<SpeciesMember>(), predator, cells[1])).IsTrue();
            simulation.ProcessAll(SimulationStep);
            Assertions.AssertThat(cells[1].Get<AttachedToEntity>().AttachedTo).IsEqual(predator);
            Assertions.AssertThat(cells[1].Has<MicrobeColonyMember>()).IsFalse();
        }
        finally
        {
            membrane.Free();
        }

        bool cluster = count == 7;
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
            Colour = new Color(1, 1, 1),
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
            Colour = bacterialSpecies.Colour,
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
