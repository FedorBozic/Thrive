namespace ThriveTest.MicrobeStage;

using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using ThriveScriptsShared;
using Xunit;

public class ProcessModifierRegistryTests
{
    private static readonly string Data = File.ReadAllText(Path.Combine(AppContext.BaseDirectory,
        "process_modifiers.json"));

    [Theory]
    [InlineData("pumpTransport", null)]
    [InlineData("pumpTransport.Source", "'Ambient'")]
    [InlineData("pumpTransport.Operation", "'Add'")]
    [InlineData("pumpTransport.Function", "'Unknown'")]
    [InlineData("pumpTransport.Target", "'Health'")]
    [InlineData("pumpTransport.Name", "''")]
    [InlineData("pumpTransport.Description", "'Untranslated text'")]
    [InlineData("pumpTransport.Display.Format", "'Unknown'")]
    [InlineData("pumpTransport.Display.ShowWhenNeutral", null)]
    [InlineData("pumpTransport.Parameters.MaximumBonus", "1e100")]
    [InlineData("hydrogenSupply.Parameters.HalfSaturation", "0")]
    [InlineData("hydrogenSupply.Parameters.HalfSaturation", "true")]
    [InlineData("temperatureSpeed.Parameters.Minimum", "1.1")]
    [InlineData("temperatureSpeed.Parameters.BonusFloor", "0.9")]
    [InlineData("pressureOsmoregulation.Parameters.Maximum", "0.9")]
    [InlineData("temperaturePermeability.Target", "'Osmoregulation'")]
    [InlineData("temperaturePermeability.Parameters.MaximumDegrees", "0")]
    [InlineData("temperaturePermeability.Parameters.HotPerDegree", "-0.01")]
    [InlineData("oxygenResistanceCost.Operation", "'Multiply'")]
    [InlineData("uvHealth.Function", "'ScoreWithBonus'")]
    [InlineData("ambientSupply.Function", "'Availability'")]
    [InlineData("pigmentEfficiency.Parameters.SolarRed", "0.75")]
    [InlineData("pigmentEfficiency.Parameters.MineralBlue", "1.1")]
    [InlineData("pigmentEfficiency.Parameters.DaylightWidth", "0")]
    [InlineData("lightAntenna.Parameters.HalfSaturation", "0")]
    [InlineData("ferrousIronSupply.Target", "'ProcessSpeed'")]
    [InlineData("pumpTransport.Parameters.MaximumBonus", "-0.1")]
    [InlineData("thermalResponse.Parameters.Optimum", "0")]
    public void RejectsInvalidDefinitions(string path, string? replacement)
    {
        var json = JObject.Parse(Data);
        var token = json.SelectToken(path, true)!;
        if (replacement == null)
        {
            token.Parent!.Remove();
        }
        else
        {
            token.Replace(JToken.Parse(replacement));
        }

        Assert.Throws<InvalidRegistryDataException>(() => ProcessModifierRegistry.Load(json.ToString()));
    }

    [Fact]
    public void RejectsDuplicateAndUnconsumedData()
    {
        var json = JObject.Parse(Data);
        json["pumpTransport"]!["Parameters"]!["Typo"] = 1;
        Assert.Throws<InvalidRegistryDataException>(() => ProcessModifierRegistry.Load(json.ToString()));
        Assert.Throws<InvalidRegistryDataException>(() =>
            ProcessModifierRegistry.Load(Data.Insert(Data.IndexOf('{') + 1, "\"hydrogenSupply\": {},")));
    }

    [Fact]
    public void CustomEnvironmentalDataDrivesSeparateTargets()
    {
        var json = JObject.Parse(Data);
        json["temperatureSpeed"]!["Parameters"]!["Minimum"] = 0.65f;
        json["uvResistanceCost"]!["Parameters"]!["Cost"] = 0.5f;
        json["thermalResponse"]!["Parameters"]!["Optimum"] = 40;
        json["pumpTransport"]!["Parameters"]!["HalfSaturation"] = 0.5f;
        var registry = ProcessModifierRegistry.Load(json.ToString());
        var effects = new List<ProcessModifierEffect>();
        var scores = new ToleranceResult
        {
            TemperatureScore = 0.3,
            PressureScore = 1.01,
            OxygenScore = 1,
            UVScore = 1,
            OxygenResistance = 0.75f,
            UVResistance = 0.25f,
        };
        var cell = registry.Tolerances.Resolve(scores, effects);
        Assert.Equal(12, effects.Count);
        Assert.Equal(0.65f, cell.ProcessSpeedModifier);
        Assert.Equal(0.8f * 1.2f, cell.HealthModifier);
        Assert.Equal(1.2f, cell.OsmoregulationModifier);
        Assert.Equal(0.3f + 0.125f, cell.SliderOsmoregulationAdditionalModifier);
        var uv = Assert.Single(effects, e => e.Definition.InternalName == "uvResistanceCost");
        Assert.Equal(0.125f, uv.Addend);
        Assert.Equal(1, uv.Multiplier);
        Assert.True(uv.Visible);
        Assert.Equal(1, registry.Environment.TemperatureEffect(40));
        Assert.Equal(0.5f, registry.Environment.TemperatureEffect(60));
        Assert.Equal(0, registry.Environment.TemperatureEffect(95));
        Assert.Equal(1.5, registry.Environment.PumpTransport(0.5));
    }

    [Fact]
    public void BacterialLeakageReplacesJustTheTemperatureUpkeepFactor()
    {
        var registry = ProcessModifierRegistry.Load(Data);
        var scores = new ToleranceResult
        {
            TemperatureScore = 0.3, PressureScore = 0.4, OxygenScore = 1, UVScore = 1,
            OxygenResistance = 0.1f, UVResistance = 0.2f,
        };
        var physical = registry.Tolerances.Resolve(scores);
        scores.BacterialTemperature = new MembraneTemperature(45, 10, 30);
        var effects = new List<ProcessModifierEffect>();
        var bacteria = registry.Tolerances.Resolve(scores, effects);
        Assert.Equal(1.2f * 1.1f, physical.OsmoregulationModifier);
        Assert.Equal(1.1f, bacteria.OsmoregulationModifier);
        Assert.Equal(physical.SliderOsmoregulationAdditionalModifier, bacteria.SliderOsmoregulationAdditionalModifier);
        Assert.Equal(physical.HealthModifier, bacteria.HealthModifier);
        Assert.Equal(physical.ProcessSpeedModifier, bacteria.ProcessSpeedModifier);
        Assert.Equal(0.375f, bacteria.ExcessPermeability);
        var leak = Assert.Single(effects, e => e.Definition.InternalName == "temperaturePermeability");
        Assert.Equal(15, leak.Input);
        Assert.Equal(1.375f, leak.Multiplier);
        Assert.DoesNotContain(effects, e => e.Definition.InternalName == "temperatureOsmoregulation");
    }

    [Theory]
    [InlineData(-100, 0.25f)]
    [InlineData(-10, 0.25f)]
    [InlineData(0, 0.125f)]
    [InlineData(10, 0)]
    [InlineData(19, 0)]
    [InlineData(30, 0)]
    [InlineData(40, 0.25f)]
    [InlineData(50, 0.5f)]
    [InlineData(120, 0.5f)]
    public void TemperatureLeakageIsNeutralInsideTheBandAndBoundedOutside(float water, float expected)
    {
        var registry = ProcessModifierRegistry.Load(Data);
        Assert.Equal(expected, registry.Tolerances.ExcessPermeability(new MembraneTemperature(water, 10, 30)));
    }

    [Fact]
    public void ToleranceThresholdsRetainTheOriginalPrecisionAndOrder()
    {
        var registry = ProcessModifierRegistry.Load(Data);
        double[] scores = [0, 0.5, 0.83, 0.99999999, 1, 1.00000001, 1.1, 1.3];
        foreach (double temperature in scores)
        {
            foreach (double pressure in scores)
            {
                var cell = registry.Tolerances.Resolve(new ToleranceResult
                {
                    TemperatureScore = temperature,
                    PressureScore = pressure,
                    OxygenScore = 0.82,
                    UVScore = 0.41,
                });
                float t = (float)temperature;
                float p = (float)pressure;
                float speed = temperature > 1 ? Math.Max(1.1f, t) : Math.Max(0.8f, t);
                float health = pressure > 1 ? Math.Max(1.2f, p) : Math.Max(0.5f, p);
                Assert.Equal(speed * Math.Clamp(p, 0.8f, 1) * 0.82f * 0.8f, cell.ProcessSpeedModifier);
                Assert.Equal(Math.Clamp(t, 0.8f, 1) * health * 0.82f * 0.5f, cell.HealthModifier);
                Assert.Equal(Math.Clamp(2 - t, 1, 1.2f) * Math.Clamp(2 - p, 1, 1.1f), cell.OsmoregulationModifier);
            }
        }
    }

    [Theory]
    [InlineData("Min", 5)]
    [InlineData("Max", 3)]
    [InlineData("Default", -1)]
    [InlineData("PerLevel", -1)]
    [InlineData("IncreaseCost", -1)]
    [InlineData("DecreaseCost", -1)]
    public void RejectsInvalidSliderSettings(string key, int value)
    {
        var json = RateSlider();
        json[key] = value;
        Assert.Throws<InvalidRegistryDataException>(() => json.ToObject<OrganelleSlider>()!.Check("activity"));
    }

    [Fact]
    public void RateSliderAffectsOnlyItsNamedReaction()
    {
        var slider = RateSlider().ToObject<OrganelleSlider>()!;
        slider.Check("activity");
        var definition = new OrganelleDefinition { Sliders = { ["activity"] = slider } };
        var upgrades = new OrganelleUpgrades();
        var target = new BioProcess { InternalName = "target" };
        var other = new BioProcess { InternalName = "other" };
        var recipes = new List<TweakedProcess> { new(target, 2), new(other, 3) };
        upgrades.SetSlider(slider, 6);
        var result = upgrades.GetExpressedProcesses(recipes, definition);
        Assert.Equal(2.5f, result[0].Rate);
        Assert.Equal(3, result[1].Rate);
        Assert.Equal(2, recipes[0].Rate);
        Assert.Equal(1, BacterialExpression.Investment(definition, upgrades));
        Assert.Equal(6, BacterialExpression.SliderCost(definition, null, upgrades));
        Assert.Equal(4, BacterialExpression.SliderCost(definition, upgrades, null));
    }

    [Fact]
    public void RetiredSystemFactorsAreNotGlobalModifiers()
    {
        var registry = ProcessModifierRegistry.Load(Data);
        Assert.DoesNotContain("systemExpression", registry.Definitions.Keys);
        Assert.DoesNotContain("proteinCatalysis", registry.Definitions.Keys);
        Assert.DoesNotContain("substrateSpecialisation", registry.Definitions.Keys);
        Assert.DoesNotContain("environmentalSpecialisation", registry.Definitions.Keys);
    }

    private static JObject RateSlider()
    {
        return JObject.Parse("""
            {
                "Name": "ACTIVITY",
                "Description": "ACTIVITY_HELP",
                "Min": 0,
                "Max": 8,
                "Default": 4,
                "IncreaseCost": 3,
                "DecreaseCost": 2,
                "Process": "target",
                "Effect": "Rate",
                "PerLevel": 0.125
            }
            """);
    }
}
