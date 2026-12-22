namespace Systems;

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using Arch.Core;
using Arch.Core.Extensions;
using Arch.System;
using Components;
using Godot;
using World = Arch.Core.World;

/// <summary>
///   Handles solitary reproduction and one division cycle per wild bacterial colony.
///   <see cref="AttachedToEntity"/> excludes engulfed cells and non-leader members.
/// </summary>
/// <remarks>
///   <para>
///     This just needs an exclusive property for this system that is stored in <see cref="MicrobeStatus"/> so
///     this is marked just as reading that component as it won't conflict with other write operations.
///   </para>
///   <para>
///     This needs to run on the main thread as this updates the scale of organelles as they grow (Godot scale is
///     used directly)
///   </para>
/// </remarks>
[WritesToComponent(typeof(Engulfable))]
[WritesToComponent(typeof(Engulfer))]
[WritesToComponent(typeof(TemporaryEndosymbiontInfo))]
[WritesToComponent(typeof(CellProperties))]
[WritesToComponent(typeof(SpecializationFactor))]
[WritesToComponent(typeof(ReadableName))]
[WritesToComponent(typeof(SpatialInstance))]
[WritesToComponent(typeof(ColourAnimation))]
[ReadsComponent(typeof(MicrobeStatus))]
[ReadsComponent(typeof(MicrobeEventCallbacks))]
[WritesToComponent(typeof(MicrobeColony))]
[WritesToComponent(typeof(Physics))]
[WritesToComponent(typeof(MicrobeAI))]
[ReadsComponent(typeof(AttachedToEntity))]
[ReadsComponent(typeof(DelayedMicrobeColony))]
[ReadsComponent(typeof(WorldPosition))]
[ReadsComponent(typeof(SoundEffectPlayer))]
[WritesToComponent(typeof(MicrobeControl))]
[WritesToComponent(typeof(MicrobeEnvironmentalEffects))]
[WritesToComponent(typeof(CompoundAbsorber))]
[ReadsComponent(typeof(MicrobeSex))]
[RunsAfter(typeof(OsmoregulationAndHealingSystem))]
[RunsAfter(typeof(ProcessSystem))]
[RuntimeCost(10)]
[RunsOnMainThread]
public partial class MicrobeReproductionSystem : BaseSystem<World, float>
{
    private readonly IWorldSimulation worldSimulation;
    private readonly IMicrobeSpawnEnvironment spawnEnvironment;
    private readonly ISpawnSystem spawnSystem;

    private readonly ConcurrentStack<PlacedOrganelle> organellesNeedingScaleUpdate = new();

    private readonly ThreadLocal<List<PlacedOrganelle>> organellesToSplit = new(() => new List<PlacedOrganelle>());
    private readonly ThreadLocal<List<Compound>> compoundWorkData = new(() => new List<Compound>());
    private readonly ThreadLocal<List<Hex>> hexWorkData = new(() => new List<Hex>());
    private readonly ThreadLocal<List<Hex>> hexWorkData2 = new(() => new List<Hex>());
    private readonly ThreadLocal<HashSet<Hex>> hexWorkData3 = new(() => new HashSet<Hex>());

    private GameWorld? gameWorld;
    private IDifficulty? difficulty;

    private float reproductionDelta;

    public MicrobeReproductionSystem(IWorldSimulation worldSimulation, IMicrobeSpawnEnvironment spawnEnvironment,
        ISpawnSystem spawnSystem, World world) :
        base(world)
    {
        this.worldSimulation = worldSimulation;
        this.spawnEnvironment = spawnEnvironment;
        this.spawnSystem = spawnSystem;
    }

    public static (float RemainingAllowedCompoundUse, float RemainingFreeCompounds)
        CalculateFreeCompoundsAndLimits(WorldGenerationSettings worldSettings, float bodySize, bool isMulticellular,
            int cellCount, float delta)
    {
        // TODO: make the current patch affect this?
        float remainingFreeCompounds = Constants.MICROBE_REPRODUCTION_FREE_COMPOUNDS *
            (bodySize * Constants.MICROBE_REPRODUCTION_FREE_RATE_FROM_HEX + 1.0f) * delta;

        if (isMulticellular)
        {
            var baseAmount = remainingFreeCompounds;

            remainingFreeCompounds *= Constants.MULTICELLULAR_REPRODUCTION_COMPOUND_MULTIPLIER;

            // Give more free compounds for multicellular colonies
            remainingFreeCompounds += baseAmount * (cellCount - 1) *
                Constants.MULTICELLULAR_REPRODUCTION_COMPOUND_FROM_EACH_EXTRA_CELL;
        }

        float remainingAllowedCompoundUse = float.MaxValue;

        if (worldSettings.LimitReproductionCompoundUseSpeed)
        {
            remainingAllowedCompoundUse = remainingFreeCompounds * Constants.MICROBE_REPRODUCTION_MAX_COMPOUND_USE;
        }

        // Somehow this code was forgotten but *now* properly allow multicellular species to grow at a more intended
        // speed
        if (isMulticellular)
            remainingAllowedCompoundUse *= Constants.MULTICELLULAR_REPRODUCTION_COMPOUND_MAX_USE_MULTIPLIER;

        return (remainingAllowedCompoundUse, remainingFreeCompounds);
    }

    public void SetWorld(GameWorld world)
    {
        gameWorld = world;
        difficulty = world.WorldSettings.Difficulty;
    }

    public override void BeforeUpdate(in float delta)
    {
        if (gameWorld == null || difficulty == null)
            throw new InvalidOperationException("GameWorld not set");

        reproductionDelta = delta;

        // TODO: rate limit how often the reproduction update is allowed to run?
        // // Limit how often the reproduction logic is run
        // if (lastCheckedReproduction < Constants.MICROBE_REPRODUCTION_PROGRESS_INTERVAL)
        //     return;

        while (organellesNeedingScaleUpdate.TryPop(out _))
        {
            GD.PrintErr("Organelles needing scale list is not empty like it should before a system run");
        }
    }

    public override void AfterUpdate(in float delta)
    {
        bool printedError = false;

        // Apply scales
        while (organellesNeedingScaleUpdate.TryPop(out var organelle))
        {
            // The flagellar system stays in membrane coordinates throughout growth.
            if (organelle.OrganelleGraphics == null || organelle.OrganelleGraphics is BacterialFlagellum)
                continue;

            // The parent node of the organelle graphics is what needs to be scaled
            // TODO: check if it would be better to just store this node directly in the PlacedOrganelle to not
            // re-read it like this
            var nodeToScale = organelle.OrganelleGraphics.GetParentSpatialWorking();

            // This should no longer happen with the working spatial fetch, but just for safety this is kept
            if (nodeToScale == null)
            {
                if (!printedError)
                {
                    GD.PrintErr("Organelle is missing Spatial parent, cannot apply scale change");
                    printedError = true;
                }

                continue;
            }

            if (!organelle.Definition.PositionedExternally)
            {
                nodeToScale.Transform = organelle.CalculateVisualsTransform();
            }
            else
            {
                nodeToScale.Transform = organelle.CalculateVisualsTransformExternalCached();
            }
        }
    }

    public sealed override void Dispose()
    {
        Dispose(true);
        base.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    ///   Processes the base cost of reproduction (i.e. non-organelle or placed cell related cost). This is
    ///   internal to allow <see cref="MulticellularGrowthSystem"/> to access this. This requires a working list
    ///   memory to avoid memory allocations each call (<see cref="tempStorageForProcessing"/>).
    /// </summary>
    /// <returns>True when this stage of reproduction is done</returns>
    internal static bool ProcessBaseReproductionCost(Dictionary<Compound, float>? requiredCompoundsForBaseReproduction,
        CompoundBag compounds, ref float remainingAllowedCompoundUse,
        ref float remainingFreeCompounds, bool consumeInReverseOrder,
        List<Compound> tempStorageForProcessing, Dictionary<Compound, float>? trackCompoundUse = null)
    {
        // If no info created yet, we don't know if we are done
        if (requiredCompoundsForBaseReproduction == null)
            return false;

        if (remainingAllowedCompoundUse <= 0)
        {
            return false;
        }

        tempStorageForProcessing.Clear();

        // Prepare the compound types to process
        foreach (var entry in requiredCompoundsForBaseReproduction)
        {
            if (entry.Value > 0)
            {
                tempStorageForProcessing.Add(entry.Key);
            }
        }

        bool reproductionStageComplete = true;

        int count = tempStorageForProcessing.Count;

        if (count > 0)
        {
            if (consumeInReverseOrder)
            {
                for (int i = count - 1; i >= 0; --i)
                {
                    ProcessBaseReproductionForCompoundType(tempStorageForProcessing[i],
                        requiredCompoundsForBaseReproduction, compounds, ref remainingAllowedCompoundUse,
                        ref remainingFreeCompounds, trackCompoundUse, ref reproductionStageComplete);
                }
            }
            else
            {
                for (int i = 0; i < count; ++i)
                {
                    ProcessBaseReproductionForCompoundType(tempStorageForProcessing[i],
                        requiredCompoundsForBaseReproduction, compounds, ref remainingAllowedCompoundUse,
                        ref remainingFreeCompounds, trackCompoundUse, ref reproductionStageComplete);
                }
            }
        }

        return reproductionStageComplete;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ProcessBaseReproductionForCompoundType(Compound compound,
        Dictionary<Compound, float> requiredCompoundsForBaseReproduction,
        CompoundBag compounds, ref float remainingAllowedCompoundUse, ref float remainingFreeCompounds,
        Dictionary<Compound, float>? trackCompoundUse, ref bool reproductionStageComplete)
    {
        var amountNeeded = requiredCompoundsForBaseReproduction[compound];

        // TODO: the following is very similar code to PlacedOrganelle.GrowOrganelle
        float usedAmount = 0;

        float allowedUseAmount = Math.Min(amountNeeded, remainingAllowedCompoundUse);

        if (remainingFreeCompounds > 0)
        {
            var usedFreeCompounds = Math.Min(allowedUseAmount, remainingFreeCompounds);
            usedAmount += usedFreeCompounds;
            allowedUseAmount -= usedFreeCompounds;
            remainingFreeCompounds -= usedFreeCompounds;
        }

        // For consistency, we apply the ORGANELLE_GROW_STORAGE_MUST_HAVE_AT_LEAST constant here like for
        // organelle growth
        var amountAvailable =
            compounds.GetCompoundAmount(compound) - Constants.ORGANELLE_GROW_STORAGE_MUST_HAVE_AT_LEAST;

        if (amountAvailable > MathUtils.EPSILON)
        {
            // We can take some
            var amountToTake = MathF.Min(allowedUseAmount, amountAvailable);

            usedAmount += compounds.TakeCompound(compound, amountToTake, "REPRODUCTION");
        }

        if (usedAmount < MathUtils.EPSILON)
        {
            reproductionStageComplete = false;
            return;
        }

        remainingAllowedCompoundUse -= usedAmount;

        if (trackCompoundUse != null)
        {
            trackCompoundUse.TryGetValue(compound, out var trackedAlreadyUsed);
            trackCompoundUse[compound] = trackedAlreadyUsed + usedAmount;
        }

        var left = amountNeeded - usedAmount;

        if (left < 0.0001f)
        {
            // We don't remove these values even when empty as we rely on detecting this being empty for earlier
            // save compatibility, so we just leave 0 values in requiredCompoundsForBaseReproduction
            left = 0;
        }
        else
        {
            // Still something left
            reproductionStageComplete = false;
        }

        requiredCompoundsForBaseReproduction[compound] = left;
    }

    [Query(Parallel = true)]
    [All<CellProperties, MicrobeSpeciesMember, BioProcesses, WorldPosition, MicrobeEnvironmentalEffects, Engulfable,
        Engulfer>]
    [None<AttachedToEntity, MulticellularSpeciesMember, GameteCell>]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Update(ref OrganelleContainer organelles, ref MicrobeControl microbeControl, ref Health health,
        ref CompoundStorage compoundStorage, ref MicrobeStatus status, ref ReproductionStatus reproductionStatus,
        in Entity entity)
    {
        // Dead cells can't reproduce
        if (health.Dead)
            return;

        if (organelles.AllOrganellesDivided)
        {
            // Ready to reproduce already. Only the player gets here as other cells split and reset automatically
            return;
        }

        // Microbe reproduction is stopped when mucocyst is active
        if (microbeControl.State == MicrobeState.MucocystShield)
            return;

        status.ConsumeReproductionCompoundsReverse = !status.ConsumeReproductionCompoundsReverse;

        // Let patch spawns and newly attached daughters finish their two-step setup first.
        if (entity.Has<DelayedMicrobeColony>() || entity.Get<Engulfable>().PhagocytosisStep != PhagocytosisPhase.None)
            return;

        var definition = entity.Get<MicrobeSpeciesMember>().Species;
        bool colonial = definition is { IsBacteria: true, PlayerSpecies: false, ColonySize: > 1 };
        bool isInColony = entity.Has<MicrobeColony>();

        if (isInColony && colonial)
        {
            ref var colony = ref entity.Get<MicrobeColony>();
            if (colony.ColonyMembers.Length < 2)
                return;

            foreach (var member in colony.ColonyMembers)
            {
                if (!member.IsAliveAndHas<Health>() || member.Get<Health>().Dead ||
                    member.Get<Engulfable>().PhagocytosisStep != PhagocytosisPhase.None)
                {
                    return;
                }
            }

            if (colony.ColonyMembers.Length >= definition.ColonySize)
            {
                // Keep a mature defensive phase. Fission partitions existing cells, so it neither
                // spends a second division's worth of nutrients nor needs a spare entity slot.
                colony.MatureTime += reproductionDelta;
                if (colony.MatureTime >= 12.0f)
                {
                    var commands = worldSimulation.StartRecordingEntityCommands();
                    lock (AttachedToEntityHelpers.EntityAttachRelationshipModifyLock)
                    {
                        colony.SplitBacterialColony(definition, commands);
                    }

                    worldSimulation.FinishRecordingEntityCommands(commands);
                }

                return;
            }
        }
        else if (isInColony)
        {
            var (_, freeCompounds) = CalculateFreeCompoundsAndLimits(gameWorld!.WorldSettings, organelles.BodySize(),
                false, 1, reproductionDelta);

            var species = entity.Get<MicrobeSpeciesMember>().Species;

            // Microbes add their organelle costs directly and need no temporary cell composition.
            Dictionary<Compound, float>? workMemory = null;
            var reproductionCost = species.GetTotalReproductionCost(ref workMemory);
            float sum = 0.0f;

            foreach (var compound in reproductionCost)
            {
                sum += compound.Value;
            }

            foreach (var compound in reproductionCost)
            {
                compoundStorage.Compounds.AddCompound(compound.Key, freeCompounds * (compound.Value / sum));
            }

            return;
        }

        HandleNormalMicrobeReproduction(entity, ref organelles, ref compoundStorage, ref reproductionStatus,
            status.ConsumeReproductionCompoundsReverse, colonial,
            definition.IsBacteria ? definition.Morphology.GrowthFactor : 1);
    }

    /// <summary>
    ///   Handles feeding the organelles in a microbe in order for them to split. After all are split, the microbe
    ///   is ready to reproduce. Multicellular species have their own growth system.
    /// </summary>
    /// <remarks>
    ///   <para>
    ///     AI cells will immediately reproduce when they can. On the player cell the editor is unlocked when
    ///     reproducing is possible.
    ///   </para>
    /// </remarks>
    private void HandleNormalMicrobeReproduction(in Entity entity, ref OrganelleContainer organelles,
        ref CompoundStorage storage, ref ReproductionStatus baseReproduction, bool consumeInReverseOrder,
        bool colonial, float growthFactor)
    {
        // Skip not initialized microbes yet
        if (organelles.Organelles == null)
            return;

        var (remainingAllowedCompoundUse, remainingFreeCompounds) =
            CalculateFreeCompoundsAndLimits(gameWorld!.WorldSettings, organelles.BodySize(), false, 1,
                reproductionDelta * growthFactor);

        var compounds = storage.Compounds;

        // Process base cost first so the player can be their designed cell (without extra organelles) for a while
        var reproductionStageComplete = ProcessBaseReproductionCost(
            baseReproduction.MissingCompoundsForBaseReproduction,
            compounds, ref remainingAllowedCompoundUse, ref remainingFreeCompounds,
            consumeInReverseOrder, compoundWorkData.Value!);

        // For this stage and all others below, reproductionStageComplete tracks whether the previous reproduction
        // stage completed, i.e. whether we should proceed with the next stage
        if (reproductionStageComplete)
        {
            // Organelles that are ready to split

            var organellesToAdd = organellesToSplit.Value!;

            // Grow all the organelles, except the unique organelles which are given compounds last
            // Manual loops are used here as profiling showed the reproduction system enumerator allocations caused
            // quite a lot of memory allocations during gameplay
            var organelleCount = organelles.Organelles.Count;
            for (int i = 0; i < organelleCount; ++i)
            {
                var organelle = organelles.Organelles[i];

                // Check if already done
                if (organelle.WasSplit)
                    continue;

                // If we ran out of allowed compound use, stop early
                if (remainingAllowedCompoundUse <= 0)
                {
                    reproductionStageComplete = false;
                    break;
                }

                // We are in the G1 phase of the cell cycle, duplicate all organelles.

                // Except the unique organelles
                if (organelle.Definition.Unique)
                    continue;

                // Give it some compounds to make it larger.
                bool grown = organelle.GrowOrganelle(compounds, ref remainingAllowedCompoundUse,
                    ref remainingFreeCompounds, consumeInReverseOrder);

                if (organelle.GrowthValue >= 1.0f)
                {
                    // A bacterial daughter receives its machinery directly. Installing another system
                    // in the mother would double flux and distort the colony's collision geometry.
                    if (colonial || organelle.BacterialGeometry != null)
                    {
                        organelle.WasSplit = true;
                    }
                    else
                    {
                        organellesToAdd.Add(organelle);
                    }
                }
                else
                {
                    // Needs more stuff
                    reproductionStageComplete = false;

                    // When not splitting, just the scale needs to be potentially updated
                    if (grown)
                    {
                        organellesNeedingScaleUpdate.Push(organelle);
                    }
                }

                // TODO: can we quit this loop early if we still would have dozens of organelles to check but
                // don't have any compounds left to give them (that are probably useful)?
            }

            // Splitting the queued organelles.
            if (organellesToAdd.Count > 0)
            {
                SplitQueuedOrganelles(organellesToAdd, entity, ref organelles, ref storage);
                organellesToAdd.Clear();
            }
        }

        if (reproductionStageComplete)
        {
            var organelleCount = organelles.Organelles!.Count;
            for (int i = 0; i < organelleCount; ++i)
            {
                var organelle = organelles.Organelles[i];

                // In the second phase all unique organelles are given compounds.
                // It used to be that only the nucleus was given compounds here.
                if (!organelle.Definition.Unique)
                    continue;

                // If we ran out of allowed compound use, stop early
                if (remainingAllowedCompoundUse <= 0)
                {
                    reproductionStageComplete = false;
                    break;
                }

                // Unique organelles don't split, so we use the growth value to know when something is fully grown
                if (organelle.GrowthValue < 1.0f)
                {
                    if (organelle.GrowOrganelle(compounds, ref remainingAllowedCompoundUse,
                            ref remainingFreeCompounds, consumeInReverseOrder))
                    {
                        organellesNeedingScaleUpdate.Push(organelle);
                    }

                    // Nucleus (or another unique organelle) needs more compounds
                    reproductionStageComplete = false;
                }
            }
        }

        if (reproductionStageComplete)
        {
            // All organelles and base reproduction cost is now fulfilled, we are fully ready to reproduce
            organelles.AllOrganellesDivided = true;

            // For NPC cells this immediately splits them and the allOrganellesDivided flag is reset
            ReadyToReproduce(entity, ref organelles);
        }
    }

    private void SplitQueuedOrganelles(List<PlacedOrganelle> organellesToAdd,
        Entity entity, ref OrganelleContainer organelles, ref CompoundStorage storage)
    {
        foreach (var organelle in organellesToAdd)
        {
            // Mark this organelle as done and return to its normal size.
            organelle.ResetGrowth();
            organellesNeedingScaleUpdate.Push(organelle);

            // This doesn't need to update individual scales as a full organelles change is queued below for
            // a different system to handle

            organelle.WasSplit = true;

            // Create a second organelle.
            var organelle2 = SplitOrganelle(organelles.Organelles!, organelle);
            organelle2.WasSplit = true;
            organelle2.IsDuplicate = true;
            organelle2.SisterOrganelle = organelle;

            // These are fetched here as most of the time only one organelle will divide per step, so it doesn't
            // help to complicate things by trying to fetch these before the loop
            ref var cell = ref entity.Get<CellProperties>();
            ref var specialization = ref entity.Get<SpecializationFactor>();
            ref var processes = ref entity.Get<BioProcesses>();
            var budget = organelles.OnOrganellesChanged(ref storage, ref processes,
                ref entity.Get<Engulfer>(), ref entity.Get<Engulfable>(), ref cell, ref specialization);

            if (cell.IsBacteria)
            {
                // Recompute from baseline so that successive splits never compound the penalty.
                var species = entity.Get<MicrobeSpeciesMember>().Species;
                entity.Get<MicrobeEnvironmentalEffects>().ApplyEffects(spawnEnvironment.GetSpeciesTolerances(species),
                    specialization.TotalSpecializationBonus * budget.MetabolismFactor, ref processes);
                if (entity.Has<CompoundAbsorber>())
                {
                    entity.Get<CompoundAbsorber>().AbsorptionRate =
                        cell.MembraneType.ResourceAbsorptionFactor * budget.UptakeFactor;
                }
            }

            if (entity.Has<MicrobeEventCallbacks>())
            {
                ref var callbacks = ref entity.Get<MicrobeEventCallbacks>();

                callbacks.OnOrganelleDuplicated?.Invoke(entity, organelle2);
            }
        }
    }

    private PlacedOrganelle SplitOrganelle(OrganelleLayout<PlacedOrganelle> organelles, PlacedOrganelle organelle)
    {
        // The position used here will be overridden with the right value when we manage to find a place
        // for this organelle
        var newOrganelle = new PlacedOrganelle(organelle.Definition, new Hex(0, 0), 0, organelle.ModifiableUpgrades);

        var startPosition = organelle.Position;

        var workData1 = hexWorkData.Value!;
        var workData2 = hexWorkData2.Value!;
        var workData3 = hexWorkData3.Value!;

        organelles.FindAndPlaceAtValidPosition(newOrganelle, startPosition.Q, startPosition.R, workData1,
            workData2, workData3);

        return newOrganelle;
    }

    /// <summary>
    ///   Called when a microbe is ready to reproduce. Divides this microbe (if this isn't the player).
    /// </summary>
    private void ReadyToReproduce(in Entity entity, ref OrganelleContainer organelles)
    {
        Action<Entity, bool>? reproductionCallback;
        if (entity.Has<MicrobeEventCallbacks>())
        {
            ref var callbacks = ref entity.Get<MicrobeEventCallbacks>();
            reproductionCallback = callbacks.OnReproductionStatus;
        }
        else
        {
            reproductionCallback = null;
        }

        // Entities with a reproduction callback don't divide automatically
        if (reproductionCallback != null)
        {
            // The player doesn't split automatically
            organelles.AllOrganellesDivided = true;

            reproductionCallback.Invoke(entity, true);
        }
        else
        {
            // Skip reproducing if we go too much over the entity limit
            if (!spawnSystem.IsUnderEntityLimitForReproducing())
            {
                // Set this to false so that we re-check in a few frames if we can reproduce then
                organelles.AllOrganellesDivided = false;
                return;
            }

            var species = entity.Get<MicrobeSpeciesMember>().Species;

            if (!species.PlayerSpecies)
            {
                gameWorld!.AlterSpeciesPopulationInCurrentPatch(species,
                    Constants.CREATURE_REPRODUCE_DENSITY_FRACTION, Localization.Translate("REPRODUCED"));
            }
            else if (!entity.Has<PlayerMarker>())
            {
                // Member of the player species reproduced that wasn't the player

                if (difficulty is { PlayerSpeciesAIPopulationStrength: > 0 })
                {
                    gameWorld!.AlterSpeciesPopulationInCurrentPatch(species,
                        Constants.CREATURE_REPRODUCE_DENSITY_FRACTION *
                            difficulty.PlayerSpeciesAIPopulationStrength, Localization.Translate("REPRODUCED"));
                }
            }

            ref var cellProperties = ref entity.Get<CellProperties>();

            var workData1 = hexWorkData.Value!;
            var workData2 = hexWorkData2.Value!;

            ref var environmentalEffects = ref entity.Get<MicrobeEnvironmentalEffects>();
            if (species.IsBacteria || cellProperties.IsBacteria)
            {
                environmentalEffects.ApplyEffects(spawnEnvironment.GetSpeciesTolerances(species),
                    species.CellTypeSpecializationBonus * species.Physiology.MetabolismFactor,
                    ref entity.Get<BioProcesses>());
            }

            // Auto-evo mutates species objects in place, so existing entities may still have cached properties from
            // the old definition. Reapply the full definition before spawning the daughter cell.
            cellProperties.ReApplyCellTypeProperties(ref environmentalEffects, entity, species, species,
                species.CellTypeSpecializationBonus, worldSimulation, workData1, workData2);

            cellProperties.Divide(ref organelles, entity, species, worldSimulation, spawnEnvironment,
                spawnSystem, null);
        }
    }

    private void Dispose(bool disposing)
    {
        if (disposing)
        {
            organellesToSplit.Dispose();
            compoundWorkData.Dispose();
            hexWorkData.Dispose();
            hexWorkData2.Dispose();
            hexWorkData3.Dispose();
        }
    }
}
