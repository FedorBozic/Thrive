using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;

/// <summary>
///   A compound-first view of the player's measured reserves and their sources and sinks.
/// </summary>
public partial class CompoundFlowView : Control
{
    private const float TransferHeight = 20;
    private const float ExpansionDuration = 0.24f;

    private static readonly Color Gain = new("62cec0");
    private static readonly Color Loss = new("e48281");
    private static readonly Color Headroom = new("eca35e");
    private static readonly Color Track = new("081c26cc");
    private static readonly Color TextColour = new("e1eff4");
    private static readonly Color SecondaryText = new("b4cbd6");

    private static readonly IComparer<Row> TransferOrder = Comparer<Row>.Create((a, b) =>
    {
        int direction = a.Gain.CompareTo(b.Gain);
        return direction != 0 ? direction : string.CompareOrdinal(a.Source, b.Source);
    });

    private readonly List<Row> rows = new();
    private readonly Dictionary<(Compound Compound, string Source, bool Gain), Vector3> previousBars = new();
    private readonly HashSet<Compound> expanded = new() { Compound.ATP };

    private readonly Dictionary<Compound, float> transitions = new();

    private BioProcess? hoveredReaction;
    private List<ProcessInspection>? contributors;
    private int sampleRevision = -1;
    private (Vector2 Direction, Vector4 Pane) reflection;
    private CompoundBag? bag;
    private CompoundDefinition[] compounds = Array.Empty<CompoundDefinition>();
    private int revision = -1;
    private int selected = -1;
    private bool hovering;
    private bool paused;

#pragma warning disable CA2213 // Shared scene resources and controls
    private Font font = null!;
    private Label? hint;
    private PanelContainer preview = null!;
    private ProcessFactorList factors = null!;
#pragma warning restore CA2213

    public Func<BioProcess, List<ProcessInspection>>? FindContributors { private get; set; }
    public Action<List<ProcessInspection>>? Inspect { private get; set; }

    public override void _ExitTree()
    {
        ReleaseInspection();
    }

    public override void _Ready()
    {
        font = GetThemeDefaultFont();
        var available = new List<CompoundDefinition>(SimulationParameters.Instance.GetAllCompounds().Values);
        available.Sort((a, b) => a.ID.CompareTo(b.ID));
        available.Remove(SimulationParameters.GetCompound(Compound.Glucose));
        available.Insert(0, SimulationParameters.GetCompound(Compound.Glucose));
        available.Remove(SimulationParameters.GetCompound(Compound.ATP));
        available.Insert(0, SimulationParameters.GetCompound(Compound.ATP));
        compounds = available.ToArray();
        MouseExited += ClearHover;
        VisibilityChanged += ClearHover;
        FocusExited += ClearHover;
    }

    public void SetHint(Label target, PanelContainer glass)
    {
        hint = target;
        preview = glass;
        factors = new ProcessFactorList { Compact = true, MouseFilter = MouseFilterEnum.Ignore };
        preview.AddChild(factors);
        preview.MinimumSizeChanged += preview.ResetSize;
        preview.Resized += PositionPreview;
    }

    public void Refresh(CompoundBag? storage)
    {
        if (paused != GetTree().Paused)
        {
            paused = GetTree().Paused;
            sampleRevision = -1;
            if (hovering || HasFocus())
                ShowHint();
        }

        var current = storage?.FlowAccount?.Revision ?? -1;
        if (bag == storage && revision == current)
            return;

        if (bag != storage)
        {
            ClearHover();
            rows.Clear();
            transitions.Clear();
        }

        bag = storage;
        revision = current;
        Rebuild();
    }

    public override void _Process(double delta)
    {
        if (bag == null || !IsVisibleInTree())
            return;

        // Follow live stores between accounting samples. A time-based weight keeps the response
        // consistent across render rates and lets a new sample interrupt a transition smoothly.
        float weight = paused ? 1 : 1 - MathF.Exp(-10 * (float)delta);
        if (transitions.Count > 0)
            AnimateExpansion((float)delta);

        bool changed = false;
        for (int i = 0; i < rows.Count; ++i)
        {
            var row = rows[i];
            if (row.Header)
                row = row with { Actual = bag.GetCompoundAmount(row.Compound) };

            var target = row.Target;
            if (row.Bars == target)
                continue;

            var next = row.Bars.Lerp(target, weight);
            if (paused || next.DistanceSquaredTo(target) < 0.0000001f || next == row.Bars)
                next = target;

            rows[i] = row.WithBars(next);
            changed = true;
        }

        if (changed)
            QueueRedraw();
    }

    public override void _Draw()
    {
        foreach (var row in rows)
        {
            if (row.Header)
            {
                DrawReserve(row);
            }
            else if (row.Height > 0)
            {
                DrawTransfer(row);
            }
        }
    }

    public override void _GuiInput(InputEvent input)
    {
        if (input is InputEventMouse mouse)
        {
            selected = rows.FindIndex(r => mouse.Position.Y >= r.Y && mouse.Position.Y < r.Y + r.Height);
            hovering = true;
            if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
            {
                ActivateSelected();
                AcceptEvent();
                return;
            }

            ShowHint();
        }
        else if (input.IsActionPressed("ui_accept"))
        {
            ActivateSelected();
            AcceptEvent();
        }
        else if (input.IsActionPressed("ui_down") || input.IsActionPressed("ui_up"))
        {
            if (rows.Count == 0)
                return;

            selected = Math.Clamp(selected + (input.IsActionPressed("ui_down") ? 1 : -1), 0, rows.Count - 1);
            var scroll = GetParent<ScrollContainer>();
            var row = rows[selected];
            var first = Math.Clamp(row.Y + row.Height - scroll.Size.Y, 0, row.Y);
            scroll.ScrollVertical = (int)Math.Clamp(scroll.ScrollVertical, first, row.Y);
            ShowHint();
            AcceptEvent();
        }
    }

    private static float Rounded(float amount)
    {
        return MathF.Round(amount, amount is > 0 and < 0.1f ? 3 : 2);
    }

    private static string Number(float amount)
    {
        return amount.ToString(amount is > 0 and < 0.1f ? "0.###" : "0.##", CultureInfo.CurrentCulture);
    }

    private void ActivateSelected()
    {
        if (selected < 0 || selected >= rows.Count)
            return;

        if (!rows[selected].Header)
        {
            ShowHint();
            if (contributors is { Count: > 0 } observations)
            {
                ClearHover();
                selected = -1;
                Inspect?.Invoke(observations);
            }

            return;
        }

        var compound = rows[selected].Compound;
        bool opening = !expanded.Remove(compound);
        if (opening)
            expanded.Add(compound);

        // Reversing direction keeps the current reveal position.
        transitions.TryAdd(compound, opening ? 0 : 1);

        Rebuild();
    }

    private void AnimateExpansion(float delta)
    {
        bool finishedClosing = false;
        foreach (var (compound, progress) in transitions)
        {
            bool opening = expanded.Contains(compound);
            float next = progress + (opening ? delta : -delta) / ExpansionDuration;
            if (next is > 0 and < 1)
            {
                transitions[compound] = next;
                continue;
            }

            transitions.Remove(compound);
            finishedClosing |= !opening;
        }

        if (finishedClosing)
        {
            Rebuild();
        }
        else
        {
            LayoutRows();
        }
    }

    private void LayoutRows()
    {
        float y = 0;
        for (int i = 0; i < rows.Count; ++i)
        {
            var row = rows[i];
            float height = row.Header ? 33 : TransferHeight;
            if (!row.Header && transitions.TryGetValue(row.Compound, out float progress))
                height *= progress * progress * (3 - 2 * progress);

            rows[i] = row with { Y = y, Height = height };
            y += height;
        }

        CustomMinimumSize = new Vector2(230, y);
        GetParent<ScrollContainer>().CustomMinimumSize = new Vector2(0, Math.Min(y, 262));
        QueueRedraw();
    }

    private void Rebuild()
    {
        // Expansion and changing demand can insert or reorder rows between samples.
        previousBars.Clear();
        foreach (var row in rows)
            previousBars[(row.Compound, row.Source, row.Gain)] = row.Bars;

        rows.Clear();

        if (bag != null)
        {
            foreach (var definition in compounds)
            {
                var id = definition.ID;
                bool core = id is Compound.ATP or Compound.Glucose or Compound.Ammonia or Compound.Phosphates;
                if (definition.IsEnvironmental || (!core && !bag.IsSpecificallySetUseful(id) &&
                        bag.GetCompoundAmount(id) <= 0))
                {
                    continue;
                }

                float capacity = bag.GetCapacityForCompound(id, true);
                if (capacity <= 0)
                    continue;

                var account = bag.FlowAccount;
                float net = account?.Net.GetValueOrDefault(id) ?? 0;
                float scale = Math.Abs(net);
                int header = rows.Count;
                rows.Add(new Row(id, string.Empty, true, true, 0, 33, bag.GetCompoundAmount(id), capacity,
                    net, 1, default));
                if (account == null)
                    continue;

                bool showTransfers = expanded.Contains(id) || transitions.ContainsKey(id);
                float attributed = 0;
                foreach (var (key, flow) in account.Rates)
                {
                    if (key.Compound != id || (flow.Actual + flow.Extra < 0.00001f &&
                            SimulationParameters.Instance.FindBioProcess(key.Source) == null))
                    {
                        continue;
                    }

                    scale = Math.Max(scale, flow.Actual + flow.Extra);
                    attributed += key.Gain ? flow.Actual : -flow.Actual;
                    if (showTransfers)
                    {
                        rows.Add(new Row(id, key.Source, false, key.Gain, 0, TransferHeight, flow.Actual, flow.Extra,
                            0, 1, flow));
                    }
                }

                // Direct stock adjustments (including redistribution) need not pass through Add/TakeCompound.
                float residual = net - attributed;
                if (Math.Abs(residual) > Math.Max(0.0001f, scale * 0.0005f))
                {
                    scale = Math.Max(scale, Math.Abs(residual));
                    if (showTransfers)
                    {
                        rows.Add(new Row(id, "FLOW_ADJUSTMENT", false, residual > 0, 0, TransferHeight,
                            Math.Abs(residual), 0, 0, 1, default));
                    }
                }

                // Keep the zero line and the row order stable while the rates change.
                rows.Sort(header + 1, rows.Count - header - 1, TransferOrder);

                for (int i = header; i < rows.Count; ++i)
                    rows[i] = rows[i] with { Scale = Math.Max(scale, 0.00001f) };
            }
        }

        for (int i = 0; i < rows.Count; ++i)
        {
            var row = rows[i];
            var key = (row.Compound, row.Source, row.Gain);
            var start = row.Header || transitions.ContainsKey(row.Compound) ? row.Target : Vector3.Zero;
            rows[i] = row.WithBars(paused ? row.Target : previousBars.GetValueOrDefault(key, start));
        }

        LayoutRows();
        if (hovering || HasFocus())
            ShowHint();
    }

    private void DrawReserve(Row row)
    {
        var definition = SimulationParameters.GetCompound(row.Compound);
        if (definition.LoadedIcon != null)
            DrawTextureRect(definition.LoadedIcon, new Rect2(1, row.Y + 2, 20, 20), false);

        var colour = row.Bars.Y >= 0 ? Gain : Loss;
        DrawString(font, new Vector2(27, row.Y + 16), definition.Name, HorizontalAlignment.Left, Size.X - 130,
            14, expanded.Contains(row.Compound) ? TextColour : SecondaryText);
        DrawString(font, new Vector2(Size.X - 110, row.Y + 16), row.Reading, HorizontalAlignment.Right, 94, 13,
            TextColour);
        DrawString(font, new Vector2(Size.X - 11, row.Y + 16), expanded.Contains(row.Compound) ? "−" : "+",
            HorizontalAlignment.Left, -1, 14, TextColour);

        float width = Size.X - 28;
        float fill = row.Bars.X * width;
        DrawRect(new Rect2(26, row.Y + 20, width, 6), Track);
        DrawRect(new Rect2(26, row.Y + 20, fill, 6), definition.BarColour.Darkened(0.32f) with { A = 0.84f });
        for (int i = 1; i < 4; ++i)
        {
            var tick = new Vector2(26 + width * i / 4, row.Y + 21);
            DrawLine(tick, tick + Vector2.Down * 4, TextColour with { A = 0.46f }, 1);
        }

        if (Math.Abs(row.Bars.Y) > 0.00001f)
        {
            float edge = 26 + Math.Clamp(fill, 1.5f, width - 1.5f);
            DrawRect(new Rect2(edge - 1.5f, row.Y + 19, 3, 8), colour);
            float length = row.Bars.Y * width * 0.20f;
            float start = Math.Clamp(edge + Math.Min(0, length), 26, 26 + width - Math.Abs(length));
            DrawRect(new Rect2(start, row.Y + 28, Math.Abs(length), 2), colour);
        }
    }

    private void DrawTransfer(Row row)
    {
        float left = Size.X * 0.44f;
        float right = Size.X - 46;
        float centre = (left + right) * 0.5f;
        float half = (right - left) * 0.5f;
        float reveal = row.Height / TransferHeight;
        float y = row.Y + row.Height * 0.5f - 1;
        float opacity = Math.Clamp((reveal - 0.45f) / 0.55f, 0, 1);
        var ink = SecondaryText with { A = opacity };
        var colour = (row.Gain ? Gain : Loss) with { A = opacity };
        DrawString(font, new Vector2(8, y + 4), row.SourceName,
            HorizontalAlignment.Left, left - 11, 12, ink);
        DrawString(font, new Vector2(right + 3, y + 4), row.Reading, HorizontalAlignment.Right, 41, 12,
            colour);
        DrawLine(new Vector2(left, y), new Vector2(right, y), Track with { A = Track.A * opacity }, 2);
        float actual = row.Bars.X * half;
        float extra = row.Bars.Y * half;
        float direction = row.Gain ? 1 : -1;
        DrawRect(new Rect2(row.Gain ? centre : centre - actual, y - 2, actual, 4), colour);
        float end = centre + actual * direction;
        if (extra > 0)
        {
            DrawRect(new Rect2(row.Gain ? end : end - extra, y - 1, extra, 2),
                Headroom with { A = opacity });
        }

        DrawLine(new Vector2(centre, y - 4), new Vector2(centre, y + 4), ink, 1);
    }

    private void ShowHint()
    {
        if (hint == null || selected < 0 || selected >= rows.Count || !IsVisibleInTree())
        {
            ClearHover();
            return;
        }

        var row = rows[selected];
        string compound = SimulationParameters.GetCompound(row.Compound).Name;
        var reaction = row.Reaction;
        if (hoveredReaction != reaction)
        {
            ReleaseInspection();
            hoveredReaction = reaction;
            if (reaction != null)
                contributors = FindContributors?.Invoke(reaction);
        }

        if (contributors is { Count: > 0 })
        {
            hint.Hide();
            if (sampleRevision != revision)
            {
                sampleRevision = revision;
                var data = contributors[0];
                if (!data.ReadLive())
                {
                    ClearHover();
                    return;
                }

                factors.DisplayPreview(data, contributors.Count);
                preview.Show();
                preview.ResetSize();
            }

            PositionPreview();
            HudGlassReflection.Update(preview, (ShaderMaterial)preview.Material, ref reflection);
            return;
        }

        preview.Hide();
        string message;
        if (row.Header)
        {
            message = Localization.Translate("FLOW_RESERVE_HINT").FormatSafe(compound, Number(row.Actual),
                Number(row.Extra), row.Net.ToString("+0.###;-0.###;0", CultureInfo.CurrentCulture));
        }
        else
        {
            string source = row.SourceName;
            message = (row.Gain ? Localization.Translate("FLOW_GAIN_HINT") : Localization.Translate("FLOW_USE_HINT"))
                .FormatSafe(source, Number(row.Actual), compound);
            if (row.Source == CellularMaintenance.FlowSource && bag?.FlowAccount is { } account)
            {
                message += "\n" + MaintenanceDisplay.Describe(account.Maintenance);
                if (account.LastPh is { } ph)
                {
                    message += "\n" + Localization.Translate("MEMBRANE_WATER_PH") + $" {ph.Water:0.0}    " +
                        Localization.Translate("MEMBRANE_PREFERRED_PH") + $" {ph.Preferred:0.0}";
                }

                if (account.LastTemperature is { } temperature)
                {
                    message += "\n" + Localization.Translate("MEMBRANE_WATER_TEMPERATURE").FormatSafe(
                        temperature.Water.ToString("0.#"), temperature.Minimum.ToString("0.#"),
                        temperature.Maximum.ToString("0.#"));
                }
            }

            if (row.Extra > 0)
            {
                string limiter = row.Flow.Limiter == Compound.Invalid ? string.Empty :
                    SimulationParameters.GetCompound(row.Flow.Limiter).Name;
                string reason = row.Flow.Reason switch
                {
                    CompoundFlowAccount.Limit.Input => Localization.Translate("FLOW_LIMIT_INPUT").FormatSafe(limiter),
                    CompoundFlowAccount.Limit.Space => Localization.Translate("FLOW_LIMIT_SPACE").FormatSafe(limiter),
                    CompoundFlowAccount.Limit.None => string.Empty,
                    _ => Localization.Translate("FLOW_MIXED"),
                };
                if (row.Flow.UnusedInput > 0)
                    reason = (reason + " " + Localization.Translate("FLOW_PARTIAL_INPUT")).Trim();

                message += "\n" + Localization.Translate("FLOW_EXTRA_HINT").FormatSafe(Number(row.Extra),
                    compound, reason);
            }
        }

        // The bars use the same units as the compound inventory. Report the calibrated equivalent separately,
        // including for substrates and reserves which cannot be interpreted as free concentrations.
        var physical = SimulationParameters.GetCompound(row.Compound).Physical;
        if (physical.AttomolesPerUnit.HasValue)
        {
            string amount = physical.ToAttomoles(row.Actual).ToString("G4", CultureInfo.CurrentCulture);
            if (row.Header)
            {
                message += "\n" + Localization.Translate("FLOW_MOLECULAR_RESERVE").FormatSafe(amount,
                    physical.ToAttomoles(row.Extra).ToString("G4", CultureInfo.CurrentCulture),
                    physical.ToAttomoles(row.Net).ToString("G4", CultureInfo.CurrentCulture));
            }
            else
            {
                message += "\n" + Localization.Translate("FLOW_MOLECULAR_TRANSFER").FormatSafe(amount);
            }
        }

        hint.Text = message;
        hint.Show();
        hint.Size = new Vector2(255, 0);
        var bounds = CockpitPanel.GetHudRect(GetParent<Control>());
        var screen = hint.GetViewportRect().Size;
        hint.Position = new Vector2(Math.Clamp(bounds.End.X + 19, 0, Math.Max(0, screen.X - hint.Size.X)),
            Math.Clamp(bounds.Position.Y + row.Y - GetParent<ScrollContainer>().ScrollVertical, 0,
                Math.Max(0, screen.Y - hint.Size.Y)));
    }

    private void PositionPreview()
    {
        if (!preview.Visible || selected < 0 || selected >= rows.Count)
            return;

        var bounds = CockpitPanel.GetHudRect(GetParent<Control>());
        var screen = preview.GetViewportRect().Size;
        var y = bounds.Position.Y + rows[selected].Y - GetParent<ScrollContainer>().ScrollVertical;
        preview.Position = new Vector2(Math.Min(bounds.End.X + 19, Math.Max(0, screen.X - preview.Size.X)),
            Math.Clamp(y - preview.Size.Y * 0.5f, 0, Math.Max(0, screen.Y - preview.Size.Y - 76)));
    }

    private void ClearHover()
    {
        ReleaseInspection();
        hovering = false;
        hint?.Hide();
        preview?.Hide();
    }

    private void ReleaseInspection()
    {
        if (contributors is { Count: > 0 })
            contributors[0].StopReading();

        contributors = null;
        hoveredReaction = null;
        sampleRevision = -1;
    }

    private readonly record struct Row(Compound Compound, string Source, bool Header, bool Gain, float Y, float Height,
        float Actual, float Extra, float Net, float Scale, CompoundFlowAccount.Flow Flow)
    {
        // Headers use fill and signed trend. Transfer rows use actual flow and unused capacity.
        public Vector3 Bars { get; init; }
        public Vector3 Target => Header ? new Vector3(Math.Clamp(Actual / Extra, 0, 1), Net / Scale, Actual) :
            new Vector3(Actual / Scale, Extra / Scale, Actual);

        public string Reading { get; init; } = string.Empty;
        public float RoundedAmount { get; init; }
        public BioProcess? Reaction => Header ? null : SimulationParameters.Instance.FindBioProcess(Source);

        // These identifiers come from the simulation. Literal keys keep them in the translation template.
        public string SourceName => Reaction?.Name ?? Source switch
        {
            "FLOW_ABSORPTION" => Localization.Translate("FLOW_ABSORPTION"),
            "FLOW_ADJUSTMENT" => Localization.Translate("FLOW_ADJUSTMENT"),
            "FLOW_BINDING" => Localization.Translate("FLOW_BINDING"),
            "FLOW_DIGESTION" => Localization.Translate("FLOW_DIGESTION"),
            "FLOW_ENGULFMENT" => Localization.Translate("FLOW_ENGULFMENT"),
            "FLOW_OTHER_GAIN" => Localization.Translate("FLOW_OTHER_GAIN"),
            "FLOW_OTHER_USE" => Localization.Translate("FLOW_OTHER_USE"),
            CellularMaintenance.FlowSource => Localization.Translate("OSMOREGULATION"),
            _ => Localization.Translate(Source),
        };

        public Row WithBars(Vector3 bars)
        {
            // The third channel eases the amount independently of changes to the graph scale.
            float amount = Rounded(bars.Z);
            if (Reading.Length > 0 && RoundedAmount == amount)
                return this with { Bars = bars };

            string text = Header ? $"{Number(amount)} / {Number(Extra)}" : (Gain ? "+" : "−") + Number(amount);
            return this with { Bars = bars, Reading = text, RoundedAmount = amount };
        }
    }
}
