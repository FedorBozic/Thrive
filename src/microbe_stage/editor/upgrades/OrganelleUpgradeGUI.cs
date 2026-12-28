using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using UnlockConstraints;

/// <summary>
///   All organelle upgrade entry points share one tree. An inherited option can anchor the tree
///   independently of the currently installed choice. Apply creates a single edit.
/// </summary>
public partial class OrganelleUpgradeGUI : Control
{
#pragma warning disable CA2213 // Owned controls and the source card
    private UpgradeTree tree = null!;
    private CustomRichTextLabel description = null!;
    private Container settings = null!;
    private ScrollContainer scroll = null!;
    private Label title = null!;
    private Label costLabel = null!;
    private Button apply = null!;
    private Control? source;
#pragma warning restore CA2213

    private ICellEditorComponent? storedEditor;
    private ICellEditorData? editor;
    private IOrganelleUpgrader? upgrader;
    private OrganelleTemplate? openedForOrganelle;
    private OrganelleUpgradeChoice? selection;
    private UpgradeGraph<string>? transitions;
    private string rootId = string.Empty;

    [Signal]
    public delegate void AcceptedEventHandler();

    public static bool IsAvailable(OrganelleDefinition definition, bool bacterial)
    {
        if ((definition.HasPilusComponent || definition.PenetrationSlider != null) && !bacterial)
            return false;

        return !string.IsNullOrEmpty(definition.UpgradeGUI) || definition.AvailableUpgrades.Count > 0;
    }

    public override void _Ready()
    {
        var inspector = GetNode<PanelContainer>("Inspector");
        title = inspector.GetNode<Label>("Body/Title");
        scroll = inspector.GetNode<ScrollContainer>("Body/Scroll");
        settings = scroll.GetNode<Container>("Content/Settings");
        costLabel = inspector.GetNode<Label>("Body/Buttons/Cost");
        apply = inspector.GetNode<Button>("Body/Buttons/Apply");
        apply.Pressed += OnAccept;
        inspector.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color("0c2436f5"),
            BorderColor = new Color("4286a9"),
            BorderWidthTop = 2,
            ContentMarginLeft = 18,
            ContentMarginRight = 18,
            ContentMarginTop = 16,
            ContentMarginBottom = 16,
        });
        description = new CustomRichTextLabel { FitContent = true, ScrollActive = false };
        description.AddThemeFontSizeOverride("normal_font_size", 16);
        var content = settings.GetParent<Container>();
        content.AddChild(description);
        content.MoveChild(description, 0);

        RemoveChild(inspector);
        tree = new UpgradeTree { Name = "UpgradeTree" };
        AddChild(tree);
        tree.AttachInspector(inspector);
        content.MinimumSizeChanged += ResizeInspector;
        title.MinimumSizeChanged += ResizeInspector;
        tree.Closed += OnClosed;

        void ResizeInspector()
        {
            // The scroll container can shrink even when the contents cannot.
            tree.SetInspectorHeight(inspector.GetCombinedMinimumSize().Y + content.GetCombinedMinimumSize().Y + 12);
        }
    }

    public void OpenForOrganelle(OrganelleTemplate organelle, ICellEditorComponent editorComponent,
        ICellEditorData editorData, float costMultiplier, GameProperties currentGame, Control? origin)
    {
        // Clear the previous editor to avoid sending previews while initializing the custom controls.
        ClearPreview();
        source = origin;
        openedForOrganelle = organelle;
        var definition = organelle.Definition;
        Node? instance = null;
        settings.FreeChildren();
        if (!string.IsNullOrEmpty(definition.UpgradeGUI))
        {
            var scene = GD.Load<PackedScene>(definition.UpgradeGUI);
            if (scene == null)
            {
                GD.PrintErr($"Failed to load upgrader scene for organelle of type {definition.InternalName}");
                return;
            }

            instance = scene.Instantiate();
            settings.AddChild(instance);
            upgrader = instance as IOrganelleUpgrader;
            if (upgrader != null)
            {
                upgrader.OnStartFor(organelle, currentGame, costMultiplier);
                upgrader.OnSettingsChanged += UpdateCostPreview;

                if (organelle.BacterialGeometry != null &&
                    instance.GetNodeOrNull<Node>("Preview") is AppendagePreview preview &&
                    editorData.EditedCellOrganelles is { } systems)
                {
                    preview.ApplyCell(organelle, systems, editorData.EditedCellProperties);
                }
            }
        }

        var choices = GetChoices(organelle, instance);
        if (choices.Count == 0)
        {
            GD.PrintErr($"No upgrade options for {definition.InternalName}");
            return;
        }

        editor = editorData;
        storedEditor = editorComponent;
        var installed = choices.FirstOrDefault(choice => choice.Installed) ?? choices[0];
        var byId = choices.ToDictionary(choice => choice.Id);

        // Ordinary mutually exclusive features have no ancestry requirements. A custom graph
        // stays rooted in the inherited option even if the player reopens it after an edit.
        rootId = installed.Id;
        transitions = choices.Count == 1 ? null : definition.UpgradeTransitions;
        if (transitions != null && currentGame.GameWorld.PlayerSpecies is MicrobeSpecies parent)
        {
            var original = BacterialExpression.InheritedSystem(parent, organelle);
            var inherited = OrganelleUpgradeChoice.ActiveId(definition, original?.Upgrades);
            if (byId.ContainsKey(inherited))
                rootId = inherited;
        }

        var hint = transitions == null || editor.FreeBuilding ? Localization.Translate("ORGANELLE_UPGRADE_HINT") :
            Localization.Translate("ORGANELLE_UPGRADE_BRANCH_HINT");
        tree.Populate(definition.NameWithoutSpecialCharacters, hint, rootId, byId.Keys.ToList(),
            (from, to) => transitions?.Adjacent(from, to) ?? from == rootId,
            id => Describe(byId[id], byId),
            id => Select(byId[id]));
        Select(installed);
        tree.OpenFrom(source);
    }

    private static List<OrganelleUpgradeChoice> GetChoices(OrganelleTemplate organelle, Node? custom)
    {
        var definition = organelle.Definition;
        if (custom is IOrganelleUpgradeChoices provider)
            return provider.GetChoices(organelle).ToList();

        if (definition.AvailableUpgrades.Count > 0 && !definition.UpgraderSkipDefaultControls)
            return OrganelleUpgradeChoice.Features(organelle).ToList();

        // Continuous upgrades without their own choice provider use one node and the original controls.
        if (custom is IOrganelleUpgrader)
        {
            return
            [
                new OrganelleUpgradeChoice(definition.InternalName, definition.NameWithoutSpecialCharacters,
                    string.Empty, true, _ => { }),
            ];
        }

        return [];
    }

    private static string Price(double cost)
    {
        return Localization.Translate("MP_COST").FormatSafe((-cost).ToString("+0.##;-0.##;0"));
    }

    private bool MeetsRequirements(OrganelleUpgradeChoice choice, out LocalizedStringBuilder? checklist,
        IReadOnlyDictionary<string, OrganelleUpgradeChoice>? choices = null)
    {
        var organelle = openedForOrganelle!;

        // Action validation uses the same checks without building the display text.
        bool allowed = choice.UnavailableReason == null;
        checklist = choices != null && choice.UnavailableReason != null ?
            ConditionSet.AppendRequirement(null, false, choice.UnavailableReason) : null;
        if (transitions != null && !editor!.FreeBuilding && choice.Id != rootId)
        {
            bool adjacent = transitions.Adjacent(rootId, choice.Id);
            allowed &= adjacent;
            if (choices != null)
            {
                var names = transitions.Neighbours(choice.Id).Select(id => choices[id].Name);
                var hint = Localization.Translate("UPGRADE_REQUIRES_PARENT").FormatSafe(string.Join(", ", names));
                checklist = ConditionSet.AppendRequirement(checklist, adjacent, hint);
            }
        }

        if (!organelle.Definition.UpgradeRules.TryGetValue(choice.Id, out var rule))
            return allowed;

        bool compatible = rule.Allows(organelle.BacterialGeometry?.Shape.Form);
        allowed &= compatible;
        if (choices != null && (rule.AllowedForms ?? rule.ExcludedForms) is { Length: > 0 } forms)
        {
            var hint = rule.AllowedForms != null ? Localization.Translate("UPGRADE_REQUIRES_FORM") :
                Localization.Translate("UPGRADE_EXCLUDES_FORM");
            checklist = ConditionSet.AppendRequirement(checklist, compatible,
                hint.FormatSafe(string.Join(", ", forms.Select(BacterialFormSelector.Title))));
        }

        if (!choice.Installed && !editor!.FreeBuilding && rule.UnlockConditions is { } sets)
        {
            if (choices != null)
            {
                checklist?.Append("\n\n");
                checklist ??= new LocalizedStringBuilder();
            }

            allowed &= ConditionSet.EvaluateAlternatives(sets, editor.UnlocksDataSource, checklist);
        }

        return allowed;
    }

    private UpgradeTree.Option Describe(OrganelleUpgradeChoice choice,
        IReadOnlyDictionary<string, OrganelleUpgradeChoice> choices)
    {
        bool eligible = MeetsRequirements(choice, out var checklist, choices);
        var organelle = openedForOrganelle!;
        var preview = organelle.Clone();
        preview.ModifiableUpgrades ??= new OrganelleUpgrades();
        choice.Configure(preview.ModifiableUpgrades);
        var texture = choice.Icon ?? organelle.Definition.LoadedIcon;
        var tint = choice.Icon == null || choice.Icon == organelle.Definition.LoadedIcon ?
            Photosynthesis.SystemColour(preview).Lightened(0.15f) : Colors.White;
        double cost = 0;
        if (eligible && !choice.Installed && TryCreateUpgradeAction(choice, out var action) && action != null)
            cost = editor!.WhatWouldActionsCost([action]);

        bool affordable = editor!.CheckEnoughMPForAction(cost, false);
        var caption = choice.Installed ? Localization.Translate("ORGANELLE_UPGRADE_INSTALLED") :
            editor.FreeBuilding || cost == 0 ? null : Price(cost);
        if (!affordable)
        {
            checklist = ConditionSet.AppendRequirement(checklist, false,
                Price(cost) + " · " + Localization.Translate("NOT_ENOUGH_MUTATION_POINTS"));
        }

        if (choice.Id == rootId && !choice.Installed)
            caption = Localization.Translate("ORGANELLE_UPGRADE_INHERITED");

        return new UpgradeTree.Option(choice.Name, choice.Draw ?? DrawIcon, eligible && affordable,
            choice.Installed, caption, checklist);

        void DrawIcon(CanvasItem canvas, Vector2 centre, float radius, Color colour)
        {
            if (texture == null)
                return;

            var size = texture.GetSize();
            size *= radius * 2 / Math.Max(size.X, size.Y);
            canvas.DrawTextureRect(texture, new Rect2(centre - size / 2, size), false, tint);
        }
    }

    private void Select(OrganelleUpgradeChoice choice)
    {
        selection = choice;
        title.Text = choice.Name;
        description.Visible = !string.IsNullOrEmpty(choice.Description);
        description.ExtendedBbcode = choice.Description;
        scroll.ScrollVertical = 0;
        choice.Select?.Invoke();
        UpdateCostPreview();
    }

    private void OnAccept()
    {
        if (storedEditor == null || selection == null || apply.Disabled ||
            !TryCreateUpgradeAction(selection, out var action) || action == null)
        {
            return;
        }

        GUICommon.Instance.PlayButtonPressSound();

        // The preview must not be included in the cost calculations once the real action is applied.
        storedEditor.EndOrganelleUpgradeCostPreview();
        if (!storedEditor.ApplyOrganelleUpgrade(action))
        {
            UpdateCostPreview();
            return;
        }

        tree.Close();
        EmitSignal(SignalName.Accepted);
    }

    /// <summary>
    ///   Clone the installed state so changing a variant retains expression, yield and unrelated features.
    ///   No history action is needed for an unchanged implicit default.
    /// </summary>
    private bool TryCreateUpgradeAction(OrganelleUpgradeChoice choice, out OrganelleUpgradeActionData? action)
    {
        action = null;
        if (storedEditor == null || openedForOrganelle == null || !MeetsRequirements(choice, out _))
            return false;

        var oldUpgrades = openedForOrganelle.ModifiableUpgrades ?? new OrganelleUpgrades();
        if (choice.Installed && (upgrader == null ||
                (oldUpgrades.CustomUpgradeData == null && upgrader.IsCurrentStateDefault())))
        {
            return true;
        }

        var candidate = oldUpgrades.Clone();
        choice.Configure(candidate);
        if (upgrader != null && !upgrader.ApplyChanges(storedEditor, candidate))
            return false;

        if (!candidate.Equals(oldUpgrades))
            action = new OrganelleUpgradeActionData(oldUpgrades, candidate, openedForOrganelle);

        return true;
    }

    private void UpdateCostPreview()
    {
        if (storedEditor == null || editor == null || selection == null)
            return;

        bool valid = TryCreateUpgradeAction(selection, out var action);
        storedEditor.ShowOrganelleUpgradeCostPreview(action);
        var cost = action == null ? 0 : editor.WhatWouldActionsCost([action]);
        bool affordable = editor.CheckEnoughMPForAction(cost, false);
        apply.Disabled = !valid || action == null || !affordable;
        costLabel.Text = editor.FreeBuilding ? Localization.Translate("INFINITE_MP") : Price(cost);
        costLabel.Modulate = affordable ? new Color("91ddff") : new Color("ff948d");
    }

    private void ClearPreview()
    {
        storedEditor?.EndOrganelleUpgradeCostPreview();
        if (upgrader != null)
            upgrader.OnSettingsChanged -= UpdateCostPreview;

        storedEditor = null;
        editor = null;
        openedForOrganelle = null;
        selection = null;
        upgrader = null;
    }

    private void OnClosed()
    {
        ClearPreview();
        if (source != null && IsInstanceValid(source) && !source.IsQueuedForDeletion() && source.IsVisibleInTree())
            source.GrabFocus();

        source = null;
    }
}
