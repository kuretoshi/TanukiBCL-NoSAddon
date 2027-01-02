using System;
using System.IO;

namespace TanukiBCL.Roles;

// Only the victim's impact uses the native overlay clock. The loop follows the round.
internal sealed class TopCues
{
    internal const int Rate = 24000;
    internal const int LaunchSamples = Rate * 135 / 100, LoopSamples = Rate * 3, HitSamples = Rate * 3 / 4;
    private bool struck;

    internal bool Strike(float time)
    {
        if (struck || time < KillMotion.TopContact || time >= KillMotion.Duration) return false;
        struck = true;
        return true;
    }

    private static float Ease(double t) => (float)(.5 - .5 * Math.Cos(Math.PI * Math.Clamp(t, 0, 1)));

    internal static float Gain(TopRound round, double now, float distance)
    {
        if (round.Meeting || round.State != TopState.Spinning || now < round.Started) return 0;
        return .50f * Ease(round.Remaining(now) / .22) * Math.Clamp((7f - distance) / 5f, 0, 1);
    }

    // Match the approved mix. Only the rotor swells under the launch sweep.
    internal static float RotorLevel(double elapsed) =>
        (.15f + .85f * Ease((elapsed - .075) / .47)) * Ease(elapsed / .045);

    internal static float SpinGain(TopRound round, double now, float distance) =>
        Gain(round, now, distance) * RotorLevel(now - round.Started);

    internal static float WallGain(float distance) => .55f * Math.Clamp((7f - distance) / 5f, 0, 1);

    // A brief metal rim click with a light, inharmonic ring. No low thump like the kill cue.
    internal static float[] WallSound()
    {
        var samples = new float[Rate * 24 / 100];
        uint seed = 391;
        for (int i = 0; i < samples.Length; i++)
        {
            double t = (double)i / Rate;
            double phase = 2 * Math.PI * t;
            seed = unchecked(seed * 1664525 + 1013904223);
            double tap = (2.0 * seed / uint.MaxValue - 1) * Math.Exp(-370 * t);
            double ring = .48 * Math.Sin(phase * 1184) * Math.Exp(-24 * t)
                        + .32 * Math.Sin(phase * 2071) * Math.Exp(-36 * t)
                        + .19 * Math.Sin(phase * 3459) * Math.Exp(-61 * t);
            double envelope = Math.Min(1, t * 1700) * Math.Min(1, (samples.Length - 1 - i) / 200.0);
            samples[i] = (float)(.86 * Math.Tanh(ring + .44 * tap) * envelope);
        }
        return samples;
    }

    // Recreating a visual during a shot must never rewind the sweep.
    internal static int PlaybackSample(double elapsed) => (int)(Math.Max(0, elapsed) * Rate);

    internal static float[] Read(Stream pcm, int samples)
    {
        using var reader = new BinaryReader(pcm);
        var bytes = reader.ReadBytes(samples * 2);
        if (bytes.Length != samples * 2 || pcm.ReadByte() != -1)
            throw new InvalidDataException("Unexpected spinning top PCM length.");
        var data = new float[samples];
        for (int i = 0; i < samples; i++)
            data[i] = unchecked((short)(bytes[i * 2] | (bytes[i * 2 + 1] << 8))) / 32768f;
        return data;
    }
}
