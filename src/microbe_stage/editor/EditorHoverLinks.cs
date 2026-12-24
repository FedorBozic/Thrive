using System;
using System.Collections.Generic;
using Godot;

/// <summary>
///   Bidirectional links between controls on the two projected editor panels. Keep endpoints in
///   control space until draw time so scrolling and changes in text layout move the links as well.
/// </summary>
public partial class EditorHoverLinks : Control
{
    private static readonly Color Beneficial = new("399fff");
    private static readonly Color Detrimental = new("ff515a");

    private readonly HashSet<Link> links = new();
    private readonly Dictionary<Control, float> totals = new();
    private readonly Dictionary<Control, Control> endpoints = new();
    private readonly List<Link> selected = new();

#pragma warning disable CA2213 // Scene controls
    private Control left = null!;
    private Control right = null!;
    private ScrollContainer cards = null!;
    private ScrollContainer readings = null!;
    private CapacityRings capacity = null!;
    private Control? active;
#pragma warning restore CA2213

    private float elapsed;

    public override void _Draw()
    {
        if (Size.X <= 0)
            return;

        if (capacity.IsVisibleInTree())
            capacity.DrawLinks();

        if (active == null || !cards.IsVisibleInTree() || !readings.IsVisibleInTree())
            return;

        var bounds = new Rect2(Flat(right, readings), readings.Size);
        foreach (var link in selected)
        {
            var row = link.Reading;
            if (!IsInstanceValid(row) || !IsInstanceValid(link.Source) || !row.IsVisibleInTree() ||
                !link.Source.IsVisibleInTree() || row.Size.X <= 0)
            {
                continue;
            }

            // Stop at the margin of a text row or the lower edge of the individual ATP segment.
            var origin = Flat(right, row);
            var visible = bounds.Intersection(new Rect2(origin, row.Size));
            if (visible.Size.Y < 4)
                continue;

            var point = row is IconProgressBar ? new Vector2(visible.GetCenter().X, visible.End.Y - 2) :
                new Vector2(origin.X - 6, visible.GetCenter().Y);
            DrawConnection(CockpitPanel.ProjectPoint(point, Size), link.Source, cards, GetFlow(link), row != active,
                elapsed, link.Setting);
        }
    }

    internal void Initialize(Control leftPanel, Control rightPanel, ScrollContainer cardStack,
        ScrollContainer statistics, CapacityRings rings)
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        left = leftPanel;
        right = rightPanel;
        cards = cardStack;
        readings = statistics;
        capacity = rings;
    }

    internal void Clear()
    {
        links.Clear();
        totals.Clear();
        endpoints.Clear();
        selected.Clear();
        active = null;
        QueueRedraw();
    }

    /// <summary>
    ///   Use the sign in the displayed quantity's equation. Increasing a cost still adds to the
    ///   reading, even though the cell benefits from a lower value. Compare magnitudes within
    ///   one reading before filtering by hover or scroll. A segment can itself be part of a bar.
    /// </summary>
    internal void Add(Control source, Control reading, float amount, Control? setting = null, float scale = 1,
        bool lowerIsBetter = false)
    {
        if (!float.IsFinite(amount) || amount == 0 || !float.IsFinite(scale) || scale <= 0)
            return;

        if (Register(new Link(source, reading, amount, setting, scale, false, lowerIsBetter)))
            totals[reading] = totals.GetValueOrDefault(reading) + Math.Abs(amount);
    }

    /// <summary>
    ///   A modifier affects a stat without spending it. For example, increasing fluidity reduces
    ///   HP. It has a direction and a sign but no additive share of the total.
    /// </summary>
    internal void AddModifier(Control source, Control reading, bool increases, Control? setting = null,
        bool lowerIsBetter = false)
    {
        Register(new Link(source, reading, increases ? 1 : -1, setting, 1, true, lowerIsBetter));
    }

    internal Flow GetFlow(Link link)
    {
        float share = link.Modifier ? link.Amount : link.Amount / totals[endpoints[link.Reading]] * link.Scale;
        return new Flow(share, link.LowerIsBetter, link.Modifier);
    }

    internal void AddAlias(Control alias, Control reading)
    {
        endpoints[alias] = reading;
    }

    // Buttons and sliders keep their own input. Moving between descendants of the same
    // card should neither steal focus nor restart the animation.
    internal Control? FindEndpoint(Control? child)
    {
        while (child != null)
        {
            if (endpoints.ContainsKey(child))
                return child;

            child = child.GetParent() as Control;
        }

        return null;
    }

    /// <summary>
    ///   Resolve just the direct neighbours of an endpoint. A graph can stand in for its row
    ///   even when the row itself has scrolled out of view.
    /// </summary>
    internal void CollectLinks(Control endpoint, List<Link> result)
    {
        result.Clear();
        if (!endpoints.TryGetValue(endpoint, out var group))
            return;

        foreach (var link in links)
        {
            if (link.Reading == group)
            {
                result.Add(link with { Reading = endpoint });
            }
            else if (link.Source == group && (group == endpoint || link.Setting == null || link.Setting == endpoint))
            {
                result.Add(link);
            }
        }
    }

    internal void Update(double delta)
    {
        var viewport = GetViewport();
        var hovered = viewport.GuiGetHoveredControl();
        var focused = viewport.GuiGetFocusOwner();

        // An inactive reading under the pointer should clear links from previously focused controls.
        if (focused != null && focused.HasFocus(true) && hovered != capacity &&
            (KeyPromptHelper.InputMethod == ActiveInputMethod.Controller || hovered == null ||
                (!left.IsAncestorOf(hovered) && !right.IsAncestorOf(hovered))))
        {
            hovered = focused;
        }

        capacity.UpdateSourceHover(hovered != null && left.IsAncestorOf(hovered) ? hovered : null);
        var endpoint = FindEndpoint(hovered);
        if (endpoint != active)
        {
            active = endpoint;
            if (active != null)
                CollectLinks(active, selected);

            elapsed = 0;
            QueueRedraw();
        }

        if (active != null)
        {
            elapsed += (float)delta;
            QueueRedraw();
        }
    }

    internal Vector2 ReadingPosition(Control item)
    {
        return Flat(right, item);
    }

    internal void DrawConnection(Vector2 start, Control target, ScrollContainer scroll, Flow flow, bool cardActive,
        float time, Control? setting = null)
    {
        var tint = flow.Colour;
        var bounds = new Rect2(Flat(left, scroll), scroll.Size);
        var rect = new Rect2(Flat(left, target), target.Size);

        // Leave the inner column along the gap between rows, above the neighbouring card's title.
        bool inner = rect.End.X < bounds.End.X - 20;
        float height = inner ? 1 : Math.Min(22, rect.Size.Y / 2);
        var end = new Vector2(rect.End.X - 4, rect.Position.Y + height);

        // Align the marker above the relevant half of a split dial.
        if (inner && setting?.IsVisibleInTree() == true)
            end.X = Flat(left, setting).X + setting.Size.X / 2;

        float markerX = end.X;
        int direction = rect.End.Y < bounds.Position.Y ? -1 : 0;
        if (rect.Position.Y > bounds.End.Y)
            direction = 1;

        end.Y = Math.Clamp(end.Y, bounds.Position.Y + 7, Math.Max(bounds.Position.Y + 7, bounds.End.Y - 7));
        end = CockpitPanel.ProjectPoint(end, Size);

        // The curve always runs from reading to card. Only the arrows follow the flow.
        // Separate simultaneous production and consumption even with identical endpoints.
        var bend = new Vector2((start.X - end.X) * 0.42f, 0);
        float offset = flow.ToCard ? 11 : -11;
        float strength = flow.Strength;
        var stroke = tint with { A = 0.44f + 0.42f * strength };
        float width = 0.9f + 2.7f * strength;
        bool avoidReadings = capacity.IsVisibleInTree();
        Span<Vector2> points = stackalloc Vector2[65];
        int count = 0;
        for (int i = 0; i < points.Length; ++i)
        {
            var next = Point((float)i / (points.Length - 1));

            // Keep the percentages legible when the lines fan out across adjacent rings.
            if (avoidReadings && capacity.OverReading(next))
            {
                if (count > 1)
                    DrawPolyline(points[..count], stroke, width, true);

                count = 0;
                continue;
            }

            points[count++] = next;
        }

        if (count > 1)
            DrawPolyline(points[..count], stroke, width, true);

        // Keep arrowheads over the open centre, clear of text on both projected panels.
        bool animate = Settings.Instance.GUILightEffectsEnabled;
        float phase = animate ? time * 0.55f % 1 : 0.5f;
        for (int i = 0; i < 2; ++i)
        {
            float t = 0.27f + (i + phase) * 0.23f;
            if (!flow.ToCard)
                t = 1 - t;

            var tip = Point(t);
            var tangent = (tip - Point(t + (flow.ToCard ? -0.01f : 0.01f))).Normalized();
            var tail = tip - tangent * (8 + width);
            var side = tangent.Orthogonal() * (4 + width * 0.6f);
            var ink = tint.Lightened(0.32f);
            points[0] = tail + side;
            points[1] = tip;
            points[2] = tail - side;
            DrawPolyline(points[..3], ink, 2 + width * 0.35f, true);
        }

        if (direction != 0 && !cardActive)
        {
            var tip = end + Vector2.Down * direction * 4;
            DrawLine(end + Vector2.Left * 5, tip, tint, 1.5f, true);
            DrawLine(end + Vector2.Right * 5, tip, tint, 1.5f, true);
        }
        else
        {
            if (!cardActive)
            {
                // Distinguish the intended card even where the two columns almost touch.
                var corner = new Vector2(markerX, Math.Max(rect.Position.Y + 1, bounds.Position.Y + 1));
                var edge = CockpitPanel.ProjectPoint(corner, Size);
                float length = Math.Min(52, (markerX - rect.Position.X) / 2);
                DrawLine(CockpitPanel.ProjectPoint(corner + Vector2.Left * length, Size),
                    edge, tint, 1.5f, true);
                DrawLine(edge, end, tint, 1.5f, true);
            }

            var marker = cardActive ? start : end;
            DrawCircle(marker, 3, tint);
            DrawCircle(marker, animate ? 6 + MathF.Sin(time * 5) : 6, tint with { A = 0.48f }, false, 1, true);
        }

        Vector2 Point(float t)
        {
            float separation = 4 * t * (1 - t);
            return start.BezierInterpolate(start - bend, end + bend, end, t) +
                Vector2.Down * (offset * separation * separation);
        }
    }

    private static Vector2 Flat(Control panel, Control item)
    {
        return panel.Position + panel.GetGlobalTransform().AffineInverse() * item.GlobalPosition;
    }

    private bool Register(Link link)
    {
        // Hovering an individual setting narrows the list to that setting and shared card links.
        endpoints[link.Source] = link.Source;
        endpoints[link.Reading] = link.Reading;
        if (link.Setting != null)
            endpoints[link.Setting] = link.Source;

        return links.Add(link);
    }

    internal readonly record struct Link(Control Source, Control Reading, float Amount, Control? Setting,
        float Scale, bool Modifier, bool LowerIsBetter);

    internal readonly record struct Flow(float Share, bool LowerIsBetter, bool Modifier = false)
    {
        public bool ToCard => Share < 0;
        public Color Colour => (Share > 0) != LowerIsBetter ? Beneficial : Detrimental;

        // A square root keeps small shares distinguishable when many systems split a single cost.
        public float Strength => Modifier ? 0.25f : MathF.Sqrt(Math.Clamp(Math.Abs(Share), 0, 1));
    }
}
