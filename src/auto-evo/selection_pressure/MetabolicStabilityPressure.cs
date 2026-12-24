namespace AutoEvo;

using System;
using SharedBase.Archive;

public class MetabolicStabilityPressure : SelectionPressure
{
    public const ushort SERIALIZATION_VERSION = 1;

    // Needed for translation extraction
    // ReSharper disable ArrangeObjectCreationWhenTypeEvident
    private static readonly LocalizedString NameString = new LocalizedString("MICHE_METABOLIC_STABILITY_PRESSURE");

    // ReSharper restore ArrangeObjectCreationWhenTypeEvident

    public MetabolicStabilityPressure(float weight) : base(weight, [
        new RepairAtpDeficit(),
        RemoveOrganelle.ThatUseCompound(Compound.ATP),
        new UpgradeOrganelle(organelle => organelle.HasMovementComponent, new FlagellumUpgrades(-1.0f)),
        new ChangeBehaviorScore(ChangeBehaviorScore.BehaviorAttribute.Activity, -150.0f),
    ])
    {
    }

    public override LocalizedString Name => NameString;

    public override ushort CurrentArchiveVersion => SERIALIZATION_VERSION;

    public override bool IsThresholdPressure => true;

    public override ArchiveObjectType ArchiveObjectType =>
        (ArchiveObjectType)ThriveArchiveObjectType.MetabolicStabilityPressure;

    public static MetabolicStabilityPressure ReadFromArchive(ISArchiveReader reader, ushort version,
        int referenceId)
    {
        if (version is > SERIALIZATION_VERSION or <= 0)
            throw new InvalidArchiveVersionException(version, SERIALIZATION_VERSION);

        var instance = new MetabolicStabilityPressure(reader.ReadFloat());

        instance.ReadBasePropertiesFromArchive(reader, 1);
        return instance;
    }

    public override float Score(Species species, Patch patch, SimulationCache cache)
    {
        if (cache.GetSpeedForSpecies(species, patch.Biome) == 0)
        {
            return 0.0f;
        }

        if (species is MicrobeSpecies microbe)
        {
            var energyBalance = cache.GetEnergyBalanceForSpecies(species, patch.Biome);

            if (energyBalance.FinalBalance > 0)
            {
                return 1.0f;
            }

            // This threshold precedes food selection. Let consumers compete when feeding could
            // cover maintenance. The food branches must still find and pay for actual substrate.
            var stock = patch.CurrentSnapshot.OrganicMatter;
            bool organics = microbe.IsBacteria && microbe.Morphology.OrganicShare > 0 &&
                (stock.Dissolved > 0 || (stock.Particulate > 0 && microbe.Morphology.HydrolaseShare > 0));
            bool prey = false;
            if (species.Behaviour.Aggression > 0)
            {
                foreach (var resident in patch.SpeciesInPatch.Keys)
                {
                    if (resident.ID == species.ID)
                        continue;

                    prey = true;
                    break;
                }
            }

            float fed = 0;
            if (organics || prey)
            {
                fed = cache.GetCatabolicCapacity(species, patch.Biome, out float pumping);

                // A fed photoheterotroph can power its membrane and metabolise imported
                // carbon at the same time. Do not count self-made glucose a second time.
                if (pumping > 0)
                {
                    fed += cache.GetCompoundGeneratedFrom(SimulationParameters.GetCompound(Compound.Sunlight),
                        SimulationParameters.GetCompound(Compound.ATP), species, patch.Biome);
                }
            }

            if (fed > energyBalance.TotalConsumption)
                return 1.0f;

            if (energyBalance.FinalBalanceStationary > 0 || fed > energyBalance.TotalConsumptionStationary)
            {
                // Only punish non-sessile species for not being able to move continuously
                return 1.0f - species.Behaviour.Activity / Constants.MAX_SPECIES_ACTIVITY;
            }

            return 0.0f;
        }

        if (species is MulticellularSpecies multicellularSpecies)
        {
            // For metabolic stability in Multicellular species, we care for individual cells instead of the whole
            // species, because ATP is per-cell.
            // We take cell types instead of individual cells because it's faster, matches what the player gets warnings
            // for, and makes it easier to place new cells in hexes where they might have less adjacency.
            var cellTypes = multicellularSpecies.CellTypes;
            for (var i = 0; i < cellTypes.Count; ++i)
            {
                var cellType = cellTypes[i];
                var energyBalance = cache.GetEnergyBalanceForCellType(cellType, multicellularSpecies, patch.Biome);

                if (energyBalance.FinalBalance < 0)
                {
                    if (energyBalance.FinalBalanceStationary > 0)
                    {
                        // Only punish non-sessile species for not being able to move continuously
                        return 1.0f - species.Behaviour.Activity / Constants.MAX_SPECIES_ACTIVITY;
                    }

                    return 0.0f;
                }
            }

            return 1.0f;
        }

        throw new ArgumentException("Wrong type of Species passed to Microbe/Multicellular Species miche tree");
    }

    public override float GetEnergy(Patch patch)
    {
        return 0;
    }
}
