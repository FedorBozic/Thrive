using System;
using Godot;

/// <summary>
///   Intrinsic capture sites belong to the cell, including at basal uptake. They have no
///   organelle template, placement, copies or removal action.
/// </summary>
public partial class TransportProteinCard : UptakeCard
{
#pragma warning disable CA2213 // Child controls
    internal OrganelleDial Ammonia { get; } = new() { Name = "Ammonia", Colour = new Color("f5ad68") };
    internal OrganelleDial Phosphate { get; } = new() { Name = "Phosphate", Colour = new Color("80b9ef") };
#pragma warning restore CA2213

    public void Initialize(Action<int, int, bool> change)
    {
        Name = "TransportProtein";
        Ammonia.AccessibilityName = Localization.Translate("AMMONIA");
        Phosphate.AccessibilityName = Localization.Translate("PHOSPHATE");
        Ammonia.MaxValue = Phosphate.MaxValue = NutrientUptake.MaximumCapture;
        Ammonia.Step = Phosphate.Step = 1;
        var help = Localization.Translate("TRANSPORT_PROTEIN_TOOLTIP")
            .FormatSafe(SimulationParameters.Instance.BacterialOccupancy.NutrientMembraneFraction(1));
        CreateLayout(Localization.Translate("TRANSPORT_PROTEIN"), help,
            GD.Load<Texture2D>("res://assets/textures/gui/bevel/parts/TransportProteinIcon.svg"),
            new Color("66e5cf"), Ammonia, Phosphate, change);
        SetCapture(default);
    }

    public void SetCapture(MorphologySettings shape)
    {
        Update(Ammonia, LeftReading, shape.AmmoniaCapture);
        Update(Phosphate, RightReading, shape.PhosphateCapture);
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
            .FormatSafe(SimulationParameters.Instance.BacterialOccupancy.NutrientMembraneFraction(level));
        label.ThriveTooltip = dial.ThriveTooltip = $"{price}\n{rate}    {area}";
    }
}
