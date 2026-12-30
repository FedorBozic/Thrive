namespace AutoEvo;

using System.Collections.Generic;

/// <summary>
///   Opening resources for one patch, shared by resident budgets, hypothetical designs and all
///   allocation passes. Solved water fluxes live on the community. Prey exposure and host budgets
///   are refreshed for the current residents, never frozen at the opening census.
/// </summary>
internal sealed class PatchResources
{
    public readonly List<Source> Sources = new();
    public readonly HashSet<Compound> Available = new();

    private readonly AutoEvoGlobalCache global;
    private readonly Patch patch;
    private readonly List<PredationEffectivenessPressure> prey = new();

    public PatchResources(Patch patch, SimulationCache cache, AutoEvoGlobalCache global, bool migration = false,
        MarineChemistry.Distribution? distribution = null, HabitatResources? sample = null,
        Dictionary<Species, double>? neighbours = null, double secondsPerDay = 60)
    {
        this.patch = patch;
        this.global = global;
        neighbours ??= patch.SpeciesInPatch;
        Water = NutrientField.Read(patch, distribution, sample);
        ForagingPressure = NutrientField.ApplyResidents(Water, patch.Biome, neighbours, cache, secondsPerDay);
        Daylight = LocalMetabolism.Daylight(cache.WorldSettings);
        var biome = patch.Biome;
        if (biome.TryGetCompound(Compound.Glucose, CompoundAmountType.Biome, out var glucose) &&
            glucose.Amount > 0 && glucose.Density > 0)
        {
            Add(global.GlucoseCloudPressure);
        }

        if (!global.DisableOrganicUptake)
        {
            var organic = patch.CurrentSnapshot.OrganicMatter;
            AddOrganic(global.OrganicPressure, organic.Dissolved, DissolvedOrganicPressure.AccessibleFraction);
            if (!global.DisableHydrolysis)
            {
                AddOrganic(global.ParticlePressure, organic.Particulate,
                    ParticulateOrganicPressure.HydrolysableFraction);
            }
        }

        // Respiratory iron needs an oxidant. Light-driven iron uptake uses the separate water budget.
        if (biome.TryGetCompound(Compound.Oxygen, CompoundAmountType.Biome, out var oxygen) && oxygen.Ambient > 0)
        {
            AddChunk(global.SmallIronChunkPressure);
            AddChunk(global.BigIronChunkPressure);
            if (MarineChemistry.Stock(patch, Compound.Iron) > 0)
                Add(global.IronCloudPressure);
        }

        if (MarineChemistry.Stock(patch, Compound.Hydrogensulfide) > 0)
            Add(global.HydrogenSulfideCloudPressure);

        AddChunk(global.SmallSulfurChunkPressure);
        AddChunk(global.MediumSulfurChunkPressure);
        AddChunk(global.LargeSulfurChunkPressure);
        if (HydrogenCycle.Stock(patch) > 0)
            Add(global.HydrogenPressure);

        AddChunk(global.RadioactiveChunkPressure);
        if (biome.TryGetCompound(Compound.Sunlight, CompoundAmountType.Biome, out var light) && light.Ambient > 0)
            Add(global.SunlightCompoundPressure);

        if (global.HasTemperature && !global.DisableThermosynthesis &&
            global.TemperatureCompoundPressure.GetEnergy(patch) > 0)
        {
            Add(global.TemperatureCompoundPressure);
        }

        // Preserve source numbers in lab histories. Empty basal supply used to occupy slot zero.
        ReportOffset = Sources.Count == 0 ? 1 : 0;
        var targets = new List<Species>();
        foreach (var original in patch.SpeciesInPatch.Keys)
        {
            var target = cache.ResolveSpecies(original);
            if (target is not MicrobeSpecies and not MulticellularSpecies)
                continue;

            targets.Add(target);

            // The player can cancel the relationship while an editor prediction runs.
            if (target.PlayerSpecies && target.Endosymbiosis.StartedEndosymbiosis is { } symbiosis)
                Add(new EndosymbiosisPressure(symbiosis.Species, target, 1.0f));
        }

        // A proposed migrant can hunt a sole resident. Never count another proposed arrival as food.
        if (targets.Count > 1 || migration)
        {
            foreach (var target in targets)
                Add(new PredationEffectivenessPressure(target));
        }

        void AddChunk(ChunkCompoundPressure chunk)
        {
            if (biome.Chunks.TryGetValue(chunk.ChunkType, out var data) && data.Density > 0)
                Add(chunk);
        }

        // Compete for biomass. There is no energy price until we know which cells process it.
        void AddOrganic(SelectionPressure pressure, double stock, double fraction)
        {
            if (stock > 0)
            {
                Sources.Add(new Source(pressure, new ResourceSupply(Compound.Invalid, null, 0, stock,
                    stock * fraction, Organic: pressure)));
            }
        }

        void Add(SelectionPressure pressure)
        {
            var supply = ResourceSupply.Read(pressure, patch, cache);
            Sources.Add(new Source(pressure, supply));
            if (pressure is PredationEffectivenessPressure target)
            {
                prey.Add(target);
            }
            else if (supply.Available > 0 && supply.Compound != Compound.Invalid && supply.Chunk == null)
            {
                Available.Add(supply.Compound);
            }
        }
    }

    public int ReportOffset { get; }
    public bool OrganicUptake => !global.DisableOrganicUptake;
    public bool Hydrolysis => !global.DisableHydrolysis;
    public PreyNutrient.Recovery PreyRecovery => global.PreyRecovery;
    public bool LegacyInjectorRecovery => global.LegacyInjectorRecovery;
    public bool MetabolicInjector => global.MetabolicInjector;

    public ForagingEstimate.Pressure ForagingPressure { get; }
    public Dictionary<Compound, NutrientField> Water { get; }
    public double[] Daylight { get; }

    // The opening list has no entry for a new founder or hypothetical arrival.
    public SelectionPressure PressureAt(int index, ResourceSupply supply)
    {
        return index < Sources.Count ? Sources[index].Pressure : new PredationEffectivenessPressure(supply.Prey!);
    }

    public bool CanHuntPrey(Species design, SimulationCache cache)
    {
        foreach (var target in prey)
        {
            if (PredationEffectivenessPressure.ScoreAgainst(design, target.Prey, patch, cache, true) > 0)
                return true;
        }

        return false;
    }

    // The clade model uses reproductive fitness for every claim. The old foraging scores
    // matter only as feasibility checks, except for attack strength in the handling limit.
    public bool CanConsume(CladeBudget budget, SelectionPressure food, ResourceSupply supply,
        SimulationCache cache, Dictionary<Species, CladeBudget> clades, out float attack)
    {
        attack = 0;
        var species = budget.Design;
        budget.CanForage ??= Pass(global.MetabolicStabilityPressure) &&
            Positive(GeneralAvoidPredationSelectionPressure.ForagingFactor(species, patch, cache)) &&
            Pass(global.EnergyConsumptionPressure) && Pass(global.EnvironmentalTolerancesPressure);
        if (!budget.CanForage.Value)
            return false;

        if (supply.Prey is { } prey)
        {
            budget.CanHunt ??= Pass(global.PredatorRoot) && Pass(global.MinorGlucoseConversionEfficiencyPressure);
            if (!budget.CanHunt.Value)
                return false;

            if (species.ID == prey.ID)
                return false;

            attack = cache.GetPredationScore(species, prey, patch.Biome, true,
                (budget.MotorPower, clades[prey].MotorPower));
            return Positive(attack);
        }

        if (food is EndosymbiosisPressure)
            return Pass(food);

        if (!Pass(global.PhosphatePressure) || !Pass(global.AmmoniaPressure))
            return false;

        if (supply.Organic != null)
            return budget.OrganicLimit(supply) > 0;

        return supply.Compound switch
        {
            Compound.Glucose => Pass(global.GlucoseConversionEfficiencyPressure) && Pass(food),
            Compound.Iron => Pass(global.IronConversionEfficiencyPressure) && Pass(food),
            Compound.Hydrogensulfide => Pass(global.HydrogenSulfideConversionEfficiencyPressure) &&
                Pass(global.MinorGlucoseConversionEfficiencyPressure) && Pass(global.MaintainGlucose) && Pass(food),
            _ => Pass(food),
        };

        bool Pass(SelectionPressure pressure) => Positive(cache.GetPressureScore(pressure, patch, species));

        static bool Positive(float score) => score > 0 && float.IsFinite(score);
    }

    public readonly record struct Source(SelectionPressure Pressure, ResourceSupply Supply);
}
