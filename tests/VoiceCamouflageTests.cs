using TanukiBCL.Roles;

internal static class VoiceCamouflageTests
{
    public static void Run(Action<bool, string> check)
    {
        var live = new HashSet<byte> { 1, 4, 7, 9 };
        bool Living(byte id) => live.Contains(id);
        byte Origin(VoiceCamouflageRound round, byte speaker, double now = 100) =>
            round.TryOrigin(speaker, now, Living, out byte origin) ? origin : speaker;
        var round = new VoiceCamouflageRound();
        var cycle = new byte[] { 1, 4, 7, 9 };
        check(!round.TryOrigin(1, 100, Living, out _), "Voices are unchanged before activation");
        check(round.Start(1, 1, 1, cycle, 100, 15), "Start voice camouflage");
        cycle[1] = 9;
        check(Origin(round, 1) == 4, "RPC arrays cannot mutate accepted assignments");
        check(Origin(round, 1, 114.999) == 4 && Origin(round, 1, 115) == 1,
            "Camouflage ends at the exact duration boundary");
        check(!round.Start(1, 1, 2, new byte[] { 1, 7, 4, 9 }, 101, 15) &&
            !round.Start(1, 2, 2, new byte[] { 1, 7, 4, 9 }, 101, 15) && Origin(round, 1) == 4,
            "Duplicate or active reactivation cannot reroll or extend the effect");
        live.Remove(4);
        check(Origin(round, 1) == 7 && Origin(round, 7) == 9 && Origin(round, 9) == 1,
            "Death or disconnect contracts the cycle without duplicates or self origins");
        check(!round.TryOrigin(4, 100, Living, out _) && !round.TryOrigin(255, 100, Living, out _),
            "Ghosts and players outside the activation are unaffected");
        live.Remove(7);
        check(Origin(round, 1) == 9 && Origin(round, 9) == 1, "Two survivors swap voices");
        live.Remove(9);
        check(!round.TryOrigin(1, 100, Living, out _), "A lone survivor has no replacement origin");
        live.UnionWith(new byte[] { 4, 7, 9 });
        live.Remove(1);
        check(!round.TryOrigin(4, 100, Living, out _), "A dead or disconnected owner cannot sustain camouflage");
        live.Add(1);
        check(round.Stop(1, 3) && !round.Stop(1, 2) && !round.TryOrigin(4, 100, Living, out _),
            "Stop is replay protected and immediately restores voices");
        check(!round.Start(1, 2, 2, new byte[] { 1, 4 }, 100, 15), "A delayed start cannot undo a stop");
        check(round.Start(1, 4, 2, new byte[] { 1, 4 }, 100, 15), "A new activation can follow cancellation");
        round.Clear();
        check(!round.TryOrigin(1, 100, Living, out _) && !round.Start(1, 4, 2, new byte[] { 1, 4 }, 100, 15),
            "Meeting/game cancellation clears effects while retaining replay watermarks");
        check(new VoiceCamouflageRound().Start(1, 1, 1, new byte[] { 1, 4 }, 0, 15),
            "A new game has independent replay and effect state");
        CheckOverlap(check);
        CheckInvalid(check);
        CheckPermutations(check);
        Console.WriteLine("PASS Voice Camouflager synchronized permutations, expiry, roster changes, overlap and replay rejection");
    }

    private static void CheckOverlap(Action<bool, string> check)
    {
        var a = new VoiceCamouflageRound();
        var b = new VoiceCamouflageRound();
        byte[] first = { 1, 4, 7, 9 }, second = { 4, 1, 9, 7 };
        // Receive simultaneous packets in opposite orders and on different clocks.
        a.Start(1, 1, 1, first, 100, 15);
        a.Start(4, 1, 1, second, 100, 15);
        b.Start(4, 1, 1, second, 900, 15);
        b.Start(1, 1, 1, first, 900, 15);
        foreach (byte id in first)
        {
            a.TryOrigin(id, 101, _ => true, out byte left);
            b.TryOrigin(id, 901, _ => true, out byte right);
            check(left == right, "Simultaneous activations agree regardless of packet order or PC clocks");
        }
        check(a.NextPriority == 2 && a.Start(4, 2, a.NextPriority, second, 101, 1) == false,
            "Active owners cannot replace their own effect");
        a.Stop(4, 3);
        check(a.Start(4, 4, a.NextPriority, second, 101, 1), "A later activation has a higher logical priority");
        a.TryOrigin(1, 101, _ => true, out byte newer);
        a.TryOrigin(1, 102, _ => true, out byte older);
        check(newer == 9 && older == 4, "Later effect wins; the earlier effect resumes only for its remaining duration");
        a.Remove(1);
        check(!a.TryOrigin(1, 102, _ => true, out _), "Role removal cannot leave a stale effect");
    }

    private static void CheckInvalid(Action<bool, string> check)
    {
        var round = new VoiceCamouflageRound();
        foreach (var cycle in new[] { Array.Empty<byte>(), new byte[] { 1 }, new byte[] { 1, 1 },
            new byte[] { 4, 7 }, Enumerable.Range(0, 25).Select(i => (byte)i).ToArray() })
            check(!round.Start(1, 1, 1, cycle, 100, 15), "Reject incomplete, duplicated or oversized assignments");
        foreach (double seconds in new[] { 0, .5, 121, double.NaN, double.PositiveInfinity })
            check(!round.Start(1, 1, 1, new byte[] { 1, 4 }, 100, seconds), "Reject invalid effect durations");
        check(!round.Start(1, 0, 1, new byte[] { 1, 4 }, 100, 15) &&
            !round.Start(1, 1, 0, new byte[] { 1, 4 }, 100, 15) &&
            !round.Start(1, 1, 1, new byte[] { 1, 4 }, double.NaN, 15), "Reject invalid sequence, priority or clock");
    }

    private static void CheckPermutations(Action<bool, string> check)
    {
        var assignments = new HashSet<string>();
        for (int size = 2; size <= 24; size++)
        {
            byte[] players = Enumerable.Range(0, size).Select(i => (byte)(i * 7)).ToArray();
            for (int seed = 0; seed < 100; seed++)
            {
                byte[] cycle = VoiceCamouflageRound.CreateCycle(players, new Random(seed));
                var round = new VoiceCamouflageRound();
                check(round.Start(players[0], 1, 1, cycle, 0, 15), "Accept all supported lobby sizes");
                foreach (var living in new[] { players.ToHashSet(), players.Where((_, i) => i % 2 == 0 || i == 1).ToHashSet() })
                {
                    var origins = new HashSet<byte>();
                    foreach (byte speaker in living)
                    {
                        check(round.TryOrigin(speaker, 0, living.Contains, out byte target) &&
                            target != speaker && living.Contains(target) && origins.Add(target),
                            "Every survivor has exactly one different living origin for all sizes/seeds");
                    }
                    check(origins.SetEquals(living), "Every living origin is used exactly once");
                }
                if (size == 4) assignments.Add(string.Join(",", cycle));
            }
        }
        check(assignments.Count > 1, "Separate activations can select different assignments");
    }
}
