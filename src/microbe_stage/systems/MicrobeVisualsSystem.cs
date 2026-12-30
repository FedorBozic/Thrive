namespace Systems;

using System;
using System.Buffers;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Arch.Core;
using Arch.Core.Extensions;
using Arch.System;
using Components;
using Godot;
using World = Arch.Core.World;

/// <summary>
///   Generates the visuals needed for microbes. Handles the membrane and organelle graphics. Attaching to the
///   Godot scene tree is handled by <see cref="SpatialAttachSystem"/>
/// </summary>
[ReadsComponent(typeof(MicrobeSpeciesMember))]
[ReadsComponent(typeof(MulticellularSpeciesMember))]
[WritesToComponent(typeof(MulticellularGrowth))]
[WritesToComponent(typeof(IntercellularMatrix))]
[WritesToComponent(typeof(ColourAnimation))]
[RunsBefore(typeof(SpatialAttachSystem))]
[RunsBefore(typeof(EntityMaterialFetchSystem))]
[RunsBefore(typeof(SpatialPositionSystem))]
[RuntimeCost(5)]
[RunsOnMainThread]
public partial class MicrobeVisualsSystem : BaseSystem<World, float>
{
    private const int FlowMapSize = 64;

    private readonly Lazy<PackedScene> membraneScene =
        new(() => GD.Load<PackedScene>("res://src/microbe_stage/Membrane.tscn"));

    private readonly StringName tintParameterName = new("tint");
    private readonly StringName flowMapParameter = new("organelleMap");
    private readonly StringName flowScaleParameter = new("organelleMapScale");
    private readonly StringName nucleoidParameter = new("nucleoidPattern");
    private readonly StringName thylakoidPatternParameter = new("thylakoidPattern");
    private readonly StringName rhodopsinPatternParameter = new("rhodopsinPattern");
    private readonly StringName ironPatternParameter = new("ironPattern");
    private readonly StringName sulfurPatternParameter = new("sulfurPattern");
    private readonly StringName flowPhaseParameter = new("cytoplasmPhase");
    private readonly StringName wireframeModeParameter = new("wireframeMode");

    private readonly byte[] flowMap = new byte[FlowMapSize * FlowMapSize];

    private readonly FluidCurrentsSystem? fluidCurrentsSystem;

    private readonly List<ShaderMaterial> tempMaterialsList = new();
    private readonly List<PlacedOrganelle> tempVisualsToDelete = new();
    private readonly HashSet<int> lostCells = new();

    /// <summary>
    ///   Used to detect which organelle graphics are no longer used and should be deleted
    /// </summary>
    private readonly HashSet<PlacedOrganelle> inUseOrganelles = new();

    private readonly ConcurrentQueue<MembraneGenerationParameters> membranesToGenerate = new();

    /// <summary>
    ///   Used to avoid requesting the same membrane data to be generated multiple times
    /// </summary>
    private readonly HashSet<long> pendingGenerationsOfMembraneHashes = new();

    /// <summary>
    ///   Keeps track of generated tasks, just to allow Disposing this object safely by waiting for them all
    /// </summary>
    private readonly List<Task> activeGenerationTasks = new();

    private bool pendingMembraneGenerations;
    private bool appliedWireframeMode;

    /// <summary>
    ///   Limits error printing of inaccessible entities to not spam the log if the world gets badly corrupted
    /// </summary>
    private int reportedInaccessibleEntities;

    private volatile int runningMembraneTaskCount;

    public MicrobeVisualsSystem(World world, FluidCurrentsSystem? fluidCurrentsSystem) : base(world)
    {
        this.fluidCurrentsSystem = fluidCurrentsSystem;
    }

    // Keep the view local to each simulation. The stage, editor and gallery share shaders.
    internal bool WireframeMode { get; set; }

    public bool HasPendingOperations()
    {
        return pendingMembraneGenerations;
    }

    public override void BeforeUpdate(in float delta)
    {
        pendingMembraneGenerations = false;

        activeGenerationTasks.RemoveAll(t => t.IsCompleted);
    }

    public override void AfterUpdate(in float delta)
    {
        appliedWireframeMode = WireframeMode;

        // TODO: if we need a separate mechanism to communicate our results back, then cleaning up that mechanism
        // here and in on PreUpdate will be needed
        // // Clear any ready resources that weren't required to not keep them forever (but only ones that were
        // // ready in PreUpdate to ensure no resources that managed to finish while update was running are lost)

        // Ensure we have at least some tasks running even if no new membrane generation requests were started
        // this frame
        lock (pendingGenerationsOfMembraneHashes)
        {
            if (pendingGenerationsOfMembraneHashes.Count > runningMembraneTaskCount / 2 ||
                (runningMembraneTaskCount <= 0 && pendingGenerationsOfMembraneHashes.Count > 0))
            {
                StartMembraneGenerationJobs();
            }
        }
    }

    public override void Dispose()
    {
        Dispose(true);
        base.Dispose();
    }

    private static Vector4 InheritedPattern(uint seed)
    {
        // Two bits select the arrangement, then ten each for phase, spread and skew.
        // Leave the individual material phase to drive motion independently of inheritance.
        return new Vector4(seed & 3, ((seed >> 2) & 1023) * (MathF.Tau / 1024),
            ((seed >> 12) & 1023) * (2.0f / 1023) - 1, (seed >> 22) * (2.0f / 1023) - 1);
    }

    private static uint SystemOrigin(OrganelleLayout<OrganelleTemplate>? templates, string name)
    {
        // Transfers carry the donor's layout. All copies share an origin. The live cell supplies
        // the expressed pigment coverage or the amount of mineral retained.
        if (templates == null)
            return 0;

        var definition = SimulationParameters.Instance.GetOrganelleType(name);
        return OrganelleTemplate.FindVisualOrigin(templates, definition);
    }

    private static Vector4 IronPattern(OrganelleLayout<OrganelleTemplate>? templates)
    {
        // Both pathways feed one store. Combine their origins in definition order, independent of the
        // number of copies, their positions and which reaction last oxidised iron.
        uint photo = SystemOrigin(templates, "photoferrotrophy");
        uint rust = SystemOrigin(templates, "rusticyanin");
        uint origin = photo == 0 || rust == 0 ? photo | rust :
            unchecked((uint)WorldSeed.Derive(photo, WorldSeed.Domain.VisualSystemOrigin, rust));
        var pattern = InheritedPattern(origin);

        // Aim caps at a pole and crescents at a flank, with a slight inherited tilt. The other two
        // arrangements can start anywhere. MineralShedding uses the same angle as the shader.
        if (pattern.X < 2)
        {
            float pole = pattern.Y < MathF.PI ? 0 : MathF.PI;
            pattern.Y = pole + pattern.X * (MathF.PI / 2) + 0.14f * MathF.Cos(pattern.Y);
        }

        return pattern;
    }

    private static Vector4 SulfurPattern(OrganelleLayout<OrganelleTemplate>? templates)
    {
        var pattern = InheritedPattern(SystemOrigin(templates, "sulfidePhototrophy"));

        // Share the first grain with MineralShedding. The centre is a fraction of the capsule's
        // half-length and half-width, so changing shape doesn't require a new pattern.
        float phase = pattern.Y;
        float spread = pattern.Z;
        float skew = pattern.W;
        float side = phase < MathF.PI ? 1 : -1;
        var centre = (int)pattern.X switch
        {
            0 => Vector2.FromAngle(phase) * (0.44f + 0.05f * spread),
            1 => new Vector2(side * (0.61f + 0.04f * spread), 0.19f * skew),
            2 => new Vector2(0.14f * spread, side * (0.54f + 0.06f * skew)),
            _ => Vector2.FromAngle(phase) * (0.49f + 0.06f * spread),
        };

        return new Vector4(pattern.X, phase + 0.35f * skew, centre.X, centre.Y);
    }

    [Query]
    [All<CellProperties, SpatialInstance, RenderPriorityOverride>]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Update(ref OrganelleContainer organelleContainer, ref CellProperties cellProperties,
        ref EntityMaterial materialStorage, in Entity entity)
    {
        // Due to regularly reported errors in simulation pointing to this class, this whole thing is now slapped
        // with exception catches to try to get more information about what is going wrong
        try
        {
            if (WireframeMode != appliedWireframeMode && materialStorage.Materials is { } materials)
                ApplyWireframeMode(materials);

            // A membrane can become invalid after the organelle visuals have been created, for example, when a colony
            // changes shape. In that case the visuals need to be processed again instead of being skipped here.
            if (organelleContainer.OrganelleVisualsCreated && cellProperties.IsMembraneReady())
                return;

            // Skip if no organelle data
            if (organelleContainer.Organelles == null)
            {
                GD.PrintErr("Missing organelles list for MicrobeVisualsSystem");
                return;
            }
        }
        catch (Exception e)
        {
            tempMaterialsList.Clear();

            GD.PrintErr("Visuals system error at the start: ", e.StackTrace ?? e.ToString());

#if DEBUG
            throw;
#else
            LogInterceptor.ForwardCaughtError(e, "error from start of MicrobeVisualsSystem");
            return;
#endif
        }

        // The query returned this entity from archetype data, but entity.Get goes through the world entity info. If
        // those disagree (for example, the world thinks the entity is dead), entity.Get throws an unhelpful
        // NullReferenceException deep inside Arch. That was reported a lot from here so check for it explicitly.
        if (!EntityWorldConsistencyChecks.IsEntityAccessible(World, entity))
        {
            OnInaccessibleEntity(entity);
            return;
        }

        try
        {
            ref var spatialInstance = ref entity.Get<SpatialInstance>();

            // Create graphics top level node if missing for the entity
            spatialInstance.GraphicalInstance ??= new Node3D();

#if DEBUG

            // Check scale is applied properly (but only if not attached as being attached can mean engulfment and at
            // that time the scale can be modified)
            if (!entity.Has<AttachedToEntity>() &&
                (!spatialInstance.ApplyVisualScale || spatialInstance.VisualScale != cellProperties.GetVisualScale()))
            {
                GD.PrintErr("Microbe spatial component doesn't match the cell's visual scale");

                if (Debugger.IsAttached)
                    Debugger.Break();
            }
#endif

            ProcessVisualsUpdate(entity, ref organelleContainer, ref cellProperties, ref spatialInstance,
                ref materialStorage);
        }
        catch (Exception e)
        {
            GD.PrintErr("Visuals system error at: ", e.StackTrace ?? e.ToString());

            GD.PrintErr("Forcing visuals as created for entity so that it won't process again: " + entity);
            organelleContainer.OrganelleVisualsCreated = true;

            // NOTE: the above doesn't protect against Membrane not being ready. Hopefully that is not the error we
            // are seeing. So for now, we will only guard the parts after membrane is ready. If membrane is not ready
            // and is causing errors each game update, that shouldn't be catastrophic, which is good.

#if DEBUG
            throw;
#else
            LogInterceptor.ForwardCaughtError(e, "error from MicrobeVisualsSystem");
#endif
        }
    }

    /// <summary>
    ///   Reports detailed info when the world entity info doesn't match the archetype data for an entity
    /// </summary>
    /// <param name="entity">The entity the query found that cannot be accessed</param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void OnInaccessibleEntity(in Entity entity)
    {
        // Turn on world checks at each game update stage to hopefully find what code causes this if this happens
        // again. Only done on the first detection to not override the checks being turned off with a console command.
        if (reportedInaccessibleEntities == 0)
            EntityWorldConsistencyChecks.PerUpdateChecksEnabled = true;

        ++reportedInaccessibleEntities;

        if (reportedInaccessibleEntities > 10)
            return;

        var description = EntityWorldConsistencyChecks.DescribeEntityState(World, entity);

        GD.PrintErr("MicrobeVisualsSystem query returned an entity that the world entity info doesn't consider " +
            "valid (ECS world data is inconsistent): ", description);

        // On the first problem check the whole world to see how widespread the problem is
        if (reportedInaccessibleEntities == 1)
        {
            int problems = EntityWorldConsistencyChecks.CheckWorld(World, "microbe visuals inaccessible entity");
            GD.PrintErr("Total ECS world consistency problems found: ", problems);
        }

        var exception = new InvalidOperationException("Microbe visuals entity is not accessible through the world " +
            "(inconsistent ECS data): " + description);

#if DEBUG
        if (Debugger.IsAttached)
            Debugger.Break();

        throw exception;
#else
        LogInterceptor.ForwardCaughtError(exception, "inaccessible entity in MicrobeVisualsSystem");
#endif
    }

    private void ProcessVisualsUpdate(Entity entity, ref OrganelleContainer organelleContainer,
        ref CellProperties cellProperties, ref SpatialInstance spatialInstance, ref EntityMaterial materialStorage)
    {
        MembranePointData? data = null;
        bool useSingleCellMembraneGeneration = true;
        bool isSpeciesMulticellular = false;

        if (entity.Has<MulticellularSpeciesMember>())
        {
            var colonyLeader = entity.Has<MicrobeColonyMember>() ?
                entity.Get<MicrobeColonyMember>().ColonyLeader :
                entity;

            if (colonyLeader.IsAliveAndHas<MulticellularGrowth>())
            {
                ref var growthOrder = ref colonyLeader.Get<MulticellularGrowth>();

                if (!growthOrder.IsASpore)
                {
                    ref var speciesMember = ref entity.Get<MulticellularSpeciesMember>();
                    var nextBodyPlanCellToGrowIndex = growthOrder.ResumeBodyPlanAfterReplacingLost ??
                        growthOrder.NextBodyPlanCellToGrowIndex;

                    // It's set here, so that the outdated species get their intercellular matrix
                    isSpeciesMulticellular = true;

                    if (nextBodyPlanCellToGrowIndex <= speciesMember.Species.ModifiableGameplayCells.Count)
                    {
                        useSingleCellMembraneGeneration = false;

                        lostCells.Clear();

                        if (growthOrder.LostPartsOfBodyPlan != null)
                        {
                            foreach (var lostPart in growthOrder.LostPartsOfBodyPlan)
                            {
                                lostCells.Add(lostPart);
                            }
                        }

                        long colonyLeaderKey = (long)colonyLeader.Id << 32 | (uint)colonyLeader.Version;
                        long memberCellKey = (long)entity.Id << 32 | (uint)entity.Version;

                        // Only get the membrane for THIS entity's cell (not all cells in the colony)
                        var cellIndex = speciesMember.MulticellularBodyPlanPartIndex;
                        var cell = speciesMember.Species.ModifiableGameplayCells[cellIndex];
                        data = GetMulticellularMembraneDataIfReadyOrStartGenerating(cell, cell.ModifiableOrganelles,
                            colonyLeaderKey, memberCellKey, ref speciesMember, ref growthOrder, cellIndex,
                            nextBodyPlanCellToGrowIndex);
                    }
                    else
                    {
                        GD.PrintErr("Next body plan cell to grow index is out of bounds for species.");
                    }
                }
            }
        }

        // This case covers non-multicellular cells, spores, and single-cell multicellular organisms without a colony
        if (useSingleCellMembraneGeneration)
        {
            data = GetSingleCellMembraneDataIfReadyOrStartGenerating(ref cellProperties, ref organelleContainer);
        }

        if (data == null)
        {
            // Let other users of the membrane know that we are in the process of re-creating the shape
            cellProperties.CreatedMembrane?.IsChangingShape = true;

            // Need to wait for membrane generation. Organelle visuals aren't created yet even if they could be
            // to avoid the organelles popping in before the membrane.
            pendingMembraneGenerations = true;

            return;
        }

        if (cellProperties.CreatedMembrane == null)
        {
            // TODO: pooling for membrane instances?
            var membrane = membraneScene.Value.Instantiate<Membrane>() ??
                throw new Exception("Invalid membrane scene");

            SetMembraneDisplayData(membrane, data, ref cellProperties);

            // The calling method ensures graphical instance is not null
            spatialInstance.GraphicalInstance!.AddChild(membrane);
            cellProperties.CreatedMembrane = membrane;

            membrane.FluidCurrentsSystem = fluidCurrentsSystem;
        }
        else
        {
            // Existing membrane should have its properties updated to make sure they are up to date.
            // For example, an engulfed cell has its membrane wigglyness removed
            SetMembraneDisplayData(cellProperties.CreatedMembrane, data, ref cellProperties);
        }

        cellProperties.CreatedMembrane!.IsMulticellular = isSpeciesMulticellular;

        if (isSpeciesMulticellular && entity.Has<IntercellularMatrix>())
        {
            ref var matrix = ref entity.Get<IntercellularMatrix>();
            matrix.ShouldRegenerateConnection = true;
        }

        // Material is initialized in _Ready, so this is after AddChild of membrane
        var membraneMaterial = cellProperties.CreatedMembrane!.MembraneShaderMaterial ??
            throw new Exception("Membrane didn't set material to edit");
        tempMaterialsList.Add(membraneMaterial);

        // Refresh from the actual layout when loading old saves or previewing a change in cell volume.
        var appearance = CellAppearance.Calculate(organelleContainer.Organelles!.Organelles,
            cellProperties.IsBacteria ? cellProperties.Morphology : null)
            .WithHueVariation(cellProperties.AppearanceSample);

        ICellDefinition? cellDefinition = null;
        if (entity.TryGet<MicrobeSpeciesMember>(out var member))
        {
            cellDefinition = member.Species;
        }
        else if (entity.TryGet<MulticellularSpeciesMember>(out var multicellular))
        {
            cellDefinition = multicellular.MulticellularCellType;
        }

        var traits = ConservedVisualTraits.ForCell(cellDefinition);
        var templates = cellDefinition?.ModifiableOrganelles;
        if (cellProperties.IsBacteria)
        {
            // The mesh cache is shared across lineages. Apply inherited patterns to this material only.
            membraneMaterial.SetShaderParameter(nucleoidParameter, InheritedPattern(traits.NucleoidSeed));

            // A cell can begin accumulating either mineral long after the material is created.
            membraneMaterial.SetShaderParameter(ironPatternParameter, IronPattern(templates));
            membraneMaterial.SetShaderParameter(sulfurPatternParameter, SulfurPattern(templates));

            if (appearance.ThylakoidPacking > 0)
            {
                membraneMaterial.SetShaderParameter(thylakoidPatternParameter,
                    InheritedPattern(SystemOrigin(templates, "chromatophore")));
            }

            if (appearance.RhodopsinCoverage > 0)
            {
                membraneMaterial.SetShaderParameter(rhodopsinPatternParameter,
                    InheritedPattern(SystemOrigin(templates, "rhodopsin")));
            }
        }

        cellProperties.Colour = appearance.Colour;
        cellProperties.CreatedMembrane.SetAppearance(appearance, ref entity.Get<ColourAnimation>());
        if (cellProperties.CreatedMembrane.EnzymeMaterial is { } enzymes)
            tempMaterialsList.Add(enzymes);

        // Keep the original models available during death so the rupture can release them into the water.

        // The calling method ensures graphical instance is not null
        CreateOrganelleVisuals(spatialInstance.GraphicalInstance!, ref organelleContainer, ref cellProperties,
            membraneMaterial, appearance.MembraneColour, templates, traits);

        materialStorage.Materials = tempMaterialsList.ToArray();
        if (WireframeMode)
            ApplyWireframeMode(materialStorage.Materials);

        tempMaterialsList.Clear();

        organelleContainer.OrganelleVisualsCreated = true;

        // Need to update render priority of the visuals
        entity.Get<RenderPriorityOverride>().RenderPriorityApplied = false;

        // Force recreation of the physics body in case organelles changed to make sure the shape matches growth status
        cellProperties.ShapeCreated = false;
    }

    private MembranePointData? GetSingleCellMembraneDataIfReadyOrStartGenerating(ref CellProperties cellProperties,
        ref OrganelleContainer organelleContainer)
    {
        // TODO: should we consider the situation where a membrane was requested on the previous update but is not
        // ready yet? This causes extra memory usage here in those cases.
        var hexes = MembraneComputationHelpers.PrepareHexPositionsForMembraneCalculations(
            organelleContainer.Organelles!.Organelles, out var hexCount, cellProperties.IsBacteria);

        var membraneGenereationParameters = new MembraneGenerationParameters(hexes, hexCount,
            cellProperties.MembraneType, cellProperties.IsBacteria, cellProperties.Morphology);

        var hash = membraneGenereationParameters.ComputeMembraneDataHash();

        var cachedMembrane = ProceduralDataCache.Instance.ReadMembraneData(hash);

        if (cachedMembrane != null)
        {
            // TODO: hopefully this can't get into a permanent loop where 2 conflicting membranes want to
            // re-generate on each game update cycle
            if (!cachedMembrane.MembraneDataFieldsEqual(membraneGenereationParameters))
            {
                CacheableDataExtensions.OnCacheHashCollision<MembranePointData>(hash);
                cachedMembrane = null;
            }
        }

        if (cachedMembrane != null)
        {
            // Membrane is ready now. return hexes array to the pool as it won't be used in calculations
            ArrayPool<Vector2>.Shared.Return(hexes);
            return cachedMembrane;
        }

        // Need to generate a new membrane

        lock (pendingGenerationsOfMembraneHashes)
        {
            if (!pendingGenerationsOfMembraneHashes.Add(hash))
            {
                // Already queued, don't need to queue again

                // Return the unnecessary array that there won't be a cache entry to hold to the pool
                ArrayPool<Vector2>.Shared.Return(hexes);

                return null;
            }
        }

        membranesToGenerate.Enqueue(membraneGenereationParameters);

        // Immediately start some jobs to give background threads something to do while the main thread is busy
        // potentially setting up other visuals
        StartMembraneGenerationJobs();

        return null;
    }

    private MembranePointData? GetMulticellularMembraneDataIfReadyOrStartGenerating(CellTemplate cellProperties,
        OrganelleLayout<OrganelleTemplate> organelleContainer, long leaderCellId, long cellId,
        ref MulticellularSpeciesMember multicellular, ref MulticellularGrowth growthOrder, int currentCellIndex,
        int nextBodyPlanCellToGrowIndex)
    {
        // TODO: should we consider the situation where a membrane was requested on the previous update but is not
        // ready yet? This causes extra memory usage here in those cases.
        var hexes = MembraneComputationHelpers.PrepareHexPositionsForMembraneCalculations(organelleContainer.Organelles,
            out var hexCount);

        MulticellularMembraneGenerationCellData[] grownCellsData;

        if (growthOrder.GrownCellsData != null)
        {
            grownCellsData = growthOrder.GrownCellsData;
        }
        else
        {
            int cellCount = 0;
            for (int i = 0; i < nextBodyPlanCellToGrowIndex; ++i)
            {
                if (!lostCells.Contains(i))
                    ++cellCount;
            }

            grownCellsData = new MulticellularMembraneGenerationCellData[cellCount];

            int writeIndex = 0;
            for (int i = 0; i < nextBodyPlanCellToGrowIndex; ++i)
            {
                if (lostCells.Contains(i))
                    continue;

                var cell = multicellular.Species.ModifiableGameplayCells[i];
                var cellPosition = Hex.AxialToCartesian(cell.Position);

                grownCellsData[writeIndex] = new MulticellularMembraneGenerationCellData(
                    new Vector2(cellPosition.X, cellPosition.Z) * Constants.MULTICELLULAR_CELL_DISTANCE_MULTIPLIER,
                    cell.Orientation);

                ++writeIndex;
            }

            growthOrder.GrownCellsData = grownCellsData;
        }

        var currentCell = multicellular.Species.ModifiableGameplayCells[currentCellIndex];
        var currentCellPosition = Hex.AxialToCartesian(currentCell.Position);
        var cellPositionInMulticellular = new Vector2(currentCellPosition.X, currentCellPosition.Z) *
            Constants.MULTICELLULAR_CELL_DISTANCE_MULTIPLIER;

        var finishedMembrane = MembraneGenerationCoordinator.TryTakeFinishedMulticellularMembrane(cellId);

        if (finishedMembrane != null)
        {
            // Membrane is ready now. return hexes array to the pool as it won't be used in calculations
            ArrayPool<Vector2>.Shared.Return(hexes);
            return finishedMembrane;
        }

        // Need to generate a new membrane

        lock (pendingGenerationsOfMembraneHashes)
        {
            if (!pendingGenerationsOfMembraneHashes.Add(cellId))
            {
                // Already queued, don't need to queue again

                // Return the unnecessary array that there won't be a cache entry to hold to the pool
                ArrayPool<Vector2>.Shared.Return(hexes);

                return null;
            }
        }

        // This throwing should be fixed now with the latest intercellular matrix system changes. The cause was that
        // if the player removed cells then later body plan indexes would no longer point to any cell for existing
        // entities.
        var cellData = new MulticellularMembraneGenerationCellData(cellPositionInMulticellular,
            multicellular.Species.ModifiableGameplayCells[currentCellIndex].Orientation);

        membranesToGenerate.Enqueue(new MembraneGenerationParameters(hexes, hexCount, cellProperties.MembraneType,
            cellData, grownCellsData, leaderCellId, cellId));

        // Immediately start some jobs to give background threads something to do while the main thread is busy
        // potentially setting up other visuals
        StartMembraneGenerationJobs();

        return null;
    }

    private void SetMembraneDisplayData(Membrane membrane, MembranePointData cacheData,
        ref CellProperties cellProperties)
    {
#if DEBUG
        var oldData = membrane.MembraneData;
#endif

        membrane.MembraneData = cacheData;

#if DEBUG
        if (membrane.IsChangingShape && !ReferenceEquals(oldData, cacheData))
            throw new Exception("This field should have been reset automatically");
#endif

        // TODO: this shouldn't override membrane wigglyness if it was set to 0 due to being engulfed (thankfully
        // it's probably the case that visuals aren't currently updated while something is engulfed)
        cellProperties.ApplyMembraneWigglyness(membrane);
    }

    /// <summary>
    ///   Creates visuals for organelles in a container
    /// </summary>
    /// <remarks>
    ///   <para>
    ///     TODO: could try pooling some microbe visuals if possible (would be relatively hard to detect when ones are
    ///     unused as this system doesn't handle deleting the visuals after use)
    ///   </para>
    /// </remarks>
    private void CreateOrganelleVisuals(Node3D parentNode, ref OrganelleContainer organelleContainer,
        ref CellProperties cellProperties, ShaderMaterial membraneMaterial, Color membraneColour,
        OrganelleLayout<OrganelleTemplate>? templates, in ConservedVisualTraits traits)
    {
        organelleContainer.CreatedOrganelleVisuals ??= new Dictionary<PlacedOrganelle, Node3D>();

        // Use cell-local XZ, before the parent applies bacterial or colony scale.
        var membrane = cellProperties.CreatedMembrane!;
        float scale = 0.5f / Math.Max(membrane.EncompassingCircleRadius, 1.0f);
        bool hasObstacles = false;
        membrane.ClearOrganelleMotion();

        var organelleColour = PlacedOrganelle.CalculateHSVForOrganelle(cellProperties.Colour)
            * Constants.ORGANELLE_TINT_STRENGTH
            + Colors.White * (1.0f - Constants.ORGANELLE_TINT_STRENGTH);

        // Only physical structures take up space in the visual layout. Dispersed proteins
        // contribute to the cloudy interior. External appendages anchor directly on the membrane.
        float layoutScale = 1;
        var layoutOffset = Vector3.Zero;
        if (cellProperties.IsBacteria)
        {
            float extent = 0;
            foreach (var organelle in organelleContainer.Organelles!)
            {
                if (organelle.Definition.PositionedExternally ||
                    !organelle.Definition.TryGetGraphicsScene(organelle.Upgrades, out _))
                {
                    continue;
                }

                foreach (var offset in organelle.Definition.GetRotatedHexes(organelle.Orientation))
                    extent = Math.Max(extent, Hex.AxialToCartesian(organelle.Position + offset).Length());
            }

            var shape = cellProperties.Morphology;
            float clearance = shape.HalfWidth * BacterialMorphology.GetProfile(shape).InnerRadius;
            if (shape.IsRing)
            {
                // The centre of a closed loop is water. Put mesh-based interiors in the broad section.
                var shell = BacterialShell.For(shape);
                layoutOffset = Vector3.Right * (shape.HalfWidth * shell.RingRadius);
                clearance *= shell.Thickness;
            }

            layoutScale = Math.Min(1, Math.Min(clearance, shape.HalfHeight) /
                (extent + Constants.MEMBRANE_ROOM_FOR_ORGANELLES));
        }

        foreach (var placedOrganelle in organelleContainer.Organelles!)
        {
            // Only handle organelles that have graphics
            if (!placedOrganelle.Definition.TryGetGraphicsScene(placedOrganelle.Upgrades, out var graphicsInfo,
                    cellProperties.IsBacteria))
            {
                continue;
            }

            inUseOrganelles.Add(placedOrganelle);

            Transform3D transform;

            if (!placedOrganelle.Definition.PositionedExternally)
            {
                // Get the transform with right scale (growth) and position
                transform = placedOrganelle.CalculateVisualsTransform(layoutScale, layoutOffset);

                if (!hasObstacles)
                {
                    Array.Clear(flowMap);
                    hasObstacles = true;
                }

                var offsets = placedOrganelle.Definition.GetRotatedHexes(placedOrganelle.Orientation);
                for (int i = 0; i < offsets.Count; ++i)
                {
                    var center = Hex.AxialToCartesian(placedOrganelle.Position + offsets[i]);
                    MarkFlowObstacle(center * layoutScale, scale * FlowMapSize);
                }
            }
            else if (cellProperties.IsBacteria && placedOrganelle.Definition.UsesBacterialLayout)
            {
                // Each shaft gets its own attachment in membrane space.
                transform = Transform3D.Identity;
            }
            else
            {
                // Positioned externally
                var externalPosition = cellProperties.CalculateExternalOrganellePosition(placedOrganelle.Position,
                    placedOrganelle.Orientation, out var rotation);

                transform = placedOrganelle.CalculateVisualsTransformExternal(externalPosition, rotation);
            }

            if (organelleContainer.CreatedOrganelleVisuals.TryGetValue(placedOrganelle, out var wrapper))
            {
                // Existing visuals still need their wrapper transform refreshed when the membrane or physics shape
                // changes.
                wrapper.Transform = transform;
            }
            else
            {
                // New visuals needed

                // TODO: handle organelles with controlled animations

                // For organelle visuals to work, they need to be wrapped in an extra layer of Spatial to not
                // mess with the normal scale that is used by many organelle scenes
                wrapper = new Node3D
                {
                    Transform = transform,
                };

                var visualsInstance = graphicsInfo.LoadedScene.Instantiate<Node3D>();
                placedOrganelle.ReportCreatedGraphics(visualsInstance, graphicsInfo);

                wrapper.AddChild(visualsInstance);
                parentNode.AddChild(wrapper);

                organelleContainer.CreatedOrganelleVisuals.Add(placedOrganelle, wrapper);
            }

            // Visuals already exist
            var graphics = placedOrganelle.OrganelleGraphics;

            if (graphics == null)
                throw new Exception("Organelle graphics should not get reset to null");

            if (graphics is BacterialAppendage appendage)
            {
                uint origin = templates == null ? 0 :
                    OrganelleTemplate.FindVisualOrigin(templates, placedOrganelle.Definition);
                appendage.Apply(membrane.MembraneData, origin, placedOrganelle.Upgrades,
                    organelleContainer.Organelles!.Organelles, membrane);
                if (appendage is ContractileInjector)
                {
                    var port = appendage.Attachments[0].Transform;
                    var tip = (port.Origin - port.Basis.Z * 0.5f) * cellProperties.GetVisualScale();
                    organelleContainer.InjectorAimOffset = MathF.Atan2(tip.X, -tip.Z);
                }
            }
            else
            {
                membrane.RegisterFilamentAttachment(wrapper, transform, placedOrganelle.Definition.HasPilusComponent);
            }

            if (graphics is OrganelleMeshWithChildren { HasFluidInterior: true, MaterialOverride: ShaderMaterial mat })
                membrane.RegisterFluidInterior(mat, transform * graphics.Transform);

            // Materials need to be always fully fetched again to make sure we don't forget any active ones
            int start = tempMaterialsList.Count;

            // Use the model data from when the graphics were loaded for consistency
            if (!graphics.GetMaterial(tempMaterialsList, placedOrganelle.LoadedGraphicsSceneInfo.ModelPath))
            {
                GD.PrintErr("Failed to fetch organelle materials for created: ",
                    placedOrganelle.Definition.InternalName);
            }

            if (tempMaterialsList.Count > start)
            {
                Photosynthesis.ApplyPigment(tempMaterialsList[start], placedOrganelle.Definition,
                    placedOrganelle.Upgrades);
            }

            // Refresh reused materials too. The injector shares this individual's membrane pigment.
            var tint = graphics is ContractileInjector ? membraneColour :
                traits.OrganelleTint(placedOrganelle.Definition, organelleColour);
            int count = tempMaterialsList.Count;
            for (int i = start; i < count; ++i)
            {
                tempMaterialsList[i].SetShaderParameter(tintParameterName, tint);
            }
        }

        // Delete unused visuals
        foreach (var entry in organelleContainer.CreatedOrganelleVisuals)
        {
            if (!inUseOrganelles.Contains(entry.Key))
            {
                entry.Value.QueueFree();
                tempVisualsToDelete.Add(entry.Key);
            }
        }

        foreach (var toDelete in tempVisualsToDelete)
        {
            organelleContainer.CreatedOrganelleVisuals.Remove(toDelete);
        }

        inUseOrganelles.Clear();
        tempVisualsToDelete.Clear();
        ApplyCytoplasmFlow(membraneMaterial, hasObstacles ? scale : 0.0f);
    }

    private void ApplyCytoplasmFlow(ShaderMaterial material, float scale)
    {
        material.SetShaderParameter(flowPhaseParameter, material.GetInstanceId() % 1024 * 2.399963f % MathF.Tau);
        material.SetShaderParameter(flowScaleParameter, scale);
        if (scale == 0)
        {
            material.SetShaderParameter(flowMapParameter, default);
            return;
        }

        using var image = Image.CreateFromData(FlowMapSize, FlowMapSize, false, Image.Format.R8, flowMap);
        using var texture = ImageTexture.CreateFromImage(image);
        material.SetShaderParameter(flowMapParameter, texture);
    }

    private void MarkFlowObstacle(Vector3 center, float pixelsPerUnit)
    {
        // Blend overlapping hexes into a single, soft obstacle with no seams between them.
        const float halfSize = (FlowMapSize - 1) * 0.5f;
        float x = center.X * pixelsPerUnit + halfSize;
        float y = center.Z * pixelsPerUnit + halfSize;
        float reach = 1.72f * Constants.DEFAULT_HEX_SIZE * pixelsPerUnit;
        float inverseSquared = 1.0f / (reach * reach);
        int endX = Math.Min(FlowMapSize - 1, (int)(x + reach));
        int endY = Math.Min(FlowMapSize - 1, (int)(y + reach));

        for (int j = Math.Max(0, (int)(y - reach)); j <= endY; ++j)
        {
            for (int i = Math.Max(0, (int)(x - reach)); i <= endX; ++i)
            {
                float distanceSquared = (i - x) * (i - x) + (j - y) * (j - y);
                float weight = Math.Max(0.0f, 1.0f - distanceSquared * inverseSquared);
                int index = j * FlowMapSize + i;
                flowMap[index] += (byte)((255 - flowMap[index]) * weight * weight);
            }
        }
    }

    /// <summary>
    ///   Starts more membrane generation task instances if it makes sense to do so
    /// </summary>
    private void StartMembraneGenerationJobs()
    {
        var executor = TaskExecutor.Instance;

        // Limit concurrent tasks
        int max = Math.Max(1, executor.ParallelTasks - Constants.MEMBRANE_TASKS_LEAVE_EMPTY_THREADS);
        if (runningMembraneTaskCount >= max)
            return;

        // Don't uselessly spawn too many tasks
        if (runningMembraneTaskCount >= membranesToGenerate.Count)
            return;

        var task = new Task(RunMembraneGenerationThread);

        activeGenerationTasks.Add(task);
        executor.AddTask(task);
    }

    private void RunMembraneGenerationThread()
    {
        Interlocked.Increment(ref runningMembraneTaskCount);

        // Process membrane generation requests until empty
        while (membranesToGenerate.TryDequeue(out var generationParameters))
        {
            // Use coordinator to handle both single-cell and multicellular two-pass generation.
            var hashedMembranes = MembraneGenerationCoordinator.HandleGenerationRequest(ref generationParameters);

            // writtenHashes contains the cache hashes that correspond to the final results that should be removed
            // from the pending set. For single-cell requests this is the single written hash. For multicellular
            // requests this will contain the multicellular hash for this cell when available.
            lock (pendingGenerationsOfMembraneHashes)
            {
                foreach (var hash in hashedMembranes)
                {
                    if (!pendingGenerationsOfMembraneHashes.Remove(hash))
                        GD.PrintErr("Membrane generation result is a hash that wasn't in the pending hashes");
                }
            }

            // TODO: can we always rely on the dynamic data cache or should we have an explicit method for
            // communicating the results back to ourselves in Update? It's fine as long as there isn't a max size
            // for the cache and the clear time is long enough for this to not have to worry about that
        }

        Interlocked.Decrement(ref runningMembraneTaskCount);
    }

    private void ApplyWireframeMode(ShaderMaterial[] materials)
    {
        foreach (var material in materials)
            material.SetShaderParameter(wireframeModeParameter, WireframeMode);
    }

    private void Dispose(bool disposing)
    {
        if (disposing)
        {
            tintParameterName.Dispose();
            flowMapParameter.Dispose();
            flowScaleParameter.Dispose();
            nucleoidParameter.Dispose();
            thylakoidPatternParameter.Dispose();
            rhodopsinPatternParameter.Dispose();
            ironPatternParameter.Dispose();
            sulfurPatternParameter.Dispose();
            flowPhaseParameter.Dispose();
            wireframeModeParameter.Dispose();
        }

        var maxWait = TimeSpan.FromSeconds(10);
        foreach (var task in activeGenerationTasks)
        {
            if (!task.Wait(maxWait))
            {
                GD.PrintErr("Failed to wait for a background membrane generation task to finish on " +
                    "dispose");
            }
        }

        activeGenerationTasks.Clear();

        MembraneGenerationCoordinator.ClearCoordinator();
    }
}
