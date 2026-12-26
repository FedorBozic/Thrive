using System;
using Godot;

/// <summary>
///   A circular upgrade target. Callers supply the icon in a square centred on the button.
/// </summary>
public partial class UpgradeIconButton : BaseButton
{
    private DrawIcon? icon;

    public delegate void DrawIcon(CanvasItem canvas, Vector2 centre, float radius, Color colour);

    public bool Selected { get; set; }

    /// <summary>
    ///   Keep the card's existing artwork and light effects visible under the hit area.
    /// </summary>
    public bool Overlay { get; init; }

    public DrawIcon? Icon
    {
        get => icon;
        set
        {
            icon = value;
            QueueRedraw();
        }
    }

    internal LocalizedStringBuilder? Requirements { get; set; }

    public override void _Ready()
    {
        FocusMode = Disabled ? FocusModeEnum.None : FocusModeEnum.All;
        MouseDefaultCursorShape = Disabled ? CursorShape.Arrow : CursorShape.PointingHand;
        FocusEntered += QueueRedraw;
        FocusExited += QueueRedraw;
        MouseEntered += QueueRedraw;
        MouseExited += QueueRedraw;
    }

    public override bool _HasPoint(Vector2 point)
    {
        if (point.DistanceSquaredTo(Size / 2) <= Size.X * Size.X / 4)
            return true;

        // The name and price below or beside a node are part of the same button.
        for (int i = 0; i < GetChildCount(); ++i)
        {
            if (GetChild(i) is Label label && label.GetRect().HasPoint(point))
                return true;
        }

        return false;
    }

    public override void _Draw()
    {
        var centre = Size / 2;
        float radius = centre.X - 2;
        bool active = !Disabled && !Selected && (IsHovered() || HasFocus(true));
        if (Overlay)
        {
            if (active)
                DrawCircle(centre, radius, new Color("a4e2ff"), false, 1.5f, true);

            return;
        }

        var edge = Selected ? new Color("6ce5ce") : Disabled ? new Color("577486") : new Color("61caff");
        var ink = Disabled && !Selected ? new Color("91a9b8") : new Color("dcf7ff");
        var fill = Selected ? new Color("123e43") : Disabled ? new Color("102231") : new Color("10354e");
        if (active)
        {
            DrawCircle(centre, radius + 4, edge with { A = 0.28f }, true, -1, true);
            fill = edge;
            ink = new Color("092438");
        }

        DrawCircle(centre, radius, fill, true, -1, true);
        DrawCircle(centre, radius, active ? Colors.White : edge, false, Selected ? 3 : 2, true);
        if (Selected && HasFocus(true))
            DrawCircle(centre, radius + 4, Colors.White, false, 1, true);

        icon?.Invoke(this, centre, radius * 0.7f, ink);
    }
}
