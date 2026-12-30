// Automatically generated file. DO NOT EDIT!
// Run GenerateThreadedSystems to generate this file
using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Godot;

public partial class MicrobeWorldSimulation
{
    private readonly SimulationThreadGroup simulationThreads = new();
    private SimpleBarrier barrier1 = null!;

    private void InitGenerated()
    {
        barrier1 = new SimpleBarrier(2, simulationThreads.Token);
    }

    private void OnProcessFixedWithThreads(float delta)
    {
        simulationThreads.Token.ThrowIfCancellationRequested();

        var background1 = new Task(() =>
            {
                try
                {
                    simulationThreads.Token.ThrowIfCancellationRequested();

                    // Timeslot 1 on thread 2
                    simpleShapeCreatorSystem.BeforeUpdate(delta);
                    simpleShapeCreatorSystem.Update(delta);
                    simpleShapeCreatorSystem.AfterUpdate(delta);
                    entitySignalingSystem.BeforeUpdate(delta);
                    entitySignalingSystem.Update(delta);
                    entitySignalingSystem.AfterUpdate(delta);
                    countLimitedDespawnSystem.BeforeUpdate(delta);
                    countLimitedDespawnSystem.Update(delta);
                    countLimitedDespawnSystem.AfterUpdate(delta);
                    MicrobeTerrainSystem.BeforeUpdate(delta);
                    MicrobeTerrainSystem.Update(delta);
                    MicrobeTerrainSystem.AfterUpdate(delta);
                    barrier1.SignalAndWait();

                    // Timeslot 2 on thread 2
                    microbePhysicsCreationAndSizeSystem.BeforeUpdate(delta);
                    microbePhysicsCreationAndSizeSystem.Update(delta);
                    microbePhysicsCreationAndSizeSystem.AfterUpdate(delta);
                    microbeDivisionClippingSystem.BeforeUpdate(delta);
                    microbeDivisionClippingSystem.Update(delta);
                    microbeDivisionClippingSystem.AfterUpdate(delta);
                    colonyCompoundDistributionSystem.BeforeUpdate(delta);
                    colonyCompoundDistributionSystem.Update(delta);
                    colonyCompoundDistributionSystem.AfterUpdate(delta);
                    barrier1.SignalAndWait();

                    // Timeslot 3 on thread 2
                    irradiationSystem.BeforeUpdate(delta);
                    irradiationSystem.Update(delta);
                    irradiationSystem.AfterUpdate(delta);
                    barrier1.SignalAndWait();

                    // Timeslot 4 on thread 2
                    physicsCollisionManagementSystem.BeforeUpdate(delta);
                    physicsCollisionManagementSystem.Update(delta);
                    physicsCollisionManagementSystem.AfterUpdate(delta);
                    barrier1.SignalAndWait();

                    // Timeslot 5 on thread 2
                    physicsUpdateAndPositionSystem.BeforeUpdate(delta);
                    physicsUpdateAndPositionSystem.Update(delta);
                    physicsUpdateAndPositionSystem.AfterUpdate(delta);
                    damageOnTouchSystem.BeforeUpdate(delta);
                    damageOnTouchSystem.Update(delta);
                    damageOnTouchSystem.AfterUpdate(delta);
                    toxinCollisionSystem.BeforeUpdate(delta);
                    toxinCollisionSystem.Update(delta);
                    toxinCollisionSystem.AfterUpdate(delta);
                    attachedEntityPositionSystem.BeforeUpdate(delta);
                    attachedEntityPositionSystem.Update(delta);
                    attachedEntityPositionSystem.AfterUpdate(delta);
                    microbeCollisionSoundSystem.BeforeUpdate(delta);
                    microbeCollisionSoundSystem.Update(delta);
                    microbeCollisionSoundSystem.AfterUpdate(delta);
                    barrier1.SignalAndWait();

                    // Timeslot 6 on thread 2
                    osmoregulationAndHealingSystem.BeforeUpdate(delta);
                    osmoregulationAndHealingSystem.Update(delta);
                    osmoregulationAndHealingSystem.AfterUpdate(delta);
                    radiationDamageSystem.BeforeUpdate(delta);
                    radiationDamageSystem.Update(delta);
                    radiationDamageSystem.AfterUpdate(delta);
                    microbeTemporaryEffectsSystem.BeforeUpdate(delta);
                    microbeTemporaryEffectsSystem.Update(delta);
                    microbeTemporaryEffectsSystem.AfterUpdate(delta);
                    barrier1.SignalAndWait();
                    barrier1.SignalAndWait();

                    // Timeslot 8 on thread 2
                    TimedLifeSystem.BeforeUpdate(delta);
                    TimedLifeSystem.Update(delta);
                    TimedLifeSystem.AfterUpdate(delta);
                    barrier1.SignalAndWait();

                    // Timeslot 9 on thread 2
                    siderophoreSystem.BeforeUpdate(delta);
                    siderophoreSystem.Update(delta);
                    siderophoreSystem.AfterUpdate(delta);
                    engulfedDigestionSystem.BeforeUpdate(delta);
                    engulfedDigestionSystem.Update(delta);
                    engulfedDigestionSystem.AfterUpdate(delta);
                    allCompoundsVentingSystem.BeforeUpdate(delta);
                    allCompoundsVentingSystem.Update(delta);
                    allCompoundsVentingSystem.AfterUpdate(delta);
                    barrier1.SignalAndWait();

                    // Timeslot 10 on thread 2
                    engulfedHandlingSystem.BeforeUpdate(delta);
                    engulfedHandlingSystem.Update(delta);
                    engulfedHandlingSystem.AfterUpdate(delta);
                    multicellularGrowthSystem.BeforeUpdate(delta);
                    multicellularGrowthSystem.Update(delta);
                    multicellularGrowthSystem.AfterUpdate(delta);
                    barrier1.SignalAndWait();

                    // Timeslot 11 on thread 2
                    organelleComponentFetchSystem.BeforeUpdate(delta);
                    organelleComponentFetchSystem.Update(delta);
                    organelleComponentFetchSystem.AfterUpdate(delta);
                    colonyStatsUpdateSystem.BeforeUpdate(delta);
                    colonyStatsUpdateSystem.Update(delta);
                    colonyStatsUpdateSystem.AfterUpdate(delta);
                    barrier1.SignalAndWait();
                    barrier1.SignalAndWait();

                    // Timeslot 13 on thread 2
                    microbeMovementSoundSystem.BeforeUpdate(delta);
                    microbeMovementSoundSystem.Update(delta);
                    microbeMovementSoundSystem.AfterUpdate(delta);
                    barrier1.SignalAndWait();

                    // Timeslot 14 on thread 2
                    physicsBodyControlSystem.BeforeUpdate(delta);
                    physicsBodyControlSystem.Update(delta);
                    physicsBodyControlSystem.AfterUpdate(delta);
                    colonyBindingSystem.BeforeUpdate(delta);
                    colonyBindingSystem.Update(delta);
                    colonyBindingSystem.AfterUpdate(delta);
                    delayedColonyOperationSystem.BeforeUpdate(delta);
                    delayedColonyOperationSystem.Update(delta);
                    delayedColonyOperationSystem.AfterUpdate(delta);
                    microbeDeathSystem.BeforeUpdate(delta);
                    microbeDeathSystem.Update(delta);
                    microbeDeathSystem.AfterUpdate(delta);
                    microbeFlashingSystem.BeforeUpdate(delta);
                    microbeFlashingSystem.Update(delta);
                    microbeFlashingSystem.AfterUpdate(delta);
                    barrier1.SignalAndWait();

                    // Timeslot 15 on thread 2
                    microbeEventCallbackSystem.BeforeUpdate(delta);
                    microbeEventCallbackSystem.Update(delta);
                    microbeEventCallbackSystem.AfterUpdate(delta);
                    barrier1.SignalAndWait();

                    // Timeslot 16 on thread 2
                    damageSoundSystem.BeforeUpdate(delta);
                    damageSoundSystem.Update(delta);
                    damageSoundSystem.AfterUpdate(delta);
                    barrier1.SignalAndWait();

                    barrier1.SignalAndWait();
                }
                catch (Exception e)
                {
                    simulationThreads.Abort(e);
                }
            });

        int startedWorkers = 0;
        try
        {
            TaskExecutor.Instance.AddTask(background1);
            ++startedWorkers;

            // Timeslot 1 on thread 1
            endosymbiontOrganelleSystem.BeforeUpdate(delta);
            endosymbiontOrganelleSystem.Update(delta);
            endosymbiontOrganelleSystem.AfterUpdate(delta);
            spatialAnimationSystem.BeforeUpdate(delta);
            spatialAnimationSystem.Update(delta);
            spatialAnimationSystem.AfterUpdate(delta);
            microbeVisualsSystem.BeforeUpdate(delta);
            microbeVisualsSystem.Update(delta);
            microbeVisualsSystem.AfterUpdate(delta);
            barrier1.SignalAndWait();

            // Timeslot 2 on thread 1
            pathBasedSceneLoader.BeforeUpdate(delta);
            pathBasedSceneLoader.Update(delta);
            pathBasedSceneLoader.AfterUpdate(delta);
            strainSystem.BeforeUpdate(delta);
            strainSystem.Update(delta);
            strainSystem.AfterUpdate(delta);
            predefinedVisualLoaderSystem.BeforeUpdate(delta);
            predefinedVisualLoaderSystem.Update(delta);
            predefinedVisualLoaderSystem.AfterUpdate(delta);
            barrier1.SignalAndWait();

            // Timeslot 3 on thread 1
            collisionShapeLoaderSystem.BeforeUpdate(delta);
            collisionShapeLoaderSystem.Update(delta);
            collisionShapeLoaderSystem.AfterUpdate(delta);
            physicsBodyCreationSystem.BeforeUpdate(delta);
            physicsBodyCreationSystem.Update(delta);
            physicsBodyCreationSystem.AfterUpdate(delta);
            barrier1.SignalAndWait();

            // Timeslot 4 on thread 1
            microbeHeatAccumulationSystem.BeforeUpdate(delta);
            microbeHeatAccumulationSystem.Update(delta);
            microbeHeatAccumulationSystem.AfterUpdate(delta);
            compoundAbsorptionSystem.BeforeUpdate(delta);
            compoundAbsorptionSystem.Update(delta);
            compoundAbsorptionSystem.AfterUpdate(delta);
            barrier1.SignalAndWait();

            // Timeslot 5 on thread 1
            ProcessSystem.BeforeUpdate(delta);
            ProcessSystem.Update(delta);
            ProcessSystem.AfterUpdate(delta);
            barrier1.SignalAndWait();

            // Timeslot 6 on thread 1
            physicsBodyDisablingSystem.BeforeUpdate(delta);
            physicsBodyDisablingSystem.Update(delta);
            physicsBodyDisablingSystem.AfterUpdate(delta);
            cellBurstEffectSystem.BeforeUpdate(delta);
            cellBurstEffectSystem.Update(delta);
            cellBurstEffectSystem.AfterUpdate(delta);
            gameteSystem.BeforeUpdate(delta);
            gameteSystem.Update(delta);
            gameteSystem.AfterUpdate(delta);
            animationControlSystem.BeforeUpdate(delta);
            animationControlSystem.Update(delta);
            animationControlSystem.AfterUpdate(delta);
            entityMaterialFetchSystem.BeforeUpdate(delta);
            entityMaterialFetchSystem.Update(delta);
            entityMaterialFetchSystem.AfterUpdate(delta);
            soundListenerSystem.BeforeUpdate(delta);
            soundListenerSystem.Update(delta);
            soundListenerSystem.AfterUpdate(delta);
            microbeRenderPrioritySystem.BeforeUpdate(delta);
            microbeRenderPrioritySystem.Update(delta);
            microbeRenderPrioritySystem.AfterUpdate(delta);
            intercellularMatrixSystem.BeforeUpdate(delta);
            intercellularMatrixSystem.Update(delta);
            intercellularMatrixSystem.AfterUpdate(delta);
            CameraFollowSystem.BeforeUpdate(delta);
            CameraFollowSystem.Update(delta);
            CameraFollowSystem.AfterUpdate(delta);
            FluidCurrentsSystem.BeforeUpdate(delta);
            FluidCurrentsSystem.Update(delta);
            FluidCurrentsSystem.AfterUpdate(delta);
            barrier1.SignalAndWait();

            // Timeslot 7 on thread 1
            engulfingSystem.BeforeUpdate(delta);
            engulfingSystem.Update(delta);
            engulfingSystem.AfterUpdate(delta);
            barrier1.SignalAndWait();

            // Timeslot 8 on thread 1
            microbeReproductionSystem.BeforeUpdate(delta);
            microbeReproductionSystem.Update(delta);
            microbeReproductionSystem.AfterUpdate(delta);
            barrier1.SignalAndWait();

            // Timeslot 9 on thread 1
            spatialAttachSystem.BeforeUpdate(delta);
            spatialAttachSystem.Update(delta);
            spatialAttachSystem.AfterUpdate(delta);
            barrier1.SignalAndWait();

            // Timeslot 10 on thread 1
            SpawnSystem.BeforeUpdate(delta);
            SpawnSystem.Update(delta);
            SpawnSystem.AfterUpdate(delta);
            disallowPlayerBodySleepSystem.BeforeUpdate(delta);
            disallowPlayerBodySleepSystem.Update(delta);
            disallowPlayerBodySleepSystem.AfterUpdate(delta);
            barrier1.SignalAndWait();

            // Timeslot 11 on thread 1
            unneededCompoundVentingSystem.BeforeUpdate(delta);
            unneededCompoundVentingSystem.Update(delta);
            unneededCompoundVentingSystem.AfterUpdate(delta);
            barrier1.SignalAndWait();

            // Timeslot 12 on thread 1
            if (RunAI)
            {
                microbeAI.BeforeUpdate(delta);
                microbeAI.ReportPotentialPlayerPosition(reportedPlayerPosition);
                microbeAI.Update(delta);
                microbeAI.AfterUpdate(delta);
            }

            microbeEmissionSystem.BeforeUpdate(delta);
            microbeEmissionSystem.Update(delta);
            microbeEmissionSystem.AfterUpdate(delta);
            microbeMovementSystem.BeforeUpdate(delta);
            microbeMovementSystem.Update(delta);
            microbeMovementSystem.AfterUpdate(delta);
            barrier1.SignalAndWait();

            // Timeslot 13 on thread 1
            organelleTickSystem.BeforeUpdate(delta);
            organelleTickSystem.Update(delta);
            organelleTickSystem.AfterUpdate(delta);
            barrier1.SignalAndWait();

            // Timeslot 14 on thread 1
            entityLightSystem.BeforeUpdate(delta);
            entityLightSystem.Update(delta);
            entityLightSystem.AfterUpdate(delta);
            spatialPositionSystem.BeforeUpdate(delta);
            spatialPositionSystem.Update(delta);
            spatialPositionSystem.AfterUpdate(delta);
            barrier1.SignalAndWait();
            barrier1.SignalAndWait();

            // Timeslot 16 on thread 1
            fadeOutActionSystem.BeforeUpdate(delta);
            fadeOutActionSystem.Update(delta);
            fadeOutActionSystem.AfterUpdate(delta);
            physicsSensorSystem.BeforeUpdate(delta);
            physicsSensorSystem.Update(delta);
            physicsSensorSystem.AfterUpdate(delta);
            barrier1.SignalAndWait();

            // Timeslot 17 on thread 1
            soundEffectSystem.BeforeUpdate(delta);
            soundEffectSystem.Update(delta);
            soundEffectSystem.AfterUpdate(delta);

            barrier1.SignalAndWait();
        }
        catch (Exception error)
        {
            var failure = simulationThreads.AbortAndWait(error, startedWorkers, background1);
            var e = failure.SourceException;
            GD.PrintErr("Simulation system failure (threaded run): " + e);

#if DEBUG
            if (Debugger.IsAttached)
                Debugger.Break();
#endif

            failure.Throw();
        }

        // Catch for extra system run safety (for debugging why higher level catches don't get errors)
        try
        {

            reportedPlayerPosition = null;
        }
        catch (Exception e)
        {
            GD.PrintErr("Simulation system failure (processing end actions): " + e);

#if DEBUG
            if (Debugger.IsAttached)
                Debugger.Break();
#endif

            throw;
        }
    }

    private void OnProcessFixedWithoutThreads(float delta)
    {
        // This variant doesn't use threading, use when not enough threads are available
        // or threaded run would be slower (or just for debugging)

        // Catch for extra system run safety (for debugging why higher level catches don't get errors)
        try
        {
            collisionShapeLoaderSystem.BeforeUpdate(delta);
            collisionShapeLoaderSystem.Update(delta);
            collisionShapeLoaderSystem.AfterUpdate(delta);
            endosymbiontOrganelleSystem.BeforeUpdate(delta);
            endosymbiontOrganelleSystem.Update(delta);
            endosymbiontOrganelleSystem.AfterUpdate(delta);
            microbeVisualsSystem.BeforeUpdate(delta);
            microbeVisualsSystem.Update(delta);
            microbeVisualsSystem.AfterUpdate(delta);
            spatialAnimationSystem.BeforeUpdate(delta);
            spatialAnimationSystem.Update(delta);
            spatialAnimationSystem.AfterUpdate(delta);
            microbePhysicsCreationAndSizeSystem.BeforeUpdate(delta);
            microbePhysicsCreationAndSizeSystem.Update(delta);
            microbePhysicsCreationAndSizeSystem.AfterUpdate(delta);
            microbeHeatAccumulationSystem.BeforeUpdate(delta);
            microbeHeatAccumulationSystem.Update(delta);
            microbeHeatAccumulationSystem.AfterUpdate(delta);
            simpleShapeCreatorSystem.BeforeUpdate(delta);
            simpleShapeCreatorSystem.Update(delta);
            simpleShapeCreatorSystem.AfterUpdate(delta);
            physicsBodyCreationSystem.BeforeUpdate(delta);
            physicsBodyCreationSystem.Update(delta);
            physicsBodyCreationSystem.AfterUpdate(delta);
            physicsUpdateAndPositionSystem.BeforeUpdate(delta);
            physicsUpdateAndPositionSystem.Update(delta);
            physicsUpdateAndPositionSystem.AfterUpdate(delta);
            physicsBodyDisablingSystem.BeforeUpdate(delta);
            physicsBodyDisablingSystem.Update(delta);
            physicsBodyDisablingSystem.AfterUpdate(delta);
            microbeDivisionClippingSystem.BeforeUpdate(delta);
            microbeDivisionClippingSystem.Update(delta);
            microbeDivisionClippingSystem.AfterUpdate(delta);
            physicsCollisionManagementSystem.BeforeUpdate(delta);
            physicsCollisionManagementSystem.Update(delta);
            physicsCollisionManagementSystem.AfterUpdate(delta);
            colonyCompoundDistributionSystem.BeforeUpdate(delta);
            colonyCompoundDistributionSystem.Update(delta);
            colonyCompoundDistributionSystem.AfterUpdate(delta);
            siderophoreSystem.BeforeUpdate(delta);
            siderophoreSystem.Update(delta);
            siderophoreSystem.AfterUpdate(delta);
            engulfingSystem.BeforeUpdate(delta);
            engulfingSystem.Update(delta);
            engulfingSystem.AfterUpdate(delta);
            damageOnTouchSystem.BeforeUpdate(delta);
            damageOnTouchSystem.Update(delta);
            damageOnTouchSystem.AfterUpdate(delta);
            toxinCollisionSystem.BeforeUpdate(delta);
            toxinCollisionSystem.Update(delta);
            toxinCollisionSystem.AfterUpdate(delta);
            attachedEntityPositionSystem.BeforeUpdate(delta);
            attachedEntityPositionSystem.Update(delta);
            attachedEntityPositionSystem.AfterUpdate(delta);
            engulfedDigestionSystem.BeforeUpdate(delta);
            engulfedDigestionSystem.Update(delta);
            engulfedDigestionSystem.AfterUpdate(delta);
            engulfedHandlingSystem.BeforeUpdate(delta);
            engulfedHandlingSystem.Update(delta);
            engulfedHandlingSystem.AfterUpdate(delta);
            allCompoundsVentingSystem.BeforeUpdate(delta);
            allCompoundsVentingSystem.Update(delta);
            allCompoundsVentingSystem.AfterUpdate(delta);
            irradiationSystem.BeforeUpdate(delta);
            irradiationSystem.Update(delta);
            irradiationSystem.AfterUpdate(delta);
            compoundAbsorptionSystem.BeforeUpdate(delta);
            compoundAbsorptionSystem.Update(delta);
            compoundAbsorptionSystem.AfterUpdate(delta);
            ProcessSystem.BeforeUpdate(delta);
            ProcessSystem.Update(delta);
            ProcessSystem.AfterUpdate(delta);
            multicellularGrowthSystem.BeforeUpdate(delta);
            multicellularGrowthSystem.Update(delta);
            multicellularGrowthSystem.AfterUpdate(delta);
            osmoregulationAndHealingSystem.BeforeUpdate(delta);
            osmoregulationAndHealingSystem.Update(delta);
            osmoregulationAndHealingSystem.AfterUpdate(delta);
            microbeReproductionSystem.BeforeUpdate(delta);
            microbeReproductionSystem.Update(delta);
            microbeReproductionSystem.AfterUpdate(delta);
            unneededCompoundVentingSystem.BeforeUpdate(delta);
            unneededCompoundVentingSystem.Update(delta);
            unneededCompoundVentingSystem.AfterUpdate(delta);
            pathBasedSceneLoader.BeforeUpdate(delta);
            pathBasedSceneLoader.Update(delta);
            pathBasedSceneLoader.AfterUpdate(delta);
            predefinedVisualLoaderSystem.BeforeUpdate(delta);
            predefinedVisualLoaderSystem.Update(delta);
            predefinedVisualLoaderSystem.AfterUpdate(delta);
            cellBurstEffectSystem.BeforeUpdate(delta);
            cellBurstEffectSystem.Update(delta);
            cellBurstEffectSystem.AfterUpdate(delta);
            entitySignalingSystem.BeforeUpdate(delta);
            entitySignalingSystem.Update(delta);
            entitySignalingSystem.AfterUpdate(delta);
            organelleComponentFetchSystem.BeforeUpdate(delta);
            organelleComponentFetchSystem.Update(delta);
            organelleComponentFetchSystem.AfterUpdate(delta);
            strainSystem.BeforeUpdate(delta);
            strainSystem.Update(delta);
            strainSystem.AfterUpdate(delta);
            radiationDamageSystem.BeforeUpdate(delta);
            radiationDamageSystem.Update(delta);
            radiationDamageSystem.AfterUpdate(delta);
            TimedLifeSystem.BeforeUpdate(delta);
            TimedLifeSystem.Update(delta);
            TimedLifeSystem.AfterUpdate(delta);
            if (RunAI)
            {
                microbeAI.BeforeUpdate(delta);
                microbeAI.ReportPotentialPlayerPosition(reportedPlayerPosition);
                microbeAI.Update(delta);
                microbeAI.AfterUpdate(delta);
            }

            microbeEmissionSystem.BeforeUpdate(delta);
            microbeEmissionSystem.Update(delta);
            microbeEmissionSystem.AfterUpdate(delta);
            microbeTemporaryEffectsSystem.BeforeUpdate(delta);
            microbeTemporaryEffectsSystem.Update(delta);
            microbeTemporaryEffectsSystem.AfterUpdate(delta);
            microbeMovementSystem.BeforeUpdate(delta);
            microbeMovementSystem.Update(delta);
            microbeMovementSystem.AfterUpdate(delta);
            gameteSystem.BeforeUpdate(delta);
            gameteSystem.Update(delta);
            gameteSystem.AfterUpdate(delta);
            physicsBodyControlSystem.BeforeUpdate(delta);
            physicsBodyControlSystem.Update(delta);
            physicsBodyControlSystem.AfterUpdate(delta);
            colonyBindingSystem.BeforeUpdate(delta);
            colonyBindingSystem.Update(delta);
            colonyBindingSystem.AfterUpdate(delta);
            organelleTickSystem.BeforeUpdate(delta);
            organelleTickSystem.Update(delta);
            organelleTickSystem.AfterUpdate(delta);
            entityLightSystem.BeforeUpdate(delta);
            entityLightSystem.Update(delta);
            entityLightSystem.AfterUpdate(delta);
            animationControlSystem.BeforeUpdate(delta);
            animationControlSystem.Update(delta);
            animationControlSystem.AfterUpdate(delta);
            entityMaterialFetchSystem.BeforeUpdate(delta);
            entityMaterialFetchSystem.Update(delta);
            entityMaterialFetchSystem.AfterUpdate(delta);
            spatialAttachSystem.BeforeUpdate(delta);
            spatialAttachSystem.Update(delta);
            spatialAttachSystem.AfterUpdate(delta);
            spatialPositionSystem.BeforeUpdate(delta);
            spatialPositionSystem.Update(delta);
            spatialPositionSystem.AfterUpdate(delta);
            countLimitedDespawnSystem.BeforeUpdate(delta);
            countLimitedDespawnSystem.Update(delta);
            countLimitedDespawnSystem.AfterUpdate(delta);
            delayedColonyOperationSystem.BeforeUpdate(delta);
            delayedColonyOperationSystem.Update(delta);
            delayedColonyOperationSystem.AfterUpdate(delta);
            MicrobeTerrainSystem.BeforeUpdate(delta);
            MicrobeTerrainSystem.Update(delta);
            MicrobeTerrainSystem.AfterUpdate(delta);
            SpawnSystem.BeforeUpdate(delta);
            SpawnSystem.Update(delta);
            SpawnSystem.AfterUpdate(delta);
            colonyStatsUpdateSystem.BeforeUpdate(delta);
            colonyStatsUpdateSystem.Update(delta);
            colonyStatsUpdateSystem.AfterUpdate(delta);
            microbeDeathSystem.BeforeUpdate(delta);
            microbeDeathSystem.Update(delta);
            microbeDeathSystem.AfterUpdate(delta);
            microbeEventCallbackSystem.BeforeUpdate(delta);
            microbeEventCallbackSystem.Update(delta);
            microbeEventCallbackSystem.AfterUpdate(delta);
            fadeOutActionSystem.BeforeUpdate(delta);
            fadeOutActionSystem.Update(delta);
            fadeOutActionSystem.AfterUpdate(delta);
            physicsSensorSystem.BeforeUpdate(delta);
            physicsSensorSystem.Update(delta);
            physicsSensorSystem.AfterUpdate(delta);
            microbeFlashingSystem.BeforeUpdate(delta);
            microbeFlashingSystem.Update(delta);
            microbeFlashingSystem.AfterUpdate(delta);
            damageSoundSystem.BeforeUpdate(delta);
            damageSoundSystem.Update(delta);
            damageSoundSystem.AfterUpdate(delta);
            microbeCollisionSoundSystem.BeforeUpdate(delta);
            microbeCollisionSoundSystem.Update(delta);
            microbeCollisionSoundSystem.AfterUpdate(delta);
            microbeMovementSoundSystem.BeforeUpdate(delta);
            microbeMovementSoundSystem.Update(delta);
            microbeMovementSoundSystem.AfterUpdate(delta);
            soundEffectSystem.BeforeUpdate(delta);
            soundEffectSystem.Update(delta);
            soundEffectSystem.AfterUpdate(delta);
            soundListenerSystem.BeforeUpdate(delta);
            soundListenerSystem.Update(delta);
            soundListenerSystem.AfterUpdate(delta);
            microbeRenderPrioritySystem.BeforeUpdate(delta);
            microbeRenderPrioritySystem.Update(delta);
            microbeRenderPrioritySystem.AfterUpdate(delta);
            intercellularMatrixSystem.BeforeUpdate(delta);
            intercellularMatrixSystem.Update(delta);
            intercellularMatrixSystem.AfterUpdate(delta);
            CameraFollowSystem.BeforeUpdate(delta);
            CameraFollowSystem.Update(delta);
            CameraFollowSystem.AfterUpdate(delta);
            FluidCurrentsSystem.BeforeUpdate(delta);
            FluidCurrentsSystem.Update(delta);
            FluidCurrentsSystem.AfterUpdate(delta);
            disallowPlayerBodySleepSystem.BeforeUpdate(delta);
            disallowPlayerBodySleepSystem.Update(delta);
            disallowPlayerBodySleepSystem.AfterUpdate(delta);
        }
        catch (Exception e)
        {
            GD.PrintErr("Simulation system failure (processing without threads): " + e);

#if DEBUG
            if (Debugger.IsAttached)
                Debugger.Break();
#endif

            throw;
        }

        // Catch for extra system run safety (for debugging why higher level catches don't get errors)
        try
        {

            reportedPlayerPosition = null;
        }
        catch (Exception e)
        {
            GD.PrintErr("Simulation system failure (processing end actions): " + e);

#if DEBUG
            if (Debugger.IsAttached)
                Debugger.Break();
#endif

            throw;
        }
    }

    private void OnProcessFrameLogicGenerated(float delta)
    {
        // NOTE: not currently ran in parallel due to low frame system count
        // Catch for extra system run safety (for debugging why higher level catches don't get errors)
        try
        {
            colourAnimationSystem.BeforeUpdate(delta);
            colourAnimationSystem.Update(delta);
            colourAnimationSystem.AfterUpdate(delta);
            microbeShaderSystem.BeforeUpdate(delta);
            microbeShaderSystem.Update(delta);
            microbeShaderSystem.AfterUpdate(delta);
            tintColourApplyingSystem.BeforeUpdate(delta);
            tintColourApplyingSystem.Update(delta);
            tintColourApplyingSystem.AfterUpdate(delta);
        }
        catch (Exception e)
        {
            GD.PrintErr("Simulation system failure (simple running group method): " + e);

#if DEBUG
            if (Debugger.IsAttached)
                Debugger.Break();
#endif

            throw;
        }
    }

    private void RunSystemInits()
    {
        // Simple init of each system in sequence (most systems don't use this)
        pathBasedSceneLoader.Initialize();
        predefinedVisualLoaderSystem.Initialize();
        endosymbiontOrganelleSystem.Initialize();
        spatialAnimationSystem.Initialize();
        microbeVisualsSystem.Initialize();
        animationControlSystem.Initialize();
        collisionShapeLoaderSystem.Initialize();
        simpleShapeCreatorSystem.Initialize();
        microbePhysicsCreationAndSizeSystem.Initialize();
        microbeHeatAccumulationSystem.Initialize();
        physicsBodyCreationSystem.Initialize();
        physicsUpdateAndPositionSystem.Initialize();
        microbeDivisionClippingSystem.Initialize();
        physicsCollisionManagementSystem.Initialize();
        damageOnTouchSystem.Initialize();
        siderophoreSystem.Initialize();
        physicsBodyDisablingSystem.Initialize();
        colonyCompoundDistributionSystem.Initialize();
        engulfingSystem.Initialize();
        toxinCollisionSystem.Initialize();
        attachedEntityPositionSystem.Initialize();
        engulfedDigestionSystem.Initialize();
        engulfedHandlingSystem.Initialize();
        allCompoundsVentingSystem.Initialize();
        irradiationSystem.Initialize();
        compoundAbsorptionSystem.Initialize();
        entitySignalingSystem.Initialize();
        ProcessSystem.Initialize();
        multicellularGrowthSystem.Initialize();
        osmoregulationAndHealingSystem.Initialize();
        microbeReproductionSystem.Initialize();
        organelleComponentFetchSystem.Initialize();
        strainSystem.Initialize();
        radiationDamageSystem.Initialize();
        unneededCompoundVentingSystem.Initialize();
        cellBurstEffectSystem.Initialize();
        TimedLifeSystem.Initialize();
        microbeAI.Initialize();
        microbeEmissionSystem.Initialize();
        microbeTemporaryEffectsSystem.Initialize();
        microbeMovementSystem.Initialize();
        physicsBodyControlSystem.Initialize();
        countLimitedDespawnSystem.Initialize();
        spatialAttachSystem.Initialize();
        gameteSystem.Initialize();
        colonyBindingSystem.Initialize();
        organelleTickSystem.Initialize();
        MicrobeTerrainSystem.Initialize();
        delayedColonyOperationSystem.Initialize();
        SpawnSystem.Initialize();
        microbeEventCallbackSystem.Initialize();
        spatialPositionSystem.Initialize();
        colonyStatsUpdateSystem.Initialize();
        microbeDeathSystem.Initialize();
        entityLightSystem.Initialize();
        fadeOutActionSystem.Initialize();
        disallowPlayerBodySleepSystem.Initialize();
        entityMaterialFetchSystem.Initialize();
        physicsSensorSystem.Initialize();
        microbeFlashingSystem.Initialize();
        damageSoundSystem.Initialize();
        microbeCollisionSoundSystem.Initialize();
        microbeMovementSoundSystem.Initialize();
        soundEffectSystem.Initialize();
        soundListenerSystem.Initialize();
        microbeRenderPrioritySystem.Initialize();
        intercellularMatrixSystem.Initialize();
        CameraFollowSystem.Initialize();
        FluidCurrentsSystem.Initialize();
        colourAnimationSystem.Initialize();
        microbeShaderSystem.Initialize();
        tintColourApplyingSystem.Initialize();
    }

    private void DisposeGenerated()
    {
        simulationThreads.Dispose();
    }
}
