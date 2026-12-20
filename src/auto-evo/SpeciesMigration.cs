namespace AutoEvo;

using System;
using SharedBase.Archive;

/// <summary>
///   Data for a Species migration between two patches
/// </summary>
public class SpeciesMigration : IArchivable
{
    public const ushort SERIALIZATION_VERSION = 2;

    // At most one automatic departure per source. The screen uses the opening density and
    // the actual transfer also respects any subsequent loss of the local population.
    public const double DispersalFraction = 0.1;

    public Patch From;
    public Patch To;
    public long Population;

    public SpeciesMigration(Patch from, Patch to, long population)
    {
        From = from ?? throw new ArgumentNullException(nameof(from));
        To = to ?? throw new ArgumentNullException(nameof(to));
        Population = population;
    }

    public ushort CurrentArchiveVersion => SERIALIZATION_VERSION;
    public ArchiveObjectType ArchiveObjectType => (ArchiveObjectType)ThriveArchiveObjectType.SpeciesMigration;
    public bool CanBeReferencedInArchive => false;

    // For a density transfer Population is the receiving sample. The donor retains its
    // representatives at a reduced concentration, even when it has only five of them.
    internal double DepartureLimit { get; init; }

    public static void WriteToArchive(ISArchiveWriter writer, ArchiveObjectType type, object obj)
    {
        if (type != (ArchiveObjectType)ThriveArchiveObjectType.SpeciesMigration)
            throw new NotSupportedException();

        writer.WriteObject((SpeciesMigration)obj);
    }

    public static SpeciesMigration ReadFromArchive(ISArchiveReader reader, ushort version, int referenceId)
    {
        if (version is > SERIALIZATION_VERSION or <= 0)
            throw new InvalidArchiveVersionException(version, SERIALIZATION_VERSION);

        return new SpeciesMigration(reader.ReadObject<Patch>(), reader.ReadObject<Patch>(), reader.ReadInt64())
        {
            DepartureLimit = version >= 2 ? reader.ReadDouble() : 0,
        };
    }

    public void WriteToArchive(ISArchiveWriter writer)
    {
        writer.WriteObject(From);
        writer.WriteObject(To);
        writer.Write(Population);
        writer.Write(DepartureLimit);
    }

    internal double Departure(double available)
    {
        return Math.Min(DepartureLimit, available * DispersalFraction);
    }
}
