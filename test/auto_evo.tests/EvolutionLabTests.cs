using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using AutoEvo;
using GdUnit4;
using static GdUnit4.Assertions;

/// <summary>
///   Checks the lab archive against the live world and exercises another generation after reload.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class EvolutionLabTests
{
    [TestCase]
    public void SulfurTreatmentChangesOnlyAnExtantStarterOnce()
    {
        var world = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 }).GameWorld;
        var player = (MicrobeSpecies)world.PlayerSpecies;
        int count = player.Organelles.Count;
        double population = player.Population;
        AssertThat(EvolutionCalibration.TryAdaptation(world, 2, "SulfurAdapted")).IsFalse();
        AssertThat(EvolutionCalibration.TryAdaptation(world, 4, "SulfurAdapted")).IsFalse();
        player.Population = 0;
        AssertThat(EvolutionCalibration.TryAdaptation(world, 3, "SulfurAdapted")).IsFalse();
        player.Population = population;
        AssertThat(EvolutionCalibration.TryAdaptation(world, 3, "SulfurAdapted")).IsTrue();
        AssertThat(EvolutionCalibration.TryAdaptation(world, 3, "SulfurAdapted")).IsFalse();
        AssertThat(player.Organelles.Count).IsEqual(count + 1);
        AssertThat(player.Population).IsEqual(population);
    }

    [TestCase]
    public void InvasionTracksBothLineagesAndExternalFeed()
    {
        var rows = EvolutionCalibration.RunInvasions(101);
        AssertThat(rows.Count).IsEqual(216);
        foreach (var trace in rows.GroupBy(r => (r.Supply, r.Renewal, r.Rare)))
        {
            AssertThat(trace.Count()).IsEqual(12);
            var first = trace.First();
            AssertThat(first.Stock).IsEqual(first.Supply);
            AssertThat(first.Opening).IsEqual(first.Rare ? 25L : 1000L);
            AssertThat(first.Resident).IsEqual(first.Rare ? 1000L : 25L);
            foreach (var (previous, current) in trace.Zip(trace.Skip(1)))
            {
                AssertThat(current.Opening).IsEqual(previous.Selected);
                AssertThat(current.Resident).IsEqual(previous.OtherSelected);
                AssertThat(current.Stock <= first.Supply).IsTrue();
                AssertThat(current.Energy + current.Other <= current.Available * 1.00001).IsTrue();
            }

            if (first.Renewal == 100)
            {
                AssertThat(trace.Last().Stock).IsEqual(first.Supply);
            }
            else
            {
                AssertThat(trace.Last().Stock < first.Supply).IsTrue();
            }
        }
    }

    [TestCase]
    public void WithdrawalFollowsPairedHuntersWithReplenishedPrey()
    {
        var diets = new List<EvolutionCalibration.Diet>();
        EvolutionCalibration.RunSpecialists(101, diets);
        AssertThat(diets.Count).IsEqual(1152);
        AssertThat(diets.Any(r => r.Withdraw && r.Selected > 0 && r.Round == 8)).IsTrue();
        foreach (var row in diets)
        {
            if (row.Withdraw)
                AssertThat(row.Glucose).IsEqual(0.0);

            if (row.Withdraw && row.Volume == 2 && row.Form == "Chain")
                AssertThat(row.Selected).IsEqual(row.Opening / 4);
        }
    }

    [TestCase]
    public void RecoveryTracksShortagesWithoutResurrectionOrHuntingProtectedChains()
    {
        var organic = new List<EvolutionCalibration.OrganicTrial>();
        var rows = EvolutionCalibration.RunRecovery(101, organic);
        AssertThat(organic.Count).IsEqual(7 * rows.Count);
        var columns = EvolutionCalibration.RunColumns(rows, organic).ToList();
        AssertThat(columns.Count).IsEqual(8 * rows.Count);
        AssertThat(columns.Where(c => c.Treatment == "Closed").All(c =>
            c.Changes[2].Closing.Particulate == 0)).IsTrue();
        AssertThat(columns.Any(c => c.Treatment == "NoPrimordial" && c.Changes[2].Closing.Particulate > 0))
            .IsTrue();
        AssertThat(columns.Where(c => c.Treatment == "Sterile").All(c =>
            c.Changes.All(b => b.Release == default && b.Closing.Particulate == 0))).IsTrue();
        foreach (var trial in organic)
        {
            var step = rows[trial.RecoveryIndex];
            var flux = trial.Flux;
            if (step.Opening == 0)
                AssertThat(flux.Dissolved + flux.Particulate).IsEqual(0.0);

            if (trial.Treatment == "CleanCatch" || step.Size == 3)
                AssertThat(flux.GrazingResidue).IsEqual(0.0);
        }

        AssertThat(rows.Count).IsEqual(576);
        AssertThat(rows.Any(r => r.Killed > 0)).IsTrue();
        AssertThat(rows.Any(r => r.Selected is > 0 and < 0.1)).IsTrue();
        AssertThat(rows.Any(r => r.Shortage > 0 && r.Round > r.Shortage && r.Selected > r.Opening)).IsTrue();
        double previous = 0;
        foreach (var row in rows)
        {
            AssertThat(row.Opening).IsEqual(row.Round == 1 ? row.Initial : previous);
            AssertThat(row.Killed).IsBetween(0.0, row.Opening);
            if (row.Grazers == 0 || row.Size == 3)
                AssertThat(row.Killed).IsEqual(0L);

            if (row.Opening == 0)
                AssertThat(row.Selected).IsEqual(0L);

            previous = row.Selected;
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ControlledCompetitionsConserveSupplyAndReproduceFeedingWindows(bool swimmingGrazers)
    {
        var trials = EvolutionCalibration.Run(101, 2,
            swimmingGrazers ? SimulationCacheTestFixtures.ConfigureSwimmingGrazer : null);
        foreach (var trial in trials)
        {
            AssertThat(trial.Axis == "Transport").IsFalse();
            AssertThat(trial.Test.Energy + trial.Control.Energy).IsLessEqual(trial.Available + 0.01f);
            AssertThat((double)trial.Test.Energy).IsLessEqual(trial.Test.Limit + 0.01);
            AssertThat((double)trial.Control.Energy).IsLessEqual(trial.Control.Limit + 0.01);
            AssertThat(trial.Test.Killed).IsBetween(0.0, trial.TestOpening);
            AssertThat(trial.Control.Killed).IsBetween(0.0, trial.Opening);
            if (trial.Grazer == 0 || trial.Test.Refuge)
                AssertThat(trial.TestLoss).IsEqual(0L);

            double eaten = trial.TestLoss * trial.Test.Biomass + trial.ControlLoss * trial.Control.Biomass;
            AssertThat(System.Math.Abs(trial.GrazerEnergy - trial.YieldPerBiomass * eaten)).IsLess(0.001);
            if (trial.Axis != "Supply")
                continue;

            AssertThat(trial.Test == trial.Control).IsTrue();
            AssertThat(trial.Final).IsEqual(trial.ControlFinal);
        }

        var crowded = trials.Where(t => t.Axis == "Chain" && t.Grazer == 5 &&
            t.Density == 200 && t.Opening == 1000 && t.Glucose == 6);
        AssertThat(crowded.Single(t => t.Variant == "3").Test.Refuge).IsFalse();
        AssertThat(crowded.Single(t => t.Variant == "4").Test.Refuge).IsTrue();
        AssertThat(crowded.Single(t => t.Variant == "5").Test.Capacity).IsGreater(0L);

        var protectedChain = crowded.Single(t => t.Variant == "4");
        var sparse = trials.Single(t => t.Axis == "Chain" && t.Variant == "4" && t.Grazer == 5 &&
            t.Density == 5 && t.Opening == 1000 && t.Glucose == 6);
        AssertThat(sparse.Control.Killed).IsGreater(0L).IsLess(protectedChain.Control.Killed);
        AssertThat(crowded.Single(t => t.Variant == "3").Test.Killed).IsGreater(0L);

        // Only sustained pursuit makes protection worth the physical costs of the chain.
        if (swimmingGrazers)
        {
            AssertThat(protectedChain.Final).IsGreater(protectedChain.ControlFinal);
        }
        else
        {
            AssertThat(protectedChain.Final).IsLess(protectedChain.ControlFinal);
        }

        var matched = trials.Single(t => t.Axis == "Matched" && t.Variant == "4" &&
            t.Grazer == 0 && t.Opening == 100 && t.Glucose == 6);
        AssertThat(matched.TestOpening).IsEqual(4 * matched.Opening);
        var ore = trials.Single(t => t.Axis == "Breadth" && t.Opening == 1000 && t.Iron == 1 && t.Variant == "Iron");
        AssertThat(ore.Test.Energy + ore.Control.Energy).IsGreater(0.0f).IsLessEqual(600.01f);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void HunterYieldCannotAlterPhysicalCatchesOrSupportUnlimitedGrowth(bool swimmingGrazers)
    {
        var trials = EvolutionCalibration.RunHunts(101,
            swimmingGrazers ? SimulationCacheTestFixtures.ConfigureSwimmingGrazer : null);
        AssertThat(trials.Count).IsEqual(144);
        foreach (var group in trials.GroupBy(t => (t.Volume, t.Prey, t.Hunters, t.Linear)))
        {
            var low = group.Single(t => t.Yield == 0.32);
            var high = group.Single(t => t.Yield == ResourceSupply.EnergyPerBiomass);
            AssertThat(high.Killed).IsEqual(low.Killed);
            AssertThat(high.Killed).IsBetween(0.0, high.Prey);
            AssertThat(high.Energy).IsLessEqual(high.Limit + 0.001);
            AssertThat(System.Math.Abs(high.Killed * high.Yield - high.Energy)).IsLess(0.001);
        }

        var current = trials.Where(t => !t.Linear && t.Yield == ResourceSupply.EnergyPerBiomass);
        AssertThat(current.Any(t => t.Prey == 10000 && t.Selected > t.Hunters)).IsEqual(swimmingGrazers);
        AssertThat(current.All(t => t.Prey != 100 || t.Selected < t.Hunters)).IsTrue();
    }

    [TestCase]
    public void SpecialistHuntsRespectSizeAndDisplaceIndependentFood()
    {
        var rows = EvolutionCalibration.RunSpecialists(101);
        AssertThat(rows.Count).IsEqual(144);
        AssertThat(rows.All(t => t.Killed <= t.Prey)).IsTrue();
        AssertThat(rows.Where(t => t.Volume == 2 && t.Form == "Chain")
            .All(t => t.Killed == 0 && t.Food == 0)).IsTrue();
        AssertThat(rows.Any(t => t.Form == "Chain" && t.Volume == 5 && t.Killed > 0)).IsTrue();

        var rich = rows.Where(t => t.Volume == 2 && t.Form == "Single" && t.Prey == 30000 && t.Stock == 6);
        var normal = rich.Single(t => t.Aggression == 100);
        var hunter = rich.Single(t => t.Aggression == 400);
        AssertThat(hunter.Food).IsGreater(normal.Food);
        AssertThat(hunter.Glucose).IsLess(normal.Glucose);
    }

    [TestCase]
    public void PreyBiomassIsRecordedBeforeTheParentMutates()
    {
        var world = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 32 }).GameWorld;
        var prey = (MicrobeSpecies)world.PlayerSpecies;
        float before = prey.BiomassPerCell;
        var ledger = new PopulationAccounting();
        var supply = ResourceSupply.FromPrey(prey, 100);
        ledger.Sources.Add(new PopulationAccounting.Source(1, 0, "PredationEffectivenessPressure", supply));

        prey.Morphology = new MorphologySettings(0, 0, 0, 200);
        prey.OnEdited();
        AssertThat(prey.BiomassPerCell).IsGreater(before);
        var budget = JsonSerializer.SerializeToElement(ledger.Budgets.Single());
        AssertThat(budget.GetProperty("Hunt").GetProperty("Biomass").GetSingle()).IsEqual(before);
    }

    [TestCase]
    public void PopulationLabelsDistinguishLocalAndMeanDensity()
    {
        var cell = new MicrobeSpecies(1, "Test", "density") { ColonySize = 5 };
        AssertThat(MicrobePopulation.Density(100).TranslationKey).IsEqual("MICROBE_CELL_DENSITY");
        AssertThat(MicrobePopulation.Mean(100).TranslationKey).IsEqual("MICROBE_MEAN_DENSITY");
        AssertThat(MicrobePopulation.Global(cell, 100)).IsEqual(MicrobePopulation.Mean(100).ToString());
    }

    [TestCase]
    public void DecompositionRequiresInvestmentAndCannotRecycleAFinitePulseForever()
    {
        var trials = EvolutionCalibration.RunUptake(101, true).ToList();
        AssertThat(trials.Count).IsEqual(5 * 3 * 2 * 24);
        AssertThat(trials.Where(t => t.Share == 0).All(t => t.ParticleFood == 0)).IsTrue();
        AssertThat(trials.Any(t => t.Treatment == "Snow" && t.Share == 5 && t.ParticleFood > 0)).IsTrue();
        foreach (var history in trials.Where(t => t.Treatment is "Pulse" or "SnowShutdown")
                     .GroupBy(t => (t.Treatment, t.Share, t.Mixed)))
        {
            // Withdrawal leaves a decaying reservoir. Even a sparse consumer can keep feeding on it.
            var densities = history.ToDictionary(t => t.Round, t => t.Focal.Selected + t.Rival.Selected);
            AssertThat(densities[24]).IsLess(densities[8] * 0.05);
            AssertThat(densities[24]).IsLess(densities[20]);
        }

        AssertThat(trials.Any(t => t.Treatment == "Exudate" && t.Primary > 0)).IsTrue();
        foreach (var row in trials)
        {
            var activity = row.Balance.Activity;
            AssertThat(System.Math.Abs(activity.Hydrolysed * ParticulateOrganicPressure.ParticleYield -
                row.ParticleFood)).IsLess(0.001);
            AssertThat(System.Math.Abs(activity.Exuded * ResourceSupply.EnergyPerBiomass -
                row.Primary / 9)).IsLess(0.001);
            if (row.Round == 1 && row.Treatment != "Soluble")
                AssertThat(row.Focal.Organic + row.Rival.Organic).IsEqual(0.0f);
        }
    }

    [TestCase]
    public void UptakeRequiresExpressionAndAnIndependentSourceForPersistence()
    {
        var trials = EvolutionCalibration.RunUptake(101).ToList();
        AssertThat(trials.Count).IsEqual(6 * 4 * 2 * 24);
        AssertThat(trials.Where(t => t.Share == 0).All(t => t.Focal.Organic == 0)).IsTrue();
        foreach (var history in trials.Where(t => t.Treatment is "Closed" or "Shutdown")
                     .GroupBy(t => (t.Treatment, t.Share, t.Mixed)))
        {
            // Withdrawal leaves a decaying reservoir. Even a sparse consumer can keep feeding on it.
            var densities = history.ToDictionary(t => t.Round, t => t.Focal.Selected + t.Rival.Selected);
            AssertThat(densities[24]).IsLess(densities[8] * 0.05);
            AssertThat(densities[24]).IsLess(densities[20]);
        }

        AssertThat(trials.Any(t => t.Round == 24 && t.Treatment == "Producer" && t.Focal.Selected > 0)).IsTrue();
        AssertThat(trials.Where(t => t.Mixed && t.Share == 5).All(t => t.Focal.Selected == t.Rival.Selected))
            .IsTrue();
        foreach (var row in trials)
        {
            double net = (double)row.Focal.Organic + row.Rival.Organic;
            AssertThat(row.Balance.Consumed).IsLessEqual(row.Balance.Opening.Dissolved * 0.5);
            AssertThat(System.Math.Abs(row.Balance.Consumed * DissolvedOrganicPressure.NetYield - net))
                .IsLess(0.001);
            if (row.Glucose == 0)
                AssertThat(row.Focal.Glucose + row.Rival.Glucose).IsEqual(0.0f);
        }
    }

    [TestCase]
    public void ImportCostsMembraneAndProteinSpaceAndSurvivesCheckpoint()
    {
        var world = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 32 }).GameWorld;
        var player = (MicrobeSpecies)world.PlayerSpecies;
        var original = player.Physiology;
        player.Morphology = player.Morphology with { OrganicShare = 5, HydrolaseShare = 5 };
        player.OnEdited();
        AssertThat(player.Physiology.MembraneLoad).IsGreater(original.MembraneLoad);
        AssertThat(player.Physiology.ProteinLoad).IsEqualApprox(original.ProteinLoad + 0.10f, 0.00001f);
        AssertThat(player.Physiology.MetabolismFactor).IsEqual(original.MetabolismFactor);

        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var archive = Path.Combine(directory.FullName, "world.bin");
            EvolutionLab.SaveWorld(world, archive);
            var loaded = EvolutionLab.LoadWorld(archive);
            AssertThat(((MicrobeSpecies)loaded.PlayerSpecies).Morphology.OrganicShare).IsEqual(5);
            AssertThat(((MicrobeSpecies)loaded.PlayerSpecies).Morphology.HydrolaseShare).IsEqual(5);
            AssertThat(((MicrobeSpecies)loaded.PlayerSpecies).Physiology.ProteinLoad)
                .IsEqualApprox(player.Physiology.ProteinLoad, 0.00001f);
            var run = EvolutionLab.Advance(loaded, 17);
            AssertThat(run.Results!.ResourceUse.OrganicBalances!.Any(b => b.Consumed > 0)).IsTrue();
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [TestCase]
    public void GlucoseFadePreservesStockUntilSelection()
    {
        var world = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 32 }).GameWorld;
        var patch = world.Map.CurrentPatch!;
        float initial = patch.Biome.ChangeableCompounds[Compound.Glucose].Density;
        EvolutionLab.FadeGlucose(world, 5);
        AssertThat(patch.Biome.ChangeableCompounds[Compound.Glucose].Density).IsEqual(initial * 0.75f);
        EvolutionLab.FadeGlucose(world, 8);
        AssertThat(patch.Biome.ChangeableCompounds[Compound.Glucose].Density).IsEqual(0.0f);
        AssertThat(patch.CurrentSnapshot.OrganicMatter == OrganicReservoir.Primordial).IsTrue();
    }

    [TestCase]
    public void ExtraPassesDoNotReplayTheInitialGlucosePulse()
    {
        var world = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 109 }).GameWorld;
        var control = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 109 }).GameWorld;
        var original = EvolutionLab.Advance(control, 17, disableThermosynthesis: true, dynamics: "p2a");
        var refined = EvolutionLab.Advance(world, 17, disableThermosynthesis: true, dynamics: "settling");
        AssertThat(refined.Results!.ResourceUse.Habitat.ExtraPasses).IsEqual(0);
        AssertThat(world.TotalPassedTime).IsEqual(control.TotalPassedTime);
        AssertThat(world.Map.CurrentPatch!.GetSpeciesDensity(world.PlayerSpecies))
            .IsEqual(control.Map.CurrentPatch!.GetSpeciesDensity(control.PlayerSpecies));
        AssertThat(refined.Results.ResourceUse.OrganicBalances!.SequenceEqual(
            original.Results!.ResourceUse.OrganicBalances!)).IsTrue();
    }

    [TestCase(0.0, 45.0)]
    [TestCase(0.8, 9.0)]
    [TestCase(1.0, 0.0)]
    public void PlayerProtectionWithholdsOnlyShortfallDebris(double strength, double expected)
    {
        var world = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 32 }).GameWorld;
        var patch = world.Map.CurrentPatch!;
        var results = new RunResults();
        var use = results.ResourceUse;
        var player = OrganicMatterFlux.Estimate(100, 20, 20, 2, OrganicMatterFlux.Reference);
        var neighbour = OrganicMatterFlux.Estimate(8, 0, 0, 1, OrganicMatterFlux.Reference);
        use.RecordRelease(patch.ID, player, true);
        use.RecordRelease(patch.ID, neighbour);

        // A larger census drop cannot recover a catch or draw on another cohort.
        AssertThat(use.ProtectPlayer(patch.ID + 1, 65, strength).Saved).IsEqual(0.0);
        var protection = use.ProtectPlayer(patch.ID, 65, strength);
        AssertThat(protection.Saved).IsBetween(expected - 1e-10, expected + 1e-10);
        AssertThat(use.ProtectPlayer(patch.ID, 65, strength).Saved).IsEqual(0.0);
        world.OnTimePassed(1, results);
        double removed = expected * player.UnitMass;
        double dom = 20 + player.Dissolved + neighbour.Dissolved - removed * 0.35;
        double pom = player.Particulate + neighbour.Particulate - removed * 0.65;
        AssertThat(patch.CurrentSnapshot.OrganicMatter.Dissolved).IsBetween(dom - 1e-10, dom + 1e-10);
        AssertThat(patch.CurrentSnapshot.OrganicMatter.Particulate).IsBetween(pom - 1e-10, pom + 1e-10);
        AssertThat(results.Accounting).IsNull();
    }

    [TestCase]
    public void ProtectedStarvationStillDeclinesToExtinction()
    {
        double living = 100;
        double released = 0;
        for (int i = 0; i < 50 && living > 0; ++i)
        {
            var use = new ResourceUse();
            var flux = OrganicMatterFlux.Estimate(living, 0, 0, 1, OrganicMatterFlux.Reference);
            use.RecordRelease(1, flux, true);
            double selected = PopulationDynamics.Advance(living, 0);
            var protection = selected > 0 ? use.ProtectPlayer(1, living - selected, 0.8) : default;
            living = selected + protection.Saved;
            released += flux.Dissolved + flux.Particulate - protection.Dissolved - protection.Particulate;
            AssertThat(living + released).IsBetween(100 - 1e-10, 100 + 1e-10);
        }

        AssertThat(living).IsEqual(0.0);
    }

    [TestCase]
    public void OrganicStockAdvancesWithoutLabAccounting()
    {
        var world = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 32 }).GameWorld;
        var patch = world.Map.CurrentPatch!;
        var results = new RunResults();
        var flux = OrganicMatterFlux.Estimate(100, 0, 0, 1, OrganicMatterFlux.Reference);
        results.ResourceUse.RecordRelease(patch.ID, flux);
        AssertThat(patch.CurrentSnapshot.OrganicMatter == OrganicReservoir.Primordial).IsTrue();
        var before = (PatchSnapshot)patch.CurrentSnapshot.Clone();
        world.OnTimePassed(1, results);
        AssertThat(before.OrganicMatter == OrganicReservoir.Primordial).IsTrue();
        AssertThat(patch.CurrentSnapshot.OrganicMatter.Dissolved).IsEqual(20 + flux.Dissolved);
        AssertThat(patch.CurrentSnapshot.OrganicMatter.Particulate).IsEqual(flux.Particulate);
        AssertThat(results.ResourceUse.OrganicBalances == null).IsTrue();
    }

    [TestCase]
    public void PhysicalUnitsDescribeTheStarterWithoutChangingItsCheckpoint()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var world = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 }).GameWorld;
            var archive = Path.Combine(directory.FullName, "world.bin");
            var snapshot = Path.Combine(directory.FullName, "starter.gz");
            EvolutionLab.SaveWorld(world, archive);
            var before = File.ReadAllBytes(archive);
            EvolutionTelemetry.Write(snapshot, world, 0, null, null);
            EvolutionLab.SaveWorld(world, archive);
            AssertThat(before.SequenceEqual(File.ReadAllBytes(archive))).IsTrue();

            using var data = new GZipStream(File.OpenRead(snapshot), CompressionMode.Decompress);
            using var document = JsonDocument.Parse(data);
            var units = document.RootElement.GetProperty("PhysicalUnits");
            var compounds = units.GetProperty("Compounds");
            AssertThat(compounds.EnumerateObject().Count())
                .IsEqual(SimulationParameters.Instance.GetAllCompounds().Count);
            AssertThat(compounds.GetProperty("iron").GetProperty("Quantity").GetString()).IsEqual("Substrate");
            var reactions = units.GetProperty("Reactions");
            var glycolysis = reactions.GetProperty("glycolysis_cytoplasm");
            AssertThat(glycolysis.GetProperty("Inputs")[0].GetProperty("AttomolesPerSecond").GetDouble())
                .IsBetween(1.19999, 1.20001);
            AssertThat(glycolysis.GetProperty("Outputs")[0].GetProperty("AttomolesPerSecond").GetDouble())
                .IsBetween(2.39999, 2.40001);
            var acetate = reactions.GetProperty("acetogenesis").GetProperty("Stoichiometry");
            AssertThat(acetate.GetProperty("Inputs").GetProperty("hydrogen").GetDouble()).IsEqual(12.0);
            AssertThat(acetate.GetProperty("Outputs").GetProperty("glucose").GetDouble()).IsEqual(0.95);
            foreach (var input in reactions.GetProperty("acetogenesis").GetProperty("Inputs").EnumerateArray())
                AssertThat(input.GetProperty("AttomolesPerSecond").ValueKind == JsonValueKind.Null).IsTrue();

            var starter = document.RootElement.GetProperty("Species")[0];

            // Pili add 1.64 of each growth compound. The thin wall adds 0.25 ammonia on the reference sphere.
            AssertThat(starter.GetProperty("AmmoniaCost").GetDouble()).IsEqualApprox(20.89, 0.00001);
            AssertThat(starter.GetProperty("PhosphateCost").GetDouble()).IsEqualApprox(19.64, 0.00001);
            var cell = starter.GetProperty("Physical");
            AssertThat(cell.GetProperty("ATPCapacityAttomoles").GetDouble()).IsEqual(0.75);
            AssertThat(cell.GetProperty("ATPCapacityMillimolar").GetDouble()).IsBetween(2.046, 2.047);
            AssertThat(cell.GetProperty("GlucoseCapacityAttomoles").GetDouble()).IsBetween(128.57, 128.58);
            var limits = cell.GetProperty("Capacities");
            AssertThat(limits.GetProperty("iron").GetDouble()).IsBetween(0.09999, 0.10001);
            AssertThat(limits.GetProperty("hydrogensulfide").GetDouble()).IsEqual(0.125);
            AssertThat(limits.TryGetProperty("hydrogen", out _)).IsFalse();
            AssertThat(compounds.GetProperty("ammonia").GetProperty("Storage")
                .GetProperty("ReserveAttomoles").GetDouble()).IsEqual(35.0);
            AssertThat(compounds.GetProperty("glucose").GetProperty("Storage")
                .GetProperty("DissolvedMillimolar").GetDouble()).IsEqual(1.0);
            AssertThat(cell.GetProperty("GrowthNitrogenAttomoles").GetDouble()).IsBetween(2395.19, 2395.20);
            AssertThat(cell.GetProperty("GrowthPhosphorusAttomoles").GetDouble()).IsBetween(89.51, 89.52);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [TestCase("clade")]
    [TestCase("both")]
    public void CheckpointAndTelemetryPreserveWorld(string dynamics)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var world = GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 32 }).GameWorld;
            var run = EvolutionLab.Advance(world, 17, dynamics: dynamics);
            var archive = Path.Combine(directory.FullName, "world.bin");
            var snapshot = Path.Combine(directory.FullName, "sample.gz");
            EvolutionTelemetry.Write(snapshot, world, 1, 17, run);
            var details = Path.Combine(directory.FullName, "modifiers", "sample.gz");
            AssertThat(File.Exists(details)).IsFalse();
            EvolutionLab.SaveWorld(world, archive);
            var before = File.ReadAllBytes(archive);
            EvolutionModifierTelemetry.Write(snapshot, world, 1);
            EvolutionLab.SaveWorld(world, archive);
            AssertThat(before.SequenceEqual(File.ReadAllBytes(archive))).IsTrue();

            using var factors = new GZipStream(File.OpenRead(details), CompressionMode.Decompress);
            using var captured = JsonDocument.Parse(factors);
            var census = captured.RootElement;
            AssertThat(census.GetProperty("Generation").GetInt32()).IsEqual(1);
            var sample = census.GetProperty("Residents")[0];
            AssertThat(sample.GetProperty("CellEffects").GetArrayLength()).IsEqual(12);
            var modifiers = sample.GetProperty("CellEffects").EnumerateArray()
                .Select(e => e.GetProperty("ID").GetString()).ToArray();
            AssertThat(modifiers.Contains("temperaturePermeability")).IsTrue();
            AssertThat(modifiers.Contains("temperatureOsmoregulation")).IsFalse();
            var reaction = sample.GetProperty("Reactions")[0];
            var source = reaction.GetProperty("Sources")[0];
            AssertThat(source.GetProperty("Rate").GetDouble()).IsGreater(0.0);
            AssertThat(reaction.GetProperty("Effects").EnumerateArray()
                .Any(e => e.GetProperty("ID").GetString() == "proteinCatalysis")).IsFalse();

            using var data = new GZipStream(File.OpenRead(snapshot), CompressionMode.Decompress);
            using var document = JsonDocument.Parse(data);
            var root = document.RootElement;
            AssertThat(root.GetProperty("RunSeed").GetInt64()).IsEqual(17);
            AssertThat(root.GetProperty("Patches").GetArrayLength()).IsEqual(world.Map.Patches.Count);
            AssertThat(root.GetProperty("HabitatIterations").GetInt32()).IsGreater(0);
            AssertThat(world.Map.CurrentPatch!.CurrentSnapshot.Support.Assessed).IsTrue();
            foreach (var patch in root.GetProperty("Patches").EnumerateArray())
            {
                var live = world.Map.Patches[patch.GetProperty("ID").GetInt32()];
                foreach (var resident in live.SpeciesInPatch.Keys.OfType<MicrobeSpecies>())
                {
                    AssertThat(patch.GetProperty("Density").GetProperty(resident.ID.ToString()).GetDouble())
                        .IsEqual(live.GetSpeciesDensity(resident));
                }
            }

            var reservoir = root.GetProperty("Reservoir");
            AssertThat(reservoir.GetProperty("Changes").GetArrayLength()).IsEqual(world.Map.Patches.Count);
            AssertThat(reservoir.GetProperty("Sites").GetArrayLength()).IsEqual(world.Map.Patches.Count);
            var accounting = root.GetProperty("Accounting");
            bool clades = dynamics == "clade";
            AssertThat(accounting.GetProperty("CladeFluxVersion").GetInt32()).IsEqual(clades ? 1 : 0);
            AssertThat(accounting.GetProperty("PredationVersion").GetInt32()).IsEqual(5);
            AssertThat(accounting.GetProperty("CompetitionVersion").GetInt32()).IsEqual(2);
            AssertThat(accounting.GetProperty("ResourceChanges").EnumerateArray()
                .Any(c => c.GetProperty("Consumed").GetDouble() > 0)).IsTrue();
            var awards = accounting.GetProperty("Budgets").EnumerateArray()
                .SelectMany(b => b.GetProperty("Awards").EnumerateArray()).ToArray();
            AssertThat(awards.Length > 0).IsTrue();
            AssertThat(awards.All(a => a.GetProperty("Energy").GetDouble() <=
                a.GetProperty("Limit").GetDouble() * 1.00001)).IsTrue();
            foreach (var award in awards)
                AssertThat(award.GetProperty("Performance").GetDouble() is > 0 and <= 1).IsTrue();

            var outcomes = accounting.GetProperty("Outcomes").EnumerateArray().ToArray();
            var matter = accounting.GetProperty("OrganicMatter");
            AssertThat(matter.GetProperty("Version").GetInt32()).IsEqual(1);
            var cohorts = matter.GetProperty("Cohorts").EnumerateArray().ToArray();
            AssertThat(cohorts.Length).IsEqual(outcomes.Length);
            var nutrients = accounting.GetProperty("Nutrients");
            AssertThat(nutrients.GetProperty("Version").GetInt32()).IsEqual(1);
            var costs = nutrients.GetProperty("Cohorts").EnumerateArray().ToArray();
            AssertThat(costs.Length).IsEqual(cohorts.Length);
            var reference = nutrients.GetProperty("ReferenceAmmonia").GetDouble() +
                nutrients.GetProperty("ReferencePhosphate").GetDouble();
            foreach (var (cost, cohort) in costs.Zip(cohorts))
            {
                foreach (var field in new[] { "ID", "Patch", "Founder" })
                    AssertThat(cost.GetProperty(field).ToString()).IsEqual(cohort.GetProperty(field).ToString());

                var mass = (cost.GetProperty("AmmoniaCost").GetDouble() +
                    cost.GetProperty("PhosphateCost").GetDouble()) / reference;
                AssertThat(System.Math.Abs(mass - cohort.GetProperty("Flux").GetProperty("UnitMass").GetDouble()))
                    .IsLess(0.00001);
                AssertThat(cost.GetProperty("FeasibleAmmoniaPerSecond").GetDouble() >= 0).IsTrue();
            }

            foreach (var (cohort, outcome) in cohorts.Zip(outcomes))
            {
                AssertThat(cohort.GetProperty("ID").GetUInt32()).IsEqual(outcome.GetProperty("ID").GetUInt32());
                var flux = cohort.GetProperty("Flux");
                AssertThat(flux.GetProperty("UnitMass").GetDouble() > 0).IsTrue();
            }

            // Fractional founders can round the sum by a few units in the last place.
            AssertThat(outcomes.Sum(o => o.GetProperty("Previous").GetDouble())).IsEqualApprox(100.0, 1e-12);
            AssertThat(outcomes.Sum(o => o.GetProperty("Opening").GetDouble())).IsEqualApprox(100.0, 1e-12);
            foreach (var outcome in outcomes)
            {
                double opening = outcome.GetProperty("Opening").GetDouble();
                double capacity = outcome.GetProperty("Capacity").GetDouble();
                double killed = outcome.GetProperty("Killed").GetDouble();
                AssertThat(outcome.GetProperty("Population").GetDouble()).IsEqual(clades ?
                    capacity - killed : PopulationDynamics.Advance(opening, capacity, killed));
            }

            var loaded = EvolutionLab.LoadWorld(archive);
            AssertThat(loaded.WorldSettings.Seed).IsEqual(32);
            AssertThat(loaded.TotalPassedTime).IsEqual(world.TotalPassedTime);
            var species = root.GetProperty("Species").EnumerateArray().ToArray();
            AssertThat(species.Length).IsEqual(world.Species.Values.Count(s => s.Population > 0));
            foreach (var item in species)
            {
                var id = item.GetProperty("ID").GetUInt32();
                AssertThat(item.GetProperty("Population").GetDouble()).IsEqual(loaded.Species[id].Population);
                AssertThat(item.GetProperty("Activity").GetSingle()).IsEqual(loaded.Species[id].Behaviour.Activity);
            }

            EvolutionLab.Advance(loaded, 18, dynamics: dynamics);
            AssertThat(loaded.GenerationHistory.Keys.Max()).IsEqual(2);
            AssertThat(world.GenerationHistory.Keys.Max()).IsEqual(1);
            EvolutionLab.Advance(world, 18, dynamics: dynamics);
            foreach (var (id, original) in world.Species)
            {
                AssertThat(loaded.Species[id].FormattedName).IsEqual(original.FormattedName);
                AssertThat(loaded.Species[id].Population).IsEqual(original.Population);
            }

            foreach (var (id, patch) in world.Map.Patches)
            {
                var replay = loaded.Map.Patches[id];
                AssertThat(replay.CurrentSnapshot.OrganicMatter == patch.CurrentSnapshot.OrganicMatter).IsTrue();
                AssertThat(replay.Biome.Compounds.Count).IsEqual(patch.Biome.Compounds.Count);
                foreach (var (compound, value) in patch.Biome.Compounds)
                {
                    AssertThat(replay.Biome.Compounds[compound].Density).IsEqual(value.Density);
                    AssertThat(replay.Biome.Compounds[compound].Ambient).IsEqual(value.Ambient);
                }
            }
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
