using Godot;

/// <summary>
///   Methods of where a tooltip should be positioned on display.
/// </summary>
public enum ToolTipPositioning
{
    /// <summary>
    ///   Tooltip positioned at the last cursor position after entering a tooltip enabled area.
    /// </summary>
    LastMousePosition,

    /// <summary>
    ///   Tooltip constantly positioned at the same position as the cursor.
    /// </summary>
    FollowMousePosition,

    /// <summary>
    ///   Tooltip is positioned relative to the bottom right corner of a Control rect. Useful for tooltips
    ///   pertaining to items in a grid-based layout.
    /// </summary>
    ControlBottomRightCorner,
}

/// <summary>
///   Methods of how a tooltip should transition on becoming visible and on being hidden.
/// </summary>
public enum ToolTipTransitioning
{
    /// <summary>
    ///   Immediately display and hide the tooltip without animation.
    /// </summary>
    Immediate,

    /// <summary>
    ///   Use fading to display and hide the tooltip.
    /// </summary>
    Fade,
}

/// <summary>
///   A tooltip presented by <see cref="ToolTipManager"/>.
/// </summary>
/// <remarks>
///   <para>
///     For plain text use <c>control.ThriveTooltip</c> or <c>metadata/thrive_tooltip</c> in a scene.
///     The manager shares a <see cref="DefaultToolTip"/> for those controls. Avoid Godot's
///     native tooltip properties, which open a separate popup outside the manager.
///   </para>
/// </remarks>
public interface ICustomToolTip
{
    /// <summary>
    ///   The displayable name/title for this tooltip.
    /// </summary>
    public string DisplayName { get; set; }

    /// <summary>
    ///   The main message the tooltip contains.
    /// </summary>
    public string? Description { get; set; }

    /// <summary>
    ///   Used to delay how long it takes for this tooltip to appear. Set this to zero for no delay.
    /// </summary>
    public float DisplayDelay { get; set; }

    /// <summary>
    ///   Where a tooltip should be positioned on display.
    /// </summary>
    public ToolTipPositioning Positioning { get; set; }

    /// <summary>
    ///   How a tooltip should transition on becoming visible and on being hidden.
    /// </summary>
    public ToolTipTransitioning TransitionType { get; set; }

    public bool HideOnMouseAction { get; set; }

    /// <summary>
    ///   Control node of this tooltip
    /// </summary>
    public Control ToolTipNode { get; }
}
