using System;
using System.Collections.Generic;
using System.Linq;
using SharedBase.Archive;

/// <summary>
///   Upgrades for a placed or template organelle
/// </summary>
public class OrganelleUpgrades : IEquatable<OrganelleUpgrades>, IArchivable, IReadOnlyOrganelleUpgrades
{
    public const ushort SERIALIZATION_VERSION = 6;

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

    // Sparse, copy-on-write levels. Expression is already stored in its inherited field above.
    public IReadOnlyDictionary<string, int>? SliderLevels { get; private set; }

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
        if (version != SERIALIZATION_VERSION)
            throw new InvalidArchiveVersionException(version, SERIALIZATION_VERSION);

        var result = new OrganelleUpgrades
        {
            ModifiableUnlockedFeatures = reader.ReadObject<List<string>>(),
            CustomUpgradeData = reader.ReadObjectOrNull<IComponentSpecificUpgrades>(),
            Expression = reader.ReadFloat(),
        };

        int count = reader.ReadInt32();
        if (count > 0)
        {
            var levels = new Dictionary<string, int>();
            for (int i = 0; i < count; ++i)
                levels.Add(reader.ReadString() ?? throw new NullArchiveObjectException(), reader.ReadInt32());

            result.SliderLevels = levels;
        }

        return result;
    }

    public void WriteToArchive(ISArchiveWriter writer)
    {
        writer.WriteObject(ModifiableUnlockedFeatures);
        writer.WriteObjectOrNull(CustomUpgradeData);
        writer.Write(Expression);
        writer.Write(SliderLevels?.Count ?? 0);
        if (SliderLevels != null)
        {
            foreach (var (id, level) in SliderLevels)
            {
                writer.Write(id);
                writer.Write(level);
            }
        }
    }

    public void SetSlider(OrganelleSlider slider, int level)
    {
        level = Math.Clamp(level, slider.Min, slider.Max);
        if (slider.Effect == OrganelleSlider.Kind.Expression)
        {
            Expression = slider.Factor(level);
            return;
        }

        var levels = SliderLevels == null ? new Dictionary<string, int>() : new Dictionary<string, int>(SliderLevels);
        if (level == slider.Default)
        {
            levels.Remove(slider.InternalName);
        }
        else
        {
            levels[slider.InternalName] = level;
        }

        SliderLevels = levels.Count > 0 ? levels : null;
    }

    public void CopySliders(IReadOnlyOrganelleUpgrades? source)
    {
        Expression = source?.Expression ?? 1;
        SliderLevels = source?.SliderLevels;
    }

    // Definitions and override lists are shared. Publish a complete snapshot so parallel predictions
    // can read the same upgrade without mutating shared rates or allocating for every process query.
    public List<TweakedProcess> GetExpressedProcesses(List<TweakedProcess> source, OrganelleDefinition definition)
    {
        float level = Expression;
        if ((level == 1 && SliderLevels == null) || source.Count == 0)
            return source;

        var cached = cachedProcesses;
        if (cached != null && ReferenceEquals(cached.Source, source) && cached.Level == level &&
            cached.Levels == SliderLevels && cached.Definition == definition)
        {
            return cached.Result;
        }

        var result = new List<TweakedProcess>(source.Count);
        foreach (var item in source)
        {
            var process = item;
            if (definition.ExpressionSlider == null)
                process.Rate *= level;

            foreach (var slider in definition.Sliders.Values)
                process = slider.Apply(process, slider.Level(this));

            result.Add(process);
        }

        cachedProcesses = new ExpressedProcesses(source, level, SliderLevels, definition, result);
        return result;
    }

    public bool Equals(OrganelleUpgrades? other)
    {
        // TODO: allow default value to equal null, see: https://github.com/Revolutionary-Games/Thrive/issues/4091
        if (other == null || Expression != other.Expression || !SameLevels(other))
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
            SliderLevels = SliderLevels,
            ModifiableUnlockedFeatures = new List<string>(UnlockedFeatures),
            CustomUpgradeData = (IComponentSpecificUpgrades?)CustomUpgradeData?.Clone(),
        };
    }

    public override int GetHashCode()
    {
        var unlockedFeaturesHash = 17 ^ (Expression == 1 ? 0 : Expression.GetHashCode());
        if (SliderLevels != null)
        {
            foreach (var (id, level) in SliderLevels)
                unlockedFeaturesHash ^= HashCode.Combine(id, level);
        }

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

    private bool SameLevels(OrganelleUpgrades other)
    {
        if (SliderLevels == other.SliderLevels)
            return true;

        if (SliderLevels == null || other.SliderLevels == null || SliderLevels.Count != other.SliderLevels.Count)
            return false;

        foreach (var (id, level) in SliderLevels)
        {
            if (!other.SliderLevels.TryGetValue(id, out int value) || level != value)
                return false;
        }

        return true;
    }

    private sealed record ExpressedProcesses(List<TweakedProcess> Source, float Level,
        IReadOnlyDictionary<string, int>? Levels, OrganelleDefinition Definition, List<TweakedProcess> Result);
}
