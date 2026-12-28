namespace Components;

using Arch.Core;
using Arch.Core.Extensions;
using Godot;
using SharedBase.Archive;
using Systems;

/// <summary>
///   Control variables for specifying how a microbe wants to move / behave
/// </summary>
public struct MicrobeControl : IArchivableComponent
{
    public const ushort SERIALIZATION_VERSION = 4;

    /// <summary>
    ///   The point towards which the microbe will move to point to
    /// </summary>
    public Vector3 LookAtPoint;

    /// <summary>
    ///   The direction the microbe wants to move. Doesn't need to be normalized
    /// </summary>
    public Vector3 MovementDirection;

    /// <summary>
    ///   If not <see cref="Compound.Invalid"/> this microbe will fire the specified toxin on next update.
    ///   This is done to allow multithreaded AI to decide to fire a toxin.
    /// </summary>
    public Compound QueuedToxinToEmit;

    /// <summary>
    ///   If true, microbe will fire iron breakdown substance on next update.
    /// </summary>
    public bool QueuedSiderophoreToEmit;

    /// <summary>
    ///   Time until this microbe can fire agents (toxin) again
    /// </summary>
    public float AgentEmissionCooldown;

    /// <summary>
    ///   A colony shares its leader's toggle. Each cell rebuilds its own injector, even while disarmed.
    /// </summary>
    public bool InjectorArmed;

    public float InjectorCooldown;

    /// <summary>
    ///   Only this site plays the firing and rebuilding cycle. All sites share the cooldown.
    /// </summary>
    public int InjectorFiringSite;

    /// <summary>
    ///   Distance to a blocking wall as a fraction of the stroke. Zero for a penetrating hit.
    /// </summary>
    public float InjectorBlockFraction;

    /// <summary>
    ///   How long to remain in <see cref="State"/> even if ATP requirements are not fulfilled (time in seconds)
    /// </summary>
    public float ForcedStateRemaining;

    /// <summary>
    ///   This is an overall state of the Microbe. Use <see cref="MicrobeControlHelpers.SetStateColonyAware"/> to
    ///   apply state for a colony lead cell in a way that also applies it to other colony members.
    /// </summary>
    public MicrobeState State;

    /// <summary>
    ///   A counter to determine the next toxin type to be fired (keeps an approximate count of fired toxins).
    /// </summary>
    /// <remarks>
    ///   <para>
    ///     This is a byte to increase the size of this struct less, and it is unlikely there needs to be more than
    ///     256 types of toxins to be fired, so overflows are not serious.
    ///   </para>
    /// </remarks>
    public byte FiredToxinCount;

    /// <summary>
    ///   Whether this microbe cannot sprint
    /// </summary>
    public bool OutOfSprint;

    /// <summary>
    ///   Whether this microbe is currently sprinting
    /// </summary>
    public bool Sprinting;

    /// <summary>
    ///   Whether this microbe is going to germinate next frame
    /// </summary>
    public bool GerminatingSpore;

    /// <summary>
    ///   Constructs an instance with a sensible <see cref="LookAtPoint"/> set
    /// </summary>
    /// <param name="startingPosition">World position this entity is starting at</param>
    public MicrobeControl(Vector3 startingPosition)
    {
        LookAtPoint = startingPosition + new Vector3(0, 0, -1);
        MovementDirection = new Vector3(0, 0, 0);
        QueuedToxinToEmit = Compound.Invalid;
        QueuedSiderophoreToEmit = false;
        AgentEmissionCooldown = 0;
        State = MicrobeState.Normal;
        Sprinting = false;
        GerminatingSpore = false;
    }

    public ushort CurrentArchiveVersion => SERIALIZATION_VERSION;
    public ThriveArchiveObjectType ArchiveObjectType => ThriveArchiveObjectType.ComponentMicrobeControl;

    public void WriteToArchive(ISArchiveWriter writer)
    {
        // Keep the order in sync with ReadFromArchive
        writer.Write(LookAtPoint);
        writer.Write(MovementDirection);
        writer.Write((int)QueuedToxinToEmit);
        writer.Write(QueuedSiderophoreToEmit);
        writer.Write(AgentEmissionCooldown);
        writer.Write(ForcedStateRemaining);
        writer.Write((int)State);
        writer.Write(FiredToxinCount);
        writer.Write(OutOfSprint);
        writer.Write(Sprinting);
        writer.Write(GerminatingSpore);
        writer.Write(InjectorArmed);
        writer.Write(InjectorCooldown);
        writer.Write(InjectorBlockFraction);
        writer.Write(InjectorFiringSite);
    }
}

public static class MicrobeControlHelpers
{
    public static MicrobeControl ReadFromArchive(ISArchiveReader reader, ushort version)
    {
        if (version is > MicrobeControl.SERIALIZATION_VERSION or <= 0)
            throw new InvalidArchiveVersionException(version, MicrobeControl.SERIALIZATION_VERSION);

        return new MicrobeControl
        {
            LookAtPoint = reader.ReadVector3(),
            MovementDirection = reader.ReadVector3(),
            QueuedToxinToEmit = (Compound)reader.ReadInt32(),
            QueuedSiderophoreToEmit = reader.ReadBool(),
            AgentEmissionCooldown = reader.ReadFloat(),
            ForcedStateRemaining = reader.ReadFloat(),
            State = (MicrobeState)reader.ReadInt32(),
            FiredToxinCount = reader.ReadInt8(),
            OutOfSprint = reader.ReadBool(),
            Sprinting = reader.ReadBool(),
            GerminatingSpore = version > 1 && reader.ReadBool(),
            InjectorArmed = version >= 3 && reader.ReadBool(),
            InjectorCooldown = version >= 3 ? reader.ReadFloat() : 0,
            InjectorBlockFraction = version >= 3 ? reader.ReadFloat() : 0,
            InjectorFiringSite = version >= 4 ? reader.ReadInt32() : 0,
        };
    }

    /// <summary>
    ///   Sets microbe state in a way that also applies the state to a colony if the entity is a lead cell
    /// </summary>
    /// <remarks>
    ///   <para>
    ///     Entering engulf mode applies only to colony members that can engulf.
    ///   </para>
    /// </remarks>
    public static void SetStateColonyAware(this ref MicrobeControl control, in Entity entity,
        MicrobeState targetState)
    {
        if (targetState == MicrobeState.Engulf && !entity.Get<Engulfer>().CanEngulfInColony(entity))
            return;

        if (entity.Has<MicrobeColony>())
        {
            ref var colony = ref entity.Get<MicrobeColony>();

            if (colony.ColonyState != targetState)
            {
                colony.ColonyState = targetState;

                foreach (var colonyMember in colony.ColonyMembers)
                {
                    // The IsAlive check should be unnecessary here, but as this is a general method, there's this
                    // extra safety against crashing due to colony bugs
                    if (colonyMember != entity && colonyMember.IsAlive())
                    {
                        ref var memberControl = ref colonyMember.Get<MicrobeControl>();
                        memberControl.State = StateForCell(colonyMember, targetState);
                    }
                }
            }
        }

        control.State = StateForCell(entity, targetState);
    }

    /// <summary>
    ///   Enters engulf mode. This variant forces the mode on for a few seconds even if ATP requirements are not
    ///   fulfilled at the cost of a bit of damage.
    /// </summary>
    public static void EnterEngulfModeForcedState(this ref MicrobeControl control, ref Health health,
        ref CompoundStorage compoundStorage, in Entity entity, Compound atp)
    {
        if (control.State == MicrobeState.Engulf || !entity.Get<Engulfer>().CanEngulfInColony(entity))
            return;

        if (entity.Has<MicrobeColony>())
        {
            ref var colony = ref entity.Get<MicrobeColony>();

            if (colony.ColonyState != MicrobeState.Engulf)
            {
                colony.ColonyState = MicrobeState.Engulf;

                foreach (var colonyMember in colony.ColonyMembers)
                {
                    // The IsAlive check should be unnecessary here, but as this is a general method, there's this
                    // extra safety against crashing due to colony bugs
                    if (colonyMember != entity && colonyMember.IsAlive())
                    {
                        ref var memberControl = ref colonyMember.Get<MicrobeControl>();
                        ref var memberHealth = ref colonyMember.Get<Health>();
                        ref var memberCompoundStorage = ref colonyMember.Get<CompoundStorage>();

                        memberControl.ForceStateApplyIfRequired(ref memberHealth, ref memberCompoundStorage,
                            colonyMember, MicrobeState.Engulf, false, atp);
                    }
                }
            }
        }

        control.ForceStateApplyIfRequired(ref health, ref compoundStorage, entity, MicrobeState.Engulf, true, atp);
    }

    /// <summary>
    ///   Queues a toxin emit if possible. Only one can be queued at a time.
    /// </summary>
    public static bool EmitToxin(this ref MicrobeControl control, ref OrganelleContainer organelles,
        CompoundBag availableCompounds, in Entity entity, Compound agentType = Compound.Invalid)
    {
        // Disallow toxins when engulfed
        if (entity.Get<Engulfable>().PhagocytosisStep != PhagocytosisPhase.None)
            return false;

        if (agentType == Compound.Invalid)
            agentType = Compound.Oxytoxy;

        if (entity.Has<MicrobeColony>())
        {
            ref var colony = ref entity.Get<MicrobeColony>();

            // TODO: remove the delegate allocation here
            colony.PerformForOtherColonyMembersThanLeader(m =>
                m.Get<MicrobeControl>()
                    .EmitToxin(ref m.Get<OrganelleContainer>(), m.Get<CompoundStorage>().Compounds,
                        m, agentType));
        }

        if (control.AgentEmissionCooldown > 0)
            return false;

        // Only shoot if you have an agent vacuole.
        if (organelles.AgentVacuoleCount < 1)
            return false;

        float amountAvailable = availableCompounds.GetCompoundAmount(agentType);

        // Skip if too little agent available
        if (amountAvailable < Constants.MINIMUM_AGENT_EMISSION_AMOUNT)
            return false;

        control.QueuedToxinToEmit = agentType;

        return true;
    }

    public static bool EmitSiderophore(this ref MicrobeControl control, ref OrganelleContainer organelles,
        in Entity entity)
    {
        // Disallow when engulfed
        if (entity.Get<Engulfable>().PhagocytosisStep != PhagocytosisPhase.None)
            return false;

        if (entity.Has<MicrobeColony>())
        {
            ref var colony = ref entity.Get<MicrobeColony>();

            // TODO: remove the delegate allocation here
            colony.PerformForOtherColonyMembersThanLeader(m =>
                m.Get<MicrobeControl>()
                    .EmitSiderophore(ref m.Get<OrganelleContainer>(),
                        m));
        }

        if (control.AgentEmissionCooldown > 0)
            return false;

        // Only shoot if you have any iron-breaking organelles
        if (organelles.IronBreakdownEfficiency < 1)
            return false;

        control.QueuedSiderophoreToEmit = true;

        return true;
    }

    /// <summary>
    ///   Sets microbe speed straight forward.
    /// </summary>
    /// <param name="control">Control to hold commands.</param>
    /// <param name="speed">Speed at which to move.</param>
    public static void SetMoveSpeed(this ref MicrobeControl control, float speed)
    {
        control.MovementDirection = new Vector3(0, 0, -speed);
    }

    /// <summary>
    ///   Moves microbe towards target position, even if that position is not forward.
    ///   This does NOT handle any turning. So this is basically cell drifting.
    /// </summary>
    /// <param name="control">Control to hold commands.</param>
    /// <param name="selfPosition">Position of microbe moving.</param>
    /// <param name="targetPosition">Vector3 that microbe will move towards.</param>
    /// <param name="speed">Speed at which to move.</param>
    public static void SetMoveSpeedTowardsPoint(this ref MicrobeControl control, ref WorldPosition selfPosition,
        Vector3 targetPosition, float speed)
    {
        var vectorToTarget = targetPosition - selfPosition.Position;

        // If already at target don't move anywhere
        if (vectorToTarget.LengthSquared() < MathUtils.EPSILON)
        {
            control.MovementDirection = Vector3.Zero;
            return;
        }

        // MovementDirection doesn't have to be normalized, so it isn't here
        control.MovementDirection = selfPosition.Rotation.Inverse() * vectorToTarget * speed;
    }

    /// <summary>
    ///   Forcefully sets a cell in a state and deals damage
    /// </summary>
    public static void ForceStateApplyIfRequired(this ref MicrobeControl control, ref Health health,
        ref CompoundStorage compoundStorage, in Entity entity, MicrobeState targetState, bool sendHUDNotice,
        Compound atp)
    {
        // Skip unavailable modes before charging any health for a forced transition.
        if (control.State == targetState || targetState != StateForCell(entity, targetState))
            return;

        // Only use forced mode if not already in forced mode so that a very rapid toggle cannot deal damage multiple
        // times
        if (NeedsToUseForcedState(ref compoundStorage, atp) && control.ForcedStateRemaining < MathUtils.EPSILON)
        {
            // Don't force if the damage would kill the cell to avoid state change being a death button
            float damage = Constants.ENGULF_NO_ATP_DAMAGE;

            if (damage >= health.CurrentHealth)
                return;

            // Need to force this cell into a mode, so cause the damage.
            // We checked above that damage won't kill, so we don't check for damage protection on the player.
            health.DealDamage(entity, damage, "forcedState", -1);

            control.ForcedStateRemaining = Constants.ENGULF_NO_ATP_TIME;

            if (sendHUDNotice)
            {
                entity.SendNoticeIfPossible(() =>
                    new SimpleHUDMessage(Localization.Translate("ENGULF_NO_ATP_DAMAGE_MESSAGE")));
            }
        }

        control.State = targetState;
    }

    public static bool NeedsToUseForcedState(ref CompoundStorage compoundStorage, Compound atp)
    {
        var atpAmount = compoundStorage.Compounds.GetCompoundAmount(atp);
        if (atpAmount > Constants.ENGULF_NO_ATP_TRIGGER_THRESHOLD)
        {
            // If cell has good amount of ATP, don't force it into engulf mode
            return false;
        }

        var capacity = compoundStorage.Compounds.GetCapacityForCompound(atp);

        // Also guard against dealing damage to very small cells that enter engulf mode by ensuring that the ATP amount
        // is not a large percentage of available storage
        if (atpAmount / capacity > Constants.ENGULF_NO_ATP_FRACTION_OF_STORAGE_BELOW)
        {
            return false;
        }

        return true;
    }

    internal static MicrobeState StateForCell(in Entity cell, MicrobeState state)
    {
        return state == MicrobeState.Engulf && !cell.Get<Engulfer>().CanEngulf ? MicrobeState.Normal : state;
    }
}
