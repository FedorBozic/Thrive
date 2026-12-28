using System;
using SharedBase.Archive;
using ThriveScriptsShared;

public enum InjectorArrangement : byte
{
    Polar,
    RearPolar,
    Bipolar,
    Lateral,
    Peritrichous,
    Equatorial,
}

/// <summary>
///   Firing sites on one contractile system. Angle rotates coverage in the swimming plane.
///   Abundance counts both sides together. Penetration and payload strength are separate card settings.
/// </summary>
public sealed record InjectorUpgrades : IComponentSpecificUpgrades
{
    public const ushort SERIALIZATION_VERSION = 1;
    public const int MaximumRotation = 45;

    public static readonly InjectorUpgrades Default = new(InjectorArrangement.Polar);

    public InjectorUpgrades(InjectorArrangement arrangement, int abundance = 0, int? spread = null, int rotation = 0)
    {
        Arrangement = arrangement;
        var (minimum, maximum, step, normal) = Range(arrangement);
        Abundance = abundance == 0 ? normal : Math.Clamp(abundance, minimum, maximum) / step * step;
        int width = arrangement == InjectorArrangement.Equatorial ? 100 : 50;
        Spread = HasSpread ? Math.Clamp(spread ?? width, 0, 100) : width;
        Rotation = Math.Clamp(rotation, -MaximumRotation, MaximumRotation);
    }

    public InjectorArrangement Arrangement { get; }
    public int Abundance { get; }
    public int Spread { get; }
    public int Rotation { get; }

    public bool HasSpread => Abundance > (Arrangement is InjectorArrangement.Bipolar or
        InjectorArrangement.Lateral ? 2 : 1);

    // The first site includes shared machinery. Each additional loaded sheath and spike
    // reserves another 40% of the single site's protein, including its reinforcement and payload.
    public float ProteinFactor => 1 + 0.4f * (Abundance - 1);

    public ushort CurrentArchiveVersion => SERIALIZATION_VERSION;
    public ArchiveObjectType ArchiveObjectType => (ArchiveObjectType)ThriveArchiveObjectType.InjectorUpgrades;
    public bool CanBeReferencedInArchive => false;

    public static InjectorUpgrades From(IReadOnlyOrganelleUpgrades? upgrades)
    {
        return upgrades?.CustomUpgradeData as InjectorUpgrades ?? Default;
    }

    public static (int Minimum, int Maximum, int Step, int Default) Range(InjectorArrangement pattern)
    {
        return pattern switch
        {
            InjectorArrangement.Polar or InjectorArrangement.RearPolar => (1, 5, 1, 1),
            InjectorArrangement.Bipolar => (2, 8, 2, 2),
            InjectorArrangement.Lateral => (2, 8, 2, 4),
            InjectorArrangement.Peritrichous or InjectorArrangement.Equatorial => (4, 10, 1, 6),
            _ => throw new ArgumentOutOfRangeException(nameof(pattern)),
        };
    }

    public static InjectorUpgrades ReadFromArchive(ISArchiveReader reader, ushort version, int referenceId)
    {
        if (version != SERIALIZATION_VERSION)
            throw new InvalidArchiveVersionException(version, SERIALIZATION_VERSION);

        return new InjectorUpgrades((InjectorArrangement)reader.ReadInt8(), reader.ReadInt32(), reader.ReadInt32(),
            reader.ReadInt32());
    }

    public void WriteToArchive(ISArchiveWriter writer)
    {
        writer.Write((byte)Arrangement);
        writer.Write(Abundance);
        writer.Write(Spread);
        writer.Write(Rotation);
    }

    public double CalculateCost(IComponentSpecificUpgrades? previousUpgrades)
    {
        return 0;
    }

    public bool Equals(IComponentSpecificUpgrades? other)
    {
        return other is InjectorUpgrades settings && settings == this;
    }

    public ulong GetVisualHashCode()
    {
        return (ulong)((int)Arrangement | Abundance << 4 | Spread << 8 | (Rotation + MaximumRotation) << 16);
    }

    object ICloneable.Clone()
    {
        return this;
    }
}
