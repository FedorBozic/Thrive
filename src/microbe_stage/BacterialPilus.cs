using Godot;

/// <summary>
///   One attachment fibre. The cell supplies its position and orientation independently of
///   the inherited shaft and tip profile. All copies use the same undeformed mesh.
/// </summary>
public partial class BacterialPilus : MeshInstance3D
{
    // Model units before the organelle and cell scales. The longest tip reaches the end
    // of the current contact cylinder, 3.3 membrane units from the root.
    public const float EditorReach = 4.4f * Constants.DEFAULT_HEX_SIZE;

    private static readonly StringName ProfileParameter = new("pilusProfile");

    public void Configure(uint origin)
    {
        // Two bits select the family. Preserve handedness, bend, fibre radius and the spacing
        // of the surface ribs even when a descendant changes shape or adds another copy.
        float bend = 0.80f + (origin >> 3 & 511) * (0.20f / 511);
        float radius = 0.072f + (origin >> 12 & 1023) * (0.024f / 1023);
        float pitch = 0.18f + (origin >> 22) * (0.10f / 1023);
        var profile = new Vector4(origin & 3, (origin & 4) == 0 ? bend : -bend, radius, pitch);
        ((ShaderMaterial)MaterialOverride).SetShaderParameter(ProfileParameter, profile);
    }
}
