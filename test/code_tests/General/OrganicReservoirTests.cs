namespace ThriveTest.General;

using System;
using System.Collections.Generic;
using System.Linq;
using AutoEvo;
using Xunit;
using static AutoEvo.OrganicReservoir;

public class OrganicReservoirTests
{
    [Fact]
    public void PlumeExportsOnlyResidualStockOnceAndKeepsParticlesSeparate()
    {
        Site[] sites = [new(1, 0, 0, 100, [2]), new(2, 0, 100, 110, [1, 3]), new(3, 0, 100, 110, [2])];
        var stock = new Dictionary<int, Stock> { [1] = default, [2] = default, [3] = new(200, 100) };
        var releases = new Dictionary<int, Stock> { [3] = new(40, 20) };
        var consumption = new Dictionary<int, double> { [3] = 100 };
        var plumes = new Dictionary<int, Plume> { [3] = new(1, 0.5) };
        var result = Advance(sites, stock, releases, Reference, consumption, plumes: plumes);

        // 80 residual DOM and 15 dissolved from particles. The bed first receives 95 / 8.
        Assert.Equal(new Stock(11.875, 0), result[1].Closing);
        Assert.Equal(new Stock(41.5625, 40), result[2].Lifted);
        Assert.Equal(result[2].Lifted, result[0].Closing);
        Assert.Equal(new Stock(81.5625, 60), result[2].Closing);
        Assert.Equal(235, result.Sum(t => t.Closing.Dissolved + t.Closing.Particulate));
        var reversed = Advance(sites.Reverse().ToArray(), stock, releases, Reference, consumption, plumes: plumes);
        Assert.Equal(result, reversed);
    }

    [Fact]
    public void PlumesCannotCrossRegionsExportAgainstGradientOrCreateMatter()
    {
        Site[] sites = [new(1, 0, 0, 10, []), new(2, 0, 10, 20, []), new(3, 1, 0, 10, [])];
        var stock = sites.ToDictionary(s => s.ID, _ => new Stock(100, 50));
        var plumes = new Dictionary<int, Plume> { [2] = new(1, 1) };
        var result = Advance(sites, stock, new Dictionary<int, Stock>(), Reference, plumes: plumes);
        Assert.Equal(default, result[1].Lifted);
        foreach (var invalid in new Plume[] { new(3, 1), new(2, 1), new(1, 1.01), new(1, double.NaN) })
        {
            plumes[2] = invalid;
            Assert.Throws<ArgumentException>(() => Advance(sites, stock, stock, Reference, plumes: plumes));
        }
    }

    [Fact]
    public void HydrolysisConsumesParticlesBeforeDecayAndSharesProductsAfterExchange()
    {
        Site[] sites = [new(0, 0, 0, 10, [1]), new(1, 0, 10, 100, [0])];
        var stock = new Dictionary<int, Stock> { [0] = new(0, 100), [1] = default };
        var activity = new Dictionary<int, Processing> { [0] = new(12, 40) };
        var step = Advance(sites, stock, new Dictionary<int, Stock>(), Reference, processing: activity);
        Assert.Equal(14, step[0].Activity.Shared, 8);
        Assert.Equal(9, step[0].Dissolution);
        Assert.Equal(3, step[0].Mineralised.Particulate);
        Assert.Equal(2.25, step[1].Closing.Dissolved);
        Assert.Equal(14.4, step[1].Closing.Particulate, 8);
        Assert.Equal(12 + 14 + 6.75, step[0].Closing.Dissolved, 8);
        Assert.Equal(100 + 12 - 26 - 3, step.Sum(t => t.Closing.Dissolved + t.Closing.Particulate), 8);
        foreach (double invalid in new[] { 40.1, -1, double.NaN })
        {
            activity[0] = new Processing(0, invalid);
            Assert.Throws<ArgumentException>(() => Advance(sites, stock, stock, Reference, processing: activity));
        }
    }

    [Fact]
    public void HydrolasesRequireImportersAndAddOnlyProteinDemand()
    {
        var parent = default(MorphologySettings);
        Assert.Equal(parent, (parent with { HydrolaseShare = 5 }).LimitHydrolases());
        var importer = parent with { OrganicShare = 5 };
        var child = importer with { HydrolaseShare = 5 };
        Assert.Equal(25, importer.MutationCostTo(child));
        Assert.Equal(5, child.MutationCostTo(child with { HydrolaseShare = 10 }));
        var before = BacterialPhysiology.Calculate([], importer);
        var after = BacterialPhysiology.Calculate([], child);
        Assert.Equal(before.ProteinLoad + 0.05f, after.ProteinLoad, 6);
        Assert.Equal(before.MembraneLoad, after.MembraneLoad);
        Assert.Equal(parent.Geometry, child.Geometry);
        var crowded = new MorphologySettings(0, 0, 0, OrganicShare: 15, HydrolaseShare: 10);
        Assert.Equal(10, crowded.LimitHydrolases().HydrolaseShare);
        Assert.Equal(0.25f, BacterialPhysiology.Calculate([], crowded).ProteinLoad, 6);
    }

    [Fact]
    public void OrganicTransportHasDiminishingReturnsAndCostsProtein()
    {
        double Rate(int expression, double stock = 120)
        {
            return DissolvedOrganicPressure.Uptake(stock, expression, 1, 10);
        }

        Assert.Equal(0, Rate(0));
        Assert.Equal(0, Rate(10, 0));
        Assert.True(Rate(5) > 0 && Rate(10) > Rate(5));
        Assert.True(Rate(15) - Rate(10) < Rate(10) - Rate(5));
        Assert.True(Rate(10, 240) < 2 * Rate(10));
        Assert.Equal(0.5, DissolvedOrganicPressure.Uptake(120, 15, 1, 1));
        var parent = default(MorphologySettings);
        var child = parent with { OrganicShare = 5 };
        Assert.Equal(25, parent.MutationCostTo(child));
        Assert.Equal(5, child.MutationCostTo(child with { OrganicShare = 10 }));
        Assert.Equal(0.05f, BacterialPhysiology.Calculate([], child).ProteinLoad, 6);
        Assert.Equal(parent.Geometry, child.Geometry);
    }

    [Fact]
    public void DebitBeforeDecayAndDoNotEatParticlesOrNewReleases()
    {
        Site[] map = [new(2, 0, 0, 10, [])];
        var opening = new Dictionary<int, Stock> { [2] = new(100, 100) };
        var release = new Dictionary<int, Stock> { [2] = new(50, 0) };
        var uptake = new Dictionary<int, double> { [2] = 50 };
        var step = Assert.Single(Advance(map, opening, release, Reference, uptake));
        Assert.Equal(new Stock(10, 5), step.Mineralised);
        Assert.Equal(new Stock(105, 80), step.Closing);
        Assert.Equal(50, step.Consumed);
        uptake[2] = 101;
        Assert.Throws<ArgumentException>(() => Advance(map, opening, release, Reference, uptake));
    }

    [Fact]
    public void ClosedPatchProcessesOnlyOpeningMaterial()
    {
        Site[] map = [new(4, 0, 0, 10, [])];
        var opening = new Dictionary<int, Stock> { [4] = new(100, 100) };
        var release = new Dictionary<int, Stock> { [4] = new(30, 10) };
        var step = Assert.Single(Advance(map, opening, release, Reference));
        Assert.Equal(new Stock(20, 5), step.Mineralised);
        Assert.Equal(15, step.Dissolution);
        Assert.Equal(new Stock(125, 90), step.Closing);
        Assert.Equal(new Stock(100, 100), opening[4]);
    }

    [Fact]
    public void OnlyConnectedDeeperWaterReceivesParticlesAndOnlyOnce()
    {
        Site[] map =
        [
            new(8, 1, 0, 10, [1, 2, 3, 4]),
            new(1, 1, 10, 20, [5, 8]),
            new(2, 1, 10, 20, [8]),
            new(3, 1, 0, 10, [8]),
            new(4, 2, 30, 40, [8]),
            new(5, 1, 20, 30, [1]),
        ];

        var opening = map.ToDictionary(s => s.ID, _ => new Stock(20, 0));
        opening[8] = new Stock(20, 100);
        var step = Advance(map, opening, new Dictionary<int, Stock>(), new Rates(0, 0, 0, 1, 1));
        Assert.Equal(new double[] { 50, 50, 0, 0, 0, 0 }, step.Select(b => b.Closing.Particulate));
        Assert.All(step, b => Assert.Equal(20, b.Closing.Dissolved));
        Assert.Equal(step, Advance(map.Reverse().ToArray(), opening, new Dictionary<int, Stock>(),
            new Rates(0, 0, 0, 1, 1)));
    }

    [Fact]
    public void DiffusionConservesMassAtUnequalDegreesAndDoesNotRelayIncomingStock()
    {
        Site[] map = [new(0, 0, 0, 10, [1]), new(1, 0, 0, 10, [0, 2]), new(2, 0, 0, 10, [1])];
        var opening = map.ToDictionary(s => s.ID, _ => default(Stock));
        opening[0] = new Stock(100, 0);
        var rates = new Rates(0, 0, 0, 1, 0);
        var none = new Dictionary<int, Stock>();
        var step = Advance(map, opening, none, rates);
        Assert.Equal(new double[] { 50, 50, 0 }, step.Select(b => b.Closing.Dissolved));
        opening[0] = default;
        opening[1] = new Stock(100, 0);
        step = Advance(map, opening, none, rates);
        Assert.Equal(new double[] { 50, 0, 50 }, step.Select(b => b.Closing.Dissolved));
    }

    [Fact]
    public void SinglePulseCannotRegenerateAfterExhaustion()
    {
        Site[] map = [new(1, 0, 0, 100, [2]), new(2, 0, 100, 500, [1])];
        var opening = map.ToDictionary(s => s.ID, _ => Primordial);
        var release = new Dictionary<int, Stock> { [1] = new(50, 120) };
        double total = 220;
        for (int i = 0; i < 150; ++i)
        {
            var step = Advance(map, opening, release, Reference);
            release.Clear();
            total -= step.Sum(b => b.Mineralised.Dissolved + b.Mineralised.Particulate);
            Assert.Equal(total, step.Sum(b => b.Closing.Dissolved + b.Closing.Particulate), 9);
            opening = step.ToDictionary(b => b.Patch, b => b.Closing);
        }

        Assert.InRange(total, -1e-10, 1e-8);
    }

    [Fact]
    public void RejectsInvalidMaterialAndOverdrawnTransformationRates()
    {
        Site[] map = [new(0, 0, 0, 10, [])];
        var input = new Dictionary<int, Stock> { [0] = new(double.NaN, 1) };
        Assert.Throws<ArgumentException>(() => Advance(map, input, input, Reference));
        input[0] = new Stock(1, -1);
        Assert.Throws<ArgumentException>(() => Advance(map, input, input, Reference));
        input[0] = default;
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Advance(map, input, input, Reference with { Dissolution = 1 }));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Advance(map, input, input, Reference with { Diffusion = double.PositiveInfinity }));
    }
}
