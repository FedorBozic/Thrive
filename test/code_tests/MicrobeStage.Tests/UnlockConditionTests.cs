namespace ThriveTest.MicrobeStage;

using System.Collections.Generic;
using Newtonsoft.Json;
using ThriveScriptsShared;
using UnlockConstraints;
using Xunit;

public class UnlockConditionTests
{
    [Fact]
    public void CompoundArrayAndSingleRequirementsRetainTheirGrouping()
    {
        const string json = """
            [
              {
                "PatchCompound": [
                  { "Compound": "sunlight", "Min": 10, "Max": 50 },
                  { "Compound": "oxygen", "Max": 2.5 }
                ],
                "SpeedBelow": { "Threshold": 15 }
              },
              { "PatchCompound": { "Compound": "temperature", "Min": 5000 } }
            ]
            """;
        var routes = JsonConvert.DeserializeObject<List<ConditionSet>>(json)!;
        Assert.Equal(2, routes.Count);
        Assert.Equal(3, routes[0].Requirements.Length);
        Assert.IsType<SpeedBelow>(routes[0].Requirements[2]);
        Assert.Single(routes[1].Requirements);
        var definition = new OrganelleDefinition { UnlockConditions = routes };
        var biome = new BiomeConditions(new Dictionary<Compound, BiomeCompoundProperties>(), null, null, null, null);
        Assert.False(definition.MeetsPatchRequirements(biome));
        Set(Compound.Sunlight, 0.1f);
        Set(Compound.Oxygen, 0.025f);
        Assert.True(definition.MeetsPatchRequirements(biome));
        Set(Compound.Oxygen, 0.026f);
        Assert.False(definition.MeetsPatchRequirements(biome));
        Set(Compound.Oxygen, 0);
        Set(Compound.Sunlight, 0.5f);
        Assert.True(definition.MeetsPatchRequirements(biome));
        Set(Compound.Sunlight, 0.51f);
        Assert.False(definition.MeetsPatchRequirements(biome));
        Set(Compound.Temperature, 50);
        Assert.True(definition.MeetsPatchRequirements(biome));

        void Set(Compound compound, float amount)
        {
            biome.ChangeableCompounds[compound] = new BiomeCompoundProperties { Ambient = amount };
        }
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("[null]")]
    [InlineData("[1]")]
    public void InvalidCompoundArraysAreRejected(string value)
    {
        string json = "{'PatchCompound':" + value + "}";
        Assert.ThrowsAny<JsonException>(() => JsonConvert.DeserializeObject<ConditionSet>(json));
    }

    [Fact]
    public void InvalidLimitsCannotUnlockAnOrganelle()
    {
        var condition = new PatchCompound { Compound = Compound.Sunlight, Min = 25, Max = 5 };
        Assert.Throws<InvalidRegistryDataException>(() => condition.Check("test"));
        condition.Max = null;
        condition.DissolvedPresent = true;
        Assert.Throws<InvalidRegistryDataException>(() => condition.Check("test"));
        Assert.Throws<InvalidRegistryDataException>(() => new ConditionSet([]).Check("test"));
    }
}
