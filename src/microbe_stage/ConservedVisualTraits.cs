using System;
using Godot;
using SharedBase.Archive;

/// <summary>
///   Cellular patterns are conserved from the founder onward. A zero override means the founder's
///   pattern is still in use. System patterns travel with the corresponding organelle templates.
///   Appendage colours belong to the clade even while the corresponding system is absent.
/// </summary>
internal readonly record struct ConservedVisualTraits(uint Founder, uint NucleoidOrigin = 0, uint EnvelopeOrigin = 0,
    uint CytoplasmOrigin = 0, ushort FlagellumHueOffset = 0, ushort PilusHueOffset = 0)
{
    public const int MaximumHueShiftDegrees = 24;

    public uint NucleoidSeed => NucleoidOrigin == 0 ? Pattern(1) : NucleoidOrigin;
    public uint EnvelopeSeed => EnvelopeOrigin == 0 ? Pattern(2) : EnvelopeOrigin;
    public uint CytoplasmSeed => CytoplasmOrigin == 0 ? Pattern(3) : CytoplasmOrigin;

    // Store whole degrees relative to the founder's teal flagella and amber pili.
    public Color FlagellumColour => Color.FromHsv((160 + FlagellumHueOffset) % 360 / 360.0f, 0.62f, 1);
    public Color PilusColour => Color.FromHsv((30 + PilusHueOffset) % 360 / 360.0f, 0.65f, 1);

    public static ConservedVisualTraits ForCell(ICellDefinition? cell)
    {
        return cell switch
        {
            MicrobeSpecies microbe => microbe.VisualTraits,
            CellType type => type.VisualTraits,
            _ => default,
        };
    }

    public static ConservedVisualTraits ForFounder(long worldSeed, uint id)
    {
        return new ConservedVisualTraits(Seed(WorldSeed.Derive(worldSeed, WorldSeed.Domain.VisualFounder, id)));
    }

    /// <summary>
    ///   Identify an independent acquisition by its world, time, recipient and stable system name. The discovery
    ///   clock allows at most one award of a given definition per turn, including repeatable discoveries.
    /// </summary>
    public static uint SystemOrigin(long worldSeed, double time, uint recipient, OrganelleDefinition definition)
    {
        var domain = WorldSeed.Domain.VisualSystemOrigin;
        var turn = WorldSeed.Derive(worldSeed, domain, BitConverter.DoubleToInt64Bits(time));
        var cell = WorldSeed.Derive(turn, domain, recipient);
        long name = unchecked((long)PersistentStringHash.GetHash(definition.InternalName));
        return Seed(WorldSeed.Derive(cell, domain, name));
    }

    /// <summary>
    ///   Called once at a split, after assigning the child's permanent ID. Each inherited pattern has an
    ///   independent one in 24 chance of changing. A new variant is itself conserved by subsequent branches.
    ///   Both appendage hues drift at every split.
    /// </summary>
    public static void Branch(long worldSeed, MicrobeSpecies parent, MicrobeSpecies child)
    {
        var branch = WorldSeed.Derive(worldSeed, WorldSeed.Domain.VisualBranch, child.ID);
        var inherited = parent.VisualTraits;

        // Reserve negative keys for cellular traits. Positive keys identify shared system patterns.
        child.VisualTraits = inherited with
        {
            NucleoidOrigin = ChangedOrigin(branch, -1, inherited.NucleoidSeed) ?? inherited.NucleoidOrigin,
            EnvelopeOrigin = ChangedOrigin(branch, -2, inherited.EnvelopeSeed) ?? inherited.EnvelopeOrigin,
            CytoplasmOrigin = ChangedOrigin(branch, -3, inherited.CytoplasmSeed) ?? inherited.CytoplasmOrigin,
            FlagellumHueOffset = ShiftHue(branch, -4, inherited.FlagellumHueOffset),
            PilusHueOffset = ShiftHue(branch, -5, inherited.PilusHueOffset),
        };

        for (int i = 0; i < child.Organelles.Count; ++i)
        {
            var system = child.Organelles[i];
            uint origin = system.VisualOrigin;

            // Duplicates get the same draw regardless of position, expression or copy count. Only check
            // ancestry on a hit, so a newly acquired donor pattern arrives intact even on a split.
            if (origin != 0 && ChangedOrigin(branch, origin, origin) is { } variant &&
                OrganelleTemplate.FindVisualOrigin(parent.Organelles, system.Definition) == origin)
            {
                system.VisualOrigin = variant;
            }
        }
    }

    public static ConservedVisualTraits Read(ISArchiveReader reader, bool hasAppendageColours)
    {
        return new ConservedVisualTraits(reader.ReadUInt32(), reader.ReadUInt32(), reader.ReadUInt32(),
            reader.ReadUInt32(), hasAppendageColours ? reader.ReadUInt16() : (ushort)0,
            hasAppendageColours ? reader.ReadUInt16() : (ushort)0);
    }

    public void Write(ISArchiveWriter writer)
    {
        writer.Write(Founder);
        writer.Write(NucleoidOrigin);
        writer.Write(EnvelopeOrigin);
        writer.Write(CytoplasmOrigin);
        writer.Write(FlagellumHueOffset);
        writer.Write(PilusHueOffset);
    }

    public ulong GetVisualHashCode()
    {
        return Founder * 5779UL ^ NucleoidOrigin * 5821UL ^ EnvelopeOrigin * 5843UL ^ CytoplasmOrigin * 5851UL;
    }

    /// <summary>
    ///   Only include a hue in the photo cache key when the corresponding appendage is visible.
    /// </summary>
    public ulong OrganelleVisualHash(OrganelleTemplate organelle)
    {
        var hash = organelle.GetVisualHashCode();
        if (organelle.Definition.HasMovementComponent)
            return hash ^ ((ulong)FlagellumHueOffset << 32);

        if (organelle.Definition.HasPilusComponent)
            return hash ^ ((ulong)PilusHueOffset << 48);

        return hash;
    }

    public Color OrganelleTint(OrganelleDefinition definition, Color fallback)
    {
        if (definition.HasMovementComponent)
            return FlagellumColour;

        return definition.HasPilusComponent ? PilusColour : fallback;
    }

    private static ushort ShiftHue(long branch, long trait, ushort inherited)
    {
        var draw = unchecked((ulong)WorldSeed.Derive(branch, WorldSeed.Domain.VisualBranch, trait));
        int degrees = 1 + (int)((draw >> 1) % MaximumHueShiftDegrees);
        if ((draw & 1) != 0)
            degrees = -degrees;

        return (ushort)((inherited + degrees + 360) % 360);
    }

    private static uint? ChangedOrigin(long branch, long trait, uint current)
    {
        var draw = unchecked((ulong)WorldSeed.Derive(branch, WorldSeed.Domain.VisualBranch, trait));
        if (draw % 24 != 0)
            return null;

        uint variant = Seed((long)(draw >> 32));
        if (variant == current)
            return current == uint.MaxValue ? 1 : current + 1;

        return variant;
    }

    private static uint Seed(long value)
    {
        uint seed = unchecked((uint)value);
        return seed == 0 ? 1 : seed;
    }

    private uint Pattern(int trait)
    {
        return Seed(WorldSeed.Derive(Founder, WorldSeed.Domain.VisualFounder, trait));
    }
}
