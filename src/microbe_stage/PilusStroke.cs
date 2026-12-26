using System;
using Godot;

/// <summary>
///   A single adhesive fibre. Its fixed-step contact and socket are in swimming-plane coordinates.
///   The display supplies the rock height and membrane motion, neither of which can propel the cell.
/// </summary>
internal sealed class PilusStroke
{
    public const float ReachStart = 0.72f;

    private static readonly StringName GripParameter = new("pilusGrip");
    private static readonly StringName LengthParameter = new("pilusLength");

    private readonly Vector3 offset;
    private readonly Vector3 outward;
    private readonly float reach;
    private readonly float stagger;
    private readonly PlacedOrganelle organelle;
    private readonly int site;

    private Vector3 contact;
    private Vector3 previous;
    private bool supported;
    private bool wasSupported;
    private float returned = 1;

    private MeshInstance3D? mesh;
    private Aabb originalBounds;
    private bool dirty = true;

    public PilusStroke(PlacedOrganelle organelle, int site, Vector3 offset, Vector3 axis, float reach, int index,
        bool motile)
    {
        this.organelle = organelle;
        this.site = site;
        this.offset = offset.Slide(Vector3.Up);
        outward = axis.Slide(Vector3.Up).Normalized();
        this.reach = reach;
        Motile = motile;

        // Spread neighbours around the cycle without consuming simulation randomness.
        stagger = (index * 0.618034f + 0.15f) % 1;
    }

    public bool Motile { get; }

    public float AvailablePull(Vector3 anchor, Vector3 direction)
    {
        if (!Motile || !supported || returned < 1)
            return 0;

        // Only a shaft pointing into the requested half-plane can shorten along this path.
        // Stop before passing the tip, where a further step would stretch the shaft again.
        return Math.Max(0, (contact - (anchor + offset)).Dot(direction));
    }

    public void Plant(Vector3 anchor, Vector3 direction, float stride, BiomeType biome, TidePoolGeology? pool)
    {
        wasSupported = supported;
        previous = contact;
        var root = anchor + offset;
        var extension = outward * (reach * 0.95f);
        if (direction != Vector3.Zero)
        {
            // Aim beyond the end of the pull. Route rear fibres around the sides of the belly.
            var side = direction.Cross(Vector3.Up);
            float lateral = side.Dot(outward);
            lateral += MathF.CopySign(Math.Max(0, -direction.Dot(outward)), lateral);
            extension = direction * (stride + 0.2f * reach) + side * (reach * lateral);
        }

        // A dangling fibre cannot grip empty water. Shorten the reach at a bank or fissure.
        supported = TryPlant(root + extension) || TryPlant(root + 0.5f * extension) ||
            TryPlant(root + 0.25f * extension) || TryPlant(root);
        dirty = true;

        bool TryPlant(Vector3 point)
        {
            if (!PilusAttachment.TryGetBedDepth(biome, point, out _, pool))
                return false;

            contact = point;
            return true;
        }
    }

    public void Return(float phase)
    {
        // The tips take turns releasing during the pause between pulls.
        returned = Math.Clamp((phase - stagger * 0.7f) / 0.3f, 0, 1);
        dirty = true;
    }

    public void Draw(EncrustationDisplay bed, float progress)
    {
        // A rebuilt membrane may replace a mesh between the physics and display updates.
        var instance = organelle.OrganelleGraphics switch
        {
            BacterialPilus pili when site < pili.Attachments.Count => pili.Attachments[site],
            MeshInstance3D single => single,
            _ => null,
        };

        if (instance == null || !GodotObject.IsInstanceValid(instance))
        {
            Release();
            return;
        }

        if (instance != mesh)
        {
            Release();
            mesh = instance;
            bool bacterial = organelle.OrganelleGraphics is BacterialPilus;
            float length = bacterial ? BacterialPilus.EditorReach / Constants.DEFAULT_HEX_SIZE :
                mesh.Mesh.GetAabb().End.Y;
            if (!bacterial)
                mesh.SetInstanceShaderParameter(LengthParameter, length);

            // The pad can sweep well outside the narrow resting mesh during a turn.
            originalBounds = mesh.CustomAabb;
            var extent = Vector3.One * (length * 4);
            mesh.CustomAabb = new Aabb(-extent, extent * 2);
            dirty = true;
        }

        if (!dirty && !bed.ReliefChanged)
            return;

        dirty = progress < 1;
        float start = ReachStart + stagger * 0.12f;
        float weight = MathUtils.SmoothStep((progress - start) / 0.16f);
        Vector3 tip;
        if (returned < 1)
        {
            // Lift towards the socket and swing ahead. A missing contact fades to the free shaft.
            var raised = mesh.GlobalPosition + (outward * 0.5f + bed.Normal * 0.25f) * reach;
            if (returned < 0.4f)
            {
                float t = MathUtils.SmoothStep(returned / 0.4f);
                tip = wasSupported ? bed.ContactPoint(previous).Lerp(raised, t) : raised;
                weight = wasSupported ? 1 : t;
            }
            else
            {
                float t = MathUtils.SmoothStep((returned - 0.4f) / 0.6f);
                tip = supported ? raised.Lerp(bed.ContactPoint(contact), t) : raised;
                weight = supported ? 1 : 1 - t;
            }
        }
        else
        {
            tip = supported ? bed.ContactPoint(contact) : default;
            if (!supported)
                weight = 0;
        }

        mesh.SetInstanceShaderParameter(GripParameter, new Vector4(tip.X, tip.Y, tip.Z, weight));
    }

    public void Release()
    {
        if (mesh != null && GodotObject.IsInstanceValid(mesh))
        {
            mesh.CustomAabb = originalBounds;
            mesh.SetInstanceShaderParameter(GripParameter, Vector4.Zero);
        }

        mesh = null;
    }
}
