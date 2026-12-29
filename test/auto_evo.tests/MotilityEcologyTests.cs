using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using AutoEvo;
using GdUnit4;
using Godot;
using static GdUnit4.Assertions;
using static SimulationCacheTestFixtures;
using Environment = System.Environment;

/// <summary>
///   Compare a fixed community using the old common crawl conversion and the gameplay
///   split between foraging and pursuit. The conversion panel also varies the food score.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class MotilityEcologyTests
{
    // Rounded outwards from the raw estimate / travel range with ample ATP.
    private const float Low = 0.013f;
    private const float High = 0.034f;
    private const double Opening = 100;

    [TestCase("Seafloor")]
    [TestCase("Vents")]
    [TestCase("Epipelagic")]
    public void CompareEcology(string habitat)
    {
        var world = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 }).GameWorld;
        var patch = world.Map.Patches.Values.First(p => p.BiomeType == Enum.Parse<BiomeType>(habitat));
        world.Map.CurrentPatch = patch;
        patch.Biome.ModifyLongTermCondition(Compound.Glucose, new BiomeCompoundProperties { Amount = 1, Density = 1 });
        patch.Biome.ModifyLongTermCondition(Compound.Oxygen, new BiomeCompoundProperties { Ambient = 0.2f });
        string? panel = Environment.GetEnvironmentVariable("THRIVE_MOTILITY_TRIALS");
        bool conversion = panel == "conversion";
        bool full = conversion || panel is "predation-update" or "injector-update" or "atp-update" or
            "wound-update" or "current-update";
        var deaths = new Dictionary<(string Hunter, string Weapon, string Prey), double>();
        string[] motors = full ? ["passive", "crawl1", "crawl2", "crawl5", "Monotrichous", "mixed"] :
            ["crawl2", "Monotrichous"];
        foreach (string motor in motors)
        {
            foreach (string diet in new[] { "glucose", "rusticyanin", "chemoSynthesizingProteins", "depletion" })
            {
                Compare(motor, Design(world, patch, 2, motor, diet), Design(world, patch, 3, "Monotrichous", diet),
                    diet, null);
            }

            string[] weapons = ["engulf", "cytotoxin", "both", "macrolide", "bold", "defended", "injector"];
            foreach (string weapon in weapons)
            {
                var hunter = Design(world, patch, 2, motor, weapon);
                foreach (string prey in motors)
                {
                    var target = Design(world, patch, 3, prey, weapon switch
                    {
                        "defended" => "armed",
                        "bold" => "boldPrey",
                        _ => "prey",
                    });
                    Compare(motor, hunter, target, weapon, prey);
                }
            }
        }

        const string swimmer = "Monotrichous";
        const string crawler = "crawl2";
        if (habitat != "Epipelagic")
        {
            // Compare actual allocations. Before calibration the handling curve erased the
            // difference between almost every pair, even when their attack scores differed.
            double catchSlow = deaths[(swimmer, "engulf", crawler)];
            AssertThat(deaths[(crawler, "engulf", crawler)]).IsGreater(0.0).IsLess(catchSlow / 10);
            AssertThat(deaths[(swimmer, "engulf", swimmer)]).IsGreater(0.0).IsLess(catchSlow / 2);
            foreach (string prey in motors)
            {
                AssertThat(deaths[(swimmer, "injector", prey)]).IsGreater(deaths[(crawler, "injector", prey)]);
            }
        }

        foreach (string motor in motors)
        {
            // A mobile target can break contact before the second strike. Compare an
            // unprotected swimmer even with the damage reduction of an attached crawler.
            AssertThat(deaths[(motor, "injector", swimmer)]).IsLess(deaths[(motor, "injector", crawler)]);
            if (full)
                AssertThat(deaths[(motor, "injector", swimmer)]).IsLess(deaths[(motor, "injector", "passive")]);
        }

        void Compare(string motor, MicrobeSpecies first, MicrobeSpecies second, string role, string? prey)
        {
            foreach (var resident in patch.SpeciesInPatch.Keys.ToList())
                patch.RemoveSpecies(resident);

            AssertThat(patch.AddSpecies(first, Opening)).IsTrue();
            AssertThat(patch.AddSpecies(second, Opening)).IsTrue();
            var control = Measure(6);
            var result = Measure(conversion ? SurfaceActivity.PredationSpeedScale : null, record: true);
            if ((prey == null && !conversion) || (SurfaceActivity.Estimate(first, patch.Biome).Crawling == 0 &&
                SurfaceActivity.Estimate(second, patch.Biome).Crawling == 0))
            {
                AssertThat(result.Equals(control)).IsTrue();
            }

            GD.Print(prey == null ? "MotilityFood " : "MotilityAttack ", JsonSerializer.Serialize(new
            {
                PredationMotilityTests.InjectorVersion, Habitat = habitat, Motor = motor, Role = role, Prey = prey,
                Control = control, Trial = result,
                Lower = conversion ? Measure(Low) : null,
                Upper = conversion ? Measure(High) : null,
            }));

            object Measure(float? scale, bool record = false)
            {
                var cache = new SimulationCache(world.WorldSettings) { CrawlSpeedScaleOverride = scale };
                var site = new CladeCommunity(patch, cache, CladeRules.For(world)!, world.AutoEvoGlobalCache);
                foreach (var compound in HabitatResources.Compounds)
                    site.Supply[compound] = 1;

                site.Add(first, first, Opening);
                site.Add(second, second, Opening);
                site.Allocate();
                AssertThat(site.Cells[0].Capacity).IsGreater(0.0);
                AssertThat(site.Cells[1].Capacity).IsGreater(0.0);
                if (role == "injector")
                {
                    var hunt = site.Cells[0].Injector!;
                    AssertThat(hunt.ATPPerSecond).IsEqualApprox((float)(0.25 * hunt.ShotsPerSecond), 1e-6f);
                    AssertThat(site.Cells[1].Killed).IsEqual(site.Cells[1].InjectorKills);
                    AssertThat(site.Cells[1].Killed).IsLessEqual(site.Cells[1].ExposedPopulation);
                }

                if (record && prey != null)
                    deaths.Add((motor, role, prey), site.Cells[1].Killed);

                return prey == null ? Food(world, patch, cache, site, first, role) :
                    Attack(patch, cache, site, first, second);
            }
        }
    }

    [TestCase]
    public void EngulfmentAndInjectionShareTheSupportedPrey()
    {
        var world = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 }).GameWorld;
        var patch = world.Map.Patches.Values.First(p => p.BiomeType == BiomeType.Seafloor);
        world.Map.CurrentPatch = patch;
        patch.Biome.ModifyLongTermCondition(Compound.Glucose, new BiomeCompoundProperties { Amount = 1, Density = 1 });
        patch.Biome.ModifyLongTermCondition(Compound.Oxygen, new BiomeCompoundProperties { Ambient = 0.2f });
        var grazer = Design(world, patch, 2, "Monotrichous", "engulf");
        var injector = Design(world, patch, 3, "Monotrichous", "injector");
        var prey = Design(world, patch, 4, "passive", "prey");
        var cache = new SimulationCache(world.WorldSettings);
        var site = new CladeCommunity(patch, cache, CladeRules.For(world)!, world.AutoEvoGlobalCache);
        foreach (var compound in HabitatResources.Compounds)
            site.Supply[compound] = 1;

        site.Add(grazer, grazer, Opening);
        site.Add(injector, injector, Opening);
        site.Add(prey, prey, 1500);
        site.Allocate();

        var victim = site.Cells[2];
        double stock = victim.ExposedPopulation;
        AssertThat(stock).IsGreater(0.0).IsLess(victim.Opening).IsEqual(victim.Capacity);
        AssertThat(victim.InjectorKills).IsGreater(0.0).IsLess(victim.Killed);
        AssertThat(victim.Killed).IsLessEqual(stock);

        // Both modes lose the same fraction of their opening claims to repeated encounters.
        var supply = ResourceSupply.FromPrey(prey, stock);
        float attack = cache.GetPredationScore(grazer, prey, patch.Biome);
        double pool = supply.ExposedBiomass;
        if (cache.GetPredationScore(grazer, injector, patch.Biome) > 0)
            pool += ResourceSupply.FromPrey(injector, site.Cells[1].ExposedPopulation).ExposedBiomass;

        double ordinary = Opening * supply.HuntingLimit(cache.GetBaseHexSizeForSpecies(grazer), pool, attack, false) *
            PredationEffectivenessPressure.HandlingFactor(grazer, prey, patch, cache) / supply.PreyBiomass;
        double strikes = Opening * site.Cells[1].Injector!.Against(prey).Kills * stock / victim.Opening;
        double share = victim.InjectorKills / strikes;
        AssertThat(share).IsGreater(0.0).IsLess(1.0);

        // ResourceCompetition stores the grazer's energy award as a float before applying the used fraction.
        float awardedEnergy = (float)(ordinary * share * supply.EnergyPerKill);
        AssertThat(victim.Killed - victim.InjectorKills)
            .IsEqualApprox(awardedEnergy * site.Cells[0].UsedFraction / supply.EnergyPerKill, 1e-5);
    }

    [TestCase]
    public void MovementLimitedHunterCanFireWithoutFundingDivision()
    {
        var world = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 }).GameWorld;
        var patch = world.Map.Patches.Values.First(p => p.BiomeType == BiomeType.Seafloor);
        patch.Biome.ModifyLongTermCondition(Compound.Glucose, new BiomeCompoundProperties { Amount = 1, Density = 1 });
        patch.Biome.ModifyLongTermCondition(Compound.Oxygen, new BiomeCompoundProperties { Ambient = 0.2f });
        var hunter = PredationMotilityTests.Design("flagellum", true);
        GameWorld.SetSpeciesInitialTolerances(hunter, world.Map, patch, world.WorldSettings);
        hunter.OnEdited();
        var prey = Design(world, patch, 3, "passive", "prey");
        var cache = new SimulationCache(world.WorldSettings);
        var site = new CladeCommunity(patch, cache, CladeRules.For(world)!, world.AutoEvoGlobalCache);
        foreach (var compound in HabitatResources.Compounds)
            site.Supply[compound] = 1;

        site.Add(hunter, hunter, Opening);
        site.Add(prey, prey, Opening);
        site.Allocate();
        var carrier = site.Cells[0];
        var victim = site.Cells[1];
        var hunt = carrier.Injector!;
        AssertThat(hunt.ShotsPerSecond).IsGreater(0.0);
        AssertThat(carrier.MotorPower).IsGreater(0.0f).IsLess(1.0f);
        AssertThat(carrier.Movement.Paid(hunt.ATPPerSecond) + hunt.ATPPerSecond)
            .IsEqualApprox(carrier.Movement.Available, 1e-7);
        AssertThat(carrier.NetATP).IsLess(0.0);
        AssertThat(carrier.Fitness).IsEqual(0.0);
        AssertThat(carrier.Capacity).IsEqual(0.0);
        AssertThat(carrier.PreySupport).IsEqual(0.0);
        AssertThat(victim.InjectorKills).IsGreater(0.0).IsLessEqual(victim.ExposedPopulation);
        AssertThat(victim.Unrecovered).IsEqual(victim.InjectorKills);

        // Removing the glucose also removes the independent source for those shots.
        // A potential meal cannot bootstrap its own capture at zero reproductive fitness.
        patch.Biome.ModifyLongTermCondition(Compound.Glucose, default);
        var empty = new CladeCommunity(patch, new SimulationCache(world.WorldSettings), CladeRules.For(world)!,
            world.AutoEvoGlobalCache);
        foreach (var compound in HabitatResources.Compounds)
            empty.Supply[compound] = 1;

        empty.Add(hunter, hunter, Opening);
        empty.Add(prey, prey, Opening);
        empty.Allocate();
        AssertThat(empty.Cells[1].ExposedPopulation).IsGreater(0.0);
        AssertThat(empty.Cells[1].InjectorKills).IsEqual(0.0);
    }

    [TestCase]
    public void EngulfmentUsesIndependentLocalMotorBudgetsWithoutChangingCachedTravel()
    {
        var world = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 }).GameWorld;
        var patch = world.Map.Patches.Values.First(p => p.BiomeType == BiomeType.Seafloor);
        var hunter = Design(world, patch, 2, "Monotrichous", "engulf");
        var prey = Design(world, patch, 3, "Monotrichous", "prey");
        var cache = new SimulationCache(world.WorldSettings);
        float original = cache.GetPredationScore(hunter, prey, patch.Biome);
        float travel = cache.GetSpeedForSpecies(hunter, patch.Biome);
        float full = cache.GetPredationScore(hunter, prey, patch.Biome, true, (1, 1));
        float partial = new PredationMovement(0.5, 1).Power();
        AssertThat(cache.GetPredationScore(hunter, prey, patch.Biome, true, (partial, 1))).IsLess(full);
        AssertThat(cache.GetPredationScore(hunter, prey, patch.Biome, true, (1, partial))).IsGreater(full);
        AssertBits(cache.GetPredationScore(hunter, prey, patch.Biome, true, (1, 1)), full);
        AssertBits(cache.GetPredationScore(hunter, prey, patch.Biome), original);
        AssertBits(cache.GetSpeedForSpecies(hunter, patch.Biome), travel);
    }

    internal static MicrobeSpecies Design(GameWorld world, Patch patch, uint id, string motor, string role)
    {
        // Supply respiratory iron to both participants in attack trials. With only
        // cytoplasmic glycolysis a lone flagellum can exhaust the prey's entire budget.
        bool forager = role is "glucose" or "rusticyanin" or "chemoSynthesizingProteins" or "depletion";
        var cell = CreateMicrobe(id, role, "single", "cytoplasm");
        if (!forager || role == "rusticyanin")
            cell.Organelles.Add(CreateOrganelle("rusticyanin", new Hex(4, 0)));
        if (role == "chemoSynthesizingProteins")
            cell.Organelles.Add(CreateOrganelle(role, new Hex(4, 0)));
        if (role is "cytotoxin" or "injector")
            cell.Organelles.Add(CreateOrganelle("peptidoglycan", new Hex(8, 0)));
        if (role == "injector")
            cell.Organelles.Add(CreateOrganelle("contractileInjector", new Hex(12, 0)));
        if (role is not ("injector" or "prey" or "armed" or "boldPrey"))
            cell.Morphology = new MorphologySettings(0, 0, 0, 300);
        if (role is "cytotoxin" or "both" or "macrolide" or "armed")
        {
            var toxin = role == "macrolide" ? ToxinType.Macrolide : ToxinType.Cytotoxin;
            var weapon = CreateOrganelle("oxytoxyProteins", new Hex(0, -4),
                ToxinUpgradeNames.ToxinNameFromType(toxin));
            weapon.ModifiableUpgrades!.CustomUpgradeData = new ToxinUpgrades(toxin, 0);
            cell.Organelles.Add(weapon);
        }

        // A less fearful prey can retaliate, reducing the hunter's effective engulfment score.
        if (role is "armed" or "boldPrey")
            cell.ModifiableBehaviour.Fear = 50;

        cell.Foraging = role == "depletion" ? ForagingStrategy.Depletion : ForagingStrategy.Generalist;
        MotilityConversionTests.Equip(cell, motor);
        GameWorld.SetSpeciesInitialTolerances(cell, world.Map, patch, world.WorldSettings);
        cell.OnEdited();
        return cell;
    }

    private static object Food(GameWorld world, Patch patch, SimulationCache cache, CladeCommunity site,
        MicrobeSpecies cell, string diet)
    {
        var budget = site.Cells[0];
        var global = world.AutoEvoGlobalCache;
        var transport = new NutrientUptake(cell.MembraneType.ResourceAbsorptionFactor *
            cache.GetPhysiology(cell).UptakeFactor, cell.Organelles.BacterialGeometry);
        var costs = cache.GetTotalReproductionCost(cell);
        var search = ForagingEstimate.For(cell, CladeRules.For(world)!.Foraging, site.Resources,
            transport, costs[Compound.Ammonia], costs[Compound.Phosphates]);
        var chunk = diet == "rusticyanin" ? global.SmallIronChunkPressure : global.SmallSulfurChunkPressure;
        return new
        {
            Speed = cache.GetSpeedForSpecies(cell, patch.Biome),
            Glucose = cache.GetPressureScore(global.GlucoseCloudPressure, patch, cell),
            Nitrogen = cache.GetPressureScore(global.AmmoniaPressure, patch, cell),
            Phosphorus = cache.GetPressureScore(global.PhosphatePressure, patch, cell),
            Chunk = diet is "rusticyanin" or "chemoSynthesizingProteins" &&
                patch.Biome.Chunks.ContainsKey(chunk.ChunkType) ?
                cache.GetPressureScore(chunk, patch, cell) : 0,
            search.Movement, search.Ammonia, search.Phosphate, search.Relocation,
            Failure = budget.Failure.ToString(), budget.NetATP, budget.Fitness, budget.Primary,
            budget.Food, budget.Capacity, budget.SelectionRate,
            GlucoseSupport = site.Awards.Where(a => a.Cell == budget && a.Supply.Compound == Compound.Glucose)
                .Sum(a => a.Density * budget.UsedFraction),
            ChunkSupport = site.Awards.Where(a => a.Cell == budget && a.Supply.Chunk != null)
                .Sum(a => a.Density * budget.UsedFraction),
        };
    }

    private static object Attack(Patch patch, SimulationCache cache, CladeCommunity site, MicrobeSpecies hunter,
        MicrobeSpecies target)
    {
        var budget = site.Cells[0];
        var victim = site.Cells[1];
        float attack = cache.GetPredationScore(hunter, target, patch.Biome);
        AssertBits(cache.GetPredationScore(hunter, target, patch.Biome, false), attack);
        return new
        {
            HunterSpeed = cache.GetPredationSpeed(hunter, patch.Biome),
            PreySpeed = cache.GetPredationSpeed(target, patch.Biome),
            Attack = attack, HunterKilled = budget.Killed, Failure = budget.Failure.ToString(),
            PreyFailure = victim.Failure.ToString(), budget.NetATP, budget.Fitness,
            budget.PreySupport, budget.Capacity, budget.SelectionRate, victim.Killed,
            victim.InjectorKills, victim.Survivors,
        };
    }
}
