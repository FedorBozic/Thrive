using System;
using GdUnit4;
using Godot;
using static GdUnit4.Assertions;

[TestSuite]
[RequireGodotRuntime]
public class FlagellarLayoutTests
{
    [TestCase(-65, 0, -45)]
    [TestCase(0, 50, 0)]
    [TestCase(700, 100, 45)]
    public void InjectorDistributionsFitTheMeshWithBothOtherSystems(int volume, int spread, int rotation)
    {
        var membrane = SimulationParameters.Instance.GetMembrane("single");
        var motors = new FlagellarDistribution(FlagellarArrangement.Amphilophotrichous, 6);
        var pili = new PilusUpgrades(PilusArrangement.Peritrichous, 6);
        foreach (var form in Enum.GetValues<BacterialForm>())
        {
            var data = MembraneComputationHelpers.GetOrComputeMembraneShape([], membrane, true, Body(form, volume));
            var fixedMotors = data.FlagellarLayout(motors).ToArray();
            var fixedPili = data.PilusLayout(pili, motors).ToArray();
            var faces = data.GeneratedMesh.GetFaces();
            using var arrays = data.GeneratedMesh.SurfaceGetArrays(data.SurfaceIndex);
            var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
            var indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            using var hull = new TriangleMesh();
            hull.CreateFromFaces(faces);
            foreach (var pattern in Enum.GetValues<InjectorArrangement>())
            {
                int count = InjectorUpgrades.Range(pattern).Maximum;
                var settings = new InjectorUpgrades(pattern, count, spread, rotation);
                var sites = data.InjectorSites(settings, motors, pili);
                AssertThat(sites.Length).IsEqual(count);
                AssertThat(sites.SequenceEqual(data.InjectorSites(settings, motors, pili))).IsTrue();
                for (int i = 0; i < sites.Length; ++i)
                {
                    var root = sites[i].Origin;
                    var inward = sites[i].Basis.Z;
                    var context = $"{form} {pattern} {i} at {volume}%";
                    var normal = SurfaceNormal(root, faces, indices, normals);
                    AssertThat(normal.Dot(-inward.Normalized()))
                        .OverrideFailureMessage($"Tilted or detached {context}").IsGreater(0.999f);
                    using var inside = hull.IntersectSegment(root + 0.01f * inward, root + inward);
                    using var outside = hull.IntersectSegment(root - 0.01f * inward, root - 0.6f * inward);
                    AssertThat(inside.Count).OverrideFailureMessage($"Exposed sheath {context}").IsEqual(0);
                    AssertThat(outside.Count).OverrideFailureMessage($"Blocked spike {context}").IsEqual(0);
                    foreach (var motor in fixedMotors)
                        AssertThat(root.DistanceTo(motor.Origin)).OverrideFailureMessage(context).IsGreater(0.12f);
                    foreach (var fibre in fixedPili)
                        AssertThat(root.DistanceTo(fibre.Origin)).OverrideFailureMessage(context).IsGreater(0.12f);
                    for (int j = 0; j < i; ++j)
                        AssertThat(root.DistanceTo(sites[j].Origin)).OverrideFailureMessage(context).IsGreater(0.06f);
                }
            }

            AssertThat(data.FlagellarLayout(motors).SequenceEqual(fixedMotors)).IsTrue();
            AssertThat(data.PilusLayout(pili, motors).Span.SequenceEqual(fixedPili)).IsTrue();
        }
    }

    [TestCase(-65)]
    [TestCase(0)]
    [TestCase(700)]
    public void InjectorPointsForwardAndFitsInsideTheLocalMembrane(int volumeChange)
    {
        var membrane = SimulationParameters.Instance.GetMembrane("single");
        foreach (var form in Enum.GetValues<BacterialForm>())
        {
            var data = MembraneComputationHelpers.GetOrComputeMembraneShape([], membrane, true,
                Body(form, volumeChange));
            var faces = data.GeneratedMesh.GetFaces();
            using var hull = new TriangleMesh();
            hull.CreateFromFaces(faces);
            foreach (var pose in data.InjectorSites(InjectorUpgrades.Default))
            {
                var root = pose.Origin;
                var inward = pose.Basis.Z;
                var context = $"{form} at {volumeChange}%, port {root}";
                AssertThat(OnSurface(root, faces)).OverrideFailureMessage($"Detached {context}").IsTrue();

                // A fork or twisted band can have no flat, forward-facing surface at its leading edge.
                // Keep the front port in the forward sector while following that local surface.
                float alignment = inward.Normalized().Dot(Vector3.Back);
                AssertThat(alignment).OverrideFailureMessage(context).IsGreater(0.70f);
                if (form is BacterialForm.Coccus or BacterialForm.Rod or BacterialForm.Disc)
                    AssertThat(alignment).OverrideFailureMessage(context).IsEqualApprox(1.0f, 0.0001f);
                using var inside = hull.IntersectSegment(root + 0.01f * inward, root + inward);
                using var outside = hull.IntersectSegment(root - 0.01f * inward, root - 0.6f * inward);
                AssertThat(inside.Count).OverrideFailureMessage($"Exposed sheath on {context}").IsEqual(0);
                AssertThat(outside.Count).OverrideFailureMessage($"Blocked spike on {context}").IsEqual(0);
            }
        }
    }

    [TestCase]
    public void PilusDistributionUsesOneInheritedSystemAndCountsBothPoles()
    {
        var cell = SimulationCacheTestFixtures.CreateMicrobe(1, "pili", "single", "cytoplasm", "pilus");
        var first = cell.Organelles[1];
        var settings = new PilusUpgrades(PilusArrangement.Bipolar, 11, 110, -90);
        first.ModifiableUpgrades = new OrganelleUpgrades { CustomUpgradeData = settings };
        var duplicate = new OrganelleTemplate(first.Definition, new Hex(-1, 0), 0);
        AssertThat(BacterialSystemLayout.FindSpace(cell.Organelles, duplicate)).IsFalse();
        cell.Organelles.Add(duplicate);
        cell.OnEdited();
        AssertThat(cell.Organelles.Count).IsEqual(2);
        AssertThat(PilusUpgrades.From(cell.Clone(true).Organelles[1].Upgrades) == settings).IsTrue();
        AssertThat(settings.Abundance).IsEqual(10);
        AssertThat(settings.Spread).IsEqual(100);
        AssertThat(settings.Inclination).IsEqual(-45);
        AssertThat(new PilusUpgrades(PilusArrangement.Polar, 1, 75) == PilusUpgrades.Default).IsTrue();
        AssertThat(new PilusUpgrades(PilusArrangement.RearPolar, 1).GetVisualHashCode())
            .IsNotEqual(PilusUpgrades.Default.GetVisualHashCode());
    }

    [TestCase]
    public void PiliCoverBothEndsOfAnElongatedCell()
    {
        var membrane = SimulationParameters.Instance.GetMembrane("single");
        var shape = new MorphologySettings(-85, 0, 0);
        var data = MembraneComputationHelpers.GetOrComputeMembraneShape([], membrane, true, shape);
        var front = data.PilusLayout(PilusUpgrades.Default).Span;
        var rear = data.PilusLayout(new PilusUpgrades(PilusArrangement.RearPolar, 1)).Span;
        AssertThat(front.Length).IsEqual(1);
        AssertThat(front[0].Origin.X).IsLess(-shape.HalfLength * 0.9f);
        AssertThat(rear[0].Origin.X).IsGreater(shape.HalfLength * 0.9f);
        var paired = data.PilusLayout(new PilusUpgrades(PilusArrangement.Bipolar, 8)).Span;
        int right = 0;
        foreach (var pose in paired)
        {
            if (pose.Origin.X > 0)
                ++right;
        }

        AssertThat(right).IsEqual(4);
        var dispersed = data.PilusLayout(new PilusUpgrades(PilusArrangement.Peritrichous, 10)).Span;
        var bounds = new Aabb(dispersed[0].Origin, Vector3.Zero);
        foreach (var pose in dispersed)
            bounds = bounds.Expand(pose.Origin);

        AssertThat(bounds.Size.X).IsGreater(shape.HalfLength * 1.5f);
        AssertThat(bounds.Position.Y).IsLess(0.0f);
        AssertThat(bounds.End.Y).IsGreater(0.0f);
    }

    [TestCase(0, 0)]
    [TestCase(-65, -45)]
    [TestCase(700, 45)]
    public void PilusSitesStayOnTheSurfaceAcrossForms(int volumeChange, int tilt)
    {
        var membrane = SimulationParameters.Instance.GetMembrane("single");
        foreach (var form in Enum.GetValues<BacterialForm>())
        {
            var shape = Body(form, volumeChange);
            var data = MembraneComputationHelpers.GetOrComputeMembraneShape([], membrane, true, shape);
            var faces = data.GeneratedMesh.GetFaces();
            using var hull = new TriangleMesh();
            hull.CreateFromFaces(faces);
            foreach (var pattern in Enum.GetValues<PilusArrangement>())
            {
                var settings = new PilusUpgrades(pattern, PilusUpgrades.Range(pattern).Maximum,
                    volumeChange < 0 ? 0 : 100, tilt);
                var poses = data.PilusLayout(settings).Span;
                AssertThat(poses.Length).IsEqual(settings.Abundance);
                for (int i = 0; i < poses.Length; ++i)
                {
                    var root = poses[i].Origin;
                    var axis = -poses[i].Basis.Z.Normalized();
                    var context = $"{form} {volumeChange} {pattern} pilus {i}";
                    AssertThat(OnSurface(root, faces)).OverrideFailureMessage($"Detached {context}").IsTrue();
                    using var hit = hull.IntersectSegment(root + axis * 0.018f,
                        root + axis * BacterialPilus.EditorReach);
                    AssertThat(hit.Count).OverrideFailureMessage($"Blocked {context}").IsEqual(0);
                    for (int j = 0; j < i; ++j)
                    {
                        AssertThat(root.DistanceTo(poses[j].Origin)).OverrideFailureMessage($"Overlapping {context}")
                            .IsGreater(0.01f);
                    }
                }
            }
        }
    }

    [TestCase(PilusArrangement.Polar, FlagellarArrangement.Amphitrichous)]
    [TestCase(PilusArrangement.RearPolar, FlagellarArrangement.Lophotrichous)]
    [TestCase(PilusArrangement.Bipolar, FlagellarArrangement.Amphilophotrichous)]
    [TestCase(PilusArrangement.Lateral, FlagellarArrangement.Lateral)]
    [TestCase(PilusArrangement.Peritrichous, FlagellarArrangement.Peritrichous)]
    [TestCase(PilusArrangement.Equatorial, FlagellarArrangement.Equatorial)]
    public void MatchedArrangementsLeaveRoomForRotatingFlagella(PilusArrangement pili, FlagellarArrangement motors)
    {
        var membrane = SimulationParameters.Instance.GetMembrane("single");
        var fibres = new PilusUpgrades(pili, PilusUpgrades.Range(pili).Maximum);
        var distribution = new FlagellarDistribution(motors, FlagellarDistribution.Range(motors).Maximum);
        foreach (var form in Enum.GetValues<BacterialForm>())
        {
            var data = MembraneComputationHelpers.GetOrComputeMembraneShape([], membrane, true, Body(form, 0));
            var alone = data.PilusLayout(fibres).ToArray();
            var fixedMotors = data.FlagellarLayout(distribution).ToArray();
            var combined = data.PilusLayout(fibres, distribution).Span;
            AssertThat(combined.Length).IsEqual(fibres.Abundance);
            AssertThat(data.FlagellarLayout(distribution).SequenceEqual(fixedMotors)).IsTrue();
            AssertThat(data.PilusLayout(fibres).Span.SequenceEqual(alone)).IsTrue();

            foreach (var pose in combined)
            {
                // Probe the shaft from collar to pad against the hook and the widening coil sweep.
                float gap = float.PositiveInfinity;
                var step = -pose.Basis.Z.Normalized() * (BacterialPilus.EditorReach / 16);
                foreach (var motor in fixedMotors)
                {
                    var axis = -motor.Basis.Z.Normalized();
                    for (int sample = 0; sample <= 16; ++sample)
                    {
                        var point = pose.Origin + sample * step;
                        float distance = Math.Clamp((point - motor.Origin).Dot(axis), 0,
                            BacterialFlagellum.MaximumReach);
                        float radial = point.DistanceTo(motor.Origin + axis * distance);
                        float width = 0.30f + 0.36f * Math.Clamp((distance - 0.45f) / 0.52f, 0, 1);
                        gap = Math.Min(gap, radial - width);
                    }
                }

                AssertThat(gap).OverrideFailureMessage($"{form} {pili} at {pose.Origin}").IsGreater(0.0f);
            }
        }
    }

    [TestCase]
    public void AbundanceRespectsPairsAndTheDefaultPreservesTheOriginalMotor()
    {
        AssertThat(default(FlagellarDistribution).Abundance).IsEqual(1);
        AssertThat(new FlagellarDistribution(FlagellarArrangement.Amphitrichous, 10).Abundance).IsEqual(2);
        AssertThat(new FlagellarDistribution(FlagellarArrangement.Lateral, 9).Abundance).IsEqual(8);
        AssertThat(new FlagellarDistribution(FlagellarArrangement.Amphilophotrichous, 13).Abundance).IsEqual(12);
        AssertThat(new FlagellarDistribution(FlagellarArrangement.Equatorial).Spread).IsEqual(100);
        var distribution = new FlagellarDistribution(FlagellarArrangement.Peritrichous, 7, 102, -55);
        AssertThat(distribution.Abundance).IsEqual(7);
        AssertThat(distribution.Spread).IsEqual(100);
        AssertThat(distribution.Inclination).IsEqual(-45);
    }

    [TestCase(-65, 50, 0)]
    [TestCase(0, 50, 0)]
    [TestCase(700, 50, 0)]
    [TestCase(-65, 0, -45)]
    [TestCase(-65, 0, 45)]
    [TestCase(-65, 100, -45)]
    [TestCase(-65, 100, 45)]
    [TestCase(0, 0, -45)]
    [TestCase(0, 0, 45)]
    [TestCase(0, 100, -45)]
    [TestCase(0, 100, 45)]
    [TestCase(700, 0, -45)]
    [TestCase(700, 0, 45)]
    [TestCase(700, 100, -45)]
    [TestCase(700, 100, 45)]
    public void EveryMotorTouchesTheMembraneAndPointsIntoWater(int volumeChange, int spread, int inclination)
    {
        var membrane = SimulationParameters.Instance.GetMembrane("single");
        foreach (var form in Enum.GetValues<BacterialForm>())
        {
            var shape = Body(form, volumeChange);
            var data = MembraneComputationHelpers.GetOrComputeMembraneShape([], membrane, true, shape);
            var faces = data.GeneratedMesh.GetFaces();
            using var hull = new TriangleMesh();
            hull.CreateFromFaces(faces);

            foreach (var pattern in Enum.GetValues<FlagellarArrangement>())
            {
                var range = FlagellarDistribution.Range(pattern);
                var count = inclination == 0 ? range.Default : range.Maximum;
                var settings = inclination == 0 ? new FlagellarDistribution(pattern) :
                    new FlagellarDistribution(pattern, count, spread, inclination);
                var poses = data.FlagellarLayout(settings);
                AssertThat(poses.Length).IsEqual(count);
                for (int i = 0; i < poses.Length; ++i)
                {
                    var pose = poses[i];
                    var root = pose.Origin;
                    var axis = -pose.Basis.Z.Normalized();
                    var context = $"{form} {volumeChange} {pattern} motor {i}";
                    AssertThat(pose.IsFinite() && axis.IsNormalized()).OverrideFailureMessage(context).IsTrue();
                    AssertThat(OnSurface(root, faces)).OverrideFailureMessage($"Detached {context}").IsTrue();
                    using var hit = hull.IntersectSegment(root + axis * 0.018f, root + axis * 9.6f);
                    AssertThat(hit.Count).OverrideFailureMessage($"Blocked {context}").IsEqual(0);

                    for (int j = 0; j < i; ++j)
                    {
                        AssertThat(root.DistanceTo(poses[j].Origin)).OverrideFailureMessage(
                            $"Overlapping {context} and {j} at {root}").IsGreater(0.01f);
                    }
                }
            }
        }
    }

    private static MorphologySettings Body(BacterialForm form, int volumeChange)
    {
        var shape = default(MorphologySettings).ChangeForm(form) with { VolumeChange = volumeChange };
        if (volumeChange == 0)
            return shape;

        bool small = volumeChange < 0;
        return shape with
        {
            ArmWidth = small ? 20 : 100,
            ArmCount = small ? 8 : 3,
            ArmLength = small ? 100 : 20,
            WaveAmplitude = small ? 100 : 20,
            QuarterTurns = small ? 8 : 4,
            CoilSpacing = small ? 20 : 55,
            LeftHanded = small,
            RingRadius = small ? 60 : 100,
            BandThickness = small ? 20 : 100,
            FilamentLength = small ? 100 : 20,
            SweepDegrees = small ? 300 : 150,
        };
    }

    // A short ray can miss a shared edge on the equator. Test the actual rendered triangles instead.
    private static bool OnSurface(Vector3 point, Vector3[] faces)
    {
        return FindFace(point, faces, out _) >= 0;
    }

    private static Vector3 SurfaceNormal(Vector3 point, Vector3[] faces, int[] indices, Vector3[] normals)
    {
        int index = FindFace(point, faces, out var weights);
        if (index < 0)
            return Vector3.Zero;

        return (normals[indices[index]] * weights.X + normals[indices[index + 1]] * weights.Y +
            normals[indices[index + 2]] * weights.Z).Normalized();
    }

    private static int FindFace(Vector3 point, Vector3[] faces, out Vector3 weights)
    {
        const float tolerance = 0.0005f;
        weights = Vector3.Zero;
        for (int i = 0; i < faces.Length; i += 3)
        {
            var a = faces[i];
            var b = faces[i + 1];
            var c = faces[i + 2];
            if (point.DistanceSquaredTo(a) < tolerance * tolerance)
            {
                weights = Vector3.Right;
                return i;
            }

            var bounds = new Aabb(a, Vector3.Zero).Expand(b).Expand(c).Grow(tolerance);
            if (!bounds.HasPoint(point))
                continue;

            weights = Geometry3D.GetTriangleBarycentricCoords(point, a, b, c);
            if (weights.X < -tolerance || weights.Y < -tolerance || weights.Z < -tolerance)
                continue;

            var projected = a * weights.X + b * weights.Y + c * weights.Z;
            if (point.DistanceSquaredTo(projected) < tolerance * tolerance)
                return i;
        }

        return -1;
    }
}
