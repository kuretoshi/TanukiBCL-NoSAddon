using System;
using System.Collections.Generic;
using System.Linq;

namespace TanukiBCL.Roles;

// One instance per game. A shuffled cycle is a bijection without fixed points,
// including after dead/disconnected participants are skipped.
public sealed class VoiceCamouflageRound
{
    private sealed record Effect(int Priority, byte[] Cycle, double Until);
    private readonly Dictionary<byte, Effect> effects = new();
    private readonly Dictionary<byte, int> sequences = new();
    private int priority;
    public int NextPriority => priority + 1;

    public static byte[] CreateCycle(IEnumerable<byte> players, Random random)
    {
        var cycle = players.Distinct().OrderBy(id => id).ToArray();
        for (int i = cycle.Length - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            (cycle[i], cycle[j]) = (cycle[j], cycle[i]);
        }
        return cycle;
    }

    public bool Start(byte owner, int sequence, int order, byte[] cycle, double now, double seconds)
    {
        if (sequence <= sequences.GetValueOrDefault(owner) || order <= 0 ||
            cycle == null || cycle.Length < 2 || cycle.Length > 24 || !cycle.Contains(owner) ||
            cycle.Distinct().Count() != cycle.Length || !double.IsFinite(now) ||
            !double.IsFinite(seconds) || seconds < 1 || seconds > 120 ||
            effects.TryGetValue(owner, out var current) && now < current.Until) return false;
        sequences[owner] = sequence;
        priority = Math.Max(priority, order);
        effects[owner] = new Effect(order, (byte[])cycle.Clone(), now + seconds);
        return true;
    }

    public bool Stop(byte owner, int sequence)
    {
        if (sequence <= sequences.GetValueOrDefault(owner)) return false;
        sequences[owner] = sequence;
        effects.Remove(owner);
        return true;
    }

    public bool TryOrigin(byte speaker, double now, Func<byte, bool> living, out byte origin)
    {
        origin = speaker;
        if (!double.IsFinite(now) || !living(speaker)) return false;
        Effect? selected = null;
        byte selectedOwner = 255;
        foreach (var entry in effects)
        {
            if (now >= entry.Value.Until || !living(entry.Key)) continue;
            // A logical clock avoids depending on different PCs' wall clocks.
            // Simultaneous activations use the same player-id tie break everywhere.
            if (selected == null || entry.Value.Priority > selected.Priority ||
                entry.Value.Priority == selected.Priority && entry.Key < selectedOwner)
            {
                selected = entry.Value;
                selectedOwner = entry.Key;
            }
        }
        if (selected == null) return false;
        int index = Array.IndexOf(selected.Cycle, speaker);
        if (index < 0) return false;
        for (int offset = 1; offset < selected.Cycle.Length; offset++)
        {
            byte target = selected.Cycle[(index + offset) % selected.Cycle.Length];
            if (!living(target)) continue;
            origin = target;
            return true;
        }
        return false;
    }

    public void Remove(byte owner) => effects.Remove(owner);
    // Retain replay watermarks until the game module itself is released.
    public void Clear() => effects.Clear();
}
