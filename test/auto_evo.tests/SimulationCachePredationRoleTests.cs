using System;
using AutoEvo;
using GdUnit4;
using Systems;
using static GdUnit4.Assertions;
using static SimulationCacheTestFixtures;

/// <summary>
///   Public capability and defence contracts against a baseline computed in the same run.
///   Tool routing guards the mechanism; organelle changes can also affect geometry, mass and metabolism.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class SimulationCachePredationRoleTests
{
    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public void PiliGiveNoAttackOrDefenceScores(bool multicellularPredator, bool multicellularPrey)
    {
        var predator = CreateRoleSpecies(201, multicellularPredator, CreateOrganelle("pilus", new Hex(0, -4)));
        var prey = CreateRoleSpecies(202, multicellularPrey, CreateOrganelle("pilus", new Hex(0, 1)));
        AssertTooSmallToEngulf(predator, prey);
        AssertTooSmallToEngulf(prey, predator);
        AssertNoTools(GetRaw(predator));
        AssertNoTools(GetRaw(prey));
        AssertThat(AssertPredationLifecycle(predator, prey, CreateBiome())).IsEqual(0.0f);
        AssertThat(AssertPredationLifecycle(prey, predator, CreateBiome())).IsEqual(0.0f);
    }

    [TestCase]
    public void AdhesionReducesToxinDamageOnlyInGroundedPatches()
    {
        var predator = CreateRoleSpecies(225, false, CreateToxin(new Hex(0, 1), ToxinType.Cytotoxin));
        SetHuntingBehaviour(predator);
        var pilus = CreateOrganelle("pilus", new Hex(0, 1));
        pilus.ModifiableUpgrades = new OrganelleUpgrades();
        pilus.ModifiableUpgrades.SetSlider(pilus.Definition.Sliders[PilusStrength.AdhesionId], 5);
        var prey = CreateRoleSpecies(226, false, pilus);
        prey.ModifiableBehaviour.Activity = 0;
        var cache = CreateCache();
        var biome = CreateBiome();
        var shelf = (BiomeConditions)biome.Clone();
        shelf.PatchType = BiomeType.Seafloor;
        float swimming = cache.GetPredationScore(predator, prey, biome);
        AssertThat(swimming).IsGreater(0.0f);
        AssertThat(cache.GetPredationScore(predator, prey, shelf)).IsLess(swimming);
        AssertThat(cache.GetPredationScore(prey, predator, shelf)).IsEqual(0.0f);
    }

    /// <summary>
    ///   A direct toxin lets a predator attack prey too large to engulf.
    ///   An unmodified toxin carrier on a microbe must use the cytotoxin channel.
    /// </summary>
    [TestCase(false, ToxinType.Oxytoxy, false)]
    [TestCase(false, ToxinType.Cytotoxin, false)]
    [TestCase(false, ToxinType.OxygenMetabolismInhibitor, false)]
    [TestCase(true, ToxinType.Oxytoxy, false)]
    [TestCase(true, ToxinType.Cytotoxin, false)]
    [TestCase(true, ToxinType.OxygenMetabolismInhibitor, false)]
    [TestCase(false, ToxinType.Cytotoxin, true)]
    public void DirectToxinEnablesPredation(bool multicellular, ToxinType toxin, bool defaultCarrier)
    {
        // Replacing the same-position placeholder opens only the selected direct attack path.
        var control = CreateRoleSpecies(221, multicellular, CreateOrganelle("cytoplasm", new Hex(0, 1)));
        var position = new Hex(0, 1);
        var carrier = defaultCarrier ? CreateOrganelle("oxytoxy", position) : CreateToxin(position, toxin);
        var armed = CreateRoleSpecies(222, multicellular, carrier);
        var controlPrey = CreateRoleSpecies(223, multicellular);
        var armedPrey = CreateRoleSpecies(224, multicellular);
        SetHuntingBehaviour(control);
        SetHuntingBehaviour(armed);
        AssertTooSmallToEngulf(control, controlPrey);
        AssertTooSmallToEngulf(armed, armedPrey);
        var initial = GetRaw(control);
        var changed = GetRaw(armed);
        AssertNoTools(initial);
        var expectedRaw = toxin switch
        {
            ToxinType.Oxytoxy => initial with { OxytoxyScore = changed.OxytoxyScore },
            ToxinType.Cytotoxin => initial with { CytotoxinScore = changed.CytotoxinScore },
            ToxinType.OxygenMetabolismInhibitor =>
                initial with { OxygenMetabolismInhibitorScore = changed.OxygenMetabolismInhibitorScore },
            _ => throw new ArgumentOutOfRangeException(nameof(toxin)),
        };
        AssertRawBits(changed, expectedRaw);
        AssertThat(changed.OxytoxyScore + changed.CytotoxinScore + changed.OxygenMetabolismInhibitorScore)
            .IsGreater(0.0f);
        var biome = CreateBiome();
        var oxygen = biome.Compounds[Compound.Oxygen];
        oxygen.Ambient = 1;
        biome.ChangeableCompounds[Compound.Oxygen] = oxygen;
        AssertThat(biome.Compounds[Compound.Oxygen].Ambient).IsGreater(0.0f);
        AssertToxinEncounter(armed, armedPrey, CreateCache(), changed.AverageToxicity);
        AssertNoTools(GetRaw(controlPrey));

        var (baseline, armedScore) = AssertScorePair(control, controlPrey, armed, armedPrey, biome);
        AssertThat(baseline).IsEqual(0.0f);
        AssertThat(armedScore).IsGreater(baseline);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void MacrolideImprovesEngulfmentOfFleeingPrey(bool multicellular)
    {
        // Same carrier, geometry and toxicity: zero oxygen disables the control toxin's damage.
        var control = CreateGrazer(225, multicellular,
            CreateToxin(new Hex(0, 1), ToxinType.Oxytoxy));
        var slowed = CreateGrazer(226, multicellular,
            CreateToxin(new Hex(0, 1), ToxinType.Macrolide));
        var controlPrey = CreateMicrobe(227, "Prey", "single", "cytoplasm");
        var slowedPrey = CreateMicrobe(228, "Prey", "single", "cytoplasm");

        // Hold the same positive specialization input low enough to keep toxin exposure below saturation.
        SetSpecialization(control, 0.01f);
        SetSpecialization(slowed, 0.01f);
        SetHuntingBehaviour(control);
        SetHuntingBehaviour(slowed);
        controlPrey.ModifiableBehaviour.Fear = slowedPrey.ModifiableBehaviour.Fear =
            Constants.MAX_SPECIES_FEAR * 0.25f;
        controlPrey.ModifiableBehaviour.Aggression = slowedPrey.ModifiableBehaviour.Aggression = 0;
        var initial = GetRaw(control);
        var changed = GetRaw(slowed);
        AssertThat(initial.OxytoxyScore).IsGreater(0.0f);
        AssertThat(changed.MacrolideScore).IsGreater(0.0f);
        AssertRawBits(initial, EmptyTools() with { OxytoxyScore = initial.OxytoxyScore });
        AssertRawBits(changed, initial with { OxytoxyScore = 0, MacrolideScore = changed.MacrolideScore });
        AssertNoTools(GetRaw(controlPrey));
        AssertNoTools(GetRaw(slowedPrey));
        var biome = CreateBiome();
        AssertThat(biome.Compounds[Compound.Oxygen].Ambient).IsEqual(0.0f);
        var cache = CreateCache();
        var predatorSpeed = cache.GetSpeedForSpecies(control);
        var preySpeed = cache.GetSpeedForSpecies(controlPrey);
        AssertBits(cache.GetSpeedForSpecies(slowed), predatorSpeed);
        AssertBits(cache.GetSpeedForSpecies(slowedPrey), preySpeed);
        AssertBits(cache.GetBaseHexSizeForSpecies(slowed), cache.GetBaseHexSizeForSpecies(control));
        AssertBits(cache.GetBaseHexSizeForSpecies(slowedPrey), cache.GetBaseHexSizeForSpecies(controlPrey));
        AssertBits(cache.GetRotationSpeedForSpecies(slowed), cache.GetRotationSpeedForSpecies(control));
        AssertBits(cache.GetRotationSpeedForSpecies(slowedPrey), cache.GetRotationSpeedForSpecies(controlPrey));
        AssertToxinProcessOnlyEnergyDifference(cache.GetEnergyBalanceForSpecies(slowed, biome),
            cache.GetEnergyBalanceForSpecies(control, biome));
        AssertEnergyBits(cache.GetEnergyBalanceForSpecies(slowedPrey, biome),
            cache.GetEnergyBalanceForSpecies(controlPrey, biome));
        var hitProportion = AssertToxinEncounter(slowed, slowedPrey, cache, changed.AverageToxicity);
        AssertThat(preySpeed).IsGreater(0.0f);
        AssertThat(controlPrey.Behaviour.Fear).IsGreater(0.0f);
        AssertThat(slowedPrey.Behaviour.Fear).IsEqual(controlPrey.Behaviour.Fear);
        AssertThat(controlPrey.Behaviour.Aggression).IsEqual(0.0f);
        AssertThat(slowedPrey.Behaviour.Aggression).IsEqual(0.0f);
        var fleeingSpeed = preySpeed * controlPrey.Behaviour.Fear / Constants.MAX_SPECIES_FEAR;
        AssertThat(fleeingSpeed).IsGreater(0.0f).IsLess(predatorSpeed);
        var slowFactor = 1 - Constants.MACROLIDE_BASE_MOVEMENT_DEBUFF *
            MicrobeEmissionSystem.ToxinAmountMultiplierFromToxicity(changed.AverageToxicity, ToxinType.Macrolide);
        var slowedProportion = 1 - MathF.Exp(-Constants.AUTO_EVO_TOXIN_AFFECTED_PROPORTION_SCALING *
            changed.MacrolideScore * hitProportion);
        AssertThat(slowFactor).IsGreater(0.0f).IsLess(1.0f);
        AssertThat(slowedProportion).IsGreater(0.0f).IsLess(1.0f);
        AssertThat(fleeingSpeed * slowFactor).IsGreater(0.0f).IsLess(fleeingSpeed);

        // A strictly faster predator keeps both catch paths positive; the partial slowing is not saturated.
        // Fix sprint funding on every cold cache and Clear, while leaving a cache hit's inputs unchanged.
        var baseline = AssertPredationLifecycle(control, controlPrey, biome,
            (current, conditions) => DisableSprint(current, control, controlPrey, conditions));
        var slowedScore = AssertPredationLifecycle(slowed, slowedPrey, biome,
            (current, conditions) => DisableSprint(current, slowed, slowedPrey, conditions));
        AssertThat(baseline).IsGreater(0.0f);
        AssertThat(slowedScore).IsGreater(baseline);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void MacrolideWithoutAKillingToolScoresZero(bool multicellular)
    {
        var predator = CreateRoleSpecies(229, multicellular, CreateToxin(new Hex(0, 1), ToxinType.Macrolide));
        var prey = CreateRoleSpecies(230, multicellular);
        AssertTooSmallToEngulf(predator, prey);
        var raw = GetRaw(predator);
        AssertThat(raw.MacrolideScore).IsGreater(0.0f);
        AssertRawBits(raw, EmptyTools() with { MacrolideScore = raw.MacrolideScore });
        AssertNoTools(GetRaw(prey));
        AssertThat(AssertPredationLifecycle(predator, prey)).IsEqual(0.0f);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ChannelInhibitorKillsOnlyBelowOsmoregulationFunding(bool multicellular)
    {
        var control = CreateRoleSpecies(291, multicellular, CreateToxin(new Hex(0, 1), ToxinType.ChannelInhibitor));
        var damaging = CreateRoleSpecies(292, multicellular, CreateToxin(new Hex(0, 1), ToxinType.ChannelInhibitor));
        var controlPrey = CreateRoleSpecies(293, multicellular);
        var damagedPrey = CreateRoleSpecies(294, multicellular);
        SetHuntingBehaviour(control);
        SetHuntingBehaviour(damaging);
        AssertTooSmallToEngulf(control, controlPrey);
        AssertTooSmallToEngulf(damaging, damagedPrey);
        var raw = GetRaw(control);
        AssertThat(raw.ChannelInhibitorScore).IsGreater(0.0f);
        AssertRawBits(raw, EmptyTools() with { ChannelInhibitorScore = raw.ChannelInhibitorScore });
        AssertRawBits(GetRaw(damaging), raw);
        AssertNoTools(GetRaw(controlPrey));
        AssertNoTools(GetRaw(damagedPrey));
        AssertToxinEncounter(damaging, damagedPrey, CreateCache(), raw.AverageToxicity);
        var biome = CreateBiome();

        // Synthetic public DTO inputs isolate the damaging threshold, independently of natural metabolism.
        // Only ATP production differs; the callback also re-establishes the threshold after Clear.
        var baseline = AssertPredationLifecycle(control, controlPrey, biome,
            (current, conditions) => SetChannelTargetEnergy(current, controlPrey, conditions, 4.0f,
                raw.AverageToxicity, false));
        var damagingScore = AssertPredationLifecycle(damaging, damagedPrey, biome,
            (current, conditions) => SetChannelTargetEnergy(current, damagedPrey, conditions, 2.0f,
                raw.AverageToxicity, true));
        AssertThat(baseline).IsEqual(0.0f);
        AssertThat(damagingScore).IsGreater(baseline);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void PredatorPullingCiliaUpgrade(bool multicellular)
    {
        var control = CreateGrazer(241, multicellular,
            CreateOrganelle("cilia", new Hex(4, 0)));
        var pulling = CreateGrazer(242, multicellular,
            CreateOrganelle("cilia", new Hex(4, 0), CiliaComponent.CILIA_PULL_UPGRADE_NAME));
        var controlPrey = CreateMicrobe(243, "Prey", "single", "cytoplasm");
        var pullingPrey = CreateMicrobe(244, "Prey", "single", "cytoplasm");
        var initial = GetRaw(control);
        var changed = GetRaw(pulling);
        AssertRawBits(changed, initial with { PullingCiliaModifier = changed.PullingCiliaModifier });
        AssertBits(initial.PullingCiliaModifier, 1.0f);
        AssertThat(changed.PullingCiliaModifier).IsGreater(1.0f);

        // Both predators can engulf the same prey. Only the cilia upgrade changes.
        var (baseline, pullingScore) = AssertScorePair(control, controlPrey, pulling, pullingPrey);
        AssertThat(baseline).IsGreater(0.0f);
        AssertThat(pullingScore).IsGreater(baseline);
    }

    /// <summary>
    ///   Changing cytotoxin toxicity or producer specialisation must affect a new opponent after clearing the cache.
    ///   For a toxicity change, check that the raw toxin score still contributes at the new average toxicity.
    /// </summary>
    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public void ClearRecomputesNestedToxinCacheForANewOpponent(bool multicellular, bool specialization)
    {
        var toxin = CreateToxin(new Hex(4, 0), ToxinType.Cytotoxin);
        var predator = CreateRoleSpecies(261, multicellular, toxin);
        var firstPrey = CreateRoleSpecies(262, false);
        var secondPrey = CreateRoleSpecies(263, false);
        var thirdPrey = CreateRoleSpecies(264, false);
        var biome = CreateBiome();
        var cache = CreateCache();
        var id = predator.ID;
        var epithet = predator.Epithet;
        var attempt = predator.AutoEvoAttemptCache;
        var initial = cache.GetPredationScore(predator, firstPrey, biome);

        // Mutate either toxicity or specialization, preserving the species' cache identity.
        if (specialization)
        {
            if (predator is MicrobeSpecies microbe)
            {
                microbe.CellTypeSpecializationBonus = 2.0f;
            }
            else
            {
                ((MulticellularSpecies)predator).ModifiableCellTypes[0].CellTypeSpecializationBonus = 2.0f;
            }
        }
        else
        {
            var initialTools = GetRaw(predator);
            AssertThat(initialTools.AverageToxicity).IsEqual(0.0f);
            AssertThat(initialTools.CytotoxinScore).IsGreater(0.0f);
            toxin.ModifiableUpgrades!.CustomUpgradeData = new ToxinUpgrades(ToxinType.Cytotoxin, 0.25f);

            var changedTools = GetRaw(predator);
            AssertThat(changedTools.AverageToxicity).IsEqual(0.25f);
            AssertThat(changedTools.CytotoxinScore).IsGreater(0.0f);
        }

        AssertThat(predator.ID).IsEqual(id);
        AssertThat(predator.Epithet).IsEqual(epithet);
        AssertThat(predator.AutoEvoAttemptCache).IsEqual(attempt);
        AssertBits(cache.GetPredationScore(predator, firstPrey, biome), initial);
        var staleForNewOpponent = cache.GetPredationScore(predator, secondPrey, biome);
        var fresh = CreateCache().GetPredationScore(predator, thirdPrey, biome);
        AssertDifferentBits(fresh, initial);
        AssertDifferentBits(staleForNewOpponent, fresh);

        // Specialization also changes uncached storage, so a new pair can mix stale and current data.
        if (!specialization)
            AssertBits(staleForNewOpponent, initial);

        cache.Clear();

        // This pair has never been queried: an outer-cache hit cannot conceal stale nested tool data.
        AssertBits(cache.GetPredationScore(predator, thirdPrey, biome), fresh);
        AssertBits(cache.GetPredationScore(predator, firstPrey, biome), fresh);
        AssertBits(cache.GetPredationScore(predator, thirdPrey, biome), fresh);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void SelfPredationRemainsZero(bool multicellular)
    {
        var species = CreateRoleSpecies(271, multicellular, CreateToxin(new Hex(0, -4), ToxinType.Cytotoxin));
        AssertThat(AssertPredationLifecycle(species, species)).IsEqual(0.0f);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void UnsupportedSpeciesIsRejectedInEitherRole(bool multicellular)
    {
        var supported = CreateRoleSpecies(281, multicellular);
        var unsupported = new MacroscopicSpecies(282, "Characterization", "Unsupported");
        var cache = CreateCache();
        var biome = CreateBiome();
        for (var i = 0; i < 2; ++i)
        {
            AssertThrown(() => cache.GetPredationScore(unsupported, supported, biome))
                .IsInstanceOf<ArgumentException>();
            AssertThrown(() => cache.GetPredationScore(supported, unsupported, biome))
                .IsInstanceOf<ArgumentException>();
            cache.Clear();
        }
    }

    private static SimulationCache.PredationToolsRawScores EmptyTools()
    {
        return default(SimulationCache.PredationToolsRawScores) with { PullingCiliaModifier = 1 };
    }

    private static void AssertNoTools(SimulationCache.PredationToolsRawScores raw)
    {
        AssertRawBits(raw, EmptyTools());
    }

    private static void SetSpecialization(Species species, float specialization)
    {
        if (species is MicrobeSpecies microbe)
        {
            microbe.CellTypeSpecializationBonus = specialization;
            AssertBits(microbe.CellTypeSpecializationBonus, specialization);
        }
        else
        {
            var cellType = ((MulticellularSpecies)species).ModifiableCellTypes[0];
            cellType.CellTypeSpecializationBonus = specialization;
            AssertBits(cellType.CellTypeSpecializationBonus, specialization);
        }
    }

    private static void SetHuntingBehaviour(Species species)
    {
        species.ModifiableBehaviour.Aggression = Constants.MAX_SPECIES_AGGRESSION;
        species.ModifiableBehaviour.Activity = Constants.MAX_SPECIES_ACTIVITY;
        species.ModifiableBehaviour.Opportunism = Constants.MAX_SPECIES_OPPORTUNISM;
    }

    private static float AssertToxinEncounter(Species predator, Species prey, SimulationCache cache, float toxicity)
    {
        AssertThat(predator.Behaviour.Aggression).IsGreater(0.0f);
        AssertThat(predator.Behaviour.Activity).IsGreater(0.0f);
        AssertThat(predator.Behaviour.Opportunism).IsGreater(0.0f);
        AssertThat(cache.GetSpeedForSpecies(predator)).IsGreater(0.0f);
        AssertThat(MathF.Min(1, 1.5f - cache.GetRotationSpeedForSpecies(predator) * 1.45f)).IsGreater(0.0f);
        var hitProportion = 1 - Constants.AUTO_EVO_SIZE_AFFECTED_PROJECTILE_MISS_FACTOR /
            MathF.Sqrt(cache.GetBaseHexSizeForSpecies(prey)) - toxicity / Constants.AUTO_EVO_TOXICITY_HIT_MODIFIER;
        AssertThat(hitProportion).IsGreater(0.0f);
        AssertNoTools(GetRaw(prey));
        return hitProportion;
    }

    private static void DisableSprint(SimulationCache cache, Species predator, Species prey, BiomeConditions biome)
    {
        cache.GetEnergyBalanceForSpecies(predator, biome).FinalBalance = 0;
        cache.GetEnergyBalanceForSpecies(prey, biome).FinalBalance = 0;
        AssertThat(cache.GetEnergyBalanceForSpecies(predator, biome).FinalBalance).IsEqual(0.0f);
        AssertThat(cache.GetEnergyBalanceForSpecies(prey, biome).FinalBalance).IsEqual(0.0f);
    }

    private static void SetChannelTargetEnergy(SimulationCache cache, Species prey, BiomeConditions biome,
        float production, float toxicity, bool damaging)
    {
        var energy = cache.GetEnergyBalanceForSpecies(prey, biome);
        energy.TotalProduction = production;
        energy.Osmoregulation = 2;
        energy.TotalConsumptionStationary = 2;
        energy.TotalMovement = 10;
        energy.TotalConsumption = 12;
        energy.FinalBalance = 0;
        energy.FinalBalanceStationary = 0;
        var inhibitedProduction = energy.TotalProduction * (1 - Constants.CHANNEL_INHIBITOR_ATP_DEBUFF *
            MicrobeEmissionSystem.ToxinAmountMultiplierFromToxicity(toxicity, ToxinType.ChannelInhibitor));
        if (damaging)
        {
            AssertThat(inhibitedProduction).IsLess(energy.Osmoregulation);
        }
        else
        {
            AssertThat(inhibitedProduction).IsGreaterEqual(energy.Osmoregulation);
        }
    }

    /// <summary>
    ///   The upgraded toxin processes differ: the oxytoxy process needs oxygen (so it can't run in the test biome)
    ///   while the macrolide process only needs ATP. Everything else in the energy balance must be the same.
    /// </summary>
    private static void AssertToxinProcessOnlyEnergyDifference(EnergyBalanceInfoSimple macrolide,
        EnergyBalanceInfoSimple oxytoxy)
    {
        AssertBits(macrolide.BaseMovement, oxytoxy.BaseMovement);
        AssertBits(macrolide.Flagella, oxytoxy.Flagella);
        AssertBits(macrolide.Actomyosin, oxytoxy.Actomyosin);
        AssertBits(macrolide.Cilia, oxytoxy.Cilia);
        AssertBits(macrolide.TotalMovement, oxytoxy.TotalMovement);
        AssertBits(macrolide.Osmoregulation, oxytoxy.Osmoregulation);
        AssertBits(macrolide.TotalProduction, oxytoxy.TotalProduction);
        AssertThat(macrolide.TotalConsumption).IsGreater(oxytoxy.TotalConsumption);
        AssertThat(macrolide.TotalConsumption - oxytoxy.TotalConsumption)
            .IsEqualApprox(macrolide.TotalConsumptionStationary - oxytoxy.TotalConsumptionStationary, 0.0001f);
    }

    private static void AssertEnergyBits(EnergyBalanceInfoSimple actual, EnergyBalanceInfoSimple expected)
    {
        AssertBits(actual.BaseMovement, expected.BaseMovement);
        AssertBits(actual.Flagella, expected.Flagella);
        AssertBits(actual.Actomyosin, expected.Actomyosin);
        AssertBits(actual.Cilia, expected.Cilia);
        AssertBits(actual.TotalMovement, expected.TotalMovement);
        AssertBits(actual.Osmoregulation, expected.Osmoregulation);
        AssertBits(actual.TotalProduction, expected.TotalProduction);
        AssertBits(actual.TotalConsumption, expected.TotalConsumption);
        AssertBits(actual.TotalConsumptionStationary, expected.TotalConsumptionStationary);
        AssertBits(actual.FinalBalance, expected.FinalBalance);
        AssertBits(actual.FinalBalanceStationary, expected.FinalBalanceStationary);
    }

    private static Species CreateGrazer(uint id, bool multicellular, OrganelleTemplate tool)
    {
        if (multicellular)
        {
            var type = CreateCellType("Grazer", "single", CreateOrganelle("cytoplasm", new Hex(0, 0)), tool);
            return CreateMulticellular(id, "Grazer", (type, new Hex(0, 0)));
        }

        var species = CreateMicrobe(id, "Grazer", "single", "cytoplasm");
        species.Morphology = new MorphologySettings(0, 0, 0, 100);
        species.Organelles.Add(tool);
        species.OnEdited();
        return species;
    }

    private static Species CreateRoleSpecies(uint id, bool multicellular, params OrganelleTemplate[] tools)
    {
        // Match the size of the two-hex cells across stages to isolate toxin and pilus effects.
        if (multicellular)
        {
            var cellType = CreateCellType("Role", "single", CreateOrganelle("cytoplasm", new Hex(0, 0)));
            if (tools.Length == 0)
                cellType.ModifiableOrganelles.Add(CreateOrganelle("cytoplasm", new Hex(0, 1)));
            foreach (var organelle in tools)
                cellType.ModifiableOrganelles.Add(organelle);

            return CreateMulticellular(id, "Role", (cellType, new Hex(0, 0)));
        }

        var species = CreateMicrobe(id, "Role", "single", "cytoplasm");
        species.Morphology = new MorphologySettings(0, 0, 0, 300);
        foreach (var organelle in tools)
            species.Organelles.Add(organelle);

        species.OnEdited();
        return species;
    }

    private static SimulationCache.PredationToolsRawScores GetRaw(Species species)
    {
        var cache = CreateCache();
        return species switch
        {
            MicrobeSpecies microbe => cache.GetPredationToolsRawScores(microbe),
            MulticellularSpecies multicellular => cache.GetPredationToolsRawScores(multicellular),
            _ => throw new ArgumentException("Unsupported test fixture", nameof(species)),
        };
    }

    private static void AssertTooSmallToEngulf(Species predator, Species prey)
    {
        var cache = CreateCache();
        AssertThat(cache.GetEngulfingCellSize(predator))
            .IsLess(cache.GetBaseHexSizeForSpecies(prey) * Constants.ENGULF_SIZE_RATIO_REQ);
    }
}
