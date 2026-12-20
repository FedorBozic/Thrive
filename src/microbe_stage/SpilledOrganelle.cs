using System;
using System.Collections.Generic;
using Components;
using Godot;
using Systems;

/// <summary>
///   Animates the existing model while its wrapper stays attached to the cell. No additional
///   gameplay entities or copies of the organelle mesh are created.
/// </summary>
internal sealed class SpilledOrganelle
{
    private readonly OrganelleRelease? physical;
    private readonly int index;
    private readonly Node3D model;
    private readonly Node3D wrapper;
    private readonly Transform3D rest;
    private readonly Vector3 pivot;
    private readonly float radius;
    private readonly float distance;
    private readonly List<ShaderMaterial> materials = new();
    private readonly ShaderMaterial? contact;

    private CytoplasmSpill.Parcel parcel;
    private Basis releaseBasis;
    private float height;
    private float release;
    private float phase;
    private float compression;
    private bool detached;

    private SpilledOrganelle(PlacedOrganelle organelle, Node3D wrapper, Vector3 mouth, OrganelleRelease? physical)
    {
        this.physical = physical;
        index = physical?.Models.IndexOf(organelle) ?? -1;
        this.wrapper = wrapper;
        model = organelle.OrganelleGraphics!;
        rest = model.Transform;
        var path = organelle.LoadedGraphicsSceneInfo.ModelPath;
        var geometry = path == null || path.IsEmpty ? model : model.GetNode<Node3D>(path);
        if (geometry is MeshInstance3D mesh)
        {
            var bounds = mesh.GetAabb();
            pivot = model.ToLocal(mesh.ToGlobal(bounds.GetCenter()));
            var extent = bounds.Size * mesh.GlobalBasis.Scale.Abs();
            radius = 0.5f * Math.Max(extent.X, Math.Max(extent.Y, extent.Z));
        }
        else
        {
            radius = MathF.Sqrt(organelle.Definition.HexCount) * wrapper.GlobalBasis.X.Length();
        }

        distance = model.ToGlobal(pivot).DistanceSquaredTo(mouth);
        model.GetMaterial(materials, path);
        contact = materials.Find(static material =>
            material.Shader.ResourcePath == "res://shaders/OrganelleContact.gdshader");
    }

    public static List<SpilledOrganelle> Collect(Dictionary<PlacedOrganelle, Node3D> visuals, Vector3 mouth,
        float previous, OrganelleRelease? physical)
    {
        var result = new List<SpilledOrganelle>();
        foreach (var (organelle, wrapper) in visuals)
        {
            if (organelle.Definition.PositionedExternally ||
                organelle.OrganelleGraphics is not { } model || !model.IsInsideTree() || !model.IsVisibleInTree())
            {
                continue;
            }

            result.Add(new SpilledOrganelle(organelle, wrapper, mouth, physical));
        }

        result.Sort(static (a, b) => a.distance.CompareTo(b.distance));
        for (int i = result.Count - 1; i >= 0; --i)
        {
            var item = result[i];
            int order = item.index >= 0 ? item.index : i;
            int count = item.index >= 0 ? physical!.Models.Count : result.Count;
            item.release = OrganelleReleaseHelpers.Start(order, count);
            item.phase = OrganelleReleaseHelpers.Phase(order);

            // On a late load, don't replay organelles which have already escaped.
            if (item.index < 0 && item.release < previous)
                result.RemoveAt(i);
        }

        return result;
    }

    public void Restore()
    {
        if (!GodotObject.IsInstanceValid(model))
            return;

        model.TopLevel = false;
        model.Transform = rest;
    }

    public void Advance(float progress, float delta, Vector3 mouth, Vector2 normal, Vector2 velocity,
        FluidCurrentsSystem? currents, StringName dissolve)
    {
        if (!GodotObject.IsInstanceValid(model) || !model.IsInsideTree())
            return;

        float age = (progress - release) / Constants.MEMBRANE_DISSOLVE_SPEED;
        float pullStart = Math.Max(CytoplasmSpill.Start, release - 0.55f * Constants.MEMBRANE_DISSOLVE_SPEED);
        float pull = MathUtils.SmoothStep((progress - pullStart) / (release - pullStart));

        // Once the simulation owns the chunk, only its own materials should remain visible.
        bool handedOff = index >= 0 && physical!.Spawned > index;
        float decay = handedOff ? 1 : MathUtils.SmoothStep((age - 0.42f) / 1.36f);
        foreach (var material in materials)
        {
            float amount = ReferenceEquals(material, contact) && !handedOff ? pull : decay;
            material.SetShaderParameter(dissolve, amount);
        }

        if (pull <= 0 || decay >= 1)
            return;

        if (!detached)
        {
            var attached = wrapper.GlobalTransform * rest;
            float width = Math.Clamp(normal.Length(), 0.45f, 3);
            compression = Math.Clamp(0.25f * width / Math.Max(radius, 0.01f), 0.24f, 1);
            if (age < 0)
            {
                var center = (attached * pivot).Lerp(mouth, pull);
                var basis = attached.Basis.Scaled(Vector3.One * float.Lerp(1, compression, pull * pull));
                model.GlobalTransform = new Transform3D(basis, center - basis * pivot);
                return;
            }

            detached = true;
            model.TopLevel = true;
            releaseBasis = attached.Basis;
            height = mouth.Y;
            parcel.Position = new Vector2(mouth.X, mouth.Z);
            parcel.Impulse = OrganelleReleaseHelpers.Launch(normal, velocity, phase);
        }

        parcel.Drift(Math.Min(delta, age), currents);

        // Rotate around the mesh centre, not the placement hex. The initial tumble slows in the water.
        var axis = OrganelleReleaseHelpers.SpinAxis(phase);
        float angle = OrganelleReleaseHelpers.Angle(phase, age);
        float expansionTime = index >= 0 ? OrganelleReleaseHelpers.Transit : 0.38f;
        float size = float.Lerp(compression, 0.86f, MathUtils.SmoothStep(age / expansionTime)) * (1 - 0.42f * decay);
        var rotation = releaseBasis.Rotated(axis, angle).Scaled(Vector3.One * size);
        var position = new Vector3(parcel.Position.X, height, parcel.Position.Y);
        model.GlobalTransform = new Transform3D(rotation, position - rotation * pivot);
    }
}
