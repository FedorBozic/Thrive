using System;
using Godot;

/// <summary>
///   Two membrane uptake settings stored on the cell. Each half lights the corresponding
///   side of the icon and has its own readout, tooltip and drag preview.
/// </summary>
public abstract partial class UptakeCard : PanelContainer
{
#pragma warning disable CA2213 // Child controls
    protected Label LeftReading { get; } = new();
    protected Label RightReading { get; } = new();
#pragma warning restore CA2213

    protected HBoxContainer CreateLayout(string heading, string help, Texture2D texture, Color tint,
        OrganelleDial left, OrganelleDial right, Action<int, int, bool> change)
    {
        var title = new Label
        {
            Text = heading,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Stop,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            VerticalAlignment = VerticalAlignment.Center,
        };
        title.ThriveTooltip = help;
        var (header, summary, face) = OrganelleCard.CreateFrame(this, new VBoxContainer(), title);
        var icon = OrganelleCard.CreateIcon();
        icon.Texture = texture;
        icon.SelfModulate = tint;
        OrganelleCard.EnableProjection(icon);
        face.AddChild(icon);

        // The labels follow the physical halves of the dial even in right-to-left languages.
        var readings = new HBoxContainer { LayoutDirection = LayoutDirectionEnum.Ltr };
        summary.AddChild(readings);
        var ring = OrganelleCard.CreateRing();
        Bind(left, LeftReading);
        Bind(right, RightReading);
        face.AddChild(ring);
        return header;

        void Bind(OrganelleDial dial, Label label)
        {
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            label.MouseFilter = MouseFilterEnum.Stop;
            label.AddThemeFontSizeOverride("font_size", 13);
            label.AddThemeColorOverride("font_color", dial.Colour);
            readings.AddChild(label);

            dial.HighlightChanged += () => OrganelleCard.SetDialHighlights(icon, left.Highlight, right.Highlight);
            dial.ValueChanged += _ => change((int)left.Value, (int)right.Value, dial.Dragging);
            dial.DragEnded += _ => change((int)left.Value, (int)right.Value, false);
            ring.AddChild(dial);
        }
    }
}
