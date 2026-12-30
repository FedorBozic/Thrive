namespace Components;

using System;
using System.Buffers;
using Godot;
using SharedBase.Archive;

/// <summary>
///   The donor's resting geometry and pigments at the time the shell formed. Keep no
///   live species membership, organelles or compound storage on the debris.
/// </summary>
[ComponentIsReadByDefault]
public readonly record struct GhostMembraneSource(MembranePointData Shape, Color Tint, Color Surface,
    Vector2[]? Hexes) : IArchivableComponent
{
    public const ushort SERIALIZATION_VERSION = 1;

    public ushort CurrentArchiveVersion => SERIALIZATION_VERSION;
    public ThriveArchiveObjectType ArchiveObjectType => ThriveArchiveObjectType.ComponentGhostMembraneSource;

    public static GhostMembraneSource From(ICellDefinition donor)
    {
        var organelles = donor.ModifiableOrganelles.Organelles;
        var morphology = donor is MicrobeSpecies { IsBacteria: true } microbe ? microbe.Morphology : default;
        var shape = MembraneComputationHelpers.GetOrComputeMembraneShape(organelles, donor.MembraneType,
            donor.IsBacteria, morphology);
        var appearance = CellAppearance.Calculate(organelles, donor.IsBacteria ? morphology : null);
        var tint = Membrane.MembraneTintFromSpeciesColour(appearance.Colour);
        var surface = new Color(appearance.MembraneColour, appearance.MembraneCoverage);

        // The cache can recycle its pooled hex buffer while this chunk is still alive.
        var hexes = donor.IsBacteria ? null : shape.HexPositions.AsSpan(0, shape.HexPositionCount).ToArray();
        return new GhostMembraneSource(shape, tint, surface, hexes);
    }

    public static GhostMembraneSource ReadFromArchive(ISArchiveReader reader, ushort version)
    {
        if (version is > SERIALIZATION_VERSION or <= 0)
            throw new InvalidArchiveVersionException(version, SERIALIZATION_VERSION);

        var tint = reader.ReadColor();
        var surface = reader.ReadColor();
        var type = reader.ReadObject<MembraneType>();
        bool bacteria = reader.ReadBool();
        var morphology = bacteria ? MorphologySettings.Read(reader, true, hasOrganicTransport: true,
            hasHydrolases: true, hasForm: true, hasComposition: true) : default;
        int count = bacteria ? 0 : reader.ReadInt32();
        var hexes = bacteria ? null : new Vector2[count];
        for (int i = 0; i < count; ++i)
            hexes![i] = reader.ReadVector2();

        var positions = ArrayPool<Vector2>.Shared.Rent(Math.Max(1, count));
        hexes?.CopyTo(positions, 0);
        var shape = MembraneComputationHelpers.GetOrComputeMembraneShape(positions, count, type, bacteria, morphology);
        return new GhostMembraneSource(shape, tint, surface, hexes);
    }

    public void WriteToArchive(ISArchiveWriter writer)
    {
        writer.Write(Tint);
        writer.Write(Surface);
        writer.WriteObject(Shape.Type);
        writer.Write(Shape.IsBacteria);
        if (Shape.IsBacteria)
        {
            Shape.Morphology.Write(writer);
        }
        else
        {
            writer.Write(Hexes!.Length);
            foreach (var hex in Hexes)
                writer.Write(hex);
        }
    }
}
