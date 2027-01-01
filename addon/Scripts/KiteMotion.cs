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

    // A passenger and a witness use the same slot, including rows above the first five.
    internal (float X, float Y) Position(int index, float phase, float height = KiteRound.DefaultHeight)
    {
        int row = index / 5, column = index % 5;
        // Spread the last two columns to the left instead of shrinking the riders.
        int side = column < 3 ? column : 2 - column;
        return (side * 1.08f + .04f * MathF.Sin(phase) + Lag.X,
            4.1f + (height - KiteRound.DefaultHeight) * .65f + row * 1.45f +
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
