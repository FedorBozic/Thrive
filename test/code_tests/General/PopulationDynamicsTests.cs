namespace ThriveTest.General;

using System;
using AutoEvo;
using Xunit;

public class PopulationDynamicsTests
{
    [Theory]
    [InlineData(0, 0.2)]
    [InlineData(1e-10, 0.7)]
    [InlineData(312.5, 0.5)]
    [InlineData(25000, 0.9999)]
    [InlineData(1e8, 0.8)]
    public void ContinuousPredationIntegratesTheDecliningStock(double pool, double loss)
    {
        // Invert the integrated response independently of the game's root finder.
        double effort = pool * loss - 312.5 * Math.Log(1 - loss);
        double rate = effort / (pool + 312.5);
        double actual = PopulationDynamics.PreyLossFraction(pool, rate);
        Assert.Equal(loss, actual, 10);
        Assert.InRange(actual, 0, Math.Min(1, rate));
    }

    [Fact]
    public void ContinuousPredationPreservesTinyCatchesAndCannotOverspend()
    {
        Assert.Equal(0, PopulationDynamics.PreyLossFraction(100, 0));
        Assert.InRange(PopulationDynamics.PreyLossFraction(100, 1e-18), 0.999999e-18, 1e-18);
        Assert.Equal(1, PopulationDynamics.PreyLossFraction(100, 1e9));
        double sparse = PopulationDynamics.PreyLossFraction(100, 0.5);
        double crowded = PopulationDynamics.PreyLossFraction(100, 1);
        Assert.True(sparse > 0.25 && sparse < crowded && crowded < 2 * sparse);
    }

    [Fact]
    public void CladeFitnessIsTheReciprocalMeanWaitForAllThreeRequirements()
    {
        Assert.Equal(3.0 / (10 + 20 + 30), PopulationDynamics.ReproductiveRate(20, 2, 2.5, 0.125, 3.75, 0.125));
        Assert.Equal(0, PopulationDynamics.ReproductiveRate(20, -1, 2.5, 0.125, 3.75, 0.125));
        Assert.Equal(0, PopulationDynamics.ReproductiveRate(20, 2, 2.5, 0, 3.75, 0.125));
        Assert.Equal(0, PopulationDynamics.ReproductiveRate(20, 2, 2.5, 0.125, 3.75, 0));
        Assert.True(PopulationDynamics.ReproductiveRate(20, 2, 2.5, 0.25, 3.75, 0.125) > 0.05);
    }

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
        Assert.Equal(0.5, PopulationDynamics.Capacity(0.5f, 1));
        Assert.Equal(0.125, PopulationDynamics.Advance(0.125, 0.125));
        Assert.Equal(0, PopulationDynamics.Advance(2e-12, 0));
    }

    [Theory]
    [InlineData(0, 10000, 0)]
    [InlineData(5, 5, 5)]
    [InlineData(100, 101, 100.9950248756219)]
    [InlineData(100, 300, 200)]
    [InlineData(100, 60, 70)]
    [InlineData(100, 0, 25)]
    [InlineData(9, 0, 2.25)]
    [InlineData(5, 4, 4.25)]
    [InlineData(0.1, 0.3, 0.2)]
    public void DemographyUsesPreviousAbundance(double initial, double capacity, double expected)
    {
        Assert.Equal(expected, PopulationDynamics.Advance(initial, capacity), 10);
    }

    [Theory]
    [InlineData(100, 75, 25, 75)]
    [InlineData(100, 300, 25, 165)]
    [InlineData(100, 0, 25, 18.75)]
    [InlineData(10, 0, 1, 2.25)]
    [InlineData(0.125, 0.1, 0.025, 0.1)]
    public void PredationIsChargedOnceBeforeGrowth(double opening, double capacity, double killed, double expected)
    {
        Assert.Equal(expected, PopulationDynamics.Advance(opening, capacity, killed), 10);
    }

    [Fact]
    public void RepeatedStepsConvergeWithoutOvershootOrImmortalRemnants()
    {
        double population = 5;
        foreach (long capacity in new long[] { 1000000, 200, 10000, 5, 0 })
        {
            for (int i = 0; i < 64 && population != capacity; ++i)
            {
                double next = PopulationDynamics.Advance(population, capacity);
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
        var flux = OrganicMatterFlux.Estimate(2e-12, 0, 0, 1, OrganicMatterFlux.Reference);
        Assert.Equal(1.5e-12, flux.ShortfallDeaths);
        Assert.Equal(0.5e-12, flux.BelowThreshold);
        Assert.Equal(0, flux.Replacements);
        Assert.Equal(0, flux.Leakage);
        Assert.Equal(1.5e-12, flux.Dissolved + flux.Particulate);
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
    public void InjectorCarbonIsAlreadyNetOfReleaseAndProcessingLosses()
    {
        var rates = OrganicMatterFlux.Reference with { Turnover = 0, Leakage = 0 };
        var mixed = OrganicMatterFlux.Estimate(100, 75, 25, 2, rates, true, 6, 10);
        Assert.Equal(2 * (15 * rates.Ingestion + 4), mixed.Ingested);
        Assert.Equal(50 - mixed.Ingested, mixed.GrazingResidue);
        Assert.Equal(mixed.GrazingResidue, mixed.Dissolved + mixed.Particulate, 10);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            OrganicMatterFlux.Estimate(100, 75, 25, 2, rates, true, 11, 10));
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
                    double selected = PopulationDynamics.Advance(opening, capacity, killed);
                    Assert.Equal(opening + f.Recruits, selected + f.BelowThreshold + f.ShortfallDeaths + killed, 10);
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
        Assert.Equal(4.5, PopulationDynamics.Capacity(9, 2));
        Assert.True(double.IsFinite(PopulationDynamics.Capacity(float.MaxValue, float.Epsilon)));
    }
}
