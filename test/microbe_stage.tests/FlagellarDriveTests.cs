using System;
using System.Linq;
using GdUnit4;
using Godot;
using static GdUnit4.Assertions;

[TestSuite]
[RequireGodotRuntime]
public class FlagellarDriveTests
{
    [TestCase(-65)]
    [TestCase(0)]
    [TestCase(700)]
    public void MotorSitesAndFilamentsShareOneOccupancyBudget(int volumeChange)
    {
        var shape = new MorphologySettings { VolumeChange = volumeChange };
        var geometry = new BacterialGeometry(shape);
        var definition = SimulationParameters.Instance.GetOrganelleType("flagellum");
        var upgrades = new OrganelleUpgrades();
        var system = new OrganelleTemplate(definition, default, 0)
        {
            BacterialGeometry = geometry,
            ModifiableUpgrades = upgrades,
        };

        foreach (var pattern in Enum.GetValues<FlagellarArrangement>())
        {
            var (minimum, maximum, step, _) = FlagellarDistribution.Range(pattern);
            for (int count = minimum; count <= maximum; count += step)
            {
                var layout = new FlagellarDistribution(pattern, count, 75, -25);
                foreach (float length in new[] { -1.0f, 0.0f, 0.9f, 3.0f })
                {
                    upgrades.CustomUpgradeData = new FlagellumUpgrades(length, layout);
                    var budget = BacterialPhysiology.Calculate([system], shape);
                    float membrane = 0.06f + 0.02f * count;
                    float protein = 0.02f + count * (0.01f + 0.02f * (1 + length / 2));
                    AssertThat(budget.CytoplasmLoad).IsEqualApprox(0.08f / geometry.Volume, 0.000001f);
                    AssertThat(budget.MembraneLoad).IsEqualApprox(membrane / geometry.Area, 0.000001f);
                    AssertThat(budget.ProteinLoad).IsEqualApprox(protein / geometry.Volume, 0.000001f);
                    AssertThat(BacterialExpression.Maintenance(system)).IsEqualApprox(protein, 0.000001f);
                    AssertThat(BacterialExpression.Construction(system)).IsEqual(1.0f);
                }
            }
        }
    }

    [TestCase]
    public void DirectionAndSteeringAreIndependent()
    {
        var motor = SimulationParameters.Instance.GetOrganelleType("flagellum").Components.Movement!;
        var single = FlagellarDrive.Create(motor, default, default, 0);
        AssertThat(single.Evaluate(Vector3.Back, 0).ATP).IsEqual(0.0f);
        AssertThat(single.Evaluate(Vector3.Right, 0).Force == Vector3.Zero).IsTrue();
        AssertThat(single.Evaluate(Vector3.Forward, 0).ATP).IsEqual(Constants.FLAGELLA_ENERGY_COST);
        var opposed = FlagellarDrive.Create(motor, default,
            new FlagellarDistribution(FlagellarArrangement.Amphitrichous), 0);
        AssertThat(opposed.Evaluate(Vector3.Forward, 0).Force == -opposed.Evaluate(Vector3.Back, 0).Force).IsTrue();
        var rows = FlagellarDrive.Create(motor, default, new FlagellarDistribution(FlagellarArrangement.Lateral), 0);
        AssertThat(rows.Side).IsGreater(rows.Forward);

        foreach (var arrangement in Enum.GetValues<FlagellarArrangement>())
        {
            var drive = FlagellarDrive.Create(motor, default, new FlagellarDistribution(arrangement), 0);
            var left = drive.Evaluate(Vector3.Zero, 1);
            var right = drive.Evaluate(Vector3.Zero, -1);
            AssertThat(left.Torque).IsGreater(0.0f);
            AssertThat(left.Torque).IsEqual(-right.Torque);
            AssertThat(left.Force == Vector3.Zero).IsTrue();
            AssertThat(left.ATP).IsEqual(right.ATP);
            AssertThat(left.ATP).IsGreater(0.0f);
            AssertThat(drive.Evaluate(Vector3.Zero, 0).ATP).IsEqual(0.0f);
            var run = drive.Evaluate(Vector3.Forward, 0);
            AssertThat(run.Torque).IsEqual(0.0f);
            AssertThat(drive.Evaluate(Vector3.Forward * 0.5f, 0).ATP).IsEqual(run.ATP * 0.5f);
        }
    }

    [TestCase]
    public void ControlsTradeEfficiencyForThrustAndSteering()
    {
        var motor = SimulationParameters.Instance.GetOrganelleType("flagellum").Components.Movement!;
        const FlagellarArrangement Tuft = FlagellarArrangement.Lophotrichous;
        var tight = FlagellarDrive.Create(motor, default, new FlagellarDistribution(Tuft, 3, 0), 0);
        var open = FlagellarDrive.Create(motor, default, new FlagellarDistribution(Tuft, 3, 100), 0);
        var dense = FlagellarDrive.Create(motor, default, new FlagellarDistribution(Tuft, 6, 0), 0);
        var tilt = FlagellarDrive.Create(motor, default, new FlagellarDistribution(Tuft, 3, 0, 45), 0);
        AssertThat(tight.Forward).IsGreater(open.Forward);
        AssertThat(tight.Steering).IsLess(open.Steering);
        AssertThat(dense.RunCost).IsEqual(2 * tight.RunCost);
        AssertThat(dense.Forward).IsGreater(tight.Forward);
        AssertThat(dense.Forward).IsLess(2 * tight.Forward);
        AssertThat(tilt.Forward).IsLess(tight.Forward);
        AssertThat(tilt.RunCost).IsEqual(tight.RunCost);
    }

    [TestCase]
    public void ATPShortfallScalesBothOutputsAndChargesOnce()
    {
        var definition = SimulationParameters.Instance.GetOrganelleType("flagellum");
        var organelle = new PlacedOrganelle(definition, default, 0, new OrganelleUpgrades
        {
            CustomUpgradeData = new FlagellumUpgrades(0.5f, FlagellarArrangement.Equatorial),
        }, new BacterialGeometry(default));

        var motor = organelle.Components.OfType<MovementComponent>().Single();
        var bag = new CompoundBag(100);
        var demand = FlagellarDrive.From(organelle).Evaluate(Vector3.Forward, -1);
        bag.TopUpCompound(Compound.ATP, demand.ATP / 4);
        var partial = motor.UseBacterialMotors(Vector3.Forward, -1, bag, 1, 2, 0.25f);
        AssertThat(partial.Force == demand.Force / 2).IsTrue();
        AssertThat(partial.Torque).IsEqual(demand.Torque / 2);
        AssertThat(bag.GetCompoundAmount(Compound.ATP)).IsEqual(0.0f);
        var stalled = motor.UseBacterialMotors(Vector3.Forward, -1, bag, 1, 1, 1);
        AssertThat(stalled.Force == Vector3.Zero).IsTrue();
        AssertThat(stalled.Torque).IsEqual(0.0f);
    }
}
