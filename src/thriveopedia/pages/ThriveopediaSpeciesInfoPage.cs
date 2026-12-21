using System;
using System.ComponentModel;
using System.Globalization;
using Godot;

/// <summary>
///   Thriveopedia page for displaying information about a specific species.
/// </summary>
public partial class ThriveopediaSpeciesInfoPage : ThriveopediaPage, IThriveopediaPage, ITransientPage
{
#pragma warning disable CA2213
    [Export]
    private CustomRichTextLabel mainText = null!;

    [Export]
    private SpeciesPreview mainPreview = null!;

    [Export]
    private CellHexesPreview hexesPreview = null!;

    [Export]
    private Button pinButton = null!;

    [Export]
    private Label stageInfo = null!;

    [Export]
    private Label sizeInfo = null!;

    [Export]
    private Label internalName = null!;

    private Button inspect = null!;

#pragma warning restore CA2213

    private bool changingAutomatically;

    private string cachedName = "ERROR_UNINITIALIZED_SPECIES_INFO";

    public string PageName => cachedName;

    public string TranslatedPageName =>
        Localization.Translate("THRIVEOPEDIA_SPECIES_PAGE").FormatSafe(SpeciesToShow.GetDisplayName());

    public string? TranslatedPageBody => null;

    public string TranslatedAdditionalSearchContent => Localization.Translate("THRIVEOPEDIA_SPECIES_PAGE_SEARCHTAGS");

    public string ParentPageName => "WorldSpecies";

    /// <summary>
    ///   Has to be set to the species to show on this page before doing anything else with this object
    /// </summary>
    public required Species SpeciesToShow
    {
        get;
        set
        {
            field = value;
            cachedName = $"species:{SpeciesToShow.ID}";
        }
    }

    /// <summary>
    ///   Only pinned pages persist, all others are deleted to not clutter the tree
    /// </summary>
    public bool Pinned { get; set; }

    public override void _Ready()
    {
        base._Ready();
        inspect = new Button
        {
            Name = "InspectMetabolism",
            SizeFlagsHorizontal = SizeFlags.ShrinkBegin,
        };
        inspect.Connect(BaseButton.SignalName.Pressed, new Callable(this, nameof(OnInspectPressed)));
        mainText.AddSibling(inspect);
        RebuildInfo();
        RefreshPinStatus();
    }

    public override void OnThriveopediaOpened()
    {
        RebuildInfo();
    }

    public override void OnTranslationsChanged()
    {
        RebuildInfo();
    }

    public override void UpdateCurrentWorldDetails()
    {
        RebuildInfo();

        RefreshPinStatus();
    }

    private void RefreshPinStatus()
    {
        if (CurrentGame == null)
            return;

        bool pinned = CurrentGame.ThriveopediaData.IsPagePinned(this);

        changingAutomatically = true;
        Pinned = pinned;
        pinButton.ButtonPressed = pinned;
        changingAutomatically = false;
    }

    private void OnInspectPressed()
    {
        if (SpeciesToShow is MicrobeSpecies microbe && CurrentGame != null)
            ProcessInspector.ShowSpecies(this, microbe, CurrentGame.GameWorld);
    }

    private void RebuildInfo()
    {
        if (inspect != null)
        {
            inspect.Text = Localization.Translate("PROCESS_INSPECT");
            inspect.Visible = SpeciesToShow is MicrobeSpecies && CurrentGame?.GameWorld.Map.CurrentPatch != null;
        }

        var areas = -1;
        double density = 0;

        if (CurrentGame != null)
        {
            areas = 0;

            foreach (var (_, patch) in CurrentGame.GameWorld.Map.Patches)
            {
                if (patch.FindSpeciesByID(SpeciesToShow.ID) is { } resident &&
                    patch.GetSpeciesSimulationPopulation(resident) > 0)
                {
                    ++areas;
                    density += patch.GetSpeciesDensity(resident);
                }
            }
        }

        var stage = SpeciesToShow.StageForDisplay;

        var stageText = Localization.Translate(stage.GetAttribute<DescriptionAttribute>().Description);

        var population = MicrobePopulation.Global(SpeciesToShow, SpeciesToShow.Population);

        mainText.ExtendedBbcode = Localization.Translate("THRIVEOPEDIA_SPECIES_PAGE_INTRO_TEXT")
            .FormatSafe(SpeciesToShow.GetDisplayName(useBbCode: true), population, areas, stageText);

        if (SpeciesToShow is MicrobeSpecies && areas > 0)
        {
            mainText.ExtendedBbcode += "\n\n" + Localization.Translate("MICROBE_SAMPLE_EXPLANATION")
                .FormatSafe(MicrobePopulation.FormatDensity(density / areas));
        }

        UpdateInfoBox();
    }

    private void UpdateInfoBox()
    {
        stageInfo.Text = SpeciesToShow.StageForDisplay.GetAttribute<DescriptionAttribute>().Description;
        internalName.Text = $"{SpeciesToShow.GetNameForEditing()} ({SpeciesToShow.ID:n0})";

        // TODO: if the page is kept open and the player edits the species and goes back to the editor, the size
        // doesn't get updated for some reason (but the graphical visualization does get updated). Even though opening
        // the Thriveopedia should trigger a call to this method again.
        float size = 0;

        // Set species preview
        mainPreview.PreviewSpecies = SpeciesToShow;

        if (SpeciesToShow is MicrobeSpecies microbeSpecies)
        {
            size = microbeSpecies.BaseHexSize;
            hexesPreview.PreviewSpecies = microbeSpecies;
        }
        else if (SpeciesToShow is MulticellularSpecies multicellularSpecies)
        {
            // TODO: add up hexes of all cells?
            size = multicellularSpecies.GameplayCells.Count;
            hexesPreview.PreviewSpecies = multicellularSpecies;
        }
        else if (SpeciesToShow is MacroscopicSpecies macroscopicSpecies)
        {
            hexesPreview.Visible = false;

            foreach (var metaball in macroscopicSpecies.BodyLayout)
            {
                var sphereVolume = metaball.Radius * metaball.Radius * Math.PI;
                size += (float)sphereVolume;
            }

            size = (float)Math.Round(size, 2);
        }

        // TODO: show nicely with like a "2 hexes" etc. suffix
        sizeInfo.Text = size.ToString(CultureInfo.CurrentCulture);
    }

    private void OnPinPressed(bool pressed)
    {
        if (changingAutomatically || CurrentGame == null)
            return;

        GUICommon.Instance.PlayButtonPressSound();
        Pinned = pressed;
        CurrentGame.ThriveopediaData.SetPagePinned(this, Pinned);
    }

    private void DummyTranslations()
    {
        // This translation is kept around in case we want a pinned checkbox back in the future
        Localization.Translate("PAGE_PINNED");
    }
}
