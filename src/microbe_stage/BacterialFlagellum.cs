using System;
using System.Collections.Generic;
using Godot;

/// <summary>
///   A single inherited system drives all its motors with a shared mesh and material. Distances are in model space,
///   before the normal organelle and cell scales. Only the filament responds to the length upgrade.
/// </summary>
public partial class BacterialFlagellum : Node3D
{
    public const float DefaultLength = 4.8f;

    private const float HookAndTip = 0.8f;

    private static readonly StringName CoilParameter = new("coil");
    private static readonly StringName LengthParameter = new("filamentLength");
    private static readonly StringName CellX = new("cellX");
    private static readonly StringName CellY = new("cellY");
    private static readonly StringName CellZ = new("cellZ");

    private readonly List<MeshInstance3D> motors = new();

#pragma warning disable CA2213
    [Export]
    private MeshInstance3D motor = null!;
#pragma warning restore CA2213

    internal IReadOnlyList<MeshInstance3D> Motors => motors;

    public static float RelativeLength(float upgrade)
    {
        // Keep the existing range, with the same length for an absent upgrade and an explicit zero.
        return 1 + Math.Clamp(upgrade, Constants.FLAGELLA_MIN_UPGRADE_LENGHT, Constants.FLAGELLA_MAX_UPGRADE_LENGHT)
            * (Constants.FLAGELLA_MAX_UPGRADE_VISUAL_LENGTH / Constants.FLAGELLA_MIN_UPGRADE_VISUAL_LENGTH);
    }

    public static float EditorReach(IReadOnlyOrganelleUpgrades? upgrades)
    {
        var level = (upgrades?.CustomUpgradeData as FlagellumUpgrades)?.LengthFraction ?? 0;
        return (HookAndTip + DefaultLength * RelativeLength(level)) * Constants.DEFAULT_HEX_SIZE;
    }

    public void Configure(uint origin, IReadOnlyOrganelleUpgrades? upgrades)
    {
        var material = (ShaderMaterial)motor.MaterialOverride;
        if (motors.Count == 0)
            motors.Add(motor);

        // As for thylakoids, the low two bits of the system origin select the family. Vary pitch,
        // coil radius and filament gauge within each family. Every motor inherits the same dimensions.
        float pitch = 0.94f + (origin >> 2 & 1023) * (0.12f / 1023);
        float width = 0.92f + (origin >> 12 & 1023) * (0.16f / 1023);
        float gauge = 0.052f + (origin >> 22) * (0.014f / 1023);
        var coil = (origin & 3) switch
        {
            0 => new Vector4(0.39f, 0.39f, 2.68f, gauge), // Open coil
            1 => new Vector4(0.21f, 0.21f, 1.29f, gauge), // Tight coil
            2 => new Vector4(0.48f, 0.09f, 2.08f, gauge), // Tapered
            _ => new Vector4(0.09f, 0.48f, 2.32f, gauge), // Flared
        };

        material.SetShaderParameter(CoilParameter, coil * new Vector4(width, width, pitch, 1));

        SetLength((upgrades?.CustomUpgradeData as FlagellumUpgrades)?.LengthFraction ?? 0);
    }

    public void Arrange(MembranePointData data, FlagellarDistribution distribution, Membrane? membrane = null)
    {
        var poses = data.FlagellarLayout(distribution);
        while (motors.Count < poses.Length)
        {
            var extra = new MeshInstance3D
            {
                Mesh = motor.Mesh,
                MaterialOverride = motor.MaterialOverride,
                CustomAabb = motor.CustomAabb,
                CastShadow = motor.CastShadow,
            };
            AddChild(extra);
            motors.Add(extra);
        }

        while (motors.Count > poses.Length)
        {
            motors[^1].QueueFree();
            motors.RemoveAt(motors.Count - 1);
        }

        membrane?.RegisterFlagellarMaterial((ShaderMaterial)motor.MaterialOverride);
        for (int i = 0; i < poses.Length; ++i)
        {
            if (membrane == null)
            {
                motors[i].Transform = poses[i];
            }
            else
            {
                membrane.RegisterFlagellarMotor(motors[i], poses[i]);
            }
        }
    }

    public void SetLength(float upgrade)
    {
        float length = DefaultLength * RelativeLength(upgrade);
        ((ShaderMaterial)motor.MaterialOverride).SetShaderParameter(LengthParameter, length);

        // The undeformed cylinder doesn't cover the moving tip. Include the motor, hook and full sweep.
        var bounds = new Aabb(-0.62f, -0.62f, -length - HookAndTip, 1.24f, 1.24f, length + HookAndTip + 0.2f);
        foreach (var mesh in motors)
            mesh.CustomAabb = bounds;
    }

    internal static void SetMotorFrame(MeshInstance3D mesh, Transform3D frame)
    {
        // The motor shader needs the cell axes in motor space, including the model scale.
        // Only flexible bodies need to update these after placement.
        mesh.Transform = frame;
        var basis = frame.Basis.Inverse();
        mesh.SetInstanceShaderParameter(CellX, new Vector4(basis.X.X, basis.X.Y, basis.X.Z, frame.Origin.X));
        mesh.SetInstanceShaderParameter(CellY, new Vector4(basis.Y.X, basis.Y.Y, basis.Y.Z, frame.Origin.Y));
        mesh.SetInstanceShaderParameter(CellZ, new Vector4(basis.Z.X, basis.Z.Y, basis.Z.Z, frame.Origin.Z));
    }
}
