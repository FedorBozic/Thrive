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
    [InlineData("proteinCatalysis", null)]
    [InlineData("proteinCatalysis.Source", "'ProteinLocal'")]
    [InlineData("proteinCatalysis.Operation", "'Add'")]
    [InlineData("proteinCatalysis.Function", "'Unknown'")]
    [InlineData("proteinCatalysis.Target", "'SystemOutput'")]
    [InlineData("proteinCatalysis.Name", "''")]
    [InlineData("proteinCatalysis.Description", "'Untranslated text'")]
    [InlineData("proteinCatalysis.Display.Format", "'Unknown'")]
    [InlineData("proteinCatalysis.Display.ShowWhenNeutral", null)]
    [InlineData("proteinCatalysis.Parameters.MaximumBonus", "1e100")]
    [InlineData("proteinCatalysis.Parameters.MaximumBonus", "1e38")]
    [InlineData("systemExpression.Parameters.HalfSaturation", "0")]
    [InlineData("systemExpression.Parameters.HalfSaturation", "true")]
    [InlineData("substrateSpecialisation.Parameters.Binding", "1")]
    [InlineData("substrateSpecialisation.Parameters.Turnover", "0.8")]
    [InlineData("pathwayDevelopment.Parameters.Second", "0.9")]
    [InlineData("environmentalSpecialisation.Parameters.PhWidth", null)]
    [InlineData("environmentalSpecialisation.Parameters.MatchBonus", "0.2")]
    [InlineData("temperatureSpeed.Parameters.Minimum", "1.1")]
    [InlineData("temperatureSpeed.Parameters.BonusFloor", "0.9")]
    [InlineData("pressureOsmoregulation.Parameters.Maximum", "0.9")]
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
        json["proteinCatalysis"]!["Parameters"]!["Typo"] = 1;
        Assert.Throws<InvalidRegistryDataException>(() => ProcessModifierRegistry.Load(json.ToString()));
        Assert.Throws<InvalidRegistryDataException>(() =>
            ProcessModifierRegistry.Load(Data.Insert(Data.IndexOf('{') + 1, "\"systemExpression\": {},")));
    }

    [Fact]
    public void CustomDataDrivesCalculationAndBreakdownTogether()
    {
        var json = JObject.Parse(Data);
        json["proteinCatalysis"]!["Parameters"]!["MaximumBonus"] = 1;
        json["systemExpression"]!["Parameters"]!["HalfSaturation"] = 2;
        json["pathwayDevelopment"]!["Parameters"]!["Second"] = 0.5f;
        json["substrateSpecialisation"]!["Display"]!["ShowWhenNeutral"] = true;
        var modifiers = ProcessModifierRegistry.Load(json.ToString());
        var upgrades = new OrganelleUpgrades
        {
            Expression = 2,
            Development = 2,
            Protein = new ProteinAdaptation(4, 0, 0, 0, 0),
        };
        var effects = new List<ProcessModifierEffect>();
        var biome = new BiomeConditions([], null, null, null, null);
        var result = modifiers.GetBreakdown(upgrades, new BioProcess(), biome, effects);
        Assert.Equal(0.75f, result.Capacity);
        Assert.Equal(1.5f, result.Speed);
        Assert.Equal(modifiers.Catalysis(4), effects[2].Multiplier);
        Assert.Equal(modifiers.ExpressionOutput(2), effects[0].Multiplier);
        Assert.True(effects[3].Visible);
        Assert.False(effects[4].Visible);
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

    [Fact]
    public void ShippedCurvesRetainExactPreMigrationRates()
    {
        var modifiers = ProcessModifierRegistry.Load(Data);
        for (int i = 5; i <= 400; ++i)
        {
            float level = i / 100.0f;
            Assert.Equal(2 * level / (1 + level), modifiers.ExpressionOutput(level));
        }

        float[] activity = [1, 0.2f, 0.45f, 0.75f, 1];
        for (int stage = 0; stage < activity.Length; ++stage)
            Assert.Equal(activity[stage], modifiers.PathwayActivity(stage));

        // Preserve the order of operations in the original single-precision model.
        float[] supplies = [0, 0.01f, 1, 8.0f / 7, 50];
        (float Temperature, float Ph)[] patches = [(25, 8), (12, 6.3f), (90, 4)];
        for (int quality = 0; quality <= 8; ++quality)
        {
            float catalysis = 1 + 0.6f * quality / (quality + 4);
            for (int bias = -4; bias <= 4; ++bias)
            {
                float turnover = 1 + 0.35f * (bias / 4.0f);
                float binding = 1 + 0.75f * (bias / 4.0f);
                for (int local = 0; local <= 4; ++local)
                {
                    var protein = new ProteinAdaptation(quality, bias, local, 25, 8);
                    foreach (float supply in supplies)
                    {
                        float rate = turnover * (1 + supply) / (binding + supply);
                        foreach (var (temperature, ph) in patches)
                        {
                            float heat = (temperature - 25) / 20;
                            float acidity = (ph - 8) / 1.2f;
                            float match = 1 / (1 + heat * heat + acidity * acidity);
                            float expected = catalysis * rate * (1 + local / 4.0f * (0.65f * match - 0.4f));
                            Assert.Equal(expected, modifiers.Performance(protein, supply, temperature, ph));
                        }
                    }
                }
            }
        }
    }
}
