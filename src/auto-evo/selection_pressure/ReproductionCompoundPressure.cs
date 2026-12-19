namespace AutoEvo;

using System;
using SharedBase.Archive;

public class ReproductionCompoundPressure : SelectionPressure
{
    public const ushort SERIALIZATION_VERSION = 1;

    internal const float ReferenceGrowthInterval = (Constants.MICROBE_REPRODUCTION_COST_BASE_AMMONIA +
        Constants.MICROBE_REPRODUCTION_COST_BASE_PHOSPHATES) / Constants.MICROBE_REPRODUCTION_FREE_COMPOUNDS;

    // Needed for translation extraction
    // ReSharper disable ArrangeObjectCreationWhenTypeEvident
    private static readonly LocalizedString NameString = new LocalizedString("MICHE_REPRODUCTION_COMPOUND_USAGE");

    // ReSharper restore ArrangeObjectCreationWhenTypeEvident

    private readonly Compound compound;

    private readonly CompoundDefinition compoundDefinition;

    private readonly bool isDayNightCycleEnabled;

    public ReproductionCompoundPressure(Compound compound, bool isDayNightCycleEnabled, float weight) :
        base(weight, [
            new AddOrganelleAnywhere(organelle => organelle.HasChemoreceptorComponent),
            AddOrganelleAnywhere.ThatCreateCompound(compound),
            new UpgradeOrganelle(organelle => organelle.HasChemoreceptorComponent,
                new ChemoreceptorUpgrades(compound, null, Constants.CHEMORECEPTOR_RANGE_DEFAULT,
                    Constants.CHEMORECEPTOR_AMOUNT_DEFAULT, SimulationParameters.GetCompound(compound).Colour)),
            new AddCellWithOrganelle(organelle => organelle.HasChemoreceptorComponent),
            AddCellWithOrganelle.ThatCreateCompound(compound),
        ])
    {
        compoundDefinition = SimulationParameters.GetCompound(compound);

        if (!compoundDefinition.IsCloud)
            throw new ArgumentException("Given compound to reproduction compound pressure is not of cloud type");

        this.compound = compound;
        this.isDayNightCycleEnabled = isDayNightCycleEnabled;
    }

    public override LocalizedString Name => NameString;

    public override ushort CurrentArchiveVersion => SERIALIZATION_VERSION;

    public override ArchiveObjectType ArchiveObjectType =>
        (ArchiveObjectType)ThriveArchiveObjectType.ReproductionCompoundPressure;

    // Only set on an isolated laboratory pressure. Saved and ordinary game pressures use current rules.
    internal bool LegacyAmmonia { get; init; }

    public static ReproductionCompoundPressure ReadFromArchive(ISArchiveReader reader, ushort version,
        int referenceId)
    {
        if (version is > SERIALIZATION_VERSION or <= 0)
            throw new InvalidArchiveVersionException(version, SERIALIZATION_VERSION);

        var instance = new ReproductionCompoundPressure(
            (Compound)reader.ReadInt32(), reader.ReadBool(), reader.ReadFloat());

        instance.ReadBasePropertiesFromArchive(reader, 1);
        return instance;
    }

    public override void WriteToArchive(ISArchiveWriter writer)
    {
        writer.Write((int)compound);
        writer.Write(isDayNightCycleEnabled);
        base.WriteToArchive(writer);
    }

    public override float Score(Species species, Patch patch, SimulationCache cache)
    {
        float nominalStorageCapacity;

        var microbeBaseHexSize = 0.0f;
        var microbeCanEngulf = false;

        var activity = species.Behaviour.Activity;

        if (species is MicrobeSpecies microbeSpecies)
        {
            nominalStorageCapacity = cache.GetNominalStorageCapacity(microbeSpecies);
            microbeBaseHexSize = cache.GetBaseHexSizeForSpecies(microbeSpecies);
            microbeCanEngulf = microbeSpecies.CanEngulf;
        }
        else if (species is MulticellularSpecies multicellularSpecies)
        {
            nominalStorageCapacity = multicellularSpecies.GetStorageCapacities(cache.WorldSettings).Nominal;
        }
        else
        {
            throw new ArgumentException("Wrong type of Species passed to Microbe/Multicellular Species miche tree");
        }

        // Let the miche function even at a compound level of 0
        var compoundAmount = 1.0f;

        var mildingModifier = Constants.AUTO_EVO_REPRODUCTION_COMPOUND_COST_WEAKENING_MODIFIER;

        if (patch.Biome.AverageCompounds.TryGetValue(compound, out var compoundData))
        {
            compoundAmount += (float)MarineChemistry.DissolvedStock(compound, compoundData);
        }

        var speed = cache.GetSpeedForSpecies(species);
        var score = MathF.Pow(speed, 0.6f);

        // Diminishing returns on storage
        var capacitiesScore = (MathF.Pow(nominalStorageCapacity + 1, 0.8f) - 1) * 1.25f;
        score += capacitiesScore;

        // Bonus from chemoreceptor
        var chemoreceptorScore = cache.GetChemoreceptorCloudScore(species, compoundDefinition, patch.Biome);

        // cloud compound collection is reduced if you are chasing prey or running away from predators instead
        var aggressionPenaltyMultiplier = 1 -
            species.Behaviour.Aggression / Constants.MAX_SPECIES_AGGRESSION *
            Constants.AUTO_EVO_MAX_AGGRESSION_GATHERING_PENALTY;
        var fearPenaltyMultiplier = 1 - species.Behaviour.Fear / Constants.MAX_SPECIES_FEAR *
            Constants.AUTO_EVO_MAX_FEAR_GATHERING_PENALTY;

        score *= aggressionPenaltyMultiplier * fearPenaltyMultiplier;
        chemoreceptorScore *= aggressionPenaltyMultiplier * fearPenaltyMultiplier;

        // modify score by how much compound is available for collection
        float uptake = species is MicrobeSpecies cellSpecies ? cellSpecies.Physiology.UptakeFactor : 1;
        score *= compoundAmount * uptake;
        chemoreceptorScore *= compoundAmount * uptake;

        // Precompute some scores to only resolve once.
        var speedScore = MathF.Pow(speed, 0.4f);

        var opportunismFraction = MathF.Pow(species.Behaviour.Opportunism / Constants.MAX_SPECIES_ACTIVITY, 0.5f);

        // Combine with compound amounts and scores from all chunks
        foreach (var chunk in patch.Biome.Chunks.Values)
        {
            var canEngulfChunk = false;
            if (chunk.Compounds != null && chunk.Compounds.ContainsKey(compound))
            {
                if (species is MicrobeSpecies)
                {
                    if (microbeCanEngulf && microbeBaseHexSize >= chunk.Size * Constants.ENGULF_SIZE_RATIO_REQ)
                        canEngulfChunk = true;
                }

                if (species is MulticellularSpecies multicellularSpecies)
                {
                    var cellTypes = multicellularSpecies.CellTypes;
                    for (var i = 0; i < cellTypes.Count; ++i)
                    {
                        var cellType = cellTypes[i];
                        if (canEngulfChunk)
                            break;

                        if (cellType.MembraneType.CanEngulf &&
                            cache.GetBaseHexSizeForCellType(cellType) >= chunk.Size * Constants.ENGULF_SIZE_RATIO_REQ)
                        {
                            foreach (var hex in multicellularSpecies.EditorCells)
                            {
                                var cell = hex.Data;
                                if (cell != null && ReferenceEquals(cell.CellType, cellType))
                                {
                                    canEngulfChunk = true;
                                    break;
                                }
                            }
                        }
                    }
                }

                var chunkScore = 1.0f;

                // Speed is not too important to chunk microbes,
                // but all else being the same faster is better than slower
                chunkScore += speedScore;

                // Diminishing returns on storage
                chunkScore += capacitiesScore;

                // compound collection is reduced if you are running away from predators instead
                chunkScore *= fearPenaltyMultiplier;

                // Bonus from chemoreceptor
                var chunkChemoreceptorScore = cache.GetChemoreceptorChunkScore(species, chunk, compoundDefinition);

                // If the species can't engulf, then they are dependent on only eating the runoff compounds
                if (!canEngulfChunk)
                {
                    chunkScore *= Constants.AUTO_EVO_CHUNK_LEAK_MULTIPLIER;
                    chunkChemoreceptorScore *= Constants.AUTO_EVO_CHUNK_LEAK_MULTIPLIER;

                    // cloud compound collection is reduced if you are chasing prey instead
                    chunkScore *= aggressionPenaltyMultiplier * uptake;
                    chunkChemoreceptorScore *= aggressionPenaltyMultiplier * uptake;
                }
                else
                {
                    score *= 1 + opportunismFraction * Constants.AUTO_EVO_MAX_OPPORTUNISM_BONUS;
                }

                if (!chunk.Compounds.TryGetValue(compoundDefinition.ID, out var chunkCompoundAmount))
                    throw new ArgumentException("Chunk does not contain compound");

                var ventedCompound = MathF.Pow(chunkCompoundAmount.Amount, Constants.AUTO_EVO_CHUNK_AMOUNT_NERF);

                // modify score by how much compound is available for collection
                chemoreceptorScore += chunkChemoreceptorScore * ventedCompound;
                score += chunkScore * ventedCompound;
            }
        }

        var finalScore = 0.1f;

        // Species that are less active during the night get a penalty to their activity
        if (isDayNightCycleEnabled && cache.GetUsesVaryingCompoundsForSpecies(species, patch.Biome))
        {
            var multiplier = activity / Constants.AI_ACTIVITY_TO_BE_FULLY_ACTIVE_DURING_NIGHT;

            multiplier = Math.Max(multiplier, Constants.AUTO_EVO_MAX_NIGHT_SESSILITY_COLLECTING_PENALTY);

            if (multiplier <= 1)
                activity *= multiplier;
        }

        // modify score by activity and focus
        var activityScore = MathF.Pow(activity / Constants.MAX_SPECIES_ACTIVITY, 0.4f);
        var focusScore = MathF.Pow(species.Behaviour.Focus / Constants.MAX_SPECIES_ACTIVITY, 0.4f);

        finalScore += (score + chemoreceptorScore) * activityScore * focusScore;
        finalScore += score * (1 - activityScore * focusScore) *
            Constants.AUTO_EVO_PASSIVE_COMPOUND_COLLECTION_FRACTION;

        // A carbon source and nitrogenase can share the same ATP budget. Count the
        // ammonia that could be made during one reference growth interval, up to the
        // amount this cell needs to divide. No compound is awarded by this estimate.
        if (compound == Compound.Ammonia && !LegacyAmmonia)
        {
            finalScore += Math.Min(species.TotalReproductionCost[compound],
                FeasibleAmmonia(species, patch, cache) * ReferenceGrowthInterval);
        }
        else
        {
            // Score from organelles that produce this compound
            foreach (var process in cache.GetActiveProcessList(species))
            {
                if (process.Process.Outputs.TryGetValue(compoundDefinition, out var producedCompoundAmount))
                    finalScore += producedCompoundAmount * Constants.AUTO_EVO_REPRODUCTION_COMPOUND_PRODUCTION_SCORE;
            }
        }

        // Take into account how much compound the species needs to collect
        finalScore /= species.TotalReproductionCost[compound] * mildingModifier;

        return species is MicrobeSpecies { IsBacteria: true } bacterium ?
            finalScore * bacterium.Morphology.GrowthFactor :
            finalScore;
    }

    public override float GetEnergy(Patch patch)
    {
        return 0;
    }

    public override LocalizedString GetDescription()
    {
        return new LocalizedString("COMPOUND_REPRODUCTION_SOURCE",
            new LocalizedString(compoundDefinition.GetUntranslatedName()));
    }

    public Compound GetUsedCompoundType()
    {
        return compound;
    }

    public override string ToString()
    {
        return $"{Name} ({compoundDefinition.Name})";
    }

    internal static float FeasibleAmmonia(Species species, Patch patch, SimulationCache cache)
    {
        var ammonia = SimulationParameters.GetCompound(Compound.Ammonia);
        float output = 0;
        float demand = 0;
        foreach (var process in cache.GetActiveProcessList(species))
        {
            if (!process.Process.Outputs.TryGetValue(ammonia, out var produced))
                continue;

            var biome = patch.Biome;
            var speed = cache.GetProcessMaximumSpeed(process,
                cache.GetEnvironmentalTolerances(species, biome).ProcessSpeedModifier, biome,
                cache.GetSelfSupplyLimits(species, biome));
            output += speed.CurrentSpeed * produced;
            demand += speed.ATPConsumption;
        }

        if (output <= 0 || demand <= 0)
            return output;

        var balance = cache.GetEnergyBalanceForSpecies(species, patch.Biome);
        float production = balance.TotalProduction;
        if (species is MicrobeSpecies { IsBacteria: true, Morphology.OrganicShare: > 0 })
        {
            // Organic uptake and environmental glucose use the same catabolic machinery.
            // The import scores are already limited by stock, processing and transport.
            float organic = DissolvedOrganicPressure.ImportScore(species, patch, cache, false) +
                DissolvedOrganicPressure.ImportScore(species, patch, cache, true);
            production = Math.Max(production, organic / DissolvedOrganicPressure.EnergyPerCatabolicCapacity);
        }

        // The stationary balance already includes the ATP cost of all fixation reactions.
        // Reserve other costs once, then scale the reactions together by the remaining ATP.
        float consumption = balance.TotalConsumptionStationary + balance.TotalMovement *
            (species.Behaviour.Activity / Constants.MAX_SPECIES_ACTIVITY);
        return SupportedOutput(output, demand, production, consumption);
    }

    internal static float SupportedOutput(float output, float demand, float production, float consumption)
    {
        if (!float.IsFinite(output) || !float.IsFinite(demand) || !float.IsFinite(production) ||
            !float.IsFinite(consumption) || output <= 0 || demand <= 0)
        {
            return 0;
        }

        float available = production - Math.Max(0, consumption - demand);
        return output * Math.Clamp(available / demand, 0, 1);
    }
}
