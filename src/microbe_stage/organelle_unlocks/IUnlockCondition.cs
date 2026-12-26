namespace UnlockConstraints;

using System.Collections.Generic;
using Godot;
using Systems;
using ThriveScriptsShared;

public interface IUnlockCondition
{
    /// <summary>
    ///   Checks if the current state of the game satisfies this unlock condition
    /// </summary>
    /// <param name="data">
    ///   The data about the world, if this condition doesn't handle the data of the given type this always
    ///   returns false
    /// </param>
    /// <returns>True if condition satisfied</returns>
    public bool Satisfied(IUnlockStateDataSource data);

    /// <summary>
    ///   Generates a tooltip describing how close this unlock condition is to be unlocked
    /// </summary>
    /// <param name="builder">Where to put the result text</param>
    /// <param name="data">Where to get info on how close to the condition is to be satisfied</param>
    public void GenerateTooltip(LocalizedStringBuilder builder, IUnlockStateDataSource data);

    /// <inheritdoc cref="IRegistryType.Check"/>
    public void Check(string name);

    /// <inheritdoc cref="OrganelleDefinition.Resolve"/>
    public void Resolve(SimulationParameters parameters);
}

/// <summary>
///   Interface that marks the various sources of data that <see cref="IUnlockCondition"/> uses to unlock itself
///   when the data matches the required conditions
/// </summary>
public interface IUnlockStateDataSource
{
}

public interface IPlayerDataSource
{
    /// <summary>
    ///   The energy balance of the player cell. If there are multiple cells (i.e. cell types), this is an aggregation
    ///   of the best energy balance stats among them.
    /// </summary>
    public EnergyBalanceInfoSimple? EnergyBalance { get; }

    public float Speed { get; }
}

public class WorldAndPlayerDataSource : IUnlockStateDataSource
{
    public readonly Patch CurrentPatch;
    public readonly GameWorld World;
    public readonly IPlayerDataSource PlayerDataSource;
    public readonly Stage CurrentStage;

    private Dictionary<OrganelleDefinition, (MicrobeSpecies Cell, uint VisualOrigin)>? geneDonors;

    public WorldAndPlayerDataSource(GameWorld world, Patch currentPatch, IPlayerDataSource playerDataSource,
        Stage currentStage)
    {
        World = world;
        CurrentPatch = currentPatch;
        PlayerDataSource = playerDataSource;
        CurrentStage = currentStage;
    }

    // Player-specific upgrade requirements measure the inherited cell in the editor's destination patch.
    public static WorldAndPlayerDataSource ForMicrobe(GameWorld world, Patch patch, MicrobeSpecies cell,
        Dictionary<OrganelleDefinition, int> specializationMemory)
    {
        var energyBalance = new EnergyBalanceInfoSimple();

        var tolerances = MicrobeEnvironmentalToleranceCalculations.ResolveToleranceValues(
            MicrobeEnvironmentalToleranceCalculations.CalculateTolerances(cell, patch.Biome));
        tolerances.ProcessSpeedModifier *= cell.Physiology.MetabolismFactor;

        var specialization =
            MicrobeInternalCalculations.CalculateSpecializationBonus(cell.ModifiableOrganelles.Organelles,
                specializationMemory);

        var supplyLimits = SelfSupplySolver.CalculateForCell(cell.ModifiableOrganelles.Organelles,
            tolerances.ProcessSpeedModifier * specialization, patch.Biome, CompoundAmountType.Maximum);

        ProcessSystem.ComputeEnergyBalanceSimple(cell.ModifiableOrganelles.Organelles,
            patch.Biome, in tolerances, specialization, cell.MembraneType, Vector3.Zero, false, true,
            world.WorldSettings, CompoundAmountType.Maximum, supplyLimits, null, energyBalance);

        return new WorldAndPlayerDataSource(world, patch, new MicrobeUnlocksData(cell, energyBalance),
            Stage.MicrobeStage);
    }

    public MicrobeSpecies? GeneDonorFor(OrganelleDefinition definition)
    {
        if (CurrentStage != Stage.MicrobeStage || World.PlayerSpecies is not MicrobeSpecies { IsBacteria: true })
            return null;

        geneDonors ??= CurrentPatch.GetGeneDonors(World.PlayerSpecies);
        return geneDonors.GetValueOrDefault(definition).Cell;
    }

    private sealed class MicrobeUnlocksData(MicrobeSpecies cell, EnergyBalanceInfoSimple energyBalance)
        : IPlayerDataSource
    {
        public EnergyBalanceInfoSimple EnergyBalance => energyBalance;

        public float Speed => MicrobeInternalCalculations.SpeedToUserReadableNumber(cell.BaseSpeed);
    }
}
