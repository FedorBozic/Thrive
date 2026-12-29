using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using AutoEvo;
using Godot;
using SharedBase.Archive;
using Systems;

/// <summary>
///   The cell editor component combining the organelle and other editing logic with the GUI for it
/// </summary>
public partial class CellEditorComponent :
    HexEditorComponentBase<ICellEditorData, CombinedEditorAction, EditorAction, OrganelleTemplate, CellType>,
    ICellEditorComponent, IArchiveUpdatable
{
    public const ushort SERIALIZATION_VERSION = 8;

    [Export]
    public bool IsMulticellularEditor;

    [Export]
    public bool IsMacroscopicEditor;

    /// <summary>
    ///   Temporary hex memory for use by the main thread in this component
    /// </summary>
    private readonly List<Hex> hexTemporaryMemory = new();

    private readonly List<Hex> hexTemporaryMemory2 = new();

    private readonly List<Hex> islandResults = new();
    private readonly HashSet<Hex> islandsWorkMemory1 = new();
    private readonly List<Hex> islandsWorkMemory2 = new();
    private readonly Queue<Hex> islandsWorkMemory3 = new();

    private readonly Dictionary<OrganelleDefinition, int> definitionCountWorkMemory = new();

    private readonly CellEditorStatisticsCalculator statisticsCalculator = new();
    private readonly List<ProcessInspection> processInspections = new();

    private readonly CellEditorPreview cellPreview = new();

    private readonly EditorAutoEvoPrediction autoEvoPrediction;

    private readonly List<ShaderMaterial> temporaryDisplayerFetchList = new();

    private readonly List<EditorUserOverride> ignoredEditorWarnings = new();

    private EditorReadoutStyle? readoutStyle;

#pragma warning disable CA2213

    // Selection menu tab selector buttons
    [Export]
    private Button structureTabButton = null!;

    [Export]
    private Button appearanceTabButton = null!;

    [Export]
    private Button behaviourTabButton = null!;

    [Export]
    private Button growthOrderTabButton = null!;

    [Export]
    private Button toleranceTabButton = null!;

    [Export]
    private PanelContainer structureTab = null!;

    [Export]
    private PanelContainer appearanceTab = null!;

    [Export]
    private BehaviourEditorSubComponent behaviourEditor = null!;

    [Export]
    private PanelContainer growthOrderTab = null!;

    [Export]
    private GrowthOrderPicker growthOrderGUI = null!;

    [Export]
    private TolerancesEditorSubComponent tolerancesEditor = null!;

    [Export]
    private PanelContainer toleranceTab = null!;

    [Export]
    private ToleranceWarningsPanel toleranceWarningsPanel = null!;

    private BacterialSystemsPanel? systemsPanel;
    private bool showingSystems;

    [Export]
    private VBoxContainer partsSelectionContainer = null!;

    [Export]
    private PackedScene membraneListScene = null!;

    [Export]
    private Control organelleSuggestionLoadingIndicator = null!;

    [Export]
    private Label organelleSuggestionLabel = null!;

    [Export]
    private EditorAutoEvoPredictionPanel autoEvoPredictionPanel = null!;

    [Export]
    private Slider rigiditySlider = null!;

    [Export]
    private Control morphologyPanel = null!;

    private BacterialFormSelector formSelector = null!;
    private Slider growthSlider = null!;
    private Slider transportSlider = null!;
    private TransportControl ammoniaTransport = null!;
    private TransportControl phosphateTransport = null!;
    private TransportControl otherTransport = null!;
    private Slider organicSlider = null!;
    private Label organicValue = null!;
    private Slider hydrolaseSlider = null!;
    private Label hydrolaseValue = null!;
    private Label growthValue = null!;
    private Label transportValue = null!;
    private Label metabolismValue = null!;
    private Label interiorValue = null!;
    private Label surfaceValue = null!;
    private Label enzymeValue = null!;

    [Export]
    private ColorRect membraneColour = null!;

    [Export]
    private CustomConfirmationDialog negativeAtpPopup = null!;

    [Export]
    private CustomConfirmationDialog pendingEndosymbiosisPopup = null!;

    [Export]
    private CustomConfirmationDialog organismMembraneChangePopup = null!;

    [Export]
    private Button endosymbiosisButton = null!;

    [Export]
    private EndosymbiosisPopup endosymbiosisPopup = null!;

    [Export]
    private OrganellePopupMenu organelleMenu = null!;

    [Export]
    private OrganelleUpgradeGUI organelleUpgradeGUI = null!;

    [Export]
    private CheckBox showGrowthOrderCoordinates = null!;

    [Export]
    private OrganismStatisticsPanel organismStatisticsPanel = null!;

    [Export]
    private Control rightPanel = null!;

    [Export]
    private ScrollContainer rightPanelScrollContainer = null!;

    [Export]
    private Control bottomRightPanel = null!;

    private PackedScene organelleSelectionButtonScene = null!;

    private PackedScene undiscoveredOrganellesScene = null!;

    private PackedScene undiscoveredOrganellesTooltipScene = null!;

    [Export]
    private AnimationPlayer tutorialAnimationPlayer = null!;
#pragma warning restore CA2213

    private OrganelleDefinition nucleus = null!;
    private OrganelleDefinition bindingAgent = null!;

    private OrganelleDefinition cytoplasm = null!;
    private OrganelleDefinition chemoSynthesizingProteins = null!;

    private EnergyBalanceInfoFull? energyBalanceInfo;

    private StorageValueBreakdown? storageValueBreakdown;

    private Dictionary<OrganelleDefinition, int> tempMemory3 = new();

    private Dictionary<OrganelleDefinition, MicrobePartSelection> placeablePartSelectionElements = new();

    private Dictionary<OrganelleDefinition, MicrobePartSelection> allPartSelectionElements = new();

    private Dictionary<MembraneType, MicrobePartSelection> membraneSelectionElements = new();

    private SelectionMenuTab selectedSelectionMenuTab = SelectionMenuTab.Structure;

    private BehaviourDictionary? overwriteBehaviourForCalculations;

    private string? pendingWholeOrganismMembraneChangeTo;

    private OrganelleSuggestionCalculation? inProgressSuggestion;
    private bool suggestionDirty;
    private double suggestionStartTimer;

    private bool refreshTolerancesWarnings = true;

    /// <summary>
    ///   The new to set on the species (or cell type) after exiting (if null, no change)
    /// </summary>
    /// <remarks>
    ///   <para>
    ///     This is now nullable to make loading older saves with the new editor data structures easier
    ///   </para>
    /// </remarks>
    private string newName = "unset";

    private float rigidity;
    private MorphologySettings morphology;
    private bool draggingMorphology;
    private float fittedCameraHeight = Constants.EDITOR_DEFAULT_CAMERA_HEIGHT;

    /// <summary>
    ///   This is the container that has the edited organelles in
    ///   it. This is populated when entering and used to update the
    ///   player's species template on exit.
    /// </summary>
    private OrganelleLayout<OrganelleTemplate> editedMicrobeOrganelles = null!;

    /// <summary>
    ///   When this is true, on the next process this will handle added and removed organelles and update stats etc.
    ///   This is done to make adding a bunch of organelles at once more efficient.
    /// </summary>
    private bool organelleDataDirty = true;

    private bool microbePreviewMode;

    private bool showGrowthOrderNumbers;

    private TutorialState? tutorialState;

    private bool lightLevelChangeQueued;
    private float queuedLightFraction;

    /// <summary>
    ///   True when an organelle upgrade GUI is open and its cost is being previewed in the MP bar
    /// </summary>
    private bool organelleUpgradeCostPreviewActive;

    /// <summary>
    ///   The upgrade action that would be performed with the current settings in the organelle upgrade GUI
    /// </summary>
    private OrganelleUpgradeActionData? organelleUpgradeCostPreview;

    public CellEditorComponent()
    {
        autoEvoPrediction = new EditorAutoEvoPrediction(PrepareAutoEvoPredictionSpecies,
            species => CreateAutoEvoPredictionRun((MicrobeSpecies)species),
            () => Editor.EditedBaseSpecies, () => autoEvoPredictionPanel.ShowWaiting(),
            OnAutoEvoPredictionComplete);
    }

    public enum SelectionMenuTab
    {
        Structure,
        Membrane,
        Behaviour,
        GrowthOrder,
        Tolerance,
    }

    /// <summary>
    ///   The selected membrane rigidity
    /// </summary>
    public float Rigidity
    {
        get => rigidity;
        set
        {
            rigidity = value;

            cellPreview.ApplyRigidity(value);
        }
    }

    /// <summary>
    ///   Selected membrane type for the species
    /// </summary>
    public MembraneType Membrane { get; private set; } = null!;

    public Color Colour => CellAppearance.Calculate(editedMicrobeOrganelles.Organelles,
        editedMicrobeOrganelles.BacterialGeometry?.Shape).Colour;

    /// <summary>
    ///   The name of the organelle type that is selected to be placed
    /// </summary>
    public string? ActiveActionName
    {
        get => activeActionName;
        set
        {
            if (value != activeActionName)
            {
                TutorialState?.SendEvent(TutorialEventType.MicrobeEditorOrganelleToPlaceChanged,
                    new StringEventArgs(value), this);
            }

            activeActionName = value;
        }
    }

    public override bool CanCancelAction => base.CanCancelAction || PendingEndosymbiontPlace != null;

    public EndosymbiontPlaceActionData? PendingEndosymbiontPlace { get; protected set; }

    /// <summary>
    ///   If this is enabled, the editor will show what the edited cell would look like in the environment with
    ///   parameters set in the editor. Editing hexes is disabled during this (except undo / redo).
    /// </summary>
    public bool MicrobePreviewMode
    {
        get => microbePreviewMode;
        set
        {
            microbePreviewMode = value;

            cellPreview.SetVisibility(value);
            if (Visible)
                SetEditorWorldGuideObjectVisibility(!value);

            // Need to reapply the species as changes to it are ignored when the appearance tab is not shown
            UpdateCellVisualization();

            foreach (var hex in PlacedHexes)
                hex.Visible = !MicrobePreviewMode;

            foreach (var model in PlacedModels)
                model.Visible = !MicrobePreviewMode;
        }
    }

    /// <summary>
    ///   When enabled numbers are shown above the organelles to indicate their growth order
    /// </summary>
    public bool ShowGrowthOrder
    {
        get => showGrowthOrderNumbers;
        set
        {
            showGrowthOrderNumbers = value;

            UpdateGrowthOrderUI();
        }
    }

    public bool HasNucleus => PlacedUniqueOrganelles.Any(d => ReferenceEquals(d, nucleus));

    public override bool HasIslands => !EditingSystems &&
        editedMicrobeOrganelles.GetIslandHexes(islandResults, islandsWorkMemory1, islandsWorkMemory2,
            islandsWorkMemory3) > 0;

    /// <summary>
    ///   Number of organelles in the microbe
    /// </summary>
    public int MicrobeSize => editedMicrobeOrganelles.Organelles.Count;

    /// <summary>
    ///   Number of hexes in the microbe
    /// </summary>
    public int MicrobeHexSize
    {
        get
        {
            int result = 0;

            foreach (var organelle in editedMicrobeOrganelles.Organelles)
            {
                result += organelle.Definition.HexCount;
            }

            return result;
        }
    }

    public TutorialState? TutorialState
    {
        get => tutorialState;
        set
        {
            tutorialState = value;

            if (tutorialState != null)
                organismStatisticsPanel.TutorialState = tutorialState;
        }
    }

    /// <summary>
    ///   Needed for auto-evo prediction to be able to compare the new energy to the old energy
    /// </summary>
    public float? PreviousPlayerGatheredEnergy { get; set; }

    public IEnumerable<OrganelleDefinition> PlacedUniqueOrganelles => editedMicrobeOrganelles
        .Where(p => p.Definition.Unique)
        .Select(p => p.Definition);

    public override bool ShowFinishButtonWarning
    {
        get
        {
            if (base.ShowFinishButtonWarning)
                return true;

            if (IsNegativeAtpProduction())
                return true;

            if (HasIslands)
                return true;

            if (HasFinishedPendingEndosymbiosis)
                return true;

            return false;
        }
    }

    /// <summary>
    ///   Function to validate a new cell type name. Returns a nullable string which is the error message if the name
    ///   is invalid. If the return value is null, the name is valid.
    /// </summary>
    public Func<string, string?>? ValidateNewCellTypeName { get; set; }

    /// <summary>
    ///   True when there are pending endosymbiosis actions. Only works after the editor is fully initialized.
    /// </summary>
    public bool HasFinishedPendingEndosymbiosis =>
        Editor.EditorReady && Editor.EditedBaseSpecies.Endosymbiosis.HasCompleteEndosymbiosis();

    public override ushort CurrentArchiveVersion => SERIALIZATION_VERSION;

    public override ArchiveObjectType ArchiveObjectType =>
        (ArchiveObjectType)ThriveArchiveObjectType.CellEditorComponent;

    public bool CanBeSpecialReference => true;

    protected override bool ShowFloatingLabels => ShowGrowthOrder;

    protected override bool ForceHideHover => MicrobePreviewMode;

    protected override bool ShowActionCostWithoutHover => organelleUpgradeCostPreviewActive;

    private bool EditingSystems => systemsPanel != null && !HasNucleus && MovingPlacedHex == null;

    private float CostMultiplier =>
        (IsMulticellularEditor ? Constants.MULTICELLULAR_EDITOR_COST_FACTOR : 1.0f) *
        Editor.CurrentGame.GameWorld.WorldSettings.MPMultiplier * Editor.MutationPointCostModifier;

    public override void _Ready()
    {
        base._Ready();
        InitializeMorphologyControls();

        autoEvoPredictionPanel.ConfigureHost(finishOrNextButton,
            () => (Editor.CurrentPatch, Editor.CurrentGame.GameWorld.WorldSettings));

        // This works only after this is attached to the scene tree
        // Hidden in the Godot editor to make selecting other things easier
        organelleUpgradeGUI.Visible = true;

        // TODO: make this setting persistent from somewhere
        // showGrowthOrderCoordinates.ButtonPressed = true;
        growthOrderGUI.ShowCoordinates = showGrowthOrderCoordinates.ButtonPressed;

        nucleus = SimulationParameters.Instance.GetOrganelleType("nucleus");
        bindingAgent = SimulationParameters.Instance.GetOrganelleType("bindingAgent");

        organelleSelectionButtonScene =
            GD.Load<PackedScene>("res://src/microbe_stage/editor/MicrobePartSelection.tscn");

        undiscoveredOrganellesScene =
            GD.Load<PackedScene>("res://src/microbe_stage/organelle_unlocks/UndiscoveredOrganellesButton.tscn");
        undiscoveredOrganellesTooltipScene =
            GD.Load<PackedScene>("res://src/microbe_stage/organelle_unlocks/UndiscoveredOrganellesTooltip.tscn");

        cytoplasm = SimulationParameters.Instance.GetOrganelleType("cytoplasm");
        chemoSynthesizingProteins = SimulationParameters.Instance.GetOrganelleType("chemoSynthesizingProteins");

        ApplySelectionMenuTab();
        RegisterTooltips();
    }

    public override void _ExitTree()
    {
        StopAutoEvoPrediction();
        base._ExitTree();
    }

    public override void Init(ICellEditorData owningEditor, bool fresh)
    {
        base.Init(owningEditor, fresh);

        if (!IsMulticellularEditor && !IsMacroscopicEditor)
        {
            componentBottomLeftButtons.UseCladeName = true;
            componentBottomLeftButtons.SetNamePlaceholder(Localization.Translate("CLADE_NAME_PLACEHOLDER"),
                Localization.Translate("MICROBE_CLADE_NAME_HINT"));
        }

        if ((IsMulticellularEditor || IsMacroscopicEditor) && ValidateNewCellTypeName == null)
        {
            throw new InvalidOperationException("The new cell type name validation callback needs to be set");
        }

        if (!IsMulticellularEditor)
        {
            behaviourEditor.Init(owningEditor, fresh);
            tolerancesEditor.Init(owningEditor, fresh);
        }

        endosymbiosisButton.Visible = !IsMacroscopicEditor && SimulationParameters.Instance.GetAllOrganelles()
            .Any(o => o.EndosymbiosisUnlocks is { DisabledForGameplay: false });

        // These tooltip updates are now here as they take current effective MP costs into account to write into them
        SetupMicrobePartSelections();

        organismStatisticsPanel.EnableProcessInspection(InspectProcess);
        if (!IsMulticellularEditor && !IsMacroscopicEditor)
        {
            systemsPanel = new BacterialSystemsPanel
            {
                Visible = false,
                EnergyCostMultiplier = Editor.CurrentGame.GameWorld.WorldSettings.EnergyCostMultiplier,
            };
            structureTab.AddChild(systemsPanel);
            systemsPanel.Initialize(placeablePartSelectionElements, AddSystem, RemoveSystem, ModifyOrganelle,
                ChangeSlider, InspectSystem,
                morphologyPanel, () => ShowPartsPalette(true),
                endosymbiosisButton.Visible ? OnEndosymbiosisButtonPressed : null,
                undiscoveredOrganellesScene, undiscoveredOrganellesTooltipScene);
            systemsPanel.Membrane.Initialize(rigiditySlider, formSelector, ChangeVolume,
                level => CommitMorphology(morphology with { Composition = level }));
            appearanceTabButton.Hide();
            var back = new Button { Name = "BackToStructure", Text = "BACK" };
            var parts = partsSelectionContainer.GetParent<Control>();
            parts.AddChild(back);
            parts.MoveChild(back, 0);
            back.Pressed += () => ShowPartsPalette(false);
            readoutStyle = new EditorReadoutStyle(this, organismStatisticsPanel, autoEvoPredictionPanel);
        }

        // Visual simulation is needed very early when loading a save
        cellPreview.Initialize(Editor.RootOfDynamicallySpawned, CreatePreviewSpecies, CopyEditedPropertiesToSpecies);

        var newLayout = new OrganelleLayout<OrganelleTemplate>(OnOrganelleAdded, OnOrganelleRemoved);

        if (fresh)
        {
            editedMicrobeOrganelles = newLayout;
        }
        else
        {
            // We assume that the loaded save layout did not have anything weird set for the callbacks as we
            // do this rather than use SaveApplyHelpers
            foreach (var editedMicrobeOrganelle in editedMicrobeOrganelles)
            {
                newLayout.AddFast(editedMicrobeOrganelle, hexTemporaryMemory, hexTemporaryMemory2);
            }

            editedMicrobeOrganelles = newLayout;

            UpdateBacterialGeometry();
            if (Editor.EditedCellProperties != null)
            {
                UpdateGUIAfterLoadingSpecies(Editor.EditedBaseSpecies);
                CreateUndiscoveredOrganellesButtons();
                RefreshSystems();
                CreatePreviewMicrobeIfNeeded();
                UpdateArrow(false);
            }
            else
            {
                GD.Print("Loaded cell editor with no cell to edit set");
            }

            // Send info to the GUI about the organelle effectiveness in the current patch
            // When not loading a save, this is handled by OnEditorReady
            OnPatchDataReady();

            // Ensure the tolerance editor is set up to display current values when loading a save
            if (!IsMulticellularEditor)
            {
                tolerancesEditor.OnEditorSpeciesSetup(Editor.EditedBaseSpecies);
            }

            VerifyEditedOrganellesDoNotReferToOriginalData();
        }

        if (IsMulticellularEditor || IsMacroscopicEditor)
        {
            componentBottomLeftButtons.HandleRandomSpeciesName = false;
            componentBottomLeftButtons.UseSpeciesNameValidation = false;

            // TODO: implement random cell type name generator
            componentBottomLeftButtons.ShowRandomizeButton = false;

            componentBottomLeftButtons.SetNamePlaceholder(Localization.Translate("CELL_TYPE_NAME"));

            autoEvoPredictionPanel.Visible = false;

            // In multicellular the body plan editor handles this
            behaviourTabButton.Visible = false;
            behaviourEditor.Visible = false;
            growthOrderTab.Visible = false;
            growthOrderTabButton.Visible = false;
            toleranceTab.Visible = false;
            toleranceTabButton.Visible = false;

            // Tolerances also should be implemented as overall ones for the entire species for multicellular
        }

        UpdateMicrobePartSelections();

        // After the "if multicellular check" so the tooltip cost factors are correct
        // on changing editor types, as the tooltip manager is persistent while the game is running
        UpdateMPCost();

        // Do this here as we know the editor and hence world settings have been initialised by now
        UpdateOrganelleLAWKSettings();

        organismStatisticsPanel.UpdateLightSelectionPanelVisibility(
            Editor.CurrentGame.GameWorld.WorldSettings.DayNightCycleEnabled && Editor.CurrentPatch.HasDayAndNight);

        ApplySymmetryForCurrentOrganelle();

        if (lightLevelChangeQueued)
        {
            OnLightLevelChanged(queuedLightFraction);
        }
    }

    public override void _Process(double delta)
    {
        if (!cellPreview.IsInitialized)
            throw new InvalidOperationException("This editor component is not initialized");

        base._Process(delta);

        // To have a value available earlier, this can run even before the right tab is set
        autoEvoPrediction.Process(delta, Editor.EditorReady, IsMulticellularEditor);

        if (!Visible)
            return;

        readoutStyle?.Update(this, delta);
        var debugOverlay = DebugOverlays.Instance;

        if (debugOverlay.PerformanceMetricsVisible)
        {
            var roughCount = Editor.RootOfDynamicallySpawned.GetChildCount();
            debugOverlay.ReportEntities(roughCount);
        }

        CheckRunningSuggestion(delta);

        if (organelleDataDirty)
        {
            OnOrganellesChanged();
            organelleDataDirty = false;
        }

        // Process microbe visuals preview when it is visible
        // Init being called is checked at the start of this method
        cellPreview.ProcessIfVisible(delta, camera!.WireframeMode);

        if (refreshTolerancesWarnings)
        {
            refreshTolerancesWarnings = false;

            // Tolerances affect all the efficiency of all organelles, so we have to update this data here
            // the dataflow would be really hard to make sure no duplicate calls happen, so for now this just allows
            // duplicate calls
            CalculateOrganelleEffectivenessInCurrentPatch();

            // These are all also affected by the environmental tolerances
            CalculateEnergyAndCompoundBalance(editedMicrobeOrganelles.Organelles, Membrane);

            // Health is also affected
            UpdateStats();

            CalculateAndDisplayToleranceWarnings();
        }

        // Show the organelle that is about to be placed
        if (Editor.ShowHover && !MicrobePreviewMode)
        {
            GetMouseHex(out int q, out int r);

            OrganelleDefinition? shownOrganelle = null;

            var effectiveSymmetry = Symmetry;

            if (!CanCancelAction && ActiveActionName != null)
            {
                // Can place stuff at all?
                isPlacementProbablyValid =
                    IsValidPlacement(new OrganelleTemplate(GetOrganelleDefinition(ActiveActionName), new Hex(q, r),
                        placementRotation), true);

                shownOrganelle = SimulationParameters.Instance.GetOrganelleType(ActiveActionName);
            }
            else if (MovingPlacedHex != null)
            {
                isPlacementProbablyValid = IsMoveTargetValid(new Hex(q, r), placementRotation, MovingPlacedHex);
                shownOrganelle = MovingPlacedHex.Definition;

                if (!Settings.Instance.MoveOrganellesWithSymmetry)
                    effectiveSymmetry = HexEditorSymmetry.None;
            }
            else if (PendingEndosymbiontPlace != null)
            {
                shownOrganelle = PendingEndosymbiontPlace.PlacedOrganelle.Definition;
                isPlacementProbablyValid =
                    IsValidPlacement(new OrganelleTemplate(shownOrganelle, new Hex(q, r), placementRotation), false);

                effectiveSymmetry = HexEditorSymmetry.None;
            }

            if (shownOrganelle != null)
            {
                HashSet<(Hex Hex, int Orientation)> hoveredHexes = new();

                if (!componentBottomLeftButtons.SymmetryEnabled)
                    effectiveSymmetry = HexEditorSymmetry.None;

                RunWithSymmetry(q, r,
                    (finalQ, finalR, rotation, _) =>
                    {
                        RenderHighlightedOrganelle(finalQ, finalR, rotation, shownOrganelle, MovingPlacedHex?.Upgrades);

                        var finalHex = new Hex(finalQ, finalR);

                        // Only add unique positions so that duplicate actions are not attempted which break the MP
                        // system
                        bool exists = false;
                        foreach (var existingHex in hoveredHexes)
                        {
                            if (existingHex.Hex == finalHex)
                            {
                                exists = true;
                                break;
                            }
                        }

                        if (exists)
                            return;

                        hoveredHexes.Add((finalHex, rotation));
                    }, effectiveSymmetry);

                MouseHoverPositions = hoveredHexes.ToList();
            }
        }

        // Safety if the tutorial is disabled and some core GUI is disabled
        if (TutorialState is { Enabled: false })
        {
            if (!finishOrNextButton.Visible)
            {
                GD.Print("Restoring visibility of cell editor GUI that tutorial disabled");
                ShowStatisticsPanel(true);
                ShowConfirmButton(true);

                // Probably need to have this safety here to ensure that unintended things don't become visible in
                // multicellular
                if (!IsMulticellularEditor)
                {
                    ShowAutoEvoPredictionPanel(true);

                    growthOrderTabButton.Visible = true;
                    toleranceTabButton.Visible = true;
                    behaviourTabButton.Visible = true;
                }

                appearanceTabButton.Visible = systemsPanel == null;
            }
        }
    }

    public override void WritePropertiesToArchive(ISArchiveWriter writer)
    {
        writer.Write(SERIALIZATION_VERSION_HEX);
        base.WritePropertiesToArchive(writer);

        writer.Write(IsMulticellularEditor);

        writer.WriteObjectProperties(behaviourEditor);
        writer.WriteObjectProperties(growthOrderGUI);
        writer.WriteObjectProperties(tolerancesEditor);
        writer.Write((int)selectedSelectionMenuTab);
        writer.Write(newName);
        writer.Write(Colour);
        writer.Write(rigidity);
        morphology.Write(writer);
        writer.WriteObject(editedMicrobeOrganelles);
        writer.WriteObjectOrNull(PendingEndosymbiontPlace);

        if (IsMulticellularEditor)
        {
            // This may not be initialised
            writer.WriteObjectOrNull(Membrane);
        }
        else
        {
            writer.WriteObject(Membrane);
        }

        writer.Write(PreviousPlayerGatheredEnergy.HasValue);
        if (PreviousPlayerGatheredEnergy.HasValue)
            writer.Write(PreviousPlayerGatheredEnergy.Value);

        // TODO: do the special flags like microbe preview mode and show growth order need saving?
    }

    public override void ReadPropertiesFromArchive(ISArchiveReader reader, ushort version)
    {
        if (version is > SERIALIZATION_VERSION or <= 0)
            throw new InvalidArchiveVersionException(version, SERIALIZATION_VERSION);

        base.ReadPropertiesFromArchive(reader, reader.ReadUInt16());

        bool multicellular = reader.ReadBool();

        if (multicellular != IsMulticellularEditor)
            throw new FormatException("Read data doesn't match the editor type (multicellular mismatch)");

        reader.ReadObjectProperties(behaviourEditor);
        reader.ReadObjectProperties(growthOrderGUI);
        reader.ReadObjectProperties(tolerancesEditor);
        selectedSelectionMenuTab = (SelectionMenuTab)reader.ReadInt32();
        newName = reader.ReadString() ?? throw new NullArchiveObjectException();

        // Older editor saves stored the representative's full binomial.
        if (!multicellular && !IsMacroscopicEditor && newName.Contains(' '))
            newName = NameGenerator.CladeNameFromBinomial(newName);

        _ = reader.ReadColor(); // Legacy colour slot
        rigidity = reader.ReadFloat();
        morphology = version >= 2 ?
            MorphologySettings.Read(reader, version >= 3, version >= 4, version >= 5, version >= 6, version >= 7,
                version >= 8) :
            default;
        editedMicrobeOrganelles = reader.ReadObject<OrganelleLayout<OrganelleTemplate>>();
        PendingEndosymbiontPlace = reader.ReadObjectOrNull<EndosymbiontPlaceActionData>();

        if (multicellular)
        {
            // This may not be initialised (if this is not used, but this will be set up before this is shown)
            Membrane = reader.ReadObjectOrNull<MembraneType>()!;
        }
        else
        {
            Membrane = reader.ReadObject<MembraneType>();
        }

        if (reader.ReadBool())
        {
            PreviousPlayerGatheredEnergy = reader.ReadFloat();
        }
        else
        {
            PreviousPlayerGatheredEnergy = null;
        }
    }

    public override void OnEditorReady()
    {
        // As auto-evo results can modify the patch data, we only want to calculate the effectiveness of organelles in
        // the current patch once that data is ready (and whenever the selected patch changes of course)
        OnPatchDataReady();

        if (!Editor.IsLoadedFromSave)
        {
            if (HasNucleus)
            {
                AchievementEvents.ReportPlayerSurvivedWithNucleus();
            }

            SendChemosynthesisInfoToAchievements();
        }
    }

    [RunOnKeyDown("e_primary")]
    public override bool PerformPrimaryAction()
    {
        if (Visible && PendingEndosymbiontPlace != null)
        {
            if (EditingSystems)
            {
                PlaceBacterialEndosymbiont();
                return true;
            }

            GetMouseHex(out var q, out var r);
            return PerformEndosymbiosisPlace(q, r);
        }

        return !EditingSystems && base.PerformPrimaryAction();
    }

    [RunOnKeyDown("e_cancel_current_action", Priority = 1)]
    public override bool CancelCurrentAction()
    {
        if (Visible && PendingEndosymbiontPlace != null)
        {
            OnCurrentActionCanceled();
            return true;
        }

        return base.CancelCurrentAction();
    }

    public override void OnEditorSpeciesSetup(Species species)
    {
        base.OnEditorSpeciesSetup(species);

        // For multicellular the cell editor is initialized before a cell type to edit is selected so we skip
        // the logic here the first time this is called too early
        var properties = Editor.EditedCellProperties;
        if (properties == null && IsMulticellularEditor)
            return;

        if (IsMulticellularEditor)
        {
            // Prepare for second use in the multicellular editor
            editedMicrobeOrganelles.Clear();
        }
        else if (editedMicrobeOrganelles.Count > 0)
        {
            GD.PrintErr("Reusing cell editor without marking it for multicellular is not meant to be done");
        }

        // We set these here to make sure these are ready in the organelle add callbacks (even though currently
        // that just marks things dirty, and we update our stats on the next _Process call)
        Membrane = properties!.MembraneType;
        Rigidity = properties.MembraneRigidity;
        morphology = (properties as MicrobeSpecies)?.Morphology ?? default;
        editedMicrobeOrganelles.SetBacterialShape(properties.IsBacteria ? morphology : null);

        if (!IsMulticellularEditor)
        {
            behaviourEditor.OnEditorSpeciesSetup(species);
            tolerancesEditor.OnEditorSpeciesSetup(species);
        }

        // Get the species organelles to be edited. This also updates the placeholder hexes
        foreach (var organelle in properties.ModifiableOrganelles.Organelles)
        {
            editedMicrobeOrganelles.AddFast(organelle.Clone(), hexTemporaryMemory, hexTemporaryMemory2);
        }

        newName = properties is MicrobeSpecies microbeSpecies ? microbeSpecies.GetNameForEditing() :
            properties.FormattedName;

        // This needs to be calculated here, otherwise ATP-related unlock conditions would
        // get null as the ATP balance
        CalculateEnergyAndCompoundBalance(properties.ModifiableOrganelles.Organelles, properties.MembraneType,
            Editor.CurrentPatch.Biome);

        // Checking unlock conditions can happen safely only after the selection buttons are set up
        UpdateOrganelleUnlockTooltips();

        UpdateGUIAfterLoadingSpecies(Editor.EditedBaseSpecies);

        // Set up the display cell
        CreatePreviewMicrobeIfNeeded();

        UpdateArrow(false);

        if (!IsMulticellularEditor)
        {
            // Make sure initial tolerance warnings are shown
            TriggerOnTolerancesChanged(tolerancesEditor.CurrentTolerances);
        }
    }

    /// <summary>
    ///   Prevents further predictions for this editor session and requests cancellation without waiting.
    ///   Call <see cref="StopAutoEvoPrediction"/> before modifying or releasing the prediction's inputs.
    /// </summary>
    public void BeginAutoEvoPredictionShutdown()
    {
        autoEvoPrediction.BeginShutdown();
    }

    /// <summary>
    ///   Synchronously cancels the prediction and waits for all of its work to finish before its inputs can be
    ///   modified. Further predictions remain enabled unless this editor session has begun shutting down.
    /// </summary>
    public void StopAutoEvoPrediction()
    {
        autoEvoPrediction.Stop();
    }

    public override void OnFinishEditing()
    {
        OnFinishEditing(true);
    }

    public void OnFinishEditing(bool shouldUpdatePosition)
    {
        var editedSpecies = Editor.EditedBaseSpecies;
        var editedProperties = Editor.EditedCellProperties;

        if (editedProperties == null)
        {
            GD.Print("Cell editor skip applying changes as no target cell properties set");
            return;
        }

        // Apply changes to the species organelles
        // It is easiest to just replace all
        // Note that if this code is changed, then also CellType.CopyFrom needs changes
        editedProperties.ModifiableOrganelles.Clear();

        // Even in a multicellular context, it should always be safe to apply the organelle growth order
        foreach (var organelle in growthOrderGUI.ApplyOrderingToItems(editedMicrobeOrganelles.Organelles))
        {
            var organelleToAdd = organelle.Clone();
            editedProperties.ModifiableOrganelles.AddFast(organelleToAdd, hexTemporaryMemory, hexTemporaryMemory2);
            if (!IsMulticellularEditor && !IsMacroscopicEditor)
            {
                Editor.CurrentGame.GameWorld.UnlockProgress.UnlockOrganelle(organelle.Definition, Editor.CurrentGame,
                    visualOrigin: organelle.VisualOrigin);
            }
        }

        editedProperties.IsBacteria = !HasNucleus;
        if (shouldUpdatePosition)
        {
            editedProperties.RepositionToOrigin();
        }
        else
        {
            // Even if not repositioning to origin, we still need to update this.
            // This is because repositioning recalculates cell type specialization bonus. However, we must get that
            // data updated during the editor to have it be correct without repositioning. Repositioning always
            // would break the editor history, so that must absolutely be avoided until fully exiting the editor.
            editedProperties.CellTypeSpecializationBonus = MicrobeInternalCalculations.CalculateSpecializationBonus(
                editedProperties.ModifiableOrganelles, definitionCountWorkMemory);
        }

        if (IsMulticellularEditor || IsMacroscopicEditor)
        {
            if (ValidateNewCellTypeName!(newName) == null)
            {
                editedProperties.UpdateNameIfValid(newName);
            }
            else
            {
                GD.PrintErr("Invalid name on finishing cell editor, not applying name");
            }
        }
        else if (NameGenerator.IsValidCladeName(newName))
        {
            editedProperties.UpdateNameIfValid(newName);
        }

        // Update membrane
        editedProperties.MembraneType = Membrane;
        editedProperties.MembraneRigidity = Rigidity;
        if (editedProperties is MicrobeSpecies microbe)
            microbe.Morphology = morphology;

        if (!IsMulticellularEditor && !IsMacroscopicEditor)
        {
            GD.Print("MicrobeEditor: updated organelles for species: ", editedSpecies.FormattedName);

            behaviourEditor.OnFinishEditing();
            tolerancesEditor.OnFinishEditing();

            // When this is the primary editor of the species data, this must refresh the species data properties that
            // depend on being edited
            editedSpecies.OnEdited();
        }
        else
        {
            GD.Print("MicrobeEditor: updated organelles for cell: ", editedProperties.FormattedName);
        }
    }

    public override void SetEditorWorldGuideObjectVisibility(bool shown)
    {
        base.SetEditorWorldGuideObjectVisibility(shown && !MicrobePreviewMode);
    }

    public override void SetEditorWorldTabSpecificObjectVisibility(bool shown)
    {
        if (!cellPreview.IsInitialized)
            throw new InvalidOperationException("This component is not initialized yet");

        base.SetEditorWorldTabSpecificObjectVisibility(shown && !MicrobePreviewMode);

        cellPreview.SetVisibility(shown && MicrobePreviewMode);
    }

    public override bool CanFinishEditing(IEnumerable<EditorUserOverride> userOverrides)
    {
        var editorUserOverrides = userOverrides.ToList();
        if (!base.CanFinishEditing(editorUserOverrides))
            return false;

        // Disallow exiting if the confirmation button hasn't been enabled yet (by the tutorial). This is just a safety
        // check against accidentally skipping the tutorial
        if (tutorialState is { Enabled: true } && !finishOrNextButton.Visible)
        {
            GD.Print("Disallowing exit of cell editor as tutorial is still active (and confirm is hidden)");
            return false;
        }

        // Show a warning if the editor has an endosymbiosis that should be finished
        if (HasFinishedPendingEndosymbiosis && !editorUserOverrides.Contains(EditorUserOverride.EndosymbiosisPending))
        {
            pendingEndosymbiosisPopup.PopupCenteredShrink();
            return false;
        }

        // Show a warning popup if trying to exit with negative ATP production.
        // This is not shown in multicellular as the popup would happen in kind of weird place.
        if (!IsMulticellularEditor && IsNegativeAtpProduction() &&
            !editorUserOverrides.Contains(EditorUserOverride.NotProducingEnoughATP))
        {
            negativeAtpPopup.PopupCenteredShrink();
            return false;
        }

        // This is triggered when no changes have been made. A more accurate way would be to check the action history
        // for any undoable action, but that isn't accessible here currently, so this is probably good enough.
        if (Editor.MutationPoints == Constants.BASE_MUTATION_POINTS)
        {
            var tutorial = Editor.CurrentGame.TutorialState;

            // In the multicellular editor the cell editor might not be visible, so preventing exiting the editor
            // without explanation is not a good idea, so that's why this check is here
            if (tutorial.Enabled && !IsMulticellularEditor)
            {
                tutorial.SendEvent(TutorialEventType.MicrobeEditorNoChangesMade, EventArgs.Empty, this);

                if (tutorial.TutorialActive())
                    return false;
            }
        }

        return true;
    }

    public void HideGUIElementsForInitialTutorial()
    {
        organismStatisticsPanel.Visible = false;
        finishOrNextButton.Visible = false;
        HideAutoEvoPredictionForTutorial();

        // Don't show the most advanced tabs
        growthOrderTabButton.Visible = false;
        toleranceTabButton.Visible = false;

        // And don't show these yet
        behaviourTabButton.Visible = false;
        appearanceTabButton.Visible = false;
    }

    public void HideAdvancedTabs()
    {
        // Hide the most advanced tabs
        growthOrderTabButton.Visible = false;
        toleranceTabButton.Visible = false;
    }

    public bool AreAdvancedTabsVisible()
    {
        return growthOrderTabButton.Visible || toleranceTabButton.Visible;
    }

    public void HideAutoEvoPredictionForTutorial()
    {
        autoEvoPredictionPanel.Visible = false;
    }

    public void ShowStatisticsPanel(bool animate)
    {
        organismStatisticsPanel.Visible = true;

        if (!animate)
            return;

        // Due to anchor positioning, this needs an animation defined with code to work correctly; otherwise the final
        // position will not be correct
        var tween = CreateTween();

        var targetPosition = rightPanel.Position;
        tween.SetEase(Tween.EaseType.InOut);
        tween.SetTrans(Tween.TransitionType.Expo);
        tween.TweenProperty(rightPanel, "position", targetPosition, 0.5)
            .From(targetPosition + new Vector2(rightPanel.Size.X + 5, 0));
    }

    public void ShowBasicEditingTabs()
    {
        appearanceTabButton.Visible = systemsPanel == null;

        if (!IsMulticellularEditor)
            behaviourTabButton.Visible = true;
    }

    public void ShowConfirmButton(bool animate)
    {
        finishOrNextButton.Visible = true;

        if (!animate)
            return;

        var tween = CreateTween();

        var targetPosition = bottomRightPanel.Position;
        tween.SetTrans(Tween.TransitionType.Sine);
        tween.TweenProperty(bottomRightPanel, "position", targetPosition, 0.4)
            .From(targetPosition + new Vector2(0, bottomRightPanel.Size.Y + 5));
    }

    public void ShowAutoEvoPredictionPanel(bool animate)
    {
        autoEvoPredictionPanel.Visible = true;

        if (!animate)
            return;

        tutorialAnimationPlayer.Play("ShowAutoEvoPrediction");
    }

    /// <summary>
    ///   Allows access to the latest edited organelles by this component. Shouldn't be modified but just read.
    /// </summary>
    /// <returns>Access to the latest organelle edits</returns>
    public OrganelleLayout<OrganelleTemplate> GetLatestEditedOrganelles()
    {
        return editedMicrobeOrganelles;
    }

    /// <summary>
    ///   Report that the current patch used in the editor has changed
    /// </summary>
    /// <param name="patch">The patch that is set</param>
    public void OnCurrentPatchUpdated(Patch patch)
    {
        readoutStyle?.SelectPatch(patch);
        RefreshSystems();

        organismStatisticsPanel.UpdateLightSelectionPanelVisibility(
            Editor.CurrentGame.GameWorld.WorldSettings.DayNightCycleEnabled && Editor.CurrentPatch.HasDayAndNight);

        CalculateOrganelleEffectivenessInCurrentPatch();
        UpdatePatchDependentBalanceData();

        if (!IsMulticellularEditor)
        {
            // Refresh tolerance data for the new patch
            tolerancesEditor.OnDataTolerancesDependOnChanged();
            TriggerOnTolerancesChanged(tolerancesEditor.CurrentTolerances);
        }

        if (!IsMacroscopicEditor)
        {
            // Don't update species-related data if we are in multicellular mode and species is not set yet
            if (Editor.EditedCellProperties == null)
            {
                GD.Print("Multicellular editor has not set a cell type to edit yet, " +
                    "not refreshing endosymbiosis for cell editor component");
            }
            else
            {
                UpdateEndosymbiosisSpeciesData();
            }
        }

        // Redo suggestion calculations as they could depend on the patch data (though at the time of writing this is
        // not really changing)
        autoEvoPrediction.MarkDirty();
        suggestionDirty = true;
    }

    /// <summary>
    ///   Call when behaviour data changes, this re-triggers auto-evo prediction to use the updated values
    /// </summary>
    /// <param name="behaviourData">New behaviour data</param>
    public void OnBehaviourDataUpdated(BehaviourDictionary behaviourData)
    {
        overwriteBehaviourForCalculations = behaviourData;

        autoEvoPrediction.MarkDirty();
        suggestionDirty = true;
    }

    public void OnTolerancesChanged(EnvironmentalTolerances newTolerances)
    {
        autoEvoPrediction.MarkDirty();
        suggestionDirty = true;

        // Need to show new tolerances warnings (and refresh a few other things)
        refreshTolerancesWarnings = true;
    }

    public ToleranceResult CalculateRawTolerances(bool excludePositiveBuffs = false)
    {
        if (IsMulticellularEditor)
        {
            throw new InvalidOperationException(
                "In multicellular, the cell editor is not responsible for tolerances data");
        }

        // Treats cellTypeSpecializationBonus as totalSpecializationBonus, because adjacency is ignored in this editor.
        var specialization = MicrobeInternalCalculations.CalculateSpecializationBonus(
            editedMicrobeOrganelles.Organelles, tempMemory3);

        return MicrobeEnvironmentalToleranceCalculations.CalculateTolerances(tolerancesEditor.CurrentTolerances,
            editedMicrobeOrganelles, specialization, Editor.CurrentPatch.Biome, excludePositiveBuffs);
    }

    public void UpdatePatchDependentBalanceData()
    {
        // Skip if opened in the multicellular editor
        if (IsUninitializedAndIsMulticellular())
            return;

        organismStatisticsPanel.UpdateLightSelectionPanelVisibility(
            Editor.CurrentGame.GameWorld.WorldSettings.DayNightCycleEnabled && Editor.CurrentPatch.HasDayAndNight);

        // Calculate and send energy balance and compound balance to the GUI
        CalculateEnergyAndCompoundBalance(editedMicrobeOrganelles.Organelles, Membrane);

        UpdateOrganelleUnlockTooltips();
    }

    /// <summary>
    ///   Calculates the effectiveness of organelles in the current patch (actually the editor biome conditions which
    ///   may have additional modifiers applied)
    /// </summary>
    public void CalculateOrganelleEffectivenessInCurrentPatch()
    {
        var organelles = SimulationParameters.Instance.GetAllOrganelles();

        // We probably do not want to use actual current bonuses here, so we use 1 as the specialization bonus
        // As it might be confusing for the tooltips to change based on what has been placed already?
        var specialization = 1;

        var result =
            ProcessSystem.ComputeOrganelleProcessEfficiencies(organelles, Editor.CurrentPatch.Biome,
                CalculateLatestTolerances(), specialization, CompoundAmountType.Current,
                editedMicrobeOrganelles.BacterialGeometry);

        UpdateOrganelleEfficiencies(result);
    }

    /// <summary>
    ///   Wipes clean the current cell.
    /// </summary>
    public void CreateNewMicrobe()
    {
        if (!Editor.FreeBuilding)
            throw new InvalidOperationException("can't reset cell when not freebuilding");

        var oldEditedMicrobeOrganelles = new OrganelleLayout<OrganelleTemplate>();
        oldEditedMicrobeOrganelles.SetBacterialShape(editedMicrobeOrganelles.BacterialGeometry?.Shape);
        var oldMembrane = Membrane;

        foreach (var organelle in editedMicrobeOrganelles)
        {
            oldEditedMicrobeOrganelles.AddFast(organelle, hexTemporaryMemory, hexTemporaryMemory2);
        }

        NewMicrobeActionData data;
        if (IsMulticellularEditor)
        {
            // Behaviour editor is not used in multicellular
            data = new NewMicrobeActionData(oldEditedMicrobeOrganelles, oldMembrane, Rigidity, Colour, null, null);
        }
        else
        {
            data = new NewMicrobeActionData(oldEditedMicrobeOrganelles, oldMembrane, Rigidity, Colour,
                behaviourEditor.Behaviour ?? throw new Exception("Behaviour not initialized"),
                tolerancesEditor.CurrentTolerances);
        }

        data.OldMorphology = morphology;
        var action =
            new SingleEditorAction<NewMicrobeActionData>(DoNewMicrobeAction, UndoNewMicrobeAction, data);

        Editor.EnqueueAction(action);
    }

    public void OnMembraneSelected(string membraneName)
    {
        var membrane = SimulationParameters.Instance.GetMembrane(membraneName);

        if (Membrane.Equals(membrane))
            return;

        if (IsMacroscopicEditor)
        {
            // Membrane type is no longer allowed to change in macroscopic editor
            GD.Print("Cannot change membrane type in macroscopic stage");
            ToolTipManager.Instance.ShowPopup(Localization.Translate("MACROSCOPIC_CANNOT_CHANGE_MEMBRANE_TYPE"), 5);

            // Reset the button states back
            Invoke.Instance.Perform(() => UpdateMembraneButtons(Membrane.InternalName));

            return;
        }

        if (IsMulticellularEditor)
        {
            // Can change membrane, but it is a more complex operation that takes the entire editor cycle.
            // We don't check for incompatible organelles here as the buttons should have been locked by the usual
            // logic already.
            GD.Print("Starting to ask about membrane changing");

            if (Editor.MutationPoints < Constants.BASE_MUTATION_POINTS)
            {
                organismMembraneChangePopup.DialogText =
                    TranslationServer.Translate("CHANGE_ORGANISM_MEMBRANE_TYPE_EXPLANATION_NOT_ENOUGH_MP");
                organismMembraneChangePopup.SetConfirmDisabled(true);
            }
            else
            {
                organismMembraneChangePopup.DialogText = "CHANGE_ORGANISM_MEMBRANE_TYPE_EXPLANATION";
                organismMembraneChangePopup.SetConfirmDisabled(false);
            }

            // Show a popup asking if the player wants to switch membranes and exit the editor
            organismMembraneChangePopup.PopupCenteredShrink();

            pendingWholeOrganismMembraneChangeTo = membraneName;

            // Reset the button states back so that they aren't confusing
            Invoke.Instance.Perform(() => UpdateMembraneButtons(Membrane.InternalName));
            return;
        }

        var action = new SingleEditorAction<MembraneActionData>(DoMembraneChangeAction, UndoMembraneChangeAction,
            new MembraneActionData(Membrane, membrane));

        Editor.EnqueueAction(action);

        // In case the action failed, we need to make sure the membrane buttons are updated properly
        UpdateMembraneButtons(Membrane.InternalName);

        UpdatePartsAvailability(PlacedUniqueOrganelles.ToList());
        UpdateOrganelleUnlockTooltips();
    }

    public void OnAcceptMembraneChange()
    {
        if (string.IsNullOrEmpty(pendingWholeOrganismMembraneChangeTo))
        {
            GD.PrintErr("No pending membrane change");
            return;
        }

        // This is a bit of a hack to call the parent like this, but this is just one place that needs this so, no real
        // point yet to do a nicer design.
        if (Editor is not MulticellularEditor multicellular)
        {
            GD.PrintErr("Not in a multicellular editor");
            return;
        }

        multicellular.OnDoMembraneChange(pendingWholeOrganismMembraneChangeTo);
        pendingWholeOrganismMembraneChangeTo = null;
    }

    public void OnRigidityChanged(int desiredRigidity)
    {
        int previousRigidity = (int)Math.Round(Rigidity * Constants.MEMBRANE_RIGIDITY_SLIDER_TO_VALUE_RATIO);

        if (CanCancelAction)
        {
            Editor.OnActionBlockedWhileMoving();
            UpdateRigiditySlider(previousRigidity);
            return;
        }

        if (previousRigidity == desiredRigidity)
            return;

        var costPerStep = Math.Min(Constants.MEMBRANE_RIGIDITY_COST_PER_STEP * CostMultiplier, 100);

        var data = new RigidityActionData(desiredRigidity / Constants.MEMBRANE_RIGIDITY_SLIDER_TO_VALUE_RATIO,
            Rigidity);

        // In some cases "theoreticalCost" might get rounded improperly
        var theoreticalCost = Editor.WhatWouldActionsCost([data]);

        // Removed cast to int here doesn't solve https://github.com/Revolutionary-Games/Thrive/issues/5821
        var cost = Math.Ceiling(Math.Ceiling(theoreticalCost / costPerStep) * costPerStep);

        // Cases where mutation points are equal 0 are handled below in the next "if" statement
        if (cost > Editor.MutationPoints && Editor.MutationPoints > 0)
        {
            int stepsToCutOff = (int)Math.Ceiling((cost - Editor.MutationPoints) / costPerStep);

            // Rounded costs can require removing more steps than were requested. Stop at the original rigidity
            // to avoid oscillating across it as the slider emits further value changes.
            stepsToCutOff = Math.Min(stepsToCutOff, Math.Abs(desiredRigidity - previousRigidity));

            data.NewRigidity -= (desiredRigidity - previousRigidity > 0 ? 1 : -1) * stepsToCutOff /
                Constants.MEMBRANE_RIGIDITY_SLIDER_TO_VALUE_RATIO;

            // Action is enqueued or canceled here, so we don't need to go on.
            UpdateRigiditySlider((int)Math.Round(data.NewRigidity * Constants.MEMBRANE_RIGIDITY_SLIDER_TO_VALUE_RATIO));
            return;
        }

        // Make sure that if there are no mutation points, the player cannot drag the slider
        // when the cost is rounded to zero
        if (theoreticalCost >= 0 && (Editor.MutationPoints - cost <= 0 || costPerStep > Editor.MutationPoints))
        {
            UpdateRigiditySlider(previousRigidity);
            return;
        }

        var action = new SingleEditorAction<RigidityActionData>(DoRigidityChangeAction, UndoRigidityChangeAction, data);

        Editor.EnqueueAction(action);
    }

    /// <summary>
    ///   Show options for the organelle under the cursor
    /// </summary>
    /// <returns>True when this was able to do something and consume the keypress</returns>
    [RunOnKeyDown("e_secondary")]
    public bool ShowOrganelleOptions()
    {
        // Need to prevent this from running when not visible to not conflict in an editor with multiple tabs
        if (MicrobePreviewMode || !Visible)
            return false;

        // Can't open the organelle popup menu while moving something
        if (CanCancelAction)
        {
            Editor.OnActionBlockedWhileMoving();
            return true;
        }

        GetMouseHex(out int q, out int r);

        // This is a list to preserve order, Distinct is used later to ensure no duplicate organelles are added
        var organelles = new List<OrganelleTemplate>();

        RunWithSymmetry(q, r, (symmetryQ, symmetryR, _, _) =>
        {
            var organelle = editedMicrobeOrganelles.GetElementAt(new Hex(symmetryQ, symmetryR), hexTemporaryMemory);

            if (organelle != null)
                organelles.Add(organelle);
        });

        if (organelles.Count < 1)
            return true;

        ShowOrganelleMenu(organelles.Distinct());
        return true;
    }

    public override void OnValidAction(IEnumerable<CombinableActionData> actions)
    {
        var endosymbiontPlace = typeof(EndosymbiontPlaceActionData);

        // Most likely better to enumerate multiple times rather than allocate temporary memory.
        // ReSharper disable PossibleMultipleEnumeration
        foreach (var data in actions)
        {
            var type = data.GetType();
            if (type.IsAssignableToGenericType(endosymbiontPlace))
            {
                PlayHexPlacementSound();
                break;
            }

            // If placed a unique organelle successfully, clear the placement action
            if (data is OrganellePlacementActionData { PlacedHex.Definition.Unique: true })
            {
                GD.Print("Clearing to be placed organelle type as we placed something unique");
                DeselectOrganelleToPlace();
            }
        }

        base.OnValidAction(actions);

        // ReSharper restore PossibleMultipleEnumeration
    }

    public float CalculateSpeed()
    {
        var specialization = CalculateEditedCellTotalSpecialization(editedMicrobeOrganelles.Organelles);

        var speed = MicrobeInternalCalculations.CalculateSpeed(editedMicrobeOrganelles.Organelles, Membrane, Rigidity,
            !HasNucleus, specialization, out var thrust, morphology: morphology);
        readoutStyle?.UpdateThrust(thrust);
        return speed;
    }

    public float CalculateRotationSpeed()
    {
        var specialization = CalculateEditedCellTotalSpecialization(editedMicrobeOrganelles.Organelles);

        var organelles = editedMicrobeOrganelles.Organelles;
        var turnTime = MicrobeInternalCalculations.CalculateRotationSpeed(organelles, specialization,
            isBacteria: !HasNucleus, morphology: morphology);
        if (HasNucleus)
            return turnTime;

        var data = MembraneComputationHelpers.GetOrComputeMembraneShape(organelles, Membrane, true, morphology);
        float assist = 0;
        foreach (var organelle in organelles)
        {
            if (organelle.Definition.HasMovementComponent)
                assist += FlagellarDrive.From(organelle).Steering * specialization;
        }

        return turnTime * (data.Hydrodynamics?.TurnTimeMultiplier ?? 1) / (1 + assist);
    }

    public float CalculateHitpoints()
    {
        return MicrobeInternalCalculations.CalculateBaseHealth(Membrane, Rigidity) *
            CalculateLatestTolerances().HealthModifier;
    }

    public int CalculateArmorPoints()
    {
        return MicrobeInternalCalculations.CalculateArmorPoints(editedMicrobeOrganelles.Organelles);
    }

    public Dictionary<Compound, float> GetAdditionalCapacities(out float nominalCapacity,
        StorageValueBreakdown? breakdown = null)
    {
        var totalSpecializationBonus = CalculateEditedCellTotalSpecialization(editedMicrobeOrganelles.Organelles);

        return MicrobeInternalCalculations.GetTotalSpecificCapacity(editedMicrobeOrganelles,
            totalSpecializationBonus * CalculatePhysiology(morphology).StorageFactor, out nominalCapacity, breakdown);
    }

    public float CalculateTotalDigestionSpeed()
    {
        var totalSpecializationBonus = CalculateEditedCellTotalSpecialization(editedMicrobeOrganelles.Organelles);

        return MicrobeInternalCalculations.CalculateTotalDigestionSpeed(editedMicrobeOrganelles,
            totalSpecializationBonus);
    }

    public Dictionary<Enzyme, float> CalculateDigestionEfficiencies()
    {
        var specialization = CalculateEditedCellTotalSpecialization(editedMicrobeOrganelles.Organelles);

        return MicrobeInternalCalculations.CalculateDigestionEfficiencies(editedMicrobeOrganelles, specialization);
    }

    public (int AmmoniaCost, int PhosphatesCost) CalculateOrganellesCosts()
    {
        return MicrobeInternalCalculations.CalculateOrganellesCosts(editedMicrobeOrganelles);
    }

    public override void OnLightLevelChanged(float dayLightFraction)
    {
        // If not initialized must skip
        if (!IsComponentInitialized)
        {
            // This may be called when not on the right tab, so this needs to queue a light level change
            lightLevelChangeQueued = true;
            queuedLightFraction = dayLightFraction;
            return;
        }

        UpdateVisualLightLevel(dayLightFraction, Editor.CurrentPatch);

        CalculateOrganelleEffectivenessInCurrentPatch();
        UpdatePatchDependentBalanceData();
        lightLevelChangeQueued = false;
    }

    public bool ApplyOrganelleUpgrade(OrganelleUpgradeActionData actionData)
    {
        if (editedMicrobeOrganelles.BacterialGeometry != null &&
            OrganelleUpgradeChoice.FormConflict(actionData.UpgradedOrganelle.Definition, actionData.NewUpgrades,
                morphology.Form) != null)
        {
            return false;
        }

        return EnqueueAction(new CombinedEditorAction(new SingleEditorAction<OrganelleUpgradeActionData>(
            DoOrganelleUpgradeAction, UndoOrganelleUpgradeAction,
            actionData)));
    }

    public void ShowOrganelleUpgradeCostPreview(OrganelleUpgradeActionData? previewAction)
    {
        organelleUpgradeCostPreviewActive = true;
        organelleUpgradeCostPreview = previewAction;
        UpdateMutationPointsBar();
    }

    public void EndOrganelleUpgradeCostPreview()
    {
        if (!organelleUpgradeCostPreviewActive)
            return;

        organelleUpgradeCostPreviewActive = false;
        organelleUpgradeCostPreview = null;
        UpdateMutationPointsBar();
    }

    protected override double CalculateCurrentActionCost()
    {
        // An open upgrade GUI takes priority as other actions can't be performed while it is open
        if (organelleUpgradeCostPreviewActive)
        {
            if (organelleUpgradeCostPreview == null)
                return 0;

            return Editor.WhatWouldActionsCost([organelleUpgradeCostPreview]);
        }

        if (EditingSystems || string.IsNullOrEmpty(ActiveActionName) || !Editor.ShowHover)
            return 0;

        if (IsMulticellularEditor || IsMacroscopicEditor)
        {
            // If not initialized to edit anything, this cannot show any cost
            if (Editor.EditedCellProperties == null)
                return 0;
        }

        // Endosymbiosis placement is free
        if (PendingEndosymbiontPlace != null)
            return 0;

        var organelleDefinition = SimulationParameters.Instance.GetOrganelleType(ActiveActionName!);

        // Calculated in this order to be consistent with placing unique organelles
        var cost = (int)Math.Min(organelleDefinition.MPCost * CostMultiplier, 100);

        if (MouseHoverPositions == null)
            return cost * Symmetry.PositionCount();

        var positions = MouseHoverPositions.ToList();

        var organelleTemplates = positions
            .Select(h => new OrganelleTemplate(organelleDefinition, h.Hex, h.Orientation)).ToList();

        CombinedEditorAction moveOccupancies;

        if (MovingPlacedHex == null)
        {
            moveOccupancies = GetMultiActionWithOccupancies(positions, organelleTemplates, false);
        }
        else
        {
            moveOccupancies = GetMultiActionWithOccupancies(positions.Take(1).ToList(), [MovingPlacedHex], true);
        }

        return Editor.WhatWouldActionsCost(moveOccupancies.Data);
    }

    protected override void PerformActiveAction()
    {
        var organelle = ActiveActionName!;

        if (AddOrganelle(organelle))
        {
            // Only trigger tutorial if an organelle was really placed
            TutorialState?.SendEvent(TutorialEventType.MicrobeEditorOrganellePlaced,
                new OrganellePlacedEventArgs(GetOrganelleDefinition(organelle)), this);
        }
    }

    protected override void PerformMove(int q, int r)
    {
        if (!MoveOrganelle(MovingPlacedHex!, new Hex(q, r),
                placementRotation))
        {
            Editor.OnInvalidAction();
        }
    }

    protected override void OnPendingActionWillSucceed()
    {
        PendingEndosymbiontPlace = null;

        base.OnPendingActionWillSucceed();

        // Update rigidity slider in case it was disabled
        // TODO: could come up with a bit nicer design here
        int intRigidity = (int)Math.Round(Rigidity * Constants.MEMBRANE_RIGIDITY_SLIDER_TO_VALUE_RATIO);
        UpdateRigiditySlider(intRigidity);
    }

    protected override bool IsMoveTargetValid(Hex position, int rotation, OrganelleTemplate organelle)
    {
        return editedMicrobeOrganelles.CanPlace(organelle.Definition, position, rotation, hexTemporaryMemory, false);
    }

    protected override void OnCurrentActionCanceled()
    {
        if (MovingPlacedHex != null)
        {
            editedMicrobeOrganelles.AddFast(MovingPlacedHex, hexTemporaryMemory, hexTemporaryMemory2);
            MovingPlacedHex = null;
        }

        PendingEndosymbiontPlace = null;

        base.OnCurrentActionCanceled();
    }

    protected override bool DoesActionEndInProgressAction(CombinedEditorAction action)
    {
        if (PendingEndosymbiontPlace != null)
        {
            return action.Data.Any(d => d is EndosymbiontPlaceActionData);
        }

        return base.DoesActionEndInProgressAction(action);
    }

    protected override void OnMoveActionStarted()
    {
        editedMicrobeOrganelles.Remove(MovingPlacedHex!);
    }

    protected override OrganelleTemplate? GetHexAt(Hex position)
    {
        return EditingSystems ? null : editedMicrobeOrganelles.GetElementAt(position, hexTemporaryMemory);
    }

    protected override EditorAction? TryCreateRemoveHexAtAction(Hex location, ref int alreadyDeleted)
    {
        var organelleHere = editedMicrobeOrganelles.GetElementAt(location, hexTemporaryMemory);
        if (organelleHere == null)
            return null;

        // Don't allow deletion of nucleus or the last organelle
        if (ReferenceEquals(organelleHere.Definition, nucleus) || MicrobeSize - alreadyDeleted < 2)
            return null;

        // In multicellular binding agents can't be removed
        if (IsMulticellularEditor && ReferenceEquals(organelleHere.Definition, bindingAgent))
            return null;

        ++alreadyDeleted;
        return new SingleEditorAction<OrganelleRemoveActionData>(DoOrganelleRemoveAction, UndoOrganelleRemoveAction,
            new OrganelleRemoveActionData(organelleHere));
    }

    protected void UpdateOrganellePlaceHolderScene(SceneDisplayer organelleModel,
        LoadedSceneWithModelInfo displayScene, int renderPriority, OrganelleDefinition definition,
        IReadOnlyOrganelleUpgrades? upgrades)
    {
        OrganelleModelPresentation.ApplySceneAndMaterialPriority(organelleModel, displayScene, renderPriority,
            temporaryDisplayerFetchList, definition, upgrades, Editor.EditedCellProperties);
    }

    protected override float CalculateEditorArrowZPosition()
    {
        // The calculation falls back to 0 if there are no hexes found in the middle 3 rows
        var highestPointInMiddleRows = 0.0f;

        // Iterate through all organelles
        foreach (var organelle in editedMicrobeOrganelles)
        {
            // Iterate through all hexes
            foreach (var relativeHex in organelle.Definition.Hexes)
            {
                var absoluteHex = relativeHex + organelle.Position;

                // Only consider the middle 3 rows
                if (absoluteHex.Q is < -1 or > 1)
                    continue;

                var cartesian = Hex.AxialToCartesian(absoluteHex);

                // Get the min z-axis (highest point in the editor)
                highestPointInMiddleRows = MathF.Min(highestPointInMiddleRows, cartesian.Z);
            }
        }

        return highestPointInMiddleRows;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            cellPreview.Dispose();
            readoutStyle?.Dispose();
        }

        base.Dispose(disposing);
    }

    private void InitializeMorphologyControls()
    {
        growthSlider = morphologyPanel.GetNode<Slider>("Growth");
        transportSlider = morphologyPanel.GetNode<Slider>("Transport");
        var tuning = morphologyPanel.GetNode<VBoxContainer>("TransportTuning");
        ammoniaTransport = TransportControl.Create(tuning, transportSlider, "AMMONIA");
        phosphateTransport = TransportControl.Create(tuning, transportSlider, "PHOSPHATE");
        otherTransport = TransportControl.Create(tuning, transportSlider, "OTHER_COMPOUNDS");
        organicSlider = morphologyPanel.GetNode<Slider>("Organic");
        organicValue = morphologyPanel.GetNode<Label>("OrganicRow/Value");
        hydrolaseSlider = morphologyPanel.GetNode<Slider>("Hydrolase");
        hydrolaseValue = morphologyPanel.GetNode<Label>("HydrolaseRow/Value");
        growthValue = morphologyPanel.GetNode<Label>("GrowthRow/Value");
        transportValue = morphologyPanel.GetNode<Label>("TransportRow/Value");
        metabolismValue = morphologyPanel.GetNode<Label>("MetabolismRow/Value");
        interiorValue = morphologyPanel.GetNode<Label>("InteriorRow/Value");
        surfaceValue = morphologyPanel.GetNode<Label>("SurfaceRow/Value");
        enzymeValue = morphologyPanel.GetNode<Label>("EnzymesRow/Value");
        formSelector = new BacterialFormSelector();
        morphologyPanel.AddChild(formSelector);
        formSelector.Initialize(CommitMorphology, PreviewMorphology, GetMorphologyPrice, FormConflict);

        var sliders = new[]
        {
            growthSlider, transportSlider, ammoniaTransport.Slider, phosphateTransport.Slider, otherTransport.Slider,
            organicSlider, hydrolaseSlider,
        };

        foreach (var slider in sliders)
        {
            slider.DragStarted += () => draggingMorphology = true;
            slider.DragEnded += _ =>
            {
                draggingMorphology = false;
                CommitMorphology(GetSliderMorphology());
            };

            slider.ValueChanged += _ =>
            {
                var requested = GetSliderMorphology();
                if (draggingMorphology)
                {
                    PreviewMorphology(requested);
                }
                else
                {
                    CommitMorphology(requested);
                }
            };
        }
    }

    private (double Cost, bool Affordable) GetMorphologyPrice(MorphologySettings requested)
    {
        var cost = Editor.WhatWouldActionsCost([new MorphologyActionData(morphology, requested)]);
        return (cost, Editor.CheckEnoughMPForAction(cost, false));
    }

    private void ChangeVolume(int change, bool preview)
    {
        var requested = morphology with { VolumeChange = change };
        if (preview)
        {
            PreviewMorphology(requested);
        }
        else
        {
            CommitMorphology(requested);
        }
    }

    private void PreviewMorphology(MorphologySettings requested)
    {
        UpdateMorphologyControls(requested);
        systemsPanel?.PreviewAllocation(requested);
        cellPreview.ApplyMorphology(requested);
    }

    /// <summary>
    ///   Called once patch data is ready for initial read
    /// </summary>
    private void OnPatchDataReady()
    {
        readoutStyle?.CompareCells(Editor.CurrentGame.GameWorld.Map, Editor.CurrentPatch);
        CalculateOrganelleEffectivenessInCurrentPatch();
        UpdatePatchDependentBalanceData();
    }

    /// <summary>
    ///   Call when tolerance data changes, re-triggers simulations and updates the GUI warnings
    /// </summary>
    /// <param name="newTolerances">New tolerance data</param>
    private void TriggerOnTolerancesChanged(EnvironmentalTolerances newTolerances)
    {
        // We trigger things through the editor as that makes this code path the same for later editors
        Editor.OnTolerancesChanged(newTolerances);
    }

    private void PlaceBacterialEndosymbiont()
    {
        var addition = PendingEndosymbiontPlace!.PlacedOrganelle;
        if (BacterialSystemLayout.FindSpace(editedMicrobeOrganelles, addition))
        {
            placementRotation = addition.Orientation;
            PerformEndosymbiosisPlace(addition.Position.Q, addition.Position.R);
        }
        else
        {
            OnCurrentActionCanceled();
            Editor.OnInvalidAction();
        }
    }

    private bool PerformEndosymbiosisPlace(int q, int r)
    {
        if (PendingEndosymbiontPlace == null)
        {
            GD.PrintErr("No endosymbiosis place in progress, there should be at this point");
            Editor.OnInvalidAction();
            return false;
        }

        PendingEndosymbiontPlace.PlacementLocation = new Hex(q, r);
        PendingEndosymbiontPlace.PlacementRotation = placementRotation;

        PendingEndosymbiontPlace.PlacedOrganelle.Orientation = placementRotation;
        PendingEndosymbiontPlace.PlacedOrganelle.Position = new Hex(q, r);

        // Before finalizing the data, make sure it can be placed at the current position
        if (!IsValidPlacement(PendingEndosymbiontPlace.PlacedOrganelle, false))
        {
            Editor.OnInvalidAction();
            return false;
        }

        var action = new CombinedEditorAction(new SingleEditorAction<EndosymbiontPlaceActionData>(
            DoEndosymbiontPlaceAction, UndoEndosymbiontPlaceAction, PendingEndosymbiontPlace));

        EnqueueAction(action);

        // Note that due to undo/redo this can trigger multiple times, so any achievement about multiple endosymbiosis
        // completions would require changing this
        AchievementEvents.ReportEndosymbiosisCompleted();

        return true;
    }

    private bool CreatePreviewMicrobeIfNeeded()
    {
        return cellPreview.EnsureCreated(MicrobePreviewMode);
    }

    private MicrobeSpecies CreatePreviewSpecies()
    {
        var species = new MicrobeSpecies(Editor.EditedBaseSpecies,
            Editor.EditedCellProperties ??
            throw new InvalidOperationException("can't setup preview before cell properties are known"),
            hexTemporaryMemory, hexTemporaryMemory2)
        {
            // Doesn't matter for visualization, but we want to set a valid value
            CellTypeSpecializationBonus = 1,
        };

        return species;
    }

    /// <summary>
    ///   Updates the membrane and organelle placement of the preview cell.
    /// </summary>
    private void UpdateCellVisualization()
    {
        cellPreview.UpdateLayoutIfNeeded(MicrobePreviewMode);
    }

    private bool HasOrganelle(OrganelleDefinition organelleDefinition)
    {
        return editedMicrobeOrganelles.Organelles.Any(o => ReferenceEquals(o.Definition, organelleDefinition));
    }

    private MorphologySettings GetSliderMorphology()
    {
        var shape = morphology with
        {
            GrowthChange = (int)growthSlider.Value,
            TransportChange = (int)transportSlider.Value,
            AmmoniaBias = (int)ammoniaTransport.Slider.Value,
            PhosphateBias = (int)phosphateTransport.Slider.Value,
            OtherNutrientBias = (int)otherTransport.Slider.Value,
            OrganicShare = (int)organicSlider.Value,
            HydrolaseShare = (int)hydrolaseSlider.Value,
        };
        return shape.LimitHydrolases();
    }

    private string? FormConflict(BacterialForm target)
    {
        foreach (var system in editedMicrobeOrganelles.Organelles)
        {
            var conflict = OrganelleUpgradeChoice.FormConflict(system.Definition, system.Upgrades, target);
            if (conflict != null)
                return conflict;
        }

        return null;
    }

    private void CommitMorphology(MorphologySettings requested)
    {
        if (requested == morphology)
            return;

        if (requested.Form != morphology.Form && FormConflict(requested.Form) != null)
        {
            ApplyMorphology(morphology);
            return;
        }

        var action = new SingleEditorAction<MorphologyActionData>(DoMorphologyChange, UndoMorphologyChange,
            new MorphologyActionData(morphology, requested));

        if (!Editor.EnqueueAction(action))
            ApplyMorphology(morphology);
    }

    private void UpdateBacterialGeometry()
    {
        editedMicrobeOrganelles.SetBacterialShape(!IsMulticellularEditor && !IsMacroscopicEditor && !HasNucleus ?
            morphology : null);
    }

    private void ApplyMorphology(MorphologySettings value)
    {
        morphology = value;
        UpdateBacterialGeometry();
        UpdateMorphologyControls(value);
        cellPreview.ApplyMorphology(value);
        RefreshSystems();
        UpdatePatchDependentBalanceData();
        UpdateStats();
        autoEvoPrediction.MarkDirty();
    }

    private void UpdateMorphologyVisibility()
    {
        bool visible = !IsMulticellularEditor && !IsMacroscopicEditor && !HasNucleus;
        morphologyPanel.Visible = visible;
        formSelector.Visible = visible;
        tolerancesEditor.ShowPhControls(visible);
    }

    private void UpdateMorphologyControls(MorphologySettings value)
    {
        static void ShowLoad(Label label, float load)
        {
            label.Text = $"{load:P0} / 100%";
            label.Modulate = load > 1 ? Colors.Orange : Colors.White;
        }

        growthSlider.SetValueNoSignal(value.GrowthChange);
        transportSlider.SetValueNoSignal(value.TransportChange);
        ammoniaTransport.Update(value.AmmoniaBias);
        phosphateTransport.Update(value.PhosphateBias);
        otherTransport.Update(value.OtherNutrientBias);
        organicSlider.SetValueNoSignal(value.OrganicShare);
        organicValue.Text = $"{value.OrganicShare}%";
        hydrolaseSlider.Editable = value.HydrolaseLimit > 0;
        hydrolaseSlider.SetValueNoSignal(value.HydrolaseShare);
        hydrolaseValue.Text = $"{value.HydrolaseShare}%";
        var budget = CalculatePhysiology(value);
        ShowLoad(interiorValue, budget.CytoplasmLoad);
        ShowLoad(surfaceValue, budget.MembraneLoad);
        ShowLoad(enzymeValue, budget.ProteinLoad);
        growthValue.Text = $"{value.GrowthShare}%  ×{value.GrowthFactor:F2}";
        transportValue.Text = $"{value.TransportShare}%  ×{budget.UptakeFactor:F2}";
        metabolismValue.Text = $"{value.MetabolismShare}%  ×{budget.MetabolismFactor:F2}";

        systemsPanel?.Membrane.SetVolume(value.VolumeChange);
        systemsPanel?.Membrane.SetComposition(value.Composition);
        if (!HasNucleus)
            organismStatisticsPanel.UpdateSize(MathF.Round(value.RelativeVolume, 2));

        if (!IsMulticellularEditor && !IsMacroscopicEditor && Editor.EditedBaseSpecies is MicrobeSpecies parent)
        {
            formSelector.Refresh(parent.Morphology, value, Editor.FreeBuilding);
            FitMorphologyPreview(value);
        }
    }

    private void FitMorphologyPreview(MorphologySettings value)
    {
        // Fit long waves and external appendages in the default view. Respect manual panning and zooming.
        if (camera == null || CameraPosition != Vector3.Zero || CameraHeight != fittedCameraHeight)
            return;

        float height = Constants.EDITOR_DEFAULT_CAMERA_HEIGHT;
        float reach = 0;
        if (!HasNucleus)
        {
            foreach (var organelle in editedMicrobeOrganelles)
            {
                if (organelle.Definition.HasMovementComponent)
                {
                    reach = MathF.Max(reach, BacterialFlagellum.EditorReach(organelle.Upgrades));
                }
                else if (organelle.Definition.HasPilusComponent)
                {
                    reach = MathF.Max(reach, BacterialPilus.EditorReach);
                }
            }
        }

        if (value.IsTube || value.IsBranched || value.IsSpeculative || reach > 0)
        {
            // The editor displays bacteria at full membrane scale. Leave room for both tips.
            var data = MembraneComputationHelpers.GetOrComputeMembraneShape(editedMicrobeOrganelles.Organelles,
                Membrane, true, value);
            float required = 1.15f * (data.Radius + reach) / MathF.Tan(camera.Fov * (MathF.PI / 360));
            height = Math.Clamp(required, height, camera.MaxCameraHeight);
        }

        if (height == fittedCameraHeight)
            return;

        fittedCameraHeight = height;
        CameraHeight = height;
        if (Visible)
            UpdateCamera();
    }

    private BacterialPhysiology CalculatePhysiology(MorphologySettings value)
    {
        return HasNucleus || IsMulticellularEditor || IsMacroscopicEditor ?
            BacterialPhysiology.Unrestricted :
            BacterialPhysiology.Calculate(editedMicrobeOrganelles.Organelles, value);
    }

    private void UpdateRigiditySlider(int value)
    {
        rigiditySlider.Value = value;
        systemsPanel?.Membrane.SetRigidity(rigiditySlider.Value);
        SetRigiditySliderTooltip(value);
    }

    private void ShowOrganelleMenu(IEnumerable<OrganelleTemplate> selectedOrganelles)
    {
        var organelles = selectedOrganelles.ToList();
        organelleMenu.SelectedOrganelles = organelles;
        organelleMenu.GetActionPrice = Editor.WhatWouldActionsCost;
        organelleMenu.ShowPopup = true;

        var count = organelles.Count;

        // Disable delete for nucleus or the last organelle.
        bool attemptingNucleusDelete = organelles.Any(o => ReferenceEquals(o.Definition, nucleus));
        if (MicrobeSize <= count || attemptingNucleusDelete)
        {
            organelleMenu.EnableDeleteOption = false;

            organelleMenu.DeleteOptionTooltip = attemptingNucleusDelete ?
                Localization.Translate("NUCLEUS_DELETE_OPTION_DISABLED_TOOLTIP") :
                Localization.Translate("LAST_ORGANELLE_DELETE_OPTION_DISABLED_TOOLTIP");
        }
        else
        {
            // Additionally in multicellular binding agents can't be removed
            if (IsMulticellularEditor && organelles.Any(o => ReferenceEquals(o.Definition, bindingAgent)))
            {
                organelleMenu.EnableDeleteOption = false;
            }
            else
            {
                organelleMenu.EnableDeleteOption = true;
            }

            organelleMenu.DeleteOptionTooltip = string.Empty;
        }

        // Move enabled only when the microbe has more than one organelle
        organelleMenu.EnableMoveOption = MicrobeSize > 1;

        // Modify / upgrade possible when defined on the primary organelle definition
        organelleMenu.EnableModifyOption = count > 0 &&
            OrganelleUpgradeGUI.IsAvailable(organelles.First().Definition, !HasNucleus);
    }

    /// <summary>
    ///   Returns a list with hex, orientation, the organelle and whether or not this hex is already occupied by a
    ///   higher-ranked organelle.
    /// </summary>
    /// <remarks>
    ///   <para>
    ///     An organelle is ranked higher if it costs more MP.
    ///   </para>
    ///   <para>
    ///     TODO: figure out why the OrganelleTemplate in the tuples used here can be null and simplify the logic if
    ///     it's possible
    ///   </para>
    /// </remarks>
    private IEnumerable<(Hex Hex, OrganelleTemplate Organelle, int Orientation, bool Occupied)> GetOccupancies(
        List<(Hex Hex, int Orientation)> hexes, List<OrganelleTemplate> organelles)
    {
        var organellePositions = new List<(Hex Hex, OrganelleTemplate? Organelle, int Orientation, bool Occupied)>();
        for (var i = 0; i < hexes.Count; ++i)
        {
            var (hex, orientation) = hexes[i];
            var organelle = organelles[i];
            var oldOrganelle = organellePositions.FirstOrDefault(p => p.Hex == hex);
            var occupied = false;
            if (oldOrganelle != default)
            {
                if (organelle.Definition.MPCost > oldOrganelle.Organelle?.Definition.MPCost)
                {
                    organellePositions.Remove(oldOrganelle);
                    oldOrganelle.Occupied = true;
                    organellePositions.Add(oldOrganelle);
                }
                else
                {
                    occupied = true;
                }
            }

            organellePositions.Add((hex, organelle, orientation, occupied));
        }

        return organellePositions.Where(t => t.Organelle != null)!;
    }

    private CombinedEditorAction GetMultiActionWithOccupancies(List<(Hex Hex, int Orientation)> hexes,
        List<OrganelleTemplate> organelles, bool moving)
    {
        var actions = new List<EditorAction>();
        foreach (var (hex, organelle, orientation, occupied) in GetOccupancies(hexes, organelles))
        {
            if (occupied)
            {
                actions.Add(CreateOccupiedOrganelleRemovalAction(organelle));
            }
            else if (moving)
            {
                actions.Add(CreateOrganelleMoveAction(organelle, hex, orientation));
            }
            else
            {
                actions.Add(CreateOrganellePlacementAction(organelle, hex, orientation));
            }
        }

        return new CombinedEditorAction(actions);
    }

    private EditorAction CreateOccupiedOrganelleRemovalAction(OrganelleTemplate organelle)
    {
        var data = new OrganelleRemoveActionData(organelle)
        {
            GotReplaced = organelle.Definition.InternalName == cytoplasm.InternalName,
        };
        EditorAction action = new SingleEditorAction<OrganelleRemoveActionData>(DoOrganelleRemoveAction,
            UndoOrganelleRemoveAction, data);
        return action;
    }

    private EditorAction CreateOrganelleMoveAction(OrganelleTemplate organelle, Hex hex, int orientation)
    {
        var data = new OrganelleMoveActionData(organelle, organelle.Position, hex, organelle.Orientation,
            orientation);
        EditorAction action = new SingleEditorAction<OrganelleMoveActionData>(DoOrganelleMoveAction,
            UndoOrganelleMoveAction, data);
        return action;
    }

    private EditorAction CreateOrganellePlacementAction(OrganelleTemplate organelle, Hex hex, int orientation)
    {
        var data = new OrganellePlacementActionData(organelle, hex, orientation);

        var replacedHexes = organelle.RotatedHexes
            .Select(h => editedMicrobeOrganelles.GetElementAt(hex + h, hexTemporaryMemory)).WhereNotNull()
            .ToList();

        if (replacedHexes.Count > 0)
            data.ReplacedCytoplasm = replacedHexes;

        EditorAction action = new SingleEditorAction<OrganellePlacementActionData>(DoOrganellePlaceAction,
            UndoOrganellePlaceAction, data);
        return action;
    }

    private IEnumerable<OrganelleTemplate> GetReplacedCytoplasm(IEnumerable<OrganelleTemplate> organelles)
    {
        foreach (var templateHex in organelles
                     .Where(o => o.Definition.InternalName != cytoplasm.InternalName)
                     .SelectMany(o => o.RotatedHexes.Select(h => h + o.Position)))
        {
            var existingOrganelle = editedMicrobeOrganelles.GetElementAt(templateHex, hexTemporaryMemory);

            if (existingOrganelle != null && existingOrganelle.Definition.InternalName == cytoplasm.InternalName)
            {
                yield return existingOrganelle;
            }
        }
    }

    private IEnumerable<OrganelleRemoveActionData> GetReplacedCytoplasmRemoveActionData(
        IEnumerable<OrganelleTemplate> organelles)
    {
        return GetReplacedCytoplasm(organelles)
            .Select(o => new OrganelleRemoveActionData(o)
            {
                GotReplaced = true,
            });
    }

    private IEnumerable<SingleEditorAction<OrganelleRemoveActionData>> GetReplacedCytoplasmRemoveAction(
        IEnumerable<OrganelleTemplate> organelles)
    {
        var replacedCytoplasmData = GetReplacedCytoplasmRemoveActionData(organelles);
        return replacedCytoplasmData.Select(o =>
            new SingleEditorAction<OrganelleRemoveActionData>(DoOrganelleRemoveAction, UndoOrganelleRemoveAction, o));
    }

    private Species PrepareAutoEvoPredictionSpecies(Species? previousSpecies)
    {
        var species = previousSpecies == null ? CreateAutoEvoPredictionSpecies() : (MicrobeSpecies)previousSpecies;
        FillAutoEvoPredictionSpecies(species);
        return species;
    }

    private MicrobeSpecies CreateAutoEvoPredictionSpecies()
    {
        return new MicrobeSpecies(Editor.EditedBaseSpecies,
            Editor.EditedCellProperties ??
            throw new InvalidOperationException("can't start auto-evo prediction without current cell properties"),
            hexTemporaryMemory, hexTemporaryMemory2);
    }

    private void FillAutoEvoPredictionSpecies(MicrobeSpecies species)
    {
        // Need to copy player species property to have auto-evo treat the predicted population the same way as
        // the player in a real run
        if (Editor.EditedBaseSpecies.PlayerSpecies)
        {
            species.BecomePlayerSpecies();
        }

        CopyEditedPropertiesToSpecies(species);
    }

    private EditorAutoEvoRun CreateAutoEvoPredictionRun(MicrobeSpecies species)
    {
        return new EditorAutoEvoRun(Editor.CurrentGame.GameWorld, Editor.CurrentGame.GameWorld.AutoEvoGlobalCache,
            Editor.EditedBaseSpecies, species, Editor.TargetPatch);
    }

    private void OnEnergyBalanceOptionsChanged()
    {
        CalculateEnergyAndCompoundBalance(editedMicrobeOrganelles, Membrane);

        UpdateFinishButtonWarningVisibility();
    }

    private void OnResourceLimitingModeChanged()
    {
        CalculateEnergyAndCompoundBalance(editedMicrobeOrganelles, Membrane);

        UpdateFinishButtonWarningVisibility();
    }

    private ResolvedMicrobeTolerances CalculateLatestTolerances()
    {
        if (IsMulticellularEditor)
        {
            return MicrobeEnvironmentalToleranceCalculations.ResolveToleranceValues(Editor.CalculateRawTolerances());
        }

        var resolved = MicrobeEnvironmentalToleranceCalculations.ResolveToleranceValues(CalculateRawTolerances());
        resolved.ProcessSpeedModifier *= CalculatePhysiology(morphology).MetabolismFactor;
        return resolved;
    }

    /// <summary>
    ///   Calculates the energy balance and compound balance for a cell with the given organelles and membrane
    /// </summary>
    private void CalculateEnergyAndCompoundBalance(IReadOnlyList<OrganelleTemplate> organelles,
        MembraneType membrane, BiomeConditions? biome = null)
    {
        biome ??= Editor.CurrentPatch.Biome;

        bool moving = organismStatisticsPanel.CalculateBalancesWhenMoving;

        IBiomeConditions conditionsData = biome;

        if (organismStatisticsPanel.ResourceLimitingMode != ResourceLimitingMode.AllResources)
        {
            conditionsData = new BiomeResourceLimiterAdapter(organismStatisticsPanel.ResourceLimitingMode,
                conditionsData);
        }

        energyBalanceInfo = new EnergyBalanceInfoFull();
        energyBalanceInfo.SetupTrackingForRequiredCompounds();

        var cell = statisticsCalculator.PrepareCell(organelles, CalculateEditedCellSizePenalty(organelles));
        var tolerances = CalculateLatestTolerances();

        // Processes using compounds the cell (or the organism it is part of) makes itself are limited by how much is
        // made
        var supplyLimits = statisticsCalculator.CalculateSupplyLimits(cell, membrane, conditionsData, tolerances,
            moving, Editor.CurrentGame.GameWorld.WorldSettings, Editor, CalculatePhysiology(morphology).StorageFactor);

        statisticsCalculator.CalculateEnergyBalance(cell, membrane, conditionsData, tolerances, moving,
            Editor.CurrentGame.GameWorld.WorldSettings, organismStatisticsPanel.CompoundAmountType, supplyLimits,
            energyBalanceInfo);

        organismStatisticsPanel.UpdateEnergyBalance(energyBalanceInfo);
        UpdateMaintenanceTooltips(membrane, tolerances, biome.Ph);
        systemsPanel?.Membrane.UpdateReadings(energyBalanceInfo.Maintenance, CalculateHitpoints());

        if (Visible)
        {
            TutorialState?.SendEvent(TutorialEventType.MicrobeEditorPlayerEnergyBalanceChanged,
                new EnergyBalanceEventArgs(energyBalanceInfo), this);
        }

        float nominalStorage = 0;
        Dictionary<Compound, float>? specificStorages = null;

        // This takes balanceType into account as well, https://github.com/Revolutionary-Games/Thrive/issues/2068
        var compoundBalanceData = statisticsCalculator.CalculateCompoundBalance(cell,
            organismStatisticsPanel.BalanceDisplayType, organismStatisticsPanel.CompoundAmountType, conditionsData,
            energyBalanceInfo, ref specificStorages, ref nominalStorage, tolerances, supplyLimits,
            CalculatePhysiology(morphology).StorageFactor);

        var dayDependentCompounds = statisticsCalculator.CalculateDayDependentCompounds(cell, conditionsData,
            tolerances, organismStatisticsPanel.CompoundAmountType, supplyLimits);

        UpdateCompoundBalances(compoundBalanceData, dayDependentCompounds);

        // At night the processes using stored compounds are not limited by how much is made, so the ATP equilibrium
        // needs its own energy balance with the night limits (max speed display doesn't use the energy balance)
        var nightEnergyBalance = energyBalanceInfo;
        if (organismStatisticsPanel.BalanceDisplayType == BalanceDisplayType.EnergyEquilibrium)
        {
            nightEnergyBalance = new EnergyBalanceInfoFull();
            statisticsCalculator.CalculateEnergyBalance(cell, membrane, conditionsData, tolerances, moving,
                Editor.CurrentGame.GameWorld.WorldSettings, CompoundAmountType.Minimum, supplyLimits,
                nightEnergyBalance);
        }

        // TODO: should this skip on being affected by the resource limited?
        // The night limits assume compounds made during the day are stored, so this shows how fast those are used
        var nightBalanceData = statisticsCalculator.CalculateCompoundBalance(cell,
            organismStatisticsPanel.BalanceDisplayType, CompoundAmountType.Minimum, conditionsData, nightEnergyBalance,
            ref specificStorages, ref nominalStorage, tolerances, supplyLimits,
            CalculatePhysiology(morphology).StorageFactor);

        UpdateCompoundLastingTimes(compoundBalanceData, nightBalanceData, nominalStorage,
            specificStorages ?? throw new Exception("Special storages should have been calculated"),
            dayDependentCompounds);

        HandleProcessList(energyBalanceInfo, conditionsData, supplyLimits);
        readoutStyle?.InvalidateLinks();
    }

    /// <summary>
    ///   Calculates the total specialization of the edited cell. Adjacency is ignored as this editor doesn't know
    ///   about cell positions, but the organism size penalty is included when editing a multicellular cell type.
    /// </summary>
    private float CalculateEditedCellTotalSpecialization(IReadOnlyList<OrganelleTemplate> organelles)
    {
        return MicrobeInternalCalculations.CalculateSpecializationBonus(organelles, tempMemory3) *
            CalculateEditedCellSizePenalty(organelles);
    }

    /// <summary>
    ///   Calculates the organism size penalty for the edited cell, 1 if the penalty doesn't apply
    /// </summary>
    private float CalculateEditedCellSizePenalty(IReadOnlyList<OrganelleTemplate> organelles)
    {
        if (!Editor.TryCalculateOrganismHexCountWithEditedCell(organelles, out var totalHexCount))
            return 1;

        return CellBodyPlanInternalCalculations.CalculateSizePenaltyMultiplier(totalHexCount,
            Editor.EditedBaseSpecies.GetSizeCostMultiplier(Editor.CurrentGame.GameWorld.WorldSettings));
    }

    private void HandleProcessList(EnergyBalanceInfoFull energyBalance, IBiomeConditions biome,
        in CellEditorStatisticsCalculator.CellSupplyLimits supplyLimits)
    {
        var processes = new List<TweakedProcess>();
        ProcessSystem.ComputeActiveProcessList(editedMicrobeOrganelles, ref processes);

        var tolerances = CalculateLatestTolerances();
        var processStatistics = statisticsCalculator.CalculateProcessStatistics(editedMicrobeOrganelles,
            processes, tolerances, energyBalance, biome,
            CalculateEditedCellSizePenalty(editedMicrobeOrganelles.Organelles), supplyLimits, processInspections);

        organismStatisticsPanel.UpdateProcessList(processStatistics);
    }

    private void InspectSystem(OrganelleTemplate system)
    {
        var main = OrganelleCard.GetMainProcess(system);
        if (main != null)
            InspectProcess(processInspections.FindIndex(p => p.Process.Process == main));
    }

    private void InspectProcess(int index)
    {
        if (index < 0 || index >= processInspections.Count)
            return;

        var scores = IsMulticellularEditor ? Editor.CalculateRawTolerances() : CalculateRawTolerances();
        foreach (var inspection in processInspections)
            inspection.DescribeCell(editedMicrobeOrganelles.Organelles, scores);

        ProcessInspector.ShowEditor(this, new List<ProcessInspection>(processInspections), index,
            Editor.CurrentPatch.VisibleName);
    }

    /// <summary>
    ///   If not hovering over an organelle, render the to-be-placed organelle
    /// </summary>
    private void RenderHighlightedOrganelle(int q, int r, int rotation, OrganelleDefinition shownOrganelleDefinition,
        IReadOnlyOrganelleUpgrades? upgrades)
    {
        RenderHoveredHex(q, r, shownOrganelleDefinition.GetRotatedHexes(rotation), isPlacementProbablyValid,
            out bool hadDuplicate);

        bool showModel = !hadDuplicate;

        // A pilus keeps its inherited profile while being moved in hex view.
        bool bacterialPilus = !HasNucleus && shownOrganelleDefinition.HasPilusComponent;
        if (showModel && shownOrganelleDefinition.TryGetGraphicsScene(upgrades, out var modelInfo, bacterialPilus))
        {
            var organelleModel = HoverModels[usedHoverModel++];

            OrganelleModelPresentation.ApplyTransform(organelleModel, shownOrganelleDefinition, new Hex(q, r),
                rotation, upgrades);

            organelleModel.Visible = true;

            UpdateOrganellePlaceHolderScene(organelleModel, modelInfo, Hex.GetRenderPriority(new Hex(q, r)),
                shownOrganelleDefinition, upgrades);

            if (organelleModel.InstancedNode is BacterialPilus pilus)
            {
                var source = MovingPlacedHex ?? PendingEndosymbiontPlace?.PlacedOrganelle;
                var data = MembraneComputationHelpers.GetOrComputeMembraneShape([], Membrane, true, morphology);
                organelleModel.Transform = Transform3D.Identity;
                pilus.Apply(data, source?.VisualOrigin ??
                    OrganelleTemplate.FindVisualOrigin(editedMicrobeOrganelles, shownOrganelleDefinition), upgrades,
                    editedMicrobeOrganelles.Organelles);
            }
        }
    }

    /// <summary>
    ///   Places an organelle of the specified type under the cursor and also applies symmetry to
    ///   place multiple at once.
    /// </summary>
    /// <returns>True when at least one organelle got placed</returns>
    private bool AddOrganelle(string organelleType)
    {
        var definition = GetOrganelleDefinition(organelleType);
        if (!placeablePartSelectionElements.TryGetValue(definition, out var part) ||
            part.Undiscovered || part.Locked || (!definition.LAWK && Editor.CurrentGame.GameWorld.WorldSettings.LAWK))
        {
            return false;
        }

        GetMouseHex(out int q, out int r);

        var placementActions = new List<EditorAction>();

        // For multi hex organelles we keep track of positions that got filled in
        var usedHexes = new HashSet<Hex>();

        HexEditorSymmetry? overrideSymmetry =
            componentBottomLeftButtons.SymmetryEnabled ? null : HexEditorSymmetry.None;

        RunWithSymmetry(q, r,
            (attemptQ, attemptR, rotation, _) =>
            {
                var organelle = new OrganelleTemplate(definition, new Hex(attemptQ, attemptR), rotation);

                var hexes = organelle.RotatedHexes.Select(h => h + new Hex(attemptQ, attemptR)).ToList();

                foreach (var hex in hexes)
                {
                    if (usedHexes.Contains(hex))
                    {
                        // Duplicate with already placed
                        return;
                    }
                }

                var placed = CreatePlaceActionIfPossible(organelle);

                if (placed != null)
                {
                    placementActions.Add(placed);

                    foreach (var hex in hexes)
                    {
                        usedHexes.Add(hex);
                    }
                }
            }, overrideSymmetry);

        if (placementActions.Count < 1)
            return false;

        var multiAction = new CombinedEditorAction(placementActions);

        return EnqueueAction(multiAction);
    }

    /// <summary>
    ///   Helper for AddOrganelle
    /// </summary>
    private CombinedEditorAction? CreatePlaceActionIfPossible(OrganelleTemplate organelle)
    {
        if (MicrobePreviewMode)
            return null;

        if (!IsValidPlacement(organelle, true))
        {
            // Play Sound
            Editor.OnInvalidAction();
            return null;
        }

        return CreateAddOrganelleAction(organelle);
    }

    private bool IsValidPlacement(OrganelleTemplate organelle, bool allowOverwritingCytoplasm)
    {
        bool notPlacingCytoplasm = organelle.Definition.InternalName != cytoplasm.InternalName;

        if (!allowOverwritingCytoplasm)
            notPlacingCytoplasm = false;

        return editedMicrobeOrganelles.CanPlaceAndIsTouching(organelle,
            notPlacingCytoplasm, hexTemporaryMemory, hexTemporaryMemory2,
            notPlacingCytoplasm);
    }

    private CombinedEditorAction? CreateAddOrganelleAction(OrganelleTemplate organelle)
    {
        var definition = organelle.Definition;
        bool singleSystem = editedMicrobeOrganelles.BacterialGeometry != null &&
            (definition.HasMovementComponent || definition.HasPilusComponent);
        if ((definition.Unique || singleSystem) && HasOrganelle(definition))
        {
            // A unique organelle or bacterial appendage system is already installed.
            return null;
        }

        if (definition.DisabledForGameplay || (definition.RequiresNucleus && !HasNucleus))
        {
            return null;
        }

        // Reacquiring a system restores its inherited upgrades, even after a change of form.
        if (editedMicrobeOrganelles.BacterialGeometry != null &&
            OrganelleUpgradeChoice.FormConflict(definition, organelle.Upgrades, morphology.Form) is { } conflict)
        {
            ToolTipManager.Instance.ShowPopup(conflict, 2.5f);
            return null;
        }

        if (definition.IsIncompatibleWithMembrane(Membrane))
        {
            // You put an organelle incompatible with the current membrane
            ToolTipManager.Instance.ShowPopup(Localization.Translate("PLACEMENT_BLOCKED_BECAUSE_INCOMPATIBLE_MEMBRANE"),
                1.5f);

            return null;
        }

        // This used to deselect things if we created an action for a unique organelle, however, that could trigger
        // on placement fail so that code is now on action success callback

        // Duplicates and removal followed by re-addition in the same edit keep their original pattern.
        organelle.VisualOrigin = OrganelleTemplate.FindVisualOrigin(editedMicrobeOrganelles, definition);
        if (organelle.VisualOrigin == 0 && Editor.EditedCellProperties is MicrobeSpecies cell)
        {
            var world = Editor.CurrentGame.GameWorld;
            organelle.VisualOrigin = BacterialExpression.InheritedSystem(cell, organelle)?.VisualOrigin ??
                world.UnlockProgress.VisualOriginFor(world, Editor.CurrentPatch, cell, definition);
        }

        var replacedCytoplasmActions = GetReplacedCytoplasmRemoveAction([organelle]).Cast<EditorAction>().ToList();

        var action = new SingleEditorAction<OrganellePlacementActionData>(DoOrganellePlaceAction,
            UndoOrganellePlaceAction,
            new OrganellePlacementActionData(organelle, organelle.Position, organelle.Orientation));

        replacedCytoplasmActions.Add(action);
        return new CombinedEditorAction(replacedCytoplasmActions);
    }

    /// <summary>
    ///   Finishes an organelle move
    /// </summary>
    /// <returns>True if the organelle move succeeded.</returns>
    private bool MoveOrganelle(OrganelleTemplate organelle, Hex newLocation, int newRotation)
    {
        // TODO: consider allowing rotation inplace (https://github.com/Revolutionary-Games/Thrive/issues/2993)

        if (MicrobePreviewMode)
            return false;

        // Make sure placement is valid
        if (!IsMoveTargetValid(newLocation, newRotation, organelle))
            return false;

        var multiAction = GetMultiActionWithOccupancies([(newLocation, newRotation)], [organelle], true);

        // Too low mutation points, cancel move
        if (Editor.MutationPoints < Editor.WhatWouldActionsCost(multiAction.Data))
        {
            CancelCurrentAction();
            Editor.OnInsufficientMP(false);
            return false;
        }

        EnqueueAction(multiAction);

        // It's assumed that the above enqueue can't fail, otherwise the reference to MovingPlacedHex may be
        // permanently lost (as the code that calls this assumes it's safe to set MovingPlacedHex to null
        // when we return true)
        return true;
    }

    private bool IsNegativeAtpProduction()
    {
        return energyBalanceInfo != null &&
            energyBalanceInfo.TotalProduction < energyBalanceInfo.TotalConsumptionStationary;
    }

    private void OnPostNewMicrobeChange()
    {
        UpdateMembraneButtons(Membrane.InternalName);
        UpdateStats();
        if (MicrobePreviewMode)
            UpdateMorphologyControls(morphology);

        OnRigidityChanged();

        autoEvoPrediction.MarkDirty();
        suggestionDirty = true;

        cellPreview.MarkLayoutDirty();
        organelleDataDirty = true;
    }

    private void OnRigidityChanged()
    {
        UpdateRigiditySlider((int)Math.Round(Rigidity * Constants.MEMBRANE_RIGIDITY_SLIDER_TO_VALUE_RATIO));

        organismStatisticsPanel.UpdateSpeed(CalculateSpeed());
        organismStatisticsPanel.UpdateRotationSpeed(CalculateRotationSpeed());
        float hitpoints = CalculateHitpoints();
        organismStatisticsPanel.UpdateHitpoints(hitpoints);
        if (energyBalanceInfo != null)
            systemsPanel?.Membrane.UpdateReadings(energyBalanceInfo.Maintenance, hitpoints);

        // Osmoregulation efficiency may play a role in the suggestion, so queue a new one
        suggestionDirty = true;
        autoEvoPrediction.MarkDirty();
    }

    private void UpdateStats()
    {
        organismStatisticsPanel.UpdateSpeed(CalculateSpeed());
        organismStatisticsPanel.UpdateRotationSpeed(CalculateRotationSpeed());
        organismStatisticsPanel.UpdateHitpoints(CalculateHitpoints());
        organismStatisticsPanel.UpdateArmorPoints(CalculateArmorPoints());

        if (storageValueBreakdown == null)
        {
            storageValueBreakdown = new StorageValueBreakdown();
        }
        else
        {
            storageValueBreakdown.Clear();
        }

        GetAdditionalCapacities(out _, storageValueBreakdown);
        organismStatisticsPanel.UpdateStorage(storageValueBreakdown);

        bool canEngulf = MicrobeInternalCalculations.CanEngulf(editedMicrobeOrganelles.Organelles);
        organismStatisticsPanel.UpdateDigestionVisibility(canEngulf);
        if (canEngulf)
        {
            organismStatisticsPanel.UpdateTotalDigestionSpeed(CalculateTotalDigestionSpeed());
            organismStatisticsPanel.UpdateDigestionEfficiencies(CalculateDigestionEfficiencies());
        }

        var (ammoniaCost, phosphatesCost) = CalculateOrganellesCosts();
        organismStatisticsPanel.UpdateOrganellesCost(ammoniaCost, phosphatesCost);
    }

    /// <summary>
    ///   Lock / unlock the organelles that need a nucleus or have other requirements
    /// </summary>
    private void UpdatePartsAvailability(List<OrganelleDefinition> placedUniqueOrganelles)
    {
        foreach (var organelle in placeablePartSelectionElements.Keys)
        {
            UpdatePartAvailability(placedUniqueOrganelles, organelle);
        }
    }

    private void UpdateMembraneAvailability()
    {
        foreach (var membrane in membraneSelectionElements)
        {
            membrane.Value.Locked = false;

            var tooltip = GetSelectionTooltip(membrane.Key.InternalName, "membraneSelection");
            tooltip?.IncompatibleOrganelles?.Clear();
        }

        if (IsMacroscopicEditor)
        {
            // Lock all due to being in macroscopic
            foreach (var membrane in membraneSelectionElements)
            {
                membrane.Value.Locked = true;
            }
        }
        else
        {
            // Lock only membranes that are incompatible with current organelles
            foreach (var organelle in editedMicrobeOrganelles)
            {
                if (organelle.Definition.IncompatibleMembranes == null)
                    continue;

                foreach (var membrane in organelle.Definition.IncompatibleMembranes)
                {
                    if (!membraneSelectionElements.TryGetValue(membrane, out var button))
                        continue;

                    button.Locked = true;

                    var tooltip = GetSelectionTooltip(membrane.InternalName, "membraneSelection");
                    if (tooltip != null)
                    {
                        tooltip.IncompatibleOrganelles ??= new HashSet<OrganelleDefinition>();
                        tooltip.IncompatibleOrganelles.Add(organelle.Definition);
                    }
                }
            }
        }

        foreach (var membrane in membraneSelectionElements)
        {
            var tooltip = GetSelectionTooltip(membrane.Key.InternalName, "membraneSelection");

            if (IsMacroscopicEditor)
            {
                // In macroscopic editor, lock all tooltips due to it
                tooltip?.LockDueToMacroscopic();
            }
            else
            {
                tooltip?.UpdateIncompatibleOrganelles();
            }
        }
    }

    private void RefreshSystems()
    {
        readoutStyle?.InvalidateLinks();
        if (EditingSystems)
        {
            structureTabButton.Text = Localization.Translate("BACTERIAL_SYSTEMS_TAB");
            systemsPanel!.Refresh(editedMicrobeOrganelles.Organelles, morphology, Editor.FreeBuilding);
        }
        else if (systemsPanel != null && HasNucleus && MovingPlacedHex == null)
        {
            systemsPanel.ShowOrganelles(editedMicrobeOrganelles.Organelles, item =>
            {
                if (!CanCancelAction && editedMicrobeOrganelles.Contains(item))
                    ShowOrganelleMenu(new[] { item });
            }, InspectSystem, ModifyOrganelle, ChangeSlider);
        }
    }

    private void ShowPartsPalette(bool open)
    {
        if (systemsPanel == null)
            return;

        systemsPanel.Visible = !open;
        var palette = structureTab.GetNode<ScrollContainer>("ScrollContainer");
        palette.Visible = open;
        if (open)
            palette.ScrollVertical = 0;
    }

    private void ChangeSlider(OrganelleTemplate system, OrganelleSlider slider, int level, bool preview)
    {
        if (!preview)
            EndOrganelleUpgradeCostPreview();

        if (CanCancelAction || !editedMicrobeOrganelles.Contains(system))
        {
            return;
        }

        var previous = system.ModifiableUpgrades ?? new OrganelleUpgrades();
        var next = previous.Clone();
        next.SetSlider(slider, level);

        // Restore committed stats and appearance on release, including cancelled and unaffordable edits.
        if (slider.Effect == OrganelleSlider.Kind.WallThickness)
        {
            organismStatisticsPanel.UpdateArmorPoints(preview ? slider.WallArmorPoints(level) : CalculateArmorPoints());
        }
        else if (slider.Effect == OrganelleSlider.Kind.Penetration)
        {
            cellPreview.PreviewPenetration(preview ? level : slider.Level(previous));
        }
        else if (slider.Effect == OrganelleSlider.Kind.ReassemblySpeed)
        {
            cellPreview.PreviewReassemblyRate = preview ? slider.Factor(level) : null;
        }

        if (EditingSystems && (slider.IsPilusSetting ||
                slider.Effect is OrganelleSlider.Kind.Expression or OrganelleSlider.Kind.WallThickness))
        {
            float value = slider.Effect == OrganelleSlider.Kind.Expression ? slider.Factor(level) : level;
            cellPreview.PreviewExpression(editedMicrobeOrganelles.Organelles, morphology,
                preview ? system : null, value, slider);
        }

        if (!preview && next.Equals(previous))
            return;

        var action = new OrganelleUpgradeActionData(previous, next, system);
        if (preview)
        {
            ShowOrganelleUpgradeCostPreview(action);
        }
        else if (!ApplyOrganelleUpgrade(action))
        {
            RefreshSystems();
        }
    }

    private void AddSystem(OrganelleDefinition definition)
    {
        if (!EditingSystems || CanCancelAction ||
            (!definition.LAWK && Editor.CurrentGame.GameWorld.WorldSettings.LAWK) ||
            !placeablePartSelectionElements.TryGetValue(definition, out var part) ||
            part.Locked || part.Undiscovered || !part.Visible || HasOrganelle(definition))
        {
            return;
        }

        var addition = new OrganelleTemplate(definition, new Hex(0, 0), 0);
        var ancestor = (MicrobeSpecies)Editor.EditedBaseSpecies;
        var inherited = BacterialExpression.InheritedSystem(ancestor, addition);

        // Removing and re-adding an inherited system must preserve its expression and upgrades.
        addition.ModifiableUpgrades = inherited?.ModifiableUpgrades?.Clone();

        if (!BacterialSystemLayout.FindSpace(editedMicrobeOrganelles, addition))
        {
            Editor.OnInvalidAction();
            return;
        }

        var action = CreateAddOrganelleAction(addition);
        if (action == null)
            return;

        // Eukaryotes use physical organelles. Repack them in the same edit and retain their settings.
        if (ReferenceEquals(definition, nucleus))
        {
            var transition = new List<EditorAction> { action };
            foreach (var (system, position) in BacterialSystemLayout.NucleusMoves(editedMicrobeOrganelles, addition))
                transition.Add(CreateOrganelleMoveAction(system, position, system.Orientation));

            action = new CombinedEditorAction(transition);
        }

        TutorialState?.SendEvent(TutorialEventType.MicrobeEditorOrganelleToPlaceChanged,
            new StringEventArgs(definition.InternalName), this);
        if (EnqueueAction(action))
        {
            TutorialState?.SendEvent(TutorialEventType.MicrobeEditorOrganellePlaced,
                new OrganellePlacedEventArgs(definition), this);
        }
    }

    private void RemoveSystem(OrganelleTemplate target)
    {
        if (!EditingSystems || CanCancelAction)
            return;

        if (!BacterialSystemLayout.CanRemove(editedMicrobeOrganelles, target))
        {
            Editor.OnInvalidAction();
            return;
        }

        int deleted = 0;
        var removal = TryCreateRemoveHexAtAction(target.Position, ref deleted);
        if (removal == null)
            return;

        EnqueueAction(new CombinedEditorAction(removal));
    }

    private void OnOrganelleToPlaceSelected(string organelle)
    {
        if (systemsPanel is { HexMode: true } && !EditingSystems)
            ShowPartsPalette(false);

        if (EditingSystems || ActiveActionName == organelle)
            return;

        ActiveActionName = organelle;

        ApplySymmetryForCurrentOrganelle();
        UpdateOrganelleButtons(organelle);
    }

    private void DeselectOrganelleToPlace()
    {
        ActiveActionName = null;
        UpdateOrganelleButtons(null);
    }

    private void UpdateOrganelleButtons(string? selectedOrganelle)
    {
        // Update the icon highlightings
        foreach (var selection in placeablePartSelectionElements.Values)
        {
            selection.Selected = selection.Name.ToString() == selectedOrganelle;
        }
    }

    private void UpdateMembraneButtons(string membrane)
    {
        // Update the icon highlightings
        foreach (var selection in membraneSelectionElements.Values)
        {
            selection.Selected = selection.Name.ToString() == membrane;
        }
    }

    private void OnOrganellesChanged()
    {
        if (systemsPanel != null && showingSystems != EditingSystems)
            ApplySelectionMenuTab();

        UpdateAlreadyPlacedVisuals();
        membraneColour.Color = Colour;

        if (MicrobePreviewMode)
        {
            UpdateMorphologyVisibility();
            if (morphologyPanel.Visible)
                UpdateMorphologyControls(morphology);
        }

        UpdateArrow();

        UpdatePartsAvailability(PlacedUniqueOrganelles.ToList());

        UpdatePatchDependentBalanceData();

        // Send to gui current status of cell
        organismStatisticsPanel.UpdateSize(HasNucleus ? MicrobeHexSize : MathF.Round(morphology.RelativeVolume, 2));
        UpdateStats();

        if (!IsMulticellularEditor)
        {
            // Tolerances are now affected by organelle changes, so re-trigger calculating them
            TriggerOnTolerancesChanged(tolerancesEditor.CurrentTolerances);
            tolerancesEditor.OnDataTolerancesDependOnChanged();
        }

        UpdateCellVisualization();

        autoEvoPrediction.MarkDirty();
        suggestionDirty = true;

        UpdateFinishButtonWarningVisibility();

        // Updated here to make sure everything else has been updated first so tooltips are accurate
        UpdateOrganelleUnlockTooltips();

        UpdateGrowthOrderUI();

        UpdateSpecializationDisplay();

        UpdateMembraneAvailability();
    }

    /// <summary>
    ///   This destroys and creates again entities to represent all the currently placed organelles. Call this whenever
    ///   editedMicrobeOrganelles is changed.
    /// </summary>
    private void UpdateAlreadyPlacedVisuals()
    {
        editedMicrobeOrganelles.GetIslandHexes(islandResults, islandsWorkMemory1, islandsWorkMemory2,
            islandsWorkMemory3);

        // TODO: The code below is partly duplicate to CellHexPhotoBuilder. If this is changed that needs changes too.
        // Build the entities to show the current microbe
        UpdateAlreadyPlacedHexes(editedMicrobeOrganelles.Select(o => (o.Position, o.RotatedHexes,
            Editor.HexPlacedThisSession<OrganelleTemplate, CellType>(o))), islandResults, microbePreviewMode);

        int nextFreeOrganelle = 0;

        foreach (var organelle in editedMicrobeOrganelles)
        {
            // Hexes are handled by UpdateAlreadyPlacedHexes

            // Model of the organelle
            if (organelle.Definition.TryGetGraphicsScene(organelle.Upgrades, out var modelInfo,
                    organelle.BacterialGeometry != null))
            {
                if (nextFreeOrganelle >= PlacedModels.Count)
                {
                    // New organelle model needed
                    PlacedModels.Add(CreatePreviewModelHolder());
                }

                var organelleModel = PlacedModels[nextFreeOrganelle++];

                organelleModel.Visible = !MicrobePreviewMode;
                OrganelleModelPresentation.ApplyPlacedModel(organelleModel, organelle, modelInfo,
                    temporaryDisplayerFetchList, Membrane, editedMicrobeOrganelles.Organelles,
                    Editor.EditedCellProperties);
            }
        }

        while (nextFreeOrganelle < PlacedModels.Count)
        {
            PlacedModels[PlacedModels.Count - 1].DetachAndQueueFree();
            PlacedModels.RemoveAt(PlacedModels.Count - 1);
        }
    }

    private void SetSpeciesInfo(string name, MembraneType membrane, Color colour, float rigidity,
        BehaviourDictionary? behaviour)
    {
        componentBottomLeftButtons.SetNewName(name);

        membraneColour.Color = colour;

        UpdateMembraneButtons(membrane.InternalName);
        SetMembraneTooltips(membrane);

        UpdateRigiditySlider((int)Math.Round(rigidity * Constants.MEMBRANE_RIGIDITY_SLIDER_TO_VALUE_RATIO));

        // TODO: put this call in some better place (also in CellBodyPlanEditorComponent)
        if (!IsMulticellularEditor)
        {
            behaviourEditor.UpdateAllBehaviouralSliders(behaviour ??
                throw new ArgumentNullException(nameof(behaviour)));
        }

        // Tolerances are applied directly in the OnEditorSpeciesSetup method
    }

    private void OnMovePressed()
    {
        if (Settings.Instance.MoveOrganellesWithSymmetry.Value)
        {
            // Start moving the organelles symmetrically to the clicked organelle.
            StartHexMoveWithSymmetry(organelleMenu.GetSelectedThatAreStillValid(editedMicrobeOrganelles));
        }
        else
        {
            StartHexMove(organelleMenu.GetSelectedThatAreStillValid(editedMicrobeOrganelles).FirstOrDefault());
        }
    }

    private void OnDeletePressed()
    {
        int alreadyDeleted = 0;
        var targets = organelleMenu.GetSelectedThatAreStillValid(editedMicrobeOrganelles)
            .Select(o => TryCreateRemoveHexAtAction(o.Position, ref alreadyDeleted)).WhereNotNull().ToList();

        if (targets.Count < 1)
        {
            GD.PrintErr("No targets found to delete");
            return;
        }

        var action = new CombinedEditorAction(targets);

        EnqueueAction(action);
    }

    private void OnModifyPressed()
    {
        var targetOrganelle = organelleMenu.GetSelectedThatAreStillValid(editedMicrobeOrganelles).FirstOrDefault();

        if (targetOrganelle == null)
        {
            GD.PrintErr("Target to modify has disappeared");
            return;
        }

        ModifyOrganelle(targetOrganelle);
    }

    private void ModifyOrganelle(OrganelleTemplate targetOrganelle, Control? origin = null)
    {
        if (CanCancelAction || !editedMicrobeOrganelles.Contains(targetOrganelle))
            return;

        if (!OrganelleUpgradeGUI.IsAvailable(targetOrganelle.Definition, targetOrganelle.BacterialGeometry != null))
        {
            GD.PrintErr("Attempted to modify an organelle that can't be upgraded");
            return;
        }

        if (TutorialState?.Enabled == true)
        {
            TutorialState.SendEvent(TutorialEventType.MicrobeEditorOrganelleModified, EventArgs.Empty, this);
        }

        organelleUpgradeGUI.OpenForOrganelle(targetOrganelle, this, Editor, CostMultiplier, Editor.CurrentGame, origin);
    }

    /// <summary>
    ///   Lock / unlock organelle buttons that need a nucleus or are already placed (if unique)
    /// </summary>
    private void UpdatePartAvailability(List<OrganelleDefinition> placedUniqueOrganelles,
        OrganelleDefinition organelle)
    {
        var item = placeablePartSelectionElements[organelle];

        if (organelle.Unique && placedUniqueOrganelles.Contains(organelle))
        {
            item.Locked = true;
        }
        else if (organelle.RequiresNucleus && !placedUniqueOrganelles.Contains(nucleus))
        {
            item.Locked = true;
        }
        else if (organelle.IncompatibleMembraneNames != null
                 && organelle.IncompatibleMembraneNames.Contains(Membrane.InternalName))
        {
            item.Locked = true;
        }
        else
        {
            item.Locked = false;
        }

        item.RecentlyUnlocked = Editor.CurrentGame.GameWorld.UnlockProgress.RecentlyUnlocked(organelle);
        if (organelle.RequiresDevelopment && !EditingSystems)
        {
            item.UpdateDevelopment(!HasOrganelle(organelle),
                () => OnOrganelleToPlaceSelected(organelle.InternalName));
        }
    }

    /// <summary>
    ///   Creates part and membrane selection buttons
    /// </summary>
    /// <remarks>
    ///   <para>
    ///     This doesn't multiply the shown MP Cost by the cost factor as this is called much earlier before editor is
    ///     initialized proper, for that use <see cref="UpdateMicrobePartSelections"/> or <see cref="UpdateMPCost"/>.
    ///   </para>
    /// </remarks>
    private void SetupMicrobePartSelections()
    {
        var simulationParameters = SimulationParameters.Instance;

        var organelleButtonGroup = new ButtonGroup();

        if (!TrySetupOrganelleSelections(simulationParameters, organelleButtonGroup))
            return;

        // Only the later stages still use the separate appearance tab.
        if (IsMulticellularEditor || IsMacroscopicEditor)
            SetupMembraneSelections(simulationParameters, new ButtonGroup());

        UpdateStageSelectionGroupVisibility();
    }

    private bool TrySetupOrganelleSelections(SimulationParameters simulationParameters,
        ButtonGroup organelleButtonGroup)
    {
        foreach (var organelle in simulationParameters.GetAllOrganelles().OrderBy(o => o.EditorButtonOrder))
        {
            if (organelle.DisabledForGameplay ||
                organelle.EditorButtonGroup == OrganelleDefinition.OrganelleGroup.Hidden)
            {
                continue;
            }

            var group = partsSelectionContainer.GetNode<CollapsibleList>(organelle.EditorButtonGroup.ToString());

            if (group == null)
            {
                GD.PrintErr("No node found for organelle selection button for ", organelle.InternalName);
                return false;
            }

            var control = organelleSelectionButtonScene.Instantiate<MicrobePartSelection>();
            control.Locked = organelle.Unimplemented;
            control.PartIconTint = organelle.IconTint;
            control.PartIcon = organelle.LoadedIcon ?? throw new Exception("Organelle with no icon");
            control.PartName = organelle.UntranslatedName;
            control.SelectionGroup = organelleButtonGroup;
            control.MPCost = Math.Min(organelle.MPCost * CostMultiplier, Constants.MAX_SINGLE_EDIT_MP_COST);
            control.Name = organelle.InternalName;

            // Special case with registering the tooltip here for an item with no associated organelle
            control.RegisterToolTipForControl(organelle.InternalName, "organelleSelection");

            group.AddItem(control);

            allPartSelectionElements.Add(organelle, control);

            if (organelle.Unimplemented)
                continue;

            // Only add items with valid organelles to the dictionary
            placeablePartSelectionElements.Add(organelle, control);

            control.Connect(MicrobePartSelection.SignalName.OnPartSelected,
                new Callable(this, nameof(OnOrganelleToPlaceSelected)));
        }

        return true;
    }

    private void SetupMembraneSelections(SimulationParameters simulationParameters, ButtonGroup membraneButtonGroup)
    {
        var membraneTypeSelection = membraneListScene.Instantiate<CollapsibleList>();
        membraneTypeSelection.DisplayName = Localization.Translate("MEMBRANE_TYPES");
        membraneTypeSelection.Columns = 3;
        morphologyPanel.AddSibling(membraneTypeSelection);
        morphologyPanel.GetParent().MoveChild(membraneTypeSelection, 0);

        foreach (var membraneType in simulationParameters.GetAllMembranes().OrderBy(m => m.EditorButtonOrder))
        {
            var control = organelleSelectionButtonScene.Instantiate<MicrobePartSelection>();
            control.PartIcon = membraneType.LoadedIcon;
            control.PartName = membraneType.UntranslatedName;
            control.SelectionGroup = membraneButtonGroup;

            // In multicellular changing membrane costs all MP
            control.MPCost = Constants.BASE_MUTATION_POINTS;

            control.Name = membraneType.InternalName;

            control.RegisterToolTipForControl(membraneType.InternalName, "membraneSelection");

            membraneTypeSelection.AddItem(control);

            membraneSelectionElements.Add(membraneType, control);

            control.Connect(MicrobePartSelection.SignalName.OnPartSelected,
                new Callable(this, nameof(OnMembraneSelected)));
        }
    }

    private void UpdateStageSelectionGroupVisibility()
    {
        // Multicellular parts only available (visible) in multicellular.
        // For now, there aren't any multicellular specific organelles so the section is hidden.
        partsSelectionContainer.GetNode<CollapsibleList>(nameof(OrganelleDefinition.OrganelleGroup.Multicellular))
            .Visible = IsMulticellularEditor;

        partsSelectionContainer.GetNode<CollapsibleList>(nameof(OrganelleDefinition.OrganelleGroup.Macroscopic))
            .Visible = IsMacroscopicEditor;
    }

    private bool HasNewName()
    {
        if (Editor.EditedCellProperties == null)
        {
            return false;
        }

        return Editor.EditedCellProperties.FormattedName != newName;
    }

    private void OnSpeciesNameChanged(string newText)
    {
        newName = newText;

        if (IsMulticellularEditor || IsMacroscopicEditor)
        {
            if (HasNewName())
            {
                var errorMessage = ValidateNewCellTypeName!(newText);
                componentBottomLeftButtons.ReportValidityOfName(errorMessage == null, errorMessage,
                    Localization.Translate("PLAYER_NAME_REQUIREMENTS"));
            }
            else
            {
                // The name hasn't changed and should remain valid
                componentBottomLeftButtons.ReportValidityOfName(true, null,
                    Localization.Translate("PLAYER_NAME_REQUIREMENTS"));
            }
        }
    }

    /// <summary>
    ///   "Searches" an organelle selection button by hiding the ones whose name doesn't include the input substring
    /// </summary>
    /// <remarks>
    ///   <para>
    ///     NOTE: this is not currently used
    ///   </para>
    /// </remarks>
    private void OnSearchBoxTextChanged(string newText)
    {
        var input = newText.ToLower(CultureInfo.InvariantCulture);

        var organelles = SimulationParameters.Instance.GetAllOrganelles()
            .Where(o => o.Name.ToLower(CultureInfo.CurrentCulture).Contains(input)).ToList();

        foreach (var node in placeablePartSelectionElements.Values)
        {
            // To show back organelles that simulation parameters didn't include
            if (string.IsNullOrEmpty(input))
            {
                node.Show();
                continue;
            }

            node.Hide();

            foreach (var organelle in organelles)
            {
                if (node.Name == organelle.InternalName)
                {
                    node.Show();
                }
            }
        }
    }

    /// <summary>
    ///   Copies current editor state to a species
    /// </summary>
    /// <param name="target">The species to copy to</param>
    /// <remarks>
    ///   <para>
    ///     TODO: it would be nice to unify this and the final apply properties to the edited species. There's also
    ///     almost a duplicate in OrganelleSuggestionCalculation
    ///   </para>
    /// </remarks>
    private void CopyEditedPropertiesToSpecies(MicrobeSpecies target)
    {
        target.MembraneType = Membrane;
        target.MembraneRigidity = Rigidity;
        target.Morphology = morphology;
        target.IsBacteria = true;

        target.Organelles.Clear();

        // TODO: if this is too slow to copy each organelle like this, we'll need to find a faster way to get the data
        // in, but that will require more locking
        foreach (var entry in editedMicrobeOrganelles.Organelles)
        {
            if (ReferenceEquals(entry.Definition, nucleus))
                target.IsBacteria = false;

            // We have to clone here, as we might have a suggestion run ongoing when we modify the edited organelles
            // already by, for example, moving something.
            // This also wastes some memory, but for now this is basically impossible to avoid.
            var newOrganelle = entry.Clone();

            target.Organelles.AddFast(newOrganelle, hexTemporaryMemory, hexTemporaryMemory2);
        }

        // Copy behaviour if it is known
        if (overwriteBehaviourForCalculations != null)
        {
            // Make a clone to make sure data cannot change while running
            target.ModifiableBehaviour = ((IReadOnlyBehaviourDictionary)overwriteBehaviourForCalculations).Clone();
        }

        target.CellTypeSpecializationBonus =
            MicrobeInternalCalculations.CalculateSpecializationBonus(target.Organelles, definitionCountWorkMemory);

        // Copy tolerances
        target.ModifiableTolerances.CopyFrom(tolerancesEditor.CurrentTolerances);
    }

    private void OnGrowthOrderChanged()
    {
        UpdateGrowthOrderUI();
    }

    private void SetLightLevelOption(int option)
    {
        // Show selected light level
        switch ((LightLevelOption)option)
        {
            case LightLevelOption.Day:
            {
                Editor.DayLightFraction = 1;
                break;
            }

            case LightLevelOption.Night:
            {
                Editor.DayLightFraction = 0;
                break;
            }

            case LightLevelOption.Average:
            {
                Editor.DayLightFraction = Editor.CurrentGame.GameWorld.LightCycle.AverageSunlight;
                break;
            }

            case LightLevelOption.Current:
            {
                Editor.DayLightFraction = Editor.CurrentGame.GameWorld.LightCycle.DayLightFraction;
                break;
            }

            default:
                throw new Exception("Invalid light level option");
        }
    }

    private void SetSelectionMenuTab(string tab)
    {
        var selection = (SelectionMenuTab)Enum.Parse(typeof(SelectionMenuTab), tab);

        if (selection == selectedSelectionMenuTab)
            return;

        GUICommon.Instance.PlayButtonPressSound();

        if (!BlockTabSwitchIfInProgressAction(CanCancelAction))
        {
            selectedSelectionMenuTab = selection;
            tutorialState?.SendEvent(TutorialEventType.CellEditorTabChanged, new StringEventArgs(tab), this);
        }

        ApplySelectionMenuTab();
    }

    private void ApplySelectionMenuTab()
    {
        // Hide all
        structureTab.Hide();
        appearanceTab.Hide();
        behaviourEditor.Hide();
        growthOrderTab.Hide();
        toleranceTab.Hide();

        bool systems = EditingSystems;
        showingSystems = systems;
        if (systemsPanel != null)
        {
            // A saved editor may still have the former membrane tab selected.
            if (selectedSelectionMenuTab == SelectionMenuTab.Membrane)
                selectedSelectionMenuTab = SelectionMenuTab.Structure;

            UpdateMorphologyVisibility();
            ShowPartsPalette(false);
            if (!systems)
                structureTabButton.Text = "STRUCTURE";
            componentBottomLeftButtons.SetSymmetryVisible(!systems);
            showGrowthOrderCoordinates.Visible = !systems;
            growthOrderGUI.ShowCoordinates = !systems && showGrowthOrderCoordinates.ButtonPressed;
            if (systems)
            {
                DeselectOrganelleToPlace();
            }
            else if (ActiveActionName == null)
            {
                OnOrganelleToPlaceSelected("cytoplasm");
            }

            RefreshSystems();
        }

        ShowGrowthOrder = !systems && selectedSelectionMenuTab is SelectionMenuTab.GrowthOrder;
        MicrobePreviewMode = systems || selectedSelectionMenuTab is SelectionMenuTab.Membrane;

        // Show selected
        switch (selectedSelectionMenuTab)
        {
            case SelectionMenuTab.Structure:
            {
                structureTab.Show();
                structureTabButton.ButtonPressed = true;
                break;
            }

            case SelectionMenuTab.Membrane:
            {
                UpdateMorphologyVisibility();
                UpdateMorphologyControls(morphology);
                appearanceTab.Show();
                appearanceTabButton.ButtonPressed = true;
                break;
            }

            case SelectionMenuTab.Behaviour:
            {
                behaviourEditor.Show();
                behaviourTabButton.ButtonPressed = true;
                break;
            }

            case SelectionMenuTab.GrowthOrder:
            {
                growthOrderTab.Show();
                growthOrderTabButton.ButtonPressed = true;

                UpdateGrowthOrderUI();
                break;
            }

            case SelectionMenuTab.Tolerance:
            {
                toleranceTab.Show();
                toleranceTabButton.ButtonPressed = true;
                break;
            }

            default:
                throw new Exception("Invalid selection menu tab");
        }
    }

    private void OnAutoEvoPredictionDetailsOpened()
    {
        TutorialState?.SendEvent(TutorialEventType.MicrobeEditorAutoEvoPredictionOpened, EventArgs.Empty, this);
    }

    private void OnAutoEvoPredictionComplete(AutoEvoRun run, Species playerSpeciesOriginal, Species playerSpeciesNew)
    {
        autoEvoPredictionPanel.DisplayRun(run, playerSpeciesOriginal, playerSpeciesNew,
            PreviousPlayerGatheredEnergy, Editor.CurrentPatch);
    }

    private OrganelleDefinition GetOrganelleDefinition(string name)
    {
        return SimulationParameters.Instance.GetOrganelleType(name);
    }

    private void ApplySymmetryForCurrentOrganelle()
    {
        if (ActiveActionName == null)
            return;

        var organelle = GetOrganelleDefinition(ActiveActionName);
        componentBottomLeftButtons.SymmetryEnabled = !organelle.Unique;
    }

    private bool IsUninitializedAndIsMulticellular()
    {
        if ((IsMulticellularEditor || IsMacroscopicEditor) && editedMicrobeOrganelles.Organelles.Count < 1)
            return true;

        return false;
    }

    private void SendChemosynthesisInfoToAchievements()
    {
        float chemosynthesis = 0;
        bool ignoredCytoplasm = false;

        foreach (var organelleTemplate in editedMicrobeOrganelles)
        {
            // Ignore one cytoplasm
            if (ReferenceEquals(organelleTemplate.Definition, cytoplasm) && !ignoredCytoplasm)
            {
                ignoredCytoplasm = true;
                continue;
            }

            var definition = organelleTemplate.Definition;

            foreach (var process in definition.RunnableProcesses)
            {
                bool productionProcess = process.Process.Outputs.Any(c => c.Key.ID is Compound.Glucose or Compound.ATP);

                bool chemosynthesisProcess = process.Process.Inputs.Any(c => c.Key.ID is Compound.Hydrogensulfide);

                if (productionProcess && !chemosynthesisProcess)
                {
                    // Ignore glucolysis in chemo-synthesising proteins
                    if (ReferenceEquals(organelleTemplate.Definition, chemoSynthesizingProteins))
                    {
                        continue;
                    }

                    // Uses some other energy source than chemosynthesis
                    return;
                }

                if (chemosynthesisProcess)
                {
                    chemosynthesis += process.Process.Outputs.SumValues();
                }
            }
        }

        // The threshold is pretty low as the chemo-synthesising proteins don't produce much
        if (chemosynthesis > 0.03)
        {
            AchievementEvents.ReportPlayerUsesChemosynthesis();
        }
    }

    private void VerifyEditedOrganellesDoNotReferToOriginalData()
    {
        if (IsMacroscopicEditor || IsMulticellularEditor)
        {
            var cellProperties = Editor.EditedCellProperties;
            if (cellProperties == null)
                return;

            foreach (var editedMicrobeOrganelle in editedMicrobeOrganelles)
            {
                foreach (var originalOrganelle in cellProperties.ModifiableOrganelles)
                {
                    if (ReferenceEquals(editedMicrobeOrganelle, originalOrganelle))
                    {
                        throw new InvalidOperationException(
                            "Organelle is not from edited, about to modify original data!");
                    }
                }
            }
        }
    }

    private sealed record TransportControl(Slider Slider, Label Trace, Label Peak)
    {
        public static TransportControl Create(Container parent, Slider template, string nutrient)
        {
            parent.AddChild(new Label { Text = nutrient, HorizontalAlignment = HorizontalAlignment.Center });
            var rates = new HBoxContainer();
            var trace = new Label { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            var peak = new Label();
            parent.AddChild(rates);
            rates.AddChild(trace);
            rates.AddChild(peak);

            // Copy the allocation slider's theme and input settings before its signals are connected.
            var slider = (Slider)template.Duplicate();
            slider.Name = nutrient;
            slider.MinValue = -NutrientUptake.MaximumBias;
            slider.MaxValue = NutrientUptake.MaximumBias;
            slider.Step = 1;
            slider.TickCount = 2 * NutrientUptake.MaximumBias + 1;
            parent.AddChild(slider);
            return new TransportControl(slider, trace, peak);
        }

        public void Update(int bias)
        {
            Slider.SetValueNoSignal(bias);
            double turnover = NutrientUptake.Turnover(bias);
            Trace.Text = Localization.Translate("NUTRIENT_TRACE_RATE").FormatSafe(1 / (turnover * turnover));
            Peak.Text = Localization.Translate("NUTRIENT_PEAK_RATE").FormatSafe(turnover);
        }
    }

    /// <summary>
    ///   Holds data for the organelle suggestion calculation run
    /// </summary>
    private class OrganelleSuggestionCalculation : IDisposable
    {
        private readonly List<OrganelleDefinition> availableOrganelles = new();
        private readonly MicrobeSpecies calculationSpecies;
        private readonly MicrobeSpecies pristineSpeciesCopy;
        private readonly Action<MicrobeSpecies> applyLatestEditsToSpecies;
        private readonly GameProperties currentGameProperties;
        private readonly Species editorOpenedForSpecies;
        private readonly SimulationCache simulationCache;

        private readonly Random random = new();
        private readonly List<Hex> workMemory1 = new();
        private readonly List<Hex> workMemory2 = new();
        private readonly HashSet<Hex> workMemory3 = new();

        private readonly SemaphoreSlim dataSetupLock = new(1, 1);

        private AutoEvoRun? currentRun;
        private BiomeConditions? biome;
        private Patch? patch;

        private bool calculatedNoChange;
        private double bestResult;
        private OrganelleDefinition? bestOrganelle;

        private bool resultRead;

        public OrganelleSuggestionCalculation(MicrobeSpecies initialSpeciesToCopy,
            Action<MicrobeSpecies> applyLatestEditsToSpecies, GameProperties currentGameProperties,
            Species editedSpecies)
        {
            pristineSpeciesCopy = initialSpeciesToCopy;
            calculationSpecies = initialSpeciesToCopy.Clone(true);
            calculationSpecies.CellTypeSpecializationBonus =
                MicrobeInternalCalculations.CalculateSpecializationBonus(initialSpeciesToCopy.Organelles,
                    new Dictionary<OrganelleDefinition, int>());
            this.applyLatestEditsToSpecies = applyLatestEditsToSpecies;
            this.currentGameProperties = currentGameProperties;
            editorOpenedForSpecies = editedSpecies;

            simulationCache = new SimulationCache(currentGameProperties.GameWorld.WorldSettings);
        }

        public bool IsCompleted { get; private set; }

        // ReSharper disable once UnusedAutoPropertyAccessor.Local
        /// <summary>
        ///   If true, then pure population numbers are used as the score for the suggestions (if false an energy
        ///   estimation is used). This value can be changed to experiment with the results.
        /// </summary>
        public bool UsePurePopulationScore { get; set; }

        /// <summary>
        ///   Set up this for a new suggestion calculation. Note that this can lock for a little bit if we just tried
        ///   to start another run. So this may cause a lag spike in rare cases on the main thread.
        /// </summary>
        /// <param name="organellesToTry">Valid organelles to try in the suggestion</param>
        /// <param name="selectedPatch">Patch conditions to simulate in</param>
        public void StartNew(List<OrganelleDefinition> organellesToTry, Patch selectedPatch)
        {
            biome = selectedPatch.Biome;
            patch = selectedPatch;

            var oldRun = currentRun;
            if (oldRun != null)
            {
                currentRun = null;
                GD.PrintErr("Starting new suggestion run even though there is one in-progress");
                oldRun.Abort();
            }

            dataSetupLock.Wait();
            try
            {
                availableOrganelles.Clear();
                availableOrganelles.AddRange(organellesToTry);

                // Refresh the latest edits to our local pristine copy that is then used by a background thread
                applyLatestEditsToSpecies(pristineSpeciesCopy);

                calculatedNoChange = false;
                bestOrganelle = null;
                bestResult = -1;
                resultRead = false;
                IsCompleted = false;
            }
            finally
            {
                dataSetupLock.Release();
            }

            StartNextRun();
        }

        /// <summary>
        ///   Checks current status (and starts more simulations if still queued)
        /// </summary>
        public void CheckProgress()
        {
            // There seems to be a rare bug where the run is changed while we are checking it, so store in local
            // variable
            var checkedRun = currentRun;

            // When no run is in progress need to start the next one
            if (checkedRun != null && !checkedRun.Finished)
                return;

            if (checkedRun != null)
            {
                if (checkedRun.Results == null)
                    throw new InvalidOperationException("Auto-evo suggestion doesn't have results object");

                if (biome == null)
                    throw new InvalidOperationException("Biome not initialized for suggestion");

                double score;
                if (UsePurePopulationScore)
                {
                    score = checkedRun.Results.GetGlobalPopulation(calculationSpecies);
                }
                else
                {
                    // Need to clear cache as we re-use the species objects, so caching would be incorrect
                    simulationCache.Clear();

                    var individualCost =
                        MichePopulation.CalculateIndividualCost(calculationSpecies, biome, simulationCache);

                    score = checkedRun.Results.GetGlobalPopulation(calculationSpecies) * individualCost;
                }

                // Store result of run
                if (!calculatedNoChange)
                {
                    // Calculating no change energy so don't apply any changes
                    calculatedNoChange = true;

                    // This is always calculated first, so we can just directly set the result
                    // Maybe add like 1-2% extra here to ensure that very marginal improvements aren't suggested?
                    // But that's probably not needed any more with this issue closed:
                    // https://github.com/Revolutionary-Games/Thrive/issues/5799
                    bestResult = score;
                }
                else
                {
                    var last = availableOrganelles[^1];
                    availableOrganelles.RemoveAt(availableOrganelles.Count - 1);

                    if (score > bestResult)
                    {
                        bestResult = score;
                        bestOrganelle = last;
                    }
                }

                // Clear run if the reference is still the same we got (this is not exact but we don't have a lock
                // that is held when editing this)
                if (ReferenceEquals(currentRun, checkedRun))
                    currentRun = null;
            }

            if (!StartNextRun())
            {
                // Cannot start the next run, this is complete
                IsCompleted = true;
            }
        }

        public OrganelleDefinition? GetResult()
        {
            return bestOrganelle;
        }

        public bool ReadAndResetResultFlag()
        {
            if (!resultRead && IsCompleted)
            {
                resultRead = true;
                return true;
            }

            return false;
        }

        public void Dispose()
        {
            dataSetupLock.Dispose();
        }

        private void CopyPristineToCalculation()
        {
            dataSetupLock.Wait();
            try
            {
                // TODO: there is duplication between this and CopyEditedPropertiesToSpecies
                calculationSpecies.MembraneType = pristineSpeciesCopy.MembraneType;
                calculationSpecies.MembraneRigidity = pristineSpeciesCopy.MembraneRigidity;
                calculationSpecies.Morphology = pristineSpeciesCopy.Morphology;
                calculationSpecies.IsBacteria = pristineSpeciesCopy.IsBacteria;

                // This can't be undone but should be fine as the species to edit cannot change in the editor
                if (pristineSpeciesCopy.PlayerSpecies)
                    calculationSpecies.BecomePlayerSpecies();

                calculationSpecies.Organelles.Clear();

                foreach (var entry in pristineSpeciesCopy.Organelles)
                {
                    calculationSpecies.Organelles.AddFast(entry, workMemory1, workMemory2);
                }

                // The pristine copy is not modified, so it is safe to not clone here
                calculationSpecies.ModifiableBehaviour = pristineSpeciesCopy.ModifiableBehaviour;

                calculationSpecies.ModifiableTolerances.CopyFrom(pristineSpeciesCopy.Tolerances);
            }
            finally
            {
                dataSetupLock.Release();
            }
        }

        private bool StartNextRun()
        {
            if (currentRun != null && !currentRun.Finished)
            {
                GD.PrintErr("Previous run should have been finished before starting next as part of suggestion");
            }

            // Set up the temporary species for the suggestion run
            CopyPristineToCalculation();

            if (!calculatedNoChange)
            {
                // Calculating no change energy so don't apply any changes
            }
            else
            {
                while (true)
                {
                    if (availableOrganelles.Count < 1)
                    {
                        // Everything is already tested
                        return false;
                    }

                    var last = availableOrganelles[^1];

                    if (!CommonMutationFunctions.AddOrganelleWithStrategy(last.SuggestionPlacement, last,
                            CommonMutationFunctions.Direction.Neutral, calculationSpecies, workMemory1, workMemory2,
                            workMemory3, random))
                    {
                        GD.PrintErr($"Cannot find placement for organelle suggestion test with {last.InternalName}");
                        availableOrganelles.RemoveAt(availableOrganelles.Count - 1);
                        continue;
                    }

                    // Succeeded in adding the organelle to the test, can continue to starting the run
                    break;
                }
            }

            currentRun = new EditorAutoEvoRun(currentGameProperties.GameWorld,
                currentGameProperties.GameWorld.AutoEvoGlobalCache, editorOpenedForSpecies, calculationSpecies, patch)
            {
                // Needed in order for the suggestion to not suggest slapping down a nucleus just to benefit from the
                // player population clamp and increase in individual cost (which would unfairly give score in
                // individual-adjusted scoring mode)
                ApplyPlayerPopulationChangeClamp = UsePurePopulationScore,
                CollectEnergyInfo = false,
            };

            currentRun.Start();

            return true;
        }
    }
}
