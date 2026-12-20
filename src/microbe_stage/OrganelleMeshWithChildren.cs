using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Godot.Collections;

// See below why this is disabled
#if DEBUG && DISABLED
using System.Diagnostics;
#endif

/// <summary>
///   Applies organelle shader parameters to child nodes
/// </summary>
public partial class OrganelleMeshWithChildren : MeshInstance3D
{
#pragma warning disable CA2213
    /// <summary>
    ///   If set, overrides the default behaviour for finding the mesh children
    /// </summary>
    [Export]
    private Array<GeometryInstance3D>? meshChildren;

    /// <summary>
    ///   For deformable models, the contact shadow needs the same shape and motion as the parent.
    /// </summary>
    [Export]
    private GeometryInstance3D? deformableShadow;
#pragma warning restore CA2213

    [Export]
    public bool HasFluidInterior { get; private set; }

    public void PrepareAsChunk()
    {
        Position = -(Basis * GetAabb().GetCenter());

        // The contact plane belongs to the inside of a cell and must not tumble with the model.
        GetNodeOrNull<GeometryInstance3D>("OrganelleContact")?.Hide();
    }

    public void ApplyVisualVariation(Hex position)
    {
        if (deformableShadow == null)
            return;

        // Keep the shape stable across reloads, but let identical cells move independently.
        var variation = new Vector2(position.Q * 2.4f + position.R * 0.73f + 0.35f,
            GetInstanceId() % 1024 * 2.399963f % MathF.Tau);

        using var parameter = new StringName("variation");
        SetInstanceShaderParameter(parameter, variation);
        deformableShadow.SetInstanceShaderParameter(parameter, variation);
    }

    public void GetChildrenMaterials(List<ShaderMaterial> result, bool quiet = false)
    {
        bool found = false;

        if (meshChildren == null || meshChildren.Count < 1)
        {
            // This check cannot be enabled because apparently Godot editor really hates being able to set the value
            // to null so for now this check is not enabled as fixing it requires manual editing of a file and not
            // using the Godot editor
#if DEBUG && DISABLED
            if (meshChildren != null)
            {
                GD.PrintErr("Mesh children is set but it is empty, this wastes an object allocation unnecessarily");
                GD.PrintErr($"Problematic node with mesh children property: {this}");

                if (IsInsideTree())
                {
                    GD.PrintErr("Node is at: ", GetPath());
                }

                if (Debugger.IsAttached)
                    Debugger.Break();

                return;
            }
#endif

            foreach (var mesh in GetChildren().OfType<GeometryInstance3D>())
            {
                if (mesh.MaterialOverride is ShaderMaterial shaderMaterial)
                {
                    result.Add(shaderMaterial);
                    found = true;
                }
            }
        }
        else
        {
            foreach (var mesh in meshChildren)
            {
                if (mesh.MaterialOverride is ShaderMaterial shaderMaterial)
                {
                    result.Add(shaderMaterial);
                    found = true;
                }
            }
        }

        if (!found && !quiet)
            GD.PrintErr("Could not find any child geometry instances to get materials from");
    }
}
