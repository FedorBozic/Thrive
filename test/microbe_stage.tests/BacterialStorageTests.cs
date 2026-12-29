using System.Collections.Generic;
using Components;
using GdUnit4;
using Systems;
using static GdUnit4.Assertions;
using static SimulationCacheTestFixtures;

/// <summary>
///   Compares the actual storage paths used at spawn, in editor estimates and in selection.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class BacterialStorageTests
{
    [TestCase(0, 0, false)]
    [TestCase(80, -60, false)]
    [TestCase(0, 100, false)]
    [TestCase(0, 0, true)]
    [TestCase(80, -60, true)]
    [TestCase(0, 100, true)]
    public void LimitsAgreeAcrossLiveCellsEditorAndAutoEvo(int elongation, int size, bool granules)
    {
        var species = CreateMicrobe(352, "Pools", "single", "cytoplasm", "acetogenesis", "rusticyanin");
        if (granules)
            species.Organelles.Add(CreateOrganelle("glycogenGranules", new Hex(12, 0)));

        species.Morphology = new MorphologySettings(elongation, 0, 0, size);
        species.OnEdited();
        var factor = species.Physiology.StorageFactor;
        var layout = new OrganelleLayout<PlacedOrganelle>();
        layout.SetBacterialShape(species.Morphology);
        foreach (var system in species.Organelles)
            layout.Add(new PlacedOrganelle(system.Definition, system.Position, system.Orientation, null));

        var container = new OrganelleContainer { Organelles = layout };
        var storage = new CompoundStorage { Compounds = new CompoundBag(0) };
        container.CalculateOrganelleLayoutStatistics(1);
        container.UpdateCompoundBagStorageFromOrganelles(ref storage, 1, factor);
        var cache = CreateCache();
        var editor = new StorageValueBreakdown();
        var specific = MicrobeInternalCalculations.GetTotalSpecificCapacity(species.Organelles, factor,
            out var nominal, editor);
        AssertBits(nominal, species.NominalStorageCapacity);
        AssertBits(nominal, storage.Compounds.NominalCapacity);
        var balances = new Dictionary<Compound, CompoundBalance>();
        foreach (var definition in SimulationParameters.Instance.GetAllCompounds().Values)
        {
            if (definition.BacterialStorage == null)
                continue;

            var id = definition.ID;
            float actual = storage.Compounds.GetCapacityForCompound(id, true);
            AssertThat(actual).IsGreater(0.0f);
            AssertBits(cache.GetStorageCapacity(species, id), actual);
            AssertThat(nominal + specific.GetValueOrDefault(id)).IsEqualApprox(actual, 0.000001f);
            AssertThat(editor.NominalStorage.Total + editor.SpecificStorage.GetValueOrDefault(id).Total)
                .IsEqualApprox(actual, 0.000001f);
            AssertThat(species.InitialCompounds.GetValueOrDefault(id)).IsLessEqual(actual + 0.000001f);
            balances[id] = new CompoundBalance { Production = 2 };
        }

        ProcessSystem.ComputeCompoundFillTimes(balances, nominal, specific);
        foreach (var (id, balance) in balances)
        {
            AssertThat(balance.FillTime * 2).IsEqualApprox(storage.Compounds.GetCapacityForCompound(id, true),
                0.000001f);
        }
    }

    [TestCase]
    public void GranulesCostMaterialAndAddEmptySpaceOnceEvenWhileDividing()
    {
        var parent = CreateMicrobe(354, "Simple", "single", "cytoplasm");
        var cell = CreateMicrobe(355, "Storing", "single", "cytoplasm", "glycogenGranules");
        var cache = CreateCache();
        AssertThat(cell.Physiology.CytoplasmLoad).IsGreater(parent.Physiology.CytoplasmLoad);
        AssertThat(cell.Physiology.ProteinLoad).IsGreater(parent.Physiology.ProteinLoad);
        AssertThat(cell.BiomassPerCell).IsGreater(parent.BiomassPerCell);
        AssertBits(cache.GetStorageCapacity(parent, Compound.Glucose), 0.75f);
        AssertBits(cache.GetStorageCapacity(cell, Compound.Glucose, out float extra), 2.25f);
        AssertBits(extra, 1.5f);
        AssertBits(parent.InitialCompounds[Compound.Glucose], cell.InitialCompounds[Compound.Glucose]);
        foreach (var compound in new[] { Compound.ATP, Compound.Ammonia, Compound.Phosphates })
            AssertBits(cache.GetStorageCapacity(cell, compound), cache.GetStorageCapacity(parent, compound));

        var bag = new CompoundBag(cell.NominalStorageCapacity);
        var shape = cell.Organelles.BacterialGeometry!;
        var granules = cell.Organelles[1].Definition;
        var dividing = new[]
        {
            new PlacedOrganelle(cell.Organelles[0].Definition, default, 0, null, shape),
            new PlacedOrganelle(granules, new Hex(1, 0), 0, null, shape),
            new PlacedOrganelle(granules, new Hex(2, 0), 0, null, shape) { IsDuplicate = true },
        };
        MicrobeInternalCalculations.UpdateSpecificCapacities(bag, dividing, cell.Physiology.StorageFactor);
        AssertBits(bag.GetCompoundAmount(Compound.Glucose), 0);
        AssertBits(bag.AddCompound(Compound.Glucose, 5, true), 2.25f);
        AssertBits(bag.TakeCompound(Compound.Glucose, 2), 2);
        AssertBits(bag.TakeCompound(Compound.Glucose, 2), 0.25f);
        AssertBits(bag.GetCompoundAmount(Compound.Glucose), 0);

        var night = new DummyLightCycle { SecondsUntilNightStart = 0 };
        var fill = new Dictionary<Compound, (float, float)> { [Compound.Glucose] = (1, 0.75f) };
        bag.AddCompound(Compound.Glucose, 0.5f, true);
        MicrobeInternalCalculations.GiveNearNightInitialCompoundBuff(bag, fill, night);
        AssertBits(bag.GetCompoundAmount(Compound.Glucose), 0.75f);
        MicrobeInternalCalculations.GiveNearNightInitialCompoundBuff(bag, fill, night);
        AssertBits(bag.GetCompoundAmount(Compound.Glucose), 0.75f);
    }

    [TestCase]
    public void GrowthAndSurfaceBindingAreIndependentOfExtraPathways()
    {
        var cell = CreateMicrobe(353, "Simple", "single", "cytoplasm");
        var extra = cell.Clone(true);
        extra.Organelles.Add(CreateOrganelle("acetogenesis", new Hex(3, 0)));
        extra.OnEdited();
        var cache = CreateCache();
        AssertBits(cache.GetStorageCapacity(extra, Compound.Glucose), cache.GetStorageCapacity(cell, Compound.Glucose));
        AssertBits(cache.GetStorageCapacity(extra, Compound.Ammonia), cache.GetStorageCapacity(cell, Compound.Ammonia));
        AssertThat(cache.GetStorageCapacity(extra, Compound.Ammonia))
            .IsLess(cache.GetStorageCapacity(extra, Compound.Phosphates));
        extra.Morphology = new MorphologySettings(100, 0, 0);
        extra.OnAttemptedInAutoEvo(true, false);
        AssertThat(cache.GetStorageCapacity(extra, Compound.Iron)).IsGreater(cache.GetStorageCapacity(cell,
            Compound.Iron));
        AssertBits(cache.GetStorageCapacity(extra, Compound.Glucose), cache.GetStorageCapacity(cell, Compound.Glucose));
        extra.Morphology = new MorphologySettings(0, 0, 0, 100);
        extra.OnAttemptedInAutoEvo(true, false);
        AssertBits(cache.GetStorageCapacity(extra, Compound.Glucose), 1.5f);
        AssertBits(cache.GetStorageCapacity(cell, Compound.Glucose), 0.75f);
        cache.Clear();
        AssertBits(cache.GetStorageCapacity(extra, Compound.Glucose), 1.5f);
    }

    [TestCase(-60)]
    [TestCase(100)]
    public void CytoplasmRingAndCapacityUseTheSameCellSize(int size)
    {
        var shape = new MorphologySettings(0, 0, 0, size);
        var cytoplasm = CreateOrganelle("cytoplasm", new Hex(0, 0));
        const float expression = 0.75f;
        var budget = BacterialPhysiology.Calculate(new[] { cytoplasm }, shape, cytoplasm, expression);
        var contribution = BacterialPhysiology.SystemDemand(cytoplasm, shape.RelativeVolume, cytoplasm, expression);
        AssertThat(budget.CytoplasmLoad).IsEqualApprox(0.2f * expression, 0.000001f);
        AssertBits(contribution.Interior / shape.RelativeVolume, budget.CytoplasmLoad);
        AssertThat(contribution.Enzymes).IsEqualApprox(0.1f * expression * shape.RelativeVolume, 0.000001f);
    }

    [TestCase]
    public void FlowAccountMeasuresOnlyAcceptedMaterialAndKeepsShortfallsSeparate()
    {
        var bag = new CompoundBag(2);
        var account = new CompoundFlowAccount();
        bag.FlowAccount = account;
        bag.SetCompoundCapacity(Compound.Glucose, 0.5f);
        account.BeginTick(bag, 1);
        bag.AddCompound(Compound.Glucose, 1, true, "FLOW_ABSORPTION");
        bag.AddCompound(Compound.Glucose, 1, true, "FLOW_ABSORPTION");
        bag.TakeCompound(Compound.Glucose, 0.75f, "glycolysis", true);
        account.BeginTick(bag, 1);
        AssertBits(account.Rates[(Compound.Glucose, "FLOW_ABSORPTION", true)].Actual, 0.5f);
        var demand = account.Rates[(Compound.Glucose, "glycolysis", false)];
        AssertBits(demand.Actual, 0.5f);
        AssertBits(demand.Extra, 0.25f);
        AssertBits(account.Net[Compound.Glucose], 0);
        account.BeginTick(bag, 1);
        AssertThat(account.Rates.Count).IsEqual(0);
    }

    [TestCase]
    public void ShrinkingAndRefillingDoNotCreateOrDestroyMaterial()
    {
        var bag = new CompoundBag(1);
        AssertBits(bag.AddCompound(Compound.Glucose, 1, true), 1);
        bag.SetCompoundCapacity(Compound.Glucose, 0.5f);
        AssertBits(bag.AddCompound(Compound.Glucose, 1, true), 0);
        bag.TopUpCompound(Compound.Glucose, 2);
        bag.AddExtraInitialCompoundIfUnderStorageLimit(Compound.Glucose, 0.5f);
        AssertBits(bag.GetCompoundAmount(Compound.Glucose), 1);
        AssertBits(bag.TakeCompound(Compound.Glucose, 0.75f), 0.75f);
        AssertBits(bag.AddCompound(Compound.Glucose, 1, true), 0.25f);
        AssertBits(bag.TakeCompound(Compound.Glucose, 2), 0.5f);
        AssertBits(bag.GetCompoundAmount(Compound.Glucose), 0);
    }
}
