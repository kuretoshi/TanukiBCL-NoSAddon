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
        Console.WriteLine("PASS Hero Mode allocation, living ally/enemy counts, transformed attacks, team filtering, elimination, disconnects and draws");
    }
}
