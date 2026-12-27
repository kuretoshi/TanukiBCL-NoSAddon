using System;
using System.Collections.Generic;
using System.Globalization;

namespace TanukiBCL.Roles;

internal enum NGReward : byte { Shuffle, Hint, Meeting, Discard, AddTask, Reactor, Comms, Oxygen, Burger, Radio, OkWord }
internal enum NGWordHit { Ignore, Eliminate, Win }

internal static class NGWordModeRules
{
    // Never set a quota higher than the map's supply of distinct long tasks.
    public static int TaskCount(int requested, int available) => Math.Min(Math.Max(1, requested), available);

    public static bool IsSabotage(NGReward kind) => kind is NGReward.Reactor or NGReward.Comms or NGReward.Oxygen;

    public static NGReward[] Buttons(bool reactor, bool comms, bool oxygen, bool burger)
    {
        var pool = new List<NGReward> { NGReward.Shuffle, NGReward.Meeting, NGReward.Discard, NGReward.AddTask };
        if (reactor) pool.Add(NGReward.Reactor);
        if (comms) pool.Add(NGReward.Comms);
        if (oxygen) pool.Add(NGReward.Oxygen);
        if (burger) pool.Add(NGReward.Burger);
        pool.Add(NGReward.Radio);
        pool.Add(NGReward.OkWord);
        return pool.ToArray();
    }

    public static NGReward Draw(Random random, NGReward[] buttons, bool canHint)
    {
        int index = random.Next(buttons.Length + (canHint ? 1 : 0));
        return index == buttons.Length ? NGReward.Hint : buttons[index];
    }

    // Reservoir sampling gives every tied leader (or every rival for task changes)
    // the same probability, independent of the order of the player list.
    public static byte? Target(Random random, byte caller, bool fewestTasks,
        IEnumerable<(byte id, int remaining, bool dead, bool disconnected)> players)
    {
        byte? selected = null;
        int minimum = int.MaxValue, count = 0;
        foreach (var p in players)
        {
            if (p.id == caller || p.dead || p.disconnected || p.remaining <= 0) continue;
            int priority = fewestTasks ? p.remaining : 0;
            if (priority > minimum) continue;
            if (priority < minimum) { minimum = priority; count = 0; }
            if (random.Next(++count) == 0) selected = p.id;
        }
        return selected;
    }

    // Hints have already taken effect. Only a shuffle can hide those letters.
    public static bool CanDiscard(NGReward kind) => kind != NGReward.Hint;

    public static bool ShouldReplace(NGReward held, NGReward incoming) =>
        CanDiscard(held) && held != incoming;

    public static bool CanUse(NGReward kind, bool inMeeting, bool discussingOrVoting) =>
        kind <= NGReward.OkWord && kind != NGReward.Hint && (!inMeeting || (discussingOrVoting && kind != NGReward.Meeting));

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
    private double okUntil;
    private bool resolved;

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

    // Both the microphone owner and the host may report the same speech job.
    // Advance its ID on activation so an older recognition cannot earn a win.
    private void RestartRecognition()
    {
        Request = Request == int.MaxValue ? 1 : Request + 1;
        Used = false;
        resolved = false;
    }

    public int OkSecondsLeft(double now) => (int)Math.Ceiling(Math.Max(0, okUntil - now));

    public void StartOkWord(double now, int seconds)
    {
        okUntil = now + seconds;
        RestartRecognition();
    }

    public NGWordHit ResolveHit(int request, double now)
    {
        if (resolved || Entry == null || request != Request) return NGWordHit.Ignore;
        resolved = Used = true;
        return now < okUntil ? NGWordHit.Win : NGWordHit.Eliminate;
    }

    public void Redeal(NGWordEntry word)
    {
        Entry = word;
        RestartRecognition();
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
    private readonly Dictionary<byte, int> required = new();
    public byte? Finisher { get; private set; }
    public void SetDummyTasks(byte id, int count) => required[id] = count;

    // The host can see a completion before the target's task count sync arrives.
    public int Total(byte id, int reported) => Math.Max(reported, required.GetValueOrDefault(id));
    public (int total, int completed) Personal(byte id, int reported, int done)
    {
        int total = Math.Max(0, Total(id, reported));
        return (total, Math.Clamp(done, 0, total));
    }
    public void AddTask(byte id, int reported) => required[id] = Total(id, reported) + 1;

    // Returns whether the completion grants a perk. Jammed completions still
    // count in the race and cannot be replayed after comms are repaired.
    public bool Complete(byte id, int done, int total, bool virtualTask, bool dead, bool disconnected, bool jammed = false)
    {
        total = Total(id, total);
        if (Finisher.HasValue || virtualTask || dead || disconnected || done <= 0 || done > total ||
            done <= completed.GetValueOrDefault(id)) return false;
        completed[id] = done;
        if (done == total) Finisher = id;
        return !jammed;
    }
}

internal sealed class NGTaskTimer
{
    public float Remaining { get; private set; }
    public bool Active => Remaining > 0f;
    public NGReward Kind { get; private set; }
    public void Start(NGReward kind, int seconds)
    {
        Kind = kind;
        Remaining = seconds;
    }
    public void Stop() => Remaining = 0f;
    public void Tick(float seconds, bool paused)
    {
        if (!paused) Remaining = Math.Max(0f, Remaining - seconds);
    }
}

internal struct NGWordSurvivors
{
    private int alive, eliminated, livingDummies;
    private bool otherDeath;
    private byte survivor;

    public void Count(byte id, bool dead, bool disconnected, bool ngDeath, bool dummy = false)
    {
        if (disconnected) return;
        if (!dead)
        {
            alive++;
            if (dummy) livingDummies++;
            survivor = id;
        }
        else if (ngDeath) eliminated++;
        else otherDeath = true;
    }

    // Several silent dummies left alone cannot finish tasks or say an NG word.
    public bool Draw => alive == 0 || (alive > 1 && alive == livingDummies && eliminated > 0);
    public byte? Winner => alive == 1 && eliminated > 0 && !otherDeath ? survivor : null;
}

// A meeting reservation and a running sabotage share one slot. Only a real
// countdown reaching zero can win. A repaired system releases its caller.
internal sealed class NGSabotageRound
{
    public NGReward? Kind { get; private set; }
    public byte Owner { get; private set; }
    public int Task { get; private set; }
    public bool Queued { get; private set; }

    public bool CanReserve(bool anyActive) => !anyActive && Kind == null;

    public bool Reserve(byte owner, NGReward kind, int task, bool queued)
    {
        if (Kind != null || task <= 0 || !NGWordModeRules.IsSabotage(kind)) return false;
        Owner = owner;
        Task = task;
        Kind = kind;
        Queued = queued;
        return true;
    }

    public void Release(byte owner, int task)
    {
        // A late repair notice must never unlock the next sabotage.
        if (owner != Owner || task != Task) return;
        Kind = null;
        Queued = false;
    }

    public void Started() => Queued = false;

    public byte? Observe(bool active, float countdown)
    {
        if (Kind == null || Queued) return null;
        bool timeout = Kind is NGReward.Reactor or NGReward.Oxygen && countdown <= 0f;
        if (!timeout && active) return null;
        Kind = null;
        return timeout ? Owner : null;
    }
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
        if (kind > NGReward.OkWord || task <= latest.GetValueOrDefault(id)) return false;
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
