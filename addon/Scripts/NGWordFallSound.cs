using System;

namespace TanukiBCL.Roles;

// Short, nonverbal cartoon hiccups and a soft, low landing. The two cues
// are separate so a results fade can advance the motion without losing sync.
internal static class NGWordFallSound
{
    internal const int Rate = 24000;
    internal static float[] Create(bool landing)
    {
        var result = new float[landing ? 9120 : 10800];
        uint seed = 719;
        double air = 0, rumble = 0;
        const double tau = Math.PI * 2;
        for (int i = 0; i < result.Length; i++)
        {
            double t = (double)i / Rate;
            seed = unchecked(seed * 1664525 + 1013904223);
            double noise = 2.0 * seed / uint.MaxValue - 1;
            air += .35 * (noise - air);
            rumble += .055 * (noise - rumble);
            double s;
            if (landing)
            {
                double hit = Math.Sin(tau * (56 * t + 2.8 * (1 - Math.Exp(-44 * t))));
                s = (1.12 * hit + 2.2 * rumble) * Math.Exp(-15 * t) + .65 * air * Math.Exp(-27 * t);
                s *= Math.Min(1, t * 600);
            }
            else
            {
                double u = t < .245 ? t : t - .245;
                double envelope = Math.Min(1, u * 85) * Math.Clamp((.135 - u) * 52, 0, 1);
                double phase = tau * ((t < .245 ? 205 : 157) * u + 5 * (1 - Math.Exp(-32 * u)));
                s = envelope * (.31 * Math.Sin(phase) + .18 * Math.Sin(phase * 2)
                    + .08 * Math.Sin(phase * 3) + .18 * (air - rumble));
            }
            result[i] = (float)(.83 * Math.Tanh(s) * Math.Min(1, (result.Length - 1 - i) / 240.0));
        }
        return result;
    }
}
