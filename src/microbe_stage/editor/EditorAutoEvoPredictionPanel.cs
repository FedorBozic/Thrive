using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using AutoEvo;
using Godot;

/// <summary>
///   Displays editor Auto-Evo prediction results while the host owns the prediction run and its lifetime.
/// </summary>
public partial class EditorAutoEvoPredictionPanel : PanelContainer
{
#pragma warning disable CA2213
    [Export]
    private CellStatsIndicator totalEnergyLabel = null!;

    [Export]
    private Label status = null!;

    [Export]
    private CladePredictionChart chart = null!;

    [Export]
    private Control legacy = null!;

    [Export]
    private Label help = null!;

    [Export]
    private Control suggestion = null!;

    [Export]
    private Label bestPatchLabel = null!;

    [Export]
    private Label worstPatchLabel = null!;

    [Export]
    private CustomWindow autoEvoPredictionExplanationPopup = null!;

    [Export]
    private CustomRichTextLabel autoEvoPredictionExplanationLabel = null!;

    [Export]
    private PopupMicheViewer micheViewer = null!;

    [Export]
    private Button foodViewButton = null!;

    [Export]
    private TextureButton detailsButton = null!;
#pragma warning restore CA2213

    private Func<(Patch Patch, WorldGenerationSettings Settings)> getMicheContext = null!;

    private string? bestPatchName;

    // This and worstPatchPopulation used to be displayed but are now kept for potential future use
    private double bestPatchPopulation;

    private float bestPatchEnergyGathered;

    private string? worstPatchName;

    private double worstPatchPopulation;

    private float worstPatchEnergyGathered;

    private RunResults.SpeciesResult? editedClade;
    private Patch? forecastPatch;
    private LocalizedStringBuilder? predictionDetailsText;
    private RunResults? predictionResults;

    [Signal]
    public delegate void DetailsOpenedEventHandler();

    /// <summary>
    ///   Sets host navigation and obtains the current Miche context when the viewer is requested.
    /// </summary>
    public void ConfigureHost(Control finishButton,
        Func<(Patch Patch, WorldGenerationSettings Settings)> micheContext)
    {
        getMicheContext = micheContext;

        detailsButton.FocusNeighborBottom = detailsButton.GetPathTo(finishButton);
        detailsButton.FocusNext = detailsButton.GetPathTo(finishButton);
    }

    public void ShowWaiting()
    {
        predictionResults = null;
        editedClade = null;
        forecastPatch = null;
        predictionDetailsText = null;
        foodViewButton.Disabled = true;
        GetNode<Control>("VBoxContainer").ThriveTooltip = string.Empty;
        chart.Hide();
        legacy.Hide();
        status.Text = "LOADING";
        status.Show();
        help.Hide();
        UpdateAutoEvoPredictionDetailsText();
    }

    /// <summary>
    ///   Displays a completed run without retaining or managing the run itself.
    /// </summary>
    public void DisplayRun(AutoEvoRun run, Species playerSpeciesOriginal, Species playerSpeciesNew,
        float? previousEnergy, Patch patch)
    {
        if (!run.WasSuccessful)
        {
            GD.PrintErr("Failed to run auto-evo prediction for showing in the editor");
            ShowWaiting();
            status.Text = Localization.Translate("FAILED");
            return;
        }

        var results = run.Results ??
            throw new Exception("Auto evo prediction has no results even though it succeeded");

        predictionResults = results;
        bool clade = results.ResourceUse.CladeFlux;
        status.Hide();
        chart.Visible = clade;
        legacy.Visible = !clade;
        help.Visible = !clade;
        foodViewButton.Text = clade ? "FOOD_CHAIN" : "VIEW_PATCH_MICHES";
        foodViewButton.Disabled = false;

        // The suggestion is a separate whole-world trial. Keep it with the details for local forecasts.
        var parent = clade ? help.GetParent() : legacy;
        if (suggestion.GetParent() != parent)
            suggestion.Reparent(parent, false);

        var stack = GetNode<Control>("VBoxContainer");
        stack.ThriveTooltip = clade ? "CLADE_FORECAST_HELP" : "AUTO-EVO_PREDICTION_BOX_DESCRIPTION";
        editedClade = clade ? results.GetSpeciesResultForInternalUse(playerSpeciesNew) : null;
        forecastPatch = patch;
        if (editedClade != null)
        {
            chart.Display(editedClade, patch);
            if (autoEvoPredictionExplanationPopup.Visible)
                UpdateAutoEvoPredictionDetailsText();

            return;
        }

        // Mean density, including unoccupied patches
        var newPopulation = results.GetGlobalPopulation(playerSpeciesNew);

        // Gather energy details
        float totalEnergy = 0;
        Patch? bestPatch = null;
        float bestPatchEnergy = 0;
        Patch? worstPatch = null;
        float worstPatchEnergy = 0;

        foreach (var entry in results.GetPatchEnergyResults(playerSpeciesNew))
        {
            // Best
            if (bestPatch == null || bestPatchEnergy < entry.Value.TotalEnergyGathered)
            {
                bestPatchEnergy = entry.Value.TotalEnergyGathered;
                bestPatch = entry.Key;
            }

            if (worstPatch == null || worstPatchEnergy > entry.Value.TotalEnergyGathered)
            {
                worstPatchEnergy = entry.Value.TotalEnergyGathered;
                worstPatch = entry.Key;
            }

            totalEnergy += entry.Value.TotalEnergyGathered;
        }

        // Set the initial value to compare against the original species
        totalEnergyLabel.ResetInitialValue();

        if (previousEnergy != null)
        {
            totalEnergyLabel.Value = previousEnergy.Value;
            totalEnergyLabel.ThriveTooltip =
                new LocalizedString("GATHERED_ENERGY_TOOLTIP", previousEnergy).ToString();
        }
        else
        {
            GD.PrintErr("Previously gathered energy is unknown, can't compare them (this will happen with " +
                "older saves)");
        }

        var formatted = StringUtils.ThreeDigitFormat(totalEnergy);

        var total = MicrobePopulation.Global(playerSpeciesNew, newPopulation);
        totalEnergyLabel.SetMultipartValue($"{formatted} ({total})", totalEnergy);

        // Set the best and worst patch displays
        worstPatchName = worstPatch?.Name.ToString();
        worstPatchEnergyGathered = worstPatchEnergy;

        if (worstPatch != null)
        {
            // For some reason in rare cases the population numbers cannot be found, using FirstOrDefault should ensure
            // here that missing population numbers get assigned 0
            worstPatchPopulation = results.GetPopulationInPatches(playerSpeciesNew)
                .FirstOrDefault(p => p.Key == worstPatch).Value;
        }

        bestPatchName = bestPatch?.Name.ToString();
        bestPatchEnergyGathered = bestPatchEnergy;

        if (bestPatch != null)
        {
            bestPatchPopulation = results.GetPopulationInPatches(playerSpeciesNew)
                .FirstOrDefault(p => p.Key == bestPatch).Value;
        }

        CreateAutoEvoPredictionDetailsText(results.GetPatchEnergyResults(playerSpeciesNew),
            playerSpeciesOriginal.GetDisplayName(useBbCode: true), playerSpeciesNew is MicrobeSpecies);

        UpdateAutoEvoPredictionTranslations();

        if (Visible)
        {
            UpdateAutoEvoPredictionDetailsText();
        }
    }

    /// <summary>
    ///   Called by the host at its original translation callback position, before child indicators refresh.
    /// </summary>
    public void OnTranslationsChanged()
    {
        if (editedClade != null && forecastPatch != null)
        {
            chart.Display(editedClade, forecastPatch);
        }
        else
        {
            UpdateAutoEvoPredictionTranslations();
        }

        UpdateAutoEvoPredictionDetailsText();
    }

    private static LocalizedString GetFoodSourceLabel(LocalizedString source, Patch patch)
    {
        // Keep the representative link used in the energy ledger and lab unchanged.
        if (source.TranslationKey == "PREDATION_FOOD_SOURCE")
        {
            foreach (var resident in patch.SpeciesInPatch.Keys)
            {
                if (resident is MicrobeSpecies &&
                    source.Equals(new LocalizedString("PREDATION_FOOD_SOURCE", resident.FormattedNameBbCode)))
                {
                    return new LocalizedString("PREDATION_FOOD_SOURCE", resident.GetDisplayName(useBbCode: true));
                }
            }
        }

        return source;
    }

    private void UpdateAutoEvoPredictionTranslations()
    {
        var energyFormat = Localization.Translate("ENERGY_IN_PATCH_SHORT");

        if (!string.IsNullOrEmpty(bestPatchName))
        {
            var formatted = StringUtils.ThreeDigitFormat(bestPatchEnergyGathered);

            bestPatchLabel.Text =
                energyFormat.FormatSafe(Localization.Translate(bestPatchName), formatted);
        }
        else
        {
            bestPatchLabel.Text = Localization.Translate("N_A");
        }

        if (!string.IsNullOrEmpty(worstPatchName))
        {
            var formatted = StringUtils.ThreeDigitFormat(worstPatchEnergyGathered);

            worstPatchLabel.Text =
                energyFormat.FormatSafe(Localization.Translate(worstPatchName), formatted);
        }
        else
        {
            worstPatchLabel.Text = Localization.Translate("N_A");
        }
    }

    private void DummyKeepTranslation()
    {
        // This keeps this translation string existing if we ever still want to use worst and best population numbers
        Localization.Translate("POPULATION_IN_PATCH_SHORT");
    }

    private void OpenAutoEvoPredictionDetails()
    {
        GUICommon.Instance.PlayButtonPressSound();

        UpdateAutoEvoPredictionDetailsText();

        autoEvoPredictionExplanationPopup.PopupCenteredShrink();

        EmitSignal(SignalName.DetailsOpened);
    }

    private void CloseAutoEvoPrediction()
    {
        GUICommon.Instance.PlayButtonPressSound();
        autoEvoPredictionExplanationPopup.Hide();
    }

    private void CreateAutoEvoPredictionDetailsText(
        Dictionary<Patch, RunResults.SpeciesPatchEnergyResults> energyResults, string playerSpeciesName,
        bool showDensity)
    {
        predictionDetailsText = new LocalizedStringBuilder(300);

        double Round(float value)
        {
            if (value > 0.0005f)
                return Math.Round(value, 3);

            // Small values can get tiny (and still be different from getting 0 energy due to fitness), so
            // this is here for that reason
            return Math.Round(value, 8);
        }

        // This loop shows all the patches the player species is in. Could perhaps just show the current one
        foreach (var energyResult in energyResults)
        {
            predictionDetailsText.Append(new LocalizedString("ENERGY_IN_PATCH_FOR",
                energyResult.Key.Name, playerSpeciesName));
            predictionDetailsText.Append('\n');

            predictionDetailsText.Append(new LocalizedString("ENERGY_SUMMARY_LINE",
                Round(energyResult.Value.TotalEnergyGathered), Round(energyResult.Value.IndividualCost),
                showDensity ? MicrobePopulation.Density(energyResult.Value.UnadjustedPopulation) :
                    MicrobePopulation.Organisms(energyResult.Value.UnadjustedPopulation)));

            predictionDetailsText.Append('\n');
            predictionDetailsText.Append('\n');

            predictionDetailsText.Append(new LocalizedString("ENERGY_SOURCES"));
            predictionDetailsText.Append('\n');

            foreach (var nicheInfo in energyResult.Value.PerNicheEnergy)
            {
                var data = nicheInfo.Value;
                var source = GetFoodSourceLabel(nicheInfo.Key, energyResult.Key);
                predictionDetailsText.Append(new LocalizedString("FOOD_SOURCE_ENERGY_INFO", source,
                    Round(data.CurrentSpeciesEnergy), Round(data.CurrentSpeciesFitness),
                    Round(data.TotalAvailableEnergy),
                    Round(data.TotalFitness)));
                predictionDetailsText.Append('\n');
            }

            predictionDetailsText.Append('\n');
        }
    }

    private void UpdateAutoEvoPredictionDetailsText()
    {
        if (editedClade != null && forecastPatch != null && predictionResults != null)
        {
            var text = new StringBuilder();
            text.AppendLine(Localization.Translate("CLADE_FORECAST_HELP")).AppendLine();
            text.Append(Localization.Translate("WORLD")).Append("   ");
            text.AppendLine(MicrobePopulation.Mean(predictionResults.GetGlobalPopulation(editedClade.Species))
                .ToString());
            text.AppendLine();
            CladePredictionChart.Describe(text, editedClade, forecastPatch);
            foreach (var patch in editedClade.EnergyResults.Keys.OrderBy(p => p.ID))
            {
                if (patch == forecastPatch)
                    continue;

                text.AppendLine();
                CladePredictionChart.Describe(text, editedClade, patch);
            }

            autoEvoPredictionExplanationLabel.ExtendedBbcode = text.ToString();
            return;
        }

        autoEvoPredictionExplanationLabel.ExtendedBbcode = predictionDetailsText != null ?
            predictionDetailsText.ToString() :
            Localization.Translate("NO_DATA_TO_SHOW");
    }

    private void OnMicheViewRequested()
    {
        GUICommon.Instance.PlayButtonPressSound();

        if (predictionResults == null)
        {
            GD.PrintErr("Missing prediction results, can't show the popup");
            return;
        }

        var context = getMicheContext();
        micheViewer.ShowResults(context.Patch, predictionResults, context.Settings);

        autoEvoPredictionExplanationPopup.Hide();
    }
}
