using System;
using Godot;

/// <summary>
///   Cell-local motor response, independent of the render mesh. The axial and transverse
///   coefficients describe coordinated bundles. Opposing steering forces cancel in translation.
/// </summary>
public readonly record struct FlagellarDrive(Vector3 Axis, float Forward, float Reverse, float Side,
    float Steering, float RunCost, float TurnCost)
{
    public Vector3 FastestDirection => Side > Math.Max(Forward, Reverse) ? Axis.Cross(Vector3.Up) :
        Forward >= Reverse ? Axis : -Axis;

    public static FlagellarDrive From(IReadOnlyPositionedOrganelle organelle)
    {
        var upgrade = organelle.Upgrades?.CustomUpgradeData as FlagellumUpgrades;
        return Create(organelle.Definition.Components.Movement!, organelle.BacterialGeometry?.Shape ?? default,
            upgrade?.Distribution ?? default, upgrade?.LengthFraction ?? 0);
    }

    public static FlagellarDrive Create(MovementComponentFactory motor, MorphologySettings shape,
        FlagellarDistribution distribution, float length)
    {
        var arrangement = distribution.Arrangement;
        var profile = motor.Propulsion[arrangement];
        float count = distribution.Abundance / (float)FlagellarDistribution.Range(arrangement).Default;
        float spread = (distribution.Spread - distribution.DefaultSpread) * 0.01f;

        // Additional motors share the available flow. A wider fan trades axial thrust for leverage.
        // Inclined shafts still cost full ATP, but only their planar projection drives swimming.
        float projected = MathF.Sqrt(count) * MathF.Cos(float.DegreesToRadians(distribution.Inclination));
        float force = (Constants.FLAGELLA_BASE_FORCE + length * Constants.FLAGELLA_MAX_UPGRADE_FORCE) *
            motor.Momentum * projected;
        float atp = (Constants.FLAGELLA_ENERGY_COST + length * Constants.FLAGELLA_MAX_UPGRADE_ATP_USAGE) * count;
        float axial = force * (1 - 0.32f * spread);
        float transverse = force * (1 + 0.28f * spread);

        // Use a symmetric couple at the effective motor row separation. Body inertia and drag
        // are already applied by the cell turn controller. Keep this independent of camera visibility.
        float arm = shape.Scale * (1 + 0.65f * spread);
        float torque = profile.Steering * arm * force / (Constants.FLAGELLA_BASE_FORCE * motor.Momentum);
        return new FlagellarDrive(-FlagellarDistribution.PoleAxis(shape), axial * profile.Forward,
            axial * profile.Reverse, transverse * profile.Side, torque, atp * profile.RunCost, atp * profile.TurnCost);
    }

    /// <summary>
    ///   Input is a unit disc and signed yaw demand in [-1,1]. Ignore unsupported directions
    ///   when pricing a run. A stationary cell can use its motors to turn without buying a run.
    /// </summary>
    public (Vector3 Force, float Torque, float ATP) Evaluate(Vector3 input, float turn)
    {
        float axial = Axis.Dot(input);
        var side = Axis.Cross(Vector3.Up);
        float lateral = Side > 0 ? side.Dot(input) : 0;
        if (axial < 0 && Reverse == 0)
            axial = 0;

        var force = Axis * (axial * (axial >= 0 ? Forward : Reverse)) + side * (lateral * Side);
        float load = MathF.Sqrt(axial * axial + lateral * lateral);
        return (force, Steering * turn, RunCost * load + TurnCost * Math.Abs(turn));
    }
}

/// <summary>
///   Performance at the arrangement's default abundance. Force and ATP are relative to a single
///   posterior motor. Steering is tangential thrust at an effective lever of one cell radius.
/// </summary>
public sealed class FlagellarPropulsion
{
    public float Forward;
    public float Reverse;
    public float Side;
    public float Steering;
    public float RunCost;
    public float TurnCost;

    public bool IsValid()
    {
        return Forward > 0 && Reverse >= 0 && Side >= 0 && Steering > 0 && RunCost > 0 && TurnCost > 0 &&
            float.IsFinite(Forward + Reverse + Side + Steering + RunCost + TurnCost);
    }
}
