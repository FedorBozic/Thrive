using System;
using System.Collections.Generic;
using Godot;

/// <summary>
///   The area of each arc is relative to available capacity. When oversubscribed the ring
///   divides the full circle among consumers and the centre still reports absolute demand.
/// </summary>
public partial class CapacityRings : Control
{
    private static readonly Color[] Palette =
    {
        new("55dec7"), new("83bfff"), new("ed8aa0"), new("99d677"), new("6ad5ee"), new("ffd981"),
    };

    private readonly Dictionary<string, Color> colours = new()
    {
        { "transport", new Color("f5ad68") },
        { "organic", new Color("c69aff") },
    };

    private readonly List<Source> sources = new();
    private readonly List<Slice> slices = new();
    private readonly string[] names = new string[3];
    private readonly string[] readings = new string[3];
    private readonly Vector2[] readingCentres = new Vector2[3];

#pragma warning disable CA2213 // Scene controls and shared resources
    private readonly Control overlay = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly Font digits = GD.Load<Font>("res://assets/fonts/variants/RobotoMono-Regular.tres");
    private readonly Font font = GD.Load<Font>("res://assets/fonts/Lato-Bold.ttf");
    private Control left = null!;
    private Control right = null!;
    private ScrollContainer stack = null!;
    private ScrollContainer allocation = null!;
#pragma warning restore CA2213

    // One signed fade per slice, from dimmed (-1) through normal (0) to highlighted (1).
    private float[] highlights = Array.Empty<float>();
    private Vector3 loads;
    private Vector3 demand;
    private int selected = -1;
    private float elapsed;
    private string? hoveredSource;

    public void Initialize(Control editor, Control leftPanel, Control rightPanel, Material glass, StyleBox surface)
    {
        Name = "Capacity";
        Visible = false;
        left = leftPanel;
        right = rightPanel;
        CustomMinimumSize = new Vector2(0, 103);
        var backing = new Panel { Material = glass, MouseFilter = MouseFilterEnum.Ignore, ShowBehindParent = true };
        backing.AddThemeStyleboxOverride("panel", surface);
        AddChild(backing);
        backing.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        editor.AddChild(overlay);
        overlay.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        overlay.Draw += DrawLink;
        MouseExited += ClearSelection;
        VisibilityChanged += ClearSelection;
        SetProcess(false);
    }

    public void BeginUpdate(BacterialPhysiology totals)
    {
        ClearSelection();
        sources.Clear();
        slices.Clear();
        demand = Vector3.Zero;
        loads = new Vector3(totals.CytoplasmLoad, totals.MembraneLoad, totals.ProteinLoad);
        names[0] = Localization.Translate("CYTOPLASM");
        names[1] = Localization.Translate("MEMBRANE");
        names[2] = Localization.Translate("PROTEINS");
    }

    public void AddSource(string key, string title, Control? target, Vector3 weight, Control? fallback = null)
    {
        demand += weight;
        for (int i = 0; i < sources.Count; ++i)
        {
            var source = sources[i];
            if (source.Key != key)
                continue;

            sources[i] = source with { Weight = source.Weight + weight };
            return;
        }

        if (!colours.TryGetValue(key, out var colour))
        {
            int index = colours.Count - 2;
            colour = index < Palette.Length ? Palette[index] : Color.FromHsv(index * 0.618034f % 1, 0.56f, 0.95f);
            colours.Add(key, colour);
        }

        sources.Add(new Source(key, title.Replace('\n', ' '), colour, target, fallback, weight));
    }

    public void FinishUpdate(ScrollContainer scroll, ScrollContainer budget)
    {
        stack = scroll;
        allocation = budget;
        for (int ring = 0; ring < 3; ++ring)
        {
            float load = loads[ring];
            readings[ring] = $"{load:P0}";
            float start = 0;
            foreach (var source in sources)
            {
                if (source.Weight[ring] <= 0)
                    continue;

                float share = source.Weight[ring] / demand[ring];
                float end = start + share * Math.Min(1, load);
                slices.Add(new Slice(ring, start, end, source, $"{share * load:P1}"));
                start = end;
            }

            if (load < 1)
            {
                var free = new Source(string.Empty, Localization.Translate("STRUCTURE_UNUSED"),
                    EditorReadoutStyle.UnusedCapacity, null, null, Vector3.Zero);
                slices.Add(new Slice(ring, start, 1, free, $"{1 - load:P1}"));
            }
        }

        if (highlights.Length != slices.Count)
            highlights = new float[slices.Count];

        Show();
        QueueRedraw();
    }

    // Buttons and sliders consume their own mouse events. Check the hovered descendant so that
    // moving between controls on the same card doesn't restart the animation or steal input.
    public void UpdateSourceHover()
    {
        if (!IsVisibleInTree())
            return;

        var hovered = GetViewport().GuiGetHoveredControl();
        string? key = null;
        if (hovered != null && left.IsAncestorOf(hovered))
        {
            foreach (var source in sources)
            {
                if (source.Target != null && (hovered == source.Target || source.Target.IsAncestorOf(hovered)))
                {
                    key = source.Key;
                    break;
                }
            }
        }

        if (key == hoveredSource)
            return;

        ClearSelection();
        hoveredSource = key;
    }

    public override void _GuiInput(InputEvent input)
    {
        if (input is not InputEventMouseMotion motion)
            return;

        int hit = -1;
        for (int i = 0; i < slices.Count; ++i)
        {
            var arc = slices[i];
            var offset = motion.Position - Centre(arc.Ring);
            if (Math.Abs(offset.Length() - 29) > 9)
                continue;

            float turn = (offset.Angle() / MathF.Tau + 1.25f) % 1;
            if (turn < arc.Start || turn >= arc.End)
                continue;

            hit = i;
            break;
        }

        if (hit == selected)
            return;

        ClearSelection();
        selected = hit;
    }

    public override void _Process(double delta)
    {
        elapsed += (float)delta;
        bool changed = false;
        for (int i = 0; i < slices.Count; ++i)
        {
            bool active = selected == i || slices[i].Source.Key == hoveredSource;
            float target = active ? 1 : hoveredSource != null ? -1 : 0;
            if (highlights[i] == target)
                continue;

            highlights[i] = EditorReadoutStyle.AdvanceRingHighlight(highlights[i], target, delta);
            changed = true;
        }

        if (changed)
            QueueRedraw();

        if (selected >= 0 || hoveredSource != null)
        {
            overlay.QueueRedraw();
        }
        else if (!changed)
        {
            SetProcess(false);
        }
    }

    public override void _Draw()
    {
        for (int i = 0; i < 3; ++i)
        {
            var point = Centre(i);
            var ink = loads[i] > 1 ? new Color("ffac83") : new Color("e3f5fa");
            EditorReadoutStyle.DrawRingTrack(this, point, 29);
            DrawString(digits, point + new Vector2(-27, 5), readings[i], HorizontalAlignment.Center, 54, 13, ink);
            float width = Size.X / 3;
            DrawString(font, new Vector2(width * i, 93), names[i], HorizontalAlignment.Center, width,
                13, new Color("bde0f1"));
        }

        for (int i = 0; i < slices.Count; ++i)
        {
            var arc = slices[i];
            var centre = Centre(arc.Ring);
            float gap = Math.Min(0.005f, (arc.End - arc.Start) * 0.12f);
            float start = (arc.Start + gap - 0.25f) * MathF.Tau;
            float end = (arc.End - gap - 0.25f) * MathF.Tau;
            var tint = arc.Source.Colour;
            float fade = MathUtils.SmoothStep(MathF.Abs(highlights[i]));
            if (highlights[i] < 0)
                tint.A = 1 - 0.55f * fade;

            EditorReadoutStyle.DrawRingSegment(this, centre, 29, start, end, tint, highlights[i] > 0 ? fade : 0);
        }
    }

    private static Vector2 Flat(Control panel, Control item)
    {
        return panel.Position + panel.GetGlobalTransform().AffineInverse() * item.GlobalPosition;
    }

    private Vector2 Centre(int index)
    {
        return new Vector2(Size.X * (index + 0.5f) / 3, 42);
    }

    private void ClearSelection()
    {
        selected = -1;
        hoveredSource = null;
        elapsed = 0;
        SetProcess(true);
        overlay.QueueRedraw();
        QueueRedraw();
    }

    private void DrawLink()
    {
        if (!IsVisibleInTree())
            return;

        var origin = Flat(right, this);
        var size = overlay.Size;
        for (int i = 0; i < readingCentres.Length; ++i)
            readingCentres[i] = CockpitPanel.ProjectPoint(origin + Centre(i), size);

        if (selected >= 0)
        {
            DrawConnection(slices[selected], false);
        }
        else if (hoveredSource != null)
        {
            foreach (var slice in slices)
            {
                if (slice.Source.Key == hoveredSource)
                    DrawConnection(slice, true);
            }
        }
    }

    private void DrawConnection(Slice arc, bool fromCard)
    {
        var source = arc.Source;
        var tint = source.Colour.Lightened(0.2f);
        var size = overlay.Size;
        var angle = (arc.Start + arc.End - 0.5f) * MathF.PI;
        var start = CockpitPanel.ProjectPoint(Flat(right, this) + Centre(arc.Ring) + Vector2.FromAngle(angle) * 29,
            size);
        var target = source.Target;
        if (target?.IsVisibleInTree() != true)
            target = source.Fallback;

        var scroll = stack.IsVisibleInTree() ? stack : allocation;
        if (target?.IsVisibleInTree() == true && scroll.IsVisibleInTree())
        {
            var top = Flat(left, scroll);
            var end = Flat(left, target) + new Vector2(target.Size.X - 4, Math.Min(22, target.Size.Y / 2));
            float originalY = end.Y;
            end.Y = Math.Clamp(end.Y, top.Y + 7, top.Y + Math.Max(7, scroll.Size.Y - 7));
            int direction = Math.Sign(originalY - end.Y);
            end = CockpitPanel.ProjectPoint(end, size);
            if (fromCard)
            {
                (start, end) = (end, start);
                direction = 0;
            }

            var bend = new Vector2((start.X - end.X) * 0.42f, 0);
            float progress = Math.Min(1, elapsed * 4);
            var last = start;
            for (int i = 1; i <= 48; ++i)
            {
                var next = start.BezierInterpolate(start - bend, end + bend, end, progress * i / 48);

                // Keep the percentages legible when the lines fan out across adjacent rings.
                if (!OverReading(next))
                    overlay.DrawLine(last, next, tint with { A = fromCard ? 0.34f : 0.44f }, 1.2f, true);

                last = next;
            }

            if (direction != 0 && progress >= 1)
            {
                var tip = last + Vector2.Down * direction * 4;
                overlay.DrawLine(last + Vector2.Left * 5, tip, tint, 1.5f, true);
                overlay.DrawLine(last + Vector2.Right * 5, tip, tint, 1.5f, true);
            }
            else
            {
                overlay.DrawCircle(last, 3, tint);
                overlay.DrawCircle(last, 6 + MathF.Sin(elapsed * 5), tint with { A = 0.48f }, false, 1, true);
            }
        }

        if (fromCard)
            return;

        float width = Math.Min(330, font.GetStringSize(source.Title, fontSize: 15).X + 98);
        var origin = new Vector2(right.Position.X - width - 12, Math.Max(10, start.Y - 48));
        overlay.DrawRect(new Rect2(origin, new Vector2(width, 36)), new Color("071a28f5"));
        overlay.DrawLine(origin, origin + Vector2.Right * width, tint, 1);
        overlay.DrawString(font, origin + new Vector2(10, 23), source.Title, HorizontalAlignment.Left,
            width - 85, 15, Colors.White);
        overlay.DrawString(digits, origin + new Vector2(width - 77, 23), arc.Value,
            HorizontalAlignment.Right, 66, 14, new Color("cbecff"));
    }

    private bool OverReading(Vector2 position)
    {
        foreach (var centre in readingCentres)
        {
            var offset = (centre - position).Abs();
            if (offset.X < 22 && offset.Y < 10)
                return true;
        }

        return false;
    }

    private readonly record struct Source(string Key, string Title, Color Colour, Control? Target,
        Control? Fallback, Vector3 Weight);

    private readonly record struct Slice(int Ring, float Start, float End, Source Source, string Value);
}
