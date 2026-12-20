namespace ThriveTest.MicrobeStage;

using System;
using ThriveScriptsShared;
using Xunit;

/// <summary>
///   Checks the physical interpretation independently of the simulation registry.
/// </summary>
public class CompoundCalibrationTests
{
    [Fact]
    public void GeometryUsesAncestralSphereAndExistingCapsuleRatios()
    {
        var sphere = new BacterialGeometry(default);
        var rod = new BacterialGeometry(new MorphologySettings(80, 10, 20));
        var larger = new BacterialGeometry(new MorphologySettings(0, 0, 0, 700));

        Assert.Equal(Math.PI / 6, sphere.VolumeFemtoliters, 12);
        Assert.Equal(Math.PI, sphere.SurfaceAreaSquareMicrometers, 12);
        Assert.Equal(0.70 * Math.PI / 6, sphere.WaterFemtoliters, 12);
        Assert.Equal(sphere.VolumeFemtoliters, rod.VolumeFemtoliters);
        Assert.True(rod.SurfaceAreaSquareMicrometers > sphere.SurfaceAreaSquareMicrometers);
        Assert.Equal(8 * sphere.VolumeFemtoliters, larger.VolumeFemtoliters);
        Assert.Equal(4 * Math.PI, larger.SurfaceAreaSquareMicrometers, 5);
    }

    [Fact]
    public void AmountAndRateHaveDistinctScalesFromFreeConcentration()
    {
        var dissolved = new CompoundCalibration
        {
            Quantity = CompoundQuantity.Dissolved, Basis = "solute", AttomolesPerUnit = 3,
        };
        var sphere = new BacterialGeometry(default);
        var larger = new BacterialGeometry(new MorphologySettings(0, 0, 0, 100));

        dissolved.Check("solute", false);
        Assert.Equal(1.5, dissolved.ToAttomoles(0.5));
        Assert.Equal(0.5, dissolved.FromAttomoles(1.5));
        Assert.Equal(0.375, dissolved.AttomolesPerSecond(0.5, 0.25));
        Assert.Equal(0, dissolved.AttomolesPerSecond(0.5, 0));
        Assert.Equal(1.5 / sphere.WaterFemtoliters, dissolved.DissolvedMillimolar(0.5, sphere));
        Assert.Equal(dissolved.DissolvedMillimolar(0.5, sphere) / 2, dissolved.DissolvedMillimolar(0.5, larger));
    }

    [Fact]
    public void SubstrateFluxAndAmbientRequirementsAreNotFreePools()
    {
        var substrate = new CompoundCalibration
        {
            Quantity = CompoundQuantity.Substrate, Basis = "Fe", AttomolesPerUnit = 2000,
        };
        var hydrogen = new CompoundCalibration { Quantity = CompoundQuantity.Micromolar, Basis = "H2" };
        var sphere = new BacterialGeometry(default);

        Assert.Equal(20, substrate.AttomolesPerSecond(0.01, 1));
        Assert.Throws<InvalidOperationException>(() => substrate.DissolvedMillimolar(1, sphere));
        Assert.Throws<InvalidOperationException>(() => hydrogen.ToAttomoles(1));
        Assert.Null(hydrogen.AttomolesPerSecond(0.025, 0));
        Assert.Throws<InvalidRegistryDataException>(() => hydrogen.Check("hydrogen", false));
    }

    [Fact]
    public void SolubleAndReservePoolsUseWaterAndCellVolumeOnce()
    {
        var calibration = new CompoundCalibration
        {
            Quantity = CompoundQuantity.GrowthQuota, Basis = "P", AttomolesPerUnit = 5,
        };
        var profile = new BacterialStorageProfile { DissolvedMillimolar = 2, ReserveAttomoles = 3 };
        profile.Check("test", calibration);
        var cell = new BacterialGeometry(new MorphologySettings(0, 0, 0, 100));
        var free = profile.DissolvedCapacityAttomoles(cell, 0.75f);
        double total = calibration.ToAttomoles(profile.Capacity(cell, 0.75f));
        Assert.Equal(2 * cell.WaterFemtoliters * 0.75, free, 10);
        Assert.Equal(3 * cell.Volume * 0.75, total - free, 5);
    }

    [Fact]
    public void SurfaceProcessingDoesNotConsumeOrCreateCytoplasmicSpace()
    {
        var calibration = new CompoundCalibration
        {
            Quantity = CompoundQuantity.Substrate, Basis = "Fe", AttomolesPerUnit = 2000,
        };
        var profile = new BacterialStorageProfile { SurfaceBuffer = 0.1f };
        profile.Check("test", calibration);
        var rod = new BacterialGeometry(new MorphologySettings(100, 0, 0));
        Assert.Equal(0, profile.DissolvedCapacityAttomoles(rod, 1));
        Assert.Equal(0.1f * rod.Area, profile.Capacity(rod, 0.5f));
        Assert.True(profile.Capacity(rod, 1) > profile.Capacity(new BacterialGeometry(default), 1));
    }

    [Fact]
    public void RejectsInconsistentAndNonFinitePools()
    {
        var substrate = new CompoundCalibration
        {
            Quantity = CompoundQuantity.Substrate, Basis = "S", AttomolesPerUnit = 2000,
        };
        var dissolved = new CompoundCalibration
        {
            Quantity = CompoundQuantity.Dissolved, Basis = "ATP", AttomolesPerUnit = 1,
        };
        var mixed = new BacterialStorageProfile { DissolvedMillimolar = 1, SurfaceBuffer = 0.5f };
        var infinite = new BacterialStorageProfile { SurfaceBuffer = float.PositiveInfinity };
        var overflow = new BacterialStorageProfile { DissolvedMillimolar = double.MaxValue };
        var empty = new BacterialStorageProfile();
        Assert.Throws<InvalidRegistryDataException>(() => mixed.Check("test", substrate));
        Assert.Throws<InvalidRegistryDataException>(() => infinite.Check("test", substrate));
        Assert.Throws<InvalidRegistryDataException>(() => overflow.Check("test", dissolved));
        Assert.Throws<InvalidRegistryDataException>(() => empty.Check("test", dissolved));
    }

    [Theory]
    [InlineData(CompoundQuantity.Dissolved, null)]
    [InlineData(CompoundQuantity.Polymer, 0.0)]
    [InlineData(CompoundQuantity.GrowthQuota, -1.0)]
    [InlineData(CompoundQuantity.Substrate, double.NaN)]
    [InlineData(CompoundQuantity.Reserve, double.PositiveInfinity)]
    [InlineData(CompoundQuantity.Charge, 1.0)]
    [InlineData(CompoundQuantity.Uncalibrated, null)]
    public void RejectsInvalidScale(CompoundQuantity quantity, double? scale)
    {
        var calibration = new CompoundCalibration { Quantity = quantity, Basis = "test", AttomolesPerUnit = scale };
        Assert.Throws<InvalidRegistryDataException>(() => calibration.Check("test", false));
    }
}
