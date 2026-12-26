using System;
using System.Collections.Generic;
using Arch.Core;
using Arch.Core.Extensions;
using Components;
using Godot;

/// <summary>
///   One ground stroke for the organism. Planted fibres share a movement budget, even in a colony.
///   Shortening the leading shaft moves the anchor. During recovery the cell has no drive.
/// </summary>
internal sealed class PilusTraction
{
    private readonly List<PilusStroke> fibres = new();

    private PhysicsShape? layoutShape;
    private PilusStroke? pulling;
    private float initialSpan;
    private float pullLength;
    private float duration;
    private float elapsed;
    private bool returning;
    private bool spent;

    public Vector3 PullDirection { get; private set; }
    public bool MissingGrip { get; private set; }

    public void EnsureLayout(Entity owner, Entity[]? members, Quaternion rotation, Vector3 anchor, BiomeType biome,
        TidePoolGeology? pool, float speed)
    {
        // Shape creation publishes the new set of resting sockets together, including colony members.
        var shape = owner.Get<PhysicsShapeHolder>().Shape;
        if (shape != null && ReferenceEquals(shape, layoutShape))
            return;

        Clear();
        layoutShape = shape;

        // A cycle has one contraction and one recovery. Above 1.2 units per stroke increase
        // cadence instead of extending the shaft. Zero-strength cells can only hold.
        duration = speed > 0 ? Math.Min(0.2f, 0.6f / speed) : 0;
        if (shape == null)
            return;

        int count = members?.Length ?? 1;
        for (int i = 0; i < count; ++i)
        {
            var cell = members?[i] ?? owner;
            if (!cell.IsAliveAndHas<OrganelleContainer>() ||
                cell.Get<OrganelleContainer>().Organelles is not { } systems)
            {
                continue;
            }

            var position = Vector3.Zero;
            var orientation = rotation;
            if (cell != owner)
            {
                if (!cell.TryGet<AttachedToEntity>(out var attached))
                    continue;

                position = rotation * attached.RelativePosition;
                orientation *= attached.RelativeRotation;
            }

            ref var properties = ref cell.Get<CellProperties>();
            var scale = properties.GetVisualScale();
            for (int j = 0; j < systems.Count; ++j)
            {
                var organelle = systems[j];
                if (!organelle.Definition.HasPilusComponent)
                    continue;

                var strength = PilusStrength.From(organelle.Definition, organelle.Upgrades);
                if (strength.Adhesion == 0)
                    continue;

                // Use the immutable socket positions used for Jolt shapes. No camera, rendered
                // transform or shader parameter participates in a movement decision.
                if (organelle.OrganelleGraphics is BacterialPilus pili)
                {
                    var poses = pili.RestPoses.Span;
                    for (int k = 0; k < poses.Length; ++k)
                    {
                        ref readonly var pose = ref poses[k];
                        AddFibre(k, pose.Origin, -pose.Basis.Z.Normalized(), BacterialPilus.EditorReach);
                    }
                }
                else
                {
                    var root = properties.CalculateExternalOrganellePosition(organelle.Position,
                        organelle.Orientation, out var facing);
                    AddFibre(0, root, facing * Vector3.Forward,
                        Constants.PILUS_PHYSICS_SIZE * Constants.DEFAULT_HEX_SIZE);
                }

                void AddFibre(int site, Vector3 root, Vector3 axis, float length)
                {
                    var scaledAxis = scale * axis;
                    var fibre = new PilusStroke(organelle, site, position + orientation * (root * scale),
                        orientation * scaledAxis, length * scaledAxis.Length(), fibres.Count, strength.Locomotion > 0);
                    fibre.Plant(anchor, Vector3.Zero, 0, biome, pool);
                    fibres.Add(fibre);
                }
            }
        }
    }

    /// <summary>
    ///   Consume up to the next change of phase. The owner sweeps the requested shortening against
    ///   the terrain before another phase can sample the new anchor.
    /// </summary>
    public float Retract(Vector3 anchor, Vector3 direction, float speed, ref float time,
        BiomeType biome, TidePoolGeology? pool)
    {
        float stride = speed * duration * 2;
        if (pulling != null && PullDirection.Dot(direction) < 0.98f)
            Stop();

        if (!returning && pulling == null)
        {
            if (!spent)
            {
                // Multiple contacts may take up slack together. Only the best purchase counts.
                initialSpan = 0;
                foreach (var fibre in fibres)
                {
                    float available = fibre.AvailablePull(anchor, direction);

                    // Ignore tiny positive remainders when a socket has reached the tip.
                    if (available > initialSpan && available > 0.001f)
                    {
                        pulling = fibre;
                        initialSpan = available;
                    }
                }

                MissingGrip = pulling == null;
                pullLength = Math.Min(stride, initialSpan);
                PullDirection = direction;
            }

            if (pulling == null)
            {
                foreach (var fibre in fibres)
                    fibre.Plant(anchor, direction, stride, biome, pool);

                spent = false;
                returning = true;
            }
        }

        if (returning)
        {
            Recover(ref time);
            return 0;
        }

        // Shorten the projected rest length of the selected fibre. Resolve only the excess
        // span at its fixed pad. A slack fibre cannot push, or pull past its own contact.
        float phase = AdvancePhase(ref time);
        float targetSpan = initialSpan - pullLength * MathUtils.SmoothStep(phase);
        float actualSpan = pulling!.AvailablePull(anchor, PullDirection);
        if (phase >= 1)
        {
            pulling = null;
            elapsed = 0;
            spent = true;
        }

        return Math.Max(0, actualSpan - targetSpan);
    }

    public void Hold(float delta)
    {
        // Finish a lifted tip on release of input, but never bank an unpaid pull.
        if (returning)
        {
            Recover(ref delta);
        }
        else
        {
            Stop();
        }
    }

    public void Draw(EncrustationDisplay bed, float progress)
    {
        if (progress < PilusStroke.ReachStart)
            return;

        foreach (var fibre in fibres)
            fibre.Draw(bed, progress);
    }

    public void Clear()
    {
        foreach (var fibre in fibres)
            fibre.Release();

        fibres.Clear();
        layoutShape = null;
        returning = false;
        Stop();
    }

    private void Stop()
    {
        pulling = null;
        spent = false;
        MissingGrip = false;
        elapsed = 0;
    }

    private float AdvancePhase(ref float time)
    {
        float interval = Math.Min(time, duration - elapsed);
        elapsed += interval;
        time -= interval;
        return elapsed >= duration - MathUtils.EPSILON ? 1 : elapsed / duration;
    }

    private void Recover(ref float time)
    {
        float phase = AdvancePhase(ref time);
        foreach (var fibre in fibres)
            fibre.Return(phase);

        if (phase >= 1)
        {
            returning = false;
            elapsed = 0;
        }
    }
}
