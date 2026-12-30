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
        CheckSuddenDeath(check);
        Console.WriteLine("PASS Hero Mode allocation, living counts, transformed attacks, reciprocal shields, team filtering, elimination, disconnects and draws");
    }

    private static void CheckSuddenDeath(Action<bool, string> check)
    {
        var alive = new HeroSurvivors();
        check(alive.AtTimeLimit == HeroModeResult.Draw, "0 vs 0 must never start sudden death");
        alive.Count(HeroKind.Super, false, false);
        alive.Count(HeroKind.Evil, false, false);
        alive.Count(HeroKind.Evil, false, true);
        alive.Count(HeroKind.Super, true, false);
        check(alive.AtTimeLimit == HeroModeResult.Playing, "only a live tie triggers overtime");
        alive.Count(HeroKind.Evil, false, false);
        check(alive.AtTimeLimit == HeroModeResult.EvilWin && alive.Result == HeroModeResult.Playing,
            "a lead is decisive only at the regulation deadline");
        alive.Count(HeroKind.Super, false, false);
        alive.Count(HeroKind.Super, false, false);
        check(alive.AtTimeLimit == HeroModeResult.SuperWin, "both sides can win on time");

        var timer = new HeroMatchClock();
        timer.Start(14, 300, 10, 60);
        check(timer.DisplaySeconds(14) == 300 && timer.DisplaySeconds(313.99) == 1 && !timer.Expired(313.99),
            "five minute countdown relative to the start of play");
        check(timer.Expired(314) && timer.DisplaySeconds(315) == 0 && !timer.TakePerk(315) && timer.TakeStorm(315) == 0,
            "clients cannot start overtime by themselves");
        check(timer.Sync(314, true, 0) && !timer.Sync(315, true, 1) && !timer.Sync(315, false, 300) &&
            timer.SuddenDeath && !timer.Expired(500) && timer.DisplaySeconds(326) == 12,
            "one forced transformation, no more score comparisons or phase rollback");
        for (int tick = 0; tick <= 1500; ++tick)
        {
            double now = 314 + tick / 10d;
            bool grant = tick > 0 && tick % 100 == 0;
            int storm = tick >= 600 && tick % 50 == 0 ? 1 + (tick - 600) / 50 : 0;
            check(timer.TakePerk(now) == grant && !timer.TakePerk(now), "one perk every ten seconds, including during storms");
            check(timer.TakeStorm(now) == storm && timer.TakeStorm(now) == 0, "first launch at 60 seconds then every five");
        }
        timer.Start(10, 30, 7, 15);
        check(!timer.SuddenDeath && timer.Sync(40, true, 0) && !timer.TakePerk(46.99) && timer.TakePerk(47) &&
            timer.TakeStorm(54.99) == 0 && timer.TakeStorm(55) == 1 && timer.TakeStorm(60) == 2,
            "independently configurable perk cadence and storm delay");
        check(timer.TakeStorm(90) == 8 && timer.TakeStorm(90) == 0 && timer.TakePerk(90) && !timer.TakePerk(90),
            "lag skips missed waves instead of firing a backlog");
        timer.Start(1, 60, 1, 0);
        check(timer.Sync(61, true, 0) && timer.TakeStorm(61) == 1 && !timer.TakePerk(61), "immediate storm still waits for first perk");
        timer.Start(1, 0, 10, 60);
        check(!timer.Enabled && !timer.Expired(99999) && !timer.Sync(10, true, 1) && !timer.TakePerk(99999) &&
            timer.TakeStorm(99999) == 0, "unlimited rounds and cleanup between matches");

        foreach (int initial in new[] { 0, 1, 2 })
        {
            var hero = new HeroTransformState();
            if (initial > 0) hero.Arm(1, 5);
            if (initial > 1) hero.Transform(1, 2, 10);
            hero.Force();
            check(hero.Active && hero.Forced && !hero.Waiting && !hero.CanHearTrigger(3) && !hero.Transform(2, 3, 10) &&
                !hero.Arm(4, 5) && !hero.Update(86400, true), "idle, waiting and transformed heroes stay transformed");
            check(hero.Update(86401, false) && !hero.Forced && !hero.Active && hero.Arm(86402, 5),
                "forced transformation ends on death or release");
        }
        var slot = new HeroPerkSlot();
        check(!slot.Complete(1, 2, true) && slot.Grant(HeroPerk.Shield, 1, true, timed: true) && slot.Progress == 1,
            "automatic awards preserve task progress");
        check(!slot.Grant(HeroPerk.SpeedUp, 2, false, timed: true) && slot.Held == HeroPerk.Shield &&
            slot.Grant(HeroPerk.Warp, 2, true, timed: true) && !slot.Spend(HeroPerk.Shield, 1) &&
            slot.Complete(2, 2, true) && slot.Grant(HeroPerk.Mapping, 3, true),
            "time and task rewards share a slot, obey overwrite and reject stale spends");
        var pattern = HeroModeRules.DummyImpacts(90f).ToArray();
        check(pattern.Length == 13 && pattern[0] == (10.1, 0f, 0f) && Math.Abs(pattern[1].y - 4.4f) < .001 &&
            pattern.Count(p => Math.Abs(p.x * p.x + p.y * p.y - 4.4 * 4.4) < .001) == 6 &&
            pattern.Count(p => Math.Abs(p.x * p.x + p.y * p.y - 3 * 4.4 * 4.4) < .001) == 6,
            "solo test uses the native center and two rings of impacts");
        Console.WriteLine("PASS Hero Mode deadline, forced transformations, perk intervals and replacement, meteor timing and solo impacts");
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
