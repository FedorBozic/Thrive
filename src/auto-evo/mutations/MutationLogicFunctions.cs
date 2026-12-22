namespace AutoEvo;

using System;
using System.Collections.Generic;
using System.Linq;

public class MutationLogicFunctions
{
    /// <summary>
    ///   Names a retained species using the owning task's random stream.
    /// </summary>
    public static void NameNewSpecies(Random random, Species newSpecies, Species parentSpecies)
    {
        // Keep the same genus name if the species are similar enough
        var keepGenus = false;
        if (newSpecies is MicrobeSpecies microbeSpecies && parentSpecies is MicrobeSpecies parentMicrobeSpecies)
        {
            if (!MicrobeSpeciesIsNewGenus(microbeSpecies, parentMicrobeSpecies))
            {
                keepGenus = true;
            }
        }
        else if (newSpecies is MulticellularSpecies multicellularSpecies && parentSpecies is
                     MulticellularSpecies parentMulticellularSpecies)
        {
            if (!MulticellularSpeciesIsNewGenus(multicellularSpecies, parentMulticellularSpecies))
                keepGenus = true;
        }

        if (keepGenus)
        {
            newSpecies.Genus = parentSpecies.Genus;
        }
        else
        {
            newSpecies.Genus = SimulationParameters.Instance.NameGenerator.GenerateNameSection(random);
        }

        newSpecies.Epithet = SimulationParameters.Instance.NameGenerator.GenerateNameSection(random, true);
        SkipLegacyColourRolls(random, parentSpecies.PlayerSpecies,
            newSpecies is MulticellularSpecies colony ? colony.CellTypes.Count : 1);
    }

    /// <summary>
    ///   The old RGB rolls shared a stream with mutation and naming. Keep seeded histories reproducible
    ///   without using those rolls to select a colour.
    /// </summary>
    internal static void SkipLegacyColourRolls(Random random, bool fromPlayer = false, int cellTypes = 1)
    {
        if (!fromPlayer)
        {
            for (int i = 0; i < 3; ++i)
                random.NextDouble();
        }

        int extraTypes = Math.Max(0, cellTypes - 1);
        int singleRolls = 3 * (extraTypes + (fromPlayer ? 1 : 0));
        for (int i = 0; i < singleRolls; ++i)
            random.NextSingle();
    }

    private static bool MicrobeSpeciesIsNewGenus(MicrobeSpecies species1, MicrobeSpecies species2)
    {
        var species1UniqueOrganelles = species1.Organelles.Select(o => o.Definition).ToHashSet();
        var species2UniqueOrganelles = species2.Organelles.Select(o => o.Definition).ToHashSet();

        return species1UniqueOrganelles.Union(species2UniqueOrganelles).Count()
            - species1UniqueOrganelles.Intersect(species2UniqueOrganelles).Count()
            >= Constants.DIFFERENCES_FOR_GENUS_SPLIT;
    }

    private static bool MulticellularSpeciesIsNewGenus(MulticellularSpecies species1, MulticellularSpecies species2)
    {
        var species1UniqueOrganelles = new HashSet<OrganelleDefinition>();

        foreach (var cellType in species1.ModifiableCellTypes)
        {
            foreach (var organelle in cellType.ModifiableOrganelles)
            {
                species1UniqueOrganelles.Add(organelle.Definition);
            }
        }

        var species2UniqueOrganelles = new HashSet<OrganelleDefinition>();

        foreach (var cellType in species2.CellTypes)
        {
            foreach (var organelle in cellType.Organelles)
            {
                species2UniqueOrganelles.Add(organelle.Definition);
            }
        }

        var differences = 0;

        foreach (var organelle in species1UniqueOrganelles)
        {
            if (!species2UniqueOrganelles.Contains(organelle))
            {
                ++differences;

                if (differences >= Constants.DIFFERENCES_FOR_GENUS_SPLIT)
                    return true;
            }
        }

        foreach (var organelle in species2UniqueOrganelles)
        {
            if (!species1UniqueOrganelles.Contains(organelle))
            {
                ++differences;

                if (differences >= Constants.DIFFERENCES_FOR_GENUS_SPLIT)
                    return true;
            }
        }

        return false;
    }
}
