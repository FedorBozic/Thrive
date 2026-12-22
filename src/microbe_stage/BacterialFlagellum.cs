using System;
using Godot;

/// <summary>
///   A shared tube is shaped by the material on each bacterial flagellum. Distances are in model space,
///   before the normal organelle and cell scales. Only the filament responds to the length upgrade.
/// </summary>
public partial class BacterialFlagellum : MeshInstance3D
{
    public const float DefaultLength = 4.8f;

    private const float HookAndTip = 0.8f;

    private static readonly StringName CoilParameter = new("coil");
    private static readonly StringName PhaseParameter = new("initialPhase");
    private static readonly StringName LengthParameter = new("filamentLength");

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

    public void Configure(uint origin, Hex position, IReadOnlyOrganelleUpgrades? upgrades)
    {
        var material = (ShaderMaterial)MaterialOverride;

        // As for thylakoids, the low two bits of the system origin select the family. Vary pitch,
        // coil radius and filament gauge within each family. Every copy inherits the same dimensions.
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

        // Offset sister motors without drawing from a simulation random stream.
        material.SetShaderParameter(PhaseParameter, (position.Q * 2.4f + position.R * 1.7f) % MathF.Tau);
        SetLength((upgrades?.CustomUpgradeData as FlagellumUpgrades)?.LengthFraction ?? 0);
    }

    public void SetLength(float upgrade)
    {
        float length = DefaultLength * RelativeLength(upgrade);
        ((ShaderMaterial)MaterialOverride).SetShaderParameter(LengthParameter, length);

        // The undeformed cylinder doesn't cover the moving tip. Include the motor, hook and full sweep.
        CustomAabb = new Aabb(-0.62f, -0.62f, -length - HookAndTip, 1.24f, 1.24f, length + HookAndTip + 0.2f);
    }
}
