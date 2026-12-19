using System;
using Godot;
using Newtonsoft.Json;

/// <summary>
///   A hotkey representing and visualizing an input for in-game actions.
/// </summary>
public partial class ActionButton : Button
{
#pragma warning disable CA2213
    private Panel? highlight;
    [Export]
    private TextureRect? iconRect;

    [Export]
    private KeyPrompt? keyPrompt;

    [Export]
    private ColorRect? hoverOverlay;

    private MarginContainer? badgeSlot;
    private Tween? hoverTween;

    private Texture2D? actionIcon;
#pragma warning restore CA2213

    private bool highlighted;

    private string actionName = string.Empty;

    [Export]
    public Color IdleIconColour { get; set; } = new(0.70f, 0.70f, 0.70f, 0.59f);

    public bool Highlighted
    {
        get => highlighted;
        set
        {
            if (highlighted == value)
                return;

            highlighted = value;
            if (hoverOverlay != null)
            {
                hoverTween?.Kill();
                hoverTween = CreateTween();
                hoverTween.TweenProperty(hoverOverlay, "modulate:a", value ? 1.0f : 0.0f, 0.15)
                    .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
            }

            UpdateIcon();
        }
    }

    /// <summary>
    ///   The icon for the action, displayed prominently at the center of the button.
    /// </summary>
    [Export]
    public Texture2D? ActionIcon
    {
        get => actionIcon;
        set
        {
            actionIcon = value;
            UpdateIcon();
        }
    }

    /// <summary>
    ///   The assigned Godot action event for the input.
    /// </summary>
    [Export]
    public string ActionName
    {
        get => actionName;
        set
        {
            actionName = value;
            UpdateKeyPrompt();
        }
    }

    /// <summary>
    ///   When <see cref="ActionName"/> is set this is the resolved StringName variant of that for easy access
    ///   without needing to construct string names constantly
    /// </summary>
    [JsonIgnore]
    public StringName? ActionNameAsStringName => keyPrompt?.ResolvedAction;

    public override void _Ready()
    {
        highlight = GetNode<Panel>("Highlight");
        if (hoverOverlay != null && keyPrompt != null && GetParent() is MarginContainer slot)
        {
            badgeSlot = slot;
            badgeSlot.Visible = Visible;
            VisibilityChanged += UpdateSlotVisibility;
            keyPrompt.MinimumSizeChanged += FitBadge;
            FitBadge();
        }

        UpdateIcon();
        UpdateKeyPrompt();
    }

    public override void _Draw()
    {
        UpdateIcon();
        UpdateKeyPrompt();
    }

    private void FitBadge()
    {
        var width = MathF.Max(18, keyPrompt!.GetCombinedMinimumSize().X);
        keyPrompt.OffsetRight = keyPrompt.OffsetLeft + width;

        // Only the transparent space after the button grows for longer bindings.
        var overhang = (int)MathF.Ceiling(keyPrompt.OffsetRight);
        badgeSlot!.AddThemeConstantOverride("margin_right", Math.Max(13, overhang));
    }

    private void UpdateSlotVisibility()
    {
        badgeSlot!.Visible = Visible;
    }

    private void OnMouseEntered()
    {
        Highlighted = true;
    }

    private void OnMouseExited()
    {
        Highlighted = false;
    }

    private void UpdateIcon()
    {
        if (iconRect == null || highlight == null)
            return;

        iconRect.Texture = ActionIcon;
        iconRect.Modulate = (highlighted && hoverOverlay == null) || ButtonPressed ?
            new Color(1.0f, 1.0f, 1.0f, 0.78f) :
            IdleIconColour;
        highlight.Visible = ButtonPressed;
    }

    private void UpdateKeyPrompt()
    {
        keyPrompt?.ActionName = actionName;
    }
}
