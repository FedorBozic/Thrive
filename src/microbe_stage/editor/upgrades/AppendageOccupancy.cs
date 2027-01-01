using Godot;

/// <summary>
///   Compares an appendage's installed and proposed contributions to the same edited cell's capacity rings.
/// </summary>
public partial class AppendageOccupancy : HFlowContainer
{
    private BacterialGeometry geometry = null!;
    private float installedMembrane;
    private float installedProtein;

    public void StartFor(OrganelleTemplate system, BacterialGeometry body)
    {
        geometry = body;
        var demand = BacterialPhysiology.SystemDemand(system, body.Volume, null, 1);
        installedMembrane = demand.Surface / body.Area;
        installedProtein = demand.Enzymes / body.Volume;
        Show();
    }

    public void Preview((float Interior, float Surface, float Enzymes) demand)
    {
        // On large bacteria a single fibre can use less than 0.1 percentage points of membrane,
        // and one flagellar length step can change protein by less than 0.01 percentage points.
        GetNode<Label>("Membrane/Load").Text = FormatLoad(installedMembrane, demand.Surface / geometry.Area, "0.0#%");
        GetNode<Label>("Protein/Load").Text = FormatLoad(installedProtein, demand.Enzymes / geometry.Volume, "0.0##%");
    }

    private static string FormatLoad(float before, float after, string format)
    {
        if (before == after)
            return after.ToString(format);

        return $"{before.ToString(format)} → {after.ToString(format)}";
    }
}
