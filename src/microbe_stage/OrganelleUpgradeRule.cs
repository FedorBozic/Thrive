using System;
using System.Collections.Generic;
using System.Linq;
using ThriveScriptsShared;
using UnlockConstraints;

/// <summary>
///   Keyed by the same ID as the choice in the editor, including custom upgraders.
///   Unlock conditions govern acquisition. Form compatibility persists while installed.
/// </summary>
public sealed class OrganelleUpgradeRule
{
    public string[] Neighbours = [];
    public BacterialForm[]? AllowedForms;
    public BacterialForm[]? ExcludedForms;
    public List<ConditionSet>? UnlockConditions;

    public bool Allows(BacterialForm? form)
    {
        return (AllowedForms == null || (form.HasValue && AllowedForms.Contains(form.Value))) &&
            (!form.HasValue || ExcludedForms?.Contains(form.Value) != true);
    }

    public void Check(string name)
    {
        if (AllowedForms is { Length: 0 } || (AllowedForms != null && ExcludedForms != null) ||
            AllowedForms?.Any(form => !Enum.IsDefined(form)) == true ||
            ExcludedForms?.Any(form => !Enum.IsDefined(form)) == true || UnlockConditions is { Count: 0 })
        {
            throw new InvalidRegistryDataException(name, nameof(OrganelleUpgradeRule), "Invalid upgrade conditions");
        }

        if (UnlockConditions != null)
        {
            foreach (var set in UnlockConditions)
                set.Check(name);
        }
    }

    public void Resolve(SimulationParameters parameters)
    {
        if (UnlockConditions != null)
        {
            foreach (var set in UnlockConditions)
                set.Resolve(parameters);
        }
    }
}
