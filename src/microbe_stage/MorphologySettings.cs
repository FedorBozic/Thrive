using System;
using SharedBase.Archive;

/// <summary>
///   Inherited bacterial dimensions. VolumeChange is the percentage change in volume
///   from the ancestral sphere. Elongation selects a longitudinal or transverse rod at fixed volume.
///   The equivalent capsule approximates volume and envelope area even for tapered and bent cells.
/// </summary>
public readonly record struct MorphologySettings(int Elongation, int Taper, int Curvature, int VolumeChange = 0,
    int GrowthChange = 0, int TransportChange = 0, int OrganicShare = 0, int HydrolaseShare = 0)
{
    // Percentage points relative to ancestral expression. Older genomes have zero changes.
    public int GrowthShare => 25 + Math.Clamp(GrowthChange, -15, 15);
    public int TransportShare => 20 + Math.Clamp(TransportChange, -15, 15);
    public int MetabolismShare => 100 - GrowthShare - TransportShare - OrganicShare - HydrolaseShare;
    public float GrowthFactor => MathF.Sqrt(GrowthShare / 25.0f);
    public MorphologySettings Geometry => this with
    {
        GrowthChange = 0,
        TransportChange = 0,
        OrganicShare = 0,
        HydrolaseShare = 0,
    };

    // Hydrolysis needs a way to import the products. Keep at least one metabolic increment.
    public int HydrolaseLimit => OrganicShare > 0 ?
        Math.Min(10, 95 - GrowthShare - TransportShare - OrganicShare) : 0;

    public bool IsRound => Elongation == 0 && Taper == 0 && Curvature == 0;
    public float RelativeVolume => (100 + Math.Clamp(VolumeChange, -65, 700)) / 100.0f;
    public float Scale => MathF.Cbrt(RelativeVolume);
    public float Radius => Constants.MEMBRANE_ROOM_FOR_ORGANELLES * Scale;
    public float AspectRatio => 1 + Math.Abs((float)Elongation) * (0.02f + Math.Abs((float)Elongation) * 0.0004f);
    public float HalfWidth => Radius / MathF.Cbrt(1 + 1.5f * (AspectRatio - 1));
    public float HalfLength => HalfWidth * AspectRatio;
    public float ProjectedArea => HalfWidth * HalfWidth * (MathF.PI + 4 * (AspectRatio - 1));

    // Physical dimensions use stage units. The membrane mesh is scaled by its parent node.
    public float Volume => 4 * MathF.PI / 3 * MathF.Pow(Constants.MEMBRANE_ROOM_FOR_ORGANELLES *
        Constants.BACTERIA_CELL_SCALE, 3) * RelativeVolume;

    public float SurfaceArea => 4 * MathF.PI * HalfWidth * HalfLength *
        Constants.BACTERIA_CELL_SCALE * Constants.BACTERIA_CELL_SCALE;

    public static MorphologySettings Read(ISArchiveReader reader, bool hasSize, bool hasAllocation = false,
        bool hasOrganicTransport = false, bool hasHydrolases = false)
    {
        return new MorphologySettings(Math.Clamp(reader.ReadInt32(), -100, 100),
            Math.Clamp(reader.ReadInt32(), 0, 100), Math.Clamp(reader.ReadInt32(), -100, 100),
            hasSize ? Math.Clamp(reader.ReadInt32(), -65, 700) : 0,
            hasAllocation ? Math.Clamp(reader.ReadInt32(), -15, 15) : 0,
            hasAllocation ? Math.Clamp(reader.ReadInt32(), -15, 15) : 0,
            hasOrganicTransport ? Math.Clamp(reader.ReadInt32(), 0, 15) : 0,
            hasHydrolases ? reader.ReadInt32() : 0).LimitHydrolases();
    }

    public MorphologySettings LimitHydrolases()
    {
        return this with { HydrolaseShare = Math.Clamp(HydrolaseShare, 0, HydrolaseLimit) };
    }

    /// <summary>
    ///   Charge for the net change from the parent, with equal costs for doubling and halving volume.
    /// </summary>
    public double MutationCostTo(MorphologySettings target)
    {
        double sizeCost = 15 * Math.Abs(Math.Log2(target.RelativeVolume / (double)RelativeVolume));
        double allocationCost = 0.5 * (Math.Abs(GrowthShare - target.GrowthShare) +
            Math.Abs(TransportShare - target.TransportShare));
        double organicCost = Math.Abs(OrganicShare - target.OrganicShare);
        if (OrganicShare == 0 && target.OrganicShare > 0)
            organicCost += 20;

        organicCost += Math.Abs(HydrolaseShare - target.HydrolaseShare);
        if (HydrolaseShare == 0 && target.HydrolaseShare > 0)
            organicCost += 20;

        return sizeCost + allocationCost + organicCost + 0.2 * (Math.Abs(Elongation - target.Elongation) +
            Math.Abs(Taper - target.Taper) + Math.Abs(Curvature - target.Curvature));
    }

    public void Write(ISArchiveWriter writer)
    {
        writer.Write(Elongation);
        writer.Write(Taper);
        writer.Write(Curvature);
        writer.Write(VolumeChange);
        writer.Write(GrowthChange);
        writer.Write(TransportChange);
        writer.Write(OrganicShare);
        writer.Write(HydrolaseShare);
    }
}
