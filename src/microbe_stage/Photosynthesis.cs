using System;
using System.Collections.Generic;
using Godot;
using Systems;

/// <summary>
///   A three-band light budget in red, green, blue order. Sunlight already tracks intensity,
///   so the spectrum describes only the relative number of photons available in each band.
/// </summary>
public static class Photosynthesis
{
    public enum Pigment
    {
        None,
        Green,
        Red,
        Purple,
    }

    public static Vector3 Spectrum(IBiomeConditions biome)
    {
        return SimulationParameters.Instance.ProcessModifiers.Environment.Pigments.Spectrum(biome);
    }

    // A saturating antenna response normalised at full daylight. This changes per-cell
    // kinetics only. It cannot increase the patch photon budget or supply light in the dark.
    public static float EffectiveLight(BioProcess process, float light)
    {
        return SimulationParameters.Instance.ProcessModifiers.Environment.EffectiveLight(process, light);
    }

    // Light-driven proton pumps can support active transport. The uptake cost and the
    // finite pool of organic carbon still apply. Pumping alone cannot fix carbon.
    public static double PumpTransport(double activity)
    {
        return SimulationParameters.Instance.ProcessModifiers.Environment.PumpTransport(activity);
    }

    public static float Efficiency(Pigment pigment, IBiomeConditions biome)
    {
        return pigment == Pigment.None ? 1 :
            SimulationParameters.Instance.ProcessModifiers.Environment.Pigments.Efficiency(pigment, biome);
    }

    public static float Efficiency(Pigment pigment, Vector3 spectrum)
    {
        return pigment == Pigment.None ? 1 :
            SimulationParameters.Instance.ProcessModifiers.Environment.Pigments.Efficiency(pigment, spectrum);
    }

    public static void ApplyPigment(ShaderMaterial material, OrganelleDefinition definition,
        IReadOnlyOrganelleUpgrades? upgrades)
    {
        if (definition.Innovation == PhototrophicPathway.None &&
            !definition.AvailableUpgrades.ContainsKey("pigmentRed"))
        {
            return;
        }

        var processes = upgrades == null ? null : definition.GetUpgradeProcesses(upgrades);
        foreach (var process in processes ?? definition.RunnableProcesses)
        {
            var pigment = process.Process.Pigment;
            if (pigment == Pigment.None)
                continue;

            // Zero restores the original green artwork when a preview model is reused.
            var colour = pigment == Pigment.Green ? Vector3.Zero : Vector3.One - Absorption(pigment);

            // Emphasise the dominant reflected bands to preserve hue under ambient lighting.
            material.SetShaderParameter("pigmentReflection", colour * colour);
            return;
        }
    }

    /// <summary>
    ///   Average reflected light over photosynthetic hexes. W is their fraction of the whole cell.
    ///   Use the same area weighting as plankton blooms, independent of current light or process speed.
    /// </summary>
    internal static Vector4 CellPigment(IReadOnlyList<IReadOnlyPositionedOrganelle> organelles)
    {
        float area = 0;
        float pigmentedArea = 0;
        var reflected = Vector3.Zero;
        for (int i = 0; i < organelles.Count; ++i)
        {
            var organelle = organelles[i];

            // Temporary copies during reproduction should not change the parent's colour.
            if (organelle is PlacedOrganelle { IsDuplicate: true })
                continue;

            float size = organelle.Definition.HexCount * BacterialExpression.Output(organelle.Upgrades) *
                OrganelleDevelopment.Investment(organelle.Upgrades);
            area += size;
            var pigment = GetPigment(organelle);
            if (pigment == Pigment.None)
                continue;

            reflected += (Vector3.One - Absorption(pigment)) * size;
            pigmentedArea += size;
        }

        if (pigmentedArea == 0)
            return default;

        var colour = reflected / pigmentedArea;
        return new Vector4(colour.X, colour.Y, colour.Z, pigmentedArea / area);
    }

    /// <summary>
    ///   Estimate suspended pigment from the patch population when applying the background.
    ///   RGB is the average reflected light, W is the optical density of the bloom.
    /// </summary>
    internal static Vector4 CalculateBloom(Patch patch)
    {
        // Use daylight availability so the plankton stays in the water overnight.
        if (!patch.Biome.TryGetCompound(Compound.Sunlight, CompoundAmountType.Biome, out var light) ||
            light.Ambient <= 0)
        {
            return default;
        }

        float biomass = 0;
        var reflected = Vector3.Zero;
        foreach (var (species, population) in patch.SpeciesInPatch)
        {
            if (population <= 0)
                continue;

            if (species is MicrobeSpecies microbe)
            {
                AddCell(microbe, (float)population);
            }
            else if (species is MulticellularSpecies multicellular)
            {
                foreach (var cell in multicellular.GameplayCells)
                {
                    if (!cell.IsCavity)
                        AddCell(cell, (float)population);
                }
            }
        }

        if (biomass == 0)
            return default;

        // Population-weighted photosynthetic hexes needed for half density. Small, enclosed
        // pools retain much more suspended material than open water at the same population.
        float dilution = patch.BiomeType switch
        {
            BiomeType.Tidepool => 650,
            BiomeType.Estuary => 2200,
            BiomeType.Coastal => 3500,
            _ => 6500,
        };

        float density = biomass / (biomass + dilution) * MathF.Sqrt(Math.Min(light.Ambient, 1));
        var colour = reflected / biomass;
        return new Vector4(colour.X, colour.Y, colour.Z, density);

        void AddCell(IReadOnlyCellDefinition cell, float population)
        {
            foreach (var organelle in cell.Organelles)
            {
                var pigment = GetPigment(organelle);
                if (pigment == Pigment.None)
                    continue;

                float area = population * organelle.Definition.HexCount *
                    BacterialExpression.Output(organelle.Upgrades) *
                    OrganelleDevelopment.Investment(organelle.Upgrades);
                reflected += (Vector3.One - Absorption(pigment)) * area;
                biomass += area;
            }
        }
    }

    private static Pigment GetPigment(IReadOnlyPositionedOrganelle organelle)
    {
        foreach (var process in ProcessSystem.GetOrganelleProcesses(organelle))
        {
            if (process.Process.Pigment != Pigment.None)
                return process.Process.Pigment;
        }

        return Pigment.None;
    }

    private static Vector3 Absorption(Pigment pigment)
    {
        return SimulationParameters.Instance.ProcessModifiers.Environment.Pigments.Absorption(pigment);
    }
}
