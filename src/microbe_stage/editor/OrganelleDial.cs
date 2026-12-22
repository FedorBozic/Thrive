using System;
using System.Globalization;
using Godot;

/// <summary>
///   A complete dial, or one independent half. Each half owns its focus and the mouse capture
///   for a drag, even when the pointer crosses to the opposite side.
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

    public event Action? DragStarted;
    public event Action<bool>? DragEnded;

    public event Action? HighlightChanged;

    public bool Dragging { get; private set; }
    public float Highlight => MathUtils.SmoothStep(progress);

    public Color Colour { get; init; }

    private bool Hovered { get; set; }
    private float Target => Hovered || Dragging || HasFocus(true) ? 1 : 0;
    private bool Split => GetParent().GetChildCount() == 2;
    private bool Left => Split && GetIndex() == 0;
    private Vector2 Centre => new(Split && !Left ? 0 : Diameter / 2, Diameter / 2);

    public override void _Ready()
    {
        SetProcess(false);
        CustomMinimumSize = new Vector2(Split ? Diameter / 2 : Diameter, Diameter);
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

    public override void _Draw()
    {
        float highlight = Highlight;
        var colour = Colour;
        var centre = Centre;
        float start = MathF.PI / 2 + (Split && !Left ? -Gap : Gap);
        float sweep = (Split ? MathF.PI : MathF.Tau) - 2 * Gap;
        if (Split && !Left)
            sweep = -sweep;

        float end = start + sweep * (float)Ratio;

        // Both halves share the continuous outer guide and track.
        if (!Split || Left)
            EditorReadoutStyle.DrawRingTrack(this, centre, Radius);

        if (Ratio < 1)
        {
            EditorReadoutStyle.DrawRingSegment(this, centre, Radius, end, start + sweep,
                EditorReadoutStyle.UnusedCapacity, 0);
        }

        if (Ratio > 0)
            EditorReadoutStyle.DrawRingSegment(this, centre, Radius, start, end, colour, highlight);

        var handle = centre + Vector2.FromAngle(end) * Radius;
        DrawCircle(handle, 7 + highlight, new Color("071c2a"), true, -1, true);
        DrawCircle(handle, 5 + highlight, colour, true, -1, true);
        DrawCircle(handle, 2.5f, Colors.White, true, -1, true);
        var origin = new Vector2(Left ? -16 : Size.X - 5, Size.Y - 5);
        DrawString(digits, origin, Value.ToString("0", CultureInfo.CurrentCulture),
            HorizontalAlignment.Center, 22, 13, colour.Lightened(0.2f + 0.3f * highlight));

        if (HasFocus(true))
            DrawArc(centre, Radius + 8, start, start + sweep, 96, Colors.White, 1, true);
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

    private void Adjust(Vector2 point)
    {
        var offset = point - Centre;
        if (offset.Length() < Radius / 2)
            return;

        float angle = Vector2.Down.AngleTo(offset);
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
