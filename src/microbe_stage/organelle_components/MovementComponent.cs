using System;
using System.Collections.Generic;
using Arch.Core;
using Arch.Core.Extensions;
using Components;
using Godot;
using SharedBase.Archive;
using ThriveScriptsShared;

/// <summary>
///   The inherited bacterial pattern. Values are persisted in saves.
/// </summary>
public enum FlagellarArrangement : byte
{
    Monotrichous,
    Lophotrichous,
    Amphitrichous,
    Amphilophotrichous,
    Lateral,
    Peritrichous,
    Equatorial,
}

/// <summary>
///   Flagellum for making cells move faster. TODO: rename this to FlagellumComponent (this is named like this due to
///   only it being initially being named like this)
/// </summary>
public class MovementComponent : IOrganelleComponent
{
    private readonly float momentum;

    private PlacedOrganelle parentOrganelle = null!;

    private float animationSpeed = 0.25f;
    private bool animationDirty = true;

    private float flagellumLength;
    private FlagellarDrive drive;
    private BacterialGeometry? driveGeometry;

    private bool lastUsed;

    public MovementComponent(float momentum)
    {
        this.momentum = momentum;
    }

    public bool UsesSyncProcess => animationDirty;

    public void OnAttachToCell(PlacedOrganelle organelle)
    {
        var configuration = organelle.Upgrades?.CustomUpgradeData;

        if (configuration == null)
        {
            flagellumLength = 0;
        }
        else
        {
            if (configuration is FlagellumUpgrades flagellumUpgrades)
                flagellumLength = flagellumUpgrades.LengthFraction;
        }

        // No longer can check for animation here as the organelle graphics are created later than this is attached to
        // a cell
        // Also, the force direction is not cached here as the organelle position can still change after this (for
        // example, duplicated organelles are first created at the origin and only then moved to a free position)
        parentOrganelle = organelle;
        driveGeometry = null;
        drive = default;
    }

    public void UpdateAsync(ref OrganelleContainer organelleContainer, ref SpecializationFactor specializationFactor,
        in Entity microbeEntity, IWorldSimulation worldSimulation, float energyCostMultiplier, float delta)
    {
        // Stop animating when being engulfed
        if (microbeEntity.Get<Engulfable>().PhagocytosisStep != PhagocytosisPhase.None)
        {
            SetSpeedFactor(0);
            return;
        }

        // Slow down animation when not used for movement
        if (!lastUsed)
        {
            SetSpeedFactor(0.25f);
        }

        lastUsed = false;
    }

    public void UpdateSync(in Entity microbeEntity, float delta)
    {
        // Skip applying speed if this happens before the organelle graphics are loaded
        if (parentOrganelle.OrganelleAnimation != null)
        {
            parentOrganelle.OrganelleAnimation.SpeedScale = animationSpeed;
            animationDirty = false;
        }
    }

    public (Vector3 Force, float Torque) UseBacterialMotors(Vector3 input, float turn, CompoundBag compounds,
        float specialization, float energyCostMultiplier, float delta)
    {
        if (drive.Axis == Vector3.Zero || driveGeometry != parentOrganelle.BacterialGeometry)
        {
            driveGeometry = parentOrganelle.BacterialGeometry;
            drive = FlagellarDrive.From(parentOrganelle);
        }

        var (force, torque, atp) = drive.Evaluate(input, turn);
        if (atp <= MathUtils.EPSILON)
        {
            SetSpeedFactor(0.25f);
            return default;
        }

        // Pay once for the complete system. Both parts of a manoeuvre stall together.
        var power = PowerMotors(atp * delta * energyCostMultiplier, compounds) * specialization;
        return (force * power, torque * power);
    }

    /// <summary>
    ///   The final calculated force is multiplied by elapsed before applying. So we don't have to do that.
    ///   But we need to take the right amount of atp.
    /// </summary>
    /// <remarks>
    ///   <para>
    ///     The movementDirection is the player or AI input. It is in non-rotated cell oriented coordinates
    ///   </para>
    /// </remarks>
    public float UseForMovement(Vector3 wantedMovementDirection, CompoundBag compounds,
        Quaternion extraColonyRotation, float totalSpecializationBonus, float energyCostMultiplier,
        float elapsed)
    {
        var force = CalculateForce(parentOrganelle.Position, parentOrganelle.Orientation, momentum);

        // Real force the flagella applied to the colony (considering rotation)
        var realForce = extraColonyRotation * force;

        // TODO: does the direction need to be rotated for the colony member offset here to make sense?
        var forceMagnitude = realForce.Dot(extraColonyRotation * wantedMovementDirection);

        if (forceMagnitude <= 0 || wantedMovementDirection.LengthSquared() < MathUtils.EPSILON ||
            realForce.LengthSquared() < MathUtils.EPSILON)
        {
            SetSpeedFactor(0.25f);
            return 0;
        }

        var requiredEnergy = (Constants.FLAGELLA_ENERGY_COST + Constants.FLAGELLA_MAX_UPGRADE_ATP_USAGE
            * flagellumLength) * elapsed * energyCostMultiplier;
        forceMagnitude *= PowerMotors(requiredEnergy, compounds);
        var baseForce = Constants.FLAGELLA_BASE_FORCE + Constants.FLAGELLA_MAX_UPGRADE_FORCE * flagellumLength;
        return baseForce * Constants.EUKARYOTIC_MOVEMENT_FORCE_MULTIPLIER * forceMagnitude * totalSpecializationBonus;
    }

    /// <summary>
    ///   Calculate the momentum of the movement organelle based on angle towards middle of cell.
    ///   If the flagella is placed in the microbe's center, the editor rotation of it determines the direction.
    /// </summary>
    private static Vector3 CalculateForce(Hex pos, int orientation, float momentum)
    {
        return CellPropertiesHelpers.CalculateExternalOrganelleDirectionToMiddle(pos, orientation).Normalized() *
            momentum;
    }

    private void SetSpeedFactor(float speed)
    {
        // We use exact values set in the code
        // ReSharper disable once CompareOfFloatsByEqualityOperator
        if (animationSpeed == speed)
            return;

        animationSpeed = speed;
        animationDirty = true;
    }

    private float PowerMotors(float requiredEnergy, CompoundBag compounds)
    {
        lastUsed = true;
        float fraction = requiredEnergy > 0 ?
            compounds.TakeCompound(Compound.ATP, requiredEnergy, "MOVEMENT", true) / requiredEnergy : 1;
        SetSpeedFactor(float.Lerp(0.25f, 2.3f, fraction));
        return fraction;
    }
}

public class MovementComponentFactory : IOrganelleComponentFactory
{
    public float Momentum;
    public Dictionary<FlagellarArrangement, FlagellarPropulsion> Propulsion = new();

    public IOrganelleComponent Create()
    {
        return new MovementComponent(Momentum);
    }

    public void Check(string name)
    {
        if (Momentum <= 0.0f)
        {
            throw new InvalidRegistryDataException(name, GetType().Name,
                "Momentum needs to be > 0.0f");
        }

        foreach (var pattern in Enum.GetValues<FlagellarArrangement>())
        {
            if (!Propulsion.TryGetValue(pattern, out var profile) || !profile.IsValid())
                throw new InvalidRegistryDataException(name, GetType().Name, $"Invalid propulsion for {pattern}");
        }
    }
}

public class FlagellumUpgrades : IComponentSpecificUpgrades
{
    public const ushort SERIALIZATION_VERSION = 3;

    public float LengthFraction;

    public FlagellumUpgrades(float lengthFraction, FlagellarArrangement arrangement = default)
        : this(lengthFraction, new FlagellarDistribution(arrangement))
    {
    }

    public FlagellumUpgrades(float lengthFraction, FlagellarDistribution distribution)
    {
        LengthFraction = lengthFraction;
        Distribution = distribution;
    }

    public FlagellarDistribution Distribution { get; }
    public FlagellarArrangement Arrangement => Distribution.Arrangement;

    public ushort CurrentArchiveVersion => SERIALIZATION_VERSION;

    public ArchiveObjectType ArchiveObjectType => (ArchiveObjectType)ThriveArchiveObjectType.FlagellumUpgrades;

    public bool CanBeReferencedInArchive => false;

    // Keep the existing range, with the same length for an absent upgrade and an explicit zero.
    // The model, protein budget and editor all use this multiple of standard filament length.
    public static float RelativeLength(float upgrade)
    {
        return 1 + Math.Clamp(upgrade, Constants.FLAGELLA_MIN_UPGRADE_LENGHT, Constants.FLAGELLA_MAX_UPGRADE_LENGHT)
            * (Constants.FLAGELLA_MAX_UPGRADE_VISUAL_LENGTH / Constants.FLAGELLA_MIN_UPGRADE_VISUAL_LENGTH);
    }

    public static FlagellumUpgrades ReadFromArchive(ISArchiveReader reader, ushort version, int referenceId)
    {
        if (version is > SERIALIZATION_VERSION or <= 0)
            throw new InvalidArchiveVersionException(version, SERIALIZATION_VERSION);

        var length = reader.ReadFloat();
        var arrangement = version >= 2 ? (FlagellarArrangement)reader.ReadInt8() : default;
        if (!System.Enum.IsDefined(arrangement))
            arrangement = default;

        return version < 3 ? new FlagellumUpgrades(length, arrangement) :
            new FlagellumUpgrades(length, new FlagellarDistribution(arrangement, reader.ReadInt32(),
                reader.ReadInt32(), reader.ReadInt32()));
    }

    public void WriteToArchive(ISArchiveWriter writer)
    {
        writer.Write(LengthFraction);
        writer.Write((byte)Arrangement);
        writer.Write(Distribution.Abundance);
        writer.Write(Distribution.Spread);
        writer.Write(Distribution.Inclination);
    }

    public double CalculateCost(IComponentSpecificUpgrades? previousUpgrades)
    {
        // TODO: calculate cost of this upgrade once custom upgrades can cost MP
        return 0;
    }

    public bool Equals(IComponentSpecificUpgrades? other)
    {
        if (other is not FlagellumUpgrades otherFlagellum)
            return false;

        return otherFlagellum.LengthFraction == LengthFraction && otherFlagellum.Distribution == Distribution;
    }

    public override bool Equals(object? obj)
    {
        return obj is FlagellumUpgrades other && Equals(other);
    }

    public object Clone()
    {
        return new FlagellumUpgrades(LengthFraction, Distribution);
    }

    public override int GetHashCode()
    {
        // Preserve the visual hash of the original presets. Custom controls occupy separate bits.
        int extra = (Distribution.Abundance ^ FlagellarDistribution.Range(Arrangement).Default) << 10 |
            (Distribution.Spread ^ Distribution.DefaultSpread) << 14 | (Distribution.Inclination & 127) << 21;
        return int.RotateRight(LengthFraction.GetHashCode(), 1) ^ (int)Arrangement * 397 ^ extra;
    }

    public ulong GetVisualHashCode()
    {
        return (ulong)GetHashCode();
    }
}
