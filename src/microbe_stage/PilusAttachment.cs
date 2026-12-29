using System;
using Arch.Core;
using Arch.Core.Extensions;
using Components;
using Godot;
using Systems;

/// <summary>
///   Each organism has one anchor, even when several cells or fibres share it.
///   Resolve requests between the physics wait and the ECS update, while bodies and contacts are stable.
/// </summary>
internal sealed class PilusAttachment
{
    internal const float SwimClearSeconds = 3;

    private readonly PhysicsRayWithUserData[] hits = new PhysicsRayWithUserData[32];
    private readonly EncrustationDisplay display = new();
    private readonly PilusTraction traction = new();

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
    private PilusStrength strength;
    private float reach;
    private bool onWall;
    private float blockedTime;

    public float EnergyCostMultiplier { get; set; } = 1;

    public bool Active => owner != Entity.Null;
    public float Progress => elapsed / Constants.ENCRUSTATION_SETUP_SECONDS;
    public float BedDepth { get; private set; }
    public Entity Support => support;
    public Entity Owner => owner;

    // Active movement only. Translation and rotation of a supporting particle are excluded.
    public float LastCrawlDistance { get; private set; }

    public static PilusStrength GetStrength(Entity cell)
    {
        // Use one system for the whole attachment. Multiple fibres, copies and colony
        // members cannot stack their protection or borrow motors from a non-adhesive copy.
        var best = BestStrength(cell, default);
        if (GetMembers(cell) is { } colony)
        {
            foreach (var member in colony)
            {
                if (member != cell && member.IsAliveAndHas<OrganelleContainer>())
                    best = BestStrength(member, best);
            }
        }

        return best;
    }

    public static bool HasGround(BiomeType biome)
    {
        return biome is BiomeType.Vents or BiomeType.Seafloor or BiomeType.Tidepool or BiomeType.Coastal or
            BiomeType.Estuary or BiomeType.Cave;
    }

    public static bool TryGetBedDepth(BiomeType biome, Vector3 position, out float depth, TidePoolGeology? pool = null)
    {
        if (biome == BiomeType.Tidepool && pool is { } geology)
            return TryGetPoolDepth(geology, position, geology.HeightAt(position), out depth);

        if (biome == BiomeType.Vents)
            return TryGetVentDepth(position, 0, out depth);

        depth = 10;
        return HasGround(biome);
    }

    public static bool TryGetPoolDepth(TidePoolGeology pool, Vector3 position, float height, out float depth)
    {
        float edge = (height - TidePoolGeology.SwimmingLevel) / 8;
        depth = edge < 0 ? -pool.RockElevation(position.X, position.Z, edge) : 0;
        return edge < 0;
    }

    public static bool TryGetVentDepth(Vector3 position, float ventRelief, out float depth)
    {
        // The swimming plane is at level 15. VentFlow places the undisturbed shelf at level 5.
        depth = 10;
        var height = VentGeology.HeightAt(position);
        var fault = (height - 127) / 127;

        // The bright lip in VentBed marks the break into a fissure. Rock above the swimming plane
        // is contacted from the side, never by lowering a cell inside it.
        if (fault < -0.13f || height >= VentGeology.SwimmingLevel)
            return false;

        // Only the display supplies fine relief. It fades into the wall foot as in VentRelief.bedLevel.
        var foot = MathUtils.SmoothStep(fault / ((VentGeology.SwimmingLevel - 127) / 127 - 0.08f));
        depth = (10 - ventRelief - Math.Min(0, fault) * 15) * (1 - foot);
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

            if (!player.IsAliveAndHas<PlayerMarker>() || !CanAnchor(player))
                return;

            strength = GetStrength(player);
            if (strength.Adhesion == 0)
            {
                simulation.MessageReceiver?.ShowMessage(Localization.Translate("ENCRUSTATION_NEEDS_ADHESION"));
                return;
            }

            if (!Begin(simulation, player, terrain))
            {
                simulation.MessageReceiver?.ShowMessage(Localization.Translate("ENCRUSTATION_NO_GROUND"));
                return;
            }
        }

        if (!Active || !owner.IsAliveAndHas<PlayerMarker>())
        {
            Clear();
            return;
        }

        Advance(simulation, delta, false);
    }

    public bool StartAI(MicrobeWorldSimulation simulation, Entity cell)
    {
        if (!CanAnchor(cell) || cell.Get<Health>().HasPilusAnchor)
            return false;

        strength = GetStrength(cell);
        if (strength.Adhesion == 0 || !Begin(simulation, cell, simulation.MicrobeTerrainSystem))
            return false;

        EnergyCostMultiplier = cell.Get<SpeciesMember>().Species.PlayerSpecies ?
            simulation.Encrustation.EnergyCostMultiplier : 1;
        return true;
    }

    public void AdvanceAI(MicrobeWorldSimulation simulation, float delta)
    {
        if (!owner.IsAliveAndHas<MicrobeAI>() || owner.Has<PlayerMarker>() ||
            !owner.Get<MicrobeAI>().WantsAttachment)
        {
            Clear();
            return;
        }

        Advance(simulation, delta, true);
    }

    public void UpdateDisplay(Node parent)
    {
        if (!Active)
            return;

        if (BedDepth <= 0)
        {
            display.Clear();
            return;
        }

        display.Update(parent, owner, members, Progress);
        traction.Draw(display, Progress);
    }

    public void Clear()
    {
        requested = Entity.Null;
        if (!Active)
            return;

        SetProtection(false);
        traction.Clear();
        display.Clear();
        owner = Entity.Null;
        support = Entity.Null;
        patch = null;
        members = null;
        elapsed = 0;
        blockedTime = 0;
        LastCrawlDistance = 0;
        BedDepth = 0;
    }

    private static Entity[]? GetMembers(Entity entity)
    {
        return entity.Has<MicrobeColony>() ? entity.Get<MicrobeColony>().ColonyMembers : null;
    }

    private static PilusStrength BestStrength(Entity entity, PilusStrength best)
    {
        var organelles = entity.Get<OrganelleContainer>().Organelles;
        return organelles == null ? best : PilusStrength.Best(organelles.Organelles, best);
    }

    private static bool CanAnchor(Entity entity)
    {
        return entity.IsAliveAndHas<Health>() && entity.Get<Health>() is { Dead: false, CurrentHealth: > 0 } &&
            !entity.Has<AttachedToEntity>() &&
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

    private void Advance(MicrobeWorldSimulation simulation, float delta, bool automatic)
    {
        LastCrawlDistance = 0;
        var terrain = simulation.MicrobeTerrainSystem;

        if (!Active)
            return;

        if (patch != terrain.CurrentPatch || !CanAnchor(owner) ||
            members != GetMembers(owner) || !FollowSupport(simulation))
        {
            Clear();
            return;
        }

        if (BedDepth > 0)
        {
            traction.EnsureLayout(owner, members, rotation, anchor, patch!.BiomeType, terrain.Walls.Pool,
                PilusStrength.CrawlSpeed(strength.Locomotion));
        }

        ref var control = ref owner.Get<MicrobeControl>();
        if (elapsed >= Constants.ENCRUSTATION_SETUP_SECONDS && strength.Locomotion > 0)
        {
            var input = control.MovementDirection;
            if (automatic && input.X == 0 && input.Z < 0)
            {
                // AI normally turns the body towards LookAtPoint and thrusts forward. An anchor
                // holds orientation fixed, so steer the crawl towards the same target instead.
                var look = control.LookAtPoint - anchor;
                look.Y = 0;
                if (look.LengthSquared() > MathUtils.EPSILON)
                    input = rotation.Inverse() * look.Normalized() * input.Length();
            }

            Crawl(simulation, input, delta);
            if (automatic && blockedTime >= 1)
            {
                // Swim clear of an impassable edge before trying another landing.
                ref var ai = ref owner.Get<MicrobeAI>();
                ai.SwimTime = SwimClearSeconds;
                ai.WantsAttachment = false;
                Clear();
                return;
            }
        }
        else if (!automatic)
        {
            control.MovementDirection = Vector3.Zero;
        }

        control.Sprinting = false;

        if (BedDepth > 0)
            display.SampleBed(simulation, patch!.BiomeType, anchor, BedDepth);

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
            if (automatic)
                return;

            simulation.MessageReceiver?.ShowMessage(BedDepth > 0 ?
                Localization.Translate("ENCRUSTATION_ON_BED") : Localization.Translate("ENCRUSTATION_ON_OBJECT"));
        }
    }

    private bool Begin(MicrobeWorldSimulation simulation, Entity player, MicrobeTerrainSystem terrain)
    {
        var current = terrain.CurrentPatch;
        if (current == null || !HasGround(current.BiomeType))
            return false;

        var world = simulation.PhysicalWorld;
        (anchor, rotation) = world.ReadBodyPosition(player.Get<Physics>().Body!);
        anchor.Y = 0;
        if (!TryGetBedDepth(current.BiomeType, anchor, out var depth, terrain.Walls.Pool))
            return false;

        owner = player;
        owner.Get<Health>().EncrustationLevel = -1;
        members = GetMembers(player);
        patch = current;
        ref var cell = ref player.Get<CellProperties>();
        reach = cell.GetContactRadius() + (cell.IsBacteria ?
            BacterialPilus.EditorReach * Constants.BACTERIA_CELL_SCALE : Constants.PILUS_PHYSICS_SIZE);

        // Streamed walls have no ECS entity. Rock clusters and floating chunks do.
        onWall = terrain.HasWalls && terrain.Walls.TryFindSurface(anchor, reach, out _, out _);
        if (onWall)
            return true;

        support = FindSurface(world);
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

    private Entity FindSurface(PhysicalWorld world)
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
        return TryGetBedDepth(patch!.BiomeType, anchor, out _, simulation.MicrobeTerrainSystem.Walls.Pool);
    }

    private void Crawl(MicrobeWorldSimulation simulation, Vector3 input, float delta)
    {
        var direction = rotation * input;
        direction.Y = 0;
        float length = direction.Length();
        float speed = PilusStrength.CrawlSpeed(strength.Locomotion);
        if (length < MathUtils.EPSILON)
        {
            traction.Hold(delta);
            blockedTime = 0;
            return;
        }

        direction /= length;
        var compounds = owner.Get<CompoundStorage>().Compounds;
        float costPerDistance = PilusStrength.CrawlCostFraction(strength.Locomotion) *
            Constants.BASE_MOVEMENT_ATP_COST * owner.Get<OrganelleContainer>().SwimmingCost() *
            EnergyCostMultiplier / speed;
        float budget = costPerDistance > 0 ? compounds.GetCompoundAmount(Compound.ATP) / costPerDistance :
            float.PositiveInfinity;
        if (budget <= MathUtils.EPSILON)
        {
            traction.Hold(delta);
            blockedTime = 0;
            return;
        }

        // Walls and particles have no bed sockets. They keep their tangential movement and
        // the passive transport from FollowSupport does not consume any of this budget.
        speed *= Math.Min(1, length);
        bool blocked = false;
        if (BedDepth <= 0)
        {
            LastCrawlDistance = Sweep(simulation, direction, Math.Min(speed * delta, budget), out blocked);
        }
        else
        {
            float time = delta;
            while (time > MathUtils.EPSILON)
            {
                float pull = traction.Retract(anchor, direction, speed, ref time, patch!.BiomeType,
                    simulation.MicrobeTerrainSystem.Walls.Pool);
                if (pull <= MathUtils.EPSILON)
                    continue;

                float moved = Sweep(simulation, traction.PullDirection, Math.Min(pull, budget), out blocked);
                LastCrawlDistance += moved;
                budget -= moved;
                if (blocked || budget <= MathUtils.EPSILON)
                {
                    traction.Hold(0);
                    break;
                }
            }
        }

        // A normal return is not a failed movement attempt. Preserve the obstruction timer
        // until a successful pull, so the AI can still abandon an impassable edge.
        if (LastCrawlDistance > 0)
        {
            blockedTime = 0;
        }
        else if (blocked || traction.MissingGrip)
        {
            blockedTime += delta;
        }

        if (LastCrawlDistance > 0 && costPerDistance > 0)
            compounds.TakeCompound(Compound.ATP, LastCrawlDistance * costPerDistance, "MOVEMENT", true);
    }

    private float Sweep(MicrobeWorldSimulation simulation, Vector3 direction, float distance, out bool blocked)
    {
        // Sweep in short increments so a long step cannot skip over a gap in the shelf.
        float moved = 0;

        // Ignore the rounding remainder of an exact multiple of the sweep step. At large
        // coordinates it cannot change the anchor and would look like a collision.
        const float minimumStep = 0.00001f;
        while (distance > minimumStep)
        {
            float step = Math.Min(distance, 0.2f);
            var previous = anchor;
            if (!TryCrawlStep(simulation, direction * step))
                break;

            moved += previous.DistanceTo(anchor);
            distance -= step;
        }

        blocked = distance > minimumStep;
        return moved;
    }

    private bool TryCrawlStep(MicrobeWorldSimulation simulation, Vector3 step)
    {
        var terrain = simulation.MicrobeTerrainSystem;
        var next = anchor + step;
        if (support != Entity.Null)
        {
            // Walk around the particle at the original contact distance. FollowSupport also carries
            // this local offset with the moving particle on the next tick.
            var radial = new Vector3(offset.X, 0, offset.Z);
            if (radial.LengthSquared() < MathUtils.EPSILON)
                return false;

            next = anchor - radial + (radial + step.Slide(radial.Normalized())).Normalized() * radial.Length();
        }
        else if (onWall)
        {
            if (!terrain.Walls.TryFindSurface(anchor, reach, out _, out var normal))
                return false;

            next = anchor + step.Slide(normal);
            if (!terrain.Walls.TryFindSurface(next, reach, out _, out _))
                return false;
        }

        if (!TryGetBedDepth(patch!.BiomeType, next, out var depth, terrain.Walls.Pool))
            return false;

        float radius = owner.Get<CellProperties>().GetContactRadius();
        if (terrain.HasWalls && terrain.Walls.Overlaps(next, radius))
            return false;

        var displacement = next - anchor;
        if (displacement.LengthSquared() < MathUtils.EPSILON * MathUtils.EPSILON)
            return false;

        // Moving the anchor bypasses normal velocity integration. Stop at other solid surfaces.
        int count = simulation.PhysicalWorld.CastRayGetAllHits(anchor,
            displacement + displacement.Normalized() * radius, hits);
        for (int i = 0; i < count; ++i)
        {
            if (hits[i].BodyEntity != support && IsSurface(hits[i].BodyEntity))
                return false;
        }

        if (support != Entity.Null)
        {
            offset += displacement;
        }
        else if (!onWall)
        {
            BedDepth = depth;
        }

        anchor = next;
        return true;
    }

    private void SetProtection(bool value)
    {
        int level = value ? strength.Adhesion : 0;
        if (owner.IsAliveAndHas<Health>())
            owner.Get<Health>().EncrustationLevel = level;

        if (members == null)
            return;

        foreach (var member in members)
        {
            if (member != owner && member.IsAliveAndHas<Health>())
                member.Get<Health>().EncrustationLevel = level;
        }
    }
}
