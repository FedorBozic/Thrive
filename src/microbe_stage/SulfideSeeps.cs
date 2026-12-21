using Godot;
using Systems;

/// <summary>
///   A thin scattering of precipitates below the swimming plane. One draw for all exposed seeps.
///   Exhausted sites fade out, leaving any advected sulfide visible in the ordinary cloud field.
/// </summary>
internal sealed partial class SulfideSeeps : MultiMeshInstance3D
{
    private double elapsed;
    private bool appliedWireframeMode;

    public ShaderMaterial Material { get; } = new()
    {
        Shader = GD.Load<Shader>("res://shaders/SulfideSeep.gdshader"),
        RenderPriority = -6,
    };

    public override void _Ready()
    {
        CastShadow = ShadowCastingSetting.Off;
        MaterialOverride = Material;
        Multimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseCustomData = true,
            Mesh = new PlaneMesh { Size = new Vector2(14, 14) },
        };
    }

    public void Update(SulfideSources sources, FluidCurrentsSystem currents, bool wireframeMode, double delta)
    {
        if (appliedWireframeMode != wireframeMode)
        {
            appliedWireframeMode = wireframeMode;
            Material.SetShaderParameter("wireframeMode", wireframeMode);
        }

        elapsed += delta;
        if (elapsed < 0.2)
            return;

        elapsed = 0;
        var batch = Multimesh;
        var sites = sources.Nearby;
        if (sites.Count > batch.InstanceCount)
            batch.InstanceCount = sites.Count * 2;

        int count = 0;
        for (int i = 0; i < sites.Count; ++i)
        {
            var site = sites[i];
            float remaining = sources.Remaining(site);
            if (remaining <= 0)
                continue;

            var point = site.Seep;
            var flow = currents.VelocityAt(new Vector2(point.X, point.Z)).LimitLength();
            var basis = new Basis(Vector3.Up, Vector3.Right.SignedAngleTo(site.Direction, Vector3.Up));
            var drift = basis.Inverse() * new Vector3(flow.X, 0, flow.Y);
            batch.SetInstanceTransform(count, new Transform3D(basis, point + Vector3.Down * 2.5f));
            batch.SetInstanceCustomData(count, new Color(drift.X, drift.Z, remaining, 1));
            ++count;
        }

        batch.VisibleInstanceCount = count;
    }
}
