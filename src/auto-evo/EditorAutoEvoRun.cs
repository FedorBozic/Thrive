using System.Collections.Generic;
using AutoEvo;

/// <summary>
///   Custom auto-evo run for use in editor simulations to predict population numbers given specified changes
/// </summary>
public class EditorAutoEvoRun : AutoEvoRun
{
    public EditorAutoEvoRun(GameWorld world, AutoEvoGlobalCache globalCache, Species originalEditedSpecies,
        Species modifiedProperties, Patch? editorTargetPatch) : base(world, globalCache)
    {
        OriginalEditedSpecies = originalEditedSpecies;
        ModifiedProperties = modifiedProperties;
        EditorTargetPatch = editorTargetPatch;
    }

    public Species OriginalEditedSpecies { get; }
    public Species ModifiedProperties { get; }

    /// <summary>
    ///   Ensures the <see cref="ModifiedProperties"/> is always set to be in this target patch it wants to move to
    ///   so that the move target also affects the editor auto-evo run.
    /// </summary>
    public Patch? EditorTargetPatch { get; }

    public bool CollectEnergyInfo { get; set; } = true;

    /// <summary>
    ///   Set to false in order to disable the player species population change cap, which can skew the results
    ///   depending on the previous population
    /// </summary>
    public bool ApplyPlayerPopulationChangeClamp { get; set; } = true;

    protected override void GatherInfo(Queue<IRunStep> steps, long seed)
    {
        // Custom run setup for editor's use
        var map = Parameters.World.Map;
        var worldSettings = Parameters.World.WorldSettings;

        var replacements = new Dictionary<Species, Species> { { OriginalEditedSpecies, ModifiedProperties } };
        bool clade = !GlobalCache.UseMichePopulation && ModifiedProperties is MicrobeSpecies &&
            CladeRules.For(Parameters.World) != null;
        if (!clade)
        {
            var generateMicheCache = new SimulationCache(worldSettings);
            generateMicheCache.SetSpeciesReplacements(replacements);

            foreach (var entry in map.Patches)
                steps.Enqueue(new GenerateMiche(entry.Value, generateMicheCache, GlobalCache));
        }

        var populationCalculation = new CalculatePopulation(Configuration, worldSettings, map,
            replacements, CollectEnergyInfo)
        {
            CladeCache = GlobalCache,
            CladeWorld = clade ? Parameters.World : null,
        };

        if (EditorTargetPatch != null)
        {
            populationCalculation.EnsurePatchesHaveSpecies = new Dictionary<Patch, Species>
            {
                { EditorTargetPatch, ModifiedProperties },
            };
        }

        steps.Enqueue(populationCalculation);
        steps.Enqueue(new LambdaStep(result => result.ResourceUse.ResolveDensities(Parameters.World, result)));

        // The prediction food chain shows local changes against the opening census, including the edited clade.
        if (clade && CollectEnergyInfo)
        {
            steps.Enqueue(new LambdaStep(result =>
                result.StorePreviousPopulations(map, (ModifiedProperties, OriginalEditedSpecies))));
        }

        if (ApplyPlayerPopulationChangeClamp)
        {
            AddPlayerSpeciesPopulationChangeClampStep(steps, map, worldSettings,
                OriginalEditedSpecies.PlayerSpecies ? ModifiedProperties : null, OriginalEditedSpecies);
        }
    }
}
