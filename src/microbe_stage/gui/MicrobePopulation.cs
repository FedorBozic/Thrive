/// <summary>
///   Each patch represents an equal one-microlitre sample. Only local counts are concentrations.
///   Global counts pool one sample per patch, so moving cells preserves their total.
/// </summary>
internal static class MicrobePopulation
{
    public static LocalizedString Density(long count)
    {
        return new LocalizedString("MICROBE_CELL_DENSITY", count);
    }

    public static LocalizedString SampleTotal(long count)
    {
        return new LocalizedString("MICROBE_SAMPLED_CELLS", count);
    }

    public static string Global(Species species, long count)
    {
        return species is MicrobeSpecies ? SampleTotal(count).ToString() :
            Species.ScalePopulationByType(species, count).FormatNumber();
    }

    public static string Explain(long count)
    {
        // A defined volume avoids relying on the size of a real drop. Use double for very large counts.
        const int dropVolume = 50;
        return Localization.Translate("MICROBE_CELL_DENSITY_TOOLTIP").FormatSafe(count, dropVolume,
            (double)count * dropVolume);
    }
}
