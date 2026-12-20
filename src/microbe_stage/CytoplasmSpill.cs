using System;
using System.Collections.Generic;
using Components;
using Godot;
using Systems;

/// <summary>
///   A short jet of cytosol. Each parcel carries a wisp and several inclusions, sharing a current
///   sample while the inclusions slowly separate. The membrane owns the whole effect.
/// </summary>
public partial class CytoplasmSpill : MultiMeshInstance3D
{
    public const float Start = 0.09f;
    public const float End = 0.39f;

    private const int ParcelCount = 22;
    private const int SpritesPerParcel = 7;

    private static readonly Lazy<PlaneMesh> Plane = new(() => new PlaneMesh
    {
        Size = Vector2.One,
        Material = new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://shaders/CytoplasmSpill.gdshader"),
            RenderPriority = 19,
        },
    });

    private readonly Parcel[] parcels = new Parcel[ParcelCount];
    private readonly float[] buffer = new float[ParcelCount * SpritesPerParcel * 16];

    private List<SpilledOrganelle>? organelles;
    private float previous;
    private int emitted;

    public CytoplasmSpill()
    {
        TopLevel = true;
        CastShadow = ShadowCastingSetting.Off;
        Multimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseCustomData = true,
            Mesh = Plane.Value,
            InstanceCount = ParcelCount * SpritesPerParcel,
            VisibleInstanceCount = 0,
        };
    }

    public void RestoreOrganelles()
    {
        if (organelles == null)
            return;

        foreach (var organelle in organelles)
            organelle.Restore();
    }

    internal void Advance(float progress, Vector3 source, Vector2 normal, Vector2 velocity,
        FluidCurrentsSystem? currents, Dictionary<PlacedOrganelle, Node3D>? visuals, StringName dissolve,
        OrganelleRelease? release)
    {
        // Don't replay the initial jet when loading a cell halfway through its death.
        if (previous == 0)
        {
            previous = Math.Max(Start, progress - 0.02f);
            GlobalPosition = source;
        }

        float delta = (progress - previous) / Constants.MEMBRANE_DISSOLVE_SPEED;
        if (organelles == null && visuals is { Count: > 0 })
            organelles = SpilledOrganelle.Collect(visuals, source, previous, release);

        if (organelles != null)
        {
            foreach (var organelle in organelles)
                organelle.Advance(progress, delta, source, normal, velocity, currents, dissolve);
        }

        var origin = GlobalPosition;
        int count = 0;
        for (int i = 0; i < ParcelCount; ++i)
        {
            float fraction = i / (ParcelCount - 1.0f);
            float birth = Start + (End - Start) * fraction;
            if (birth > progress)
                break;

            ref var parcel = ref parcels[i];
            float age = (progress - birth) / Constants.MEMBRANE_DISSOLVE_SPEED;
            float phase = i * 2.39996f;
            if (i >= emitted)
            {
                emitted = i + 1;
                if (birth < previous)
                    continue;

                parcel.Width = Math.Clamp(normal.Length(), 0.45f, 3.0f);
                parcel.Position = new Vector2(source.X, source.Z);
                var direction = normal.Normalized().Rotated(0.13f * MathF.Sin(phase));
                float speed = (5.5f - 4.1f * fraction) * (1 + 0.07f * MathF.Cos(phase));
                parcel.Impulse = direction * (speed * parcel.Width) + velocity.LimitLength(6) * 0.45f;
            }

            if (parcel.Width == 0)
                continue;

            float step = Math.Min(delta, age);
            parcel.Drift(step, currents);
            float fade = MathUtils.SmoothStep(age * 16) * (1 - MathUtils.SmoothStep((age - 0.48f) / 1.8f)) *
                (1 - MathUtils.SmoothStep((progress - 0.81f) / 0.19f));
            if (fade <= 0)
                continue;

            var center = parcel.Position - new Vector2(origin.X, origin.Z);
            float spread = parcel.Width * (0.045f + 0.29f * age);
            for (int layer = 0; layer < SpritesPerParcel; ++layer)
            {
                float seed = phase + layer * 4.71f + i * layer * 0.53f;
                float angle = seed + age * MathF.Sin(seed * 3);
                var offset = Vector2.FromAngle(angle) * (spread * (0.85f + 0.65f * MathF.Cos(seed * 7)));
                float size = layer switch
                {
                    0 => 0.43f + 0.95f * age,
                    1 => 0.115f,
                    2 => 0.078f,
                    _ => 0.037f,
                };

                float diameter = size * parcel.Width * (1 + 0.31f * MathF.Sin(2 * seed));

                // Draw an elongated wisp along the jet, relaxing into a round cloud as the pressure drops.
                var axis = Vector2.Right;
                float stretch = 1;
                if (layer == 0)
                {
                    offset *= 0.35f;
                    axis = parcel.Impulse.Normalized();
                    stretch += 1.9f * MathF.Exp(-age * 3);
                }

                WriteInstance(count++, center + offset, axis * diameter, stretch, layer, age, seed, fade);
            }
        }

        previous = progress;
        Multimesh.Buffer = buffer;
        Multimesh.VisibleInstanceCount = count;
    }

    private void WriteInstance(int index, Vector2 center, Vector2 axis, float stretch, int layer, float age,
        float seed, float fade)
    {
        // MultiMesh packs three transform rows followed by INSTANCE_CUSTOM. Leave unused elements zero.
        int start = index * 16;
        buffer[start] = axis.X * stretch;
        buffer[start + 2] = -axis.Y;
        buffer[start + 3] = center.X;
        buffer[start + 5] = 1;
        buffer[start + 7] = 0.12f + layer * 0.01f;
        buffer[start + 8] = axis.Y * stretch;
        buffer[start + 10] = axis.X;
        buffer[start + 11] = center.Y;
        buffer[start + 12] = layer;
        buffer[start + 13] = age;
        buffer[start + 14] = seed;
        buffer[start + 15] = fade;
    }

    internal struct Parcel
    {
        public Vector2 Position;
        public Vector2 Impulse;
        public Vector2 Current;
        public float Width;

        private float sampleDelay;

        public void Drift(float delta, FluidCurrentsSystem? currents)
        {
            sampleDelay -= delta;
            if (sampleDelay <= 0)
            {
                Current = currents?.VelocityAt(Position) ?? Vector2.Zero;
                sampleDelay = 0.08f;
            }

            Move(delta);
        }

        public void Move(float delta)
        {
            // Integrate exponential drag exactly so that the burst travels equally far at low frame rates.
            const float drag = 2.65f;
            float decay = MathF.Exp(-drag * delta);
            Position += Impulse * ((1 - decay) / drag) + Current * delta;
            Impulse *= decay;
        }
    }
}
