using System;
using System.Numerics;

namespace TanukiBCL.Roles;

// Visual motion relative to the hand. The passenger's actual player stays on the ground.
internal sealed class KiteMotion
{
    // At the normal walking speed (2.5 units/s), steady lag is 2.5 / 4.2 ≈ one crew width.
    private const float Rate = 4.2f;
    private Vector2 previous, velocity;
    private double? lastTime;
    internal Vector2 Lag { get; private set; }
    internal float Bend => .65f * Lag.X - .09f * velocity.X;
    internal float Tilt => -14f * Lag.X + 1.5f * velocity.X;

    // The holder's sail was off screen. Fan out only that hand's released kites
    // in camera-relative units, so zoom cannot hide the start of the flight.
    internal static (float X, float Y, float Size) ReleaseSlot(int index, int count, float aspect)
    {
        int columns = Math.Min(count, 6);
        int row = index / columns;
        int width = Math.Min(columns, count - row * columns);
        int rows = (count + columns - 1) / columns;
        float spacing = Math.Min(.46f, 1.8f * aspect / columns);
        float size = Math.Min(1f, Math.Min(spacing * 2.25f, 2f / rows));
        return ((index % columns - (width - 1) * .5f) * spacing, .69f - row * .39f * size, size);
    }

    internal static (float Rise, float Scale) Departure(float t)
    {
        float flight = Math.Max(0, t - .12f);
        return (.85f * flight + 6f * flight * flight, MathF.Exp(-1.55f * flight));
    }

    // A passenger and a witness use the same slot, including rows above the first five.
    internal (float X, float Y) Position(int index, float phase, float height = KiteRound.DefaultHeight)
    {
        int row = index / 5, column = index % 5;
        // Spread the last two columns to the left instead of shrinking the riders.
        int side = column < 3 ? column : 2 - column;
        // Keep each manual level at its original altitude when the starting level changes.
        return (side * 1.08f + .04f * MathF.Sin(phase) + Lag.X,
            2.15f + (height - KiteRound.MinHeight) * .65f + row * 1.45f +
            .045f * MathF.Cos(phase) - Math.Abs(side) * .025f + Lag.Y);
    }

    // Returns true on a discontinuity so a lift in progress cannot cross the map.
    internal bool Advance(float x, float y, double time, bool interrupted = false)
    {
        var hand = new Vector2(x, y);
        var delta = hand - previous;
        float dt = (float)(time - (lastTime ?? time));
        bool jump = interrupted || dt < 0f || dt > .35f || delta.LengthSquared() > 1.25f * 1.25f;
        if (lastTime == null || jump)
        {
            bool reset = lastTime != null || interrupted;
            Lag = velocity = Vector2.Zero;
            previous = hand;
            lastTime = interrupted ? null : time;
            return reset;
        }
        // A repeated sample (e.g. while paused) must not advance the spring.
        if (dt == 0f) return false;
        lastTime = time;
        previous = hand;

        // Exact damped spring response to a hand moving linearly over this sample.
        // Equal decay and oscillation rates give a small rebound without frame-rate tuning.
        float angle = Rate * dt;
        float decay = MathF.Exp(-angle);
        float cos = decay * MathF.Cos(angle), sin = decay * MathF.Sin(angle);
        var drive = delta / angle;
        var a = Lag + drive;
        var b = Lag + velocity / Rate;
        Lag = Limit(a * cos + b * sin - drive, .85f);
        velocity = Limit(Rate * (drive + (b - a) * cos - (a + b) * sin), 4f);
        return false;
    }

    private static Vector2 Limit(Vector2 value, float max) =>
        value.LengthSquared() > max * max ? Vector2.Normalize(value) * max : value;
}
