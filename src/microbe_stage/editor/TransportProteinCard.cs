using System;
using Godot;

/// <summary>
///   Intrinsic capture sites belong to the cell, including at basal uptake. They have no
///   organelle template, placement, copies or removal action.
/// </summary>
public partial class TransportProteinCard : PanelContainer
{
#pragma warning disable CA2213 // Child controls
    private readonly Label ammoniaReading = new();
    private readonly Label phosphateReading = new();

    internal OrganelleDial Ammonia { get; } = new() { Name = "Ammonia", Colour = new Color("f5ad68") };
    internal OrganelleDial Phosphate { get; } = new() { Name = "Phosphate", Colour = new Color("80b9ef") };
#pragma warning restore CA2213

    public void Initialize(Action<int, int, bool> change)
    {
        Name = "TransportProtein";
        var title = new Label
        {
            Text = Localization.Translate("TRANSPORT_PROTEIN"),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Stop,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            VerticalAlignment = VerticalAlignment.Center,
        };
        title.ThriveTooltip = Localization.Translate("TRANSPORT_PROTEIN_TOOLTIP");
        var (_, summary, face) = OrganelleCard.CreateFrame(this, new VBoxContainer(), title);
        var icon = OrganelleCard.CreateIcon();
        icon.Texture = GD.Load<Texture2D>("res://assets/textures/gui/bevel/parts/TransportProteinIcon.svg");
        icon.SelfModulate = new Color("66e5cf");
        OrganelleCard.EnableProjection(icon);
        face.AddChild(icon);

        // The labels follow the physical halves of the dial even in right-to-left languages.
        var readings = new HBoxContainer { LayoutDirection = LayoutDirectionEnum.Ltr };
        summary.AddChild(readings);
        var ring = OrganelleCard.CreateRing();
        Bind(Ammonia, ammoniaReading, Localization.Translate("AMMONIA"));
        Bind(Phosphate, phosphateReading, Localization.Translate("PHOSPHATE"));
        face.AddChild(ring);
        SetCapture(default);

        void Bind(OrganelleDial dial, Label label, string name)
        {
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            label.MouseFilter = MouseFilterEnum.Stop;
            label.AddThemeFontSizeOverride("font_size", 13);
            label.AddThemeColorOverride("font_color", dial.Colour);
            readings.AddChild(label);

            dial.AccessibilityName = name;
            dial.MaxValue = NutrientUptake.MaximumCapture;
            dial.Step = 1;
            dial.HighlightChanged += () =>
                OrganelleCard.SetDialHighlights(icon, Ammonia.Highlight, Phosphate.Highlight);
            dial.ValueChanged += _ => change((int)Ammonia.Value, (int)Phosphate.Value, dial.Dragging);
            dial.DragEnded += _ => change((int)Ammonia.Value, (int)Phosphate.Value, false);
            ring.AddChild(dial);
        }
    }

    public void SetCapture(MorphologySettings shape)
    {
        Update(Ammonia, ammoniaReading, shape.AmmoniaCapture);
        Update(Phosphate, phosphateReading, shape.PhosphateCapture);
    }

    private static void Update(OrganelleDial dial, Label label, int level)
    {
        dial.SetValueNoSignal(level);
        dial.QueueRedraw();

        double multiplier = 1 + NutrientUptake.CaptureBonus(level);
        label.Text = $"{dial.AccessibilityName}\n×{multiplier:F2}";
        var price = Localization.Translate("PATHWAY_SLIDER").FormatSafe(dial.AccessibilityName, level,
            MorphologySettings.CaptureCost, MorphologySettings.CaptureCost);
        var rate = Localization.Translate("NUTRIENT_TRACE_RATE").FormatSafe(multiplier);
        var area = Localization.Translate("NUTRIENT_CAPTURE_MEMBRANE")
            .FormatSafe(NutrientUptake.MembraneFraction(level));
        label.ThriveTooltip = dial.ThriveTooltip = $"{price}\n{rate}    {area}";
    }
}
