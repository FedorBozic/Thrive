using System;
using System.Collections.Generic;
using Components;
using Godot;
using Systems;

/// <summary>
///   Membrane for microbes
/// </summary>
public partial class Membrane : MeshInstance3D
{
    // It used to be the case that membrane could be previewed in the Godot editor, if anyone is still interested in
    // that feature, please reimplement it

#pragma warning disable CA2213
    [Export]
    public ShaderMaterial? MembraneShaderMaterial;

    [Export]
    public ShaderMaterial? EngulfShaderMaterial;

    internal MineralShedding.Clock IronShedding;
    internal MineralShedding.Clock SulfurShedding;

    private static readonly StringName CellX = new("cellX");
    private static readonly StringName CellY = new("cellY");
    private static readonly StringName CellZ = new("cellZ");
    private static readonly StringName DigestionPulse = new("digestionPulse");
    private static readonly StringName UptakeGlow = new("uptakeGlow");

    private readonly StringName healthParameterName = new("healthFraction");
    private readonly StringName wigglynessParameterName = new("wigglyNess");
    private readonly StringName movementWigglynessParameterName = new("movementWigglyNess");
    private readonly StringName fadeParameterName = new("fade");
    private readonly StringName filamentLinksParameter = new("filamentLinks");
    private readonly StringName filamentBendParameter = new("filamentBend");
    private readonly StringName compactCytoplasmParameter = new("compactCytoplasm");
    private readonly StringName membranePigmentParameter = new("membranePigment");
    private readonly StringName wallThicknessParameter = new("wallThickness");
    private readonly StringName cubeRotationParameter = new("cubeRotation");
    private readonly StringName ironParameter = new("ironDeposit");
    private readonly StringName sulfurParameter = new("sulfurDeposit");
    private readonly StringName rhodopsinParameter = new("rhodopsin");
    private readonly StringName thylakoidParameter = new("thylakoids");
    private readonly StringName bacterialFrameParameter = new("bacterialFrame");
    private readonly StringName bacterialOutlineParameter = new("bacterialOutline");
    private readonly StringName restingTintParameter = new("restingTint");
    private readonly StringName cytoplasmMotionParameter = new("cytoplasmMotion");

    [Export]
    private MeshInstance3D engulfAnimationMeshInstance = null!;

    [Export]
    private MembraneWaterRipple waterRipple = null!;

#pragma warning disable CA2213
    private Texture2D? albedoTexture;

    private List<ShaderMaterial>? appendageMaterials;
    private MeshInstance3D? enzymeMesh;
    private ShaderMaterial? enzymeMaterial;

    /// <summary>
    ///   Shared cache data about the calculated points for this membrane. This is not disposed as the cache manager
    ///   handles doing that.
    /// </summary>
    private MembranePointData membraneData = null!;
#pragma warning restore CA2213

    private FluidCurrentsSystem? fluidCurrentsSystem;

    private string? currentlyLoadedAlbedoTexture;

    private float ruptureLocation;
    private Vector2 ruptureSite;
    private Vector2 ruptureNormal;
    private CytoplasmSpill? spill;
    private float sulfurDeposit;
    private float ironDeposit;
    private float relativeSurfaceArea = 1;
    private float uptakeGlow;
    private int hydrolaseShare;
    private Vector3 digestionSite;
    private float digestionTime;
    private float healthFraction = 1.0f;
    private float wigglyNess = 1.0f;
    private float sizeWigglyNessDampeningFactor = 0.22f;
    private float movementWigglyNess = 1.0f;
    private float sizeMovementWigglyNessDampeningFactor = 0.32f;
    private double engulfFade;

    private Vector3 previousOrigin;
    private Vector2 previousHeading;
    private Vector3 recentVelocity;
    private Vector3 fluidVelocity;
    private Vector3 fluidLag;
    private FilamentMotion? filament;
    private List<(Node3D Wrapper, Transform3D RestTransform, bool Pilus)>? filamentAttachments;
    private List<(ShaderMaterial Material, Vector2 Center, Vector2 Axis)>? fluidInteriors;

    public FilamentPhysics? Articulation { get; set; }

    public FluidCurrentsSystem? FluidCurrentsSystem
    {
        get => fluidCurrentsSystem;
        set
        {
            fluidCurrentsSystem = value;
            waterRipple.FluidCurrentsSystem = value;
        }
    }

    /// <summary>
    ///   When true, the material properties need to be reapplied
    /// </summary>
    public bool Dirty { get; set; } = true;

    /// <summary>
    ///   This is true when a new <see cref="MembraneData"/> instance is being generated but it is not ready yet.
    /// </summary>
    /// <remarks>
    ///   <para>
    ///     This is automatically reset when the next time <see cref="MembraneData"/> is set
    ///   </para>
    /// </remarks>
    public bool IsChangingShape { get; set; }

    /// <summary>
    ///   This is true if the generated membrane belong to the multicellular species
    ///   so that Intercellular matrix in <see cref="IntercellularMatrixSystem"/> can be created
    /// </summary>
    public bool IsMulticellular { get; set; }

    /// <summary>
    ///   Generated membrane point data. Must be set when instances of this class is created before anything is allowed
    ///   to be done with this.
    /// </summary>
    public MembranePointData MembraneData
    {
        get => membraneData;
        set
        {
            // Cache returns the same instance, so skip doing anything here if we got applied the same data again as we
            // already had
            if (ReferenceEquals(membraneData, value))
                return;

            bool reapply = membraneData != null!;

            membraneData = value;
            relativeSurfaceArea = value.Morphology.SurfaceArea / default(MorphologySettings).SurfaceArea;
            if (ruptureLocation > 0)
            {
                float location = ruptureLocation;
                ruptureLocation = 0;
                PrepareRupture(location);
            }

            IsChangingShape = false;

            // This needs to be marked dirty purely to support swapping membrane types, other shader parameters would
            // just happily keep working when the material is applied to the new mesh
            Dirty = true;

            if (reapply)
                SetMesh();
        }
    }

    public MembraneType Type => membraneData.Type;

    /// <summary>
    ///   How healthy the cell is, mixes in a damaged texture. Range 0.0f - 1.0f
    /// </summary>
    public float HealthFraction
    {
        get => healthFraction;
        set
        {
            value = Math.Clamp(value, 0.0f, 1.0f);
            if (value == HealthFraction)
                return;

            healthFraction = value;

            // Health is a special case as this is applied so often compared to the other properties that this has an
            // apply shortcut to reduce processing
            if (MembraneShaderMaterial == null)
            {
                Dirty = true;
            }
            else
            {
                ApplyHealth();
            }
        }
    }

    /// <summary>
    ///   How much the membrane wiggles. Used values are 0 and 1
    /// </summary>
    public float WigglyNess
    {
        get => wigglyNess;
        set
        {
            wigglyNess = Math.Clamp(value, 0.0f, 1.0f);
            Dirty = true;
        }
    }

    public float MovementWigglyNess
    {
        get => movementWigglyNess;
        set
        {
            movementWigglyNess = Math.Clamp(value, 0.0f, 1.0f);
            Dirty = true;
        }
    }

    /// <summary>
    ///   Quick radius value for the membrane size
    /// </summary>
    public float EncompassingCircleRadius => membraneData.Radius;

    internal ShaderMaterial? EnzymeMaterial => enzymeMaterial;

    internal (float Compliance, float Strength) PreviewStroke { get; set; }

    public static Color MembraneTintFromSpeciesColour(Color color)
    {
        // Desaturate it here so it looks nicer (could implement as method that
        // could be called i suppose)

        // According to stack overflow HSV and HSB are the same thing
        color.ToHsv(out var hue, out var saturation, out var brightness);

        return Color.FromHsv(hue, saturation * 0.75f, brightness,
            Math.Clamp(color.A, 0.4f - brightness * 0.3f, 1.0f));
    }

    public override void _Ready()
    {
        if (membraneData == null!)
            throw new InvalidOperationException("Membrane was not property initialized with membrane data");

        if (MembraneShaderMaterial == null)
            throw new Exception("MembraneShaderMaterial on Membrane is not set");

        if (EngulfShaderMaterial == null)
            throw new Exception("EngulfShaderMaterial on Membrane is not set");

        waterRipple.FollowTargetNode = this;
        SetMesh();
    }

    public override void _EnterTree()
    {
        base._EnterTree();

        previousHeading = Vector2.Zero;
        var settings = Settings.Instance;
        settings.MicrobeRippleEffect.OnChanged += OnRippleEffectValueChanges;
        OnRippleEffectValueChanges(settings.MicrobeRippleEffect);
    }

    public override void _ExitTree()
    {
        base._ExitTree();

        Settings.Instance.MicrobeRippleEffect.OnChanged -= OnRippleEffectValueChanges;
    }

    public override void _Process(double delta)
    {
        UpdateCytoplasmMotion((float)delta);
        if (Articulation is { Removed: false } chain)
        {
            SetLinks(chain.Offsets);
            if (filamentAttachments != null)
            {
                foreach (var (wrapper, rest, pilus) in filamentAttachments)
                    MoveAttachment(wrapper, pilus ? chain.DeformPilus(rest) : chain.Deform(rest));
            }
        }
        else if (Articulation != null)
        {
            ClearLinks();
        }

        if (!Dirty)
            return;

        Dirty = false;
        ApplyAllMaterialParameters();
        waterRipple.EffectRadius = EncompassingCircleRadius;
    }

    /// <summary>
    ///   Sees if the given point is inside the membrane.
    /// </summary>
    /// <remarks>
    ///   <para>
    ///     This is quite an expensive method as this loops all the vertices
    ///   </para>
    /// </remarks>
    public bool Contains(float x, float y)
    {
        bool crosses = false;

        int n = membraneData.VertexCount;
        var vertices = membraneData.Vertices2D;

        for (int i = n - 1, next = 0; next < n; i = next++)
        {
            if ((vertices[i].Y <= y && y < vertices[next].Y) ||
                (vertices[next].Y <= y && y < vertices[i].Y))
            {
                if (x < (vertices[next].X - vertices[i].X) *
                    (y - vertices[i].Y) /
                    (vertices[next].Y - vertices[i].Y) +
                    vertices[i].X)
                {
                    crosses = !crosses;
                }
            }
        }

        return crosses;
    }

    public void HandleEngulfAnimation(bool enable, double delta)
    {
        if (enable && engulfFade < 1)
        {
            engulfFade += delta * 2;
            engulfFade = Math.Min(engulfFade, 1);
        }
        else if (!enable && engulfFade > 0)
        {
            engulfFade -= delta * 2;
            engulfFade = Math.Max(engulfFade, 0);
        }

        if (engulfFade != 0)
        {
            EngulfShaderMaterial?.SetShaderParameter(fadeParameterName, (float)engulfFade);
            engulfAnimationMeshInstance.Visible = true;
        }
        else
        {
            // Disabling visibility when fade is 0 stops the shader from
            // being run when it can't be seen anyway.
            engulfAnimationMeshInstance.Visible = false;
        }
    }

    /// <summary>
    ///   Finds the point on the membrane nearest to the given point.
    /// </summary>
    /// <remarks>
    ///   <para>
    ///     Used for finding out where to put an external organelle.
    ///   </para>
    ///   <para>
    ///     The returned Vector is in world coordinates (x, 0, z) and not in internal membrane coordinates (x, y, 0).
    ///     This is so that gameplay code doesn't have to do the conversion everywhere this is used.
    ///   </para>
    /// </remarks>
    public Vector3 GetVectorTowardsNearestPointOfMembrane(float x, float y)
    {
        float organelleAngle = MathF.Atan2(y, x);

        Vector2 closestSoFar = new Vector2(0, 0);
        float angleToClosest = MathF.PI * 2;

        int count = membraneData.VertexCount;
        var vertices = membraneData.Vertices2D;

        for (int i = 0; i < count; ++i)
        {
            var vertex = vertices[i];
            if (MathF.Abs(MathF.Atan2(vertex.Y, vertex.X) - organelleAngle) < angleToClosest)
            {
                closestSoFar = new Vector2(vertex.X, vertex.Y);
                angleToClosest = MathF.Abs(MathF.Atan2(vertex.Y, vertex.X) - organelleAngle);
            }
        }

        return new Vector3(closestSoFar.X, 0, closestSoFar.Y);
    }

    /// <summary>
    ///   Choose a continuous point on the undeformed perimeter, so the tear follows the cell even when
    ///   its physics links move. Twice the area divided by perimeter provides a local scale for long rods.
    /// </summary>
    public void PrepareRupture(float location)
    {
        if (location.Equals(ruptureLocation))
            return;

        ruptureLocation = location;
        if (location <= 0 || membraneData.VertexCount < 3)
        {
            spill?.RestoreOrganelles();
            spill?.QueueFree();
            spill = null;
            ruptureNormal = Vector2.Zero;
            MembraneShaderMaterial!.SetShaderParameter("ruptureSite", Vector4.Zero);
            return;
        }

        (ruptureSite, ruptureNormal) = CalculateRupture(membraneData, location);
        MembraneShaderMaterial!.SetShaderParameter("ruptureSite",
            new Vector4(ruptureSite.X, ruptureSite.Y, ruptureNormal.X, ruptureNormal.Y));
        MembraneShaderMaterial.SetShaderParameter("ruptureCenter", membraneData.AverageVertex);
    }

    public void ClearOrganelleMotion()
    {
        appendageMaterials?.Clear();
        fluidInteriors?.Clear();
        filamentAttachments?.Clear();
    }

    public void RegisterFilamentAttachment(Node3D wrapper, Transform3D rest, bool pilus)
    {
        if (filament == null)
        {
            if (wrapper is MeshInstance3D)
                MoveAttachment(wrapper, rest);

            return;
        }

        filamentAttachments ??= new List<(Node3D, Transform3D, bool)>();
        filamentAttachments.Add((wrapper, rest, pilus));
        MoveAttachment(wrapper, filament.Deform(rest));
    }

    public void RegisterFluidInterior(ShaderMaterial material, Transform3D transform)
    {
        var center = new Vector2(transform.Origin.X, transform.Origin.Z);
        var axis = new Vector2(transform.Basis.X.X, transform.Basis.X.Z).Normalized();
        fluidInteriors ??= new List<(ShaderMaterial Material, Vector2 Center, Vector2 Axis)>();
        fluidInteriors.Add((material, center, axis));
    }

    internal static (Vector2 Site, Vector2 Normal) CalculateRupture(MembranePointData data, float location)
    {
        int count = data.Morphology.IsRing ? BacterialShell.Sections : data.VertexCount;
        var points = data.Vertices2D.AsSpan(0, count);
        if (points.Length < 3)
            return default;

        float perimeter = 0;
        float twiceArea = 0;
        var previous = points[^1];
        foreach (var point in points)
        {
            perimeter += previous.DistanceTo(point);
            twiceArea += previous.Cross(point);
            previous = point;
        }

        float remaining = perimeter * location;
        float width = Math.Clamp(Math.Abs(twiceArea) / Math.Max(perimeter, 0.001f), 0.6f, 4);
        if (data.Morphology.IsRing)
            width = data.Morphology.HalfWidth;

        for (int i = 0; i < points.Length; ++i)
        {
            var a = points[i];
            var b = points[(i + 1) % points.Length];
            float length = a.DistanceTo(b);
            if (length > 0 && (remaining <= length || i == points.Length - 1))
            {
                var site = a.Lerp(b, remaining / length);
                var normal = (b - a).Orthogonal().Normalized() * (twiceArea < 0 ? -width : width);
                return (site, normal);
            }

            remaining -= length;
        }

        return default;
    }

    // The encompassing circle alone would let a long bacterium digest food far from its sides.
    // Test a particle disk against the moving outline, including the inner contour of rings.
    internal bool Touches(Vector3 centre, Vector3 scale, float radius)
    {
        var data = MembraneData;
        var points = data.Vertices2D.AsSpan(0, data.VertexCount);
        if (points.IsEmpty)
            return false;

        bool inside = false;
        var start = GetDeformedFrame(points[^1]).Origin * scale;
        for (int i = 0; i < points.Length; ++i)
        {
            var end = GetDeformedFrame(points[i]).Origin * scale;

            // A ring has two closed loops. Skip the artificial joins across the opening.
            if (!data.Morphology.IsRing || i is not (0 or BacterialShell.Sections + 1))
            {
                var edge = end - start;
                float along = Math.Clamp((centre - start).Dot(edge) / Math.Max(edge.LengthSquared(), 1e-12f), 0, 1);
                if (centre.DistanceSquaredTo(start + edge * along) <= radius * radius)
                    return true;

                if ((start.Z > centre.Z) != (end.Z > centre.Z) &&
                    centre.X < start.X + edge.X * (centre.Z - start.Z) / edge.Z)
                {
                    inside = !inside;
                }
            }

            start = end;
        }

        return inside;
    }

    // Use the same perimeter coordinate as CalculateRupture. A ray can hit between vertices,
    // including on a stretched or bent cell. Measure distance in the physical frame.
    internal float RuptureAt(Vector3 impact, Vector3 scale)
    {
        var data = MembraneData;
        int count = data.Morphology.IsRing ? BacterialShell.Sections : data.VertexCount;
        var points = data.Vertices2D.AsSpan(0, count);
        if (count < 3)
            return 0;

        float perimeter = 0;
        float closest = float.PositiveInfinity;
        float location = 0;
        var start = GetDeformedFrame(points[0]).Origin * scale;
        for (int i = 0; i < count; ++i)
        {
            var next = points[(i + 1) % count];
            float length = points[i].DistanceTo(next);
            var end = GetDeformedFrame(next).Origin * scale;
            var edge = end - start;
            float fraction = Math.Clamp((impact - start).Dot(edge) / Math.Max(edge.LengthSquared(), 1e-12f), 0, 1);
            float distance = impact.DistanceSquaredTo(start + edge * fraction);
            if (distance < closest)
            {
                closest = distance;
                location = perimeter + fraction * length;
            }

            perimeter += length;
            start = end;
        }

        // Zero means no rupture. The closing edge ends at the first vertex.
        return perimeter > 0 && location > 0 ? location / perimeter : 1;
    }

    internal void RegisterAppendageMaterial(ShaderMaterial material)
    {
        appendageMaterials ??= new List<ShaderMaterial>();
        appendageMaterials.Add(material);
        material.SetShaderParameter(wigglynessParameterName,
            MembraneShaderMaterial!.GetShaderParameter(wigglynessParameterName));
        material.SetShaderParameter(movementWigglynessParameterName,
            MembraneShaderMaterial.GetShaderParameter(movementWigglynessParameterName));
    }

    internal void SetIronDeposit(double attomoles)
    {
        if (attomoles <= 0 && ironDeposit == 0)
            return;

        // About one reference surface buffer of Fe(II) oxidised per unit area fills the visible crust.
        const double saturationPerArea = 260;
        float load = (float)Math.Clamp(attomoles / (saturationPerArea * relativeSurfaceArea), 0, 1);
        if (load == ironDeposit)
            return;

        if (load == 0)
            IronShedding = default;

        ironDeposit = load;
        MembraneShaderMaterial!.SetShaderParameter(ironParameter, load);
    }

    internal void SetSulfurDeposit(double attomoles, MorphologySettings morphology)
    {
        if (attomoles <= 0 && sulfurDeposit == 0)
            return;

        // Optical saturation only. The cell retains the full amount for division and saving.
        const double saturationPerVolume = 300;
        float load = (float)Math.Clamp(attomoles / (saturationPerVolume * morphology.RelativeVolume), 0, 1);
        if (load == sulfurDeposit)
            return;

        if (load == 0)
            SulfurShedding = default;

        sulfurDeposit = load;
        MembraneShaderMaterial!.SetShaderParameter(sulfurParameter, load);
    }

    internal void SetAppearance(in CellAppearance appearance, ref ColourAnimation animation)
    {
        var tint = MembraneTintFromSpeciesColour(appearance.Colour);
        if (animation.DefaultColour != tint)
        {
            animation.DefaultColour = tint;
            animation.UpdateAnimationForNewDefaultColour();
        }

        MembraneShaderMaterial!.SetShaderParameter(compactCytoplasmParameter, appearance.Packing);
        MembraneShaderMaterial.SetShaderParameter(membranePigmentParameter,
            new Color(appearance.MembraneColour, appearance.MembraneCoverage));
        MembraneShaderMaterial.SetShaderParameter(rhodopsinParameter,
            new Color(appearance.RhodopsinColour, appearance.RhodopsinCoverage));
        MembraneShaderMaterial.SetShaderParameter(thylakoidParameter,
            new Color(appearance.ThylakoidColour, appearance.ThylakoidPacking));
        MembraneShaderMaterial.SetShaderParameter(wallThicknessParameter, appearance.WallThickness);
        MembraneShaderMaterial.SetShaderParameter(restingTintParameter, tint);
        SetExoenzymes(appearance.OrganicShare, appearance.HydrolaseShare);
    }

    internal void UpdateDissolvedUptake(float rate, float delta)
    {
        if (rate <= 0 && uptakeGlow == 0)
            return;

        // More surface already carries more pores. Scale their brightness by the flux per area,
        // with a square root to keep slow background feeding visible beside a saturated plume.
        double maximum = DissolvedOrganics.MaximumRate(MorphologySettings.MaximumOrganicShare, relativeSurfaceArea);
        float target = MathF.Sqrt((float)Math.Clamp(rate / maximum, 0, 1));
        if (target == uptakeGlow)
            return;

        // Smooth over fixed simulation ticks and fade back to the resting pigment after leaving a cloud.
        uptakeGlow = Mathf.Lerp(uptakeGlow, target, 1 - MathF.Exp(-12 * delta));
        if (Math.Abs(uptakeGlow - target) < 0.001f)
            uptakeGlow = target;

        enzymeMaterial!.SetShaderParameter(UptakeGlow, uptakeGlow);
    }

    internal void UpdateDigestion(Vector2? contact, float delta)
    {
        if (hydrolaseShare == 0 || (contact == null && digestionTime <= 0))
            return;

        // A contact gives a short amber pulse. Sustained feeding can retrigger it, but drawing
        // several frames of the same simulation tick does not keep restarting the animation.
        const float duration = 0.55f;
        if (contact is { } point && digestionTime <= 0)
        {
            digestionSite = membraneData.Enzymes.ContactSite(this, point, hydrolaseShare);
            digestionTime = duration;
        }

        digestionTime = Math.Max(0, digestionTime - delta);
        float phase = digestionTime / duration;
        float strength = MathUtils.SmoothStep(phase) * MathUtils.SmoothStep((1 - phase) * 6);
        var pulse = new Vector4(digestionSite.X, digestionSite.Y, digestionSite.Z, strength);
        MembraneShaderMaterial!.SetShaderParameter(DigestionPulse, pulse);
        enzymeMaterial!.SetShaderParameter(DigestionPulse, pulse);
    }

    internal void UpdateCytoplasmSpill(float progress, Dictionary<PlacedOrganelle, Node3D>? visuals,
        StringName dissolve, OrganelleRelease? release)
    {
        if (progress >= 1)
        {
            spill?.RestoreOrganelles();
            spill?.QueueFree();
            spill = null;
            return;
        }

        if (progress < CytoplasmSpill.Start || ruptureNormal == Vector2.Zero || !IsInsideTree())
            return;

        if (spill == null)
        {
            if (progress > CytoplasmSpill.End || !IsVisibleInTree())
                return;

            spill = new CytoplasmSpill();
            AddChild(spill);
            spill.GlobalTransform = Transform3D.Identity;
        }

        var local = GetRuptureFrame(progress, ruptureSite, ruptureNormal);
        var source = GlobalTransform * local;
        var normal = source.Basis * new Vector3(ruptureNormal.X, 0, ruptureNormal.Y);
        spill.Advance(progress, source.Origin, new Vector2(normal.X, normal.Z),
            new Vector2(recentVelocity.X, recentVelocity.Y), fluidCurrentsSystem, visuals, dissolve, release);
    }

    internal Transform3D GetRuptureFrame(float progress, Vector2 site, Vector2 normal)
    {
        // Follow the mouth just inside the lips. Keep the pressure and collapse curves in sync with
        // Membrane.gdshader. Emitted material remains in world space even as the filament bends away.
        float pressure = 1 - MathUtils.SmoothStep((progress - 0.093f) / 0.067f);
        float opening = MathUtils.SmoothStep((progress - 0.085f) / 0.095f);
        float collapse = MathUtils.SmoothStep((progress - 0.115f) / 0.525f);
        var mouth = site + normal * (0.34f * pressure - 0.09f * opening - 0.08f - 0.13f * collapse)
            - (site - membraneData.AverageVertex) * (0.11f * collapse);
        return GetDeformedFrame(mouth);
    }

    internal Transform3D GetDeformedFrame(Vector2 point)
    {
        var rest = new Transform3D(Basis.Identity, new Vector3(point.X, 0, point.Y));
        return Articulation is { Removed: false } chain ? chain.Deform(rest) : filament?.Deform(rest) ?? rest;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            spill?.Dispose();
            healthParameterName.Dispose();
            wigglynessParameterName.Dispose();
            movementWigglynessParameterName.Dispose();
            fadeParameterName.Dispose();
            filamentLinksParameter.Dispose();
            filamentBendParameter.Dispose();
            compactCytoplasmParameter.Dispose();
            membranePigmentParameter.Dispose();
            wallThicknessParameter.Dispose();
            cubeRotationParameter.Dispose();
            ironParameter.Dispose();
            sulfurParameter.Dispose();
            rhodopsinParameter.Dispose();
            thylakoidParameter.Dispose();
            bacterialFrameParameter.Dispose();
            bacterialOutlineParameter.Dispose();
            restingTintParameter.Dispose();
            cytoplasmMotionParameter.Dispose();
        }

        base.Dispose(disposing);
    }

    private static void MoveAttachment(Node3D wrapper, Transform3D frame)
    {
        wrapper.Transform = frame;
        if (wrapper is not MeshInstance3D mesh)
            return;

        // Appendage shaders sample surface motion at their root. Only flexible bodies need
        // to refresh the cell axes in mesh space after placement.
        var basis = frame.Basis.Inverse();
        mesh.SetInstanceShaderParameter(CellX, new Vector4(basis.X.X, basis.X.Y, basis.X.Z, frame.Origin.X));
        mesh.SetInstanceShaderParameter(CellY, new Vector4(basis.Y.X, basis.Y.Y, basis.Y.Z, frame.Origin.Y));
        mesh.SetInstanceShaderParameter(CellZ, new Vector4(basis.Z.X, basis.Z.Y, basis.Z.Z, frame.Origin.Z));
    }

    private void UpdateCytoplasmMotion(float delta)
    {
        if (delta <= 0)
            return;

        var transform = GlobalTransform;
        var heading = new Vector2(transform.Basis.X.X, transform.Basis.X.Z);
        var travel = transform.Origin - previousOrigin;
        float turn = previousHeading == heading ? 0.0f : previousHeading.AngleTo(heading);
        bool reset = previousHeading == Vector2.Zero || delta > 0.2f || travel.LengthSquared() > 16.0f ||
            MathF.Abs(turn) > MathF.PI * 0.5f;
        previousOrigin = transform.Origin;
        previousHeading = heading;

        // Never carry an impulse across scene changes, teleports or a collapsed engulfment scale.
        float scale = heading.Length();
        if (reset || scale < 0.001f)
        {
            ResetCytoplasmMotion();
            if (filament != null)
            {
                filament.Reset();
                ApplyBend(filament);
            }

            return;
        }

        if (filament != null && Articulation == null)
            UpdateFilament(filament, delta, heading / scale, scale);

        if (travel == Vector3.Zero && turn == 0 && recentVelocity == Vector3.Zero &&
            fluidVelocity == Vector3.Zero && fluidLag == Vector3.Zero)
        {
            return;
        }

        // XY stores world XZ velocity, Z stores signed angular velocity. Two response
        // times isolate changes in speed without differentiating noisy physics samples.
        var velocity = new Vector3(travel.X, travel.Z, turn) / delta;
        recentVelocity = recentVelocity.Lerp(velocity, 1.0f - MathF.Exp(-16.0f * delta));
        fluidVelocity = fluidVelocity.Lerp(velocity, 1.0f - MathF.Exp(-4.2f * delta));
        fluidLag = fluidLag.Lerp(recentVelocity - fluidVelocity, 1.0f - MathF.Exp(-12.0f * delta));
        if (recentVelocity.LengthSquared() + fluidVelocity.LengthSquared() + fluidLag.LengthSquared() < 0.000001f)
        {
            ResetCytoplasmMotion();
            return;
        }

        // Project only the final lag into the current cell frame. A turn mustn't rotate
        // momentum already stored in the fluid. Bound the maximum slip at the membrane.
        var lag = new Vector2(fluidLag.X, fluidLag.Y);
        var local = new Vector2(heading.Dot(lag), heading.Cross(lag)) / heading.LengthSquared();
        var slip = (local * 0.12f).LimitLength(0.42f);
        float angleLimit = 0.52f / Math.Max(EncompassingCircleRadius, 2.0f);
        float twist = Math.Clamp(fluidLag.Z * 0.14f, -angleLimit, angleLimit);
        ApplyFluidMotion(slip, twist);
    }

    private void UpdateFilament(FilamentMotion motion, float delta, Vector2 heading, float scale)
    {
        var frame = membraneData.Hydrodynamics!.FilamentFrame;
        var axis = heading * frame.X + new Vector2(-heading.Y, heading.X) * frame.Y;
        var speed = new Vector2(recentVelocity.X, recentVelocity.Y);
        float crossFlow = 0;
        float shear = 0;

        // Sample both ends, even on a stationary cell. Opposing flows bend the tips in opposite directions.
        if (fluidCurrentsSystem != null && fluidCurrentsSystem.GetSpeed() > 0)
        {
            var center = new Vector2(previousOrigin.X, previousOrigin.Z) + axis * (frame.Z * scale);
            var reach = axis * (scale / frame.W);
            var front = fluidCurrentsSystem.VelocityAt(center + reach);
            var back = fluidCurrentsSystem.VelocityAt(center - reach);
            crossFlow = axis.Cross(front + back) * 0.5f;
            shear = axis.Cross(front - back) * 0.5f;
        }

        var previous = motion.Bend;
        bool flexible = membraneData.Morphology.Form == BacterialForm.Filament;
        motion.Advance(delta, axis.Dot(speed), axis.Cross(speed), recentVelocity.Z, crossFlow, shear,
            flexible ? PreviewStroke.Compliance : MathF.Sqrt(wigglyNess),
            flexible ? -frame.Y * PreviewStroke.Strength : null);
        if (motion.Bend != previous)
            ApplyBend(motion);
    }

    private void ClearLinks()
    {
        Articulation = null;
        SetLinks(new Vector4[FilamentPhysics.MaxLinks]);
    }

    private void SetLinks(Vector4[] offsets)
    {
        using var links = Variant.From(offsets);
        MembraneShaderMaterial!.SetShaderParameter(filamentLinksParameter, links);
        EngulfShaderMaterial!.SetShaderParameter(filamentLinksParameter, links);
        enzymeMaterial?.SetShaderParameter(filamentLinksParameter, links);
    }

    private void ApplyBend(FilamentMotion motion)
    {
        SetFilamentParameter(filamentBendParameter, motion.Bend);
        if (filamentAttachments == null)
            return;

        foreach (var (wrapper, rest, _) in filamentAttachments)
            MoveAttachment(wrapper, motion.Deform(rest));
    }

    private void SetFilamentParameter(StringName parameter, Vector4 value)
    {
        MembraneShaderMaterial!.SetShaderParameter(parameter, value);
        EngulfShaderMaterial!.SetShaderParameter(parameter, value);
        enzymeMaterial?.SetShaderParameter(parameter, value);
    }

    private void SetExoenzymes(int transport, int hydrolases)
    {
        if (transport <= 0 && enzymeMesh == null)
            return;

        MembraneShaderMaterial!.SetShaderParameter("organicCoat", new Vector2(
            (float)transport / MorphologySettings.MaximumOrganicShare,
            (float)hydrolases / MorphologySettings.MaximumHydrolaseShare));

        if (hydrolaseShare != hydrolases || (digestionTime > 0 && enzymeMesh?.Mesh != membraneData.Enzymes.Geometry))
        {
            digestionTime = 0;
            MembraneShaderMaterial!.SetShaderParameter(DigestionPulse, Vector4.Zero);
            enzymeMaterial?.SetShaderParameter(DigestionPulse, Vector4.Zero);
        }

        hydrolaseShare = hydrolases;
        if (transport <= 0)
        {
            uptakeGlow = 0;
            enzymeMesh?.QueueFree();
            enzymeMesh = null;
            enzymeMaterial = null;
            return;
        }

        if (enzymeMesh == null)
        {
            enzymeMaterial = new ShaderMaterial
            {
                Shader = GD.Load<Shader>("res://shaders/Exoenzymes.gdshader"),
                RenderPriority = MembraneShaderMaterial!.RenderPriority + 1,
            };
            enzymeMesh = new MeshInstance3D
            {
                Name = "Exoenzymes",
                MaterialOverride = enzymeMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            AddChild(enzymeMesh);
            enzymeMaterial.SetShaderParameter(wigglynessParameterName,
                MembraneShaderMaterial.GetShaderParameter(wigglynessParameterName));
            enzymeMaterial.SetShaderParameter(movementWigglynessParameterName,
                MembraneShaderMaterial.GetShaderParameter(movementWigglynessParameterName));
            enzymeMaterial.SetShaderParameter("filamentFrame",
                MembraneShaderMaterial.GetShaderParameter("filamentFrame"));
        }

        var surface = membraneData.Enzymes;
        enzymeMesh.Mesh = surface.Geometry;
        enzymeMesh.ExtraCullMargin = ExtraCullMargin + 0.5f;
        enzymeMaterial!.SetShaderParameter("expression", new Vector3(transport, hydrolases, surface.Radius));
    }

    private void ResetCytoplasmMotion()
    {
        recentVelocity = Vector3.Zero;
        fluidVelocity = Vector3.Zero;
        fluidLag = Vector3.Zero;
        ApplyFluidMotion(Vector2.Zero, 0);
    }

    private void ApplyFluidMotion(Vector2 slip, float twist)
    {
        MembraneShaderMaterial!.SetShaderParameter(cytoplasmMotionParameter, new Vector3(slip.X, slip.Y, twist));
        if (fluidInteriors == null)
            return;

        // Include tangential motion at the organelle centre before projecting onto its rotated local axes.
        foreach (var (material, center, axis) in fluidInteriors)
        {
            var lag = slip + new Vector2(-center.Y, center.X) * twist;
            var motion = new Vector3(axis.Dot(lag), axis.Cross(lag), twist);
            material.SetShaderParameter(cytoplasmMotionParameter, motion);
        }
    }

    /// <summary>
    ///   Applies the mesh to us from the shared cache data (first membrane to apply the mesh causes the mesh to be
    ///   created)
    /// </summary>
    private void SetMesh()
    {
        if (Articulation != null)
            ClearLinks();

        Mesh = membraneData.GeneratedMesh;
        MaterialOverride = MembraneShaderMaterial;

        float radius = membraneData.Radius;

        // The nucleoid, sheets, patches and deposits share the rest frame. Zero disables them for eukaryotes.
        var bacterialFrame = Vector4.Zero;
        var outline = new Vector4(0, 0, 0, 1);
        if (membraneData.IsBacteria)
        {
            // Match BacterialMorphology.Generate in the rest pose. The sign selects the long axis.
            var morphology = membraneData.Morphology;
            float width = morphology.HalfWidth;
            bacterialFrame = new Vector4(morphology.Elongation < 0 ? -width : width, morphology.AspectRatio,
                morphology.Taper * BacterialMorphology.TaperPerStep,
                morphology.Curvature * BacterialMorphology.BowPerStep);
            if (morphology.IsRing)
            {
                // Unroll after interpolation so no triangle interpolates across the angle seam.
                var shell = BacterialShell.For(morphology);
                bacterialFrame.Y = MathF.PI * shell.RingRadius;
                outline.X = -3;
                outline.Y = shell.RingRadius;
                outline.Z = morphology.LeftHanded ? -shell.Thickness : shell.Thickness;
            }
            else if (morphology.Form == BacterialForm.Cube)
            {
                outline.Y = -BacterialShell.For(morphology).CubeCore;
                MembraneShaderMaterial!.SetShaderParameter(cubeRotationParameter, BacterialShell.CubeRotation);
            }
            else if (morphology.IsBranched)
            {
                // UV2 is relative to the actual core, independent of its offset from the area centroid.
                outline.X = -2;
                outline.Y = BacterialBranches.For(morphology).TipDistance;
            }
            else if (morphology.IsCurvedRod)
            {
                // Negative X selects the unbent tube coordinates in the second UV channel.
                outline.X = -1;
                if (morphology.Form == BacterialForm.Helix)
                    outline.Y = width;
            }
            else if (morphology.IsPlate || morphology.Form == BacterialForm.Pear)
            {
                float angularity = morphology.Angularity * BacterialMorphology.AngularityPerStep;
                outline = new Vector4(BacterialMorphology.GetProfile(morphology).Scale,
                    morphology.PolarAsymmetry * BacterialMorphology.AsymmetryPerStep,
                    morphology.Form == BacterialForm.Square ? -angularity : angularity, width / morphology.HalfHeight);
            }
        }

        MembraneShaderMaterial!.SetShaderParameter(bacterialFrameParameter, bacterialFrame);
        MembraneShaderMaterial.SetShaderParameter(bacterialOutlineParameter, outline);

        engulfAnimationMeshInstance.Mesh = membraneData.GeneratedEngulfMesh;
        engulfAnimationMeshInstance.MaterialOverride = EngulfShaderMaterial;

        if (filament != null)
        {
            filament.Reset();
            ApplyBend(filament);
            filamentAttachments?.Clear();
            filament = null;
            SetFilamentParameter("filamentFrame", Vector4.Zero);
            ExtraCullMargin = 0;
        }

        if (membraneData.Hydrodynamics is { BendLimit: > 0 } shape)
        {
            filament = new FilamentMotion(shape, GetInstanceId() % 1024 * (MathF.Tau / 1024));
            SetFilamentParameter("filamentFrame", shape.FilamentFrame);
            ExtraCullMargin = 1 / shape.FilamentFrame.W;
        }
    }

    private void OnRippleEffectValueChanges(bool enabled)
    {
        waterRipple.EnableEffect = enabled;
    }

    private void ApplyAllMaterialParameters()
    {
        ApplyWiggly();
        ApplyMovementWiggly();
        ApplyHealth();
        ApplyTextures();
    }

    private void ApplyWiggly()
    {
        if (MembraneShaderMaterial == null || EngulfShaderMaterial == null)
            return;

        float wigglyNessToApply =
            WigglyNess / (EncompassingCircleRadius * sizeWigglyNessDampeningFactor);

        float finalWiggly = MathF.Min(WigglyNess, wigglyNessToApply);

        // Limit displacement at distant arm tips and along thin tubes.
        // All effects need to follow the same moving boundary.
        if (membraneData.Morphology.IsTube || membraneData.Morphology.IsConcave)
            finalWiggly *= membraneData.Morphology.HalfWidth / EncompassingCircleRadius;

        if (membraneData.Morphology.IsSpeculative)
            finalWiggly *= 0.25f;

        SetSurfaceMotion(wigglynessParameterName, finalWiggly);
    }

    private void ApplyMovementWiggly()
    {
        if (MembraneShaderMaterial == null || EngulfShaderMaterial == null)
            return;

        float wigglyNessToApply =
            MovementWigglyNess / (EncompassingCircleRadius * sizeMovementWigglyNessDampeningFactor);

        float finalWiggly = MathF.Min(MovementWigglyNess, wigglyNessToApply);

        SetSurfaceMotion(movementWigglynessParameterName, finalWiggly);
    }

    private void SetSurfaceMotion(StringName parameter, float value)
    {
        MembraneShaderMaterial!.SetShaderParameter(parameter, value);
        EngulfShaderMaterial!.SetShaderParameter(parameter, value);
        enzymeMaterial?.SetShaderParameter(parameter, value);
        if (appendageMaterials == null)
            return;

        foreach (var material in appendageMaterials)
            material.SetShaderParameter(parameter, value);
    }

    private void ApplyHealth()
    {
        MembraneShaderMaterial?.SetShaderParameter(healthParameterName, HealthFraction);
    }

    private void ApplyTextures()
    {
        // We must update the texture on already-existing membranes, due to the membrane texture changing
        // for the player microbe (thanks to edits made in the cell editor).
        if (albedoTexture != null && currentlyLoadedAlbedoTexture == Type.AlbedoTexture)
            return;

        albedoTexture = Type.LoadedAlbedoTexture;

        // This is called rarely enough that this just plain re-creates StringName instances here each time
        MembraneShaderMaterial!.SetShaderParameter("albedoTexture", albedoTexture);
        MembraneShaderMaterial.SetShaderParameter("normalTexture", Type.LoadedNormalTexture);
        MembraneShaderMaterial.SetShaderParameter("damagedTexture", Type.LoadedDamagedTexture);

        currentlyLoadedAlbedoTexture = Type.AlbedoTexture;
    }
}
