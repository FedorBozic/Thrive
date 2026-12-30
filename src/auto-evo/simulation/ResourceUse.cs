namespace AutoEvo;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

/// <summary>
///   Physical withdrawals owed by one finished Auto-Evo run. Only world time advancement commits
///   them. This keeps concurrent predictions and mutation trials isolated from the live biome.
/// </summary>
internal sealed class ResourceUse
{
    private readonly Dictionary<(int Patch, Compound Compound, string? Chunk), double> requests = new();
    private readonly Dictionary<int, OrganicReservoir.Stock> releases = new();
    private readonly Dictionary<int, (double Deaths, double Mass)> playerShortfalls = new();
    private readonly Dictionary<int, double> photoOxidation = new();
    private readonly Dictionary<int, double> oxidisedIron = new();
    private readonly Dictionary<int, double> organicConsumption = new();
    private readonly Dictionary<int, OrganicReservoir.Processing> processing = new();
    private readonly Dictionary<int, double> primarySupport = new();
    private bool applied;
    private bool resolved;

    public List<HydrogenCycle.Balance>? HydrogenBalances { get; private set; }

    public List<MarineChemistry.Balance>? MineralBalances { get; private set; }

    // Breakdown of the one accepted water budget. Only the original patch requests are committed.
    public Dictionary<int, HabitatResources[]> Habitats { get; } = new();

    // Keep references until the run is applied and founders have permanent IDs.
    public List<(int Patch, Species Species, string? Habitat, double Density)> LocalDensities { get; } = new();
    public List<(int Patch, Species Species, string? Habitat)> AmmoniaLimited { get; } = new();

    public List<Change>? Changes { get; private set; }

    public OrganicReservoir.Balance[]? OrganicBalances { get; private set; }
    public double ReservoirMilliseconds { get; private set; }
    public double HabitatMilliseconds { get; private set; }
    public int HabitatIterations { get; private set; }
    public HabitatBalance Habitat { get; } = new();
    public IronCycle.Balance[]? IronBalances { get; private set; }

    // The laboratory can isolate the thermal budget with normal diffusion but no plume export.
    internal bool DisablePlumes { get; set; }
    internal bool CladeFlux { get; set; }

    // The older glucose fade experiments have their own intervention before selection.
    internal bool UseLegacyGlucoseDecay { get; set; }

    /// <summary>
    ///   Resolve renewable support before succession, player adjustments and migration. Predictions
    ///   use the same calculation. Only advancing world time publishes the assessment and spends stocks.
    /// </summary>
    public void ResolveDensities(GameWorld world, RunResults results)
    {
        if (CladeFlux)
        {
            resolved = true;
            return;
        }

        long start = Stopwatch.GetTimestamp();
        var plumes = DisablePlumes ? null : HydrothermalFlow.Plumes(world);
        HabitatIterations = Habitat.Calculate(world, OrganicReservoir.Describe(world.Map), plumes, false);
        HabitatMilliseconds = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        resolved = true;
        if (HabitatIterations > 0)
            results.ResolveDensities(Habitat);
    }

    public void RecordFluxSolve(int iterations, double milliseconds)
    {
        HabitatIterations = iterations;
        HabitatMilliseconds = milliseconds;
    }

    public void RecordPrimarySupport(int patch, double density)
    {
        primarySupport[patch] = density;
    }

    public void RecordRelease(int patch, OrganicMatterFlux flux, bool player = false)
    {
        releases[patch] = releases.GetValueOrDefault(patch) +
            new OrganicReservoir.Stock(flux.Dissolved, flux.Particulate);
        if (player && flux.ShortfallDeaths > 0)
            playerShortfalls[patch] = (flux.ShortfallDeaths, flux.UnitMass);
    }

    // Selection books deaths before the player difficulty adjustment. Return only the
    // protected shortfall to living cells. Splits, catches, turnover and leakage stand.
    public (double Saved, double Dissolved, double Particulate) ProtectPlayer(int patch, double decline,
        double strength)
    {
        if (decline <= 0 || !playerShortfalls.Remove(patch, out var shortfall))
            return default;

        double saved = Math.Min(decline, shortfall.Deaths) * (1 - strength);
        double mass = saved * shortfall.Mass;
        double dissolved = mass * OrganicMatterFlux.Reference.Soluble;
        double particulate = mass - dissolved;
        var release = releases[patch];
        releases[patch] = new OrganicReservoir.Stock(Math.Max(0, release.Dissolved - dissolved),
            Math.Max(0, release.Particulate - particulate));
        return (saved, dissolved, particulate);
    }

    // Daily molecular budgets already include exudation and use the resolved reaction's yield.
    // Preserve the existing live water units and the separate photo-oxidation ledger.
    public void RecordDonor(Patch patch, Compound donor, double picomoles, bool photosynthetic)
    {
        double units = donor == Compound.Hydrogen ? picomoles : picomoles / MarineChemistry.MicromolarPerUnit;
        var key = (patch.ID, donor, (string?)null);
        requests[key] = requests.GetValueOrDefault(key) + units;
        if (photosynthetic && donor == Compound.Iron)
            photoOxidation[patch.ID] = photoOxidation.GetValueOrDefault(patch.ID) + units;
    }

    public void Record(Patch patch, ResourceSupply supply, double energy, double ironEnergy = 0)
    {
        if (ironEnergy > 0)
        {
            double oxidized = ironEnergy / ResourceSupply.LightEnergyPerIron;
            photoOxidation[patch.ID] = photoOxidation.GetValueOrDefault(patch.ID) + oxidized;
            var donor = (patch.ID, Compound.Iron, (string?)null);
            requests[donor] = requests.GetValueOrDefault(donor) + oxidized;
        }

        if (supply.FixesCarbon && energy > 0)
        {
            var current = processing.GetValueOrDefault(patch.ID);
            processing[patch.ID] = current with { Exuded = current.Exuded + supply.ExudedBiomass(energy) };
        }

        double requested = supply.Withdrawal(energy);
        if (requested <= 0)
            return;

        if (supply.Organic != null)
        {
            RecordOrganic(patch, supply, requested);
            return;
        }

        var key = (patch.ID, supply.Compound, supply.Chunk);
        requests[key] = requests.GetValueOrDefault(key) + requested;
    }

    public void RecordOrganic(Patch patch, ResourceSupply supply, double amount)
    {
        // Per-claim rounding can slightly exceed the double-precision opening.
        double requested = Math.Min(amount, supply.MaxWithdrawal);
        if (supply.Organic is ParticulateOrganicPressure)
        {
            var current = processing.GetValueOrDefault(patch.ID);
            if (current.Hydrolysed > 0)
                throw new InvalidOperationException("Particle stock already allocated");

            processing[patch.ID] = current with { Hydrolysed = requested };
            return;
        }

        // One organic leaf per patch. A second charge would spend the same opening stock twice.
        organicConsumption.Add(patch.ID, requested);
    }

    public void Begin(GameWorld world, bool trackChanges)
    {
        if (applied)
            throw new InvalidOperationException("Resource use has already been applied");

        applied = true;

        // Advance the entire map, including patches without residents. The stock belongs
        // to the patch, so no material follows a migrating or newly registered species.
        long start = trackChanges ? Stopwatch.GetTimestamp() : 0;
        var patches = world.Map.Patches;
        var sites = OrganicReservoir.Describe(world.Map);
        var plumes = DisablePlumes ? null : HydrothermalFlow.Plumes(world);
        var balances = OrganicReservoir.Advance(sites,
            patches.ToDictionary(p => p.Key, p => p.Value.CurrentSnapshot.OrganicMatter), releases,
            OrganicReservoir.Reference, organicConsumption, processing, plumes);
        foreach (var balance in balances)
            patches[balance.Patch].CurrentSnapshot.OrganicMatter = balance.Closing;

        if (trackChanges)
        {
            OrganicBalances = balances;
            ReservoirMilliseconds = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            start = Stopwatch.GetTimestamp();
        }

        if (CladeFlux)
        {
            // Show only the share sustained by renewable primary inputs. The new calculation
            // has already priced the local limits, so leave the legacy throughput factors neutral.
            foreach (var patch in patches.Values)
            {
                patch.CurrentSnapshot.Support = primarySupport.TryGetValue(patch.ID, out double density) ?
                    new HabitatSupport(true, density, 1, 1, 1, 1, 1) : default;
            }
        }
        else if (!resolved)
        {
            HabitatIterations = Habitat.Calculate(world, sites, plumes);
        }
        else if (HabitatIterations > 0)
        {
            Habitat.Publish(world.Map);
        }

        if (HabitatIterations < 0)
            Godot.GD.PushWarning("Local renewal did not converge. Retaining the last assessment.");

        if (trackChanges && !resolved)
            HabitatMilliseconds = Stopwatch.GetElapsedTime(start).TotalMilliseconds;

        float sulfideSupply = world.WorldSettings.HydrogenSulfideLevel == WorldGenerationSettings.CompoundLevel.None ?
            0 : world.GetEventCompoundProductionCoefficient(Compound.Hydrogensulfide);
        float ironSupply = world.WorldSettings.IronLevel == WorldGenerationSettings.CompoundLevel.None ?
            0 : world.GetEventCompoundProductionCoefficient(Compound.Iron);
        if (trackChanges)
        {
            Changes = new List<Change>();
            MineralBalances = new List<MarineChemistry.Balance>();
            HydrogenBalances = new List<HydrogenCycle.Balance>();
        }

        HydrogenCycle.Advance(world.Map, requests, HydrogenBalances);

        foreach (var patch in world.Map.Patches.Values)
        {
            var biome = patch.Biome;
            patch.CurrentSnapshot.FerricPrecipitate = 0;

            // Settle dissolved withdrawals once. MarineChemistry owns all fresh water inputs.
            if (biome.ChangeableCompounds.TryGetValue(Compound.Iron, out var iron))
            {
                iron.Density = ApplyCloud(patch, Compound.Iron, iron);
                biome.ModifyLongTermCondition(Compound.Iron, iron);
            }

            // Deplete minerals before this interval's impacts and oxidation. Each size has its own
            // patch-local density. Radiation is a flux, so capture never destroys radioactive rocks.
            foreach (var name in biome.Chunks.Keys)
            {
                var chunk = biome.Chunks[name];
                if (chunk.Compounds == null || chunk.Density < 0)
                    continue;

                var compound = name switch
                {
                    "ironSmallChunk" or "ironBigChunk" => Compound.Iron,
                    "sulfurSmallChunk" or "sulfurMediumChunk" or "sulfurLargeChunk" => Compound.Hydrogensulfide,
                    _ => Compound.Invalid,
                };

                if (compound == Compound.Invalid || !chunk.Compounds.TryGetValue(compound, out var contents))
                    continue;

                float target = 0;
                if (patch.BiomeTemplate.Conditions.Chunks.TryGetValue(name, out var natural))
                    target = natural.Density * (compound == Compound.Iron ? ironSupply : sulfideSupply);

                // Do not continually undo iron oxidation in oxygenated water.
                if (compound == Compound.Iron && biome.TryGetCompound(Compound.Oxygen, CompoundAmountType.Biome,
                        out var oxygen) && oxygen.Ambient > Constants.MIN_OXYGEN_BEFORE_OXIDATION)
                {
                    target = 0;
                }

                chunk.Density = Update(patch, compound, name, chunk.Density, contents.Amount, target, 0.025);
                biome.Chunks[name] = chunk;
            }
        }

        // Process only old reactive particles. Today's oxidation and imports become accessible next interval.
        var ordered = sites.Select(s => patches[s.ID]).ToArray();
        var cycle = new IronCycle(sites).Advance(ordered, balances,
            ordered.Select(p => p.CurrentSnapshot.ReactiveFerric).ToArray(),
            ordered.Select(p => oxidisedIron.GetValueOrDefault(p.ID)).ToArray());
        foreach (var row in cycle)
        {
            var patch = patches[row.Patch];
            patch.CurrentSnapshot.ReactiveFerric = row.Closing;
            if (row.Reduced > 0)
            {
                MarineChemistry.SetStock(patch, Compound.Iron,
                    MarineChemistry.Stock(patch, Compound.Iron) + row.Reduced / MarineChemistry.MicromolarPerUnit);
            }
        }

        if (trackChanges)
            IronBalances = cycle;
    }

    public float ApplyCloud(Patch patch, Compound compound, BiomeCompoundProperties value)
    {
        return Update(patch, compound, null, value.Density, value.Amount, 0, 0);
    }

    private float Update(Patch patch, Compound compound, string? chunk, float density, float amount,
        float target, double recovery)
    {
        // A completely depleted geological source can still recover. Glucose, imported
        // deposits and oxidised iron have no local supply, so zero remains zero there.
        if (amount <= 0 || density < 0 || (density == 0 && target <= 0))
            return density;

        // Settle against the opening stock before events and diffusion. Local geological
        // supply replaces part of the deficit relative to the biome's long-term conditions.
        double before = (double)density * amount;
        double requested = requests.GetValueOrDefault((patch.ID, compound, chunk));
        double consumed = Math.Min(requested, before);

        // Keep the photo-oxidation event separate from all reactive ferric material.
        // Neither includes FeS formed later in the mixing step.
        if (compound == Compound.Iron && chunk == null && requested > 0)
        {
            patch.CurrentSnapshot.FerricPrecipitate = photoOxidation.GetValueOrDefault(patch.ID) * consumed / requested;
            oxidisedIron[patch.ID] = consumed * MarineChemistry.MicromolarPerUnit;
        }

        double remaining = before - consumed;
        double replenished = recovery * Math.Max(0, (double)target * amount - remaining);
        float result = (float)((remaining + replenished) / amount);

        if (Changes != null && (requested > 0 || replenished > 0))
        {
            Changes.Add(new Change(patch.ID, compound.ToString(), chunk, before, requested, consumed,
                replenished, (double)result * amount));
        }

        return result;
    }

    public readonly record struct Change(int Patch, string Compound, string? Chunk, double Before, double Requested,
        double Consumed, double Replenished, double After);
}
