using System;
using ThriveScriptsShared;

/// <summary>
///   Bacterial pool limits at the ancestral size. A dissolved pool fills first. The remainder is reversibly
///   sequestered as carbohydrate, assimilated nitrogen or polyphosphate. The bag keeps one conserved amount
///   so that drawing on a reserve, division and colony exchange cannot double count material.
/// </summary>
public sealed class BacterialStorageProfile
{
    private float capacityPerVolume;

    public double DissolvedMillimolar { get; init; }

    public double ReserveAttomoles { get; init; }

    /// <summary>
    ///   Short-lived substrate at the cell surface in processing units per ancestral area.
    /// </summary>
    public float SurfaceBuffer { get; init; }

    /// <summary>
    ///   Secretion or light charges in gameplay units per ancestral volume.
    /// </summary>
    public float ProductCapacity { get; init; }

    public void Check(string name, CompoundCalibration calibration)
    {
        bool valid = calibration.Quantity switch
        {
            CompoundQuantity.Dissolved => DissolvedMillimolar > 0 && ReserveAttomoles == 0 &&
                SurfaceBuffer == 0 && ProductCapacity == 0,
            CompoundQuantity.Reserve or CompoundQuantity.GrowthQuota => DissolvedMillimolar > 0 &&
                ReserveAttomoles > 0 && SurfaceBuffer == 0 && ProductCapacity == 0,
            CompoundQuantity.Substrate => SurfaceBuffer > 0 && ProductCapacity == 0 &&
                DissolvedMillimolar == 0 && ReserveAttomoles == 0,
            CompoundQuantity.Charge or CompoundQuantity.Polymer => ProductCapacity > 0 && SurfaceBuffer == 0 &&
                DissolvedMillimolar == 0 && ReserveAttomoles == 0,
            _ => false,
        };

        if (!valid || !float.IsFinite(SurfaceBuffer))
            throw new InvalidRegistryDataException(name, nameof(BacterialStorageProfile), "Invalid storage pool");

        double free = DissolvedMillimolar * BacterialGeometry.AncestralVolumeFemtoliters *
            BacterialGeometry.WaterFraction;
        capacityPerVolume = free > 0 ? (float)calibration.FromAttomoles(free + ReserveAttomoles) : ProductCapacity;

        if (!float.IsFinite(capacityPerVolume) || (SurfaceBuffer == 0 && capacityPerVolume <= 0))
            throw new InvalidRegistryDataException(name, nameof(BacterialStorageProfile), "Invalid capacity");
    }

    public float Capacity(BacterialGeometry geometry, float storageFactor)
    {
        // The cytoplasmic crowding penalty does not consume external binding sites.
        return SurfaceBuffer > 0 ? SurfaceBuffer * geometry.Area : capacityPerVolume * geometry.Volume * storageFactor;
    }

    public double DissolvedCapacityAttomoles(BacterialGeometry geometry, float storageFactor)
    {
        return DissolvedMillimolar * geometry.WaterFemtoliters * storageFactor;
    }
}
