using System.Collections.Generic;
using Godot;

/// <summary>
///   One shared cycle with a separate inward-facing sheath at each membrane site.
///   The tube has no collision shape. InjectorCombat checks its swept path at the start of a strike.
/// </summary>
public partial class ContractileInjector : BacterialAppendage
{
    internal static readonly StringName FireAnimation = new("fire");

    private static readonly StringName Block = new("block");
    private static readonly StringName Site = new("site");
    private static readonly StringName FiringSite = new("firingSite");

    private bool manualCycle;

    internal void SetPenetration(int penetration)
    {
        Material.SetShaderParameter("penetration", (float)penetration);
    }

    internal void ShowCycle(AnimationPlayer player, float elapsed, float blockedAt, int site)
    {
        // The caller drives the same animation in the editor and the stage, including ATP stalls in combat.
        if (!manualCycle)
        {
            player.Play(FireAnimation);
            player.Pause();
            manualCycle = true;
        }

        Material.SetShaderParameter(FiringSite, (float)site);
        player.Seek(elapsed, true);
        Material.SetShaderParameter(Block, new Vector2(blockedAt, elapsed));
    }

    internal override void Apply(MembranePointData data, uint origin, IReadOnlyOrganelleUpgrades? upgrades,
        IReadOnlyList<IReadOnlyPositionedOrganelle> systems, Membrane? membrane = null)
    {
        // Standalone layout photos have no live membrane to supply the pigment.
        if (membrane == null)
            SetColour(CellAppearance.Calculate(systems, data.Morphology).MembraneColour);

        FlagellarDistribution? motors = null;
        PilusUpgrades? pili = null;
        for (int i = 0; i < systems.Count; ++i)
        {
            var system = systems[i];
            if (system.Definition.PenetrationSlider is { } slider)
            {
                SetPenetration(slider.Level(upgrades));
            }
            else if (system.Definition.HasMovementComponent)
            {
                motors = (system.Upgrades?.CustomUpgradeData as FlagellumUpgrades)?.Distribution ??
                    default(FlagellarDistribution);
            }
            else if (system.Definition.HasPilusComponent)
            {
                pili = PilusUpgrades.From(system.Upgrades);
            }
        }

        Arrange(data, InjectorUpgrades.From(upgrades), motors, pili, membrane);
    }

    internal void Arrange(MembranePointData data, InjectorUpgrades settings, FlagellarDistribution? motors,
        PilusUpgrades? pili, Membrane? membrane = null)
    {
        Place(data.InjectorSites(settings, motors, pili), membrane, false);
        for (int i = 0; i < Attachments.Count; ++i)
            Attachments[i].SetInstanceShaderParameter(Site, (float)i);
    }
}
