using System;
using System.Collections.Generic;
using Components;
using Godot;
using Xoshiro.PRNG32;

/// <summary>
///   An empty membrane left beside a suspended aggregate. The chunk owns its motion,
///   collisions and lifetime. The scene path preserves the tear when reloading.
/// </summary>
public partial class GhostMembrane : MeshInstance3D
{
    internal const string IntactPath = "res://src/microbe_stage/GhostMembrane.tscn";
    internal const string LysedPath = "res://src/microbe_stage/LysedGhostMembrane.tscn";
    internal const float Damping = 0.85f;
    internal const float Density = 120;

    private static readonly List<ChunkConfiguration.ChunkScene> Forms = [new(IntactPath), new(LysedPath)];

    private bool wireframeMode;

    public override void _Process(double delta)
    {
        bool enabled = GetViewport().GetCamera3D() is MicrobeCamera { WireframeMode: true };
        if (wireframeMode == enabled)
            return;

        wireframeMode = enabled;
        SetInstanceShaderParameter("wireframeMode", enabled);
    }

    internal static ChunkConfiguration? For(ParticulateOrganics.Deposit site)
    {
        // Half of full-sized flocs retain a shell. Keep this draw separate from the
        // particle geometry, snow choice and chunk variant. Small remnants rarely do.
        var random = new XoShiRo128starstar(~site.Key);
        if (random.NextDouble() >= 0.5 * Math.Min(1, site.Biomass))
            return null;

        // Sinking or retained POM can arrive in water with no resident donors. Only
        // these fallback shells need a generic size and a cached sphere shape.
        float radius = 0.8f + 0.05f * random.Next(9);
        return new ChunkConfiguration
        {
            Name = "MEMBRANE",
            Meshes = Forms,
            Radius = radius,
            ChunkScale = radius,
            PhysicsDensity = Density,
            DespawnMode = ChunkConfiguration.ChunkDespawnMode.Timed,
        };
    }

    internal static float CurrentResponse(in ChunkConfiguration shell)
    {
        // The current system applies a force. Balance drag at the cloud's reference drift
        // speed for every shell size, leaving collisions free to push the shell away.
        float radius = shell.Radius;
        float mass = 4 * MathF.PI / 3 * radius * radius * radius * shell.PhysicsDensity;
        return CurrentResponse(mass);
    }

    internal static float CurrentResponse(float mass)
    {
        return mass * Damping * CompoundCloudPlane.ReferenceDrift / Constants.MAX_FORCE_APPLIED_BY_CURRENTS;
    }

    internal void Apply(in GhostMembraneSource source)
    {
        var shape = source.Shape;
        var material = (ShaderMaterial)MaterialOverride;
        Mesh = shape.GeneratedMesh;
        material.SetShaderParameter("donorRadius", shape.Radius);
        material.SetShaderParameter("tint", source.Tint);
        material.SetShaderParameter("membranePigment", source.Surface);

        // Use an actual perimeter point and the local thickness for narrow and concave bodies.
        var (site, normal) = Membrane.CalculateRupture(shape, 0.37f);
        material.SetShaderParameter("ruptureSite", new Vector4(site.X, site.Y, normal.X, normal.Y));
    }
}
