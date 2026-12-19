using System;
using System.Collections.Generic;
using AutoEvo;
using Godot;
using Systems;
using Xoshiro.PRNG32;

/// <summary>
///   A representative sample of patch detritus, reconstructed from the saved patch seed and stocks.
///   These deposits are scenery. They neither debit the reservoir nor create edible chunks or clouds.
/// </summary>
internal sealed partial class OrganicGraveyards : Node3D
{
    private const int Spacing = 42;

    private readonly Dictionary<Vector2I, Tile> visible = new();
    private readonly OrganicFloc floc = new();
    private readonly StringName flowParameter = new("flow");

    private long seed;
    private OrganicReservoir.Stock stock;
    private bool vents;
    private bool chemicalView;
    private bool coarse;
    private bool depthLayers;
    private bool distant;
    private Vector2I? center;
    private int range;
    private double elapsed;

    public ShaderMaterial Material { get; } = new()
    {
        Shader = GD.Load<Shader>("res://shaders/OrganicFloc.gdshader"),
        RenderPriority = -5,
    };

    public void SetPatch(Patch patch)
    {
        Clear();
        seed = WorldSeed.Derive(patch.DynamicDataSeed, WorldSeed.Domain.OrganicGraveyards, patch.ID);
        stock = patch.CurrentSnapshot.OrganicMatter;
        vents = patch.BiomeType == BiomeType.Vents;
        if (stock.Particulate <= 0)
            return;

        // Dissolved material alone never generates particles. Only stain the interstitial gel in chemical view.
        Material.SetShaderParameter("dissolved", (float)(stock.Dissolved / (stock.Dissolved + 120)));
        floc.SetSources(patch);
    }

    public void Update(Vector3 camera, FluidCurrentsSystem currents, VentWalls walls, bool perception, double delta)
    {
        if (stock.Particulate <= 0)
            return;

        if (chemicalView != perception)
        {
            chemicalView = perception;
            Material.SetShaderParameter("chemicalView", perception);
        }

        // Allow for tilt, wide displays, loose fragments and movement between samples.
        var next = (Vector2I)(new Vector2(camera.X, camera.Z) / Spacing).Floor();
        int radius = Math.Clamp((int)Math.Ceiling((camera.Y * 2.4f + 24) / Spacing), 2, 7);
        elapsed += delta;
        if (elapsed < 0.15 && next == center && radius == range)
            return;

        elapsed = 0;
        bool low = GraphicsPresets.GetPreset(Settings.Instance) is
            GraphicsPresets.Preset.Low or GraphicsPresets.Preset.VeryLow;
        bool depth = Settings.Instance.DisplayBackgroundParticles.Value;
        if (coarse != low || depthLayers != depth)
        {
            coarse = low;
            depthLayers = depth;
            Clear();
        }

        // Zoom changes only the mesh resolution. Don't regenerate all the debris at the threshold.
        bool simplified = low || camera.Y > 25;
        if (simplified != distant)
        {
            distant = simplified;
            foreach (var tile in visible.Values)
            {
                if (tile.Aggregate != null)
                    tile.Aggregate.Multimesh.Mesh = OrganicFloc.Geometry(distant);
                if (tile.Fragments != null)
                    tile.Fragments.Multimesh.Mesh = OrganicFloc.Geometry(distant);
            }
        }

        if (next != center || range != radius)
        {
            center = next;
            range = radius;
            Stream(next, vents ? walls : null);
        }

        foreach (var tile in visible.Values)
        {
            if (tile.Aggregate != null)
                UpdateFlow(tile.Aggregate, currents);
            if (tile.Fragments != null)
                UpdateFlow(tile.Fragments, currents);
        }
    }

    /// <summary>
    ///   One candidate per sample. Clumping is more frequent at high POM and the remainder stays dispersed.
    ///   Amounts are bounded shares of a representative sample, not a conversion to live compound units.
    ///   The stable key, occupancy and amount do not depend on camera, clock, draw order or detail level.
    /// </summary>
    internal static Deposit? Sample(long patchSeed, Vector2I tile, double particles, VentWalls? walls)
    {
        if (particles <= 0)
            return null;

        long key = WorldSeed.Derive(patchSeed, WorldSeed.Domain.OrganicGraveyards,
            ((long)tile.X << 32) | (uint)tile.Y);
        var random = new XoShiRo128starstar(key);
        if (random.NextDouble() >= particles / (particles + 65))
            return null;

        var offset = new Vector2(random.NextSingle(), random.NextSingle()) * 0.84f + Vector2.One * 0.08f;
        var p = ((Vector2)tile + offset) * Spacing;
        var position = new Vector3(p.X, 0, p.Y);
        var normal = Vector3.Zero;
        if (walls != null)
        {
            // Intercept loose flocs on the water side of an actual exposed contour. Keep deep rock empty.
            if (walls.TryFindSurface(position, 10, out var surface, out var outward))
            {
                position = surface + outward * 1.25f;
                normal = outward;

                // Retain more material in recesses shielded by a second face than on exposed ridges.
                var tangent = outward.Cross(Vector3.Up) * 5;
                if (!VentGeology.IsSolid(position + tangent) && !VentGeology.IsSolid(position - tangent))
                    particles *= 0.64;
            }

            if (VentGeology.IsSolid(position))
                return null;
        }

        double amount = particles * (0.12 + 0.78 * Math.Pow(random.NextDouble(), 1.5));
        return new Deposit(key, position, normal, amount);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            flowParameter.Dispose();

        base.Dispose(disposing);
    }

    private void Clear()
    {
        foreach (var tile in visible.Values)
            tile.Remove();

        visible.Clear();
        center = null;
    }

    private void Stream(Vector2I middle, VentWalls? walls)
    {
        foreach (var (tile, entry) in visible)
        {
            var distance = (tile - middle).Abs();
            if (distance.X <= range && distance.Y <= range)
                continue;

            entry.Remove();
            visible.Remove(tile);
        }

        for (int z = -range; z <= range; ++z)
        {
            for (int x = -range; x <= range; ++x)
            {
                var tile = middle + new Vector2I(x, z);
                if (visible.ContainsKey(tile))
                    continue;

                var site = Sample(seed, tile, stock.Particulate, walls);
                var aggregate = site is { } deposit ?
                    AddBatch(floc.Build(deposit, coarse, distant), deposit.Position) : null;

                // Independent of aggregate occupancy. A tile can contain only drifting scraps.
                var origin = new Vector3(tile.X + 0.5f, 0, tile.Y + 0.5f) * Spacing;
                long key = WorldSeed.Derive(seed, WorldSeed.Domain.OrganicFragments,
                    ((long)tile.X << 32) | (uint)tile.Y);
                var fragments = floc.BuildFragments(key, origin, Spacing, stock.Particulate, vents, depthLayers,
                    distant);
                visible.Add(tile, new Tile(site, aggregate, fragments == null ? null : AddBatch(fragments, origin)));
            }
        }
    }

    private MultiMeshInstance3D AddBatch(MultiMesh mesh, Vector3 position)
    {
        var node = new MultiMeshInstance3D
        {
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Multimesh = mesh,
            MaterialOverride = Material,
            Position = position,
            ExtraCullMargin = 10,
        };

        AddChild(node);
        return node;
    }

    private void UpdateFlow(MultiMeshInstance3D node, FluidCurrentsSystem currents)
    {
        var p = node.Position;
        node.SetInstanceShaderParameter(flowParameter, currents.VelocityAt(new Vector2(p.X, p.Z)));
    }

    internal readonly record struct Deposit(long Key, Vector3 Position, Vector3 Normal, double Particles);

    private readonly record struct Tile(Deposit? Site, MultiMeshInstance3D? Aggregate, MultiMeshInstance3D? Fragments)
    {
        public void Remove()
        {
            Aggregate?.DetachAndQueueFree();
            Fragments?.DetachAndQueueFree();
        }
    }
}
