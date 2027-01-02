using System;
using System.Numerics;

namespace TanukiBCL.Roles;

internal enum TopState { Empty, Carried, Spinning, Stopped }

// Work in units of half the screen height so camera zoom and screen shape
// cannot leave a victim stuck near the edge of the screen.
internal static class TopFlightPath
{
    internal static Vector2 Exit(Vector2 start, Vector2 direction, float aspect, float margin)
    {
        static float Edge(float from, float delta, float limit) => delta == 0 ? float.PositiveInfinity :
            ((delta > 0 ? limit : -limit) - from) / delta;
        if (direction.LengthSquared() < .000001f) direction = Vector2.UnitX;
        float distance = MathF.Min(Edge(start.X, direction.X, aspect + margin), Edge(start.Y, direction.Y, 1 + margin));
        return start + direction * distance;
    }
}

// One slot per maker. A command belongs to exactly one incarnation of the slot.
internal sealed class TopRound
{
    internal const byte None = byte.MaxValue;
    internal readonly byte Maker;
    internal byte Top { get; private set; } = None;
    internal TopState State { get; private set; }
    internal int Revision { get; private set; }
    internal bool Meeting { get; private set; }
    internal float X { get; private set; }
    internal float Y { get; private set; }
    internal double Started { get; private set; }
    internal bool ReturnAfterSpin { get; private set; }
    private double deadline, makeReady;
    private Vector2 direction;
    private const double ReboundTime = .2;
    private double bouncedAt, contactAt;
    private Vector2 rebound, wallNormal;
    private bool wallRang;
    private double nextRing;
    private int sentRing, heardRing;
    private uint touching, killed;
    private int phrase;
    internal long Expires { get; private set; }

    internal TopRound(byte maker) => Maker = maker;
    internal bool Owns(byte id) => Top != None && Top == id;
    internal bool Accepts(int revision) => !Meeting && revision == Revision;
    internal void ResetMake(double now, float cooldown) => makeReady = now + cooldown;
    internal double MakeRemaining(double now) => State == TopState.Empty ? Math.Max(0, makeReady - now) : 0;
    private bool CanAttach(byte id) => !Meeting && State == TopState.Empty && id != Maker && id != None;
    internal bool CanMake(byte id, double now) => CanAttach(id) && MakeRemaining(now) == 0;
    internal bool Locked => !Meeting && State is TopState.Carried or TopState.Stopped;
    internal bool CanPickUp(byte id) => !Meeting && State == TopState.Stopped && Owns(id);

    internal bool Attach(byte id)
    {
        // The host already checked its clock. Peers may receive SetRole a tick early.
        if (!CanAttach(id)) return false;
        Top = id;
        Carry();
        return true;
    }

    private void Carry()
    {
        State = TopState.Carried;
        Revision++;
    }

    internal int Listening(long now) => !Meeting && State == TopState.Carried && now < Expires ? phrase : 0;
    internal bool Arm(int revision, int request, long now)
    {
        if (!Accepts(revision) || State != TopState.Carried || request <= phrase) return false;
        phrase = request;
        Expires = now + 5000;
        return true;
    }

    internal bool Heard(int request, long now) => request != 0 && Listening(now) == request;

    internal bool CanFire(int revision, int request, long now) => Accepts(revision) &&
        State == TopState.Carried && Listening(now) == request;

    internal bool PickUp(int revision, byte id)
    {
        if (!Accepts(revision) || !CanPickUp(id)) return false;
        Carry();
        return true;
    }

    internal bool Launch(int revision, double now, float duration, float angle = 0)
    {
        if (!Accepts(revision) || State != TopState.Carried || duration <= 0 || !float.IsFinite(angle)) return false;
        Started = now;
        direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        bouncedAt = contactAt = double.NegativeInfinity;
        nextRing = now;
        sentRing = heardRing = 0;
        wallRang = false;
        Expires = 0;
        deadline = now + duration;
        State = TopState.Spinning;
        // Both players start at the same position. A genuine separation arms the maker hit.
        touching = 1u << Maker;
        killed = 0;
        Revision++;
        return true;
    }

    internal double Remaining(double now) => State == TopState.Spinning ? Math.Max(0, deadline - now) : 0;

    internal bool MakerKilledBy(byte killer, bool flung)
    {
        if (!flung || !Owns(killer) || Meeting || State != TopState.Spinning) return false;
        ReturnAfterSpin = true;
        return true;
    }

    internal bool ReturnDue(double now) => ReturnAfterSpin && (Meeting || Remaining(now) <= 0);

    // Sample once per physics tick, even if a corner produced two reflections.
    internal int WallCue(double now, bool touchingWall)
    {
        if (!touchingWall) wallRang = false;
        if (!touchingWall || wallRang || bouncedAt != now || Remaining(now) <= 0 || now < nextRing) return 0;
        wallRang = true;
        nextRing = now + .12;
        return ++sentRing;
    }

    internal bool HearWall(int revision, int sequence, double now)
    {
        if (!Accepts(revision) || sequence <= heardRing || Remaining(now) <= 0) return false;
        heardRing = sequence;
        return true;
    }

    // Resolve the incoming heading before applying this tick's stick input.
    internal void Bounce(double now, float nx, float ny)
    {
        var normal = new Vector2(nx, ny);
        if (Remaining(now) <= 0 || normal.LengthSquared() < .0001f) return;
        normal = Vector2.Normalize(normal);
        // Either wall can be reported first, including one we were moving away from.
        var previous = contactAt == now ? wallNormal : Vector2.Zero;
        contactAt = now;
        wallNormal = normal;
        if (Vector2.Dot(direction, normal) >= -.0001f) return;

        var exit = Vector2.Reflect(direction, normal);
        // A tight corner can send us back into the first wall. Leave along its bisector.
        if (Vector2.Dot(exit, previous) < -.0001f)
        {
            exit = normal + previous;
            if (exit.LengthSquared() < .0001f) return;
        }
        direction = rebound = Vector2.Normalize(exit);
        bouncedAt = now;
    }

    // The maker decides the initial impulse. Releasing the stick keeps the
    // current heading, including when a player is steering with a keyboard.
    internal Vector2 Steer(double now, float x, float y)
    {
        if (Remaining(now) <= 0) return Vector2.Zero;
        var input = new Vector2(x, y);
        if (input.LengthSquared() <= .04f || (bouncedAt < Started && now - Started < .22)) return direction;
        var target = Vector2.Normalize(input);
        if (now >= bouncedAt + ReboundTime) return direction = target;

        // Blend from the impact heading, not the previous tick. Opposite vectors
        // would cancel halfway through a head-on bounce with the key held down.
        float control = (float)((now - bouncedAt) / ReboundTime);
        direction = Vector2.Dot(rebound, target) < -.9999f ? rebound :
            Vector2.Normalize(Vector2.Lerp(rebound, target, control));
        return direction;
    }

    // A guarded attempt can be retried after separating. An actual kill consumes
    // this target for the whole spin, even if they are revived immediately.
    internal bool Contact(byte id, bool overlaps, double now)
    {
        if (id >= 32 || Owns(id) || Remaining(now) <= 0) return false;
        uint bit = 1u << id;
        if (!overlaps) { touching &= ~bit; return false; }
        if (((touching | killed) & bit) != 0) return false;
        touching |= bit;
        return true;
    }

    internal void ConfirmKill(int revision, byte id)
    {
        if (revision == Revision && id < 32) killed |= 1u << id;
    }

    internal bool Stop(int revision, float x, float y)
    {
        // The meeting event and the host's final position can arrive in either order.
        if (State == TopState.Spinning && revision == Revision)
        {
            State = TopState.Stopped;
            Revision++;
        }
        else if (!Meeting || State != TopState.Stopped || revision != Revision - 1) return false;
        X = x;
        Y = y;
        return true;
    }

    internal void Pause(float x, float y)
    {
        if (Meeting) return;
        Expires = 0;
        if (State == TopState.Spinning) Stop(Revision, x, y);
        Meeting = true;
    }

    internal void Resume()
    {
        if (!Meeting) return;
        Meeting = false;
        Revision++;
    }

    internal void Detach(byte id, double now, float cooldown)
    {
        if (!Owns(id)) return;
        Top = None;
        ReturnAfterSpin = false;
        ResetMake(now, cooldown);
        Expires = 0;
        State = TopState.Empty;
        Revision++;
    }

    internal bool Wins(uint survivors)
    {
        uint maker = 1u << Maker;
        uint pair = Top == None ? maker : maker | (1u << Top);
        return !ReturnAfterSpin && (survivors & maker) != 0 && (survivors & ~pair) == 0;
    }

    // SetRole serializes these arguments to all peers, including a possible next host.
    internal static int[] Pack(byte maker, int role, int[]? arguments)
    {
        int[] result = new int[2 + (arguments?.Length ?? 0)];
        result[0] = maker;
        result[1] = role;
        arguments?.CopyTo(result, 2);
        return result;
    }
}
