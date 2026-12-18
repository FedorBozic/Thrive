namespace ThriveTest.General;

using System;
using AutoEvo;
using Xunit;

public class PopulationDynamicsTests
{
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
    public void InvalidEnergyCannotGenerateCells()
    {
        Assert.Equal(0, PopulationDynamics.Capacity(10, 0));
        Assert.Equal(0, PopulationDynamics.Capacity(float.NaN, 2));
        Assert.Equal(0, PopulationDynamics.Capacity(10, -1));
        Assert.Equal(4, PopulationDynamics.Capacity(9, 2));
        Assert.Equal(long.MaxValue, PopulationDynamics.Capacity(float.MaxValue, float.Epsilon));
    }
}
