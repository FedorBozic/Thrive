using System.Collections.Generic;
using System.Linq;
using GdUnit4;
using Godot;
using Systems;
using static GdUnit4.Assertions;

/// <summary>
///   Tests the ATP budget and its breakdown as calculated by the process system.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class EnergyBalanceTests
{
    [TestCase]
    public void BacterialShapeChangesOnlyEnvelopeAndIonCostsAtFixedVolume()
    {
        var sphere = SimulationCacheTestFixtures.CreateMicrobe(1, "sphere", "single", "cytoplasm", "acetogenesis");
        sphere.Morphology = sphere.Morphology with { VolumeChange = 700 };
        sphere.OnEdited();
        var rod = sphere.Clone(true);
        rod.Morphology = rod.Morphology.ChangeForm(BacterialForm.Rod);
        rod.OnEdited();

        var cache = SimulationCacheTestFixtures.CreateCache();
        var biome = SimulationCacheTestFixtures.CreateBiome();
        var round = cache.GetEnergyBalanceForSpecies(sphere, biome).Maintenance.Base;
        var elongated = cache.GetEnergyBalanceForSpecies(rod, biome).Maintenance.Base;
        AssertThat(round.Total).IsEqualApprox(5.25f, 0.00001f);
        AssertThat(round.ProteinTurnover).IsEqualApprox(0.8f + 0.25f, 0.00001f);
        AssertThat(elongated.BasalCytoplasm).IsEqual(round.BasalCytoplasm);
        AssertThat(elongated.ProteinTurnover).IsEqual(round.ProteinTurnover);
        float area = rod.Organelles.BacterialGeometry!.Area;
        AssertThat(area).IsGreater(4.0f);
        AssertThat(elongated.Envelope).IsEqualApprox(0.30f * area, 0.00001f);
        AssertThat(elongated.IonHomeostasis).IsEqualApprox(0.45f * area, 0.00001f);
    }

    [TestCase]
    public void PatchPhChangesOnlyThePermeableShare()
    {
        var cell = SimulationCacheTestFixtures.CreateMicrobe(1, "cell", "single", "cytoplasm", "acetogenesis");
        cell.Morphology = cell.Morphology with
        {
            Composition = MembraneComposition.HighlyReinforced,
        };
        cell.OnEdited();
        var biome = CreateBiome(1);
        biome.Ph = 7.5f;
        var settings = new WorldGenerationSettings();
        var tolerance = new ResolvedMicrobeTolerances { ProcessSpeedModifier = 1, OsmoregulationModifier = 1.2f };
        var control = Balance(biome);
        var acidic = (BiomeConditions)biome.Clone();
        acidic.Ph = 5.5f;
        var preview = Balance(acidic);
        AssertThat(biome.Ph).IsEqual(7.5f);
        AssertThat(control.Maintenance.PhStress).IsEqual(0.0f);
        AssertThat(control.Maintenance.Base == preview.Maintenance.Base).IsTrue();
        AssertThat(preview.Maintenance.PhStress).IsEqualApprox(0.105f, 0.00001f);
        AssertThat(preview.Maintenance.Total).IsEqualApprox(1.37f * 1.2f, 0.00001f);
        AssertThat(preview.TotalConsumptionStationary - control.TotalConsumptionStationary)
            .IsEqualApprox(0.105f * 1.2f, 0.00001f);
        AssertThat(preview.TotalMovement).IsEqual(control.TotalMovement);
        var mean = (control.Maintenance + preview.Maintenance).Scale(0.5f);
        AssertThat(mean.PhStress).IsEqualApprox(0.0525f, 0.00001f);

        // At ten degrees above the range, the extra 25% applies to the pH-adjusted leak only.
        tolerance.BacterialTemperature = new MembraneTemperature(40, 10, 30);
        tolerance.ExcessPermeability = SimulationParameters.Instance.ProcessModifiers.Tolerances
            .ExcessPermeability(tolerance.BacterialTemperature);
        var hot = Balance(acidic);
        AssertThat(hot.Maintenance.Base == preview.Maintenance.Base).IsTrue();
        AssertThat(hot.Maintenance.PhStress).IsEqual(preview.Maintenance.PhStress);
        AssertThat(hot.Maintenance.TemperatureStress).IsEqualApprox(0.07875f, 0.00001f);
        AssertThat(hot.Maintenance.Total).IsEqualApprox(1.44875f * 1.2f, 0.00001f);
        AssertThat(hot.TotalMovement).IsEqual(control.TotalMovement);
        var mixed = (preview.Maintenance + hot.Maintenance).Scale(0.5f);
        AssertThat(mixed.TemperatureStress).IsEqualApprox(0.039375f, 0.00001f);

        EnergyBalanceInfoFull Balance(IBiomeConditions water)
        {
            var result = new EnergyBalanceInfoFull();
            ProcessSystem.ComputeEnergyBalanceFull(cell.Organelles.Organelles, water, tolerance, 1, cell.MembraneType,
                Vector3.Zero, true, false, settings, CompoundAmountType.Current, null, null, result);
            return result;
        }
    }

    [TestCase]
    public void EditorMaintenanceIncludesUnscaledOrganicTransportAndSeparatesMovement()
    {
        var parameters = SimulationParameters.Instance;
        var shape = default(MorphologySettings) with { VolumeChange = 700, OrganicShare = 10 };
        var geometry = new BacterialGeometry(shape);
        var systems = new OrganelleTemplate[]
        {
            new(parameters.GetOrganelleType("cytoplasm"), default, 0) { BacterialGeometry = geometry },
            new(parameters.GetOrganelleType("glycogenGranules"), new Hex(1, 0), 0) { BacterialGeometry = geometry },
        };
        var membrane = new MembraneType { OsmoregulationFactor = 0.75f };
        var settings = new WorldGenerationSettings
        {
            Difficulty = new CustomDifficulty { EnergyCostMultiplier = 0.8f },
        };
        var tolerance = new ResolvedMicrobeTolerances
        {
            ProcessSpeedModifier = 1,
            OsmoregulationModifier = 1.2f,
            SliderOsmoregulationAdditionalModifier = 0.1f,
        };
        var result = new EnergyBalanceInfoFull();
        ProcessSystem.ComputeEnergyBalanceFull(systems, CreateBiome(1), tolerance, 1, membrane,
            Vector3.Zero, true, true, settings, CompoundAmountType.Current, null, null, result);
        var demand = result.Maintenance;
        AssertThat(demand.Base.Envelope).IsEqualApprox(1.2f, 0.00001f);
        AssertThat(demand.Base.IonHomeostasis).IsEqualApprox(1.8f, 0.00001f);
        AssertThat(demand.Base.BasalCytoplasm).IsEqualApprox(1.2f, 0.00001f);
        AssertThat(demand.Base.ProteinTurnover).IsEqualApprox(0.8f + 0.32f, 0.00001f);
        AssertThat(demand.OrganicTransport).IsEqualApprox(0.8f, 0.00001f);
        float modified = 5.32f * 0.75f * 1.3f * 0.8f;
        AssertThat(result.Consumption[EnergyBalanceInfoFull.OSMOREGULATION_KEY])
            .IsEqualApprox(modified + 0.8f, 0.00001f);
        AssertThat(result.TotalConsumptionStationary).IsEqualApprox(modified + 0.8f, 0.00001f);
        AssertThat(result.TotalConsumption).IsEqualApprox(modified + 0.8f + 3.2f, 0.00001f);
        var attached = demand.WithActivity(true, 3, 5, 0.6f);
        AssertThat(attached.Total).IsEqualApprox(modified * 1.03f * 0.7f + 0.8f, 0.00001f);
        var aggregate = new EnergyBalanceInfoSimple();
        aggregate.Add(result);
        aggregate.Add(result);
        AssertThat(aggregate.Maintenance).IsEqual(demand.Scale(2));
        aggregate.Clear();
        AssertThat(aggregate.Maintenance).IsEqual(default(CellularMaintenance));
    }

    [TestCase]
    public void PhysicalOrganellesKeepTheirMinimumAndColonyDiscount()
    {
        var minimum = default(MaintenanceDemand).ForLayout(null);
        AssertThat(minimum.Organelles).IsEqual(1.0f);
        var cost = CellularMaintenance.Calculate(new MaintenanceDemand(Organelles: 6), new MembraneType(), 1, 1,
            null, 5.5f, null, 0);
        AssertThat(cost.WithActivity(false, 1, 0, 0).Total).IsEqual(6.0f);
        AssertThat(cost.WithActivity(false, 4, 0, 0).Colony).IsEqualApprox(-1.0f, 0.00001f);
        AssertThat(cost.WithActivity(false, 4, 0, 0).Total).IsEqualApprox(5.0f, 0.00001f);
    }

    [TestCase]
    public void LiveMaintenanceKeepsRequestedRatesSeparateFromLimitedTransfers()
    {
        var account = new CompoundFlowAccount();
        var bag = new CompoundBag(1) { FlowAccount = account };
        bag.Compounds[Compound.ATP] = 0.25f;
        var cost = new CellularMaintenance(new MaintenanceDemand(0.30f, 0.45f, 0.15f, 0.35f));
        var transport = CellularMaintenance.ForTransport(default(MorphologySettings) with { OrganicShare = 10 });
        account.BeginTick(bag, 0.5f);
        transport.Pay(bag, 0.5f);
        cost.Pay(bag, 0.5f);
        account.BeginTick(bag, 0.5f);
        transport.Pay(bag, 0.5f);
        cost.WithActivity(true, 1, 4, 1).Pay(bag, 0.5f);
        account.BeginTick(bag, 0.5f);
        var flow = account.Rates[(Compound.ATP, CellularMaintenance.FlowSource, false)];
        AssertThat(flow.Actual).IsEqualApprox(0.25f, 0.00001f);
        AssertThat(account.Maintenance.Attachment).IsEqualApprox(-0.25f, 0.00001f);
        AssertThat(account.Maintenance.Total).IsEqualApprox(1.10f, 0.00001f);
        AssertThat(flow.Actual + flow.Extra).IsEqualApprox(account.Maintenance.Total, 0.00001f);
        AssertThat(MaintenanceDisplay.Describe(account.Maintenance))
            .Contains(Localization.Translate("MAINTENANCE_ATTACHMENT"));
        account.BeginTick(bag, 1);
        AssertThat(account.Maintenance.Total).IsEqual(0.0f);
    }

    [TestCase]
    public void DirectionalMotorBudgetMatchesTheDriveAndDoesNotChargeForIdleSteering()
    {
        var shape = default(MorphologySettings).ChangeForm(BacterialForm.Rod);
        var geometry = new BacterialGeometry(shape);
        var parameters = SimulationParameters.Instance;
        var system = new OrganelleTemplate(parameters.GetOrganelleType("flagellum"), default, 0)
        {
            BacterialGeometry = geometry,
            ModifiableUpgrades = new OrganelleUpgrades
            {
                CustomUpgradeData = new FlagellumUpgrades(0.5f,
                    new FlagellarDistribution(FlagellarArrangement.Lophotrichous, 5, 75, 30)),
            },
        };
        var organelles = new OrganelleTemplate[]
        {
            new(parameters.GetOrganelleType("cytoplasm"), default, 0) { BacterialGeometry = geometry },
            system,
        };
        var drive = FlagellarDrive.From(system);
        var biome = CreateBiome(1);
        var tolerances = new ResolvedMicrobeTolerances { ProcessSpeedModifier = 1, OsmoregulationModifier = 1 };
        var settings = new WorldGenerationSettings
        {
            Difficulty = new CustomDifficulty { EnergyCostMultiplier = 0.8f },
        };
        var forward = Balance(Vector3.Forward);
        var reverse = Balance(Vector3.Back);
        AssertThat(forward.Flagella).IsEqualApprox(drive.RunCost * settings.EnergyCostMultiplier, 0.0001f);
        AssertThat(reverse.Flagella).IsEqual(0.0f);
        AssertThat(forward.TotalConsumptionStationary).IsEqual(reverse.TotalConsumptionStationary);

        EnergyBalanceInfoSimple Balance(Vector3 direction)
        {
            var result = new EnergyBalanceInfoSimple();
            ProcessSystem.ComputeEnergyBalanceSimple(organelles, biome, tolerances, 1, parameters.GetMembrane("single"),
                direction, true, true, settings, CompoundAmountType.Current, null, null, result);
            return result;
        }
    }

    [TestCase]
    public void SurfaceMotorsCannotReplaceSwimmingMotorsInOpenWater()
    {
        var parameters = SimulationParameters.Instance;
        var geometry = new BacterialGeometry(default);
        var membrane = parameters.GetMembrane("single");
        var cytoplasm = new OrganelleTemplate(parameters.GetOrganelleType("cytoplasm"), default, 0)
        {
            BacterialGeometry = geometry,
        };
        var pili = new OrganelleTemplate(parameters.GetOrganelleType("pilus"), new Hex(1, 0), 0)
        {
            BacterialGeometry = geometry,
        };
        var settings = pili.ModifiableUpgrades = new OrganelleUpgrades();
        settings.SetSlider(pili.Definition.Sliders[PilusStrength.LocomotionId], 5);
        var motor = new OrganelleTemplate(parameters.GetOrganelleType("flagellum"), new Hex(-1, 0), 0)
        {
            BacterialGeometry = geometry,
        };
        foreach (bool estimate in new[] { true, false })
        {
            float slow = MicrobeInternalCalculations.CalculateSpeed([cytoplasm], membrane, 0, true, 1, estimate);
            float withPili = MicrobeInternalCalculations.CalculateSpeed([cytoplasm, pili], membrane, 0, true, 1,
                out var passiveThrust, estimate);
            float swimming = MicrobeInternalCalculations.CalculateSpeed([cytoplasm, motor], membrane, 0, true, 1,
                out var activeThrust, estimate);
            AssertThat(passiveThrust.Motors).IsEqual(0.0f);
            AssertThat(activeThrust.Motors).IsGreater(0.0f);
            AssertThat(activeThrust.Body).IsEqualApprox(
                MicrobeInternalCalculations.CalculateBaseMovement(membrane, 0, 1, true), 0.0001f);
            AssertThat(slow).IsGreater(0.0f).IsLess(swimming * 0.2f);
            AssertThat(withPili).IsLess(swimming * 0.2f);
        }
    }

    [TestCase(0)]
    [TestCase(65)]
    [TestCase(100)]
    public void FilamentStrokeChangesForwardSpeedAndMovementCostButNotIdleCost(int strength)
    {
        var shape = default(MorphologySettings).ChangeForm(BacterialForm.Filament) with { Undulation = strength };
        var geometry = new BacterialGeometry(shape);
        var parameters = SimulationParameters.Instance;
        var organelles = new OrganelleTemplate[]
        {
            new(parameters.GetOrganelleType("cytoplasm"), default, 0) { BacterialGeometry = geometry },
        };
        var membrane = parameters.GetMembrane("single");
        var biome = CreateBiome(1);
        var tolerances = new ResolvedMicrobeTolerances { ProcessSpeedModifier = 1, OsmoregulationModifier = 1 };
        var forward = Balance(Vector3.Forward);
        var sideways = Balance(Vector3.Right);
        float baseCost = Constants.BASE_MOVEMENT_ATP_COST * geometry.Swimming;
        AssertThat(sideways.BaseMovement).IsEqualApprox(baseCost, 0.0001f);
        AssertThat(forward.BaseMovement).IsEqualApprox(baseCost * (1 + shape.StrokeCost), 0.0001f);
        AssertThat(forward.TotalConsumptionStationary).IsEqual(sideways.TotalConsumptionStationary);
        var speed = MicrobeInternalCalculations.CalculateSpeed(organelles, membrane, 0, true, 1, morphology: shape);
        var passive = MicrobeInternalCalculations.CalculateSpeed(organelles, membrane, 0, true, 1,
            morphology: shape with { Undulation = 0 });
        float baseline = strength == 0 ? 1 : Constants.NON_MOTILE_THRUST_MULTIPLIER;
        AssertThat(speed / passive).IsEqualApprox((1 + shape.StrokeThrust) / baseline, 0.0001f);

        EnergyBalanceInfoSimple Balance(Vector3 direction)
        {
            var result = new EnergyBalanceInfoSimple();
            ProcessSystem.ComputeEnergyBalanceSimple(organelles, biome, tolerances, 1, membrane, direction,
                true, false, new WorldGenerationSettings(), CompoundAmountType.Current, null, null, result);
            return result;
        }
    }

    [TestCase(true, true)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    [TestCase(false, false)]
    public void FullBalance_AccountsForProcessAndMovementCosts(bool includeMovement, bool isPlayerSpecies)
    {
        const float specialization = 1.5f;
        const float playerEnergyCostMultiplier = 0.8f;

        var parameters = SimulationParameters.Instance;
        var cytoplasm = parameters.GetOrganelleType("cytoplasm");
        var toxinVacuole = parameters.GetOrganelleType("oxytoxy");
        var flagellum = parameters.GetOrganelleType("flagellum");
        var cilia = parameters.GetOrganelleType("cilia");
        var organelles = new OrganelleTemplate[]
        {
            new(cytoplasm, new Hex(0, 0), 0),
            new(cytoplasm, new Hex(0, 1), 0),
            new(toxinVacuole, new Hex(0, -1), 0),
            new(flagellum, new Hex(1, 0), 0),
            new(flagellum, new Hex(-1, 0), 0),
            new(cilia, new Hex(-1, 1), 0),
        };

        var biome = CreateBiome(1.0f);
        var tolerances = new ResolvedMicrobeTolerances
        {
            ProcessSpeedModifier = 0.5f,
            OsmoregulationModifier = 1.25f,
            SliderOsmoregulationAdditionalModifier = 0.25f,
        };

        var settings = new WorldGenerationSettings
        {
            Difficulty = new CustomDifficulty { EnergyCostMultiplier = playerEnergyCostMultiplier },
        };

        var membrane = new MembraneType { OsmoregulationFactor = 0.6f };

        var result = new EnergyBalanceInfoFull();
        result.SetupTrackingForRequiredCompounds();

        // The flagella on opposite sides of the cell can only contribute one at a time to this direction.
        var direction = -Hex.AxialToCartesian(new Hex(1, 0)).Normalized();
        ProcessSystem.ComputeEnergyBalanceFull(organelles, biome, tolerances, specialization, membrane, direction,
            includeMovement, isPlayerSpecies, settings, CompoundAmountType.Current, null, null, result);

        var glycolysis = parameters.GetBioProcess("glycolysis_cytoplasm");
        var toxinSynthesis = parameters.GetBioProcess("cytotoxinSynthesis");
        var atp = SimulationParameters.GetCompound(Compound.ATP);
        var glucose = SimulationParameters.GetCompound(Compound.Glucose);
        var processSpeed = tolerances.ProcessSpeedModifier * specialization;
        var glycolysisRate = 2 * cytoplasm.Processes![glycolysis.InternalName] * processSpeed;
        var toxinSynthesisRate = toxinVacuole.Processes![toxinSynthesis.InternalName] * processSpeed;
        var production = glycolysis.Outputs[atp] * glycolysisRate;
        var toxinCost = toxinSynthesis.Inputs[atp] * toxinSynthesisRate;
        var energyCostMultiplier = isPlayerSpecies ? playerEnergyCostMultiplier : 1.0f;
        var hexCount = organelles.Sum(o => o.Definition.HexCount);
        var osmoregulation = Constants.ATP_COST_FOR_OSMOREGULATION * hexCount * membrane.OsmoregulationFactor *
            (tolerances.OsmoregulationModifier + tolerances.SliderOsmoregulationAdditionalModifier) *
            energyCostMultiplier;
        var baseMovement = Constants.BASE_MOVEMENT_ATP_COST * hexCount * energyCostMultiplier;
        var flagellumCost = Constants.FLAGELLA_ENERGY_COST * energyCostMultiplier;
        var ciliaCost = Constants.CILIA_ENERGY_COST * energyCostMultiplier;
        var movement = baseMovement + flagellumCost + ciliaCost;
        var stationaryConsumption = toxinCost + osmoregulation;
        var totalConsumption = stationaryConsumption + (includeMovement ? movement : 0);

        AssertThat(result.SpecializationFactor).IsEqual(specialization);
        AssertThat(result.TotalProduction).IsEqualApprox(production, 0.0001f);
        AssertThat(result.BaseMovement).IsEqualApprox(baseMovement, 0.0001f);
        AssertThat(result.Flagella).IsEqualApprox(includeMovement ? flagellumCost : 0, 0.0001f);
        AssertThat(result.Cilia).IsEqualApprox(includeMovement ? ciliaCost : 0, 0.0001f);
        AssertThat(result.Osmoregulation).IsEqualApprox(osmoregulation, 0.0001f);
        AssertThat(result.TotalConsumptionStationary).IsEqualApprox(stationaryConsumption, 0.0001f);
        AssertThat(result.TotalConsumption).IsEqualApprox(totalConsumption, 0.0001f);
        AssertThat(result.FinalBalanceStationary).IsEqualApprox(production - stationaryConsumption, 0.0001f);
        AssertThat(result.FinalBalance).IsEqualApprox(production - totalConsumption, 0.0001f);

        AssertThat(result.Production["cytoplasm"]).IsEqualApprox(production, 0.0001f);
        AssertThat(result.ProductionRequiresCompounds!["cytoplasm"][Compound.Glucose])
            .IsEqualApprox(glycolysis.Inputs[glucose] * glycolysisRate, 0.0001f);
        AssertThat(result.Consumption["oxytoxy"]).IsEqualApprox(toxinCost, 0.0001f);
        AssertThat(result.Consumption["osmoregulation"]).IsEqualApprox(osmoregulation, 0.0001f);
        AssertThat(result.Consumption.ContainsKey("baseMovement")).IsEqual(includeMovement);

        if (includeMovement)
        {
            AssertThat(result.TotalMovement).IsEqualApprox(movement, 0.0001f);
            AssertThat(result.Consumption["baseMovement"]).IsEqualApprox(baseMovement, 0.0001f);
            AssertThat(result.Consumption["flagellum"]).IsEqualApprox(flagellumCost, 0.0001f);
            AssertThat(result.Consumption["cilia"]).IsEqualApprox(ciliaCost, 0.0001f);
        }

        AssertThat(result.Consumption.Values.Sum()).IsEqualApprox(totalConsumption, 0.0001f);
    }

    [TestCase(CompoundAmountType.Current, 1.0f, 0.5f)]
    [TestCase(CompoundAmountType.Average, 1.0f, 0.25f)]
    [TestCase(CompoundAmountType.Current, 0.0f, 0.0f)]
    public void SimpleBalance_UsesRequestedOxygenLevelAndRequiresGlucose(CompoundAmountType amountType,
        float glucoseAmount, float expectedRespirationFraction)
    {
        var parameters = SimulationParameters.Instance;
        var mitochondrion = parameters.GetOrganelleType("mitochondrion");
        var organelles = new OrganelleTemplate[] { new(mitochondrion, new Hex(0, 0), 0) };
        var biome = CreateBiome(glucoseAmount);
        var respiration = parameters.GetBioProcess("respiration");
        var oxygen = SimulationParameters.GetCompound(Compound.Oxygen);
        var fullSpeedOxygen = respiration.Inputs[oxygen];

        biome.CurrentCompoundAmounts[Compound.Oxygen] = new BiomeCompoundProperties { Ambient = fullSpeedOxygen / 2 };
        biome.AverageCompounds[Compound.Oxygen] = new BiomeCompoundProperties { Ambient = fullSpeedOxygen / 4 };

        var tolerances = new ResolvedMicrobeTolerances { ProcessSpeedModifier = 1, OsmoregulationModifier = 1 };
        var membrane = parameters.GetMembrane("single");
        var settings = new WorldGenerationSettings();
        var microbeBalance = new EnergyBalanceInfoSimple();
        var cellTypeBalance = new EnergyBalanceInfoSimple();

        ProcessSystem.ComputeEnergyBalanceSimple(organelles, biome, tolerances, 1.0f, membrane, Vector3.Zero,
            false, false, settings, amountType, null, null, microbeBalance);
        ProcessSystem.ComputeEnergyBalanceSimple((IReadOnlyCollection<IReadOnlyOrganelleTemplate>)organelles, biome,
            tolerances, 1.0f, membrane, Vector3.Zero, false, false, settings, amountType, null, null, cellTypeBalance);

        var atp = SimulationParameters.GetCompound(Compound.ATP);
        var production = respiration.Outputs[atp] * mitochondrion.Processes![respiration.InternalName] *
            expectedRespirationFraction;
        var osmoregulation = Constants.ATP_COST_FOR_OSMOREGULATION * mitochondrion.HexCount *
            membrane.OsmoregulationFactor;
        var baseMovement = Constants.BASE_MOVEMENT_ATP_COST * mitochondrion.HexCount;

        foreach (var balance in new[] { microbeBalance, cellTypeBalance })
        {
            AssertThat(balance.TotalProduction).IsEqualApprox(production, 0.0001f);
            AssertThat(balance.BaseMovement).IsEqualApprox(baseMovement, 0.0001f);
            AssertThat(balance.TotalConsumption).IsEqualApprox(osmoregulation, 0.0001f);
            AssertThat(balance.FinalBalance).IsEqualApprox(production - osmoregulation, 0.0001f);
        }
    }

    private static BiomeConditions CreateBiome(float glucoseAmount)
    {
        return new BiomeConditions(new Dictionary<Compound, BiomeCompoundProperties>
        {
            [Compound.Glucose] = new() { Amount = glucoseAmount },
        }, null, null, null, null)
        {
            Chunks = new Dictionary<string, ChunkConfiguration>(),
        };
    }
}
