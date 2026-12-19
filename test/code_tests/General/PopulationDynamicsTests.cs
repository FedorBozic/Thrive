namespace ThriveTest.General;

using System;
using AutoEvo;
using Xunit;

public class PopulationDynamicsTests
{
    [Theory]
    [InlineData(0.0001, 0.565)]
    [InlineData(500, 0.025)]
    [InlineData(500, 500)]
    [InlineData(0.01, 1000)]
    public void ContinuousDensityConvergesWithoutOvershooting(double initial, double target)
    {
        double value = initial;
        for (int i = 0; i < 40; ++i)
        {
            var next = PopulationDynamics.AdvanceDensity(value, target, 0);
            Assert.InRange(next, Math.Min(value, target), Math.Max(value, target));
            Assert.True(next <= 3 * value);
            value = next;
        }

        Assert.Equal(target, value, 10);
    }

    [Fact]
    public void FiniteFoodOnlyDelaysDeclineAndEmptyHabitatsNeedArrivals()
    {
        Assert.Equal(0, PopulationDynamics.AdvanceDensity(0, 1, 1));
        Assert.Equal(0.125, PopulationDynamics.AdvanceDensity(0.5, 0, 0));
        Assert.Equal(0.25, PopulationDynamics.AdvanceDensity(0.5, 0, 1));
        Assert.Equal(5, PopulationDynamics.ResidentCapacity(0.5f, 1, 0.1, 0.5));
        Assert.Equal(0, PopulationDynamics.ResidentCapacity(0.4f, 1, 0.1, 0.5));
        Assert.Equal(0, PopulationDynamics.ResidentCapacity(0, 1, 0.001, 1));
        Assert.Equal(0, PopulationDynamics.ResidentCapacity(0.5f, 1, 0.001, 0));
    }

    [Theory]
    [InlineData(0, 10000, 0)]
    [InlineData(5, 5, 5)]
    [InlineData(100, 101, 101)]
    [InlineData(100, 300, 200)]
    [InlineData(100, 1000000, 300)]
    [InlineData(100, 60, 80)]
    [InlineData(100, 0, 50)]
    [InlineData(9, 0, 0)]
    [InlineData(5, 4, 0)]
    [InlineData(long.MaxValue, long.MaxValue, long.MaxValue)]
    public void DemographyUsesPreviousAbundance(long initial, long capacity, long expected)
    {
        Assert.Equal(expected, PopulationDynamics.Advance(initial, capacity));
    }

    [Theory]
    [InlineData(100, 100, 25, 75)]
    [InlineData(100, 300, 25, 175)]
    [InlineData(100, 0, 25, 25)]
    [InlineData(10, 0, 1, 0)]
    [InlineData(6, 6, 1, 5)]
    public void PredationIsChargedOnceBeforeViability(long opening, long capacity, long killed, long expected)
    {
        Assert.Equal(expected, PopulationDynamics.Advance(opening, capacity, killed));
    }

    [Fact]
    public void RepeatedStepsConvergeWithoutOvershootOrImmortalRemnants()
    {
        long population = 5;
        foreach (long capacity in new long[] { 1000000, 200, 10000, 5, 0 })
        {
            for (int i = 0; i < 64 && population != capacity; ++i)
            {
                long next = PopulationDynamics.Advance(population, capacity);
                Assert.InRange(next, Math.Min(population, capacity), Math.Max(population, capacity));
                Assert.NotEqual(population, next);
                Assert.True(next <= 3 * population);
                population = next;
            }

            Assert.Equal(capacity, population);
        }
    }

    [Fact]
    public void StableCellsCanTurnOverWithoutChangingTheCensus()
    {
        var rates = OrganicMatterFlux.Reference;
        var flux = OrganicMatterFlux.Estimate(100, 100, 0, 2, rates);
        Assert.Equal(10, flux.Replacements);
        Assert.Equal(0, flux.Recruits);
        Assert.Equal(0, flux.ShortfallDeaths);
        Assert.Equal(4, flux.Leakage);
        Assert.Equal(11, flux.Dissolved);
        Assert.Equal(13, flux.Particulate);
        Assert.Equal(24, flux.Production);

        var inert = OrganicMatterFlux.Estimate(100, 100, 0, 2, rates with { Turnover = 0, Leakage = 0 });
        Assert.Equal(0, inert.Dissolved + inert.Particulate);
    }

    [Fact]
    public void ExtinctionThresholdDoesNotTurnSurvivorsIntoDetritus()
    {
        var flux = OrganicMatterFlux.Estimate(10, 0, 1, 1, OrganicMatterFlux.Reference);
        Assert.Equal(5, flux.ShortfallDeaths);
        Assert.Equal(4, flux.BelowThreshold);
        Assert.Equal(0, flux.Replacements);
        Assert.Equal(0, flux.Leakage);
        Assert.Equal(0.7, flux.Ingested);
        Assert.Equal(5.3, flux.Dissolved + flux.Particulate, 10);
    }

    [Fact]
    public void OnlyUnconsumedPreyIsAvailableToDecomposers()
    {
        var rates = OrganicMatterFlux.Reference with { Turnover = 0, Leakage = 0, Ingestion = 1 };
        var clean = OrganicMatterFlux.Estimate(100, 300, 25, 0.5, rates);
        Assert.Equal(12.5, clean.Ingested);
        Assert.Equal(0, clean.GrazingResidue + clean.Dissolved + clean.Particulate);
        var waste = OrganicMatterFlux.Estimate(100, 300, 25, 0.5, rates with { Ingestion = 0 });
        Assert.Equal(12.5, waste.GrazingResidue);
        Assert.Equal(12.5, waste.Dissolved + waste.Particulate);
    }

    [Fact]
    public void MaterialBalancesForEveryLocalTransition()
    {
        foreach (int opening in new[] { 0, 1, 5, 9, 50, 1000 })
        {
            foreach (int capacity in new[] { 0, 1, 5, 50, 1000, 100000 })
            {
                foreach (int killed in new[] { 0, opening / 4 })
                {
                    const double mass = 0.875;
                    var f = OrganicMatterFlux.Estimate(opening, capacity, killed, mass, OrganicMatterFlux.Reference);
                    long selected = PopulationDynamics.Advance(opening, capacity, killed);
                    Assert.Equal(opening + f.Recruits, selected + f.BelowThreshold + f.ShortfallDeaths + killed);
                    Assert.Equal(opening * mass + f.Production,
                        (selected + f.BelowThreshold) * mass + f.Ingested + f.Dissolved + f.Particulate, 8);
                    Assert.InRange(f.Replacements, 0, Math.Min(selected, capacity));
                    Assert.True(f.Dissolved >= 0 && f.Particulate >= 0);
                }
            }
        }
    }

    [Fact]
    public void RejectsInvalidMassOrFractions()
    {
        var rates = OrganicMatterFlux.Reference;
        Assert.Throws<ArgumentOutOfRangeException>(() => OrganicMatterFlux.Estimate(2, 2, 0, double.NaN, rates));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            OrganicMatterFlux.Estimate(2, 2, 0, 1, rates with { Turnover = -0.1 }));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            OrganicMatterFlux.Estimate(2, 2, 0, 1, rates with { Ingestion = 1.1 }));
    }

    [Fact]
    public void InvalidEnergyCannotGenerateCells()
    {
        Assert.Equal(0, PopulationDynamics.Capacity(10, 0));
        Assert.Equal(0, PopulationDynamics.Capacity(float.NaN, 2));
        Assert.Equal(0, PopulationDynamics.Capacity(10, -1));
        Assert.Equal(4, PopulationDynamics.Capacity(9, 2));
        Assert.Equal(long.MaxValue, PopulationDynamics.Capacity(float.MaxValue, float.Epsilon));
    }
}
