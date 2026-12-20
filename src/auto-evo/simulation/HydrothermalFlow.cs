namespace AutoEvo;

using System;
using System.Collections.Generic;

/// <summary>
///   A hot discharge and a connected cold reservoir support both thermal cycling and a buoyant plume.
///   Geological supply is renewed each interval. The plume can only move existing organic matter.
/// </summary>
internal static class HydrothermalFlow
{
    public const float MinimumTemperature = 60;

    public static float Activity(WorldGenerationSettings.GeologicalActivityEnum activity)
    {
        return activity switch
        {
            WorldGenerationSettings.GeologicalActivityEnum.Dormant => 0.8f,
            WorldGenerationSettings.GeologicalActivityEnum.Active => 1.2f,
            _ => 1,
        };
    }

    /// <summary>
    ///   Usable share of a finite heat flux. The temperature ratio is an upper bound on work,
    ///   not an enzyme rate or a claim of measured thermosynthetic efficiency.
    /// </summary>
    public static float Potential(Patch patch)
    {
        float contrast = Contrast(patch, out float hot);
        return contrast > 0 ? Math.Min(100, contrast) * contrast / (hot + 273.15f) : 0;
    }

    public static Dictionary<int, OrganicReservoir.Plume> Plumes(GameWorld world)
    {
        var plumes = new Dictionary<int, OrganicReservoir.Plume>();
        float activity = Activity(world.WorldSettings.GeologicalActivity);
        foreach (var vent in world.Map.Patches.Values)
        {
            if (vent.BiomeType != BiomeType.Vents)
                continue;

            // A vent is a side habitat of the bed. Its plume enters the immediately overlying
            // water layer, without adding a migration edge or relaying a transfer via the bed.
            var target = OverlyingWater(vent);
            if (target == null)
                continue;

            double lift = 0.35 * activity * Math.Min(1, Contrast(vent, out _) / 100);
            if (lift > 0)
                plumes.Add(vent.ID, new OrganicReservoir.Plume(target.ID, lift));
        }

        return plumes;
    }

    private static float Contrast(Patch patch, out float hot)
    {
        hot = 0;
        if (!patch.Biome.TryGetCompound(Compound.Temperature, CompoundAmountType.Biome, out var source) ||
            source.Ambient <= MinimumTemperature)
        {
            return 0;
        }

        hot = source.Ambient;
        float cold = hot;
        foreach (var neighbour in patch.Adjacent)
        {
            if (neighbour.Biome.TryGetCompound(Compound.Temperature, CompoundAmountType.Biome, out var water))
                cold = Math.Min(cold, water.Ambient);
        }

        return hot - cold;
    }

    private static Patch? OverlyingWater(Patch vent)
    {
        Patch? target = null;
        foreach (var bed in vent.Adjacent)
        {
            if (bed.BiomeType != BiomeType.Seafloor || bed.Region != vent.Region)
                continue;

            foreach (var water in bed.Adjacent)
            {
                if (!water.IsOceanicPatch() || water.BiomeType == BiomeType.Seafloor || water.Region != bed.Region ||
                    water.Depth[0] < 0 || water.Depth[1] <= water.Depth[0] || water.Depth[1] != bed.Depth[0])
                {
                    continue;
                }

                if (target == null || water.ID < target.ID)
                    target = water;
            }
        }

        return target;
    }
}
