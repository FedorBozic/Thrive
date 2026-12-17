using System.Collections.Generic;

/// <summary>
///   Adapts system counts to the existing organelle representation. Preserve existing instances and their
///   upgrades, including on transition to a nucleus. Only the editor actions mutate the real layout.
/// </summary>
public static class BacterialSystemLayout
{
    public static bool FindSpace(OrganelleLayout<OrganelleTemplate> layout, OrganelleTemplate addition)
    {
        var first = new List<Hex>();
        var second = new List<Hex>();
        var occupied = new HashSet<Hex>();
        layout.ComputeHexCache(occupied, first);
        var candidates = new HashSet<Hex>();
        foreach (var position in occupied)
        {
            foreach (var offset in Hex.HexNeighbourOffset.Values)
            {
                var neighbour = position + offset;
                if (!occupied.Contains(neighbour))
                    candidates.Add(neighbour);
            }
        }

        // Prefer compact packing. A multi-hex nucleus can touch an existing system at any of its hexes.
        var ordered = new List<Hex>(candidates);
        ordered.Sort();

        // The player no longer steers placement. Give thrust and attack systems useful default directions.
        int direction = addition.Definition.InternalName switch
        {
            "flagellum" or "slimeJet" => 1,
            "pilus" => -1,
            _ => 0,
        };
        if (direction != 0)
        {
            ordered.Sort((a, b) =>
            {
                int order = direction * Hex.AxialToCartesian(b).Z.CompareTo(Hex.AxialToCartesian(a).Z);
                return order == 0 ? a.CompareTo(b) : order;
            });
        }

        foreach (var position in ordered)
        {
            foreach (var offset in addition.RotatedHexes)
            {
                addition.Position = position - offset;
                if (layout.CanPlaceAndIsTouching(addition, first, second))
                    return true;
            }
        }

        return false;
    }

    /// <summary>
    ///   Removing a bridge in an old layout can leave disconnected islands. In that case, fill its slot with
    ///   a peripheral system as part of the same reversible edit. Bacterial systems occupy one slot each.
    /// </summary>
    public static bool TryRemove(OrganelleLayout<OrganelleTemplate> layout, OrganelleTemplate removal,
        out OrganelleTemplate? relocate)
    {
        relocate = null;
        if (layout.Count <= 1 || !layout.Contains(removal))
            return false;

        var scratch = new OrganelleLayout<OrganelleTemplate>();
        var first = new List<Hex>();
        var second = new List<Hex>();
        var occupied = new HashSet<Hex>();
        var queue = new Queue<Hex>();

        bool ConnectedWithout(OrganelleTemplate excluded)
        {
            scratch.Clear();
            foreach (var item in layout)
            {
                if (!ReferenceEquals(item, excluded))
                    scratch.AddFast(item, first, second);
            }

            return scratch.GetIslandHexes(first, occupied, second, queue) == 0;
        }

        if (ConnectedWithout(removal))
            return true;

        for (int i = layout.Count - 1; i >= 0; --i)
        {
            var item = layout.Organelles[i];
            if (item.Definition.HexCount == 1 && !ReferenceEquals(item, removal) && ConnectedWithout(item))
            {
                relocate = item;
                return true;
            }
        }

        return false;
    }
}
