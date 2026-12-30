using System;
using System.Collections.Generic;
using Godot;
using Systems;

/// <summary>
///   A representative sample of patch detritus, reconstructed from the saved patch seed and stocks.
///   Show depletion from the live sample without letting camera streaming change the food supply.
/// </summary>
internal sealed partial class OrganicGraveyards : Node3D
{
    private const int Spacing = ParticulateOrganics.Spacing;

    private readonly Dictionary<Vector2I, Tile> visible = new();
    private readonly OrganicFloc floc = new();
    private readonly StringName flowParameter = new("flow");
    private readonly StringName[] fractions = [new("parts0"), new("parts1"), new("parts2"), new("parts3")];

    private ParticulateOrganics particles;
    private ParticleDigestion? digestion;
    private int revision;
    private bool vents;
    private bool wireframeModeLocked;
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

    public void SetPatch(Patch patch, bool lockWireframeMode = false, ParticleDigestion? consumption = null)
    {
        Clear();
        digestion = consumption;

        // A cloud sample already displays its full inventory on the compound plane.
        particles = consumption?.Cloud != null ? default : ParticulateOrganics.For(patch);
        vents = patch.BiomeType == BiomeType.Vents;
        wireframeModeLocked = lockWireframeMode;
        if (particles.Concentration <= 0)
            return;

        floc.SetSources(patch);
    }

    public void Update(Vector3 camera, FluidCurrentsSystem currents, VentWalls walls, bool perception, double delta)
    {
        if (particles.Concentration <= 0)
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

        bool streamed = next != center || range != radius;
        if (streamed)
        {
            center = next;
            range = radius;
            Stream(next, vents || walls.Pool.HasValue ? walls : null);
        }

        bool refresh = digestion != null && (streamed || revision != digestion.Revision);
        revision = digestion?.Revision ?? 0;
        foreach (var (key, tile) in visible)
        {
            if (tile.Aggregate != null)
            {
                UpdateFlow(tile.Aggregate, currents);
                if (refresh)
                    UpdateFractions(tile.Aggregate, key, 0, ParticulateOrganics.MaxLobes);
            }

            if (tile.Fragments != null)
            {
                UpdateFlow(tile.Fragments, currents);
                if (refresh)
                {
                    UpdateFractions(tile.Fragments, key, ParticulateOrganics.MaxLobes,
                        ParticulateOrganics.MaxFragments);
                }
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            flowParameter.Dispose();
            foreach (var name in fractions)
                name.Dispose();
        }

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

                // The simulation owns the snow parcel even after it has dissolved or been engulfed.
                var portion = particles.Sample(tile, walls);
                var aggregate = portion.Site is { IsSnow: false } deposit ?
                    AddBatch(floc.Build(deposit, coarse, distant), deposit.Position) : null;

                // Independent of aggregate occupancy. A tile can contain only drifting scraps.
                var origin = new Vector3(tile.X + 0.5f, 0, tile.Y + 0.5f) * Spacing;
                var fragments = floc.BuildFragments(particles.FragmentKey(tile), origin, portion.Fragments, vents,
                    depthLayers, distant, wireframeModeLocked, walls?.Pool);
                visible.Add(tile, new Tile(aggregate, fragments == null ? null : AddBatch(fragments, origin)));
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

    private void UpdateFractions(MultiMeshInstance3D node, Vector2I tile, int offset, int count)
    {
        for (int i = 0; i < count; i += 4)
        {
            var amounts = Vector4.One;
            for (int j = 0; j < 4 && i + j < count; ++j)
                amounts[j] = (float)digestion!.Fraction(tile, offset + i + j);

            if (amounts != Vector4.One)
                node.SetInstanceShaderParameter(fractions[i / 4], amounts);
        }
    }

    private void UpdateFlow(MultiMeshInstance3D node, FluidCurrentsSystem currents)
    {
        var p = node.Position;
        node.SetInstanceShaderParameter(flowParameter, currents.VelocityAt(new Vector2(p.X, p.Z)));
    }

    private readonly record struct Tile(MultiMeshInstance3D? Aggregate, MultiMeshInstance3D? Fragments)
    {
        public void Remove()
        {
            Aggregate?.DetachAndQueueFree();
            Fragments?.DetachAndQueueFree();
        }
    }
}
