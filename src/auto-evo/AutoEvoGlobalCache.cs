namespace AutoEvo;

/// <summary>
///   Caches objects to be used in multiple auto-evo runs
/// </summary>
public class AutoEvoGlobalCache
{
    public readonly RootPressure RootPressure;
    public readonly MetabolicStabilityPressure MetabolicStabilityPressure;
    public readonly GeneralAvoidPredationSelectionPressure GeneralAvoidPredationSelectionPressure;
    public readonly EnergyConsumptionPressure EnergyConsumptionPressure;
    public readonly EnvironmentalTolerancePressure EnvironmentalTolerancesPressure;

    public readonly ReproductionCompoundPressure PhosphatePressure;
    public readonly ReproductionCompoundPressure AmmoniaPressure;

    public readonly CompoundConversionEfficiencyPressure MinorGlucoseConversionEfficiencyPressure;
    public readonly MaintainCompoundPressure MaintainGlucose;

    public readonly CompoundConversionEfficiencyPressure GlucoseConversionEfficiencyPressure;
    public readonly CompoundCloudPressure GlucoseCloudPressure;
    public readonly DissolvedOrganicPressure OrganicPressure = new();
    public readonly ParticulateOrganicPressure ParticlePressure = new();

    public readonly CompoundConversionEfficiencyPressure IronConversionEfficiencyPressure;
    public readonly CompoundCloudPressure IronCloudPressure;
    public readonly ChunkCompoundPressure SmallIronChunkPressure;
    public readonly ChunkCompoundPressure BigIronChunkPressure;

    public readonly CompoundConversionEfficiencyPressure HydrogenSulfideConversionEfficiencyPressure;
    public readonly CompoundCloudPressure HydrogenSulfideCloudPressure;
    public readonly ChunkCompoundPressure SmallSulfurChunkPressure;
    public readonly ChunkCompoundPressure MediumSulfurChunkPressure;
    public readonly ChunkCompoundPressure LargeSulfurChunkPressure;

    public readonly CompoundConversionEfficiencyPressure HydrogenConversionPressure;
    public readonly EnvironmentalCompoundPressure HydrogenPressure;

    public readonly CompoundConversionEfficiencyPressure SunlightConversionEfficiencyPressure;
    public readonly EnvironmentalCompoundPressure SunlightCompoundPressure;

    public readonly CompoundConversionEfficiencyPressure TemperatureConversionEfficiencyPressure;
    public readonly EnvironmentalCompoundPressure TemperatureCompoundPressure;

    public readonly CompoundConversionEfficiencyPressure RadiationConversionEfficiencyPressure;
    public readonly ChunkCompoundPressure RadioactiveChunkPressure;

    public readonly PredatorRoot PredatorRoot;

    public readonly bool HasTemperature;

    public readonly TemperatureSessilityPressure TemperatureSessilityPressure;

    public AutoEvoGlobalCache(WorldGenerationSettings worldSettings) : this(worldSettings, false)
    {
    }

    internal AutoEvoGlobalCache(WorldGenerationSettings worldSettings, bool legacyAmmonia)
    {
        RootPressure = new RootPressure();
        MetabolicStabilityPressure = new MetabolicStabilityPressure(10.0f);
        GeneralAvoidPredationSelectionPressure = new GeneralAvoidPredationSelectionPressure(1.0f);
        EnergyConsumptionPressure = new EnergyConsumptionPressure(0.4f);
        EnvironmentalTolerancesPressure = new EnvironmentalTolerancePressure(3);

        PhosphatePressure = new ReproductionCompoundPressure(
            Compound.Phosphates, worldSettings.DayNightCycleEnabled, 0.03f);
        AmmoniaPressure = new ReproductionCompoundPressure(Compound.Ammonia, worldSettings.DayNightCycleEnabled, 0.03f)
        {
            LegacyAmmonia = legacyAmmonia,
        };

        MinorGlucoseConversionEfficiencyPressure =
            new CompoundConversionEfficiencyPressure(Compound.Glucose, Compound.ATP, true, 0.45f);
        MaintainGlucose = new MaintainCompoundPressure(Compound.Glucose, 1.5f);

        GlucoseConversionEfficiencyPressure =
            new CompoundConversionEfficiencyPressure(Compound.Glucose, Compound.ATP, true, 1.5f);
        GlucoseCloudPressure = new CompoundCloudPressure(Compound.Glucose, Compound.ATP,
            worldSettings.DayNightCycleEnabled, 1.0f);

        IronConversionEfficiencyPressure =
            new CompoundConversionEfficiencyPressure(Compound.Iron, Compound.ATP, true, 1.5f);
        IronCloudPressure = new CompoundCloudPressure(Compound.Iron, Compound.ATP,
            worldSettings.DayNightCycleEnabled, 1.0f);
        SmallIronChunkPressure = new ChunkCompoundPressure("ironSmallChunk", new LocalizedString("SMALL_IRON_CHUNK"),
            Compound.Iron, Compound.ATP, worldSettings.DayNightCycleEnabled, 2.0f);
        BigIronChunkPressure = new ChunkCompoundPressure("ironBigChunk", new LocalizedString("BIG_IRON_CHUNK"),
            Compound.Iron, Compound.ATP, worldSettings.DayNightCycleEnabled, 2.0f);

        HydrogenSulfideConversionEfficiencyPressure = new CompoundConversionEfficiencyPressure(Compound.Hydrogensulfide,
            Compound.Glucose, true, 1.5f);
        HydrogenSulfideCloudPressure = new CompoundCloudPressure(Compound.Hydrogensulfide, Compound.Glucose,
            worldSettings.DayNightCycleEnabled, 1.0f);
        SmallSulfurChunkPressure = new ChunkCompoundPressure("sulfurSmallChunk",
            new LocalizedString("SMALL_SULFUR_CHUNK"), Compound.Hydrogensulfide, Compound.Glucose,
            worldSettings.DayNightCycleEnabled, 2.0f);
        MediumSulfurChunkPressure = new ChunkCompoundPressure("sulfurMediumChunk",
            new LocalizedString("MEDIUM_SULFUR_CHUNK"), Compound.Hydrogensulfide, Compound.Glucose,
            worldSettings.DayNightCycleEnabled, 2.0f);
        LargeSulfurChunkPressure = new ChunkCompoundPressure("sulfurLargeChunk",
            new LocalizedString("LARGE_SULFUR_CHUNK"), Compound.Hydrogensulfide, Compound.Glucose,
            worldSettings.DayNightCycleEnabled, 2.0f);

        HydrogenConversionPressure =
            new CompoundConversionEfficiencyPressure(Compound.Hydrogen, Compound.Glucose, true, 1.5f);
        HydrogenPressure = new EnvironmentalCompoundPressure(Compound.Hydrogen, Compound.Glucose,
            HydrogenCycle.EnergyPerUnit, 2.0f);

        SunlightConversionEfficiencyPressure =
            new CompoundConversionEfficiencyPressure(Compound.Sunlight, Compound.Glucose, true, 1.5f);
        SunlightCompoundPressure = new EnvironmentalCompoundPressure(Compound.Sunlight, Compound.Glucose, 20000, 2.0f);

        RadiationConversionEfficiencyPressure =
            new CompoundConversionEfficiencyPressure(Compound.Radiation, Compound.ATP, true, 1.0f);
        RadioactiveChunkPressure = new ChunkCompoundPressure("radioactiveChunk",
            new LocalizedString("RADIOACTIVE_CHUNK"), Compound.Radiation, Compound.ATP,
            worldSettings.DayNightCycleEnabled, 1.0f);

        TemperatureConversionEfficiencyPressure =
            new CompoundConversionEfficiencyPressure(Compound.Temperature, Compound.Glucose, true, 1.5f);
        TemperatureCompoundPressure = new EnvironmentalCompoundPressure(Compound.Temperature, Compound.Glucose,
            100 * HydrothermalFlow.Activity(worldSettings.GeologicalActivity), 2.0f);
        HasTemperature = !worldSettings.LAWK;

        PredatorRoot = new PredatorRoot(2.0f);

        TemperatureSessilityPressure = new TemperatureSessilityPressure(1.0f);
    }

    // Laboratory control for separating the synthesis cost from access to recycled substrates.
    internal bool DisableOrganicUptake { get; init; }
    internal bool DisableHydrolysis { get; init; }
    internal bool DisableThermosynthesis { get; init; }
    internal bool DisableFounderReconsideration { get; init; }

    // Normal clade searches share the paid deletion budget across species. Laboratory
    // controls can replace that policy or change split handling independently.
    internal bool GuaranteeInjectorRemoval { get; init; }
    internal bool RetryFailedSplits { get; init; }
    internal ExtraMutationSearch.Treatment ExtraSearch { get; init; } = ExtraMutationSearch.Default;

    internal PreyNutrient.Recovery PreyRecovery { get; init; } = PreyNutrient.Recovery.Combined;
    internal bool LegacyInjectorRecovery { get; init; }
    internal bool FixedInjectorEnergy { get; init; }
    internal bool DisableCarbohydrateReserves { get; init; }
    internal bool MetabolicInjector => !LegacyInjectorRecovery && !FixedInjectorEnergy;
    internal bool FractionalMigration { get; init; } = true;
    internal bool UseMichePopulation { get; init; }
    internal bool EcologicalSettling { get; init; } = true;
}
