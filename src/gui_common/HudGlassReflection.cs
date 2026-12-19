using System;
using Godot;

/// <summary>
///   Positions the HUD glass reflection relative to the pointer on each panel.
/// </summary>
internal static class HudGlassReflection
{
    private static readonly StringName ViewOffsetParameter = new("viewOffset");

    public static void Update(Control surface, ShaderMaterial material, ref Vector2 previousOffset)
    {
        // A finite viewing distance keeps movement gentle even on ultrawide screens.
        var plane = surface.GetViewport().GetParent() as CockpitPanel ?? surface;
        var offset = (plane.GetLocalMousePosition() - plane.Size * 0.5f) / MathF.Max(plane.Size.X, 1);
        var direction = offset / MathF.Sqrt(1 + offset.LengthSquared());
        if (previousOffset.IsEqualApprox(direction))
            return;

        previousOffset = direction;
        material.SetShaderParameter(ViewOffsetParameter, direction);
    }
}
