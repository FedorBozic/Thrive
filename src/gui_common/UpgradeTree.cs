using System;
using System.Collections.Generic;
using Godot;

/// <summary>
///   A modal tree of choices. The caller supplies the transitions, presentation and eligibility.
///   Walk outwards from the inherited choice, displaying each reachable option once, even for
///   reversible graphs. The selected option may differ from the root after a pending edit.
/// </summary>
public partial class UpgradeTree : TopLevelContainer
{
    private readonly List<List<UpgradeIconButton>> levels = new();
    private readonly List<(UpgradeIconButton From, UpgradeIconButton To)> links = new();

#pragma warning disable CA2213 // Owned children
    private readonly Label heading = new();
    private readonly Label hint = new();
    private readonly Button close = new() { Text = "CLOSE" };
    private readonly Control graph = new() { Name = "Graph", MouseFilter = MouseFilterEnum.Ignore };
    private readonly PanelContainer requirements = new()
    {
        Name = "Requirements",
        MouseFilter = MouseFilterEnum.Ignore,
        ZIndex = 2,
        Visible = false,
    };

    private readonly CustomRichTextLabel reason = new()
    {
        CustomMinimumSize = new Vector2(332, 0),
        FitContent = true,
        ScrollActive = false,
        MouseFilter = MouseFilterEnum.Ignore,
    };

    private Control? inspector;
    private UpgradeIconButton? hovered;
#pragma warning restore CA2213

    private int rows;
    private Vector2? origin;
    private float dividerY;
    private float inspectorHeight = 620;
    private float? inspectorWidth;
    private Action? refreshOptions;

    public override bool CloseWhenOtherModalOpens => inspector == null;

    public int ConnectionCount => links.Count;

    /// <summary>
    ///   With an inspector, selecting a node keeps the tree open for further edits or confirmation.
    ///   Without one, selecting an option closes the tree immediately.
    /// </summary>
    public void AttachInspector(Control panel, float? width = null)
    {
        inspector = panel;
        inspectorWidth = width;
        AddChild(panel);
    }

    public void SetInspectorHeight(float height)
    {
        inspectorHeight = Math.Max(240, height);
        Layout();
    }

    public override void _Ready()
    {
        FullRect = true;
        AddChild(graph);
        AddChild(heading);
        AddChild(hint);
        AddChild(close);
        AddChild(requirements);
        requirements.AddChild(reason);
        requirements.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color("0d283b"),
            BorderColor = new Color("efb567"),
            BorderWidthLeft = 3,
            ContentMarginLeft = 14,
            ContentMarginRight = 14,
            ContentMarginTop = 10,
            ContentMarginBottom = 10,
        });
        reason.AddThemeFontSizeOverride("normal_font_size", 16);
        requirements.Resized += FitRequirements;
        Closed += ClearRequirements;
        MouseExited += ClearRequirements;
        close.Pressed += Close;
        heading.AddThemeFontSizeOverride("font_size", 26);
        heading.AddThemeColorOverride("font_color", new Color("bceaff"));
        hint.AddThemeFontSizeOverride("font_size", 16);
        hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        close.CustomMinimumSize = new Vector2(96, 38);
        Resized += Layout;
    }

    public void OpenFrom(Control? source)
    {
        origin = source == null ? null : source.GetGlobalTransformWithCanvas() * (source.Size / 2);
        OpenModal();
    }

    /// <summary>
    ///   Reprice an open tree without replacing buttons in the middle of a press or losing keyboard focus.
    /// </summary>
    public void RefreshOptions()
    {
        if (IsVisibleInTree())
            refreshOptions?.Invoke();
    }

    public void Populate<T>(string title, string description, T root, IReadOnlyList<T> choices,
        Func<T, T, bool> connects, Func<T, Option> describe, Action<T> choose)
        where T : notnull
    {
        heading.Text = title;
        hint.Text = description;
        graph.FreeChildren();
        ClearRequirements();
        levels.Clear();
        links.Clear();
        rows = 1;
        var nodes = new Dictionary<T, Branch>();
        var expanded = new HashSet<T>();
        var queue = new Queue<T>();
        var first = Add(root, null);
        while (queue.TryDequeue(out var source))
        {
            var parent = nodes[source];
            expanded.Add(source);
            foreach (var key in choices)
            {
                if (expanded.Contains(key) || !connects(source, key))
                    continue;

                if (!nodes.TryGetValue(key, out var target))
                {
                    target = Add(key, parent);
                    parent.Children.Add(target);
                }
                else if (parent.Level == target.Level)
                {
                    JoinBranches(parent, target);
                }

                links.Add((parent.Button, target.Button));
            }
        }

        AddToLayout(first);
        refreshOptions = () =>
        {
            ClearRequirements();
            foreach (var (key, branch) in nodes)
                ApplyOption(branch.Button, describe(key));

            Layout();
        };

        Branch Add(T key, Branch? parent)
        {
            var option = describe(key);
            var button = new UpgradeIconButton { Name = key.ToString() ?? option.Title };
            button.Pressed += () =>
            {
                if (button.Disabled || button.Selected)
                    return;

                if (inspector == null)
                {
                    Close();
                }
                else
                {
                    foreach (var node in nodes.Values)
                    {
                        var item = node.Button;
                        if (item.Selected == (item == button))
                            continue;

                        item.Selected = item == button;
                        item.GetChild<Label>(0).AddThemeColorOverride("font_color", TitleColour(item));
                        item.QueueRedraw();
                    }
                }

                choose(key);
            };

            ApplyOption(button, option);
            graph.AddChild(button);

            var branch = new Branch(button, parent);
            nodes.Add(key, branch);
            queue.Enqueue(key);
            return branch;
        }
    }

    public override void _GuiInput(InputEvent input)
    {
        if (input is InputEventMouse mouse)
        {
            foreach (var level in levels)
            {
                foreach (var button in level)
                {
                    if (!button.Disabled || !button._HasPoint(mouse.Position - graph.Position - button.Position))
                        continue;

                    if (hovered != button)
                        ShowRequirements(button);

                    AcceptEvent();
                    return;
                }
            }

            ClearRequirements();
        }

        if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left or MouseButton.Right })
        {
            AcceptEvent();
            Close();
        }
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color("030f1be2"));
        var divider = new Vector2(heading.Position.X, dividerY);
        DrawLine(divider, new Vector2(Size.X - divider.X, divider.Y), new Color("65bfe266"), 1);

        var points = new Vector2[33];
        foreach (var (from, to) in links)
        {
            var start = from.GetRect().GetCenter();
            var end = to.GetRect().GetCenter();

            // A link between siblings bends around their captions.
            bool sameLevel = start.X == end.X;
            var handle = new Vector2(sameLevel ? 92 : (end.X - start.X) * 0.55f, 0);
            var incoming = sameLevel ? end + handle : end - handle;
            for (int i = 0; i < points.Length; ++i)
                points[i] = start.BezierInterpolate(start + handle, incoming, end, i / 32.0f);

            bool active = to.Selected || !to.Disabled;
            DrawPolyline(points, active ? new Color("489fd1") : new Color("35576b"), active ? 3 : 2, true);
        }
    }

    protected override void OnOpen()
    {
        Layout();
    }

    private static Color TitleColour(UpgradeIconButton button)
    {
        return button.Selected ? new Color("6ce5ce") :
            button.Disabled ? new Color("91a9b8") : new Color("e0f5ff");
    }

    private static void SetLabel(Control button, int index, string text, Color colour)
    {
        if (index < button.GetChildCount())
        {
            var existing = button.GetChild<Label>(index);
            existing.Text = text;
            existing.AddThemeColorOverride("font_color", colour);
            return;
        }

        var label = new Label
        {
            Text = text,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        label.AddThemeColorOverride("font_color", colour);
        button.AddChild(label);
    }

    /// <summary>
    ///   When two paths meet at the same depth, place them side by side. Move the upper path
    ///   to the bottom of its group and the lower one to the top until they share a parent.
    /// </summary>
    private static void JoinBranches(Branch upper, Branch lower)
    {
        while (upper.Parent != lower.Parent)
        {
            var above = upper.Parent!;
            var below = lower.Parent!;
            above.Children.Remove(upper);
            above.Children.Add(upper);
            below.Children.Remove(lower);
            below.Children.Insert(0, lower);
            upper = above;
            lower = below;
        }

        var siblings = upper.Parent!.Children;
        siblings.Remove(lower);
        siblings.Insert(siblings.IndexOf(upper) + 1, lower);
    }

    private void ApplyOption(UpgradeIconButton button, Option option)
    {
        button.Icon = option.Icon;
        button.Disabled = !option.Enabled || (option.Selected && inspector == null);
        button.Selected = option.Selected;
        button.TooltipText = option.Tooltip ?? option.Title;
        button.AccessibilityName = option.Title + " " + option.Caption;

        // Disabled choices pass motion to the graph's modal, which also handles their captions.
        button.MouseFilter = button.Disabled ? MouseFilterEnum.Ignore : MouseFilterEnum.Stop;
        button.FocusMode = button.Disabled ? FocusModeEnum.None : FocusModeEnum.All;
        button.MouseDefaultCursorShape = button.Disabled ? CursorShape.Arrow : CursorShape.PointingHand;
        var colour = TitleColour(button);
        SetLabel(button, 0, option.Title, colour);
        if (!string.IsNullOrEmpty(option.Caption))
        {
            SetLabel(button, 1, option.Caption, option.Enabled ? new Color("81d2ff") : colour);
        }
        else if (button.GetChildCount() > 1)
        {
            button.GetChild(1).Free();
        }
    }

    private void ClearRequirements()
    {
        hovered = null;
        requirements.Hide();
    }

    private void ShowRequirements(UpgradeIconButton button)
    {
        hovered = button;
        var text = button.TooltipText;
        var end = text.IndexOf('\n');
        reason.ExtendedBbcode = end < 0 ? text : "[color=#ffd089][b]" + text[..end] + "[/b][/color]" + text[end..];
        var rect = button.GetRect();
        float width = requirements.GetCombinedMinimumSize().X;
        float x = graph.Position.X + rect.End.X + 14;
        if (x + width > (inspector?.Position.X ?? Size.X) - 8 && rect.Position.X > width + 22)
            x = graph.Position.X + rect.Position.X - width - 14;

        requirements.Position = new Vector2(x, graph.Position.Y + rect.Position.Y);
        requirements.Show();
        requirements.ResetSize();
        FitRequirements();
    }

    private void FitRequirements()
    {
        requirements.Position = requirements.Position.Clamp(Vector2.One * 8,
            (Size - requirements.Size - Vector2.One * 8).Max(Vector2.One * 8));
    }

    private void AddToLayout(Branch branch)
    {
        if (levels.Count == branch.Level)
            levels.Add(new List<UpgradeIconButton>());

        var level = levels[branch.Level];
        level.Add(branch.Button);
        rows = Math.Max(rows, level.Count);
        foreach (var child in branch.Children)
            AddToLayout(child);
    }

    private void Layout()
    {
        if (levels.Count == 0 || !IsVisibleInTree())
            return;

        float margin = Size.X * 0.055f;
        heading.Position = new Vector2(margin, 22);
        close.Position = new Vector2(Size.X - margin - close.Size.X, 30);
        hint.Position = heading.Position + new Vector2(0, heading.Size.Y + 3);
        hint.Size = new Vector2(close.Position.X - margin - 20, 0);

        // The previous minimum height can still reflect the pre-popup width. Measure the wrapped lines.
        dividerY = hint.Position.Y + hint.GetLineCount() * hint.GetLineHeight() + 14;
        float top = dividerY + 11;
        float height = Size.Y - top - 12;
        float rowHeight = Math.Min(180, height / rows);
        float left = Math.Clamp(origin?.X ?? Size.X * 0.16f, 92, Math.Max(92, Size.X / 4));
        float right = Size.X - Math.Max(96, Size.X * 0.06f);
        if (inspector != null)
        {
            float width = inspectorWidth ?? Math.Clamp(Size.X * 0.32f, 458, 550);
            inspector.Size = new Vector2(width, Math.Min(height - 24, inspectorHeight));
            inspector.Position = new Vector2(Size.X - margin - inspector.Size.X,
                top + (height - inspector.Size.Y) / 2).Round();
            right = inspector.Position.X - Math.Min(rowHeight < 95 ? 245 : 185, Size.X * 0.2f);
            if (levels.Count == 1)
            {
                left = inspector.Position.X / 2;
            }
            else if (levels.Count > 2 && rowHeight >= 95)
            {
                // Leave room for names below the icons on deep trees. At small resolutions
                // the card's original position can otherwise consume a whole column.
                float inset = Math.Clamp(inspector.Position.X / (2 * levels.Count), 86, 185);
                right = inspector.Position.X - inset;
                left = Math.Min(left, Math.Max(inset, right - 190 * (levels.Count - 1)));
            }
        }

        float columnWidth = levels.Count == 1 ? 300 : (right - left) / (levels.Count - 1);
        for (int i = 0; i < levels.Count; ++i)
        {
            var level = levels[i];
            float spacing = Math.Min(height / level.Count, rowHeight * 1.65f);

            // In a long final column (e.g. all vacuole compounds), use the space beside the icons.
            bool beside = inspector != null && i == levels.Count - 1 && spacing < 95;
            int fontSize = spacing < 108 || (inspector != null && columnWidth < 180) ? 14 : 16;
            bool captions = level.Exists(button => button.GetChildCount() > 1);
            float textHeight = beside ? 0 : fontSize * (captions ? 2.8f : 1.5f);
            float diameter = Math.Clamp(Math.Min(spacing - textHeight - 6, columnWidth * 0.6f), 34, 104);
            float y = top + (height - (level.Count - 1) * spacing - diameter - textHeight) / 2;
            if (i == 0 && origin.HasValue && levels.Count > 1)
                y = Math.Clamp(origin.Value.Y - diameter / 2, top, Math.Max(top, top + height - diameter - textHeight));

            foreach (var button in level)
            {
                button.Size = new Vector2(diameter, diameter);
                button.Position = new Vector2(left + i * columnWidth - diameter / 2, y).Round();
                float labelY = beside ? (diameter - fontSize * button.GetChildCount() * 1.3f) / 2 : diameter + 1;
                float width = Math.Min(Math.Min(columnWidth - 4, inspector == null ? 240 : 340),
                    button.GetRect().GetCenter().X * 2 - 12);
                float labelX = (diameter - width) / 2;
                if (beside)
                {
                    labelX = diameter + 10;
                    width = inspector!.Position.X - button.Position.X - labelX - 10;
                }

                foreach (Label label in button.GetChildren())
                {
                    label.HorizontalAlignment = beside ? HorizontalAlignment.Left : HorizontalAlignment.Center;
                    label.AddThemeFontSizeOverride("font_size", label.GetIndex() == 0 ? fontSize : fontSize - 2);
                    label.Position = new Vector2(labelX, labelY).Round();
                    label.Size = new Vector2(width, 0);
                    labelY += label.Size.Y;
                }

                y += spacing;
            }
        }

        QueueRedraw();
    }

    public readonly record struct Option(string Title, UpgradeIconButton.DrawIcon Icon, bool Enabled,
        bool Selected = false, string? Caption = null, string? Tooltip = null);

    private sealed class Branch(UpgradeIconButton button, Branch? parent)
    {
        public UpgradeIconButton Button { get; } = button;
        public Branch? Parent { get; } = parent;
        public int Level { get; } = parent == null ? 0 : parent.Level + 1;
        public List<Branch> Children { get; } = new();
    }
}
