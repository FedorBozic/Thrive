using System.Collections.Concurrent;
using System.Collections.Generic;
using Arch.Core;
using Arch.Core.Extensions;
using Components;
using Godot;

/// <summary>
///   AI workers submit decisions. Only the fixed-step owner touches Jolt, creates anchors or releases ghosts.
///   Reuse the ray buffers across landings, including failed attempts on a fissure.
/// </summary>
internal sealed class AIPilusAttachments
{
    private readonly ConcurrentQueue<Entity> requests = new();
    private readonly List<PilusAttachment> active = new();
    private readonly Stack<PilusAttachment> available = new();

    public int Count => active.Count;
    public IReadOnlyList<PilusAttachment> Active => active;

    public void Request(Entity cell)
    {
        requests.Enqueue(cell);
    }

    public void Update(MicrobeWorldSimulation simulation, float delta)
    {
        if (!simulation.RunAI || CheatManager.NoAI)
        {
            if (active.Count > 0 || !requests.IsEmpty)
                Clear();

            return;
        }

        while (requests.TryDequeue(out var cell))
        {
            if (!cell.IsAliveAndHas<MicrobeAI>() || !cell.Get<MicrobeAI>().WantsAttachment ||
                cell.Has<PlayerMarker>())
            {
                continue;
            }

            var attachment = available.TryPop(out var unused) ? unused : new PilusAttachment();
            if (attachment.StartAI(simulation, cell))
            {
                active.Add(attachment);
            }
            else
            {
                available.Push(attachment);
            }
        }

        for (int i = active.Count - 1; i >= 0; --i)
        {
            var attachment = active[i];
            attachment.AdvanceAI(simulation, delta);
            if (attachment.Active)
                continue;

            active[i] = active[^1];
            active.RemoveAt(active.Count - 1);
            available.Push(attachment);
        }
    }

    public void UpdateDisplay(Node parent)
    {
        foreach (var attachment in active)
            attachment.UpdateDisplay(parent);
    }

    public void Clear()
    {
        requests.Clear();
        foreach (var attachment in active)
        {
            attachment.Clear();
            available.Push(attachment);
        }

        active.Clear();
    }
}
