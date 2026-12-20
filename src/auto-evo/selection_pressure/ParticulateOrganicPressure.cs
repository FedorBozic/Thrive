namespace AutoEvo;

using System;
using System.Collections.Generic;
using SharedBase.Archive;
using Mutant = CommonMutationFunctions.Mutant;

/// <summary>
///   Bacteria secrete enzymes onto detritus and sinking marine snow. They capture some soluble
///   products locally. Other products diffuse away and join the next interval's shared DOM pool.
/// </summary>
public sealed class ParticulateOrganicPressure : SelectionPressure
{
    public const ushort SERIALIZATION_VERSION = 1;

    public const double HydrolysableFraction = 0.40;
    public const double PrivateFraction = 0.65;
    public const double ParticleYield = PrivateFraction * DissolvedOrganicPressure.NetYield;

    public ParticulateOrganicPressure() : base(1, [new IncreaseHydrolases()])
    {
    }

    public override LocalizedString Name => new LocalizedString("PARTICULATE_ORGANIC_MATTER");
    public override ushort CurrentArchiveVersion => SERIALIZATION_VERSION;

    public override ArchiveObjectType ArchiveObjectType =>
        (ArchiveObjectType)ThriveArchiveObjectType.ParticulateOrganicPressure;

    public static ParticulateOrganicPressure ReadFromArchive(ISArchiveReader reader, ushort version, int referenceId)
    {
        if (version is > SERIALIZATION_VERSION or <= 0)
            throw new InvalidArchiveVersionException(version, SERIALIZATION_VERSION);

        var instance = new ParticulateOrganicPressure();
        reader.ReadFloat();
        instance.ReadBasePropertiesFromArchive(reader, 1);
        return instance;
    }

    public override float GetEnergy(Patch patch)
    {
        return (float)(patch.CurrentSnapshot.OrganicMatter.Particulate * HydrolysableFraction * ParticleYield);
    }

    public override float Score(Species species, Patch patch, SimulationCache cache)
    {
        return DissolvedOrganicPressure.ImportScore(species, patch, cache, true);
    }

    internal sealed class IncreaseHydrolases : IMutationStrategy<Species>
    {
        public bool Repeatable => false;

        public List<Mutant>? MutationsOf(Species baseSpecies, double mp, bool lawk, Random random,
            BiomeConditions biomeToConsider, SimulationCache cache)
        {
            if (baseSpecies is not MicrobeSpecies { IsBacteria: true, PlayerSpecies: false } cell)
                return null;

            var shape = cell.Morphology;
            if (shape.HydrolaseShare >= shape.HydrolaseLimit)
                return null;

            var next = shape with { HydrolaseShare = shape.HydrolaseShare + 5 };
            if (next.HydrolaseShare > next.HydrolaseLimit)
                return null;

            double cost = shape.MutationCostTo(next);
            if (cost > mp)
                return null;

            var mutant = cell.Clone(true);
            mutant.Morphology = next;
            return [new Mutant(mutant, mp - cost)];
        }
    }
}
