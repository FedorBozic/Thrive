namespace AutoEvo;

using System;
using System.Collections.Generic;
using SharedBase.Archive;

public class PredationEffectivenessPressure : SelectionPressure
{
    public const ushort SERIALIZATION_VERSION = 1;

    public readonly Species Prey;

    // Needed for translation extraction
    // ReSharper disable ArrangeObjectCreationWhenTypeEvident
    private static readonly LocalizedString NameString = new LocalizedString("MICHE_PREDATION_EFFECTIVENESS_PRESSURE");

    // ReSharper restore ArrangeObjectCreationWhenTypeEvident

    public PredationEffectivenessPressure(Species prey, float weight) :
        base(weight, [
            new RemoveOrganelle(_ => true),
            new AddOrganelleAnywhere(organelle => organelle.MPCost < 30),
            new AddOrganelleAnywhere(organelle =>
                organelle.InternalName == CommonMutationFunctions.Nucleus.InternalName),
            new AddOrganelleAnywhere(organelle => organelle.HasPilusComponent, CommonMutationFunctions.Direction.Front),
            new AddOrganelleAnywhere(organelle => organelle.HasLysosomeComponent),
            new AddOrganelleAnywhere(organelle => organelle.HasSignalingFeature),
            AddOrganelleAnywhere.ThatCreateCompound(Compound.Oxytoxy),
            new AddOrganelleAnywhere(organelle => organelle.HasMovementComponent,
                CommonMutationFunctions.Direction.Rear),
            new AddOrganelleAnywhere(organelle => organelle.HasCiliaComponent,
                CommonMutationFunctions.Direction.Front),
            new MoveOrganelleBack(organelle => organelle.HasMovementComponent),
            new UpgradeToxinOrganelle(organelle => organelle.HasAgentVacuoleComponent, "oxytoxy", false,
                UpgradeToxinOrganelle.MutationDirection.Both),
            new UpgradeToxinOrganelle(organelle => organelle.HasAgentVacuoleComponent, "none", true,
                UpgradeToxinOrganelle.MutationDirection.Both),
            new UpgradeToxinOrganelle(organelle => organelle.HasAgentVacuoleComponent, "macrolide", false,
                UpgradeToxinOrganelle.MutationDirection.Both),
            new UpgradeToxinOrganelle(organelle => organelle.HasAgentVacuoleComponent, "channel", false,
                UpgradeToxinOrganelle.MutationDirection.Both),
            new UpgradeToxinOrganelle(organelle => organelle.HasAgentVacuoleComponent,
                "oxygen_inhibitor", false, UpgradeToxinOrganelle.MutationDirection.Both),
            new UpgradeOrganelle(organelle => organelle.HasCiliaComponent, "pull", true),
            new UpgradeOrganelle(organelle => organelle.HasLysosomeComponent,
                new LysosomeUpgrades(SimulationParameters.Instance.GetEnzyme(Constants.CHITINASE_ENZYME))),
            new UpgradeOrganelle(organelle => organelle.HasLysosomeComponent,
                new LysosomeUpgrades(SimulationParameters.Instance.GetEnzyme(Constants.CELLULASE_ENZYME))),
            new UpgradeOrganelle(organelle => organelle.HasMovementComponent, new FlagellumUpgrades(0.5f)),
            new UpgradeOrganelle(organelle => organelle.HasMovementComponent, new FlagellumUpgrades(1.0f)),
            new ChangeBehaviorScore(ChangeBehaviorScore.BehaviorAttribute.Activity, 150.0f),
            new ChangeBehaviorScore(ChangeBehaviorScore.BehaviorAttribute.Activity, -150.0f),
            new ChangeBehaviorScore(ChangeBehaviorScore.BehaviorAttribute.Aggression, 150.0f),
            new ChangeBehaviorScore(ChangeBehaviorScore.BehaviorAttribute.Aggression, -150.0f),
            new ChangeBehaviorScore(ChangeBehaviorScore.BehaviorAttribute.Fear, 150.0f),
            new ChangeBehaviorScore(ChangeBehaviorScore.BehaviorAttribute.Fear, -150.0f),
            new ChangeBehaviorScore(ChangeBehaviorScore.BehaviorAttribute.Focus, 150.0f),
            new ChangeBehaviorScore(ChangeBehaviorScore.BehaviorAttribute.Focus, -150.0f),
            new ChangeBehaviorScore(ChangeBehaviorScore.BehaviorAttribute.Opportunism, 150.0f),
            new ChangeBehaviorScore(ChangeBehaviorScore.BehaviorAttribute.Opportunism, -150.0f),
            new ChangeMembraneType("single"),
            new ChangeMembraneType("double"),
            new AddOrganelleAnywhere(organelle => organelle.HasChemoreceptorComponent),
            new UpgradeOrganelle(organelle => organelle.HasChemoreceptorComponent,
                new ChemoreceptorUpgrades(Compound.Invalid, prey, Constants.CHEMORECEPTOR_RANGE_DEFAULT,
                    Constants.CHEMORECEPTOR_AMOUNT_DEFAULT, prey.SpeciesColour)),
            AddCellWithOrganelle.ThatCreateCompound(Compound.Oxytoxy, CommonMutationFunctions.Direction.Front),
            new AddCellWithOrganelle(organelle => organelle.HasLysosomeComponent,
                CommonMutationFunctions.Direction.Front),
            new AddCellWithOrganelle(organelle => organelle.HasPilusComponent,
                CommonMutationFunctions.Direction.Front),
            new AddCellWithOrganelle(organelle => organelle.HasActomyosinComponent),
            new AddCellWithOrganelle(organelle => organelle.HasAxonFeature),
            new AddCellWithOrganelle(organelle => organelle.HasMovementComponent,
                CommonMutationFunctions.Direction.Rear),
            new AddCellWithOrganelle(organelle => organelle.HasCiliaComponent,
                CommonMutationFunctions.Direction.Front),
        ])
    {
        Prey = prey;
    }

    // Flat resource enumeration needs the prey identity and feeding rules only.
    internal PredationEffectivenessPressure(Species prey) : base(8.0f, [])
    {
        Prey = prey;
    }

    public override LocalizedString Name => NameString;

    public override ushort CurrentArchiveVersion => SERIALIZATION_VERSION;

    public override ArchiveObjectType ArchiveObjectType =>
        (ArchiveObjectType)ThriveArchiveObjectType.PredationEffectivenessPressure;

    public static PredationEffectivenessPressure ReadFromArchive(ISArchiveReader reader, ushort version,
        int referenceId)
    {
        if (version is > SERIALIZATION_VERSION or <= 0)
            throw new InvalidArchiveVersionException(version, SERIALIZATION_VERSION);

        var instance = new PredationEffectivenessPressure(reader.ReadObject<Species>(), reader.ReadFloat());

        instance.ReadBasePropertiesFromArchive(reader, 1);
        return instance;
    }

    public override void WriteToArchive(ISArchiveWriter writer)
    {
        writer.WriteObject(Prey);
        base.WriteToArchive(writer);
    }

    public override float Score(Species species, Patch patch, SimulationCache cache)
    {
        return ScoreAgainst(species, Prey, patch, cache);
    }

    public override float GetEnergy(Patch patch, SimulationCache cache)
    {
        var prey = cache.ResolveSpecies(Prey);
        double population = cache.GetSpeciesPopulation(patch, prey);
        if (population <= 0)
            return 0;

        return PreyEnergy(prey, population);
    }

    public override float GetEnergy(Patch patch)
    {
        // Generated prediction pressures hold the replacement, while the patch retains the original identity.
        patch.SpeciesInPatch.TryGetValue(Prey, out double population);
        if (population == 0)
        {
            // This is needed when replacement species feature is used to resolve the population.
            foreach (var entry in patch.SpeciesInPatch)
            {
                if (entry.Key.ID == Prey.ID)
                {
                    population = entry.Value;
                    break;
                }
            }
        }

        if (population <= 0)
            return 0;

        return PreyEnergy(Prey, population);
    }

    public override LocalizedString GetDescription()
    {
        return new LocalizedString("PREDATION_FOOD_SOURCE", Prey.FormattedNameBbCode);
    }

    public override string ToString()
    {
        return $"{Name} ({Prey.FormattedName})";
    }

    internal static float ScoreAgainst(Species species, Species prey, Patch patch, SimulationCache cache,
        Dictionary<Species, double>? opening = null)
    {
        // No Cannibalism
        // Compared by ID here to make sure temporary species variants are not allowed to predate themselves
        if (species.ID == prey.ID)
        {
            return 0.0f;
        }

        // During feeding these can be split founders or migrants with no standing patch entry yet.
        double preyDensity = opening?.GetValueOrDefault(prey) ?? cache.GetSpeciesPopulation(patch, prey);
        double hunterDensity = opening?.GetValueOrDefault(species) ?? cache.GetSpeciesPopulation(patch, species);
        var predatorScore = cache.GetPredationScore(species, prey, patch.Biome, preyDensity: preyDensity);
        var reversePredatorScore = cache.GetPredationScore(prey, species, patch.Biome, preyDensity: hunterDensity);

        // Explicitly prohibit circular predation relationships
        if (reversePredatorScore > predatorScore)
        {
            return 0.0f;
        }

        return predatorScore;
    }

    /// <summary>
    ///   Above ancestral aggression, bacteria devote more time to active hunting. This is
    ///   inherited through the same behaviour that guides pursuit during the stage.
    /// </summary>
    internal static double HuntingEffort(Species species)
    {
        if (species is not MicrobeSpecies { IsBacteria: true })
            return 0;

        return Math.Clamp((species.Behaviour.Aggression - Constants.DEFAULT_BEHAVIOUR_VALUE) /
            (Constants.MAX_SPECIES_AGGRESSION - Constants.DEFAULT_BEHAVIOUR_VALUE), 0, 1);
    }

    internal static bool CanDigest(MicrobeSpecies hunter, MicrobeSpecies prey)
    {
        return hunter.CanEngulf &&
            SimulationCache.GetEnzymesScore(hunter, prey.MembraneType.DissolverEnzyme,
                hunter.CellTypeSpecializationBonus) > 0;
    }

    /// <summary>
    ///   Pursuit helps process intact, digestible prey. Attacks on individual colony
    ///   members with weapons retain their normal handling rate. Only glucose conversion
    ///   above stationary maintenance can support extra digestion.
    /// </summary>
    internal static double HandlingFactor(Species species, Species prey, Patch patch, SimulationCache cache)
    {
        var effort = HuntingEffort(species);
        if (effort <= 0 || species is not MicrobeSpecies hunter || prey is not MicrobeSpecies target ||
            cache.GetBaseHexSizeForSpecies(hunter) <
            cache.GetBaseHexSizeForSpecies(target) * target.ColonySize * Constants.ENGULF_SIZE_RATIO_REQ ||
            !CanDigest(hunter, target))
        {
            return 1;
        }

        float conversion = cache.GetCatabolicCapacity(hunter, patch.Biome);
        float maintenance = cache.GetEnergyBalanceForSpecies(hunter, patch.Biome).TotalConsumptionStationary;
        return conversion > maintenance ? 1 + effort * (1 - maintenance / conversion) : 1;
    }

    internal static float Biomass(Species prey)
    {
        // The population already counts every member. Colony size affects capture in SimulationCache.
        return prey is MicrobeSpecies { IsBacteria: true } cell ?
            cell.BiomassPerCell :
            prey.GetPredationTargetSizeFactor();
    }

    private static float PreyEnergy(Species prey, double population)
    {
        return (float)population * Biomass(prey) * Constants.AUTO_EVO_PREDATION_ENERGY_MULTIPLIER;
    }
}
