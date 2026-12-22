using System;
using Godot;

/// <summary>
///   Per-cell bending around the rigid body's resting axis. The four amplitudes describe a bow,
///   opposite tip lag, and a travelling wave in sine and cosine components.
/// </summary>
public sealed class FilamentMotion
{
    private readonly BacterialHydrodynamics shape;
    private float phase;
    private Vector4 velocity;

    public FilamentMotion(BacterialHydrodynamics shape, float initialPhase)
    {
        this.shape = shape;
        phase = initialPhase;
    }

    public Vector4 Bend { get; private set; }

    public void Reset()
    {
        Bend = Vector4.Zero;
        velocity = Vector4.Zero;
    }

    public void Advance(float delta, float swimSpeed, float lateralSpeed, float turnRate, float crossFlow,
        float shear, float flexibility, float? stroke = null)
    {
        // Ordinary elongated cells retain their speed response. A filament uses only its paid stroke,
        // even when drifting rapidly or swimming against a current. Reversing sends the wave the other way.
        float drive = stroke ?? MathF.Tanh(swimSpeed * 0.45f);
        float rate = stroke.HasValue ? MathF.CopySign(MathF.Sqrt(Math.Abs(drive)), drive) : drive;
        phase = MathF.IEEERemainder(phase + delta * 6.5f * rate, MathF.Tau);
        float wave = Math.Abs(drive) * (stroke.HasValue ? 1 : 0.56f);
        float bow = MathF.Tanh(crossFlow * 1.7f - lateralSpeed * 0.48f);
        float lag = MathF.Tanh(shear - turnRate * 0.8f);
        var target = new Vector4(bow, lag * 0.8f, wave * MathF.Cos(phase), wave * MathF.Sin(phase));

        // Bound the sum of the modes even when a turn, a stroke and a gust coincide.
        float peak = Math.Abs(target.X) * (2.0f / 3) + Math.Abs(target.Y) + wave;
        target *= shape.BendLimit * flexibility / Math.Max(1, peak);

        // Exact critically damped spring step for a constant target over this frame.
        const float frequency = 13;
        float decay = MathF.Exp(-frequency * delta);
        var offset = Bend - target;
        var step = (velocity + offset * frequency) * delta;
        Bend = target + (offset + step) * decay;
        velocity = (velocity - step * frequency) * decay;
        if (target == Vector4.Zero && Bend.LengthSquared() + velocity.LengthSquared() < 0.000001f)
            Reset();
    }

    /// <summary>
    ///   Follow the displaced centreline and rotate a rigid organelle to its tangent. Keep the curve
    ///   and derivative in sync with Filament.gdshaderinc. Always start from the undeformed wrapper.
    /// </summary>
    public Transform3D Deform(Transform3D rest)
    {
        var frame = shape.FilamentFrame;
        float along = rest.Origin.Dot(shape.Axis);
        float u = Math.Clamp((along - frame.Z) * frame.W, -1, 1);
        float sin = MathF.Sin(MathF.PI * u);
        float cos = MathF.Cos(MathF.PI * u);
        float offset = Bend.X * (u * u - 1.0f / 3) + Bend.Y * u * u * u + Bend.Z * sin + Bend.W * cos;
        float slope = frame.W * (2 * Bend.X * u + 3 * Bend.Y * u * u + MathF.PI * (Bend.Z * cos - Bend.W * sin));
        var side = new Vector3(-frame.Y, 0, frame.X);
        return new Transform3D(rest.Basis.Rotated(Vector3.Up, -MathF.Atan(slope)), rest.Origin + side * offset);
    }
}
