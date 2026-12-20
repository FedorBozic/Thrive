namespace Systems;

using System;
using Arch.Core;
using Arch.Core.Extensions;
using Arch.System;
using Components;
using World = Arch.Core.World;

/// <summary>
///   Performs simple spatial animations, such as moving or rescaling objects
/// </summary>
[ReadsComponent(typeof(Engulfable))]
[ReadsComponent(typeof(MicrobeSpeciesMember))]
[WritesToComponent(typeof(SpatialAnimation))]
[WritesToComponent(typeof(SpatialInstance))]
[WritesToComponent(typeof(AttachedToEntity))]
[RuntimeCost(0.25f)]
public partial class SpatialAnimationSystem : BaseSystem<World, float>
{
    private readonly IWorldSimulation worldSimulation;

    public SpatialAnimationSystem(IWorldSimulation worldSimulation, World world) : base(world)
    {
        this.worldSimulation = worldSimulation;
    }

    [Query]
    [All<SpatialAnimation, SpatialInstance>]
    private void Update([Data] in float delta, ref SpatialAnimation spatialAnimation,
        ref SpatialInstance spatialInstance, in Entity entity)
    {
        // A newborn can be swallowed during growth. The endosome now controls its pose and scale.
        if (entity.Has<Engulfable>() && entity.Get<Engulfable>().PhagocytosisStep != PhagocytosisPhase.None)
        {
            var cancel = worldSimulation.StartRecordingEntityCommands();
            cancel.Remove<SpatialAnimation>(entity);
            worldSimulation.FinishRecordingEntityCommands(cancel);
            return;
        }

        spatialAnimation.TimeSpent += delta;

        float progress = MathF.Min(spatialAnimation.TimeSpent / spatialAnimation.AnimationTime, 1.0f);

        progress *= progress;

        spatialInstance.VisualScale = spatialAnimation.InitialScale * (1.0f - progress)
            + spatialAnimation.FinalScale * progress;
        spatialInstance.ApplyVisualScale = true;

        // AttachedEntityPositionSystem applies bacterial growth on top of the flexible joint pose.
        if (entity.Has<AttachedToEntity>() && !entity.Has<MicrobeSpeciesMember>())
        {
            entity.Get<AttachedToEntity>().RelativePosition = spatialAnimation.InitialPosition * (1.0f - progress)
                + spatialAnimation.FinalPosition * progress;
        }

        if (progress >= 1.0f)
        {
            var recorder = worldSimulation.StartRecordingEntityCommands();
            recorder.Remove<SpatialAnimation>(entity);
            worldSimulation.FinishRecordingEntityCommands(recorder);
        }
    }
}
