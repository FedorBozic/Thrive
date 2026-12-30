namespace Systems;

using System.Runtime.CompilerServices;
using Arch.Core;
using Arch.Core.Extensions;
using Arch.System;
using Components;
using Godot;
using World = Arch.Core.World;

/// <summary>
///   Handles things related to <see cref="MicrobeShaderParameters"/>. This should run each frame and pause when
///   the game is paused.
/// </summary>
/// <remarks>
///   <para>
///     Only the Godot visuals are modified. The material and organelle collections are read-only here.
///   </para>
/// </remarks>
[ReadsComponent(typeof(EntityMaterial))]
[ReadsComponent(typeof(CellProperties))]
[ReadsComponent(typeof(CompoundStorage))]
[ReadsComponent(typeof(CompoundAbsorber))]
[ReadsComponent(typeof(OrganelleContainer))]
[RuntimeCost(8)]
[RunsOnFrame]
[RunsOnMainThread]
public partial class MicrobeShaderSystem : BaseSystem<World, float>
{
    // private readonly Lazy<Texture> noiseTexture = GD.Load<Texture>("res://assets/textures/dissolve_noise.tres");

    private readonly StringName dissolveValueName = new("dissolveValue");

    public MicrobeShaderSystem(World world) : base(world)
    {
    }

    // Only the live stage has a body of water in which particles can persist after a cell moves away.
    internal MineralShedding? Minerals { get; init; }

    public override void BeforeUpdate(in float delta)
    {
        Minerals?.BeginFrame(Settings.Instance.DisplayBackgroundParticles.Value);
    }

    public override void AfterUpdate(in float delta)
    {
        Minerals?.Advance(delta);
    }

    public override void Dispose()
    {
        Dispose(true);
        base.Dispose();
    }

    [Query]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Update([Data] in float delta, ref MicrobeShaderParameters shaderParameters,
        ref EntityMaterial entityMaterial, in Entity entity)
    {
        // Deposits can change on a simulation tick without starting an animation or rebuilding the mesh.
        Membrane? membrane = null;
        if (entity.Has<CellProperties>())
        {
            ref readonly var cell = ref entity.Get<CellProperties>();
            membrane = cell.CreatedMembrane;
            if (membrane != null && entity.Has<CompoundStorage>())
            {
                var bag = entity.Get<CompoundStorage>().Compounds;
                membrane.SetIronDeposit(cell.IsBacteria ? bag.FerricIronAttomoles : 0);
                membrane.SetSulfurDeposit(cell.IsBacteria ? bag.ElementalSulfurAttomoles : 0, cell.Morphology);

                if (membrane.EnzymeMaterial != null && entity.Has<CompoundAbsorber>())
                {
                    ref readonly var absorber = ref entity.Get<CompoundAbsorber>();
                    membrane.UpdateDissolvedUptake(shaderParameters.PlayAnimations ? 0 : absorber.DissolvedUptakeRate,
                        delta);
                    membrane.UpdateDigestion(shaderParameters.PlayAnimations ? null : absorber.ParticleContact, delta);
                }

                if (cell.IsBacteria && !shaderParameters.PlayAnimations && shaderParameters.DissolveValue == 0 &&
                    shaderParameters.RuptureLocation == 0)
                {
                    Minerals?.Emit(membrane, bag.FerricIronAttomoles, bag.ElementalSulfurAttomoles, delta);
                }
            }
        }

        if (shaderParameters.ParametersApplied && !shaderParameters.PlayAnimations)
            return;

        if (shaderParameters.PlayAnimations)
        {
            if (shaderParameters.DissolveAnimationSpeed != 0)
            {
                if (float.IsNaN(shaderParameters.DissolveValue))
                {
                    GD.PrintErr("Correcting NaN as dissolve shader parameter");
                    shaderParameters.DissolveValue = 0;
                }
                else if (shaderParameters.DissolveValue < 1)
                {
                    shaderParameters.DissolveValue += shaderParameters.DissolveAnimationSpeed * delta;

                    // Makes the engulfing animation fade out during dissolve
                    membrane?.HandleEngulfAnimation(false, delta);

                    if (shaderParameters.DissolveValue >= 1)
                    {
                        // Animation finished
                        shaderParameters.DissolveValue = 1;

                        // TODO: only set this to false if all animations are finished (if in the future more
                        // animations are added)
                        shaderParameters.PlayAnimations = false;
                    }
                }
            }
            else
            {
                GD.PrintErr("Entity has incorrectly enabled animations playing but no animation flag " +
                    "is turned on");
                shaderParameters.PlayAnimations = false;
            }
        }

        // Wait for the material to be defined
        if (entityMaterial.Materials == null)
            return;

        float progress = shaderParameters.DissolveValue;
        membrane?.PrepareRupture(shaderParameters.RuptureLocation);

        // Empty the interior after the tear opens, leaving the shell visible on its own.
        float interior = shaderParameters.RuptureLocation > 0 ?
            MathUtils.SmoothStep((progress - 0.09f) / 0.36f) :
            progress;
        foreach (var material in entityMaterial.Materials)
        {
            material.SetShaderParameter(dissolveValueName,
                ReferenceEquals(material, membrane?.MembraneShaderMaterial) ? progress : interior);

            // Dissolve texture must be set in the material set on the object; otherwise the dissolve animation
            // won't play correctly. It used to be the case that the old C# code set the noise texture here, but
            // now it is much simpler to just require it to be set in the scenes.
        }

        // The detached models outlive the interior and use their own dissolve clocks.
        if (shaderParameters.RuptureLocation > 0 && membrane != null)
        {
            if (entity.Has<OrganelleContainer>())
            {
                ref var container = ref entity.Get<OrganelleContainer>();
                membrane.UpdateCytoplasmSpill(progress, container.CreatedOrganelleVisuals, dissolveValueName,
                    container.Release);
            }
            else
            {
                membrane.UpdateCytoplasmSpill(progress, null, dissolveValueName, null);
            }
        }

        shaderParameters.ParametersApplied = true;
    }

    private void Dispose(bool disposing)
    {
        if (disposing)
        {
            Minerals?.Dispose();
            dissolveValueName.Dispose();
        }
    }
}
