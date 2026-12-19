using Godot;

/// <summary>
///   Environment HUD panel part of the microbe HUD
/// </summary>
public partial class EnvironmentPanel : BarPanelBase
{
    private readonly StringName vSeparationReference = new("v_separation");
    private readonly StringName hSeparationReference = new("h_separation");
    private readonly StringName viewOffsetParameter = new("viewOffset");

    private Vector2 viewOffset;

    /// <summary>
    ///   If true, extra vertical space is added between items when compressed
    /// </summary>
    [Export]
    public bool ApplyCompressedVerticalExtraSpace { get; set; }

    /// <summary>
    ///   Optional typography for the expanded environmental readings.
    /// </summary>
    [Export]
    public LabelSettings? ReadingSettings { get; set; }

    [Export]
    public ShaderMaterial? GlassMaterial { get; set; }

    public override void _Ready()
    {
        base._Ready();
        SetProcess(GlassMaterial != null);
    }

    public override void _Process(double delta)
    {
        if (GlassMaterial == null || !IsVisibleInTree())
            return;

        // A finite viewing distance keeps movement gentle even on ultrawide screens.
        var offset = (GetLocalMousePosition() - Size * 0.5f) / System.MathF.Max(Size.X, 1);
        var direction = offset / System.MathF.Sqrt(1 + offset.LengthSquared());
        if (viewOffset.IsEqualApprox(direction))
            return;

        viewOffset = direction;
        GlassMaterial.SetShaderParameter(viewOffsetParameter, direction);
    }

    public override void AddPrimaryBar(CompoundProgressBar bar)
    {
        base.AddPrimaryBar(bar);
        bar.Narrow = true;

        if (ReadingSettings != null)
            bar.ApplyEnvironmentStyle(ReadingSettings);
    }

    protected override void UpdatePanelState()
    {
        if (expandButton == null)
            return;

        base.UpdatePanelState();

        if (PanelCompressed)
        {
            primaryBarContainer.Columns = 2;

            if (ApplyCompressedVerticalExtraSpace)
                primaryBarContainer.AddThemeConstantOverride(vSeparationReference, 20);

            primaryBarContainer.AddThemeConstantOverride(hSeparationReference, 17);

            foreach (var bar in PrimaryBars)
            {
                bar.Compact = true;
            }
        }
        else
        {
            primaryBarContainer.Columns = 1;

            if (ApplyCompressedVerticalExtraSpace)
                primaryBarContainer.AddThemeConstantOverride(vSeparationReference, 4);

            primaryBarContainer.AddThemeConstantOverride(hSeparationReference, 0);

            foreach (var bar in PrimaryBars)
            {
                bar.Compact = false;
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            vSeparationReference.Dispose();
            hSeparationReference.Dispose();
            viewOffsetParameter.Dispose();
        }

        base.Dispose(disposing);
    }
}
