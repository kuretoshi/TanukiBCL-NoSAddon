using System;

namespace TanukiBCL.Roles;

public static class HeroCostumeMotion
{
    internal const int ClimbFrames = 13, DescentFrames = 6, ZiplineFrames = 12;
    private const float FreeFps = 12f;

    // Descent has one native body pose and zipline rides can use the idle
    // clip. Neither provides a normalized cycle for the moving cloth.
    internal static int TimedFrame(float elapsed, int length) => Frame(elapsed * FreeFps / length, length);

    public static int Frame(float normalizedTime, int length)
    {
        if (length <= 1 || float.IsNaN(normalizedTime) || float.IsInfinity(normalizedTime)) return 0;
        double phase = normalizedTime - Math.Floor(normalizedTime);
        return Math.Min(length - 1, (int)(phase * length + .000001));
    }
}
