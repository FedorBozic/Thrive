using System;
using SharedBase.Archive;

/// <summary>
///   Percentage adjustments relative to the shape implied by the layout. Zero keeps the procedural default.
/// </summary>
public readonly record struct MorphologySettings(int Elongation, int Taper, int Curvature)
{
    public static MorphologySettings Read(ISArchiveReader reader)
    {
        return new MorphologySettings(Math.Clamp(reader.ReadInt32(), -100, 100),
            Math.Clamp(reader.ReadInt32(), 0, 100), Math.Clamp(reader.ReadInt32(), -100, 100));
    }

    public void Write(ISArchiveWriter writer)
    {
        writer.Write(Elongation);
        writer.Write(Taper);
        writer.Write(Curvature);
    }
}
