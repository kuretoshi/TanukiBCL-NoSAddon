using TanukiBCL.Roles;
using System.Numerics;

internal static class TopTests
{
    private static void MakerControls(Action<bool, string> check)
    {
        var round = new TopRound(0);
        round.ResetMake(5, 15);
        check(round.MakeRemaining(5) == 15 && !round.CanMake(1, 19.999) && round.CanMake(1, 20),
            "First conversion unlocks exactly at the configured deadline");
        round.Pause(0, 0);
        check(!round.CanMake(1, 30), "No conversion in a meeting");
        round.Resume();
        round.ResetMake(30, 15);
        check(!round.CanMake(1, 44.99) && round.CanMake(1, 45) && round.Attach(1), "New cooldown after the meeting");
        round.Detach(1, 55, 15);
        check(!round.CanMake(2, 69.99) && round.CanMake(2, 70) && round.Attach(2), "Losing the top restarts the timer");
        round.Detach(2, 71, 0);
        check(round.CanMake(1, 71) && round.Attach(1), "Zero cooldown permits immediate replacement");
        round.ResetMake(72, 15);
        check(round.MakeRemaining(72) == 0 && !round.Launch(round.Revision, 72, 3, float.NaN) &&
            !round.Launch(round.Revision, 72, 3, float.PositiveInfinity), "No cooldown on fire and invalid angles rejected");
        for (int i = 0; i < 8; i++)
        {
            float angle = (i - 4) * MathF.PI / 4;
            double start = 73 + i;
            check(round.Launch(round.Revision, start, 1, angle), "Launch at the confirmed cursor angle");
            var heading = round.Steer(start + .1, .5f, .34f);
            check(Math.Abs(heading.Length() - 1) < .0001 && Vector2.Dot(heading, new Vector2(MathF.Cos(angle), MathF.Sin(angle))) > .9999f &&
                round.Steer(start + .25, 0, 1) == Vector2.UnitY, "Any heading, then hand steering back to the top");
            check(!round.Contact(0, true, start) && !round.Contact(0, true, start + .25) &&
                !round.Contact(0, false, start + .3) && round.Contact(0, true, start + .5) &&
                !round.Contact(0, true, start + .55), "Each launch protects the maker until actual separation");
            check(round.Stop(round.Revision, 1, 2) && round.PickUp(round.Revision, 1), "No cooldown on pickup or reshoot");
        }
        check(round.Launch(round.Revision, 90, 10) && !round.MakerKilledBy(3, true) && !round.MakerKilledBy(1, false) &&
            !round.ReturnAfterSpin, "Another top or another cause does not delay restoration");
        check(!round.Contact(0, false, 91) && round.Contact(0, true, 92) && round.MakerKilledBy(1, true),
            "Only a confirmed hit from the maker's own top defers restoration");
        round.ConfirmKill(round.Revision, 0);
        check(!round.Wins(2) && !round.Wins(3) && round.Contact(2, true, 93) && round.Steer(94, 0, -1) == -Vector2.UnitY &&
            !round.ReturnDue(99.99) && round.ReturnDue(100), "Continue steering and hitting until the original timeout, then restore");
        round.Detach(1, 100, 15);
        check(!round.ReturnAfterSpin && !round.Locked && round.Attach(2) && round.Launch(round.Revision, 101, 5) &&
            round.MakerKilledBy(2, true), "No late restore leaks into the next shot");
        round.Pause(0, 0);
        check(round.ReturnDue(102), "A meeting ends an orphaned spin immediately");
        Console.WriteLine("PASS top cooldown, 8 cursor headings, maker separation, self-hit and delayed restore");
    }

    private static void WallSound(Action<bool, string> check)
    {
        var round = new TopRound(0);
        round.Attach(1);
        round.Launch(round.Revision, 0, 5);
        int shot = round.Revision;
        check(round.WallCue(.01, true) == 0, "Resting on a wall is silent");
        round.Bounce(.02, -1, 0);
        check(round.WallCue(.02, true) == 1 && round.HearWall(shot, 1, .04) && !round.HearWall(shot, 1, .05),
            "One sound for the first impact, repeated delivery is silent");
        round.Steer(.3, 1, 0);
        round.Bounce(.31, -1, 0);
        check(round.WallCue(.31, true) == 0 && round.WallCue(.32, false) == 0, "Holding into a wall cannot chatter");
        round.Steer(.6, 1, 1);
        round.Bounce(.61, -1, 0);
        round.Bounce(.61, 0, -1);
        check(round.WallCue(.61, true) == 2 && round.HearWall(shot, 2, .62) && !round.HearWall(shot, 1, .7),
            "Two normals in a corner play a single new ring after separating");
        round.Pause(0, 0);
        check(!round.HearWall(shot, 3, .8), "Late wall events are silent during meetings");
        round.Resume();
        round.PickUp(round.Revision, 1);
        round.Launch(round.Revision, 10, 1);
        check(!round.HearWall(shot, 4, 10.05) && !round.HearWall(round.Revision, 1, 11), "Ignore stale or expired wall events");
        var clip = TopCues.WallSound();
        check(clip.Length == TopCues.Rate * .24 && clip[0] == 0 && clip[^1] == 0 &&
            clip.Max(Math.Abs) is > .4f and < .9f && clip.Skip(TopCues.Rate / 6).Max(Math.Abs) < .02f &&
            TopCues.WallGain(0) > TopCues.WallGain(4) && TopCues.WallGain(4) > 0 && TopCues.WallGain(7) == 0,
            "Short, tapered metallic impact with distance attenuation and no clipping");
        Console.WriteLine("PASS wall sound, proximity, contact latch, duplicate and late cue rejection");
    }

    private static void WallBounces(Action<bool, string> check)
    {
        static bool Near(Vector2 actual, Vector2 expected) => Vector2.DistanceSquared(actual, expected) < .000001f;
        var top = new TopRound(0);
        top.Attach(1);
        top.Launch(top.Revision, 0, 10);
        int shot = top.Revision;
        top.Bounce(.02, -1, 0);
        check(top.Steer(.02, 1, 0) == -Vector2.UnitX, "A wall immediately in front of the maker reflects the launch");
        for (int i = 2; i <= 10; i++)
        {
            double now = i * .02;
            top.Bounce(now, -1, 0);
            check(top.Steer(now, 1, 0) == -Vector2.UnitX, "Held input and persistent contact cannot cancel or restart the bounce");
        }
        check(top.Steer(.22, 1, 0) == Vector2.UnitX, "Full steering returns after 200 ms");

        var diagonal = top.Steer(.5, 1, 1);
        top.Bounce(.52, -1, 0);
        var reflected = new Vector2(-diagonal.X, diagonal.Y);
        check(Near(top.Steer(.52, 0, 0), reflected) && Near(top.Steer(.8, 0, 0), reflected),
            "An oblique impact reverses only the inward component and coasts without input");
        top.Bounce(.82, -1, 0);
        top.Bounce(.82, 0, 0);
        check(top.Steer(.82, 0, 1) == Vector2.UnitY, "Separating and invalid contacts do not interrupt steering");
        top.Bounce(.84, -1, 0);
        check(top.Steer(.84, 1, 0) == Vector2.UnitX, "Sliding parallel to a wall does not trigger a bounce");

        top.Bounce(1, -1, 0);
        var early = top.Steer(1.02, 0, 1);
        var midway = top.Steer(1.1, 0, 1);
        check(early.X < 0 && early.Y > 0 && early.Y < midway.Y && Near(midway, reflected) &&
            top.Steer(1.2, 0, 1) == Vector2.UnitY, "Steer during recoil, at full speed, without a control lock");
        check(top.Revision == shot && Math.Abs(top.Remaining(1.2) - 8.8) < .0001 && top.Contact(2, true, 1.2),
            "A rebound preserves the shot, timer and lethal contact");
        top.ConfirmKill(shot, 2);

        foreach (bool reverse in new[] { false, true })
        {
            double now = reverse ? 3 : 2;
            top.Steer(now - .02, 1, 1);
            top.Bounce(now, reverse ? 0 : -1, reverse ? -1 : 0);
            top.Bounce(now, reverse ? -1 : 0, reverse ? 0 : -1);
            check(Near(top.Steer(now, 0, 0), -diagonal), "Escape a right-angle corner in either contact order");

            now += .5;
            top.Steer(now - .02, 1, .2f);
            if (reverse) top.Bounce(now, .8f, -.6f);
            top.Bounce(now, -1, 0);
            if (!reverse) top.Bounce(now, .8f, -.6f);
            var exit = top.Steer(now, 0, 0);
            check(exit.X < 0 && exit.X * .8f - exit.Y * .6f > 0 && Math.Abs(exit.Length() - 1) < .0001f,
                "Escape an acute corner in either contact order");
        }
        top.Steer(4, 1, 0);
        top.Bounce(4.02, -1, 0);
        check(!top.Contact(2, false, 4.03) && !top.Contact(2, true, 4.04) && top.Contact(3, true, 4.04),
            "Bouncing does not reset confirmed kills or prevent a new one");
        top.Pause(1, 2);
        top.Bounce(4.05, 0, 1);
        check(top.Steer(4.06, 1, 0) == Vector2.Zero && top.X == 1 && top.Y == 2, "Meeting stops a rebounding top in place");
        top.Resume();
        top.PickUp(top.Revision, 1);
        top.Launch(top.Revision, 4.1, 1);
        check(top.Steer(4.11, 0, 1) == Vector2.UnitX, "A fresh launch clears the previous bounce");
        top.Bounce(5.08, -1, 0);
        check(top.Steer(5.1, 0, 1) == Vector2.Zero, "A last-second bounce cannot extend spin time");
        Console.WriteLine("PASS Top wall reflection, 200 ms steering recovery, corners, contact kills, meeting and relaunch");
    }

    public static void Run(Action<bool, string> check)
    {
        MakerControls(check);
        WallSound(check);
        WallBounces(check);
        var loop = new TopRound(1);
        loop.Attach(2);
        check(TopCues.Gain(loop, 1, 0) == 0 && TopCues.SpinGain(loop, 1, 0) == 0, "Silent while carried");
        loop.Launch(loop.Revision, 2, 3);
        check(TopCues.Gain(loop, 2, 0) == .5f && TopCues.Gain(loop, 2, 7) == 0,
            "Launch is audible immediately within range");
        check(Math.Abs(TopCues.RotorLevel(.075) - .15f) < .0001f &&
            Math.Abs(TopCues.RotorLevel(.31) - .575f) < .0001f && TopCues.RotorLevel(.545) == 1f &&
            TopCues.RotorLevel(3) == 1f, "Rotor swells once and stays up across the loop seam");
        check(TopCues.PlaybackSample(-.1) == 0 && TopCues.PlaybackSample(1.35) == TopCues.LaunchSamples &&
            TopCues.PlaybackSample(3.25) % TopCues.LoopSamples == TopCues.Rate / 4,
            "Seek to the current shot position without restarting the launch");
        check(TopCues.SpinGain(loop, 2, 0) == 0 && TopCues.SpinGain(loop, 3, 0) > TopCues.SpinGain(loop, 3, 5)
            && TopCues.SpinGain(loop, 3, 7) == 0, "Ramp up and attenuate the spinning sound");
        check(TopCues.SpinGain(loop, 4.9, 0) < TopCues.SpinGain(loop, 3, 0)
            && TopCues.SpinGain(loop, 5, 0) == 0, "Fade and stop at deadline");
        loop.Pause(0, 0);
        check(TopCues.Gain(loop, 3, 0) == 0 && TopCues.SpinGain(loop, 3, 0) == 0,
            "Interrupt both sounds for meetings");
        loop.Resume();
        check(TopCues.SpinGain(loop, 3, 0) == 0, "No loop after a meeting stops the top");
        foreach (int fps in new[] { 12, 30, 60, 90, 144 })
        {
            var fx = new TopCues();
            int[] hits = Enumerable.Range(0, fps * 2).Where(i => fx.Strike(i / (float)fps)).ToArray();
            check(hits.Length == 1 && hits[0] == (int)Math.Ceiling(KillMotion.TopContact * fps),
                "One victim sound on the first contact frame at " + fps + " fps");
        }
        var impact = new TopCues();
        check(!impact.Strike(-.1f) && !impact.Strike(KillMotion.TopContact - .001f) &&
            impact.Strike(KillMotion.TopContact) && !impact.Strike(KillMotion.TopContact) &&
            !impact.Strike(.1f) && !impact.Strike(.8f), "Holding or rewinding the overlay cannot repeat the hit");
        check(new TopCues().Strike(KillMotion.FinishTime(0, 0)) &&
            !new TopCues().Strike(KillMotion.Duration), "A winning hit sounds during the results fade, never after the wipe");
        var folder = Path.Combine(AppContext.BaseDirectory, "../../../../addon/Resources/Audio");
        foreach (var (name, count) in new[] { ("launch", TopCues.LaunchSamples), ("spin", TopCues.LoopSamples),
            ("impact", TopCues.HitSamples) })
        {
            using var stream = File.OpenRead(Path.Combine(folder, "top-" + name + ".pcm"));
            var samples = TopCues.Read(stream, count);
            check(samples.Length == count && samples.Max(x => Math.Abs(x)) is > .2f and < .99f, "Valid levels " + name);
            if (name == "spin") check(Math.Abs(samples[^1] - samples[0]) < .1f, "Smooth loop seam");
            else check(samples.Take(TopCues.Rate / 20).Any(x => Math.Abs(x) > .35f), "Immediate transient");
        }
        var speech = new TopRound(0);
        var armed = new TopRound(1);
        const int shotRequest = 700000001;
        check(armed.Attach(2) && armed.Arm(armed.Revision, shotRequest, 1000), "Arm the maker's actual speech request range");
        int revision = armed.Revision;
        check(armed.Heard(shotRequest, 1600) && armed.CanFire(revision, shotRequest, 1600) &&
            armed.Launch(revision, 1.6, 10) && armed.State == TopState.Spinning &&
            !armed.Heard(shotRequest, 1601) && !armed.CanFire(revision, shotRequest, 1601) &&
            !armed.Launch(revision, 1.601, 10), "Duplicate speech notifications can launch a top only once");
        check(!speech.Arm(0, 1, 1000) && !speech.Heard(1, 1001) &&
            !speech.CanFire(0, 1, 1001) && !speech.CanFire(0, 0, 1001), "No shot before capture");
        check(speech.Attach(1), "Carry the top before arming");
        check(speech.Arm(speech.Revision, 1, 1000) && speech.Heard(1, 5999) &&
            !speech.Heard(1, 6000) && !speech.Heard(0, 1001), "Five-second phrase window");
        check(speech.Arm(speech.Revision, 2, 6001) && !speech.Heard(1, 6002), "Discard older callbacks");
        check(!speech.CanFire(speech.Revision, 1, 6002) && !speech.CanFire(speech.Revision, 0, 6002) &&
            speech.CanFire(speech.Revision, 2, 6002), "Only the active recognition can launch");
        speech.Pause(0, 0);
        check(!speech.Heard(2, 6003) && !speech.Arm(speech.Revision, 3, 6003) &&
            !speech.CanFire(speech.Revision, 2, 6003) && !speech.CanFire(speech.Revision, 0, 6003),
            "Neither a delayed voice command nor a manual shot can fire during a meeting");
        speech.Resume();
        check(!speech.Heard(2, 6010) && speech.State == TopState.Carried, "Meeting cancels the microphone");
        check(speech.CanFire(speech.Revision, 0, 6010) && !speech.CanFire(speech.Revision, 2, 6010),
            "Manual launch works without a listening session");
        check(speech.Arm(speech.Revision, 3, 6011) && speech.Launch(speech.Revision, 1, 1) &&
            !speech.Heard(3, 6013), "First launch consumes recognition");
        var slot = new TopRound(2);
        check(!slot.Attach(2) && !slot.Attach(255), "A maker needs another player");
        check(slot.Attach(3) && slot.Locked && !slot.Attach(4), "A single top, carried at creation");
        int shot = slot.Revision;
        check(slot.Launch(shot, 3, 10, MathF.PI) && !slot.Launch(shot, 4, 10) && !slot.Locked, "Launch exactly once");
        check(Vector2.Distance(slot.Steer(3.1, 1, 1), -Vector2.UnitX) < .0001f, "Left launch takes priority over steering");
        var diagonal = slot.Steer(3.25, 1, 1);
        check(diagonal.X > 0 && Math.Abs(diagonal.Length() - 1) < .0001f &&
            slot.Steer(4, 0, 0) == diagonal && slot.Steer(5, 0, -1) == -Vector2.UnitY, "Steer, coast and turn");
        check(!slot.Contact(2, true, 4) && !slot.Contact(3, true, 4), "Initial overlap is safe and the top cannot hit itself");
        check(slot.Contact(1, true, 4) && !slot.Contact(1, true, 5), "No repeat hit while overlapping");
        check(!slot.Contact(1, false, 6) && slot.Contact(1, true, 7), "Retry a guarded hit after separating");
        var fight = new TopRound(0);
        fight.Attach(1);
        fight.Launch(fight.Revision, 0, 10);
        int launch = fight.Revision;
        uint alive = 0b1111;
        check(fight.Contact(2, true, 1), "First enemy in range");
        fight.ConfirmKill(launch, 2);
        alive &= ~(1u << 2);
        check(!fight.Contact(2, false, 1.1) && !fight.Contact(2, true, 1.2) && !fight.Wins(alive),
            "A kill cannot be repeated in the same spin even after revival");
        check(fight.Contact(3, true, 1.4), "Another enemy can be hit on the same spin");
        fight.ConfirmKill(launch, 3);
        alive &= ~(1u << 3);
        check(fight.Wins(alive) && fight.Remaining(2) == 8, "Last enemy eliminated without interrupting the spin");
        fight.Stop(launch, 1, 2);
        fight.PickUp(fight.Revision, 1);
        fight.Launch(fight.Revision, 20, 10);
        fight.ConfirmKill(launch, 2);
        check(fight.Contact(2, true, 21), "Relaunch clears confirmed kills and ignores stale callbacks");
        foreach (float aspect in new[] { 4f / 3, 16f / 9, 21f / 9, 9f / 16 })
        foreach (var start in new[] { Vector2.Zero, new Vector2(-aspect, .98f), new Vector2(aspect, -1) })
        foreach (var dir in new[] { Vector2.UnitX, -Vector2.UnitX, Vector2.UnitY, -Vector2.UnitY,
            new Vector2(-.7f, .25f), new Vector2(.1f, -.8f), Vector2.Zero })
        {
            var exit = TopFlightPath.Exit(start, dir, aspect, .25f);
            check(float.IsFinite(exit.X) && float.IsFinite(exit.Y) &&
                (Math.Abs(exit.X) >= aspect + .249f || Math.Abs(exit.Y) >= 1.249f) &&
                Vector2.Dot(exit - start, dir == Vector2.Zero ? Vector2.UnitX : dir) > 0,
                "Tumble beyond the visible edge along the impact direction");
        }
        check(slot.Contact(23, true, 12.99) && !slot.Contact(4, true, 13) &&
            slot.Remaining(13) == 0 && slot.Steer(13, 1, 1) == Vector2.Zero && !slot.CanPickUp(3), "Spin deadline and pickup gate");
        check(!slot.Stop(shot, 1, 2) && slot.Stop(slot.Revision, -4, 8) && slot.Locked, "Host stop");
        int stale = slot.Revision;
        slot.Pause(38, 50);
        slot.Pause(19, 20);
        check(slot.Meeting && !slot.Locked && !slot.PickUp(stale, 3), "Voting without movement lock or pickup");
        slot.Resume();
        check(slot.Locked && slot.X == -4 && slot.Y == 8, "Meeting preserves the stop, not the spawn");
        check(!slot.PickUp(stale, 3) && !slot.PickUp(slot.Revision, 5) && slot.PickUp(slot.Revision, 3),
            "Only the current stopped top can be collected");
        check(!slot.Launch(shot, 20, 10) && slot.Launch(slot.Revision, 20, 4) && slot.Remaining(21) == 3,
            "New spin uses configured duration and ignores stale release");
        int spin = slot.Revision;
        check(slot.Steer(20, 0, 0) == Vector2.UnitX, "Relaunch resets the previous heading");
        slot.Pause(-1, 2);
        check(slot.State == TopState.Stopped && slot.Stop(spin, 5, 6), "Host snapshot after local meeting");
        slot.Resume();
        check(slot.Locked && slot.X == 5 && slot.Y == 6 && !slot.Stop(spin, 99, 99), "Final host stop restored");
        check(slot.Steer(21, 0, 1) == Vector2.Zero, "No steering after a meeting");
        check(slot.Wins(12) && !slot.Wins(13) && !slot.Wins(8) && !slot.Wins(0), "Elimination only, maker alive");
        slot.Detach(3, 21, 15);
        check(!slot.Locked && slot.Wins(4) && !slot.Wins(12) && slot.Attach(4), "Solo win and replacement");
        slot.Detach(3, 22, 15);
        check(slot.Owns(4), "Late death cannot remove the replacement");
        slot.Pause(7, 8);
        slot.Detach(4, 23, 15);
        check(!slot.Attach(5), "Cannot replace during voting");
        slot.Resume();
        check(slot.Attach(5), "Exiled top can be replaced after meeting");
        int[] args = { 5, 1, -9 };
        var saved = TopRound.Pack(2, 86, args);
        args[0] = 100;
        check(saved.SequenceEqual(new[] { 2, 86, 5, 1, -9 }) &&
            TopRound.Pack(2, 87, null).SequenceEqual(new[] { 2, 87 }), "Independent original role and argument snapshot");
        foreach (TopState state in new[] { TopState.Carried, TopState.Spinning, TopState.Stopped })
        {
            var match = new TopRound(0);
            match.Attach(1);
            if (state != TopState.Carried) match.Launch(match.Revision, 0, 5);
            if (state == TopState.Stopped) match.Stop(match.Revision, 1, 1);
            match.Detach(1, 1, 15);
            check(!match.Locked && match.Remaining(1) == 0 && !match.CanMake(5, 1) && match.CanMake(5, 16),
                "Release from " + state);
        }
        Console.WriteLine("PASS: top sound assets, loop, impact timing, conversion, lethal contacts, flight, meetings, pickup, death/exile, replacement, role snapshot and wins.");
    }
}
