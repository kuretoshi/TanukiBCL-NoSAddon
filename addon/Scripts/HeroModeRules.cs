using System;
using System.Collections.Generic;
using System.Linq;

namespace TanukiBCL.Roles;

internal static class HeroModeRules
{
    public const int VisibleTasks = 5;

    // Prefer a fresh type, including over the task just finished. Maps with
    // exactly five types can only refill the vacated type without duplicates.
    public static int NextShort(Random random, int[] types, HashSet<int> active, int finished)
    {
        int choice = -1, count = 0, fallback = -1;
        for (int i = 0; i < types.Length; i++)
        {
            if (active.Contains(types[i])) continue;
            if (types[i] == finished) { fallback = i; continue; }
            if (random.Next(++count) == 0) choice = i;
        }
        return choice >= 0 ? choice : fallback;
    }

    public static byte? Nearby(Random random, HeroKind? team, float range, bool nearest,
        IEnumerable<(byte id, HeroKind? team, float distance, bool unavailable)> players)
    {
        byte? selected = null;
        int count = 0;
        foreach (var p in players)
        {
            if (p.unavailable || !Opponents(team, p.team) || !(p.distance <= range)) continue;
            if (nearest && p.distance < range) { range = p.distance; count = 0; }
            if (random.Next(++count) == 0) selected = p.id;
        }
        return selected;
    }

    // Only the host draws teams. Alternate sides after shuffling so the extra
    // player in an odd lobby has an equal chance of joining either side.
    public static IEnumerable<(byte playerId, HeroKind kind)> Assign(IEnumerable<byte> players, Random random)
    {
        var ids = players.ToArray();
        for (int i = ids.Length - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            (ids[i], ids[j]) = (ids[j], ids[i]);
        }
        int first = random.Next(2);
        for (int i = 0; i < ids.Length; i++)
            yield return (ids[i], i % 2 == first ? HeroKind.Super : HeroKind.Evil);
    }

    public static bool Opponents(HeroKind? a, HeroKind? b) => a.HasValue && b.HasValue && a != b;

    public static bool MappedEnemy(HeroKind? viewer, HeroKind? target, bool dead, bool disconnected) =>
        !dead && !disconnected && Opponents(viewer, target);
}

internal enum HeroPerk : byte { SpeedUp, Shield, Warp, SpeedDown, KillStop, Sonar, Laser, Mapping }

internal sealed class HeroPerkSlot
{
    public HeroPerk? Held { get; private set; }
    public int Token { get; private set; }
    public int Progress { get; private set; }
    private int completed;

    public bool Complete(int done, int interval, bool overwrite)
    {
        if (done <= completed) return false;
        completed = done;
        if (Held.HasValue && !overwrite) return false;
        if (++Progress < interval) return false;
        Progress = 0;
        return true;
    }

    public HeroPerk Draw(Random random, bool sonarActive, bool laserActive, bool boosted, bool canWarp, bool mappingActive)
    {
        HeroPerk choice = default;
        int count = 0;
        for (var p = HeroPerk.SpeedUp; p <= HeroPerk.Mapping; ++p)
        {
            if (p == Held || (p == HeroPerk.Sonar && sonarActive) || (p == HeroPerk.Laser && laserActive) ||
                (p == HeroPerk.SpeedUp && boosted) || (p == HeroPerk.Warp && !canWarp) ||
                (p == HeroPerk.Mapping && mappingActive)) continue;
            if (random.Next(++count) == 0) choice = p;
        }
        return choice;
    }

    public bool Grant(HeroPerk perk, int token, bool overwrite)
    {
        if (token <= Token || perk > HeroPerk.Mapping || Held == perk || (Held.HasValue && !overwrite)) return false;
        Held = perk;
        Token = token;
        Progress = 0;
        return true;
    }

    public bool Spend(HeroPerk perk, int token)
    {
        if (Held != perk || Token != token) return false;
        Held = null;
        return true;
    }
}

// The host timestamps both inputs on the same clock. Only reciprocal attacks
// cancel each other. Expire older attacks before admitting the next input.
internal sealed class HeroAttacks
{
    internal const double ClashSeconds = .15;
    private readonly List<(byte attacker, byte target, double deadline)> pending = new();
    private readonly Dictionary<byte, int> latest = new();
    private readonly Dictionary<(byte attacker, byte target), double> blockedUntil = new();

    public bool TryClash(byte attacker, byte target, int sequence, double now)
    {
        if (attacker == target || sequence <= latest.GetValueOrDefault(attacker)) return false;
        latest[attacker] = sequence;
        if (blockedUntil.TryGetValue((attacker, target), out double until) && now <= until) return false;
        double deadline = now + ClashSeconds;
        blockedUntil[(attacker, target)] = deadline;
        for (int i = 0; i < pending.Count; i++)
        {
            var other = pending[i];
            if (other.attacker != target || other.target != attacker || now > other.deadline) continue;
            pending.RemoveAt(i);
            // A rapid repeat with kill cooldown zero cannot pierce the same clash.
            blockedUntil[(target, attacker)] = deadline;
            return true;
        }
        pending.Add((attacker, target, deadline));
        return false;
    }

    public bool TakeExpired(double now, out (byte attacker, byte target) strike)
    {
        strike = default;
        if (pending.Count == 0 || now <= pending[0].deadline) return false;
        strike = (pending[0].attacker, pending[0].target);
        pending.RemoveAt(0);
        return true;
    }

    public void Clear() { pending.Clear(); latest.Clear(); blockedUntil.Clear(); }
}

internal enum HeroModeResult { Playing, SuperWin, EvilWin, Draw }

internal struct HeroSurvivors
{
    private int super, evil;

    public void Count(HeroKind? kind, bool dead, bool disconnected)
    {
        if (dead || disconnected) return;
        if (kind == HeroKind.Super) super++;
        if (kind == HeroKind.Evil) evil++;
    }

    public (int allies, int enemies) RemainingFor(HeroKind viewer) =>
        viewer == HeroKind.Super ? (super, evil) : (evil, super);

    public HeroModeResult Result => (super > 0, evil > 0) switch
    {
        (true, true) => HeroModeResult.Playing,
        (true, false) => HeroModeResult.SuperWin,
        (false, true) => HeroModeResult.EvilWin,
        _ => HeroModeResult.Draw
    };
}
