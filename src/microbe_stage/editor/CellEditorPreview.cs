using System;
using System.Collections.Generic;
using System.Diagnostics;
using Arch.Core;
using Arch.Core.Extensions;
using Components;
using Godot;

/// <summary>
///   Owns the cell editor's visual-only microbe simulation and synchronises its preview species.
///   The editor supplies creation and update callbacks that run synchronously when the preview needs them.
/// </summary>
public sealed class CellEditorPreview : IDisposable
{
    private const float InjectorPreviewInterval = 4;

    /// <summary>
    ///   Uses the membrane and organelle systems from the microbe stage for the preview
    /// </summary>
    private MicrobeVisualOnlySimulation? previewSimulation;

    private MicrobeSpecies? previewMicrobeSpecies;
    private Entity previewMicrobe = Entity.Null;
    private double injectorPreviewDelay;
    private PlacedOrganelle? firingInjector;
    private int previewSite = -1;
    private double organicPreviewDelay;

    // The Godot parent owns and frees this node.
#pragma warning disable CA2213
    private Node3D? cellPreviewVisualsRoot;
#pragma warning restore CA2213

    /// <summary>
    ///   Cleared only after the preview layout has been applied, so changing tabs does not rebuild it unnecessarily
    /// </summary>
    private bool organellePositionsAreDirty = true;

    private Func<MicrobeSpecies> createSpecies = null!;
    private Action<MicrobeSpecies> copyEditedProperties = null!;

    public bool IsInitialized => cellPreviewVisualsRoot != null;

    public float? PreviewReassemblyRate { get; set; }

    public void Initialize(Node3D parent, Func<MicrobeSpecies> createSpecies,
        Action<MicrobeSpecies> copyEditedProperties)
    {
        this.createSpecies = createSpecies;
        this.copyEditedProperties = copyEditedProperties;

        previewSimulation = new MicrobeVisualOnlySimulation();

        // Just to make *absolutely* sure this value cannot point to an old world
        previewMicrobe = Entity.Null;

        cellPreviewVisualsRoot = new Node3D
        {
            Name = "CellPreviewVisuals",
        };

        parent.AddChild(cellPreviewVisualsRoot);
        previewSimulation.Init(cellPreviewVisualsRoot);
    }

    public bool EnsureCreated(bool previewMode)
    {
        if (previewSimulation == null)
            throw new InvalidOperationException("Component needs to be initialized first");

        if (previewSimulation.Disposed)
            throw new InvalidOperationException("Preview world simulation has been disposed already");

#if DEBUG
        if (previewMicrobe == default)
        {
            GD.PrintErr("Preview microbe should not be default initialized");
            Debugger.Break();
        }
#endif

        if (previewMicrobe.IsAliveAndNotNull() && previewMicrobeSpecies != null)
            return false;

        if (cellPreviewVisualsRoot == null)
        {
            throw new InvalidOperationException("Editor component not initialized yet (cell visuals root missing)");
        }

        previewMicrobeSpecies = createSpecies();
        previewMicrobe = previewSimulation.CreateVisualisationMicrobe(previewMicrobeSpecies);
        if (!previewMicrobe.IsAliveAndNotNull())
            throw new InvalidOperationException("Failed to create preview microbe");

        // Set its initial visibility
        cellPreviewVisualsRoot.Visible = previewMode;

        return true;
    }

    public void SetVisibility(bool visible)
    {
        cellPreviewVisualsRoot?.Visible = visible;
    }

    public void MarkLayoutDirty()
    {
        organellePositionsAreDirty = true;
    }

    /// <summary>
    ///   Updates the membrane and organelle placement when preview mode is enabled.
    ///   Root visibility only controls simulation ticks, not these synchronous layout updates.
    /// </summary>
    public void UpdateLayoutIfNeeded(bool previewMode)
    {
        if (previewMicrobeSpecies == null)
            return;

        // Don't redo the preview cell when not in the preview mode to avoid unnecessary lags
        if (!previewMode || !organellePositionsAreDirty)
            return;

        copyEditedProperties(previewMicrobeSpecies);

        // Keep the bacterial shape generator, but show it at the full editor hex scale.
        cellPreviewVisualsRoot!.Scale = previewMicrobeSpecies.IsBacteria ?
            Vector3.One / Constants.BACTERIA_CELL_SCALE :
            Vector3.One;

        // This is now just for applying changes in the species to the preview cell
        previewSimulation!.ApplyNewVisualisationMicrobeSpecies(previewMicrobe, previewMicrobeSpecies);

        injectorPreviewDelay = 1;
        firingInjector = null;
        previewSite = -1;
        organellePositionsAreDirty = false;
    }

    public void ApplyMorphology(MorphologySettings morphology)
    {
        if (previewMicrobeSpecies == null || !previewMicrobeSpecies.IsBacteria)
            return;

        if (previewMicrobeSpecies.Morphology.HydrolaseShare != morphology.HydrolaseShare ||
            previewMicrobeSpecies.Morphology.OrganicShare == 0)
        {
            organicPreviewDelay = 0;
        }

        previewMicrobeSpecies.Morphology = morphology;
        if (previewMicrobe.IsAliveAndNotNull())
            previewSimulation!.ApplyMicrobeMorphology(previewMicrobe, morphology);
    }

    public void ApplyRigidity(float value)
    {
        if (previewMicrobeSpecies == null)
            return;

        previewMicrobeSpecies.MembraneRigidity = value;

        if (previewMicrobe.IsAliveAndNotNull())
            previewSimulation!.ApplyMicrobeRigidity(previewMicrobe, previewMicrobeSpecies.MembraneRigidity);
    }

    public void PreviewExpression(IReadOnlyList<OrganelleTemplate> systems, MorphologySettings morphology,
        OrganelleTemplate? preview, float level, OrganelleSlider? slider = null)
    {
        if (!previewMicrobe.IsAliveAndNotNull())
            return;

        var membrane = previewMicrobe.Get<CellProperties>().CreatedMembrane;
        if (membrane == null)
            return;

        // The budget rings also preview the requested investment without changing the inherited layout.
        var appearance = CellAppearance.Calculate(systems, morphology, preview, level, slider);
        membrane.SetAppearance(appearance, ref previewMicrobe.Get<ColourAnimation>());
        if (FindInjector()?.OrganelleGraphics is ContractileInjector injector)
            injector.SetColour(appearance.MembraneColour);
    }

    public void PreviewPenetration(int level)
    {
        if (FindInjector()?.OrganelleGraphics is ContractileInjector injector)
            injector.SetPenetration(level);
    }

    public void ApplyMembrane(MembraneType membrane)
    {
        if (previewMicrobeSpecies == null)
            return;

        previewMicrobeSpecies.MembraneType = membrane;

        if (previewMicrobe.IsAliveAndNotNull())
            previewSimulation!.ApplyMicrobeMembraneType(previewMicrobe, membrane);
    }

    /// <summary>
    ///   Ticks the visual simulation when its root is visible. The editor controls its own processing gate.
    /// </summary>
    public void ProcessIfVisible(double delta, bool wireframeMode)
    {
        if (cellPreviewVisualsRoot!.Visible)
        {
            // Demonstrate contact and dissolved uptake separately, without creating food or changing reserves.
            if (previewMicrobe.IsAliveAndNotNull() && previewMicrobe.Has<CompoundAbsorber>())
            {
                ref var previewCell = ref previewMicrobe.Get<CellProperties>();
                ref var absorber = ref previewMicrobe.Get<CompoundAbsorber>();
                absorber.ParticleContact = null;
                absorber.DissolvedUptakeRate = 0;
                if (previewCell.Morphology.OrganicShare > 0 &&
                    previewCell.CreatedMembrane is { EnzymeMaterial: not null } membrane)
                {
                    organicPreviewDelay -= delta;
                    if (organicPreviewDelay <= 0)
                    {
                        if (previewCell.Morphology.HydrolaseShare > 0)
                            absorber.ParticleContact = Vector2.Right * membrane.EncompassingCircleRadius;

                        organicPreviewDelay = 4;
                    }

                    // Pass through a soluble plume halfway between the amber pulses, even with POM disabled.
                    double saturation = 1 - Math.Abs(organicPreviewDelay - 2);
                    if (saturation > 0)
                    {
                        var shape = previewCell.Morphology;
                        float area = shape.SurfaceArea / default(MorphologySettings).SurfaceArea;
                        absorber.DissolvedUptakeRate = (float)(DissolvedOrganics.MaximumRate(shape.OrganicShare, area) *
                            saturation);
                    }
                }
            }

            previewSimulation!.WireframeMode = wireframeMode;
            previewSimulation.ProcessAll((float)delta);

            // The visual simulation has no Jolt body or ATP pool. Preview a full stroke.
            if (previewMicrobe.IsAliveAndNotNull())
            {
                ref var cell = ref previewMicrobe.Get<CellProperties>();
                cell.CreatedMembrane?.PreviewStroke = (cell.Morphology.Compliance, cell.Morphology.StrokeStrength);

                PreviewInjector(delta);
            }
        }
    }

    public void Dispose()
    {
        previewSimulation?.Dispose();
        previewMicrobe = Entity.Null;
    }

    private void PreviewInjector(double delta)
    {
        // Leave the rebuilt sheath visible between demonstrations and rotate through the sites.
        injectorPreviewDelay -= delta;
        if (injectorPreviewDelay <= 0)
        {
            injectorPreviewDelay = InjectorPreviewInterval;
            firingInjector = FindInjector();
            ++previewSite;
        }

        if (firingInjector?.OrganelleGraphics is not ContractileInjector model || model.Attachments.Count == 0)
            return;

        previewSite %= model.Attachments.Count;
        var cycle = PreviewReassemblyRate is { } rate ?
            new InjectorCombat.Cycle(rate) : InjectorCombat.Cycle.From(firingInjector);
        float remaining = Math.Max(0, cycle.Duration - (float)(InjectorPreviewInterval - injectorPreviewDelay));
        model.ShowCycle(firingInjector.OrganelleAnimation!, cycle.AnimationTime(remaining), 0, previewSite);
        if (remaining <= 0)
            firingInjector = null;
    }

    private PlacedOrganelle? FindInjector()
    {
        if (!previewMicrobe.IsAliveAndNotNull())
            return null;

        var visuals = previewMicrobe.Get<OrganelleContainer>().CreatedOrganelleVisuals;
        if (visuals == null)
            return null;

        foreach (var organelle in visuals.Keys)
        {
            if (organelle.OrganelleGraphics is ContractileInjector)
                return organelle;
        }

        return null;
    }
}
