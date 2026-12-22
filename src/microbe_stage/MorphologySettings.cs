using System;
using SharedBase.Archive;

/// <summary>
///   The three plate variants share a family and a thickness control. Store just one discriminator so
///   a non-plate cannot carry a hidden plate variant. Values are persisted in saves.
/// </summary>
public enum BacterialForm : byte
{
    Coccus,
    Rod,
    Pear,
    Disc,
    Triangle,
    Square,
}

/// <summary>
///   Inherited bacterial dimensions. VolumeChange is the percentage change in volume
///   from the ancestral sphere. Elongation selects a longitudinal or transverse rod at fixed volume.
///   Rods use the equivalent capsule even when tapered or bent. Pears and plates use horizontal sections
///   scaled like an ellipsoid, with an equal-area radius and a separate vertical half-height.
/// </summary>
public readonly record struct MorphologySettings(int Elongation, int Taper, int Curvature, int VolumeChange = 0,
    int GrowthChange = 0, int TransportChange = 0, int OrganicShare = 0, int HydrolaseShare = 0,
    BacterialForm Form = BacterialForm.Coccus, int PolarAsymmetry = 0, int Flattening = 0, int Angularity = 0)
{
    public const int FormCost = 15;
    public const int MinimumShaping = 20;

    // Older archives and callers describe a rod entirely by its dimensions.
    public BacterialForm Form { get; init; } = Form == BacterialForm.Coccus &&
        (Elongation != 0 || Taper != 0 || Curvature != 0) ? BacterialForm.Rod : Form;

    public bool IsPlate => Form is BacterialForm.Disc or BacterialForm.Triangle or BacterialForm.Square;
    public bool HasCorners => Form is BacterialForm.Triangle or BacterialForm.Square;

    // Percentage points relative to ancestral expression. Older genomes have zero changes.
    public int GrowthShare => 25 + Math.Clamp(GrowthChange, -15, 15);
    public int TransportShare => 20 + Math.Clamp(TransportChange, -15, 15);
    public int MetabolismShare => 100 - GrowthShare - TransportShare - OrganicShare - HydrolaseShare;
    public float GrowthFactor => MathF.Sqrt(GrowthShare / 25.0f);
    public MorphologySettings Geometry => this with
    {
        GrowthChange = 0,
        TransportChange = 0,
        OrganicShare = 0,
        HydrolaseShare = 0,
    };

    // Hydrolysis needs a way to import the products. Keep at least one metabolic increment.
    public int HydrolaseLimit => OrganicShare > 0 ?
        Math.Min(10, 95 - GrowthShare - TransportShare - OrganicShare) : 0;

    public bool IsRound => Form == BacterialForm.Coccus && Elongation == 0 && Taper == 0 && Curvature == 0;
    public float RelativeVolume => (100 + Math.Clamp(VolumeChange, -65, 700)) / 100.0f;
    public float Scale => MathF.Cbrt(RelativeVolume);
    public float Radius => Constants.MEMBRANE_ROOM_FOR_ORGANELLES * Scale;
    public float AspectRatio => 1 + Math.Abs((float)Elongation) * (0.02f + Math.Abs((float)Elongation) * 0.0004f);
    public float HalfWidth => IsPlate ? Radius * MathF.Cbrt(Flatness) :
        Radius / MathF.Cbrt(1 + 1.5f * (AspectRatio - 1));
    public float HalfHeight => IsPlate ? HalfWidth / Flatness : HalfWidth;
    public float HalfLength => HalfWidth * AspectRatio;
    public float ProjectedArea => HalfWidth * HalfWidth * (MathF.PI + 4 * (AspectRatio - 1));

    // Jolt extrudes every outline to the same thickness. Cancel the extra projected area of a plate
    // so flattening alone does not increase its mass. Keep the existing capsule calibration for rods.
    public float CollisionDensityFactor => IsPlate ? HalfHeight / Radius : 1;

    // Physical dimensions use stage units. The membrane mesh is scaled by its parent node.
    public float Volume => 4 * MathF.PI / 3 * MathF.Pow(Constants.MEMBRANE_ROOM_FOR_ORGANELLES *
        Constants.BACTERIA_CELL_SCALE, 3) * RelativeVolume;

    public float SurfaceArea
    {
        get
        {
            if (!IsPlate && Form != BacterialForm.Pear)
            {
                return 4 * MathF.PI * HalfWidth * HalfLength *
                    Constants.BACTERIA_CELL_SCALE * Constants.BACTERIA_CELL_SCALE;
            }

            // Approximate ellipsoid area with the two lateral terms scaled by the actual outline perimeter.
            // The broad faces depend on footprint alone. Thickness cancels the footprint increase in volume.
            const float exponent = 1.6075f;
            float lateral = BacterialMorphology.GetProfile(this).PerimeterRatio / Flatness;
            float width = HalfWidth * Constants.BACTERIA_CELL_SCALE;
            return 4 * MathF.PI * width * width * MathF.Pow((1 + 2 * MathF.Pow(lateral, exponent)) / 3, 1 / exponent);
        }
    }

    private float Flatness => 1 + 0.04f * Flattening;

    public static MorphologySettings Read(ISArchiveReader reader, bool hasSize, bool hasAllocation = false,
        bool hasOrganicTransport = false, bool hasHydrolases = false, bool hasForm = false)
    {
        var shape = new MorphologySettings(Math.Clamp(reader.ReadInt32(), -100, 100),
            Math.Clamp(reader.ReadInt32(), 0, 100), Math.Clamp(reader.ReadInt32(), -100, 100),
            hasSize ? Math.Clamp(reader.ReadInt32(), -65, 700) : 0,
            hasAllocation ? Math.Clamp(reader.ReadInt32(), -15, 15) : 0,
            hasAllocation ? Math.Clamp(reader.ReadInt32(), -15, 15) : 0,
            hasOrganicTransport ? Math.Clamp(reader.ReadInt32(), 0, 15) : 0,
            hasHydrolases ? reader.ReadInt32() : 0).LimitHydrolases();

        if (!hasForm)
            return shape;

        var form = (BacterialForm)reader.ReadInt8();
        int asymmetry = Math.Clamp((int)reader.ReadInt8(), MinimumShaping, 100);
        int flattening = Math.Clamp((int)reader.ReadInt8(), MinimumShaping, 100);
        int angularity = Math.Clamp((int)reader.ReadInt8(), MinimumShaping, 100);
        if (form == BacterialForm.Rod)
            return shape with { Form = form };

        var result = shape.ChangeForm(Enum.IsDefined(form) ? form : BacterialForm.Coccus);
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
    public bool CanEvolveTo(BacterialForm target)
    {
        return target == Form || Form switch
        {
            BacterialForm.Coccus => target is BacterialForm.Rod or BacterialForm.Pear or BacterialForm.Disc,
            BacterialForm.Rod or BacterialForm.Pear => target == BacterialForm.Coccus,
            BacterialForm.Disc => target is BacterialForm.Coccus or BacterialForm.Triangle or BacterialForm.Square,
            _ => target == BacterialForm.Disc,
        };
    }

    /// <summary>
    ///   Start at the new form's reference dimensions, retaining volume, allocation and any shared flattening.
    /// </summary>
    public MorphologySettings ChangeForm(BacterialForm target)
    {
        return this with
        {
            Form = target,
            Elongation = target == BacterialForm.Rod ? 25 : 0,
            Taper = 0,
            Curvature = 0,
            PolarAsymmetry = target == BacterialForm.Pear ? 70 : 0,
            Flattening = target is BacterialForm.Disc or BacterialForm.Triangle or BacterialForm.Square ?
                IsPlate ? Flattening : 40 : 0,
            Angularity = target is BacterialForm.Triangle or BacterialForm.Square ? 80 : 0,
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
            TransportChange = TransportChange,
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
        double allocationCost = 0.5 * (Math.Abs(GrowthShare - target.GrowthShare) +
            Math.Abs(TransportShare - target.TransportShare));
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
                Math.Abs(baseline.Flattening - target.Flattening) + Math.Abs(baseline.Angularity - target.Angularity));
    }

    public void Write(ISArchiveWriter writer)
    {
        writer.Write(Elongation);
        writer.Write(Taper);
        writer.Write(Curvature);
        writer.Write(VolumeChange);
        writer.Write(GrowthChange);
        writer.Write(TransportChange);
        writer.Write(OrganicShare);
        writer.Write(HydrolaseShare);
        writer.Write((byte)Form);
        writer.Write((byte)PolarAsymmetry);
        writer.Write((byte)Flattening);
        writer.Write((byte)Angularity);
    }

    // The generated record formatter would recursively print Geometry, which is itself a MorphologySettings.
    public override string ToString()
    {
        return $"{Form} (volume {RelativeVolume}, elongation {Elongation}, taper {Taper}, curvature {Curvature}, " +
            $"asymmetry {PolarAsymmetry}, flattening {Flattening}, angularity {Angularity})";
    }
}
