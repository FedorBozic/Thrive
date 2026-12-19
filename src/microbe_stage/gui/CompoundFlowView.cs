using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;

/// <summary>
///   A compound-first view of the player's measured reserves and their sources and sinks.
/// </summary>
public partial class CompoundFlowView : Control
{
    private static readonly Color Gain = new("62cec0");
    private static readonly Color Loss = new("e48281");
    private static readonly Color Headroom = new("eca35e");
    private static readonly Color Track = new("081c26cc");
    private static readonly Color TextColour = new("e1eff4");

    private static readonly IComparer<Row> TransferOrder = Comparer<Row>.Create((a, b) =>
    {
        int direction = a.Gain.CompareTo(b.Gain);
        return direction != 0 ? direction : string.CompareOrdinal(a.Source, b.Source);
    });

    private readonly List<Row> rows = new();
    private readonly HashSet<Compound> expanded = new() { Compound.ATP };

    private CompoundBag? bag;
    private CompoundDefinition[] compounds = Array.Empty<CompoundDefinition>();
    private int revision = -1;
    private int selected = -1;
    private bool hovering;

#pragma warning disable CA2213 // Shared scene resources and controls
    private Font font = null!;
    private Label? hint;
#pragma warning restore CA2213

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

    public void SetHint(Label target)
    {
        hint = target;
    }

    public void Refresh(CompoundBag? storage)
    {
        var current = storage?.FlowAccount?.Revision ?? -1;
        if (bag == storage && revision == current)
            return;

        bag = storage;
        revision = current;
        Rebuild();
    }

    public override void _Draw()
    {
        foreach (var row in rows)
        {
            if (row.Header)
            {
                DrawReserve(row);
            }
            else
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
                ToggleSelected();
                AcceptEvent();
            }

            ShowHint();
        }
        else if (input.IsActionPressed("ui_accept"))
        {
            ToggleSelected();
            ShowHint();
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

    private static string Number(float amount)
    {
        return amount.ToString(amount is > 0 and < 0.1f ? "0.###" : "0.##", CultureInfo.CurrentCulture);
    }

    private void ToggleSelected()
    {
        if (selected < 0 || selected >= rows.Count || !rows[selected].Header)
            return;

        var compound = rows[selected].Compound;
        if (!expanded.Remove(compound))
            expanded.Add(compound);

        Rebuild();
    }

    private void Rebuild()
    {
        rows.Clear();
        float y = 0;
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
                rows.Add(new Row(id, string.Empty, true, true, y, 33, bag.GetCompoundAmount(id), capacity,
                    net, 1, default));
                y += 33;
                if (account == null)
                    continue;

                float attributed = 0;
                foreach (var (key, flow) in account.Rates)
                {
                    if (key.Compound != id || flow.Actual + flow.Extra < 0.00001f)
                        continue;

                    scale = Math.Max(scale, flow.Actual + flow.Extra);
                    attributed += key.Gain ? flow.Actual : -flow.Actual;
                    if (expanded.Contains(id))
                    {
                        rows.Add(new Row(id, key.Source, false, key.Gain, y, 20, flow.Actual, flow.Extra,
                            0, 1, flow));
                        y += 20;
                    }
                }

                // Direct stock adjustments (including redistribution) need not pass through Add/TakeCompound.
                float residual = net - attributed;
                if (Math.Abs(residual) > Math.Max(0.0001f, scale * 0.0005f))
                {
                    scale = Math.Max(scale, Math.Abs(residual));
                    if (expanded.Contains(id))
                    {
                        rows.Add(new Row(id, "FLOW_ADJUSTMENT", false, residual > 0, y, 20, Math.Abs(residual),
                            0, 0, 1, default));
                        y += 20;
                    }
                }

                // Keep the zero line and the row order stable while the rates change.
                rows.Sort(header + 1, rows.Count - header - 1, TransferOrder);
                for (int i = header + 1; i < rows.Count; ++i)
                    rows[i] = rows[i] with { Y = rows[header].Y + 33 + (i - header - 1) * 20 };

                for (int i = header; i < rows.Count; ++i)
                    rows[i] = rows[i] with { Scale = Math.Max(scale, 0.00001f) };
            }
        }

        CustomMinimumSize = new Vector2(230, y);
        GetParent<ScrollContainer>().CustomMinimumSize = new Vector2(0, Math.Min(y, 262));
        if (hovering || HasFocus())
            ShowHint();

        QueueRedraw();
    }

    private void DrawReserve(Row row)
    {
        var definition = SimulationParameters.GetCompound(row.Compound);
        if (definition.LoadedIcon != null)
            DrawTextureRect(definition.LoadedIcon, new Rect2(1, row.Y + 2, 20, 20), false);

        var colour = row.Net >= 0 ? Gain : Loss;
        DrawString(font, new Vector2(27, row.Y + 16), definition.Name, HorizontalAlignment.Left, Size.X - 130,
            14, TextColour);
        var amount = $"{Number(row.Actual)} / {Number(row.Extra)}";
        DrawString(font, new Vector2(Size.X - 110, row.Y + 16), amount, HorizontalAlignment.Right, 94, 13, TextColour);
        DrawString(font, new Vector2(Size.X - 11, row.Y + 16), expanded.Contains(row.Compound) ? "−" : "+",
            HorizontalAlignment.Left, -1, 14, TextColour);

        float width = Size.X - 28;
        float fill = Math.Clamp(row.Actual / row.Extra, 0, 1) * width;
        DrawRect(new Rect2(26, row.Y + 20, width, 6), Track);
        DrawRect(new Rect2(26, row.Y + 20, fill, 6), definition.BarColour.Darkened(0.32f) with { A = 0.84f });
        if (Math.Abs(row.Net) > 0.00001f)
        {
            float edge = 26 + Math.Clamp(fill, 1.5f, width - 1.5f);
            DrawRect(new Rect2(edge - 1.5f, row.Y + 19, 3, 8), colour);
            float length = row.Net / row.Scale * width * 0.20f;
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
        float y = row.Y + 9;
        DrawString(font, new Vector2(8, y + 4), Localization.Translate(row.Source), HorizontalAlignment.Left,
            left - 11, 12, TextColour);
        string rate = (row.Gain ? "+" : "−") + Number(row.Actual);
        DrawString(font, new Vector2(right + 3, y + 4), rate, HorizontalAlignment.Right, 41, 12,
            row.Gain ? Gain : Loss);
        DrawLine(new Vector2(left, y), new Vector2(right, y), Track, 2);
        float actual = row.Actual / row.Scale * half;
        float extra = row.Extra / row.Scale * half;
        float direction = row.Gain ? 1 : -1;
        DrawRect(new Rect2(row.Gain ? centre : centre - actual, y - 2, actual, 4), row.Gain ? Gain : Loss);
        float end = centre + actual * direction;
        if (extra > 0)
            DrawRect(new Rect2(row.Gain ? end : end - extra, y - 1, extra, 2), Headroom);

        DrawLine(new Vector2(centre, y - 4), new Vector2(centre, y + 4), TextColour, 1);
    }

    private void ShowHint()
    {
        if (hint == null || selected < 0 || selected >= rows.Count || !IsVisibleInTree())
        {
            hint?.Hide();
            return;
        }

        var row = rows[selected];
        string compound = SimulationParameters.GetCompound(row.Compound).Name;
        string message;
        if (row.Header)
        {
            message = Localization.Translate("FLOW_RESERVE_HINT").FormatSafe(compound, Number(row.Actual),
                Number(row.Extra), row.Net.ToString("+0.###;-0.###;0", CultureInfo.CurrentCulture));
        }
        else
        {
            string source = Localization.Translate(row.Source);
            message = (row.Gain ? Localization.Translate("FLOW_GAIN_HINT") : Localization.Translate("FLOW_USE_HINT"))
                .FormatSafe(source, Number(row.Actual), compound);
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

        hint.Text = message;
        hint.Show();
        hint.Size = new Vector2(255, 0);
        var bounds = CockpitPanel.GetHudRect(GetParent<Control>());
        var screen = hint.GetViewportRect().Size;
        hint.Position = new Vector2(Math.Clamp(bounds.End.X + 9, 0, Math.Max(0, screen.X - hint.Size.X)),
            Math.Clamp(bounds.Position.Y + row.Y - GetParent<ScrollContainer>().ScrollVertical, 0,
                Math.Max(0, screen.Y - hint.Size.Y)));
    }

    private void ClearHover()
    {
        hovering = false;
        hint?.Hide();
    }

    private readonly record struct Row(Compound Compound, string Source, bool Header, bool Gain, float Y, float Height,
        float Actual, float Extra, float Net, float Scale, CompoundFlowAccount.Flow Flow);
}
