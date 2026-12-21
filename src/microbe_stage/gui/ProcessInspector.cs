using System;
using System.Collections.Generic;
using AutoEvo;
using Godot;

/// <summary>
///   Shared inspector for the live process panel, cell editor and species pages. The selector keeps
///   separate reaction variants separate even when their translated names or displayed rates coincide.
/// </summary>
public partial class ProcessInspector : VBoxContainer
{
    private readonly List<Patch> patches = new();

#pragma warning disable CA2213 // Owned by the scene tree
    private readonly OptionButton reaction = new() { Name = "Reaction", FitToLongestItem = false };
    private readonly Label singleReaction = new();
    private readonly OptionButton location = new() { Name = "Patch", FitToLongestItem = false };
    private readonly Button neutral = new() { Name = "Neutral", ToggleMode = true };
    private readonly Label context = new();
    private readonly Label note = new();
    private readonly ScrollContainer scroll = new();
    private readonly ProcessFactorList factors = new();
    private CustomWindow window = null!;
#pragma warning restore CA2213

    private List<ProcessInspection> reactions = null!;
    private LocalizedString? patchName;
    private MicrobeSpecies? species;
    private SimulationCache? cache;
    private Func<bool>? stillLive;
    private int selected;
    private double elapsed;

    public static void ShowEditor(Node parent, List<ProcessInspection> observations, int index, LocalizedString patch)
    {
        new ProcessInspector { reactions = observations, selected = index, patchName = patch }.Open(parent);
    }

    public static void ShowLive(Node parent, List<ProcessInspection> observations, LocalizedString patch,
        Func<bool> available)
    {
        new ProcessInspector { reactions = observations, patchName = patch, stillLive = available }.Open(parent);
    }

    public static void ShowSpecies(Node parent, MicrobeSpecies microbe, GameWorld world)
    {
        var current = world.Map.CurrentPatch;
        if (current == null)
            return;

        var simulation = new SimulationCache(world.WorldSettings);
        var estimates = ProcessInspection.InPatch(microbe, current.Biome, simulation);
        if (estimates.Count == 0)
            return;

        var view = new ProcessInspector { species = microbe, cache = simulation, reactions = estimates };
        view.patches.Add(current);
        foreach (var patch in world.Map.Patches.Values)
        {
            if (patch != current && patch.Visibility == MapElementVisibility.Shown)
                view.patches.Add(patch);
        }

        view.Open(parent);
    }

    public override void _Ready()
    {
        base._Ready();
        Name = "ProcessInspector";
        ProcessMode = ProcessModeEnum.Always;
        AddThemeConstantOverride("separation", 8);
        var heading = new HBoxContainer();
        AddChild(heading);
        context.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        context.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        context.AddThemeFontSizeOverride("font_size", 16);
        context.Modulate = Colors.Aquamarine;
        heading.AddChild(context);
        neutral.AddThemeFontSizeOverride("font_size", 14);
        neutral.Connect(BaseButton.SignalName.Pressed, new Callable(this, nameof(Refresh)));
        heading.AddChild(neutral);

        var selectors = new HBoxContainer();
        AddChild(selectors);
        singleReaction.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        singleReaction.AddThemeFontSizeOverride("font_size", 21);
        singleReaction.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        selectors.AddChild(singleReaction);
        foreach (var button in new[] { reaction, location })
        {
            button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            button.ClipText = true;
            button.AddThemeFontSizeOverride("font_size", 17);
            selectors.AddChild(button);
        }

        reaction.Connect(OptionButton.SignalName.ItemSelected, new Callable(this, nameof(SelectReaction)));
        location.Connect(OptionButton.SignalName.ItemSelected, new Callable(this, nameof(SelectPatch)));
        location.Visible = species != null;
        scroll.Name = "Details";
        scroll.HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled;
        scroll.SizeFlagsVertical = SizeFlags.ExpandFill;
        scroll.FollowFocus = true;
        AddChild(scroll);
        factors.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(factors);

        var footer = new HBoxContainer();
        AddChild(footer);
        note.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        note.AddThemeFontSizeOverride("font_size", 14);
        note.Modulate = Colors.LightGray;
        footer.AddChild(note);
        var close = new Button { Name = "Close", Text = "CLOSE", CustomMinimumSize = new Vector2(92, 0) };
        close.Connect(BaseButton.SignalName.Pressed, Callable.From(window.Close));
        footer.AddChild(close);
        window.Connect(TopLevelContainer.SignalName.Closed, new Callable(this, nameof(OnClosed)));
        RebuildSelectors();
    }

    public override void _ExitTree()
    {
        base._ExitTree();
        reactions[selected].StopReading();
    }

    public override void _Process(double delta)
    {
        if (stillLive == null || !IsVisibleInTree())
            return;

        elapsed += delta;
        if (elapsed < 0.25)
            return;

        elapsed = 0;
        if (!stillLive() || !reactions[selected].ReadLive())
        {
            window.Close();
            return;
        }

        Refresh();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged && IsNodeReady())
            RebuildSelectors();
    }

    private void Open(Node parent)
    {
        GUICommon.Instance.PlayButtonPressSound();
        window = GD.Load<PackedScene>("res://src/gui_common/dialogs/CustomWindow.tscn").Instantiate<CustomWindow>();
        window.Name = "ProcessDetails";
        window.WindowTitle = "PROCESS_INSPECT";
        window.ProcessMode = ProcessModeEnum.Always;
        var screen = parent.GetViewport().GetVisibleRect().Size;
        CustomMinimumSize = new Vector2(Math.Min(640, screen.X - 56), Math.Min(604, screen.Y - 108));
        window.AddChild(this);
        parent.AddChild(window);
        window.PopupCenteredShrink();
        Invoke.Instance.Queue(() =>
        {
            if (IsInsideTree() && IsVisibleInTree())
                neutral.GrabFocus();
        });
    }

    private void RebuildSelectors()
    {
        neutral.Text = Localization.Translate("PROCESS_SHOW_NEUTRAL");
        var previousPatch = Math.Max(location.Selected, 0);
        location.Clear();
        foreach (var patch in patches)
            location.AddItem(patch.VisibleName.ToString());

        if (patches.Count > 0)
            location.Select(previousPatch);

        reaction.Clear();
        for (int i = 0; i < reactions.Count; ++i)
        {
            string name = reactions[i].Process.Process.Name;
            if (reactions.Count > 1)
                name = $"{i + 1}   {name}";

            reaction.AddItem(name);
        }

        reaction.Visible = reactions.Count > 1;
        singleReaction.Visible = reactions.Count == 1;
        singleReaction.Text = reactions[0].Process.Process.Name;
        reaction.Select(selected);
        if (species != null)
        {
            context.Text = Localization.Translate("PROCESS_PATCH_POTENTIAL").FormatSafe(species.GetDisplayName());
            note.Text = Localization.Translate("PROCESS_PATCH_NOTE");
        }
        else if (stillLive != null)
        {
            context.Text = Localization.Translate("PROCESS_LIVE").FormatSafe(patchName!);
            note.Text = Localization.Translate("PROCESS_LIVE_NOTE");
        }
        else
        {
            context.Text = Localization.Translate("PROCESS_EDITOR").FormatSafe(patchName!);
            note.Text = Localization.Translate("PROCESS_EDITOR_NOTE");
        }

        SelectReaction(selected);
    }

    private void SelectPatch(long index)
    {
        if (species == null || cache == null)
            return;

        reactions = ProcessInspection.InPatch(species, patches[(int)index].Biome, cache);
        SelectReaction(selected);
    }

    private void SelectReaction(long index)
    {
        reactions[selected].StopReading();
        selected = (int)index;
        reactions[selected].ReadLive();
        scroll.ScrollVertical = 0;
        Refresh();
    }

    private void Refresh()
    {
        factors.Display(reactions[selected], neutral.ButtonPressed);
    }

    private void OnClosed()
    {
        reactions[selected].StopReading();

        // ModalManager still needs the window to return it to its owner on the next update.
        window.Connect(Node.SignalName.TreeEntered, Callable.From(window.QueueFree), (uint)ConnectFlags.OneShot);
    }
}
