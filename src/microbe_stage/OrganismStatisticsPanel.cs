using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Godot;
using Systems;

/// <summary>
///   Displays organism statistics calculated by an editor component
/// </summary>
public partial class OrganismStatisticsPanel : PanelContainer
{
    [Export]
    [ExportCategory("Configuration")]
    public bool IsMulticellularEditor;

    [Export]
    public bool ShowHealthStat;

    [Export]
    public bool ShowArmorStat;

    [Export]
    public bool ShowSizeStat;

    [Export]
    public bool ShowStorageStat;

    [Export]
    public bool ShowSpeedStat;

    [Export]
    public bool ShowRotationSpeedStat;

    [Export]
    public bool ShowDigestionSpeedStat;

    [Export]
    public bool ShowDigestionEfficiencyStat;

    [Export]
    public bool ShowATPBalanceBars;

    [Export]
    public bool ShowOrganellesCostStat;

#pragma warning disable CA2213

    [Export]
    public LabelSettings ATPBalanceNormalText = null!;

    [Export]
    public LabelSettings ATPBalanceNotEnoughText = null!;

#pragma warning restore CA2213

    private readonly StringBuilder atpToolTipTextBuilder = new();

    private readonly ATPComparer atpComparer = new();

#pragma warning disable CA2213

    [Export]
    [ExportCategory("Internal")]
    private CellStatsIndicator sizeLabel = null!;

    [Export]
    private CellStatsIndicator speedLabel = null!;

    [Export]
    private CellStatsIndicator rotationSpeedLabel = null!;

    [Export]
    private CellStatsIndicator hpLabel = null!;

    [Export]
    private CellStatsIndicator armorLabel = null!;

    [Export]
    private CellStatsIndicator storageLabel = null!;

    [Export]
    private CellStatsIndicator digestionSpeedLabel = null!;

    [Export]
    private CellStatsIndicator digestionEfficiencyLabel = null!;

    [Export]
    private CellStatsIndicator ammoniaCostLabel = null!;

    [Export]
    private CellStatsIndicator phosphatesCostLabel = null!;

    [Export]
    private Control digestionStatsSeparator = null!;

    [Export]
    private Label generationLabel = null!;

    [Export]
    private Control atpBalancePanel = null!;

    [Export]
    private Control atpBalanceBarContainer = null!;

    [Export]
    private Label atpBalanceLabel = null!;

    [Export]
    private Label atpProductionLabel = null!;

    [Export]
    private Label atpConsumptionLabel = null!;

    [Export]
    private SegmentedBar atpProductionBar = null!;

    [Export]
    private SegmentedBar atpConsumptionBar = null!;

    [Export]
    private CompoundBalanceDisplay compoundBalance = null!;

    [Export]
    private CompoundStorageStatistics compoundStorageLastingTimes = null!;

    [Export]
    private CustomRichTextLabel notEnoughStorageWarning = null!;

    [Export]
    private CheckBox calculateBalancesAsIfDay = null!;

    [Export]
    private CheckBox calculateBalancesWhenMoving = null!;

    [Export]
    private Button processListButton = null!;

    [Export]
    private Label titleLabel = null!;

    [Export]
    private Label specializationValueLabel = null!;

    [Export]
    private Label specializationTitleLabel = null!;

    [Export]
    private Control specializationPosition = null!;

    [Export]
    private Control sizePenaltyContainer = null!;

    [Export]
    private Label sizePenaltyValueLabel = null!;

    [Export]
    private Label sizePenaltyTitleLabel = null!;

    [Export]
    private ScrollContainer mainScrollContainer = null!;

    [Export]
    [ExportCategory("Other Editor Parts")]
    private ProcessList processList = null!;

    [Export]
    private CustomWindow processListWindow = null!;

    [Export]
    private LightConfigurationPanel lightConfigurationPanel = null!;

    private EditorMaintenanceReadout? maintenanceReadout;
#pragma warning restore CA2213

    private LightLevelOption selectedLightLevelOption = LightLevelOption.Current;

    private EnergyBalanceInfoFull? energyBalanceInfo;

    private StorageValueBreakdown? storageValueBreakdown;

    [Signal]
    public delegate void OnLightLevelChangedEventHandler(int option);

    [Signal]
    public delegate void OnEnergyBalanceOptionsChangedEventHandler();

    [Signal]
    public delegate void OnResourceLimitingModeChangedEventHandler();

    public TutorialState? TutorialState { get; set; }

    public BalanceDisplayType BalanceDisplayType => compoundBalance.CurrentDisplayType;

    public CompoundAmountType CompoundAmountType => calculateBalancesAsIfDay.ButtonPressed ?
        CompoundAmountType.Biome :
        CompoundAmountType.Current;

    public ResourceLimitingMode ResourceLimitingMode { get; set; }

    public bool CalculateBalancesWhenMoving => calculateBalancesWhenMoving.ButtonPressed;

    public override void _Ready()
    {
        base._Ready();

        atpProductionBar.SelectedType = SegmentedBar.Type.ATP;
        atpProductionBar.IsProduction = true;
        atpConsumptionBar.SelectedType = SegmentedBar.Type.ATP;

        UpdateStatVisibility();
        UpdateATPBalanceText();

        UpdateStageDependentText();
    }

    public void OnTranslationsChanged()
    {
        if (energyBalanceInfo != null)
        {
            UpdateEnergyBalance(energyBalanceInfo);
        }

        if (storageValueBreakdown != null)
        {
            UpdateStorage(storageValueBreakdown);
        }

        UpdateStageDependentText();
    }

    public void UpdateStatVisibility()
    {
        hpLabel.Visible = ShowHealthStat;
        armorLabel.Visible = ShowArmorStat;
        sizeLabel.Visible = ShowSizeStat;
        storageLabel.Visible = ShowStorageStat;

        speedLabel.Visible = ShowSpeedStat;
        rotationSpeedLabel.Visible = ShowRotationSpeedStat;

        UpdateDigestionVisibility(true);

        atpBalanceBarContainer.Visible = ShowATPBalanceBars;

        ammoniaCostLabel.Visible = ShowOrganellesCostStat;
        phosphatesCostLabel.Visible = ShowOrganellesCostStat;
    }

    public void UpdateSpecialization(float specializationFactor, int maxOrganelles, string mostCommonOrganelle)
    {
        var bonusStr = CalculateAndShowBonusStr(specializationFactor);

        var tooltip = Localization.Translate("CELL_SPECIALIZATION_TOOLTIP").FormatSafe(bonusStr, maxOrganelles,
            mostCommonOrganelle, Constants.CELL_SPECIALIZATION_STRENGTH_FULL_AT);

        specializationValueLabel.ThriveTooltip = tooltip;
        specializationTitleLabel.ThriveTooltip = tooltip;
    }

    public void UpdateCellBodyPlanSpecialization(float averageSpecializationFactor, int cellCount,
        float maxSpecialization, string mostSpecializedCellName)
    {
        var bonusStr = CalculateAndShowBonusStr(averageSpecializationFactor);

        var tooltip = Localization.Translate("CELL_LAYOUT_AVERAGE_SPECIALIZATION_TOOLTIP").FormatSafe(bonusStr,
            cellCount, Math.Round((maxSpecialization - 1) * 100, 1), mostSpecializedCellName);

        specializationValueLabel.ThriveTooltip = tooltip;
        specializationTitleLabel.ThriveTooltip = tooltip;
    }

    /// <summary>
    ///   Updates the organism-wide size penalty display
    /// </summary>
    /// <param name="sizePenaltyMultiplier">
    ///   The penalty multiplier, see
    ///   <see cref="CellBodyPlanInternalCalculations.CalculateSizePenaltyMultiplier(int, float)"/>
    /// </param>
    /// <param name="totalHexCount">The total hex count of the organism the penalty is from</param>
    public void UpdateSizePenalty(float sizePenaltyMultiplier, int totalHexCount)
    {
        var penalty = Math.Round((1 - sizePenaltyMultiplier) * 100, 1);

        // In the multicellular editor this is always shown, elsewhere this is hidden until the penalty applies to
        // not overwhelm new players with extra information
        sizePenaltyContainer.Visible = IsMulticellularEditor || penalty > 0;

        var penaltyStr = Localization.Translate("PERCENTAGE_VALUE")
            .FormatSafe(penalty.ToString(CultureInfo.CurrentCulture));

        sizePenaltyValueLabel.Text = penalty > 0 ? "-" + penaltyStr : penaltyStr;

        var tooltip = Localization.Translate("ORGANISM_SIZE_PENALTY_TOOLTIP").FormatSafe(penaltyStr, totalHexCount,
            Constants.ORGANISM_SIZE_PENALTY_FREE_HEXES);

        sizePenaltyValueLabel.ThriveTooltip = tooltip;
        sizePenaltyTitleLabel.ThriveTooltip = tooltip;
    }

    public void HideSizePenalty()
    {
        sizePenaltyContainer.Visible = false;
    }

    public void SendObjectsToTutorials(TutorialState tutorial, MicrobeEditorTutorialGUI gui)
    {
        tutorial.AtpBalanceIntroduction.ATPBalanceBarControl = atpBalancePanel;
        tutorial.CompoundBalancesTutorial.CompoundBalanceControl = compoundBalance;

        tutorial.MicrobeSpecializationTutorial.SpecializationDisplayControl = specializationPosition;
        tutorial.MicrobeSpecializationTutorial.SpecializationContainer = mainScrollContainer;
    }

    public void UpdateEnergyBalance(EnergyBalanceInfoFull energyBalance)
    {
        energyBalanceInfo = energyBalance;
        maintenanceReadout?.UpdateMaintenance(energyBalance.Maintenance);

        UpdateATPBalanceText();

        atpProductionLabel.Text = string.Format(CultureInfo.CurrentCulture, "{0:F1}", energyBalance.TotalProduction);
        atpConsumptionLabel.Text = string.Format(CultureInfo.CurrentCulture, "{0:F1}", energyBalance.TotalConsumption);

        float maxValue = Math.Max(energyBalance.TotalConsumption, energyBalance.TotalProduction);
        atpProductionBar.MaxValue = maxValue;
        atpConsumptionBar.MaxValue = maxValue;

        atpProductionBar.UpdateAndMoveBars(SortBarData(energyBalance.Production));
        atpConsumptionBar.UpdateAndMoveBars(SortBarData(energyBalance.Consumption));

        UpdateEnergyBalanceToolTips(energyBalance);
    }

    public void UpdateEnergyBalanceToolTips(EnergyBalanceInfoFull energyBalance)
    {
        var simulationParameters = SimulationParameters.Instance;

        foreach (var subBar in atpProductionBar.SubBars)
        {
            var tooltip = ToolTipManager.Instance.GetToolTip(subBar.Name, "processesProduction");

            if (tooltip == null)
                throw new InvalidOperationException("Could not find process production tooltip");

            subBar.RegisterToolTipForControl(tooltip, true);

            // Show required compounds for this process
            Dictionary<Compound, float>? requiredCompounds = null;

            if (energyBalance.ProductionRequiresCompounds != null)
            {
                energyBalance.ProductionRequiresCompounds.TryGetValue(subBar.Name, out requiredCompounds);
            }
            else
            {
                GD.PrintErr("Tracking for used compounds for energy not set up");
            }

            atpToolTipTextBuilder.Clear();
            atpToolTipTextBuilder.Append(Localization.Translate("ENERGY_BALANCE_TOOLTIP_PRODUCTION").FormatSafe(
                SimulationParameters.Instance.GetOrganelleType(subBar.Name).Name,
                Math.Round(energyBalance.Production[subBar.Name], 3)));

            AppendBreakdownToTooltip(atpToolTipTextBuilder, energyBalance.Production[subBar.Name],
                energyBalance.SpecializationFactor, 3, false);

            var includedRequirement = false;

            if (requiredCompounds is { Count: > 0 })
            {
                var translationFormat = Localization.Translate("ENERGY_BALANCE_REQUIRED_COMPOUND_LINE");

                foreach (var requiredCompound in requiredCompounds)
                {
                    var compound = simulationParameters.GetCompoundDefinition(requiredCompound.Key);

                    // Don't show environmental compounds as the player doesn't need to worry about having those to be
                    // able to generate ATP
                    if (compound.IsEnvironmental)
                        continue;

                    // If this is the first compound we're adding, add the "While consuming:" label
                    if (!includedRequirement)
                    {
                        atpToolTipTextBuilder.Append('\n');
                        atpToolTipTextBuilder.Append(Localization.Translate("WHILE_CONSUMING_COLON"));
                        includedRequirement = true;
                    }

                    atpToolTipTextBuilder.Append('\n');
                    atpToolTipTextBuilder.Append(translationFormat.FormatSafe(compound.Name,
                        Math.Round(requiredCompound.Value, 2)));
                    AppendBreakdownToTooltip(atpToolTipTextBuilder, requiredCompound.Value,
                        energyBalance.SpecializationFactor, 2, true);
                }
            }

            tooltip.Description = atpToolTipTextBuilder.ToString();
        }

        foreach (var subBar in atpConsumptionBar.SubBars)
        {
            var tooltip = ToolTipManager.Instance.GetToolTip(subBar.Name, "processesConsumption");

            if (tooltip == null)
                throw new InvalidOperationException("Could not find process consumption tooltip");

            subBar.RegisterToolTipForControl(tooltip, true);

            string displayName;

            switch (subBar.Name)
            {
                case EnergyBalanceInfoFull.OSMOREGULATION_KEY:
                {
                    tooltip.Description = MaintenanceDisplay.Describe(energyBalance.Maintenance);
                    continue;
                }

                case EnergyBalanceInfoFull.BASE_MOVEMENT_KEY:
                {
                    displayName = Localization.Translate("BASE_MOVEMENT");
                    break;
                }

                default:
                {
                    displayName = SimulationParameters.Instance.GetOrganelleType(subBar.Name).Name;
                    break;
                }
            }

            tooltip.Description = Localization.Translate("ENERGY_BALANCE_TOOLTIP_CONSUMPTION")
                .FormatSafe(displayName, Math.Round(energyBalance.Consumption[subBar.Name], 3));
        }
    }

    public void UpdateCompoundBalances(Dictionary<Compound, CompoundBalance> balances,
        HashSet<Compound> dayNightVaryingCompoundProductions, float warningTime)
    {
        compoundBalance.UpdateBalances(balances, dayNightVaryingCompoundProductions, warningTime);
    }

    public void UpdateCompoundLastingTimes(Dictionary<Compound, CompoundBalance> normalBalance,
        Dictionary<Compound, CompoundBalance> nightBalance, float nominalStorage,
        Dictionary<Compound, float> specificStorages, float warningTime, float fillingUpTime,
        HashSet<Compound> compoundsThatWarnFillTime)
    {
        compoundStorageLastingTimes.UpdateStorage(normalBalance, nightBalance, nominalStorage, specificStorages,
            warningTime, fillingUpTime, compoundsThatWarnFillTime, notEnoughStorageWarning);
    }

    public void RegisterTooltips()
    {
        digestionEfficiencyLabel.RegisterToolTipForControl("digestionEfficiencyDetails", "editor");
        storageLabel.RegisterToolTipForControl("storageDetails", "editor");

        if (!IsMulticellularEditor)
        {
            atpBalanceLabel.ThriveTooltip = Localization.Translate("ATP_BALANCE_TOOLTIP");
        }
        else
        {
            atpBalanceLabel.ThriveTooltip = Localization.Translate("ATP_BALANCE_TOOLTIP_MULTICELLULAR");
        }
    }

    public void UpdateSize(float size)
    {
        sizeLabel.Value = size;
    }

    public void UpdateGeneration(int generation)
    {
        generationLabel.Text = generation.ToString(CultureInfo.CurrentCulture);
    }

    public void UpdateSpeed(float speed)
    {
        speedLabel.Value = (float)Math.Round(MicrobeInternalCalculations.SpeedToUserReadableNumber(speed), 1);
    }

    public void UpdateRotationSpeed(float speed)
    {
        rotationSpeedLabel.Value = (float)Math.Round(
            MicrobeInternalCalculations.RotationSpeedToUserReadableNumber(speed), 1);
    }

    public void UpdateHitpoints(float hp)
    {
        hpLabel.Value = MathF.Round(hp, 1);
        maintenanceReadout?.UpdateHealth(hp);
    }

    public void UpdateArmorPoints(int points)
    {
        armorLabel.Value = points;
    }

    public void UpdateStorage(StorageValueBreakdown storage)
    {
        storageValueBreakdown = storage;

        // Storage values can be as low as 0.25 so 2 decimals are needed
        storageLabel.Value = MathF.Round(storage.NominalStorage.Total, 2);

        var tooltip = ToolTipManager.Instance.GetToolTip("storageDetails", "editor");
        var description = new StringBuilder();
        if (storage.BacterialGeometry is { } geometry && !IsMulticellularEditor)
        {
            description.Append(Localization.Translate("BACTERIAL_STORAGE_TOOLTIP"));
            description.Append('\n');
            var atp = SimulationParameters.GetCompound(Compound.ATP);
            description.Append(atp.Name).Append("  ").Append(Math.Round(storage.NominalStorage.Total, 3));
            description.Append("  (").Append(Math.Round(
                atp.Physical.DissolvedMillimolar(storage.NominalStorage.Total, geometry), 2)).Append(" mM)");

            foreach (var (id, offset) in storage.SpecificStorage)
            {
                var compound = SimulationParameters.GetCompound(id);
                var profile = compound.BacterialStorage!;
                description.Append('\n').Append(compound.Name).Append("  ");
                description.Append(Math.Round(storage.NominalStorage.Total + offset.Total, 3));
                if (profile.ReserveAttomoles <= 0)
                    continue;

                double dissolved = profile.DissolvedCapacityAttomoles(geometry, storage.StorageFactor);
                double reserve = compound.Physical.ToAttomoles(storage.NominalStorage.Total + offset.Total) - dissolved;
                description.Append("  ").Append(Localization.Translate("BACTERIAL_STORAGE_POOLS")
                    .FormatSafe(Math.Round(dissolved, 3), Math.Round(reserve, 3)));
            }

            tooltip?.Description = description.ToString();
            return;
        }

        description.Append(Localization.Translate("CELL_STAT_STORAGE_TOOLTIP"));

        var totalText = Localization.Translate("STANDARD_COLON_VALUE");
        description.Append("\n\n");
        description.Append(totalText.FormatSafe(Math.Round(storage.NominalStorage.Total, 2)));

        AppendBreakdownToTooltip(description, storage.NominalStorage, 2, true);

        var simulationParameters = SimulationParameters.Instance;

        foreach (var entry in storage.SpecificStorage)
        {
            var totalSpecificStorage = ValueBreakdown.Add(entry.Value, storage.NominalStorage);

            description.Append('\n');
            description.Append(Localization.Translate(simulationParameters.GetCompoundDefinition(entry.Key).Name));
            description.Append(": ");
            description.Append(Math.Round(totalSpecificStorage.Total, 2).ToString(CultureInfo.CurrentCulture));
            AppendBreakdownToTooltip(description, totalSpecificStorage, 2, true);
        }

        tooltip?.Description = description.ToString();
    }

    public void UpdateDigestionVisibility(bool canEngulf)
    {
        digestionSpeedLabel.Visible = canEngulf && ShowDigestionSpeedStat;
        digestionEfficiencyLabel.Visible = canEngulf && ShowDigestionEfficiencyStat;
        digestionStatsSeparator.Visible =
            digestionSpeedLabel.Visible || digestionEfficiencyLabel.Visible || ShowSizeStat;
    }

    public void UpdateTotalDigestionSpeed(float speed)
    {
        digestionSpeedLabel.Format = Localization.Translate("DIGESTION_SPEED_VALUE");
        digestionSpeedLabel.Value = (float)Math.Round(speed, 2);
    }

    public void UpdateDigestionEfficiencies(Dictionary<Enzyme, float> efficiencies)
    {
        if (efficiencies.Count == 1)
        {
            digestionEfficiencyLabel.Format = Localization.Translate("PERCENTAGE_VALUE");
            digestionEfficiencyLabel.Value = (float)Math.Round(efficiencies.First().Value * 100, 2);
        }
        else
        {
            digestionEfficiencyLabel.Format = Localization.Translate("MIXED_DOT_DOT_DOT");

            // Set this to a value hero to fix the up/down arrow
            // Using sum makes the arrow almost always go up, using average makes the arrow almost always point down...
            // digestionEfficiencyLabel.Value = efficiencies.Select(e => e.Value).Average() * 100;
            digestionEfficiencyLabel.Value = efficiencies.Select(e => e.Value).Sum() * 100;
        }

        var description = new LocalizedStringBuilder(100);

        bool first = true;

        foreach (var enzyme in efficiencies)
        {
            if (!first)
                description.Append("\n");

            first = false;

            description.Append(enzyme.Key.Name);
            description.Append(": ");
            description.Append(new LocalizedString("PERCENTAGE_VALUE", (float)Math.Round(enzyme.Value * 100, 2)));
        }

        var tooltip = ToolTipManager.Instance.GetToolTip("digestionEfficiencyDetails", "editor");
        if (tooltip != null)
        {
            tooltip.Description = description.ToString();
        }
        else
        {
            GD.PrintErr("Can't update digestion efficiency tooltip");
        }
    }

    public void UpdateOrganellesCost(int ammoniaCost, int phosphatesCost)
    {
        ammoniaCostLabel.Value = ammoniaCost;
        phosphatesCostLabel.Value = phosphatesCost;
    }

    public void EnableProcessInspection(Action<int> inspect)
    {
        processList.InspectProcess = (_, index) => inspect(index);
    }

    public void UpdateProcessList(List<ProcessSpeedInformation> processInfo)
    {
        processList.ProcessesToShow = processInfo;
    }

    public void UpdateLightSelectionPanelVisibility(bool hasDayAndNight)
    {
        lightConfigurationPanel.Visible = hasDayAndNight;

        // When not in a patch with light, hide the useless always day selector
        if (!hasDayAndNight)
        {
            calculateBalancesAsIfDay.ButtonPressed = false;
            calculateBalancesAsIfDay.Visible = false;
        }
        else
        {
            calculateBalancesAsIfDay.Visible = true;
        }
    }

    public void ApplyLightLevelSelection()
    {
        calculateBalancesAsIfDay.Disabled = false;

        lightConfigurationPanel.ApplyLightLevelSelection(selectedLightLevelOption);

        // Show the selected light level
        switch (selectedLightLevelOption)
        {
            case LightLevelOption.Day:
            {
                calculateBalancesAsIfDay.ButtonPressed = true;
                calculateBalancesAsIfDay.Disabled = true;
                break;
            }

            case LightLevelOption.Night:
            {
                calculateBalancesAsIfDay.ButtonPressed = false;
                calculateBalancesAsIfDay.Disabled = true;
                break;
            }

            case LightLevelOption.Average:
            {
                calculateBalancesAsIfDay.ButtonPressed = false;
                break;
            }

            case LightLevelOption.Current:
            {
                break;
            }

            default:
                throw new Exception("Invalid light level option");
        }

        EmitSignal(SignalName.OnLightLevelChanged, (int)selectedLightLevelOption);
    }

    internal void EnableMaintenanceReadout(EditorMaintenanceReadout readout, LabelSettings body, LabelSettings reading)
    {
        maintenanceReadout = readout;
        readout.Attach(atpBalanceBarContainer, hpLabel, body, reading);
    }

    /// <summary>
    ///   Bind the current rows to installed systems. A group has one card even if several copies
    ///   contribute to the same reading or different copies use different reactions.
    /// </summary>
    internal void AddContributorLinks(EditorHoverLinks links, BacterialSystemsPanel systems,
        (float Body, float Motors) thrust)
    {
        var membrane = systems.Membrane;
        var volume = membrane.Volume;
        links.AddModifier(membrane, hpLabel, false, membrane.Fluidity);

        // Thrust is combined by movement category. Avoid attributing the whole motor term to
        // each card if a mod introduces several distinct types of swimming motor.
        bool splitThrust = systems.Installed.Count(group => group.Copies[0].Definition.HasMovementComponent) <= 1;
        if (splitThrust)
        {
            links.Add(membrane, speedLabel, thrust.Body, membrane.Fluidity);
        }
        else
        {
            links.AddModifier(membrane, speedLabel, true, membrane.Fluidity);
        }

        if (!systems.HexMode)
        {
            // Greater volume increases inertia. This is a penalty to displayed turning speed,
            // even though the underlying calculation returns the time taken to turn.
            links.AddModifier(membrane, rotationSpeedLabel, false, volume);
            links.AddModifier(membrane, speedLabel, false, volume);
            links.Add(membrane, sizeLabel, 1, volume);
            links.Add(membrane, storageLabel, 1, volume);
            AddConsumption(membrane, EnergyBalanceInfoFull.BASE_MOVEMENT_KEY, 1, volume);

            // The cardless cytoplasm has construction and upkeep costs even if its reactions are blocked.
            if (systems.Cytoplasm is { } anchor)
            {
                AddSystemLinks(membrane, anchor.Definition, BacterialExpression.Construction(anchor),
                    BacterialExpression.Maintenance(anchor), volume);
                var processes = ProcessSystem.GetOrganelleProcesses(anchor);
                AddProcessLinks(membrane, anchor.Definition.InternalName,
                    processes.TrueForAll(p => p.Process.ScalesWithCytoplasm) ? volume : null);
            }
        }

        foreach (var (card, copies) in systems.Installed)
        {
            var definition = copies[0].Definition;
            if (definition.WallThicknessSlider is { } wall)
                links.Add(card, armorLabel, wall.WallArmorPoints(wall.Level(copies[0].Upgrades)));

            if (definition.HasMovementComponent)
            {
                if (splitThrust)
                {
                    links.Add(card, speedLabel, thrust.Motors);
                }
                else
                {
                    links.AddModifier(card, speedLabel, true);
                }
            }

            if (systems.HexMode ? definition.HasCiliaComponent : definition.HasMovementComponent)
                links.AddModifier(card, rotationSpeedLabel, true);

            if (definition.HasLysosomeComponent)
            {
                links.Add(card, digestionSpeedLabel, copies.Count);
                links.Add(card, digestionEfficiencyLabel, copies.Count);
            }

            float maintenance = copies.Sum(BacterialExpression.Maintenance);
            if (systems.HexMode)
            {
                links.Add(card, sizeLabel, definition.HexCount * copies.Count);
                links.Add(card, storageLabel,
                    copies.Sum(copy => MicrobeInternalCalculations.GetNominalCapacityForOrganelle(copy, 1)));
                AddConsumption(card, EnergyBalanceInfoFull.BASE_MOVEMENT_KEY, maintenance);
            }

            AddSystemLinks(card, definition, copies.Sum(BacterialExpression.Construction), maintenance);
            AddProcessLinks(card, definition.InternalName);
        }

        void AddSystemLinks(Control card, OrganelleDefinition definition, float construction, float upkeep,
            Control? setting = null)
        {
            // Match CalculateOrganellesCosts before rounding and split whole-cell maintenance
            // in proportion to each system's share of the bill.
            var composition = definition.InitialComposition;
            links.Add(card, ammoniaCostLabel, composition.GetValueOrDefault(Compound.Ammonia) * construction,
                setting, lowerIsBetter: true);
            links.Add(card, phosphatesCostLabel, composition.GetValueOrDefault(Compound.Phosphates) * construction,
                setting, lowerIsBetter: true);
            if (energyBalanceInfo is { Maintenance: var maintenance } && maintenance.Base.Total > 0)
            {
                // Organic transport also scales with volume. Its separate charge is unmodified.
                float transport = maintenance.OrganicTransport;
                float adjusted = upkeep / maintenance.Base.Total * (maintenance.Total - transport);
                if (card == membrane)
                    adjusted += transport;

                AddConsumption(card, EnergyBalanceInfoFull.OSMOREGULATION_KEY, adjusted, setting);
            }
        }

        void AddProcessLinks(Control card, string key, Control? setting = null)
        {
            if (energyBalanceInfo != null && atpProductionBar.FindBar(key) is { } production)
            {
                links.Add(card, production, 1, setting,
                    energyBalanceInfo.Production[key] / atpProductionBar.MaxValue);
            }

            AddConsumption(card, key, 1, setting);

            foreach (var (row, balance) in compoundBalance.Readings)
                AddBalance(card, row, balance, key, setting);

            foreach (var (row, balance) in compoundStorageLastingTimes.Readings)
                AddBalance(card, row, balance, key, setting);
        }

        void AddConsumption(Control card, string key, float amount, Control? setting = null)
        {
            if (energyBalanceInfo != null && atpConsumptionBar.FindBar(key) is { } consumption)
            {
                links.Add(card, consumption, amount, setting,
                    energyBalanceInfo.Consumption[key] / atpConsumptionBar.MaxValue, lowerIsBetter: true);
            }
        }

        void AddBalance(Control card, Control row, CompoundBalance balance, string key, Control? setting)
        {
            var (produced, consumed) = balance.GetContributions(key);
            links.Add(card, row, produced, setting);
            links.Add(card, row, -consumed, setting);
        }
    }

    private void UpdateATPBalanceText()
    {
        if (energyBalanceInfo == null || energyBalanceInfo.FinalBalance > 0)
        {
            atpBalanceLabel.Text = Localization.Translate("ATP_PRODUCTION");
            atpBalanceLabel.LabelSettings = ATPBalanceNormalText;
        }
        else
        {
            atpBalanceLabel.Text = Localization.Translate("ATP_PRODUCTION") + " - " +
                Localization.Translate("ATP_PRODUCTION_TOO_LOW");
            atpBalanceLabel.LabelSettings = ATPBalanceNotEnoughText;
        }
    }

    private void UpdateStageDependentText()
    {
        if (!IsMulticellularEditor)
        {
            titleLabel.Text = Localization.Translate("ORGANISM_STATISTICS_MICROBE");
            processListButton.Text = Localization.Translate("VIEW_CELL_PROCESSES_MICROBE");
        }
        else
        {
            titleLabel.Text = Localization.Translate("ORGANISM_STATISTICS");
            processListButton.Text = Localization.Translate("VIEW_CELL_PROCESSES");
        }
    }

    private string CalculateAndShowBonusStr(float specializationFactor)
    {
        // Show the bonus as the amount that is above 1 in the factor as a multiplier of 1 does nothing and a bigger
        // value helps
        var bonus = Math.Round((specializationFactor - 1) * 100, 1);

        var bonusStr = bonus.ToString(CultureInfo.CurrentCulture);
        if (bonus >= 1)
        {
            specializationValueLabel.Text = "+" + Localization.Translate("PERCENTAGE_VALUE").FormatSafe(bonusStr);
        }
        else
        {
            specializationValueLabel.Text = Localization.Translate("PERCENTAGE_VALUE").FormatSafe(bonusStr);
        }

        return bonusStr;
    }

    private void OnCompoundBalanceTypeChanged(BalanceDisplayType newType)
    {
        _ = newType;

        EmitSignal(SignalName.OnEnergyBalanceOptionsChanged);
    }

    private void OnBalanceShowOptionsChanged(bool pressed)
    {
        _ = pressed;

        EmitSignal(SignalName.OnEnergyBalanceOptionsChanged);
    }

    private void SelectATPBalanceMode(int index)
    {
        ResourceLimitingMode = (ResourceLimitingMode)index;

        EmitSignal(SignalName.OnResourceLimitingModeChanged);
    }

    private void OnProcessListButtonClicked()
    {
        GUICommon.Instance.PlayButtonPressSound();
        processListWindow.Visible = !processListWindow.Visible;
    }

    private void OnLightLevelButtonPressed(int option)
    {
        GUICommon.Instance.PlayButtonPressSound();

        var selection = (LightLevelOption)option;

        selectedLightLevelOption = selection;

        ApplyLightLevelSelection();
    }

    private List<KeyValuePair<string, float>> SortBarData(Dictionary<string, float> bar)
    {
        return bar.OrderBy(i => i.Key, atpComparer).ToList();
    }

    private void AppendBreakdownToTooltip(StringBuilder stringBuilder, float totalValue, float specializationBonus,
        int decimalPlaces, bool useIndent)
    {
        ValueBreakdown valueBreakdown = new()
        {
            Total = totalValue,
            Base = totalValue / specializationBonus,
        };
        valueBreakdown.Specialization = valueBreakdown.Total - valueBreakdown.Base;

        AppendBreakdownToTooltip(stringBuilder, valueBreakdown, decimalPlaces, useIndent);
    }

    private void AppendBreakdownToTooltip(StringBuilder stringBuilder, ValueBreakdown valueBreakdown, int decimalPlaces,
        bool useIndent)
    {
        if (Math.Abs(valueBreakdown.Specialization) < MathUtils.EPSILON)
        {
            return;
        }

        string baseText;
        string specializationText;

        // Size-related penalties can make the overall specialization effect negative, in which case a minus sign
        // needs to be shown instead of a plus.
        // In the translated text it is assumed that only size-costs can make specialization negative.
        bool negativeSpecialization = valueBreakdown.Specialization < 0;

        if (useIndent)
        {
            baseText = Localization.Translate("PLUS_FROM_BASE_VALUE_INDENTED");
            specializationText = negativeSpecialization ?
                Localization.Translate("MINUS_FROM_SPECIALIZATION_VALUE_INDENTED") :
                Localization.Translate("PLUS_FROM_SPECIALIZATION_VALUE_INDENTED");
        }
        else
        {
            baseText = Localization.Translate("PLUS_FROM_BASE_VALUE");
            specializationText = negativeSpecialization ?
                Localization.Translate("MINUS_FROM_SPECIALIZATION_VALUE") :
                Localization.Translate("PLUS_FROM_SPECIALIZATION_VALUE");
        }

        stringBuilder.Append('\n');
        stringBuilder.Append(baseText.FormatSafe(Math.Round(valueBreakdown.Base, decimalPlaces)));

        stringBuilder.Append('\n');
        stringBuilder.Append(specializationText.FormatSafe(Math.Round(Math.Abs(valueBreakdown.Specialization),
            decimalPlaces)));
    }

    private class ATPComparer : IComparer<string>
    {
        /// <summary>
        ///   Compares ATP production / consumption items
        /// </summary>
        /// <remarks>
        ///   <para>
        ///     Only works if there aren't duplicate entries of osmoregulation or baseMovement.
        ///   </para>
        /// </remarks>
        public int Compare(string? stringA, string? stringB)
        {
            if (stringA == EnergyBalanceInfoFull.OSMOREGULATION_KEY)
            {
                return -1;
            }

            if (stringB == EnergyBalanceInfoFull.OSMOREGULATION_KEY)
            {
                return 1;
            }

            if (stringA == EnergyBalanceInfoFull.BASE_MOVEMENT_KEY)
            {
                return -1;
            }

            if (stringB == EnergyBalanceInfoFull.BASE_MOVEMENT_KEY)
            {
                return 1;
            }

            return string.Compare(stringA, stringB, StringComparison.InvariantCulture);
        }
    }
}
