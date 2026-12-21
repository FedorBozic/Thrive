namespace Systems;

using System.Runtime.CompilerServices;
using Arch.System;
using Components;
using Godot;
using World = Arch.Core.World;

/// <summary>
///   Updates visual positions of entities for rendering by Godot
/// </summary>
/// <remarks>
///   <para>
///     TODO: would be nice to somehow skip applying the position after the initial one for static entities.
///   </para>
/// </remarks>
[ReadsComponent(typeof(WorldPosition))]
[RuntimeCost(6)]
[RunsOnMainThread]
public partial class SpatialPositionSystem : BaseSystem<World, float>
{
    public SpatialPositionSystem(World world) : base(world)
    {
    }

    [Query]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Update(ref SpatialInstance spatial, ref WorldPosition position)
    {
        if (spatial.GraphicalInstance == null)
            return;

        if (spatial.ApplyVisualScale)
        {
            // Scale the local axes so an elongated cell keeps its shape as it turns.
            var basis = new Basis(position.Rotation);
            basis.X *= spatial.VisualScale.X;
            basis.Y *= spatial.VisualScale.Y;
            basis.Z *= spatial.VisualScale.Z;
            spatial.GraphicalInstance.Transform = new Transform3D(basis, position.Position);
        }
        else
        {
            spatial.GraphicalInstance.Transform =
                new Transform3D(new Basis(position.Rotation), position.Position);
        }
    }
}
