using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GdUnit4;
using Godot;
using Saving.Serializers;
using SharedBase.Archive;
using Systems;
using static GdUnit4.Assertions;

[TestSuite]
[RequireGodotRuntime]
public class SulfideSourceTests
{
    private const Compound Sulfide = Compound.Hydrogensulfide;

    [TestCase]
    public void OpeningStockSharesOneVolumeBetweenBackgroundAndExcess()
    {
        var game = NewWorld();
        var patch = game.Map.CurrentPatch!;
        var distribution = MarineChemistry.Distribute(game, patch);
        var plume = distribution.Sulfide;
        AssertThat(plume.Coverage).IsEqualApprox(0.10, 1e-8);
        AssertThat(plume.Background).IsBetween(0.53, 0.54);
        AssertThat(plume.Inside).IsBetween(8.7, 8.9);
        AssertThat(distribution.Phosphate.Coverage).IsEqual(0.0);
        using var water = new Water();
        water.Start(patch, game);
        var outlet = water.Sources.Nearby.Single(s => s.Tile == Vector2I.Zero).Outlet;
        AssertThat(water.Sources.HydrogenAt(outlet)!.Value).IsEqual((float)distribution.Hydrogen.Inside);
        AssertThat(water.Sources.HydrogenAt(Vector3.Zero)!.Value).IsEqual((float)distribution.Hydrogen.Background);
        var channel = water.Sources.Channels[1];
        double screen = MicrobeSpawner.ReferenceArea / (SulfideSources.Pitch * SulfideSources.Pitch);
        double dose = channel.Background + channel.Excess * Constants.ABSORPTION_RATIO;
        double actual = SimulationParameters.GetCompound(Sulfide).Physical.ToAttomoles(dose) * screen / 1e6;
        AssertThat(actual).IsEqualApprox((plume.Background + plume.Excess) * 0.01, 1e-7);
        AssertThat(channel.Discharge).IsGreater(0.0f);

        double runoff = SulfideSources.MineralRunoff(Sample("aavolcanic_vent", BiomeType.Vents), 1);
        AssertThat(runoff * MicrobeSpawner.SectorVolume / SulfideSources.Volume).IsEqualApprox(152400.0, 0.1);
    }

    [TestCase]
    public void StationaryCellsShareOnlyTheRenewedBackgroundEvenAtZeroCloudEfficiency()
    {
        var game = NewWorld();
        var patch = game.Map.Patches.Values.First(p => p.BiomeType == BiomeType.Epipelagic);
        using var water = new Water();
        water.Start(patch, game);
        var bag = new CompoundBag(100000);
        foreach (var channel in water.Sources.Channels)
            bag.SetUseful(channel.Compound);

        water.Clouds.AbsorbCompounds(Vector3.Zero, 2, bag, null, 1, 0);
        foreach (var channel in water.Sources.Channels)
        {
            AssertThat(channel.Excess).IsEqual(0.0f);
            AssertThat(bag.GetCompoundAmount(channel.Compound)).IsEqual(channel.Background);
        }

        water.Tick(1);
        var second = new CompoundBag(100000);
        foreach (var channel in water.Sources.Channels)
            second.SetUseful(channel.Compound);

        water.Clouds.AbsorbCompounds(Vector3.Zero, 2, second, null, 1, 0);
        foreach (var channel in water.Sources.Channels)
        {
            AssertThat(second.GetCompoundAmount(channel.Compound))
                .IsEqual(Math.Min(channel.Background, channel.Renewal));
        }
    }

    [TestCase(0.0f)]
    [TestCase(0.999f)]
    [TestCase(1.0f)]
    public void SulfideWithdrawalMatchesStoredAndReportedMaterial(float initial)
    {
        using var water = new Water();
        var position = Vector3.Right * water.Clouds.Resolution;
        const double doseInPmol = 0.001;
        float gridDose = (float)(SimulationParameters.GetCompound(Sulfide).Physical.FromAttomoles(
            doseInPmol * 1e6) / Constants.ABSORPTION_RATIO);
        AssertThat(water.Clouds.AddCloud(Sulfide, gridDose, position)).IsTrue();

        var bag = new CompoundBag(1);
        bag.SetUseful(Sulfide);
        bag.AddCompound(Sulfide, initial);
        var account = new CompoundFlowAccount();
        bag.FlowAccount = account;
        account.BeginTick(bag, 1);
        water.Clouds.AbsorbCompounds(position, 3, bag, null, 1, 1);
        account.BeginTick(bag, 1);

        double removed = gridDose - water.Total();
        float stored = bag.GetCompoundAmount(Sulfide) - initial;
        if (initial >= 1)
        {
            AssertThat(removed).IsEqual(0.0);
            AssertThat(stored).IsEqual(0.0f);
            AssertThat(account.Rates.Count).IsEqual(0);
            return;
        }

        AssertThat(stored).IsGreater(0.0f);
        AssertThat(stored).IsLessEqual(1 - initial);
        AssertThat(account.Rates[(Sulfide, "FLOW_ABSORPTION", true)].Actual).IsEqualApprox(stored, 0.0000001f);
        AssertThat(account.Net[Sulfide]).IsEqualApprox(stored, 0.0000001f);

        // The excess deposited into the grid has the same molecular scale as the absorbing bag.
        var calibration = SimulationParameters.GetCompound(Sulfide).Physical;
        double expected = calibration.ToAttomoles(removed * Constants.ABSORPTION_RATIO);
        AssertThat(Math.Abs(calibration.ToAttomoles(stored) - expected)).IsLess(0.0002);
        AssertThat(removed).IsLessEqual((double)gridDose);
    }

    [TestCase]
    public void ImportedSulfideIsFiniteAndReseedsOnlyAfterAnEditorJump()
    {
        using var water = new Water();
        var patch = Sample("default", BiomeType.Epipelagic);
        var game = NewWorld();
        MarineChemistry.SetStock(patch, Sulfide, 0.4);
        double stock = MarineChemistry.Stock(patch, Sulfide);
        water.Start(patch, game);
        AssertThat(water.Total()).IsEqual(0.0);
        AssertThat(water.Sources.Nearby.Count).IsEqual(0);
        var bag = new CompoundBag(100);
        bag.SetUseful(Sulfide);
        var totals = new Dictionary<Compound, float>();
        water.Clouds.AbsorbCompounds(Vector3.Zero, 2, bag, totals, 1, 0);
        float expected = bag.GetCompoundAmount(Sulfide);
        AssertThat(expected).IsGreater(0.0f);
        AssertThat(expected).IsEqual(totals[Sulfide]);

        // A second absorber cannot use an exhausted sample. Empty bags and a reload do not refill it.
        bag.ClearCompounds();
        bag.SetUseful(Sulfide);
        using var loaded = new Water(water.Clouds);
        loaded.Start(patch, game);
        loaded.Clouds.AbsorbCompounds(Vector3.Zero, 2, bag, null, 1, 1);
        AssertThat(bag.GetCompoundAmount(Sulfide)).IsEqual(0.0f);
        ++game.PlayerSpecies.Generation;
        loaded.Start(patch, game);
        loaded.Clouds.AbsorbCompounds(Vector3.Zero, 2, bag, null, 1, 1);
        AssertThat(bag.GetCompoundAmount(Sulfide)).IsEqual(expected);
        AssertThat(MarineChemistry.Stock(patch, Sulfide)).IsEqual(stock);
    }

    [TestCase]
    public void NonVentMineralsNeverCreateSeepsAndImportedSulfideIsBackground()
    {
        using var water = new Water();
        var game = NewWorld();
        var patches = new[]
        {
            Sample("seafloor", BiomeType.Seafloor),
            Sample("underwater_cave", BiomeType.Cave),
            Sample("estuary", BiomeType.Estuary),
        };

        foreach (var patch in patches)
        {
            // Keep the template's sulfur deposits, even when there is no dissolved sulfide.
            MarineChemistry.SetStock(patch, Sulfide, 0);
            ++game.PlayerSpecies.Generation;
            water.Start(patch, game);
            water.Tick(60);
            AssertThat(water.Total()).IsEqual(0.0);
            AssertThat(water.Sources.Nearby.Count).IsEqual(0);

            MarineChemistry.SetStock(patch, Sulfide, 1);
            ++game.PlayerSpecies.Generation;
            water.Start(patch, game);
            float initial = water.Sources.Channels[1].Background;
            AssertThat(initial).IsGreater(0.0f);
            AssertThat(water.Sources.Nearby.Count).IsEqual(0);
            water.Tick(60);
            AssertThat(water.Total()).IsEqual(0.0);

            MarineChemistry.SetStock(patch, Sulfide, 8);
            ++game.PlayerSpecies.Generation;
            water.Start(patch, game);
            var channel = water.Sources.Channels[1];
            AssertThat(channel.Background).IsEqual(initial * 8);
            AssertThat(channel.Excess).IsEqual(0.0f);
            AssertThat(channel.Discharge).IsEqual(0.0f);
        }
    }

    [TestCase]
    public void VentMineralRunoffSurvivesReloadWithoutDuplicatingOpeningOrRefillingOnReturn()
    {
        using var water = new Water();
        var patch = Sample("aavolcanic_vent", BiomeType.Vents);
        MarineChemistry.SetStock(patch, Sulfide, 0);
        var game = NewWorld();
        water.Start(patch, game);
        water.Tick(13.25f);
        double before = water.Total();
        double total = water.Sources.Nearby.Count * SulfideSources.MineralRunoff(patch, 1);
        AssertThat(before).IsGreater(0.0);
        AssertThat(before).IsLess(total);
        using var loaded = new Water(water.Clouds);
        loaded.Start(patch, game);
        AssertThat(loaded.Total()).IsEqual(before);
        water.Tick(0.25f);
        loaded.Tick(0.25f);
        AssertThat(loaded.Total()).IsEqual(water.Total());
        loaded.Tick(100);
        AssertThat(Math.Abs(loaded.Total() - total)).IsLess(1.0);

        var site = loaded.Sources.Nearby.First(s => s.Tile == Vector2I.Zero);
        loaded.Tick(1, Vector3.Right * 240);
        loaded.Clouds.EmptyAllClouds();
        loaded.Tick(10);
        AssertThat(loaded.Sources.Remaining(site)).IsEqual(0.0f);
        AssertThat(loaded.Clouds.AmountAvailable(Sulfide, site.Seep, 1)).IsEqual(0.0f);

        game.WorldSettings.HydrogenSulfideLevel = WorldGenerationSettings.CompoundLevel.None;
        ++game.PlayerSpecies.Generation;
        loaded.Start(patch, game);
        loaded.Tick(60);
        AssertThat(loaded.Total()).IsEqual(0.0);
    }

    [TestCase]
    public void VentDischargeReturnsToAccessibleChimneysAndFeedsTheActualCloudChannel()
    {
        using var simulation = new MicrobeWorldSimulation();
        simulation.ResolveNodeReferences();
        var patch = Sample("aavolcanic_vent", BiomeType.Vents);
        patch.Biome.ModifyChunksDensitiesByCompound(Sulfide, 0);
        var terrain = simulation.MicrobeTerrainSystem;
        terrain.SetPatch(patch);
        terrain.PrepareVentWalls(simulation, Vector3.Zero);
        using var water = new Water();
        water.Walls = terrain.Walls;
        var game = NewWorld();
        water.Start(patch, game);
        var sites = water.Sources.Nearby;
        var outlet = sites.Single(s => s.Tile == Vector2I.Zero).Outlet;
        AssertThat(outlet).IsEqual(new Vector3(17, 0, -10));
        AssertThat(sites.All(s => !VentGeology.IsSolid(s.Outlet) && !VentGeology.IsSolid(s.Seep))).IsTrue();
        water.Clouds.EmptyAllClouds();
        water.Tick(3);
        double maximum = sites.Count * water.Sources.Channels[1].Discharge * 3;
        AssertThat(Math.Abs(water.Total() - maximum)).IsLess(0.1);
        float core = water.Clouds.AmountAvailable(Sulfide, outlet, 1);
        AssertThat(core).IsGreater(water.Clouds.AmountAvailable(Sulfide, outlet + Vector3.Right * 8, 1));
        water.Clouds.ToggleChemicalView();
        var bag = new CompoundBag(100);
        bag.SetUseful(Sulfide);
        water.Clouds.AbsorbCompounds(outlet, 2, bag, null, 1, 1);
        AssertThat(bag.GetCompoundAmount(Sulfide)).IsGreater(0.0f);
        AssertThat(water.Clouds.AmountAvailable(Sulfide, outlet, 1)).IsLess(core);
    }

    private static Patch Sample(string name, BiomeType type)
    {
        var template = SimulationParameters.Instance.GetBiome(name);
        return new Patch(new LocalizedString("Test"), 1, template, type,
            new PatchSnapshot((BiomeConditions)template.Conditions.Clone(), template.Background), 101);
    }

    private static GameWorld NewWorld()
    {
        return GameProperties.StartNewMicrobeGame(new WorldGenerationSettings { Seed = 101 }).GameWorld;
    }

    private sealed class Water : IDisposable
    {
        private readonly Arch.Core.World world = ThriveWorld.Create();
        private readonly FluidCurrentsSystem currents;

        public Water(CompoundCloudSystem? saved = null)
        {
            currents = new FluidCurrentsSystem(world, 0);
            Clouds._Ready();
            if (saved != null)
            {
                var manager = new ThriveArchiveManager();
                using var data = new MemoryStream();
                using var writer = new SArchiveMemoryWriter(data, manager, false);
                manager.OnStartNewWrite(writer);
                saved.WritePropertiesToArchive(writer);
                manager.OnFinishWrite(writer);
                data.Position = 0;
                using var reader = new SArchiveMemoryReader(data, manager);
                manager.OnStartNewRead(reader);
                Clouds.ReadPropertiesFromArchive(reader, saved.CurrentArchiveVersion);
                manager.OnFinishRead(reader);
            }

            Clouds.Init(currents);
            foreach (var plane in Clouds.GetChildren().Cast<CompoundCloudPlane>())
                plane._Ready();
        }

        public VentWalls Walls { get; set; } = new();
        public CompoundCloudSystem Clouds { get; } = new();
        public SulfideSources Sources => Clouds.Sulfide;

        public void Start(Patch patch, GameWorld game)
        {
            Sources.SetPatch(Clouds, patch, game);
            Tick(0);
        }

        public void Tick(float delta, Vector3 position = default)
        {
            Clouds.ReportPlayerPosition(position);
            Sources.Update(Clouds, position, Walls, currents, delta);
        }

        public double Total()
        {
            var plane = Clouds.GetChildren().Cast<CompoundCloudPlane>().Single(c => c.HandlesCompound(Sulfide));
            int slot = Array.IndexOf(plane.Compounds, Sulfide);
            return plane.Density.Sum(d => (double)d[slot]);
        }

        public void Dispose()
        {
            currents.Dispose();
            Clouds.Free();
            world.Dispose();
        }
    }
}
