using System.Collections.Generic;
using SharedBase.Archive;
using Systems;

/// <summary>
///   Settles biological uptake before events. MarineChemistry handles losses after transport.
/// </summary>
public class HydrogenSulfideConsumptionEffect : IWorldEffect
{
    public const ushort SERIALIZATION_VERSION = 1;

    private readonly List<TweakedProcess> microbeProcesses = new();
    private readonly WorldEffectSupplyLimits microbeSupplyLimits = new();

    private readonly GameWorld targetWorld;

    public HydrogenSulfideConsumptionEffect(GameWorld targetWorld)
    {
        this.targetWorld = targetWorld;
    }

    public ushort CurrentArchiveVersion => SERIALIZATION_VERSION;

    public ArchiveObjectType ArchiveObjectType =>
        (ArchiveObjectType)ThriveArchiveObjectType.HydrogenSulfideConsumptionEffect;

    public bool CanBeReferencedInArchive => false;

    public static HydrogenSulfideConsumptionEffect ReadFromArchive(ISArchiveReader reader, ushort version,
        int referenceId)
    {
        if (version is > SERIALIZATION_VERSION or <= 0)
            throw new InvalidArchiveVersionException(version, SERIALIZATION_VERSION);

        return new HydrogenSulfideConsumptionEffect(reader.ReadObject<GameWorld>());
    }

    public void WriteToArchive(ISArchiveWriter writer)
    {
        writer.WriteObject(targetWorld);
    }

    public void OnRegisterToWorld()
    {
    }

    public void OnTimePassed(double elapsed, double totalTimePassed)
    {
        microbeProcesses.Clear();

        foreach (var key in targetWorld.Map.Patches.Keys)
        {
            var patch = targetWorld.Map.Patches[key];

            // Skip patches that don't need handling
            if (!patch.Biome.ChangeableCompounds.TryGetValue(Compound.Hydrogensulfide,
                    out BiomeCompoundProperties hydrogenSulfide) ||
                (hydrogenSulfide.Density <= 0 && targetWorld.ActiveResourceUse == null))
            {
                continue;
            }

            if (targetWorld.ActiveResourceUse is { } use)
            {
                hydrogenSulfide.Density = use.ApplyCloud(patch, Compound.Hydrogensulfide, hydrogenSulfide);
            }
            else
            {
                // Standalone time steps have no accepted allocation to settle.
                EstimateConsumption(patch, ref hydrogenSulfide);
            }

            var minimum =
                patch.BiomeTemplate.Conditions.GetCompound(Compound.Hydrogensulfide, CompoundAmountType.Biome);

            // The gradual geological supply replaces the old instantaneous floor in Auto-Evo.
            if (targetWorld.ActiveResourceUse == null &&
                hydrogenSulfide.Density < minimum.Density * Constants.MIN_HYDROGEN_SULFIDE_FRACTION)
            {
                hydrogenSulfide.Density = minimum.Density * Constants.MIN_HYDROGEN_SULFIDE_FRACTION;
            }

            patch.Biome.ModifyLongTermCondition(Compound.Hydrogensulfide, hydrogenSulfide);
        }
    }

    private void EstimateConsumption(Patch patch, ref BiomeCompoundProperties hydrogenSulfide)
    {
        // Reduce the amount if there are species consuming it
        foreach (var species in patch.SpeciesInPatch)
        {
            var balanceModifier = AmmoniaProductionEffect.GetSpeciesModifiersForEffect(species.Key,
                out var resolvedTolerances, out var specialization, microbeProcesses, microbeSupplyLimits,
                patch.Biome, targetWorld.WorldSettings);

            foreach (var process in microbeProcesses)
            {
                // Only handle relevant processes
                if (!IsProcessRelevant(process.Process))
                    continue;

                var effectiveSpeed =
                    ProcessSystem.CalculateEffectiveProcessSpeedForEffect(process, balanceModifier, patch.Biome,
                        resolvedTolerances.ProcessSpeedModifier, specialization, microbeSupplyLimits.Biome);

                if (effectiveSpeed <= 0)
                    continue;

                // Inputs take away compounds scaled by the speed and population of the species
                foreach (var input in process.Process.Inputs)
                {
                    if (input.Key.ID is Compound.Hydrogensulfide)
                    {
                        // Calculated as a double as the multipliers are really low to get this into a reasonable
                        // range
                        hydrogenSulfide.Density -= (float)(input.Value *
                            Constants.HYDROGEN_SULFIDE_ENVIRONMENT_EATING_MULTIPLIER * effectiveSpeed *
                            species.Value);
                    }
                }

                // For now there are no processes that produce hydrogen sulfide, but if some are added in the
                // future, then some kind of max is probably needed to be configured
            }
        }
    }

    private bool IsProcessRelevant(BioProcess process)
    {
        foreach (var input in process.Inputs)
        {
            if (input.Key.ID is Compound.Hydrogensulfide)
                return true;
        }

        return false;
    }
}
