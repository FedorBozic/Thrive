using System;
using GdUnit4;
using Godot;
using static GdUnit4.Assertions;

[TestSuite]
[RequireGodotRuntime]
public class FlagellarLayoutTests
{
    [TestCase(-65)]
    [TestCase(0)]
    [TestCase(700)]
    public void EveryMotorTouchesTheMembraneAndPointsIntoWater(int volumeChange)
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
                var poses = data.FlagellarLayout(pattern);
                AssertThat(poses.Length).IsEqual(BacterialFlagellarLayout.MotorCount(pattern));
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
                        AssertThat(root.DistanceTo(poses[j].Origin)).OverrideFailureMessage(context).IsGreater(0.01f);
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
        const float tolerance = 0.0005f;
        for (int i = 0; i < faces.Length; i += 3)
        {
            var a = faces[i];
            var b = faces[i + 1];
            var c = faces[i + 2];
            if (point.DistanceSquaredTo(a) < tolerance * tolerance)
                return true;

            var bounds = new Aabb(a, Vector3.Zero).Expand(b).Expand(c).Grow(tolerance);
            if (!bounds.HasPoint(point))
                continue;

            var weights = Geometry3D.GetTriangleBarycentricCoords(point, a, b, c);
            if (weights.X < -tolerance || weights.Y < -tolerance || weights.Z < -tolerance)
                continue;

            var projected = a * weights.X + b * weights.Y + c * weights.Z;
            if (point.DistanceSquaredTo(projected) < tolerance * tolerance)
                return true;
        }

        return false;
    }
}
