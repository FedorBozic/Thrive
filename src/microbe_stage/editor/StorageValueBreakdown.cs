using System.Collections.Generic;

/// <summary>
///   Stores a summary of an organism's storage, including how much of it comes from the specialization bonus.
/// </summary>
public class StorageValueBreakdown
{
    public readonly Dictionary<Compound, ValueBreakdown> SpecificStorage = new();

    public ValueBreakdown NominalStorage;

    public BacterialGeometry? BacterialGeometry;
    public float StorageFactor;

    public void Add(Compound compound, float baseValue, float specializationBonus)
    {
        AddOffset(compound, baseValue, baseValue * specializationBonus);
    }

    public void AddOffset(Compound compound, float baseValue, float total)
    {
        if (!SpecificStorage.TryGetValue(compound, out ValueBreakdown breakdown))
            breakdown = default(ValueBreakdown);

        breakdown.Total += total;

        var specialization = total - baseValue;
        breakdown.Specialization += specialization;

        breakdown.Base += baseValue;

        SpecificStorage[compound] = breakdown;
    }

    public void Clear()
    {
        NominalStorage.Total = 0;
        NominalStorage.Specialization = 0;
        NominalStorage.Base = 0;

        SpecificStorage.Clear();
        BacterialGeometry = null;
        StorageFactor = 0;
    }
}
