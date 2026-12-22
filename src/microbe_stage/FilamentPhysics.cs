using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Arch.Core;
using Arch.Core.Extensions;
using Components;
using Godot;

/// <summary>
///   A chain of independently colliding discs or whole bacterial cells. The root body handles steering.
///   Distance and angular constraints run after Jolt finishes, before any systems consume the new poses.
/// </summary>
public sealed class FilamentPhysics
{
    // Must match Filament.gdshaderinc.
    public const int MaxLinks = 17;

    private readonly PhysicalWorld world;
    private readonly NativePhysicsBody root;
    private readonly BacterialHydrodynamics? shape;
    private readonly FilamentMotion? muscle;
    private readonly Vector3 axisLocal;
    private readonly Vector3 cellScale = Vector3.One;
    private readonly Vector3[] positions;
    private readonly Vector3[] freePositions;
    private readonly Vector3[] velocities;
    private readonly float[] mobility;
    private readonly float flexibility;
    private readonly bool activeFilament;
    private readonly int middle;
    private readonly float spacing;

    // Each compound starts with a disc or cell. Its following indices are local to this link, whereas
    // gameplay expects all ordinary pili before all injectisomes across the entire cell.
    private readonly uint[]?[]? shapeIndices;
    private float wavePhase;

    internal FilamentPhysics(PhysicalWorld world, NativePhysicsBody root, in Entity owner, MembranePointData data,
        float mass, float flexibility, IReadOnlyList<Pilus>? pili)
    {
        this.world = world;
        this.root = root;
        activeFilament = data.Morphology.Form == BacterialForm.Filament;
        this.flexibility = activeFilament ? owner.Get<CellProperties>().Morphology.Compliance : flexibility;
        shape = data.Hydrodynamics!;
        cellScale = owner.Has<CellProperties>() ?
            owner.Get<CellProperties>().GetVisualScale() : Vector3.One * Constants.BACTERIA_CELL_SCALE;
        var scaledAxis = shape.Axis * cellScale;
        axisLocal = scaledAxis.Normalized();
        muscle = new FilamentMotion(shape, owner.Id * 0.31f);
        PhysicalWorld.OnCollisionFilterCallback filter = AllowCollision;
        bool detached = root.IsDetached;

        // Fit a row of overlapping discs along the major axis. Preserve the original mass including
        // the overlap, so a change in link count does not change straight-line acceleration.
        float lengthScale = scaledAxis.Length();
        float halfLength = lengthScale / shape.FilamentFrame.W;
        float halfWidth = 0;
        var side = new Vector2(-axisLocal.Z * cellScale.X, axisLocal.X * cellScale.Z);
        foreach (var point in data.Vertices2D.AsSpan(0, data.VertexCount))
            halfWidth = Math.Max(halfWidth, Math.Abs(point.Dot(side)));

        float radius = Math.Max(halfWidth, halfLength / 11);
        middle = Math.Clamp((int)MathF.Ceiling((halfLength - radius) / (radius * 1.25f)), 2, MaxLinks / 2);
        spacing = (halfLength - radius) / middle;
        int count = 2 * middle + 1;
        Bodies = new NativePhysicsBody[count];
        positions = new Vector3[count];
        freePositions = new Vector3[count];
        velocities = new Vector3[count];
        mobility = new float[count];
        LinkScale = lengthScale / spacing;
        Offsets[0] = new Vector4(0, 0, LinkScale, middle);

        var (origin, rotation) = world.ReadBodyPosition(root);
        var velocity = world.ReadBodyVelocity(root).Velocity;
        var direction = rotation * axisLocal;
        if (pili is { Count: > 0 })
        {
            shapeIndices = new uint[count][];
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

            Bodies[i] = CreateLink(collider, positions[i], rotation, owner, velocity, filter, detached);
        }
    }

    internal FilamentPhysics(PhysicalWorld world, NativePhysicsBody root, in Entity owner, ColonyLayout colony)
    {
        this.world = world;
        this.root = root;
        Colony = colony;
        axisLocal = colony.Axis;
        middle = colony.RootIndex;
        flexibility = 0.72f;
        int count = colony.Poses.Length;
        Bodies = new NativePhysicsBody[count];
        positions = new Vector3[count];
        freePositions = new Vector3[count];
        velocities = new Vector3[count];
        mobility = new float[count];
        shapeIndices = new uint[count][];
        spacing = (colony.Rest(1) - colony.Rest(0)).Length();
        wavePhase = owner.Id * 0.31f;

        var (origin, rotation) = world.ReadBodyPosition(root);
        var velocity = world.ReadBodyVelocity(root).Velocity;
        bool detached = root.IsDetached;
        PhysicalWorld.OnCollisionFilterCallback filter = AllowCollision;
        for (int i = 0; i < count; ++i)
        {
            var collider = colony.Collider(i, out var indices);
            shapeIndices[i] = indices;
            positions[i] = origin + rotation * colony.Rest(i);
            colony.Poses[i] = new Transform3D(new Basis(rotation), positions[i]);

            if (i == middle)
            {
                world.ChangeBodyShape(root, collider);
                Bodies[i] = root;
            }
            else
            {
                Bodies[i] = CreateLink(collider, positions[i], rotation, owner, velocity, filter, detached);
            }

            // Only the temporary per-member compound is owned here. Plain hulls belong to the cache.
            if (indices.Length > 1)
                collider.Dispose();
        }
    }

    public NativePhysicsBody[] Bodies { get; }
    public Vector4[] Offsets { get; } = new Vector4[MaxLinks];
    public float LinkScale { get; }
    public int ExtraContacts { get; private set; }
    public bool Removed { get; private set; }
    internal float Stroke { get; set; }
    internal ColonyLayout? Colony { get; }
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
            var impulse = new Vector3(flow.X, 0, flow.Y);
            if (shape != null)
                impulse = shape.Drift(impulse, tangent);
            world.GiveLinkImpulse(Bodies[i], impulse * (strength / Bodies.Length));
        }
    }

    public Transform3D Deform(Transform3D rest)
    {
        // The shader bends the shared mesh before its parent applies the individual cell scale.
        var axis = shape?.Axis ?? axisLocal;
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

    internal static int ContactCount(NativePhysicsBody body)
    {
        if (body.ActiveCollisions == null || body.ContactCountPointer == 0)
            return 0;

        return Math.Min(body.ActiveCollisions.Length, Marshal.ReadInt32(body.ContactCountPointer));
    }

    /// <summary>
    ///   Spend the extra ATP after ordinary swimming. Both the moving joints and the thrust
    ///   receive the same fraction of the requested stroke, even when the cell stalls against a wall.
    /// </summary>
    internal float PowerStroke(in MorphologySettings form, float axialInput, float fullStepCost, CompoundBag compounds)
    {
        float cost = fullStepCost * Math.Abs(axialInput) * form.StrokeCost;
        float paid = cost > 0 ? compounds.TakeCompound(Compound.ATP, cost, "MOVEMENT", true) / cost : 1;
        Stroke = axialInput * form.StrokeStrength * paid;
        return Math.Abs(axialInput) * form.StrokeThrust * paid;
    }

    internal Transform3D DeformPilus(Transform3D rest)
    {
        // Use exactly the rigid frame of the supporting link, including extrapolation past the poles.
        int index = NearestLink(rest.Origin);
        var center = shape!.Axis * ((index - middle) / LinkScale);
        var frame = LinkFrame(index);

        // Convert the rigid link rotation back into mesh coordinates under nonuniform parent scale.
        var rotation = Basis.FromScale(Vector3.One / cellScale) * frame.Basis * Basis.FromScale(cellScale);
        return new Transform3D(rotation * rest.Basis, frame.Origin + rotation * (rest.Origin - center));
    }

    internal uint[] MemberIndices(int index)
    {
        return shapeIndices![index]!;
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
        muscle?.Reset();
        Stroke = 0;
        wavePhase = 0;
        var velocity = world.ReadBodyVelocity(root).Velocity;
        for (int i = 0; i < Bodies.Length; ++i)
        {
            positions[i] = center + rotation * (Colony?.Rest(i) ?? axisLocal * ((i - middle) * spacing));
            Colony?.Poses[i] = new Transform3D(new Basis(rotation), positions[i]);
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
        var axis = rotation * axisLocal;
        var side = new Vector3(-axis.Z, 0, axis.X);
        var contacts = root.ActiveCollisions;
        int rootCount = ContactCount(root);
        int total = rootCount;
        if (shapeIndices != null && contacts != null)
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
        muscle?.Advance(delta, speed.Dot(axis), 0, 0, 0, 0, flexibility,
            activeFilament ? Stroke * shape!.Axis.Z : null);

        // Passive drift bends the joints through differential drag without driving a swimming stroke.
        float drive = Colony is { Swimming: true } ? MathF.Tanh(speed.Length() * 0.36f) : 0;
        wavePhase = MathF.IEEERemainder(wavePhase + delta * 5.2f * drive, MathF.Tau);
        var inverse = rotation.Inverse();

        // Use implicit spring coefficients. A position correction also changes next step's velocity,
        // so stiffness must scale with the square of the timestep.
        float frequency = Colony == null ? 12 - 7 * flexibility : 8;

        // Engaged motors pull the joints towards the travelling wave. Release them for passive drift.
        frequency += 20 * Math.Abs(Stroke);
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
                float distance = Colony?.Joints[i].Length ?? spacing;
                if (pass == 0)
                {
                    var relative = velocities[i] - velocities[i - 1];
                    var normal = side * MathF.Cos(angle) - axis * MathF.Sin(angle);
                    float angularStep = relative.Dot(normal) * delta / distance;
                    float preferred = Colony == null ?
                        PreferredAngle(i) :
                        Colony.Joints[i].Angle +
                        0.31f * drive * MathF.Sin(wavePhase - (i - middle) * 1.28f);
                    angle += ((preferred - angle) * stiffness - angularStep * damping) / denominator;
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

                float limit = Colony == null ? 0.25f + 0.38f * flexibility : 0.39f;
                if (Colony != null && (i == middle || i == middle + 1))
                    limit = 0.17f;

                angle = Math.Clamp(Math.Clamp(angle, reference - limit, reference + limit), -1.35f, 1.35f);
                var target = axis * MathF.Cos(angle) + side * MathF.Sin(angle);
                var correction = difference - target * distance;
                var share = mobility[i] / (mobility[i] + mobility[i - 1]);
                positions[i] -= correction * share;
                positions[i - 1] += correction * (1 - share);
            }
        }

        for (int i = 0; i < Bodies.Length; ++i)
        {
            var correction = positions[i] - freePositions[i];
            if (correction.LengthSquared() > 0.00000001f || (Colony != null && i == middle))
            {
                if (i == middle || shapeIndices?[i] == null)
                    world.SetLinkPosition(Bodies[i], positions[i]);

                world.SetLinkVelocity(Bodies[i], velocities[i] + (correction / delta).LimitLength(8));
            }

            if (Colony != null)
            {
                var tangent = positions[Math.Min(i + 1, Bodies.Length - 1)] - positions[Math.Max(i - 1, 0)];
                float angle = i == middle ? 0 : MathF.Atan2(tangent.Dot(side), tangent.Dot(axis));
                var orientation = rotation * new Quaternion(Vector3.Up, -angle);
                Colony.Poses[i] = new Transform3D(new Basis(orientation), positions[i]);
                if (i != middle)
                {
                    world.SetBodyPositionAndRotation(Bodies[i], positions[i], orientation);
                    world.SetOnlyBodyAngularVelocity(Bodies[i], Vector3.Zero);
                }

                continue;
            }

            var offset = inverse * (positions[i] - positions[middle]) / cellScale -
                shape!.Axis * ((i - middle) / LinkScale);
            Offsets[i] = new Vector4(offset.X, offset.Z, LinkScale, middle);
        }

        if (shapeIndices == null || Colony != null)
            return;

        // Compute the link tangents only after both neighbours' offsets are current. The middle link
        // keeps the steering rotation. Plain discs are rotationally symmetric and need no pose update.
        for (int i = 0; i < Bodies.Length; ++i)
        {
            if (i == middle || shapeIndices[i] == null)
                continue;

            var orientation = rotation * LinkFrame(i).Basis.GetRotationQuaternion();
            world.SetBodyPositionAndRotation(Bodies[i], positions[i], orientation);
            world.SetOnlyBodyAngularVelocity(Bodies[i], Vector3.Zero);
        }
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

    private NativePhysicsBody CreateLink(PhysicsShape collider, Vector3 position, Quaternion rotation,
        in Entity owner, Vector3 velocity, PhysicalWorld.OnCollisionFilterCallback filter, bool detached)
    {
        var link = world.CreateMovingBodyWithAxisLock(collider, position, rotation, Vector3.Up, true);
        link.SetEntityReference(owner);
        world.SetBodyVelocity(link, velocity, Vector3.Zero);
        world.SetDamping(link, Constants.MICROBE_PHYSICS_DAMPING, Constants.MICROBE_PHYSICS_DAMPING_ANGULAR);
        world.BodyAddCollisionFilter(link, filter);
        world.BodyStartCollisionRecording(link, Constants.MAX_SIMULTANEOUS_COLLISIONS_SMALL, out _);

        // A shape can change on the tick a disabled cell is about to rejoin the simulation.
        if (detached)
            world.DetachBody(link);

        return link;
    }

    private int NearestLink(Vector3 anchor)
    {
        return Math.Clamp(middle + (int)MathF.Round(anchor.Dot(shape!.Axis) * LinkScale), 0, Bodies.Length - 1);
    }

    private Transform3D LinkFrame(int index)
    {
        if (index == middle)
            return Transform3D.Identity;

        var frame = Deform(new Transform3D(Basis.Identity, shape!.Axis * ((index - middle) / LinkScale)));
        var tangent = ((frame.Basis * shape.Axis) * cellScale).Normalized();
        return new Transform3D(new Basis(new Quaternion(axisLocal, tangent)), frame.Origin);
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
            var center = axisLocal * ((index - middle) * spacing);
            parts.Add((pilus.Shape, pilus.Position - center, pilus.Rotation));
            indices.Add((uint)i + 1);
        }

        if (parts == null)
            return null;

        shapeIndices![index] = indices!.ToArray();
        return PhysicsShape.CreateCombinedShapeStatic(parts);
    }

    private PhysicsCollision MapContact(int index, in PhysicsCollision collision)
    {
        var indices = shapeIndices?[index];
        if (indices is { Length: 1 })
            return new PhysicsCollision(collision, indices[0]);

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
        if (shape == null || muscle == null)
            return 0;

        float u = ((index - middle - 0.5f) / LinkScale) * shape.FilamentFrame.W;
        return MathF.PI * shape.FilamentFrame.W *
            (muscle.Bend.Z * MathF.Cos(MathF.PI * u) - muscle.Bend.W * MathF.Sin(MathF.PI * u));
    }

    // Anchor is in membrane coordinates. Position and rotation describe the scaled physics cylinder.
    internal readonly record struct Pilus(PhysicsShape Shape, Vector3 Anchor, Vector3 Position, Quaternion Rotation);

    /// <summary>
    ///   Colony construction order alternates between poles. Keep the original indices for gameplay,
    ///   but solve hinges from one end to the other. Attachment positions remain the unbent rest pose.
    /// </summary>
    internal sealed class ColonyLayout
    {
        private readonly Entity[] members;
        private readonly int[] order;
        private readonly List<int> pilusOwners = new();

        public ColonyLayout(Entity[] members, Vector3 axis)
        {
            this.members = members;
            Axis = axis;
            order = new int[members.Length];
            Poses = new Transform3D[members.Length];
            Joints = new (float Length, float Angle)[members.Length];
        }

        public bool Swimming { get; set; }
        public Vector3 Axis { get; }
        public (float Length, float Angle)[] Joints { get; }
        public Transform3D[] Poses { get; }
        public List<(PhysicsShape Shape, Vector3 Position, Quaternion Rotation)> Parts { get; } = new();
        public int RootIndex => Array.IndexOf(order, 0);

        public void AddPilus(in Entity member)
        {
            pilusOwners.Add(Array.IndexOf(members, member));
        }

        public bool Prepare(List<(PhysicsShape Shape, Vector3 Position, Quaternion Rotation)> parts)
        {
            if (members.Length < 3 || members.Length > MaxLinks || parts.Count != members.Length + pilusOwners.Count)
                return false;

            // Exclude compact rosettes, including a rosette that has already lost several outer cells.
            for (int i = 0; i < order.Length; ++i)
            {
                var position = parts[i].Position;
                if (i > 0 && Math.Abs(position.Normalized().Dot(Axis)) < 0.90f)
                    return false;

                order[i] = i;
            }

            Array.Sort(order, (a, b) => parts[a].Position.Dot(Axis).CompareTo(parts[b].Position.Dot(Axis)));
            var side = new Vector3(-Axis.Z, 0, Axis.X);
            for (int i = 1; i < order.Length; ++i)
            {
                var step = parts[order[i]].Position - parts[order[i - 1]].Position;
                if (step.Dot(Axis) < 0.1f)
                    return false;

                Joints[i] = (step.Length(), MathF.Atan2(step.Dot(side), step.Dot(Axis)));
            }

            Parts.AddRange(parts);
            return true;
        }

        public Vector3 Rest(int i)
        {
            return Parts[order[i]].Position;
        }

        public bool TryGetPose(in Entity entity, out Transform3D pose)
        {
            for (int i = 0; i < order.Length; ++i)
            {
                if (members[order[i]] == entity)
                {
                    pose = Poses[i];
                    return true;
                }
            }

            pose = default;
            return false;
        }

        public PhysicsShape Collider(int i, out uint[] indices)
        {
            int member = order[i];
            var shape = Parts[member].Shape;
            if (!pilusOwners.Contains(member))
            {
                indices = [(uint)member];
                return shape;
            }

            var local = new List<(PhysicsShape Shape, Vector3 Position, Quaternion Rotation)>
            {
                (shape, Vector3.Zero, Quaternion.Identity),
            };
            var mapping = new List<uint> { (uint)member };
            for (int j = 0; j < pilusOwners.Count; ++j)
            {
                if (pilusOwners[j] != member)
                    continue;

                int index = members.Length + j;
                var part = Parts[index];
                local.Add((part.Shape, part.Position - Rest(i), part.Rotation));
                mapping.Add((uint)index);
            }

            indices = mapping.ToArray();
            return PhysicsShape.CreateCombinedShapeStatic(local);
        }
    }
}
