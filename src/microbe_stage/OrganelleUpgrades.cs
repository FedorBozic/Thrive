using System;
using System.Collections.Generic;
using System.Linq;
using SharedBase.Archive;

/// <summary>
///   Upgrades for a placed or template organelle
/// </summary>
public class OrganelleUpgrades : IEquatable<OrganelleUpgrades>, IArchivable, IReadOnlyOrganelleUpgrades
{
    public const ushort SERIALIZATION_VERSION = 4;

    private float expression = 1;
    private volatile ExpressedProcesses? cachedProcesses;

    /// <summary>
    ///   Relative investment in a bacterial system. Absence is represented by removing the system.
    /// </summary>
    public float Expression
    {
        get => expression;
        set => expression = BacterialExpression.Clamp(value);
    }

    public ProteinAdaptation Protein { get; set; }

    public int Development { get; set; }

    /// <summary>
    ///   A list of "feature" names that have been unlocked for this organelle. Depends on the organelle components
    ///   what names they look for.
    /// </summary>
    public List<string> ModifiableUnlockedFeatures { get; set; } = [];

    public IReadOnlyList<string> UnlockedFeatures => ModifiableUnlockedFeatures;

    /// <summary>
    ///   Organelle type specific upgrade data. Null if not configured
    /// </summary>
    public IComponentSpecificUpgrades? CustomUpgradeData { get; set; }

    public ushort CurrentArchiveVersion => SERIALIZATION_VERSION;

    public ArchiveObjectType ArchiveObjectType => (ArchiveObjectType)ThriveArchiveObjectType.OrganelleUpgrades;

    public bool CanBeReferencedInArchive => false;

    public static OrganelleUpgrades ReadFromArchive(ISArchiveReader reader, ushort version, int referenceId)
    {
        if (version is > SERIALIZATION_VERSION or <= 0)
            throw new InvalidArchiveVersionException(version, SERIALIZATION_VERSION);

        return new OrganelleUpgrades
        {
            ModifiableUnlockedFeatures = reader.ReadObject<List<string>>(),
            CustomUpgradeData = reader.ReadObjectOrNull<IComponentSpecificUpgrades>(),
            Expression = version >= 2 ? reader.ReadFloat() : 1,
            Protein = version >= 3 ? ProteinAdaptation.Read(reader) : default,
            Development = version >= 4 ? Math.Clamp(reader.ReadInt32(), 0, OrganelleDevelopment.Mature) : 0,
        };
    }

    public void WriteToArchive(ISArchiveWriter writer)
    {
        writer.WriteObject(ModifiableUnlockedFeatures);
        writer.WriteObjectOrNull(CustomUpgradeData);
        writer.Write(Expression);
        Protein.Write(writer);
        writer.Write(Development);
    }

    // Definitions and override lists are shared. Publish a complete snapshot so parallel predictions
    // can read the same upgrade without mutating shared rates or allocating for every process query.
    public List<TweakedProcess> GetExpressedProcesses(List<TweakedProcess> source)
    {
        float level = Expression;
        if ((level == 1 && Protein == default && Development == 0) || source.Count == 0)
            return source;

        var cached = cachedProcesses;
        if (cached != null && ReferenceEquals(cached.Source, source) && cached.Level == level &&
            cached.Protein == Protein && cached.Development == Development)
        {
            return cached.Result;
        }

        var result = new List<TweakedProcess>(source.Count);
        float output = SimulationParameters.Instance.ProcessModifiers.Capacity(level, Development);
        foreach (var item in source)
        {
            var process = item;
            process.Rate *= output;
            process.Protein = Protein;
            result.Add(process);
        }

        cachedProcesses = new ExpressedProcesses(source, level, Protein, Development, result);
        return result;
    }

    public bool Equals(OrganelleUpgrades? other)
    {
        // TODO: allow default value to equal null, see: https://github.com/Revolutionary-Games/Thrive/issues/4091
        if (other == null || Expression != other.Expression || Protein != other.Protein ||
            Development != other.Development)
        {
            return false;
        }

        if (!UnlockedFeatures.SequenceEqual(other.UnlockedFeatures))
            return false;

        if (CustomUpgradeData == null)
            return other.CustomUpgradeData == null;

        if (other.CustomUpgradeData == null)
            return false;

        return CustomUpgradeData.Equals(other.CustomUpgradeData);
    }

    public override bool Equals(object? obj)
    {
        return Equals(obj as OrganelleUpgrades);
    }

    public OrganelleUpgrades Clone()
    {
        return new OrganelleUpgrades
        {
            // The published process snapshot is read-only. A change to either copy's source or
            // expression settings replaces just that copy's snapshot on the next lookup.
            cachedProcesses = cachedProcesses,
            Expression = Expression,
            Development = Development,
            Protein = Protein,
            ModifiableUnlockedFeatures = new List<string>(UnlockedFeatures),
            CustomUpgradeData = (IComponentSpecificUpgrades?)CustomUpgradeData?.Clone(),
        };
    }

    public override int GetHashCode()
    {
        var unlockedFeaturesHash = 17 ^ Protein.GetHashCode() ^ Development ^
            (Expression == 1 ? 0 : Expression.GetHashCode());
        foreach (var feature in UnlockedFeatures)
            unlockedFeaturesHash = unlockedFeaturesHash * 31 + feature.GetHashCode();

        return unlockedFeaturesHash * 3 ^
            (CustomUpgradeData != null ? CustomUpgradeData.GetHashCode() : 1) * 1151;
    }

    public ulong GetVisualHashCode()
    {
        // This assumes all unlocks affect the visuals, but that isn't really true
        return (Expression == 1 ? 0 : (ulong)Expression.GetHashCode()) ^
            ulong.RotateRight(PersistentStringHash.GetHash(UnlockedFeatures), 5) ^
            (CustomUpgradeData != null ? CustomUpgradeData.GetVisualHashCode() : 1) * 1151;
    }

    private sealed record ExpressedProcesses(List<TweakedProcess> Source, float Level, ProteinAdaptation Protein,
        int Development, List<TweakedProcess> Result);
}
