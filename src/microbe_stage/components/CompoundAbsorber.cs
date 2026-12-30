namespace Components;

using System.Collections.Generic;
using Godot;
using SharedBase.Archive;

/// <summary>
///   Entity that can absorb compounds from <see cref="CompoundCloudSystem"/>. Requires <see cref="WorldPosition"/>
///   and <see cref="CompoundStorage"/> components as well.
/// </summary>
public struct CompoundAbsorber : IArchivableComponent
{
    public const ushort SERIALIZATION_VERSION = 1;

    /// <summary>
    ///   If not null, then this tracks the total absorbed compounds
    /// </summary>
    public Dictionary<Compound, float>? TotalAbsorbedCompounds;

    /// <summary>
    ///   How big the radius for absorption is
    /// </summary>
    public float AbsorbRadius;

    // Rebuilt with the membrane after loading.
    public BacterialHydrodynamics? Hydrodynamics;

    // Refreshed by absorption each tick. The viscous spill shelters a feeding cell from currents.
    public bool InCorpseCloud;

    // Captured during absorption, consumed by ProcessSystem in the same tick. Attached cells
    // can have their world position updated concurrently with metabolism.
    public Vector3? OrganicSamplePosition;

    // Transient soluble import from the last tick, in biomass units per second. Excludes private hydrolysate.
    public float DissolvedUptakeRate;

    // Private hydrolysate already imported this tick, in biomass units. Shares the DOM transport limit.
    public double ParticleImport;

    // Transient contact in the cell's moving frame. Diffuse background uptake has no contact point.
    public Vector2? ParticleContact;

    // Local dissolved H₂ is an ambient substrate, never a second pickup in the bag.
    public float? LocalHydrogen;

    /// <summary>
    ///   How fast this can absorb things. If 0 then the absorption speed is not limited. (this is unimplemented)
    /// </summary>
    public float AbsorbSpeed;

    /// <summary>
    ///   A multiplier on the rate at which this entity can consume clouds and absorb compounds from them
    /// </summary>
    public float AbsorptionRate;

    /// <summary>
    ///   When true, then the <see cref="CompoundBag"/> that we put things in must have useful compounds set and
    ///   only those will be absorbed
    /// </summary>
    public bool OnlyAbsorbUseful;

    public ushort CurrentArchiveVersion => SERIALIZATION_VERSION;
    public ThriveArchiveObjectType ArchiveObjectType => ThriveArchiveObjectType.ComponentCompoundAbsorber;

    public void WriteToArchive(ISArchiveWriter writer)
    {
        if (TotalAbsorbedCompounds != null)
        {
            writer.WriteObject(TotalAbsorbedCompounds);
        }
        else
        {
            writer.WriteNullObject();
        }

        writer.Write(AbsorbRadius);
        writer.Write(AbsorbSpeed);
        writer.Write(AbsorptionRate);
        writer.Write(OnlyAbsorbUseful);
    }
}

public static class CompoundAbsorberHelpers
{
    public static CompoundAbsorber ReadFromArchive(ISArchiveReader reader, ushort version)
    {
        if (version is > CompoundAbsorber.SERIALIZATION_VERSION or <= 0)
            throw new InvalidArchiveVersionException(version, CompoundAbsorber.SERIALIZATION_VERSION);

        return new CompoundAbsorber
        {
            TotalAbsorbedCompounds = reader.ReadObject<Dictionary<Compound, float>>(),
            AbsorbRadius = reader.ReadFloat(),
            AbsorbSpeed = reader.ReadFloat(),
            AbsorptionRate = reader.ReadFloat(),
            OnlyAbsorbUseful = reader.ReadBool(),
        };
    }
}
