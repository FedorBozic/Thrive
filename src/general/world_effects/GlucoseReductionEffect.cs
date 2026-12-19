using System;
using SharedBase.Archive;

/// <summary>
///   Settles cellular uptake and retires the finite supply of free sugars from the origin of life.
/// </summary>
public class GlucoseReductionEffect : IWorldEffect
{
    public const ushort SERIALIZATION_VERSION = 1;

    private readonly GameWorld targetWorld;

    public GlucoseReductionEffect(GameWorld targetWorld)
    {
        this.targetWorld = targetWorld;
    }

    public bool IncludeAllPatchesInGlucoseReductionDisplay { get; set; }

    public ushort CurrentArchiveVersion => SERIALIZATION_VERSION;
    public ArchiveObjectType ArchiveObjectType => (ArchiveObjectType)ThriveArchiveObjectType.GlucoseReductionEffect;
    public bool CanBeReferencedInArchive => false;

    public static GlucoseReductionEffect ReadFromArchive(ISArchiveReader reader, ushort version, int referenceId)
    {
        if (version is > SERIALIZATION_VERSION or <= 0)
            throw new InvalidArchiveVersionException(version, SERIALIZATION_VERSION);

        return new GlucoseReductionEffect(reader.ReadObject<GameWorld>())
        {
            IncludeAllPatchesInGlucoseReductionDisplay = reader.ReadBool(),
        };
    }

    public void WriteToArchive(ISArchiveWriter writer)
    {
        writer.WriteObject(targetWorld);
        writer.Write(IncludeAllPatchesInGlucoseReductionDisplay);
    }

    public void OnRegisterToWorld()
    {
    }

    public void OnTimePassed(double elapsed, double totalTimePassed)
    {
        bool includeAllPatches = IncludeAllPatchesInGlucoseReductionDisplay;
        float retention = RemainingSupply(targetWorld, totalTimePassed);

        var glucoseDefinition = SimulationParameters.GetCompound(Compound.Glucose);

        double initialTotalGlucose = 0;
        double finalTotalGlucose = 0;

        foreach (var key in targetWorld.Map.Patches.Keys)
        {
            var patch = targetWorld.Map.Patches[key];

            if (!patch.Biome.ChangeableCompounds.TryGetValue(Compound.Glucose,
                    out BiomeCompoundProperties glucoseValue))
            {
                continue;
            }

            // Sum local stocks directly as cloud sizes vary between patches.
            bool visible = includeAllPatches || patch.Visibility == MapElementVisibility.Shown;
            float chunks = patch.GetTotalChunkCompoundAmount(Compound.Glucose);
            double initialGlucose = glucoseValue.Density * glucoseValue.Amount + chunks;
            if (visible)
                initialTotalGlucose += initialGlucose;

            // Primordial food also breaks down in uncolonised water.
            if (glucoseValue.Density > 0 || (retention <= 0 && glucoseValue.Amount > 0))
            {
                // Settle actual uptake once, then decay the residue. No perpetual minimum or
                // unclaimed cache in empty patches. The no-decay difficulty still retains everything.
                if (targetWorld.ActiveResourceUse is { } use)
                    glucoseValue.Density = use.ApplyCloud(patch, Compound.Glucose, glucoseValue);

                glucoseValue.Density *= retention;
                if (retention < 1 && glucoseValue.Density * glucoseValue.Amount < 0.0001f)
                    glucoseValue.Density = 0;

                // A non-zero cloud size would still count as a source in the metabolic supply solver.
                if (retention <= 0)
                    glucoseValue.Amount = 0;

                patch.Biome.ModifyLongTermCondition(Compound.Glucose, glucoseValue);

                double finalGlucose = glucoseValue.Density * glucoseValue.Amount + chunks;

                var localReduction = initialGlucose > 0 ?
                    Math.Round((initialGlucose - finalGlucose) / initialGlucose * 100, 1) : 0;

                // Don't log an event if we didn't change the glucose amount
                if (localReduction > 0)
                {
                    patch.LogEvent(new LocalizedString("COMPOUND_CONCENTRATIONS_DECREASED",
                            glucoseDefinition.Name, new LocalizedString("PERCENTAGE_VALUE", localReduction)), false,
                        false, "glucoseDown.png");
                }
            }

            if (visible)
                finalTotalGlucose += glucoseValue.Density * glucoseValue.Amount + chunks;
        }

        if (initialTotalGlucose <= 0)
            return;

        var globalReduction = Math.Round((initialTotalGlucose - finalTotalGlucose) / initialTotalGlucose * 100, 1);

        if (globalReduction >= 50)
        {
            targetWorld.LogEvent(new LocalizedString("GLUCOSE_CONCENTRATIONS_DRASTICALLY_DROPPED"),
                false, true, "glucoseDown.png");
        }
        else if (globalReduction > 0)
        {
            targetWorld.LogEvent(new LocalizedString("COMPOUND_CONCENTRATIONS_DECREASED",
                    glucoseDefinition.Name, new LocalizedString("PERCENTAGE_VALUE", globalReduction)), false,
                true, "glucoseDown.png");
        }
    }

    /// <summary>
    ///   Fraction of the remaining primordial cloud supply available after a geological time jump.
    ///   Ordinary worlds exhaust it on the first jump. Higher retention buys a single grace interval.
    /// </summary>
    internal static float RetentionAfterJump(float retention, double totalTimePassed)
    {
        double generation = PatchEventUtils.GenerationAt(totalTimePassed);
        if (generation < 1 || retention >= 1)
            return Math.Clamp(retention, 0, 1);

        // Retention above the normal preset represents continued local supply on easier difficulties.
        const float normalRetention = 0.8f;
        return generation >= 2 ? 0 : Math.Max(0, (retention - normalRetention) / (1 - normalRetention));
    }

    internal static float RemainingSupply(GameWorld world, double totalTimePassed)
    {
        float retention = world.WorldSettings.GlucoseDecay;
        if (world.ActiveResourceUse?.UseLegacyGlucoseDecay == true)
            return Math.Clamp(retention, 0, 1);

        return RetentionAfterJump(retention, totalTimePassed);
    }
}
