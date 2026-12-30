using System;
using SharedBase.Archive;

/// <summary>
///   One completed form change, slider gesture or reset in the bacterial morphology panel.
/// </summary>
public class MorphologyActionData : EditorCombinableActionData<CellType>
{
    public const ushort SERIALIZATION_VERSION = 8;

    public MorphologyActionData(MorphologySettings previous, MorphologySettings next)
    {
        Previous = previous;
        Next = next;
    }

    public MorphologySettings Previous { get; }
    public MorphologySettings Next { get; }

    public override ushort CurrentArchiveVersion => SERIALIZATION_VERSION;

    public override ArchiveObjectType ArchiveObjectType =>
        (ArchiveObjectType)ThriveArchiveObjectType.MorphologyActionData;

    public static void WriteToArchive(ISArchiveWriter writer, ArchiveObjectType type, object obj)
    {
        if (type != (ArchiveObjectType)ThriveArchiveObjectType.MorphologyActionData)
            throw new NotSupportedException();

        writer.WriteObject((MorphologyActionData)obj);
    }

    public static MorphologyActionData ReadFromArchive(ISArchiveReader reader, ushort version, int referenceId)
    {
        if (version is > SERIALIZATION_VERSION or <= 0)
            throw new InvalidArchiveVersionException(version, SERIALIZATION_VERSION);

        MorphologySettings ReadShape()
        {
            return MorphologySettings.Read(reader, version >= 2, version is >= 3 and < 8, version >= 4, version >= 5,
                version >= 6, version >= 7);
        }

        var instance = new MorphologyActionData(ReadShape(), ReadShape());
        instance.ReadBasePropertiesFromArchive(reader, reader.ReadUInt16());
        return instance;
    }

    public override void WriteToArchive(ISArchiveWriter writer)
    {
        Previous.Write(writer);
        Next.Write(writer);
        writer.Write(SERIALIZATION_VERSION_CONTEXT);
        base.WriteToArchive(writer);
    }

    protected override bool CanMergeWithInternal(CombinableActionData other)
    {
        return false;
    }
}
