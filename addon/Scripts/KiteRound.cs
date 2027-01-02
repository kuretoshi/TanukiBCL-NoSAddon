using System;
using System.Collections.Generic;

namespace TanukiBCL.Roles;

// A single ledger per game prevents two flyers from taking the same player.
public sealed class KiteRound
{
    private sealed class Strings
    {
        public readonly List<byte> Targets = new();
        public double? Since;
    }

    private sealed class Rider(byte owner)
    {
        public readonly byte Owner = owner;
        public byte Carrier = owner;
        public int Height = DefaultHeight;
    }

    public const int MinHeight = 1, DefaultHeight = 3, MaxHeight = 7;
    private readonly Dictionary<byte, Strings> groups = new();
    private readonly Dictionary<byte, Rider> riders = new();
    private readonly HashSet<byte> cutRiders = new();
    private readonly Dictionary<byte, int> lastRequest = new();
    public int Required { get; private set; }
    public int Phase { get; private set; }
    public bool InMeeting { get; private set; }
    public bool Finished { get; private set; }
    public IEnumerable<byte> Airborne => riders.Keys;
    public bool Held(byte player) => riders.ContainsKey(player);
    public byte CarrierOf(byte target) => riders[target].Carrier;
    public int InHand(byte owner)
    {
        if (!groups.TryGetValue(owner, out var g)) return 0;
        int count = 0;
        foreach (byte id in g.Targets)
            if (riders[id].Carrier == owner) count++;
        return count;
    }
    public bool CanRecall(byte owner) => Count(owner) > InHand(owner);
    public int Height(byte target) => riders.TryGetValue(target, out var rider) ? rider.Height : DefaultHeight;
    public bool Owns(byte owner, byte target) => riders.TryGetValue(target, out var rider) && rider.Owner == owner;
    public bool CanAdjust(byte owner, byte target, int step) =>
        !InMeeting && !Finished && riders.TryGetValue(target, out var rider) && rider.Owner == owner &&
        (step == 1 && rider.Height < MaxHeight || step == -1 && rider.Height > MinHeight);

    public bool Adjust(byte owner, byte target, int step)
    {
        if (!CanAdjust(owner, target, step)) return false;
        riders[target].Height += step;
        return true;
    }

    // Only the anchor changes. Captures, height controls and the win clock belong to the flyer.
    public bool Pass(byte owner, byte target)
    {
        if (!groups.TryGetValue(owner, out var g) || !CanTie(owner, target)) return false;
        bool passed = false;
        foreach (byte id in g.Targets)
        {
            var rider = riders[id];
            if (rider.Carrier != owner) continue;
            rider.Carrier = target;
            passed = true;
        }
        return passed;
    }

    public bool CanRecallFrom(byte owner, byte carrier)
    {
        if (InMeeting || Finished || owner == carrier || Held(owner) || !groups.TryGetValue(owner, out var g))
            return false;
        foreach (byte id in g.Targets)
            if (riders[id].Carrier == carrier) return true;
        return false;
    }

    public bool Recall(byte owner, byte carrier)
    {
        if (!CanRecallFrom(owner, carrier)) return false;
        foreach (byte id in groups[owner].Targets)
            if (riders[id].Carrier == carrier) riders[id].Carrier = owner;
        return true;
    }

    public void CarrierLost(byte player)
    {
        foreach (var rider in riders.Values)
            if (rider.Carrier == player) rider.Carrier = rider.Owner;
    }

    // Re-evaluate both ends of each string. A witness can be captured or freed mid-flight.
    public (bool String, bool Kite) VisibleParts(byte viewer, byte target, bool handInSight, bool kiteInSight)
    {
        if (!riders.TryGetValue(target, out var rider)) return (false, false);
        if (viewer == rider.Carrier) return (true, false);
        if (viewer == target) return (true, true);
        return Held(viewer) ? (false, false) : (handInSight, kiteInSight);
    }
    public int Count(byte owner) => groups.TryGetValue(owner, out var g) ? g.Targets.Count : 0;
    public IReadOnlyList<byte> Targets(byte owner) =>
        groups.TryGetValue(owner, out var g) ? g.Targets : Array.Empty<byte>();

    public void Start(int players, bool automatic, int fixedCount)
    {
        if (Required != 0) return;
        // Dividing by five has no half-integer ties. Adding two rounds to nearest.
        Required = automatic ? Math.Max(2, (players - 1 + 2) / 5) : Math.Max(1, fixedCount);
    }

    public bool Accept(byte owner, int phase, int sequence)
    {
        if (Required == 0 || Finished || InMeeting || phase != Phase || Held(owner) ||
            sequence <= lastRequest.GetValueOrDefault(owner)) return false;
        lastRequest[owner] = sequence;
        return true;
    }

    public bool CanTie(byte owner, byte target)
    {
        if (Required == 0 || Finished || InMeeting || owner == target || Held(owner) || Held(target) ||
            Count(target) != 0) return false;
        foreach (var rider in riders.Values)
            if (rider.Carrier == target) return false;
        return true;
    }

    public bool Tie(byte owner, byte target, double now)
    {
        if (!CanTie(owner, target)) return false;
        if (!groups.TryGetValue(owner, out var g)) groups[owner] = g = new Strings();
        cutRiders.Remove(target);
        riders.Add(target, new Rider(owner));
        g.Targets.Add(target);
        if (g.Targets.Count == Required) g.Since = now;
        return true;
    }

    public double Remaining(byte owner, double now, double seconds) =>
        groups.TryGetValue(owner, out var g) && g.Since is double since
            ? Math.Max(0, seconds - (now - since)) : seconds;

    public bool TryWin(byte owner, double now, double seconds)
    {
        if (Finished || InMeeting || Required == 0 || Count(owner) < Required ||
            Remaining(owner, now, seconds) > 0) return false;
        return Finished = true;
    }

    public bool Remove(byte target)
    {
        if (!riders.Remove(target, out var rider)) return false;
        var g = groups[rider.Owner];
        g.Targets.Remove(target);
        if (g.Targets.Count < Required) g.Since = null;
        if (g.Targets.Count == 0) groups.Remove(rider.Owner);
        return true;
    }

    // Meeting deaths share the same death tag. Only a manual cut queues an overlay.
    internal byte[] Cut(byte owner)
    {
        if (InMeeting || Finished) return Array.Empty<byte>();
        var targets = Detach(owner);
        cutRiders.UnionWith(targets);
        return targets;
    }

    internal bool ConsumeCut(byte target) => cutRiders.Remove(target);

    // Detach before issuing any kills. Death callbacks can run synchronously.
    public byte[] Detach(byte owner)
    {
        if (!groups.Remove(owner, out var g)) return Array.Empty<byte>();
        foreach (var target in g.Targets) riders.Remove(target);
        return g.Targets.ToArray();
    }

    public byte[] BeginMeeting()
    {
        if (InMeeting) return Array.Empty<byte>();
        InMeeting = true;
        cutRiders.Clear();
        Phase++;
        var owners = new byte[groups.Count];
        groups.Keys.CopyTo(owners, 0);
        return owners;
    }

    public void Resume() => InMeeting = false;
}
