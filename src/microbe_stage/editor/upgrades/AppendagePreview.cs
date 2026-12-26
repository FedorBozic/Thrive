using System;
using System.Collections.Generic;
using Godot;

/// <summary>
///   Oblique view of this generation's edited membrane and a private copy of the selected system.
/// </summary>
public partial class AppendagePreview : SubViewportContainer
{
#pragma warning disable CA2213
    private BacterialAppendage? selected;
    private BacterialAppendage? companion;
    private MembranePointData? membrane;
#pragma warning restore CA2213

    private PilusUpgrades? installedPili;
    private FlagellarDistribution? installedMotors;

    public void ApplyCell(OrganelleTemplate edited, IReadOnlyList<OrganelleTemplate> systems, ICellDefinition? cell)
    {
        if (membrane == null || selected == null)
            return;

        var traits = ConservedVisualTraits.ForCell(cell);
        selected.SetColour(traits.OrganelleTint(edited.Definition, Colors.White));

        foreach (var system in systems)
        {
            var definition = system.Definition;
            if (definition.HasMovementComponent == edited.Definition.HasMovementComponent ||
                !definition.UsesBacterialLayout ||
                !definition.TryGetGraphicsScene(system.Upgrades, out var scene, true))
            {
                continue;
            }

            companion = scene.LoadedScene.Instantiate<BacterialAppendage>();
            companion.SetColour(traits.OrganelleTint(definition, Colors.White));
            GetNode<SubViewport>("Viewport").AddChild(companion);
            if (companion is BacterialFlagellum flagellum)
            {
                installedMotors = (system.Upgrades?.CustomUpgradeData as FlagellumUpgrades)?.Distribution ??
                    default(FlagellarDistribution);
                flagellum.Configure(system.VisualOrigin, system.Upgrades);
                flagellum.Arrange(membrane, installedMotors.Value);
            }
            else
            {
                installedPili = PilusUpgrades.From(system.Upgrades);
                ((BacterialPilus)companion).Configure(system.VisualOrigin);
            }

            return;
        }
    }

    public void Display(MembranePointData surface, BacterialAppendage model)
    {
        selected = model;
        membrane = surface;
        var viewport = GetNode<SubViewport>("Viewport");
        viewport.Msaa3D = Settings.Instance.MSAAResolution;
        viewport.GetNode<MeshInstance3D>("Body").Mesh = surface.GeneratedMesh;
        viewport.AddChild(model);
        Show();
    }

    public void UpdatePili(MembranePointData surface, BacterialPilus pili, PilusUpgrades draft)
    {
        pili.Arrange(surface, draft, installedMotors);
        Fit(surface, pili);
    }

    public void UpdateMotors(MembranePointData surface, BacterialFlagellum flagellum, FlagellarDistribution draft)
    {
        flagellum.Arrange(surface, draft);
        if (companion is BacterialPilus pili)
            pili.Arrange(surface, installedPili!, draft);

        Fit(surface, flagellum);
    }

    private void Fit(MembranePointData surface, BacterialAppendage model)
    {
        var camera = GetNode<Camera3D>("Viewport/Camera");
        var view = new Transform3D(camera.Basis.Inverse(), Vector3.Zero);
        var bounds = view * surface.GeneratedMesh.GetAabb();
        Include(model);
        if (companion != null)
            Include(companion);

        camera.Position = camera.Basis * (bounds.GetCenter() + Vector3.Back * 40);
        camera.Size = 1.1f * Math.Max(bounds.Size.Y, bounds.Size.X / 1.75f);

        void Include(BacterialAppendage system)
        {
            foreach (var mesh in system.Attachments)
                bounds = bounds.Merge(view * mesh.Transform * mesh.CustomAabb);
        }
    }
}
