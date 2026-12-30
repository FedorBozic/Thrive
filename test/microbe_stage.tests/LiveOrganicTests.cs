using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Arch.Core.Extensions;
using AutoEvo;
using Components;
using GdUnit4;
using Godot;
using Saving.Serializers;
using SharedBase.Archive;
using Systems;
using static GdUnit4.Assertions;

[TestSuite]
[RequireGodotRuntime]
public class LiveOrganicTests
{
    private const Compound DOM = Compound.DissolvedOrganicMatter;

    [TestCase]
    public void ChemicalViewAndReceptorsSampleTheSameWaterWithoutPassiveImport()
    {
        using var sample = new Sample();
        var clouds = sample.Clouds;
        var position = Vector3.Right * clouds.Resolution;
        clouds.AddCloud(DOM, 400, position);
        var result = new Dictionary<Compound, float>();
        clouds.GetAllAvailableAt(position, result);
        AssertThat(result.ContainsKey(DOM)).IsFalse();
        clouds.ToggleChemicalView();
        clouds.GetAllAvailableAt(position, result, false);
        AssertThat(result[DOM]).IsEqual(400.0f);
        AssertThat(clouds.FindCompoundNearPoint(Vector3.Zero, DOM, 40).HasValue).IsTrue();
        var bag = new CompoundBag(10);
        bag.SetUseful(DOM);
        clouds.AbsorbCompounds(position, 3, bag, null, 1, 1);
        AssertThat(bag.GetCompoundAmount(DOM)).IsEqual(0.0f);
        AssertThat(clouds.AmountAvailable(DOM, position, 1)).IsEqual(400.0f);
    }

    [TestCase]
    public void CorpseCloudStaysLocalThroughSaveAndIsOnlyCollectedOnce()
    {
        using var sample = new Sample();
        const Compound food = Compound.Glucose;
        var here = new Vector3(-3, 0, 3);
        var away = here + Vector3.Right * 40;
        sample.Clouds.AddCorpseCloud(food, 1, here);
        sample.Clouds.AddCloud(food, 1 / Constants.ABSORPTION_RATIO, away);
        using var loaded = new Sample(sample.Clouds);
        var clouds = loaded.Clouds;
        var bag = new CompoundBag(1);
        bag.SetUseful(food);

        for (int i = 0; i < 10; ++i)
            clouds._Process(0.2);

        float LocalAmount(Vector3 point) => clouds.AmountAvailable(food, point, 1) * Constants.ABSORPTION_RATIO;

        AssertThat(LocalAmount(here)).IsEqualApprox(1, 0.0001f);
        AssertThat(LocalAmount(away)).IsLess(0.9f);
        AssertThat(clouds.FindCorpseCloud(here, bag, 6).HasValue).IsTrue();
        AssertThat(clouds.FindCorpseCloud(away, bag, 6).HasValue).IsFalse();
        bag.AddCompound(food, 0.75f);
        clouds.AbsorbCompounds(here, 3, bag, null, 1000, 1);
        AssertThat(bag.GetCompoundAmount(food)).IsEqualApprox(1, 0.0001f);
        AssertThat(clouds.FindCorpseCloud(here, bag, 6).HasValue).IsFalse();
        clouds._Process(0.5);
        AssertThat(LocalAmount(here)).IsEqualApprox(0.75f, 0.0001f);

        var rival = new CompoundBag(1);
        rival.SetUseful(food);
        clouds.AbsorbCompounds(here, 3, rival, null, 1000, 1);
        clouds._Process(0.5);
        AssertThat(rival.GetCompoundAmount(food)).IsEqualApprox(0.75f, 0.0001f);
        AssertThat(LocalAmount(here)).IsEqualApprox(0, 0.0001f);
        AssertThat(clouds.FindCorpseCloud(here, rival, 6).HasValue).IsFalse();
    }

    [TestCase]
    public void SpillOnlyHoldsItsOwnShareUntilItDisperses()
    {
        using var sample = new Sample();
        var clouds = sample.Clouds;
        const Compound food = Compound.Glucose;
        var here = Vector3.Zero;
        var bag = new CompoundBag(1);
        bag.SetUseful(food);
        clouds.AddCloud(food, 1 / Constants.ABSORPTION_RATIO, here);
        clouds.AddCorpseCloud(food, 1, here);
        clouds._Process(0.5);
        float heldAndFree = clouds.AmountAvailable(food, here, 1) * Constants.ABSORPTION_RATIO;
        AssertThat(heldAndFree).IsGreaterEqual(1.0f);
        AssertThat(heldAndFree).IsLess(2.0f);

        // Advance only the spill clock to avoid a 90-second fluid simulation in the suite.
        foreach (var plane in clouds.GetChildren().Cast<CompoundCloudPlane>())
        {
            plane.HoldCorpseClouds(90);
            plane.RestoreCorpseClouds();
        }

        AssertThat(clouds.FindCorpseCloud(here, bag, 6).HasValue).IsFalse();
        AssertThat(clouds.AmountAvailable(food, here, 1) * Constants.ABSORPTION_RATIO).IsEqual(heldAndFree);
        clouds._Process(0.5);
        AssertThat(clouds.AmountAvailable(food, here, 1) * Constants.ABSORPTION_RATIO).IsLess(heldAndFree);
    }

    [TestCase]
    public void PatchInventoryIsFiniteAndIndependentOfParticles()
    {
        using var sample = new Sample();
        var clouds = sample.Clouds;
        var patch = CreatePatch(0, 400);
        sample.Start(patch, 1);
        AssertThat(sample.Units()).IsEqual(0.0);
        clouds.AddCloud(Compound.Glucose, 100, Vector3.Zero);

        foreach (int particles in new[] { 0, 400 })
        {
            patch.CurrentSnapshot.OrganicMatter = new OrganicReservoir.Stock(120, particles);
            sample.Start(patch, particles + 2);
            double initial = sample.Units();
            sample.Advance(40);
            double released = sample.Units();
            AssertThat(initial).IsLess(released);

            // Seven samples per axis, half the opening concentration in the actual tile volume.
            double volume = 42 * 42 * MicrobeSpawner.MicrolitresPerArea;
            AssertThat(Math.Abs(released - 49 * 60 * volume)).IsLess(0.00001);
            AssertThat(clouds.AmountAvailable(Compound.Glucose, Vector3.Zero, 1)).IsEqual(100.0f);
            AssertThat(patch.CurrentSnapshot.OrganicMatter.Dissolved).IsEqual(120.0);
            sample.Advance(100);
            AssertThat(sample.Units()).IsEqual(released);
        }

        clouds.EmptyAllClouds();
        sample.Advance(1, Vector3.Right * 45);
        double fresh = sample.Units();
        sample.Advance(1);
        AssertThat(sample.Units()).IsEqual(fresh);
    }

    [TestCase]
    public void AccessibleConcentrationSetsTheImportRateInCarbonUnits()
    {
        double maximum = DissolvedOrganics.MaximumRate(5, 1);
        double units = maximum * DissolvedOrganics.Saturation(60) * DissolvedOrganics.GlucosePerUnit;
        var glucose = SimulationParameters.GetCompound(Compound.Glucose).Physical;
        AssertThat(glucose.ToAttomoles(units)).IsEqualApprox(1.2, 1e-8);
        AssertThat(DissolvedOrganics.Saturation(0)).IsEqual(0.0);
        AssertThat(DissolvedOrganics.MaximumRate(10, 1)).IsGreater(maximum).IsLess(2 * maximum);
        AssertThat(DissolvedOrganics.MaximumRate(5, 0.5)).IsEqualApprox(maximum / 2, 1e-10);
    }

    [TestCase]
    public void CompetitorsCannotOverdrawOrFeedBeyondGlucoseSpace()
    {
        using var sample = new Sample();
        var position = Vector3.Zero;
        sample.Clouds.AddCloud(DOM, 400, position);
        var water = sample.Clouds.Organics;
        double opening = sample.Units();
        float capacity = (float)(opening / 8);
        var bags = Enumerable.Range(0, 64).Select(_ => new CompoundBag(capacity)).ToArray();
        foreach (var bag in bags)
            bag.SetUseful(Compound.Glucose);

        AssertThat(water.Import(position, 0, 1, bags[0], 1)).IsEqual(0.0f);
        AssertThat(water.Import(position, 5, 0, bags[0], 1)).IsEqual(0.0f);
        var withdrawals = new float[bags.Length];
        Parallel.For(0, bags.Length, i => withdrawals[i] = water.Import(position, 5, 1, bags[i], 300));
        AssertThat(bags.Max(b => b.GetCompoundAmount(Compound.Glucose))).IsEqual(capacity);
        AssertThat(Math.Abs(withdrawals.Sum() / opening - 1)).IsLess(0.00001);
        double total = bags.Sum(b => b.GetCompoundAmount(Compound.Glucose));
        AssertThat(Math.Abs(total / opening - MicrobeSpecies.StructuralGlucose(1))).IsLess(0.00001);
        AssertThat(sample.Units()).IsEqual(0.0);
    }

    [TestCase]
    public void OnlyLiveCarriersStoreDomAndOrdinaryGlycolysisPaysOutLater()
    {
        using var sample = new Sample();
        var cell = sample.AddCell(0);
        var bag = cell.Get<CompoundStorage>().Compounds;
        var species = cell.Get<MicrobeSpeciesMember>().Species;
        var clouds = sample.Clouds;
        clouds.AddCloud(DOM, 100000, Vector3.Zero);
        sample.Tick();
        AssertThat(bag.GetCompoundAmount(Compound.ATP)).IsEqual(0.0f);
        species.Morphology = species.Morphology with { OrganicShare = 10 };
        species.IsBacteria = false;
        sample.Tick();
        species.IsBacteria = true;
        cell.Get<Health>().Dead = true;
        sample.Tick();
        cell.Get<Health>().Dead = false;
        AssertThat(clouds.AmountAvailable(DOM, Vector3.Zero, 1)).IsEqual(100000.0f);
        cell.Get<BioProcesses>().ATPProductionSpeedModifier = -1;
        double before = sample.Units();
        sample.Tick();
        float stored = bag.GetCompoundAmount(Compound.Glucose);
        AssertThat(stored).IsGreater(0.0f);
        AssertThat(bag.GetCompoundAmount(Compound.ATP)).IsEqual(0.0f);
        AssertThat(bag.GetCompoundAmount(DOM)).IsEqual(0.0f);
        double taken = before - sample.Units();
        AssertThat(cell.Get<CompoundAbsorber>().TotalAbsorbedCompounds![DOM]).IsEqualApprox((float)taken, 1e-7f);
        AssertThat((double)stored).IsEqualApprox(MicrobeSpecies.StructuralGlucose(taken), 1e-7);

        clouds.EmptyAllClouds();
        cell.Get<BioProcesses>().ATPProductionSpeedModifier = 0;
        sample.Tick();
        double burned = stored - bag.GetCompoundAmount(Compound.Glucose);
        AssertThat(burned).IsGreater(0.0);
        double expected = 2 * SimulationParameters.GetCompound(Compound.Glucose).Physical.ToAttomoles(burned);
        AssertThat((double)bag.GetCompoundAmount(Compound.ATP)).IsEqualApprox(expected, 1e-5);
    }

    [TestCase]
    public void BothCloudsFillTheSameReserveWithoutBypassingCatabolism()
    {
        using var sample = new Sample();
        var cell = sample.AddCell(5);
        var bag = cell.Get<CompoundStorage>().Compounds;
        cell.Get<BioProcesses>().ATPProductionSpeedModifier = -1;
        bag.AddCompound(Compound.ATP, 10);
        sample.Clouds.AddCloud(Compound.Glucose, 10000, Vector3.Zero);
        sample.Clouds.AddCloud(DOM, 10000, Vector3.Zero);
        sample.Tick();
        var totals = cell.Get<CompoundAbsorber>().TotalAbsorbedCompounds!;
        AssertThat(totals[Compound.Glucose]).IsGreater(0.0f);
        AssertThat(totals[DOM]).IsGreater(0.0f);
        double expected = totals[Compound.Glucose] + MicrobeSpecies.StructuralGlucose(totals[DOM]);
        AssertThat((double)bag.GetCompoundAmount(Compound.Glucose)).IsEqualApprox(expected, 1e-6);
        AssertThat(bag.GetCompoundAmount(Compound.ATP)).IsEqualApprox(9.995f, 1e-5f);

        bag.AddCompound(Compound.Glucose, 10);
        double before = sample.Units();
        sample.Tick();
        AssertThat(sample.Units()).IsEqual(before);
        cell.Get<BioProcesses>().ATPProductionSpeedModifier = 0;
        bag.TakeCompound(Compound.ATP, 10);
        sample.Tick();
        AssertThat(bag.GetCompoundAmount(Compound.ATP)).IsEqualApprox(0.24f, 1e-5f);
    }

    [TestCase]
    public void ReloadRestoresDepletionAndPendingReleasesWithoutReseeding()
    {
        using var sample = new Sample();
        var patch = CreatePatch(120, 200);
        sample.Start(patch, 3);
        sample.Advance(5);
        var position = sample.Clouds.FindCompoundNearPoint(Vector3.Zero, DOM, 100, 20)!.Value;
        var bag = new CompoundBag(1);
        bag.SetUseful(Compound.Glucose);
        AssertThat(sample.Clouds.Organics.Import(position, 15, 1, bag, 1)).IsGreater(0.0f);
        double before = sample.Units();
        using var loaded = new Sample(sample.Clouds);
        loaded.Start(patch, 3);
        AssertThat(loaded.Units()).IsEqual(before);
        sample.Advance(40);
        loaded.Advance(40);
        AssertThat(loaded.Units()).IsGreater(before);
        AssertThat(loaded.Units()).IsEqual(sample.Units());
    }

    [TestCase]
    public void LegacyCloudChannelsRetainTheirContents()
    {
        using var sample = new Sample();
        sample.Clouds.AddCloud(Compound.Glucose, 110, Vector3.Zero);
        sample.Clouds.AddCloud(Compound.Iron, 270, Vector3.Zero);
        foreach (var plane in sample.Clouds.GetChildren().Cast<CompoundCloudPlane>())
        {
            int slot = Array.IndexOf(plane.Compounds, DOM);
            if (slot >= 0)
                plane.Compounds[slot] = Compound.Invalid;
        }

        using var loaded = new Sample(sample.Clouds, true);
        AssertThat(loaded.Clouds.AmountAvailable(Compound.Glucose, Vector3.Zero, 1)).IsEqual(110.0f);
        AssertThat(loaded.Clouds.AmountAvailable(Compound.Iron, Vector3.Zero, 1)).IsEqual(270.0f);
        AssertThat(loaded.Clouds.AddCloud(DOM, 100, Vector3.Zero)).IsTrue();
        AssertThat(loaded.Clouds.AmountAvailable(DOM, Vector3.Zero, 1)).IsEqual(100.0f);
    }

    private static Patch CreatePatch(double dissolved, double particles)
    {
        var template = SimulationParameters.Instance.GetBiome("mesopelagic");
        var patch = new Patch(new LocalizedString("Sample"), 1, template, BiomeType.Mesopelagic,
            new PatchSnapshot((BiomeConditions)template.Conditions.Clone(), template.Background), 101);
        patch.CurrentSnapshot.OrganicMatter = new OrganicReservoir.Stock(dissolved, particles);
        return patch;
    }

    private sealed class Sample : IDisposable
    {
        private readonly Arch.Core.World world = ThriveWorld.Create();
        private readonly FluidCurrentsSystem currents;
        private readonly CompoundAbsorptionSystem absorption;
        private readonly ProcessSystem processes;
        private readonly VentWalls walls = new();

        public Sample(CompoundCloudSystem? source = null, bool legacy = false)
        {
            currents = new FluidCurrentsSystem(world, 0);
            Clouds._Ready();
            if (source != null)
                Load(source, legacy);
            Clouds.Init(currents);
            foreach (var plane in Clouds.GetChildren().Cast<CompoundCloudPlane>())
                plane._Ready();
            absorption = new CompoundAbsorptionSystem(Clouds, world);
            processes = new ProcessSystem(world, Clouds);
            processes.SetBiome(SimulationParameters.Instance.GetBiome("mesopelagic").Conditions);
        }

        public CompoundCloudSystem Clouds { get; } = new();

        public Arch.Core.Entity AddCell(int share)
        {
            var bag = new CompoundBag(10);
            bag.SetUseful(Compound.ATP);
            bag.SetUseful(Compound.Glucose);
            var species = new MicrobeSpecies(1, "Test", "carrier")
            {
                IsBacteria = true,
                Morphology = new MorphologySettings(0, 0, 0, OrganicShare: share),
            };
            var process = SimulationParameters.Instance.GetBioProcess("glycolysis_cytoplasm");
            return world.Create(new CompoundStorage { Compounds = bag }, new WorldPosition(Vector3.Zero),
                new BioProcesses { ActiveProcesses = [new TweakedProcess(process)] },
                new Health { CurrentHealth = 1 }, new MicrobeSpeciesMember { Species = species },
                new CompoundAbsorber
                {
                    AbsorbRadius = 1,
                    AbsorptionRate = 1,
                    OnlyAbsorbUseful = true,
                    TotalAbsorbedCompounds = new Dictionary<Compound, float>(),
                });
        }

        public void Start(Patch patch, int generation)
        {
            Clouds.Organics.SetPatch(patch, generation);
            Advance(0);
        }

        public void Advance(float delta, Vector3 position = default)
        {
            Clouds.Organics.Update(Clouds, position, walls, delta);
        }

        public double Units()
        {
            var plane = Clouds.GetChildren().Cast<CompoundCloudPlane>().Single(c => c.HandlesCompound(DOM));
            int channel = Array.IndexOf(plane.Compounds, DOM);
            return plane.Density.Sum(d => (double)d[channel]) * Clouds.Resolution * Clouds.Resolution *
                DissolvedOrganics.SampleVolume / 1600;
        }

        public void Tick()
        {
            absorption.Update(0.1f);
            processes.BeforeUpdate(0.1f);
            processes.Update(0.1f);
            processes.AfterUpdate(0.1f);
        }

        public void Dispose()
        {
            processes.Dispose();
            absorption.Dispose();
            currents.Dispose();
            Clouds.Free();
            world.Dispose();
        }

        private void Load(CompoundCloudSystem source, bool legacy)
        {
            var manager = new ThriveArchiveManager();
            using var data = new MemoryStream();
            using var writer = new SArchiveMemoryWriter(data, manager, false);
            manager.OnStartNewWrite(writer);
            if (legacy)
            {
                var planes = source.GetChildren().Cast<CompoundCloudPlane>().ToList();
                writer.Write(planes.Count);
                ((ISArchiveWriter)writer).Write(Vector3.Zero);
                writer.Write(0.0);
                ((ISArchiveWriter)writer).WriteObject(planes);
            }
            else
            {
                source.WritePropertiesToArchive(writer);
            }

            manager.OnFinishWrite(writer);
            data.Position = 0;
            using var reader = new SArchiveMemoryReader(data, manager);
            manager.OnStartNewRead(reader);
            Clouds.ReadPropertiesFromArchive(reader, legacy ? (ushort)1 : source.CurrentArchiveVersion);
            manager.OnFinishRead(reader);
        }
    }
}
