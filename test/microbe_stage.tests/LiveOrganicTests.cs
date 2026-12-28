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

            // Seven samples per axis, half the opening stock per sample.
            AssertThat(Math.Abs(released - 49 * 60)).IsLess(0.05);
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
    public void CompetitorsCannotOverdrawOrFeedBeyondAtpHeadroom()
    {
        using var sample = new Sample();
        var clouds = sample.Clouds;
        var position = Vector3.Zero;
        clouds.AddCloud(DOM, 400, position);
        var water = clouds.Organics;
        AssertThat(water.Consume(position, 5, 1, 10, 0, 1)).IsEqual(0.0f);
        AssertThat(water.Consume(position, 0, 1, 10, 1, 1)).IsEqual(0.0f);
        AssertThat(water.Consume(position, 5, 1, 0, 1, 1)).IsEqual(0.0f);
        AssertThat(water.Consume(position, 5, 0, 10, 1, 1)).IsEqual(0.0f);
        var expected = sample.Units() * DissolvedOrganicPressure.NetYield;
        var yields = new float[64];
        Parallel.For(0, yields.Length, i => yields[i] = water.Consume(position, 5, 1, 10, 0.1f, 300));
        AssertThat(yields.Max()).IsLessEqual(0.10001f);
        AssertThat(Math.Abs(yields.Sum() - expected)).IsLess(0.0005);
        AssertThat(sample.Units()).IsEqual(0.0);
    }

    [TestCase]
    public void OnlyLiveCarriersWithEnabledCatabolismConvertDomIntoAtp()
    {
        using var sample = new Sample();
        var cell = sample.AddCell(0);
        var bag = cell.Get<CompoundStorage>().Compounds;
        var species = cell.Get<MicrobeSpeciesMember>().Species;
        var clouds = sample.Clouds;
        clouds.AddCloud(DOM, 1000, Vector3.Zero);
        sample.Tick();
        AssertThat(bag.GetCompoundAmount(Compound.ATP)).IsEqual(0.0f);
        species.Morphology = species.Morphology with { OrganicShare = 10 };
        species.IsBacteria = false;
        sample.Tick();
        species.IsBacteria = true;
        cell.Get<Health>().Dead = true;
        sample.Tick();
        cell.Get<Health>().Dead = false;
        cell.Get<BioProcesses>().ATPProductionSpeedModifier = -1;
        sample.Tick();
        cell.Get<BioProcesses>().ATPProductionSpeedModifier = 0;
        AssertThat(clouds.AmountAvailable(DOM, Vector3.Zero, 1)).IsEqual(1000.0f);

        sample.Tick();
        AssertThat(bag.GetCompoundAmount(Compound.ATP)).IsGreater(0.0f);
        AssertThat(bag.GetCompoundAmount(Compound.Glucose)).IsEqual(0.0f);
        AssertThat(bag.GetCompoundAmount(DOM)).IsEqual(0.0f);
        AssertThat(clouds.AmountAvailable(DOM, Vector3.Zero, 1)).IsLess(1000.0f);
        AssertThat(cell.Get<CompoundAbsorber>().TotalAbsorbedCompounds![DOM]).IsGreater(0.0f);

        clouds.EmptyAllClouds();
        float previous = bag.GetCompoundAmount(Compound.ATP);
        sample.Tick();
        AssertThat(bag.GetCompoundAmount(Compound.ATP)).IsLess(previous);
    }

    [TestCase]
    public void ReloadRestoresDepletionAndPendingReleasesWithoutReseeding()
    {
        using var sample = new Sample();
        var patch = CreatePatch(120, 200);
        sample.Start(patch, 3);
        sample.Advance(5);
        var position = sample.Clouds.FindCompoundNearPoint(Vector3.Zero, DOM, 100, 20)!.Value;
        AssertThat(sample.Clouds.Organics.Consume(position, 15, 1, 10, 10, 1)).IsGreater(0.0f);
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
            return plane.Density.Sum(d => (double)d[channel]) * Clouds.Resolution * Clouds.Resolution / 1600;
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
