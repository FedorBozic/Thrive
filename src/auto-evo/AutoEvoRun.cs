using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AutoEvo;
using Godot;
using Xoshiro.PRNG64;

/// <summary>
///   A single run of the auto-evo system happening in a background thread
/// </summary>
public class AutoEvoRun
{
    protected readonly IAutoEvoConfiguration Configuration;
    protected readonly AutoEvoGlobalCache GlobalCache;

    /// <summary>
    ///   Results are stored here until the simulation is complete and then applied
    /// </summary>
    private readonly RunResults results = new();

    /// <summary>
    ///   Generated steps are stored here until they are executed
    /// </summary>
    private readonly Queue<IRunStep> runSteps = new();

    private readonly List<Task> concurrentStepTasks = new();

    private readonly long runSeed;

    private volatile RunStage state = RunStage.GatheringInfo;

    private bool started;
    private volatile bool running;
    private volatile bool finished;
    private volatile bool completionCommitted;
    private volatile bool aborted;

    /// <summary>
    ///   -1 means not yet computed
    /// </summary>
    private volatile int totalSteps = -1;

    private int completeSteps;

    /// <summary>
    ///   Creates a run with a randomly selected seed that remains fixed for this instance.
    /// </summary>
    public AutoEvoRun(GameWorld world, AutoEvoGlobalCache globalCache)
        : this(world, globalCache, new XoShiRo256starstar().Next64())
    {
    }

    /// <summary>
    ///   Creates a run with an explicit seed for its mutation and migration random streams.
    ///   This does not make the entire Auto-Evo result deterministic.
    /// </summary>
    /// <param name="world">The world to simulate</param>
    /// <param name="globalCache">Shared Auto-Evo data</param>
    /// <param name="seed">The run seed. All long values, including zero and negative values, are valid.</param>
    public AutoEvoRun(GameWorld world, AutoEvoGlobalCache globalCache, long seed)
    {
        Parameters = new RunParameters(world);
        Configuration = world.WorldSettings.AutoEvoConfiguration;
        GlobalCache = globalCache;
        runSeed = seed;
    }

    private enum RunStage
    {
        /// <summary>
        ///   On the first step(s) all the data is loaded (if there is a lot then it is split into multiple steps) and
        ///   the total number of steps is calculated
        /// </summary>
        GatheringInfo,

        /// <summary>
        ///   Steps are being executed
        /// </summary>
        Stepping,

        /// <summary>
        ///   All the steps are done and the result is written
        /// </summary>
        Ended,
    }

    /// <summary>
    ///   The Species may not be messed with while running. These are queued changes that will be applied after a run
    /// </summary>
    public List<ExternalEffect> ExternalEffects { get; } = new();

    /// <summary>
    ///   True while running
    /// </summary>
    /// <remarks>
    ///   <para>
    ///     While auto-evo is running the patch conditions or species properties (that this run uses) MAY NOT be
    ///     changed!
    ///   </para>
    /// </remarks>
    public bool Running { get => running; private set => running = value; }

    /// <summary>
    ///   True after all accepted work has stopped and the final duration and results are visible.
    /// </summary>
    public bool Finished { get => finished; private set => finished = value; }

    /// <summary>
    ///   Whether cancellation was requested or a step failed. Wait for Finished before reusing the run's inputs.
    /// </summary>
    public bool Aborted { get => aborted; set => aborted = value; }

    /// <summary>
    ///   The total duration auto-evo processing took
    /// </summary>
    public TimeSpan RunDuration { get; private set; } = TimeSpan.Zero;

    /// <summary>
    ///   Largest sampled managed heap size for the entire process during this run, in bytes.
    ///   This is not memory exclusive to auto-evo and may miss peaks between samples. Zero means no sample was taken.
    /// </summary>
    public long PeakMemoryUsage { get; private set; }

    public float CompletionFraction
    {
        get
        {
            int total = totalSteps;

            if (total <= 0)
                return 0;

            return (float)CompleteSteps / total;
        }
    }

    public int CompleteSteps => Volatile.Read(ref completeSteps);

    public bool WasSuccessful => Finished && !Aborted;

    /// <summary>
    ///   If true, the auto evo uses all available executor threads by running more concurrent concurrentStepTasks
    /// </summary>
    public bool FullSpeed { get; set; }

    /// <summary>
    ///   Whether this run should track memory info. This should be only true in the Auto Evo Exploring Tool as this
    ///   data is useless in-game.
    /// </summary>
    public bool TrackMemoryInfo { get; set; } = false;

    /// <summary>
    ///   a string describing the status of the simulation For example "21% done. 21/100 steps."
    /// </summary>
    public string Status
    {
        get
        {
            if (Aborted)
                return Localization.Translate("ABORTED_DOT");

            if (Finished)
                return Localization.Translate("FINISHED_DOT");

            if (!started)
                return Localization.Translate("NOT_STARTED_DOT");

            int total = totalSteps;

            if (total > 0)
            {
                var percentage = CompletionFraction * 100;

                // {0:F1}% done. {1:n0}/{2:n0} steps. [Paused.]
                return Localization.Translate("AUTO-EVO_STEPS_DONE").FormatSafe(percentage, CompleteSteps, total)
                    + (Running ? string.Empty : " " + Localization.Translate("OPERATION_PAUSED_DOT"));
            }

            return Localization.Translate("STARTING");
        }
    }

    /// <summary>
    ///   Run results after this is finished
    /// </summary>
    public RunResults? Results
    {
        get
        {
            if (!Finished)
                throw new InvalidOperationException("Can't get run results before finishing");

            // Aborted run gives no results
            if (Aborted)
                return null;

            return results;
        }
    }

    internal bool ExhaustivePreySearch { get; init; }

    internal PopulationAccounting? Accounting
    {
        get => results.Accounting;
        init => results.Accounting = value;
    }

    internal bool DisablePlumes
    {
        init => results.ResourceUse.DisablePlumes = value;
    }

    protected RunParameters Parameters { get; }

    public static AutoEvoGlobalCache GetGlobalCache(AutoEvoRun? autoEvoRun, WorldGenerationSettings worldSettings)
    {
        if (autoEvoRun != null)
        {
            return autoEvoRun.GlobalCache;
        }

        return new AutoEvoGlobalCache(worldSettings);
    }

    /// <summary>
    ///   Starts this run if not started already
    /// </summary>
    public void Start()
    {
        if (started || completionCommitted)
            return;

        var task = new Task(Run);

        started = true;
        Running = true;
        TaskExecutor.Instance.AddTask(task);
    }

    public void OneStep()
    {
        if (Running || completionCommitted)
            return;

        started = true;

        var timer = new Stopwatch();
        timer.Start();

        Running = true;

        bool complete = false;

        try
        {
            if (!Aborted)
            {
                try
                {
                    complete = Step();
                }
                finally
                {
                    UpdatePeakMemoryUsage();
                }
            }
        }
        catch (Exception e)
        {
            Aborted = true;
            GD.PrintErr("Auto-evo failed with an exception: ", e);
        }

        RunDuration += timer.Elapsed;

        if (complete || Aborted)
        {
            PublishCompletion();
        }
        else
        {
            Running = false;
        }
    }

    public void Continue()
    {
        if (Running || completionCommitted)
            return;

        started = true;
        Running = true;

        var task = new Task(Run);

        TaskExecutor.Instance.AddTask(task);
    }

    public void Abort()
    {
        Aborted = true;
    }

    /// <summary>
    ///   Returns true when this run is finished
    /// </summary>
    /// <param name="autoStart">If set to <c>true</c> start the run if not already.</param>
    /// <returns>True when the run has finished, including after processing cancellation or failure</returns>
    public bool IsFinished(bool autoStart = true)
    {
        if (autoStart && !started)
            Start();

        return Finished;
    }

    /// <summary>
    ///   Applies computed auto-evo results to the world.
    /// </summary>
    /// <remarks>
    ///   <para>
    ///     This has to be called after this run is finished.
    ///     <see cref="CalculateAndApplyFinalExternalEffectSizes"/> must be called first,
    ///     that should be called even before generating the result summaries to make sure they are accurate.
    ///   </para>
    /// </remarks>
    public void ApplyAllResults(bool playerCantGoExtinct)
    {
        if (!Finished || Running)
        {
            throw new InvalidOperationException("Can't apply run results before it is done");
        }

        results.ApplyResults(Parameters.World, false);

        // Only the committed, settled census participates. Prediction and per-patch searches never make draws.
        long start = results.Accounting == null ? 0 : Stopwatch.GetTimestamp();
        Parameters.World.UnlockProgress.Discoveries.Advance(Parameters.World, GlobalCache, results);
        if (results.Accounting is { } accounting)
            accounting.DiscoveryMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;

        UpdateMap(playerCantGoExtinct);
    }

    /// <summary>
    ///   Calculates the final sizes of external effects. This is a separate method to unify the logic and avoid
    ///   bugs regarding when results are applied and what base populations are used in the external effects.
    ///   Must be called before <see cref="RunResults.MakeSummary"/> is called.
    /// </summary>
    public void CalculateAndApplyFinalExternalEffectSizes()
    {
        if (ExternalEffects.Count < 1)
        {
            results.LimitMigrations();
            return;
        }

        // For subsequent effects to work, we need to track the changes we do
        var adjustedPopulations = new Dictionary<(Species, Patch), double>();

        foreach (var effect in ExternalEffects)
        {
            var key = (effect.Species, effect.Patch);

            // If the species is extinct, don't try to calculate the coefficient values as that will cause an error
            if (!results.SpeciesHasResults(effect.Species))
            {
                effect.Coefficient = 1;
                continue;
            }

            if (!adjustedPopulations.TryGetValue(key, out var population))
            {
                results.GetPopulationInPatchIfExists(effect.Species, effect.Patch, out population);
            }

            double newPopulation = Math.Max(0, population * effect.Coefficient + effect.Constant);
            effect.Coefficient = 1;
            effect.Constant = newPopulation - population;
            adjustedPopulations[key] = newPopulation;
        }

        ApplyExternalEffects();
        results.LimitMigrations();
    }

    /// <summary>
    ///   Adds an external population affecting event (player dying, reproduction, darwinian evo actions)
    /// </summary>
    /// <param name="species">The affected Species.</param>
    /// <param name="constant">The population change amount (constant part).</param>
    /// <param name="coefficient">The population change amount (coefficient part).</param>
    /// <param name="eventType">The external event type.</param>
    /// <param name="patch">The patch this effect affects.</param>
    /// <param name="markImmediate">
    ///   If true, then the external effect gets a record that this was an immediate effect.
    ///   This is handled elsewhere, so this is purely a marker for later inspecting the data.
    /// </param>
    public void AddExternalPopulationEffect(Species species, double constant, float coefficient, string eventType,
        Patch patch, bool markImmediate)
    {
        if (string.IsNullOrEmpty(eventType))
            throw new ArgumentException("external effect type is required", nameof(eventType));

        ExternalEffects.Add(new ExternalEffect(species, constant, coefficient, eventType, patch)
        {
            Immediate = markImmediate,
        });
    }

    /// <summary>
    ///   Makes a summary of external effects
    /// </summary>
    /// <remarks>
    ///   <para>
    ///     <see cref="CalculateAndApplyFinalExternalEffectSizes"/> needs to be called before this is called to have
    ///     accurate numbers
    ///   </para>
    /// </remarks>
    /// <returns>The summary of external effects.</returns>
    public LocalizedStringBuilder MakeSummaryOfExternalEffects()
    {
        var combinedExternalEffects = new Dictionary<(Species Species, string Event, Patch Patch), double>();

        foreach (var entry in ExternalEffects)
        {
            var key = (entry.Species, entry.EventType, entry.Patch);

            combinedExternalEffects.TryGetValue(key, out var existingEffectAmount);

            // We can ignore coefficients because we trust that CalculateFinalExternalEffectSizes has been called first,
            // and so we also don't need to

            combinedExternalEffects[key] = existingEffectAmount + entry.Constant;
        }

        var builder = new LocalizedStringBuilder(300);

        foreach (var entry in combinedExternalEffects)
        {
            builder.Append(new LocalizedString("AUTO-EVO_POPULATION_CHANGED_2",
                entry.Key.Species.GetDisplayName(useBbCode: true), entry.Key.Species is MicrobeSpecies ?
                    MicrobePopulation.Density(entry.Value) : MicrobePopulation.Organisms(entry.Value),
                entry.Key.Patch.Name, entry.Key.Event));

            builder.Append('\n');
        }

        return builder;
    }

    /// <summary>
    ///   The info gather phase
    /// </summary>
    /// <param name="steps">The queue to populate with this run's steps</param>
    /// <param name="seed">The run seed used to derive private mutation and migration streams</param>
    protected virtual void GatherInfo(Queue<IRunStep> steps, long seed)
    {
        var map = Parameters.World.Map;
        var worldSettings = Parameters.World.WorldSettings;

        var autoEvoConfiguration = Configuration;
        var rules = GlobalCache.UseMichePopulation ? null : CladeRules.For(Parameters.World);

        var allSpecies = new HashSet<Species>();

        var generateMicheCache = rules == null ? new SimulationCache(worldSettings) : null;

        foreach (var entry in map.Patches)
        {
            if (generateMicheCache != null)
                steps.Enqueue(new GenerateMiche(entry.Value, generateMicheCache, GlobalCache));

            foreach (var species in entry.Value.SpeciesInPatch)
            {
                allSpecies.Add(species.Key);
            }
        }

        // In the legacy comparison each ModifyExistingSpecies step changes only its own patch's tree.
        // Migration reads the original copies, so these steps can all run concurrently (see IRunStep).

        if (rules == null)
        {
            foreach (var entry in map.Patches)
            {
                steps.Enqueue(new ModifyExistingSpecies(entry.Value, new SimulationCache(worldSettings), worldSettings,
                    WorldSeed.Derive(seed, WorldSeed.Domain.AutoEvoModifySpecies, entry.Value.ID))
                {
                    ExhaustivePreySearch = ExhaustivePreySearch,
                    ReconsiderFounders = !GlobalCache.DisableFounderReconsideration,
                    DisableThermosynthesis = GlobalCache.DisableThermosynthesis,
                });
            }
        }

        // Clade migration shares a single pre-mutation census and serial trial workspace.
        var trials = rules == null ? null : new CladeTrials(Parameters.World, GlobalCache, rules, true);
        foreach (var species in allSpecies)
        {
            if (species is not MicrobeSpecies and not MulticellularSpecies)
                continue;

            steps.Enqueue(new MigrateSpecies(species, map, worldSettings,
                trials?.Cache ?? new SimulationCache(worldSettings),
                WorldSeed.Derive(seed, WorldSeed.Domain.AutoEvoMigrateSpecies, species.ID))
            {
                FractionalMigration = GlobalCache.FractionalMigration,
                Trials = trials,
            });
        }

        // End concurrent steps.

        // Residents and successful candidates compete in the same allocation. Editor predictions have
        // no mutation search and continue to use their explicit replacement species.
        steps.Enqueue(new CalculatePopulation(autoEvoConfiguration, worldSettings, map, null, true)
        {
            CladeCache = GlobalCache,
            CladeWorld = rules == null ? null : Parameters.World,
            MutationSearch = rules == null ? null : new CladeMutationSearch(GlobalCache, ExhaustivePreySearch),
            SelectionSeed = seed,
        });

        if (rules == null && GlobalCache.EcologicalSettling)
        {
            steps.Enqueue(new LambdaStep(result =>
                result.ResourceUse.Habitat.Refine(Parameters.World, result, result.ResourceUse.DisablePlumes)));
        }

        steps.Enqueue(new LambdaStep(result => result.ResourceUse.ResolveDensities(Parameters.World, result)));
        steps.Enqueue(new RegisterNewSpecies(Parameters.World, allSpecies));

        AddPlayerSpeciesPopulationChangeClampStep(steps, map, worldSettings, Parameters.World.PlayerSpecies);

        // The population cap is applied after external effects, before results are summarised.
        steps.Enqueue(new RemoveInvalidMigrations(allSpecies));
    }

    /// <summary>
    ///   Adds a step that adjusts the player species population results
    /// </summary>
    /// <param name="steps">The list of steps to add the adjustment step to</param>
    /// <param name="map">Used to get a list of patches to act on</param>
    /// <param name="worldSettings">World settings to apply to the step</param>
    /// <param name="playerSpecies">The species the player adjustment is performed on, if null, nothing is done</param>
    /// <param name="previousPopulationFrom">
    ///   This is the species from which the previous populations are read through. If null
    ///   <see cref="playerSpecies"/> is used instead
    /// </param>
    protected void AddPlayerSpeciesPopulationChangeClampStep(Queue<IRunStep> steps, PatchMap map,
        WorldGenerationSettings worldSettings, Species? playerSpecies, Species? previousPopulationFrom = null)
    {
        if (playerSpecies == null)
            return;

        steps.Enqueue(new LambdaStep(result =>
        {
            if (!result.SpeciesHasResults(playerSpecies))
            {
                GD.Print("Player species has no auto-evo results, creating blank results to avoid problems");
                result.AddPlayerSpeciesBlankResult(playerSpecies, map.Patches.Values);
            }

            foreach (var entry in map.Patches)
            {
                // Keep local extinctions final.
                if (!result.GetPopulationInPatchIfExists(playerSpecies, entry.Value, out var resultPopulation) ||
                    resultPopulation <= 0)
                {
                    continue;
                }

                // Adjust to the specified fraction of the full population change
                var previousPopulation =
                    entry.Value.GetSpeciesSimulationPopulation(previousPopulationFrom ?? playerSpecies);

                double strength = worldSettings.PlayerAutoEvoStrength;
                double change = resultPopulation - previousPopulation;
                var protection = result.ResourceUse.ProtectPlayer(entry.Value.ID, -change, strength);
                double adjusted = change < 0 ? resultPopulation + protection.Saved :
                    previousPopulation + change * strength;

                result.Accounting?.Adjustments.Add(new
                {
                    Patch = entry.Value.ID,
                    Previous = previousPopulation,
                    Selected = resultPopulation,
                    Adjusted = adjusted,
                    Strength = strength,
                    ProtectedDeaths = protection.Saved,
                    WithheldDissolved = protection.Dissolved,
                    WithheldParticulate = protection.Particulate,
                });
                result.AddPopulationResultForSpecies(playerSpecies, entry.Value, adjusted);
            }
        }));
    }

    /// <summary>
    ///   Single step run wrapper that handles checking timing if needed
    /// </summary>
    /// <returns>Returns true when step is complete and can be discarded</returns>
    [SuppressMessage("ReSharper", "HeuristicUnreachableCode", Justification = "False positive due to Constant bool")]
    private static bool RunSingleStep(IRunStep step, RunResults results)
    {
        DateTime startTime;

#pragma warning disable CS0162 // Unreachable code detected
        if (Constants.AUTO_EVO_TRACK_STEP_TIME)
            startTime = DateTime.Now;

        var result = step.RunStep(results);

        if (Constants.AUTO_EVO_TRACK_STEP_TIME)
        {
            var duration = DateTime.Now - startTime;

            if (duration > TimeSpan.FromSeconds(Constants.AUTO_EVO_SINGLE_STEP_WARNING_TIME))
            {
                GD.PrintErr($"Single auto-evo step {step.GetType().Name} took too long! Steps should be " +
                    "split into sub-steps that don't take more than " +
                    $"{Constants.AUTO_EVO_SINGLE_STEP_WARNING_TIME} seconds, but this step took: {duration}");
            }
        }
#pragma warning restore CS0162 // Unreachable code detected

        return result;
    }

    /// <summary>
    ///   Run this instance. Should only be called in a background thread
    /// </summary>
    private void Run()
    {
        var timer = new Stopwatch();
        timer.Start();

        Running = true;

        bool complete = false;

        while (!Aborted && !complete)
        {
            try
            {
                try
                {
                    complete = Step();
                }
                finally
                {
                    UpdatePeakMemoryUsage();
                }
            }
            catch (Exception e)
            {
                Aborted = true;
                GD.PrintErr("Auto-evo failed with an exception: ", e);
            }
        }

        RunDuration += timer.Elapsed;
        PublishCompletion();
    }

    private void UpdatePeakMemoryUsage()
    {
        if (!TrackMemoryInfo)
            return;

        var heapSize = GC.GetTotalMemory(false);
        if (PeakMemoryUsage < heapSize)
            PeakMemoryUsage = heapSize;
    }

    private void PublishCompletion()
    {
        // Prevent continuation between clearing Running and publishing completion.
        completionCommitted = true;
        Running = false;
        Finished = true;
    }

    /// <summary>
    ///   Performs a single calculation step. This should be quite fast (5-20 milliseconds) in order to make aborting
    ///   work fast.
    /// </summary>
    /// <returns>True when finished</returns>
    private bool Step()
    {
        switch (state)
        {
            case RunStage.GatheringInfo:
            {
                GatherInfo(runSteps, runSeed);

                // +2 is for this step and the result apply step
                totalSteps = runSteps.Sum(s => s.TotalSteps) + 2;

                Interlocked.Increment(ref completeSteps);
                state = RunStage.Stepping;
                return false;
            }

            case RunStage.Stepping:
            {
                if (runSteps.Count < 1)
                {
                    // All steps complete
                    state = RunStage.Ended;
                }
                else
                {
                    if (FullSpeed)
                    {
                        // Try to use extra threads to speed this up
                        // If we ever want to use background processing in a loading screen to do something time
                        // sensitive while auto-evo runs this value needs to be reduced
                        int maxTasksAtOnce = 1000;

                        while (runSteps.TryPeek(out var step) && step.CanRunConcurrently && maxTasksAtOnce > 0)
                        {
                            var step2 = runSteps.Dequeue();

                            if (step != step2)
                                throw new Exception("Dequeued an unexpected item");

                            concurrentStepTasks.Add(new Task(() => RunSingleStepToCompletion(step)));
                            --maxTasksAtOnce;
                        }

                        if (concurrentStepTasks.Count < 1)
                        {
                            // No steps that can run concurrently, need to run just a normal run
                            NormalRunPartOfNextStep();
                        }
                        else
                        {
                            try
                            {
                                TaskExecutor.Instance.RunTasks(concurrentStepTasks, true);
                            }
                            finally
                            {
                                // RunTasks drains accepted work before returning or propagating a failure.
                                concurrentStepTasks.Clear();
                            }
                        }
                    }
                    else
                    {
                        NormalRunPartOfNextStep();
                    }
                }

                return false;
            }

            case RunStage.Ended:
            {
                // Results are no longer applied here as it's easier to just apply them on the main thread while
                // moving to the editor
                Interlocked.Increment(ref completeSteps);
                return true;
            }
        }

        throw new InvalidOperationException("run stage enum value not handled");
    }

    private void NormalRunPartOfNextStep()
    {
        if (RunSingleStep(runSteps.Peek(), results))
            runSteps.Dequeue();

        Interlocked.Increment(ref completeSteps);
    }

    private void RunSingleStepToCompletion(IRunStep step)
    {
        int steps = 0;

        // This condition is here to allow abandoning auto-evo runs quickly
        while (!Aborted)
        {
            ++steps;

            if (RunSingleStep(step, results))
                break;
        }

        // Doing the steps counting this way is slightly faster than an increment after each step
        Interlocked.Add(ref completeSteps, steps);
    }

    private void UpdateMap(bool playerCantGoExtinct)
    {
        Parameters.World.Map.UpdateGlobalTimePeriod(Parameters.World.TotalPassedTime);

        // Update populations before recording conditions - should not affect per-patch population
        Parameters.World.Map.UpdateGlobalPopulations();

        // Needs to be before the remove extinct species call, so that extinct species could still be stored
        // for reference in patch history (e.g. displaying it as zero on the species population chart)
        foreach (var entry in Parameters.World.Map.Patches)
        {
            entry.Value.RecordSnapshot(true);
        }

        var extinct = Parameters.World.Map.RemoveExtinctSpecies(playerCantGoExtinct);

        foreach (var species in extinct)
        {
            Parameters.World.RemoveSpecies(species);
        }
    }

    private void ApplyExternalEffects()
    {
        if (ExternalEffects.Count > 0)
        {
            foreach (var entry in ExternalEffects)
            {
                try
                {
                    // Make sure CalculateFinalExternalEffectSizes has been called
                    // ReSharper disable once CompareOfFloatsByEqualityOperator
                    if (entry.Coefficient != 1)
                    {
                        throw new Exception(
                            "CalculateFinalExternalEffectSizes has not been called to finalize external effects");
                    }

                    // It's possible for external effects to be added for extinct species (either completely extinct
                    // or extinct in the patch it applies to)
                    // We ignore this for player to give the player's reproduction bonus the ability to rescue them
                    if (!results.SpeciesHasResults(entry.Species) && !entry.Species.PlayerSpecies)
                    {
                        GD.Print("Extinct species ", entry.Species.FormattedIdentifier,
                            " had an external effect, ignoring the effect");
                        continue;
                    }

                    results.GetPopulationInPatchIfExists(entry.Species, entry.Patch, out var currentPopulation);

                    results.AddPopulationResultForSpecies(entry.Species, entry.Patch,
                        currentPopulation + entry.Constant);
                }
                catch (Exception e)
                {
                    GD.PrintErr("External effect can't be applied: ", e);
                }
            }
        }
    }
}
