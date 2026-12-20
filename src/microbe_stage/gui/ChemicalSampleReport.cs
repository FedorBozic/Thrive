using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;

/// <summary>
///   Composition of the local cloud grid sample. Peaks are compound channels, not optical wavelengths.
/// </summary>
public partial class ChemicalSampleReport : Control
{
    private const int RowHeight = 23;
    private const int RowsTop = 107;

    private static readonly Color White = new("e5f5fc");
    private static readonly Color Muted = new("b2d1dc");

    private readonly List<Channel> channels = new();
    private readonly List<Channel> detected = new();
    private Color accent;
    private string title = string.Empty;
    private string density = string.Empty;
    private string observation = string.Empty;
    private float phase;

#pragma warning disable CA2213 // Shared font resources
    private Font font = null!;
    private Font heading = null!;
    private Font figures = null!;
#pragma warning restore CA2213

    public override void _Ready()
    {
        font = GetThemeDefaultFont();
        heading = GD.Load<Font>("res://assets/fonts/Lato-Bold.ttf");
        figures = GD.Load<Font>("res://assets/fonts/variants/RobotoMono-Regular.tres");
        foreach (var compound in SimulationParameters.Instance.GetCloudCompounds())
            channels.Add(new Channel(compound));
    }

    public void Sample(IReadOnlyDictionary<CompoundDefinition, float> sample, ICompoundStorage? storage)
    {
        float total = 0;
        detected.Clear();
        float width = 320;
        bool lostChannel = false;
        Channel? relevant = null;
        foreach (var channel in channels)
        {
            sample.TryGetValue(channel.Compound, out float amount);
            lostChannel |= channel.Amount > 0 && amount <= 0;
            channel.Amount = amount;
            if (amount <= 0)
                continue;

            detected.Add(channel);
            width = MathF.Max(width, font.GetStringSize(channel.Compound.Name, fontSize: 13).X + 170);
            total += amount;
            if (amount > (relevant?.Amount ?? 0) && channel.Compound.IsAbsorbable &&
                storage?.GetCapacityForCompound(channel.Compound.ID) > 0)
            {
                relevant = channel;
            }
        }

        if (total <= 0)
        {
            Hide();
            return;
        }

        foreach (var channel in channels)
        {
            channel.Target = channel.Amount / total;
            if (!Visible || lostChannel)
                channel.Share = channel.Target;
        }

        accent = Color.FromString(Settings.Instance.InterfaceAccent.Value, Colors.SkyBlue);
        title = Localization.Translate("CHEMICAL_ANALYSIS");
        density = Localization.Translate("CHEMICAL_ANALYSIS_DENSITY").FormatSafe(total < 0.01f ?
            "<" + 0.01f.ToString(CultureInfo.CurrentCulture) :
            total.ToString(total < 10 ? "0.##" : "N0", CultureInfo.CurrentCulture));
        observation = string.Empty;
        if (relevant != null && storage != null)
        {
            var id = relevant.Compound.ID;
            float capacity = storage.GetCapacityForCompound(id);
            float stored = storage.GetCompoundAmount(id);
            observation = stored >= capacity ?
                Localization.Translate("CHEMICAL_ANALYSIS_FULL").FormatSafe(relevant.Compound.Name) :
                Localization.Translate("CHEMICAL_ANALYSIS_STORAGE").FormatSafe(relevant.Compound.Name,
                    MathF.Floor(100 * stored / capacity));
            width = MathF.Max(width, font.GetStringSize(observation, fontSize: 13).X + 24);
        }

        var size = new Vector2(MathF.Ceiling(width), RowsTop + detected.Count * RowHeight +
            (observation.Length > 0 ? 28 : 0));
        if (CustomMinimumSize != size)
            CustomMinimumSize = size;

        Show();
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree())
            return;

        phase = (phase + (float)delta * 3) % MathF.Tau;
        float weight = 1 - MathF.Exp(-18 * (float)delta);
        foreach (var channel in channels)
            channel.Share = float.Lerp(channel.Share, channel.Target, weight);

        QueueRedraw();
    }

    public override void _Draw()
    {
        float width = Size.X;
        var line = accent with { A = 0.42f };
        var indicator = new Vector2(7, 13);
        DrawCircle(indicator, 6, accent with { A = 0.14f + 0.07f * MathF.Sin(phase) });
        DrawCircle(indicator, 2.5f, accent);
        DrawString(heading, new Vector2(20, 18), title, HorizontalAlignment.Left, width - 20, 16,
            accent.Lerp(White, 0.38f));
        DrawLine(new Vector2(0, 25), new Vector2(width, 25), line);
        DrawString(font, new Vector2(1, 41), density, HorizontalAlignment.Left, width, 12, Muted);

        for (int i = 0; i < 3; ++i)
        {
            float y = 50 + 17 * i;
            DrawLine(new Vector2(0, y), new Vector2(width, y), i == 2 ? line : accent with { A = 0.12f });
        }

        float slot = width / detected.Count;
        float row = RowsTop;
        for (int i = 0; i < detected.Count; ++i)
        {
            var channel = detected[i];
            float x = (i + 0.5f) * slot;
            DrawLine(new Vector2(x, 84), new Vector2(x, 88), line);
            DrawPeak(channel, x, slot);
            DrawReading(channel, row);
            row += RowHeight;
        }

        if (observation.Length > 0)
        {
            DrawLine(new Vector2(0, row + 2), new Vector2(width, row + 2), line);
            DrawCircle(new Vector2(8, row + 17), 5, accent, false, 1, true);
            DrawCircle(new Vector2(8, row + 17), 2, accent);
            DrawString(font, new Vector2(21, row + 21), observation, HorizontalAlignment.Left, width - 21, 13, White);
        }
    }

    private void DrawPeak(Channel channel, float x, float slot)
    {
        var colour = channel.Colour;
        float height = 34 * channel.Share;
        float spread = MathF.Min(slot, 86);
        var points = channel.Points;
        for (int i = 0; i < points.Length; ++i)
        {
            float t = (i - 12) / 12.0f;
            var point = new Vector2(x + t * spread * 0.49f, 84 - height * MathF.Exp(-6 * t * t));
            points[i] = point;
            DrawLine(point, new Vector2(point.X, 84), colour with { A = 0.17f }, spread / 24);
        }

        DrawPolyline(points, colour with { A = 0.18f }, 4, true);
        DrawPolyline(points, colour, 1.3f, true);
        DrawCircle(points[12], 2.2f, colour, true, -1, true);
        if (channel.Formula != null)
        {
            DrawString(heading, new Vector2(x - slot / 2, 100), channel.Formula, HorizontalAlignment.Center,
                slot, 11, colour);
        }
        else if (channel.Compound.LoadedIcon != null)
        {
            DrawTextureRect(channel.Compound.LoadedIcon, new Rect2(x - 6, 89, 12, 12), false);
        }
    }

    private void DrawReading(Channel channel, float y)
    {
        var compound = channel.Compound;
        if (compound.LoadedIcon != null)
            DrawTextureRect(compound.LoadedIcon, new Rect2(0, y + 2, 17, 17), false);

        DrawString(font, new Vector2(23, y + 15), compound.Name, HorizontalAlignment.Left, Size.X - 162, 13, White);
        float start = Size.X - 134;
        DrawRect(new Rect2(start, y + 9, 76, 3), new Color("041821b0"));
        DrawRect(new Rect2(start, y + 9, 76 * channel.Share, 3), channel.Colour);
        int tenths = (int)MathF.Round(channel.Share * 1000);
        if (channel.Tenths != tenths)
        {
            channel.Tenths = tenths;
            channel.Label = tenths == 0 ? "<" + 0.1f.ToString(CultureInfo.CurrentCulture) + "%" :
                (tenths / 10.0f).ToString("0.0", CultureInfo.CurrentCulture) + "%";
        }

        DrawString(figures, new Vector2(Size.X - 55, y + 15), channel.Label, HorizontalAlignment.Right, 55, 12,
            White);
    }

    private sealed class Channel
    {
        public readonly CompoundDefinition Compound;
        public readonly Vector2[] Points = new Vector2[25];
        public readonly string? Formula;
        public readonly Color Colour;
        public float Amount;
        public float Target;
        public float Share;
        public int Tenths = -1;
        public string Label = string.Empty;

        public Channel(CompoundDefinition compound)
        {
            Compound = compound;
            Colour = compound.BarColour.Lightened(0.25f);
            Formula = compound.ID switch
            {
                global::Compound.Glucose => "C₆H₁₂O₆",
                global::Compound.Ammonia => "NH₃",
                global::Compound.Phosphates => "PO₄³⁻",
                global::Compound.Hydrogensulfide => "H₂S",
                global::Compound.Iron => "Fe",
                _ => null,
            };
        }
    }
}
