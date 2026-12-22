namespace ThriveTest.MicrobeStage;

using System;
using System.Collections.Generic;
using Godot;
using Xunit;

public class BacterialMorphologyTests
{
    [Fact]
    public void SystemWithoutConfiguredSlidersHasFixedInvestment()
    {
        var definition = new OrganelleDefinition();
        var upgrades = new OrganelleUpgrades();
        Assert.Equal(1, BacterialExpression.Investment(definition, upgrades));
        Assert.Equal(0, BacterialExpression.SliderCost(definition, null, upgrades));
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
    public void FormTransitionsUseOneReversibleStepAndPreserveAllocation()
    {
        var ancestor = new MorphologySettings(0, 0, 0, 150, 5, -5, 10, 5);
        foreach (var form in Enum.GetValues<BacterialForm>())
        {
            var current = ancestor.ChangeForm(form);
            foreach (var target in Enum.GetValues<BacterialForm>())
            {
                var next = current.ChangeForm(target);
                Assert.Equal(current.CanEvolveTo(target), next.CanEvolveTo(form));
                Assert.Equal(ancestor, next.RestoreForm(ancestor));
                Assert.Equal(form == target ? 0 : MorphologySettings.FormCost, current.MutationCostTo(next));
            }
        }

        var disc = ancestor.ChangeForm(BacterialForm.Disc) with { Flattening = 65 };
        Assert.True(ancestor.CanEvolveTo(BacterialForm.Disc));
        Assert.False(ancestor.CanEvolveTo(BacterialForm.Triangle));
        Assert.True(disc.CanEvolveTo(BacterialForm.Triangle));
        Assert.Equal(65, disc.ChangeForm(BacterialForm.Triangle).Flattening);
        Assert.False(disc.ChangeForm(BacterialForm.Triangle).CanEvolveTo(BacterialForm.Square));
        Assert.Equal(4, disc.MutationCostTo(disc with { Flattening = 85 }));
    }

    [Theory]
    [InlineData(BacterialForm.Pear)]
    [InlineData(BacterialForm.Disc)]
    [InlineData(BacterialForm.Triangle)]
    [InlineData(BacterialForm.Square)]
    public void NewFormsAreConvexAtFixedVolume(BacterialForm form)
    {
        var points = new List<Vector2>();
        foreach (int size in new[] { -65, 0, 700 })
        {
            var sphere = new MorphologySettings(0, 0, 0, size);
            var basis = sphere.ChangeForm(form);
            for (int step = MorphologySettings.MinimumShaping; step <= 100; step += 5)
            {
                var shape = basis with
                {
                    Angularity = basis.HasCorners ? step : 0,
                    Flattening = basis.IsPlate ? step : 0,
                    PolarAsymmetry = form == BacterialForm.Pear ? step : 0,
                };
                BacterialMorphology.Generate(points, shape);
                Assert.True(shape.SurfaceArea > sphere.SurfaceArea);
                Assert.Equal(sphere.Volume, shape.Volume);
                Assert.Equal(1, shape.HalfHeight * shape.ProjectedArea / (sphere.Radius * sphere.ProjectedArea), 4);
                Assert.Equal(1, shape.CollisionDensityFactor * shape.ProjectedArea / sphere.ProjectedArea, 4);
                if (shape.IsPlate)
                {
                    Assert.True(shape.HalfHeight < sphere.HalfHeight);
                    Assert.True(shape.ProjectedArea > sphere.ProjectedArea);
                }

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

                Assert.Equal(1, area / shape.ProjectedArea, 4);
            }
        }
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
