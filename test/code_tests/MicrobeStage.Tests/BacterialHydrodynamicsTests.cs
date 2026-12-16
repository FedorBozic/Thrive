namespace ThriveTest.MicrobeStage;

using System;
using System.Collections.Generic;
using Godot;
using Xunit;
using Xunit.Abstractions;

public class BacterialHydrodynamicsTests
{
    private readonly ITestOutputHelper output;

    public BacterialHydrodynamicsTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    [Fact]
    public void RoundCellRetainsOriginalHandling()
    {
        var disk = SingleHex(default);
        Assert.False(disk.IsDirectional);
        Assert.Equal(1, disk.TurnTimeMultiplier);
        Assert.Equal(Vector3.Right, disk.Swim(Vector3.Right, disk.Axis));
        Assert.Equal(Vector3.Forward, disk.Drift(Vector3.Forward, disk.Axis));
    }

    [Fact]
    public void SameOrganellesDifferentSwimmingAndTurning()
    {
        var rod = SingleHex(new MorphologySettings(100, 0, 0));
        var along = rod.Swim(Vector3.Forward, rod.Axis).Length();
        var across = rod.Swim(Vector3.Right, rod.Axis).Length();
        var endDrift = rod.Drift(Vector3.Forward, rod.Axis).Length();
        var sideDrift = rod.Drift(Vector3.Right, rod.Axis).Length();
        output.WriteLine($"Swim {along:F3}/{across:F3}, turn time {rod.TurnTimeMultiplier:F3}, " +
            $"current {endDrift:F3}/{sideDrift:F3}");
        Assert.True(along > 1 && across < 1);
        Assert.True(endDrift < 1 && sideDrift > 1);
        Assert.InRange(rod.TurnTimeMultiplier, 1.1f, 2.1f);

        var rotated = new Quaternion(Vector3.Up, MathF.PI / 2) * rod.Axis;
        Assert.Equal(across, rod.Swim(Vector3.Forward, rotated).Length(), 4);
        Assert.Equal(sideDrift, rod.Drift(Vector3.Forward, rotated).Length(), 4);
    }

    [Fact]
    public void UptakeRotatesWithoutChangingTotalWeight()
    {
        var rod = SingleHex(new MorphologySettings(100, 0, 0));
        var upright = rod.GetFootprint(1.5f, Quaternion.Identity);
        Assert.True(upright.Weight(0, 2) > 0);
        Assert.Equal(0, upright.Weight(2, 0));

        float original = SumWeights(upright);
        output.WriteLine($"Uptake weight relative to nine disk samples {original / 9:F3}");
        Assert.InRange(original / 9, 1.001f, 1.181f);
        for (int i = 1; i <= 12; ++i)
        {
            var rotated = rod.GetFootprint(1.5f, new Quaternion(Vector3.Up, i * MathF.PI / 24));
            Assert.Equal(original, SumWeights(rotated), 4);
            if (i == 12)
                Assert.Equal(upright.Weight(0, 2), rotated.Weight(2, 0), 4);
        }
    }

    [Fact]
    public void UnevenSamplingAndWindingDoNotBiasMoments()
    {
        var a = new BacterialHydrodynamics([
            new Vector2(-3, -1), new Vector2(3, -1), new Vector2(3, 1), new Vector2(-3, 1),
        ]);
        var b = new BacterialHydrodynamics([
            new Vector2(1, 3), new Vector2(5, 3), new Vector2(6, 3), new Vector2(7, 3), new Vector2(7, 1),
            new Vector2(1, 1),
        ]);
        Assert.Equal(a.TurnTimeMultiplier, b.TurnTimeMultiplier, 5);
        Assert.Equal(a.Swim(Vector3.Right, a.Axis), b.Swim(Vector3.Right, b.Axis));
    }

    private static BacterialHydrodynamics SingleHex(MorphologySettings settings)
    {
        var points = new List<Vector2>();
        BacterialMorphology.Generate([Vector2.Zero], points, settings);
        return new BacterialHydrodynamics(points.ToArray());
    }

    private static float SumWeights(BacterialHydrodynamics.AbsorptionFootprint footprint)
    {
        float total = 0;
        for (int x = -footprint.Extent; x <= footprint.Extent; ++x)
        {
            for (int y = -footprint.Extent; y <= footprint.Extent; ++y)
                total += footprint.Weight(x, y);
        }

        return total;
    }
}
