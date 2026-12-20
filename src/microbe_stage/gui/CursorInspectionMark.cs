using System;
using Arch.Core;
using Arch.Core.Extensions;
using Components;
using Godot;

/// <summary>
///   Positions the inspection glass every rendered frame, independently of the sampling interval.
/// </summary>
public partial class CursorInspectionMark : Node2D
{
    private static readonly Color Ink = new(0.025f, 0.065f, 0.08f, 0.54f);
    private static readonly Color Light = new(0.76f, 0.94f, 0.94f, 0.78f);

    private Entity target = Entity.Null;
    private bool hasReadings;
    private bool cell;
    private float radius;
    private float side;
    private float reveal;
    private Vector2 leaderEnd;

    public void SetReadings(Entity nearest, bool populated)
    {
        if (!hasReadings || nearest != target)
            reveal = 0;

        target = nearest;
        hasReadings = populated;
        cell = nearest != Entity.Null && nearest.Has<CellProperties>();
    }

    public void Track(Camera3D camera, MouseHoverPanel panel, Control healthBar, bool active, float delta)
    {
        if (!active || !hasReadings)
        {
            Hide();
            return;
        }

        var viewport = GetViewport();
        var pointer = viewport.GetMousePosition();
        var bounds = viewport.GetVisibleRect();
        if (!bounds.HasPoint(pointer) || viewport.GuiGetHoveredControl()?.MouseFilter == Control.MouseFilterEnum.Stop)
        {
            Hide();
            return;
        }

        var toLocal = GetParent<Control>().GetGlobalTransformWithCanvas().AffineInverse();
        var centre = pointer;
        radius = target == Entity.Null ? 13 + 5 * (1 - reveal) : 6;
        if (target != Entity.Null)
        {
            if (!target.IsAliveAndHas<WorldPosition>())
            {
                Hide();
                return;
            }

            var instance = target.TryGet<SpatialInstance>(out var spatial) ? spatial.GraphicalInstance : null;
            var point = instance?.GlobalPosition ?? target.Get<WorldPosition>().Position;
            centre = camera.UnprojectPosition(point);
            if (camera.IsPositionBehind(point) || !bounds.HasPoint(centre))
            {
                Hide();
                return;
            }

            if (cell)
            {
                var edge = camera.UnprojectPosition(point + camera.GlobalBasis.X * target.Get<CellProperties>().Radius);
                radius = MathF.Max(10, (toLocal * edge).DistanceTo(toLocal * centre) + 5);
            }

            if (Settings.Instance.ChromaticEnabled)
                centre = ScreenUtils.InverseBarrelDistortion(centre, Settings.Instance.ChromaticAmount, bounds.Size);
        }

        Position = toLocal * centre;
        if (!Visible)
            reveal = 0;

        // Fade the instrument in without easing its tracking position.
        reveal = MathF.Min(1, reveal + delta * 8);
        Modulate = Colors.White with { A = float.Lerp(0.35f, 1, reveal) };
        var space = toLocal * bounds;
        var size = panel.GetCombinedMinimumSize();
        if (!panel.Size.IsEqualApprox(size))
            panel.Size = size;

        float reach = radius + (target == Entity.Null || cell ? 42 : 13) + 3 * (1 - reveal);
        side = Position.X + reach + size.X + 4 <= space.End.X ? 1 : -1;
        float x = side > 0 ? reach : -reach - size.X;
        float anchorX = Position.X + side * reach;
        float anchorHeight = target == Entity.Null || cell ? 18 : 9;
        float lift = cell ? MathF.Min(radius, 22) : radius;
        float top = CockpitPanel.InverseY(new Vector2(anchorX, Position.Y - lift), space.Size) - anchorHeight;
        if (cell && side > 0 && healthBar.IsVisibleInTree())
        {
            var gauges = toLocal * CockpitPanel.GetHudRect(healthBar);
            if (anchorX + size.X > gauges.Position.X)
            {
                top = MathF.Min(top, gauges.Position.Y - size.Y - 6);
                anchorHeight = Math.Clamp(CockpitPanel.InverseY(new Vector2(anchorX, Position.Y - lift), space.Size)
                    - MathF.Max(top, 4), 18, MathF.Max(18, size.Y - 12));
            }
        }

        float y = Math.Clamp(top, space.Position.Y + 4,
            MathF.Max(space.Position.Y + 4, space.End.Y - size.Y - 4));
        panel.Position = new Vector2(Math.Clamp(Position.X + x, space.Position.X + 4,
            MathF.Max(space.Position.X + 4, space.End.X - size.X - 4)), y);
        var anchor = panel.Position + new Vector2(side > 0 ? 0 : size.X, anchorHeight);
        leaderEnd = CockpitPanel.ProjectPoint(anchor, space.Size) - Position;
        Show();
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawMark(Ink, 2.2f);
        DrawMark(Light, 1);
    }

    private void DrawMark(Color colour, float width)
    {
        bool arcs = cell || target == Entity.Null;
        if (target == Entity.Null)
        {
            DrawCircle(Vector2.Zero, 1.5f, colour, true, -1, true);
            for (int i = 0; i < 12; ++i)
            {
                float angle = i * MathF.PI / 6;
                var axis = Vector2.FromAngle(angle);
                DrawLine(axis * (radius + 2), axis * (radius + (i % 3 == 0 ? 6 : 3)), colour, width, true);
                if (i % 3 == 0)
                    DrawArc(Vector2.Zero, radius, angle + 0.17f, angle + 1.4f, 12, colour, width, true);
            }
        }
        else if (arcs)
        {
            float sweep = 0.43f * (0.6f + 0.4f * reveal);
            DrawArc(Vector2.Zero, radius, -sweep, sweep, 14, colour, width, true);
            DrawArc(Vector2.Zero, radius, MathF.PI - sweep, MathF.PI + sweep, 14, colour, width, true);
        }
        else
        {
            DrawCircle(Vector2.Zero, width + 0.7f, colour, true, -1, true);
        }

        var start = arcs ? new Vector2(side * radius, 0) : Vector2.Zero;
        var elbow = leaderEnd - new Vector2(side * (target == Entity.Null || cell ? 20 : 4), 0);
        DrawLine(start, elbow, colour, width, true);
        DrawLine(elbow, leaderEnd, colour, width, true);
    }
}
