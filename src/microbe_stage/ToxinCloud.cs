using Godot;

/// <summary>
///   Draw a single warning at the centre of the floating hazard in Wireframe Mode.
///   Keep the particle root so the usual lifetime and fade-out actions still apply.
/// </summary>
public partial class ToxinCloud : GpuParticles3D
{
#pragma warning disable CA2213
    [Export]
    private MeshInstance3D warning = null!;
#pragma warning restore CA2213

    private uint normalLayers;
    private bool wireframeMode;
    private float warningRadius;

    public override void _Ready()
    {
        normalLayers = Layers;
        UpdateView();
    }

    public override void _Process(double delta)
    {
        UpdateView();
    }

    private void UpdateView()
    {
        var camera = GetViewport().GetCamera3D() as MicrobeCamera;
        bool enabled = camera is { WireframeMode: true };
        if (enabled && warningRadius != camera!.HazardRadius)
        {
            warningRadius = camera.HazardRadius;
            warning.SetInstanceShaderParameter("hazardRadius", warningRadius);
            warning.ExtraCullMargin = System.MathF.Max(0, warningRadius - 1.5f);
        }

        if (wireframeMode != enabled)
        {
            wireframeMode = enabled;

            // Hiding the parent would hide the marker as well. Leave the cloud simulation
            // running so the original distribution is there immediately on leaving Q.
            Layers = enabled ? 0 : normalLayers;
        }

        // A spent hazard can linger while the last particles fade.
        bool showWarning = enabled && Emitting;
        if (warning.Visible != showWarning)
            warning.Visible = showWarning;
    }
}
