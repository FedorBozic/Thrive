using System.Collections.Generic;
using Godot;

/// <summary>
///   Applies the shared model presentation rules for placed organelles, hover models and cell photos.
/// </summary>
/// <remarks>
///   <para>
///     Call on the Godot main thread. Callers own the displayers, their visibility and temporary material lists.
///   </para>
/// </remarks>
public static class OrganelleModelPresentation
{
    public static void ApplyPlacedModel(SceneDisplayer organelleModel, OrganelleTemplate organelle,
        LoadedSceneWithModelInfo displayScene, List<ShaderMaterial> temporaryDataHolder, MembraneType membrane)
    {
        if (organelle.BacterialGeometry != null && organelle.Definition.HasMovementComponent)
        {
            organelleModel.Transform = Transform3D.Identity;
        }
        else
        {
            ApplyTransform(organelleModel, organelle.Definition, organelle.Position, organelle.Orientation,
                organelle.Upgrades, organelle.BacterialGeometry != null);
        }

        ApplySceneAndMaterialPriority(organelleModel, displayScene, Hex.GetRenderPriority(organelle.Position),
            temporaryDataHolder, organelle.Definition, organelle.Upgrades);

        if (organelleModel.InstancedNode is BacterialPilus pilus)
        {
            pilus.Configure(organelle.VisualOrigin);
        }
        else if (organelleModel.InstancedNode is BacterialFlagellum flagellum)
        {
            var data = MembraneComputationHelpers.GetOrComputeMembraneShape([], membrane, true,
                organelle.BacterialGeometry!.Shape);
            flagellum.Configure(organelle.VisualOrigin, organelle.Upgrades);
            var setting = organelle.Upgrades?.CustomUpgradeData as FlagellumUpgrades;
            flagellum.Arrange(data, setting?.Distribution ?? default);
        }
    }

    public static void ApplyTransform(SceneDisplayer organelleModel, OrganelleDefinition definition, Hex position,
        int orientation, IReadOnlyOrganelleUpgrades? upgrades, bool isBacteria = false)
    {
        organelleModel.Transform = new Transform3D(new Basis(MathUtils.CreateRotationForOrganelle(orientation)),
            Hex.AxialToCartesian(position) + definition.ModelOffset);

        organelleModel.Scale = definition.GetUpgradesSizeModification(upgrades, isBacteria);
    }

    /// <summary>
    ///   Updates the organelle model displayer to have the specified scene in it and applies material priorities.
    /// </summary>
    public static void ApplySceneAndMaterialPriority(SceneDisplayer organelleModel,
        LoadedSceneWithModelInfo displayScene, int renderPriority, List<ShaderMaterial> temporaryDataHolder,
        OrganelleDefinition definition, IReadOnlyOrganelleUpgrades? upgrades)
    {
        organelleModel.Scene = displayScene.LoadedScene;

        temporaryDataHolder.Clear();
        if (!organelleModel.GetMaterial(temporaryDataHolder, displayScene.ModelPath))
        {
            GD.PrintErr("Failed to get material for editor / display cell to update render priority");
            return;
        }

        // To follow MicrobeRenderPrioritySystem, this sets other than the first material to be -1 in priority
        bool first = true;

        foreach (var shaderMaterial in temporaryDataHolder)
        {
            if (first)
            {
                Photosynthesis.ApplyPigment(shaderMaterial, definition, upgrades);
                shaderMaterial.RenderPriority = renderPriority;
                first = false;
            }
            else
            {
                shaderMaterial.RenderPriority = renderPriority - 1;
            }
        }
    }
}
