using System.Collections.Generic;

/// <summary>
///   The two independent investments in a pilus system. Fibre count and arrangement do not multiply them.
/// </summary>
public readonly record struct PilusStrength(int Adhesion, int Locomotion)
{
    public const int Maximum = 5;
    public const string AdhesionId = "adhesiveStrength";
    public const string LocomotionId = "locomotiveStrength";

    // A level adds 4% of the reference cell's primary budget and 1.2% of the secondary budget.
    // Basal protein and surface loads are each 5% of the reference budget.
    public float ProteinFactor => 1 + 0.8f * Adhesion + 0.24f * Locomotion;
    public float MembraneFactor => 1 + 0.8f * Locomotion + 0.24f * Adhesion;

    public static PilusStrength From(OrganelleDefinition definition, IReadOnlyOrganelleUpgrades? upgrades)
    {
        var sliders = definition.Sliders;
        return new PilusStrength(sliders[AdhesionId].Level(upgrades), sliders[LocomotionId].Level(upgrades));
    }

    public static float DamageReduction(int adhesion)
    {
        return adhesion > 0 ? (4 + adhesion) / 10.0f : 0;
    }

    public static float MaintenanceReduction(int adhesion)
    {
        return adhesion / 10.0f;
    }

    // World units per second and fraction of the base swimming ATP rate at full input,
    // averaged over complete pull and recovery cycles on the bed.
    public static float CrawlSpeed(int locomotion)
    {
        return locomotion * 1.2f;
    }

    public static float CrawlCostFraction(int locomotion)
    {
        return locomotion * 0.1f;
    }

    // Select a single system, including in cells with multiple individually placed pili.
    internal static PilusStrength Best(IReadOnlyList<IReadOnlyPositionedOrganelle> systems,
        PilusStrength best = default)
    {
        for (int i = 0; i < systems.Count; ++i)
        {
            var organelle = systems[i];
            if (!organelle.Definition.HasPilusComponent)
                continue;

            var candidate = From(organelle.Definition, organelle.Upgrades);
            if (candidate.Adhesion > best.Adhesion ||
                (candidate.Adhesion == best.Adhesion && candidate.Locomotion > best.Locomotion))
            {
                best = candidate;
            }
        }

        return best;
    }
}
