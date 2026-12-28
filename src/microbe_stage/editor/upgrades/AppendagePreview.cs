using System;
using System.Collections.Generic;
using Godot;

/// <summary>
///   Oblique view of this generation's edited membrane with private copies of all its appendages.
/// </summary>
public partial class AppendagePreview : SubViewportContainer
{
#pragma warning disable CA2213
    private BacterialAppendage? selected;
    private BacterialFlagellum? flagella;
    private BacterialPilus? pili;
    private ContractileInjector? injector;
    private MembranePointData? membrane;
#pragma warning restore CA2213

    private PilusUpgrades? installedPili;
    private FlagellarDistribution? installedMotors;
    private InjectorUpgrades? installedInjector;

    public void ApplyCell(OrganelleTemplate edited, IReadOnlyList<OrganelleTemplate> systems, ICellDefinition? cell)
    {
        if (membrane == null || selected == null)
            return;

        var traits = ConservedVisualTraits.ForCell(cell);
        foreach (var system in systems)
        {
            var definition = system.Definition;
            if (!definition.UsesBacterialLayout)
                continue;

            var model = selected;
            if (definition != edited.Definition)
            {
                if (!definition.TryGetGraphicsScene(system.Upgrades, out var scene, true))
                    continue;

                model = scene.LoadedScene.Instantiate<BacterialAppendage>();
                GetNode<SubViewport>("Viewport").AddChild(model);
            }

            if (model is ContractileInjector weapon)
            {
                injector = weapon;
                installedInjector = InjectorUpgrades.From(system.Upgrades);
                injector.SetPenetration(definition.PenetrationSlider!.Level(system.Upgrades));
                var colour = CellAppearance.Calculate(systems, membrane.Morphology).MembraneColour;
                injector.SetColour(colour);

                // An opaque proxy would hide every loaded sheath. Keep the silhouette and
                // use the same membrane pigment as the full-size cell.
                var body = GetNode<MeshInstance3D>("Viewport/Body");

                // Match the graph icons. The front of the cell (-Z) points left.
                GetNode<Camera3D>("Viewport/Camera").Rotation = new Vector3(-1.24f, -MathF.PI / 2, 0);
                body.MaterialOverride = new StandardMaterial3D
                {
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    AlbedoColor = new Color(colour, 0.35f),
                    RimEnabled = true,
                    Rim = 0.7f,
                };
                continue;
            }

            model.SetColour(traits.OrganelleTint(definition, Colors.White));
            if (model is BacterialFlagellum flagellum)
            {
                flagella = flagellum;
                installedMotors = (system.Upgrades?.CustomUpgradeData as FlagellumUpgrades)?.Distribution ??
                    default(FlagellarDistribution);
                flagellum.Configure(system.VisualOrigin, system.Upgrades);
            }
            else if (model is BacterialPilus fibres)
            {
                pili = fibres;
                installedPili = PilusUpgrades.From(system.Upgrades);
                fibres.Configure(system.VisualOrigin);
            }
        }

        flagella?.Arrange(membrane, installedMotors!.Value);
        pili?.Arrange(membrane, installedPili!, installedMotors);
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
        injector?.Arrange(surface, installedInjector!, installedMotors, draft);
        Fit(surface, pili);
    }

    public void UpdateMotors(MembranePointData surface, BacterialFlagellum flagellum, FlagellarDistribution draft)
    {
        flagellum.Arrange(surface, draft);
        pili?.Arrange(surface, installedPili!, draft);
        injector?.Arrange(surface, installedInjector!, draft, installedPili);
        Fit(surface, flagellum);
    }

    public void UpdateInjectors(InjectorUpgrades draft)
    {
        if (membrane == null || selected is not ContractileInjector model)
            return;

        model.Arrange(membrane, draft, installedMotors, installedPili);
        Fit(membrane, model);
    }

    private void Fit(MembranePointData surface, BacterialAppendage model)
    {
        var camera = GetNode<Camera3D>("Viewport/Camera");
        var view = new Transform3D(camera.Basis.Inverse(), Vector3.Zero);
        var bounds = view * surface.GeneratedMesh.GetAabb();
        Include(model);
        if (flagella != null && flagella != model)
            Include(flagella);
        if (pili != null && pili != model)
            Include(pili);
        if (injector != null && injector != model)
            Include(injector);

        camera.Position = camera.Basis * (bounds.GetCenter() + Vector3.Back * 40);
        camera.Size = 1.1f * Math.Max(bounds.Size.Y, bounds.Size.X / 1.75f);

        void Include(BacterialAppendage system)
        {
            foreach (var mesh in system.Attachments)
                bounds = bounds.Merge(view * mesh.Transform * mesh.CustomAabb);
        }
    }
}
