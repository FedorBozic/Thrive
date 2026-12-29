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

    private Color glassAccent;

    public bool Compact { get; init; }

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
        Heading(Localization.Translate("PROCESS_PRODUCTS"), Rate(data.Speed));

        // Keep the reason for a stopped reaction visible even with a long recipe.
        if (!data.WaitingForSample)
            ShowReactionFactors(data, true);

        ShowTransfers(data);

        Heading(Localization.Translate("PROCESS_CAPACITY"), Rate(process.Rate));
        foreach (var source in data.Sources)
        {
            Add(source.Definition.Name, Number(source.BaseRate) + "  →  " + Rate(source.Rate), Colors.White,
                Localization.Translate("PROCESS_SOURCE_HELP"));
            if (source.Volume != 1)
                AddMultiplier(Localization.Translate("CELL_SIZE"), source.Volume);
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
        HideUnusedRows();
    }

    public void DisplayPreview(ProcessInspection data, int contributorCount)
    {
        used = 0;
        glassAccent = Color.FromString(Settings.Instance.InterfaceAccent.Value, Accent).Lightened(0.24f);
        Heading(data.Process.Process.Name, Rate(data.Speed));
        ShowTransfers(data);

        if (data.WaitingForSample)
        {
            Add(Localization.Translate("PROCESS_WAITING"), string.Empty, Muted);
        }
        else
        {
            int heading = used;
            Heading(Localization.Translate("PROCESS_REACTION_FACTORS"), string.Empty);
            ShowReactionFactors(data, true);
            ShowEffects(data.CellEffects, ProcessModifierTarget.ProcessSpeed, true);
            ShowEffects(data.CellEffects, ProcessModifierTarget.ProcessSpeed);
            if (data.Tolerances.ProcessSpeedModifier > 0 && data.CellSpeed != data.Tolerances.ProcessSpeedModifier)
            {
                AddMultiplier(Localization.Translate("PROCESS_CELL_ADJUSTMENT"),
                    data.CellSpeed / data.Tolerances.ProcessSpeedModifier);
            }

            ShowReactionFactors(data, false);
            if (used == heading + 1)
                used = heading;
        }

        if (contributorCount > 1)
            Add(Localization.Translate("FLOW_CONTRIBUTOR_HINT").FormatSafe(contributorCount), string.Empty, Muted);

        Add(Localization.Translate("FLOW_INSPECT_HINT"), string.Empty, Muted);
        HideUnusedRows();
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

    private void ShowMolecularRates(ReactionStoichiometry reaction, float speed)
    {
        Heading(Localization.Translate("PROCESS_MOLECULAR_BALANCE"), "amol/s",
            Localization.Translate("PROCESS_MOLECULAR_BALANCE_HELP"));
        double turnover = reaction.TurnoverAttomolesPerSecond * speed;
        ShowSide(reaction.Inputs, -1, Cost);
        ShowSide(reaction.Outputs, 1, Benefit);
        if (reaction.ResidualCarbon > 0)
        {
            Add(Localization.Translate("PROCESS_RESIDUAL_CARBON"),
                (reaction.ResidualCarbon * turnover).ToString("G4", CultureInfo.CurrentCulture), Muted);
        }

        void ShowSide(Dictionary<Compound, double> side, int sign, Color colour)
        {
            foreach (var (id, coefficient) in side)
            {
                var compound = SimulationParameters.GetCompound(id);
                double rate = turnover * coefficient;
                string value = rate.ToString("G4", CultureInfo.CurrentCulture);
                if (rate > 0)
                    value = (sign < 0 ? "−" : "+") + value;

                // The cell samples a gas as a condition. Its molecular exchange is an estimate at this speed.
                if (compound.IsEnvironmental)
                    value = Localization.Translate("PROCESS_AMBIENT_OUTPUT").FormatSafe(value);

                Add(compound.Name, value, colour, icon: compound.LoadedIcon);
            }
        }
    }

    private void HideUnusedRows()
    {
        for (int i = used; i < rows.Count; ++i)
            rows[i].Panel.Visible = false;
    }

    private void ShowTransfers(ProcessInspection data)
    {
        var reaction = data.Process.Process;
        if (reaction.Stoichiometry is { } balance)
        {
            // Report each transfer once. Environmental light still limits the reaction without a molar exchange.
            if (!data.WaitingForSample)
                ShowMolecularRates(balance, data.Speed);

            foreach (var compound in reaction.Inputs.Keys)
            {
                if (compound.IsEnvironmental && !balance.Inputs.ContainsKey(compound.ID))
                {
                    Add(compound.Name, Localization.Translate("PROCESS_AMBIENT_INPUT"), Accent,
                        icon: compound.LoadedIcon);
                }
            }

            return;
        }

        if (reaction.Inputs.Count > 0)
            Heading(Localization.Translate("INPUTS"), string.Empty);

        foreach (var (compound, amount) in reaction.Inputs)
        {
            string value = compound.IsEnvironmental ? Localization.Translate("PROCESS_AMBIENT_INPUT") :
                Rate(amount * data.Speed);
            Add(compound.Name, value, Accent, icon: compound.LoadedIcon);
        }

        if (reaction.Outputs.Count > 0)
            Heading(Localization.Translate("PROCESS_OUTPUTS"), string.Empty);

        foreach (var (compound, amount) in reaction.Outputs)
        {
            string rate = Rate(amount * data.Speed);
            string value = compound.IsEnvironmental ?
                Localization.Translate("PROCESS_AMBIENT_OUTPUT").FormatSafe(rate) : rate;
            Add(compound.Name, value, Accent, icon: compound.LoadedIcon);
        }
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
            Heading(Localization.Translate("OSMOREGULATION"), Multiplier(cell.MaintenanceMultiplier));
            ShowEffects(data.CellEffects, ProcessModifierTarget.Osmoregulation);
            ShowEffects(data.CellEffects, ProcessModifierTarget.ResistanceUpkeep);
        }

        if (HasVisibleEffect(data.CellEffects, ProcessModifierTarget.IonLeakage))
        {
            Heading(Localization.Translate("MAINTENANCE_IONS"), string.Empty);
            ShowEffects(data.CellEffects, ProcessModifierTarget.IonLeakage);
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
            if (Compact && change == 0)
                continue;

            if (target is ProcessModifierTarget.Osmoregulation or ProcessModifierTarget.ResistanceUpkeep
                or ProcessModifierTarget.IonLeakage)
            {
                change = -change;
            }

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
        row.Panel.ThriveTooltip = Compact ? string.Empty : help;
        if (Compact)
        {
            row.Style.BgColor = Colors.Transparent;
            row.Style.BorderWidthLeft = 0;
            row.Style.BorderWidthTop = heading && used > 1 ? 1 : 0;
            row.Style.BorderColor = glassAccent with { A = 0.34f };
            row.Style.ContentMarginLeft = 0;
            row.Style.ContentMarginTop = heading && used > 1 ? 5 : 1;
            row.Name.AddThemeFontSizeOverride("font_size", used == 1 ? 17 : 14);
            if (heading || colour == Accent)
                colour = glassAccent;
        }
        else
        {
            row.Style.BgColor = heading ? new Color(0.06f, 0.31f, 0.36f, 0.86f) :
                new Color(0.02f, 0.09f, 0.13f, 0.64f);
            if (blocked)
                row.Style.BgColor = new Color(0.32f, 0.15f, 0.09f, 0.9f);

            row.Style.BorderColor = blocked ? Cost : Accent;
            row.Style.BorderWidthLeft = heading || blocked ? 3 : 0;
            row.Style.ContentMarginLeft = heading ? 10 : 16;
        }

        row.Icon.Visible = icon != null;
        row.Icon.Texture = icon;
        row.Name.Text = label;
        row.Name.Modulate = heading ? colour : Colors.White;
        row.Value.Modulate = colour;
        if (Compact && value.Length == 0 && !heading)
            row.Name.Modulate = colour;

        row.Value.Text = value;
    }

    private Row CreateRow()
    {
        var panel = new PanelContainer { MouseFilter = Compact ? MouseFilterEnum.Ignore : MouseFilterEnum.Pass };
        var style = new StyleBoxFlat
        {
            ContentMarginRight = Compact ? 0 : 14,
            ContentMarginTop = 5,
            ContentMarginBottom = Compact ? 1 : 5,
        };
        panel.AddThemeStyleboxOverride("panel", style);
        AddChild(panel);
        var line = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        line.AddThemeConstantOverride("separation", 10);
        panel.AddChild(line);
        var icon = new TextureRect
        {
            CustomMinimumSize = Compact ? new Vector2(17, 17) : new Vector2(24, 24),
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
        value.AddThemeFontSizeOverride("font_size", Compact ? 14 : 16);
        line.AddChild(label);
        line.AddChild(value);
        return new Row(panel, style, icon, label, value);
    }

    private sealed record Row(PanelContainer Panel, StyleBoxFlat Style, TextureRect Icon, Label Name, Label Value);
}
