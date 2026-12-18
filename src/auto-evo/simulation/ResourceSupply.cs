namespace AutoEvo;

using System;

/// <summary>
///   Energy offered by one local food source during a population step. Stock is amount times
///   density in the biome, while Available is an energy budget. Light and prey have no mineral stock.
/// </summary>
internal readonly record struct ResourceSupply(Compound Compound, string? Chunk, float Available,
    double Stock, double MaxWithdrawal, Species? Prey = null, long Exposed = 0, double EnergyPerKill = 0,
    float PreyBiomass = 0)
{
    public bool IsPrey => Prey != null;

    public static ResourceSupply FromPrey(Species prey, long opening)
    {
        // At most a quarter of the local census is exposed in one step. Keep the old maximum
        // energy per unit of standing biomass (80% of the gross predation niche estimate).
        long exposed = Math.Max(0, opening) / 4;

        // Registration can mutate the parent in place before the lab writes its observations.
        float biomass = PredationEffectivenessPressure.Biomass(prey);
        if (!float.IsFinite(biomass) || biomass <= 0)
            biomass = 0;

        double energy = biomass * Constants.AUTO_EVO_PREDATION_ENERGY_MULTIPLIER * 3.2;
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
            double draw = glucose ? Math.Clamp(1 - cache.WorldSettings.GlucoseDecay, 0, 1) : 0.18;
            return new ResourceSupply(compound, null, gross * (glucose ? 0.65f : 0.30f), stock, stock * draw);
        }

        if (pressure is ChunkCompoundPressure chunk)
        {
            var compound = chunk.GetUsedCompoundType();
            if (compound == Compound.Radiation)
                return new ResourceSupply(compound, null, gross, 0, 0);

            var value = patch.Biome.Chunks[chunk.ChunkType];
            double stock = (double)value.Density * value.Compounds![compound].Amount;

            // Gross energy already accounts for the exposed surface of a chunk.
            return new ResourceSupply(compound, chunk.ChunkType, gross * 0.55f, stock, stock * 0.12);
        }

        if (pressure is EnvironmentalCompoundPressure ambient)
        {
            var compound = ambient.GetUsedCompoundType();
            float flux = compound == Compound.Sunlight ? gross * 1.2f : gross;
            return new ResourceSupply(compound, null, flux, 0, 0);
        }

        // Special cases such as endosymbiosis keep their existing host-based budget.
        return new ResourceSupply(Compound.Invalid, null, gross, 0, 0);
    }

    /// <summary>
    ///   Maximum useful energy per individual. Competition partitions energy within this limit.
    ///   Several chunk sizes and dissolved sources of the same chemical share a processing budget.
    /// </summary>
    public double Uptake(Species species, Patch patch, SimulationCache cache, double pool, float attack)
    {
        if (Available <= 0)
            return 0;

        if (IsPrey)
        {
            // Handling time is shared between potential prey. Capture already includes cell size,
            // colony defences, digestive compatibility, weapons and pursuit.
            // One energy unit per predator size unit gives small hunting cohorts a finite intake.
            double handling = Math.Max(0.1f, cache.GetBaseHexSizeForSpecies(species));
            return handling * (attack / (attack + 0.5)) * Available / (pool + 100);
        }

        if (Compound == Compound.Invalid)
            return Available;

        var input = SimulationParameters.GetCompound(Compound);
        var glucose = SimulationParameters.GetCompound(Compound.Glucose);
        var atp = SimulationParameters.GetCompound(Compound.ATP);
        bool fixesCarbon = Compound is Compound.Hydrogensulfide or Compound.Sunlight or Compound.Temperature;
        double output = cache.GetCompoundGeneratedFrom(input, fixesCarbon ? glucose : atp, species, patch.Biome);
        if (fixesCarbon)
        {
            output *= cache.GetCompoundConversionScoreForSpecies(glucose, atp, species);
            output = Math.Min(output, cache.GetCompoundGeneratedFrom(glucose, atp, species, patch.Biome));
        }

        // Four units of metabolic throughput per generation in the population model's energy units.
        double throughput = 4 * output;
        if (Compound is Compound.Sunlight or Compound.Temperature or Compound.Radiation)
        {
            // The environmental process speed already includes irradiance or temperature.
            return throughput;
        }

        double transport;
        double halfSaturation = Compound == Compound.Glucose ? 1000 : 800;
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
}
