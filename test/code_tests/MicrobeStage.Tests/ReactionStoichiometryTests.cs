namespace ThriveTest.MicrobeStage;

using ThriveScriptsShared;
using Xunit;

/// <summary>
///   Validates net substrate balances independently of the physical scales in the registry.
/// </summary>
public class ReactionStoichiometryTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void RejectsInvalidRates(double value)
    {
        Assert.Throws<InvalidRegistryDataException>(() => Glycolysis(value, 6).Check("test"));
        var process = Glycolysis(1, 6);
        process.Outputs[Compound.ATP] = value;
        Assert.Throws<InvalidRegistryDataException>(() => process.Check("test"));
    }

    [Fact]
    public void SubstrateCarbonMustBeAccountedForExactlyOnce()
    {
        Glycolysis(1, 6).Check("test");
        Assert.Throws<InvalidRegistryDataException>(() => Glycolysis(1, 0).Check("test"));
        var process = Glycolysis(1, 6);
        process.Outputs[Compound.DissolvedOrganicMatter] = 6;
        Assert.Throws<InvalidRegistryDataException>(() => process.Check("test"));
    }

    [Fact]
    public void NitrogenIsCountedPerAtom()
    {
        var process = new ReactionStoichiometry
        {
            TurnoverAttomolesPerSecond = 0.25,
            Inputs = { [Compound.Nitrogen] = 1, [Compound.ATP] = 16 },
            Outputs = { [Compound.Ammonia] = 2, [Compound.Hydrogen] = 1 },
        };

        process.Check("test");
        process.Outputs[Compound.Ammonia] = 1;
        Assert.Throws<InvalidRegistryDataException>(() => process.Check("test"));
    }

    private static ReactionStoichiometry Glycolysis(double turnover, double carbon)
    {
        return new ReactionStoichiometry
        {
            TurnoverAttomolesPerSecond = turnover,
            Inputs = { [Compound.Glucose] = 1 },
            Outputs = { [Compound.ATP] = 2 },
            ResidualCarbon = carbon,
        };
    }
}
