using System.Collections.Generic;
using AutoEvo;
using Godot;

/// <summary>
///   Shows the settled food chain, or the miche inspector for runs using the comparison algorithm.
/// </summary>
public partial class PopupMicheViewer : Control
{
#pragma warning disable CA2213
    [Export]
    private CustomWindow michePopup = null!;

    [Export]
    private MicheTree miches = null!;

    [Export]
    private DraggableScrollContainer foodScroll = null!;

    [Export]
    private FoodChainDisplay foodChain = null!;

    [Export]
    private SpeciesDetailsPanel speciesDetails = null!;

    [Export]
    private MicheDetailsPanel micheDetails = null!;
#pragma warning restore CA2213

    private Patch? patchForMiches;

    public override void _Ready()
    {
        base._Ready();

        // This is hidden in the editor to be out of the way so, show this by default
        Visible = true;
    }

    public void ShowResults(Patch patch, RunResults results, WorldGenerationSettings worldSettings)
    {
        patchForMiches = patch;

        var tree = results.InspectPatchMicheData().GetValueOrDefault(patch);
        miches.Visible = tree != null;
        foodScroll.Visible = tree == null;
        if (tree != null)
        {
            miches.SetMiche(tree);
            micheDetails.WorldSettings = worldSettings;
            michePopup.WindowTitle = Localization.Translate("MICHES_FOR_PATCH").FormatSafe(patch.Name);
        }
        else
        {
            foodChain.DisplayFoodChainIfRequired(results, patch);
            michePopup.WindowTitle = Localization.Translate("FOOD_CHAIN") + " — " + patch.Name;
        }

        speciesDetails.PreviewSpecies = null;
        micheDetails.ClearPreview();

        micheDetails.Visible = false;
        speciesDetails.Visible = false;

        michePopup.Show();
    }

    private void FoodChainSpeciesSelected(uint id)
    {
        speciesDetails.PreviewSpecies = foodChain.FindSpecies(id);
        speciesDetails.Visible = speciesDetails.PreviewSpecies != null;
    }

    private void MicheTreeNodeSelected(MicheTreeNode node)
    {
        if (patchForMiches == null)
        {
            GD.PrintErr("Miche viewer not opened");
            return;
        }

        if (node.ShowsOccupant)
        {
            speciesDetails.PreviewSpecies = node.Miche.Occupant;
            speciesDetails.Visible = node.Miche.Occupant != null;
            micheDetails.Visible = false;
        }
        else
        {
            speciesDetails.Visible = false;
            micheDetails.Visible = true;

            micheDetails.SetPreview(node.Miche, patchForMiches);
        }
    }
}
