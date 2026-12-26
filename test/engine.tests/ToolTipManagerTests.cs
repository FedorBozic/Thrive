using GdUnit4;
using Godot;
using static GdUnit4.Assertions;

[TestSuite]
[RequireGodotRuntime]
public class ToolTipManagerTests
{
    [TestCase]
    public void ColourPickerHandsItsHintsAndViewportToTheManager()
    {
        var tree = (SceneTree)Engine.GetMainLoop();
        var manager = ToolTipManager.Instance;
        var original = manager.CustomViewport ?? tree.Root;
        var button = new ColorPickerButton();
        try
        {
            tree.Root.AddChild(button);
            button.PickerCreated += () => manager.RegisterPopup(button.GetPopup());
            var picker = button.GetPicker();
            var popup = button.GetPopup();
            var pickColour = picker.GetChild(0, true).GetChild(0).GetChild(1).GetChild<Button>(0);
            AssertThat(pickColour.TooltipText).IsEmpty();
            AssertThat(pickColour.ThriveTooltip.Length).IsGreater(0);

            popup.Popup();
            AssertThat(manager.CustomViewport).IsSame(popup);
            popup.Hide();
            AssertThat(manager.CustomViewport).IsSame(original);
        }
        finally
        {
            button.Free();
        }
    }

    [TestCase]
    public void ForecastTooltipRequiresCurrentHoverAndVisibleChartBounds()
    {
        var tree = (SceneTree)Engine.GetMainLoop();
        var manager = ToolTipManager.Instance;
        var original = manager.CustomViewport ?? tree.Root;
        var view = new SubViewport { Size = new Vector2I(480, 240), GuiEmbedSubwindows = true };
        try
        {
            tree.Root.AddChild(view);
            manager.CustomViewport = view;
            var chart = new CladePredictionChart { Position = new Vector2(250, 20), Size = new Vector2(200, 180) };
            chart.ThriveTooltip = "Forecast";
            view.AddChild(chart);
            var other = new Control { Size = chart.Size };
            other.ThriveTooltip = "Other";
            view.AddChild(other);
            view.NotifyMouseEntered();

            MoveTo(chart, 0.01);
            var tooltip = (DefaultToolTip)manager.MainToolTip!;
            AssertThat(chart.TooltipText).IsEmpty();
            AssertThat(tooltip.Visible).IsFalse();
            MoveTo(other, 1);
            AssertThat(manager.MainToolTip).IsSame(tooltip);
            AssertThat(tooltip.Description).IsEqual("Other");
            AssertThat(tooltip.Visible).IsTrue();

            MoveTo(chart, 1);
            AssertThat(tooltip.Description).IsEqual("Forecast");
            chart.ThriveTooltip = "Updated\r\nforecast";
            manager._Process(0);
            AssertThat(tooltip.Description).IsEqual("Updated\nforecast");
            AssertThat(tooltip.Visible).IsTrue();

            // A relayout can leave Godot's cached hover on the chart until the next motion.
            chart.Position = Vector2.Zero;
            manager._Process(0);
            AssertThat(tooltip.Visible).IsFalse();
            AssertThat(manager.MainToolTip).IsNull();

            other.RegisterToolTipForControl("menuButton");
            MoveTo(other, 1);
            AssertThat(manager.MainToolTip).IsSame(manager.GetToolTip("menuButton"));
            other.UnRegisterToolTipForControl("menuButton");
            manager._Process(1);
            AssertThat(manager.MainToolTip).IsSame(tooltip);
            other.Hide();
            manager._Process(0);
            AssertThat(manager.MainToolTip).IsNull();
        }
        finally
        {
            view.NotifyMouseExited();
            manager._Process(0);
            manager.CustomViewport = original;
            view.Free();
        }

        void MoveTo(Control target, double elapsed)
        {
            var centre = target.Position + target.Size / 2;
            using var motion = new InputEventMouseMotion { Position = centre, GlobalPosition = centre };
            view.PushInput(motion, true);
            AssertThat(view.GuiGetHoveredControl()).IsSame(target);
            manager._Process(elapsed);
        }
    }
}
