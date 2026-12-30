using System;
using System.Collections.Generic;
using Arch.Core;
using Arch.Core.Extensions;
using AutoEvo;
using Components;
using Godot;
using SharedBase.Archive;
using Xoshiro.PRNG32;

/// <summary>
///   Local hydrolysis runs once per cell before parallel absorption, venting and engulfment.
///   Snow lives in the chunk's bag and suspended particles in the cloud grid. Older samples
///   keep their stationary flocs with a saved fraction per touched portion.
/// </summary>
internal sealed class ParticleDigestion
{
    private const double Private = ParticulateOrganicPressure.PrivateFraction;

    private static readonly QueryDescription Feeders = new QueryDescription()
        .WithAll<CompoundAbsorber, CompoundStorage, MicrobeSpeciesMember, WorldPosition, Health, BioProcesses>();

    private readonly Dictionary<(Vector2I Tile, int Part), double> remaining = new();
    private readonly Dictionary<Vector2I, int> heads = new();
    private readonly List<Particle> particles = new();
    private readonly List<(Vector3 Position, double Biomass)> releases = new();
    private float largestRadius;

    public int Revision { get; private set; }

    public ParticulateCloud? Cloud { get; set; }

    public double Fraction(Vector2I tile, int part)
    {
        return remaining.GetValueOrDefault((tile, part), 1);
    }

    public void Clear()
    {
        remaining.Clear();
        releases.Clear();
        BeginSample();
        ++Revision;
    }

    public void BeginSample()
    {
        heads.Clear();
        particles.Clear();
        largestRadius = 0;
    }

    public void AddTile(ParticulateOrganics field, Vector2I tile, ParticulateOrganics.Portion portion, VentWalls? walls,
        double fraction = 1)
    {
        if (portion.Site is { IsSnow: false } site)
        {
            Span<ParticulateOrganics.Lobe> lobes = stackalloc ParticulateOrganics.Lobe[ParticulateOrganics.MaxLobes];
            int count = ParticulateOrganics.Lobes(site, lobes, out _);
            double area = 0;
            for (int i = 0; i < count; ++i)
                area += lobes[i].Radius * lobes[i].Radius;

            for (int i = 0; i < count; ++i)
            {
                var lobe = lobes[i];
                var position = site.Position + lobe.Offset;
                position.Y = 0;
                double mass = site.Biomass * fraction * (lobe.Radius * lobe.Radius) / area;
                if (Cloud != null)
                {
                    Cloud.Seed(position, lobe.Radius, mass, walls, site.Position);
                }
                else
                {
                    Add(tile, i, position, lobe.Radius, mass);
                }
            }
        }

        if (portion.Fragments == 0)
            return;

        var origin = new Vector3(tile.X + 0.5f, 0, tile.Y + 0.5f) * ParticulateOrganics.Spacing;
        var random = new XoShiRo128starstar(field.FragmentKey(tile));
        for (int i = 0; i < portion.Fragments; ++i)
        {
            var fragment = ParticulateOrganics.NextFragment(random);
            var position = origin + fragment.Offset;
            if (walls?.IsSolid(position) == true)
                continue;

            double mass = portion.FragmentBiomass * fraction / portion.Fragments;
            if (Cloud != null)
            {
                Cloud.Seed(position, fragment.Radius, mass, walls, position);
            }
            else
            {
                Add(tile, ParticulateOrganics.MaxLobes + i, position, fragment.Radius, mass);
            }
        }
    }

    public void Feed(Arch.Core.World world, CompoundCloudSystem clouds, float delta)
    {
        var tick = new Tick(this, clouds, delta);
        world.InlineEntityQuery<Tick, CompoundAbsorber, CompoundStorage>(Feeders, ref tick);
    }

    // Wait until all cells have finished this tick's soluble imports before sharing the products.
    public void Release(CompoundCloudSystem clouds)
    {
        double perDensity = DissolvedOrganics.ConcentrationPerDensity * clouds.Resolution * clouds.Resolution *
            MicrobeSpawner.MicrolitresPerArea;
        foreach (var (position, biomass) in releases)
            clouds.AddCloud(Compound.DissolvedOrganicMatter, (float)(biomass / perDensity), position);

        releases.Clear();
    }

    public void Write(ISArchiveWriter writer)
    {
        writer.Write(remaining.Count);
        foreach (var ((tile, part), fraction) in remaining)
        {
            writer.Write(tile);
            writer.Write(part);
            writer.Write(fraction);
        }
    }

    public void Read(ISArchiveReader reader)
    {
        int count = reader.ReadInt32();
        for (int i = 0; i < count; ++i)
            remaining.Add((reader.ReadVector2I(), reader.ReadInt32()), reader.ReadDouble());
    }

    private static bool Swallowed(Entity entity)
    {
        return entity.Has<Engulfable>() && entity.Get<Engulfable>().PhagocytosisStep != PhagocytosisPhase.None;
    }

    private static Entity TouchingSnow(Entity cell)
    {
        // Attached cells share their leader's Jolt body. Only the membrane that made contact feeds.
        var owner = cell.Has<MicrobeColonyMember>() ? cell.Get<MicrobeColonyMember>().ColonyLeader : cell;
        if (!owner.IsAliveAndHas<CollisionManagement>() || !owner.Has<MicrobePhysicsExtraData>())
            return Entity.Null;

        int count = owner.Get<CollisionManagement>().GetActiveCollisions(out var contacts);
        ref var shapes = ref owner.Get<MicrobePhysicsExtraData>();
        for (int i = 0; i < count; ++i)
        {
            ref var contact = ref contacts![i];
            var chunk = contact.SecondEntity;
            if (!chunk.IsAliveAndHas<CompoundVenter>() ||
                chunk.Get<CompoundVenter>() is not { IsMarineSnow: true, VentingPrevented: false } ||
                Swallowed(chunk) || shapes.IsSubShapePilus(contact.FirstSubShapeData))
            {
                continue;
            }

            if (owner.Has<MicrobeColony>() && (!owner.Get<MicrobeColony>()
                    .GetMicrobeFromSubShape(ref shapes, contact.FirstSubShapeData, out var member) || member != cell))
            {
                continue;
            }

            if (chunk.Get<CompoundStorage>().Compounds.GetCompoundAmount(Compound.Glucose) > 0)
                return chunk;
        }

        return Entity.Null;
    }

    private static void DigestSnow(Entity snow, double fraction)
    {
        // Remove the same proportion of the *remaining* recipe, including after ordinary venting.
        // Only carbon is imported. No extra nitrogen or phosphorus award accompanies hydrolysis.
        var bag = snow.Get<CompoundStorage>().Compounds;
        foreach (var (compound, amount) in bag.Compounds)
            bag.TakeCompound(compound, (float)(amount * fraction));

        if (snow.Has<MicrobeShaderParameters>())
        {
            ref var shader = ref snow.Get<MicrobeShaderParameters>();
            shader.DissolveValue += (1 - shader.DissolveValue) * (float)fraction;
            shader.ParametersApplied = false;
        }
    }

    // Bin by the actual centre. A branch can cross the boundary of its owning tile.
    private void Add(Vector2I tile, int part, Vector3 position, float radius, double biomass)
    {
        var bin = (Vector2I)(new Vector2(position.X, position.Z) / ParticulateOrganics.Spacing).Floor();
        int previous = heads.GetValueOrDefault(bin, -1);
        heads[bin] = particles.Count;
        particles.Add(new Particle(tile, part, position, radius, biomass, previous));
        largestRadius = Math.Max(largestRadius, radius);
    }

    private double Digest(Entity cell, CompoundCloudSystem clouds, CompoundBag bag, double capacity,
        out Vector2? contact)
    {
        contact = null;
        double conversion = DissolvedOrganics.GlucosePerUnit;
        double limit = Math.Min(capacity, bag.GetFreeSpaceForCompound(Compound.Glucose) / conversion);
        if (limit <= 0)
            return 0;

        var snow = TouchingSnow(cell);
        Particle particle = default;
        DissolvedOrganics.Sample? water = null;
        double diffuse = 0;
        int pixel = -1;
        float after = 0;
        Vector3 position;
        double available;
        if (snow != Entity.Null)
        {
            position = snow.Get<WorldPosition>().Position;
            available = snow.Get<CompoundStorage>().Compounds.GetCompoundAmount(Compound.Glucose) / conversion;
        }
        else if (Cloud != null)
        {
            available = Cloud.Contact(cell, limit / Private, out position, out pixel, out after);
            var center = cell.Get<WorldPosition>().Position;
            water = clouds.Organics.WaterAt(center);
            if (water is { Particulate: > 0 })
            {
                // Suspended fines still need hydrolases. Give actual contacts priority and
                // use only the remaining capacity for the dilute material around this cell.
                double concentration = water.Particulate / DissolvedOrganics.SampleVolume;
                diffuse = Math.Min(water.Particulate, Math.Max(0, limit / Private - available) *
                    DissolvedOrganics.Saturation(concentration));
                if (pixel < 0)
                    position = center;

                available += diffuse;
            }

            if (available <= 0)
                return 0;
        }
        else
        {
            if (!FindParticle(cell, out particle))
                return 0;

            position = particle.Position;
            available = particle.Biomass * Fraction(particle.Tile, particle.Part);
        }

        if (!clouds.ContainsPoint(position))
            return 0;

        double gross = Math.Min(available, limit / Private);
        float glucose = (float)(gross * Private * conversion);
        float stored = bag.GetCompoundAmount(Compound.Glucose);
        if (stored + glucose == stored ||
            bag.AddCompound(Compound.Glucose, glucose, false, "PARTICULATE_ORGANIC_MATTER") <= 0)
        {
            return 0;
        }

        if (snow != Entity.Null)
        {
            DigestSnow(snow, gross / available);
        }
        else if (Cloud != null)
        {
            if (pixel >= 0)
                Cloud.Commit(pixel, after);

            if (water != null)
                water.Particulate -= diffuse;
        }
        else
        {
            remaining[(particle.Tile, particle.Part)] = (available - gross) / particle.Biomass;
            ++Revision;
        }

        releases.Add((position, gross * (1 - Private)));
        if (available > diffuse)
        {
            ref readonly var pose = ref cell.Get<WorldPosition>();
            var scale = cell.Has<CellProperties>() ? cell.Get<CellProperties>().GetVisualScale() :
                Vector3.One * Constants.BACTERIA_CELL_SCALE;
            var local = (pose.Rotation.Inverse() * (position - pose.Position)) / scale;
            contact = new Vector2(local.X, local.Z);
        }

        return gross * Private;
    }

    private bool FindParticle(Entity cell, out Particle result)
    {
        result = default;
        if (particles.Count == 0)
            return false;

        ref var pose = ref cell.Get<WorldPosition>();
        float radius = cell.Has<CellProperties>() ? cell.Get<CellProperties>().GetContactRadius() :
            cell.Get<MicrobeSpeciesMember>().Species.Morphology.Radius * Constants.BACTERIA_CELL_SCALE;
        var center = new Vector2(pose.Position.X, pose.Position.Z);
        var range = Vector2.One * (radius + largestRadius);
        var first = (Vector2I)((center - range) / ParticulateOrganics.Spacing).Floor();
        var last = (Vector2I)((center + range) / ParticulateOrganics.Spacing).Floor();
        float closest = float.PositiveInfinity;
        for (int z = first.Y; z <= last.Y; ++z)
        {
            for (int x = first.X; x <= last.X; ++x)
            {
                int index = heads.GetValueOrDefault(new Vector2I(x, z), -1);
                while (index >= 0)
                {
                    var particle = particles[index];
                    index = particle.Next;
                    var offset = particle.Position - pose.Position;
                    offset.Y = 0;
                    float distance = offset.LengthSquared();
                    float reach = particle.Radius + radius;
                    if (distance >= closest || distance > reach * reach || Fraction(particle.Tile, particle.Part) <= 0)
                        continue;

                    if (cell.Has<CellProperties>() && cell.Get<CellProperties>().CreatedMembrane is { } membrane &&
                        !membrane.Touches(pose.Rotation.Inverse() * offset, cell.Get<CellProperties>().GetVisualScale(),
                            particle.Radius))
                    {
                        continue;
                    }

                    result = particle;
                    closest = distance;
                }
            }
        }

        return result.Biomass > 0;
    }

    private readonly record struct Particle(Vector2I Tile, int Part, Vector3 Position, float Radius, double Biomass,
        int Next);

    private readonly struct Tick(ParticleDigestion digestion, CompoundCloudSystem clouds, float delta)
        : IForEachWithEntity<CompoundAbsorber, CompoundStorage>
    {
        public void Update(Entity entity, ref CompoundAbsorber absorber, ref CompoundStorage storage)
        {
            absorber.ParticleImport = 0;
            absorber.ParticleContact = null;
            var species = entity.Get<MicrobeSpeciesMember>().Species;
            var shape = species.Morphology;
            if (!species.IsBacteria || shape.HydrolaseShare <= 0 || shape.OrganicShare <= 0 ||
                absorber.AbsorbRadius <= 0 || absorber.AbsorbSpeed < 0 ||
                entity.Get<Health>() is not { Dead: false, CurrentHealth: > 0 } || Swallowed(entity))
            {
                return;
            }

            double exposure = DissolvedOrganics.Exposure(in entity, species, absorber.AbsorptionRate);
            double capacity = DissolvedOrganics.MaximumRate(shape.OrganicShare, exposure) *
                DissolvedOrganics.ExpressionFactor(shape.HydrolaseShare) * delta;
            absorber.ParticleImport = digestion.Digest(entity, clouds, storage.Compounds, capacity,
                out absorber.ParticleContact);
        }
    }
}
