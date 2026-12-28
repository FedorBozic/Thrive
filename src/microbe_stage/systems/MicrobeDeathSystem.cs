namespace Systems;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Arch.Buffer;
using Arch.Core;
using Arch.Core.Extensions;
using Arch.System;
using Components;
using Godot;
using World = Arch.Core.World;

/// <summary>
///   Handles microbes dying when they run out of health and also updates the membrane visuals to indicate how
///   close to death a microbe is
/// </summary>
/// <remarks>
///   <para>
///     Currently, the use of <see cref="ManualPhysicsControl"/> to stop movement when dying is commented out. If
///     eventually that is removed, that component should also be removed from the With attribute list below.
///   </para>
///   <para>
///     As death is pretty rare, this doesn't really show up in profiling, but just to guard against potential lag
///     spikes, this is marked with a bit of a runtime cost.
///   </para>
/// </remarks>
[WritesToComponent(typeof(OrganelleContainer))]
[WritesToComponent(typeof(MicrobeShaderParameters))]
[ReadsComponent(typeof(Engulfable))]
[ReadsComponent(typeof(SpeciesMember))]
[ReadsComponent(typeof(WorldPosition))]
[ReadsComponent(typeof(MicrobeEventCallbacks))]
[WritesToComponent(typeof(CompoundAbsorber))]
[WritesToComponent(typeof(CompoundStorage))]
[ReadsComponent(typeof(Engulfer))]
[WritesToComponent(typeof(MulticellularGrowth))]
[WritesToComponent(typeof(Health))]
[WritesToComponent(typeof(MicrobeColony))]
[RunsAfter(typeof(OsmoregulationAndHealingSystem))]
[RunsAfter(typeof(MicrobeEmissionSystem))]
[RunsAfter(typeof(ColonyStatsUpdateSystem))]
[RunsAfter(typeof(EngulfingSystem))]
[RunsBefore(typeof(FadeOutActionSystem))]
[RuntimeCost(1)]
public partial class MicrobeDeathSystem : BaseSystem<World, float>
{
    private readonly IWorldSimulation worldSimulation;
    private readonly ISpawnSystem spawnSystem;

    private readonly Random random = new();

    private GameWorld? gameWorld;

    public MicrobeDeathSystem(IWorldSimulation worldSimulation, ISpawnSystem spawnSystem, World world) : base(world)
    {
        this.worldSimulation = worldSimulation;
        this.spawnSystem = spawnSystem;
    }

    /// <summary>
    ///   Delegate called to customize things spawned by <see cref="MicrobeDeathSystem.SpawnCorpseChunks"/>.
    ///   The return value defines the initial velocity to set. Modifying the position parameter allows
    ///   controlling the spawn location.
    /// </summary>
    public delegate Vector3 CustomizeSpawnedChunk(ref Vector3 position);

    /// <summary>
    ///   Uses relative bacterial volume or the size of a nucleated cell's physical layout.
    /// </summary>
    public static int CalculateCorpseChunkCount(float bodySize)
    {
        var chunksToSpawn = Math.Max(Constants.CORPSE_CHUNK_MINIMUM,
            (int)(bodySize / Constants.CORPSE_CHUNK_DIVISOR));

        // Make the second chunk spawn early to show that deaths result in multiple chunks
        if (bodySize >= 5 && chunksToSpawn < 2)
            chunksToSpawn = 2;

        return Math.Min(chunksToSpawn, Constants.CORPSE_CHUNK_AMOUNT_CAP);
    }

    public static void SpawnCorpseChunks(ref OrganelleContainer organelleContainer, CompoundBag compounds,
        ISpawnSystem spawnSystem, IWorldSimulation worldSimulation, CommandBuffer recorder,
        Vector3 basePosition, Random random, CustomizeSpawnedChunk? customizeCallback, bool isBacteria,
        Membrane? membrane = null, float ruptureLocation = 0, Dictionary<Compound, float>? remainingStructure = null)
    {
        if (organelleContainer.Organelles == null)
            throw new InvalidOperationException("Organelles can't be null when determining chunks to drop");

        float baseAmount = organelleContainer.BodySize() * Constants.CORPSE_CHUNK_AMOUNT_MULTIPLIER;
        if (baseAmount <= 0)
        {
            // Would cause a division by zero. Or if negative, negative compound amounts, which would be even more
            // bizarre.
            GD.PrintErr("Microbe has no hex count set on death, won't spawn corpse chunks");
            return;
        }

        // Corpse chunks belong on the gameplay plane (Y=0) rather than at visual offsets (like cavity cells have).
        // So we always set the Y position to 0.
        basePosition.Y = 0;

        // Eject the compounds that were in the microbe
        var compoundsToRelease = new Dictionary<Compound, float>();

        foreach (var type in SimulationParameters.Instance.GetCloudCompounds())
        {
            var amount = compounds.GetCompoundAmount(type.ID) * Constants.COMPOUND_RELEASE_FRACTION;

            compoundsToRelease[type.ID] = amount;
        }

        // A lethally digested cell already has a depleted structural inventory, including glucose.
        if (remainingStructure != null)
        {
            foreach (var (compound, amount) in remainingStructure)
            {
                compoundsToRelease[compound] = compoundsToRelease.GetValueOrDefault(compound) +
                    amount * Constants.COMPOUND_MAKEUP_RELEASE_FRACTION;
            }
        }
        else
        {
            EngulfableHelpers.CalculateDigestibleCompoundsFromOrganelles(organelleContainer.Organelles,
                compoundsToRelease, Constants.COMPOUND_MAKEUP_RELEASE_FRACTION);
        }

        if (!compoundsToRelease.Any(entry => entry.Value > 0 && !float.IsNaN(entry.Value)))
        {
            GD.Print("No compounds found to release on microbe death, skipping chunks");
            return;
        }

        int chunksToSpawn = CalculateCorpseChunkCount(organelleContainer.BodySize());
        int reserved = 0;
        if (membrane?.MembraneData != null && ruptureLocation > 0 && customizeCallback == null)
        {
            var (site, normal) = Membrane.CalculateRupture(membrane.MembraneData, ruptureLocation);
            if (normal != Vector2.Zero)
            {
                var release = new OrganelleRelease { Site = site, Normal = normal, Compounds = compoundsToRelease };
                var mouth = new Vector3(site.X, 0, site.Y);
                foreach (var item in organelleContainer.Organelles)
                {
                    if (!item.Definition.PositionedExternally &&
                        item.Definition.TryGetGraphicsScene(item.Upgrades, out _))
                    {
                        release.Models.Add(item);
                    }
                }

                if (release.Models.Count > 0 || organelleContainer.Wound != null)
                {
                    // Release the nearest models first. Allocate the food once, including any generic fragments.
                    release.Models.Sort((left, right) => Hex.AxialToCartesian(left.Position)
                        .DistanceSquaredTo(mouth).CompareTo(Hex.AxialToCartesian(right.Position)
                            .DistanceSquaredTo(mouth)));
                    reserved = Math.Min(Constants.CORPSE_CHUNK_AMOUNT_CAP, release.Models.Count);
                    release.Models.RemoveRange(reserved, release.Models.Count - reserved);
                    organelleContainer.Release = release;
                    chunksToSpawn = Math.Max(chunksToSpawn, reserved);
                    if (reserved == chunksToSpawn)
                        return;
                }
            }
        }

        // Cytoplasm and dispersed proteins may have no model to launch. Hold even those
        // portions until the initial jet has passed, then divide the remaining food once.
        if (organelleContainer.Wound != null && customizeCallback == null)
        {
            organelleContainer.Release ??= new OrganelleRelease { Compounds = compoundsToRelease };
            return;
        }

        SpawnGenericChunks(ref organelleContainer, spawnSystem, worldSimulation, recorder, basePosition, random,
            customizeCallback, isBacteria, compoundsToRelease, reserved, chunksToSpawn);
    }

    public void SetWorld(GameWorld world)
    {
        gameWorld = world;
    }

    public override void BeforeUpdate(in float delta)
    {
        if (gameWorld == null)
            throw new InvalidOperationException("GameWorld not set");
    }

    private static void SpawnGenericChunks(ref OrganelleContainer organelleContainer, ISpawnSystem spawnSystem,
        IWorldSimulation worldSimulation, CommandBuffer recorder, Vector3 basePosition, Random random,
        CustomizeSpawnedChunk? customizeCallback, bool isBacteria, Dictionary<Compound, float> compoundsToRelease,
        int reserved, int chunksToSpawn)
    {
        // An enumerator to step through all available organelles in a random order when making chunks
        // TODO: fix the closure allocation here
        using var candidates =
            organelleContainer.Organelles!.Organelles.OrderBy(_ => random.Next()).GetEnumerator();

        // The default model for chunks is the cytoplasm model in case there isn't a model left in the species
        if (!SimulationParameters.Instance
                .GetOrganelleType(Constants.DEFAULT_CHUNK_MODEL_NAME)
                .TryGetCorpseChunkGraphics(null, out var defaultChunkScene))
        {
            throw new Exception("No chunk scene set on default organelle type to use");
        }

        // During a rupture the remaining portions use cytoplasm so they don't duplicate an ejected model.
        for (int i = reserved; i < chunksToSpawn; ++i)
        {
            var positionAdded = new Vector3(random.Next(-2.0f, 2.0f), 0,
                random.Next(-2.0f, 2.0f));

            var chunkScale = 1.0f;

            if (isBacteria)
                chunkScale = Constants.BACTERIA_CELL_SCALE;

            var chunkType = CreateCorpseChunk(chunkScale, compoundsToRelease, chunksToSpawn);

            var sceneToUse = new ChunkConfiguration.ChunkScene(defaultChunkScene)
            {
                PlayAnimation = false,
            };

            // Will only loop if there are still organelles available
            while (reserved == 0 && candidates.MoveNext() && candidates.Current != null)
            {
                var organelleDefinition = candidates.Current.Definition;

                if (organelleDefinition.TryGetCorpseChunkGraphics(candidates.Current.Upgrades,
                        out var loaded))
                {
                    sceneToUse.ScenePath = loaded.LoadedScene.ResourcePath;
                    sceneToUse.SceneModelPath = loaded.ModelPath;
                    sceneToUse.SceneAnimationPath = loaded.AnimationPlayerPath;
                }
                else
                {
                    continue;
                }

                // ScenePath is always valid now here, so we just break after the first organelle we were able to
                // use
                break;
            }

            chunkType.Meshes.Add(sceneToUse);

            var position = basePosition + positionAdded;
            Vector3 velocity = Vector3.Zero;

            if (customizeCallback != null)
            {
                velocity = customizeCallback.Invoke(ref position);
            }

            // Finally, spawn a chunk with the settings

            var chunk = SpawnHelpers.SpawnChunkWithoutFinalizing(worldSimulation, recorder, chunkType,
                position, random, true, velocity, corpseOrigin: customizeCallback == null ? basePosition : position);

            RegisterChunk(chunk, spawnSystem, recorder);
        }
    }

    private static ChunkConfiguration CreateCorpseChunk(float chunkScale,
        Dictionary<Compound, float> compoundsToRelease, int portions)
    {
        var chunkType = new ChunkConfiguration
        {
            ChunkScale = chunkScale,
            DespawnMode = ChunkConfiguration.ChunkDespawnMode.Dissolves,
            PhysicsDensity = 1200.0f,
            Radius = chunkScale,
            Size = 3 * chunkScale,

            // Build a visible pool faster than a single starter cell can drain it.
            VentAmount = 1.0f,

            // Add compounds
            Compounds = new Dictionary<Compound, ChunkConfiguration.ChunkCompound>(),

            Name = Localization.Translate("CHUNK_CELL_CORPSE_PART"),
        };

        // They were added in order already, so looping through this other thing is fine
        foreach (var entry in compoundsToRelease)
        {
            var compoundValue = new ChunkConfiguration.ChunkCompound
            {
                Amount = entry.Value / portions,
            };

            chunkType.Compounds[entry.Key] = compoundValue;
        }

        chunkType.Meshes = new List<ChunkConfiguration.ChunkScene>();
        return chunkType;
    }

    private static void RegisterChunk(Entity chunk, ISpawnSystem spawnSystem, CommandBuffer recorder)
    {
        // Add to the spawn system to make these chunks limit the possible number of entities
        spawnSystem.NotifyExternalEntitySpawned(chunk, recorder, Constants.MICROBE_DESPAWN_RADIUS_SQUARED, 1);

        ModLoader.ModInterface.TriggerOnChunkSpawned(chunk, false, recorder);
    }

    [Query]
    [All<OrganelleContainer, MicrobeShaderParameters, Physics, WorldPosition, MicrobeControl, ManualPhysicsControl,
        SoundEffectPlayer, Engulfable, CompoundStorage, SpeciesMember>]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Update([Data] in float delta, ref Health health, ref CellProperties cellProperties, in Entity entity)
    {
        if (health.DeathProcessed)
        {
            ref var organelles = ref entity.Get<OrganelleContainer>();
            if (organelles.Release is { } release &&
                (organelles.Wound != null || release.Spawned < release.Models.Count))
            {
                ReleaseOrganelles(entity, ref cellProperties, release, delta);
            }

            return;
        }

        // Update membrane damaged status
        if (cellProperties.CreatedMembrane != null)
        {
            if (health.MaxHealth <= 0)
            {
                GD.PrintErr("Cell doesn't have max health set");
                cellProperties.CreatedMembrane.HealthFraction = 0;
            }
            else
            {
                cellProperties.CreatedMembrane.HealthFraction = health.CurrentHealth / health.MaxHealth;
            }
        }

        // Then handle death for cells that should die
        if (health.CurrentHealth <= 0 || health.Dead)
        {
            // Ensure the dead flag is always set, as otherwise this will cause "zombies", so that this is always
            // retried if the death processing cannot be done yet
            health.Dead = true;

            if (HandleMicrobeDeath(ref cellProperties, entity))
                health.DeathProcessed = true;
        }
    }

    private void ReleaseOrganelles(in Entity entity, ref CellProperties cell, OrganelleRelease release, float delta)
    {
        // Advance on the simulation clock even off screen or while a saved membrane is being rebuilt.
        float previous = release.Progress;
        release.Progress += delta * Constants.MEMBRANE_DISSOLVE_SPEED;
        CommandBuffer? recorder = null;
        ref var container = ref entity.Get<OrganelleContainer>();
        if (container.Wound is { } wound)
        {
            wound.Feed(entity, release, previous);
            if (release.Progress < OrganelleReleaseHelpers.FirstRelease)
                return;

            container.Wound = null;
            int count = CalculateCorpseChunkCount(container.BodySize());
            if (count > release.Models.Count)
            {
                ref var body = ref entity.Get<WorldPosition>();
                var origin = body.Position + body.Rotation * wound.Impact;
                origin.Y = 0;
                var direction = release.Normal != Vector2.Zero ?
                    new Vector3(release.Normal.X, 0, release.Normal.Y) :
                    wound.Impact.Normalized();
                var jetDirection = body.Rotation * direction;
                var movement = entity.Get<Physics>().Velocity;
                int portion = release.Models.Count;
                recorder = worldSimulation.StartRecordingEntityCommands();
                SpawnGenericChunks(ref container, spawnSystem, worldSimulation, recorder, origin, random, Launch,
                    cell.IsBacteria, release.Compounds, release.Models.Count, count);

                // Fragments without an animated model also leave from the puncture.
                Vector3 Launch(ref Vector3 location)
                {
                    location = origin;
                    var impulse = OrganelleReleaseHelpers.Launch(new Vector2(jetDirection.X, jetDirection.Z),
                        new Vector2(movement.X, movement.Z), OrganelleReleaseHelpers.Phase(portion++));
                    return new Vector3(impulse.X, 0, impulse.Y).LimitLength(6);
                }
            }
        }

        while (release.Spawned < release.Models.Count)
        {
            int index = release.Spawned;
            float start = OrganelleReleaseHelpers.Start(index, release.Models.Count);
            const float transit = OrganelleReleaseHelpers.Transit;
            if (release.Progress < start + transit * Constants.MEMBRANE_DISSOLVE_SPEED)
                break;

            var organelle = release.Models[index];

            // A save made during rupture can still have a dispersed protein queued for release.
            // Give its reserved share to an ordinary fragment without replaying earlier releases.
            if (!organelle.Definition.TryGetGraphicsScene(organelle.Upgrades, out var graphics) &&
                !organelle.Definition.TryGetCorpseChunkGraphics(organelle.Upgrades, out graphics))
            {
                throw new InvalidOperationException("Missing graphics for released organelle");
            }

            ref var position = ref entity.Get<WorldPosition>();
            float scale = cell.IsBacteria ? Constants.BACTERIA_CELL_SCALE : 1;
            var frame = cell.CreatedMembrane?.GetRuptureFrame(start, release.Site, release.Normal) ??
                new Transform3D(Basis.Identity, new Vector3(release.Site.X, 0, release.Site.Y));
            var mouth = position.Position + position.Rotation * (frame.Origin * scale);
            mouth.Y = 0;
            var outward = position.Rotation * (frame.Basis * new Vector3(release.Normal.X, 0, release.Normal.Y));
            var normal = new Vector2(outward.X, outward.Z);
            var inherited = entity.Get<Physics>().Velocity;
            float phase = OrganelleReleaseHelpers.Phase(index);
            var jet = new CytoplasmSpill.Parcel
            {
                Impulse = OrganelleReleaseHelpers.Launch(normal, new Vector2(inherited.X, inherited.Z), phase),
            };

            // Let the visual squeeze through the lips before enabling contacts on the gameplay plane.
            jet.Move(transit);
            var location = mouth + new Vector3(jet.Position.X, 0, jet.Position.Y);
            var velocity = new Vector3(jet.Impulse.X, 0, jet.Impulse.Y).LimitLength(6);
            var axis = OrganelleReleaseHelpers.SpinAxis(phase);
            var rotation = new Quaternion(axis, OrganelleReleaseHelpers.Angle(phase, transit)) * position.Rotation *
                frame.Basis.GetRotationQuaternion() * MathUtils.CreateRotationForOrganelle(organelle.Orientation);

            int portions = Math.Max(release.Models.Count,
                CalculateCorpseChunkCount(entity.Get<OrganelleContainer>().BodySize()));
            var chunk = CreateCorpseChunk(Constants.DEFAULT_HEX_SIZE * 0.86f * scale, release.Compounds, portions);
            chunk.Radius = 0.63f * scale * MathF.Sqrt(organelle.Definition.HexCount);
            chunk.Size = scale * organelle.Definition.HexCount;
            chunk.Meshes.Add(new ChunkConfiguration.ChunkScene(graphics));

            recorder ??= worldSimulation.StartRecordingEntityCommands();
            var body = SpawnHelpers.SpawnChunkWithoutFinalizing(worldSimulation, recorder, chunk, location, random,
                true, velocity, (rotation, axis * (2.5f + MathF.Cos(phase))), mouth);
            RegisterChunk(body, spawnSystem, recorder);
            ++release.Spawned;
        }

        if (recorder != null)
            worldSimulation.FinishRecordingEntityCommands(recorder);
    }

    private bool HandleMicrobeDeath(ref CellProperties cellProperties, in Entity entity)
    {
        CommandBuffer? commandRecorder = null;

        bool suppressChunks = false;

        if (entity.Has<AttachedToEntity>())
        {
            // When in a colony needs to detach
            if (entity.Has<MicrobeColonyMember>())
            {
                commandRecorder = worldSimulation.StartRecordingEntityCommands();

                if (!MicrobeColonyHelpers.UnbindAll(entity, commandRecorder, true, true))
                {
                    GD.PrintErr("Failed to unbind microbe from colony on death (see above for error)");
                }
            }
            else
            {
                // Dropping corpse chunks won't make sense while inside a cell (being engulfed), so partially the death
                // handling is skipped
                suppressChunks = true;
            }
        }

        if (entity.Has<MicrobeColony>())
        {
            // Handle colony lead cell dying (disband the colony)
            commandRecorder ??= worldSimulation.StartRecordingEntityCommands();

            if (!MicrobeColonyHelpers.UnbindAll(entity, commandRecorder, true, true))
            {
                GD.PrintErr("Failed to unbind colony of a dying lead cell (see above for error)");
            }
        }

        if (OnKilled(ref cellProperties, entity, ref commandRecorder, suppressChunks))
        {
            ModLoader.ModInterface.TriggerOnMicrobeDied(entity, entity.Has<PlayerMarker>());

            if (commandRecorder != null)
                worldSimulation.FinishRecordingEntityCommands(commandRecorder);

            return true;
        }

        if (commandRecorder != null)
            worldSimulation.FinishRecordingEntityCommands(commandRecorder);

        return false;
    }

    /// <summary>
    ///   Operations that should be done when this cell is killed
    /// </summary>
    /// <returns>
    ///   True when the death could be processed, false if the entity isn't ready to process the death
    /// </returns>
    private bool OnKilled(ref CellProperties cellProperties, in Entity entity,
        ref CommandBuffer? commandRecorder, bool suppressChunks)
    {
        ref var organelleContainer = ref entity.Get<OrganelleContainer>();

        if (organelleContainer.Organelles == null)
        {
            GD.Print("Can't kill a microbe yet with uninitialized organelles");

            // This might cause some bugs, so there's a warning print here
            if (suppressChunks)
                GD.PrintErr("Will handle a microbe killed in engulfment as a retry that will forge this state");

            return false;
        }

        ref var control = ref entity.Get<MicrobeControl>();
        ref var physics = ref entity.Get<Physics>();

        // Reset some stuff
        // This uses a normal set to allow still potentially alive colony members to stay in their states
        control.State = MicrobeState.Normal;
        control.MovementDirection = new Vector3(0, 0, 0);
        organelleContainer.AllOrganellesDivided = false;

        // Gametes do not have a compound absorber
        if (entity.Has<CompoundAbsorber>())
        {
            ref var absorber = ref entity.Get<CompoundAbsorber>();
            absorber.AbsorbSpeed = -1;
            absorber.AbsorbRadius = -1;
        }

        // Disable collisions
        physics.SetCollisionDisableState(true);

        // TODO: should we reset the velocity here?
        // ref var physicsControl = ref entity.Get<ManualPhysicsControl>();
        // physicsControl.RemoveVelocity = true;
        // physicsControl.PhysicsApplied = false;

        var species = entity.Get<SpeciesMember>().Species;

        if (entity.Has<PlayerMarker>())
        {
            // Record player death in statistics
            gameWorld!.StatisticsTracker.TotalPlayerDeaths.Increment(1);
        }

        ref var engulfable = ref entity.Get<Engulfable>();

        commandRecorder ??= worldSimulation.StartRecordingEntityCommands();

        var lifeTime = 1 / Constants.MEMBRANE_DISSOLVE_SPEED * 2;

        // Add a timed life component to make sure the entity will despawn after the death animation
        if (!entity.Has<TimedLife>())
        {
            commandRecorder.Add(entity, new TimedLife
            {
                TimeToLiveRemaining = lifeTime,
            });
        }
        else
        {
            // Otherwise make sure the time to live remaining is not too high
            ref var timedLife = ref entity.Get<TimedLife>();

            if (timedLife.TimeToLiveRemaining > lifeTime)
                timedLife.TimeToLiveRemaining = lifeTime;
        }

        // TODO: if we have problems with dead microbes behaving weirdly in loaded saves, uncomment the next line
        // worldSimulation.ReportEntityDyingSoon(entity);

        if (entity.Has<MicrobeEventCallbacks>())
        {
            ref var callbacks = ref entity.Get<MicrobeEventCallbacks>();

            // If a microbe died, notify about this. This does really important stuff if the player died before
            // entering the editor
            callbacks.OnReproductionStatus?.Invoke(entity, false);
        }

        if (engulfable.PhagocytosisStep != PhagocytosisPhase.None)
        {
            // When dying when engulfed all the normal actions don't apply (this doesn't apply when ejected as the
            // state is cleared to none before this system sees the dead microbe)
            // Special handling for this is in EngulfableHelpers.OnExpelledFromEngulfment
            return true;
        }

        ref var position = ref entity.Get<WorldPosition>();

        ApplyDeathVisuals(ref cellProperties, ref organelleContainer, ref position, entity, commandRecorder);

        // Chunk handling when the cell was engulfed, is handled elsewhere
        if (!suppressChunks)
        {
            // Ejecting all engulfed objects on death are now handled by EngulfingSystem

            var compounds = entity.Get<CompoundStorage>().Compounds;

            // Releasing all the agents.

            if (organelleContainer.AgentVacuoleCount > 0)
            {
                ReleaseAllAgents(ref position, entity, compounds, species, commandRecorder);
            }

            var isBacteria = cellProperties.IsBacteria;

            // Eject compounds and build costs as corpse chunks of the cell
            SpawnCorpseChunks(ref organelleContainer, compounds, spawnSystem, worldSimulation, commandRecorder,
                position.Position, random, null, isBacteria, cellProperties.CreatedMembrane,
                entity.Get<MicrobeShaderParameters>().RuptureLocation);
        }

        ref var soundPlayer = ref entity.Get<SoundEffectPlayer>();
        soundPlayer.StopAllSounds();
        soundPlayer.PlaySoundEffect("res://assets/sounds/soundeffects/microbe-death-2.ogg");

        return true;
    }

    private void ReleaseAllAgents(ref WorldPosition position, in Entity entity, CompoundBag compounds,
        Species species, CommandBuffer recorder)
    {
        // To not completely deadlock in this, there is a maximum limit
        int createdAgents = 0;

        var amount = compounds.GetCompoundAmount(Compound.Oxytoxy);

        // TODO: get the actual toxin subtype here!
        var props = new AgentProperties(species, Compound.Oxytoxy, ToxinType.Oxytoxy);

        while (amount > Constants.MAXIMUM_AGENT_EMISSION_AMOUNT)
        {
            var direction = new Vector3(random.Next(0.0f, 1.0f) * 2 - 1,
                0, random.Next(0.0f, 1.0f) * 2 - 1);

            var spawnedRecord = SpawnHelpers.SpawnAgentProjectileWithoutFinalizing(worldSimulation, recorder,
                props, Constants.MAXIMUM_AGENT_EMISSION_AMOUNT, Constants.EMITTED_AGENT_LIFETIME,
                position.Position, direction, Constants.MAXIMUM_AGENT_EMISSION_AMOUNT, entity);

            ModLoader.ModInterface.TriggerOnToxinEmitted(spawnedRecord, recorder);

            amount -= Constants.MAXIMUM_AGENT_EMISSION_AMOUNT;
            ++createdAgents;

            if (createdAgents >= Constants.MAX_EMITTED_AGENTS_ON_DEATH)
                break;
        }
    }

    private void ApplyDeathVisuals(ref CellProperties cellProperties, ref OrganelleContainer organelleContainer,
        ref WorldPosition position, in Entity entity, CommandBuffer recorder)
    {
        // Keep a fallback for cells killed before the membrane is available.
        if (cellProperties.CreatedMembrane == null)
            SpawnHelpers.SpawnCellBurstEffectWithoutFinalizing(recorder, worldSimulation, position.Position, 1);

        // Mark visuals as needing an update to have visuals system re-process this
        organelleContainer.OrganelleVisualsCreated = false;

        ref var shaderParameters = ref entity.Get<MicrobeShaderParameters>();

        // Use the puncture when available. Otherwise vary the tear without consuming
        // gameplay RNG or biasing it towards densely tessellated tips.
        shaderParameters.RuptureLocation = organelleContainer.Wound is { } wound &&
            cellProperties.CreatedMembrane?.MembraneData != null ?
            cellProperties.CreatedMembrane.RuptureAt(wound.Impact, cellProperties.GetVisualScale()) :
            (1 + ((entity.Id * 40503) & 65535)) / 65536.0f;
        shaderParameters.DissolveAnimationSpeed = Constants.MEMBRANE_DISSOLVE_SPEED;
        shaderParameters.PlayAnimations = true;
        shaderParameters.ParametersApplied = false;
    }
}
