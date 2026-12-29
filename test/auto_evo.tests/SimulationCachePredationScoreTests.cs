using AutoEvo;
using GdUnit4;
using Systems;
using static GdUnit4.Assertions;
using static SimulationCacheTestFixtures;

[TestSuite]
[RequireGodotRuntime]
public class SimulationCachePredationScoreTests
{
    [TestCase("single", 1)]
    [TestCase("double", 5)]
    public void WallBlocksWholeFoodUntilRemovedAndLeavesToxinsAndPreySizeIntact(string membrane, int thickness)
    {
        var prey = CreateMicrobe(90, "Prey", "single", "cytoplasm", "peptidoglycan");
        prey.ModifiableBehaviour.Fear = 0;
        var hunter = CreateMicrobe(91, "Hunter", membrane, "cytoplasm", "peptidoglycan");
        hunter.Morphology = new MorphologySettings(0, 0, 0, 300);
        var wall = hunter.Organelles[1];
        wall.ModifiableUpgrades = new OrganelleUpgrades();
        wall.ModifiableUpgrades.SetSlider(wall.Definition.Sliders["thickness"], thickness);
        hunter.OnAttemptedInAutoEvo(true, false);
        var cache = CreateCache();
        var biome = CreateBiome();
        var chunk = SimulationParameters.Instance.GetBiome("mesopelagic").Conditions.Chunks["marineSnow"];
        chunk.Size = 1;
        float size = cache.GetBaseHexSizeForSpecies(hunter);

        AssertThat(size).IsGreater(cache.GetBaseHexSizeForSpecies(prey) * Constants.ENGULF_SIZE_RATIO_REQ);
        AssertThat(cache.GetEngulfingCellSize(hunter)).IsEqual(0.0f);
        AssertThat(ChunkCompoundPressure.GetEngulfingCapability(hunter, chunk, cache, out _)).IsFalse();
        AssertThat(ModifyExistingSpecies.HuntingVolume(hunter, prey)).IsEqual(0);
        AssertThat(cache.GetPredationScore(hunter, prey, biome, cachePair: false)).IsEqual(0.0f);
        AssertThat(cache.GetPredationScore(hunter, prey, biome)).IsEqual(0.0f);

        var armed = hunter.Clone(true);
        armed.Organelles.Add(CreateToxin(new Hex(0, -4), ToxinType.Cytotoxin));
        armed.OnAttemptedInAutoEvo(true, false);
        AssertThat(cache.GetPredationScore(armed, prey, biome)).IsGreater(0.0f);

        hunter.Organelles.Remove(wall);
        hunter.OnAttemptedInAutoEvo(true, false);
        AssertThat(cache.GetBaseHexSizeForSpecies(hunter)).IsEqual(size);
        AssertThat(cache.GetEngulfingCellSize(hunter)).IsEqual(size);
        AssertThat(ChunkCompoundPressure.GetEngulfingCapability(hunter, chunk, cache, out _)).IsTrue();
        AssertThat(cache.GetPredationScore(hunter, prey, biome, cachePair: false)).IsGreater(0.0f);
        AssertThat(cache.GetPredationScore(hunter, prey, biome)).IsGreater(0.0f);
    }

    [TestCase]
    public void OnlyUnwalledCellsInTheBodyPlanCanSwallowPrey()
    {
        var large = CreateCellType("Walled", "single", CreateOrganelle("cytoplasm", default),
            CreateOrganelle("peptidoglycan", new Hex(4, 0)));
        var small = CreateCellType("Unwalled", "double", CreateOrganelle("cytoplasm", default));
        var colony = CreateMulticellular(92, "Mixed", (large, default), (small, new Hex(1, 0)));
        var prey = CreateMicrobe(93, "Prey", "single", "cytoplasm");
        var cache = CreateCache();
        var biome = CreateBiome();
        AssertThat(cache.GetEngulfingCellSize(colony)).IsEqual(cache.GetBaseHexSizeForCellType(small));
        AssertThat(cache.GetPredationScore(colony, prey, biome)).IsGreater(0.0f);

        prey.Morphology = new MorphologySettings(0, 0, 0, 100);
        prey.OnAttemptedInAutoEvo(true, false);
        AssertThat(cache.GetBaseHexSizeForCellType(large))
            .IsGreater(prey.BaseHexSize * Constants.ENGULF_SIZE_RATIO_REQ);
        AssertThat(cache.GetPredationScore(colony, prey, biome)).IsEqual(0.0f);
    }

    [TestCase]
    public void ColonySizeBlocksEngulfmentButLeavesArmedAttackScoresIntact()
    {
        var prey = CreateMicrobe(61, "Prey", "single", "cytoplasm");
        prey.ModifiableBehaviour.Fear = 0;
        prey.ColonySize = 5;
        prey.OnAttemptedInAutoEvo(true, false);

        var armed = CreateMicrobe(62, "Armed", "single", "cytoplasm");
        armed.Organelles.Add(CreateToxin(new Hex(0, -4), ToxinType.Cytotoxin));
        armed.OnAttemptedInAutoEvo(true, false);
        var grazer = CreateMicrobe(63, "Grazer", "single", "cytoplasm");
        var cache = CreateCache();
        var biome = CreateBiome();

        AssertThat(armed.BaseHexSize).IsLess(prey.BaseHexSize * prey.ColonySize * Constants.ENGULF_SIZE_RATIO_REQ);
        AssertThat(cache.GetPredationScore(grazer, prey, biome)).IsEqual(0.0f);
        var score = cache.GetPredationScore(armed, prey, biome, cachePair: false);
        AssertThat(score).IsGreater(0.0f);
        AssertBits(cache.GetPredationScore(armed, prey, biome), score);
        cache.Clear();
        AssertBits(cache.GetPredationScore(armed, prey, biome), score);
    }

    [TestCase]
    public void StorageAndRotationTrackMutationAttemptsAndCacheClears()
    {
        var original = CreateMicrobe(64, "SharedID", "single", "cytoplasm");
        var variant = original.Clone(true);
        variant.Morphology = new MorphologySettings(40, 0, 0, 100);
        variant.OnAttemptedInAutoEvo(true, false);

        var cache = CreateCache();
        AssertThat(variant.ID).IsEqual(original.ID);
        AssertDifferentBits(variant.NominalStorageCapacity, original.NominalStorageCapacity);
        AssertBits(cache.GetNominalStorageCapacity(original), original.NominalStorageCapacity);
        AssertBits(cache.GetNominalStorageCapacity(variant), variant.NominalStorageCapacity);
        AssertBits(cache.GetRotationSpeedForSpecies(variant), CreateCache().GetRotationSpeedForSpecies(variant));

        variant.Morphology = variant.Morphology with { Elongation = 60 };
        variant.OnAttemptedInAutoEvo(true, false);
        AssertBits(cache.GetNominalStorageCapacity(variant), variant.NominalStorageCapacity);

        variant.Morphology = default;
        cache.Clear();
        AssertBits(cache.GetNominalStorageCapacity(variant), original.NominalStorageCapacity);
        AssertBits(cache.GetRotationSpeedForSpecies(variant), cache.GetRotationSpeedForSpecies(original));
    }

    [TestCase(-65)]
    [TestCase(-50)]
    public void SmallPreyCannotGiveNegativeProjectileHitChance(int volumeChange)
    {
        // Seed 102 reached a half-volume bacterium and a high-toxicity predator in a vent.
        var predator = CreateMicrobe(80, "ToxinHunter", "single", "cytoplasm");
        predator.Organelles.Add(CreateToxin(new Hex(1, 0), ToxinType.Cytotoxin, 1));
        predator.ModifiableBehaviour.Aggression = Constants.MAX_SPECIES_AGGRESSION;
        predator.ModifiableBehaviour.Activity = Constants.MAX_SPECIES_ACTIVITY;
        predator.OnEdited();
        var prey = CreateMicrobe(81, "SmallPrey", "single", "cytoplasm");
        prey.Morphology = new MorphologySettings(0, 0, 0, volumeChange);

        // A chain prevents engulfment while the projectile still targets one small cell.
        prey.ColonySize = 5;
        prey.OnEdited();
        var larger = CreateMicrobe(82, "LargePrey", "single", "cytoplasm");
        larger.Morphology = new MorphologySettings(0, 0, 0, 100);
        larger.OnEdited();
        var cache = CreateCache();
        var biome = CreateBiome();
        AssertThat(cache.GetPredationScore(predator, prey, biome)).IsEqual(0.0f);
        AssertThat(cache.GetPredationScore(predator, larger, biome)).IsGreater(0.0f);
    }

    [TestCase("single", false)]
    [TestCase("double", false)]
    [TestCase("single", true)]
    [TestCase("double", true)]
    public void BasalLipaseDigestsEitherMembraneAndLysosomesImproveIt(string membrane, bool addUnusedCellType)
    {
        var cellType = CreateCellType("Prey", membrane, CreateOrganelle("cytoplasm", new Hex(0, 0)));
        var prey = CreateMulticellular(30, "SingleCellPrey", (cellType, new Hex(0, 0)));
        if (addUnusedCellType)
        {
            // An unplaced type must not become the first selected real cell.
            prey.ModifiableCellTypes.Insert(0,
                CreateCellType("Unused", "single", CreateOrganelle("cytoplasm", new Hex(0, 0))));
            prey.OnEdited();
        }

        var cache = CreateCache();
        AssertThat(prey.EditorCells.Count).IsEqual(1);
        AssertThat(cache.GetBaseHexSizeForSpecies(prey)).IsEqual(cache.GetBaseHexSizeForCellType(cellType));

        var predator = CreateMembraneTestPredator(31);
        var baseline = AssertPredationLifecycle(predator, prey);
        AssertThat(baseline).IsGreater(0.0f);

        var equippedPredator = CreateMembraneTestPredator(32, lysosome: true);
        AssertThat(CalculatePredationScore(equippedPredator, prey)).IsGreater(baseline);
    }

    [TestCase("double", "single")]
    [TestCase("single", "double")]
    public void MulticellularPreyUsesSmallerCellForEngulfment(string largerMembrane, string smallerMembrane)
    {
        var largerCell = CreateCellType("Larger", largerMembrane,
            CreateOrganelle("cytoplasm", new Hex(0, 0)), CreateOrganelle("cytoplasm", new Hex(1, 0)));
        var smallerCell = CreateCellType("Smaller", smallerMembrane,
            CreateOrganelle("cytoplasm", new Hex(0, 0)));
        var prey = CreateMulticellular(33, "DifferentSizes",
            (largerCell, new Hex(0, 0)), (smallerCell, new Hex(2, 0)));
        var cache = CreateCache();
        AssertThat(cache.GetBaseHexSizeForCellType(smallerCell))
            .IsLess(cache.GetBaseHexSizeForCellType(largerCell));

        var predator = CreateMembraneTestPredator(34);
        AssertThat(predator.BaseHexSize)
            .IsLess(cache.GetBaseHexSizeForCellType(largerCell) * Constants.ENGULF_SIZE_RATIO_REQ);
        AssertThat(CalculatePredationScore(predator, prey)).IsGreater(0.0f);
    }

    /// <summary>
    ///   Channel inhibitor reduces an energy-limited attacker's score and helps the carrier hunt the same target.
    ///   When the prey has maximum fear, the inhibitor and the inactive toxin give equal predation scores.
    /// </summary>
    [TestCase]
    public void PreyChannelInhibitorDefendsAgainstEnergyLimitedPredator()
    {
        var predator = CreateEnergyLimitedMicrobe(20);
        var channelPrey = CreateInhibitorMicrobe(21, ToxinType.ChannelInhibitor);
        var controlPrey = CreateInhibitorMicrobe(22, ToxinType.OxygenMetabolismInhibitor);
        AssertChannelInhibitorScenario(predator, channelPrey, controlPrey);

        var controlScore = CalculatePredationScore(predator, controlPrey);
        var defendedScore = CalculatePredationScore(predator, channelPrey);

        AssertThat(float.IsFinite(controlScore) && float.IsFinite(defendedScore)).IsTrue();
        AssertThat(controlScore).IsGreater(0.0f);
        AssertThat(defendedScore).IsGreater(0.0f).IsLess(controlScore);

        var biome = CreateBiome();
        var attackCache = CreateCache();
        var controlAttack = attackCache.GetPredationScore(controlPrey, predator, biome);
        AssertThat(controlAttack).IsEqual(0.0f);
        AssertThat(attackCache.GetPredationScore(channelPrey, predator, biome)).IsGreater(controlAttack);

        channelPrey.ModifiableBehaviour.Fear = Constants.MAX_SPECIES_FEAR;
        controlPrey.ModifiableBehaviour.Fear = Constants.MAX_SPECIES_FEAR;
        var fearCache = CreateCache();
        var fleeingControl = fearCache.GetPredationScore(predator, controlPrey, biome);
        AssertThat(fleeingControl).IsGreater(0.0f);
        AssertThat(fearCache.GetPredationScore(predator, channelPrey, biome)).IsEqual(fleeingControl);
    }

    [TestCase]
    public void ChannelInhibitorPredationScoreIncreasesAsMovementFundingDecreases()
    {
        var fullyFundedMovementScore = CalculateChannelInhibitorPredationScore(24.0f);
        var halfFundedMovementScore = CalculateChannelInhibitorPredationScore(14.0f);
        var unfundedMovementScore = CalculateChannelInhibitorPredationScore(4.0f);

        AssertThat(float.IsFinite(fullyFundedMovementScore) && float.IsFinite(halfFundedMovementScore) &&
            float.IsFinite(unfundedMovementScore)).IsTrue();
        AssertThat(fullyFundedMovementScore < halfFundedMovementScore &&
            halfFundedMovementScore < unfundedMovementScore).IsTrue();
    }

    [TestCase]
    public void ChannelInhibitorMovementFundingUsesFullStationaryConsumption()
    {
        var allStationaryConsumptionIsOsmoregulation =
            CalculateChannelInhibitorPredationScore(14.0f, 5.0f, 5.0f);
        var stationaryConsumptionIncludesOtherProcesses =
            CalculateChannelInhibitorPredationScore(14.0f, 0.0f, 5.0f);

        AssertThat(float.IsFinite(allStationaryConsumptionIsOsmoregulation) &&
            float.IsFinite(stationaryConsumptionIncludesOtherProcesses)).IsTrue();
        AssertThat(stationaryConsumptionIncludesOtherProcesses)
            .IsEqual(allStationaryConsumptionIsOsmoregulation);
    }

    [TestCase]
    public void ChannelInhibitorDoesNotSlowSpeciesWithoutMovementCost()
    {
        var inhibitedBelowStationaryConsumption =
            CalculateChannelInhibitorPredationScore(4.0f, 0.0f, 5.0f, 0.0f);
        var productionAboveStationaryConsumption =
            CalculateChannelInhibitorPredationScore(12.0f, 0.0f, 5.0f, 0.0f);

        AssertThat(float.IsFinite(inhibitedBelowStationaryConsumption) &&
            float.IsFinite(productionAboveStationaryConsumption)).IsTrue();
        AssertThat(inhibitedBelowStationaryConsumption)
            .IsEqual(productionAboveStationaryConsumption);
    }

    /// <summary>
    ///   Checks that inhibiting movement also suppresses sprint escape when a prey can only outrun its
    ///   predator by sprinting.
    /// </summary>
    [TestCase]
    public void ChannelInhibitorSlowsSprintEscapeSpeed()
    {
        var fullyFundedMovementWithoutSprint = CalculateChannelInhibitorPredationScore(24.0f, sprintEscape: true);
        var unfundedMovementWithoutSprint = CalculateChannelInhibitorPredationScore(4.0f, sprintEscape: true);
        var fullyFundedMovementWithSprint =
            CalculateChannelInhibitorPredationScore(24.0f, finalBalance: 1.0f, sprintEscape: true);
        var unfundedMovementWithSprint =
            CalculateChannelInhibitorPredationScore(4.0f, finalBalance: 1.0f, sprintEscape: true);

        var inhibitionBenefitWithoutSprint = unfundedMovementWithoutSprint - fullyFundedMovementWithoutSprint;
        var inhibitionBenefitWithSprint = unfundedMovementWithSprint - fullyFundedMovementWithSprint;

        AssertThat(inhibitionBenefitWithSprint > inhibitionBenefitWithoutSprint).IsTrue();
    }

    private static MicrobeSpecies CreateMembraneTestPredator(uint id, bool lysosome = false)
    {
        var predator = CreateMicrobe(id, "MembranePredator", "single",
            "cytoplasm", "cytoplasm", "cytoplasm", "cytoplasm");
        predator.Morphology = new MorphologySettings(0, 0, 0, 300);
        foreach (var organelle in predator.Organelles)
            organelle.Position = new Hex(organelle.Position.Q / 4, organelle.Position.R / 4);

        if (lysosome)
            predator.Organelles.Add(CreateOrganelle("lysosome", new Hex(0, 1)));

        predator.OnEdited();
        return predator;
    }

    private static float CalculatePredationScore(Species predator, Species prey)
    {
        return AssertPredationLifecycle(predator, prey);
    }

    private static float CalculateChannelInhibitorPredationScore(float totalProduction, float osmoregulation = 2.0f,
        float stationaryConsumption = 2.0f, float movementConsumption = 10.0f, float finalBalance = 0.0f,
        bool sprintEscape = false)
    {
        var predator = CreateChannelInhibitorPredator(9);
        var prey = CreateMicrobe(10, "ChannelInhibitorPrey", "single", "cytoplasm");
        prey.ModifiableBehaviour.Fear = Constants.MAX_SPECIES_FEAR;
        prey.ModifiableBehaviour.Aggression = 0;
        if (sprintEscape)
        {
            var speeds = CreateCache();
            var predatorSpeed = speeds.GetSpeedForSpecies(predator);
            var preySpeed = speeds.GetSpeedForSpecies(prey);

            // Aim halfway between the normal and sprint escape thresholds for this pair of cells.
            var fleeingSpeed = (predatorSpeed + predatorSpeed / Constants.SPRINTING_FORCE_MULTIPLIER) / 2;
            var fearFraction = fleeingSpeed / preySpeed;
            AssertThat(fearFraction).IsGreater(0.0f).IsLessEqual(1.0f);
            prey.ModifiableBehaviour.Fear *= fearFraction;
        }

        var biome = CreateBiome();
        return AssertPredationLifecycle(predator, prey, biome, (cache, conditions) =>
        {
            var rawScores = cache.GetPredationToolsRawScores(predator);
            AssertThat(rawScores.ChannelInhibitorScore).IsGreater(0.0f);
            AssertThat(rawScores.MacrolideScore).IsEqual(0.0f);

            // Reapply the public energy inputs to each cold cache and Clear; hits preserve them.
            FundMovement(cache, predator, conditions);
            var preyEnergyBalance = cache.GetEnergyBalanceForSpecies(prey, conditions);
            preyEnergyBalance.TotalProduction = totalProduction;
            preyEnergyBalance.Maintenance = new CellularMaintenance(new MaintenanceDemand(Organelles: osmoregulation));
            preyEnergyBalance.TotalConsumptionStationary = stationaryConsumption;
            preyEnergyBalance.TotalMovement = movementConsumption;
            preyEnergyBalance.TotalConsumption = stationaryConsumption + movementConsumption;
            preyEnergyBalance.FinalBalance = finalBalance;
            preyEnergyBalance.FinalBalanceStationary = 0.0f;
        });
    }

    private static MicrobeSpecies CreateChannelInhibitorPredator(uint id)
    {
        var simulationParameters = SimulationParameters.Instance;
        var species = CreateMicrobe(id, "ChannelInhibitorPredator", "single", "cytoplasm");
        species.Morphology = new MorphologySettings(0, 0, 0, 200);
        species.Organelles.Add(new OrganelleTemplate(simulationParameters.GetOrganelleType("oxytoxy"),
            new Hex(0, 1), 0)
        {
            ModifiableUpgrades = new OrganelleUpgrades
            {
                ModifiableUnlockedFeatures = [ToxinUpgradeNames.CHANNEL_INHIBITOR_UPGRADE_NAME],
                CustomUpgradeData = new ToxinUpgrades(ToxinType.ChannelInhibitor, 0.0f),
            },
        });
        species.OnEdited();

        return species;
    }

    private static MicrobeSpecies CreateEnergyLimitedMicrobe(uint id)
    {
        // Non-producing organelles make inhibition cross the osmoregulation threshold.
        var species = CreateMicrobe(id, "EnergyLimited", "single", "cytoplasm",
            "vacuole", "vacuole", "vacuole", "vacuole");
        species.Morphology = new MorphologySettings(0, 0, 0, 100);
        species.Organelles.Add(CreateToxin(new Hex(0, -4), ToxinType.Cytotoxin));
        species.ModifiableBehaviour.Fear = 0;
        species.ModifiableBehaviour.Aggression = Constants.MAX_SPECIES_AGGRESSION;
        species.ModifiableBehaviour.Activity = Constants.MAX_SPECIES_ACTIVITY;
        species.ModifiableBehaviour.Opportunism = Constants.MAX_SPECIES_OPPORTUNISM;

        // Keep the connected layout compact enough for both species to turn towards their target.
        foreach (var organelle in species.Organelles)
            organelle.Position = new Hex(organelle.Position.Q / 4, organelle.Position.R / 4);

        species.OnEdited();
        return species;
    }

    private static MicrobeSpecies CreateInhibitorMicrobe(uint id, ToxinType toxinType)
    {
        // Both variants have identical geometry, production and behaviour; only toxin type differs.
        var species = CreateMicrobe(id, "Inhibitor", "single",
            "cytoplasm", "cytoplasm", "cytoplasm", "cytoplasm");

        // Give the carrier enough toxin storage for its counterattack to affect predation.
        species.Morphology = new MorphologySettings(0, 0, 0, 190);
        species.Organelles.Add(new OrganelleTemplate(SimulationParameters.Instance.GetOrganelleType("oxytoxy"),
            new Hex(0, 4), 0)
        {
            ModifiableUpgrades = new OrganelleUpgrades
            {
                ModifiableUnlockedFeatures = [ToxinUpgradeNames.ToxinNameFromType(toxinType)],
                CustomUpgradeData = new ToxinUpgrades(toxinType, 1.0f),
            },
        });
        species.ModifiableBehaviour.Fear = 0;
        species.ModifiableBehaviour.Aggression = Constants.MAX_SPECIES_AGGRESSION;
        species.ModifiableBehaviour.Activity = Constants.MAX_SPECIES_ACTIVITY;
        species.ModifiableBehaviour.Opportunism = Constants.MAX_SPECIES_OPPORTUNISM;

        // Keep the connected layout compact enough for both species to turn towards their target.
        foreach (var organelle in species.Organelles)
            organelle.Position = new Hex(organelle.Position.Q / 4, organelle.Position.R / 4);

        species.OnEdited();
        return species;
    }

    private static void AssertChannelInhibitorScenario(MicrobeSpecies target, MicrobeSpecies channelSpecies,
        MicrobeSpecies controlSpecies)
    {
        var cache = new SimulationCache(new WorldGenerationSettings { Seed = 1 });
        var biome = SimulationParameters.Instance.GetBiome("aavolcanic_vent").Conditions;
        biome.Compounds.TryGetValue(Compound.Oxygen, out var oxygen);

        // Zero oxygen disables the control toxin. Neither species is large enough to engulf the other.
        AssertThat(oxygen.Ambient).IsEqual(0.0f);
        AssertThat(channelSpecies.BaseHexSize).IsEqual(controlSpecies.BaseHexSize);
        AssertThat(channelSpecies.BaseHexSize).IsLess(target.BaseHexSize * Constants.ENGULF_SIZE_RATIO_REQ);
        AssertThat(target.BaseHexSize).IsLess(channelSpecies.BaseHexSize * Constants.ENGULF_SIZE_RATIO_REQ);
        AssertThat(cache.GetPredationToolsRawScores(target).ChannelInhibitorScore).IsEqual(0.0f);
        var channelScores = cache.GetPredationToolsRawScores(channelSpecies);
        var controlScores = cache.GetPredationToolsRawScores(controlSpecies);
        AssertThat(channelScores.ChannelInhibitorScore).IsGreater(0.0f);
        AssertThat(channelScores.OxygenMetabolismInhibitorScore).IsEqual(0.0f);
        AssertThat(controlScores.ChannelInhibitorScore).IsEqual(0.0f);
        AssertThat(controlScores.OxygenMetabolismInhibitorScore).IsGreater(0.0f);
        AssertThat(channelScores.AverageToxicity).IsEqual(controlScores.AverageToxicity);

        var balance = cache.GetEnergyBalanceForSpecies(target, biome);
        var inhibitedProduction = balance.TotalProduction * (1 - Constants.CHANNEL_INHIBITOR_ATP_DEBUFF *
            MicrobeEmissionSystem.ToxinAmountMultiplierFromToxicity(channelScores.AverageToxicity,
                ToxinType.ChannelInhibitor));
        AssertThat(inhibitedProduction).IsLess(balance.Osmoregulation);

        // The toxin carrier must not gain another offensive contribution from its own energy deficit.
        var channelBalance = cache.GetEnergyBalanceForSpecies(channelSpecies, biome);
        AssertThat(channelBalance.TotalProduction).IsGreaterEqual(channelBalance.Osmoregulation);
    }
}
