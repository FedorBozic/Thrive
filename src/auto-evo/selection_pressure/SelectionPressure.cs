namespace AutoEvo;

using System;
using System.Collections.Generic;
using SharedBase.Archive;

/// <summary>
///   Selection pressures in miches both score species how well they do and also generate mutations for species to be
///   better in terms of this selection pressure
/// </summary>
public abstract class SelectionPressure : IArchivable
{
    public const ushort SERIALIZATION_VERSION_BASE = 1;

    public readonly float Weight;

    public readonly List<IMutationStrategy<Species>> Mutations;

    public SelectionPressure(float weight, List<IMutationStrategy<Species>> mutations)
    {
        Weight = weight;
        Mutations = mutations;
    }

    public abstract ushort CurrentArchiveVersion { get; }
    public abstract ArchiveObjectType ArchiveObjectType { get; }
    public bool CanBeReferencedInArchive => true;

    /// <summary>
    ///   Does this SelectionPressure have a maximum score where it is pointless to attempt more mutations?
    ///   If true, the maximum score should be set to <see cref="Constants.AUTO_EVO_THRESHOLD_MICHE_MAX_SCORE"/>.
    /// </summary>
    public virtual bool IsThresholdPressure => false;

    public abstract LocalizedString Name { get; }

    public abstract float Score(Species species, Patch patch, SimulationCache cache);
    public abstract float GetEnergy(Patch patch);

    /// <summary>
    ///   Calculates energy using the simulation's species replacements for species-dependent food sources.
    /// </summary>
    public virtual float GetEnergy(Patch patch, SimulationCache cache)
    {
        return GetEnergy(patch);
    }

    /// <summary>
    ///   Weighted change in fitness, in doublings. Opposite fold changes cancel and small
    ///   differences near a tie contribute proportionally little to the path total.
    /// </summary>
    public float WeightedComparedScores(float newScore, float oldScore)
    {
        if (newScore == oldScore)
            return 0;

        // Gaining or losing access is handled separately during pruning. Ranking still needs
        // a finite margin when the parent lacks a pathway, even for very large scores.
        if (!HasAccess(newScore))
            return HasAccess(oldScore) ? -Weight * (oldScore / (1 + oldScore)) : 0;

        if (!HasAccess(oldScore))
            return Weight * (newScore / (1 + newScore));

        // Divide in double precision to cover the full range of positive float scores.
        return (float)(Weight * Math.Log2((double)newScore / oldScore));
    }

    /// <summary>
    ///   A description of this miche.
    /// </summary>
    public virtual LocalizedString GetDescription()
    {
        return Name;
    }

    public virtual void WriteToArchive(ISArchiveWriter writer)
    {
        writer.Write(Weight);

        // By default, mutations are not needed to be saved for all miche types, so they aren't.
        // writer.WriteObject(Mutations);
    }

    /// <summary>
    ///   Converts this to a string. For some reason this is used to display the Selection Pressure in the Miche Tree.
    /// </summary>
    /// <returns>A readable string of this selection pressure</returns>
    public override string ToString()
    {
        return Name.ToString();
    }

    internal static bool HasAccess(float score)
    {
        return score > 0 && float.IsFinite(score);
    }

    protected virtual void ReadBasePropertiesFromArchive(ISArchiveReader reader, ushort version)
    {
        if (version is > SERIALIZATION_VERSION_BASE or <= 0)
            throw new InvalidArchiveVersionException(version, SERIALIZATION_VERSION_BASE);

        // We only have constructor properties
    }
}
