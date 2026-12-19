/// <summary>
///   Local densities are continuous. Global counts pool the integer samples used for selection.
/// </summary>
internal static class MicrobePopulation
{
    public static LocalizedString Density(double count)
    {
        return new LocalizedString("MICROBE_CELL_DENSITY", FormatDensity(count));
    }

    public static string FormatDensity(double density)
    {
        return density.ToString(System.Math.Abs(density) < 1 ? "G3" : "#,0.##");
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

    public static string Explain(double count)
    {
        // A defined volume avoids relying on the size of a real drop. Use double for very large counts.
        const int dropVolume = 50;
        return Localization.Translate("MICROBE_CELL_DENSITY_TOOLTIP").FormatSafe(FormatDensity(count), dropVolume,
            FormatDensity(count * dropVolume));
    }

    /// <summary>
    ///   The last local assessment covers the whole community, including other species.
    ///   Three significant digits keep dilute habitats distinct from zero.
    /// </summary>
    public static string DescribeSupport(Patch patch)
    {
        var support = patch.CurrentSnapshot.Support;
        if (!support.Assessed)
            return string.Empty;

        return Localization.Translate("MICROBE_RENEWABLE_SUPPORT").FormatSafe(support.Density);
    }
}
