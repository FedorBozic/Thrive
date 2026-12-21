namespace ThriveTest.MicrobeStage;

using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using Xunit;

public class BacterialMorphologyTests
{
    // These tests run without the Godot autoloads. Use the same balance data as the game.
    private static readonly ProcessModifierRegistry Modifiers = ProcessModifierRegistry.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "process_modifiers.json")));

    [Fact]
    public void ProteinQualityAndSpecializationHaveDifferentTradeOffs()
    {
        var baseline = default(ProteinAdaptation);
        var first = baseline with { Quality = 1 };
        var second = baseline with { Quality = 2 };
        Assert.Equal(1, Modifiers.Performance(baseline, 1, 20, 7));
        float firstBonus = Modifiers.Catalysis(first.Quality);
        float secondBonus = Modifiers.Catalysis(second.Quality);
        Assert.True(secondBonus > firstBonus);
        Assert.True(secondBonus - firstBonus < firstBonus - Modifiers.Catalysis(baseline.Quality));
        var affinity = baseline with { Bias = -4 };
        var speed = baseline with { Bias = 4 };
        Assert.True(Modifiers.Performance(affinity, 0.1f, 20, 7) > Modifiers.Performance(speed, 0.1f, 20, 7));
        Assert.True(Modifiers.Performance(affinity, 10, 20, 7) < Modifiers.Performance(speed, 10, 20, 7));
        var adapted = new ProteinAdaptation(0, 0, 4, 25, 8);
        Assert.True(Modifiers.Performance(adapted, 1, 25, 8) > 1);
        Assert.True(Modifiers.Performance(adapted, 1, 80, 8) < 1);
        Assert.True(Modifiers.Performance(adapted, 1, 25, 5) < 1);
    }

    [Fact]
    public void ProteinLimitsUseTheInheritedOptimum()
    {
        var biome = new BiomeConditions(new Dictionary<Compound, BiomeCompoundProperties>(), null, null, null, null)
        {
            Ph = 6,
        };
        var parent = default(ProteinAdaptation);
        var requested = new ProteinAdaptation(8, -4, 4, 0, 0);
        var child = parent.Limit(requested, biome, false);
        Assert.Equal(new ProteinAdaptation(1, -1, 1, 20, 6), child);
        Assert.Equal(40, parent.CostTo(child));
        Assert.Equal(child, parent.Limit(child with { Quality = 2 }, biome, false));
        biome.Ph = 8;
        Assert.Equal(6, child.Limit(requested, biome, false).Ph);
        Assert.Equal(8, parent.Limit(requested, biome, true).Quality);
        Assert.Equal(parent, child.Limit(default, biome, false));
    }

    [Fact]
    public void PathwayDevelopmentIsBoundedByTheInheritedStage()
    {
        Assert.Equal(1, OrganelleDevelopment.NextStage(0, 0, false));
        Assert.Equal(1, OrganelleDevelopment.NextStage(0, 1, false));
        Assert.Equal(2, OrganelleDevelopment.NextStage(1, 1, false));
        Assert.Equal(2, OrganelleDevelopment.NextStage(2, 0, false));
        Assert.Equal(3, OrganelleDevelopment.NextStage(2, 3, false));
        Assert.Equal(4, OrganelleDevelopment.NextStage(0, 3, true));
        Assert.Equal(4, OrganelleDevelopment.NextStage(4, 4, false));
    }

    [Fact]
    public void HigherInvestmentTakesMoreGenerations()
    {
        Assert.Equal(1.5f, BacterialExpression.NextMaximum(1));
        Assert.Equal(2.25f, BacterialExpression.NextMaximum(2));
        Assert.Equal(3.16f, BacterialExpression.NextMaximum(3));
        Assert.Equal(BacterialExpression.Maximum, BacterialExpression.NextMaximum(3.99f));
        Assert.Equal(BacterialExpression.Maximum, BacterialExpression.NextMaximum(BacterialExpression.Maximum));
    }

    [Fact]
    public void ExpressionHasDiminishingReturnsAndLinearCost()
    {
        Assert.Equal(1, Modifiers.ExpressionOutput(1));
        Assert.True(Modifiers.ExpressionOutput(2) > 1);
        Assert.True(Modifiers.ExpressionOutput(3) - Modifiers.ExpressionOutput(2) <
            Modifiers.ExpressionOutput(2) - 1);
        Assert.Equal(15, BacterialExpression.Cost(1, 2));
        Assert.Equal(1, BacterialExpression.Clamp(float.NaN));
        Assert.Equal(BacterialExpression.Maximum, BacterialExpression.Clamp(7));
    }

    [Theory]
    [InlineData(-15, -15)]
    [InlineData(15, 15)]
    [InlineData(-5, 10)]
    public void ProteinAllocationConservesExpressionWithoutChangingShape(int growth, int transport)
    {
        var shape = new MorphologySettings(60, 10, -30, 50);
        var altered = shape with { GrowthChange = growth, TransportChange = transport };
        Assert.Equal(100, altered.GrowthShare + altered.TransportShare + altered.MetabolismShare);
        Assert.Equal(shape, altered.Geometry);
        Assert.Equal(shape.MutationCostTo(altered), altered.MutationCostTo(shape));
        Assert.True(shape.MutationCostTo(altered) > 0);
        Assert.Equal(0, altered.MutationCostTo(altered));
    }

    [Fact]
    public void RadiusControlsVolumeAndSurfaceIndependentlyOfAspect()
    {
        var sphere = default(MorphologySettings);
        var larger = sphere with { VolumeChange = 700 };
        var rod = sphere with { Elongation = 65 };
        Assert.Equal(8 * sphere.Volume, larger.Volume, 4);
        Assert.Equal(4 * sphere.SurfaceArea, larger.SurfaceArea, 4);
        Assert.Equal(sphere.Volume, rod.Volume);
        Assert.True(rod.SurfaceArea > sphere.SurfaceArea);
        Assert.True(rod.HalfWidth < sphere.Radius && rod.HalfLength > sphere.Radius);
    }

    [Fact]
    public void AncestralSphereHasOriginalRadius()
    {
        var points = new List<Vector2>();
        BacterialMorphology.Generate(points);
        const float radius = Constants.MEMBRANE_ROOM_FOR_ORGANELLES;
        foreach (var point in points)
            Assert.InRange(point.Length(), radius - 0.01f, radius + 0.01f);
    }

    [Theory]
    [InlineData(-100, 100, -100, -65)]
    [InlineData(100, 100, 100, 700)]
    [InlineData(100, 0, -100, 0)]
    [InlineData(-100, 0, 0, 0)]
    public void ExtremeSettingsPreserveConvexHullAndArea(int elongation, int taper, int curvature, int size)
    {
        var settings = new MorphologySettings(elongation, taper, curvature, size);
        var points = new List<Vector2>();
        BacterialMorphology.Generate(points, settings);
        float area = 0;
        for (int i = 0; i < points.Count; ++i)
        {
            var a = points[i];
            var b = points[(i + 1) % points.Count];
            var edge = (b - a).Normalized();
            Assert.True(edge.Cross(points[(i + 2) % points.Count] - b) <= 0.001f);
            Assert.True(edge.Cross(-a) < 0);
            area -= a.Cross(b) * 0.5f;
        }

        Assert.Equal(1, area / settings.ProjectedArea, 4);
    }

    [Fact]
    public void SlidersChangeShapeIndependently()
    {
        var points = new List<Vector2>();
        var original = new List<Vector2>();
        BacterialMorphology.Generate(original);
        MorphologySettings[] settings =
        [
            new(80, 0, 0), new(0, 80, 0), new(0, 0, 80), new(0, 0, -80),
            new(0, 0, 0, 35),
        ];
        foreach (var value in settings)
        {
            BacterialMorphology.Generate(points, value);
            Assert.NotEqual(original, points);
        }
    }

    [Fact]
    public void IdenticalLayoutsUseDistinctCacheEntriesForBacteria()
    {
        var type = new MembraneType { InternalName = "single" };
        Vector2[] hexes = [Vector2.Zero];
        var bacteria = new MembraneGenerationParameters(hexes, 1, type, true);
        var other = new MembraneGenerationParameters(hexes, 1, type);
        Assert.NotEqual(bacteria.ComputeMembraneDataHash(), other.ComputeMembraneDataHash());
        Assert.False(bacteria.MembraneDataFieldsEqual(other));
        var shifted = new MembraneGenerationParameters([Vector2.Left, Vector2.Right], 2, type, true);
        Assert.Equal(bacteria.ComputeMembraneDataHash(), shifted.ComputeMembraneDataHash());
        Assert.True(bacteria.MembraneDataFieldsEqual(shifted));
        var edited = new MembraneGenerationParameters(hexes, 1, type, true, new MorphologySettings(50, 10, -20));
        Assert.NotEqual(bacteria.ComputeMembraneDataHash(), edited.ComputeMembraneDataHash());
        Assert.False(bacteria.MembraneDataFieldsEqual(edited));
    }
}
