using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Arch.Core;
using Godot;

/// <summary>
///   A chain of independently colliding Jolt discs. The middle body owns the ECS identity and steering.
///   Distance and angular constraints run after Jolt finishes, before any systems consume the new poses.
/// </summary>
public sealed class FilamentPhysics
{
    // Must match Filament.gdshaderinc.
    public const int MaxLinks = 17;

    private readonly PhysicalWorld world;
    private readonly NativePhysicsBody root;
    private readonly BacterialHydrodynamics shape;
    private readonly FilamentMotion muscle;
    private readonly Vector3[] positions;
    private readonly Vector3[] freePositions;
    private readonly Vector3[] velocities;
    private readonly float[] mobility;
    private readonly float flexibility;
    private readonly int middle;
    private readonly float spacing;

    // Each compound starts with the link disc. Its following indices are local to this link, whereas
    // gameplay expects all ordinary pili before all injectisomes across the entire cell.
    private readonly uint[]?[]? pilusIndices;

    internal FilamentPhysics(PhysicalWorld world, NativePhysicsBody root, in Entity owner, MembranePointData data,
        float mass, float flexibility, IReadOnlyList<Pilus>? pili)
    {
        this.world = world;
        this.root = root;
        this.flexibility = flexibility;
        shape = data.Hydrodynamics!;
        muscle = new FilamentMotion(shape, owner.Id * 0.31f);
        PhysicalWorld.OnCollisionFilterCallback filter = AllowCollision;
        bool detached = root.IsDetached;

        // Fit a row of overlapping discs along the major axis. Preserve the original mass including
        // the overlap, so a change in link count does not change straight-line acceleration.
        const float scale = Constants.BACTERIA_CELL_SCALE;
        float halfLength = scale / shape.FilamentFrame.W;
        float halfWidth = 0;
        var side = new Vector2(-shape.Axis.Z, shape.Axis.X);
        foreach (var point in data.Vertices2D.AsSpan(0, data.VertexCount))
            halfWidth = Math.Max(halfWidth, Math.Abs(point.Dot(side)) * scale);

        float radius = Math.Max(halfWidth, halfLength / 11);
        middle = Math.Clamp((int)MathF.Ceiling((halfLength - radius) / (radius * 1.25f)), 2, MaxLinks / 2);
        spacing = (halfLength - radius) / middle;
        int count = 2 * middle + 1;
        Bodies = new NativePhysicsBody[count];
        positions = new Vector3[count];
        freePositions = new Vector3[count];
        velocities = new Vector3[count];
        mobility = new float[count];
        LinkScale = scale / spacing;
        Offsets[0] = new Vector4(0, 0, LinkScale, middle);

        var (origin, rotation) = world.ReadBodyPosition(root);
        var velocity = world.ReadBodyVelocity(root).Velocity;
        var direction = rotation * shape.Axis;
        if (pili is { Count: > 0 })
        {
            pilusIndices = new uint[count][];
            foreach (var pilus in pili)
                mass -= pilus.Shape.GetMass();
        }

        using var disc = PhysicsShape.CreateCylinder(0.5f, radius, mass / (count * MathF.PI * radius * radius));
        for (int i = 0; i < count; ++i)
        {
            positions[i] = origin + direction * ((i - middle) * spacing);
            using var compound = pili == null ? null : CreateLinkShape(i, disc, pili);
            var collider = compound ?? disc;
            if (i == middle)
            {
                world.ChangeBodyShape(root, collider);
                Bodies[i] = root;
                continue;
            }

            var link = world.CreateMovingBodyWithAxisLock(collider, positions[i], rotation, Vector3.Up, true);
            Bodies[i] = link;
            link.SetEntityReference(owner);
            world.SetBodyVelocity(link, velocity, Vector3.Zero);
            world.SetDamping(link, Constants.MICROBE_PHYSICS_DAMPING, Constants.MICROBE_PHYSICS_DAMPING_ANGULAR);
            world.BodyAddCollisionFilter(link, filter);
            world.BodyStartCollisionRecording(link, Constants.MAX_SIMULTANEOUS_COLLISIONS_SMALL, out _);

            // A shape can change on the tick a disabled cell is about to rejoin the simulation.
            if (detached)
                world.DetachBody(link);
        }
    }

    public NativePhysicsBody[] Bodies { get; }
    public Vector4[] Offsets { get; } = new Vector4[MaxLinks];
    public float LinkScale { get; }
    public int ExtraContacts { get; private set; }
    public bool Removed { get; private set; }
    internal PhysicsCollision[]? MergedContacts { get; private set; }

    public void ApplyCurrents(Func<Vector2, Vector2> velocityAt, float strength)
    {
        if (root.IsDetached)
            return;

        for (int i = 0; i < Bodies.Length; ++i)
        {
            var point = positions[i];
            var flow = velocityAt(new Vector2(point.X, point.Z));
            var tangent = (positions[Math.Min(i + 1, Bodies.Length - 1)] - positions[Math.Max(0, i - 1)]).Normalized();
            var impulse = shape.Drift(new Vector3(flow.X, 0, flow.Y), tangent);
            world.GiveLinkImpulse(Bodies[i], impulse * (strength / Bodies.Length));
        }
    }

    public Transform3D Deform(Transform3D rest)
    {
        var axis = shape.Axis;
        var side = new Vector3(-axis.Z, 0, axis.X);
        float along = rest.Origin.Dot(axis);
        float index = along * LinkScale + middle;
        int i = Math.Clamp((int)MathF.Floor(index), 0, Bodies.Length - 2);
        var a = Offsets[i];
        var b = Offsets[i + 1];
        var step = new Vector3(b.X - a.X, 0, b.Y - a.Y);
        var previous = Offsets[Math.Max(0, i - 1)];
        var next = Offsets[Math.Min(Bodies.Length - 1, i + 2)];
        var before = i == 0 ? step : new Vector3(a.X - previous.X, 0, a.Y - previous.Y);
        var after = i + 2 == Bodies.Length ? step : new Vector3(next.X - b.X, 0, next.Y - b.Y);
        var average = (step + before.Lerp(after, Math.Clamp(index - i, 0, 1))) * 0.5f;
        var tangent = (axis + average * LinkScale).Normalized();
        var normal = new Vector3(-tangent.Z, 0, tangent.X);
        var offset = new Vector3(a.X, 0, a.Y) + step * (index - i) + (normal - side) * rest.Origin.Dot(side);
        float angle = MathF.Atan2(tangent.Dot(side), tangent.Dot(axis));
        return new Transform3D(rest.Basis.Rotated(Vector3.Up, -angle), rest.Origin + offset);
    }

    internal Transform3D DeformPilus(Transform3D rest)
    {
        // Use exactly the rigid frame of the supporting link, including extrapolation past the poles.
        int index = NearestLink(rest.Origin);
        var center = shape.Axis * ((index - middle) / LinkScale);
        var frame = LinkFrame(index);
        return new Transform3D(frame.Basis * rest.Basis, frame * (rest.Origin - center));
    }

    internal void Remove()
    {
        Removed = true;
        foreach (var body in Bodies)
        {
            if (body != root)
                world.DestroyBody(body);
        }
    }

    internal void Reposition(Vector3 center, Quaternion rotation)
    {
        Array.Clear(Offsets);
        Offsets[0] = new Vector4(0, 0, LinkScale, middle);
        muscle.Reset();
        var velocity = world.ReadBodyVelocity(root).Velocity;
        for (int i = 0; i < Bodies.Length; ++i)
        {
            positions[i] = center + rotation * shape.Axis * ((i - middle) * spacing);
            if (i == middle)
                continue;

            world.SetBodyPositionAndRotation(Bodies[i], positions[i], rotation);
            world.SetBodyVelocity(Bodies[i], velocity, Vector3.Zero);
        }
    }

    internal void Solve(float delta)
    {
        if (root.IsDetached)
            return;

        var rotation = world.ReadBodyPosition(root).Rotation;
        var axis = rotation * shape.Axis;
        var side = new Vector3(-axis.Z, 0, axis.X);
        var contacts = root.ActiveCollisions;
        int rootCount = ContactCount(root);
        int total = rootCount;
        if (pilusIndices != null && contacts != null)
        {
            // Never rewrite Jolt's pinned contact records. The native listener can reuse them next tick.
            if (MergedContacts == null || MergedContacts.Length != contacts.Length)
                MergedContacts = new PhysicsCollision[contacts.Length];

            contacts = MergedContacts;
            for (int j = 0; j < rootCount; ++j)
                contacts[j] = MapContact(middle, root.ActiveCollisions![j]);
        }

        for (int i = 0; i < Bodies.Length; ++i)
        {
            var link = Bodies[i];
            positions[i] = freePositions[i] = world.ReadBodyPosition(link).Position;
            velocities[i] = world.ReadBodyVelocity(link).Velocity;
            int count = ContactCount(link);

            // Let the unconstrained neighbours move around a contact instead of pulling it through a wall.
            mobility[i] = count > 0 ? 0.12f : 1;
            if (i == middle || contacts == null)
                continue;

            for (int j = 0; j < count && total < contacts.Length; ++j)
            {
                var collision = MapContact(i, link.ActiveCollisions![j]);
                if (!AlreadyRecorded(contacts, total, collision))
                    contacts[total++] = collision;
            }
        }

        ExtraContacts = total - rootCount;

        var speed = velocities[middle];
        muscle.Advance(delta, speed.Dot(axis), 0, 0, 0, 0, flexibility);
        var inverse = rotation.Inverse();

        // Use implicit spring coefficients. A position correction also changes next step's velocity,
        // so stiffness must scale with the square of the timestep.
        float frequency = 12 - 7 * flexibility;
        float stiffness = frequency * frequency * delta * delta;
        float damping = 1.6f * frequency * delta;
        float denominator = 1 + stiffness + damping;
        for (int pass = 0; pass < 10; ++pass)
        {
            // Alternating sweep order prevents one pole from being systematically stiffer.
            for (int j = 1; j < Bodies.Length; ++j)
            {
                int i = pass % 2 == 0 ? j : Bodies.Length - j;
                var difference = positions[i] - positions[i - 1];
                float angle = MathF.Atan2(difference.Dot(side), difference.Dot(axis));
                if (pass == 0)
                {
                    var relative = velocities[i] - velocities[i - 1];
                    var normal = side * MathF.Cos(angle) - axis * MathF.Sin(angle);
                    float angularStep = relative.Dot(normal) * delta / spacing;
                    angle += ((PreferredAngle(i) - angle) * stiffness - angularStep * damping) / denominator;
                }

                // A compliant hinge has a hard stop. Limit the centre joint relative to steering
                // and the others relative to their immediate inboard neighbour.
                float reference = 0;
                if (i < middle || i > middle + 1)
                {
                    int k = i < middle ? i + 1 : i - 1;
                    var inner = positions[k] - positions[k - 1];
                    reference = MathF.Atan2(inner.Dot(side), inner.Dot(axis));
                }

                float limit = 0.25f + 0.38f * flexibility;
                angle = Math.Clamp(Math.Clamp(angle, reference - limit, reference + limit), -1.35f, 1.35f);
                var target = axis * MathF.Cos(angle) + side * MathF.Sin(angle);
                var correction = difference - target * spacing;
                var share = mobility[i] / (mobility[i] + mobility[i - 1]);
                positions[i] -= correction * share;
                positions[i - 1] += correction * (1 - share);
            }
        }

        for (int i = 0; i < Bodies.Length; ++i)
        {
            var correction = positions[i] - freePositions[i];
            if (correction.LengthSquared() > 0.00000001f)
            {
                if (i == middle || pilusIndices?[i] == null)
                    world.SetLinkPosition(Bodies[i], positions[i]);

                world.SetLinkVelocity(Bodies[i], velocities[i] + (correction / delta).LimitLength(8));
            }

            var offset = inverse * (positions[i] - positions[middle]) / Constants.BACTERIA_CELL_SCALE -
                shape.Axis * ((i - middle) / LinkScale);
            Offsets[i] = new Vector4(offset.X, offset.Z, LinkScale, middle);
        }

        if (pilusIndices == null)
            return;

        // Compute the link tangents only after both neighbours' offsets are current. The middle link
        // keeps the steering rotation. Plain discs are rotationally symmetric and need no pose update.
        for (int i = 0; i < Bodies.Length; ++i)
        {
            if (i == middle || pilusIndices[i] == null)
                continue;

            var orientation = rotation * LinkFrame(i).Basis.GetRotationQuaternion();
            world.SetBodyPositionAndRotation(Bodies[i], positions[i], orientation);
            world.SetOnlyBodyAngularVelocity(Bodies[i], Vector3.Zero);
        }
    }

    private static int ContactCount(NativePhysicsBody body)
    {
        if (body.ActiveCollisions == null || body.ContactCountPointer == 0)
            return 0;

        return Math.Min(body.ActiveCollisions.Length, Marshal.ReadInt32(body.ContactCountPointer));
    }

    private static bool AlreadyRecorded(PhysicsCollision[] contacts, int count, in PhysicsCollision candidate)
    {
        for (int i = 0; i < count; ++i)
        {
            if (contacts[i].SecondEntity == candidate.SecondEntity &&
                contacts[i].SecondSubShapeData == candidate.SecondSubShapeData &&
                contacts[i].FirstSubShapeData == candidate.FirstSubShapeData)
            {
                return true;
            }
        }

        return false;
    }

    private int NearestLink(Vector3 anchor)
    {
        return Math.Clamp(middle + (int)MathF.Round(anchor.Dot(shape.Axis) * LinkScale), 0, Bodies.Length - 1);
    }

    private Transform3D LinkFrame(int index)
    {
        if (index == middle)
            return Transform3D.Identity;

        return Deform(new Transform3D(Basis.Identity, shape.Axis * ((index - middle) / LinkScale)));
    }

    private PhysicsShape? CreateLinkShape(int index, PhysicsShape disc, IReadOnlyList<Pilus> pili)
    {
        List<(PhysicsShape Shape, Vector3 Position, Quaternion Rotation)>? parts = null;
        List<uint>? indices = null;
        for (int i = 0; i < pili.Count; ++i)
        {
            var pilus = pili[i];
            if (NearestLink(pilus.Anchor) != index)
                continue;

            parts ??= [(disc, Vector3.Zero, Quaternion.Identity)];
            indices ??= [0];
            var center = shape.Axis * ((index - middle) * spacing);
            parts.Add((pilus.Shape, pilus.Position - center, pilus.Rotation));
            indices.Add((uint)i + 1);
        }

        if (parts == null)
            return null;

        pilusIndices![index] = indices!.ToArray();
        return PhysicsShape.CreateCombinedShapeStatic(parts);
    }

    private PhysicsCollision MapContact(int index, in PhysicsCollision collision)
    {
        var indices = pilusIndices?[index];
        if (indices == null || collision.FirstSubShapeData >= indices.Length)
            return collision;

        return new PhysicsCollision(collision, indices[collision.FirstSubShapeData]);
    }

    private bool AllowCollision(ref PhysicsCollision collision)
    {
        if (collision.FirstEntity == collision.SecondEntity)
            return false;

        return root.CollisionFilter?.Invoke(ref collision) ?? true;
    }

    private float PreferredAngle(int index)
    {
        float u = ((index - middle - 0.5f) / LinkScale) * shape.FilamentFrame.W;
        return MathF.PI * shape.FilamentFrame.W *
            (muscle.Bend.Z * MathF.Cos(MathF.PI * u) - muscle.Bend.W * MathF.Sin(MathF.PI * u));
    }

    // Anchor is in membrane coordinates. Position and rotation describe the scaled physics cylinder.
    internal readonly record struct Pilus(PhysicsShape Shape, Vector3 Anchor, Vector3 Position, Quaternion Rotation);
}
