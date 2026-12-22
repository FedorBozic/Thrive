using System;
using System.Globalization;
using Godot;

/// <summary>
///   A complete dial, or one independent half. Each half owns its focus and the mouse capture
///   for a drag, even when the pointer crosses to the opposite side.
/// </summary>
public partial class OrganelleDial : Godot.Range
{
    private const float Diameter = 98;
    private const float Radius = 40;
    private const float Gap = 0.14f;

    private double startValue;
    private float lastAngle;

    public event Action? DragStarted;
    public event Action<bool>? DragEnded;

    public event Action? ActivityChanged;

    public bool Dragging { get; private set; }
    public bool Hovered { get; private set; }

    public Color Colour => Split && !Left ? new Color("ffb365") : new Color("4ae4cb");

    private bool Split => GetParent().GetChildCount() == 2;
    private bool Left => Split && GetIndex() == 0;
    private Vector2 Centre => new(Split && !Left ? 0 : Diameter / 2, Diameter / 2);

    public override void _Ready()
    {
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

    public override void _Draw()
    {
        bool active = Hovered || Dragging || HasFocus();
        var colour = Colour;
        var centre = Centre;
        float start = MathF.PI / 2 + (Split && !Left ? -Gap : Gap);
        float sweep = (Split ? MathF.PI : MathF.Tau) - 2 * Gap;
        if (Split && !Left)
            sweep = -sweep;

        float end = start + sweep * (float)Ratio;
        DrawArc(centre, Radius, start, start + sweep, 96, new Color("365668"), 5, true);
        if (Ratio > 0)
            DrawArc(centre, Radius, start, end, 96, colour, active ? 7 : 5, true);

        var handle = centre + Vector2.FromAngle(end) * Radius;
        DrawCircle(handle, active ? 8 : 7, new Color("061923"), true, -1, true);
        DrawCircle(handle, active ? 6 : 5, colour, true, -1, true);
        DrawCircle(handle, 2.5f, Colors.White, true, -1, true);
        if (Split || !active)
        {
            var origin = new Vector2(Left ? -16 : Size.X - 5, Size.Y - 5);
            DrawString(GetThemeDefaultFont(), origin, Value.ToString("0", CultureInfo.CurrentCulture),
                HorizontalAlignment.Center, 22, 13, colour);
        }

        if (HasFocus())
            DrawArc(centre, Radius + 8, start, start + sweep, 96, Colors.White, 1, true);
    }

    public override void _GuiInput(InputEvent input)
    {
        if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left } button)
        {
            if (button.Pressed)
            {
                Dragging = true;
                startValue = Value;
                DragStarted?.Invoke();
                lastAngle = float.NaN;
                Adjust(button.Position);
            }
            else if (Dragging)
            {
                Dragging = false;
                DragEnded?.Invoke(startValue != Value);
                UpdateActivity();
            }

            AcceptEvent();
        }
        else if (Dragging && input is InputEventMouseMotion motion)
        {
            Adjust(motion.Position);
            AcceptEvent();
        }
        else if (input.IsActionPressed("ui_right", true) || input.IsActionPressed("ui_left", true))
        {
            Value += input.IsActionPressed("ui_right", true) ? Step : -Step;
            AcceptEvent();
        }
    }

    private void UpdateActivity()
    {
        ActivityChanged?.Invoke();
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
