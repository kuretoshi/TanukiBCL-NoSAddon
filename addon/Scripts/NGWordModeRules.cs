using System;
using System.Collections.Generic;
using System.Globalization;

namespace TanukiBCL.Roles;

internal enum NGReward : byte { Shuffle, Hint, Meeting, Discard }

internal static class NGWordModeRules
{
    // Never set a quota higher than the map's supply of distinct long tasks.
    public static int TaskCount(int requested, int available) => Math.Min(Math.Max(1, requested), available);

    private static readonly NGReward[] Buttons = { NGReward.Shuffle, NGReward.Meeting, NGReward.Discard };

    public static NGReward Draw(Random random, bool canHint)
    {
        int index = random.Next(Buttons.Length + (canHint ? 1 : 0));
        return index == Buttons.Length ? NGReward.Hint : Buttons[index];
    }

    // Hints have already taken effect. Only a shuffle can hide those letters.
    public static bool CanDiscard(NGReward kind) => kind != NGReward.Hint;

    public static bool ShouldReplace(NGReward held, NGReward incoming) =>
        CanDiscard(held) && held != incoming;

    public static bool CanUse(NGReward kind, bool inMeeting, bool discussingOrVoting) =>
        kind != NGReward.Hint && (!inMeeting || (discussingOrVoting && kind != NGReward.Meeting));

    // Rotate the words around a randomly ordered circle. Only the player IDs
    // travel over the wire. Even in a two-player game nobody keeps their slot.
    public static void Shuffle(byte[] ids, Random random)
    {
        for (int i = ids.Length - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            (ids[i], ids[j]) = (ids[j], ids[i]);
        }
    }

    public static void Redistribute(NGWordAssignment[] order)
    {
        if (order.Length < 2 || Array.Exists(order, a => a.Entry == null)) return;
        var first = order[0].Entry!;
        for (int i = 0; i < order.Length - 1; i++) order[i].Redeal(order[i + 1].Entry!);
        order[^1].Redeal(first);
    }
}

internal sealed class NGWordAssignment
{
    public NGWordEntry? Entry { get; private set; }
    public int Request { get; private set; }
    public string? Hint { get; private set; }
    public string? HintText => Hint != null && CanHint ? Hint + "…" : Hint;
    public bool Used { get; set; }
    public bool CanHint => Entry != null && (Hint?.Length ?? 0) < Entry.Display.Length;
    private int lastHintTask;

    public NGWordAssignment(int[] args)
    {
        Entry = NGWordEntry.Decode(args);
        Request = args.Length > 0 ? args[0] : 0;
    }

    public bool RevealHint(int task)
    {
        if (!CanHint || task <= lastHintTask) return false;
        // Task numbers keep increasing across shuffles. Replayed grants must
        // never reveal a second character or carry a hint to the next word.
        lastHintTask = task;
        Hint += StringInfo.GetNextTextElement(Entry!.Display, Hint?.Length ?? 0);
        return true;
    }

    public void Redeal(NGWordEntry word)
    {
        Entry = word;
        // Discard delayed recognition and hit messages for the previous word.
        Request = Request == int.MaxValue ? 1 : Request + 1;
        Used = false;
        Hint = null;
    }
}

// The completed task number identifies one charge, even after the player
// uses up a perk and later earns the same perk again.
internal sealed class NGRewardCharges
{
    private readonly Queue<int> tasks = new();
    private int last;
    public int Count => tasks.Count;
    public int Next => Count == 0 ? 0 : tasks.Peek();
    public void Add(int task)
    {
        if (task <= last) return;
        last = task;
        tasks.Enqueue(task);
    }

    public bool Spend(int task)
    {
        if (task <= 0 || task != Next) return false;
        tasks.Dequeue();
        return true;
    }
}

internal sealed class NGWordProgress
{
    private readonly Dictionary<byte, int> completed = new();
    public byte? Finisher { get; private set; }

    public bool Complete(byte id, int done, int total, bool virtualTask, bool dead, bool disconnected)
    {
        if (Finisher.HasValue || virtualTask || dead || disconnected || done <= 0 || done > total ||
            done <= completed.GetValueOrDefault(id)) return false;
        completed[id] = done;
        if (done == total) Finisher = id;
        return true;
    }
}

internal struct NGWordSurvivors
{
    private int alive, eliminated;
    private bool otherDeath;
    private byte survivor;

    public void Count(byte id, bool dead, bool disconnected, bool ngDeath)
    {
        if (disconnected) return;
        if (!dead) { alive++; survivor = id; }
        else if (ngDeath) eliminated++;
        else otherDeath = true;
    }

    public bool Draw => alive == 0;
    public byte? Winner => alive == 1 && eliminated > 0 && !otherDeath ? survivor : null;
}

// One slot per player per match. Keep the high-water mark after spending,
// overwriting or discarding to reject delayed grants as well as stale clicks.
internal sealed class NGPerkSlots
{
    private readonly Dictionary<byte, (NGReward kind, NGRewardCharges uses)> held = new();
    private readonly Dictionary<byte, int> latest = new();

    public int Count(byte id) => held.TryGetValue(id, out var slot) ? slot.uses.Count : 0;
    public int Next(byte id, NGReward kind) =>
        held.TryGetValue(id, out var slot) && slot.kind == kind ? slot.uses.Next : 0;

    public bool Grant(byte id, NGReward kind, int task)
    {
        if ((byte)kind > (byte)NGReward.Discard || task <= latest.GetValueOrDefault(id)) return false;
        latest[id] = task;
        if (held.TryGetValue(id, out var slot) && NGWordModeRules.ShouldReplace(slot.kind, kind)) held.Remove(id);
        if (kind == NGReward.Hint) return true;
        if (!held.ContainsKey(id)) held[id] = (kind, new NGRewardCharges());
        held[id].uses.Add(task);
        return true;
    }

    public bool Spend(byte id, NGReward kind, int task)
    {
        if (!held.TryGetValue(id, out var slot) || slot.kind != kind || !slot.uses.Spend(task)) return false;
        if (kind == NGReward.Discard) held.Clear();
        else if (slot.uses.Count == 0) held.Remove(id);
        return true;
    }
}
