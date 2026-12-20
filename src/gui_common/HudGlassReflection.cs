using Godot;

/// <summary>
///   Positions the HUD glass reflection in the same coordinate system across all instrument viewports.
/// </summary>
internal static class HudGlassReflection
{
    private static readonly StringName ViewOffsetParameter = new("viewOffset");

    private static readonly StringName PaneParameter = new("hudPane");

    public static void Update(Control surface, ShaderMaterial material,
        ref (Vector2 Direction, Vector4 Pane) previousOffset)
    {
        var plane = surface.GetViewport().GetParent() as CockpitPanel;
        var viewport = (plane ?? surface).GetViewport();
        var size = viewport.GetVisibleRect().Size;
        var direction = viewport.GetMousePosition() / size - Vector2.One * 0.5f;
        var rect = plane?.GetGlobalRect() ?? viewport.GetVisibleRect();
        var pane = new Vector4(rect.Position.X / size.X, rect.Position.Y / size.Y,
            rect.Size.X / size.X, rect.Size.Y / size.Y);
        if (previousOffset.Direction.IsEqualApprox(direction) && previousOffset.Pane.IsEqualApprox(pane))
            return;

        previousOffset = (direction, pane);
        material.SetShaderParameter(ViewOffsetParameter, direction);
        material.SetShaderParameter(PaneParameter, pane);
    }
}
