using Godot;

/// <summary>
///   Projects instruments onto one screen-wide curve and maps pointer events back onto its flat controls.
/// </summary>
public partial class CockpitPanel : TextureRect
{
    private const float Curvature = 0.16f;

    private static readonly StringName PointerParameter = new("pointer");

    private Vector4 pane;
    private Vector3 pointer;
    private string? accent;
    private bool lighting;
    private bool hovering;

#pragma warning disable CA2213 // Scene children
    private SubViewport view = null!;
    private Control content = null!;
#pragma warning restore CA2213

    [Export]
    public bool RightSide { get; set; }

    [Export]
    public bool Overlay { get; set; }

    internal Control? HoveredControl => view.GuiGetHoveredControl();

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
        float centre = panel.Size.X * (0.5f - panel.pane.X) / panel.pane.Z;
        if (centre > min.X && centre < max.X)
        {
            bounds = bounds.Expand(panel.Project(new Vector2(centre, min.Y)));
            bounds = bounds.Expand(panel.Project(new Vector2(centre, max.Y)));
        }

        return panel.GetGlobalTransformWithCanvas() * bounds.Expand(panel.Project(max));
    }

    public static float InverseY(Vector2 point, Vector2 screen)
    {
        float middle = screen.Y * 0.5f;
        return middle + (point.Y - middle) / HeightAt(point.X / screen.X);
    }

    public static Vector2 ProjectPoint(Vector2 point, Vector2 screen)
    {
        float middle = screen.Y * 0.5f;
        return new Vector2(point.X, middle + (point.Y - middle) * HeightAt(point.X / screen.X));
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
        MouseEntered += () => hovering = true;
        MouseExited += () => hovering = false;
        ResizeView();

        SetNotifyTransform(true);
        if (Overlay)
        {
            foreach (var node in view.GetChildren())
            {
                if (node is Control child)
                    child.VisibilityChanged += SyncOverlay;
            }

            SyncOverlay();
        }
        else if (!RightSide)
        {
            content.Connect(Control.SignalName.MinimumSizeChanged, Callable.From(SyncLayout));
            content.Connect(CanvasItem.SignalName.VisibilityChanged, Callable.From(SyncLayout));
            SyncLayout();
        }
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree())
            return;

        var settings = Settings.Instance;
        if (lighting != settings.GUILightEffectsEnabled || accent != settings.InterfaceAccent.Value)
        {
            lighting = settings.GUILightEffectsEnabled;
            accent = settings.InterfaceAccent.Value;
            var shader = (ShaderMaterial)Material;
            shader.SetShaderParameter("lighting", lighting);
            shader.SetShaderParameter("accent", Color.FromString(accent, Colors.SkyBlue));
        }

        if (!lighting || (!hovering && pointer.Z == 0))
            return;

        // Keep the light at its last location during the fade out.
        var position = hovering ? GetViewport().GetMousePosition() / GetViewportRect().Size :
            new Vector2(pointer.X, pointer.Y);
        float strength = System.Math.Clamp(pointer.Z + (float)delta * (hovering ? 7 : -7), 0, 1);
        var next = new Vector3(position.X, position.Y, strength);
        if (pointer == next)
            return;

        pointer = next;
        ((ShaderMaterial)Material).SetShaderParameter(PointerParameter, pointer);
    }

    public override bool _HasPoint(Vector2 point)
    {
        var source = Unproject(point);
        if (!new Rect2(Vector2.Zero, Size).HasPoint(source))
            return false;

        if (Overlay)
            return content.Visible && content._HasPoint(source - content.Position);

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

    public override void _Notification(int what)
    {
        if (what == NotificationTransformChanged && IsNodeReady())
            UpdateProjection();
    }

    private static float HeightAt(float fraction)
    {
        float x = 2 * fraction - 1;
        return 1 - Curvature * System.MathF.Max(0, 1 - x * x);
    }

    private void SyncOverlay()
    {
        foreach (var node in view.GetChildren())
        {
            if (node is Control { Visible: true })
            {
                Show();
                return;
            }
        }

        Hide();
    }

    private void UpdateProjection()
    {
        if (Size.X <= 0 || Size.Y <= 0)
            return;

        var screen = GetViewportRect().Size;
        var rect = GetGlobalTransformWithCanvas() * new Rect2(Vector2.Zero, Size);
        pane = new Vector4(rect.Position.X / screen.X, rect.Position.Y / screen.Y,
            rect.Size.X / screen.X, rect.Size.Y / screen.Y);
        var shader = (ShaderMaterial)Material;
        shader.SetShaderParameter("pane", pane);
        shader.SetShaderParameter("logical_height", Size.Y);
        shader.SetShaderParameter("curvature", Curvature);
    }

    private void ResizeView()
    {
        // Render at window pixel density while preserving the logical GUI coordinates for layout and input.
        var logicalSize = (Vector2I)Size.Ceil().Max(Vector2.One);
        var density = GetViewport().GetFinalTransform().Scale;
        UpdateProjection();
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
        if (pane.W <= 0)
            return point;

        float horizon = (0.5f - pane.Y) * Size.Y / pane.W;
        float height = HeightAt(pane.X + point.X * pane.Z / Size.X);
        return new Vector2(point.X, horizon + (point.Y - horizon) * height);
    }

    private Vector2 Unproject(Vector2 point)
    {
        if (pane.W <= 0 || Size.X <= 0)
            return point;

        float horizon = (0.5f - pane.Y) * Size.Y / pane.W;
        float height = HeightAt(pane.X + point.X * pane.Z / Size.X);
        return new Vector2(point.X, horizon + (point.Y - horizon) / height);
    }
}
