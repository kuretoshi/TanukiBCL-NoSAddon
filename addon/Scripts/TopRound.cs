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
    private double deadline;
    private Vector2 direction;
    private uint touching, killed;
    private int phrase;
    internal long Expires { get; private set; }

    internal TopRound(byte maker) => Maker = maker;
    internal bool Owns(byte id) => Top != None && Top == id;
    internal bool Accepts(int revision) => !Meeting && revision == Revision;
    internal bool CanMake(byte id) => !Meeting && State == TopState.Empty && id != Maker && id != None;
    internal bool Locked => !Meeting && State is TopState.Carried or TopState.Stopped;
    internal bool CanPickUp(byte id) => !Meeting && State == TopState.Stopped && Owns(id);

    internal bool Attach(byte id)
    {
        if (!CanMake(id)) return false;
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

    internal bool Launch(int revision, double now, float duration, bool left = false)
    {
        if (!Accepts(revision) || State != TopState.Carried || duration <= 0) return false;
        Started = now;
        direction = left ? -Vector2.UnitX : Vector2.UnitX;
        Expires = 0;
        deadline = now + duration;
        State = TopState.Spinning;
        touching = killed = 0;
        Revision++;
        return true;
    }

    internal double Remaining(double now) => State == TopState.Spinning ? Math.Max(0, deadline - now) : 0;

    // The maker decides the initial impulse. Releasing the stick keeps the
    // current heading, including when a player is steering with a keyboard.
    internal Vector2 Steer(double now, float x, float y)
    {
        if (Remaining(now) <= 0) return Vector2.Zero;
        var input = new Vector2(x, y);
        if (now - Started >= .22 && input.LengthSquared() > .04f)
            direction = Vector2.Normalize(input);
        return direction;
    }

    // A guarded attempt can be retried after separating. An actual kill consumes
    // this target for the whole spin, even if they are revived immediately.
    internal bool Contact(byte id, bool overlaps, double now)
    {
        if (id >= 32 || id == Maker || Owns(id) || Remaining(now) <= 0) return false;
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

    internal void Detach(byte id)
    {
        if (!Owns(id)) return;
        Top = None;
        Expires = 0;
        State = TopState.Empty;
        Revision++;
    }

    internal bool Wins(uint survivors)
    {
        uint maker = 1u << Maker;
        uint pair = Top == None ? maker : maker | (1u << Top);
        return (survivors & maker) != 0 && (survivors & ~pair) == 0;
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
