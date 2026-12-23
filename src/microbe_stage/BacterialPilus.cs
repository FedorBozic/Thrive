using System;
using System.Collections.Generic;
using Godot;

/// <summary>
///   All fibres of one bacterial system share a shaft and tip profile, independent of their distribution.
/// </summary>
public partial class BacterialPilus : BacterialAppendage
{
    // The collar and end pad each occupy 0.3 model units. The same reach sets the shader,
    // editor framing and the end of the contact cylinder.
    public const float EditorReach = 2.2f * Constants.DEFAULT_HEX_SIZE;

    private static readonly StringName LengthParameter = new("shaftLength");
    private static readonly StringName ProfileParameter = new("pilusProfile");

    // Published on the main thread before shape creation. Physics only reads the immutable rest
    // poses and never queries the scene tree, the generated mesh or its main-thread layout cache.
    internal ReadOnlyMemory<Transform3D> RestPoses { get; private set; }

    public void Configure(uint origin)
    {
        // Two bits select the family. Preserve handedness, bend, fibre radius and the spacing
        // of the surface ribs even when a descendant changes shape or adds another copy.
        float bend = 0.80f + (origin >> 3 & 511) * (0.20f / 511);
        float radius = 0.040f + (origin >> 12 & 1023) * (0.012f / 1023);
        float pitch = 0.18f + (origin >> 22) * (0.10f / 1023);
        var profile = new Vector4(origin & 3, (origin & 4) == 0 ? bend : -bend, radius, pitch);
        Material.SetShaderParameter(ProfileParameter, profile);
        Material.SetShaderParameter(LengthParameter, EditorReach / Constants.DEFAULT_HEX_SIZE - 0.6f);
    }

    public void Arrange(MembranePointData data, PilusUpgrades settings, FlagellarDistribution? motors = null,
        Membrane? membrane = null)
    {
        RestPoses = data.PilusLayout(settings, motors);
        Place(RestPoses.Span, membrane, true);
    }

    internal override void Apply(MembranePointData data, uint origin, IReadOnlyOrganelleUpgrades? upgrades,
        IReadOnlyList<IReadOnlyPositionedOrganelle> systems, Membrane? membrane = null)
    {
        Configure(origin);

        // Look up the installed system before placing any fibres. A null distribution means
        // there is no motor, whereas the default distribution has one rear motor.
        FlagellarDistribution? motors = null;
        for (int i = 0; i < systems.Count; ++i)
        {
            if (!systems[i].Definition.HasMovementComponent)
                continue;

            motors = (systems[i].Upgrades?.CustomUpgradeData as FlagellumUpgrades)?.Distribution ??
                default(FlagellarDistribution);
            break;
        }

        Arrange(data, PilusUpgrades.From(upgrades), motors, membrane);
    }
}
