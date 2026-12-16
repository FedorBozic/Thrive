namespace ThriveTest.MicrobeStage;

using System;
using System.Collections.Generic;
using Godot;
using Xunit;

public class BacterialMorphologyTests
{
    [Fact]
    public void SingleHexIsRoundAndRodPreservesArea()
    {
        var points = new List<Vector2>();
        BacterialMorphology.Generate([Vector2.Zero], points);
        const float radius = Constants.MEMBRANE_ROOM_FOR_ORGANELLES;
        foreach (var point in points)
            Assert.InRange(point.Length(), radius, radius + 0.01f);

        Vector2[] row = [Vector2.Left * 3, Vector2.Zero, Vector2.Right * 3];
        BacterialMorphology.Generate(row, points);
        Assert.Equal(3 + radius, BacterialMorphology.EnvironmentalRadius(row));
        float area = 0;
        float width = 0;
        float length = 0;
        for (int i = 0; i < points.Count; ++i)
        {
            area -= points[i].Cross(points[(i + 1) % points.Count]) * 0.5f;
            width = Math.Max(width, points[i].Y);
            length = Math.Max(length, points[i].X);
        }

        float capsuleArea = MathF.PI * radius * radius + 12 * radius;
        Assert.InRange(area / capsuleArea, 0.995f, 1.005f);
        Assert.True(length > 3 + radius && width < radius);
    }

    [Fact]
    public void RotatedAndAsymmetricLayoutsStayConvexAndEncloseEveryHex()
    {
        var points = new List<Vector2>();
        var layout = new List<Vector2>();
        var random = new Random(13);
        for (int sample = 0; sample < 60; ++sample)
        {
            layout.Clear();
            layout.Add(Vector2.Zero);
            for (int step = 0; step < sample; ++step)
            {
                var direction = Vector2.FromAngle(random.Next(6) * MathF.Tau / 6);
                layout.Add(layout[^1] + direction * 1.3f);
            }

            var hexes = layout.ToArray();
            BacterialMorphology.Generate(hexes, points);
            for (int i = 0; i < points.Count; ++i)
            {
                var a = points[i];
                var b = points[(i + 1) % points.Count];
                var edge = (b - a).Normalized();
                Assert.True(edge.Cross(points[(i + 2) % points.Count] - b) <= 0.001f);
                foreach (var hex in hexes)
                    Assert.True(edge.Cross(hex - a) <= -Constants.DEFAULT_HEX_SIZE);
            }
        }
    }

    [Theory]
    [InlineData(-100, 100, -100)]
    [InlineData(100, 100, 100)]
    [InlineData(100, 0, -100)]
    [InlineData(-100, 0, 0)]
    public void ExtremeSettingsProtectOccupiedHexes(int elongation, int taper, int curvature)
    {
        var settings = new MorphologySettings(elongation, taper, curvature);
        var points = new List<Vector2>();
        Vector2[] hexes = [new(-3, 0), new(-1, 1), new(0, 1), new(1, 1), new(3, 0)];
        BacterialMorphology.Generate(hexes, points, settings);
        for (int i = 0; i < points.Count; ++i)
        {
            var a = points[i];
            var b = points[(i + 1) % points.Count];
            var edge = (b - a).Normalized();
            Assert.True(edge.Cross(points[(i + 2) % points.Count] - b) <= 0.001f);
            foreach (var hex in hexes)
                Assert.True(edge.Cross(hex - a) <= -1.04f);
        }
    }

    [Fact]
    public void SlidersChangeSingleHexIndependently()
    {
        var points = new List<Vector2>();
        var original = new List<Vector2>();
        BacterialMorphology.Generate([Vector2.Zero], original);
        MorphologySettings[] settings = [new(80, 0, 0), new(0, 80, 0), new(0, 0, 80), new(0, 0, -80)];
        foreach (var value in settings)
        {
            BacterialMorphology.Generate([Vector2.Zero], points, value);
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
        var edited = new MembraneGenerationParameters(hexes, 1, type, true, new MorphologySettings(50, 10, -20));
        Assert.NotEqual(bacteria.ComputeMembraneDataHash(), edited.ComputeMembraneDataHash());
        Assert.False(bacteria.MembraneDataFieldsEqual(edited));
    }
}
