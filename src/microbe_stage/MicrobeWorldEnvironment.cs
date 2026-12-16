using Godot;

/// <summary>
///   Handles updating the <see cref="WorldEnvironment"/> for the microbe stage
/// </summary>
public partial class MicrobeWorldEnvironment : WorldEnvironment
{
    private readonly StringName skyColorShaderParameter = new("colour");
    private readonly StringName fluorescenceParameter = new("microbeFluorescence");

#pragma warning disable CA2213
    private ShaderMaterial skyMaterial = null!;
#pragma warning restore CA2213

    private Color? lastSkyColour;

    public override void _EnterTree()
    {
        Settings.Instance.BloomEnabled.OnChanged += OnBloomChanged;
        Settings.Instance.BloomStrength.OnChanged += OnStrengthChanged;
        ApplyBloom();

        skyMaterial = (ShaderMaterial)Environment.Sky.SkyMaterial;

        if (lastSkyColour is { } colour)
            UpdateFluorescence(colour);
    }

    public override void _ExitTree()
    {
        Settings.Instance.BloomEnabled.OnChanged -= OnBloomChanged;
        Settings.Instance.BloomStrength.OnChanged -= OnStrengthChanged;

        // Editor previews share the cell shaders with the stage.
        RenderingServer.GlobalShaderParameterSet(fluorescenceParameter, 0.0f);
    }

    public void UpdateAmbientReflection(Color colour)
    {
        if (colour == lastSkyColour)
            return;

        lastSkyColour = colour;
        skyMaterial.SetShaderParameter(skyColorShaderParameter, colour);

        // Retain a neutral fill in dark patches so shaded organelles stay visible.
        Environment.AmbientLightColor = Colors.White.Lerp(colour, 0.34f);
        UpdateFluorescence(colour);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (disposing)
        {
            skyColorShaderParameter.Dispose();
            fluorescenceParameter.Dispose();
        }
    }

    private void UpdateFluorescence(Color colour)
    {
        // The sky colour already includes the day/night multiplier. Use the same response
        // for permanent darkness, without adding a light source or consuming luciferase.
        // Give strongly coloured light (especially red vents) some weight even at low luminance.
        float brightness = float.Lerp(colour.Luminance, colour.V, 0.45f);
        float strength = 1.0f - MathUtils.SmoothStep((brightness - 0.04f) / 0.38f);
        RenderingServer.GlobalShaderParameterSet(fluorescenceParameter, strength);
    }

    private void OnBloomChanged(bool value)
    {
        ApplyBloom();
    }

    private void OnStrengthChanged(float value)
    {
        ApplyBloom();
    }

    private void ApplyBloom()
    {
        Environment.GlowEnabled = Settings.Instance.BloomEnabled.Value;
        Environment.GlowStrength = Settings.Instance.BloomStrength.Value;
    }
}
