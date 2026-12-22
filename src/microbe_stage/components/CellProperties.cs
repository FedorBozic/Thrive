namespace Components;

using System;
using System.Collections.Generic;
using Arch.Buffer;
using Arch.Core;
using Arch.Core.Extensions;
using Godot;
using SharedBase.Archive;
using Systems;

/// <summary>
///   Base properties of a microbe (separate from the species info as multicellular species-object couldn't
///   work there)
/// </summary>
public struct CellProperties : IArchivableComponent
{
    public const ushort SERIALIZATION_VERSION = 8;

    /// <summary>
    ///   Base colour of the cell. This is used when initializing organelles as it would otherwise be difficult to
    ///   obtain the colour
    /// </summary>
    public Color Colour;

    // Retain the birth sample when the clade is refreshed after division.
    public uint AppearanceSample;

    public float UnadjustedRadius;

    // public float MassFromOrganelles

    public MembraneType MembraneType;
    public float MembraneRigidity;
    public MorphologySettings Morphology;

    /// <summary>
    ///   The temperature the cell is currently at. Used, for example, by <see cref="MicrobeHeatAccumulationSystem"/>
    /// </summary>
    /// <remarks>
    ///   <para>
    ///     It probably makes sense for this to be here as this is like a physical state of the cell currently and
    ///     could maybe in the future affect something like rendering. Though, a more weighting factor was that
    ///     <see cref="OrganelleContainer"/> is already a very big struct.
    ///   </para>
    /// </remarks>
    public float Temperature;

    /// <summary>
    ///   The membrane created for this cell. This is here so that some other systems apart from the visuals system
    ///   can have access to the membrane data.
    /// </summary>
    public Membrane? CreatedMembrane;

    public bool IsBacteria;

    /// <summary>
    ///   Used to make the initial heat value match the environment on spawn
    /// </summary>
    public bool HeatInitialized;

    /// <summary>
    ///   Set to false when the shape needs to be recreated
    /// </summary>
    public bool ShapeCreated;

    public CellProperties(ICellDefinition initialDefinition)
    {
        Colour = initialDefinition.Colour;
        MembraneType = initialDefinition.MembraneType;
        MembraneRigidity = initialDefinition.MembraneRigidity;
        CreatedMembrane = null;
        IsBacteria = initialDefinition.IsBacteria;
        Morphology = (initialDefinition as MicrobeSpecies)?.Morphology ?? default;

        // These are initialized later
        UnadjustedRadius = 0;

        // TODO: do we need to copy some more properties?

        ShapeCreated = false;
    }

    public float Radius => IsBacteria ? UnadjustedRadius * Constants.BACTERIA_CELL_SCALE : UnadjustedRadius;

    public ushort CurrentArchiveVersion => SERIALIZATION_VERSION;
    public ThriveArchiveObjectType ArchiveObjectType => ThriveArchiveObjectType.ComponentCellProperties;

    public void WriteToArchive(ISArchiveWriter writer)
    {
        writer.Write(Colour);
        writer.Write(UnadjustedRadius);
        writer.WriteObject(MembraneType);
        writer.Write(MembraneRigidity);
        writer.Write(Temperature);
        writer.Write(IsBacteria);
        writer.Write(HeatInitialized);
        Morphology.Write(writer);
        writer.Write(AppearanceSample);
    }
}

public static class CellPropertiesHelpers
{
    // Fraction of the 256 possible birth rolls that show visible variation (about 32%).
    private const int VisibleVariationRolls = 82;

    /// <summary>
    ///   Exact direction to the middle for external organelles at the cell origin for each editor rotation. This is
    ///   <c>MathUtils.CreateRotationForOrganelle(rotation) * Vector3.Back</c> but without floating point error from
    ///   the quaternion rotation. That error would otherwise leave a tiny sideways component (for example, rotation 3
    ///   would not point exactly forward), which makes flagella use ATP when moving sideways while giving basically
    ///   no thrust, and makes opposing flagella not cancel out exactly.
    /// </summary>
    private static readonly Vector3[] OriginExternalOrganelleDirections =
    [
        new(0, 0, 1),
        new(-MathUtils.SQRT_3 * 0.5f, 0, 0.5f),
        new(-MathUtils.SQRT_3 * 0.5f, 0, -0.5f),
        new(0, 0, -1),
        new(MathUtils.SQRT_3 * 0.5f, 0, -0.5f),
        new(MathUtils.SQRT_3 * 0.5f, 0, 0.5f),
    ];

    public delegate void ModifyDividedCellCallback(ref Entity entity, CommandBuffer commandBuffer);

    public static CellProperties ReadFromArchive(ISArchiveReader reader, ushort version)
    {
        if (version is > CellProperties.SERIALIZATION_VERSION or <= 0)
            throw new InvalidArchiveVersionException(version, CellProperties.SERIALIZATION_VERSION);

        return new CellProperties
        {
            Colour = reader.ReadColor(),
            UnadjustedRadius = reader.ReadFloat(),
            MembraneType = reader.ReadObject<MembraneType>(),
            MembraneRigidity = reader.ReadFloat(),
            Temperature = reader.ReadFloat(),
            IsBacteria = reader.ReadBool(),
            HeatInitialized = reader.ReadBool(),
            Morphology = version >= 2 ?
                MorphologySettings.Read(reader, version >= 3, version >= 4, version >= 5, version >= 6, version >= 8) :
                default,
            AppearanceSample = version >= 7 ? reader.ReadUInt32() : 0,
        };
    }

    /// <summary>
    ///   Adult scale shared by rendering and collision geometry. The clade membrane and physiology stay
    ///   unscaled. Transient animations such as ingestion only affect the spatial instance.
    /// </summary>
    public static Vector3 GetVisualScale(this ref CellProperties cell)
    {
        float scale = cell.IsBacteria ? Constants.BACTERIA_CELL_SCALE : 1;
        uint sample = cell.AppearanceSample;
        if (sample == 0)
            return Vector3.One * scale;

        // Keep overall linear size independent of elongation. Reciprocal factors change the aspect ratio
        // without changing the projected area of the scaled cell.
        float size = 1 + SignedOffset(sample >> 8, 0.10f, 0.35f);
        float stretch = MathF.Sqrt(1 + 0.30f * ((sample >> 16) & 255) / 255);
        float width = size / stretch;
        float length = size * stretch;

        var dimensions = cell.IsBacteria && cell.Morphology.Elongation < 0 ?
            new Vector3(length, width, width) : new Vector3(width, width, length);

        // At maximum size and stretch the long axis grows by 54%. Reduce that to just under 3% for
        // colonial bacteria, whose fixed attachment sites leave little room for visual differences.
        if ((sample & 1) != 0)
            dimensions = Vector3.One.Lerp(dimensions, 0.055f);

        return dimensions * scale;
    }

    /// <summary>
    ///   Conservative radius for contact clearance. Keep Radius at clade scale for physiological calculations.
    /// </summary>
    public static float GetContactRadius(this ref CellProperties cell)
    {
        var scale = cell.GetVisualScale();
        return (cell.CreatedMembrane?.EncompassingCircleRadius ?? cell.UnadjustedRadius) * Math.Max(scale.X, scale.Z);
    }

    /// <summary>
    ///   Represent roughly the outer third of a size distribution with visible differences. The threshold
    ///   selects the individual shape and tint. Zero denotes the reference morphotype.
    /// </summary>
    public static void ApplyAppearanceSample(this ref CellProperties cell, MicrobeSpecies species, uint sample)
    {
        cell.AppearanceSample = (sample & 255) < VisibleVariationRolls ? WithCurrentForm(sample, species) : 0;
        cell.Colour = VariedColour(species.Colour, cell.AppearanceSample);
    }

    /// <summary>
    ///   Checks this cell and also the entire colony if something can enter engulf mode in it
    /// </summary>
    public static bool CanEngulfInColony(this ref CellProperties cellProperties, in Entity entity)
    {
        if (entity.Has<MicrobeColony>())
        {
            ref var colony = ref entity.Get<MicrobeColony>();

            return colony.CanEngulf();
        }

        return cellProperties.MembraneType.CanEngulf;
    }

    /// <summary>
    ///   Checks can a cell engulf a target entity. This is the preferred way to check instead of directly using
    ///   just the <see cref="Engulfer"/> check as this also validates the cell has the right properties to be able
    ///   to engulf.
    /// </summary>
    public static EngulfCheckResult CanEngulfObject(this ref CellProperties cellProperties,
        ref SpeciesMember cellSpecies, ref Engulfer engulfer, in Entity target)
    {
        // Membranes with Cell Wall cannot engulf
        if (!cellProperties.MembraneType.CanEngulf)
            return EngulfCheckResult.NotInEngulfMode;

        return engulfer.CanEngulfObject(cellSpecies.ID, in target);
    }

    /// <summary>
    ///   Checks that membrane is created and ready. Various cell operations require the membrane to be ready
    ///   before they can be used.
    /// </summary>
    public static bool IsMembraneReady(this ref CellProperties cellProperties)
    {
        if (cellProperties.CreatedMembrane == null)
            return false;

        return !cellProperties.CreatedMembrane.IsChangingShape;
    }

    /// <summary>
    ///   Throws some compound out of this Microbe, up to maxAmount
    /// </summary>
    /// <param name="cellProperties">Cell to use to calculate where to eject the compounds</param>
    /// <param name="cellPosition">
    ///   The position the cell is currently at to use it as a base for the emission location calculation
    /// </param>
    /// <param name="compounds">The cell's current compounds to eject from</param>
    /// <param name="compoundCloudSystem">Cloud system to emit to</param>
    /// <param name="compound">The compound type to eject</param>
    /// <param name="maxAmount">The maximum amount to eject</param>
    /// <param name="direction">The direction in which to eject relative to the microbe</param>
    /// <param name="displacement">How far away from the microbe to eject</param>
    /// <returns>The amount of emitted compound can be less than the <see cref="maxAmount"/></returns>
    public static float EjectCompound(this ref CellProperties cellProperties, ref WorldPosition cellPosition,
        CompoundBag compounds, CompoundCloudSystem compoundCloudSystem, Compound compound, float maxAmount,
        Vector3 direction, float displacement = 0)
    {
        float amount = compounds.TakeCompound(compound, maxAmount);

        if (!cellProperties.SpawnEjectedCompound(ref cellPosition, compoundCloudSystem, compound, amount, direction,
                displacement))
        {
            // If membrane was not ready, we didn't eject anything
            return 0;
        }

        return amount;
    }

    /// <summary>
    ///   Triggers reproduction on this cell (even if not ready)
    /// </summary>
    /// <remarks>
    ///   <para>
    ///     Now with multicellular colonies are also allowed to divide, so there's no longer a check against that
    ///   </para>
    /// </remarks>
    public static void Divide(this ref CellProperties cellProperties, ref OrganelleContainer organelles,
        in Entity entity, Species species, IWorldSimulation worldSimulation, IMicrobeSpawnEnvironment spawnEnvironment,
        ISpawnSystem spawnerToRegisterWith, ModifyDividedCellCallback? customizeCallback,
        MulticellularSpawnState multicellularSpawnState = MulticellularSpawnState.Offspring)
    {
        if (organelles.Organelles == null)
            throw new InvalidOperationException("Organelles not initialized");

        if (entity.Has<MicrobeColonyMember>())
            throw new ArgumentException("Cell that is a colony member (non-leader) can't divide");

        // This is asexual reproduction, so pick the same sex as the parent entity
        GameteType sex = GameteType.All;
        if (entity.Has<MicrobeSex>())
        {
            sex = entity.Get<MicrobeSex>().Sex;
        }

        ref var position = ref entity.Get<WorldPosition>();

        Dictionary<Compound, float> reproductionCompounds;

        // This method only supports microbe and multicellular species
        if (species is MicrobeSpecies microbeSpecies)
        {
            reproductionCompounds = microbeSpecies.CalculateTotalComposition();
        }
        else
        {
            reproductionCompounds =
                ((MulticellularSpecies)species).ModifiableGameplayCells[0].CalculateTotalComposition();
        }

        var spawnPosition = position.Position;

        // Create one daughter cell with its own storage capacities. Its compounds come from the parent.
        var recorder = worldSimulation.StartRecordingEntityCommands();
        var weight = SpawnHelpers.SpawnMicrobeWithoutFinalizing(worldSimulation, spawnEnvironment, species,
            spawnPosition, true, (null, 0), recorder, out var copyEntity, out var copyEntityCompounds,
            out var daughterScale, multicellularSpawnState, sex, false);

        if (species is MicrobeSpecies { IsBacteria: true, PlayerSpecies: false, ColonySize: > 1 } bacteria &&
            !entity.Has<PlayerMarker>())
        {
            var members = entity.Has<MicrobeColony>() ? entity.Get<MicrobeColony>().ColonyMembers : null;
            if (members == null)
                recorder.Add(entity, new MicrobeColony(true, entity, entity.Get<MicrobeControl>().State));

            var (offset, neighbour) = MicrobeColonyHelpers.BacterialGrowthOffset(bacteria, members);
            var start = offset.Lerp(neighbour, 0.32f);
            spawnPosition += position.Rotation * start;
            recorder.Set(copyEntity, PhysicsHelpers.CreatePhysicsForMicrobe(true));
            recorder.Add(copyEntity, new AttachedToEntity(entity, offset, Quaternion.Identity));
            recorder.Add(copyEntity, new DelayedMicrobeColony(entity, members?.Length ?? 1));
            var initialScale = daughterScale * 0.55f;
            recorder.Set(copyEntity, new SpatialInstance { VisualScale = initialScale, ApplyVisualScale = true });
            recorder.Add(copyEntity, new SpatialAnimation
            {
                InitialPosition = start,
                FinalPosition = offset,
                InitialScale = initialScale,
                FinalScale = daughterScale,
                AnimationTime = 0.7f,
            });
        }
        else
        {
            recorder.Add(copyEntity, new CellDivisionCollisionDisabler
            {
                IgnoredCollisionWith = entity,
            });
        }

        // Since the daughter spawns right next to the cell, it should face the same way to avoid colliding.
        // This probably wastes a bit of memory but should be fine to overwrite the WorldPosition component like
        // this.
        recorder.Set(copyEntity, new WorldPosition(spawnPosition, position.Rotation));

        // TODO: should this also set an initial look direction that is the same?

        // Make it despawn like normal
        spawnerToRegisterWith.NotifyExternalEntitySpawned(copyEntity, recorder,
            Constants.MICROBE_DESPAWN_RADIUS_SQUARED, weight);

        var originalCompounds = entity.Get<CompoundStorage>().Compounds;

        // Must copy the useful compounds, otherwise the bag will reject all of the compounds
        copyEntityCompounds.CopyUsefulFrom(originalCompounds);

        // Divide the internal and surface deposits outside the exchangeable compound dictionary.
        originalCompounds.ElementalSulfurAttomoles *= 0.5;
        copyEntityCompounds.ElementalSulfurAttomoles = originalCompounds.ElementalSulfurAttomoles;
        originalCompounds.FerricIronAttomoles *= 0.5;
        copyEntityCompounds.FerricIronAttomoles = originalCompounds.FerricIronAttomoles;

        // If the process system hasn't run yet on the original cell (for example when it was just spawned), nothing
        // is marked useful yet. In that case the compounds are added ignoring usefulness as otherwise the copy would
        // get none of the compounds (and the process system will soon set the useful compounds for the copy).
        bool ignoreUsefulness = !originalCompounds.HasAnyBeenSetUseful();

        var keys = new List<Compound>(originalCompounds.Compounds.Keys);

        bool isPlayerMicrobe = entity.Has<PlayerMarker>();

        // Split the compounds between the two cells.
        foreach (var compound in keys)
        {
            var amount = originalCompounds.GetCompoundAmount(compound);

            if (amount <= 0)
                continue;

            // If the compound is for reproduction, we give player and NPC microbes different amounts.
            if (reproductionCompounds.TryGetValue(compound, out float divideAmount))
            {
                // The amount taken away from the parent cell depends on if it is a player or NPC. Player
                // cells always have 50% of the compounds they divided with taken away.
                float amountToTake = amount * 0.5f;

                if (!isPlayerMicrobe)
                {
                    // NPC parent cells have at least 50% taken away, or more if it would leave them
                    // with more than 90% of the compound it would take to immediately divide again.
                    amountToTake = Math.Max(amountToTake, amount - divideAmount * 0.9f);
                }

                originalCompounds.TakeCompound(compound, amountToTake);

                // Since the child cell is always an NPC they are given either 50% of the compound from the
                // parent, or 90% of the amount required to immediately divide again, whichever is smaller.
                float amountToGive = Math.Min(amount * 0.5f, divideAmount * 0.9f);
                var addedCompound = copyEntityCompounds.AddCompound(compound, amountToGive, ignoreUsefulness);

                if (addedCompound < amountToGive)
                {
                    // TODO: handle the excess compound that didn't fit in the other cell
                }
            }
            else
            {
                // Non-reproductive compounds just always get split evenly to both cells.
                originalCompounds.TakeCompound(compound, amount * 0.5f);

                var amountAdded = copyEntityCompounds.AddCompound(compound, amount * 0.5f, ignoreUsefulness);

                if (amountAdded < amount)
                {
                    // TODO: handle the excess compound that didn't fit in the other cell
                }
            }
        }

        customizeCallback?.Invoke(ref copyEntity, recorder);

        SpawnHelpers.FinalizeEntitySpawn(recorder, worldSimulation);

        if (entity.Has<SoundEffectPlayer>())
        {
            // Play the split sound
            ref var soundEffectPlayer = ref entity.Get<SoundEffectPlayer>();
            soundEffectPlayer.PlaySoundEffect("res://assets/sounds/soundeffects/reproduction.ogg");
        }
    }

    /// <summary>
    ///   Ejects compounds from the microbes behind position (taking direction into account), into the environment
    ///   (but doesn't remove it from the microbe storage, see <see cref="EjectCompound"/>)
    /// </summary>
    /// <remarks>
    ///   <para>
    ///     Note that the compounds ejected are created in this world and not taken from the microbe.
    ///     This is purely for adding the compound to the cloud system at the right position. Other methods need
    ///     to be used to remove the ejected compounds from this microbe.
    ///   </para>
    /// </remarks>
    /// <returns>
    ///   True on success, false if the membrane was not ready yet (this error should be checked for by the caller
    ///   before even calling this method)
    /// </returns>
    public static bool SpawnEjectedCompound(this ref CellProperties cellProperties, ref WorldPosition cellPosition,
        CompoundCloudSystem compoundCloudSystem, Compound compound, float amount, Vector3 direction,
        float displacement = 0)
    {
        var amountToEject = amount * Constants.MICROBE_VENT_COMPOUND_MULTIPLIER;

        if (amountToEject <= MathUtils.EPSILON)
            return true;

        if (cellProperties.CreatedMembrane == null)
        {
            GD.Print($"{nameof(SpawnEjectedCompound)} called before membrane is created, ignoring eject");
            return false;
        }

        compoundCloudSystem.AddCloud(compound, amountToEject,
            cellProperties.CalculateNearbyWorldPosition(ref cellPosition, direction, displacement));

        return true;
    }

    /// <summary>
    ///   Calculates a world position for emitting compounds. Requires membrane to be valid already.
    /// </summary>
    public static Vector3 CalculateNearbyWorldPosition(this ref CellProperties cellProperties,
        ref WorldPosition cellPosition, Vector3 direction, float displacement = 0)
    {
        if (cellProperties.CreatedMembrane == null)
            throw new InvalidOperationException("Membrane not ready yet");

        // OLD CODE kept here in case we want a more accurate membrane position, also this code
        // produces an incorrect world position which needs fixing if this were to be used
        /*
        // The back of the microbe
        var exit = Hex.AxialToCartesian(new Hex(0, 1));
        var membraneCoords = Membrane.GetVectorTowardsNearestPointOfMembrane(exit.x, exit.z);

        // Get the distance to eject the compounds
        var ejectionDistance = Membrane.EncompassingCircleRadius;

        // The membrane radius doesn't take being bacteria into account
        if (CellTypeProperties.IsBacteria)
            ejectionDistance *= 0.5f;

        float angle = 180;

        // Find the direction the microbe is facing
        var yAxis = Transform.Basis.y;
        var microbeAngle = MathF.Atan2(yAxis.x, yAxis.y);
        if (microbeAngle < 0)
        {
            microbeAngle += 2 * MathF.PI;
        }

        microbeAngle = microbeAngle * 180 / MathF.PI;

        // Take the microbe angle into account so we get world relative degrees
        var finalAngle = (angle + microbeAngle) % 360;

        var s = MathF.Sin(finalAngle / 180 * MathF.PI);
        var c = MathF.Cos(finalAngle / 180 * MathF.PI);

        var ejectionDirection = new Vector3(-membraneCoords.X * c + membraneCoords.Z * s, 0,
            membraneCoords.X * s + membraneCoords.Z * c);

        return Position + (ejectionDirection * ejectionDistance);
        */

        // Unlike the commented block of code above, this uses cheap membrane radius to calculate
        // distance for cheaper computations
        var distance = cellProperties.CreatedMembrane.EncompassingCircleRadius;

        // The membrane radius doesn't take being bacteria into account
        if (cellProperties.IsBacteria)
            distance *= Constants.BACTERIA_CELL_SCALE;

        distance += displacement;

        var ejectionDirection = cellPosition.Rotation * direction;

        var result = cellPosition.Position + (ejectionDirection * distance);

        return result;
    }

    /// <summary>
    ///   Calculates the (not normalized) direction from an externally positioned organelle towards the cell middle.
    ///   This determines where on the membrane the organelle is placed, which way it points, and which way it
    ///   applies force (for example, flagella).
    /// </summary>
    /// <remarks>
    ///   <para>
    ///     For organelles at the cell origin, the direction cannot be calculated from the position. In that case the
    ///     editor rotation of the organelle is used so that the organelle points the same way in the game as it
    ///     does in the editor. Organelle models (with no rotation) point outwards towards Godot forward (negative
    ///     Z), so the direction to the middle is the rotated backwards direction. That is precalculated in
    ///     <see cref="OriginExternalOrganelleDirections"/> to avoid floating point inaccuracies.
    ///   </para>
    /// </remarks>
    /// <param name="hexPosition">Organelle position in the cell layout</param>
    /// <param name="orientation">Organelle rotation in the editor</param>
    /// <returns>Direction towards the cell middle, never zero</returns>
    public static Vector3 CalculateExternalOrganelleDirectionToMiddle(Hex hexPosition, int orientation)
    {
        Vector3 middle = Hex.AxialToCartesian(new Hex(0, 0));
        var delta = middle - Hex.AxialToCartesian(hexPosition);

        if (delta == Vector3.Zero)
        {
            // Lookup table is used instead of rotating a vector to get exact axis-aligned directions
            return OriginExternalOrganelleDirections[
                orientation.PositiveModulo(OriginExternalOrganelleDirections.Length)];
        }

        return delta;
    }

    /// <summary>
    ///   Calculates the rotation of an externally positioned organelle
    /// </summary>
    /// <param name="directionToMiddle">
    ///   Direction towards the cell middle, see <see cref="CalculateExternalOrganelleDirectionToMiddle"/>
    /// </param>
    public static Quaternion CalculateExternalOrganelleRotation(Vector3 directionToMiddle)
    {
        return MathUtils.CreateRotationForExternal(GetExternalOrganelleAngle(directionToMiddle));
    }

    public static Vector3 CalculateExternalOrganellePosition(this ref CellProperties cellProperties,
        Hex hexPosition, int orientation, out Quaternion rotation)
    {
        var membrane = cellProperties.CreatedMembrane;
        if (membrane == null)
        {
            throw new InvalidOperationException("Membrane is missing for cell properties, can't get external position");
        }

        var relativeOrganellePosition = CalculateExternalOrganelleDirectionToMiddle(hexPosition, orientation);

        Vector3 middle = Hex.AxialToCartesian(new Hex(0, 0));
        Vector3 exit = middle - relativeOrganellePosition;
        var membraneCoords = membrane.GetVectorTowardsNearestPointOfMembrane(exit.X, exit.Z);

        rotation = CalculateExternalOrganelleRotation(relativeOrganellePosition);

        return membraneCoords;
    }

    /// <summary>
    ///   Applies settings from the cell properties (of a species) again to a spawned entity (and resets
    ///   reproduction progress). This is needed if species properties need to be applied to an already spawned
    ///   cell (for example, the player).
    /// </summary>
    /// <remarks>
    ///   <para>
    ///     This is basically the new version of ApplySpecies. This must be kept up to date in regards to the
    ///     spawn microbe method.
    ///   </para>
    /// </remarks>
    /// <param name="cellProperties">The cell to apply new settings to</param>
    /// <param name="environmentalEffects">Effects on the cell from the environment</param>
    /// <param name="entity">Entity of the cell, needed to apply new state to other components</param>
    /// <param name="newDefinition">The new properties to apply</param>
    /// <param name="baseReproductionCostFrom">
    ///   Where to get base reproduction cost from. Other species properties are not used
    ///   (<see cref="newDefinition"/> applies instead). Note if species object instance changes from what it
    ///   was before, the code calling this method must do that adjustment manually.
    /// </param>
    /// <param name="totalSpecializationBonus">
    ///   The specialization bonus the cell should use, including any adjacency effects.
    /// </param>
    /// <param name="worldSimulation">
    ///   Needed when resetting multicellular growth as that needs to delete colony cells
    /// </param>
    /// <param name="workMemory1">Temporary memory used for organelle copying</param>
    /// <param name="workMemory2">More temporary memory</param>
    public static void ReApplyCellTypeProperties(this ref CellProperties cellProperties,
        ref readonly MicrobeEnvironmentalEffects environmentalEffects, in Entity entity,
        ICellDefinition newDefinition, Species baseReproductionCostFrom, float totalSpecializationBonus,
        IWorldSimulation worldSimulation, List<Hex> workMemory1, List<Hex> workMemory2)
    {
        // Copy new cell type properties
        cellProperties.MembraneType = newDefinition.MembraneType;
        cellProperties.IsBacteria = newDefinition.IsBacteria;
        cellProperties.Morphology = (newDefinition as MicrobeSpecies)?.Morphology ?? default;
        if (newDefinition is MicrobeSpecies microbe && entity.Has<CompoundAbsorber>())
        {
            entity.Get<CompoundAbsorber>().AbsorptionRate = newDefinition.MembraneType.ResourceAbsorptionFactor *
                microbe.Physiology.UptakeFactor;
        }

        // The clade may have gained or lost a colonial form since this cell was born.
        if (cellProperties.AppearanceSample != 0)
        {
            cellProperties.AppearanceSample = newDefinition is MicrobeSpecies resident && !entity.Has<PlayerMarker>() ?
                WithCurrentForm(cellProperties.AppearanceSample, resident) : 0;
        }

        cellProperties.Colour = VariedColour(newDefinition.Colour, cellProperties.AppearanceSample);
        cellProperties.MembraneRigidity = newDefinition.MembraneRigidity;

        if (entity.Has<ReadableName>())
        {
            // Sets name; uses baseReproductionCostFrom as it is Species
            entity.Get<ReadableName>().Name = new LocalizedString(baseReproductionCostFrom.FormattedName);
        }

        // Update the enzyme required for digestion
        entity.Get<Engulfable>().RequisiteEnzymeToDigest =
            SimulationParameters.Instance.GetEnzyme(cellProperties.MembraneType.DissolverEnzyme);

        ref var spatial = ref entity.Get<SpatialInstance>();

        spatial.VisualScale = cellProperties.GetVisualScale();
        spatial.ApplyVisualScale = true;

        ref var organelleContainer = ref entity.Get<OrganelleContainer>();

        // Reset Specialization factor to the one in new species' data
        ref var specialization = ref entity.Get<SpecializationFactor>();
        specialization.TotalSpecializationBonus = totalSpecializationBonus;

        // Reset all the duplicate organelles / reproduction progress of the entity
        // This also resets multicellular creature's reproduction progress
        organelleContainer.ResetOrganelleLayout(ref entity.Get<CompoundStorage>(), ref entity.Get<BioProcesses>(),
            ref specialization, in environmentalEffects, entity, newDefinition, baseReproductionCostFrom,
            worldSimulation, workMemory1, workMemory2);

        // Reset runtime colour
        if (entity.Has<ColourAnimation>())
        {
            ref var colourAnimation = ref entity.Get<ColourAnimation>();
            colourAnimation.DefaultColour = Membrane.MembraneTintFromSpeciesColour(cellProperties.Colour);

            colourAnimation.UpdateAnimationForNewDefaultColour();
        }

        // Reset multicellular cost if this is multicellular
        if (baseReproductionCostFrom is MulticellularSpecies multicellularSpecies &&
            entity.Has<MulticellularGrowth>())
        {
            ref var growth = ref entity.Get<MulticellularGrowth>();

            growth.CalculateTotalBodyPlanCompounds(multicellularSpecies);
        }
    }

    public static void ApplyMembraneWigglyness(this ref CellProperties cellProperties, Membrane targetMembrane)
    {
        targetMembrane.WigglyNess = cellProperties.MembraneType.BaseWigglyness -
            cellProperties.MembraneRigidity / cellProperties.MembraneType.BaseWigglyness * 0.2f;

        targetMembrane.MovementWigglyNess = cellProperties.MembraneType.MovementWigglyness -
            cellProperties.MembraneRigidity / cellProperties.MembraneType.BaseWigglyness * 0.2f;
    }

    public static float CalculateSurfaceAreaToVolume(this ref CellProperties cellProperties, int hexCount)
    {
        if (cellProperties.IsBacteria)
        {
            var shape = cellProperties.Morphology;
            return shape.SurfaceArea / shape.Volume;
        }

        return cellProperties.UnadjustedRadius / hexCount;
    }

    internal static Color VariedColour(Color colour, uint sample)
    {
        // Half the visible variants also shift hue. Preserve saturation, brightness and transparency.
        if ((sample & 0x01000000) == 0)
            return colour;

        colour.ToHsv(out float hue, out float saturation, out float brightness);
        hue += SignedOffset(sample >> 24, 3, 12) / 360;
        return Color.FromHsv(hue - MathF.Floor(hue), saturation, brightness, colour.A);
    }

    private static uint WithCurrentForm(uint sample, MicrobeSpecies species)
    {
        // Keep the upper three bytes for size, shape and hue.
        // Use a nonzero low byte even for the smallest offsets, with bit zero denoting a colonial form.
        uint form = species is { IsBacteria: true, ColonySize: > 1 } ? 1u : 2u;
        return (sample & 0xFFFFFF00) | form;
    }

    private static float SignedOffset(uint bits, float minimum, float maximum)
    {
        float amount = minimum + (maximum - minimum) * (bits & 127) / 127;
        return (bits & 128) == 0 ? amount : -amount;
    }

    /// <summary>
    ///   Gets the angle of rotation of an externally placed organelle
    /// </summary>
    /// <param name="delta">The difference between the cell middle and the external organelle position</param>
    private static float GetExternalOrganelleAngle(Vector3 delta)
    {
        float angle = MathF.Atan2(-delta.Z, delta.X);
        if (angle < 0)
        {
            angle += 2 * MathF.PI;
        }

        angle = (angle * 180 / MathF.PI - 90) % 360;
        return angle;
    }
}
