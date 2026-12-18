using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using AutoEvo;

/// <summary>
///   Paired competitions in an isolated vent. Only the selected food branches participate, but the
///   entire path from the root, uptake, allocation, individual costs and demography come from the game.
/// </summary>
internal static class EvolutionCalibration
{
    public static void Write(string directory, long seed, int rounds)
    {
        var rows = Run(seed, rounds);
        var path = Path.Combine(directory, "trials.json");
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(rows));
        File.Move(path + ".tmp", path, true);
    }

    internal static List<Trial> Run(long seed, int rounds)
    {
        var world = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = seed }).GameWorld;
        var patch = world.Map.CurrentPatch!;
        var global = world.AutoEvoGlobalCache;
        var cache = new SimulationCache(world.WorldSettings);
        var trials = new List<Trial>();

        // Test rarefied and crowded cultures separately. The reference always starts equally abundant.
        foreach (int opening in new[] { 100, 1000 })
        {
            foreach (float stock in new[] { 0.25f, 1, 6, 20 })
            {
                SetCloud(patch, Compound.Glucose, stock);
                Compare("Supply", "Identical", opening, stock);
                foreach (int change in new[] { -15, -5, 5, 15 })
                    Compare("Transport", $"{20 + change}%", opening, stock, new Design(Transport: change));

                foreach (int volume in new[] { 50, 75, 150, 200, 400 })
                    Compare("Volume", $"{volume}%", opening, stock, new Design(Volume: volume));

                Compare("Protein", "Affinity", opening, stock, new Design(Bias: -4));
                Compare("Protein", "Turnover", opening, stock, new Design(Bias: 4));
                Compare("Protein", "Catalysis", opening, stock, new Design(Quality: 4));

                foreach (int grazer in new[] { 0, 2, 5, 8 })
                {
                    foreach (int density in grazer == 0 ? new[] { 0 } : new[] { 200, 5 })
                    {
                        foreach (int size in new[] { 3, 4, 5, 7, 8, 12, 17 })
                            Compare("Chain", $"{size}", opening, stock, new Design(Size: size), grazer, density);

                        foreach (int size in new[] { 4, 5, 7 })
                        {
                            Compare("Rosette", $"{size}", opening, stock, new Design(Size: size, Compact: true),
                                grazer, density);
                        }
                    }
                }
            }
        }

        SetCloud(patch, Compound.Glucose, 0);
        foreach (int opening in new[] { 100, 1000 })
        {
            // The two systems have equal expression costs. Split a fixed investment between them
            // while holding the sum of offered energy constant across all three environments.
            foreach (float iron in new[] { 0, 0.5f, 1 })
            {
                SetMinerals(patch, cache, global, iron);
                Compare("Breadth", "Iron", opening, 0, new Design(IronShare: 1), iron: iron);
                Compare("Breadth", "Sulphide", opening, 0, new Design(IronShare: 0), iron: iron);
            }
        }

        return trials;

        void Compare(string axis, string variant, int opening, float stock, Design? design = null, int grazer = 0,
            int density = 0, float iron = -1)
        {
            var test = CreateCell(1, design ?? new Design());
            var reference = CreateCell(2, new Design(IronShare: iron >= 0 ? 0.5f : -1));
            var predator = grazer > 0 ? CreateCell(3, new Design(Volume: grazer * 100)) : null;
            patch.SpeciesInPatch.Clear();
            patch.AddSpecies(test, opening);
            patch.AddSpecies(reference, opening);

            // Maintain a fixed grazer density independently of its catch. Only the two strains compete for food.
            if (predator != null)
                patch.AddSpecies(predator, opening * density / 100);

            cache.Clear();
            var tree = new GenerateMiche(patch, cache, global).GenerateMicheTree(global);
            var leaves = new List<Miche>();
            tree.GetLeafNodes(leaves, node => iron < 0 ? node.Pressure == global.GlucoseCloudPressure :
                (iron > 0 && node.Pressure == global.SmallIronChunkPressure) ||
                (iron < 1 && node.Pressure == global.HydrogenSulfideCloudPressure));

            var competition = new ResourceCompetition();
            competition.Prepare(leaves, patch, cache);
            var available = competition.Supplies.Sum(s => s.Available);
            if (available <= 0 || (iron >= 0 && Math.Abs(available - 3000) > 0.01))
                throw new InvalidDataException("Missing calibration supply");

            var targets = new List<Miche>();
            if (predator != null)
            {
                tree.GetLeafNodes(targets, node => node.Pressure is PredationEffectivenessPressure prey &&
                    prey.Prey != predator);
            }

            var hunting = new ResourceCompetition();
            long testLoss = 0;
            long controlLoss = 0;
            double grazerEnergy = 0;
            Cohort first = default;
            Cohort control = default;
            for (int step = 0; step < rounds; ++step)
            {
                // Pressure scores can depend on the current residents and their abundances.
                cache.Clear();
                competition.Opening.Clear();
                foreach (var cell in new[] { test, reference })
                {
                    if (patch.SpeciesInPatch.TryGetValue(cell, out var count))
                        competition.Opening.Add(cell, count);
                }

                float testEnergy = 0;
                float referenceEnergy = 0;
                double testLimit = 0;
                double referenceLimit = 0;
                for (int i = 0; i < leaves.Count; ++i)
                {
                    competition.Score(leaves[i], competition.Supplies[i], patch, cache,
                        world.WorldSettings.AutoEvoConfiguration.StrictNicheCompetition);
                    foreach (var claim in competition.Claims)
                    {
                        if (claim.Species == test)
                        {
                            testEnergy += claim.Energy;
                            testLimit += claim.Limit;
                        }
                        else
                        {
                            referenceEnergy += claim.Energy;
                            referenceLimit += claim.Limit;
                        }
                    }
                }

                if (predator != null)
                {
                    hunting.Opening.Clear();
                    foreach (var (species, population) in patch.SpeciesInPatch)
                        hunting.Opening.Add(species, population);

                    hunting.Prepare(targets, patch, cache);
                    for (int i = 0; i < hunting.Supplies.Count; ++i)
                    {
                        hunting.Score(targets[hunting.SourceIndices[i]], hunting.Supplies[i], patch, cache,
                            world.WorldSettings.AutoEvoConfiguration.StrictNicheCompetition, onlyConsumer: predator);
                        foreach (var claim in hunting.Claims)
                            grazerEnergy += claim.Energy;
                    }
                }

                var a = Advance(test, testEnergy, testLimit);
                var b = Advance(reference, referenceEnergy, referenceLimit);
                testLoss += a.Killed;
                controlLoss += b.Killed;
                if (step == 0)
                {
                    first = a;
                    control = b;
                }

                Apply(test, a.Selected);
                Apply(reference, b.Selected);
            }

            trials.Add(new Trial(seed, axis, variant, opening, stock, iron, grazer, density, available, first, control,
                patch.GetSpeciesSimulationPopulation(test), patch.GetSpeciesSimulationPopulation(reference),
                testLoss, controlLoss, grazerEnergy));

            Cohort Advance(MicrobeSpecies cell, float energy, double limit)
            {
                float cost = MichePopulation.CalculateIndividualCost(cell, patch.Biome, cache);
                long capacity = PopulationDynamics.Capacity(energy, cost);
                long killed = hunting.Kills.GetValueOrDefault(cell);
                long selected = PopulationDynamics.Advance(competition.Opening.GetValueOrDefault(cell), capacity,
                    killed);
                bool refuge = predator != null && cache.ColonyPreventsFeeding(predator, cell);
                float avoidance = cache.GetPressureScore(global.GeneralAvoidPredationSelectionPressure, patch, cell);
                return new Cohort(cost, limit, energy, capacity, selected, refuge, avoidance, killed,
                    cell.BiomassPerCell);
            }

            void Apply(MicrobeSpecies cell, long count)
            {
                if (count > 0)
                {
                    patch.SpeciesInPatch[cell] = count;
                }
                else
                {
                    patch.SpeciesInPatch.Remove(cell);
                }
            }
        }
    }

    private static MicrobeSpecies CreateCell(uint id, Design design)
    {
        var parameters = SimulationParameters.Instance;
        var cell = new MicrobeSpecies(id, "Calibration", $"cell{id}")
        {
            MembraneType = parameters.GetMembrane("single"),
            Morphology = new MorphologySettings(0, 0, 0, design.Volume - 100, TransportChange: design.Transport),
            ColonySize = design.Size,
            CompactColony = design.Compact,
            IsBacteria = true,
        };
        Add("cytoplasm", 1);
        if (design.IronShare >= 0)
        {
            Add("rusticyanin", design.IronShare);
            Add("chemoSynthesizingProteins", 1 - design.IronShare);
        }

        cell.OnEdited();
        return cell;

        void Add(string system, float level)
        {
            if (level <= 0)
                return;

            cell.Organelles.Add(new OrganelleTemplate(parameters.GetOrganelleType(system),
                new Hex(cell.Organelles.Count, 0), 0)
            {
                ModifiableUpgrades = new OrganelleUpgrades
                {
                    Expression = level,
                    Protein = new ProteinAdaptation(design.Quality, design.Bias, 0, 0, 0),
                },
            });
        }
    }

    private static void SetCloud(Patch patch, Compound compound, float stock)
    {
        var cloud = patch.Biome.ChangeableCompounds[compound];
        cloud.Amount = 1024;
        cloud.Density = stock / cloud.Amount;
        patch.Biome.ModifyLongTermCondition(compound, cloud);
    }

    private static void SetMinerals(Patch patch, SimulationCache cache, AutoEvoGlobalCache global, float fraction)
    {
        var chunks = patch.Biome.Chunks;
        var chunk = chunks["ironSmallChunk"];
        chunk.Density = 1;
        chunks["ironSmallChunk"] = chunk;
        chunk.Density = 3000 * fraction / ResourceSupply.Read(global.SmallIronChunkPressure, patch, cache).Available;
        chunks["ironSmallChunk"] = chunk;

        SetCloud(patch, Compound.Hydrogensulfide, 1);
        var unit = ResourceSupply.Read(global.HydrogenSulfideCloudPressure, patch, cache).Available;
        SetCloud(patch, Compound.Hydrogensulfide, 3000 * (1 - fraction) / unit);
    }

    internal readonly record struct Cohort(float Cost, double Limit, float Energy, long Capacity, long Selected,
        bool Refuge, float Avoidance, long Killed, float Biomass);

    internal sealed record Trial(long Seed, string Axis, string Variant, int Opening, float Glucose, float Iron,
        int Grazer, int Density, float Available, Cohort Test, Cohort Control, long Final, long ControlFinal,
        long TestLoss, long ControlLoss, double GrazerEnergy);

    private sealed record Design(int Volume = 100, int Transport = 0, int Quality = 0, int Bias = 0, int Size = 1,
        bool Compact = false, float IronShare = -1);
}
