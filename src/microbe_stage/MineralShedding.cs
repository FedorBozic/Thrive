using System;
using Godot;
using Systems;

/// <summary>
///   Visual fragments of the retained deposits. The stage owns two bounded batches so detached material can
///   drift away from a swimming cell and outlive it without spawning entities or transferring any compounds.
/// </summary>
internal sealed class MineralShedding : IDisposable
{
    private const float IronLead = 0.26f;
    private const float SulfurLead = 0.62f;

    private readonly Node parent;
    private readonly FluidCurrentsSystem currents;
    private readonly Random random = new();
    private readonly StringName ironPatternParameter = new("ironPattern");
    private readonly StringName sulfurPatternParameter = new("sulfurPattern");

    private Batch? iron;
    private Batch? sulfur;
    private Camera3D? camera;
    private bool enabled;

    public MineralShedding(Node parent, FluidCurrentsSystem currents)
    {
        this.parent = parent;
        this.currents = currents;
    }

    public void BeginFrame(bool displayParticles)
    {
        enabled = displayParticles && parent.IsInsideTree();
        camera = enabled ? parent.GetViewport().GetCamera3D() : null;
        if (!enabled)
            Clear();
    }

    public void Emit(Membrane membrane, double ferricIron, double elementalSulfur, float delta)
    {
        if (!enabled || (ferricIron <= 0 && elementalSulfur <= 0) || !membrane.IsVisibleInTree() ||
            camera?.IsPositionInFrustum(membrane.GlobalPosition) == false)
        {
            return;
        }

        // Use the full reservoirs, independent of the area and volume limits on the visible deposits.
        if (membrane.IronShedding.Tick(ferricIron / 260, delta))
        {
            iron ??= new Batch(parent, CreateFlake(), 768);
            Release(iron, membrane, false);
        }

        if (membrane.SulfurShedding.Tick(elementalSulfur / 300, delta))
        {
            sulfur ??= new Batch(parent,
                new SphereMesh { Radius = 1, Height = 2, RadialSegments = 12, Rings = 6 }, 192);
            Release(sulfur, membrane, true);
        }
    }

    public void Advance(float delta)
    {
        bool wireframe = camera is MicrobeCamera { WireframeMode: true };
        iron?.Advance(delta, currents, false, wireframe);
        sulfur?.Advance(delta, currents, true, wireframe);
    }

    public void Clear()
    {
        iron?.Clear();
        sulfur?.Clear();
    }

    public void Dispose()
    {
        ironPatternParameter.Dispose();
        sulfurPatternParameter.Dispose();
        iron?.Dispose();
        sulfur?.Dispose();
    }

    internal Vector2 ChooseReleaseDirection(Membrane membrane, bool bead)
    {
        // Start beads at the first inherited grain, even before secondary deposits have appeared.
        // Flakes leave near the first growth site of ferricCrust in Membrane.gdshader.
        var shape = membrane.MembraneData.Morphology;
        var material = membrane.MembraneShaderMaterial!;
        Vector2 anchor;
        if (bead)
        {
            var pattern = material.GetShaderParameter(sulfurPatternParameter).AsVector4();
            anchor = new Vector2(pattern.Z, pattern.W);
        }
        else
        {
            var pattern = material.GetShaderParameter(ironPatternParameter).AsVector4();
            anchor = Vector2.FromAngle(pattern.Y);
        }

        // Swept tubes map this anchor to the local flank and exit normal together in Release.
        if (shape.IsBranched)
            return new Vector2(anchor.Y, anchor.X);

        if (shape.IsCurvedRod || shape.IsRing)
            return anchor;

        if (shape.IsPlate || shape.Form == BacterialForm.Pear)
        {
            var point = BacterialMorphology.MapToOutline(shape, anchor);
            return new Vector2(point.Y, point.X) * BacterialMorphology.GetProfile(shape).Scale;
        }

        // Map the deposit back into the tapered, curved rest shape.
        float pole = anchor.X * anchor.X;
        anchor.X *= shape.AspectRatio;
        anchor.Y = anchor.Y * (1 - shape.Taper * BacterialMorphology.TaperPerStep * pole) +
            shape.Curvature * BacterialMorphology.BowPerStep * (pole - 0.35f);
        return shape.Elongation < 0 ? new Vector2(anchor.X, -anchor.Y) : new Vector2(anchor.Y, anchor.X);
    }

    private static ArrayMesh CreateFlake()
    {
        // A chipped edge and two uneven faces that catch the light as the fragment tumbles.
        Vector3[] edge =
        [
            new(1, 0, 0.12f), new(0.18f, 0.05f, 0.61f), new(-0.84f, 0, 0.37f),
            new(-0.71f, -0.07f, -0.52f), new(0.49f, 0, -0.68f),
        ];

        using var mesh = new SurfaceTool();
        mesh.Begin(Mesh.PrimitiveType.Triangles);
        for (int i = 0; i < edge.Length; ++i)
        {
            var next = edge[(i + 1) % edge.Length];
            Triangle(edge[i], next, new Vector3(0.19f, 0.27f, 0.1f));
            Triangle(next, edge[i], new Vector3(-0.18f, -0.2f, 0));
        }

        return mesh.Commit();

        void Triangle(Vector3 a, Vector3 b, Vector3 c)
        {
            mesh.SetNormal((c - a).Cross(b - a).Normalized());
            mesh.AddVertex(a);
            mesh.AddVertex(b);
            mesh.AddVertex(c);
        }
    }

    private void Release(Batch batch, Membrane membrane, bool bead)
    {
        if (batch.Count == batch.Particles.Length)
            return;

        var direction = ChooseReleaseDirection(membrane, bead);
        var shape = membrane.MembraneData.Morphology;
        float width = shape.HalfWidth;
        Vector2 site;
        Vector2 outward;
        if (shape.IsRing)
        {
            direction = BacterialShell.For(shape).MapDeposit(direction, out site, out outward);
            site *= width;
        }
        else if (shape.IsBranched)
        {
            direction = BacterialBranches.For(shape).MapDeposit(direction, out site, out outward);
            site *= width;
        }
        else if (shape.IsCurvedRod)
        {
            // The polar direction from the centroid could select a different turn of a spiral.
            direction = BacterialTube.For(shape).MapDeposit(direction, out site, out outward);
            site *= width;
        }
        else
        {
            var rim = membrane.GetVectorTowardsNearestPointOfMembrane(direction.X, direction.Y);
            site = new Vector2(rim.X, rim.Z);
            outward = site.Normalized();
        }

        var tangent = outward.Orthogonal();
        float radius = width * membrane.GlobalTransform.Basis.X.Length();

        // Fan branches can be narrower than a burst. Spread flakes on the way out from a common site.
        var start = bead ? direction * width : site - outward * (0.14f * width);
        int count = bead ? random.Next(2, 5) : random.Next(14, 22);
        for (int i = 0; i < count && batch.Count < batch.Particles.Length; ++i)
        {
            bool large = i < (bead ? 1 : 3);
            var exit = site + tangent * (width * Range(-0.14f, 0.14f));
            batch.Particles[batch.Count++] = new Particle
            {
                Source = membrane,
                Start = start,
                Exit = exit,
                Slip = (outward * Range(0.55f, 1.32f) + tangent * Range(-0.57f, 0.57f)) * width,
                Age = -(bead ? SulfurLead : IronLead) - (i == 0 ? 0 : Range(0, bead || large ? 0.35f : 0.95f)),
                Life = Range(3.1f, 5),
                Size = radius * (large ? Range(0.056f, 0.086f) : Range(0.014f, 0.042f)),
                Tone = Range(0.22f, 1),
                Spin = Range(1.2f, 3.8f),
                Axis = new Vector3(Range(-1, 1), Range(-0.4f, 0.4f), Range(-1, 1)).Normalized(),
            };
        }
    }

    private float Range(float low, float high) => float.Lerp(low, high, random.NextSingle());

    internal struct Clock
    {
        private double fraction;

        public bool Tick(double load, float delta)
        {
            // One burst per second at the reference amount. Ease towards three for very large stores.
            double rate = load <= 2 ? load : 3 - 1 / (load - 1);
            fraction += rate * delta;
            if (fraction < 1)
                return false;

            // Never replay a backlog after a stalled frame.
            fraction -= Math.Floor(fraction);
            return true;
        }
    }

    internal struct Particle
    {
        public Membrane? Source;
        public Vector2 Start;
        public Vector2 Exit;
        public Vector2 Slip;
        public CytoplasmSpill.Parcel Motion;
        public Vector3 Axis;
        public float Age;
        public float Life;
        public float Size;
        public float Tone;
        public float Spin;
        public float Height;

        public bool Move(float delta, FluidCurrentsSystem currents, float lead)
        {
            Age += delta;
            if (Age >= Life)
                return false;

            if (Source != null)
            {
                if (!GodotObject.IsInstanceValid(Source) || !Source.IsVisibleInTree())
                    return false;

                if (Age < -lead)
                    return true;

                // Follow the moving, possibly bending cell only until the particle crosses its envelope.
                var local = Start.Lerp(Exit, MathUtils.SmoothStep(Math.Min(1, 1 + Age / lead)));
                var frame = Source.GlobalTransform * Source.GetDeformedFrame(local);
                Motion.Position = new Vector2(frame.Origin.X, frame.Origin.Z);
                Height = frame.Origin.Y + 0.49f;
                if (Age < 0)
                    return true;

                var impulse = frame.Basis * new Vector3(Slip.X, 0, Slip.Y);
                Motion.Impulse = new Vector2(impulse.X, impulse.Z);
                Source = null;
                delta = Age;
            }

            Motion.Drift(delta, currents);
            return true;
        }
    }

    private sealed class Batch : IDisposable
    {
        public readonly Particle[] Particles;
        public int Count;

        // The stage owns the node. QueueFree lets Godot remove it safely at the end of the frame.
#pragma warning disable CA2213
        private readonly MultiMeshInstance3D node;
#pragma warning restore CA2213
        private readonly MultiMesh instances;

        public Batch(Node parent, Mesh mesh, int capacity)
        {
            Particles = new Particle[capacity];
            instances = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseCustomData = true,
                Mesh = mesh,
                InstanceCount = capacity,
                VisibleInstanceCount = 0,
            };

            node = new MultiMeshInstance3D
            {
                TopLevel = true,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Multimesh = instances,
                MaterialOverride = new ShaderMaterial
                {
                    Shader = GD.Load<Shader>("res://shaders/MineralShedding.gdshader"),
                    RenderPriority = 18,
                },
            };

            parent.AddChild(node);
        }

        public void Advance(float delta, FluidCurrentsSystem currents, bool bead, bool wireframe)
        {
            if (Count == 0)
                return;

            int visible = 0;
            float lead = bead ? SulfurLead : IronLead;
            for (int i = 0; i < Count; ++i)
            {
                ref var particle = ref Particles[i];
                if (!particle.Move(delta, currents, lead))
                {
                    particle = Particles[--Count];
                    Particles[Count] = default;
                    --i;
                    continue;
                }

                if (particle.Age < -lead)
                    continue;

                float t = Math.Max(0, particle.Age);
                float fade = MathUtils.SmoothStep((particle.Age + lead) / (0.4f * lead)) *
                    (1 - MathUtils.SmoothStep((t / particle.Life - 0.52f) / 0.48f));
                var p = particle.Motion.Position;
                var position = new Vector3(p.X, particle.Height - (bead ? 0.10f : 0.22f) * t, p.Y);
                var rotation = bead ? Basis.Identity : new Basis(particle.Axis, particle.Spin * t) *
                    new Basis(Vector3.Up, particle.Tone * MathF.Tau);
                var basis = rotation.Scaled(Vector3.One * (particle.Size * (0.53f + 0.47f * fade)));
                instances.SetInstanceTransform(visible, new Transform3D(basis, position));
                instances.SetInstanceCustomData(visible++, new Color(fade, particle.Tone, bead ? 1 : 0,
                    wireframe ? 1 : 0));
            }

            instances.VisibleInstanceCount = visible;
        }

        public void Clear()
        {
            if (Count == 0)
                return;

            Array.Clear(Particles, 0, Count);
            Count = 0;
            instances.VisibleInstanceCount = 0;
        }

        public void Dispose()
        {
            if (GodotObject.IsInstanceValid(node))
                node.QueueFree();

            instances.Dispose();
        }
    }
}
