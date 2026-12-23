namespace Systems;

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using Arch.Core;
using Arch.Core.Extensions;
using Arch.System;
using Components;
using Godot;
using World = Arch.Core.World;

/// <summary>
///   Handles creating microbe physics and handling a few housekeeping tasks based on the final cell size data
///   from the membrane
/// </summary>
/// <remarks>
///   <para>
///     This doesn't run on attached entities to avoid creating physics bodies for engulfed cells or ones in a
///     colony (only colony leader has a physics shape).
///   </para>
///   <para>
///     This needs to run after the organelle fetch system has set actomyosin count, so this may need to wait in some
///     cases.
///   </para>
/// </remarks>
[WritesToComponent(typeof(MicrobeColony))]
[WritesToComponent(typeof(CompoundAbsorber))]
[WritesToComponent(typeof(CurrentAffected))]
[ReadsComponent(typeof(OrganelleContainer))]
[ReadsComponent(typeof(AttachedToEntity))]
[ReadsComponent(typeof(SpatialAnimation))]
[ReadsComponent(typeof(SpecializationFactor))]
[RunsAfter(typeof(MicrobeVisualsSystem))]
[RunsBefore(typeof(PhysicsBodyCreationSystem))]
[RunsBefore(typeof(MicrobeReproductionSystem))]
[RunsBefore(typeof(MulticellularGrowthSystem))]
public partial class MicrobePhysicsCreationAndSizeSystem : BaseSystem<World, float>
{
    private readonly float pilusDensity;

    private readonly ThreadLocal<List<(PhysicsShape Shape, Vector3 Position, Quaternion Rotation)>>
        temporaryCombinedShapeData = new(() => new List<(PhysicsShape Shape, Vector3 Position, Quaternion Rotation)>());

    private readonly ThreadLocal<List<Membrane>> temporaryColonyMemberMembranes =
        new(() => new List<Membrane>());

    private readonly
        ThreadLocal<List<(Entity Entity, OrganelleLayout<PlacedOrganelle> Organelles, Vector3 ExtraOffset,
            Quaternion ExtraRotation)>>
        temporaryColonyMemberOrganelles =
            new(() =>
                new List<(Entity Entity, OrganelleLayout<PlacedOrganelle> Organelles,
                    Vector3 ExtraOffset, Quaternion ExtraRotation)>());

    private readonly Lazy<PhysicsShape> eukaryoticPilus;
    private readonly Lazy<PhysicsShape> bacterialInjector;

    /// <summary>
    ///   Share a cylinder per abundance. Divide the system mass across its fibres.
    /// </summary>
    private readonly Lazy<PhysicsShape>[] bacterialPili;

    public MicrobePhysicsCreationAndSizeSystem(World world) : base(world)
    {
        pilusDensity = SimulationParameters.Instance.GetOrganelleType("pilus").Density;

        eukaryoticPilus = new Lazy<PhysicsShape>(() => CreatePilusShape(1, 0));
        bacterialInjector = new Lazy<PhysicsShape>(() => CreatePilusShape(Constants.BACTERIA_CELL_SCALE, 0));
        bacterialPili = Enumerable.Range(1, PilusUpgrades.MaximumAbundance).Select(count =>
            new Lazy<PhysicsShape>(() => CreatePilusShape(Constants.BACTERIA_CELL_SCALE, count))).ToArray();
    }

    public sealed override void Dispose()
    {
        Dispose(true);
        base.Dispose();
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            temporaryCombinedShapeData.Dispose();
            temporaryColonyMemberMembranes.Dispose();
            temporaryColonyMemberOrganelles.Dispose();
        }
    }

    /// <summary>
    ///   Variants share the clade membrane mesh. Their individual hulls are rarely reused, so keep
    ///   those out of the shared shape cache.
    /// </summary>
    private static PhysicsShape CreateCellShape(Vector2[] vertices, int count, float density,
        ref CellProperties cell)
    {
        if (cell.IsBacteria)
            density *= cell.Morphology.CollisionDensityFactor;

        var morphology = cell.IsBacteria ? cell.Morphology : default;
        if (cell.AppearanceSample == 0)
            return PhysicsShape.GetOrCreateMicrobeShape(vertices, count, density, cell.IsBacteria, morphology);

        var scale = cell.GetVisualScale();
        if (morphology.IsSpeculative)
            return BacterialShell.For(morphology).BuildCollider(morphology, scale, density);

        if (morphology.Form == BacterialForm.Helix)
            return BacterialTube.For(morphology).BuildHelixCollider(morphology.HalfWidth, scale, density);

        var parts = morphology.ConvexParts;
        float baseScale = cell.IsBacteria ? Constants.BACTERIA_CELL_SCALE : 1;
        var points = ArrayPool<JVecF3>.Shared.Rent(count);
        try
        {
            for (int i = 0; i < count; ++i)
                points[i] = new JVecF3(vertices[i].X * scale.X, 0, vertices[i].Y * scale.Z);

            // Jolt extrudes the footprint to a fixed thickness. Preserve mass and hence acceleration
            // by compensating for the change in area. The points already include bacterial scale.
            float adjustedDensity = density * (baseScale * baseScale) / (scale.X * scale.Z);
            if (parts != null)
                return PhysicsShape.CreateConcaveShape(points.AsSpan(0, count), adjustedDensity, false, parts);

            return PhysicsShape.CreateMicrobeShape(points.AsSpan(0, count), adjustedDensity, false);
        }
        finally
        {
            ArrayPool<JVecF3>.Shared.Return(points);
        }
    }

    [Query]
    [None<AttachedToEntity>]
    [All<MicrobePhysicsExtraData, OrganelleContainer>]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Update(ref CellProperties cellProperties, ref PhysicsShapeHolder shapeHolder, in Entity entity)
    {
        if (cellProperties.ShapeCreated)
            return;

        // We don't skip creating a shape if there is already one as microbes can change shape, so we re-apply
        // the shape if there is a previous one

        // Create a shape for an entity missing it

        var membrane = cellProperties.CreatedMembrane;

        // Wait until the membrane is created (and no longer being updated)
        if (!cellProperties.IsMembraneReady())
            return;

        // And also now need to wait until organelle components have been fetched.
        ref var organelles = ref entity.Get<OrganelleContainer>();

        if (!organelles.OrganelleComponentsCached)
            return;

        // This uses this fetch approach as it is very rare that microbes need shapes created
        ref var extraData = ref entity.Get<MicrobePhysicsExtraData>();

        List<Membrane>? colonyMembranes = null;

        // This catch is here in the very unlikely case that the membrane would throw an exception (due to being
        // disposed if a microbe was deleted before it got a physics body initialized for it)
        try
        {
            var rawData = membrane!.MembraneData.Vertices2D;
            var count = membrane.MembraneData.VertexCount;

            if (count < 1)
            {
                GD.PrintErr("Generated membrane data has no vertices, can't create collision shape");
                return;
            }

            UpdateNonPhysicsSizeData(entity, membrane.MembraneData, ref cellProperties);

            if (organelles.Organelles == null)
            {
                throw new InvalidOperationException(
                    "Organelles need to be initialized before membrane is generated for shape creation");
            }

            // TODO: shape creation could be postponed for colony members until they are detached (right now
            // their bodies won't get created as they are disabled, so make sure that works and then remove this
            // TODO comment)

            // If there are no pili or colony members, then a single shape is enough for this microbe
            bool requiresCompoundShape = false;

            if (entity.Has<MicrobeColony>())
            {
                // Skip creating shape if some colony member isn't ready yet
                colonyMembranes = temporaryColonyMemberMembranes.Value!;

                ref var colony = ref entity.Get<MicrobeColony>();

                foreach (var member in colony.ColonyMembers)
                {
                    if (member == entity)
                        continue;

                    ref var memberProperties = ref member.Get<CellProperties>();

                    if (!memberProperties.IsMembraneReady())
                    {
                        // Need to wait for this member to generate its membrane
                        colonyMembranes.Clear();
                        return;
                    }

                    // Update colony member compound absorbing sizes in case they aren't up to date to make
                    // microbe colony compound absorbing work properly
                    UpdateNonPhysicsSizeData(member, memberProperties.CreatedMembrane!.MembraneData,
                        ref memberProperties);

                    colonyMembranes.Add(memberProperties.CreatedMembrane!);
                }

                requiresCompoundShape = true;
            }
            else if (organelles.Organelles.Any(o => o.Definition.HasPilusComponent))
            {
                requiresCompoundShape = true;
            }

            extraData.MicrobeShapesCount = 0;
            extraData.TotalShapeCount = 0;
            extraData.PilusCount = 0;
            extraData.PilusInjectisomeCount = 0;

            // TODO: background thread shape creation to not take up main thread time (or maybe at least the
            // density calculation?)

            var oldShape = shapeHolder.Shape;

            ref var specializationFactor = ref entity.Get<SpecializationFactor>();

            // Preserve compound ordering even when the physics world splits the shape into flexible links.
            shapeHolder.ColonyLinks = null;
            shapeHolder.FilamentMembrane = colonyMembranes == null && cellProperties.IsBacteria &&
                membrane.MembraneData.Hydrodynamics is { BendLimit: >= 0.15f } ?
                    membrane :
                    null;

            shapeHolder.FilamentPili = shapeHolder.FilamentMembrane != null && requiresCompoundShape ?
                new List<FilamentPhysics.Pilus>() :
                null;

            if (!requiresCompoundShape)
            {
                shapeHolder.Shape = CreateSimpleMicrobeShape(ref extraData, ref organelles, ref cellProperties,
                    ref specializationFactor, rawData, count);
            }
            else
            {
                // TODO: caching of compound shapes to make the old shape matching detection work

                var combinedData = temporaryCombinedShapeData.Value!;

                if (colonyMembranes != null)
                {
                    var memberOrganelles = temporaryColonyMemberOrganelles.Value!;
                    if (cellProperties.IsBacteria && entity.Has<MicrobeSpeciesMember>())
                    {
                        var members = entity.Get<MicrobeColony>().ColonyMembers;
                        var axis = membrane.MembraneData.Hydrodynamics?.Axis ?? Vector3.Right;
                        shapeHolder.ColonyLinks = new FilamentPhysics.ColonyLayout(members,
                            new Vector3(-axis.Z, 0, axis.X));
                    }

                    shapeHolder.Shape = CreateCompoundMicrobeShape(ref extraData, ref organelles,
                        ref cellProperties, ref specializationFactor, entity, combinedData, memberOrganelles,
                        rawData, count, colonyMembranes, colonyLinks: shapeHolder.ColonyLinks);
                }
                else
                {
                    shapeHolder.Shape = CreateCompoundMicrobeShape(ref extraData, ref organelles,
                        ref cellProperties, ref specializationFactor, entity, combinedData, null, rawData,
                        count, colonyMembranes, shapeHolder.FilamentPili);
                }

                if (colonyMembranes != null)
                {
                    // Update full colony rotation properties. Note that this is here for historical reasons as
                    // this used to use the shape of the entire colony here, which is only available easily here.
                    ref var colony = ref entity.Get<MicrobeColony>();
                    colony.CalculateRotationSpeed(cellProperties.IsBacteria, cellProperties.Morphology);
                }
            }

            // Skip updating the physics body shape if we got the same cached shape as we had before
            if (!ReferenceEquals(oldShape, shapeHolder.Shape))
            {
                // Ensure physics body is recreated if the shape changed
                shapeHolder.UpdateBodyShapeIfCreated = true;
            }

            cellProperties.ShapeCreated = true;
        }
        catch (Exception e)
        {
            GD.PrintErr("Failed to create physics body for a microbe: " + e);
        }
        finally
        {
            colonyMembranes?.Clear();
        }
    }

    private PhysicsShape CreateSimpleMicrobeShape(ref MicrobePhysicsExtraData extraData,
        ref OrganelleContainer organelles, ref CellProperties cellProperties,
        ref SpecializationFactor specializationFactor, Vector2[] membraneVertices, int vertexCount)
    {
        UpdateRotationRate(ref organelles, specializationFactor.TotalSpecializationBonus, ref cellProperties);

        var shape = CreateCellShape(membraneVertices, vertexCount,
            MicrobeInternalCalculations.CalculateAverageDensity(organelles.Organelles!), ref cellProperties);

        ++extraData.MicrobeShapesCount;
        ++extraData.TotalShapeCount;

        // Simple shape can't have pili in it

        return shape;
    }

    private PhysicsShape CreateColonyMemberBaseShape(ref MicrobePhysicsExtraData extraData,
        ref OrganelleContainer organelles, Membrane membrane, ref CellProperties cellProperties)
    {
        var data = membrane.MembraneData;
        var shape = CreateCellShape(data.Vertices2D, data.VertexCount,
            MicrobeInternalCalculations.CalculateAverageDensity(organelles.Organelles!), ref cellProperties);

        // Rotation rate doesn't need to be updated as the microbe, if ever ejected, will create its own shape
        // Colony rotation calculation uses the organelles directly to calculate the rotation.

        ++extraData.MicrobeShapesCount;
        ++extraData.TotalShapeCount;

        return shape;
    }

    private PhysicsShape CreateCompoundMicrobeShape(ref MicrobePhysicsExtraData extraData,
        ref OrganelleContainer organelles, ref CellProperties cellProperties,
        ref SpecializationFactor specializationFactor, in Entity entity, List<(PhysicsShape Shape, Vector3 Position,
            Quaternion Rotation)> combinedData,
        List<(Entity Entity, OrganelleLayout<PlacedOrganelle> Organelles, Vector3 ExtraOffset,
            Quaternion ExtraRotation)>? memberOrganelles, Vector2[] membraneVertices, int vertexCount,
        List<Membrane>? colonyMembranes,
        List<FilamentPhysics.Pilus>? filamentPili = null, FilamentPhysics.ColonyLayout? colonyLinks = null)
    {
        UpdateRotationRate(ref organelles, specializationFactor.TotalSpecializationBonus, ref cellProperties);

#if DEBUG
        if (combinedData.Count > 0)
        {
            if (Debugger.IsAttached)
                Debugger.Break();

            throw new Exception("Combined shape data list was not properly cleared on last use");
        }
#endif

        // Base microbe shape is always first
        combinedData.Add((
            CreateSimpleMicrobeShape(ref extraData, ref organelles, ref cellProperties, ref specializationFactor,
                membraneVertices, vertexCount), Vector3.Zero, Quaternion.Identity));

        // Then the (potential) colony members
        if (colonyMembranes != null)
        {
            ref var colony = ref entity.Get<MicrobeColony>();

            var members = colony.ColonyMembers;
            int memberCount = members.Length;

            if (memberOrganelles == null)
                throw new Exception("This should not be null with colonies");

            // Safety check data before trying to run the list processing
            // Single member colonies can be processed entirely, but in other cases the main membrane isn't in the list
            if (colonyMembranes.Count != memberCount - 1 && memberCount != 1)
                throw new Exception("Colony member count mismatch with given membrane count");

            // The bodies need to be added colony member list order
            for (int i = 0; i < memberCount; ++i)
            {
                var member = members[i];

                if (member == entity)
                {
#if DEBUG
                    if (i != 0)
                        GD.PrintErr("Colony leader not in first position as is assumed");
#endif
                    continue;
                }

                // Rarely, it seems that colony leader is not first in the list of members
                Membrane? membrane;
                if (i == 0)
                {
                    GD.PrintErr("Colony leader not in first position as is assumed, using potentially wrong " +
                        "membrane");
                    membrane = colonyMembranes[0];
                }
                else
                {
                    // The -1 is here as the membrane list excludes the lead cell (which is in the first position in
                    // members)
                    membrane = colonyMembranes[i - 1];
                }

                ref var currentMemberOrganelles = ref member.Get<OrganelleContainer>();

                if (!member.IsAliveAndHas<AttachedToEntity>())
                {
                    GD.PrintErr("Colony member has no attached component, created combined body will be wrong");
                    continue;
                }

                ref var attached = ref member.Get<AttachedToEntity>();

                var relativePosition = attached.RelativePosition;
                if (member.TryGet<SpatialAnimation>(out var animation))
                {
                    relativePosition = animation.FinalPosition;
                }

                memberOrganelles.Add((member, currentMemberOrganelles.Organelles ??
                    throw new Exception("Colony member has no organelles but it had a membrane"), relativePosition,
                    attached.RelativeRotation));

                combinedData.Add((
                    CreateColonyMemberBaseShape(ref extraData, ref currentMemberOrganelles, membrane,
                        ref member.Get<CellProperties>()),
                    relativePosition, attached.RelativeRotation));
            }
        }

        // Pili are after the microbe shapes, otherwise pilus collision detection can't be done as we just
        // compare the sub-shape index to the number of microbe collisions to determine if something is a pilus.
        // And to detect between the pilus variants, first normal pili are created and only then injectisomes.
        for (int pass = 0; pass < 2; ++pass)
        {
            bool injectors = pass == 1;
            AddPilusShapes(entity, ref cellProperties, organelles.Organelles!, injectors, ref extraData,
                combinedData, Vector3.Zero, Quaternion.Identity, filamentPili, colonyLinks);

            if (memberOrganelles == null)
                continue;

            foreach (var entry in memberOrganelles)
            {
                AddPilusShapes(entry.Entity, ref entry.Entity.Get<CellProperties>(), entry.Organelles, injectors,
                    ref extraData, combinedData, entry.ExtraOffset, entry.ExtraRotation, null, colonyLinks);
            }
        }

        if (extraData.TotalShapeCount != combinedData.Count)
        {
            combinedData.Clear();
            throw new Exception("Incorrect total shape count result in microbe physics creation");
        }

        // Create the final shape
        // This uses a static combined shape as the shapes are fully re-created each time
        // TODO: investigate if modifiable combined shape would be a better fit for the game
        var combinedShape = PhysicsShape.CreateCombinedShapeStatic(combinedData);
        colonyLinks?.Prepare(combinedData);

        combinedData.Clear();

        // Make sure future shape creations don't get bad data, this might fix:
        // https://github.com/Revolutionary-Games/Thrive/issues/4716
        memberOrganelles?.Clear();

        return combinedShape;
    }

    private void AddPilusShapes(in Entity owner, ref CellProperties cell, OrganelleLayout<PlacedOrganelle> organelles,
        bool injectors, ref MicrobePhysicsExtraData extraData,
        List<(PhysicsShape Shape, Vector3 Position, Quaternion Rotation)> combinedData,
        Vector3 offset, Quaternion rotation, List<FilamentPhysics.Pilus>? filamentPili,
        FilamentPhysics.ColonyLayout? colonyLinks)
    {
        foreach (var organelle in organelles)
        {
            if (!organelle.Definition.HasPilusComponent || organelle.Upgrades.HasInjectisomeUpgrade() != injectors)
                continue;

            if (organelle.OrganelleGraphics is BacterialPilus pili)
            {
                // The main-thread visuals system has already sampled this membrane. Never recompute
                // the layout here or read the current bent poses from the scene tree.
                var poses = pili.RestPoses.Span;
                foreach (ref readonly var pose in poses)
                {
                    colonyLinks?.AddPilus(owner);
                    var orientation = pose.Basis.Orthonormalized().GetRotationQuaternion();
                    combinedData.Add(CreatePilusShape(ref extraData, ref cell, organelle, pose.Origin,
                        orientation, poses.Length, offset, rotation, filamentPili));
                }
            }
            else
            {
                // Nucleated cells and the existing injector still use individual hex positions.
                var anchor = cell.CalculateExternalOrganellePosition(organelle.Position, organelle.Orientation,
                    out var orientation);
                colonyLinks?.AddPilus(owner);
                combinedData.Add(CreatePilusShape(ref extraData, ref cell, organelle, anchor, orientation, 0,
                    offset, rotation, filamentPili));
                if (injectors)
                    ++extraData.PilusInjectisomeCount;
            }
        }
    }

    private (PhysicsShape Shape, Vector3 Position, Quaternion Rotation) CreatePilusShape(
        ref MicrobePhysicsExtraData extraData, ref CellProperties cellProperties, PlacedOrganelle placedOrganelle,
        Vector3 externalPosition, Quaternion rotation, int count, Vector3 extraOffset, Quaternion extraRotation,
        List<FilamentPhysics.Pilus>? filamentPili)
    {
        var physicsScale = cellProperties.IsBacteria ? Constants.BACTERIA_CELL_SCALE : 1.0f;

        var (position, orientation) =
            placedOrganelle.CalculatePhysicsExternalTransform(externalPosition, rotation, physicsScale,
                count > 0 ? BacterialPilus.EditorReach * 0.5f : 1);

        PhysicsShape shape;
        if (cellProperties.AppearanceSample == 0)
        {
            shape = count > 0 ? bacterialPili[count - 1].Value :
                cellProperties.IsBacteria ? bacterialInjector.Value : eukaryoticPilus.Value;
        }
        else
        {
            // A diagonal pilus changes direction under nonuniform scale. Fit the cylinder along the
            // transformed shaft, with its radius measured perpendicular to it in the play plane.
            var relative = cellProperties.GetVisualScale() / physicsScale;
            var axis = orientation * Vector3.Up;
            var scaledAxis = axis * relative;
            float lengthScale = scaledAxis.Length();
            float widthScale = relative.X * relative.Z / lengthScale;
            position *= relative;
            orientation = new Quaternion(axis.Normalized(), scaledAxis.Normalized()) * orientation;
            shape = CreatePilusShape(physicsScale, count, lengthScale, widthScale);
        }

        filamentPili?.Add(new FilamentPhysics.Pilus(shape, externalPosition, position, orientation));
        ++extraData.PilusCount;
        ++extraData.TotalShapeCount;

        return (shape, extraRotation * position + extraOffset, extraRotation * orientation);
    }

    /// <summary>
    ///   Updates the microbe movement's used rotation rate.
    ///   Note that the PhysicsShape is not currently used in rotation calculations, and this code is here due to
    ///   an earlier version requiring it.
    /// </summary>
    private void UpdateRotationRate(ref OrganelleContainer organelleContainer, float totalSpecializationBonus,
        ref CellProperties cellProperties)
    {
        if (organelleContainer.Organelles == null)
        {
            throw new InvalidOperationException(
                "Can't calculate rotation rate for organelle container with no organelles");
        }

        organelleContainer.RotationSpeed =
            MicrobeInternalCalculations.CalculateRotationSpeed(organelleContainer.Organelles.Organelles,
                totalSpecializationBonus, isBacteria: cellProperties.IsBacteria, morphology: cellProperties.Morphology);
    }

    private PhysicsShape CreatePilusShape(float scale, int fibres, float lengthScale = 1, float widthScale = 1)
    {
        // Zero fibres denotes the legacy injector or nucleated model. The shorter bacterial
        // cylinder spans the collar to the pad. Preserve the original mass of the whole system.
        float size = Constants.PILUS_PHYSICS_SIZE * scale;
        if (fibres > 0)
        {
            lengthScale *= BacterialPilus.EditorReach / Constants.PILUS_PHYSICS_SIZE;
            widthScale *= 0.6f;
        }

        float density = pilusDensity / (Math.Max(1, fibres) * lengthScale * widthScale * widthScale);
        return PhysicsShape.CreateCylinder(size * 0.5f * lengthScale, size / 9 * widthScale, density);
    }

    private void UpdateNonPhysicsSizeData(in Entity entity, MembranePointData data, ref CellProperties cellProperties)
    {
        cellProperties.UnadjustedRadius = data.Radius;
        float radius = cellProperties.Radius;
        if (data.IsBacteria)
        {
            // The directional footprint already accounts for elongation.
            radius = data.Morphology.Radius * Constants.BACTERIA_CELL_SCALE;
        }

        if (entity.Has<CompoundAbsorber>())
        {
            // Max here buffs compound absorbing for the smallest cells
            ref var absorber = ref entity.Get<CompoundAbsorber>();
            absorber.AbsorbRadius = data.IsBacteria ?
                Constants.MICROBE_MIN_ABSORB_RADIUS * data.Morphology.Scale :
                Math.Max(radius, Constants.MICROBE_MIN_ABSORB_RADIUS);
            absorber.Hydrodynamics = data.Hydrodynamics;
        }

        if (entity.Has<CurrentAffected>())
        {
            ref var affected = ref entity.Get<CurrentAffected>();
            affected.EffectStrength = radius * Constants.CURRENT_FORCE_CELL_MULTIPLIER;
            affected.Hydrodynamics = data.Hydrodynamics;
        }
    }
}
