using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using AutoEvo;
using Godot;
using Nito.Collections;
using SharedBase.Archive;

/// <summary>
///   A patch is an instance of a Biome with some species in it
/// </summary>
public class Patch : IArchivable
{
    public const ushort SERIALIZATION_VERSION = 3;

    // Needed for translation extraction
    // ReSharper disable ArrangeObjectCreationWhenTypeEvident
    private static readonly LocalizedString UnknownPatchName = new LocalizedString("UNKNOWN_PATCH");
    private static readonly LocalizedString HiddenPatchName = new LocalizedString("UNDISCOVERED_PATCH");

    // ReSharper restore ArrangeObjectCreationWhenTypeEvident

    /// <summary>
    ///   The current snapshot of this patch.
    /// </summary>
    private readonly PatchSnapshot currentSnapshot;

    /// <summary>
    ///   The gameplay adjusted populations (only if set for a species, otherwise missing).
    ///   <see cref="GetSpeciesGameplayPopulation"/>
    /// </summary>
    private readonly Dictionary<Species, double> gameplayPopulations = new();

    private Deque<PatchSnapshot> history = [];

    public Patch(LocalizedString name, int id, Biome biomeTemplate, BiomeType biomeType, PatchRegion region,
        long additionalDataSeed)
    {
        Name = name;
        ID = id;
        BiomeTemplate = biomeTemplate;
        BiomeType = biomeType;
        currentSnapshot =
            new PatchSnapshot((BiomeConditions)biomeTemplate.Conditions.Clone(), biomeTemplate.Background);
        currentSnapshot.Biome.PatchType = biomeType;
        Region = region;

        DynamicDataSeed = additionalDataSeed;
    }

    public Patch(LocalizedString name, int id, Biome biomeTemplate, BiomeType biomeType, PatchSnapshot currentSnapshot,
        long additionalDataSeed)
    {
        Name = name;
        ID = id;
        BiomeTemplate = biomeTemplate;
        this.currentSnapshot = currentSnapshot;
        BiomeType = biomeType;
        currentSnapshot.Biome.PatchType = biomeType;
        DynamicDataSeed = additionalDataSeed;
    }

    private Patch(LocalizedString name, int id, Biome biomeTemplate, PatchSnapshot currentSnapshot,
        Dictionary<Species, double> gameplayPopulations)
    {
        Name = name;
        ID = id;
        BiomeTemplate = biomeTemplate;
        this.currentSnapshot = currentSnapshot;
        this.gameplayPopulations = gameplayPopulations;
    }

    public int ID { get; }

    public ISet<Patch> Adjacent { get; private set; } = new HashSet<Patch>();

    public Biome BiomeTemplate { get; }

    public LocalizedString Name { get; private set; }

    /// <summary>
    ///   The region this patch belongs to. This has nullability suppression here to solve the circular dependency with
    ///   <see cref="PatchRegion.Patches"/>
    /// </summary>
    public PatchRegion Region { get; private set; } = null!;

    public BiomeType BiomeType { get; private set; }

    public int[] Depth { get; private set; } = [-1, -1];

    /// <summary>
    ///   The visibility of this patch on the map
    /// </summary>
    /// <remarks>
    ///   <para>
    ///     Generally, this should not be set directly, instead <see cref="ApplyVisibility"/> should be used to
    ///     perform additional checks and apply visibility to the region
    ///   </para>
    /// </remarks>
    public MapElementVisibility Visibility { get; set; } = MapElementVisibility.Hidden;

    /// <summary>
    ///   Coordinates this patch is to be displayed in the GUI
    /// </summary>
    public Vector2 ScreenCoordinates { get; set; } = new(0, 0);

    /// <summary>
    ///   List of all the recorded snapshot of this patch. Useful for statistics.
    /// </summary>
    public IReadOnlyList<PatchSnapshot> History => history;

    public PatchSnapshot CurrentSnapshot => currentSnapshot;

    public double TimePeriod
    {
        get => currentSnapshot.TimePeriod;
        set => currentSnapshot.TimePeriod = value;
    }

    /// <summary>
    ///   List of all species and their populations in this patch
    /// </summary>
    public Dictionary<Species, double> SpeciesInPatch => currentSnapshot.SpeciesInPatch;

    public BiomeConditions Biome => currentSnapshot.Biome;

    public float BackgroundPh => BiomeTemplate.EvolutionBackgroundPh ?? Biome.Ph;

    public string Background => currentSnapshot.Background ?? BiomeTemplate.Background;

    /// <summary>
    ///   Logged events that specifically occurred in this patch.
    /// </summary>
    public IReadOnlyList<GameEventDescription> EventsLog => currentSnapshot.EventsLog;

    /// <summary>
    ///   Current patch events affecting this patch with their properties.
    /// </summary>
    public IReadOnlyDictionary<PatchEventTypes, PatchEventProperties> ActivePatchEvents =>
        currentSnapshot.ActivePatchEvents;

    /// <summary>
    ///   The name of the patch the player should see; this accounts for fog of war and <see cref="Visibility"/>
    /// </summary>
    public LocalizedString VisibleName
    {
        get
        {
            switch (Visibility)
            {
                case MapElementVisibility.Shown:
                    return Name;
                case MapElementVisibility.Unknown:
                    return UnknownPatchName;
                case MapElementVisibility.Hidden:
                    return HiddenPatchName;
                default:
                    throw new InvalidOperationException("Invalid Patch Visibility");
            }
        }
    }

    /// <summary>
    ///   True when this patch has compounds that vary during the day / night cycle
    /// </summary>
    public bool HasDayAndNight => Biome.HasCompoundsThatVary();

    /// <summary>
    ///   Seed for generating dynamic runtime data for this patch (for example, terrain)
    /// </summary>
    public long DynamicDataSeed { get; private set; }

    public ushort CurrentArchiveVersion => SERIALIZATION_VERSION;
    public ArchiveObjectType ArchiveObjectType => (ArchiveObjectType)ThriveArchiveObjectType.Patch;
    public bool CanBeReferencedInArchive => true;

    /// <summary>
    ///   Adds all neighbors recursively to the provided <see cref="HashSet{T}"/>
    /// </summary>
    /// <param name="patch">The <see cref="Patch"/> to start from</param>
    /// <param name="set">The <see cref="HashSet{T}"/> to add to</param>
    public static void CollectNeighbours(Patch patch, HashSet<Patch> set)
    {
        foreach (var neighbour in patch.Adjacent)
        {
            if (set.Add(neighbour))
            {
                CollectNeighbours(neighbour, set);
            }
        }
    }

    /// <summary>
    ///   The patch map and both unlock evaluators use the same units. Long-term ambient conditions
    ///   are independent of the time-of-day preview. Only the template lookup needs a second biome.
    /// </summary>
    public static float GetCompoundAmountForDisplay(IBiomeConditions biome, Compound compound,
        CompoundAmountType amountType = CompoundAmountType.Biome, IBiomeConditions? template = null)
    {
        switch (compound)
        {
            case Compound.Sunlight:
            case Compound.Temperature:
            case Compound.Oxygen:
            case Compound.Carbondioxide:
            case Compound.Nitrogen:
            {
                return biome.TryGetCompound(compound, CompoundAmountType.Biome, out var value) ?
                    value.Ambient * 100 : 0;
            }

            case Compound.Hydrogen:
            {
                // Dissolved concentration in µM. Local geology supplies it after template generation.
                var source = amountType == CompoundAmountType.Template ? CompoundAmountType.Biome : amountType;
                return biome.TryGetCompound(compound, source, out var hydrogen) ? hydrogen.Ambient : 0;
            }

            case Compound.Radiation:
                return GetTotalChunkCompoundAmount(biome, compound);
            default:
            {
                // Older patches may only have particulate iron.
                var conditions = amountType == CompoundAmountType.Template ? template ?? biome : biome;
                var source = amountType == CompoundAmountType.Template ? CompoundAmountType.Biome : amountType;
                conditions.TryGetCompound(compound, source, out var dissolved);
                return dissolved.Density * dissolved.Amount + GetTotalChunkCompoundAmount(biome, compound);
            }
        }
    }

    public static void WriteToArchive(ISArchiveWriter writer, ArchiveObjectType type, object obj)
    {
        if (type != (ArchiveObjectType)ThriveArchiveObjectType.Patch)
            throw new NotSupportedException();

        writer.WriteObject((Patch)obj);
    }

    public static Patch ReadFromArchive(ISArchiveReader reader, ushort version, int referenceId)
    {
        if (version != SERIALIZATION_VERSION)
            throw new InvalidArchiveVersionException(version, SERIALIZATION_VERSION);

        // Read all required fields from archive before Patch initialization
        var name = reader.ReadObject<LocalizedString>();
        var id = reader.ReadInt32();
        var biomeTemplate = reader.ReadObject<Biome>();
        var currentSnapshot = reader.ReadObject<PatchSnapshot>();
        var gameplayPopulations = reader.ReadObject<Dictionary<Species, double>>();

        if (version <= 1)
        {
            var patchEventTypes = reader.ReadObject<List<PatchEventTypes>>();
            foreach (var eventType in patchEventTypes)
            {
                currentSnapshot.ActivePatchEvents.Add(eventType, new PatchEventProperties());
            }

            // Starting sunlight and temperature are set here instead of in biome conditions because they
            // are not present there
            var biomeReference = SimulationParameters.Instance.GetBiome(biomeTemplate.InternalName);
            currentSnapshot.Biome.StartingSunlightValue = biomeReference.Conditions.Compounds
                .GetValueOrDefault(Compound.Sunlight, default(BiomeCompoundProperties)).Ambient;
            currentSnapshot.Biome.StartingTemperatureValue = biomeReference.Conditions.Compounds
                .GetValueOrDefault(Compound.Temperature, default(BiomeCompoundProperties)).Ambient;
        }

        var biomeType = (BiomeType)reader.ReadInt32();
        currentSnapshot.Biome.PatchType = biomeType;
        var depth = reader.ReadObject<int[]>();
        var visibility = (MapElementVisibility)reader.ReadInt32();
        var screenCoordinates = reader.ReadVector2();
        var dynamicDataSeed = reader.ReadInt64();

        var instance = new Patch(name, id, biomeTemplate, currentSnapshot, gameplayPopulations)
        {
            BiomeType = biomeType,
            Depth = depth,
            Visibility = visibility,
            ScreenCoordinates = screenCoordinates,
            DynamicDataSeed = dynamicDataSeed,
        };

        reader.ReportObjectConstructorDone(instance, referenceId);

        instance.Adjacent = reader.ReadObject<HashSet<Patch>>();

        instance.Region = reader.ReadObject<PatchRegion>();

        // Sadly need to make a temporary list here to copy the data as we don't have a separate deque deserializer
        // which would be just duplicated code from the list reader
        instance.history = new Deque<PatchSnapshot>(reader.ReadObject<List<PatchSnapshot>>());

        return instance;
    }

    public void WriteToArchive(ISArchiveWriter writer)
    {
        writer.WriteObject(Name);
        writer.Write(ID);
        writer.WriteObject(BiomeTemplate);
        writer.WriteObject(currentSnapshot);
        writer.WriteObject(gameplayPopulations);
        writer.Write((int)BiomeType);
        writer.WriteObject(Depth);
        writer.Write((int)Visibility);
        writer.Write(ScreenCoordinates);
        writer.Write(DynamicDataSeed);

        writer.WriteObject(Adjacent);
        writer.WriteObject(Region);

        writer.WriteObject(history);
    }

    /// <summary>
    ///   Adds a connection to patch
    /// </summary>
    /// <returns>True if this was new, false if already added</returns>
    public bool AddNeighbour(Patch patch)
    {
        return Adjacent.Add(patch);
    }

    /// <summary>
    ///   Checks all neighbours recursively to find all connected patch nodes
    /// </summary>
    /// <returns>A <see cref="HashSet{T}"/> of <see cref="Patch"/> connected to this node by some means</returns>
    public HashSet<Patch> GetAllConnectedPatches()
    {
        var resultSet = new HashSet<Patch>();
        CollectNeighbours(this, resultSet);

        return resultSet;
    }

    /// <summary>
    ///   Checks closest neighbours using breadth-first search (BFS) with the given maximum visits.
    /// </summary>
    /// <param name="visits">The maximum number of patches to visit/add</param>
    /// <returns>A <see cref="HashSet{T}"/> of closest Patches connected to this node by some means</returns>
    public HashSet<Patch> GetClosestConnectedPatches(int visits = 20)
    {
        var queue = new Queue<Patch>();
        var visited = new HashSet<Patch>();

        queue.Enqueue(this);
        visited.Add(this);

        var maxReached = false;

        while (queue.Count > 0 && !maxReached)
        {
            var vertex = queue.Dequeue();

            foreach (var patch in vertex.Adjacent)
            {
                if (visited.Add(patch))
                {
                    queue.Enqueue(patch);

                    if (--visits <= 0)
                    {
                        maxReached = true;
                        break;
                    }
                }
            }
        }

        return visited;
    }

    /// <summary>
    ///   Looks for a species with the specified id in this patch
    /// </summary>
    public Species? FindSpeciesByID(uint id)
    {
        foreach (var entry in currentSnapshot.SpeciesInPatch)
        {
            if (entry.Key.ID == id)
                return entry.Key;
        }

        return null;
    }

    /// <summary>
    ///   Adds a new species to this patch. May only be called after auto-evo has ran.
    /// </summary>
    /// <returns>True when added. False if the species was already in this patch</returns>
    public bool AddSpecies(Species species, double population)
    {
        if (!double.IsFinite(population) || population < 0)
            throw new ArgumentOutOfRangeException(nameof(population));

        if (currentSnapshot.SpeciesInPatch.ContainsKey(species))
            return false;

        currentSnapshot.SpeciesInPatch[species] = population;
        return true;
    }

    /// <summary>
    ///   Removes a species from this patch. May only be called after auto-evo has ran.
    /// </summary>
    /// <returns>True when a species was removed</returns>
    public bool RemoveSpecies(Species species)
    {
        return currentSnapshot.SpeciesInPatch.Remove(species);
    }

    public int GetSpeciesCount()
    {
        int result = 0;

        foreach (var entry in SpeciesInPatch)
        {
            if (entry.Value > 0)
                ++result;
        }

        return result;
    }

    /// <summary>
    ///   Updates a species population in this patch. Should only be called by auto-evo applying the results.
    /// </summary>
    /// <returns>True on success</returns>
    public bool UpdateSpeciesSimulationPopulation(Species species, double newPopulation)
    {
        if (!double.IsFinite(newPopulation) || newPopulation < 0)
            throw new ArgumentOutOfRangeException(nameof(newPopulation));

        if (!currentSnapshot.SpeciesInPatch.ContainsKey(species))
            return false;

        currentSnapshot.SpeciesInPatch[species] = newPopulation;
        return true;
    }

    /// <summary>
    ///   Standing abundance in cells per microlitre for microbes.
    /// </summary>
    public double GetSpeciesDensity(Species species)
    {
        return GetSpeciesSimulationPopulation(species);
    }

    /// <summary>
    ///   Transfer a concentration between habitats. Natural transport may dilute the arrival.
    /// </summary>
    public void MovePopulationTo(Patch destination, Species species, double requested, double delivery = 1)
    {
        if (!double.IsFinite(requested) || requested < 0)
            throw new ArgumentOutOfRangeException(nameof(requested));

        if (!double.IsFinite(delivery) || delivery is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(delivery));

        double source = GetSpeciesSimulationPopulation(species);
        double moved = Math.Min(source, requested);
        if (moved <= 0 || destination == this)
            return;

        double total = destination.GetSpeciesDensity(species) + moved * delivery;
        UpdateSpeciesSimulationPopulation(species, source - moved);
        if (!destination.UpdateSpeciesSimulationPopulation(species, total))
            destination.AddSpecies(species, total);
    }

    /// <summary>
    ///   Returns the auto-evo simulation confirmed population numbers
    /// </summary>
    /// <remarks>
    ///   <para>
    ///     The simulation population is different from the gameplay population in that it may not be modified by
    ///     anything else except auto-evo results applying. Auto-evo also relies on this population number not changing
    ///     at all while it is running. Gameplay population is an additional layer on top of the last simulation
    ///     population to record immediate external effects. The gameplay populations are not authoritative and will be
    ///     overridden the next time simulation populations are updated
    ///   </para>
    /// </remarks>
    /// <param name="species">The species to get the population for</param>
    /// <returns>The population amount</returns>
    public double GetSpeciesSimulationPopulation(Species species)
    {
        if (!currentSnapshot.SpeciesInPatch.TryGetValue(species, out var population))
            return 0;

        return population;
    }

    /// <summary>
    ///   Gets the population that's potentially adjusted during the current swimming around cycle (before auto-evo
    ///   results are applied)
    /// </summary>
    /// <remarks>
    ///   <para>
    ///     See the remarks on <see cref="GetSpeciesSimulationPopulation"/> for more info
    ///   </para>
    /// </remarks>
    /// <param name="species">The species to get the population for</param>
    /// <returns>The gameplay population, or if not set the simulation population</returns>
    public double GetSpeciesGameplayPopulation(Species species)
    {
        if (gameplayPopulations.TryGetValue(species, out var population))
            return population;

        return GetSpeciesSimulationPopulation(species);
    }

    /// <summary>
    ///   Updates a species gameplay population in this patch. This maybe called even when auto-evo is running. Once
    ///   this is called <see cref="GetSpeciesGameplayPopulation"/> starts returning the set value instead of the
    ///   simulation population.
    /// </summary>
    /// <remarks>
    ///   <para>
    ///     Note that gameplay results disappear when auto-evo results are applied, so the same change needs to also
    ///     be saved as an external effect.
    ///   </para>
    /// </remarks>
    /// <returns>True on success</returns>
    public bool UpdateSpeciesGameplayPopulation(Species species, double newPopulation)
    {
        if (!double.IsFinite(newPopulation) || newPopulation < 0)
            throw new ArgumentOutOfRangeException(nameof(newPopulation));

        if (!currentSnapshot.SpeciesInPatch.ContainsKey(species))
            return false;

        gameplayPopulations[species] = newPopulation;
        return true;
    }

    /// <summary>
    ///   Should only be called by auto-evo results after applying themselves to clear out the gameplay populations.
    ///   <see cref="PatchMap.DiscardGameplayPopulations"/>
    /// </summary>
    public void DiscardGameplayPopulations()
    {
        gameplayPopulations.Clear();
    }

    public bool IsSurfacePatch()
    {
        return Depth[0] == 0 && BiomeType != BiomeType.Cave;
    }

    public bool IsOceanicPatch()
    {
        return BiomeType is BiomeType.Epipelagic or BiomeType.IceShelf or BiomeType.Mesopelagic
            or BiomeType.Bathypelagic or BiomeType.Abyssopelagic or BiomeType.Seafloor;
    }

    public bool IsContinentalPatch()
    {
        return BiomeType is BiomeType.Banana or BiomeType.Coastal or BiomeType.Estuary or BiomeType.Tidepool;
    }

    public float GetCompoundAmountForDisplay(Compound compound,
        CompoundAmountType amountType = CompoundAmountType.Current)
    {
        return GetCompoundAmountInSnapshotForDisplay(currentSnapshot, compound, amountType);
    }

    public float GetCompoundAmountInSnapshotForDisplay(PatchSnapshot snapshot, Compound compound,
        CompoundAmountType amountType = CompoundAmountType.Current)
    {
        return GetCompoundAmountForDisplay(snapshot.Biome, compound, amountType, BiomeTemplate.Conditions);
    }

    public float GetTotalChunkCompoundAmount(Compound compound)
    {
        return GetTotalChunkCompoundAmountInSnapshot(currentSnapshot, compound);
    }

    public float GetTotalChunkCompoundAmountInSnapshot(PatchSnapshot snapshot, Compound compound)
    {
        return GetTotalChunkCompoundAmount(snapshot.Biome, compound);
    }

    /// <summary>
    ///   Stores the current state of the patch into the patch history.
    /// </summary>
    public void RecordSnapshot(bool clearLoggedEvents)
    {
        if (history.Count >= Constants.PATCH_HISTORY_RANGE)
            history.RemoveFromBack();

        foreach (var species in currentSnapshot.SpeciesInPatch.Keys)
        {
            currentSnapshot.RecordedSpeciesInfo[species] = species.RecordSpeciesInfo();
        }

        var snapshot = (PatchSnapshot)currentSnapshot.Clone();
        history.AddToFront(snapshot);

        if (clearLoggedEvents)
            currentSnapshot.EventsLog.Clear();
    }

    public void ReplaceSpecies(Species old, Species newSpecies, bool replaceInHistory = true)
    {
        currentSnapshot.ReplaceSpecies(old, newSpecies);

        if (!replaceInHistory)
            return;

        foreach (var snapshot in History)
        {
            snapshot.ReplaceSpecies(old, newSpecies);
        }

        // TODO: can we do something about the game log here?
    }

    public void UpdateAverageSunlight(float multiplier)
    {
        Biome.AverageCompounds[Compound.Sunlight] = new BiomeCompoundProperties
        {
            Ambient = Biome.Compounds[Compound.Sunlight].Ambient * multiplier,
        };
    }

    public void UpdateCurrentSunlight(float multiplier)
    {
        Biome.CurrentCompoundAmounts[Compound.Sunlight] = new BiomeCompoundProperties
        {
            Ambient = Biome.Compounds[Compound.Sunlight].Ambient * multiplier,
        };
    }

    /// <summary>
    ///   Generates a set of tolerances for a microbe that starts living in this patch. The tolerances aren't exactly
    ///   perfectly tailored for this patch (as that would make initial migrations harder), but are always without any
    ///   negative effects. To balance out organelle tolerance debuffs, needs to be given the current organelles.
    /// </summary>
    /// <returns>Set of tolerances that can survive well in the current patch</returns>
    public EnvironmentalTolerances GenerateTolerancesForMicrobe(IReadOnlyList<OrganelleTemplate> organelles,
        float totalSpecializationBonus)
    {
        // To guarantee perfect tolerance, we need to apply reverse of the organelle effects so that when the organelle
        // effects are applied, the final tolerances are well adapted
        var organelleEffects = default(MicrobeEnvironmentalToleranceCalculations.ToleranceValues);

        MicrobeEnvironmentalToleranceCalculations.ApplyOrganelleEffectsOnTolerances(organelles,
            totalSpecializationBonus, ref organelleEffects);

        var result = GenerateOptimalTolerances(organelleEffects);

#if DEBUG
        result.SanityCheck();

        var optimalTest =
            MicrobeEnvironmentalToleranceCalculations.CalculateTolerances(result, organelles, totalSpecializationBonus,
                currentSnapshot.Biome);

        if (optimalTest.OverallScore is < 1 or > 1 + MathUtils.EPSILON)
        {
            GD.PrintErr("Optimal tolerance creation failed, score: " + optimalTest.OverallScore);

            if (Debugger.IsAttached)
                Debugger.Break();
        }
#endif

        return result;
    }

    /// <summary>
    ///   Base variant of good tolerance value calculations. Can be used for species types that don't have an overload
    ///   of this operation.
    /// </summary>
    /// <param name="externalModifiers">External modifiers that this balances the optimal tolerances against</param>
    /// <returns>Optimal tolerances to live in this patch</returns>
    public EnvironmentalTolerances GenerateOptimalTolerances(
        MicrobeEnvironmentalToleranceCalculations.ToleranceValues externalModifiers)
    {
        var result = new EnvironmentalTolerances
        {
            OxygenResistance = GetAmbientCompound(Compound.Oxygen, CompoundAmountType.Biome),
            UVResistance = 0,
            PressureMinimum = Math.Max(Biome.Pressure - Constants.TOLERANCE_INITIAL_PRESSURE_RANGE * 0.5f, 0),
            PressureTolerance = Constants.TOLERANCE_INITIAL_PRESSURE_RANGE,
            PreferredPh = Biome.Ph,
            PreferredTemperature = GetAmbientCompound(Compound.Temperature, CompoundAmountType.Biome) -
                externalModifiers.PreferredTemperature * 1.01f,
            TemperatureTolerance = Constants.TOLERANCE_INITIAL_TEMPERATURE_RANGE,
        };

        // Apply the reverse of the negative effects to balance things out (and slightly exaggerate to not run into
        // rounding issues). If the effects are positive reduce the tolerance values
        if (externalModifiers.OxygenResistance < 0)
        {
            result.OxygenResistance -= externalModifiers.OxygenResistance * 1.01f;
        }
        else
        {
            // auto-evo is run and oxygen levels might increase a bit so make sure the tolerance is high enough
            result.OxygenResistance *= 1.2f;
            result.OxygenResistance -= externalModifiers.OxygenResistance;

            // due to rounding make sure the tolerance is always in appropriate range
            result.OxygenResistance = Math.Max(result.OxygenResistance, 0);
            result.OxygenResistance = (float)(Math.Ceiling(result.OxygenResistance / Constants.TOLERANCE_OXYGEN_STEP) *
                Constants.TOLERANCE_OXYGEN_STEP);
        }

        if (externalModifiers.UVResistance < 0)
        {
            result.UVResistance -= externalModifiers.UVResistance * 1.01f;
        }
        else
        {
            result.UVResistance -= externalModifiers.UVResistance;

            // due to rounding make sure the tolerance is always in appropriate range
            result.UVResistance = Math.Max(result.UVResistance, 0);
            result.UVResistance = (float)(Math.Ceiling(result.UVResistance / Constants.TOLERANCE_UV_STEP) *
                Constants.TOLERANCE_UV_STEP);
        }

        if (externalModifiers.PressureTolerance < 0)
            result.PressureTolerance -= externalModifiers.PressureTolerance * 1.01f;

        return result;
    }

    public EnvironmentalTolerances GenerateTolerancesForMicrobe(IndividualHexLayout<CellTemplate> cells,
        float sizeCostMultiplier)
    {
        var organelleEffects = default(MicrobeEnvironmentalToleranceCalculations.ToleranceValues);

        MicrobeEnvironmentalToleranceCalculations.ApplyCellEffectsOnTolerances(cells, sizeCostMultiplier,
            ref organelleEffects);

        var result = GenerateOptimalTolerances(organelleEffects);

#if DEBUG
        result.SanityCheck();

        var optimalTest =
            MicrobeEnvironmentalToleranceCalculations.CalculateTolerances(result, cells, sizeCostMultiplier,
                currentSnapshot.Biome);

        if (optimalTest.OverallScore is < 1 or > 1 + MathUtils.EPSILON)
        {
            GD.PrintErr("Optimal tolerance creation failed for multicellular, score: " + optimalTest.OverallScore);

            if (Debugger.IsAttached)
                Debugger.Break();
        }
#endif

        return result;
    }

    /// <summary>
    ///   Logs description of an event into the patch's history.
    /// </summary>
    /// <param name="description">The event's description</param>
    /// <param name="highlight">If true, the event will be highlighted in the timeline UI</param>
    /// <param name="showInReport">If true, the event will be shown on the report tab main page</param>
    /// <param name="iconPath">Resource path to the icon of the event</param>
    public void LogEvent(LocalizedString description, bool highlight = false,
        bool showInReport = false, string? iconPath = null)
    {
        // Event already logged in timeline
        foreach (var gameEvent in currentSnapshot.EventsLog)
        {
            if (gameEvent.Description.Equals(description))
                return;
        }

        currentSnapshot.EventsLog.Add(new GameEventDescription(description, iconPath, highlight, showInReport));
    }

    /// <summary>
    ///   Runs <see cref="ApplyVisibility"/> on all the patches neighbours
    /// </summary>
    /// <param name="visibility">The visibility to be set</param>
    public void ApplyVisibilityToNeighbours(MapElementVisibility visibility)
    {
        foreach (var patch in Adjacent)
        {
            patch.ApplyVisibility(visibility);
        }
    }

    /// <summary>
    ///   Sets <see cref="Visibility"/> and the visibility of the region if more visible than current
    /// </summary>
    /// <param name="visibility">The visibility to be set</param>
    public void ApplyVisibility(MapElementVisibility visibility)
    {
        // Only update visibility if the new visibility is more visible than the current one
        if ((int)Visibility >= (int)visibility)
            Visibility = visibility;

        if ((int)Region.Visibility >= (int)visibility)
            Region.Visibility = visibility;
    }

    public void ApplyPatchEventVisuals(PatchMapNode node,
        IReadOnlyDictionary<PatchEventTypes, PatchEventProperties>? events = null)
    {
        // If the events are not specified, use the ones from the current generation
        events ??= ActivePatchEvents;

        if (Visibility == MapElementVisibility.Shown)
            node.ShowEventVisuals(events);
    }

    public override string ToString()
    {
        return $"Patch \"{Name}\"";
    }

    /// <summary>
    ///   One living donor per transferable system in the current census. A fractional population counts.
    ///   This snapshot belongs to one editor refresh or one patch's mutation search.
    /// </summary>
    internal Dictionary<OrganelleDefinition, (MicrobeSpecies Cell, uint VisualOrigin)> GetGeneDonors(
        Species? exclude = null)
    {
        var donors = new Dictionary<OrganelleDefinition, (MicrobeSpecies, uint)>(ReferenceEqualityComparer.Instance);
        foreach (var (species, density) in SpeciesInPatch)
        {
            if (density <= 0 || species.Obsolete || species.ID == exclude?.ID ||
                species is not MicrobeSpecies { IsBacteria: true } cell)
            {
                continue;
            }

            foreach (var system in cell.Organelles)
            {
                var definition = system.Definition;
                if (!definition.AvailableFromStart && !definition.DisabledForGameplay && !definition.Unimplemented)
                    donors.TryAdd(definition, (cell, system.VisualOrigin));
            }
        }

        return donors;
    }

    // A private view for one Auto-Evo habitat. Keep the real patch ID and connections, but
    // never install local water or prey densities in the map, even during editor predictions.
    internal Patch CreateHabitatView()
    {
        var snapshot = new PatchSnapshot((BiomeConditions)Biome.Clone(), currentSnapshot.Background)
        {
            OrganicMatter = currentSnapshot.OrganicMatter,
            HasSpring = currentSnapshot.HasSpring,
            HydrogenInput = currentSnapshot.HydrogenInput,
            SpeciesInPatch = new Dictionary<Species, double>(SpeciesInPatch),
        };
        return new Patch(Name, ID, BiomeTemplate, BiomeType, snapshot, DynamicDataSeed)
        {
            Region = Region,
            Depth = Depth,
            Adjacent = Adjacent,
        };
    }

    private static float GetTotalChunkCompoundAmount(IBiomeConditions biome, Compound compound)
    {
        var result = 0.0f;

        foreach (var chunk in biome.Chunks.Values)
        {
            if (chunk.EasterEgg || chunk.Compounds == null)
                continue;

            if (chunk.Density > 0 && chunk.Compounds.TryGetValue(compound, out var chunkCompound))
            {
                result += chunk.Density * chunkCompound.Amount;
            }
        }

        return result;
    }

    private float GetAmbientCompound(Compound compound, CompoundAmountType option)
    {
        return GetAmbientCompoundInSnapshot(currentSnapshot, compound, option);
    }

    private float GetAmbientCompoundInSnapshot(PatchSnapshot snapshot, Compound compound, CompoundAmountType option)
    {
        switch (option)
        {
            case CompoundAmountType.Current:
                return snapshot.Biome.CurrentCompoundAmounts[compound].Ambient;
            case CompoundAmountType.Maximum:
                return snapshot.Biome.MaximumCompounds[compound].Ambient;
            case CompoundAmountType.Minimum:
                return snapshot.Biome.MinimumCompounds[compound].Ambient;
            case CompoundAmountType.Average:
                return snapshot.Biome.AverageCompounds[compound].Ambient;
            case CompoundAmountType.Biome:
                return snapshot.Biome.Compounds[compound].Ambient;
            case CompoundAmountType.Template:
                return BiomeTemplate.Conditions.Compounds[compound].Ambient;
            default:
                throw new ArgumentOutOfRangeException(nameof(option), option, null);
        }
    }
}

/// <summary>
///   Snapshot of a patch at some point in time.
/// </summary>
public class PatchSnapshot : ICloneable, IArchivable
{
    public const ushort SERIALIZATION_VERSION = 11;

    // Iron stock units deposited by photoferrotrophs in this interval.
    public double FerricPrecipitate;

    public OrganicReservoir.Stock OrganicMatter = OrganicReservoir.Primordial;

    public double TimePeriod;

    public Dictionary<Species, double> SpeciesInPatch = new();
    public Dictionary<Species, SpeciesInfo> RecordedSpeciesInfo = new();

    public BiomeConditions Biome;
    public string? Background;

    public List<GameEventDescription> EventsLog = [];

    public Dictionary<PatchEventTypes, PatchEventProperties> ActivePatchEvents = new();

    // Reactive Fe(III) in pmol/µL, separate from this interval's photo-oxidation event.
    internal double ReactiveFerric;
    internal double HydrogenInput;

    // The geological site survives tuning of its input and lab experiments with zero hydrogen.
    internal bool HasSpring;
    internal HabitatSupport Support;

    // Last ecological census before patch-level player protection and dispersal. A null name
    // denotes surrounding water. Single-environment patches need no extra population record.
    internal Dictionary<(uint Species, string? Habitat), double> HabitatDensities = new();

    // The last settled ammonia limits also apply in single-environment patches. Keep across editor saves.
    internal HashSet<(uint Species, string? Habitat)> AmmoniaLimited = new();

    public PatchSnapshot(BiomeConditions biome, string? background)
    {
        Biome = biome;
        Background = background;
    }

    public ushort CurrentArchiveVersion => SERIALIZATION_VERSION;
    public ArchiveObjectType ArchiveObjectType => (ArchiveObjectType)ThriveArchiveObjectType.PatchSnapshot;
    public bool CanBeReferencedInArchive => false;

    public static void WriteToArchive(ISArchiveWriter writer, ArchiveObjectType type, object obj)
    {
        if (type != (ArchiveObjectType)ThriveArchiveObjectType.PatchSnapshot)
            throw new NotSupportedException();

        writer.WriteObject((PatchSnapshot)obj);
    }

    public static PatchSnapshot ReadFromArchive(ISArchiveReader reader, ushort version, int referenceId)
    {
        if (version is < 8 or > SERIALIZATION_VERSION)
            throw new InvalidArchiveVersionException(version, SERIALIZATION_VERSION);

        var snapshot = new PatchSnapshot(reader.ReadObject<BiomeConditions>(), reader.ReadString())
        {
            TimePeriod = reader.ReadDouble(),
            SpeciesInPatch = reader.ReadObject<Dictionary<Species, double>>(),
            RecordedSpeciesInfo = reader.ReadObject<Dictionary<Species, SpeciesInfo>>(),
            EventsLog = reader.ReadObject<List<GameEventDescription>>(),
            ActivePatchEvents = version <= 1 ?
                new Dictionary<PatchEventTypes, PatchEventProperties>() :
                reader.ReadObject<Dictionary<PatchEventTypes, PatchEventProperties>>(),

            // An existing ecosystem must not receive a new primordial supply on load.
            OrganicMatter = version < 3 ? default :
                new OrganicReservoir.Stock(reader.ReadDouble(), reader.ReadDouble()),
            FerricPrecipitate = version < 4 ? 0 : reader.ReadDouble(),
            ReactiveFerric = version < 5 ? 0 : reader.ReadDouble(),
            Support = version < 5 ? default :
                new HabitatSupport(reader.ReadBool(), reader.ReadDouble(), reader.ReadDouble(), reader.ReadDouble(),
                    reader.ReadDouble(), reader.ReadDouble(), reader.ReadDouble(), reader.ReadDouble()),
            HydrogenInput = reader.ReadDouble(),
        };

        // Version 8 used the seeded hydrogen rate to distinguish the two tide pool types.
        snapshot.HasSpring = version >= 9 ? reader.ReadBool() : snapshot.HydrogenInput > 0.001;
        if (version >= 10)
        {
            int count = reader.ReadInt32();
            for (int i = 0; i < count; ++i)
                snapshot.HabitatDensities.Add((reader.ReadUInt32(), reader.ReadString()), reader.ReadDouble());
        }

        // Older saves have no evidence of a binding limit until the next settlement.
        if (version >= 11)
        {
            int count = reader.ReadInt32();
            for (int i = 0; i < count; ++i)
                snapshot.AmmoniaLimited.Add((reader.ReadUInt32(), reader.ReadString()));
        }

        return snapshot;
    }

    public void WriteToArchive(ISArchiveWriter writer)
    {
        writer.WriteObject(Biome);
        writer.Write(Background);
        writer.Write(TimePeriod);
        writer.WriteObject(SpeciesInPatch);
        writer.WriteObject(RecordedSpeciesInfo);
        writer.WriteObject(EventsLog);
        writer.WriteObject(ActivePatchEvents);
        writer.Write(OrganicMatter.Dissolved);
        writer.Write(OrganicMatter.Particulate);
        writer.Write(FerricPrecipitate);
        writer.Write(ReactiveFerric);
        writer.Write(Support.Assessed);
        writer.Write(Support.Density);
        writer.Write(Support.Iron);
        writer.Write(Support.Sulfide);
        writer.Write(Support.Dissolved);
        writer.Write(Support.Particulate);
        writer.Write(Support.Phosphate);
        writer.Write(Support.Hydrogen);
        writer.Write(HydrogenInput);
        writer.Write(HasSpring);
        writer.Write(HabitatDensities.Count);
        foreach (var (key, density) in HabitatDensities)
        {
            writer.Write(key.Species);
            writer.Write(key.Habitat);
            writer.Write(density);
        }

        writer.Write(AmmoniaLimited.Count);
        foreach (var (species, habitat) in AmmoniaLimited)
        {
            writer.Write(species);
            writer.Write(habitat);
        }
    }

    public void ReplaceSpecies(Species old, Species newSpecies)
    {
        if (old.ID != newSpecies.ID && AmmoniaLimited.Count > 0)
        {
            foreach (var key in AmmoniaLimited.Where(k => k.Species == old.ID).ToArray())
            {
                AmmoniaLimited.Add((newSpecies.ID, key.Habitat));
                AmmoniaLimited.Remove(key);
            }
        }

        if (old.ID != newSpecies.ID && HabitatDensities.Count > 0)
        {
            foreach (var key in HabitatDensities.Keys.Where(k => k.Species == old.ID).ToArray())
            {
                HabitatDensities[(newSpecies.ID, key.Habitat)] = HabitatDensities[key];
                HabitatDensities.Remove(key);
            }
        }

        if (SpeciesInPatch.TryGetValue(old, out var population))
        {
            SpeciesInPatch.Remove(old);
            SpeciesInPatch.Add(newSpecies, population);
        }

        if (RecordedSpeciesInfo.TryGetValue(old, out var info))
        {
            RecordedSpeciesInfo.Remove(old);
            RecordedSpeciesInfo.Add(newSpecies, info);
        }

        // TODO: can we handle EventsLog here?
    }

    public object Clone()
    {
        // We only do a shallow copy of RecordedSpeciesInfo here as SpeciesInfo objects are never modified.
        var result = new PatchSnapshot((BiomeConditions)Biome.Clone(), Background)
        {
            TimePeriod = TimePeriod,
            OrganicMatter = OrganicMatter,
            FerricPrecipitate = FerricPrecipitate,
            ReactiveFerric = ReactiveFerric,
            HydrogenInput = HydrogenInput,
            HasSpring = HasSpring,
            Support = Support,
            HabitatDensities = new Dictionary<(uint, string?), double>(HabitatDensities),
            AmmoniaLimited = new HashSet<(uint, string?)>(AmmoniaLimited),
            SpeciesInPatch = new Dictionary<Species, double>(SpeciesInPatch),
            RecordedSpeciesInfo = new Dictionary<Species, SpeciesInfo>(RecordedSpeciesInfo),

            // It seems like a collection expression here allocates more temporary memory, so it is not used.
            // ReSharper disable once UseCollectionExpression
            EventsLog = new List<GameEventDescription>(EventsLog),
            ActivePatchEvents = new Dictionary<PatchEventTypes, PatchEventProperties>(ActivePatchEvents),
        };

        return result;
    }
}
