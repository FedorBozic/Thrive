using System;
using System.Collections;
using System.Collections.Generic;
using Godot;
using JetBrains.Annotations;
using SharedBase.Archive;

/// <summary>
///   Object that stores compound amounts and capacities
/// </summary>
public class CompoundBag : ICompoundStorage, IEnumerable<KeyValuePair<Compound, float>>, IArchivable
{
    public const ushort SERIALIZATION_VERSION = 3;

    // This is not saved as this is re-set by the process system very quickly
    private readonly HashSet<Compound> usefulCompounds = new();

    /// <summary>
    ///   Temporary data holder used to avoid extraneous allocations each game update
    /// </summary>
    private readonly List<Compound> tempCompounds = new();

    private Dictionary<Compound, float>? compoundCapacities;

    private float nominalCapacity;

    public CompoundBag(float nominalCapacity)
    {
        NominalCapacity = nominalCapacity;
        Compounds = new Dictionary<Compound, float>();
    }

    private CompoundBag(Dictionary<Compound, float> compounds, Dictionary<Compound, float>? compoundCapacities,
        float nominalCapacity)
    {
        Compounds = compounds;
        this.compoundCapacities = compoundCapacities;
        this.nominalCapacity = nominalCapacity;
    }

    /// <summary>
    ///   Specifies the default capacity for all compounds that do
    ///   not have a specific capacity set in <see cref="compoundCapacities"/>
    /// </summary>
    public float NominalCapacity
    {
        get => nominalCapacity;
        set
        {
            nominalCapacity = value;

            if (nominalCapacity < 0)
                throw new ArgumentException("Capacity can't be negative", nameof(NominalCapacity));
        }
    }

    /// <summary>
    ///   Returns all compounds. Don't modify the returned value!
    ///   Except if you want to ignore capacity...
    /// </summary>
    public Dictionary<Compound, float> Compounds { get; private set; }

    public CompoundFlowAccount? FlowAccount { get; set; }

    public ushort CurrentArchiveVersion => SERIALIZATION_VERSION;
    public ArchiveObjectType ArchiveObjectType => (ArchiveObjectType)ThriveArchiveObjectType.CompoundBag;
    public bool CanBeReferencedInArchive => false;

    /// <summary>
    ///   Retained elemental sulfur in amol of S atoms. Kept outside the exchangeable compound
    ///   dictionary so colony sharing, venting and metabolism cannot use the solid as sulfide.
    /// </summary>
    internal double ElementalSulfurAttomoles { get; set; }

    /// <summary>
    ///   Ferric deposits on the envelope in amol of Fe atoms. Only the ferrous buffer is exchangeable.
    /// </summary>
    internal double FerricIronAttomoles { get; set; }

    public static CompoundBag ReadFromArchive(ISArchiveReader reader, ushort version, int referenceId)
    {
        if (version is > SERIALIZATION_VERSION or <= 0)
            throw new InvalidArchiveVersionException(version, SERIALIZATION_VERSION);

        return new CompoundBag(reader.ReadObject<Dictionary<Compound, float>>(),
            reader.ReadObjectOrNull<Dictionary<Compound, float>>(), reader.ReadFloat())
        {
            ElementalSulfurAttomoles = version >= 2 ? reader.ReadDouble() : 0,
            FerricIronAttomoles = version >= 3 ? reader.ReadDouble() : 0,
        };
    }

    public void WriteToArchive(ISArchiveWriter writer)
    {
        writer.WriteObject(Compounds);

        if (compoundCapacities != null)
        {
            writer.WriteObject(compoundCapacities);
        }
        else
        {
            writer.WriteNullObject();
        }

        writer.Write(NominalCapacity);
        writer.Write(ElementalSulfurAttomoles);
        writer.Write(FerricIronAttomoles);
    }

    /// <summary>
    ///   Gets the capacity for a given compound
    /// </summary>
    /// <param name="compound">Compound type to get capacity for</param>
    /// <param name="ignoreUsefulness">
    ///   If true, then the capacity check ignores if the compound is not considered useful and returns the real
    ///   physical capacity even if the compound is not considered useful to add
    /// </param>
    /// <returns>
    ///   Returns the capacity this bag has for storing the compound if it is useful, otherwise 0
    /// </returns>
    /// <remarks>
    ///   <para>
    ///     TODO: maybe put this in the base interface with the default value of false for ignore usefulness?
    ///   </para>
    /// </remarks>
    public float GetCapacityForCompound(Compound compound, bool ignoreUsefulness)
    {
        if (!ignoreUsefulness && !IsUseful(compound) && !SimulationParameters.GetCompound(compound).AlwaysAbsorbable)
            return 0;

        if (compoundCapacities != null && compoundCapacities.TryGetValue(compound, out var capacity))
            return capacity;

        return NominalCapacity;
    }

    /// <inheritdoc cref="GetCapacityForCompound(Compound,bool)"/>
    public float GetCapacityForCompound(Compound compound)
    {
        return GetCapacityForCompound(compound, false);
    }

    /// <summary>
    ///   Adds specialized capacity for a compound. <see cref="NominalCapacity"/> must be set before calling this.
    ///   To reset this value call <see cref="ClearSpecificCapacities"/> to restart filling this info.
    /// </summary>
    /// <param name="compound">The compound type</param>
    /// <param name="capacityToAdd">Capacity to add for this compound</param>
    /// <remarks>
    ///   <para>
    ///     This now adds capacity (and starts capacities from the nominal capacity) instead of setting the value
    ///     directly. This is to allow the <see cref="MicrobeInternalCalculations"/> method that updates this to avoid
    ///     memory allocations.
    ///   </para>
    /// </remarks>
    public void AddSpecificCapacityForCompound(Compound compound, float capacityToAdd)
    {
        if (capacityToAdd < 0)
            throw new ArgumentException("Capacity to set can't be negative", nameof(capacityToAdd));

        if (compound == Compound.Invalid)
        {
            GD.PrintErr("Cannot add compound capacity of invalid type to bag");
            return;
        }

        compoundCapacities ??= new Dictionary<Compound, float>();

        if (!compoundCapacities.TryGetValue(compound, out var existing))
        {
            // Add nominal capacity as the base amount here when the first specific capacity value is added
            compoundCapacities[compound] = capacityToAdd + NominalCapacity;
        }
        else
        {
            compoundCapacities[compound] = existing + capacityToAdd;
        }
    }

    public float GetCompoundAmount(Compound compound)
    {
        Compounds.TryGetValue(compound, out var amount);

        return amount;
    }

    /// <summary>
    ///   The space available for a compound of given type. If not useful no free space is ever reported.
    /// </summary>
    /// <param name="compound">The compound type to check</param>
    /// <returns>The free space available</returns>
    public float GetFreeSpaceForCompound(Compound compound)
    {
        // Due to venting not triggering immediately at capacity, we use max here to avoid negative free space
        return Math.Max(GetCapacityForCompound(compound) - GetCompoundAmount(compound), 0);
    }

    public float TakeCompound(Compound compound, float amount) => TakeCompound(compound, amount, "FLOW_OTHER_USE");

    public float TakeCompound(Compound compound, float amount, string source, bool trackShortfall = false)
    {
        var requested = amount;
        var taken = TakeFromStorage(compound, amount);
        if (taken > 0 || trackShortfall)
        {
            FlowAccount?.Record(compound, source, false, taken, trackShortfall ? requested - taken : 0,
                CompoundFlowAccount.Limit.Input, compound);
        }

        return taken;
    }

    public float AddCompound(Compound compound, float amount)
    {
        return AddCompound(compound, amount, false);
    }

    /// <summary>
    ///   Adds some compound to this bag, optionally ignoring whether the compound is considered useful
    /// </summary>
    /// <param name="compound">The compound type to add</param>
    /// <param name="amount">How much of the compound to add</param>
    /// <param name="ignoreUsefulness">
    ///   If true, then the compound is added up to the physical capacity even if it is not marked useful (see
    ///   <see cref="GetCapacityForCompound(Compound,bool)"/>)
    /// </param>
    /// <returns>Returns the amount that was added, which can be less than the given amount.</returns>
    public float AddCompound(Compound compound, float amount, bool ignoreUsefulness)
    {
        return AddCompound(compound, amount, ignoreUsefulness, "FLOW_OTHER_GAIN");
    }

    public float AddCompound(Compound compound, float amount, bool ignoreUsefulness, string source)
    {
        if (amount <= 0.0f)
            return amount;

        if (compound == Compound.Invalid)
        {
            GD.PrintErr("Cannot add compound amount of invalid type to bag");
            return 0;
        }

        float existingAmount = GetCompoundAmount(compound);

        // A change in capacity can leave excess pending venting. An attempted deposit must never destroy it.
        float capacity = GetCapacityForCompound(compound, ignoreUsefulness);
        if (existingAmount >= capacity)
            return 0;

        float newAmount = Math.Min(existingAmount + amount, capacity);

        Compounds[compound] = newAmount;

        float added = newAmount - existingAmount;
        if (added > 0)
            FlowAccount?.Record(compound, source, true, added);

        return added;
    }

    [MustDisposeResource]
    public IEnumerator<KeyValuePair<Compound, float>> GetEnumerator()
    {
        return Compounds.GetEnumerator();
    }

    public void ClearCompounds()
    {
        ElementalSulfurAttomoles = 0;
        FerricIronAttomoles = 0;
        Compounds.Clear();
    }

    public void ClearUseful()
    {
        usefulCompounds.Clear();
    }

    public void ClearSpecificCapacities()
    {
        compoundCapacities?.Clear();
    }

    public void SetUseful(Compound compound)
    {
        if (compound == Compound.Invalid)
        {
            GD.PrintErr("Cannot set invalid compound type as useful in bag");
            return;
        }

        usefulCompounds.Add(compound);
    }

    /// <summary>
    ///   Returns true if at least one compound type has been marked useful.
    ///   This is used to detect that process system has ran before venting.
    /// </summary>
    public bool HasAnyBeenSetUseful()
    {
        return usefulCompounds.Count > 0;
    }

    public bool IsUseful(Compound compound)
    {
        if (IsSpecificallySetUseful(compound))
        {
            return true;
        }

        // Now that compound is just an index, this needs to look up the actual data so this isn't as efficient as
        // before
        return SimulationParameters.GetCompound(compound).IsAlwaysUseful;
    }

    public bool IsUseful(CompoundDefinition compound)
    {
        // This variant checks always useful first as the data is immediately available
        if (compound.IsAlwaysUseful)
            return true;

        return IsSpecificallySetUseful(compound.ID);
    }

    public bool IsSpecificallySetUseful(Compound compound)
    {
        return usefulCompounds.Contains(compound);
    }

    public void CopyUsefulToHash(HashSet<Compound> target, bool copyDefaults = false)
    {
        foreach (var usefulCompound in usefulCompounds)
        {
            target.Add(usefulCompound);
        }

        if (copyDefaults)
        {
            foreach (var compound in SimulationParameters.Instance.GetAllCompounds().Values)
            {
                if (compound.IsAlwaysUseful)
                    target.Add(compound.ID);
            }
        }
    }

    /// <summary>
    ///   Checks if any of the given compounds are marked specifically useful. This uses List indexed access to avoid
    ///   interface-typed foreach allocations in hot paths.
    /// </summary>
    /// <param name="compounds">Compounds to check</param>
    /// <returns>True if any are set specifically useful</returns>
    public bool AreAnySpecificallySetUseful(List<Compound> compounds)
    {
        foreach (var compound in compounds)
        {
            if (usefulCompounds.Contains(compound))
                return true;
        }

        return false;
    }

    /// <summary>
    ///   Copies the useful data from another bag
    /// </summary>
    public void CopyUsefulFrom(CompoundBag other)
    {
        ClearUseful();

        foreach (var useful in other.usefulCompounds)
        {
            usefulCompounds.Add(useful);
        }
    }

    /// <summary>
    ///   Returns true only if this compound bag contains any compounds whatsoever
    /// </summary>
    /// <returns>True if not empty</returns>
    public bool HasAnyCompounds()
    {
        foreach (var compoundsValue in Compounds.Values)
        {
            if (compoundsValue > 0)
                return true;
        }

        return false;
    }

    public void AddInitialCompounds(IReadOnlyDictionary<Compound, float> compounds)
    {
        foreach (var entry in compounds)
        {
            if (!Compounds.TryGetValue(entry.Key, out var existingAmount))
            {
                Compounds[entry.Key] = entry.Value;
                continue;
            }

            float toAdd = entry.Value - existingAmount;

            if (toAdd > 0)
                Compounds[entry.Key] = existingAmount + toAdd;
        }
    }

    /// <summary>
    ///   Adds an extra initial compound that respects storage space (used, for example, for night compound buff)
    /// </summary>
    /// <param name="compound">Compound type</param>
    /// <param name="amount">Amount</param>
    public void AddExtraInitialCompoundIfUnderStorageLimit(Compound compound, float amount)
    {
        if (amount <= 0)
            return;

        AddCompound(compound, amount, true);
    }

    /// <summary>
    ///   Tops up on a compound to be at least at the minimum value (ignores usefulness but takes capacity into
    ///   account)
    /// </summary>
    /// <param name="compound">Compound type to add</param>
    /// <param name="wantedMinimumAmount">Minimum level of the compound that should be reached</param>
    public void TopUpCompound(Compound compound, float wantedMinimumAmount)
    {
        if (wantedMinimumAmount <= 0)
            return;

        Compounds.TryGetValue(compound, out var existingAmount);

        Compounds[compound] = Math.Max(existingAmount,
            Math.Min(wantedMinimumAmount, GetCapacityForCompound(compound, true)));
    }

    public void ClampNegativeCompoundAmounts()
    {
        foreach (var entry in Compounds)
        {
            if (entry.Value < 0.0f)
                tempCompounds.Add(entry.Key);
        }

        if (tempCompounds.Count < 1)
            return;

        foreach (var entry in tempCompounds)
        {
            Compounds[entry] = 0;
        }

        tempCompounds.Clear();
    }

    /// <summary>
    ///   Sets NaN compounds back to 0. Mitigation for https://github.com/Revolutionary-Games/Thrive/issues/3201
    ///   TODO: remove once that issue is solved
    /// </summary>
    public void FixNaNCompounds()
    {
        foreach (var entry in Compounds)
        {
            if (float.IsNaN(entry.Value))
                tempCompounds.Add(entry.Key);
        }

        if (tempCompounds.Count < 1)
            return;

        foreach (var entry in tempCompounds)
        {
            // TODO: should maybe re-enable this print to track this issue happening?
            // GD.PrintErr("Detected compound amount of ", entry.Key, " to be NaN. Setting amount to 0.");
            Compounds[entry] = 0;
        }

        tempCompounds.Clear();
    }

    [MustDisposeResource]
    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    /// <summary>
    ///   Overrides the default limit, including for substrates whose buffer is smaller than nominal capacity.
    /// </summary>
    internal void SetCompoundCapacity(Compound compound, float capacity)
    {
        compoundCapacities ??= new Dictionary<Compound, float>();
        compoundCapacities[compound] = capacity;
    }

    private float TakeFromStorage(Compound compound, float amount)
    {
        if (amount <= 0.0f || !Compounds.TryGetValue(compound, out var existingAmount))
            return 0.0f;

        amount = Math.Min(existingAmount, amount);

        Compounds[compound] = existingAmount - amount;
        return amount;
    }
}
