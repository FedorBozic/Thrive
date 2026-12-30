using System;
using Godot;

/// <summary>
///   Bacterial readings in Cell statistics. The two gauges compare maintenance and health with
///   their values on entering the editor, independently of the patch and world distributions.
/// </summary>
public partial class EditorMaintenanceReadout : VBoxContainer
{
#pragma warning disable CA2213 // Owned by the statistics panel
    private readonly GridContainer breakdown = new() { Name = "MaintenanceBreakdown", Columns = 2 };
    private readonly Label cost = new() { Name = "Total" };
    private readonly ProgressBar costGauge = CreateGauge("CostGauge", new Color("ff997b"));
    private readonly ProgressBar healthGauge = CreateGauge("HealthGauge", new Color("73dec1"));
    private LabelSettings body = null!;
    private LabelSettings reading = null!;
#pragma warning restore CA2213

    private float? originalCost;
    private float? originalHealth;

    public void Attach(Control balance, CellStatsIndicator hp, LabelSettings textStyle, LabelSettings valueStyle)
    {
        Name = "CellMaintenance";
        body = textStyle;
        reading = valueStyle;
        hp.AddSibling(healthGauge);
        AddThemeConstantOverride("separation", 3);
        balance.AddChild(this);

        var header = new HBoxContainer { Name = "Maintenance" };
        header.AddChild(new TextureRect
        {
            Texture = SimulationParameters.GetCompound(Compound.ATP).LoadedIcon,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(16, 16),
            MouseFilter = MouseFilterEnum.Ignore,
        });
        header.AddChild(CreateTitle("OSMOREGULATION"));
        cost.LabelSettings = reading;
        header.AddChild(cost);
        AddChild(header);
        AddChild(costGauge);
        breakdown.AddThemeConstantOverride("v_separation", 1);
        AddChild(breakdown);
        SetReadingsVisible(false);
    }

    public void SetReadingsVisible(bool visible)
    {
        Visible = visible;
        healthGauge.Visible = visible;
    }

    public void UpdateHealth(float hp)
    {
        originalHealth ??= hp;
        SetGauge(healthGauge, hp, originalHealth.Value);
    }

    public void UpdateMaintenance(CellularMaintenance maintenance)
    {
        float atp = maintenance.Total;
        originalCost ??= atp;
        cost.Text = $"{atp:0.###} ATP/s";
        SetGauge(costGauge, atp, originalCost.Value);

        int index = 0;
        foreach (var (title, amount) in MaintenanceDisplay.Lines(maintenance))
        {
            if (index == breakdown.GetChildCount())
            {
                breakdown.AddChild(CreateTitle(string.Empty));
                breakdown.AddChild(new Label
                {
                    LabelSettings = reading,
                    HorizontalAlignment = HorizontalAlignment.Right,
                });
            }

            var name = breakdown.GetChild<Label>(index++);
            var number = breakdown.GetChild<Label>(index++);
            name.Text = title;
            name.Show();
            number.Text = amount;
            number.Show();
        }

        while (index < breakdown.GetChildCount())
            breakdown.GetChild<Label>(index++).Hide();
    }

    private static ProgressBar CreateGauge(string name, Color colour)
    {
        var gauge = new ProgressBar
        {
            Name = name,
            ShowPercentage = false,
            Step = 0,
            CustomMinimumSize = new Vector2(0, 5),
            MouseFilter = MouseFilterEnum.Pass,
        };
        gauge.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = new Color("203748") });
        gauge.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = colour });
        gauge.AddChild(new ColorRect
        {
            Color = new Color("e5f5ff"),
            AnchorBottom = 1,
            OffsetTop = -2,
            OffsetBottom = 2,
            OffsetLeft = -1,
            OffsetRight = 1,
            MouseFilter = MouseFilterEnum.Ignore,
        });
        return gauge;
    }

    private static void SetGauge(ProgressBar bar, float value, float original)
    {
        bar.MaxValue = Math.Max(0.001, Math.Max(value, original * 2));
        bar.Value = value;
        var marker = bar.GetChild<ColorRect>(0);
        float fraction = (float)(original / bar.MaxValue);
        marker.AnchorLeft = fraction;
        marker.AnchorRight = fraction;
        bar.ThriveTooltip = Localization.Translate("STRUCTURE_OPENING_VALUE").FormatSafe(original.ToString("0.###"));
    }

    private Label CreateTitle(string title)
    {
        return new Label
        {
            Text = title,
            LabelSettings = body,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
    }
}
