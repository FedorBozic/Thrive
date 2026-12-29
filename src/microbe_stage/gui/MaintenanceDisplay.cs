using System.Collections.Generic;
using System.Text;

/// <summary>
///   Shared ATP/s readings for the cell editor, clade forecast and sampled player demand.
/// </summary>
internal static class MaintenanceDisplay
{
    public static string Describe(CellularMaintenance upkeep)
    {
        var text = new StringBuilder(Localization.Translate("MAINTENANCE_DEMAND").FormatSafe(
            upkeep.Total.ToString("0.###")));
        foreach (var (name, value) in Lines(upkeep))
            text.Append('\n').Append(name).Append("   ").Append(value);

        return text.ToString();
    }

    public static IEnumerable<(string Name, string Value)> Lines(CellularMaintenance upkeep)
    {
        var demand = upkeep.Base;
        if (demand.Envelope > 0)
            yield return (Localization.Translate("MAINTENANCE_ENVELOPE"), demand.Envelope.ToString("0.###"));
        if (demand.IonHomeostasis > 0)
            yield return (Localization.Translate("MAINTENANCE_IONS"), demand.IonHomeostasis.ToString("0.###"));
        if (upkeep.PhStress > 0)
            yield return (Localization.Translate("MAINTENANCE_PH_STRESS"), Adjustment(upkeep.PhStress));
        if (upkeep.TemperatureStress > 0)
        {
            yield return (Localization.Translate("MAINTENANCE_TEMPERATURE_STRESS"),
                Adjustment(upkeep.TemperatureStress));
        }

        if (demand.BasalCytoplasm > 0)
            yield return (Localization.Translate("MAINTENANCE_CYTOPLASM"), demand.BasalCytoplasm.ToString("0.###"));
        if (demand.ProteinTurnover > 0)
            yield return (Localization.Translate("MAINTENANCE_PROTEINS"), demand.ProteinTurnover.ToString("0.###"));
        if (demand.Organelles > 0)
            yield return (Localization.Translate("ORGANELLES"), demand.Organelles.ToString("0.###"));
        if (upkeep.OrganicTransport > 0)
            yield return (Localization.Translate("ORGANIC_TRANSPORTERS"), upkeep.OrganicTransport.ToString("0.###"));
        if (upkeep.Membrane != 0)
            yield return (Localization.Translate("MEMBRANE"), Adjustment(upkeep.Membrane));
        if (upkeep.Environment != 0)
            yield return (Localization.Translate("MAINTENANCE_TOLERANCES"), Adjustment(upkeep.Environment));
        if (upkeep.Difficulty != 0)
            yield return (Localization.Translate("DIFFICULTY"), Adjustment(upkeep.Difficulty));
        if (upkeep.Colony != 0)
            yield return (Localization.Translate("MAINTENANCE_COLONY"), Adjustment(upkeep.Colony));
        if (upkeep.Attachment != 0)
            yield return (Localization.Translate("MAINTENANCE_ATTACHMENT"), Adjustment(upkeep.Attachment));
    }

    private static string Adjustment(float value)
    {
        return value.ToString("+0.###;-0.###;0");
    }
}
