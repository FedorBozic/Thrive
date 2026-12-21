using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
///   Shows the same development offers and patch requirements as the organelle catalogue.
/// </summary>
public partial class BiochemistryEditor : ScrollContainer
{
    private readonly List<PathwayRow> rows = new();

    public void Initialize(IEnumerable<(OrganelleDefinition Definition, MicrobePartSelection Selection)> systems,
        Action<OrganelleDefinition> develop, Action back)
    {
        Name = "Pathways";
        Visible = false;
        HorizontalScrollMode = ScrollMode.Disabled;
        SizeFlagsVertical = SizeFlags.ExpandFill;
        var list = new VBoxContainer { Name = "List", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        list.AddThemeConstantOverride("separation", 5);
        AddChild(list);
        var header = new HBoxContainer();
        list.AddChild(header);
        var close = new Button { Text = "BACK", Name = "Back" };
        close.AddThemeFontSizeOverride("font_size", 14);
        close.Pressed += back;
        header.AddChild(close);
        AddLabel(header, new Label { Text = Localization.Translate("BIOCHEMISTRY") }, 18);
        foreach (var (definition, selection) in systems)
        {
            var group = new VBoxContainer();
            list.AddChild(group);
            group.AddChild(new HSeparator());
            var line = new HBoxContainer();
            group.AddChild(line);
            line.AddChild(new TextureRect
            {
                Texture = definition.LoadedIcon,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                CustomMinimumSize = new Vector2(26, 26),
            });
            AddLabel(line, new Label { Text = definition.UntranslatedName }, 16);
            var progress = new Label();
            AddLabel(line, progress, 14);
            progress.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
            progress.AutowrapMode = TextServer.AutowrapMode.Off;
            progress.Modulate = Colors.Aquamarine;
            var description = new CustomRichTextLabel { FitContent = true, ScrollActive = false };
            description.AddThemeFontSizeOverride("normal_font_size", 13);
            group.AddChild(description);
            description.ExtendedBbcode = definition.Description;
            var status = new Label();
            AddLabel(group, status, 13);
            var action = new Button { Name = definition.InternalName };
            action.AddThemeFontSizeOverride("font_size", 14);
            action.Pressed += () => develop(definition);
            group.AddChild(action);
            var requirements = new CustomRichTextLabel { FitContent = true, ScrollActive = false };
            requirements.AddThemeFontSizeOverride("normal_font_size", 13);
            group.AddChild(requirements);
            rows.Add(new PathwayRow(definition, selection, group, progress, status, action, requirements));
        }

        AddLabel(list, new Label { Text = Localization.Translate("BIOCHEMISTRY_HELP") }, 13);
    }

    public void Refresh(IReadOnlyList<OrganelleTemplate> systems, MicrobeSpecies parent,
        bool freebuild, double costMultiplier)
    {
        foreach (var row in rows)
        {
            var definition = row.Definition;
            var current = systems.FirstOrDefault(o => o.Definition == definition);
            var inherited = parent.Organelles.FirstOrDefault(o => o.Definition == definition);
            int stage = OrganelleDevelopment.StageOf(current);
            int next = OrganelleDevelopment.NextStage(OrganelleDevelopment.StageOf(inherited), stage, freebuild);
            bool eligible = !row.Selection.Undiscovered || current != null;
            row.Requirements.Visible = current == null && row.Selection.UnlockRequirements != null;
            row.Progress.Text = stage == 0 ? string.Empty :
                $"{stage}/{OrganelleDevelopment.Mature}   \u00d7{OrganelleDevelopment.Activity(stage):F2}";
            row.Action.Visible = row.Group.Visible && eligible && next > stage;
            row.Action.Disabled = current == null && row.Selection.Locked;
            var price = (stage == 0 ? definition.MPCost : OrganelleDevelopment.DevelopmentCost) * costMultiplier;
            var verb = stage switch
            {
                0 => Localization.Translate("BIOCHEMISTRY_DIVERSIFY"),
                1 => Localization.Translate("BIOCHEMISTRY_DUPLICATE"),
                _ => Localization.Translate("BIOCHEMISTRY_REFINE"),
            };
            row.Action.Text = freebuild ? verb : verb + "   " + Localization.Translate("MP_COST").FormatSafe(price);
            row.Status.Modulate = Colors.LightGray;
            if (!eligible)
            {
                row.Status.Text = string.Empty;
            }
            else if (stage == OrganelleDevelopment.Mature)
            {
                row.Status.Text = Localization.Translate("BIOCHEMISTRY_MATURE");
            }
            else
            {
                row.Status.Text = next == stage ? Localization.Translate("BIOCHEMISTRY_WAIT") : string.Empty;
            }

            row.Status.Visible = row.Status.Text.Length > 0;
        }
    }

    // The catalogue mirrors these controls so eligibility, development limits and costs stay identical.
    public (bool Available, string Action) GetDevelopment(OrganelleDefinition definition)
    {
        var row = rows.First(item => item.Definition == definition);
        return (row.Action.Visible, row.Action.Text);
    }

    public void UpdateUnlocks(bool lawk)
    {
        foreach (var row in rows)
        {
            row.Group.Visible = row.Definition.LAWK || !lawk;
            row.Requirements.ExtendedBbcode = row.Selection.UnlockRequirements?.ToString();
        }
    }

    private static void AddLabel(Control parent, Label label, int size)
    {
        label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.AddThemeFontSizeOverride("font_size", size);
        parent.AddChild(label);
    }

    private sealed record PathwayRow(OrganelleDefinition Definition, MicrobePartSelection Selection,
        VBoxContainer Group, Label Progress, Label Status, Button Action, CustomRichTextLabel Requirements);
}
