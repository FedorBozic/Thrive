namespace AutoEvo;

using System;
using SharedBase.Archive;

/// <summary>
///   Data for a Species migration between two patches
/// </summary>
public class SpeciesMigration : IArchivable
{
    public const ushort SERIALIZATION_VERSION = 3;

    // At most one automatic departure per source. The screen uses the opening density and
    // the actual transfer also respects any subsequent loss of the local population.
    public const double DispersalFraction = 0.1;

    public Patch From;
    public Patch To;
    public double Population;

    public SpeciesMigration(Patch from, Patch to, double population)
    {
        From = from ?? throw new ArgumentNullException(nameof(from));
        To = to ?? throw new ArgumentNullException(nameof(to));
        Population = population;
    }

    public ushort CurrentArchiveVersion => SERIALIZATION_VERSION;
    public ArchiveObjectType ArchiveObjectType => (ArchiveObjectType)ThriveArchiveObjectType.SpeciesMigration;
    public bool CanBeReferencedInArchive => false;

    // Population is the outgoing density before dilution. The limit preserves the accepted departure.
    internal double DepartureLimit { get; init; }

    public static void WriteToArchive(ISArchiveWriter writer, ArchiveObjectType type, object obj)
    {
        if (type != (ArchiveObjectType)ThriveArchiveObjectType.SpeciesMigration)
            throw new NotSupportedException();

        writer.WriteObject((SpeciesMigration)obj);
    }

    public static SpeciesMigration ReadFromArchive(ISArchiveReader reader, ushort version, int referenceId)
    {
        if (version != SERIALIZATION_VERSION)
            throw new InvalidArchiveVersionException(version, SERIALIZATION_VERSION);

        return new SpeciesMigration(reader.ReadObject<Patch>(), reader.ReadObject<Patch>(), reader.ReadDouble())
        {
            DepartureLimit = reader.ReadDouble(),
        };
    }

    public void WriteToArchive(ISArchiveWriter writer)
    {
        writer.WriteObject(From);
        writer.WriteObject(To);
        writer.Write(Population);
        writer.Write(DepartureLimit);
    }

    internal double Delivery(Species species)
    {
        return species is MicrobeSpecies ? HabitatWater.Delivery(From.BiomeType, To.BiomeType) : 1;
    }

    internal double Departure(double available)
    {
        double limit = DepartureLimit > 0 ? Math.Min(DepartureLimit, available * DispersalFraction) : available;
        return Math.Min(Population, Math.Max(0, limit));
    }
}
