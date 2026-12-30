namespace AutoEvo;

using System;

/// <summary>
///   Energy offered by one local food source during a population step. Stock is amount times
///   density in the biome, while Available is an energy budget. Light and prey have no mineral stock.
/// </summary>
internal readonly record struct ResourceSupply(Compound Compound, string? Chunk, float Available,
    double Stock, double MaxWithdrawal, Species? Prey = null, double Exposed = 0, double EnergyPerKill = 0,
    float PreyBiomass = 0, SelectionPressure? Organic = null)
{
    // Population energy units per unit of consumed structural biomass.
    public const double EnergyPerBiomass = Constants.AUTO_EVO_ENERGY_PER_PREY_BIOMASS;

    // Reserve a fraction of captured primary production. The retained energy alone supports cells.
    public const double ExudationFraction = 0.10;

    // One shared, mobile fraction of opening Fe(II). The yield is a game energy conversion,
    // independent of the stage's instantaneous chemical rates.
    public const double MobileFraction = 0.18;
    public const double MineralWithdrawal = 0.12;
    public const double LightEnergyPerIron = 1000;

    // Convert glucose-to-ATP flux into a population step's energy budget for free clouds.
    public const float EnergyPerCatabolicCapacity = 4;

    public const double HuntingHalfSaturation = 312.5;

    public bool FixesCarbon => Compound is Compound.Hydrogensulfide or Compound.Sunlight or Compound.Temperature
        or Compound.Hydrogen;
    public double Retained => FixesCarbon ? 1 - ExudationFraction : 1;

    public double ExposedBiomass => Exposed * (double)PreyBiomass;

    public bool IsPrey => Prey != null;

    // The clade model prices organic stock after allocation to individual consumers.
    public bool HasSupply => Organic == null ? Available > 0 : MaxWithdrawal > 0;

    private double HalfSaturation => Compound == Compound.Glucose ? 1000 : 800;

    public static ResourceSupply FromPrey(Species prey, double opening, double yieldPerBiomass = EnergyPerBiomass)
    {
        // Clade competition has already restricted this opening to cells supported before hunting.
        // The full stock can be depleted. Energy yield only prices the actual catch.
        double exposed = Math.Max(0, opening);

        // Registration can mutate the parent in place before the lab writes its observations.
        float biomass = PredationEffectivenessPressure.Biomass(prey);
        if (!float.IsFinite(biomass) || biomass <= 0)
            biomass = 0;

        double energy = biomass * yieldPerBiomass;
        return new ResourceSupply(Compound.Invalid, null, (float)(exposed * energy), 0, 0, prey, exposed, energy,
            biomass);
    }

    public static ResourceSupply Read(SelectionPressure pressure, Patch patch, SimulationCache cache)
    {
        if (pressure is PredationEffectivenessPressure target)
        {
            // Admission estimate only. During competition use the actual post-split census.
            var prey = cache.ResolveSpecies(target.Prey);
            return FromPrey(prey, cache.GetSpeciesPopulation(patch, prey));
        }

        float gross = pressure.GetEnergy(patch, cache);
        if (!float.IsFinite(gross) || gross <= 0)
            return default;

        if (pressure is DissolvedOrganicPressure organic)
        {
            double opening = patch.CurrentSnapshot.OrganicMatter.Dissolved;
            return new ResourceSupply(Compound.Invalid, null, gross, opening,
                opening * DissolvedOrganicPressure.AccessibleFraction, Organic: organic);
        }

        if (pressure is ParticulateOrganicPressure particles)
        {
            double opening = patch.CurrentSnapshot.OrganicMatter.Particulate;
            return new ResourceSupply(Compound.Invalid, null, gross, opening,
                opening * ParticulateOrganicPressure.HydrolysableFraction, Organic: particles);
        }

        if (pressure is CompoundCloudPressure cloud)
        {
            var compound = cloud.GetUsedCompoundType();
            if (!patch.Biome.ChangeableCompounds.TryGetValue(compound, out var value) ||
                value.Density <= 0 || value.Amount <= 0)
            {
                return default;
            }

            double stock = (double)value.Density * value.Amount;
            bool glucose = compound == Compound.Glucose;

            // Preserve the difficulty setting as the maximum draw at full utilisation.
            double draw = glucose ? Math.Clamp(1 - cache.WorldSettings.GlucoseDecay, 0, 1) : MobileFraction;
            return FromCompound(compound, null, gross * (glucose ? 0.65f : 0.30f), stock, stock * draw);
        }

        if (pressure is ChunkCompoundPressure chunk)
        {
            var compound = chunk.GetUsedCompoundType();
            if (compound == Compound.Radiation)
                return new ResourceSupply(compound, null, gross, 0, 0);

            var value = patch.Biome.Chunks[chunk.ChunkType];
            double stock = (double)value.Density * value.Compounds![compound].Amount;

            // Gross energy already accounts for the exposed surface of a chunk.
            return FromCompound(compound, chunk.ChunkType, gross * 0.55f, stock, stock * MineralWithdrawal);
        }

        if (pressure is EnvironmentalCompoundPressure ambient)
        {
            var compound = ambient.GetUsedCompoundType();
            if (compound == Compound.Hydrogen)
            {
                double dissolved = HydrogenCycle.Stock(patch);
                return FromCompound(compound, null, gross, dissolved, dissolved * MobileFraction);
            }

            float flux = compound == Compound.Sunlight ? gross * 1.2f : gross;
            return FromCompound(compound, null, flux, 0, 0);
        }

        // Special cases such as endosymbiosis keep their existing host-based budget.
        return new ResourceSupply(Compound.Invalid, null, gross, 0, 0);
    }

    /// <summary>
    ///   Relative capture at a contested cloud. Compare the uptake response to a reference cell
    ///   at the same supply. Transport investment matters most in dilute water and approaches
    ///   parity at saturation. Uptake still limits the amount that can actually be processed.
    /// </summary>
    public double CaptureFactor(Species species, SimulationCache cache, double pool)
    {
        if (Chunk != null || Compound is not (Compound.Glucose or Compound.Hydrogensulfide) ||
            species is not MicrobeSpecies { IsBacteria: true } cell)
        {
            return 1;
        }

        float uptake = cache.GetPhysiology(cell).UptakeFactor;
        return uptake > 0 ? (pool + HalfSaturation) / (pool + HalfSaturation / uptake) : 0;
    }

    public double ExudedBiomass(double awarded)
    {
        // Use the final net award, never unused production potential or a rejected founder.
        return FixesCarbon ? awarded * ExudationFraction / (Retained * EnergyPerBiomass) : 0;
    }

    public double Withdrawal(double energy)
    {
        return Available > 0 && energy > 0 ? MaxWithdrawal * Math.Min(1, energy / Available) : 0;
    }

    public bool RunoffOnly(Species species, Patch patch, SimulationCache cache)
    {
        return Chunk != null &&
            !ChunkCompoundPressure.GetEngulfingCapability(species, patch.Biome.Chunks[Chunk], cache, out _);
    }

    public float AccessibleEnergy(Species species, Patch patch, SimulationCache cache)
    {
        if (Prey != null)
            return PredationEffectivenessPressure.PreyEnergy(Prey, Exposed);

        if (Compound == Compound.Sunlight)
        {
            cache.GetCompoundGeneratedFrom(SimulationParameters.GetCompound(Compound.Sunlight),
                SimulationParameters.GetCompound(Compound.Glucose), species, patch.Biome, out double fraction);
            if (fraction >= 1)
            {
                return (float)Math.Min(Available,
                    MarineChemistry.Stock(patch, Compound.Iron) * MobileFraction * LightEnergyPerIron);
            }
        }

        return RunoffOnly(species, patch, cache) ? Available * Constants.AUTO_EVO_CHUNK_LEAK_MULTIPLIER : Available;
    }

    /// <summary>
    ///   Opening rate of biomass handled by one hunter. Share effort across edible prey before converting any
    ///   catch to energy. The linear curve is the previous calibration, in biomass units.
    /// </summary>
    public double HuntingLimit(double size, double pool, float attack, bool linear)
    {
        size = Math.Max(0.1, size);
        double handling = linear ? size / 0.32 : 4.5 * Math.Pow(size, 2.0 / 3);
        return handling * (attack / (attack + 0.5)) * ExposedBiomass / (pool + HuntingHalfSaturation);
    }

    /// <summary>
    ///   Maximum useful energy per individual. Competition partitions energy within this limit.
    ///   Several chunk sizes and dissolved sources of the same chemical share a processing budget.
    /// </summary>
    public double Uptake(Species species, Patch patch, SimulationCache cache, double pool)
    {
        return Uptake(species, patch, cache, pool, out _);
    }

    public double Uptake(Species species, Patch patch, SimulationCache cache, double pool, out double ironFraction)
    {
        ironFraction = 0;
        if (Available <= 0)
            return 0;

        if (Organic != null)
            return cache.GetPressureScore(Organic, patch, species);

        if (Compound == Compound.Invalid)
            return Available;

        var input = SimulationParameters.GetCompound(Compound);
        var glucose = SimulationParameters.GetCompound(Compound.Glucose);
        var atp = SimulationParameters.GetCompound(Compound.ATP);
        double output = cache.GetCompoundGeneratedFrom(input, FixesCarbon ? glucose : atp, species, patch.Biome,
            out ironFraction);
        if (FixesCarbon)
        {
            output *= cache.GetCompoundConversionScoreForSpecies(glucose, atp, species, patch.Biome);
            output = Math.Min(output, cache.GetCompoundGeneratedFrom(glucose, atp, species, patch.Biome));
        }

        double throughput = EnergyPerCatabolicCapacity * output;
        if (Compound is Compound.Sunlight or Compound.Temperature or Compound.Radiation or Compound.Hydrogen)
        {
            // The process speed already includes the local environmental response.
            return throughput * Retained;
        }

        double transport;
        double halfSaturation = HalfSaturation;
        if (species is MicrobeSpecies { IsBacteria: true } cell)
        {
            var area = cell.Morphology.SurfaceArea / default(MorphologySettings).SurfaceArea;

            // Transporters improve capture at low concentration even when enzymes limit peak output.
            // The same proteins displace metabolic machinery, which lowers that peak.
            float uptake = cache.GetPhysiology(cell).UptakeFactor;
            halfSaturation /= uptake;
            transport = 14 * area * cell.MembraneType.ResourceAbsorptionFactor * uptake;

            // Contacts hide membrane from the water. Rosettes have more neighbours than chains.
            double contacts = 1 - 1.0 / cell.ColonySize;
            transport *= 1 - contacts * (cell.CompactColony ? 0.22 : 0.10);
        }
        else
        {
            transport = 14 * Math.Pow(cache.GetBaseHexSizeForSpecies(species), 2.0 / 3);
        }

        // A saturating response to the combined accessible supply, partitioned by source.
        return Math.Min(transport, throughput) * Available / (pool + halfSaturation);
    }

    private static ResourceSupply FromCompound(Compound compound, string? chunk, float gross, double stock,
        double withdrawal)
    {
        var source = new ResourceSupply(compound, chunk, gross, stock, withdrawal);
        return source with { Available = (float)(gross * source.Retained) };
    }
}
