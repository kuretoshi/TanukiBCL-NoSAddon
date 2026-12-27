using TanukiBCL.Roles;

public static class HeroModeTests
{
    public static void Run(Action<bool, string> check)
    {
        var random = new Random(142);
        var largerTeams = new HashSet<HeroKind>();
        var firstPlayerTeams = new HashSet<HeroKind>();
        for (int count = 2; count <= 24; count++)
        {
            var players = Enumerable.Range(0, count).Select(i => (byte)(i * 2)).ToArray();
            for (int round = 0; round < 32; round++)
            {
                var assignments = HeroModeRules.Assign(players, random).ToArray();
                check(assignments.Select(p => p.playerId).Order().SequenceEqual(players), "assign every player exactly once");
                int super = assignments.Count(p => p.kind == HeroKind.Super);
                int evil = assignments.Count(p => p.kind == HeroKind.Evil);
                check(super + evil == count && Math.Abs(super - evil) <= 1, "balance the two hero teams");
                var roster = new HeroSurvivors();
                foreach (var player in assignments) roster.Count(player.kind, false, false);
                check(roster.RemainingFor(HeroKind.Super) == (super, evil) &&
                      roster.RemainingFor(HeroKind.Evil) == (evil, super), "both teams see their full living side first");
                if (super != evil) largerTeams.Add(super > evil ? HeroKind.Super : HeroKind.Evil);
                firstPlayerTeams.Add(assignments.Single(p => p.playerId == 0).kind);
            }
        }
        check(largerTeams.Count == 2 && firstPlayerTeams.Count == 2, "neither the extra slot nor the first player has a fixed team");

        foreach (HeroKind team in Enum.GetValues<HeroKind>())
        {
            var other = team == HeroKind.Super ? HeroKind.Evil : HeroKind.Super;
            var win = team == HeroKind.Super ? HeroModeResult.SuperWin : HeroModeResult.EvilWin;
            check(!HeroModeRules.Opponents(team, team) && !HeroModeRules.Opponents(team, null), "exclude teammates and non-heroes");
            check(HeroModeRules.Opponents(team, other), "allow only the opposing hero");
            check(!HeroTransformState.AllowsKill(team, false, true, true), "ignore normal early kills in Hero Mode");
            check(HeroTransformState.AllowsKill(team, true, false, true), "both teams can attack while transformed");
            var alive = new HeroSurvivors();
            alive.Count(team, false, false);
            alive.Count(other, true, false);
            alive.Count(other, false, true);
            alive.Count(null, false, false);
            check(alive.RemainingFor(team) == (1, 0) && alive.RemainingFor(other) == (0, 1),
                "include the living viewer and ignore dead, disconnected and non-hero players");
            check(alive.Result == win, "dead and disconnected opponents do not block victory");
            alive.Count(other, false, false);
            check(alive.Result == HeroModeResult.Playing, "one versus one must continue");
            alive.Count(team, false, false);
            check(alive.RemainingFor(team) == (2, 1) && alive.RemainingFor(other) == (1, 2),
                "enemy and ally counts follow the viewer's team");
            check(alive.Result == HeroModeResult.Playing, "a numerical advantage does not win");
        }
        var wiped = new HeroSurvivors();
        wiped.Count(HeroKind.Super, true, false);
        wiped.Count(HeroKind.Evil, true, false);
        check(wiped.RemainingFor(HeroKind.Super) == (0, 0), "a fresh tally keeps no players from the last update");
        check(wiped.Result == HeroModeResult.Draw, "no survivors is a draw");
        CheckAttacks(check);
        CheckPerks(check);
        Console.WriteLine("PASS Hero Mode allocation, living counts, transformed attacks, reciprocal shields, team filtering, elimination, disconnects and draws");
    }

    private static void CheckPerks(Action<bool, string> check)
    {
        var random = new Random(2071);
        int[] types = { 0, 1, 2, 3, 4, 5, 6, 7, 8, 8, 9 };
        var slots = types.Take(HeroModeRules.VisibleTasks).ToArray();
        check(slots.Length == 5, "limit the visible task list to five");
        for (int i = 0; i < 5000; i++)
        {
            int finished = random.Next(5);
            var active = slots.Where((_, j) => j != finished).ToHashSet();
            int next = HeroModeRules.NextShort(random, types, active, slots[finished]);
            check(next >= 0 && slots[finished] != types[next] && !active.Contains(types[next]), "fresh task without duplicates");
            slots[finished] = types[next];
            check(slots.Length == 5 && slots.Distinct().Count() == 5, "preserve four other tasks through repeated refills");
        }
        check(HeroModeRules.NextShort(random, new[] { 3, 1, 2 }, new() { 1, 2 }, 3) == 0, "small maps reuse the only available type");
        var all = Enum.GetValues<HeroPerk>();
        var seen = new HashSet<HeroPerk>();
        for (int interval = 1; interval <= 10; ++interval)
        {
            var slot = new HeroPerkSlot();
            for (int i = 1; i <= 1200; i++)
            {
                bool ready = slot.Complete(i, interval, true);
                check(ready == (i % interval == 0) && !slot.Complete(i, interval, true), "one draw per interval, ignore replays");
                if (!ready) continue;
                var old = slot.Held;
                var next = slot.Draw(random, false, false, false, true, false);
                seen.Add(next);
                check(next != old && slot.Grant(next, i, true) && !slot.Grant(next, i + 1, true), "replace without stacking");
                check(!slot.Spend(next, i - 1) && (old == null || !slot.Spend(old.Value, i)), "no stale spends");
            }
        }
        check(all.Length == 8 && seen.SetEquals(all), "all eight perks can be earned");
        check((byte)HeroPerk.Laser == 6 && (byte)HeroPerk.Mapping == 7 &&
            !new HeroPerkSlot().Grant((HeroPerk)8, 1, true), "keep existing perk IDs and reject unknown grants");
        foreach (var perk in all)
        {
            var slot = new HeroPerkSlot();
            check(slot.Complete(1, 1, false) && slot.Grant(perk, 1, false), "one free slot");
            for (int i = 2; i <= 35; i++)
            {
                var other = slot.Draw(random, true, true, true, false, true);
                check(other != perk && other is not (HeroPerk.SpeedUp or HeroPerk.Sonar or HeroPerk.Laser or HeroPerk.Warp or HeroPerk.Mapping),
                    "exclude held, active and unavailable perks");
                check(!slot.Complete(i, 3, false) && !slot.Grant(other, i, false) && slot.Progress == 0 && slot.Held == perk,
                    "overwrite off never replaces, accumulates or banks grants");
            }
            check(slot.Spend(perk, 1) && !slot.Spend(perk, 1) && !slot.Grant(perk, 1, false), "consume once");
            check(!slot.Complete(36, 3, false) && !slot.Complete(37, 3, false) && slot.Complete(38, 3, false),
                "count new tasks after spending");
        }
        var players = new (byte id, HeroKind? team, float distance, bool unavailable)[] {
            (1, HeroKind.Super, .1f, false), (2, HeroKind.Evil, .3f, true), (3, HeroKind.Evil, 3.01f, false),
            (4, HeroKind.Evil, 1f, false), (5, HeroKind.Evil, 3f, false), (6, null, .2f, false) };
        check(HeroModeRules.Nearby(random, HeroKind.Super, 3, true, players) == 4 &&
            HeroModeRules.Nearby(random, HeroKind.Super, .9f, false, players) == null, "nearest kill stop and no valid target");
        check(Enumerable.Range(0, 100).Select(_ => HeroModeRules.Nearby(random, HeroKind.Super, 3, false, players))
            .ToHashSet().SetEquals(new byte?[] { 4, 5 }), "random slow chooses only live nearby opponents");
        foreach (var team in new[] { HeroKind.Super, HeroKind.Evil })
        {
            var enemy = team == HeroKind.Super ? HeroKind.Evil : HeroKind.Super;
            check(HeroModeRules.MappedEnemy(team, enemy, false, false) &&
                !HeroModeRules.MappedEnemy(team, team, false, false) &&
                !HeroModeRules.MappedEnemy(team, enemy, true, false) &&
                !HeroModeRules.MappedEnemy(team, enemy, false, true) &&
                !HeroModeRules.MappedEnemy(team, null, false, false) &&
                !HeroModeRules.MappedEnemy(null, enemy, false, false), "Mapping reveals only live, connected opponents");
        }
        Console.WriteLine("PASS Hero Mode: 5000 refills, 1-10 task intervals, eight unique perks, keep/overwrite, mapping, targeting and single spends");
    }

    private static void CheckAttacks(Action<bool, string> check)
    {
        var attacks = new HeroAttacks();
        foreach (double delay in new[] { 0, .08, HeroAttacks.ClashSeconds })
        {
            attacks.Clear();
            check(!attacks.TryClash(1, 2, 1, 5) && !attacks.TakeExpired(5 + delay, out _),
                "the first hit waits through the inclusive clash window");
            check(attacks.TryClash(2, 1, 1, 5 + delay), "mutual attacks show one pair of shields");
            check(!attacks.TryClash(1, 2, 2, 5 + delay + .01) && !attacks.TryClash(2, 1, 2, 5 + delay + .02)
                && !attacks.TakeExpired(6, out _), "neither attack or rapid repeat can kill after a clash");
            check(!attacks.TryClash(2, 1, 1, 7) && !attacks.TakeExpired(8, out _), "a replay cannot revive an old hit");
            check(!attacks.TryClash(2, 1, 3, 9) && attacks.TakeExpired(9.2, out var next) && next == (2, 1) &&
                !attacks.TakeExpired(10, out _), "a later one-sided attack lands once");
        }
        attacks.Clear();
        check(!attacks.TryClash(5, 7, 1, 1) && !attacks.TryClash(9, 7, 1, 1.01) &&
            attacks.TryClash(7, 5, 1, 1.02), "another attacker cannot steal the reciprocal clash");
        check(attacks.TakeExpired(1.2, out var third) && third == (9, 7) && !attacks.TakeExpired(1.2, out _),
            "shields only stop the opposing pair");
        attacks.Clear();
        check(!attacks.TryClash(5, 7, 1, 1) && attacks.TryClash(7, 5, 1, 1.02) &&
            !attacks.TryClash(5, 8, 2, 1.04) && attacks.TakeExpired(1.2, out var other) && other == (5, 8),
            "a zero cooldown allows a new target after a clash");
        attacks.Clear();
        check(!attacks.TryClash(2, 3, 1, 1) && !attacks.TryClash(3, 4, 1, 1.01) &&
            attacks.TakeExpired(1.151, out var first) && first == (2, 3) &&
            attacks.TakeExpired(1.2, out var second) && second == (3, 4), "unrelated targets preserve timing and order");
        attacks.Clear();
        check(!attacks.TryClash(1, 2, 1, 0) && attacks.TakeExpired(.151, out var late) && late == (1, 2),
            "a late response cannot shield an expired hit");
        attacks.TryClash(1, 2, 2, 1);
        attacks.Clear();
        check(!attacks.TakeExpired(3, out _), "pending hits never cross matches");
    }
}
