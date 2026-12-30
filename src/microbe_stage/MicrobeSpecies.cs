using System;
using System.Collections.Generic;
using Godot;
using SharedBase.Archive;
using Systems;
using Vector3 = Godot.Vector3;

/// <summary>
///   Represents a microbial species with microbe stage specific species things.
/// </summary>
public class MicrobeSpecies : Species, IReadOnlyMicrobeSpecies, ICellDefinition
{
    public const ushort SERIALIZATION_VERSION = 17;

    // One biomass unit is the construction budget of an ancestral sphere with one cytoplasm.
    internal const float ReferenceCellCost = Constants.MICROBE_REPRODUCTION_COST_BASE_AMMONIA +
        Constants.MICROBE_REPRODUCTION_COST_BASE_PHOSPHATES + 2;

    // Picomoles of structural carbon per ancestral cell, shared with habitat production.
    internal const double CarbonPerBiomass = 12.4 / 12000;

    private readonly Dictionary<BiomeConditions, Dictionary<Compound, (float TimeToFill, float Storage)>>
        cachedFillTimes = new();

    private MorphologySettings morphology;
    private bool isBacteria;

    public MicrobeSpecies(uint id, string genus, string epithet) : base(id, genus, epithet)
    {
        Organelles = new OrganelleLayout<OrganelleTemplate>();
    }

    /// <summary>
    ///   Creates a wrapper around a cell properties object for use with auto-evo predictions
    /// </summary>
    /// <param name="cloneOf">Grabs the ID and species name from here</param>
    /// <param name="withCellDefinition">
    ///   Properties from here are copied to this (except organelle objects are shared)
    /// </param>
    /// <param name="workMemory1">Temporary memory needed to copy the organelles</param>
    /// <param name="workMemory2">More necessary temporary memory</param>
    public MicrobeSpecies(Species cloneOf, ICellDefinition withCellDefinition, List<Hex> workMemory1,
        List<Hex> workMemory2) : this(cloneOf.ID, cloneOf.Genus, cloneOf.Epithet)
    {
        cloneOf.ClonePropertiesTo(this);

        foreach (var organelle in withCellDefinition.ModifiableOrganelles)
        {
            Organelles.AddFast(organelle.Clone(), workMemory1, workMemory2);
        }

        MembraneType = withCellDefinition.MembraneType;
        MembraneRigidity = withCellDefinition.MembraneRigidity;
        Morphology = (withCellDefinition as MicrobeSpecies)?.Morphology ?? default;
        VisualTraits = ConservedVisualTraits.ForCell(withCellDefinition);
        if (withCellDefinition is MicrobeSpecies microbe)
        {
            ColonySize = microbe.ColonySize;
            CompactColony = microbe.CompactColony;
            Foraging = microbe.Foraging;
        }

        IsBacteria = withCellDefinition.IsBacteria;
    }

    public bool IsBacteria
    {
        get => isBacteria;
        set
        {
            isBacteria = value;
            Organelles.SetBacterialShape(value ? morphology : null);
        }
    }

    /// <summary>
    ///   Needs to be set before using this class
    /// </summary>
    public MembraneType MembraneType { get; set; } = null!;

    public float MembraneRigidity { get; set; }

    public MorphologySettings Morphology
    {
        get => morphology;
        set
        {
            morphology = value;
            if (isBacteria)
                Organelles.SetBacterialShape(value);
        }
    }

    public BacterialPhysiology Physiology => IsBacteria ?
        BacterialPhysiology.Calculate(Organelles.Organelles, Morphology) :
        BacterialPhysiology.Unrestricted;

    /// <summary>
    ///   Cached construction cost including expressed machinery. Single cells add their organelles
    ///   directly and never require the temporary composition dictionary used by multicellular species.
    /// </summary>
    public IReadOnlyDictionary<Compound, float> TotalReproductionCost
    {
        get
        {
            Dictionary<Compound, float>? workMemory = null;
            return GetTotalReproductionCost(ref workMemory);
        }
    }

    /// <summary>
    ///   Relative structural biomass of a newborn cell. Includes its expressed machinery once.
    ///   Stored compounds and partly grown daughters are transient and excluded.
    /// </summary>
    public float BiomassPerCell => (TotalReproductionCost.GetValueOrDefault(Compound.Ammonia) +
        TotalReproductionCost.GetValueOrDefault(Compound.Phosphates)) / ReferenceCellCost;

    // Target adult size. Actual protection and running costs depend on the surviving members.
    public int ColonySize { get; set; } = 1;
    public bool CompactColony { get; set; }

    // TODO: switch this primary to be the readonly organelles interface
    /// <summary>
    ///   Organelles of this species. This is saved (almost) last to ensure organelle data that may refer back to this
    ///   species can be loaded.
    /// </summary>
    /// <remarks>
    ///   <para>
    ///     Do not change this once the object is in use as the readonly adapter will not have been updated.
    ///   </para>
    /// </remarks>
    public OrganelleLayout<OrganelleTemplate> Organelles { get; private set; }

    public OrganelleLayout<OrganelleTemplate> ModifiableOrganelles => Organelles;

    public bool CanEngulf => MicrobeInternalCalculations.CanEngulf(Organelles.Organelles);

    public int ArmorPoints => MicrobeInternalCalculations.CalculateArmorPoints(Organelles.Organelles);

    public override Color SpeciesColour =>
        CellAppearance.Calculate(Organelles.Organelles, IsBacteria ? Morphology : null).Colour;

    public Color Colour => SpeciesColour;

    // Even though these properties say "base", it includes the specialized organelle factors.
    // Base refers here to the fact that these are the values when a cell is freshly spawned and has no
    // reproduction progress.
    public float BaseSpeed => MicrobeInternalCalculations.CalculateSpeed(this);

    public float BaseRotationSpeed { get; set; }

    /// <summary>
    ///   Size of a newly spawned cell as prey, and as a predator if it can engulf.
    /// </summary>
    public float BaseHexSize
    {
        get
        {
            if (IsBacteria)
                return Morphology.RelativeVolume / Constants.EUKARYOTIC_ENGULF_SIZE_MULTIPLIER;

            var raw = 0.0f;

            // Need to do the calculation this way to avoid extra memory allocations
            var organelles = Organelles.Organelles;
            int count = organelles.Count;
            for (int i = 0; i < count; ++i)
            {
                raw += organelles[i].Definition.HexCount;
            }

            return raw;
        }
    }

    /// <summary>
    ///   Standard capacity. For bacteria this is the ATP buffer.
    /// </summary>
    /// <remarks>
    ///   <para>
    ///     Use <see cref="StorageCapacities"/> for gameplay limits. Add the compound offset to the nominal
    ///     capacity. Vacuoles can increase it and some bacterial pools are smaller than the standard.
    ///   </para>
    ///   <para>
    ///     Calculated from the current organelles and specialization bonus on every access.
    ///   </para>
    /// </remarks>
    public float NominalStorageCapacity =>
        MicrobeInternalCalculations.GetTotalNominalCapacity(Organelles,
            CellTypeSpecializationBonus * Physiology.StorageFactor);

    // TODO: precalculate this as it'll help auto-evo quite a bit
    /// <summary>
    ///   Compound capacities members of this species can store in their default configurations
    /// </summary>
    public (float Nominal, Dictionary<Compound, float> Specific) StorageCapacities
    {
        get
        {
            var specific = MicrobeInternalCalculations.GetTotalSpecificCapacity(Organelles,
                CellTypeSpecializationBonus * Physiology.StorageFactor, out var nominal);
            return (nominal, specific);
        }
    }

    public ISimulationPhotographable.SimulationType SimulationToPhotograph =>
        ISimulationPhotographable.SimulationType.MicrobeGraphics;

    /// <summary>
    ///   Not used for full microbes
    /// </summary>
    public int MPCost => -1;

    public string CellTypeName => FormattedName;

    /// <summary>
    ///   Microbes are never split from any cell type
    /// </summary>
    public string? SplitFromTypeName => null;

    /// <summary>
    ///   Cached specialization bonus for this species.
    /// </summary>
    public float CellTypeSpecializationBonus { get; set; }

    public override Stage StageForDisplay => Stage.MicrobeStage;

    public override ushort CurrentArchiveVersion => SERIALIZATION_VERSION;
    public override ArchiveObjectType ArchiveObjectType => (ArchiveObjectType)ThriveArchiveObjectType.MicrobeSpecies;

    // TODO: sadly I found no way to finagle the interfaces to line up fully, so a very light adapter class is needed
    // here
    IReadOnlyOrganelleLayout<IReadOnlyOrganelleTemplate> IReadOnlyCellDefinition.Organelles =>
        field ??=
            new ReadonlyOrganelleLayoutAdapter<IReadOnlyOrganelleTemplate, OrganelleTemplate>(Organelles);

    internal ConservedVisualTraits VisualTraits { get; set; }

    internal ForagingStrategy Foraging { get; set; }

    public static bool StateHasStabilizedImpl(IWorldSimulation worldSimulation)
    {
        // This is stabilised as long as the default no background operations check passes.
        // If this is changed, CellType also needs changes.
        return true;
    }

    public static MicrobeSpecies ReadFromArchive(ISArchiveReader reader, ushort version, int referenceId)
    {
        if (version is < 11 or > SERIALIZATION_VERSION)
            throw new InvalidArchiveVersionException(version, SERIALIZATION_VERSION);

        var instance = new MicrobeSpecies(reader.ReadUInt32(),
            reader.ReadString() ?? throw new NullArchiveObjectException(),
            reader.ReadString() ?? throw new NullArchiveObjectException());

        reader.ReportObjectConstructorDone(instance, referenceId);

        instance.ReadNonConstructorBaseProperties(reader, 1);

        instance.IsBacteria = reader.ReadBool();
        instance.MembraneType = reader.ReadObject<MembraneType>();
        instance.MembraneRigidity = reader.ReadFloat();
        if (version >= 3)
        {
            instance.Morphology = MorphologySettings.Read(reader, version >= 5, version is >= 6 and < 17, version >= 8,
                version >= 9, version >= 13, version >= 16);
        }

        if (version >= 4)
        {
            instance.ColonySize = reader.ReadInt32();
            instance.CompactColony = reader.ReadBool();
        }

        instance.Organelles = reader.ReadObject<OrganelleLayout<OrganelleTemplate>>();
        instance.Organelles.SetBacterialShape(instance.IsBacteria ? instance.Morphology : null);
        instance.BaseRotationSpeed = reader.ReadFloat();

        if (version > 1)
        {
            instance.CellTypeSpecializationBonus = reader.ReadFloat();
        }
        else
        {
            // Assume older microbes won't have specialization for now. And the next editor / auto-evo cycle can sort
            // them out.
            instance.CellTypeSpecializationBonus = 1;
        }

        instance.VisualTraits = version >= 12 ? ConservedVisualTraits.Read(reader, version >= 14) :
            ConservedVisualTraits.ForFounder(0, 0);
        if (version >= 15)
            instance.Foraging = (ForagingStrategy)reader.ReadInt32();

        return instance;
    }

    public override void WriteToArchive(ISArchiveWriter writer)
    {
        WriteBasePropertiesToArchive(writer);

        writer.Write(IsBacteria);
        writer.WriteObject(MembraneType);
        writer.Write(MembraneRigidity);
        Morphology.Write(writer);
        writer.Write(ColonySize);
        writer.Write(CompactColony);

        writer.WriteObject(Organelles);
        writer.Write(BaseRotationSpeed);
        writer.Write(CellTypeSpecializationBonus);
        VisualTraits.Write(writer);
        writer.Write((int)Foraging);
    }

    public void UpdateIsBacteria()
    {
        var organelles = Organelles.Organelles;
        var count = organelles.Count;
        int cytoplasm = -1;
        int flagella = -1;
        int pili = -1;
        int wall = -1;
        bool repeated = false;

        for (int i = 0; i < count; ++i)
        {
            var organelle = organelles[i];
            if (organelle.Definition.HasNucleusFeature)
            {
                IsBacteria = false;
                return;
            }

            if (organelle.Definition.HasMovementComponent)
            {
                if (flagella < 0)
                {
                    flagella = i;
                }
                else
                {
                    repeated = true;
                }
            }
            else if (organelle.Definition.HasPilusComponent)
            {
                if (pili < 0)
                {
                    pili = i;
                }
                else
                {
                    repeated = true;
                }
            }
            else if (organelle.Definition.WallThicknessSlider != null)
            {
                if (wall < 0)
                {
                    wall = i;
                }
                else
                {
                    repeated = true;
                }
            }
            else if (organelle.Definition.InternalName == "cytoplasm")
            {
                if (cytoplasm < 0)
                {
                    cytoplasm = i;
                }
                else
                {
                    repeated = true;
                }
            }
        }

        IsBacteria = true;

        // Imported and manually assembled designs can bypass the systems editor. Keep the first
        // inherited profile for each single system before calculating any costs.
        if (repeated)
        {
            for (int i = count - 1; i > 0; --i)
            {
                var definition = organelles[i].Definition;
                if ((definition.HasMovementComponent && i != flagella) ||
                    (definition.HasPilusComponent && i != pili) ||
                    (definition.WallThicknessSlider != null && i != wall) ||
                    (definition.InternalName == "cytoplasm" && i != cytoplasm))
                {
                    Organelles.Remove(organelles[i]);
                }
            }
        }

        if (cytoplasm < 0 && count > 0)
        {
            var system = new OrganelleTemplate(SimulationParameters.Instance.GetOrganelleType("cytoplasm"), default, 0);
            if (BacterialSystemLayout.FindSpace(Organelles, system))
                Organelles.Add(system);
        }
    }

    public override void OnEdited()
    {
        base.OnEdited();
        AssignMissingVisualOrigins();

        // TODO: do we need to reposition for auto-evo?
        RepositionToOrigin();

        // Reset endosymbiont status so that they aren't free to move / delete in the next editor cycle
        var count = Organelles.Organelles.Count;
        for (var i = 0; i < count; ++i)
        {
            ModifiableOrganelles.Organelles[i].IsEndosymbiont = false;
        }
    }

    public override void OnAttemptedInAutoEvo(bool refreshCache, bool updateInitialCompounds = true)
    {
        OnAttemptedInAutoEvo(refreshCache, updateInitialCompounds, new Dictionary<OrganelleDefinition, int>());
    }

    public override bool RepositionToOrigin()
    {
        var changes = !IsBacteria && Organelles.RepositionToOrigin();
        CalculateRotationSpeed();
        return changes;
    }

    public override void UpdateInitialCompounds()
    {
        // Since the initial compounds are only set once per species, they can't be calculated for each Biome.
        // So, the compound balance calculation uses the default biome.
        // Also, we should not overtly punish photosynthesizers, so we just use the consumption here (instead of
        // balance where the generated glucose would offset things and spawn photosynthesizers with no glucose,
        // which could basically make them die instantly in certain situations)
        var simulationParameters = SimulationParameters.Instance;

        // TODO: improve this depending on a hardcoded patch: https://github.com/Revolutionary-Games/Thrive/issues/5446
        var biomeConditions = simulationParameters.GetBiome("speciesInitialCompoundsBiome").Conditions;

        var compoundBalances = new Dictionary<Compound, CompoundBalance>();

        // TODO: figure out a way to use the real patch environmental tolerances
        var environmentalTolerances = new ResolvedMicrobeTolerances
        {
            HealthModifier = 1,
            OsmoregulationModifier = 1,
            SliderOsmoregulationAdditionalModifier =
                MicrobeEnvironmentalToleranceCalculations.CalculateSliderOsmoregulationModifier(
                    Tolerances.OxygenResistance, Tolerances.UVResistance),
            ProcessSpeedModifier = Physiology.MetabolismFactor,
        };

        // False is passed here until we can make the initial compounds patch specific
        // We don't take specialization into account here, so we overestimate how much stuff is needed
        ProcessSystem.ComputeCompoundBalance(Organelles, biomeConditions, environmentalTolerances, 1,
            CompoundAmountType.Biome, false, null, compoundBalances);

        bool giveBonusGlucose = IsBacteria &&
            Morphology.RelativeVolume <= Constants.FULL_INITIAL_GLUCOSE_SMALL_SIZE_LIMIT;

        var cachedCapacities = StorageCapacities;

        InitialCompounds.Clear();

        foreach (var compoundBalance in compoundBalances)
        {
            // Skip compounds we don't want to give as initial compounds
            var definition = simulationParameters.GetCompoundDefinition(compoundBalance.Key);
            if (!definition.CanBeInitialCompound)
                continue;

            // Do not give gas compounds as initial as they aren't stored
            if (definition.IsGas)
                continue;

            // Find the specific capacity, if any, and add it to the nominal
            cachedCapacities.Specific.TryGetValue(compoundBalance.Key, out var compoundCapacity);
            compoundCapacity += cachedCapacities.Nominal;

            // The optional reserve is empty space. Only seed the basal glucose pool.
            if (compoundBalance.Key == Compound.Glucose)
            {
                float reserve = BacterialStorageProfile.Glycogen(Organelles.Organelles, Organelles.BacterialGeometry);
                compoundCapacity -= reserve * (CellTypeSpecializationBonus * Physiology.StorageFactor);
            }

            if (compoundBalance.Key == Compound.Glucose && giveBonusGlucose)
            {
                InitialCompounds.Add(compoundBalance.Key, compoundCapacity);
                continue;
            }

            var balanceValue = compoundBalance.Value;

            // Skip compounds there's no consumption for (from processes)
            if (balanceValue.Consumption <= MathUtils.EPSILON)
                continue;

            // Initial compounds should suffice for a fixed amount of time of consumption.
            var compoundInitialAmount =
                Math.Abs(balanceValue.Consumption) * Constants.INITIAL_COMPOUND_TIME;

            if (compoundInitialAmount > compoundCapacity)
                compoundInitialAmount = compoundCapacity;

            InitialCompounds.Add(compoundBalance.Key, compoundInitialAmount);
        }

        if (InitialCompounds.Count < 1)
        {
            // If there is no compound balances, add a dummy compound so that errors don't happen
            InitialCompounds.Add(Compound.Glucose, 0);
        }
    }

    public override void HandleNightSpawnCompounds(CompoundBag targetStorage, ISpawnEnvironmentInfo spawnEnvironment)
    {
        if (spawnEnvironment is not IMicrobeSpawnEnvironment microbeSpawnEnvironment)
            throw new ArgumentException("Microbes must have microbe spawn environment info");

        var biome = microbeSpawnEnvironment.CurrentBiome;

        Dictionary<Compound, (float TimeToFill, float Storage)>? compoundTimes;

        // TODO: can we do caching somehow here?
        var resolvedTolerances = MicrobeEnvironmentalToleranceCalculations.ResolveToleranceValues(
            MicrobeEnvironmentalToleranceCalculations.CalculateTolerances(this, microbeSpawnEnvironment.CurrentBiome));
        resolvedTolerances.ProcessSpeedModifier *= Physiology.MetabolismFactor;

        // This lock is here to allow multiple microbe spawns to happen in parallel. Lock is not used on clear as no
        // spawns should be allowed to happen while species are being modified
        lock (cachedFillTimes)
        {
            if (!cachedFillTimes.TryGetValue(biome, out compoundTimes))
            {
                // TODO: should moving be false in some cases?
                compoundTimes = MicrobeInternalCalculations.CalculateDayVaryingCompoundsFillTimes(Organelles,
                    MembraneType, true, PlayerSpecies, CellTypeSpecializationBonus, biome, resolvedTolerances,
                    spawnEnvironment.WorldSettings, Physiology.StorageFactor);
                cachedFillTimes[biome] = compoundTimes;
            }
        }

        MicrobeInternalCalculations.GiveNearNightInitialCompoundBuff(targetStorage, compoundTimes,
            spawnEnvironment.DaylightInfo);
    }

    public override void ApplyMutation(Species mutation)
    {
        base.ApplyMutation(mutation);

        var casted = (MicrobeSpecies)mutation;

        Organelles.Clear();

        var workMemory1 = new List<Hex>();
        var workMemory2 = new List<Hex>();

        foreach (var organelle in casted.Organelles)
        {
            Organelles.AddFast(organelle.Clone(), workMemory1, workMemory2);
        }

        IsBacteria = casted.IsBacteria;
        Morphology = casted.Morphology;
        Foraging = casted.Foraging;
        VisualTraits = casted.VisualTraits;
        AssignMissingVisualOrigins();

        // The replacement retains the parent's identity but was selected at the
        // candidate's environmental tolerances, just like a separately registered child.
        ModifiableTolerances.CopyFrom(casted.Tolerances);
        ColonySize = casted.ColonySize;
        CompactColony = casted.CompactColony;
        MembraneType = casted.MembraneType;
        MembraneRigidity = casted.MembraneRigidity;
        CellTypeSpecializationBonus = casted.CellTypeSpecializationBonus;

        cachedFillTimes.Clear();
    }

    /// <summary>
    ///   Estimate independent groups at adult size. Keep fractions so splitting a population between
    ///   patches conserves its abundance. Live colonies can be smaller while growing or regenerating.
    /// </summary>
    public double GetGroupEquivalents(double cells)
    {
        return IsBacteria && !PlayerSpecies && ColonySize > 1 ? cells / ColonySize : cells;
    }

    public override float GetPredationTargetSizeFactor()
    {
        return IsBacteria ? Morphology.RelativeVolume : Organelles.Count;
    }

    /// <summary>
    ///   Generates a MulticellularSpecies using this MicrobeSpecies as a base
    /// </summary>
    public MulticellularSpecies GenerateMulticellularVersion(bool initialBlob, List<Hex> workMemory1,
        List<Hex> workMemory2, HashSet<Hex> workMemory3, bool calledFromAutoEvo = false)
    {
        var multicellularVersion = new MulticellularSpecies(ID, Genus, Epithet);

        if (calledFromAutoEvo)
        {
            ClonePropertiesTo(multicellularVersion);
        }
        else
        {
            CopyDataToConvertedSpecies(multicellularVersion);
        }

        workMemory1.Clear();
        workMemory2.Clear();
        workMemory3.Clear();
        var stemCellType = new CellType(this, workMemory1, workMemory2);
        multicellularVersion.ModifiableCellTypes.Add(stemCellType);

        if (initialBlob)
        {
            // As it is simpler to use the editor layout, we create that primarily and then rely on the algorithm to
            // convert it to a gameplay layout
            var simpleLayout = new IndividualHexLayout<CellTemplate>();

            simpleLayout.AddFast(
                new HexWithData<CellTemplate>(new CellTemplate(stemCellType, new Hex(0, 0), 0), new Hex(0, 0), 0),
                workMemory1, workMemory2);
            simpleLayout.AddFast(
                new HexWithData<CellTemplate>(new CellTemplate(stemCellType, new Hex(-1, 1), 0), new Hex(-1, 1), 0),
                workMemory1, workMemory2);
            simpleLayout.AddFast(
                new HexWithData<CellTemplate>(new CellTemplate(stemCellType, new Hex(1, 0), 0), new Hex(1, 0), 0),
                workMemory1, workMemory2);

            // Creating new gameplay layouts should use the cheaper algorithm if called from auto-evo
            AlgorithmQuality algorithmQuality;
            if (calledFromAutoEvo)
            {
                algorithmQuality = AlgorithmQuality.Low;
            }
            else
            {
                algorithmQuality = AlgorithmQuality.High;
            }

            // Create an editor layout instance here so that it is not "missing" afterward, even though it is cleared
            // immediately afterward. (otherwise, one is created anyway, just with a printed warning)
            var editorLayout = multicellularVersion.ModifiableEditorCells = new IndividualHexLayout<CellTemplate>();

            MulticellularLayoutHelpers.UpdateGameplayLayout(multicellularVersion.ModifiableGameplayCells,
                editorLayout, simpleLayout, algorithmQuality, workMemory1,
                workMemory2, workMemory3);
        }
        else
        {
            multicellularVersion.ModifiableGameplayCells.AddFast(new CellTemplate(stemCellType, new Hex(0, 0), 0),
                workMemory1, workMemory2);
        }

        return multicellularVersion;
    }

    public Vector3 CalculatePhotographDistance(IWorldSimulation worldSimulation)
    {
        return GeneralCellPropertiesHelpers.CalculatePhotographDistance(worldSimulation);
    }

    public void SetupWorldEntities(IWorldSimulation worldSimulation)
    {
        ((MicrobeVisualOnlySimulation)worldSimulation).CreateVisualisationMicrobe(this);
    }

    public bool StateHasStabilized(IWorldSimulation worldSimulation)
    {
        return StateHasStabilizedImpl(worldSimulation);
    }

    public override void CalculateTotalReproductionCost(Dictionary<Compound, float> result,
        ref Dictionary<Compound, float>? workMemory)
    {
        base.CalculateTotalReproductionCost(result, ref workMemory);

        int organelleCount = Organelles.Organelles.Count;

        for (int i = 0; i < organelleCount; ++i)
        {
            BacterialExpression.AddComposition(Organelles.Organelles[i], result);
        }
    }

    public override object Clone()
    {
        return Clone(true);
    }

    public MicrobeSpecies Clone(bool cloneOrganelles)
    {
        var result = new MicrobeSpecies(ID, Genus, Epithet);

        ClonePropertiesTo(result);

        result.IsBacteria = IsBacteria;
        result.Morphology = Morphology;
        result.Foraging = Foraging;
        result.VisualTraits = VisualTraits;
        result.ColonySize = ColonySize;
        result.CompactColony = CompactColony;
        result.MembraneType = MembraneType;
        result.MembraneRigidity = MembraneRigidity;
        result.CellTypeSpecializationBonus = CellTypeSpecializationBonus;

        if (cloneOrganelles)
        {
            result.Organelles = Organelles.Clone();
        }

        return result;
    }

    public override ulong GetVisualHashCode()
    {
        var hash = base.GetVisualHashCode() ^ VisualTraits.GetVisualHashCode();

        // This code also exists in CellType visual calculation
        var count = Organelles.Count;

        hash ^= PersistentStringHash.GetHash(MembraneType.InternalName) * 5743;
        hash ^= (ulong)MembraneRigidity.GetHashCode() * 5749;
        hash ^= (IsBacteria ? 1UL : 0UL) * 5779UL;
        if (IsBacteria)
        {
            hash ^= (ulong)Morphology.GetHashCode() * 5801UL;
            if (ColonySize > 1)
                hash ^= (ulong)ColonySize * 5821UL + (CompactColony ? 5827UL : 0UL);
        }

        hash ^= (ulong)count * 131;

        var list = Organelles.Organelles;

        for (int i = 0; i < count; ++i)
        {
            // Organelles in different order don't matter (in terms of visuals), so we don't apply any loop-specific
            // stuff here
            unchecked
            {
                hash += VisualTraits.OrganelleVisualHash(list[i]) * 13;
            }
        }

        return hash ^ Constants.VISUAL_HASH_CELL;
    }

    public override string GetDetailString()
    {
        return base.GetDetailString() + "\n" +
            Localization.Translate("MICROBE_SPECIES_DETAIL_TEXT").FormatSafe(MembraneType.Name,
                MembraneRigidity,
                BaseSpeed,
                BaseRotationSpeed,
                BaseHexSize) + "\n" +
            Localization.Translate("TOLERANCE_DETAIL_TEXT").FormatSafe(Tolerances.PreferredTemperature,
                Tolerances.TemperatureTolerance,
                Tolerances.PressureMinimum,
                Tolerances.PressureMinimum + Tolerances.PressureTolerance,
                Math.Round(Tolerances.OxygenResistance * 100, 2),
                Math.Round((Tolerances.UVResistance + Constants.TOLERANCE_UV_DEFAULT_VALUE) * 100, 2));
    }

    // Glucose has six carbon atoms. The physical calibration takes attomoles.
    internal static double StructuralGlucose(double biomass)
    {
        return SimulationParameters.GetCompound(Compound.Glucose).Physical.FromAttomoles(
            biomass * CarbonPerBiomass * 1e6 / 6);
    }

    /// <summary>
    ///   Fill in starting equipment and additions made outside discovery (e.g. free build). Explicit origins
    ///   from discoveries and transfers always win. Skip standalone templates with no world ancestry.
    /// </summary>
    internal void AssignMissingVisualOrigins()
    {
        if (VisualTraits.Founder == 0)
            return;

        for (int i = 0; i < Organelles.Count; ++i)
        {
            var item = Organelles[i];
            if (item.VisualOrigin != 0)
                continue;

            uint copy = OrganelleTemplate.FindVisualOrigin(Organelles, item.Definition);
            item.VisualOrigin = copy != 0 ? copy :
                ConservedVisualTraits.SystemOrigin(VisualTraits.Founder, Generation, ID, item.Definition);
        }
    }

    internal void OnAttemptedInAutoEvo(bool refreshCache, bool updateInitialCompounds,
        Dictionary<OrganelleDefinition, int> specializationMemory)
    {
        UpdateIsBacteria();
        base.OnAttemptedInAutoEvo(refreshCache, updateInitialCompounds);

        CellTypeSpecializationBonus = MicrobeInternalCalculations.CalculateSpecializationBonus(Organelles,
            specializationMemory);
        if (updateInitialCompounds)
        {
            UpdateInitialCompounds();

            if (InitialCompounds.Count < 1)
                throw new InvalidOperationException("Initial compounds initialization failed in microbe species");
        }

        if (!IsBacteria || PlayerSpecies)
            ColonySize = 1;

        if (ColonySize <= 1 || !Morphology.IsRound)
            CompactColony = false;

        cachedFillTimes.Clear();
    }

    protected override void CalculateBaseReproductionCost(Dictionary<Compound, float> result)
    {
        base.CalculateBaseReproductionCost(result);
        if (!IsBacteria)
            return;

        float factor = BacterialGeometry.BodyCostFactor(Morphology);

        foreach (var compound in result.Keys)
            result[compound] *= factor;
    }

    private void CalculateRotationSpeed()
    {
        BaseRotationSpeed = MicrobeInternalCalculations.CalculateRotationSpeed(Organelles.Organelles,
            CellTypeSpecializationBonus, isBacteria: IsBacteria, morphology: Morphology);
    }
}
