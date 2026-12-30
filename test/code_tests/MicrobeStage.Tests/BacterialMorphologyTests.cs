namespace ThriveTest.MicrobeStage;

using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using Newtonsoft.Json.Linq;
using Xunit;

public class BacterialMorphologyTests
{
    private static readonly JObject Compounds =
        JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "compounds.json")));

    private static readonly UpgradeGraph<BacterialForm> Transitions = UpgradeGraph<BacterialForm>.Load(
        "bacterial_forms", Enum.GetValues<BacterialForm>(),
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "bacterial_forms.json")));

    [Fact]
    public void SpeculativeFormsUseAdjacentTransitionsAndKeepSharedControls()
    {
        var original = new MorphologySettings(0, 0, 0, 100, OrganicShare: 10, HydrolaseShare: 5);
        var square = original.ChangeForm(BacterialForm.Square) with { Angularity = 95 };
        var cube = square.ChangeForm(BacterialForm.Cube);
        Assert.True(square.CanEvolveTo(cube.Form, Transitions));
        Assert.False(cube.CanEvolveTo(BacterialForm.Disc, Transitions));
        Assert.Equal(95, cube.Angularity);
        Assert.Equal(0, cube.Flattening);
        Assert.Equal(15, square.MutationCostTo(cube));
        Assert.Equal(3, cube.MutationCostTo(cube with { Angularity = 80 }));

        var horseshoe = original.ChangeForm(BacterialForm.Horseshoe);
        Assert.False(horseshoe.CanEvolveTo(BacterialForm.Mobius, Transitions));
        Assert.True(horseshoe.CanEvolveTo(BacterialForm.Torus, Transitions));
        var torus = horseshoe.ChangeForm(BacterialForm.Torus) with { RingRadius = 85 };
        var ribbon = torus.ChangeForm(BacterialForm.Mobius);
        Assert.True(torus.CanEvolveTo(ribbon.Form, Transitions));
        Assert.Equal(85, ribbon.RingRadius);
        Assert.Equal(15, torus.MutationCostTo(ribbon));
        var changed = ribbon with { RingRadius = 75, BandThickness = 65, LeftHanded = true };
        Assert.Equal(11, ribbon.MutationCostTo(changed));
        Assert.Equal(torus, changed.RestoreForm(torus));
        Assert.Equal(original, changed.ChangeForm(BacterialForm.Coccus));
        Assert.Equal(original.Volume, changed.Volume);
        Assert.Equal(original.OrganicShare, changed.OrganicShare);
        Assert.Equal(original.HydrolaseShare, changed.HydrolaseShare);
    }

    [Fact]
    public void ShellProjectionExcludesWaterAtEverySliderSetting()
    {
        var original = new MorphologySettings(0, 0, 0, 100);
        var points = new List<Vector2>();
        for (int amount = 20; amount <= 100; amount += 5)
        {
            Check(original.ChangeForm(BacterialForm.Cube) with { Angularity = amount });
            var ring = original.ChangeForm(BacterialForm.Torus) with { RingRadius = amount };
            Check(ring);
            for (int thickness = 20; thickness <= 100; thickness += 5)
                Check(ring.ChangeForm(BacterialForm.Mobius) with { BandThickness = thickness });
        }

        void Check(MorphologySettings shape)
        {
            BacterialMorphology.Generate(points, shape);
            float area = 0;
            var previous = points[^1];
            foreach (var point in points)
            {
                Assert.True(point.IsFinite());
                area += point.Cross(previous) * 0.5f;
                previous = point;
            }

            Assert.True(shape.SurfaceArea > original.SurfaceArea);
            Assert.True(area > 0);
            Assert.Equal(1, area / shape.ProjectedArea, 4);
            Assert.Equal(1, area * shape.CollisionDensityFactor / original.ProjectedArea, 4);
            if (shape.IsRing)
            {
                float outer = 0;
                float inner = float.MaxValue;
                foreach (var point in points)
                {
                    outer = Math.Max(outer, point.Length());
                    inner = Math.Min(inner, point.Length());
                }

                Assert.True(area < MathF.PI * outer * outer * 0.9f);
                Assert.True(inner > shape.HalfWidth);
            }
        }
    }

    [Fact]
    public void FilamentMotorsCompeteForProteinWithoutChangingTheRestingBody()
    {
        var rod = new MorphologySettings(90, 0, 0, -65);
        var flexible = rod.ChangeForm(BacterialForm.Filament);
        Assert.True(rod.CanEvolveTo(flexible.Form, Transitions));
        Assert.False(rod.CanEvolveTo(BacterialForm.Helix, Transitions));
        Assert.True(rod.ChangeForm(BacterialForm.Wave).CanEvolveTo(BacterialForm.Helix, Transitions));
        Assert.Equal(MorphologySettings.FormCost, rod.MutationCostTo(flexible));
        Assert.Equal(5, flexible.MutationCostTo(flexible with { Flexibility = 100 }));
        Assert.Equal(rod, flexible.RestoreForm(rod));

        var passive = flexible with { Undulation = 0 };
        Assert.Equal(passive.Geometry, flexible.Geometry);
        Assert.Equal(rod.Volume, flexible.Volume);
        Assert.Equal(0, passive.StrokeCost);
        Assert.Equal(0, passive.StrokeThrust);
        Assert.True(flexible.StrokeThrust > 0);
        Assert.True(flexible.StrokeCost > 0);
        Assert.True(BacterialPhysiology.Calculate([], flexible).ProteinLoad >
            BacterialPhysiology.Calculate([], passive).ProteinLoad);
    }

    [Fact]
    public void SystemWithoutConfiguredSlidersHasFixedInvestment()
    {
        var definition = new OrganelleDefinition();
        var upgrades = new OrganelleUpgrades();
        Assert.Equal(1, BacterialExpression.Investment(definition, upgrades));
        Assert.Equal(0, BacterialExpression.SliderCost(definition, null, upgrades));
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(5, 0, -65)]
    [InlineData(10, 5, 50)]
    [InlineData(15, 10, 700)]
    public void ExoenzymesUseTheirDialFractionsOfTotalProteinCapacity(int organic, int enzymes, int volumeChange)
    {
        var shape = new MorphologySettings(60, 10, -30, volumeChange);
        var altered = shape with { OrganicShare = organic, HydrolaseShare = enzymes };
        var uptake = BacterialPhysiology.Calculate([], altered with { HydrolaseShare = 0 });
        Assert.Equal(organic / 100.0f, uptake.ProteinLoad, 6);
        var budget = BacterialPhysiology.Calculate([], altered);
        Assert.Equal((organic + enzymes) / 100.0f, budget.ProteinLoad, 6);
        Assert.Equal(1.0f, budget.MetabolismFactor);
        Assert.Equal(1.0f, budget.UptakeFactor);
        Assert.Equal(shape, altered.Geometry);
        Assert.Equal(0, altered.MutationCostTo(altered));
    }

    [Fact]
    public void ExoenzymesStartWithDissolvedUptakeAndRestoreOnlyTheirInheritedShares()
    {
        var original = new MorphologySettings { AmmoniaCapture = 2, VolumeChange = 25 };
        var installed = original.InstallExoenzymes(original);
        Assert.Equal(original with { OrganicShare = 5 }, installed);
        Assert.Equal(25, original.MutationCostTo(installed));
        Assert.Equal(0.05f, BacterialPhysiology.Calculate([], installed).ProteinLoad, 6);

        var digesting = installed with { HydrolaseShare = 5 };
        Assert.Equal(50, original.MutationCostTo(digesting));
        Assert.Equal(0.10f, BacterialPhysiology.Calculate([], digesting).ProteinLoad, 6);
        Assert.Equal(original, (digesting with { OrganicShare = 0 }).LimitHydrolases());

        var parent = digesting with { OrganicShare = 15, HydrolaseShare = 10, PhosphateCapture = 3 };
        Assert.Equal(original with { OrganicShare = 15, HydrolaseShare = 10 }, original.InstallExoenzymes(parent));
        Assert.Equal(0, parent.MutationCostTo((parent with { OrganicShare = 0, HydrolaseShare = 0 })
            .InstallExoenzymes(parent)));
    }

    [Fact]
    public void PhAdaptationUsesTolerancePricingAndItsOwnUndoGroup()
    {
        var standard = new EnvironmentalTolerances();
        var adapted = standard.Clone();
        adapted.PreferredPh = 8.42f;
        Assert.Equal(7.5f, standard.PreferredPh);
        Assert.Equal(8.4f, adapted.PreferredPh);
        Assert.Equal(9, SpeciesComparer.CalculateToleranceCost(standard, adapted, 100));
        Assert.Equal(9, SpeciesComparer.CalculateToleranceCost(adapted, standard, 100));
        Assert.Equal(4.5, SpeciesComparer.CalculateToleranceCost(adapted, standard, 100, 0.5));
        Assert.Equal(EnvironmentalTolerances.ToleranceChangedStats.Ph, adapted.GetChangedStats(standard));
        Assert.False(standard.EqualsApprox(adapted));

        var action = new ToleranceActionData(standard, adapted);
        var next = adapted.Clone();
        ++next.PreferredTemperature;
        Assert.False(action.WantsToMergeWith(new ToleranceActionData(adapted, next)));
        next.CopyFrom(adapted);
        next.PreferredPh = 9;
        Assert.True(action.TryMerge(new ToleranceActionData(adapted, next)));
        Assert.Equal(7.5f, action.OldTolerances.PreferredPh);
        Assert.Equal(9, action.NewTolerances.PreferredPh);

        adapted.PreferredPh = -1;
        Assert.Equal(0, adapted.PreferredPh);
        adapted.PreferredPh = 15;
        Assert.Equal(14, adapted.PreferredPh);
        Assert.Equal(0, EnvironmentalTolerances.PhStress(8.1f, 7.1f));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(4.5f, 1)]
    [InlineData(5.5f, 0.5f)]
    [InlineData(6.0f, 0.25f)]
    [InlineData(6.5f, 0)]
    [InlineData(7.5f, 0)]
    [InlineData(8.5f, 0)]
    [InlineData(9.5f, 0.5f)]
    [InlineData(10.5f, 1)]
    [InlineData(14, 1)]
    public void PhStressIsSymmetricAndCapped(float waterPh, float stress)
    {
        Assert.Equal(stress, EnvironmentalTolerances.PhStress(waterPh, EnvironmentalTolerances.DefaultPh));
    }

    [Fact]
    public void MembraneCompositionIsIndependentOfBodyPlanAndPaidPerStep()
    {
        var parent = new MorphologySettings { OrganicShare = 5, AmmoniaCapture = 1 };
        var reinforced = parent with { Composition = MembraneComposition.Reinforced };
        var tight = parent with { Composition = MembraneComposition.HighlyReinforced };
        Assert.Equal((1.0, 0.0), parent.MembraneProperties);
        Assert.Equal((0.85, 0.05), reinforced.MembraneProperties);
        Assert.Equal((0.70, 0.105), tight.MembraneProperties);
        Assert.Equal(parent.Geometry, tight.Geometry);
        Assert.Equal(tight, tight.ChangeForm(BacterialForm.Rod).RestoreForm(parent));
        Assert.Equal(5, parent.MutationCostTo(reinforced));
        Assert.Equal(5, tight.MutationCostTo(reinforced));
        Assert.Equal(10, parent.MutationCostTo(tight));
        Assert.Equal(0, tight.MutationCostTo(tight));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(700)]
    public void CaptureSitesReserveTheSameSurfaceFractionAtDifferentSizes(int volumeChange)
    {
        var parent = new MorphologySettings { VolumeChange = volumeChange };
        var ammonia = parent with { AmmoniaCapture = 3 };
        var mixed = ammonia with { PhosphateCapture = 3 };
        Assert.Equal(parent.Geometry, ammonia.Geometry);
        Assert.Equal(15, parent.MutationCostTo(ammonia));
        Assert.Equal(0.1f, BacterialPhysiology.Calculate([], ammonia).MembraneLoad, 6);
        var budget = BacterialPhysiology.Calculate([], mixed);
        Assert.Equal(0, budget.ProteinLoad);
        Assert.Equal(1, budget.UptakeFactor);
        Assert.Equal(0.2f, budget.MembraneLoad, 6);
        Assert.Equal(1, budget.MetabolismFactor);
        Assert.Equal(parent.Geometry, mixed.Geometry);
        Assert.Equal(30, parent.MutationCostTo(mixed));
        Assert.Equal(15, mixed.MutationCostTo(ammonia));
        Assert.Equal(mixed, mixed.ChangeForm(BacterialForm.Rod).RestoreForm(parent));

        var organic = parent with { OrganicShare = 10 };
        var combined = mixed with { OrganicShare = 10 };
        Assert.Equal(BacterialPhysiology.Calculate([], organic).MembraneLoad + 0.2f,
            BacterialPhysiology.Calculate([], combined).MembraneLoad, 6);
    }

    [Fact]
    public void EachTransportSettingAffectsOnlyItsOwnSubstrates()
    {
        var neutral = new NutrientUptake(1, null);
        var ammonia = new NutrientUptake(1, new BacterialGeometry(new MorphologySettings { AmmoniaCapture = 3 }));
        var phosphate = new NutrientUptake(1, new BacterialGeometry(new MorphologySettings { PhosphateCapture = 3 }));
        var mixed = new NutrientUptake(1, new BacterialGeometry(new MorphologySettings
        {
            AmmoniaCapture = 3,
            PhosphateCapture = 3,
        }));

        var nitrogen = Solute(Compound.Ammonia);
        var phosphorus = Solute(Compound.Phosphates);
        foreach (double concentration in new[] { 0.001, 100.0 })
        {
            Assert.Equal(neutral.For(nitrogen).Rate(concentration),
                phosphate.For(nitrogen).Rate(concentration));
            Assert.Equal(neutral.For(phosphorus).Rate(concentration),
                ammonia.For(phosphorus).Rate(concentration));
            Assert.Equal(ammonia.For(nitrogen).Rate(concentration),
                mixed.For(nitrogen).Rate(concentration));
            Assert.Equal(phosphate.For(phosphorus).Rate(concentration),
                mixed.For(phosphorus).Rate(concentration));
            foreach (var other in new[] { Compound.Glucose, Compound.Hydrogensulfide, Compound.Iron })
            {
                var solute = Solute(other);
                Assert.Equal(neutral.For(solute).Rate(concentration), mixed.For(solute).Rate(concentration));
            }
        }

        Assert.True(mixed.For(nitrogen).Rate(100) > neutral.For(nitrogen).Rate(100));
        Assert.True(mixed.For(phosphorus).Rate(0.001) > neutral.For(phosphorus).Rate(0.001));
    }

    [Theory]
    [InlineData(Compound.Ammonia)]
    [InlineData(Compound.Phosphates)]
    public void CaptureReturnsDiminishWithLevelAndConcentrationAtFixedThroughput(Compound compound)
    {
        var solute = Solute(compound);
        var normal = new NutrientUptake(1, null).For(solute);
        double dilute = normal.HalfSaturation / 10;
        double rich = normal.HalfSaturation * 10;
        double previous = normal.Rate(dilute);
        double increment = double.PositiveInfinity;
        for (int level = 1; level <= NutrientUptake.MaximumCapture; ++level)
        {
            var shape = new MorphologySettings { AmmoniaCapture = level, PhosphateCapture = level };
            var curve = new NutrientUptake(1, new BacterialGeometry(shape)).For(solute);
            Assert.Equal(0, curve.Rate(0));
            Assert.Equal(normal.MaximumRate, curve.MaximumRate);
            Assert.InRange(curve.Rate(rich) / normal.Rate(rich), 1, 1.006);
            double gain = curve.Rate(dilute) - previous;
            Assert.True(gain > 0 && gain < increment);
            increment = gain;
            previous = curve.Rate(dilute);
        }

        Assert.Equal(1.30, previous / normal.Rate(dilute), 10);
    }

    [Theory]
    [InlineData(Compound.Ammonia)]
    [InlineData(Compound.Phosphates)]
    [InlineData(Compound.Iron)]
    [InlineData(Compound.Hydrogensulfide)]
    [InlineData(Compound.Glucose)]
    public void NeutralTransportUsesCompoundKineticsAndScalesWithAreaAndEfficiency(Compound compound)
    {
        var normal = new NutrientUptake(1, null);
        var large = new NutrientUptake(0.5f, new BacterialGeometry(new MorphologySettings { VolumeChange = 700 }));
        var solute = Solute(compound);
        Assert.Equal(solute.Uptake!.Value, normal.For(solute));
        Assert.Equal(0, large.For(solute).Rate(0));
        Assert.Equal(2 * normal.For(solute).Rate(1),
            large.For(solute).Rate(1), 6);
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
    public void CurvedRodsAreReversibleWithoutSkippingTheHorseshoe()
    {
        var rod = default(MorphologySettings).ChangeForm(BacterialForm.Rod);
        var shoe = rod.ChangeForm(BacterialForm.Horseshoe);
        Assert.True(rod.CanEvolveTo(BacterialForm.Horseshoe, Transitions));
        Assert.True(rod.CanEvolveTo(BacterialForm.Wave, Transitions));
        Assert.False(rod.CanEvolveTo(BacterialForm.Spiral, Transitions));
        Assert.True(shoe.CanEvolveTo(BacterialForm.Spiral, Transitions));
        Assert.False(shoe.CanEvolveTo(BacterialForm.Wave, Transitions));
        Assert.Equal(2.5, shoe.MutationCostTo(shoe with { SweepDegrees = 270 }));
        var spiral = shoe.ChangeForm(BacterialForm.Spiral);
        Assert.Equal(3, spiral.MutationCostTo(spiral with { QuarterTurns = 7 }));
    }

    [Fact]
    public void ConcaveOutlinesStaySimpleAndConserveAreaAcrossTheEditorRange()
    {
        var points = new List<Vector2>();
        var sphere = new MorphologySettings(0, 0, 0, 100);
        for (int degrees = 150; degrees <= 300; degrees += 5)
            Check(sphere.ChangeForm(BacterialForm.Horseshoe) with { SweepDegrees = degrees });

        for (int value = 20; value <= 100; value += 5)
        {
            for (int turns = 4; turns <= 9; ++turns)
            {
                Check(sphere.ChangeForm(BacterialForm.Wave) with { WaveAmplitude = value, QuarterTurns = turns });
                var helix = sphere.ChangeForm(BacterialForm.Helix) with { WaveAmplitude = value, QuarterTurns = turns };
                Check(helix);
                Check(helix with { LeftHanded = true });
                if (turns <= 8)
                    Check(sphere.ChangeForm(BacterialForm.Spiral) with { CoilSpacing = value, QuarterTurns = turns });
            }
        }

        foreach (var form in Enum.GetValues<BacterialForm>())
        {
            var initial = sphere.ChangeForm(form);
            if (!initial.IsBranched)
                continue;

            for (int length = 20; length <= 100; length += 5)
            {
                for (int width = 20; width <= 100; width += 5)
                {
                    var shape = initial with { ArmLength = length, ArmWidth = width };
                    if (shape.HasForkAngle)
                    {
                        for (int angle = 80; angle <= 120; angle += 5)
                            Check(shape with { ForkAngle = angle });
                    }
                    else if (shape.Form == BacterialForm.Star)
                    {
                        for (int count = 3; count <= 8; ++count)
                            Check(shape with { ArmCount = count });
                    }
                    else
                    {
                        Check(shape);
                    }
                }
            }
        }

        void Check(MorphologySettings shape)
        {
            BacterialMorphology.Generate(points, shape);
            if (shape.IsCurvedRod)
            {
                float width = shape.HalfWidth;
                float length = 2 * (shape.HalfLength - width);
                float volume = MathF.PI * width * width * (length + 4 * width / 3);
                Assert.Equal(1, volume / (4 * MathF.PI / 3 * MathF.Pow(sphere.Radius, 3)), 4);
            }

            Assert.Equal(sphere.Volume, shape.Volume);
            Assert.True(shape.SurfaceArea > sphere.SurfaceArea);
            Assert.Equal(1, shape.CollisionDensityFactor * shape.ProjectedArea / sphere.ProjectedArea, 4);
            float area = 0;
            bool concave = false;
            var centroid = Vector2.Zero;
            for (int i = 0; i < points.Count; ++i)
            {
                var a = points[i];
                var b = points[(i + 1) % points.Count];
                area -= a.Cross(b) / 2;
                centroid += a.Cross(b) * (a + b);
                concave |= (b - a).Cross(points[(i + 2) % points.Count] - b) > 0.00001f;
                for (int j = i + 2; j < points.Count; ++j)
                {
                    if (i == 0 && j == points.Count - 1)
                        continue;

                    var c = points[j];
                    var d = points[(j + 1) % points.Count];

                    // Distant tips can have collinear edges. Reject disjoint bounds and
                    // promote before subtracting to preserve the orientation of short edges.
                    if (Math.Max(a.X, b.X) < Math.Min(c.X, d.X) || Math.Max(c.X, d.X) < Math.Min(a.X, b.X) ||
                        Math.Max(a.Y, b.Y) < Math.Min(c.Y, d.Y) || Math.Max(c.Y, d.Y) < Math.Min(a.Y, b.Y))
                    {
                        continue;
                    }

                    if (Side(a, b, c) * Side(a, b, d) < 0 && Side(c, d, a) * Side(c, d, b) < 0)
                    {
                        Assert.Fail($"Self-intersection at edges {i} ({a} to {b}) and {j} ({c} to {d}) " +
                            $"of {points.Count} on {shape}");
                    }
                }
            }

            Assert.True(concave);
            Assert.True(centroid.Length() / (6 * area) < 0.0001f);
            Assert.Equal(1, area / shape.ProjectedArea, 4);
        }

        static double Side(Vector2 a, Vector2 b, Vector2 point)
        {
            return ((double)b.X - a.X) * ((double)point.Y - a.Y) - ((double)b.Y - a.Y) * ((double)point.X - a.X);
        }
    }

    [Fact]
    public void BranchingUsesReversibleStepsAndKeepsSharedDimensions()
    {
        var sphere = new MorphologySettings(0, 0, 0, 100);
        Assert.True(sphere.CanEvolveTo(BacterialForm.SingleStalk, Transitions));
        Assert.False(sphere.CanEvolveTo(BacterialForm.TwinStalks, Transitions));
        Assert.False(sphere.CanEvolveTo(BacterialForm.Star, Transitions));
        var stalk = sphere.ChangeForm(BacterialForm.SingleStalk) with { ArmLength = 90, ArmWidth = 75 };
        Assert.True(stalk.CanEvolveTo(BacterialForm.TwinStalks, Transitions));
        var pair = stalk.ChangeForm(BacterialForm.TwinStalks);
        Assert.True(pair.CanEvolveTo(BacterialForm.Star, Transitions));
        Assert.Equal(MorphologySettings.FormCost, stalk.MutationCostTo(pair));
        var star = pair.ChangeForm(BacterialForm.Star);
        Assert.Equal(90, star.ArmLength);
        Assert.Equal(75, star.ArmWidth);
        Assert.Equal(9, star.MutationCostTo(star with { ArmCount = 8 }));
        Assert.True(star.CanEvolveTo(BacterialForm.Dendritic, Transitions));
        Assert.True(sphere.ChangeForm(BacterialForm.Rod).CanEvolveTo(BacterialForm.YFork, Transitions));
        var fork = sphere.ChangeForm(BacterialForm.YFork);
        Assert.True(fork.CanEvolveTo(BacterialForm.TFork, Transitions));
        Assert.True(fork.CanEvolveTo(BacterialForm.Dendritic, Transitions));
        Assert.Equal(3, fork.MutationCostTo(fork with { ForkAngle = 120 }));
        Assert.Equal(0, fork.ChangeForm(BacterialForm.TFork).ForkAngle);
        Assert.Equal(sphere, fork.ChangeForm(BacterialForm.Coccus));
    }

    [Fact]
    public void RadialArmsIncreaseInertiaWithoutIntroducingAPreferredAxis()
    {
        var points = new List<Vector2>();
        for (int count = 3; count <= 8; ++count)
        {
            var star = default(MorphologySettings).ChangeForm(BacterialForm.Star) with { ArmCount = count };
            BacterialMorphology.Generate(points, star);
            var response = new BacterialHydrodynamics(points.ToArray(), false);
            Assert.False(response.IsDirectional);
            Assert.True(response.TurnTimeMultiplier > 1);
            Assert.Equal(0, response.BendLimit);
            Assert.True(star.HalfWidth > (star with { ArmLength = 100 }).HalfWidth);
            Assert.True(star.SurfaceArea < (star with { ArmLength = 100 }).SurfaceArea);
        }
    }

    [Fact]
    public void FormTransitionsUseOneReversibleStepAndPreserveAllocation()
    {
        var ancestor = new MorphologySettings(0, 0, 0, 150, OrganicShare: 10, HydrolaseShare: 5);
        foreach (var form in Enum.GetValues<BacterialForm>())
        {
            var current = ancestor.ChangeForm(form);
            foreach (var target in Enum.GetValues<BacterialForm>())
            {
                var next = current.ChangeForm(target);
                Assert.Equal(current.CanEvolveTo(target, Transitions), next.CanEvolveTo(form, Transitions));
                Assert.Equal(ancestor, next.RestoreForm(ancestor));
                Assert.Equal(form == target ? 0 : MorphologySettings.FormCost, current.MutationCostTo(next));
            }
        }

        var disc = ancestor.ChangeForm(BacterialForm.Disc) with { Flattening = 65 };
        Assert.True(ancestor.CanEvolveTo(BacterialForm.Disc, Transitions));
        Assert.False(ancestor.CanEvolveTo(BacterialForm.Triangle, Transitions));
        Assert.True(disc.CanEvolveTo(BacterialForm.Triangle, Transitions));
        Assert.Equal(65, disc.ChangeForm(BacterialForm.Triangle).Flattening);
        Assert.False(disc.ChangeForm(BacterialForm.Triangle).CanEvolveTo(BacterialForm.Square, Transitions));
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

    private static CompoundDefinition Solute(Compound compound)
    {
        return new CompoundDefinition
        {
            ID = compound,
            Uptake = Compounds[compound.ToString().ToLowerInvariant()]!["Uptake"]!.ToObject<NutrientUptake.Kinetics>(),
        };
    }
}
