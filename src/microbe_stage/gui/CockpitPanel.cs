using Godot;

/// <summary>
///   Projects a side instrument about its vertical axis and maps pointer events back onto its flat controls.
/// </summary>
public partial class CockpitPanel : TextureRect
{
    private const float EDGE_RATIO = 0.82f;

#pragma warning disable CA2213 // Scene children
    private SubViewport view = null!;
    private Control content = null!;
#pragma warning restore CA2213

    [Export]
    public bool RightSide { get; set; }

    /// <summary>
    ///   Bounds for overlays that draw in the main HUD rather than inside the instrument viewport.
    /// </summary>
    public static Rect2 GetHudRect(Control control)
    {
        var rect = control.GetGlobalRect();
        if (control.GetViewport().GetParent() is not CockpitPanel panel)
            return rect;

        var min = rect.Position;
        var max = rect.End;
        var bounds = new Rect2(panel.Project(min), Vector2.Zero);
        bounds = bounds.Expand(panel.Project(new Vector2(max.X, min.Y)));
        bounds = bounds.Expand(panel.Project(new Vector2(min.X, max.Y)));
        return panel.GetGlobalTransformWithCanvas() * bounds.Expand(panel.Project(max));
    }

    public override void _Ready()
    {
        view = GetChild<SubViewport>(0);
        content = view.GetChild<Control>(0);
        Texture = view.GetTexture();
        Connect(Control.SignalName.Resized, Callable.From(ResizeView));
        GetViewport().Connect(Viewport.SignalName.SizeChanged, Callable.From(ResizeView));
        Connect(Control.SignalName.MouseEntered, Callable.From(view.NotifyMouseEntered));
        Connect(Control.SignalName.MouseExited, Callable.From(view.NotifyMouseExited));
        ResizeView();

        var material = (ShaderMaterial)Material;
        material.SetShaderParameter("right_side", RightSide);
        material.SetShaderParameter("edge_ratio", EDGE_RATIO);

        if (!RightSide)
        {
            content.Connect(Control.SignalName.MinimumSizeChanged, Callable.From(SyncLayout));
            content.Connect(CanvasItem.SignalName.VisibilityChanged, Callable.From(SyncLayout));
            SyncLayout();
        }
    }

    public override bool _HasPoint(Vector2 point)
    {
        var source = Unproject(point);
        if (!new Rect2(Vector2.Zero, Size).HasPoint(source))
            return false;

        if (!RightSide)
            return true;

        // The status cluster has open water between its instruments.
        for (int i = 0; i < content.GetChildCount(); ++i)
        {
            if (content.GetChild(i) is Control instrument && instrument.Visible &&
                instrument.GetRect().HasPoint(source))
            {
                return true;
            }
        }

        return false;
    }

    public override void _GuiInput(InputEvent input)
    {
        // Godot supplies positional events in container coordinates. Forward a private copy so the
        // original event keeps its screen coordinates for the rest of the HUD.
        switch (input)
        {
            case InputEventMouse mouse:
            {
                using var mapped = (InputEventMouse)mouse.Duplicate();
                mapped.Position = Unproject(mouse.Position);
                mapped.GlobalPosition = mapped.Position;
                if (mapped is InputEventMouseMotion motion && mouse is InputEventMouseMotion original)
                    motion.Relative = mapped.Position - Unproject(mouse.Position - original.Relative);

                view.PushInput(mapped, true);
                return;
            }

            case InputEventScreenTouch touch:
            {
                using var mapped = (InputEventScreenTouch)touch.Duplicate();
                mapped.Position = Unproject(touch.Position);
                view.PushInput(mapped, true);
                return;
            }

            case InputEventScreenDrag drag:
            {
                using var mapped = (InputEventScreenDrag)drag.Duplicate();
                mapped.Position = Unproject(drag.Position);
                mapped.Relative = mapped.Position - Unproject(drag.Position - drag.Relative);
                view.PushInput(mapped, true);
                return;
            }

            default:
                view.PushInput(input, true);
                return;
        }
    }

    private void ResizeView()
    {
        // Render at window pixel density while preserving the logical GUI coordinates for layout and input.
        var logicalSize = (Vector2I)Size.Ceil().Max(Vector2.One);
        var density = GetViewport().GetFinalTransform().Scale;
        view.Size2DOverride = logicalSize;
        view.Size = (Vector2I)(Size * density).Ceil().Max(Vector2.One * 2);
    }

    private void SyncLayout()
    {
        CustomMinimumSize = content.GetCombinedMinimumSize();
        Visible = content.Visible;
    }

    private Vector2 Project(Vector2 point)
    {
        float x = RightSide ? Size.X - point.X : point.X;
        float denominator = EDGE_RATIO + (1 - EDGE_RATIO) * x / Size.X;
        var projected = new Vector2(x / denominator,
            Size.Y * 0.5f + (point.Y - Size.Y * 0.5f) * EDGE_RATIO / denominator);
        return RightSide ? new Vector2(Size.X - projected.X, projected.Y) : projected;
    }

    private Vector2 Unproject(Vector2 point)
    {
        if (Size.X <= 0)
            return point;

        float x = RightSide ? Size.X - point.X : point.X;
        float height = 1 - (1 - EDGE_RATIO) * x / Size.X;
        var source = new Vector2(x * EDGE_RATIO / height, Size.Y * 0.5f + (point.Y - Size.Y * 0.5f) / height);
        return RightSide ? new Vector2(Size.X - source.X, source.Y) : source;
    }
}
