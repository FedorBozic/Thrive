using System.Collections.Generic;

/// <summary>
///   Internal systems and flagella use stable inventory addresses for save and undo operations.
///   Gaps are allowed. Inventory order has no bearing on flagellar attachment sites.
/// </summary>
public static class BacterialSystemLayout
{
    public static bool FindSpace(OrganelleLayout<OrganelleTemplate> layout, OrganelleTemplate addition)
    {
        bool flagella = addition.Definition.HasMovementComponent;
        if (flagella)
        {
            foreach (var system in layout)
            {
                if (system.Definition.HasMovementComponent)
                    return false;
            }
        }

        // Reserve the forward and rear directions independently of the inventory. Other appendages
        // can share a pole by taking a neighbouring attachment point.
        if (!flagella && addition.Definition.PositionedExternally && addition.Definition.HexCount == 1)
        {
            var anchor = addition.Definition.InternalName switch
            {
                "pilus" => new Hex(0, -1),
                "slimeJet" => new Hex(-1, 1),
                _ => new Hex(1, -1),
            };

            if (layout.GetByExactElementRootPosition(anchor) == null)
            {
                addition.Position = anchor;
                return true;
            }
        }

        if ((flagella || !addition.Definition.PositionedExternally) && !addition.Definition.HasNucleusFeature &&
            addition.Definition.HexCount == 1)
        {
            // A free key never depends on neighbours, connectivity, or the cell's size.
            for (int index = 0; index <= layout.Count; ++index)
            {
                int slot = index % 2 == 0 ? -index / 2 : (index + 1) / 2;
                var key = new Hex(slot, 0);
                if (layout.GetByExactElementRootPosition(key) != null)
                    continue;

                addition.Position = key;
                return true;
            }
        }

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

        // Other external systems still use their position to determine direction.
        int direction = addition.Definition.InternalName switch
        {
            "slimeJet" => 1,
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

    public static bool CanRemove(OrganelleLayout<OrganelleTemplate> layout, OrganelleTemplate removal)
    {
        return removal.Definition.InternalName != "cytoplasm" && layout.Count > 1 && layout.Contains(removal);
    }

    /// <summary>
    ///   Materialise a connected physical layout only on acquiring a nucleus. Keep existing neighbours
    ///   and anchors where possible. Each destination is unoccupied even before the moves, so editor
    ///   undo can restore the original inventory and Auto-Evo can use the same plan.
    /// </summary>
    public static List<(OrganelleTemplate System, Hex Position)> NucleusMoves(
        OrganelleLayout<OrganelleTemplate> layout, OrganelleTemplate nucleus)
    {
        var moves = new List<(OrganelleTemplate, Hex)>();
        var occupied = layout.ComputeHexCache();
        var connected = new HashSet<Hex>();
        var pending = new Queue<Hex>();
        foreach (var offset in nucleus.RotatedHexes)
        {
            occupied.Add(nucleus.Position + offset);
            pending.Enqueue(nucleus.Position + offset);
        }

        var free = new SortedSet<Hex>();
        while (pending.TryDequeue(out var position))
        {
            if (!connected.Add(position))
                continue;

            foreach (var offset in Hex.HexNeighbourOffset.Values)
            {
                var neighbour = position + offset;
                if (occupied.Contains(neighbour))
                {
                    pending.Enqueue(neighbour);
                }
                else
                {
                    free.Add(neighbour);
                }
            }
        }

        foreach (var system in layout)
        {
            if (connected.Contains(system.Position))
                continue;

            // All bacterial systems occupy a single address. The physical nucleus was reserved above.
            var target = free.Min;
            moves.Add((system, target));
            free.Remove(target);
            occupied.Add(target);
            foreach (var offset in Hex.HexNeighbourOffset.Values)
            {
                if (!occupied.Contains(target + offset))
                    free.Add(target + offset);
            }
        }

        return moves;
    }
}
