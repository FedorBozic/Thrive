using System;
using SharedBase.Archive;

/// <summary>
///   Each form is a node in the editor's upgrade tree. Values are persisted in saves.
/// </summary>
public enum BacterialForm : byte
{
    Coccus,
    Rod,
    Pear,
    Disc,
    Triangle,
    Square,
    Horseshoe,
    Wave,
    Spiral,
    SingleStalk,
    TwinStalks,
    YFork,
    TFork,
    Star,
    Dendritic,
    Filament,
    Helix,
    Cube,
    Torus,
    Mobius,
}

/// <summary>
///   Inherited in order of increasing investment. Values are saved with bacterial morphology.
/// </summary>
public enum MembraneComposition : byte
{
    Standard,
    Reinforced,
    HighlyReinforced,
}

/// <summary>
///   Inherited bacterial dimensions. VolumeChange is the percentage change in volume
///   from the ancestral sphere. Elongation selects a longitudinal or transverse rod at fixed volume.
///   Rods use the equivalent straight capsule even when swept along a path. Pears and plates use horizontal sections
///   scaled like an ellipsoid, with an equal-area radius and a separate vertical half-height.
/// </summary>
public readonly record struct MorphologySettings(int Elongation, int Taper, int Curvature, int VolumeChange = 0,
    int GrowthChange = 0, int OrganicShare = 0, int HydrolaseShare = 0,
    BacterialForm Form = BacterialForm.Coccus, int PolarAsymmetry = 0, int Flattening = 0, int Angularity = 0,
    int SweepDegrees = 0, int WaveAmplitude = 0, int QuarterTurns = 0, int CoilSpacing = 0,
    int ArmLength = 0, int ArmWidth = 0, int ArmCount = 0, int ForkAngle = 0,
    int FilamentLength = 0, int Flexibility = 0, int Undulation = 0, bool LeftHanded = false,
    int RingRadius = 0, int BandThickness = 0)
{
    public const int FormCost = 15;
    public const int MinimumShaping = 20;

    // Tuning substrate affinity uses the same constitutive set of transporters.
    public const int NutrientTransportShare = 20;

    // Older archives and callers describe a rod entirely by its dimensions.
    public BacterialForm Form { get; init; } = Form == BacterialForm.Coccus &&
        (Elongation != 0 || Taper != 0 || Curvature != 0) ? BacterialForm.Rod : Form;

    public bool IsPlate => Form is BacterialForm.Disc or BacterialForm.Triangle or BacterialForm.Square;
    public bool HasCorners => Form is BacterialForm.Triangle or BacterialForm.Square or BacterialForm.Cube;
    public bool IsRing => Form is BacterialForm.Torus or BacterialForm.Mobius;
    public bool IsSpeculative => IsRing || Form == BacterialForm.Cube;
    public bool IsCurvedRod => Form is BacterialForm.Horseshoe or BacterialForm.Wave or BacterialForm.Spiral or
        BacterialForm.Helix;
    public bool IsTube => IsCurvedRod || Form == BacterialForm.Filament;
    public bool IsRod => Form == BacterialForm.Rod || IsTube;
    public bool IsBranched => HasBranches(Form);
    public bool HasForkAngle => Form is BacterialForm.YFork or BacterialForm.Dendritic;
    public bool IsConcave => IsCurvedRod || IsBranched || IsRing;

    // Stroke machinery competes with enzymes even at rest. A stiffer body transmits less of the
    // stroke, but still pays for the motors. These factors are relative to base swimming at full input.
    public float Compliance => Math.Clamp(Flexibility, MinimumShaping, 100) * 0.01f;
    public float StrokeStrength => Form == BacterialForm.Filament ? Math.Clamp(Undulation, 0, 100) * 0.01f : 0;
    public float StrokeProteins => 0.2f * StrokeStrength * RelativeVolume;
    public float StrokeCost => 0.75f * StrokeStrength;
    public float StrokeThrust => 0.8f * StrokeStrength * Compliance;

    // Percentage points relative to ancestral expression. Older genomes have zero changes.
    public int GrowthShare => 25 + Math.Clamp(GrowthChange, -15, 15);

    // Negative favours trace uptake, positive favours rapid turnover in concentrated clouds.
    public int AmmoniaBias { get; init; }
    public int PhosphateBias { get; init; }
    public int OtherNutrientBias { get; init; }

    public MembraneComposition Composition { get; init; }

    // Relative permeability and extra ATP/s per ancestral surface area. Independent of wall and fluidity.
    public (double IonPermeability, double ExtraUpkeep) MembraneProperties => Composition switch
    {
        MembraneComposition.Standard => (1.00, 0),
        MembraneComposition.Reinforced => (0.85, 0.050),
        MembraneComposition.HighlyReinforced => (0.70, 0.105),
        _ => throw new InvalidOperationException("Unknown membrane composition"),
    };

    public int MetabolismShare => 100 - GrowthShare - NutrientTransportShare - OrganicShare - HydrolaseShare;
    public float GrowthFactor => MathF.Sqrt(GrowthShare / 25.0f);
    public MorphologySettings Geometry => this with
    {
        GrowthChange = 0,
        AmmoniaBias = 0,
        PhosphateBias = 0,
        OtherNutrientBias = 0,
        Composition = MembraneComposition.Standard,
        OrganicShare = 0,
        HydrolaseShare = 0,
        Flexibility = 0,
        Undulation = 0,
    };

    // Hydrolysis needs a way to import the products. Even at maximum investment 15% remains for metabolism.
    public int HydrolaseLimit => OrganicShare > 0 ? 10 : 0;

    public bool IsRound => Form == BacterialForm.Coccus && Elongation == 0 && Taper == 0 && Curvature == 0;
    public float RelativeVolume => (100 + Math.Clamp(VolumeChange, -65, 700)) / 100.0f;
    public float Scale => MathF.Cbrt(RelativeVolume);
    public float Radius => Constants.MEMBRANE_ROOM_FOR_ORGANELLES * Scale;
    public float AspectRatio => IsTube ? 1 + BacterialTube.For(this).Length * 0.5f :
        1 + Math.Abs((float)Elongation) * (0.02f + Math.Abs((float)Elongation) * 0.0004f);
    public float HalfWidth => IsSpeculative ? Radius * BacterialShell.For(this).WidthScale :
        IsBranched ? Radius * BacterialBranches.For(this).CoreScale :
        IsPlate ? Radius * MathF.Cbrt(Flatness) :
        Radius / MathF.Cbrt(1 + 1.5f * (AspectRatio - 1));
    public float HalfHeight => IsSpeculative ? HalfWidth * BacterialShell.For(this).Height :
        IsPlate ? HalfWidth / Flatness : HalfWidth;
    public float HalfLength => HalfWidth * AspectRatio;
    public float ProjectedArea => HalfWidth * HalfWidth * (
        IsSpeculative ? BacterialShell.For(this).ProjectedArea :
        IsBranched ? BacterialBranches.For(this).ProjectedArea :
        IsTube ? BacterialTube.For(this).ProjectedArea :
        MathF.PI + 4 * (AspectRatio - 1));

    // Use the same target mass for 3D colliders as for a unit-thickness projected sphere.
    // Keep the existing capsule calibration for simple rods.
    public float CollisionDensityFactor => IsTube || IsBranched || IsSpeculative ?
        MathF.PI * Radius * Radius / ProjectedArea :
        IsPlate ? HalfHeight / Radius : 1;

    // Physical dimensions use stage units. The membrane mesh is scaled by its parent node.
    public float Volume => 4 * MathF.PI / 3 * MathF.Pow(Constants.MEMBRANE_ROOM_FOR_ORGANELLES *
        Constants.BACTERIA_CELL_SCALE, 3) * RelativeVolume;

    public float SurfaceArea
    {
        get
        {
            float width = HalfWidth * Constants.BACTERIA_CELL_SCALE;
            if (IsSpeculative)
                return BacterialShell.For(this).SurfaceArea * width * width;

            if (IsBranched)
                return BacterialBranches.For(this).SurfaceArea * width * width;

            if (!IsPlate && Form != BacterialForm.Pear)
            {
                return 4 * MathF.PI * HalfWidth * HalfLength *
                    Constants.BACTERIA_CELL_SCALE * Constants.BACTERIA_CELL_SCALE;
            }

            // Approximate ellipsoid area with the two lateral terms scaled by the actual outline perimeter.
            // The broad faces depend on footprint alone. Thickness cancels the footprint increase in volume.
            const float exponent = 1.6075f;
            float lateral = BacterialMorphology.GetProfile(this).PerimeterRatio / Flatness;
            return 4 * MathF.PI * width * width * MathF.Pow((1 + 2 * MathF.Pow(lateral, exponent)) / 3, 1 / exponent);
        }
    }

    internal int[][]? ConvexParts => IsBranched ? BacterialBranches.For(this).ConvexParts :
        IsCurvedRod && Form != BacterialForm.Helix ? BacterialTube.For(this).ConvexParts : null;

    private float Flatness => 1 + 0.04f * Flattening;

    public static MorphologySettings Read(ISArchiveReader reader, bool hasSize, bool hasAllocation = false,
        bool hasOrganicTransport = false, bool hasHydrolases = false, bool hasForm = false,
        bool hasComposition = false)
    {
        var shape = new MorphologySettings(Math.Clamp(reader.ReadInt32(), -100, 100),
            Math.Clamp(reader.ReadInt32(), 0, 100), Math.Clamp(reader.ReadInt32(), -100, 100),
            hasSize ? Math.Clamp(reader.ReadInt32(), -65, 700) : 0,
            hasAllocation ? Math.Clamp(reader.ReadInt32(), -15, 15) : 0);

        if (hasAllocation)
            reader.ReadInt32(); // Retired nutrient allocation offset.

        if (hasOrganicTransport)
            shape = shape with { OrganicShare = Math.Clamp(reader.ReadInt32(), 0, 15) };

        if (hasHydrolases)
            shape = shape with { HydrolaseShare = Math.Clamp(reader.ReadInt32(), 0, shape.HydrolaseLimit) };

        if (!hasForm)
            return shape;

        int ReadBias()
        {
            return Math.Clamp(reader.ReadInt32(), -NutrientUptake.MaximumBias, NutrientUptake.MaximumBias);
        }

        shape = shape with
        {
            AmmoniaBias = ReadBias(),
            PhosphateBias = ReadBias(),
            OtherNutrientBias = ReadBias(),
        };

        if (hasComposition)
        {
            var composition = (MembraneComposition)reader.ReadInt8();
            if (Enum.IsDefined(composition))
                shape = shape with { Composition = composition };
        }

        var form = (BacterialForm)reader.ReadInt8();
        int asymmetry = Math.Clamp((int)reader.ReadInt8(), MinimumShaping, 100);
        int flattening = Math.Clamp((int)reader.ReadInt8(), MinimumShaping, 100);
        int angularity = Math.Clamp((int)reader.ReadInt8(), MinimumShaping, 100);
        if (form == BacterialForm.Rod)
            return shape with { Form = form };

        var result = shape.ChangeForm(Enum.IsDefined(form) ? form : BacterialForm.Coccus);

        // Only the new forms have additional data. The form byte identifies the payload.
        if (result.IsRing)
        {
            return result with
            {
                RingRadius = Math.Clamp((int)reader.ReadInt8(), MinimumShaping, 100),
                BandThickness = form == BacterialForm.Mobius ?
                    Math.Clamp((int)reader.ReadInt8(), MinimumShaping, 100) : 0,
                LeftHanded = form == BacterialForm.Mobius && reader.ReadInt8() != 0,
            };
        }

        if (form == BacterialForm.Filament)
        {
            return result with
            {
                FilamentLength = Math.Clamp((int)reader.ReadInt8(), MinimumShaping, 100),
                Flexibility = Math.Clamp((int)reader.ReadInt8(), MinimumShaping, 100),
                Undulation = Math.Clamp((int)reader.ReadInt8(), 0, 100),
            };
        }

        if (result.IsBranched)
        {
            return result with
            {
                ArmLength = Math.Clamp((int)reader.ReadInt8(), MinimumShaping, 100),
                ArmWidth = Math.Clamp((int)reader.ReadInt8(), MinimumShaping, 100),
                ArmCount = form == BacterialForm.Star ? Math.Clamp((int)reader.ReadInt8(), 3, 8) : 0,
                ForkAngle = result.HasForkAngle ? Math.Clamp((int)reader.ReadInt8(), 80, 120) : 0,
            };
        }

        if (result.IsCurvedRod)
        {
            return form switch
            {
                BacterialForm.Horseshoe => result with { SweepDegrees = Math.Clamp(reader.ReadInt32(), 150, 300) },
                BacterialForm.Wave or BacterialForm.Helix => result with
                {
                    WaveAmplitude = Math.Clamp((int)reader.ReadInt8(), MinimumShaping, 100),
                    QuarterTurns = Math.Clamp((int)reader.ReadInt8(), 4, 9),
                    LeftHanded = form == BacterialForm.Helix && reader.ReadInt8() != 0,
                },
                _ => result with
                {
                    CoilSpacing = Math.Clamp((int)reader.ReadInt8(), MinimumShaping, 100),
                    QuarterTurns = Math.Clamp((int)reader.ReadInt8(), 4, 8),
                },
            };
        }

        return result with
        {
            PolarAsymmetry = form == BacterialForm.Pear ? asymmetry : 0,
            Flattening = result.IsPlate ? flattening : 0,
            Angularity = result.HasCorners ? angularity : 0,
        };
    }

    /// <summary>
    ///   Compare with the inherited form once per generation. The editor can always restore that form.
    /// </summary>
    public bool CanEvolveTo(BacterialForm target, UpgradeGraph<BacterialForm>? transitions = null)
    {
        return target == Form || (transitions ?? SimulationParameters.Instance.BacterialForms).Adjacent(Form, target);
    }

    /// <summary>
    ///   Start at the new form's reference dimensions, retaining volume, allocation and shared controls.
    /// </summary>
    public MorphologySettings ChangeForm(BacterialForm target)
    {
        bool branched = HasBranches(target);
        bool filament = target == BacterialForm.Filament;
        bool ring = target is BacterialForm.Torus or BacterialForm.Mobius;
        bool wave = target is BacterialForm.Wave or BacterialForm.Helix;
        bool keepWave = wave && Form is BacterialForm.Wave or BacterialForm.Helix;
        return this with
        {
            Form = target,
            Elongation = target == BacterialForm.Rod ? 25 : 0,
            Taper = 0,
            Curvature = 0,
            PolarAsymmetry = target == BacterialForm.Pear ? 70 : 0,
            Flattening = target is BacterialForm.Disc or BacterialForm.Triangle or BacterialForm.Square ?
                IsPlate ? Flattening : 40 : 0,
            Angularity = target is BacterialForm.Cube or BacterialForm.Square ?
                Form is BacterialForm.Cube or BacterialForm.Square ? Angularity : 80 :
                target == BacterialForm.Triangle ? 80 : 0,
            RingRadius = ring ? IsRing ? RingRadius : 60 : 0,
            BandThickness = target == BacterialForm.Mobius ? 45 : 0,
            SweepDegrees = target == BacterialForm.Horseshoe ? 245 : 0,
            WaveAmplitude = keepWave ? WaveAmplitude : wave ? 75 : 0,
            QuarterTurns = keepWave ? QuarterTurns : wave || target == BacterialForm.Spiral ? 6 : 0,
            CoilSpacing = target == BacterialForm.Spiral ? 55 : 0,
            LeftHanded = false,
            FilamentLength = filament ? 60 : 0,
            Flexibility = filament ? 75 : 0,
            Undulation = filament ? 65 : 0,
            ArmLength = branched ? IsBranched ? ArmLength : 60 : 0,
            ArmWidth = branched ? IsBranched ? ArmWidth : 60 : 0,
            ArmCount = target == BacterialForm.Star ? 5 : 0,
            ForkAngle = target is BacterialForm.YFork or BacterialForm.Dendritic ? HasForkAngle ? ForkAngle : 90 : 0,
        };
    }

    /// <summary>
    ///   Restore just the body plan. Keep all size and allocation edits from this visit.
    /// </summary>
    public MorphologySettings RestoreForm(MorphologySettings original)
    {
        return original with
        {
            VolumeChange = VolumeChange,
            GrowthChange = GrowthChange,
            AmmoniaBias = AmmoniaBias,
            PhosphateBias = PhosphateBias,
            OtherNutrientBias = OtherNutrientBias,
            Composition = Composition,
            OrganicShare = OrganicShare,
            HydrolaseShare = HydrolaseShare,
        };
    }

    public MorphologySettings LimitHydrolases()
    {
        return this with { HydrolaseShare = Math.Clamp(HydrolaseShare, 0, HydrolaseLimit) };
    }

    /// <summary>
    ///   Charge for the net change from the parent, with equal costs for doubling and halving volume.
    /// </summary>
    public double MutationCostTo(MorphologySettings target)
    {
        double sizeCost = 15 * Math.Abs(Math.Log2(target.RelativeVolume / (double)RelativeVolume));
        double allocationCost = 0.5 * Math.Abs(GrowthShare - target.GrowthShare);
        allocationCost += 5 * (Math.Abs(AmmoniaBias - target.AmmoniaBias) +
            Math.Abs(PhosphateBias - target.PhosphateBias) + Math.Abs(OtherNutrientBias - target.OtherNutrientBias));
        allocationCost += 5 * Math.Abs((int)Composition - (int)target.Composition);
        double organicCost = Math.Abs(OrganicShare - target.OrganicShare);
        if (OrganicShare == 0 && target.OrganicShare > 0)
            organicCost += 20;

        organicCost += Math.Abs(HydrolaseShare - target.HydrolaseShare);
        if (HydrolaseShare == 0 && target.HydrolaseShare > 0)
            organicCost += 20;

        var baseline = Form == target.Form ? this : ChangeForm(target.Form);
        double formCost = Form == target.Form ? 0 : FormCost;

        // New rods can start along either axis for the same price.
        if (Form != target.Form && target.Form == BacterialForm.Rod && target.Elongation < 0)
            baseline = baseline with { Elongation = -baseline.Elongation };

        return sizeCost + allocationCost + organicCost + formCost +
            0.2 * (Math.Abs(baseline.Elongation - target.Elongation) + Math.Abs(baseline.Taper - target.Taper) +
                Math.Abs(baseline.Curvature - target.Curvature) +
                Math.Abs(baseline.PolarAsymmetry - target.PolarAsymmetry) +
                Math.Abs(baseline.Flattening - target.Flattening) + Math.Abs(baseline.Angularity - target.Angularity) +
                Math.Abs(baseline.WaveAmplitude - target.WaveAmplitude) +
                Math.Abs(baseline.RingRadius - target.RingRadius) +
                Math.Abs(baseline.BandThickness - target.BandThickness) +
                Math.Abs(baseline.CoilSpacing - target.CoilSpacing)) +
            0.2 * (Math.Abs(baseline.ArmLength - target.ArmLength) + Math.Abs(baseline.ArmWidth - target.ArmWidth)) +
            0.2 * (Math.Abs(baseline.FilamentLength - target.FilamentLength) +
                Math.Abs(baseline.Flexibility - target.Flexibility) +
                Math.Abs(baseline.Undulation - target.Undulation)) +
            (baseline.LeftHanded == target.LeftHanded ? 0 : 5) +
            3 * Math.Abs(baseline.ArmCount - target.ArmCount) +
            0.1 * (Math.Abs(baseline.SweepDegrees - target.SweepDegrees) +
                Math.Abs(baseline.ForkAngle - target.ForkAngle)) +
            3 * Math.Abs(baseline.QuarterTurns - target.QuarterTurns);
    }

    public void Write(ISArchiveWriter writer)
    {
        writer.Write(Elongation);
        writer.Write(Taper);
        writer.Write(Curvature);
        writer.Write(VolumeChange);
        writer.Write(GrowthChange);
        writer.Write(0); // Reserved nutrient allocation offset.
        writer.Write(OrganicShare);
        writer.Write(HydrolaseShare);
        writer.Write(AmmoniaBias);
        writer.Write(PhosphateBias);
        writer.Write(OtherNutrientBias);
        writer.Write((byte)Composition);
        writer.Write((byte)Form);
        writer.Write((byte)PolarAsymmetry);
        writer.Write((byte)Flattening);
        writer.Write((byte)Angularity);
        if (IsRing)
        {
            writer.Write((byte)RingRadius);
            if (Form == BacterialForm.Mobius)
            {
                writer.Write((byte)BandThickness);
                writer.Write((byte)(LeftHanded ? 1 : 0));
            }
        }
        else if (Form == BacterialForm.Horseshoe)
        {
            writer.Write(SweepDegrees);
        }
        else if (Form == BacterialForm.Filament)
        {
            writer.Write((byte)FilamentLength);
            writer.Write((byte)Flexibility);
            writer.Write((byte)Undulation);
        }
        else if (Form is BacterialForm.Wave or BacterialForm.Spiral or BacterialForm.Helix)
        {
            writer.Write((byte)(Form == BacterialForm.Spiral ? CoilSpacing : WaveAmplitude));
            writer.Write((byte)QuarterTurns);
            if (Form == BacterialForm.Helix)
                writer.Write((byte)(LeftHanded ? 1 : 0));
        }
        else if (IsBranched)
        {
            writer.Write((byte)ArmLength);
            writer.Write((byte)ArmWidth);
            if (Form == BacterialForm.Star)
                writer.Write((byte)ArmCount);

            if (HasForkAngle)
                writer.Write((byte)ForkAngle);
        }
    }

    // The generated record formatter would recursively print Geometry, which is itself a MorphologySettings.
    public override string ToString()
    {
        return $"{Form} (volume {RelativeVolume}, elongation {Elongation}, taper {Taper}, curvature {Curvature}, " +
            $"asymmetry {PolarAsymmetry}, flattening {Flattening}, angularity {Angularity}, sweep {SweepDegrees}, " +
            $"amplitude {WaveAmplitude}, quarter turns {QuarterTurns}, spacing {CoilSpacing}, " +
            $"arm length {ArmLength}, width {ArmWidth}, count {ArmCount}, fork angle {ForkAngle}, " +
            $"filament length {FilamentLength}, flexibility {Flexibility}, undulation {Undulation}, " +
            $"left-handed {LeftHanded}, ring radius {RingRadius}, band thickness {BandThickness}, " +
            $"membrane composition {Composition})";
    }

    private static bool HasBranches(BacterialForm form)
    {
        return form is BacterialForm.SingleStalk or BacterialForm.TwinStalks or BacterialForm.Star or
            BacterialForm.YFork or BacterialForm.TFork or BacterialForm.Dendritic;
    }
}
