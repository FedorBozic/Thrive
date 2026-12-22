using System;

/// <summary>
///   Inherited motor positions, independent of filament length and coil origin. Abundance counts motors
///   across the whole cell. Paired patterns always carry equal numbers on their two sides.
/// </summary>
public readonly record struct FlagellarDistribution
{
    public const int MaximumInclination = 45;

    // The zero-initialized struct is the ancestral single motor at neutral spread.
    private readonly int extraMotors;
    private readonly int spreadOffset;

    public FlagellarDistribution(FlagellarArrangement arrangement, int abundance = 0, int? spread = null,
        int inclination = 0)
    {
        Arrangement = arrangement;
        var (minimum, maximum, step, normal) = Range(arrangement);
        extraMotors = (abundance == 0 ? normal : Math.Clamp(abundance, minimum, maximum) / step * step) - 1;
        spreadOffset = minimum == maximum ? 0 : Math.Clamp(spread ?? DefaultSpread, 0, 100) - 50;
        Inclination = Math.Clamp(inclination, -MaximumInclination, MaximumInclination);
    }

    public FlagellarArrangement Arrangement { get; }
    public int Abundance => extraMotors + 1;
    public int Spread => spreadOffset + 50;
    public int Inclination { get; }

    public int DefaultSpread => Arrangement == FlagellarArrangement.Equatorial ? 100 : 50;

    public static (int Minimum, int Maximum, int Step, int Default) Range(FlagellarArrangement pattern)
    {
        return pattern switch
        {
            FlagellarArrangement.Monotrichous => (1, 1, 1, 1),
            FlagellarArrangement.Amphitrichous => (2, 2, 1, 2),
            FlagellarArrangement.Lophotrichous => (2, 6, 1, 3),
            FlagellarArrangement.Amphilophotrichous => (4, 12, 2, 6),
            FlagellarArrangement.Lateral => (4, 10, 2, 4),
            FlagellarArrangement.Equatorial or FlagellarArrangement.Peritrichous => (4, 12, 1, 6),
            _ => throw new ArgumentOutOfRangeException(nameof(pattern)),
        };
    }

    public static bool Neighbours(FlagellarArrangement first, FlagellarArrangement second)
    {
        // Every transition is reversible. Order the arguments to describe each edge once.
        if (first > second)
            (first, second) = (second, first);

        return first switch
        {
            FlagellarArrangement.Monotrichous => second is FlagellarArrangement.Lophotrichous or
                FlagellarArrangement.Amphitrichous or FlagellarArrangement.Lateral,
            FlagellarArrangement.Lophotrichous or FlagellarArrangement.Amphitrichous =>
                second == FlagellarArrangement.Amphilophotrichous,
            FlagellarArrangement.Lateral => second is FlagellarArrangement.Equatorial or
                FlagellarArrangement.Peritrichous,
            FlagellarArrangement.Peritrichous => second == FlagellarArrangement.Equatorial,
            _ => false,
        };
    }
}
