using System;
using Godot;

/// <summary>
///   One optional bacterial system. A nonzero organic share is its installation state,
///   so a cell evolved by Auto-Evo and a cell edited by the player use the same machinery.
/// </summary>
public partial class ExoenzymesCard : UptakeCard
{
    internal const string IconPath = "res://assets/textures/gui/bevel/parts/ExoenzymesIcon.svg";
    internal static readonly Color Tint = CellAppearance.TransportPigment;

#pragma warning disable CA2213 // Child controls
    internal OrganelleDial Dissolved { get; } = new()
    {
        Name = "Dissolved",
        Colour = Tint,
        MinValue = MorphologySettings.OrganicStep,
        MaxValue = MorphologySettings.MaximumOrganicShare,
        Step = MorphologySettings.OrganicStep,
        ValueSuffix = "%",
    };

    internal OrganelleDial Particulate { get; } = new()
    {
        Name = "Particulate",
        Colour = CellAppearance.HydrolasePigment,
        MaxValue = MorphologySettings.MaximumHydrolaseShare,
        Step = MorphologySettings.OrganicStep,
        ValueSuffix = "%",
    };
#pragma warning restore CA2213

    public void Initialize(Action<int, int, bool> change)
    {
        Name = "Exoenzymes";
        Dissolved.AccessibilityName = Localization.Translate("ORGANIC_TRANSPORTERS");
        Particulate.AccessibilityName = Localization.Translate("PARTICLE_HYDROLASES");
        var header = CreateLayout(Localization.Translate("EXOENZYMES"), Localization.Translate("EXOENZYMES_TOOLTIP"),
            GD.Load<Texture2D>(IconPath), Tint, Dissolved, Particulate, change);

        var remove = OrganelleCard.CreateRemoveButton();
        remove.Pressed += () => change(0, 0, false);
        header.AddChild(remove);
        Hide();
    }

    public void SetShares(MorphologySettings shape)
    {
        if (shape.OrganicShare == 0)
            return;

        Update(Dissolved, LeftReading, shape.OrganicShare,
            Localization.Translate("DISSOLVED_ORGANIC_MATTER_ABBREVIATION"),
            Localization.Translate("ORGANIC_TRANSPORTERS_TOOLTIP"));
        Update(Particulate, RightReading, shape.HydrolaseShare,
            Localization.Translate("PARTICULATE_ORGANIC_MATTER_ABBREVIATION"),
            Localization.Translate("PARTICLE_HYDROLASES_TOOLTIP"));
    }

    private static void Update(OrganelleDial dial, Label label, int share, string substrate, string explanation)
    {
        dial.SetValueNoSignal(share);
        dial.QueueRedraw();

        const int step = MorphologySettings.OrganicStep;
        double speed = DissolvedOrganics.ExpressionFactor(share) / DissolvedOrganics.ExpressionFactor(step);
        label.Text = $"{substrate}\n×{speed:F2}";
        int increase = share == 0 ? step + MorphologySettings.OrganicActivationCost : step;
        var price = Localization.Translate("PATHWAY_SLIDER").FormatSafe(dial.AccessibilityName, $"{share}%",
            increase, step);
        label.ThriveTooltip = dial.ThriveTooltip = $"{price}\n{explanation}";
    }
}
