using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using AutoEvo;
using Systems;

/// <summary>
///   Writes detached observations after results are applied. Energy and niches describe the preceding selection.
/// </summary>
internal static class EvolutionTelemetry
{
    public static void Write(string path, GameWorld world, int generation, long? seed, AutoEvoRun? run)
    {
        var records = world.GenerationHistory[generation].AllSpeciesData;
        var discoveries = world.UnlockProgress.Discoveries;
        var results = run?.Results;
        var trees = results?.InspectPatchMicheData();
        var sample = new
        {
            Generation = generation,
            BiomassVersion = 1,
            DensityVersion = 2,

            // Archive the loaded definitions once so offline reports never apply a later build's calibration.
            PhysicalUnits = generation == 0 ? PhysicalUnits() : null,
            world.WorldSettings.Seed,
            RunSeed = seed,
            world.TotalPassedTime,
            Seconds = run?.RunDuration.TotalSeconds ?? 0,
            HeapBytes = run?.PeakMemoryUsage ?? 0,
            Player = world.PlayerSpecies.ID,
            Discoveries = discoveries.TrackedSystems.ToDictionary(d => d.InternalName, d => new
            {
                Status = discoveries.GetStatus(d).ToString(),
                Chance = discoveries.GetChance(d),
            }),
            ReservoirMs = results?.ResourceUse.ReservoirMilliseconds ?? 0,
            HabitatMs = results?.ResourceUse.HabitatMilliseconds ?? 0,
            MigrationMs = results?.Accounting?.MigrationMs ?? 0,
            DiscoveryMs = results?.Accounting?.DiscoveryMs ?? 0,
            AllocationProfile = results?.Accounting?.Allocation,
            HabitatIterations = results?.ResourceUse.HabitatIterations ?? 0,
            Settling = results == null ? null : new
            {
                results.ResourceUse.Habitat.ExtraPasses,
                results.ResourceUse.Habitat.RefinedPatches,
                results.ResourceUse.Habitat.Converged,
                results.ResourceUse.Habitat.RenewalFailed,
                results.ResourceUse.Habitat.MaximumChange,
                results.ResourceUse.Habitat.RefinementMilliseconds,
            },
            Reservoir = new
            {
                Version = 4,
                Rates = OrganicReservoir.Reference,
                ResourceSupply.ExudationFraction,
                ParticulateOrganicPressure.HydrolysableFraction,
                ParticulateOrganicPressure.PrivateFraction,
                ParticulateOrganicPressure.ParticleYield,
                DissolvedOrganicPressure.AccessibleFraction,
                DissolvedOrganicPressure.ProcessingFraction,
                DissolvedOrganicPressure.NetYield,
                Sites = OrganicReservoir.Describe(world.Map),
                Stocks = world.Map.Patches.ToDictionary(p => p.Key, p => p.Value.CurrentSnapshot.OrganicMatter),
                Changes = results?.ResourceUse.OrganicBalances,
            },
            Accounting = results?.Accounting == null ? null : new
            {
                Nutrients = new
                {
                    Version = 1,
                    ReferenceAmmonia = Constants.MICROBE_REPRODUCTION_COST_BASE_AMMONIA + 1,
                    ReferencePhosphate = Constants.MICROBE_REPRODUCTION_COST_BASE_PHOSPHATES + 1,
                    ReproductionCompoundPressure.ReferenceGrowthInterval,
                    Cohorts = results.Accounting.Nutrients,
                },
                OrganicMatter = new
                {
                    Version = 1,
                    Rates = OrganicMatterFlux.Reference,
                    Cohorts = results.Accounting.OrganicMatter,
                },
                CladeFluxVersion = results.ResourceUse.CladeFlux ? 1 : 0,
                OrganicImportVersion = results.ResourceUse.CladeFlux ? 1 : 0,
                GlucosePerOrganicUnit = DissolvedOrganics.GlucosePerUnit,
                HabitatCompetitionVersion = results.ResourceUse.CladeFlux ? 1 : 0,
                HabitatSelectionVersion = results.ResourceUse.CladeFlux ? 2 : 0,
                DemographyVersion = 2,
                CompetitionVersion = 2,
                PopulationAccounting.PredationVersion,
                PreyRecovery = results.ResourceUse.CladeFlux ? results.Accounting.PreyRecovery.ToString() : null,
                CorpseClouds = results.ResourceUse.CladeFlux && !results.Accounting.LegacyInjectorRecovery,
                MetabolicInjector = results.ResourceUse.CladeFlux && results.Accounting.MetabolicInjector,
                CarbohydrateReserves = results.ResourceUse.CladeFlux && results.Accounting.CarbohydrateReserves,
                RunoffFraction = Constants.AUTO_EVO_CHUNK_LEAK_MULTIPLIER,
                ResourceChanges = results.ResourceUse.Changes,
                results.ResourceUse.MineralBalances,
                results.ResourceUse.HydrogenBalances,
                results.ResourceUse.IronBalances,
                results.Accounting.MutationProfiles,
                results.Accounting.AdaptationTrials,
                results.Accounting.ExtraSearch,
                results.Accounting.ColonyTrials,
                results.Accounting.DispersalTrials,
                results.Accounting.DiscoveryAwards,
                results.Accounting.PhototrophyTrials,
                results.Accounting.PhotosystemTrials,
                results.Accounting.Budgets,
                results.Accounting.CladeFlux,
                results.Accounting.Water,
                results.ResourceUse.Habitats,
                results.Accounting.Transfers,
                results.Accounting.DensityTransfers,
                results.Accounting.Rejections,
                results.Accounting.FounderRechecks,
                results.Accounting.Adjustments,
                results.Accounting.Outcomes,
            },
            Events = records.Select(r => new
            {
                ID = r.Key,
                Parent = r.Value.SplitFromID,
                Mutation = r.Value.MutatedPropertiesID,
                r.Value.Population,
            }),
            Species = world.Species.Values.OfType<MicrobeSpecies>().Where(s => s.Population > 0)
                .OrderBy(s => s.ID).Select(s => new
            {
                s.ID,
                s.Behaviour.Activity,
                HuntingEffort = PredationEffectivenessPressure.HuntingEffort(s),
                s.FormattedName,
                s.Population,
                s.IsBacteria,
                s.ArmorPoints,
                s.BiomassPerCell,
                Biomass = s.Population * (double)s.BiomassPerCell,
                Groups = s.GetGroupEquivalents(s.Population),
                AmmoniaCost = s.TotalReproductionCost[Compound.Ammonia],
                PhosphateCost = s.TotalReproductionCost[Compound.Phosphates],
                s.ColonySize,
                s.CompactColony,
                s.BaseHexSize,
                s.Morphology.RelativeVolume,
                Form = s.Morphology.Form.ToString(),
                s.Morphology.PolarAsymmetry,
                s.Morphology.Flattening,
                s.Morphology.Angularity,
                s.Morphology.Elongation,
                s.Morphology.Taper,
                s.Morphology.Curvature,
                s.Morphology.MetabolismShare,
                s.Morphology.AmmoniaCapture,
                s.Morphology.PhosphateCapture,
                Strategy = s.Foraging.ToString(),
                s.Morphology.OrganicShare,
                s.Morphology.HydrolaseShare,
                Physical = s.IsBacteria ? BacterialMeasurements(s) : null,
                s.Physiology,
                Systems = s.Organelles.Organelles.Select(o => new
                {
                    o.Definition.InternalName,
                    Expression = BacterialExpression.Investment(o.Definition, o.Upgrades),
                    Sliders = o.Upgrades?.SliderLevels,
                    Pathways = ProcessSystem.GetOrganelleProcesses(o).Select(p => new
                    {
                        p.Process.InternalName,
                        Pigment = p.Process.Pigment.ToString(),
                        p.Rate,
                        p.SpeedMultiplier,
                    }),
                }),
                Energy = Energy(results, s),
            }),
            Patches = world.Map.Patches.Values.Select(p => new
            {
                p.ID,
                Biome = p.BiomeType.ToString(),
                p.Biome.Ph,
                p.Biome.Pressure,
                Iron = p.GetTotalChunkCompoundAmount(Compound.Iron),
                DissolvedIron = MarineChemistry.Stock(p, Compound.Iron),
                p.CurrentSnapshot.FerricPrecipitate,
                p.CurrentSnapshot.ReactiveFerric,
                p.CurrentSnapshot.Support,
                p.CurrentSnapshot.HydrogenInput,
                DissolvedHydrogen = HydrogenCycle.Stock(p),
                WaterDistribution = MarineChemistry.Distribute(world, p),
                Habitats = HabitatResources.Partition(world, p),
                DissolvedSulfide = MarineChemistry.Stock(p, Compound.Hydrogensulfide),
                DissolvedAmmonia = MarineChemistry.Stock(p, Compound.Ammonia),
                DissolvedPhosphate = MarineChemistry.Stock(p, Compound.Phosphates),
                MarineChemistry.MicromolarPerUnit,
                Upwelling = p.ActivePatchEvents.ContainsKey(PatchEventTypes.Upwelling),
                Compounds = p.Biome.Compounds.ToDictionary(c => c.Key.ToString(),
                    c => new { c.Value.Amount, c.Value.Density, c.Value.Ambient }),
                Population = p.SpeciesInPatch.ToDictionary(s => s.Key.ID, s => s.Value),
                Density = p.SpeciesInPatch.Keys.OfType<MicrobeSpecies>()
                    .ToDictionary(s => s.ID, s => p.GetSpeciesDensity(s)),
                Biomass = p.SpeciesInPatch.Where(s => s.Key is MicrobeSpecies)
                    .Sum(s => s.Value * (double)((MicrobeSpecies)s.Key).BiomassPerCell),
                Groups = p.SpeciesInPatch.Where(s => s.Key is MicrobeSpecies)
                    .Sum(s => ((MicrobeSpecies)s.Key).GetGroupEquivalents(s.Value)),
                Niches = Niches(trees?.GetValueOrDefault(p)),
            }),
        };

        using (var output = new GZipStream(File.Create(path + ".tmp"), CompressionLevel.Fastest))
            JsonSerializer.Serialize(output, sample);

        File.Move(path + ".tmp", path, true);
    }

    private static object PhysicalUnits()
    {
        var parameters = SimulationParameters.Instance;
        return new
        {
            Version = 1,
            BacterialGeometry.AncestralDiameterMicrometers,
            BacterialGeometry.WaterFraction,
            Compounds = parameters.GetAllCompounds().ToDictionary(c => c.Key, c => new
            {
                Quantity = c.Value.Physical.Quantity.ToString(),
                c.Value.Physical.Basis,
                c.Value.Physical.AttomolesPerUnit,
                Storage = c.Value.BacterialStorage,
                c.Value.IsEnvironmental,
            }),
            Reactions = parameters.GetAllBioProcesses().ToDictionary(p => p.InternalName, p => new
            {
                Inputs = Terms(p.Inputs),
                Outputs = Terms(p.Outputs),
                Stoichiometry = MolecularReaction(p.Stoichiometry),
            }),
        };

        static object? MolecularReaction(ReactionStoichiometry? reaction)
        {
            if (reaction == null)
                return null;

            return new
            {
                reaction.TurnoverAttomolesPerSecond,
                Inputs = MolecularTerms(reaction.Inputs),
                Outputs = MolecularTerms(reaction.Outputs),
                reaction.ResidualCarbon,
            };
        }

        static Dictionary<string, double> MolecularTerms(Dictionary<Compound, double> terms)
        {
            return terms.ToDictionary(e => SimulationParameters.GetCompound(e.Key).InternalName, e => e.Value);
        }

        static IEnumerable<object> Terms(Dictionary<CompoundDefinition, float> terms)
        {
            foreach (var (compound, coefficient) in terms)
            {
                yield return new
                {
                    Compound = compound.InternalName,
                    Coefficient = coefficient,
                    AttomolesPerSecond = compound.Physical.AttomolesPerSecond(coefficient, 1),
                };
            }
        }
    }

    private static object BacterialMeasurements(MicrobeSpecies species)
    {
        var geometry = new BacterialGeometry(species.Morphology);
        var (nominal, specific) = species.StorageCapacities;
        var atp = SimulationParameters.GetCompound(Compound.ATP).Physical;
        var glucose = SimulationParameters.GetCompound(Compound.Glucose).Physical;
        double atpCapacity = nominal + specific.GetValueOrDefault(Compound.ATP);
        var cost = species.TotalReproductionCost;
        return new
        {
            geometry.VolumeFemtoliters,
            geometry.SurfaceAreaSquareMicrometers,
            MembraneComposition = species.Morphology.Composition.ToString(),
            species.Morphology.MembraneProperties.IonPermeability,
            species.Tolerances.PreferredPh,
            geometry.WaterFemtoliters,
            StorageFactor = species.CellTypeSpecializationBonus * species.Physiology.StorageFactor,
            GlycogenCapacityAttomoles = glucose.ToAttomoles(BacterialStorageProfile.Glycogen(
                species.Organelles.Organelles, geometry) * species.CellTypeSpecializationBonus *
                species.Physiology.StorageFactor),
            Capacities = specific.ToDictionary(c => SimulationParameters.GetCompound(c.Key).InternalName,
                c => nominal + c.Value),
            ATPCapacityAttomoles = atp.ToAttomoles(atpCapacity),
            ATPCapacityMillimolar = atp.DissolvedMillimolar(atpCapacity, geometry),
            GlucoseCapacityAttomoles = glucose.ToAttomoles(nominal + specific.GetValueOrDefault(Compound.Glucose)),
            GrowthNitrogenAttomoles = SimulationParameters.GetCompound(Compound.Ammonia).Physical
                .ToAttomoles(cost[Compound.Ammonia]),
            GrowthPhosphorusAttomoles = SimulationParameters.GetCompound(Compound.Phosphates).Physical
                .ToAttomoles(cost[Compound.Phosphates]),
        };
    }

    private static IEnumerable<object> Energy(RunResults? results, Species species)
    {
        if (results == null || !results.SpeciesHasResults(species))
            yield break;

        foreach (var (patch, energy) in results.GetPatchEnergyResults(species))
        {
            yield return new
            {
                patch.ID,
                energy.TotalEnergyGathered,
                energy.IndividualCost,
                Flows = energy.FoodEnergy.Select(pair => new
                {
                    Kind = pair.Key.Kind.ToString(),
                    Compound = pair.Key.Compound.ToString(),
                    Provider = pair.Key.Provider?.ID,
                    Energy = pair.Value,
                }),
                Sources = energy.PerNicheEnergy.Select(n => new
                {
                    n.Key.TranslationKey,
                    Source = n.Key.ToString(),
                    n.Value.CurrentSpeciesEnergy,
                    n.Value.TotalAvailableEnergy,
                    n.Value.CurrentSpeciesFitness,
                    n.Value.TotalFitness,
                }),
            };
        }
    }

    private static IEnumerable<object> Niches(Miche? root)
    {
        if (root == null)
            yield break;

        var leaves = new List<Miche>();
        root.GetLeafNodes(leaves);
        foreach (var leaf in leaves)
        {
            yield return new
            {
                Pressure = leaf.Pressure.GetType().Name,
                Compound = leaf.Pressure switch
                {
                    EnvironmentalCompoundPressure environment => environment.GetUsedCompoundType().ToString(),
                    DissolvedOrganicPressure => "DOM",
                    ParticulateOrganicPressure => "POM",
                    CompoundCloudPressure cloud => cloud.GetUsedCompoundType().ToString(),
                    ChunkCompoundPressure chunk => chunk.GetUsedCompoundType().ToString(),
                    _ => null,
                },
                Occupant = leaf.Occupant?.ID,
                Prey = (leaf.Pressure as PredationEffectivenessPressure)?.Prey.ID,
            };
        }
    }
}
