namespace Components;

using SharedBase.Archive;
using Systems;

/// <summary>
///   Extra data about microbe physics bodies. Stores info on colony members and pili for special physics handling
///   when certain sub-shapes collide
/// </summary>
/// <remarks>
///   <para>
///     TODO: should everything here be marked as not JSON properties for saves? This is all transient information
///     that shouldn't be used before the new shape is generated and this is updated after loading.
///   </para>
/// </remarks>
public struct MicrobePhysicsExtraData : IArchivableComponent
{
    public const ushort SERIALIZATION_VERSION = 2;

    /// <summary>
    ///   When this is 0 this data is not initialized. Don't change the values in this struct from anywhere else
    ///   than <see cref="MicrobePhysicsCreationAndSizeSystem"/>
    /// </summary>
    public int TotalShapeCount;

    /// <summary>
    ///   Total microbe shapes. In the physics body there's this many physics shapes first that represent cells.
    ///   The indexes of the sub-shapes match the order of cells in the microbe colony.
    /// </summary>
    public int MicrobeShapesCount;

    /// <summary>
    ///   How many pilus collision shapes there are in the physics body after the microbe shapes. 0 means there
    ///   are no pili.
    /// </summary>
    public int PilusCount;

    public ushort CurrentArchiveVersion => SERIALIZATION_VERSION;
    public ThriveArchiveObjectType ArchiveObjectType => ThriveArchiveObjectType.ComponentMicrobePhysicsExtraData;

    public void WriteToArchive(ISArchiveWriter writer)
    {
        writer.Write(TotalShapeCount);
        writer.Write(MicrobeShapesCount);
        writer.Write(PilusCount);
    }
}

public static class MicrobePhysicsExtraDataHelpers
{
    public static MicrobePhysicsExtraData ReadFromArchive(ISArchiveReader reader, ushort version)
    {
        if (version != MicrobePhysicsExtraData.SERIALIZATION_VERSION)
            throw new InvalidArchiveVersionException(version, MicrobePhysicsExtraData.SERIALIZATION_VERSION);

        return new MicrobePhysicsExtraData
        {
            TotalShapeCount = reader.ReadInt32(),
            MicrobeShapesCount = reader.ReadInt32(),
            PilusCount = reader.ReadInt32(),
        };
    }

    public static bool IsSubShapePilus(this ref MicrobePhysicsExtraData physicsExtraData, uint subShape)
    {
        // Index needs to be higher than all the microbes index but lower than the number of pili above that
        return subShape >= physicsExtraData.MicrobeShapesCount &&
            subShape < physicsExtraData.MicrobeShapesCount + physicsExtraData.PilusCount;
    }

    public static bool MicrobeIndexFromSubShape(this ref MicrobePhysicsExtraData physicsExtraData, uint subShape,
        out int index)
    {
        if (subShape < physicsExtraData.MicrobeShapesCount)
        {
            index = (int)subShape;
            return true;
        }

        // A solitary curved cell can have many convex sections in a single logical body.
        // A lone hull can also report an unknown sub-shape.
        if (physicsExtraData.MicrobeShapesCount == 1 && (physicsExtraData.TotalShapeCount == 1 ||
                subShape == PhysicsCollision.COLLISION_UNKNOWN_SUB_SHAPE))
        {
            index = 0;
            return true;
        }

        index = -1;
        return false;
    }
}
