using System.Collections.Generic;
using AutoEvo;
using Systems;

/// <summary>
///   One merged reaction with a single protein profile. Rate already includes the contributions of the
///   sources. Keep those, whole-cell costs and patch-only limits separate from the reaction speed effects.
/// </summary>
public sealed class ProcessInspection
{
    private readonly SingleProcessStatistics? statistics;
    private List<ProcessModifierEffect>? capture;
    private bool ownsCapture;

    public ProcessInspection(TweakedProcess process, float cellSpeed)
    {
        Process = process;
        CellSpeed = cellSpeed;
    }

    public ProcessInspection(SingleProcessStatistics live) : this(live.Process, 1)
    {
        statistics = live;
    }

    public TweakedProcess Process { get; private set; }
    public float CellSpeed { get; private set; }
    public float Speed { get; internal set; }
    public float Regulation { get; internal set; } = 1;
    public float Specialisation { get; private set; } = 1;
    public bool Live => statistics != null;
    public bool WaitingForSample => Live && Effects.Count == 0;
    public List<Source> Sources { get; } = new();
    public List<ProcessModifierEffect> Effects { get; } = new(10);
    public List<ProcessModifierEffect> CellEffects { get; } = new();
    public ResolvedMicrobeTolerances Tolerances { get; private set; }

    /// <summary>
    ///   Potential at average light in a particular patch. Use a separate cache when inspecting a world,
    ///   so observations cannot affect a running Auto-Evo search or its counters.
    /// </summary>
    public static List<ProcessInspection> InPatch(MicrobeSpecies species, BiomeConditions biome, SimulationCache cache)
    {
        var result = new List<ProcessInspection>();
        var scores = MicrobeEnvironmentalToleranceCalculations.CalculateTolerances(species, biome);
        var cell = cache.GetEnvironmentalTolerances(species, biome);
        var limits = cache.GetSelfSupplyLimits(species, biome);
        var environment = SimulationParameters.Instance.ProcessModifiers.Environment;
        bool recordedPumps = false;
        foreach (var active in cache.GetActiveProcessList(species))
        {
            var inspection = new ProcessInspection(active, cell.ProcessSpeedModifier)
            {
                // The cache applies this to the already merged rate.
                Specialisation = species.CellTypeSpecializationBonus,
            };
            inspection.DescribeCell(species.Organelles.Organelles, scores);
            var prediction = ProcessSystem.CalculateProcessMaximumSpeed(active, inspection.CellSpeed, biome,
                CompoundAmountType.Average, limits, inspection.Effects);
            inspection.Speed = prediction.CurrentSpeed;
            environment.PatchProductionFactor(active.Process, biome, inspection.Effects);

            // The transport benefit belongs to the total pump activity of the cell, once per patch.
            if (active.Process.ModifierLinks.PumpTransport && !recordedPumps)
            {
                cache.GetCatabolicCapacity(species, biome, out float pumping);
                environment.PumpTransport(pumping, inspection.Effects);
                recordedPumps = true;
            }

            result.Add(inspection);
        }

        return result;
    }

    /// <summary>
    ///   Collect contributions from the actual upgrades before merging. Only the same reaction and
    ///   protein profile can contribute to this rate. Do not infer base rates by dividing by expression.
    /// </summary>
    public void DescribeCell(IReadOnlyList<IReadOnlyPositionedOrganelle> organelles, in ToleranceResult scores)
    {
        var registry = SimulationParameters.Instance.ProcessModifiers;
        CellEffects.Clear();
        Tolerances = registry.Tolerances.Resolve(scores, CellEffects);
        Sources.Clear();
        for (int i = 0; i < organelles.Count; ++i)
        {
            var organelle = organelles[i];
            var expressed = ProcessSystem.GetOrganelleProcesses(organelle);
            for (int j = 0; j < expressed.Count; ++j)
            {
                var contribution = expressed[j];
                if (contribution.Process != Process.Process || contribution.Protein != Process.Protein)
                    continue;

                var effects = new List<ProcessModifierEffect>(2);
                registry.Capacity(organelle.Upgrades?.Expression ?? 1, organelle.Upgrades?.Development ?? 0, effects);
                float volume = contribution.Process.ScalesWithCytoplasm ? organelle.BacterialGeometry?.Volume ?? 1 : 1;
                float capacity = ProcessSystem.GetUnexpressedProcesses(organelle)[j].Rate;
                Sources.Add(new Source(organelle.Definition, capacity / volume, contribution.Rate, effects, volume));
            }
        }
    }

    /// <summary>
    ///   Only the selected reaction owns an active capture. Copy under the simulation lock and release it
    ///   before touching the scene tree. Seed a new capture without advancing the simulation.
    /// </summary>
    public bool ReadLive()
    {
        if (statistics == null)
            return false;

        lock (statistics)
        {
            if (!statistics.Used)
                return false;

            if (capture == null || !ReferenceEquals(statistics.ModifierEffects, capture))
            {
                ownsCapture = statistics.ModifierEffects == null;
                capture = statistics.ModifierEffects ??= new List<ProcessModifierEffect>(10);
                Effects.Clear();
                if (ownsCapture)
                    statistics.DescribeLastStep(capture);
            }

            Process = statistics.Process;
            Speed = statistics.LatestStepSpeed;
            if (capture.Count > 0)
            {
                CellSpeed = statistics.InspectedCellSpeed;
                Regulation = statistics.InspectedATPControl;
                Effects.Clear();
                Effects.AddRange(capture);
            }
        }

        return true;
    }

    public void StopReading()
    {
        if (statistics == null || capture == null)
            return;

        lock (statistics)
        {
            if (ownsCapture && ReferenceEquals(statistics.ModifierEffects, capture))
                statistics.ModifierEffects = null;

            capture = null;
        }
    }

    public sealed record Source(OrganelleDefinition Definition, float BaseRate, float Rate,
        List<ProcessModifierEffect> Effects, float Volume);
}
