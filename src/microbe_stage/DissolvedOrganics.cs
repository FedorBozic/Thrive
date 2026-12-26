using System;
using System.Collections.Generic;
using AutoEvo;
using Godot;
using SharedBase.Archive;
using Xoshiro.PRNG32;

/// <summary>
///   Projects the accessible part of the patch DOM inventory into representative water samples.
///   The live stage and Auto-Evo describe the same food at different scales. Only local cloud
///   densities are debited here. The patch ledger belongs exclusively to Auto-Evo.
/// </summary>
internal sealed class DissolvedOrganics
{
    // Bridge from biomass to cloud density integrated over area, independent of grid resolution.
    // A 42 x 42 sample at 120 DOM starts with 60 accessible units. Concentrating them into
    // about a quarter of that area puts a cell near half saturation (240 density).
    private const float DensityAreaPerUnit = 1600;
    private const int Spacing = OrganicGraveyards.Spacing;

    private readonly HashSet<Vector2I> released = new();
    private readonly List<Pulse> pending = new();

    private CompoundCloudPlane? plane;
    private int channel;
    private long siteSeed;
    private long sampleSeed;
    private OrganicReservoir.Stock stock;
    private bool vents;
    private Vector2I? center;

    public void Bind(List<CompoundCloudPlane> clouds)
    {
        plane = clouds.Find(c => c.HandlesCompound(Compound.DissolvedOrganicMatter));
        if (plane != null)
            channel = Array.IndexOf(plane.Compounds, Compound.DissolvedOrganicMatter);
    }

    public void SetPatch(Patch patch, int generation)
    {
        siteSeed = WorldSeed.Derive(patch.DynamicDataSeed, WorldSeed.Domain.OrganicGraveyards, patch.ID);
        stock = patch.CurrentSnapshot.OrganicMatter;
        vents = patch.BiomeType == BiomeType.Vents;
        var next = WorldSeed.Derive(siteSeed, WorldSeed.Domain.DissolvedOrganics, generation);
        if (next == sampleSeed)
            return;

        sampleSeed = next;
        center = null;
        released.Clear();
        pending.Clear();

        // A new generation in the same patch retains ordinary clouds. Replacing the organic
        // sample must not stack the old generation's leftovers on top of its new inventory.
        if (plane != null)
        {
            foreach (ref var density in plane.Density.AsSpan())
                density[channel] = 0;
        }
    }

    public void CancelPulses()
    {
        pending.Clear();
    }

    public void Update(CompoundCloudSystem clouds, Vector3 player, VentWalls walls, float delta)
    {
        if (stock.Dissolved <= 0 || plane == null)
            return;

        for (int i = pending.Count - 1; i >= 0; --i)
        {
            var pulse = pending[i];
            pulse.Delay -= delta;
            if (pulse.Delay > 0)
            {
                pending[i] = pulse;
                continue;
            }

            pending.RemoveAt(i);

            // Cloud coordinates wrap internally. Don't release an abandoned pulse across the map.
            var offset = pulse.Position - player;
            if (Math.Abs(offset.X) < 190 && Math.Abs(offset.Z) < 190)
                Spread(clouds, pulse.Position, pulse.Units, 4, pulse.Angle, walls);
        }

        var next = (Vector2I)(new Vector2(player.X, player.Z) / Spacing).Floor();
        if (next == center)
            return;

        center = next;
        for (int z = -3; z <= 3; ++z)
        {
            for (int x = -3; x <= 3; ++x)
            {
                var tile = next + new Vector2I(x, z);
                if (released.Add(tile))
                    Release(clouds, tile, walls);
            }
        }
    }

    /// <summary>
    ///   Concurrent feeders share one finite local supply. Recalculate saturation on contention.
    ///   Only pay out net ATP for substrate successfully withdrawn.
    /// </summary>
    public float Consume(Vector3 position, int expression, double exposure, float processing, float freeATP,
        float delta, double affinity = 1)
    {
        var cloud = plane;
        if (cloud == null || freeATP <= 0 || processing <= 0 || expression <= 0 ||
            !cloud.ContainsPosition(position, out int x, out int y))
        {
            return 0;
        }

        float perUnit = DensityAreaPerUnit / (cloud.CloudResolution * cloud.CloudResolution);
        float yield = (float)DissolvedOrganicPressure.NetYield / perUnit;
        while (true)
        {
            float density = cloud.Density[x + y * cloud.PlaneSize][channel];
            if (density <= 0)
                return 0;

            double rate = DissolvedOrganicPressure.Uptake(density * 0.5 * affinity, expression, exposure, processing);
            float demand = Math.Min(freeATP, (float)rate * delta);
            if (demand <= 0)
                return 0;

            float fraction = Math.Min(1, demand / (yield * density));
            if (density - density * fraction >= density)
                return 0;

            if (cloud.TakeCompoundInterlocked(channel, x, y, fraction, density, out float taken))
                return Math.Min(taken * yield, freeATP);
        }
    }

    public void Write(ISArchiveWriter writer)
    {
        writer.Write(sampleSeed);
        writer.Write(released.Count);
        foreach (var tile in released)
            writer.Write(tile);

        writer.Write(pending.Count);
        foreach (var pulse in pending)
        {
            writer.Write(pulse.Position);
            writer.Write(pulse.Units);
            writer.Write(pulse.Angle);
            writer.Write(pulse.Delay);
        }
    }

    public void Read(ISArchiveReader reader)
    {
        sampleSeed = reader.ReadInt64();
        center = null;
        released.Clear();
        pending.Clear();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; ++i)
            released.Add(reader.ReadVector2I());

        count = reader.ReadInt32();
        for (int i = 0; i < count; ++i)
            pending.Add(new Pulse(reader.ReadVector3(), reader.ReadFloat(), reader.ReadFloat(), reader.ReadFloat()));
    }

    private void Release(CompoundCloudSystem clouds, Vector2I tile, VentWalls walls)
    {
        var random = new XoShiRo128starstar(WorldSeed.Derive(sampleSeed, WorldSeed.Domain.DissolvedOrganics,
            ((long)tile.X << 32) | (uint)tile.Y));
        var site = OrganicGraveyards.Sample(siteSeed, tile, stock.Particulate,
            vents || walls.Pool.HasValue ? walls : null);
        float units = (float)(stock.Dissolved * DissolvedOrganicPressure.AccessibleFraction);

        // Concentrate a share of existing solutes around a deposit. POM supplies no carbon here.
        // Open water still has irregular pockets of dissolved substrate without any visible particles.
        var origin = new Vector3(tile.X, 0, tile.Y) * Spacing;
        var focus = site?.Position ?? origin + new Vector3(random.NextSingle(), 0, random.NextSingle()) * Spacing;
        float angle = random.NextSingle() * MathF.Tau;
        float localized = site.HasValue ? 0.68f : 0.32f;
        Spread(clouds, focus, units * localized * 0.65f, site.HasValue ? 4 : 7, angle, walls);
        pending.Add(new Pulse(focus, units * localized * 0.35f, angle + 1, 9 + random.NextSingle() * 25));

        for (int i = 0; i < 3; ++i)
        {
            var offset = new Vector3(random.NextSingle(), 0, random.NextSingle()) * Spacing;
            Spread(clouds, origin + offset, units * (1 - localized) / 3, 12, random.NextSingle() * MathF.Tau, walls);
        }
    }

    private void Spread(CompoundCloudSystem clouds, Vector3 position, float units, float radius, float angle,
        VentWalls walls)
    {
        // A pulse falling on a ridge enters at the nearest bank. Keep the full dose in accessible water.
        bool pool = walls.Pool.HasValue;
        if (pool && walls.IsSolid(position) && walls.TryFindSurface(position, 64, out var edge, out var normal))
            position = edge + normal;

        // Equal-mass spiral sampling gives a dense centre and feathered, anisotropic margins.
        // The ordinary cloud solver handles all subsequent diffusion and transport.
        const int samples = 96;
        float density = units * DensityAreaPerUnit / (samples * clouds.Resolution * clouds.Resolution);
        var axis = new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));
        var lateral = axis.Cross(Vector3.Up);
        for (int i = 0; i < samples; ++i)
        {
            float distance = radius * i / samples;
            var (sin, cos) = MathF.SinCos(i * 2.3999632f);
            var point = position + (axis * cos + lateral * (0.58f * sin)) * distance;
            if ((!vents && !pool) || !walls.IsSolid(point))
            {
                clouds.AddCloud(Compound.DissolvedOrganicMatter, density, point);
            }
            else if (pool)
            {
                clouds.AddCloud(Compound.DissolvedOrganicMatter, density, position);
            }
        }
    }

    private record struct Pulse(Vector3 Position, float Units, float Angle, float Delay);
}
