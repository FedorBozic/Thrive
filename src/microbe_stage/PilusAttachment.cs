using System;
using Arch.Core;
using Arch.Core.Extensions;
using Components;
using Godot;
using Systems;

/// <summary>
///   The controlled organism has one anchor, even when several cells or fibres share it.
///   Resolve requests between the physics wait and the ECS update, while bodies and contacts are stable.
/// </summary>
internal sealed class PilusAttachment
{
    private readonly PhysicsRayWithUserData[] hits = new PhysicsRayWithUserData[32];
    private readonly EncrustationDisplay display = new();

    private Entity requested = Entity.Null;
    private Entity owner = Entity.Null;
    private Entity support = Entity.Null;
    private Entity[]? members;
    private Patch? patch;
    private Vector3 anchor;
    private Quaternion rotation;
    private Vector3 offset;
    private Quaternion supportRotation;
    private float elapsed;

    public bool Active => owner != Entity.Null;
    public float Progress => elapsed / Constants.ENCRUSTATION_SETUP_SECONDS;
    public float BedDepth { get; private set; }
    public Entity Support => support;

    public static bool HasGround(BiomeType biome)
    {
        return biome is BiomeType.Vents or BiomeType.Seafloor or BiomeType.Tidepool or BiomeType.Coastal or
            BiomeType.Estuary or BiomeType.Cave;
    }

    public static bool TryGetBedDepth(BiomeType biome, Vector3 position, out float depth)
    {
        // The swimming plane is at level 15. VentFlow places the undisturbed shelf at level 5.
        depth = 10;
        if (biome != BiomeType.Vents)
            return HasGround(biome);

        var height = VentGeology.HeightAt(position);
        var fault = (height - 127) / 127;

        // The bright lip in VentBed marks the break into a fissure. Rock above the swimming plane
        // is contacted from the side, never by lowering a cell inside it.
        if (fault < -0.13f || height >= VentGeology.SwimmingLevel)
            return false;

        // Match the large-scale shelf and wall foot in VentRelief. Ignore decorative small-scale relief.
        var foot = MathUtils.SmoothStep(fault / ((VentGeology.SwimmingLevel - 127) / 127 - 0.08f));
        depth = (10 - Math.Min(0, fault) * 15) * (1 - foot);
        return true;
    }

    public void Toggle(Entity player)
    {
        requested = requested == player ? Entity.Null : player;
    }

    public void Update(MicrobeWorldSimulation simulation, float delta)
    {
        var terrain = simulation.MicrobeTerrainSystem;
        if (requested != Entity.Null)
        {
            var player = requested;
            requested = Entity.Null;
            if (Active)
            {
                Clear();
                simulation.MessageReceiver?.ShowMessage(Localization.Translate("ENCRUSTATION_RELEASED"));
                return;
            }

            if (!CanAnchor(player))
                return;

            if (!Begin(simulation, player, terrain))
            {
                simulation.MessageReceiver?.ShowMessage(Localization.Translate("ENCRUSTATION_NO_GROUND"));
                return;
            }
        }

        if (!Active)
            return;

        if (patch != terrain.CurrentPatch || !CanAnchor(owner) ||
            members != GetMembers(owner) || !FollowSupport(simulation))
        {
            Clear();
            return;
        }

        ref var control = ref owner.Get<MicrobeControl>();
        control.MovementDirection = Vector3.Zero;
        control.Sprinting = false;

        // Keep the actual body on the play plane and collidable. This also cancels drift from
        // currents or impacts without making the body static or disabling its collision callbacks.
        var body = owner.Get<Physics>().Body!;
        simulation.PhysicalWorld.SetBodyPositionAndRotation(body, anchor, rotation);
        simulation.PhysicalWorld.SetBodyVelocity(body, Vector3.Zero, Vector3.Zero);

        if (elapsed >= Constants.ENCRUSTATION_SETUP_SECONDS)
            return;

        elapsed = Math.Min(Constants.ENCRUSTATION_SETUP_SECONDS, elapsed + delta);
        if (elapsed >= Constants.ENCRUSTATION_SETUP_SECONDS)
        {
            SetProtection(true);
            simulation.MessageReceiver?.ShowMessage(BedDepth > 0 ?
                Localization.Translate("ENCRUSTATION_ON_BED") : Localization.Translate("ENCRUSTATION_ON_OBJECT"));
        }
    }

    public void UpdateDisplay(Node parent)
    {
        if (!Active || BedDepth <= 0)
            return;

        display.Update(parent, owner, members, BedDepth, Progress);
    }

    public void Clear()
    {
        requested = Entity.Null;
        if (!Active)
            return;

        SetProtection(false);
        display.Clear();
        owner = Entity.Null;
        support = Entity.Null;
        patch = null;
        members = null;
        elapsed = 0;
        BedDepth = 0;
    }

    private static Entity[]? GetMembers(Entity entity)
    {
        return entity.Has<MicrobeColony>() ? entity.Get<MicrobeColony>().ColonyMembers : null;
    }

    private static bool CanAnchor(Entity entity)
    {
        return entity.IsAliveAndHas<PlayerMarker>() && entity.Get<Health>() is { Dead: false, CurrentHealth: > 0 } &&
            entity.Get<Engulfable>().PhagocytosisStep == PhagocytosisPhase.None &&
            entity.Get<Physics>().IsBodyEffectivelyEnabled() && entity.Get<MicrobePhysicsExtraData>().PilusCount > 0;
    }

    private static bool IsSurface(Entity entity)
    {
        if (entity == default || !entity.IsAliveAndHas<Physics>())
            return false;

        ref var physics = ref entity.Get<Physics>();
        if (!physics.IsBodyEffectivelyEnabled() ||
            physics.DisableCollisionState == Physics.CollisionState.DisableCollisions)
        {
            return false;
        }

        if (entity.Has<MicrobeTerrainChunk>())
            return true;

        // One-use hazards such as toxin clouds are also spawned as chunks.
        if (entity.Has<DamageOnTouch>() && entity.Get<DamageOnTouch>().DestroyOnTouch)
            return false;

        return entity.Has<CountLimited>() &&
            entity.Get<CountLimited>().Group is LimitGroup.Chunk or LimitGroup.ChunkSpawned &&
            (!entity.Has<Engulfable>() || entity.Get<Engulfable>().PhagocytosisStep == PhagocytosisPhase.None);
    }

    private bool Begin(MicrobeWorldSimulation simulation, Entity player, MicrobeTerrainSystem terrain)
    {
        var current = terrain.CurrentPatch;
        if (current == null || !HasGround(current.BiomeType))
            return false;

        var world = simulation.PhysicalWorld;
        (anchor, rotation) = world.ReadBodyPosition(player.Get<Physics>().Body!);
        anchor.Y = 0;
        if (!TryGetBedDepth(current.BiomeType, anchor, out var depth))
            return false;

        owner = player;
        members = GetMembers(player);
        patch = current;
        ref var cell = ref player.Get<CellProperties>();
        var reach = cell.GetContactRadius() + (cell.IsBacteria ?
            BacterialPilus.EditorReach * Constants.BACTERIA_CELL_SCALE : Constants.PILUS_PHYSICS_SIZE);

        // The streamed vent wall has no ECS entity. Rock clusters and floating chunks do.
        if (terrain.InVents && terrain.Walls.TryFindSurface(anchor, reach, out _, out _))
            return true;

        support = FindSurface(world, reach);
        if (support != Entity.Null)
        {
            var pose = world.ReadBodyPosition(support.Get<Physics>().Body!);
            offset = anchor - pose.Position;
            supportRotation = pose.Rotation;
        }
        else
        {
            BedDepth = depth;
        }

        return true;
    }

    private Entity FindSurface(PhysicalWorld world, float reach)
    {
        // Prefer real contacts, including a tip already touching a small particle between two rays.
        int count = owner.Get<CollisionManagement>().GetActiveCollisions(out var contacts);
        for (int i = 0; i < count; ++i)
        {
            if (IsSurface(contacts![i].SecondEntity))
                return contacts[i].SecondEntity;
        }

        // Probe actual collider outlines only on keypress. Ignore cells, sensor bodies and projectiles.
        var best = Entity.Null;
        float nearest = float.MaxValue;
        const int directions = 32;
        for (int i = 0; i < directions; ++i)
        {
            var direction = Vector3.Forward.Rotated(Vector3.Up, MathF.Tau * i / directions);
            int hitCount = world.CastRayGetAllHits(anchor, direction * reach, hits);
            for (int j = 0; j < hitCount; ++j)
            {
                ref var hit = ref hits[j];
                if (hit.HitFraction >= nearest || !IsSurface(hit.BodyEntity))
                    continue;

                nearest = hit.HitFraction;
                best = hit.BodyEntity;
            }
        }

        return best;
    }

    private bool FollowSupport(MicrobeWorldSimulation simulation)
    {
        if (support == Entity.Null)
            return true;

        if (!IsSurface(support))
            return false;

        var pose = simulation.PhysicalWorld.ReadBodyPosition(support.Get<Physics>().Body!);

        // A chunk can tumble in 3D. Follow only its twist about the normal to the swimming plane.
        var change = pose.Rotation * supportRotation.Inverse();
        var twist = new Quaternion(0, change.Y, 0, change.W);
        if (twist.LengthSquared() > MathUtils.EPSILON)
        {
            twist = twist.Normalized();
            offset = twist * offset;
            rotation = (twist * rotation).Normalized();
        }

        supportRotation = pose.Rotation;
        anchor = pose.Position + offset;
        anchor.Y = 0;
        return TryGetBedDepth(patch!.BiomeType, anchor, out _);
    }

    private void SetProtection(bool value)
    {
        if (owner.IsAliveAndHas<Health>())
            owner.Get<Health>().IsEncrusted = value;

        if (members == null)
            return;

        foreach (var member in members)
        {
            if (member.IsAliveAndHas<Health>())
                member.Get<Health>().IsEncrusted = value;
        }
    }
}
