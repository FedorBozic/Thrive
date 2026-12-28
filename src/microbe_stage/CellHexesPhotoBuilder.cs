using System;
using System.Collections.Generic;
using Godot;

/// <summary>
///   PhotoStudio related class for displaying cell hexes for photographing
/// </summary>
public partial class CellHexesPhotoBuilder : Node3D
{
    private readonly List<ShaderMaterial> usedMaterials = new();

    private float radius;
    private bool radiusDirty;
    private MicrobeSpecies? species;

    public float Radius
    {
        get
        {
            if (radiusDirty)
                CalculateRadius();

            return radius;
        }
    }

    public MicrobeSpecies? Species
    {
        get => species;
        set
        {
            species = value;
            radiusDirty = true;
        }
    }

    public static ulong GetVisualHash(MicrobeSpecies species)
    {
        return Constants.VISUAL_HASH_HEX_LAYOUT ^ species.GetVisualHashCode();
    }

    private void BuildHexStruct()
    {
        var hexScene = GD.Load<PackedScene>("res://src/microbe_stage/editor/EditorHex.tscn");
        var hexMaterial = GD.Load<Material>("res://src/microbe_stage/editor/ValidHex.material");
        var modelScene = GD.Load<PackedScene>("res://src/general/SceneDisplayer.tscn");

        this.QueueFreeChildren();

        if (Species == null)
            throw new InvalidOperationException("Species is not initialized");

        // TODO: The code below is partly duplicate to CellEditorComponent and HexEditorComponentBase.
        // If that code is changed this needs changes too.
        var organelleLayout = Species.Organelles.Organelles;
        foreach (var organelle in organelleLayout)
        {
            var position = organelle.Position;
            foreach (var hex in organelle.RotatedHexes)
            {
                var pos = Hex.AxialToCartesian(hex + position);

                var hexNode = hexScene.Instantiate<MeshInstance3D>();
                AddChild(hexNode);
                hexNode.MaterialOverride = hexMaterial;
                hexNode.Position = pos;
            }
        }

        foreach (var organelle in organelleLayout)
        {
            // Model of the organelle
            if (!organelle.Definition.TryGetGraphicsScene(organelle.Upgrades, out var sceneWithModelInfo,
                    Species.IsBacteria))
            {
                continue;
            }

            var organelleModel = modelScene.Instantiate<SceneDisplayer>();
            AddChild(organelleModel);

            OrganelleModelPresentation.ApplyPlacedModel(organelleModel, organelle, sceneWithModelInfo, usedMaterials,
                Species.MembraneType, organelleLayout, Species);
        }
    }

    private void CalculateRadius()
    {
        if (species == null)
        {
            radius = 0;
            return;
        }

        float farthest = 0;

        foreach (var organelle in species.Organelles)
        {
            var position = organelle.Position;
            if (species.IsBacteria && organelle.Definition.UsesBacterialLayout)
            {
                var data = MembraneComputationHelpers.GetOrComputeMembraneShape([], species.MembraneType, true,
                    species.Morphology);

                // The loaded injector sits entirely inside the membrane.
                float reach = 0;
                if (organelle.Definition.HasPilusComponent)
                {
                    reach = BacterialPilus.EditorReach;
                }
                else if (organelle.Definition.HasMovementComponent)
                {
                    reach = BacterialFlagellum.EditorReach(organelle.Upgrades);
                }

                farthest = MathF.Max(farthest, data.Radius + reach);
            }

            foreach (var hex in organelle.RotatedHexes)
            {
                var pos = Hex.AxialToCartesian(hex + position);
                farthest = MathF.Max(farthest, pos.Length());
            }
        }

        radius = farthest + Constants.DEFAULT_HEX_SIZE;

        radiusDirty = false;
    }

    // PhotoStudio caches the request and instantiates the actual scene separately. A second
    // Node3D used just to hold the species would have no scene owner to release it.
    internal sealed class Request(MicrobeSpecies target) : IScenePhotographable
    {
        public string SceneToPhotographPath => "res://src/microbe_stage/CellHexesPhotoBuilder.tscn";

        public void ApplySceneParameters(Node3D instancedScene)
        {
            var builder = (CellHexesPhotoBuilder)instancedScene;
            builder.Species = target;
            builder.BuildHexStruct();
        }

        public Vector3 CalculatePhotographDistance(Node3D instancedScene)
        {
            return new Vector3(0, PhotoStudio.CameraDistanceFromRadiusOfObject(
                ((CellHexesPhotoBuilder)instancedScene).Radius *
                Constants.PHOTO_STUDIO_CELL_RADIUS_MULTIPLIER), 0);
        }

        public ulong GetVisualHashCode()
        {
            return GetVisualHash(target);
        }
    }
}
