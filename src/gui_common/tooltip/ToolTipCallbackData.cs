using Godot;

// Instances are created only through code
// ReSharper disable once Godot.MissingParameterlessConstructor
/// <summary>
///   The lifetime and optional display callback of a registered tooltip.
/// </summary>
public partial class ToolTipCallbackData : RefCounted
{
    public ToolTipCallbackData(Control toolTipable, ICustomToolTip tooltip, bool autoUnregisterOnTreeExit)
    {
        ToolTipable = toolTipable;
        ToolTip = tooltip;
        AutoUnregisterOnTreeExit = autoUnregisterOnTreeExit;
    }

    public Control ToolTipable { get; private set; }

    public ICustomToolTip ToolTip { get; private set; }

    public bool AutoUnregisterOnTreeExit { get; set; }

    internal bool Unregistered { get; set; }

    internal System.Action? OnShow { get; init; }

    internal Callable ExitTreeCallable { get; set; }

    public void OnExitingTree()
    {
        // To allow nodes with tooltips to exit and re-enter the scene, tooltips are now only unregistered by the code
        // that registered them. Or if using auto unregistering, then this is also done
        if (AutoUnregisterOnTreeExit)
            Unregister();
    }

    /// <summary>
    ///   Unregisters this tooltip data
    /// </summary>
    public void Unregister()
    {
        ToolTipable.UnRegisterToolTipForControl(ToolTip);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (!Unregistered)
            {
                GD.PrintErr("A tooltip callback data was not properly unregistered before it was disposed");
            }
        }

        base.Dispose(disposing);
    }
}
