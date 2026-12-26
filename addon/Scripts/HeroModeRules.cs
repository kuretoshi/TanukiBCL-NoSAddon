using System;
using System.Collections.Generic;
using System.Linq;

namespace TanukiBCL.Roles;

internal static class HeroModeRules
{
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
