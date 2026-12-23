using System;
using System.Collections.Generic;
using Godot;
using Systems;

/// <summary>
///   Fraction of hot fluid at swimming depth. Cells and the heat overlay sample the same
///   world-aligned grid. Rebuild from geology and currents without saving a second cloud inventory.
/// </summary>
internal sealed class VentHeatField
{
    public const int Size = 512;
    public const int Spacing = 2;

    internal const int Reach = 25;
    private const int Extent = (Reach + Spacing - 1) / Spacing;
    private const int Diameter = 2 * Extent + 1;
    private const int HalfExtent = Size * Spacing / 2;
    private readonly List<Source> sources = new();

    // Wall edges are static. Keep sampled paths only for the outlets still in range.
    private Dictionary<Vector2, sbyte[]> paths = new();
    private Dictionary<Vector2, sbyte[]> previousPaths = new();

    private Vector2I? center;
    private float elapsed;

    public byte[] Samples { get; } = new byte[Size * Size];
    public Vector2 Origin { get; private set; }
    public int Revision { get; private set; }

    public int OutletCount => sources.Count;

    public (Vector2I Tile, Vector2 Position, string Variant, float Seed) Outlet(int index)
    {
        // Match nearestVent in VentFlow. Rescale within each visual variant so that even
        // one remaining unassigned variant can be split across several habitats.
        var source = sources[index];
        float kind = source.Kind;
        var (variant, seed) = kind switch
        {
            < 0.35f => ("blackSmoker", kind / 0.35f),
            < 0.58f => ("whiteSmoker", (kind - 0.35f) / 0.23f),
            < 0.81f => ("diffuseVent", (kind - 0.58f) / 0.23f),
            _ => ("alkalineVent", (kind - 0.81f) / 0.19f),
        };
        return (source.Tile, source.Position, variant, seed);
    }

    public void Update(Vector3 player, VentWalls walls, FluidCurrentsSystem? currents, float delta)
    {
        // The 400-unit simulation radius fits with room for the full plume and a sector shift.
        var next = (Vector2I)(new Vector2(player.X, player.Z) / 64).Round() * 64;
        elapsed += delta;
        if (center != next)
        {
            center = next;
            Origin = next - Vector2I.One * HalfExtent;
            LocateSources(player, walls);
        }
        else if (elapsed < 0.25f)
        {
            return;
        }

        elapsed = 0;
        Array.Clear(Samples);
        foreach (var source in sources)
        {
            var flow = currents?.VelocityAt(source.Position).LimitLength() ?? Vector2.Zero;
            Deposit(source, flow, walls);
        }

        ++Revision;
    }

    public float Sample(Vector3 position)
    {
        var grid = (new Vector2(position.X, position.Z) - Origin) / Spacing;
        var cell = (Vector2I)grid.Floor();
        if (cell.X < 0 || cell.Y < 0 || cell.X >= Size - 1 || cell.Y >= Size - 1)
            return 0;

        var f = grid - cell;
        int i = cell.Y * Size + cell.X;
        float top = Mathf.Lerp(Samples[i], Samples[i + 1], f.X);
        float bottom = Mathf.Lerp(Samples[i + Size], Samples[i + Size + 1], f.X);
        return Mathf.Lerp(top, bottom, f.Y) / 255;
    }

    private void LocateSources(Vector3 player, VentWalls walls)
    {
        sources.Clear();
        (previousPaths, paths) = (paths, previousPaths);
        paths.Clear();
        var tile = (Vector2I)VentGeology.ChimneyGrid(player).Round();
        int range = (int)Math.Ceiling((HalfExtent + Reach + 25) * 1.4 / VentGeology.ChimneySpacing) + 2;
        for (int z = -range; z <= range; ++z)
        {
            for (int x = -range; x <= range; ++x)
            {
                var sourceTile = tile + new Vector2I(x, z);
                var point = VentGeology.Chimney(sourceTile, out var kind);
                var offset = new Vector2(point.X, point.Z) - Origin - Vector2.One * HalfExtent;
                if (Math.Max(Math.Abs(offset.X), Math.Abs(offset.Y)) > HalfExtent + Reach + 25)
                    continue;

                // Match the exposed outlet used by SulfideSources even in sulfide-free water.
                bool nearWall = walls.TryFindSurface(point, 25, out var edge, out var normal);
                if (VentGeology.IsSolid(point))
                {
                    if (!nearWall)
                        continue;

                    point = edge + normal * 3;
                    if (VentGeology.IsSolid(point))
                        continue;
                }

                // The thresholds and mean drift follow nearestVent and ventCurrent in VentFlow.
                float strength = kind < 0.35f ? 1 : kind < 0.58f ? 0.85f : kind < 0.81f ? 0.52f : 0.38f;
                float width = kind is >= 0.58f and < 0.81f ? 9 : 5;
                var drift = new Vector2(0.53f, -0.37f) + new Vector2(0.12f, 0.15f) * MathF.Sin(kind * 61);
                var position = new Vector2(point.X, point.Z);
                sbyte[]? mask = null;
                if (nearWall)
                {
                    if (!previousPaths.TryGetValue(position, out mask))
                        mask = new sbyte[Diameter * Diameter];

                    paths[position] = mask;
                }

                sources.Add(new Source(sourceTile, position, drift, width, strength, kind, mask));
            }
        }
    }

    private void Deposit(Source source, Vector2 current, VentWalls walls)
    {
        // A narrow hot head broadens and cools down-current. A steady discharge remains hot
        // when currents slacken. Overlapping samples cannot exceed the hotter source.
        var axis = (source.Drift + current * 0.45f).Normalized();
        var start = (source.Position - Origin) / Spacing;
        var middle = (Vector2I)start.Round();
        for (int y = Math.Max(0, middle.Y - Extent); y <= Math.Min(Size - 1, middle.Y + Extent); ++y)
        {
            float dy = (y - start.Y) * Spacing;
            for (int x = Math.Max(0, middle.X - Extent); x <= Math.Min(Size - 1, middle.X + Extent); ++x)
            {
                float dx = (x - start.X) * Spacing;
                float along = dx * axis.X + dy * axis.Y;
                if (along <= -source.Width || along >= 24)
                    continue;

                float width = source.Width + 0.28f * Math.Max(0, along);
                float cross = (dx * axis.Y - dy * axis.X) / width;
                float distance = along / (along < 0 ? source.Width : 24);
                float weight = 1 - distance * distance - cross * cross;
                if (weight <= 0)
                    continue;

                if (source.Paths != null)
                {
                    int row = y - middle.Y + Extent;
                    ref sbyte path = ref source.Paths[row * Diameter + x - middle.X + Extent];
                    if (path == 0)
                    {
                        var target = Origin + new Vector2(x, y) * Spacing;
                        path = walls.CrossesSurface(source.Position, target) ? (sbyte)-1 : (sbyte)1;
                    }

                    if (path < 0)
                        continue;
                }

                float heat = source.Strength * weight * weight / (1 + 0.06f * Math.Max(0, along));
                int index = y * Size + x;
                Samples[index] = Math.Max(Samples[index], (byte)MathF.Round(255 * heat));
            }
        }
    }

    private readonly record struct Source(Vector2I Tile, Vector2 Position, Vector2 Drift, float Width, float Strength,
        float Kind, sbyte[]? Paths);
}
