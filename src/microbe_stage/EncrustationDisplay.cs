using System;
using System.Collections.Generic;
using Arch.Core;
using Arch.Core.Extensions;
using Components;
using Godot;

/// <summary>
///   Settle the graphics on the bed after SpatialPositionSystem has applied the play-plane transform.
///   A translucent membrane at that original transform has no physics body or gameplay components.
/// </summary>
internal sealed class EncrustationDisplay
{
    private readonly List<MeshInstance3D> ghosts = new();

    private VentWalls? walls;
    private VentMicrobialMats.BedSurface? surface;
    private Vector3 sampledAnchor = Vector3.Inf;
    private float sampledRelief;
    private float depth;
    private float underside;
    private Quaternion tilt;

    public Vector3 Normal => tilt * Vector3.Up;
    public bool ReliefChanged { get; private set; }

    /// <summary>
    ///   Sample once at the final anchor of a crawl, even when the sweep took several steps.
    ///   Stationary cells only need a new pose when zoom changes the rendered vent relief.
    /// </summary>
    public void SampleBed(MicrobeWorldSimulation simulation, BiomeType biome, Vector3 anchor, float bedDepth)
    {
        surface = biome == BiomeType.Vents ?
            (simulation.CameraFollowSystem.Camera as MicrobeCamera)?.VentSurface : null;
        float relief = surface?.ReliefScale ?? 0;
        ReliefChanged = sampledRelief != relief;
        if (sampledAnchor == anchor && !ReliefChanged)
            return;

        sampledAnchor = anchor;
        sampledRelief = relief;
        depth = bedDepth;
        walls = simulation.MicrobeTerrainSystem.Walls;
        if (biome != BiomeType.Vents && walls.Pool == null)
        {
            walls = null;
            tilt = Quaternion.Identity;
            return;
        }

        if (surface != null)
            Sample(anchor, out depth);

        // A positive depth gradient points downhill. Use the same one-unit offsets as TidePoolRocks.
        var normal = new Vector3(Slope(Vector3.Right), 1, Slope(Vector3.Back)).Normalized();
        tilt = new Quaternion(Vector3.Up, normal);

        float Slope(Vector3 axis)
        {
            bool before = Sample(anchor - axis, out float start);
            bool after = Sample(anchor + axis, out float end);
            if (before && after)
                return (end - start) * 0.5f;

            // At a fissure or bank use only the supported side of the cell.
            if (before)
                return depth - start;

            return after ? end - depth : 0;
        }
    }

    public Vector3 ContactPoint(Vector3 point)
    {
        Sample(point, out var distance);
        return new Vector3(point.X, -distance, point.Z);
    }

    public void Update(Node parent, Entity owner, Entity[]? members, float progress)
    {
        float settled = MathUtils.SmoothStep(progress);
        var rotation = new Basis(Quaternion.Identity.Slerp(tilt, settled));
        var centre = sampledAnchor + Vector3.Down * (depth * settled);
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
            {
                outline.Mesh = membrane.Mesh;
                if (i == 0)
                    underside = -membrane.Mesh.GetAabb().Position.Y;
            }

            var original = graphics.Transform;
            outline.Transform = original * membrane.Transform;
            outline.Visible = graphics.Visible;

            // Rest the underside on the bed, leaving room for fibres to reach down from the flanks.
            if (i == 0)
                centre += rotation.Y * (Math.Min(depth, underside * original.Basis.Y.Length()) * settled);

            // Turn the whole colony about its anchor, preserving each member's heading and local scale.
            var offset = rotation * (original.Origin - sampledAnchor);
            graphics.Transform = new Transform3D(rotation * original.Basis, centre + offset);
        }
    }

    public void Clear()
    {
        sampledAnchor = Vector3.Inf;
        walls = null;
        surface = null;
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

    private bool Sample(Vector3 point, out float result)
    {
        if (walls == null)
        {
            result = depth;
            return true;
        }

        if (walls.Pool is { } pool)
            return PilusAttachment.TryGetPoolDepth(pool, point, walls.PoolHeightAt(point), out result);

        return PilusAttachment.TryGetVentDepth(point, surface?.HeightOffset(point) ?? 0, out result);
    }
}
