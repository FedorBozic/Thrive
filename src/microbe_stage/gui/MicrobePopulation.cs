/// <summary>
///   Local densities are continuous. World figures are equal-weight means across all patches.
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

    public static LocalizedString Mean(double density)
    {
        return new LocalizedString("MICROBE_MEAN_DENSITY", FormatDensity(density));
    }

    public static LocalizedString Organisms(double density, bool global = false)
    {
        return global ? new LocalizedString("MEAN_ORGANISM_DENSITY", FormatDensity(density)) :
            new LocalizedString("ORGANISM_DENSITY", FormatDensity(density));
    }

    public static string Global(Species species, double density)
    {
        return species is MicrobeSpecies ? Mean(density).ToString() : Organisms(density, true).ToString();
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
