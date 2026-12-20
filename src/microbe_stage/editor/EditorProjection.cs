using System;
using Godot;

/// <summary>
///   The editor keeps its original focus, modal and tooltip hierarchy. Only the canvas items of
///   the fixed panels are composited into the cockpit texture. The grid and dialogs stay in the window.
/// </summary>
internal sealed class EditorProjection : IDisposable
{
    private static readonly StringName Pointer = new("pointer");
    private static readonly StringName StackBounds = new("stack_bounds");
    private static readonly StringName StackFade = new("stack_fade");

    private readonly Control[] panels;
    private readonly Rid[] layers;
    private readonly CellEditorComponent editor;
    private readonly ShaderMaterial shader = new()
    {
        Shader = GD.Load<Shader>("res://shaders/CockpitPerspective.gdshader"),
    };

#pragma warning disable CA2213 // Controls and viewport are owned by the scene.
    private readonly ScrollContainer stack;
    private readonly VScrollBar rail;

    private readonly SubViewport view = new()
    {
        TransparentBg = true,
        Disable3D = true,
        GuiDisableInput = true,
        RenderTargetUpdateMode = SubViewport.UpdateMode.WhenVisible,
    };

#pragma warning restore CA2213

    private string? accent;
    private bool lighting;
    private Vector3 pointer;
    private float height = 1;

    public EditorProjection(CellEditorComponent editor, Control[] panels, ScrollContainer stack)
    {
        this.editor = editor;
        this.stack = stack;
        rail = stack.GetVScrollBar();
        stack.VisibilityChanged += UpdateFade;
        stack.Resized += UpdateFade;
        rail.Resized += UpdateFade;
        rail.Changed += UpdateFade;
        rail.ValueChanged += _ => UpdateFade();
        this.panels = panels;
        layers = new Rid[panels.Length];
        var surface = new TextureRect
        {
            Name = "EditorGlass",
            Material = shader,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        };
        editor.AddChild(surface);
        editor.MoveChild(surface, 0);
        surface.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        surface.AddChild(view);
        surface.Texture = view.GetTexture();
        for (int i = 0; i < layers.Length; ++i)
        {
            layers[i] = RenderingServer.CanvasItemCreate();
            RenderingServer.CanvasItemSetParent(layers[i], view.World2D.Canvas);
        }

        editor.VisibilityChanged += SyncVisibility;
        editor.GetViewport().SizeChanged += Resize;
        editor.TreeExiting += Disconnect;
        editor.Resized += RefreshTransform;
        foreach (var panel in panels)
            panel.Resized += RefreshTransform;

        Resize();
        SyncVisibility();
    }

    public void Dispose()
    {
        foreach (var layer in layers)
            RenderingServer.FreeRid(layer);

        shader.Dispose();
    }

    public void Update(Control panel, double delta)
    {
        var settings = Settings.Instance;
        if (lighting != settings.GUILightEffectsEnabled || accent != settings.InterfaceAccent.Value)
        {
            lighting = settings.GUILightEffectsEnabled;
            accent = settings.InterfaceAccent.Value;
            shader.SetShaderParameter("lighting", lighting);
            shader.SetShaderParameter("accent", Color.FromString(accent, Colors.SkyBlue));
        }

        var point = panel.GetLocalMousePosition();
        var next = new Vector3(point.X / panel.Size.X, point.Y / panel.Size.Y,
            Math.Min(1, pointer.Z + (float)delta * 7));
        if (pointer != next)
        {
            pointer = next;
            shader.SetShaderParameter(Pointer, pointer);
        }
    }

    public void AlignControls(Vector2 point)
    {
        var size = editor.Size;
        if (size.X <= 0 || size.Y <= 0)
            return;

        // At a fixed pointer X the cockpit projection is a vertical scale around the horizon.
        // Apply that exact transform to native hit testing, keeping the render source flat.
        float next = CockpitPanel.ProjectPoint(new Vector2(point.X, size.Y), size).Y * 2 / size.Y - 1;
        if (height == next)
            return;

        height = next;
        RefreshTransform();
        editor.GetViewport().UpdateMouseCursorState();
    }

    private void RefreshTransform()
    {
        if (!editor.IsVisibleInTree())
            return;

        var size = editor.Size;
        for (int i = 0; i < panels.Length; ++i)
        {
            var panel = panels[i];
            var origin = panel.Position;
            panel.PivotOffset = new Vector2(0, size.Y * 0.5f - origin.Y);
            panel.Scale = new Vector2(1, height);

            // Counteract only the hit-test transform in the render tree. The control itself can
            // redraw or update its canvas transform at any time during layout and transitions.
            var flat = new Transform2D(0, origin);
            RenderingServer.CanvasItemSetTransform(layers[i], flat * panel.GetTransform().AffineInverse());
        }
    }

    private void Disconnect()
    {
        editor.GetViewport().SizeChanged -= Resize;
    }

    private void Resize()
    {
        var scale = editor.GetViewport().GetFinalTransform().Scale;
        view.Size = (Vector2I)(editor.Size * scale).Ceil().Max(Vector2.One * 2);
        view.CanvasTransform = Transform2D.Identity.Scaled(scale);
        RefreshTransform();
        UpdateFade();
    }

    private void UpdateFade()
    {
        if (!stack.IsVisibleInTree() || rail.MaxValue <= rail.Page || editor.Size.Y <= 0)
        {
            shader.SetShaderParameter(StackFade, Vector2.Zero);
            return;
        }

        // The shader samples the flat texture. Remove the pointer-dependent hit-test scale.
        var left = panels[0];
        var start = left.Position + left.GetGlobalTransform().AffineInverse() * stack.GlobalPosition;
        var end = (start + stack.Size) / editor.Size;
        start.X += rail.Size.X;
        start /= editor.Size;
        shader.SetShaderParameter(StackBounds, new Vector4(start.X, start.Y, end.X, end.Y));
        const float depth = 38;
        var fade = new Vector2((float)rail.Value, (float)(rail.MaxValue - rail.Page - rail.Value));
        shader.SetShaderParameter(StackFade, fade.Clamp(Vector2.Zero, Vector2.One * depth) / editor.Size.Y);
    }

    private void SyncVisibility()
    {
        bool active = editor.IsVisibleInTree();
        for (int i = 0; i < panels.Length; ++i)
        {
            var panel = panels[i];
            if (!active)
            {
                panel.Scale = Vector2.One;
                panel.PivotOffset = Vector2.Zero;
            }

            var parent = active ? layers[i] : panel.GetParent<CanvasItem>().GetCanvasItem();
            RenderingServer.CanvasItemSetParent(panel.GetCanvasItem(), parent);
        }

        if (active)
        {
            height = 0;
            AlignControls(editor.GetLocalMousePosition());
        }
    }
}
