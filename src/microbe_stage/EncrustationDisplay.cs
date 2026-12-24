using System.Collections.Generic;
using Arch.Core;
using Arch.Core.Extensions;
using Components;
using Godot;

/// <summary>
///   Lower only the graphics after SpatialPositionSystem has applied the play-plane transform.
///   A translucent membrane at that original transform has no physics body or gameplay components.
/// </summary>
internal sealed class EncrustationDisplay
{
    private readonly List<MeshInstance3D> ghosts = new();

    public void Update(Node parent, Entity owner, Entity[]? members, float depth, float progress)
    {
        float descent = depth * MathUtils.SmoothStep(progress);
        int count = members?.Length ?? 1;
        for (int i = 0; i < count; ++i)
        {
            var cell = members?[i] ?? owner;
            if (!cell.IsAliveAndHas<SpatialInstance>())
                continue;

            var graphics = cell.Get<SpatialInstance>().GraphicalInstance;
            var membrane = cell.Get<CellProperties>().CreatedMembrane;
            if (graphics == null || membrane?.Mesh == null)
                continue;

            while (ghosts.Count <= i)
            {
                var ghost = new MeshInstance3D
                {
                    Name = "EncrustationGhost",
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    MaterialOverride = new ShaderMaterial
                    {
                        Shader = GD.Load<Shader>("res://shaders/EncrustationGhost.gdshader"),
                    },
                };
                parent.AddChild(ghost);
                ghosts.Add(ghost);
            }

            var outline = ghosts[i];
            if (outline.Mesh != membrane.Mesh)
                outline.Mesh = membrane.Mesh;

            outline.Transform = graphics.Transform * membrane.Transform;
            outline.Visible = graphics.Visible;
            graphics.Position += Vector3.Down * descent;
        }
    }

    public void Clear()
    {
        foreach (var ghost in ghosts)
        {
            if (GodotObject.IsInstanceValid(ghost))
            {
                ghost.Hide();
                ghost.QueueFree();
            }
        }

        ghosts.Clear();
    }
}
