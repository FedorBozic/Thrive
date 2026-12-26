using System;
using System.Collections.Generic;
using Godot;

/// <summary>
///   A single system instantiates one mesh per surface site. The material belongs to this cell.
///   Attachment frames, membrane motion and pilus contacts are specific to each site.
/// </summary>
public abstract partial class BacterialAppendage : Node3D
{
    private readonly List<MeshInstance3D> attachments = new();

#pragma warning disable CA2213
    [Export]
    private MeshInstance3D prototype = null!;
#pragma warning restore CA2213

    internal IReadOnlyList<MeshInstance3D> Attachments => attachments;

    protected ShaderMaterial Material => (ShaderMaterial)prototype.MaterialOverride;

    internal abstract void Apply(MembranePointData data, uint origin, IReadOnlyOrganelleUpgrades? upgrades,
        IReadOnlyList<IReadOnlyPositionedOrganelle> systems, Membrane? membrane = null);

    internal void SetColour(Color colour)
    {
        Material.SetShaderParameter("tint", colour);
    }

    protected void SetBounds(Aabb bounds)
    {
        prototype.CustomAabb = bounds;
        for (int i = 1; i < attachments.Count; ++i)
            attachments[i].CustomAabb = bounds;
    }

    protected void Place(ReadOnlySpan<Transform3D> poses, Membrane? membrane, bool pilus)
    {
        if (attachments.Count == 0)
            attachments.Add(prototype);

        while (attachments.Count < poses.Length)
        {
            var extra = new MeshInstance3D
            {
                Mesh = prototype.Mesh,
                MaterialOverride = prototype.MaterialOverride,
                CustomAabb = prototype.CustomAabb,
                CastShadow = prototype.CastShadow,
            };
            AddChild(extra);
            attachments.Add(extra);
        }

        while (attachments.Count > poses.Length)
        {
            attachments[^1].QueueFree();
            attachments.RemoveAt(attachments.Count - 1);
        }

        membrane?.RegisterAppendageMaterial(Material);
        for (int i = 0; i < poses.Length; ++i)
        {
            if (membrane == null)
            {
                attachments[i].Transform = poses[i];
            }
            else
            {
                membrane.RegisterFilamentAttachment(attachments[i], poses[i], pilus);
            }
        }
    }
}
