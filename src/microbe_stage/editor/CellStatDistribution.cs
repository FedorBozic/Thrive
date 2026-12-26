using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;

/// <summary>
///   Overlaid density estimates sharing one bandwidth and scale. Cells are sampled
///   from water, with the same volume taken from each patch for the world comparison.
/// </summary>
public partial class CellStatDistribution : Control
{
    private const int Steps = 128;
    private const double Sigma = 5;
    private const float Baseline = 45;

    private static readonly Color VitalRed = new(0.96f, 0.27f, 0.48f);
    private static readonly Color Marker = new("ffdb91");
    private readonly List<Sample> samples = new();
    private readonly double[] localCurve = new double[Steps + 1];
    private readonly double[] worldCurve = new double[Steps + 1];
    private readonly Vector2[] outline = new Vector2[Steps + 1];
    private readonly Vector2[] fill = new Vector2[Steps + 3];
    private readonly Color[] shading = new Color[Steps + 3];

#pragma warning disable CA2213 // Scene controls and shared font
    private readonly Font font = GD.Load<Font>("res://assets/fonts/Lato-Bold.ttf");
    private CellStatsIndicator indicator = null!;
#pragma warning restore CA2213

    private Patch? current;
    private float player = float.NaN;
    private float minimum;
    private float maximum;
    private double peak;
    private bool hasLocalCells;
    private string localLabel = string.Empty;
    private string worldLabel = string.Empty;
    private bool healthMetric;
    private Color patchTint;
    private Color worldTint;
    private string comparison = string.Empty;
    private string low = string.Empty;
    private string high = string.Empty;

    internal CellStatsIndicator Indicator => indicator;

    public static void Populate(PatchMap map, Patch currentPatch, CellStatDistribution health,
        CellStatDistribution speed)
    {
        health.samples.Clear();
        speed.samples.Clear();
        var speeds = new Dictionary<MicrobeSpecies, float>();
        foreach (var patch in map.Patches.Values)
        {
            foreach (var species in patch.SpeciesInPatch.Keys)
            {
                if (species is not MicrobeSpecies microbe)
                    continue;

                double density = patch.GetSpeciesGameplayPopulation(species);
                if (density <= 0 || !double.IsFinite(density))
                    continue;

                // Use the same precision as the stat labels so matching displayed values are ties.
                if (!speeds.TryGetValue(microbe, out var value))
                {
                    var rawSpeed = MicrobeInternalCalculations.SpeedToUserReadableNumber(microbe.BaseSpeed);
                    value = (float)Math.Round(rawSpeed, 1);
                    speeds.Add(microbe, value);
                }

                var raw = MicrobeEnvironmentalToleranceCalculations.CalculateTolerances(microbe, patch.Biome);
                var tolerances = MicrobeEnvironmentalToleranceCalculations.ResolveToleranceValues(raw);
                float hp = MicrobeInternalCalculations.CalculateBaseHealth(microbe) * tolerances.HealthModifier;
                health.samples.Add(new Sample(patch, MathF.Round(hp, 1), density));
                speed.samples.Add(new Sample(patch, value, density));
            }
        }

        health.SelectPatch(currentPatch);
        speed.SelectPatch(currentPatch);
    }

    public void Attach(CellStatsIndicator row, Theme theme, bool isHealth)
    {
        Theme = theme;
        healthMetric = isHealth;
        patchTint = isHealth ? VitalRed.Lightened(0.48f) : new Color("60e3d1");
        worldTint = isHealth ? VitalRed : new Color("96afff");
        indicator = row;
        Name = row.Name + "Distribution";
        CustomMinimumSize = new Vector2(0, 66);
        MouseFilter = MouseFilterEnum.Pass;
        var list = row.GetParent<Container>();
        list.AddChild(this);
        list.MoveChild(this, row.GetIndex() + 1);
    }

    public void SelectPatch(Patch patch)
    {
        current = patch;
        peak = 0;
        Rebuild();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged && current != null)
            Rebuild();
    }

    public override void _Process(double delta)
    {
        if (current != null && !player.Equals(indicator.Value) && IsVisibleInTree())
            Rebuild();
    }

    public override void _Draw()
    {
        if (current == null || !float.IsFinite(player))
            return;

        float start = Math.Min(Size.X * 0.38f, Math.Max(font.GetStringSize(localLabel, fontSize: 12).X,
            font.GetStringSize(worldLabel, fontSize: 12).X) + 9);
        float width = Size.X - start - 4;
        if (width < 25)
            return;

        DrawString(font, new Vector2(0, 18), localLabel, HorizontalAlignment.Left, start - 5, 12,
            hasLocalCells ? patchTint : patchTint with { A = 0.45f });
        DrawString(font, new Vector2(0, 42), worldLabel, HorizontalAlignment.Left, start - 5, 12, worldTint);
        for (int i = 0; i <= 4; ++i)
        {
            var point = new Vector2(start + width * i / 4, Baseline);
            DrawLine(point + Vector2.Up * 41, point, new Color("81cbe620"));
        }

        if (peak > 0)
        {
            DrawCurve(worldCurve, start, width, worldTint, 2);
            if (hasLocalCells)
                DrawCurve(localCurve, start, width, patchTint, 1.5f);
        }

        DrawLine(new Vector2(start, Baseline), new Vector2(start + width, Baseline), new Color("8fbed166"));
        float x = start + width * (player - minimum) / (maximum - minimum);
        DrawLine(new Vector2(x, 4), new Vector2(x, 47), new Color("ffdb9130"), 5);
        DrawLine(new Vector2(x, 4), new Vector2(x, 47), Marker, 1.5f, true);
        DrawCircle(new Vector2(x, Baseline), 4, new Color("0a1c28"));
        DrawCircle(new Vector2(x, Baseline), 2.6f, Marker);
        var secondary = new Color("aac8d7");
        DrawString(font, new Vector2(start, 61), low, HorizontalAlignment.Left, width, 11, secondary);
        DrawString(font, new Vector2(start, 61), high, HorizontalAlignment.Right, width, 11, secondary);
        float margin = Math.Max(font.GetStringSize(low, fontSize: 11).X, font.GetStringSize(high, fontSize: 11).X) + 5;
        float space = Math.Max(1, width - 2 * margin);
        int size = font.GetStringSize(comparison, fontSize: 12).X <= space ? 12 : 10;
        DrawString(font, new Vector2(start + margin, 61), comparison, HorizontalAlignment.Center, space, size, Marker);
    }

    private static string Summary(string label, double below, double equal, double total)
    {
        if (total <= 0)
            return label + "  " + Localization.Translate("CELL_STAT_NO_RESIDENTS");

        return Localization.Translate("CELL_STAT_RANK").FormatSafe(label, $"{below / total:P1}",
            $"{equal / total:P1}", $"{Math.Max(0, total - below - equal) / total:P1}");
    }

    private void DrawCurve(double[] density, float start, float width, Color tint, float thickness)
    {
        for (int i = 0; i <= Steps; ++i)
        {
            float height = (float)(density[i] / peak);
            outline[i] = new Vector2(start + width * i / Steps, Baseline - height * 39);
            fill[i] = outline[i];
            shading[i] = tint with { A = 0.14f + height * 0.24f };
        }

        // Close just below the baseline so even long, flat tails form a valid polygon.
        fill[^2] = new Vector2(start + width, Baseline + 0.5f);
        fill[^1] = new Vector2(start, Baseline + 0.5f);
        shading[^2] = shading[^1] = tint with { A = 0.04f };
        DrawPolygon(fill, shading);
        if (Settings.Instance.GUILightEffectsEnabled)
            DrawPolyline(outline, tint with { A = 0.14f }, 4, true);

        DrawPolyline(outline, tint, thickness, true);
    }

    private void EstimateDensity(double local, double world)
    {
        Array.Clear(localCurve);
        Array.Clear(worldCurve);
        hasLocalCells = local > 0;
        peak = 0;
        foreach (var sample in samples)
        {
            // One Gaussian per population, centred on the measured value. Both series use the same
            // kernel, so the common normalising constant cancels when scaling by the shared peak.
            double centre = (sample.Value - minimum) / (maximum - minimum) * Steps;
            int first = Math.Max(0, (int)(centre - 4 * Sigma));
            int last = Math.Min(Steps, (int)Math.Ceiling(centre + 4 * Sigma));
            double globalWeight = sample.Weight / world;
            double localWeight = sample.Patch == current ? sample.Weight / local : 0;
            for (int i = first; i <= last; ++i)
            {
                double distance = (i - centre) / Sigma;
                double kernel = Math.Exp(-0.5 * distance * distance);
                worldCurve[i] += globalWeight * kernel;
                localCurve[i] += localWeight * kernel;
                peak = Math.Max(peak, Math.Max(worldCurve[i], localCurve[i]));
            }
        }
    }

    private void Rebuild()
    {
        player = indicator.Value;
        if (!float.IsFinite(player))
        {
            AccessibilityName = this.ThriveTooltip = string.Empty;
            QueueRedraw();
            return;
        }

        float min = player;
        float max = player;
        double local = 0;
        double world = 0;
        foreach (var sample in samples)
        {
            min = Math.Min(min, sample.Value);
            max = Math.Max(max, sample.Value);
            world += sample.Weight;
            if (sample.Patch == current)
                local += sample.Weight;
        }

        // Give a single-species patch a meaningful axis even when every cell has the same value.
        float padding = Math.Max(1, Math.Max(max - min, max * 0.5f) * 0.1f);
        float lower = Math.Max(0, MathF.Floor(min - padding));
        float upper = MathF.Ceiling(max + padding);

        // A player edit inside the existing axis only moves the marker and changes the ranking.
        if (peak == 0 || minimum != lower || maximum != upper)
        {
            minimum = lower;
            maximum = upper;
            EstimateDensity(local, world);
        }

        // Keep rankings exact. Smoothing affects only the plotted curves.
        double localBelow = 0;
        double worldBelow = 0;
        double localEqual = 0;
        double worldEqual = 0;
        foreach (var sample in samples)
        {
            if (sample.Value < player)
            {
                worldBelow += sample.Weight;
            }
            else if (sample.Value == player)
            {
                worldEqual += sample.Weight;
            }

            if (sample.Patch != current)
                continue;

            if (sample.Value < player)
            {
                localBelow += sample.Weight;
            }
            else if (sample.Value == player)
            {
                localEqual += sample.Weight;
            }
        }

        localLabel = Localization.Translate("CELL_STAT_PATCH");
        worldLabel = Localization.Translate("WORLD");
        if (world <= 0)
        {
            comparison = Localization.Translate("CELL_STAT_NO_RESIDENTS");
        }
        else if (!hasLocalCells)
        {
            // A migration destination can be empty. Rank against the visible curve in that case.
            comparison = worldEqual == world ? Localization.Translate("CELL_STAT_WORLD_TIED") :
                Localization.Translate("CELL_STAT_WORLD_BELOW").FormatSafe($"{worldBelow / world:P1}");
        }
        else if (localEqual == local)
        {
            comparison = Localization.Translate("CELL_STAT_TIED");
        }
        else
        {
            var caption = healthMetric ? Localization.Translate("CELL_STAT_LOWER_HP") :
                Localization.Translate("CELL_STAT_SLOWER");
            comparison = caption.FormatSafe($"{localBelow / local:P1}");
        }

        low = minimum.ToString("0", CultureInfo.CurrentCulture);
        high = maximum.ToString("0", CultureInfo.CurrentCulture);
        this.ThriveTooltip = Localization.Translate("CELL_STAT_DISTRIBUTION") + "\n" +
            Summary(localLabel, localBelow, localEqual, local) + "\n" +
            Summary(worldLabel, worldBelow, worldEqual, world);
        AccessibilityName = Localization.Translate(indicator.Description) + " " + comparison;
        QueueRedraw();
    }

    private readonly record struct Sample(Patch Patch, float Value, double Weight);
}
