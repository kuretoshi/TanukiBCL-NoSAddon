using TanukiBCL.Roles;
using System.Numerics;

internal static class TopTests
{
    public static void Run(Action<bool, string> check)
    {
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
        check(!speech.Arm(0, 1, 1000) && speech.Attach(1), "No speech before capture");
        check(speech.Arm(speech.Revision, 1, 1000) && speech.Heard(1, 5999) &&
            !speech.Heard(1, 6000) && !speech.Heard(0, 1001), "Five-second phrase window");
        check(speech.Arm(speech.Revision, 2, 6001) && !speech.Heard(1, 6002), "Discard older callbacks");
        check(!speech.CanFire(speech.Revision, 1, 6002) && !speech.CanFire(speech.Revision, 0, 6002) &&
            speech.CanFire(speech.Revision, 2, 6002), "Only the active recognition can launch");
        speech.Pause(0, 0);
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
        check(slot.Launch(shot, 3, 10, true) && !slot.Launch(shot, 4, 10) && !slot.Locked, "Launch exactly once");
        check(slot.Steer(3.1, 1, 1) == -Vector2.UnitX, "Left launch takes priority over steering");
        var diagonal = slot.Steer(3.25, 1, 1);
        check(diagonal.X > 0 && Math.Abs(diagonal.Length() - 1) < .0001f &&
            slot.Steer(4, 0, 0) == diagonal && slot.Steer(5, 0, -1) == -Vector2.UnitY, "Steer, coast and turn");
        check(!slot.Contact(2, true, 4) && !slot.Contact(3, true, 4), "Pair immune to own spin");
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
        slot.Detach(3);
        check(!slot.Locked && slot.Wins(4) && !slot.Wins(12) && slot.Attach(4), "Solo win and replacement");
        slot.Detach(3);
        check(slot.Owns(4), "Late death cannot remove the replacement");
        slot.Pause(7, 8);
        slot.Detach(4);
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
            match.Detach(1);
            check(!match.Locked && match.Remaining(1) == 0 && match.CanMake(5), "Release from " + state);
        }
        Console.WriteLine("PASS: top sound assets, loop, impact timing, conversion, lethal contacts, flight, meetings, pickup, death/exile, replacement, role snapshot and wins.");
    }
}
