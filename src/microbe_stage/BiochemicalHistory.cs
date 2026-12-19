using System;
using SharedBase.Archive;

public enum PhototrophicPathway
{
    None,
    Pump,
    Sulfur,
    Iron,
}

[Flags]
public enum ProteinFamilies
{
    None = 0,
    LightHarvesting = 1,
    SulfurOxidation = 2,
    IronOxidation = 4,
}

/// <summary>
///   Exposure is accumulated across the lineage, so a donor and light need not be found
///   in the same patch to discover a pathway. Running the reaction still needs both.
/// </summary>
public readonly record struct BiochemicalHistory(int Sunlit, bool Sulfide, bool Iron, ProteinFamilies Families)
{
    public const int DevelopmentCost = 15;
    public const int Mature = 4;
    public const float MinimumLight = 0.01f;

    public static BiochemicalHistory Read(ISArchiveReader reader)
    {
        return new BiochemicalHistory(reader.ReadInt32(), reader.ReadBool(), reader.ReadBool(),
            (ProteinFamilies)reader.ReadInt32());
    }

    public static bool Suitable(IBiomeConditions biome, PhototrophicPathway pathway)
    {
        if (!biome.TryGetCompound(Compound.Sunlight, CompoundAmountType.Biome, out var light) || light.Ambient <= 0)
            return false;

        if (pathway != PhototrophicPathway.Pump &&
            (!biome.TryGetCompound(Compound.Carbondioxide, CompoundAmountType.Biome, out var carbon) ||
                carbon.Ambient <= 0))
        {
            return false;
        }

        return pathway switch
        {
            PhototrophicPathway.Sulfur => HasSupply(biome, Compound.Hydrogensulfide),
            PhototrophicPathway.Iron => HasSupply(biome, Compound.Iron),
            _ => true,
        };
    }

    // A weak side activity uses less machinery than a dedicated, independently regulated copy.
    public static float Investment(IReadOnlyOrganelleUpgrades? upgrades)
    {
        return upgrades?.Development == 1 ? 0.5f : 1;
    }

    public static float Activity(int stage)
    {
        return stage switch
        {
            1 => 0.2f,
            2 => 0.45f,
            3 => 0.75f,
            _ => 1,
        };
    }

    public static int NextStage(int inherited, int current, bool freebuild)
    {
        if (freebuild)
            return Math.Min(current + 1, Mature);

        // Reacquiring a removed system restores the inherited stage, never a second increment.
        return current == 0 ? Math.Max(1, inherited) : Math.Min(current + 1, Math.Min(Mature, inherited + 1));
    }

    public void Write(ISArchiveWriter writer)
    {
        writer.Write(Sunlit);
        writer.Write(Sulfide);
        writer.Write(Iron);
        writer.Write((int)Families);
    }

    public BiochemicalHistory Observe(MicrobeSpecies species, IBiomeConditions biome)
    {
        var families = Families;
        foreach (var system in species.Organelles)
        {
            families |= system.Definition.InternalName switch
            {
                "chromatophore" => ProteinFamilies.LightHarvesting,
                "rusticyanin" => ProteinFamilies.IronOxidation,
                "chemoSynthesizingProteins" => ProteinFamilies.SulfurOxidation,
                _ => ProteinFamilies.None,
            };

            if (system.Definition.Innovation == PhototrophicPathway.Pump && system.Upgrades?.Development >= 2)
                families |= ProteinFamilies.LightHarvesting;

            if (system.Definition.Innovation is PhototrophicPathway.Iron or PhototrophicPathway.Sulfur &&
                system.Upgrades?.Development is null or 0 or >= 2)
            {
                families |= ProteinFamilies.LightHarvesting;
            }
        }

        bool illuminated = biome.TryGetCompound(Compound.Sunlight, CompoundAmountType.Biome, out var light) &&
            light.Ambient >= MinimumLight;
        return new BiochemicalHistory(illuminated ? Math.Min(2, Sunlit + 1) : Sunlit,
            Sulfide || HasSupply(biome, Compound.Hydrogensulfide), Iron || HasSupply(biome, Compound.Iron), families);
    }

    public BiochemicalHistory ObserveResidents(MicrobeSpecies species, PatchMap map)
    {
        var result = this;
        foreach (var patch in map.Patches.Values)
        {
            if (patch.GetSpeciesSimulationPopulation(species) <= 0)
                continue;

            var local = Observe(species, patch.Biome);
            result = new BiochemicalHistory(Math.Max(result.Sunlit, local.Sunlit),
                result.Sulfide || local.Sulfide, result.Iron || local.Iron, result.Families | local.Families);
        }

        return result;
    }

    public bool CanDevelop(PhototrophicPathway pathway)
    {
        bool light = Sunlit >= 2 && Families.HasFlag(ProteinFamilies.LightHarvesting);
        return pathway switch
        {
            PhototrophicPathway.Pump => Sunlit >= 1,
            PhototrophicPathway.Sulfur => light && Sulfide && Families.HasFlag(ProteinFamilies.SulfurOxidation),
            PhototrophicPathway.Iron => light && Iron && Families.HasFlag(ProteinFamilies.IronOxidation),
            _ => false,
        };
    }

    private static bool HasSupply(IBiomeConditions biome, Compound compound)
    {
        if (biome.TryGetCompound(compound, CompoundAmountType.Biome, out var resource) &&
            resource.Density > 0 && resource.Amount > 0)
        {
            return true;
        }

        foreach (var chunk in biome.Chunks.Values)
        {
            if (chunk.Density > 0 && chunk.Compounds?.TryGetValue(compound, out var value) == true && value.Amount > 0)
                return true;
        }

        return false;
    }
}
