using System;
using SharedBase.Archive;
using ThriveScriptsShared;

public enum PilusArrangement : byte
{
    Polar,
    RearPolar,
    Bipolar,
    Lateral,
    Peritrichous,
    Equatorial,
}

/// <summary>
///   The inherited distribution of a single bacterial pilus system. Abundance counts fibres across
///   the entire cell. The independently inherited shaft profile is stored on the organelle template.
/// </summary>
public sealed record PilusUpgrades : IComponentSpecificUpgrades
{
    public const ushort SERIALIZATION_VERSION = 1;
    public const int MaximumAbundance = 12;

    public static readonly PilusUpgrades Default = new(PilusArrangement.Polar);

    public PilusUpgrades(PilusArrangement arrangement, int abundance = 0, int? spread = null, int inclination = 0)
    {
        Arrangement = arrangement;
        var (minimum, maximum, step, normal) = Range(arrangement);
        int count = abundance == 0 ? normal : Math.Clamp(abundance, minimum, maximum) / step * step;

        // Reuse the same membrane sampling and clearance rules as flagella. A single fibre at
        // a pole and a tuft are different counts on the same slider.
        var pattern = arrangement switch
        {
            PilusArrangement.Polar or PilusArrangement.RearPolar => count == 1 ?
                FlagellarArrangement.Monotrichous : FlagellarArrangement.Lophotrichous,
            PilusArrangement.Bipolar => count == 2 ?
                FlagellarArrangement.Amphitrichous : FlagellarArrangement.Amphilophotrichous,
            PilusArrangement.Lateral => FlagellarArrangement.Lateral,
            PilusArrangement.Peritrichous => FlagellarArrangement.Peritrichous,
            PilusArrangement.Equatorial => FlagellarArrangement.Equatorial,
            _ => throw new ArgumentOutOfRangeException(nameof(arrangement)),
        };

        Layout = new FlagellarDistribution(pattern, count, spread, inclination);
    }

    public PilusArrangement Arrangement { get; }
    public int Abundance => Layout.Abundance;
    public int Spread => Layout.Spread;
    public int Inclination => Layout.Inclination;
    public bool HasSpread => Layout.Arrangement is not (FlagellarArrangement.Monotrichous or
        FlagellarArrangement.Amphitrichous);

    public ushort CurrentArchiveVersion => SERIALIZATION_VERSION;
    public ArchiveObjectType ArchiveObjectType => (ArchiveObjectType)ThriveArchiveObjectType.PilusUpgrades;
    public bool CanBeReferencedInArchive => false;

    internal FlagellarDistribution Layout { get; }

    public static PilusUpgrades From(IReadOnlyOrganelleUpgrades? upgrades)
    {
        return upgrades?.CustomUpgradeData as PilusUpgrades ?? Default;
    }

    public static (int Minimum, int Maximum, int Step, int Default) Range(PilusArrangement pattern)
    {
        return pattern switch
        {
            PilusArrangement.Polar => (1, 6, 1, 1),
            PilusArrangement.RearPolar => (1, 6, 1, 3),
            PilusArrangement.Bipolar => (2, MaximumAbundance, 2, 4),
            PilusArrangement.Lateral => FlagellarDistribution.Range(FlagellarArrangement.Lateral),
            PilusArrangement.Peritrichous => FlagellarDistribution.Range(FlagellarArrangement.Peritrichous),
            PilusArrangement.Equatorial => FlagellarDistribution.Range(FlagellarArrangement.Equatorial),
            _ => throw new ArgumentOutOfRangeException(nameof(pattern)),
        };
    }

    public static PilusUpgrades ReadFromArchive(ISArchiveReader reader, ushort version, int referenceId)
    {
        if (version != SERIALIZATION_VERSION)
            throw new InvalidArchiveVersionException(version, SERIALIZATION_VERSION);

        return new PilusUpgrades((PilusArrangement)reader.ReadInt8(), reader.ReadInt32(), reader.ReadInt32(),
            reader.ReadInt32());
    }

    public void WriteToArchive(ISArchiveWriter writer)
    {
        writer.Write((byte)Arrangement);
        writer.Write(Abundance);
        writer.Write(Spread);
        writer.Write(Inclination);
    }

    public double CalculateCost(IComponentSpecificUpgrades? previousUpgrades)
    {
        return 0;
    }

    public bool Equals(IComponentSpecificUpgrades? other)
    {
        return other is PilusUpgrades settings && settings == this;
    }

    public ulong GetVisualHashCode()
    {
        return (ulong)((int)Arrangement | Abundance << 4 | Spread << 8 | (Inclination + 45) << 16);
    }

    object ICloneable.Clone()
    {
        return this;
    }
}
