namespace Systems;

using System.Runtime.CompilerServices;
using Arch.Core;
using Arch.Core.Extensions;
using Arch.System;
using Components;

/// <summary>
///   Handles positioning of entities attached to each other
/// </summary>
[ReadsComponent(typeof(AttachedToEntity))]
[ReadsComponent(typeof(Physics))]
[ReadsComponent(typeof(SpatialAnimation))]
[ReadsComponent(typeof(MicrobeSpeciesMember))]
[RunsAfter(typeof(PhysicsUpdateAndPositionSystem))]
[RunsBefore(typeof(SpatialPositionSystem))]
[RuntimeCost(0.5f)]
public partial class AttachedEntityPositionSystem : BaseSystem<World, float>
{
    private readonly IWorldSimulation worldSimulation;

    public AttachedEntityPositionSystem(IWorldSimulation worldSimulation, World world) : base(world)
    {
        this.worldSimulation = worldSimulation;
    }

    [Query]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Update(ref AttachedToEntity attachInfo, ref WorldPosition position, in Entity entity)
    {
        if (!attachInfo.AttachedTo.IsAliveAndHas<WorldPosition>())
        {
            // This can happen if the entity is dead now

            if (attachInfo.AttachedTo.IsAliveAndNotNull())
            {
                // Delete this dependent entity if configured to do so
                // TODO: could this probably switch this to use child entity feature in Arch
                if (attachInfo.DeleteIfTargetIsDeleted)
                {
                    worldSimulation.DestroyEntity(entity);
                }
            }

            return;
        }

        // TODO: optimize for attached entities where the position / parent position doesn't change each frame?

        // Keep attachment data in the rest pose for rebuilds and saves. The articulated collision bodies
        // supply the live world poses only while this particular member still belongs to the chain.
        if (attachInfo.AttachedTo.Has<Physics>() &&
            attachInfo.AttachedTo.Get<Physics>().Body?.Filament?.Colony is { } colony &&
            colony.TryGetPose(entity, out var pose))
        {
            position.Position = pose.Origin;
            position.Rotation = pose.Basis.GetRotationQuaternion();
        }
        else
        {
            ref var parentPosition = ref attachInfo.AttachedTo.Get<WorldPosition>();
            position.Position = parentPosition.Position + parentPosition.Rotation * attachInfo.RelativePosition;
            position.Rotation = parentPosition.Rotation * attachInfo.RelativeRotation;
        }

        // Keep the bud against the neighbouring membrane while it grows. Never move the joint
        // anchor itself, as the physics system may rebuild the chain during the animation.
        if (entity.Has<SpatialAnimation>() && entity.Has<MicrobeSpeciesMember>())
        {
            ref var growth = ref entity.Get<SpatialAnimation>();
            float progress = growth.TimeSpent / growth.AnimationTime;
            if (progress < 1)
            {
                position.Position += position.Rotation * (growth.InitialPosition - growth.FinalPosition) *
                    (1 - progress * progress);
            }
        }
    }
}
