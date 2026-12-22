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

    [Fact]
    public void OnlySlenderCellsFlexAndTipLagOpposesTurning()
    {
        Assert.Equal(0, SingleHex(default).BendLimit);
        var shape = LongFilament();
        Assert.True(shape.BendLimit > 0.5f);
        var motion = new FilamentMotion(shape, 0);
        motion.Advance(0.1f, 0, 0, 2, 0, 0, 1);

        var tip = new Transform3D(Basis.Identity, shape.Axis / shape.FilamentFrame.W);
        var opposite = new Transform3D(Basis.Identity, -tip.Origin);
        var side = new Vector3(-shape.Axis.Z, 0, shape.Axis.X);
        Assert.True(motion.Deform(tip).Origin.Dot(side) < 0);
        Assert.True(motion.Deform(opposite).Origin.Dot(side) > 0);
        Assert.Equal(1, motion.Deform(tip).Basis.Determinant(), 5);
        motion.Reset();
        Assert.Equal(tip, motion.Deform(tip));
    }

    [Fact]
    public void CurrentBowsStationaryCellAndRelaxesAtDifferentFrameRates()
    {
        var shape = LongFilament();
        var slow = new FilamentMotion(shape, 0);
        var fast = new FilamentMotion(shape, 0);
        for (int i = 0; i < 12; ++i)
        {
            slow.Advance(1 / 30.0f, 0, 0, 0, 1, 0, 1);
            for (int j = 0; j < 4; ++j)
                fast.Advance(1 / 120.0f, 0, 0, 0, 1, 0, 1);
        }

        Assert.True(slow.Bend.X > 0);
        Assert.Equal(slow.Bend.X, fast.Bend.X, 5);
        for (int i = 0; i < 60; ++i)
            slow.Advance(1 / 30.0f, 0, 0, 0, 0, 0, 1);

        Assert.True(slow.Bend.Length() < 0.0001f);
    }

    [Fact]
    public void SwimmingWaveStaysInsideBendLimitDuringStrongShear()
    {
        var shape = LongFilament();
        var motion = new FilamentMotion(shape, 0);
        bool positive = false;
        bool negative = false;
        for (int i = 0; i < 120; ++i)
        {
            motion.Advance(1 / 60.0f, 5, -4, -3, 3, 2, 1);
            positive |= motion.Bend.Z > 0.05f;
            negative |= motion.Bend.Z < -0.05f;
            for (int j = -10; j <= 10; ++j)
            {
                var rest = new Transform3D(Basis.Identity, shape.Axis * (j / (10 * shape.FilamentFrame.W)));
                Assert.True(rest.Origin.DistanceTo(motion.Deform(rest).Origin) <= shape.BendLimit);
            }
        }

        Assert.True(positive && negative);
    }

    [Fact]
    public void ActiveFilamentCanStartFromRestAndReverseWithoutASecondSpeedDrivenWave()
    {
        var shape = LongFilament();
        var forward = new FilamentMotion(shape, 0);
        var reverse = new FilamentMotion(shape, 0);
        var drifting = new FilamentMotion(shape, 0);
        for (int i = 0; i < 16; ++i)
        {
            forward.Advance(1 / 60.0f, 0, 0, 0, 0, 0, 1, 1);
            reverse.Advance(1 / 60.0f, 0, 0, 0, 0, 0, 1, -1);
            drifting.Advance(1 / 60.0f, 10, 0, 0, 0, 0, 1, 0);
        }

        Assert.Equal(Vector4.Zero, drifting.Bend);
        Assert.True(Math.Abs(forward.Bend.W) > 0.1f);
        Assert.Equal(forward.Bend.Z, reverse.Bend.Z, 5);
        Assert.Equal(forward.Bend.W, -reverse.Bend.W, 5);
    }

    private static BacterialHydrodynamics LongFilament()
    {
        var points = new List<Vector2>();
        BacterialMorphology.Generate(points, new MorphologySettings(85, 0, 0, 310));
        return new BacterialHydrodynamics(points.ToArray());
    }

    private static BacterialHydrodynamics SingleHex(MorphologySettings settings)
    {
        var points = new List<Vector2>();
        BacterialMorphology.Generate(points, settings);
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
