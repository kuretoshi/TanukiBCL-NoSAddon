using TanukiBCL.Roles;

internal static class KiteTests
{
    public static void Run(Action<bool, string> check)
    {
        CheckMotion(check);
        CheckView(check);
        CheckControls(check);
        for (int players = 2; players <= 24; ++players)
        {
            var sample = new KiteRound();
            sample.Start(players, true, 7);
            sample.Start(3, true, 7);
            check(sample.Required == Math.Max(2, (int)Math.Round((players - 1) * .2)), $"Initial population {players}");
        }
        var game = new KiteRound();
        game.Start(15, true, 7);
        check(game.Required == 3 && !game.TryWin(0, 999, 15), "15 players require three strings");
        check(game.Accept(0, 0, 1) && !game.Accept(0, 0, 1) && !game.Accept(0, 0, 0), "duplicate and stale requests");
        check(!game.Tie(0, 0, 1) && game.Tie(0, 1, 1) && game.Tie(0, 2, 2), "no self-capture");
        check(!game.Tie(0, 1, 3) && !game.Tie(3, 1, 3) && !game.Tie(1, 0, 3) &&
            !game.Tie(3, 0, 3) && !game.Accept(1, 0, 2), "one holder and no nested captures");
        check(!game.TryWin(0, 100, 15) && game.Tie(0, 3, 100), "time below threshold does not count");
        check(game.Tie(0, 4, 103) && game.Remove(1) && game.Remaining(0, 114, 15) == 1, "surplus does not reset");
        check(game.Remove(4) && game.Tie(0, 5, 115) && !game.TryWin(0, 129.999, 15), "falling below resets the clock");
        check(game.TryWin(0, 130, 15) && !game.TryWin(0, 130, 15), "exact win boundary, once only");

        game = new KiteRound();
        game.Start(20, false, 2);
        check(game.Required == 2 && game.Tie(6, 0, 1) && game.Tie(6, 3, 2) && game.Tie(7, 4, 3), "fixed goal and two holders");
        for (byte viewer = 0; viewer < 24; viewer++)
        {
            foreach (bool hand in new[] { false, true })
            foreach (bool kite in new[] { false, true })
            {
                var parts = game.VisibleParts(viewer, 0, hand, kite);
                var expected = viewer switch
                {
                    6 => (true, false),        // Holder never sees the sail, even at wide zoom.
                    0 => (true, true),         // A passenger always sees their own kite.
                    3 or 4 => (false, false),  // Also hide kites carried by another holder.
                    _ => (hand, kite)
                };
                check(parts == expected && game.VisibleParts(viewer, 6, hand, kite) == (false, false),
                    $"viewer {viewer}, holder in sight {hand}, kite in sight {kite}");
            }
        }
        check(game.VisibleParts(1, 4, false, true) == (false, true) &&
            game.VisibleParts(1, 4, true, false) == (true, false) &&
            game.VisibleParts(1, 4, false, false) == (false, false), "sighting is lost immediately");
        check(game.Tie(6, 1, 3) && game.VisibleParts(1, 4, true, true) == (false, false) &&
            game.Remove(1) && game.VisibleParts(1, 4, true, true) == (true, true), "witness captured then freed");
        var packet = System.Text.Json.JsonSerializer.Serialize(new { players = game.Airborne });
        AddonLinkState.Update("kites", packet);
        var ids = AddonLinkState.Snapshot(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())["kites"];
        check(ids.EnumerateArray().Select(id => id.GetByte()).OrderBy(id => id).SequenceEqual(new byte[] { 0, 3, 4 }),
            "live speaker IDs serialize as an array rather than base64");
        AddonLinkState.Clear("kites");
        check(game.Detach(6).SequenceEqual(new byte[] { 0, 3 }) && game.Detach(6).Length == 0 &&
            game.Airborne.SequenceEqual(new byte[] { 4 }), "cut or holder death only detaches its own group, once");
        check(game.VisibleParts(6, 0, true, true) == (false, false) &&
            game.VisibleParts(0, 0, true, true) == (false, false), "detach removes visibility");
        check(game.Tie(7, 0, 4) && game.Tie(6, 3, 5) && game.VisibleParts(7, 0, true, true) == (true, false) &&
            game.VisibleParts(6, 0, true, true) == (true, true), "old holder becomes a witness after recapture");
        var meeting = game.BeginMeeting();
        var victims = meeting.SelectMany(game.Detach).OrderBy(id => id);
        check(victims.SequenceEqual(new byte[] { 0, 3, 4 }) && game.BeginMeeting().Length == 0 &&
            !game.Airborne.Any() && !game.TryWin(7, 20, 15) && !game.Tie(7, 1, 6), "meeting drains all groups exactly once");
        game.Resume();
        check(!game.Accept(7, 0, 4) && game.Accept(7, 1, 5) && game.Tie(7, 1, 25) &&
            game.Tie(7, 2, 26) && !game.TryWin(7, 40, 15), "meeting rejects old requests and resets progress");
        Console.WriteLine("PASS Kite Flyer: population, continuous hold, simultaneous owners, independent string and kite sight, release and meeting");
    }

    private static void CheckControls(Action<bool, string> check)
    {
        var game = new KiteRound();
        game.Start(12, false, 2);
        check(!game.Pass(0, 1) && !game.Adjust(0, 1, 1), "empty group has no controls");
        check(game.Tie(0, 1, 1) && game.Tie(0, 2, 2) && game.Tie(3, 4, 3), "independent groups");
        check(!game.Pass(0, 0) && !game.Pass(0, 2) && !game.Pass(0, 3) && !game.Pass(0, 4),
            "cannot pass to self, a rider or an active flyer");
        check(game.Adjust(0, 1, -1) && game.Adjust(0, 2, 1) && game.Pass(0, 5) && game.Carrier(0) == 5 &&
            game.Count(5) == 0 && game.Count(0) == 2 && game.Height(1) == 3 && game.Height(2) == 5, "height follows the rider");
        check(!game.Tie(0, 5, 4) && !game.Tie(3, 5, 4) && !game.Pass(3, 5) && !game.Pass(0, 6) &&
            !game.Adjust(5, 1, 1) && !game.Adjust(0, 4, 1) && !game.Adjust(0, 2, 2), "no double handoff or borrowed controls");
        check(game.VisibleParts(5, 1, true, true) == (true, false) && game.VisibleParts(0, 1, false, false) == (false, false) &&
            game.VisibleParts(0, 1, true, true) == (true, true) && game.VisibleParts(2, 1, true, true) == (false, false),
            "only the current carrier sees strings regardless of range");
        check(game.Tie(0, 6, 5) && game.Carrier(0) == 5 && game.VisibleParts(5, 6, false, false) == (true, false),
            "more captures join the passed strings");
        for (int i = 0; i < 2; i++) check(game.Adjust(0, 1, -1) && game.Adjust(0, 2, 1), "adjust while passed");
        check(!game.Adjust(0, 1, -1) && !game.Adjust(0, 2, 1) && game.Height(1) == 1 &&
            game.Height(2) == 7 && game.Height(6) == 4, "independent upper and lower stops");
        game.Recall(0);
        check(game.Carrier(0) == 0 && game.Height(1) == 1 && game.Pass(0, 5) && game.Pass(3, 7), "recall and pass again");
        game.CarrierLost(5);
        check(game.Carrier(0) == 0 && game.Carrier(3) == 7 && game.Remaining(0, 14, 15) == 3 &&
            game.Pass(0, 8) && !game.TryWin(8, 17, 15) && game.TryWin(0, 17, 15), "only original flyer wins on time");
        check(game.Detach(0).SequenceEqual(new byte[] { 1, 2, 6 }) && game.Carrier(0) == 0 &&
            !game.Held(1) && !game.Held(2) && !game.Held(6) && game.Held(4), "flyer death releases only its own group");

        game = new KiteRound();
        game.Start(8, false, 1);
        check(game.Tie(2, 1, 0) && game.Adjust(2, 1, 1) && game.Pass(2, 4) && game.Remove(1) &&
            game.Carrier(2) == 2 && game.Tie(2, 1, 1) && game.Height(1) == 4, "last removal clears handoff and height");
        check(game.Pass(2, 4) && game.BeginMeeting().Single() == 2 && !game.Adjust(2, 1, 1) &&
            game.Detach(2).Single() == 1 && !game.Held(1) && game.Carrier(2) == 2, "meeting resolves the flyer during handoff");
        Console.WriteLine("PASS Kite controls: individual heights, handoff, recall, lost carrier, owner release, meeting and continuous win");
    }

    private static void CheckView(Action<bool, string> check)
    {
        var motion = new KiteMotion();
        var first = motion.Position(0, 0);
        var third = motion.Position(2, 0);
        check(Math.Abs(first.Y - 4.145f) < .001f && first.X == 0, "kite is above the ground viewport");
        check(Math.Abs(third.X - 2.16f) < .001f && Math.Abs(third.Y - 4.095f) < .001f,
            "third captive keeps the actual third slot");
        for (int count = 1; count <= 23; count++)
        {
            for (int i = 0; i < count; i++)
            {
                var slot = motion.Position(i, 0);
                check(slot.Y > 4 && motion.Position(i, 0, 1).Y > 2 && motion.Position(i, 0, 7).Y > slot.Y + 1.9f,
                    "every passenger has an elevated slot and full height range");
                if (i >= 5) check(slot.Y > motion.Position(i - 5, 0).Y + 1.4f, "rows fit full-size riders");
                for (int j = i / 5 * 5; j < i; ++j)
                    check(Math.Abs(slot.X - motion.Position(j, 0).X) > 1, "columns fit full-size riders");
            }
        }
        for (int i = 0; i <= 60; i++) motion.Advance(i / 40f, -i / 30f, i / 60d);
        var moved = motion.Position(2, 0);
        check(Math.Abs(moved.X - third.X - motion.Lag.X) < .001f &&
            Math.Abs(moved.Y - third.Y - motion.Lag.Y) < .001f, "the view follows the drifting sail on both axes");
        Console.WriteLine("PASS Kite view: airborne slots for 1-23 captives, multiple rows and travel");
    }

    private static void CheckMotion(Action<bool, string> check)
    {
        foreach (int fps in new[] { 15, 30, 60, 144 })
        {
            var motion = new KiteMotion();
            motion.Advance(-2, 3, 0);
            for (int i = 1; i <= 3 * fps; i++)
            {
                double t = (double)i / fps;
                float x = -2 + 2.5f * (float)Math.Max(0, 1 - Math.Abs(t - 1));
                motion.Advance(x, 3, t);
                var lag = motion.Lag;
                check(lag.Y == 0 && lag.Length() < .72f, $"bounded horizontal swing at {fps} fps");
                if (i == 1) check(lag.X < 0 && lag.X > -.18f, "gradual start");
                if (i == fps)
                {
                    check(Math.Abs(lag.X + .60f) < .012f && motion.Bend < 0 && motion.Tilt > 0, "right walk pulls left");
                    motion.Advance(x, 3, t);
                    check(motion.Lag == lag, "same-frame update does not advance the spring");
                }
                if (i == fps + 1) check(lag.X < 0, "the kite carries through the direction change");
                if (i == 2 * fps)
                    check(Math.Abs(lag.X - .60f) < .015f && motion.Bend > 0 && motion.Tilt < 0, "left walk pulls right");
                if (i == 2 * fps + fps / 2) check(lag.X < -.02f && lag.X > -.065f, "small rebound after stopping");
            }
            check(motion.Lag.Length() < .01f && Math.Abs(motion.Bend) < .02f, $"settles within one second at {fps} fps");
        }
        var diagonal = new KiteMotion();
        for (int i = 0; i <= 60; i++) diagonal.Advance(i / 40f, -i / 30f, i / 60d);
        check(diagonal.Lag.X < 0 && diagonal.Lag.Y > 0 && Math.Abs(diagonal.Lag.Length() - .6f) < .012f,
            "diagonal drift follows the direction of travel");
        check(diagonal.Advance(14, -7, 1.01) && diagonal.Lag.Length() == 0 && diagonal.Bend == 0, "snap resets motion");
        for (int i = 1; i <= 60; i++) diagonal.Advance(14, -7 + i / 6f, 1.01 + i / 60d);
        check(diagonal.Lag.Y < -.5f && diagonal.Lag.Length() <= .851f, "fast vertical movement is limited");
        check(diagonal.Advance(14, 3, 2.02, true) && diagonal.Lag.Length() == 0, "ladder or teleport clears swing");
        diagonal.Advance(14.4f, 3, 2.04);
        check(diagonal.Lag.Length() == 0 && diagonal.Tilt == 0, "first position after transition is a new anchor");
        diagonal.Advance(14.6f, 3, 2.12);
        check(diagonal.Advance(14.7f, 3, 3) && diagonal.Lag.Length() == 0, "long update gap resets motion");
        Console.WriteLine("PASS Kite motion: 15/30/60/144 fps, pull, turn, rebound, vertical and diagonal travel, speed limit and reset");
    }
}
