using System;
using Godot;

/// <summary>
///   Shared structure card for cell-wide settings. Bacterial shape controls belong to the
///   icon's upgrade tree.
/// </summary>
public partial class MembraneCard : PanelContainer
{
#pragma warning disable CA2213 // Child controls
    private readonly OrganelleDial volume = new()
    {
        Name = "CellVolume",
        ShowSectorValue = true,
        Colour = new Color("61dcfa"),
        MinValue = 35,
        MaxValue = 800,
        Step = 5,
        Value = 100,
        ValueSuffix = "%",
    };

    private readonly OrganelleDial fluidity = new()
    {
        Name = "Fluidity",
        Colour = new Color("63ebbb"),
        ShowSectorValue = true,
    };

    private readonly OrganelleDial permeability = new()
    {
        Name = "IonPermeability",
        Colour = new Color("ffbf73"),
        MinValue = 70,
        MaxValue = 100,
        Step = 15,
        Value = 100,
        ValueSuffix = "%",
        ShowSectorValue = true,
    };

    public BacterialFormSelector Form { get; } = new();

    public Label Heading { get; } = new()
    {
        Name = "Heading",
        Text = "MEMBRANE",
        SizeFlagsHorizontal = SizeFlags.ExpandFill,
        TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
    };
#pragma warning restore CA2213

    internal OrganelleDial Volume => volume;
    internal OrganelleDial Fluidity => fluidity;
    internal OrganelleDial Permeability => permeability;

    public void Initialize(Slider rigidity, Action<int, bool> changeVolume,
        Action<MembraneComposition> changeComposition)
    {
        Name = "Membrane";
        var (_, _, face) = OrganelleCard.CreateFrame(this, new VBoxContainer(), Heading);

        volume.AccessibilityName = volume.ThriveTooltip = Localization.Translate("STRUCTURE_VOLUME");
        fluidity.AccessibilityName = fluidity.ThriveTooltip = Localization.Translate("STRUCTURE_FLUIDITY");
        permeability.AccessibilityName = permeability.ThriveTooltip =
            Localization.Translate("MEMBRANE_ION_PERMEABILITY");

        fluidity.MinValue = -rigidity.MaxValue;
        fluidity.MaxValue = -rigidity.MinValue;
        fluidity.Step = rigidity.Step;
        SetRigidity(rigidity.Value);

        // Configure sectors before adding the controls. Otherwise the second dial initializes as a half-ring.
        volume.SetSector(0, 3);
        fluidity.SetSector(2, 3);
        permeability.SetSector(1, 3);
        foreach (var dial in new[] { volume, fluidity, permeability })
        {
            dial.CustomMinimumSize = Vector2.One * OrganelleDial.Diameter;
            dial.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
            dial.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            face.AddChild(dial);
        }

        permeability.ValueChanged += _ =>
        {
            if (!permeability.Dragging)
                changeComposition(SelectedComposition());
        };
        permeability.DragEnded += _ => changeComposition(SelectedComposition());

        face.AddChild(Form);
        Form.VisibilityChanged += UpdateForm;
        UpdateForm();

        volume.ValueChanged += value => changeVolume((int)value - 100, volume.Dragging);
        volume.DragEnded += _ => changeVolume((int)volume.Value - 100, false);
        fluidity.ValueChanged += _ =>
        {
            if (!fluidity.Dragging)
                ApplyFluidity();
        };
        fluidity.DragEnded += _ => ApplyFluidity();

        void ApplyFluidity()
        {
            rigidity.Value = -fluidity.Value;
            SetRigidity(rigidity.Value);
        }

        MembraneComposition SelectedComposition()
        {
            return (MembraneComposition)(int)((permeability.MaxValue - permeability.Value) / permeability.Step);
        }

        void UpdateForm()
        {
            volume.Visible = Form.Visible;
            permeability.Visible = Form.Visible;
            fluidity.SetSector(Form.Visible ? 2 : 0, Form.Visible ? 3 : 0);
        }
    }

    public void SetComposition(MembraneComposition composition)
    {
        var shape = new MorphologySettings { Composition = composition };
        permeability.SetValueNoSignal(100 * shape.MembraneProperties.IonPermeability);
        permeability.QueueRedraw();
    }

    public void SetVolume(int change)
    {
        volume.SetValueNoSignal(100 + change);
        volume.QueueRedraw();
    }

    public void SetRigidity(double value)
    {
        fluidity.SetValueNoSignal(-value);
        fluidity.QueueRedraw();
    }
}
