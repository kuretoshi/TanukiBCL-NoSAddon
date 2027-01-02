using System;

namespace TanukiBCL.Roles;

// Local coordinates span six units vertically, just like the NoS wide camera.
// Evaluate absolute time so a slow frame cannot accumulate a physics error.
internal abstract class KillMotion
{
    internal enum Attack { Super, Evil, Laser, NGWord, Top, Kite }
    // The first nine entries are the cells of KillEffects.png, in reading order.
    internal enum Part { Fist, Claw, Burst, Glow, Ring, Streak, Star, Beam, Megaphone, Bubble, Glove, Sweat, Puff, Killer, Victim, Top, Kite, Cord }
    internal const float Hitch = .27f, Landing = 1.34f;
    internal const float TopContact = 11f / 24f;
    internal const float KiteCut = .46f;
    internal const float Duration = 2f;
    internal const float Contact = 7f / 24f, Launch = 8f / 24f, Recovery = 11f / 24f, Fire = .49f;
    private const int White = 0xffffff, Cyan = 0x48faff, Blue = 0x187bff;
    private const float TargetX = 1.38f;

    // Draw in back-to-front order. Actor dimensions are relative to their idle pose.
    protected abstract void Draw(Part part, float x, float y, float width, float height,
        float angle = 0, int rgb = White, float alpha = 1);

    private static float Ramp(float time, float start, float end) => Math.Clamp((time - start) / (end - start), 0f, 1f);
    private static float Ease(float t) => t * t * (3f - 2f * t);
    private static float Out(float t) => 1 - (1 - t) * (1 - t);

    internal static float FinishTime(float now, float end) =>
        MathF.Max(.46f, end) + (now - end) * 2.6f;

    internal void Render(Attack attack, float t, bool fromRight = false)
    {
        if (t < 0 || t >= Duration) return;
        if (attack == Attack.NGWord) Stumble(t);
        else if (attack == Attack.Laser) Laser(t);
        else if (attack == Attack.Top) SpinThrough(t, fromRight ? -1 : 1);
        else if (attack == Attack.Kite) FlyKite(t);
        else Punch(t, attack == Attack.Evil);
    }

    private void FlyKite(float t)
    {
        const int gold = 0xffd57c;
        float p = Ramp(t, KiteCut, 1.51f);
        if (p >= 1) return;
        float size = 1 - .79f * p;
        float x = .16f * MathF.Sin(7 * (t - KiteCut)) + .28f * p;
        float y = -.10f - .15f * Ease(Ramp(t, .20f, KiteCut)) + 1.05f * p + 3.8f * p * p;
        float angle = 9 * MathF.Sin(8 * (t - KiteCut)) - 12 * p;
        float c = MathF.Cos(angle * MathF.PI / 180) * size;
        float s = MathF.Sin(angle * MathF.PI / 180) * size;

        void Cord(float ax, float ay, float bx, float by, float thickness)
        {
            float dx = bx - ax, dy = by - ay;
            float length = MathF.Sqrt(dx * dx + dy * dy);
            float degrees = MathF.Atan2(dy, dx) * 180 / MathF.PI;
            Draw(Part.Cord, (ax + bx) / 2, (ay + by) / 2, length, thickness * 1.65f, degrees, 0x30182b);
            Draw(Part.Cord, (ax + bx) / 2, (ay + by) / 2, length, thickness, degrees, gold);
        }

        // The upper end travels with the frame. The loose lower end recoils downwards.
        float snap = Out(Ramp(t, KiteCut, KiteCut + .25f));
        if (t < KiteCut) Cord(x + s, y - c, 0, -2.07f, .045f);
        else Cord(x + s, y - c, x + .23f * snap * size, y - (1.82f - .4f * snap) * size, .045f * size);
        if (snap < 1) Cord(0, -2.07f - 1.25f * snap, -.18f, -3.5f, .045f);
        if (t >= KiteCut && snap < 1)
        {
            Draw(Part.Burst, 0, -2.07f, .95f, .95f, 14, gold, 1 - snap);
            Draw(Part.Star, 0, -2.07f, .56f, .56f, 0, White, 1 - snap);
        }
        for (int i = 0; i < 8; i++)
        {
            float wind = Ramp(p, .035f * i, .64f + .035f * i);
            if (wind <= 0 || wind >= 1) continue;
            float side = (i % 2 == 0 ? -1 : 1) * (1.16f + .42f * (i / 2));
            Draw(Part.Streak, side, 3.1f - 6.2f * wind, .4f + 1.6f * wind, .052f, 90, White,
                .8f * MathF.Sin(MathF.PI * wind));
        }

        Draw(Part.Kite, x, y, 3.45f * size, 3.45f * size, angle);
        Draw(Part.Victim, x - .16f * s, y + .16f * c, .94f * size, .94f * size, angle);
        // Cross both bindings below the visor using the same rotating frame as the rider.
        for (int side = -1; side <= 1; side += 2)
        {
            float left = -.20f + side * .26f, right = -.20f - side * .26f;
            Cord(x - .88f * c - left * s, y - .88f * s + left * c,
                x + .88f * c - right * s, y + .88f * s + right * c, .066f * size);
        }
    }

    private void SpinThrough(float t, float side)
    {
        const int gold = 0xffc238;
        const float contactX = .10f, y = -.35f;
        float hit = t - TopContact;
        float enter = Ramp(t, .015f, TopContact);
        float release = Ramp(hit, .0625f, .69f);
        float squash = hit < 0 ? 0 : 1 - Ramp(hit, .0625f, .14f);
        float exit = Ramp(t, 1f, 1.68f);
        // The rim meets the victim at contactX. Hold the two poses together
        // briefly, then let the victim fly ahead of the spinning top.
        float x = -.83f - 8.5f * (1 - enter) * (1 - .42f * enter)
            + 1.35f * Out(Ramp(hit, .0625f, .5f)) + 9f * exit * exit;
        float size = 1.48f + .18f * enter + .10f * squash;
        float speed = 1 - Ramp(hit, 0, .18f) + exit;
        if (speed > 0)
        {
            for (int i = -1; i <= 1; i++)
                Draw(Part.Streak, side * (x - 1.3f), y + .16f * i, (i == 0 ? 2.3f : 1.6f) * speed,
                    .075f, 0, i == 0 ? White : gold, .88f * speed);
        }
        if (release < 1)
        {
            float travel = 10.6f * release * (1.23f - .23f * release);
            float lift = .94f * MathF.Sin(MathF.PI * release) + .9f * release;
            float scale = 1 - .29f * release;
            Draw(Part.Victim, side * (.63f + travel), y + lift,
                scale * (1 - .20f * squash), scale * (1 + .12f * squash), -side * (10 * squash + 560 * release));
        }
        Draw(Part.Top, side * x, y + .12f * exit, size, size, side * (-7 + 5 * MathF.Sin(30 * t) - 9 * squash));

        if (hit < 0 || hit >= .53f) return;
        float flash = 1 - Ramp(hit, .025f, .15f);
        if (flash > 0)
        {
            float radius = 2.15f - .85f * flash;
            Draw(Part.Burst, side * contactX, y, radius, radius, side * 14, gold, flash);
            Draw(Part.Burst, side * contactX, y, .68f * radius, .68f * radius, -side * 8, White, flash);
        }
        for (int i = 0; i < 14; i++)
        {
            float p = Ramp(hit, 0, .29f + .08f * (i % 4));
            if (p >= 1) continue;
            float a = (i - 6.5f) * .43f;
            float d = .16f + Out(p) * (1.1f + .49f * (i % 3));
            float dx = contactX + d * MathF.Cos(a) + .74f * p;
            float dy = y + d * MathF.Sin(a) - .35f * p * p;
            bool star = i % 3 == 0;
            Draw(star ? Part.Star : Part.Streak, side * dx, dy, (star ? .33f : .62f) * (1 - p),
                star ? .38f * (1 - p) : .08f, side * a * 57.296f, i % 2 == 0 ? gold : White, 1 - p);
        }
    }

    private void Stumble(float t)
    {
        // Two interrupted attempts to speak. The hand comes up under the visor
        // on the first catch, then slips away as the knees give out.
        float Catch(float start) => MathF.Sin(MathF.PI * Ramp(t, start, start + .155f));
        float catchBreath = Catch(Hitch) + .82f * Catch(Hitch + .245f);
        float tremor = Ease(Ramp(t, .27f, .40f)) * (1 - Ease(Ramp(t, .78f, 1.02f)));
        float wobble = MathF.Sin(72 * t) * tremor;
        float slump = Ease(Ramp(t, .64f, .97f)) * (1 - Ease(Ramp(t, .98f, 1.18f)));
        float fall = Ramp(t, .96f, Landing);
        float since = MathF.Max(0, t - Landing);
        float rebound = MathF.Sin(MathF.PI * Ramp(since, 0, .19f));
        float settle = 1 - Ramp(since, 0, .095f);
        float angle = -14 * slump + 10 * catchBreath + 2.1f * wobble + 90 * fall * fall - 8 * rebound;
        float radians = MathF.Max(0, angle) * (MathF.PI / 180);
        float h = 1 + .075f * catchBreath - .21f * slump;
        float w = 1 + .10f * slump - .05f * catchBreath - (t >= Landing ? .12f * settle : 0);
        // Roll backwards about the heel. The lower edge stays on the floor,
        // then the body bounces once and rests with the visor facing up.
        const float floor = -1.12f;
        float x = .18f + .025f * wobble - .43f * (1 - MathF.Cos(radians)) - .71f * h * MathF.Sin(radians)
            - .14f * Out(Ramp(since, 0, .24f));
        float y = floor + .72f * h * MathF.Cos(radians) + .48f * w * MathF.Sin(radians) + .085f * rebound;
        Draw(Part.Victim, x, y, w, h, angle);

        float speak = Out(Ramp(t, .035f, .20f)) * (1 - Ease(Ramp(t, .64f, .84f)));
        if (speak > 0)
        {
            float size = speak * (1 - .17f * catchBreath);
            Draw(Part.Bubble, 1.37f + .037f * wobble, .43f + .09f * catchBreath, 1.18f * size, .89f * size, 4 + wobble * 3);
        }
        float clutch = Out(Ramp(t, .23f, .36f)) * (1 - Ease(Ramp(t, .83f, 1.08f)));
        if (clutch > 0)
            Draw(Part.Glove, x + .83f + .10f * slump, y - .42f + .40f * clutch - .04f * catchBreath,
                .51f * clutch, .51f * clutch, 16 + 8 * wobble - 18 * slump);
        for (int i = 0; i < 2; i++)
        {
            float p = Ramp(t, Hitch + i * .245f, Hitch + i * .245f + .42f);
            if (p <= 0 || p >= 1) continue;
            float s = .24f * MathF.Sin(MathF.PI * p);
            Draw(Part.Sweat, x - .68f - .28f * p, y + .56f + .18f * p - .67f * p * p, s, s * 1.22f, -27);
        }
        if (t < Landing) return;
        for (int i = 0; i < 4; i++)
        {
            float p = Ramp(since, .035f * (i / 2), .35f + .045f * i);
            if (p <= 0 || p >= 1) continue;
            float side = i % 2 == 0 ? 1 : -1;
            float s = (.22f + .22f * Out(p)) * (i < 2 ? 1 : .66f);
            Draw(Part.Puff, x + side * (.60f + (.6f + i * .07f) * Out(p)),
                floor + .055f + (.18f + .035f * i) * Out(p), s, s, side * 16 * p, White, 1 - p * p);
        }
    }

    // PunchShootKill is authored at 24 fps. The strike lands on frame 8,
    // then the victim starts travelling on frame 9. Never play the gun phase.
    internal static float Flight(float t) => MathF.Max(0, t - Launch);
    internal static float ThrowX(float t) => Flight(t) * 15.8f;
    internal static float ThrowY(float t) => Flight(t) * (6.2f - 6.5f * Flight(t));
    internal static float Roll(float t) => -790f * Flight(t);

    private void Punch(float t, bool evil)
    {
        int light = evil ? 0xe38aff : 0xffdb50;
        float pull = Ease(Ramp(t, 2f / 24f, 5f / 24f));
        float strike = Out(Ramp(t, 6f / 24f, Contact));
        float recoil = Ease(Ramp(t, 9f / 24f, Recovery));
        float wind = pull * (1 - strike), jab = strike * (1 - recoil);
        float x = -1.61f - .17f * wind + .29f * jab;
        float y = -.57f + .14f * jab;
        // Full-body transformations follow the native poses. For ordinary
        // outfits only the final idle pose replaces the gun sequence.
        Draw(Part.Killer, x, y, 1, 1, 8 * wind - 14 * jab);
        float hand = .65f * Out(Ramp(t, .04f, .11f)) * (1 - recoil);
        if (hand > 0)
            Draw(evil ? Part.Claw : Part.Fist, x + .84f + .15f * jab, y + .09f + .17f * wind,
                hand, hand, wind * 21);
        float hit = t < Contact ? 0 : 1 - Ramp(t, Launch, Launch + .065f);
        if (Flight(t) < .66f)
            Draw(Part.Victim, -.55f + .48f * hit + ThrowX(t), -.60f + .16f * hit + ThrowY(t),
                1 - .14f * hit, 1 + .09f * hit, -13 * hit + Roll(t));

        // A two-frame flash marks the impact, followed by a short spray in
        // the direction of travel. The native hand stays visible on the windup.
        if (t < Contact || t >= .75f) return;
        float flash = 1 - Ramp(t, Contact, Contact + .105f);
        if (flash > 0)
        {
            float size = 1.34f - .55f * flash;
            Draw(Part.Burst, -.42f, -.38f, size, size, 12, light, flash);
            Draw(Part.Burst, -.42f, -.38f, .69f * size, .69f * size, 12, White, flash);
        }
        for (int i = 0; i < 10; i++)
        {
            float p = Ramp(t, Contact, .54f + (i % 4) * .07f);
            if (p >= 1) continue;
            float a = (i - 4.5f) * .49f;
            float d = .18f + Out(p) * (.8f + .36f * (i % 3));
            Draw(Part.Streak, -.42f + d * MathF.Cos(a) + p, -.38f + d * MathF.Sin(a) + .17f * p,
                (.31f + .18f * (i % 3)) * (1 - p), .068f, a * 57.296f, i % 2 == 0 ? light : White, 1 - p);
        }
    }

    private void Laser(float t)
    {
        float charge = Ease(Ramp(t, .04f, Fire));
        float fire = Ramp(t, Fire, Fire + .085f);
        float recoil = Out(fire) * (1 - Ease(Ramp(t, .58f, .89f)));
        float x = -2.29f - .21f * recoil;
        float muzzle = x + 2.08f;
        float power = 1 - Ease(Ramp(t, 1.30f, 1.64f));
        float energy = charge * power;
        float burn = Ease(Ramp(t, Fire + .05f, 1.20f));
        float shine = Ease(Ramp(t, Fire + .04f, .77f)) * (1 - Ease(Ramp(t, 1.05f, 1.55f)));
        float wave = (.97f + .035f * MathF.Sin(t * 42)) * power * Out(fire);
        Draw(Part.Killer, x, 0, 1, 1, recoil * 8, White, 1);
        Draw(Part.Megaphone, x + 1.51f, -.16f, 1.40f, 1.40f, 0, White, 1);
        if (burn < 1)
            Draw(Part.Victim, TargetX + burn * .36f, .02f + .035f * shine * MathF.Sin(68 * t),
                1 - .92f * burn, 1 + .11f * shine - .55f * burn, -12 * burn, White, 1 - burn);
        if (energy > 0)
        {
            Draw(Part.Glow, muzzle, .05f, 2.1f, 2.1f, 0, Cyan, energy);
            Draw(Part.Star, muzzle, .05f, .9f * charge, 1.72f * charge, 0, White, energy);
            Draw(Part.Ring, muzzle, .05f, .43f, 1.14f + .38f * wave, 0, White, energy);
        }
        if (wave > 0)
        {
            float length = 10 * fire;
            Draw(Part.Beam, muzzle + length / 2, .05f, length, 2.72f * wave, 0, Blue, .84f);
            Draw(Part.Beam, muzzle + length / 2, .05f, length, 1.62f * wave, 0, Cyan);
            Draw(Part.Beam, muzzle + length / 2, .05f, length, .66f * wave, 0, White);
            for (int i = 0; i < 5; i++)
            {
                float d = (t - Fire) * 10 - i * 1.6f;
                if (d > 0 && d < 8)
                    Draw(Part.Ring, muzzle + d, .05f, .48f * wave, 1.22f * wave, -8, White, .77f * wave);
            }
        }
        if (shine > 0)
        {
            Draw(Part.Glow, TargetX, .05f, 2.9f, 3.45f, 0, Cyan, shine);
            Draw(Part.Glow, TargetX, .05f, 1.73f, 2.44f, 0, White, shine);
            Draw(Part.Star, TargetX, .05f, 1.55f * shine, 3.35f * shine, -6, White, shine);
        }
        // Fragments peel away from the silhouette at staggered heights and
        // accelerate along the beam. They outlive its white core.
        for (int i = 0; i < 30; i++)
        {
            float start = .57f + (i * 7 % 30) * .019f;
            float p = Ramp(t, start, start + .57f + .07f * (i % 4));
            if (p <= 0 || p >= 1) continue;
            float side = (i % 2 == 0 ? -1 : 1);
            float h = .18f + .124f * (i % 6);
            float dx = -.57f + (i % 7) * .17f + p * (.72f + p * (1.8f + .51f * (i % 5)));
            float dy = side * (h + p * (1.48f - h) + .23f * MathF.Sin(i + p * 6));
            float s = (.12f + .056f * (i % 4)) * (1 - p);
            Draw(i % 3 == 0 ? Part.Star : Part.Streak, TargetX + dx, dy, s * (1 + 4 * p), s,
                side * (i % 3 == 0 ? p * 135 : 22 * (1 - p)), i % 3 == 1 ? Cyan : White, 1 - p * p);
        }
    }
}
