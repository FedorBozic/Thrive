using System;
using System.Collections.Generic;
using Godot;

/// <summary>
///   Bidirectional links between controls on the two projected editor panels. Keep endpoints in
///   control space until draw time so scrolling and changes in text layout move the links as well.
/// </summary>
public partial class EditorHoverLinks : Control
{
    private readonly HashSet<Link> links = new();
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
            DrawConnection(CockpitPanel.ProjectPoint(point, Size), link.Source, cards, link.Colour, row != active,
                elapsed);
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
        endpoints.Clear();
        selected.Clear();
        active = null;
        QueueRedraw();
    }

    /// <summary>
    ///   A whole card shows all its links. Hovering an individual setting narrows the list to
    ///   that setting and any links shared by the card.
    /// </summary>
    internal void Add(Control source, Control reading, Color colour, Control? setting = null)
    {
        endpoints[source] = source;
        endpoints[reading] = reading;
        if (setting != null)
            endpoints[setting] = source;

        links.Add(new Link(source, reading, colour, setting));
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

    internal void DrawConnection(Vector2 start, Control target, ScrollContainer scroll, Color colour, bool fromCard,
        float time)
    {
        var tint = colour.Lightened(0.2f);
        var bounds = new Rect2(Flat(left, scroll), scroll.Size);
        var rect = new Rect2(Flat(left, target), target.Size);

        // Leave the inner column along the gap between rows, above the neighbouring card's title.
        bool inner = rect.End.X < bounds.End.X - 20;
        float height = inner ? 1 : Math.Min(22, rect.Size.Y / 2);
        var end = new Vector2(rect.End.X - 4, rect.Position.Y + height);
        int direction = rect.End.Y < bounds.Position.Y ? -1 : 0;
        if (rect.Position.Y > bounds.End.Y)
            direction = 1;

        end.Y = Math.Clamp(end.Y, bounds.Position.Y + 7, Math.Max(bounds.Position.Y + 7, bounds.End.Y - 7));
        end = CockpitPanel.ProjectPoint(end, Size);
        if (fromCard)
        {
            (start, end) = (end, start);
            direction = 0;
        }

        var bend = new Vector2((start.X - end.X) * 0.42f, 0);
        float progress = Math.Min(1, time * 4);
        bool avoidReadings = capacity.IsVisibleInTree();
        var last = start;
        for (int i = 1; i <= 48; ++i)
        {
            var next = start.BezierInterpolate(start - bend, end + bend, end, progress * i / 48);

            // Keep the percentages legible when the lines fan out across adjacent rings.
            if (!avoidReadings || !capacity.OverReading(next))
                DrawLine(last, next, tint with { A = fromCard ? 0.34f : 0.44f }, 1.2f, true);

            last = next;
        }

        if (direction != 0 && progress >= 1)
        {
            var tip = last + Vector2.Down * direction * 4;
            DrawLine(last + Vector2.Left * 5, tip, tint, 1.5f, true);
            DrawLine(last + Vector2.Right * 5, tip, tint, 1.5f, true);
        }
        else
        {
            if (!fromCard && progress >= 1)
            {
                // Distinguish the intended card even where the two columns almost touch.
                var corner = new Vector2(rect.End.X - 4, Math.Max(rect.Position.Y + 1, bounds.Position.Y + 1));
                var edge = CockpitPanel.ProjectPoint(corner, Size);
                DrawLine(CockpitPanel.ProjectPoint(corner + Vector2.Left * Math.Min(52, rect.Size.X / 2), Size),
                    edge, tint, 1.5f, true);
                DrawLine(edge, last, tint, 1.5f, true);
            }

            DrawCircle(last, 3, tint);
            DrawCircle(last, 6 + MathF.Sin(time * 5), tint with { A = 0.48f }, false, 1, true);
        }
    }

    private static Vector2 Flat(Control panel, Control item)
    {
        return panel.Position + panel.GetGlobalTransform().AffineInverse() * item.GlobalPosition;
    }

    internal readonly record struct Link(Control Source, Control Reading, Color Colour, Control? Setting);
}
