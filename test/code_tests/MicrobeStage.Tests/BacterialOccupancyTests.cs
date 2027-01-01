namespace ThriveTest.MicrobeStage;

using System;
using System.IO;
using Newtonsoft.Json;
using ThriveScriptsShared;
using Xunit;

/// <summary>
///   Load the same cell settings as the game without starting the Godot registry.
/// </summary>
internal static class OccupancyFixture
{
    private static readonly BacterialOccupancy Occupancy = JsonConvert.DeserializeObject<BacterialOccupancy>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "bacterial_occupancy.json")))!;

    public static BacterialPhysiology ForShape(MorphologySettings shape)
    {
        return BacterialPhysiology.Calculate(Occupancy, [], shape);
    }
}

/// <summary>
///   Independent of the installed organelle catalogue and the Godot runtime.
/// </summary>
public class BacterialOccupancyTests
{
    [Fact]
    public void CustomOccupancyOverridesNamePlacementAndPathway()
    {
        var definition = new OrganelleDefinition
        {
            InternalName = "rusticyanin",
            PositionedExternally = true,
            Innovation = PhototrophicPathway.Iron,
            Occupancy = new OrganelleOccupancy
            {
                Cytoplasm = 0.31f,
                Membrane = 0.14f,
                Protein = 0.22f,
                ScaleCytoplasmAndProteinWithVolume = true,
            },
        };
        var system = new OrganelleTemplate(definition, default, 0);
        var shape = new MorphologySettings { VolumeChange = 700, AmmoniaCapture = 3, OrganicShare = 5 };
        var occupancy = new BacterialOccupancy
        {
            MembraneAtFullNutrientCapture = 0.15f,
            MembraneAtTenPercentOrganicUptake = 0.3f,
            ProteinAtFullUndulation = 0.4f,
        };
        var budget = BacterialPhysiology.Calculate(occupancy, [system], shape, system, 2);

        // Eight volumes and four surfaces. Expression doubles only this system's three costs.
        Assert.Equal(0.62f, budget.CytoplasmLoad, 6);
        Assert.Equal(0.15f + (0.28f + 0.3f * 0.5f * 8) / 4, budget.MembraneLoad, 6);
        Assert.Equal(0.44f + 0.05f, budget.ProteinLoad, 6);
        Assert.Equal(0.22f * 8, BacterialExpression.BacterialMaintenance(definition, new BacterialGeometry(shape),
            null).ProteinTurnover, 6);
        var filament = shape.ChangeForm(BacterialForm.Filament) with { Undulation = 50 };
        Assert.Equal(0.25f, BacterialPhysiology.Calculate(occupancy, [], filament).ProteinLoad, 6);
    }

    [Fact]
    public void InjectorCostsCountBothPolesAndScaleOnlyProteinWithTheTwoDials()
    {
        var occupancy = new OrganelleOccupancy
        {
            Cytoplasm = 0.09f,
            Membrane = 0.05f,
            Protein = 0.02f,
            MembranePerInjectorSite = 0.012f,
            ProteinPerInjectorSite = 0.03f,
            ProteinFractionPerPenetrationLevel = 0.1f,
            ProteinFractionPerPayloadLevel = 0.25f,
        };
        var layout = new InjectorUpgrades(InjectorArrangement.Bipolar, 8);
        var factor = occupancy.InjectorProteinFactor(2, 1);
        Assert.Equal(1.45f, factor, 6);
        var demand = occupancy.InjectorDemand(layout, factor);
        Assert.Equal(0.09f, demand.Interior);
        Assert.Equal(0.146f, demand.Surface, 6);
        Assert.Equal(0.377f, demand.Enzymes, 6);
        Assert.Throws<InvalidRegistryDataException>(() => occupancy.Check("other", new OrganelleDefinition()));
    }

    [Fact]
    public void PilusDemandChargesEachFibreAndEachStrengthLevelOnce()
    {
        var definition = new OrganelleDefinition { FeatureTags = [OrganelleFeatureTag.Pilus] };
        var occupancy = new OrganelleOccupancy
        {
            Cytoplasm = 0.09f,
            Membrane = 0.04f,
            Protein = 0.03f,
            MembranePerPilus = 0.002f,
            ProteinPerPilus = 0.006f,
            PilusPrimaryPerLevel = 0.03f,
            PilusSecondaryPerLevel = 0.01f,
            PilusAdhesionInvestmentPerLevel = 0.5f,
            PilusLocomotionInvestmentPerLevel = 0.25f,
        };
        occupancy.Check("pilus", definition);
        var strength = new PilusStrength(2, 1);
        var demand = occupancy.PilusDemand(new PilusUpgrades(PilusArrangement.Bipolar, 8), strength);
        Assert.Equal(0.09f, demand.Interior);
        Assert.Equal(0.106f, demand.Surface, 6);
        Assert.Equal(0.148f, demand.Enzymes, 6);
        Assert.Equal(2.25f, strength.Investment(occupancy));

        var missing = new OrganelleOccupancy { Cytoplasm = 0.08f, Membrane = 0.02f, Protein = 0.02f };
        Assert.Throws<InvalidRegistryDataException>(() => missing.Check("pilus", definition));
        Assert.Throws<InvalidRegistryDataException>(() => occupancy.Check("other", new OrganelleDefinition()));
    }

    [Fact]
    public void FlagellarCostsUseEveryMotorAndOnlyScaleFilamentProteinWithLength()
    {
        var definition = new OrganelleDefinition();
        definition.Components.Movement = new MovementComponentFactory();
        var occupancy = new OrganelleOccupancy
        {
            Cytoplasm = 0.09f,
            Membrane = 0.04f,
            Protein = 0.03f,
            MembranePerMotor = 0.015f,
            ProteinPerMotor = 0.025f,
            ProteinPerStandardFilament = 0.01f,
        };
        occupancy.Check("motor", definition);
        var distribution = new FlagellarDistribution(FlagellarArrangement.Lophotrichous, 3);
        var shortFilaments = occupancy.FlagellarDemand(distribution, -1);
        var longFilaments = occupancy.FlagellarDemand(distribution, 3);
        Assert.Equal(0.09f, shortFilaments.Interior);
        Assert.Equal(0.085f, shortFilaments.Surface, 6);
        Assert.Equal(0.12f, shortFilaments.Enzymes, 6);
        Assert.Equal(shortFilaments.Interior, longFilaments.Interior);
        Assert.Equal(shortFilaments.Surface, longFilaments.Surface);
        Assert.Equal(0.18f, longFilaments.Enzymes, 6);

        var missing = new OrganelleOccupancy { Cytoplasm = 0.09f, Membrane = 0.04f, Protein = 0.03f };
        Assert.Throws<InvalidRegistryDataException>(() => missing.Check("motor", definition));
        Assert.Throws<InvalidRegistryDataException>(() => occupancy.Check("other", new OrganelleDefinition()));
    }

    [Fact]
    public void MissingAndMisspelledCostsFailDuringLoading()
    {
        Assert.Throws<JsonSerializationException>(() => JsonConvert.DeserializeObject<OrganelleOccupancy>(
            """{"Cytoplasm": 0.2, "Membrane": 0.04}"""));
        Assert.Throws<JsonSerializationException>(() => JsonConvert.DeserializeObject<OrganelleOccupancy>(
            """{"Cytoplasm": 0.2, "Membrane": 0.04, "Protein": 0.1, "ScaleWithVolume": true}"""));
        Assert.Throws<JsonSerializationException>(() => JsonConvert.DeserializeObject<BacterialOccupancy>("{}"));
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(-0.1f)]
    [InlineData(20)]
    public void InvalidFractionsAreRejected(float value)
    {
        var organelle = new OrganelleOccupancy { Cytoplasm = 0.2f, Membrane = value, Protein = 0.1f };
        Assert.Throws<InvalidRegistryDataException>(() => organelle.Check("test", new OrganelleDefinition()));
        var cell = new BacterialOccupancy { ProteinAtFullUndulation = value };
        Assert.Throws<InvalidRegistryDataException>(cell.Check);
    }
}
