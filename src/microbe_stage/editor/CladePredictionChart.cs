using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using AutoEvo;
using Godot;

/// <summary>
///   Compares the edited clade's resource limits on one density axis. The energy mix below uses
///   only realised awards, which can be much smaller than the energy bar.
/// </summary>
public partial class CladePredictionChart : Control
{
    private static readonly Color Text = new("e3f5fa");
    private static readonly Color Secondary = new("a8c9db");
    private static readonly Color Gold = new("ffdb91");
    private static readonly Color Coral = new("ff8599");
    private static readonly Color[] Mix = [new("58e5ce"), new("96afff"), new("ec99cf"), new("ffb762")];

#pragma warning disable CA2213 // Shared font resources
    private readonly Font font = GD.Load<Font>("res://assets/fonts/Lato-Bold.ttf");
    private readonly Font numbers = GD.Load<Font>("res://assets/fonts/variants/RobotoMono-Regular.tres");
#pragma warning restore CA2213

    private readonly List<Limit> limits = new();
    private readonly List<Share> sources = new();
    private string patchName = string.Empty;
    private string density = string.Empty;
    private string change = string.Empty;
    private Color changeColour;
    private CladeBudget.Barrier failure;
    private string constraint = string.Empty;
    private string division = string.Empty;

    public override void _Draw()
    {
        float width = Size.X;
        if (width < 140)
            return;

        LabelAt(patchName, 1, 14, width - 2, 13, Secondary);
        float deltaWidth = Math.Min(width * 0.36f, font.GetStringSize(change, fontSize: 15).X + 4);
        LabelAt(change, width - deltaWidth, 38, deltaWidth, 15, changeColour, right: true);
        float room = width - deltaWidth - 5;
        float valueWidth = Math.Min(room * 0.68f, numbers.GetStringSize(density, fontSize: 23).X);
        LabelAt(density, 0, 40, valueWidth, 23, Text, numeric: true);
        LabelAt(Localization.Translate("MICROBE_DENSITY_UNIT"), valueWidth + 5, 39, room - valueWidth, 13, Text);
        DrawLine(new Vector2(0, 49), new Vector2(width, 49), new Color("79c9e34a"));

        if (limits.Count == 0)
        {
            DrawBarrier(width);
            return;
        }

        float divisionWidth = Math.Min(width * 0.43f, font.GetStringSize(division, fontSize: 12).X + 2);
        LabelAt(division, width - divisionWidth, 66, divisionWidth, 12, Secondary, right: true);
        LabelAt(constraint, 1, 66, width - divisionWidth - 6, 13, Gold);
        DrawLimits(width);
        DrawSources(width);
    }

    internal static void Describe(StringBuilder text, RunResults.SpeciesResult species, Patch patch, bool rich = true)
    {
        text.AppendLine(rich ? $"[b][color=#84deff]{patch.Name}[/color][/b]" : patch.Name.ToString());
        double predicted = species.NewPopulationInPatches.GetValueOrDefault(patch);
        text.AppendLine(Localization.Translate("CLADE_FORECAST_CHANGE").FormatSafe(
            MicrobePopulation.Density(species.OldPopulationInPatches.GetValueOrDefault(patch)),
            MicrobePopulation.Density(predicted)));
        if (species.EnergyResults.GetValueOrDefault(patch) is not { Forecast: { } budget } energy)
        {
            text.AppendLine(Localization.Translate("NO_DATA_TO_SHOW"));
            return;
        }

        if (budget.Failure != CladeBudget.Barrier.None)
        {
            text.AppendLine(FailureReason(budget.Failure));
            return;
        }

        text.AppendLine(Division(budget));
        foreach (var limit in Limits(budget))
        {
            var value = double.IsFinite(limit.Value) ? MicrobePopulation.Density(limit.Value).ToString() :
                Localization.Translate("CLADE_NO_EXTERNAL_SUPPLY");
            var line = $"{limit.Name}   {value}";
            text.AppendLine(rich && limit.Binding ? $"[color=#ffdb91]{line}[/color]" : line);
        }

        text.AppendLine(Localization.Translate("CLADE_FORECAST_SUPPORT").FormatSafe(
            MicrobePopulation.Density(budget.Capacity), MicrobePopulation.Density(budget.Killed)));
        double adjustment = predicted - Math.Max(0, budget.Capacity - budget.Killed);
        if (Math.Abs(adjustment) > PopulationDynamics.Resolution)
        {
            string signed = (adjustment > 0 ? "+" : string.Empty) + MicrobePopulation.Density(adjustment);
            text.AppendLine(Localization.Translate("CLADE_PLAYER_ADJUSTMENT").FormatSafe(signed));
        }

        if (energy.FoodEnergy.Count > 0)
            text.AppendLine(Localization.Translate("CLADE_ENERGY_MIX"));

        foreach (var share in Shares(energy))
            text.AppendLine($"{share.Name}   {Percentage(share.Fraction)}");
    }

    internal void Display(RunResults.SpeciesResult species, Patch patch)
    {
        limits.Clear();
        sources.Clear();
        patchName = patch.Name.ToString();
        double opening = species.OldPopulationInPatches.GetValueOrDefault(patch);
        double predicted = species.NewPopulationInPatches.GetValueOrDefault(patch);
        density = MicrobePopulation.FormatDensity(predicted);
        change = opening > 0 ? Change(predicted / opening) : string.Empty;
        changeColour = predicted < opening ? Coral : predicted > opening ? Mix[0] : Secondary;
        division = string.Empty;
        var energy = species.EnergyResults.GetValueOrDefault(patch);
        failure = energy?.Forecast?.Failure ?? CladeBudget.Barrier.None;
        if (energy?.Forecast is not { } budget)
        {
            constraint = Localization.Translate("NO_DATA_TO_SHOW");
        }
        else if (budget.Failure != CladeBudget.Barrier.None)
        {
            constraint = FailureReason(budget.Failure);
        }
        else
        {
            limits.AddRange(Limits(budget));
            sources.AddRange(Shares(energy));
            constraint = Localization.Translate("CLADE_LIMITED_BY").FormatSafe(
                string.Join(" + ", limits.Where(l => l.Binding).Select(l => l.Name)));
            division = Division(budget);
        }

        var text = new StringBuilder();
        Describe(text, species, patch, false);
        TooltipText = text.ToString().TrimEnd();
        QueueRedraw();
    }

    private static string Change(double ratio)
    {
        // Keep a near extinction distinct from zero, even on the compact readout.
        if (ratio is > 0 and < 0.001)
            return "<" + (-0.999).ToString("P1");

        if (ratio >= 10000)
            return Localization.Translate("PERCENTAGE_VALUE").FormatSafe(((ratio - 1) * 100).ToString("G3"));

        return (ratio - 1).ToString("+0.#%;-0.#%;0%");
    }

    private static string Percentage(double share)
    {
        return share < 0.0001 ? "<" + 0.0001.ToString("P2") : share.ToString("0.##%");
    }

    private static string FailureReason(CladeBudget.Barrier failure)
    {
        return failure switch
        {
            CladeBudget.Barrier.Tolerance => Localization.Translate("CLADE_OUTSIDE_TOLERANCE"),
            CladeBudget.Barrier.Maintenance => Localization.Translate("CLADE_ATP_DEFICIT"),
            CladeBudget.Barrier.Ammonia => Localization.Translate("CLADE_NO_AMMONIA"),
            CladeBudget.Barrier.Phosphate => Localization.Translate("CLADE_NO_PHOSPHATE"),
            CladeBudget.Barrier.NoSource => Localization.Translate("CLADE_NO_ENERGY_SOURCE"),
            _ => Localization.Translate("CLADE_NO_REPRODUCTION"),
        };
    }

    private static string Division(CladeBudget.Forecast budget)
    {
        double seconds = 1 / budget.Fitness;
        return Localization.Translate("CLADE_DIVISION_TIME").FormatSafe(
            seconds.ToString(seconds is >= 1 and < 100000 ? "#,0.#" : "G3"));
    }

    private static IEnumerable<Limit> Limits(CladeBudget.Forecast budget)
    {
        yield return new Limit(Compound.ATP, Localization.Translate("RESOURCE_ENERGY"), budget.Energy,
            budget.Energy == budget.Capacity);
        yield return new Limit(Compound.Ammonia, Localization.Translate("AMMONIA"), budget.Ammonia,
            budget.Ammonia == budget.Capacity);
        yield return new Limit(Compound.Phosphates, Localization.Translate("PHOSPHATE"), budget.Phosphate,
            budget.Phosphate == budget.Capacity);
    }

    private static IEnumerable<Share> Shares(RunResults.SpeciesPatchEnergyResults energy)
    {
        double total = energy.FoodEnergy.Values.Sum(v => (double)v);
        foreach (var (source, value) in energy.FoodEnergy.OrderByDescending(s => s.Value))
        {
            if (value <= 0)
                continue;

            string name = source.Kind switch
            {
                RunResults.FoodKind.Dissolved => Localization.Translate("DISSOLVED_ORGANIC_MATTER_ABBREVIATION"),
                RunResults.FoodKind.Particulate => Localization.Translate("PARTICULATE_ORGANIC_MATTER_ABBREVIATION"),
                RunResults.FoodKind.Prey => Localization.Translate("PREDATION_FOOD_SOURCE").FormatSafe(
                    source.Provider!.GetDisplayName()),
                RunResults.FoodKind.Host => Localization.Translate("CLADE_HOST").FormatSafe(
                    source.Provider!.GetDisplayName()),
                RunResults.FoodKind.Chunk => Localization.Translate("FLOATING_CHUNKS_COLON") + " " +
                    SimulationParameters.GetCompound(source.Compound).Name,
                _ => SimulationParameters.GetCompound(source.Compound).Name,
            };
            string compact = source.Compound switch
            {
                Compound.Hydrogen => "H₂",
                Compound.Hydrogensulfide => "H₂S",
                Compound.Iron => "Fe",
                _ => source.Provider?.ReadableName ?? name,
            };
            yield return new Share(name, compact, value / total, source.Kind == RunResults.FoodKind.Chunk);
        }
    }

    private void DrawBarrier(float width)
    {
        var icon = failure switch
        {
            CladeBudget.Barrier.Ammonia => Compound.Ammonia,
            CladeBudget.Barrier.Phosphate => Compound.Phosphates,
            CladeBudget.Barrier.Maintenance or CladeBudget.Barrier.NoSource => Compound.ATP,
            _ => Compound.Invalid,
        };

        var centre = new Vector2(width / 2, 99);
        DrawCircle(centre, 25, new Color("0b2433"), antialiased: true);
        DrawArc(centre, 24, 0, MathF.Tau, 64, Coral, 1.5f, true);
        if (icon != Compound.Invalid)
        {
            var texture = SimulationParameters.GetCompound(icon).LoadedIcon;
            DrawTextureRect(texture, new Rect2(centre - Vector2.One * 15, Vector2.One * 30), false);
        }
        else
        {
            DrawString(font, centre + new Vector2(-12, 8), "!", HorizontalAlignment.Center, 24, 24, Coral);
        }

        var badge = centre + Vector2.One * 17;
        DrawCircle(badge, 8, Coral, antialiased: true);
        DrawLine(badge - Vector2.Right * 4, badge + Vector2.Right * 4, new Color("0b2433"), 2);
        LabelAt(constraint, 1, 152, width - 2, 15, Coral, centre: true);
    }

    private void DrawLimits(float width)
    {
        float start = Math.Min(88, width * 0.35f);
        float length = width - start - Math.Min(66, width * 0.27f);
        double largest = limits.Where(l => double.IsFinite(l.Value)).Max(l => l.Value);
        double capacity = limits.Min(l => l.Value);

        // Keep the binding end visible even if another pool supports orders of magnitude more.
        // A chevron marks a continuation past the common linear scale.
        double scale = capacity > 0 ? Math.Min(largest, capacity * 3) : largest;
        float marker = start + (scale > 0 ? (float)(capacity / scale) * length : 0);
        for (int i = 0; i < limits.Count; ++i)
        {
            var limit = limits[i];
            float y = 84 + i * 21;
            var tint = limit.Binding ? Gold : new Color("69cffe");
            var icon = SimulationParameters.GetCompound(limit.Icon).LoadedIcon;
            if (icon != null)
                DrawTextureRect(icon, new Rect2(0, y - 8, 16, 16), false);

            LabelAt(limit.Name, 20, y + 4, start - 24, 12, limit.Binding ? Gold : Text);
            bool finite = double.IsFinite(limit.Value);
            string value = finite ? MicrobePopulation.FormatDensity(limit.Value) : "∞";
            LabelAt(value, start + length + 6, y + 4, width - start - length - 6, 13,
                limit.Binding ? Gold : Text, numeric: true, right: true);

            var left = new Vector2(start, y);
            DrawLine(left, left + Vector2.Right * length, new Color("29485e"), 7);
            if (!finite)
            {
                for (float x = 2; x < length - 3; x += 6)
                    DrawLine(left + new Vector2(x, 3), left + new Vector2(x + 3, -3), Secondary, 1, true);

                continue;
            }

            float fill = scale > 0 ? (float)Math.Min(1, limit.Value / scale) * length : 0;
            var end = left + Vector2.Right * fill;
            DrawLine(left, end, tint with { A = 0.18f }, 11);
            DrawLine(left, end, tint, 6);
            DrawLine(left + Vector2.Up * 2, end + Vector2.Up * 2, tint.Lightened(0.48f));
            if (limit.Value > scale)
            {
                DrawLine(end + new Vector2(-5, -3), end + Vector2.Left * 2, Colors.Black, 1.5f, true);
                DrawLine(end + new Vector2(-5, 3), end + Vector2.Left * 2, Colors.Black, 1.5f, true);
            }

            if (limit.Binding)
            {
                DrawCircle(end, 5, new Color("081a25"), antialiased: true);
                DrawCircle(end, 3, Gold, antialiased: true);
            }
        }

        DrawLine(new Vector2(marker, 76), new Vector2(marker, 134), Gold, 1.5f, true);
    }

    private void DrawSources(float width)
    {
        if (sources.Count == 0)
            return;

        float start = Math.Min(84, width * 0.38f);
        LabelAt(Localization.Translate("CLADE_ENERGY_MIX"), 1, 152, start - 6, 12, Secondary);
        int shown = Math.Min(sources.Count, 3);
        float space = (width - (sources.Count > shown ? 23 : 0)) / shown;
        double fraction = 0;
        for (int i = 0; i < sources.Count; ++i)
        {
            var source = sources[i];
            var colour = Mix[Math.Min(i, Mix.Length - 1)];
            float x = start + (float)fraction * (width - start);
            fraction += source.Fraction;
            float end = start + (float)fraction * (width - start);
            DrawRect(new Rect2(x, 145, end - x, 6), colour);

            // The tooltip and details include every contributor, including very small shares.
            if (i >= shown)
                continue;

            float left = i * space;
            var point = new Vector2(left + 5, 170);
            if (source.Chunk)
            {
                DrawColoredPolygon(
                [
                    point + Vector2.Up * 5, point + Vector2.Right * 5,
                    point + Vector2.Down * 5, point + Vector2.Left * 5,
                ], colour);
            }
            else
            {
                DrawCircle(point, 4, colour, antialiased: true);
            }

            string percent = source.Fraction < 0.001 ? "<" + 0.001.ToString("P1") :
                source.Fraction.ToString("0.#%");
            string label = sources.Count == 1 ? source.Name : source.Compact;
            float percentWidth = font.GetStringSize(percent, fontSize: 12).X;
            float nameWidth = Math.Min(space - percentWidth - 21, font.GetStringSize(label, fontSize: 13).X);
            LabelAt(label, left + 14, 174, nameWidth, 13, Text);
            LabelAt(percent, left + 18 + nameWidth, 174, percentWidth, 12, colour);
        }

        if (sources.Count > shown)
            LabelAt($"+{sources.Count - shown}", width - 23, 174, 23, 12, Mix[^1], right: true);
    }

    private void LabelAt(string text, float x, float baseline, float width, int size, Color colour,
        bool numeric = false, bool right = false, bool centre = false)
    {
        if (width <= 0 || string.IsNullOrEmpty(text))
            return;

        var face = numeric ? numbers : font;
        while (size > 10 && face.GetStringSize(text, fontSize: size).X > width)
            --size;

        if (numeric && face.GetStringSize(text, fontSize: size).X > width &&
            double.TryParse(text, out double value))
        {
            text = value.ToString("G3");
        }

        if (face.GetStringSize(text, fontSize: size).X > width)
        {
            int length = text.Length;
            while (length > 0 && face.GetStringSize(text[..length] + "…", fontSize: size).X > width)
                --length;

            text = text[..length] + "…";
        }

        var alignment = centre ? HorizontalAlignment.Center : right ? HorizontalAlignment.Right :
            HorizontalAlignment.Left;
        DrawString(face, new Vector2(x, baseline), text, alignment, width, size, colour);
    }

    private readonly record struct Limit(Compound Icon, string Name, double Value, bool Binding);
    private readonly record struct Share(string Name, string Compact, double Fraction, bool Chunk);
}
