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
        File.WriteAllText(Path.Combine(directory, "density.version"), "2");
        var rows = Run(seed, rounds);
        var hunts = Path.Combine(directory, "hunts.json");
        File.WriteAllText(hunts + ".tmp", JsonSerializer.Serialize(RunHunts(seed)));
        File.Move(hunts + ".tmp", hunts, true);
        var specialists = Path.Combine(directory, "specialists.json");
        var diets = new List<Diet>();
        File.WriteAllText(specialists + ".tmp", JsonSerializer.Serialize(RunSpecialists(seed, diets)));
        var withdrawal = Path.Combine(directory, "withdrawal.json");
        File.WriteAllText(withdrawal + ".tmp", JsonSerializer.Serialize(diets));
        File.Move(withdrawal + ".tmp", withdrawal, true);
        File.Move(specialists + ".tmp", specialists, true);
        var recovery = Path.Combine(directory, "recovery.json");
        var organic = Path.Combine(directory, "organic.json");
        var material = new List<OrganicTrial>();
        var shortages = RunRecovery(seed, material);
        File.WriteAllText(organic + ".tmp", JsonSerializer.Serialize(material));
        File.Move(organic + ".tmp", organic, true);
        var columns = Path.Combine(directory, "columns.json");
        using (var output = File.Create(columns + ".tmp"))
            JsonSerializer.Serialize(output, RunColumns(shortages, material));

        File.Move(columns + ".tmp", columns, true);
        File.WriteAllText(recovery + ".tmp", JsonSerializer.Serialize(shortages));
        File.Move(recovery + ".tmp", recovery, true);
        var uptake = Path.Combine(directory, "uptake.json");
        using (var output = File.Create(uptake + ".tmp"))
            JsonSerializer.Serialize(output, RunUptake(seed));

        File.Move(uptake + ".tmp", uptake, true);
        var decomposition = Path.Combine(directory, "decomposition.json");
        using (var output = File.Create(decomposition + ".tmp"))
            JsonSerializer.Serialize(output, RunUptake(seed, true));

        File.Move(decomposition + ".tmp", decomposition, true);
        var invasions = Path.Combine(directory, "invasions.json");
        File.WriteAllText(invasions + ".tmp", JsonSerializer.Serialize(RunInvasions(seed)));
        File.Move(invasions + ".tmp", invasions, true);
        var path = Path.Combine(directory, "trials.json");
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(rows));
        File.Move(path + ".tmp", path, true);
    }

    /// <summary>
    ///   A single lab intervention after G3 or G8. The completed generation comes from the
    ///   checkpoint, so resuming before or after the edit needs no separate lab state.
    /// </summary>
    internal static bool TryAdaptation(GameWorld current, int completed, string scenario)
    {
        string? system = (scenario, completed) switch
        {
            ("IronAdapted", 3) => "rusticyanin",
            ("SulfurAdapted", 3) or ("SulfurLate", 8) => "chemoSynthesizingProteins",
            _ => null,
        };

        if (system == null || current.PlayerSpecies is not MicrobeSpecies { IsBacteria: true, IsExtinct: false } cell)
            return false;

        var definition = SimulationParameters.Instance.GetOrganelleType(system);
        if (cell.Organelles.Any(o => o.Definition == definition))
            return false;

        var addition = new OrganelleTemplate(definition, new Hex(0, 0), 0);
        if (!BacterialSystemLayout.FindSpace(cell.Organelles, addition))
            throw new InvalidOperationException("Cannot place the lab metabolic system");

        cell.Organelles.Add(addition);
        cell.OnEdited();
        return true;
    }

    // Separate a common forager cohort from the starting census. Only the inherited
    // precursor equipment varies. Even the redox treatment must evolve fixation itself.
    internal static void SeedForager(GameWorld current, string scenario)
    {
        var ancestor = (MicrobeSpecies)current.PlayerSpecies;
        var patch = current.Map.CurrentPatch!;
        double opening = patch.GetSpeciesSimulationPopulation(ancestor);
        double cohort = opening / 4;
        var cell = current.NewMicrobeSpecies("Primum", "socius");
        cell.ApplyMutation(ancestor);
        cell.Morphology = cell.Morphology with { OrganicShare = 5, HydrolaseShare = 5 };
        if (scenario != "SunlitForager")
            Add("rhodopsin", scenario == "SunlitPump" ? 1 : 2, 0.5f);

        // Vary the burden of carrying the precursor independently of its acquisition price.
        if (scenario is "SunlitRedox" or "SunlitRedoxHigh" or "SunlitRedoxPending")
            Add("rusticyanin", 0, scenario == "SunlitRedoxHigh" ? 0.5f : 0.1f);

        cell.OnEdited();
        cell.History = cell.History.Observe(cell, patch.Biome).Observe(cell, patch.Biome);

        // Cross current protein expression with prior family exposure only at initialisation.
        // A surviving pending carrier can earn the flag normally after the first population pass.
        // The history-only control models a lineage that previously lost its expressed protein.
        var history = cell.History;
        if (scenario == "SunlitRedoxPending")
        {
            cell.History = history with { Families = history.Families & ~ProteinFamilies.IronOxidation };
        }
        else if (scenario == "SunlitIronHistory")
        {
            cell.History = history with { Families = history.Families | ProteinFamilies.IronOxidation };
        }

        patch.UpdateSpeciesSimulationPopulation(ancestor, opening - cohort);
        patch.AddSpecies(cell, cohort);
        current.Map.UpdateGlobalPopulations();
        var initial = current.GenerationHistory[0].AllSpeciesData;
        initial[ancestor.ID] = new SpeciesRecordLite(ancestor.Population, ancestor.Clone(true));
        initial.Add(cell.ID, new SpeciesRecordLite(cell.Population, cell.Clone(true)));

        void Add(string name, int stage, float level)
        {
            var definition = SimulationParameters.Instance.GetOrganelleType(name);
            var system = new OrganelleTemplate(definition, new Hex(0, 0), 0)
            {
                ModifiableUpgrades = new OrganelleUpgrades { Development = stage, Expression = level },
            };
            if (!BacterialSystemLayout.FindSpace(cell.Organelles, system))
                throw new InvalidOperationException("Cannot place the lab precursor");

            cell.Organelles.Add(system);
        }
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

                        foreach (int size in new[] { 3, 4, 5, 7 })
                        {
                            Compare("Small", $"{size}", opening, stock, new Design(Volume: 50, Size: size),
                                grazer, density, referenceVolume: 50);

                            // Match the volume presented to a grazer, at equal initial cell densities.
                            Compare("Defence", $"{size}", opening, stock, new Design(Volume: 50, Size: size),
                                grazer, density, referenceVolume: 50 * size);
                            Compare("Matched", $"{size}", opening, stock, new Design(Volume: 50, Size: size),
                                grazer, density, referenceVolume: 50 * size);
                        }

                        foreach (int size in new[] { 3, 4, 5, 7, 8, 12, 17 })
                            Compare("Avoidance", $"{size}", opening, stock, new Design(Size: size), grazer, density);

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

        // Hold the electron acceptor constant in the mineral breadth comparison. The starting
        // vent is anoxic, so ordinary iron oxidation would otherwise be unavailable in every trial.
        const float oxygen = 0.21f;
        patch.Biome.ModifyLongTermCondition(Compound.Oxygen, new BiomeCompoundProperties { Ambient = oxygen });
        foreach (int opening in new[] { 100, 1000 })
        {
            // The two systems have equal expression costs. Split a fixed investment between them
            // while holding the sum of offered energy constant across all three environments.
            foreach (float iron in new[] { 0, 0.5f, 1 })
            {
                SetMinerals(patch, cache, global, iron);
                Compare("Breadth", "Iron", opening, 0, new Design(IronShare: 1), iron: iron);
                Compare("Breadth", "Sulphide", opening, 0, new Design(IronShare: 0), iron: iron);
                Compare("Unrestricted", "Iron", opening, 0, new Design(IronShare: 1), iron: iron);
                Compare("Unrestricted", "Sulphide", opening, 0, new Design(IronShare: 0), iron: iron);
            }
        }

        return trials;

        void Compare(string axis, string variant, int opening, float stock, Design? design = null, int grazer = 0,
            int density = 0, float iron = -1, int referenceVolume = 100)
        {
            var test = CreateCell(1, design ?? new Design());
            var reference = CreateCell(2, new Design(Volume: referenceVolume, IronShare: iron >= 0 ? 0.5f : -1));
            if (iron >= 0)
            {
                test.ModifiableTolerances.OxygenResistance = oxygen;
                reference.ModifiableTolerances.OxygenResistance = oxygen;
            }

            var predator = grazer > 0 ? CreateCell(3, new Design(Volume: grazer * 100)) : null;
            patch.SpeciesInPatch.Clear();

            // Equal starting group counts also equalise the total volume across the two strains.
            int testOpening = axis == "Matched" ? opening * test.ColonySize : opening;
            patch.AddSpecies(test, testOpening);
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

            var competition = new ResourceCompetition
            {
                IncludeAvoidanceInForaging = axis == "Avoidance",
                UnrestrictedMinerals = axis == "Unrestricted",
            };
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
            double testLoss = 0;
            double controlLoss = 0;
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
                testLoss, controlLoss, grazerEnergy, ResourceSupply.EnergyPerBiomass, testOpening));

            Cohort Advance(MicrobeSpecies cell, float energy, double limit)
            {
                float cost = MichePopulation.CalculateIndividualCost(cell, patch.Biome, cache);
                double capacity = PopulationDynamics.Capacity(energy, cost);
                double killed = hunting.Kills.GetValueOrDefault(cell);
                double selected = PopulationDynamics.Advance(competition.Opening.GetValueOrDefault(cell), capacity,
                    killed);
                bool refuge = predator != null && cache.ColonyPreventsFeeding(predator, cell);
                float avoidance = cache.GetPressureScore(global.GeneralAvoidPredationSelectionPressure, patch, cell);
                return new Cohort(cost, limit, energy, capacity, selected, refuge, avoidance, killed,
                    cell.BiomassPerCell);
            }

            void Apply(MicrobeSpecies cell, double count)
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

    /// <summary>
    ///   One interval on a prey-only diet. Every combination starts from the same census so
    ///   recruitment cannot change the encounter rate between handling and yield treatments.
    /// </summary>
    internal static List<Hunt> RunHunts(long seed)
    {
        var world = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = seed }).GameWorld;
        var patch = world.Map.CurrentPatch!;
        var global = world.AutoEvoGlobalCache;
        var cache = new SimulationCache(world.WorldSettings);
        var trials = new List<Hunt>();
        var prey = CreateCell(1, new Design());

        foreach (int volume in new[] { 2, 5, 8 })
        {
            var hunter = CreateCell(2, new Design(Volume: volume * 100));
            foreach (int count in new[] { 100, 1000, 10000, 30000 })
            {
                foreach (int population in new[] { 10, 100, 1000 })
                {
                    patch.SpeciesInPatch.Clear();
                    patch.AddSpecies(prey, count);
                    patch.AddSpecies(hunter, population);
                    cache.Clear();
                    var tree = new GenerateMiche(patch, cache, global).GenerateMicheTree(global);
                    var targets = new List<Miche>();
                    tree.GetLeafNodes(targets, node => node.Pressure is PredationEffectivenessPressure target &&
                        target.Prey == prey);

                    foreach (bool linear in new[] { true, false })
                    {
                        foreach (double yield in new[] { 0.32, ResourceSupply.EnergyPerBiomass })
                        {
                            var competition = new ResourceCompetition
                            {
                                YieldPerBiomass = yield,
                                LinearHandling = linear,
                            };
                            competition.Opening.Add(hunter, population);
                            competition.Opening.Add(prey, count);
                            competition.Prepare(targets, patch, cache);
                            competition.Score(targets.Single(), competition.Supplies.Single(), patch, cache,
                                world.WorldSettings.AutoEvoConfiguration.StrictNicheCompetition, onlyConsumer: hunter);
                            var claim = competition.Claims.SingleOrDefault();
                            float cost = MichePopulation.CalculateIndividualCost(hunter, patch.Biome, cache);
                            double capacity = PopulationDynamics.Capacity(claim.Energy, cost);
                            trials.Add(new Hunt(seed, volume, count, population, linear, yield,
                                competition.Kills.GetValueOrDefault(prey), claim.Energy, claim.Limit, cost, capacity,
                                PopulationDynamics.Advance(population, capacity)));
                        }
                    }
                }
            }
        }

        return trials;
    }

    /// <summary>
    ///   Isolate the time trade-off at a fixed census. Only the hunter draws glucose.
    ///   Its prey are supplied independently and vary in abundance and accessibility.
    /// </summary>
    internal static List<Specialist> RunSpecialists(long seed, List<Diet>? diets = null)
    {
        var world = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = seed }).GameWorld;
        var patch = world.Map.CurrentPatch!;
        var global = world.AutoEvoGlobalCache;
        var cache = new SimulationCache(world.WorldSettings);
        var trials = new List<Specialist>();
        const int hunters = 100;

        foreach (string form in new[] { "Single", "Chain", "Cellulose" })
        {
            var prey = CreateCell(1, new Design(Size: form == "Chain" ? 3 : 1));
            if (form == "Cellulose")
            {
                prey.MembraneType = SimulationParameters.Instance.GetMembrane("cellulose");
                prey.OnEdited();
            }

            foreach (int volume in new[] { 2, 5, 8 })
            {
                foreach (int aggression in new[] { 100, 250, 400 })
                {
                    var hunter = CreateCell(2, new Design(Volume: volume * 100));
                    hunter.ModifiableBehaviour.Aggression = aggression;
                    hunter.OnEdited();
                    foreach (float stock in new[] { 0.01f, 6 })
                    {
                        SetCloud(patch, Compound.Glucose, stock);
                        foreach (int population in new[] { 100, 1000, 10000, 30000 })
                        {
                            patch.SpeciesInPatch.Clear();
                            patch.AddSpecies(prey, population);
                            patch.AddSpecies(hunter, hunters);
                            cache.Clear();
                            var tree = new GenerateMiche(patch, cache, global).GenerateMicheTree(global);
                            var leaves = new List<Miche>();
                            tree.GetLeafNodes(leaves, m => m.Pressure == global.GlucoseCloudPressure ||
                                (m.Pressure is PredationEffectivenessPressure target && target.Prey == prey));

                            var initial = Feed(hunter, prey, population, leaves, hunters, false);
                            trials.Add(new Specialist(seed, volume, form, population, stock, aggression, hunters,
                                initial.Killed, prey.BiomassPerCell, initial.Food, initial.Glucose, initial.Cost,
                                initial.Capacity));
                            if (diets == null || stock != 6)
                                continue;

                            // Split the same fed cohort after its first interval. Keep prey replenished
                            // in both arms and remove the glucose branch in only one of them.
                            foreach (bool withdraw in new[] { false, true })
                            {
                                double count = PopulationDynamics.Advance(hunters, initial.Capacity);
                                for (int round = 1; round <= 8; ++round)
                                {
                                    var meal = Feed(hunter, prey, population, leaves, count, withdraw);
                                    double selected = PopulationDynamics.Advance(count, meal.Capacity);
                                    diets.Add(new Diet(seed, volume, form, population, aggression, withdraw, round,
                                        count, meal.Killed, meal.Food, meal.Glucose, meal.Cost, meal.Capacity,
                                        selected));
                                    count = selected;
                                }
                            }
                        }
                    }
                }
            }
        }

        return trials;

        (double Killed, float Food, float Glucose, float Cost, double Capacity) Feed(MicrobeSpecies hunter,
            MicrobeSpecies prey, int population, List<Miche> leaves, double count, bool withdraw)
        {
            cache.Clear();
            patch.SpeciesInPatch[hunter] = count;
            var competition = new ResourceCompetition();
            competition.Opening.Add(hunter, count);
            competition.Opening.Add(prey, population);
            competition.Prepare(leaves, patch, cache);
            float food = 0;
            float glucose = 0;
            for (int i = 0; count > 0 && i < competition.Supplies.Count; ++i)
            {
                var supply = competition.Supplies[i];
                if (withdraw && !supply.IsPrey)
                    continue;

                competition.Score(leaves[competition.SourceIndices[i]], supply, patch, cache,
                    world.WorldSettings.AutoEvoConfiguration.StrictNicheCompetition, onlyConsumer: hunter);
                var claim = competition.Claims.SingleOrDefault();
                if (supply.IsPrey)
                {
                    food += claim.Energy;
                }
                else
                {
                    glucose += claim.Energy;
                }
            }

            float cost = MichePopulation.CalculateIndividualCost(hunter, patch.Biome, cache);
            return (competition.Kills.GetValueOrDefault(prey), food, glucose, cost,
                PopulationDynamics.Capacity(food + glucose, cost));
        }
    }

    /// <summary>
    ///   Follow a focal population through a glucose shortage and six restored intervals.
    ///   The competing strain and the grazer are maintained externally at fixed densities.
    ///   Only the focal strain is exposed to hunting. Extinction is absorbing in this isolated patch.
    /// </summary>
    internal static List<Recovery> RunRecovery(long seed, List<OrganicTrial>? organic = null)
    {
        var world = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = seed }).GameWorld;
        var patch = world.Map.CurrentPatch!;
        var global = world.AutoEvoGlobalCache;
        var cache = new SimulationCache(world.WorldSettings);
        var strict = world.WorldSettings.AutoEvoConfiguration.StrictNicheCompetition;
        var rows = new List<Recovery>();
        foreach (int initial in new[] { 100, 1000 })
        {
            foreach (int size in new[] { 1, 3 })
            {
                foreach (int competitors in new[] { 0, 1000 })
                {
                    foreach (int grazers in new[] { 0, 1000 })
                    {
                        foreach (int shortage in new[] { 0, 2, 4, 6 })
                            Trace(initial, size, competitors, grazers, shortage);
                    }
                }
            }
        }

        return rows;

        void Trace(int initial, int size, int competitors, int grazers, int shortage)
        {
            var focal = CreateCell(1, new Design(Size: size));
            var rival = CreateCell(2, new Design());
            var hunter = CreateCell(3, new Design(Volume: 200));
            var feeding = new ResourceCompetition();
            var hunting = new ResourceCompetition();
            patch.SpeciesInPatch.Clear();
            patch.AddSpecies(focal, initial);
            if (competitors > 0)
            {
                patch.AddSpecies(rival, competitors);
                feeding.Opening.Add(rival, competitors);
            }

            if (grazers > 0)
            {
                patch.AddSpecies(hunter, grazers);
                hunting.Opening.Add(hunter, grazers);
            }

            SetCloud(patch, Compound.Glucose, 1);
            cache.Clear();
            var tree = new GenerateMiche(patch, cache, global).GenerateMicheTree(global);
            var glucose = new List<Miche>();
            var targets = new List<Miche>();
            tree.GetLeafNodes(glucose, node => node.Pressure == global.GlucoseCloudPressure);
            tree.GetLeafNodes(targets, node => node.Pressure is PredationEffectivenessPressure prey &&
                prey.Prey == focal);
            if (glucose.Count != 1 || (grazers > 0 && targets.Count != 1))
                throw new InvalidDataException("Missing recovery food source");

            double opening = initial;
            for (int round = 1; round <= shortage + 6; ++round)
            {
                float stock = round <= shortage ? 0.01f : 1;
                SetCloud(patch, Compound.Glucose, stock);
                cache.Clear();
                float energy = 0;
                double killed = 0;
                if (opening > 0)
                {
                    patch.SpeciesInPatch[focal] = opening;
                    feeding.Opening[focal] = opening;
                    feeding.Prepare(glucose, patch, cache);
                    feeding.Score(glucose[0], feeding.Supplies[0], patch, cache, strict);
                    foreach (var claim in feeding.Claims)
                    {
                        if (claim.Species == focal)
                            energy += claim.Energy;
                    }

                    if (grazers > 0)
                    {
                        hunting.Opening[focal] = opening;
                        hunting.Prepare(targets, patch, cache);
                        hunting.Score(targets[0], hunting.Supplies[0], patch, cache, strict, onlyConsumer: hunter);
                        killed = hunting.Kills.GetValueOrDefault(focal);
                    }
                }

                float cost = MichePopulation.CalculateIndividualCost(focal, patch.Biome, cache);
                double capacity = PopulationDynamics.Capacity(energy, cost);
                double selected = PopulationDynamics.Advance(opening, capacity, killed);
                var observation = new Recovery(seed, initial, size, competitors, grazers, shortage, round, stock,
                    opening, energy, cost, capacity, killed, selected);
                rows.Add(observation);
                if (organic != null)
                    MeasureOrganicMatter(organic, rows.Count - 1, observation, focal.BiomassPerCell);
                opening = selected;
            }
        }
    }

    /// <summary>
    ///   Reciprocal invasions in a glucose culture. Both populations change each round. External
    ///   feed replaces a fraction of the deficit after withdrawal, only in this experiment.
    /// </summary>
    internal static List<Invasion> RunInvasions(long seed)
    {
        var world = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = seed }).GameWorld;
        var patch = world.Map.CurrentPatch!;
        var global = world.AutoEvoGlobalCache;
        var cache = new SimulationCache(world.WorldSettings);
        var strict = world.WorldSettings.AutoEvoConfiguration.StrictNicheCompetition;
        var rows = new List<Invasion>();
        foreach (int change in new[] { -10, 0, 10 })
        {
            foreach (float supply in new[] { 0.25f, 1, 6 })
            {
                foreach (int renewal in new[] { 0, 8, 100 })
                {
                    Trace(change, supply, renewal, true);
                    Trace(change, supply, renewal, false);
                }
            }
        }

        return rows;

        void Trace(int change, float supply, int renewal, bool rare)
        {
            var test = CreateCell(1, new Design(Transport: change));
            var reference = CreateCell(2, new Design());
            var competition = new ResourceCompetition();
            double opening = rare ? 25 : 1000;
            double resident = rare ? 1000 : 25;
            patch.SpeciesInPatch.Clear();
            patch.AddSpecies(test, opening);
            patch.AddSpecies(reference, resident);
            SetCloud(patch, Compound.Glucose, supply);
            cache.Clear();
            var tree = new GenerateMiche(patch, cache, global).GenerateMicheTree(global);
            var leaves = new List<Miche>();
            tree.GetLeafNodes(leaves, node => node.Pressure == global.GlucoseCloudPressure);
            var glucose = leaves.Single();
            float stock = supply;
            for (int round = 1; round <= 12; ++round)
            {
                SetCloud(patch, Compound.Glucose, stock);
                cache.Clear();
                patch.SpeciesInPatch[test] = opening;
                patch.SpeciesInPatch[reference] = resident;
                competition.Opening[test] = opening;
                competition.Opening[reference] = resident;
                competition.Prepare(leaves, patch, cache);
                var source = competition.Supplies[0];
                competition.Score(glucose, source, patch, cache, strict);
                float energy = 0;
                float other = 0;
                foreach (var claim in competition.Claims)
                {
                    if (claim.Species == test)
                    {
                        energy += claim.Energy;
                    }
                    else
                    {
                        other += claim.Energy;
                    }
                }

                float cost = MichePopulation.CalculateIndividualCost(test, patch.Biome, cache);
                float otherCost = MichePopulation.CalculateIndividualCost(reference, patch.Biome, cache);
                double capacity = PopulationDynamics.Capacity(energy, cost);
                double otherCapacity = PopulationDynamics.Capacity(other, otherCost);
                double selected = PopulationDynamics.Advance(opening, capacity);
                double otherSelected = PopulationDynamics.Advance(resident, otherCapacity);
                double consumed = source.Withdrawal((double)energy + other);
                rows.Add(new Invasion(seed, change + 20, supply, renewal, rare, round, stock, source.Available,
                    consumed, opening, resident, energy, other, cost, otherCost, capacity, otherCapacity,
                    selected, otherSelected));
                opening = selected;
                resident = otherSelected;
                double remaining = stock - consumed;
                stock = (float)(remaining + (supply - remaining) * (renewal / 100.0));
            }
        }
    }

    /// <summary>
    ///   Replay consumer histories in a closed patch. A prescribed independent producer adds
    ///   DOM at the end of a round. No energy or glucose is credited for that input until uptake.
    /// </summary>
    internal static IEnumerable<UptakeRound> RunUptake(long seed, bool decomposition = false)
    {
        var world = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = seed }).GameWorld;
        var patch = world.Map.CurrentPatch!;
        var global = world.AutoEvoGlobalCache;
        var cache = new SimulationCache(world.WorldSettings);
        bool strict = world.WorldSettings.AutoEvoConfiguration.StrictNicheCompetition;
        OrganicReservoir.Site[] column = [new(patch.ID, 0, 0, 200, [])];
        var opening = new Dictionary<int, OrganicReservoir.Stock>();
        var release = new Dictionary<int, OrganicReservoir.Stock>();
        var consumption = new Dictionary<int, double>();
        var processing = new Dictionary<int, OrganicReservoir.Processing>();
        string[] treatments = decomposition ?
            ["Pulse", "Snow", "SnowShutdown", "Soluble", "Exudate"] :
            ["Closed", "Producer", "Shutdown", "Retained", "Gradual", "Abrupt"];
        int[] levels = decomposition ? [0, 5, 10] : [0, 5, 10, 15];
        foreach (var treatment in treatments)
        {
            foreach (int share in levels)
            {
                foreach (bool mixed in new[] { false, true })
                {
                    var focal = CreateCell(1, decomposition ?
                        new Design(Organic: 5, Hydrolases: share) : new Design(Organic: share));
                    var rival = CreateCell(2, new Design(Organic: 5));
                    double count = 100;
                    double other = mixed ? 100 : 0;
                    patch.SpeciesInPatch.Clear();
                    patch.AddSpecies(focal, count);
                    if (mixed)
                        patch.AddSpecies(rival, other);

                    // Build potential leaves once, even for initially empty pools.
                    // Only the fixed producer can use the replenished sulfide in the exudate arm.
                    var producer = CreateCell(3, new Design(IronShare: 0));
                    if (treatment == "Exudate")
                    {
                        // The positive control represents an established sulfide producer. Match its
                        // tolerances to the site so environmental stress cannot disable the carbon source.
                        producer.ModifiableTolerances.CopyFrom(patch.GenerateTolerancesForMicrobe(producer.Organelles,
                            producer.CellTypeSpecializationBonus));
                        producer.OnEdited();
                        patch.AddSpecies(producer, 300);
                        SetCloud(patch, Compound.Hydrogensulfide, 5);
                    }

                    patch.CurrentSnapshot.OrganicMatter = new OrganicReservoir.Stock(1, decomposition ? 1 : 0);
                    SetCloud(patch, Compound.Glucose, 1);
                    var tree = new GenerateMiche(patch, cache, global).GenerateMicheTree(global);
                    var leaves = new List<Miche>();
                    tree.GetLeafNodes(leaves, n => n.Pressure == global.GlucoseCloudPressure ||
                        n.Pressure == global.OrganicPressure ||
                        (decomposition && n.Pressure == global.ParticlePressure) ||
                        (treatment == "Exudate" && n.Pressure == global.HydrogenSulfideCloudPressure));
                    if (leaves.Count != (treatment == "Exudate" ? 4 : decomposition ? 3 : 2))
                        throw new InvalidDataException("Missing carbon sources in uptake experiment");

                    patch.CurrentSnapshot.OrganicMatter = treatment switch
                    {
                        "Pulse" => new OrganicReservoir.Stock(0, 5000),
                        "Snow" or "SnowShutdown" => new OrganicReservoir.Stock(0, 600),
                        "Exudate" => default,
                        _ => new OrganicReservoir.Stock(treatment == "Closed" ? 5000 : 600, 0),
                    };

                    var competition = new ResourceCompetition();
                    if (treatment == "Exudate")
                        competition.Opening[producer] = 300;

                    for (int round = 1; round <= 24; ++round)
                    {
                        float glucose = treatment switch
                        {
                            "Retained" => 1,
                            "Gradual" => Math.Clamp((8 - round) / 4.0f, 0, 1),
                            "Abrupt" when round <= 4 => 1,
                            _ => 0,
                        };
                        double input = treatment switch
                        {
                            "Pulse" or "Snow" or "SnowShutdown" or "Exudate" or "Closed" => 0,
                            "Shutdown" when round > 8 => 0,
                            _ => 320,
                        };

                        double snow = treatment == "Snow" || (treatment == "SnowShutdown" && round <= 8) ? 320 : 0;
                        double primary = 0;
                        double exuded = 0;
                        double hydrolysed = 0;
                        float particles = 0;
                        SetCloud(patch, Compound.Glucose, glucose);
                        cache.Clear();
                        opening[patch.ID] = patch.CurrentSnapshot.OrganicMatter;
                        competition.Opening[focal] = count;
                        competition.Opening[rival] = other;
                        competition.Prepare(leaves, patch, cache);
                        float food = 0;
                        float competitorFood = 0;
                        float sugar = 0;
                        float competitorSugar = 0;
                        for (int i = 0; i < leaves.Count; ++i)
                        {
                            var supply = competition.Supplies[i];
                            competition.Score(leaves[i], supply, patch, cache, strict);
                            foreach (var claim in competition.Claims)
                            {
                                if (claim.Species == producer)
                                {
                                    primary += claim.Energy;
                                    exuded += supply.ExudedBiomass(claim.Energy);
                                }
                                else if (supply.Organic is ParticulateOrganicPressure)
                                {
                                    if (claim.Species != focal)
                                        throw new InvalidDataException("Rival digested particles without enzymes");

                                    particles += claim.Energy;
                                }
                                else if (claim.Species == focal)
                                {
                                    if (supply.Organic != null)
                                    {
                                        food += claim.Energy;
                                    }
                                    else
                                    {
                                        sugar += claim.Energy;
                                    }
                                }
                                else if (supply.Organic != null)
                                {
                                    competitorFood += claim.Energy;
                                }
                                else
                                {
                                    competitorSugar += claim.Energy;
                                }
                            }

                            if (leaves[i].Pressure == global.OrganicPressure)
                                consumption[patch.ID] = supply.Withdrawal((double)food + competitorFood);

                            if (leaves[i].Pressure == global.ParticlePressure)
                                hydrolysed = supply.Withdrawal(particles);
                        }

                        processing[patch.ID] = new OrganicReservoir.Processing(exuded, hydrolysed);
                        var a = Select(focal, count, food, sugar, particles);
                        var b = Select(rival, other, competitorFood, competitorSugar);
                        release[patch.ID] = new OrganicReservoir.Stock(input + a.Release.Dissolved +
                            b.Release.Dissolved, snow + a.Release.Particulate + b.Release.Particulate);
                        var change = OrganicReservoir.Advance(column, opening, release, OrganicReservoir.Reference,
                            consumption, processing)[0];
                        yield return new UptakeRound(seed, treatment, share, mixed, round, glucose, input,
                            a, b, change, snow, primary, particles);

                        patch.CurrentSnapshot.OrganicMatter = change.Closing;
                        count = a.Selected;
                        other = b.Selected;
                    }
                }
            }
        }

        Consumer Select(MicrobeSpecies cell, double previous, float dom, float sugar, float particleFood = 0)
        {
            float cost = MichePopulation.CalculateIndividualCost(cell, patch.Biome, cache);
            double capacity = PopulationDynamics.Capacity(dom + sugar + particleFood, cost);
            var energy = cache.GetEnergyBalanceForSpecies(cell, patch.Biome);
            return new Consumer(previous, dom, sugar, cost, capacity, PopulationDynamics.Advance(previous, capacity),
                energy.FinalBalanceStationary,
                OrganicMatterFlux.Estimate(previous, capacity, 0, cell.BiomassPerCell, OrganicMatterFlux.Reference));
        }
    }

    // Replay one accepted producer at the surface of a three-layer column. Deeper layers
    // have no residents. Reset every inventory at the start of each independent history.
    internal static IEnumerable<ColumnTrial> RunColumns(List<Recovery> recovery, List<OrganicTrial> material)
    {
        OrganicReservoir.Site[] sites =
        [
            new(0, 0, 0, 200, [1]),
            new(1, 0, 200, 1000, [0, 2]),
            new(2, 0, 1000, 4000, [1]),
        ];

        var rates = OrganicReservoir.Reference;
        (string Name, OrganicReservoir.Rates Rates)[] treatments =
        [
            ("Reference", rates),
            ("Closed", rates with { Diffusion = 0, Sinking = 0 }),
            ("NoPrimordial", rates),
            ("NoDiffusion", rates with { Diffusion = 0 }),
            ("NoSinking", rates with { Sinking = 0 }),
            ("NoLoss", rates with { DissolvedLoss = 0, ParticleLoss = 0 }),
            ("Sterile", rates),
            ("Pulse", rates),
        ];

        var opening = new Dictionary<int, OrganicReservoir.Stock>();
        var release = new Dictionary<int, OrganicReservoir.Stock>();
        foreach (var (name, treatment) in treatments)
        {
            foreach (var trial in material)
            {
                if (trial.Treatment != "Reference")
                    continue;

                var step = recovery[trial.RecoveryIndex];
                if (step.Round == 1)
                {
                    foreach (var site in sites)
                    {
                        opening[site.ID] = name is "NoPrimordial" or "Pulse" ?
                            default : OrganicReservoir.Primordial;
                    }
                }

                release[0] = name == "Sterile" || (name == "Pulse" && step.Round > 1) ?
                    default : new OrganicReservoir.Stock(trial.Flux.Dissolved, trial.Flux.Particulate);
                var changes = OrganicReservoir.Advance(sites, opening, release, treatment);
                foreach (var change in changes)
                    opening[change.Patch] = change.Closing;

                yield return new ColumnTrial(trial.RecoveryIndex, name, treatment, changes);
            }
        }
    }

    // Vary one assumption at a time on exactly the same demographic history. Fixed rivals
    // and grazers in the recovery experiment do not contribute additional material.
    private static void MeasureOrganicMatter(List<OrganicTrial> trials, int index, Recovery step, double mass)
    {
        var rates = OrganicMatterFlux.Reference;
        Measure("Reference", rates);
        Measure("MortalityOnly", rates with { Turnover = 0, Leakage = 0 });
        Measure("NoTurnover", rates with { Turnover = 0 });
        Measure("FastTurnover", rates with { Turnover = 0.30 });
        Measure("CleanCatch", rates with { Ingestion = 1 });
        Measure("MessyCatch", rates with { Ingestion = 0.4 });
        Measure("MoreSoluble", rates with { Soluble = 0.70 });

        void Measure(string treatment, OrganicMatterFlux.Rates assumptions)
        {
            trials.Add(new OrganicTrial(index, treatment, assumptions, OrganicMatterFlux.Estimate(step.Opening,
                step.Capacity, step.Killed, mass, assumptions)));
        }
    }

    private static MicrobeSpecies CreateCell(uint id, Design design)
    {
        var parameters = SimulationParameters.Instance;
        var cell = new MicrobeSpecies(id, "Calibration", $"cell{id}")
        {
            MembraneType = parameters.GetMembrane("single"),
            Morphology = new MorphologySettings(0, 0, 0, design.Volume - 100, TransportChange: design.Transport,
                OrganicShare: design.Organic, HydrolaseShare: design.Hydrolases),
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

    internal readonly record struct Cohort(float Cost, double Limit, float Energy, double Capacity, double Selected,
        bool Refuge, float Avoidance, double Killed, float Biomass);

    internal sealed record Trial(long Seed, string Axis, string Variant, int Opening, float Glucose, float Iron,
        int Grazer, int Density, float Available, Cohort Test, Cohort Control, double Final, double ControlFinal,
        double TestLoss, double ControlLoss, double GrazerEnergy, double YieldPerBiomass, int TestOpening);

    internal sealed record Hunt(long Seed, int Volume, int Prey, int Hunters, bool Linear, double Yield,
        double Killed, double Energy, double Limit, float Cost, double Capacity, double Selected);

    internal sealed record Specialist(long Seed, int Volume, string Form, int Prey, float Stock, int Aggression,
        int Hunters, double Killed, float Biomass, double Food, double Glucose, float Cost, double Capacity);

    internal sealed record Diet(long Seed, int Volume, string Form, int Prey, int Aggression, bool Withdraw,
        int Round, double Opening, double Killed, double Food, double Glucose, float Cost, double Capacity,
        double Selected);

    internal sealed record Invasion(long Seed, int Transport, float Supply, int Renewal, bool Rare, int Round,
        float Stock, float Available, double Consumed, double Opening, double Resident, float Energy, float Other,
        float Cost, float OtherCost, double Capacity, double OtherCapacity, double Selected, double OtherSelected);

    internal sealed record Consumer(double Opening, float Organic, float Glucose, float Cost, double Capacity,
        double Selected, float StationaryBalance, OrganicMatterFlux Release);

    internal sealed record UptakeRound(long Seed, string Treatment, int Share, bool Mixed, int Round, float Glucose,
        double Input, Consumer Focal, Consumer Rival, OrganicReservoir.Balance Balance, double Snow, double Primary,
        float ParticleFood);

    internal sealed record ColumnTrial(int RecoveryIndex, string Treatment, OrganicReservoir.Rates Rates,
        OrganicReservoir.Balance[] Changes);

    internal sealed record OrganicTrial(int RecoveryIndex, string Treatment, OrganicMatterFlux.Rates Rates,
        OrganicMatterFlux Flux);

    internal sealed record Recovery(long Seed, int Initial, int Size, int Competitors, int Grazers, int Shortage,
        int Round, float Stock, double Opening, float Energy, float Cost, double Capacity, double Killed,
        double Selected);

    private sealed record Design(int Volume = 100, int Transport = 0, int Quality = 0, int Bias = 0, int Size = 1,
        bool Compact = false, float IronShare = -1, int Organic = 0, int Hydrolases = 0);
}
