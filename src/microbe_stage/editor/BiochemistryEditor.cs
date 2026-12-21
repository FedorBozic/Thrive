using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using UnlockConstraints;

/// <summary>
///   Shows inherited opportunities alongside environmental constraints. The current patch
///   affects production, while only completed generations count toward lineage history.
/// </summary>
public partial class BiochemistryEditor : ScrollContainer
{
    private readonly List<PathwayRow> rows = new();

#pragma warning disable CA2213 // Child controls belong to this node.
    private readonly Label exposure = new();
    private readonly Label families = new();
#pragma warning restore CA2213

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
        AddLabel(list, exposure, 14);
        AddLabel(list, families, 13);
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

    public void Refresh(IReadOnlyList<OrganelleTemplate> systems, MicrobeSpecies parent, IBiomeConditions biome,
        bool freebuild, double costMultiplier)
    {
        var history = parent.History;
        exposure.Text = Localization.Translate("BIOCHEMISTRY_LIGHT").FormatSafe(history.Sunlit);
        var known = new List<string>();
        if (history.Families.HasFlag(ProteinFamilies.LightHarvesting))
            known.Add(Localization.Translate("BIOCHEMISTRY_LIGHT_FAMILY"));
        if (history.Families.HasFlag(ProteinFamilies.SulfurOxidation))
            known.Add(Localization.Translate("CHEMO_SYNTHESIS"));
        if (history.Families.HasFlag(ProteinFamilies.IronOxidation))
            known.Add(Localization.Translate("IRON_OXIDATION"));

        families.Text = Localization.Translate("BIOCHEMISTRY_FAMILIES").FormatSafe(
            known.Count == 0 ? "\u2014" : string.Join(", ", known));

        foreach (var row in rows)
        {
            var definition = row.Definition;
            var current = systems.FirstOrDefault(o => o.Definition == definition);
            var inherited = parent.Organelles.FirstOrDefault(o => o.Definition == definition);
            int stage = BiochemicalHistory.StageOf(current);
            int next = BiochemicalHistory.NextStage(BiochemicalHistory.StageOf(inherited), stage, freebuild);
            bool eligible = !row.Selection.Undiscovered || current != null;
            row.Requirements.Visible = !eligible;
            row.Progress.Text = stage == 0 ? string.Empty :
                $"{stage}/{BiochemicalHistory.Mature}   \u00d7{BiochemicalHistory.Activity(stage):F2}";
            row.Action.Visible = row.Group.Visible && eligible && next > stage;
            row.Action.Disabled = current == null && row.Selection.Locked;
            var price = (stage == 0 ? definition.MPCost : BiochemicalHistory.DevelopmentCost) * costMultiplier;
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
            else if (definition.Innovation != PhototrophicPathway.None &&
                !BiochemicalHistory.Suitable(biome, definition.Innovation))
            {
                row.Status.Text = Localization.Translate("BIOCHEMISTRY_UNSUITABLE");
                row.Status.Modulate = Colors.Orange;
            }
            else if (stage == BiochemicalHistory.Mature)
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
    public (bool Available, string Action, string Hint) GetDevelopment(OrganelleDefinition definition)
    {
        var row = rows.First(item => item.Definition == definition);
        return (row.Action.Visible, row.Action.Text, row.Status.Text);
    }

    public void UpdateUnlocks(WorldAndPlayerDataSource source, bool lawk)
    {
        foreach (var row in rows)
        {
            var definition = row.Definition;
            row.Group.Visible = definition.LAWK || !lawk;
            if (!row.Selection.Undiscovered || !row.Group.Visible)
                continue;

            var text = new LocalizedStringBuilder();
            definition.GenerateUnlockRequirementsText(text, source);
            row.Requirements.ExtendedBbcode = text.ToString();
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
