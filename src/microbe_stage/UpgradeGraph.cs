using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using ThriveScriptsShared;

/// <summary>
///   Reversible transitions. Registry files list each edge once. Every option must be
///   reachable from every other one, even if intermediate nodes are currently locked.
/// </summary>
public sealed class UpgradeGraph<T>
    where T : notnull
{
    private readonly Dictionary<T, HashSet<T>> links = new();

    public UpgradeGraph(string name, IEnumerable<T> choices, Dictionary<T, T[]> edges)
    {
        foreach (var choice in choices)
            links.Add(choice, new HashSet<T>());

        foreach (var (from, targets) in edges)
        {
            if (!links.TryGetValue(from, out var neighbours))
                throw new InvalidRegistryDataException(name, nameof(UpgradeGraph<T>), $"Unknown upgrade {from}");

            foreach (var target in targets)
            {
                if (!links.TryGetValue(target, out var reverse) || reverse == neighbours)
                {
                    throw new InvalidRegistryDataException(name, nameof(UpgradeGraph<T>),
                        $"Bad edge {from} to {target}");
                }

                neighbours.Add(target);
                reverse.Add(from);
            }
        }

        var pending = new Queue<T>();
        var reached = new HashSet<T>();
        pending.Enqueue(links.Keys.First());
        while (pending.TryDequeue(out var next))
        {
            if (!reached.Add(next))
                continue;

            foreach (var neighbour in links[next])
                pending.Enqueue(neighbour);
        }

        if (reached.Count != links.Count)
            throw new InvalidRegistryDataException(name, nameof(UpgradeGraph<T>), "Disconnected upgrade tree");
    }

    public static UpgradeGraph<T> Load(string name, IEnumerable<T> choices, string json)
    {
        return new UpgradeGraph<T>(name, choices, JsonConvert.DeserializeObject<Dictionary<T, T[]>>(json) ??
            throw new InvalidRegistryDataException(name, nameof(UpgradeGraph<T>), "Missing transitions"));
    }

    public IReadOnlyCollection<T> Neighbours(T choice)
    {
        return links[choice];
    }

    public bool Adjacent(T first, T second)
    {
        return links[first].Contains(second);
    }
}
