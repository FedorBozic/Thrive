Making Graphical User Interfaces
================================

Thrive is first meant to be playable with a keyboard and a mouse so
any new GUIs or changed GUIs must be usable with mouse
input. Controller support is also a priority meaning that any existing
GUIs may not be broken by changes for a controller. And any new GUIs
for non-prototype parts of the game need to be at least usable with a
controller to allow the user to exit that GUI and not get trapped.

If you do not have a controller to test, you can alternatively use
keyboard navigation (arrow keys, tab, shift+tab) to test that
navigation works.

Many tiny specific rules for GUIs are mentioned in the
[styleguide](style_guide.md).

Tooltips
--------

Use [ToolTipManager](../src/gui_common/tooltip/ToolTipManager.cs) for all Thrive
tooltips. It owns the delay, positioning, scrolling, transitions and dismissal,
including while paused. Godot's `tooltip_text`, `TooltipText`, `_GetTooltip` and
`_MakeCustomTooltip` create a separate popup that can outlive the hovered control.
The `files` check flags these in game scenes and C#.

* For a static hint, add String metadata named `thrive_tooltip` to the target
  Control. The scene stores it as `metadata/thrive_tooltip = "TRANSLATION_KEY"`.
  The scene translation extractor includes it, even on a `PLACEHOLDER` node.
  Use `TOOLTIP_PLACEHOLDER` to exclude it from extraction too.
* For live text, set `control.ThriveTooltip` to a key or a formatted localised
  string. Refresh formatted values when their data or language changes. Assign
  `string.Empty` to clear a hint. These controls share one `DefaultToolTip`.
* For structured content, use an `ICustomToolTip` in the manager scene or add
  one with `AddToolTip`. Bind it with `control.RegisterToolTipForControl(...)`.
  Use `onShow` to populate a shared panel from the active control. A registration
  takes priority over plain text on the same control. Automatic registrations
  expire on tree exit. Rebind on tree entry if the control can be reparented,
  or explicitly unregister a persistent binding before disposal.
* For short feedback after an action, call `ToolTipManager.Instance.ShowPopup`.
* If an engine widget creates its own hints, call `AdoptBuiltInToolTips()` once
  its children exist. For a Godot `Popup`, use `ToolTipManager.Instance.RegisterPopup`
  when it is created. This transfers its hints and moves the manager's layer to
  the popup viewport while it is open.

The manager starts at the hovered control, including inside a curved HUD panel.
Pass-through children can inherit the nearest parent's hint. A control with
`MouseFilter.Stop` ends that lookup. Keep decorative children and the tooltip's
own controls mouse-transparent. Keep essential information available to keyboard
and controller users without requiring a hover.

Check quick pointer changes, a stationary pointer during relayout, hiding the
source, paused transitions and long translations at the smallest supported scale.

Focus is Needed
---------------

In each GUI view there always must be an element that gets focused by
default, otherwise the navigation flow entirely breaks as if there is
nothing focused the controller navigation buttons do nothing.

An easy way to fix this is to use the `FocusGrabber.tscn` child scene,
which allows configuring a Control to give focus when the grabber is
visible. Multiple of these can be placed in a scene to make it so that
when parts are hidden and others are shown, there's always an active
grabber that makes sense.

For a Control to be focusable it needs to be set to accept "all" focus
instead of "none"

Navigation Directions
---------------------

Quite often the default navigation directions and next/previous
Control don't make sense. In these cases the navigation directions
need to be manually set.

Usually the next and previous Controls should be set to a same value
as in one of the navigation directions.

Always an Exit
--------------

Even if a GUI is not made to be controller navigable, there should at
least be an exit button that is made focused by a `FocusGrabber` (and
it should have all the navigation directions set to itself to avoid
navigating away from it). This way a controller user can at least
exit the screen without having to force close the game or reach for a
mouse.

Making Tabs
-----------

When making tabs use the `TabButtons.tscn` child scene to hold the tab
buttons. This automatically adds controller navigation to the tab
buttons.

When multiple tabs are visible at once, one needs to be the primary
level and the second the secondary level. This sets different
controller buttons for switching between the tabs.

With 3 or more tab levels things get much more complicated so that
many tab levels should be avoided if at all possible.
