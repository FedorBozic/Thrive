using System;
using SharedBase.Archive;

/// <summary>
///   An effect reducing the glucose amount (for the microbe stage to make the early game easier,
///   and the late game harder)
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
            if (glucoseValue.Density > 0)
            {
                // Settle actual uptake once, then decay the residue. No perpetual minimum or
                // unclaimed cache in empty patches. The no-decay difficulty still retains everything.
                if (targetWorld.ActiveResourceUse is { } use)
                    glucoseValue.Density = use.ApplyCloud(patch, Compound.Glucose, glucoseValue);

                glucoseValue.Density *= Math.Clamp(targetWorld.WorldSettings.GlucoseDecay, 0, 1);
                if (targetWorld.WorldSettings.GlucoseDecay < 1 && glucoseValue.Density * glucoseValue.Amount < 0.0001f)
                    glucoseValue.Density = 0;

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
}
