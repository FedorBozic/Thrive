using System;
using System.Globalization;
using Godot;

/// <summary>
///   A complete dial, one independent half, or a sector around a central button.
///   Each owns its focus and mouse capture, even when dragging across another sector.
/// </summary>
public partial class OrganelleDial : Godot.Range
{
    public const float Diameter = 98;

    private const float Radius = 40;

    // At the default minimum both handles sit side by side at the bottom.
    private const float Gap = 0.2f;

#pragma warning disable CA2213 // Shared font resource
    private readonly Font digits = GD.Load<Font>("res://assets/fonts/variants/RobotoMono-Regular.tres");
#pragma warning restore CA2213

    private float progress;
    private double startValue;
    private float lastAngle;
    private int sectorCount;
    private int sector;

    public event Action? DragStarted;
    public event Action<bool>? DragEnded;

    public event Action? HighlightChanged;

    public bool Dragging { get; private set; }
    public float Highlight => MathUtils.SmoothStep(progress);

    public Color Colour { get; init; }
    public bool ShowSectorValue { get; init; }
    public string ValueSuffix { get; init; } = string.Empty;

    private bool Hovered { get; set; }
    private float Target => Hovered || Dragging || HasFocus(true) ? 1 : 0;
    private bool Split { get; set; }
    private bool Left => Split && GetIndex() == 0;
    private Vector2 Centre => sectorCount > 0 ? Size / 2 :
        new Vector2(Split && !Left ? 0 : Diameter / 2, Diameter / 2);
    private float TrackRadius => sectorCount > 0 ? Size.X / 2 - 10 : Radius;
    private float SectorAngle => MathF.Tau / sectorCount;

    public override void _Ready()
    {
        SetProcess(false);
        if (sectorCount == 0)
            SetSplit(GetParent().GetChildCount() == 2);

        FocusMode = FocusModeEnum.All;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        MouseEntered += () =>
        {
            Hovered = true;
            UpdateActivity();
        };
        MouseExited += () =>
        {
            Hovered = false;
            UpdateActivity();
        };
        FocusEntered += UpdateActivity;
        FocusExited += UpdateActivity;
        ValueChanged += _ => QueueRedraw();
    }

    public override void _Process(double delta)
    {
        // A release outside the control can be consumed before GUI dispatch.
        if (Dragging && !Input.IsMouseButtonPressed(MouseButton.Left))
        {
            FinishDrag();
            return;
        }

        float target = Target;
        if (progress != target)
        {
            progress = EditorReadoutStyle.AdvanceRingHighlight(progress, target, delta);
            HighlightChanged?.Invoke();
            QueueRedraw();
        }

        if (!Dragging && progress == target)
            SetProcess(false);
    }

    public override void _Notification(int what)
    {
        if (Dragging && (what == NotificationWMWindowFocusOut || what == NotificationApplicationFocusOut))
            FinishDrag();
    }

    public void SetSplit(bool split)
    {
        Split = split;
        CustomMinimumSize = new Vector2(split ? Diameter / 2 : Diameter, Diameter);
        QueueRedraw();
    }

    /// <summary>
    ///   Stack the controls over the same square. Leave the centre free for the icon button.
    /// </summary>
    public void SetSector(int index, int count)
    {
        sector = index;
        sectorCount = count;
        QueueRedraw();
    }

    public override bool _HasPoint(Vector2 point)
    {
        if (sectorCount == 0)
            return new Rect2(Vector2.Zero, Size).HasPoint(point);

        var offset = point - Centre;
        return MathF.Abs(offset.Length() - TrackRadius) <= 10 && SectorPosition(offset) < SectorAngle;
    }

    public override void _Draw()
    {
        float highlight = Highlight;
        var colour = Colour;
        var centre = Centre;
        float radius = TrackRadius;
        float start = MathF.PI / 2 + (Split && !Left ? -Gap : Gap);
        float sweep = (Split ? MathF.PI : MathF.Tau) - 2 * Gap;
        if (sectorCount > 0)
        {
            start += sector * SectorAngle;
            sweep = SectorAngle - 2 * Gap;
        }

        if (Split && !Left)
            sweep = -sweep;

        float end = start + sweep * (float)Ratio;

        // Draw the shared guide only once, behind all the segments.
        if ((!Split || Left) && sector == 0)
            EditorReadoutStyle.DrawRingTrack(this, centre, radius);

        if (Ratio < 1)
        {
            EditorReadoutStyle.DrawRingSegment(this, centre, radius, end, start + sweep,
                sectorCount > 0 ? colour.Darkened(0.62f) : EditorReadoutStyle.UnusedCapacity, 0);
        }

        if (Ratio > 0)
            EditorReadoutStyle.DrawRingSegment(this, centre, radius, start, end, colour, highlight);

        var handle = centre + Vector2.FromAngle(end) * radius;
        DrawCircle(handle, 7 + highlight, new Color("071c2a"), true, -1, true);
        DrawCircle(handle, 5 + highlight, colour, true, -1, true);
        DrawCircle(handle, 2.5f, Colors.White, true, -1, true);
        if (sectorCount == 0 || ShowSectorValue)
        {
            // The form selector has its own legend. Card sectors show the level just outside each arc.
            int width = ValueSuffix.Length == 0 ? 22 : 36;
            var origin = sectorCount == 0 ? new Vector2((Left ? -5 : Size.X + 6) - width / 2, Size.Y - 5) :
                centre + Vector2.FromAngle(start + sweep / 2) * (radius + 17) + new Vector2(-width / 2, 5);
            DrawString(digits, origin, Value.ToString("0", CultureInfo.CurrentCulture) + ValueSuffix,
                HorizontalAlignment.Center, width, 13,
                colour.Lightened(0.2f + 0.3f * highlight));
        }

        if (HasFocus(true))
            DrawArc(centre, radius + 8, start, start + sweep, 96, Colors.White, 1, true);
    }

    public override void _GuiInput(InputEvent input)
    {
        if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left } button)
        {
            if (button.Pressed)
            {
                Dragging = true;
                UpdateActivity();
                startValue = Value;
                DragStarted?.Invoke();
                lastAngle = float.NaN;
                Adjust(button.Position);
            }
            else if (Dragging)
            {
                FinishDrag();
            }

            AcceptEvent();
        }
        else if (Dragging && input is InputEventMouseMotion motion)
        {
            if ((motion.ButtonMask & MouseButtonMask.Left) == 0)
            {
                FinishDrag();
                return;
            }

            Adjust(motion.Position);
            AcceptEvent();
        }
        else if (input.IsActionPressed("ui_right", true) || input.IsActionPressed("ui_left", true))
        {
            Value += input.IsActionPressed("ui_right", true) ? Step : -Step;
            AcceptEvent();
        }
    }

    private void FinishDrag()
    {
        Dragging = false;
        UpdateActivity();
        DragEnded?.Invoke(startValue != Value);
    }

    private void UpdateActivity()
    {
        SetProcess(Dragging || progress != Target);
        QueueRedraw();
    }

    private float SectorPosition(Vector2 offset)
    {
        float angle = (Vector2.Down.AngleTo(offset) - sector * SectorAngle) % MathF.Tau;
        return angle < 0 ? angle + MathF.Tau : angle;
    }

    private void Adjust(Vector2 point)
    {
        var offset = point - Centre;
        if (offset.Length() < TrackRadius / 2)
            return;

        float angle = Vector2.Down.AngleTo(offset);
        if (sectorCount > 1)
        {
            angle = SectorPosition(offset);
            if (angle > (MathF.Tau + SectorAngle) / 2)
                angle = 0;

            Ratio = Math.Clamp((angle - Gap) / (SectorAngle - 2 * Gap), 0, 1);
            return;
        }

        if (Split)
        {
            // Clamp to the nearest endpoint if dragged across the dividing line.
            if (Left ? offset.X > 0 : offset.X < 0)
            {
                angle = offset.Y > 0 ? 0 : MathF.PI;
            }
            else
            {
                angle = MathF.Abs(angle);
            }
        }
        else
        {
            if (angle < 0)
                angle += MathF.Tau;

            // A full dial has a seam at six o'clock. Dragging past a stop must not wrap around.
            if (MathF.Abs(angle - lastAngle) > MathF.PI)
                angle = lastAngle < MathF.PI ? 0 : MathF.Tau;

            lastAngle = angle;
        }

        Ratio = Math.Clamp((angle - Gap) / ((Split ? MathF.PI : MathF.Tau) - 2 * Gap), 0, 1);
    }
}
