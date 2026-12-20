using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;

/// <summary>
///   Reuses the same controls as the live sample changes. Each heading is a subtotal or a separate
///   target. Only the statistics or prediction provides the final speed.
/// </summary>
public partial class ProcessFactorList : VBoxContainer
{
    private static readonly Color Accent = new(0.44f, 0.96f, 0.91f);
    private static readonly Color Benefit = new(0.62f, 0.94f, 0.63f);
    private static readonly Color Cost = new(1, 0.67f, 0.48f);
    private static readonly Color Muted = new(0.74f, 0.83f, 0.88f);
    private readonly List<Row> rows = new();
    private int used;
    private bool includeNeutral;

    /// <summary>
    ///   The strongest speed penalty and benefit in one live contributor's latest step.
    ///   Source capacity, health, and maintenance belong to separate sections in the full inspector.
    /// </summary>
    public static string Summarize(ProcessInspection data)
    {
        if (data.WaitingForSample)
            return Localization.Translate("PROCESS_WAITING");

        float lowest = 0;
        float highest = 0;
        string penalty = string.Empty;
        string benefit = string.Empty;
        Collect(data.CellEffects);
        Collect(data.Effects);
        ConsiderControl("PROCESS_MANUAL", Math.Clamp(data.Process.SpeedMultiplier, 0, 1));
        ConsiderControl("PROCESS_ATP_CONTROL", data.Regulation);
        if (data.Tolerances.ProcessSpeedModifier > 0)
            ConsiderControl("PROCESS_CELL_ADJUSTMENT", data.CellSpeed / data.Tolerances.ProcessSpeedModifier);

        if (penalty.Length == 0 && benefit.Length == 0)
            return Localization.Translate("PROCESS_NO_CHANGE");

        return penalty.Length > 0 && benefit.Length > 0 ? penalty + "\n" + benefit : penalty + benefit;

        void Collect(List<ProcessModifierEffect> effects)
        {
            foreach (var effect in effects)
            {
                if (effect.Definition.Target != ProcessModifierTarget.ProcessSpeed || !effect.Visible)
                    continue;

                var (name, result, change) = FormatEffect(effect);
                Consider(name, result, change);
            }
        }

        void ConsiderControl(string key, float multiplier)
        {
            if (multiplier != 1)
                Consider(Localization.Translate(key), Multiplier(multiplier), multiplier - 1);
        }

        void Consider(string name, string result, float change)
        {
            if (change < lowest)
            {
                lowest = change;
                penalty = Localization.Translate("FLOW_LIMITING_FACTOR").FormatSafe(name, result);
            }
            else if (change > highest)
            {
                highest = change;
                benefit = Localization.Translate("FLOW_BOOSTING_FACTOR").FormatSafe(name, result);
            }
        }
    }

    public override void _Ready()
    {
        base._Ready();
        AddThemeConstantOverride("separation", 2);
    }

    public void Display(ProcessInspection data, bool showNeutral)
    {
        used = 0;
        includeNeutral = showNeutral;
        var process = data.Process;
        var reaction = process.Process;
        Heading(Localization.Translate("PROCESS_PRODUCTS"), Rate(data.Speed));
        foreach (var (compound, amount) in reaction.Outputs)
        {
            Add(compound.Name, Rate(amount * data.Speed), Accent, icon: compound.LoadedIcon);
        }

        // Put a stopped reaction's cause next to its output, even on a small screen.
        if (!data.WaitingForSample)
            ShowReactionFactors(data, true);

        Heading(Localization.Translate("PROCESS_CAPACITY"), Rate(process.Rate));
        foreach (var source in data.Sources)
        {
            Add(source.Definition.Name, Number(source.BaseRate) + "  →  " + Rate(source.Rate), Colors.White,
                Localization.Translate("PROCESS_SOURCE_HELP"));
            ShowEffects(source.Effects, ProcessModifierTarget.SystemOutput);
        }

        if (showNeutral || data.Specialisation != 1)
            AddMultiplier(Localization.Translate("PROCESS_SPECIALISATION"), data.Specialisation);

        if (data.WaitingForSample)
        {
            Add(Localization.Translate("PROCESS_WAITING"), string.Empty, Muted);
        }
        else
        {
            Heading(Localization.Translate("PROCESS_CELL_SPEED"), Multiplier(data.CellSpeed),
                Localization.Translate("PROCESS_CELL_SPEED_HELP"));
            ShowEffects(data.CellEffects, ProcessModifierTarget.ProcessSpeed);
            if (data.CellSpeed != data.Tolerances.ProcessSpeedModifier)
            {
                Add(Localization.Translate("PROCESS_CELL_ADJUSTMENT"),
                    Multiplier(data.CellSpeed / data.Tolerances.ProcessSpeedModifier), Colors.White);
            }

            Heading(Localization.Translate("PROCESS_REACTION_FACTORS"), string.Empty);
            int start = used;
            ShowReactionFactors(data, false);
            if (start == used)
                Add(Localization.Translate("PROCESS_NO_CHANGE"), string.Empty, Muted);
        }

        ShowSeparateTargets(data);
        for (int i = used; i < rows.Count; ++i)
            rows[i].Panel.Visible = false;
    }

    private static (string Name, string Result, float Change) FormatEffect(ProcessModifierEffect effect)
    {
        var definition = effect.Definition;
        string label = definition.Name;
        if (effect.Compound != Compound.Invalid)
            label += "  ·  " + SimulationParameters.GetCompound(effect.Compound).Name;

        bool additive = definition.Operation == ProcessModifierOperation.Add;
        float change = additive ? effect.Addend : effect.Multiplier - 1;
        float percentage = change * 100;
        string result = definition.Display.Format == ProcessModifierFormat.Multiplier && !additive ?
            Multiplier(effect.Multiplier) :
            percentage.ToString("+0.##;-0.##;0", CultureInfo.CurrentCulture) + "%";
        return (label, result, change);
    }

    private static string Number(float value)
    {
        return value.ToString(Math.Abs(value) is > 0 and < 0.01f ? "G3" : "0.###", CultureInfo.CurrentCulture);
    }

    private static string Rate(float rate)
    {
        return Number(rate) + Localization.Translate("PER_SECOND_SLASH");
    }

    private static string Multiplier(float value)
    {
        return "×" + Number(value);
    }

    private static Color Colour(float change)
    {
        if (change == 0)
            return Muted;

        return change > 0 ? Benefit : Cost;
    }

    private void ShowReactionFactors(ProcessInspection data, bool stopped)
    {
        ShowEffects(data.Effects, ProcessModifierTarget.ProcessSpeed, stopped);
        float manual = Math.Clamp(data.Process.SpeedMultiplier, 0, 1);
        if (data.Live && (manual <= 0) == stopped && (includeNeutral || manual != 1))
            AddMultiplier(Localization.Translate("PROCESS_MANUAL"), manual);

        if (data.Regulation != 1 && (data.Regulation <= 0) == stopped)
        {
            string reason = data.Live ? Localization.Translate("PROCESS_ATP_CONTROL") :
                Localization.Translate("PROCESS_DEMAND");
            AddMultiplier(reason, data.Regulation);
        }
    }

    private void ShowSeparateTargets(ProcessInspection data)
    {
        if (HasVisibleEffect(data.Effects, ProcessModifierTarget.PatchProduction) ||
            HasVisibleEffect(data.Effects, ProcessModifierTarget.OrganicUptake))
        {
            Heading(Localization.Translate("PROCESS_PATCH_EFFECTS"), string.Empty);
            ShowEffects(data.Effects, ProcessModifierTarget.PatchProduction);
            ShowEffects(data.Effects, ProcessModifierTarget.OrganicUptake);
        }

        var cell = data.Tolerances;
        if (HasVisibleEffect(data.CellEffects, ProcessModifierTarget.Health))
        {
            Heading(Localization.Translate("HEALTH"), Multiplier(cell.HealthModifier));
            ShowEffects(data.CellEffects, ProcessModifierTarget.Health);
        }

        if (HasVisibleEffect(data.CellEffects, ProcessModifierTarget.Osmoregulation) ||
            HasVisibleEffect(data.CellEffects, ProcessModifierTarget.ResistanceUpkeep))
        {
            Heading(Localization.Translate("OSMOREGULATION"),
                Multiplier(cell.OsmoregulationModifier + cell.SliderOsmoregulationAdditionalModifier));
            ShowEffects(data.CellEffects, ProcessModifierTarget.Osmoregulation);
            ShowEffects(data.CellEffects, ProcessModifierTarget.ResistanceUpkeep);
        }
    }

    private bool HasVisibleEffect(List<ProcessModifierEffect> effects, ProcessModifierTarget target)
    {
        foreach (var effect in effects)
        {
            if (effect.Definition.Target == target && (includeNeutral || effect.Visible))
                return true;
        }

        return false;
    }

    private void ShowEffects(List<ProcessModifierEffect> effects, ProcessModifierTarget target, bool stopped = false)
    {
        foreach (var effect in effects)
        {
            var definition = effect.Definition;
            if (definition.Target != target || (!includeNeutral && !effect.Visible))
                continue;

            if (target == ProcessModifierTarget.ProcessSpeed && (effect.Multiplier <= 0) != stopped)
                continue;

            var (label, result, change) = FormatEffect(effect);
            if (target is ProcessModifierTarget.Osmoregulation or ProcessModifierTarget.ResistanceUpkeep)
                change = -change;

            string detail = definition.Description;
            if (effect.Requirement > 0)
            {
                detail += "\n" + Localization.Translate("PROCESS_INPUT_REFERENCE")
                    .FormatSafe(Number(effect.Input), Number(effect.Requirement));
            }

            Add(label, result, Colour(change), detail, blocked: stopped);
        }
    }

    private void AddMultiplier(string label, float value)
    {
        Add(label, Multiplier(value), Colour(value - 1));
    }

    private void Heading(string label, string value, string help = "")
    {
        Add(label, value, Accent, help, true);
    }

    private void Add(string label, string value, Color colour, string help = "", bool heading = false,
        Texture2D? icon = null, bool blocked = false)
    {
        if (rows.Count == used)
            rows.Add(CreateRow());

        var row = rows[used++];
        row.Panel.Visible = true;
        row.Panel.TooltipText = help;
        row.Style.BgColor = heading ? new Color(0.06f, 0.31f, 0.36f, 0.86f) : new Color(0.02f, 0.09f, 0.13f, 0.64f);
        if (blocked)
            row.Style.BgColor = new Color(0.32f, 0.15f, 0.09f, 0.9f);

        row.Style.BorderColor = blocked ? Cost : Accent;
        row.Style.BorderWidthLeft = heading || blocked ? 3 : 0;
        row.Style.ContentMarginLeft = heading ? 10 : 16;
        row.Icon.Visible = icon != null;
        row.Icon.Texture = icon;
        row.Name.Text = label;
        row.Name.Modulate = heading ? Accent : Colors.White;
        row.Value.Modulate = colour;
        row.Value.Text = value;
    }

    private Row CreateRow()
    {
        var panel = new PanelContainer { MouseFilter = MouseFilterEnum.Pass };
        var style = new StyleBoxFlat
        {
            ContentMarginRight = 14,
            ContentMarginTop = 5,
            ContentMarginBottom = 5,
        };
        panel.AddThemeStyleboxOverride("panel", style);
        AddChild(panel);
        var line = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        line.AddThemeConstantOverride("separation", 10);
        panel.AddChild(line);
        var icon = new TextureRect
        {
            CustomMinimumSize = new Vector2(24, 24),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        line.AddChild(icon);
        var label = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        var value = new Label { HorizontalAlignment = HorizontalAlignment.Right };
        label.AddThemeFontSizeOverride("font_size", 16);
        value.AddThemeFontSizeOverride("font_size", 16);
        line.AddChild(label);
        line.AddChild(value);
        return new Row(panel, style, icon, label, value);
    }

    private sealed record Row(PanelContainer Panel, StyleBoxFlat Style, TextureRect Icon, Label Name, Label Value);
}
